/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*
* Changes (2026): New file. Online menus for stats, leaderboards and server admin tools. The server sends
* ready-to-speak lines, so these menus read well with a screen reader or the built-in speech.
*/
using System;
using System.Collections.Generic;
using System.IO;

namespace TDV
{
	/// <summary>
	/// Matches AdminAction on the server.
	/// </summary>
	public enum AdminAction : byte
	{
		listPlayers = 0,
		kick = 1,
		ban = 2,
		listBans = 3,
		unban = 4,
		announce = 5,
		setMessageOfTheDay = 6,
		restart = 7,
		resetPassword = 8
	}

	public static class ServerMenus
	{
		/// <summary>
		/// The "Stats and leaderboards" hangar menu: your stats, each leaderboard, and looking up a player.
		/// </summary>
		public static void statsMenu()
		{
			BinaryReader r;
			if (!Client.tryGetResponse(CSCommon.buildCMDString(CSCommon.cmd_getLeaderboards), out r))
				return;
			List<String> items = new List<String>();
			items.Add("My stats");
			using (r) {
				int count = r.ReadInt16();
				for (int i = 0; i < count; i++)
					items.Add("Leaderboard: " + r.ReadString());
			}
			items.Add("Look up a player's stats");
			int boards = items.Count - 2;
			int lookUp = items.Count - 1;
			if (Client.serverHasPasswordChange && !Client.isGuest)
				items.Add("Change my password");
			int choice = 0;
			while (true) {
				choice = Common.GenerateMenu("Stats and leaderboards", items.ToArray(), choice, Common.getServerItems());
				if (choice == -1 || Client.closed)
					return;
				if (choice == 0)
					showLines(CSCommon.buildCMDString(CSCommon.cmd_getPlayerStats, ""));
				else if (choice <= boards)
					showLines(CSCommon.buildCMDString(CSCommon.cmd_getLeaderboard, (byte)(choice - 1)));
				else if (choice > lookUp)
					changePassword();
				else {
					SapiSpeech.speak("Enter the call sign to look up.", SapiSpeech.SpeakFlag.interruptable);
					String name = Common.mainGUI.receiveInput();
					if (String.IsNullOrWhiteSpace(name))
						continue;
					showLines(CSCommon.buildCMDString(CSCommon.cmd_getPlayerStats, name.Trim()));
				}
			}
		}

		/// <summary>
		/// Asks for the current password and a new one (twice), and has the server change it.
		/// </summary>
		private static void changePassword()
		{
			SapiSpeech.speak("Enter your current password, or the one-time code an admin gave you.", SapiSpeech.SpeakFlag.interruptable);
			String current = Common.mainGUI.receiveInput("", true);
			if (String.IsNullOrEmpty(current))
				return;
			SapiSpeech.speak("Enter your new password. It needs at least 6 characters.", SapiSpeech.SpeakFlag.interruptable);
			String replacement = Common.mainGUI.receiveInput("", true);
			if (String.IsNullOrEmpty(replacement))
				return;
			SapiSpeech.speak("Enter your new password again.", SapiSpeech.SpeakFlag.interruptable);
			String again = Common.mainGUI.receiveInput("", true);
			if (again == null)
				return;
			if (again != replacement) {
				SapiSpeech.speak("The two new passwords were different, so nothing was changed.", SapiSpeech.SpeakFlag.noInterrupt);
				return;
			}
			BinaryReader r;
			if (!Client.tryGetResponse(CSCommon.buildCMDString(CSCommon.cmd_changePassword, current, replacement), out r))
				return;
			bool changed;
			using (r) {
				changed = r.ReadBoolean();
				SapiSpeech.speak(r.ReadString(), SapiSpeech.SpeakFlag.noInterrupt);
			}
			if (changed) {
				// The saved password would no longer work next time.
				Options.onlinePassword = replacement;
				Options.writeToFile();
				if (!String.IsNullOrEmpty(Options.ipOrDomain))
					SavedServers.remember(Options.ipOrDomain, Options.callSign, replacement);
			}
		}

		/// <summary>
		/// Asks the server for a title and lines, and reads them as a menu the player can arrow through.
		/// Enter or Escape goes back.
		/// </summary>
		private static void showLines(MemoryStream request)
		{
			BinaryReader r;
			if (!Client.tryGetResponse(request, out r))
				return;
			String title;
			String[] lines;
			using (r) {
				title = r.ReadString();
				lines = new String[r.ReadInt16()];
				for (int i = 0; i < lines.Length; i++)
					lines[i] = r.ReadString();
			}
			if (lines.Length == 0)
				return;
			Common.GenerateMenu(title + ". " + lines.Length + (lines.Length == 1 ? " line." : " lines. Use the arrow keys to read them."), lines, Common.getServerItems());
		}

		/// <summary>
		/// The admin menu (F3 online, or "Server admin" in the hangar). Does nothing for players who aren't admins.
		/// </summary>
		public static void adminMenu()
		{
			if (!Client.isAdmin || !Client.serverHasStats)
				return;
			String[] items = {
				"Kick a player",
				"Ban a player",
				"Lift a ban",
				"Send an announcement to everyone",
				"Set the message of the day",
				"Restart the server",
				"Cancel a restart",
				"Reset a player's password"
			};
			int choice = 0;
			while (true) {
				choice = Common.GenerateMenu("Server admin", items, choice, Common.getIncDecVol());
				if (choice == -1 || Client.closed)
					return;
				switch (choice) {
					case 0:
						kickOrBan(false);
						break;
					case 1:
						kickOrBan(true);
						break;
					case 2:
						unban();
						break;
					case 3: {
							String text = ask("Enter the announcement.");
							if (text != null)
								sendAdmin(AdminAction.announce, text);
							break;
						}
					case 4: {
							String text = ask("Enter the new message of the day. Leave it blank to clear it.", true);
							if (text != null)
								sendAdmin(AdminAction.setMessageOfTheDay, text);
							break;
						}
					case 5: {
							int[] minutes = { 1, 2, 5, 10 };
							int m = Common.GenerateMenu("How much warning should players get? If the server runs as the systemd service from the deploy folder, it starts again by itself.",
								new String[] { "1 minute", "2 minutes", "5 minutes", "10 minutes" });
							if (m != -1)
								sendAdmin(AdminAction.restart, minutes[m]);
							break;
						}
					case 6:
						sendAdmin(AdminAction.restart, 0);
						break;
					case 7: {
							String name = ask("Enter the call sign whose password to reset. You'll hear a one-time code to give them.");
							if (name != null)
								sendAdmin(AdminAction.resetPassword, name);
							break;
						}
				}
			}
		}

		private static void kickOrBan(bool ban)
		{
			List<KeyValuePair<String, String>> players;
			if (!sendAdmin(AdminAction.listPlayers, out players))
				return;
			// Leave ourselves out of the list.
			players.RemoveAll(p => p.Key == Client.serverTag);
			if (players.Count == 0) {
				SapiSpeech.speak("Nobody else is on the server.", SapiSpeech.SpeakFlag.noInterrupt);
				return;
			}
			String[] names = players.ConvertAll(p => p.Value).ToArray();
			int who = Common.GenerateMenu(ban ? "Who do you want to ban?" : "Who do you want to kick?", names);
			if (who == -1)
				return;
			int minutes = 0;
			if (ban) {
				int[] lengths = { 60, 24 * 60, 7 * 24 * 60, 30 * 24 * 60, 0 };
				int l = Common.GenerateMenu("For how long? Bans cover the call sign and the address it connected from.",
					new String[] { "1 hour", "1 day", "1 week", "30 days", "Forever" });
				if (l == -1)
					return;
				minutes = lengths[l];
			}
			String reason = ask("Enter a reason. The player hears it. You can leave it blank.", true);
			if (reason == null)
				return;
			if (ban)
				sendAdmin(AdminAction.ban, players[who].Key, minutes, reason);
			else
				sendAdmin(AdminAction.kick, players[who].Key, reason);
		}

		private static void unban()
		{
			List<KeyValuePair<String, String>> bans;
			if (!sendAdmin(AdminAction.listBans, out bans) || bans.Count == 0)
				return;
			int which = Common.GenerateMenu("Which ban do you want to lift?", bans.ConvertAll(b => b.Value).ToArray());
			if (which != -1)
				sendAdmin(AdminAction.unban, bans[which].Key);
		}

		/// <summary>
		/// Asks for text. Returns null if the player cancels (or enters nothing, unless allowBlank).
		/// </summary>
		private static String ask(String prompt, bool allowBlank = false)
		{
			SapiSpeech.speak(prompt, SapiSpeech.SpeakFlag.interruptable);
			String text = Common.mainGUI.receiveInput();
			if (text == null || (!allowBlank && text.Trim().Length == 0))
				return null;
			return text.Trim();
		}

		private static bool sendAdmin(AdminAction action, params Object[] args)
		{
			List<KeyValuePair<String, String>> ignored;
			return sendAdmin(action, out ignored, args);
		}

		/// <summary>
		/// Sends an admin command, speaks the server's answer, and hands back any list it sent.
		/// </summary>
		private static bool sendAdmin(AdminAction action, out List<KeyValuePair<String, String>> pairs, params Object[] args)
		{
			pairs = new List<KeyValuePair<String, String>>();
			Object[] all = new Object[args.Length + 1];
			all[0] = (byte)action;
			Array.Copy(args, 0, all, 1, args.Length);
			BinaryReader r;
			if (!Client.tryGetResponse(CSCommon.buildCMDString(CSCommon.cmd_admin, all), out r))
				return false;
			bool success;
			using (r) {
				success = r.ReadBoolean();
				String message = r.ReadString();
				int count = r.ReadInt16();
				for (int i = 0; i < count; i++)
					pairs.Add(new KeyValuePair<String, String>(r.ReadString(), r.ReadString()));
				if (message.Length > 0)
					SapiSpeech.speak(message, SapiSpeech.SpeakFlag.noInterrupt);
			}
			return success;
		}
	}
}
