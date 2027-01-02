/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*
* Changes (2026): New file. Online menus for stats, leaderboards and server admin tools. The server sends
* ready-to-speak lines, so these menus read well with a screen reader or the built-in speech.
* Changes (2026): "Chat rooms" in the admin menu lists, adds (permanent) and removes chat rooms.
* Changes (2026, co-op strike): "Strike missions" in the admin menu adds the admin's own missions to the server and removes added ones.
* Changes (2026, online racing): "Race tracks" in the admin menu adds the admin's own tracks to the server and removes added ones.
* Changes (2026): "Player accounts" in the admin menu lists registered accounts and deletes one.
* Changes (2026, call signs): "Change my call sign" in Stats and leaderboards keeps the account and its stats.
* Changes (Dec 30 2026, co-op allies): missions added to the server keep their allies.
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
		resetPassword = 8,
		listRooms = 9,
		addRoom = 10,
		removeRoom = 11,
		listAccounts = 12,
		deleteAccount = 13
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
			using (r)
			{
				int count = r.ReadInt16();
				for (int i = 0; i < count; i++)
					items.Add("Leaderboard: " + r.ReadString());
			}
			items.Add("Look up a player's stats");
			int boards = items.Count - 2;
			int lookUp = items.Count - 1;
			int callSignItem = -1;
			if (Client.serverHasCallSignChange && !Client.isGuest)
			{
				callSignItem = items.Count;
				items.Add("Change my call sign");
			}
			if (Client.serverHasPasswordChange && !Client.isGuest)
				items.Add("Change my password");
			int choice = 0;
			while (true)
			{
				choice = Common.GenerateMenu("Stats and leaderboards", items.ToArray(), choice, Common.getServerItems());
				if (choice == -1 || Client.closed)
					return;
				if (choice == 0)
					showLines(CSCommon.buildCMDString(CSCommon.cmd_getPlayerStats, ""));
				else if (choice <= boards)
					showLines(CSCommon.buildCMDString(CSCommon.cmd_getLeaderboard, (byte)(choice - 1)));
				else if (choice == callSignItem)
					changeCallSign();
				else if (choice > lookUp)
					changePassword();
				else
					lookUpPlayer();
			}
		}

		/// <summary>
		/// "Look up a player's stats": pick someone who is on the server now, or type any call sign.
		/// </summary>
		private static void lookUpPlayer()
		{
			List<Messaging.OnlinePlayer> others = Messaging.otherPlayers();
			if (others == null)
				return;
			String[] items = new String[others.Count + 1];
			for (int i = 0; i < others.Count; i++)
				items[i] = Messaging.describe(others[i]);
			items[others.Count] = "Type a call sign";
			int choice = Common.GenerateMenu("Whose stats? Players on the server now, then typing a call sign.", items, Common.getServerItems());
			if (choice == -1 || Client.closed)
				return;
			if (choice < others.Count)
			{
				showPlayerStats(others[choice].name);
				return;
			}
			SapiSpeech.speak("Enter the call sign to look up.", SapiSpeech.SpeakFlag.interruptable);
			String name = Common.mainGUI.receiveInput("", false, "Call sign to look up");
			if (!String.IsNullOrWhiteSpace(name))
				showPlayerStats(name.Trim());
		}

		/// <summary>Reads another player's stats as a menu.</summary>
		public static void showPlayerStats(String callSign)
		{
			showLines(CSCommon.buildCMDString(CSCommon.cmd_getPlayerStats, callSign));
		}

		/// <summary>
		/// Gets a player's stats from the server as a title and lines, for places that can't show a menu (the chat room).
		/// Waits for the server, so call it off the window's thread.
		/// </summary>
		/// <returns>False if the server didn't answer.</returns>
		public static bool getPlayerStats(String callSign, out String title, out String[] lines)
		{
			return getLines(CSCommon.buildCMDString(CSCommon.cmd_getPlayerStats, callSign), out title, out lines);
		}

		private static bool getLines(MemoryStream request, out String title, out String[] lines)
		{
			title = null;
			lines = null;
			BinaryReader r;
			if (!Client.tryGetResponse(request, out r))
				return false;
			using (r)
			{
				title = r.ReadString();
				lines = new String[r.ReadInt16()];
				for (int i = 0; i < lines.Length; i++)
					lines[i] = r.ReadString();
			}
			return true;
		}

		/// <summary>
		/// Asks for a new call sign, and has the server change it. The account, its password and stats stay the same.
		/// </summary>
		private static void changeCallSign()
		{
			SapiSpeech.speak("Your call sign is " + Options.callSign + ". Enter your new one. You keep your password and stats.", SapiSpeech.SpeakFlag.interruptable);
			String wanted = Common.mainGUI.receiveInput(Options.callSign, false, "New call sign");
			if (Common.mainGUI.inputCanceled || String.IsNullOrWhiteSpace(wanted))
				return;
			BinaryReader r;
			if (!Client.tryGetResponse(CSCommon.buildCMDString(CSCommon.cmd_changeCallSign, wanted.Trim()), out r))
				return;
			bool changed;
			String now;
			using (r)
			{
				changed = r.ReadBoolean();
				SapiSpeech.speak(r.ReadString(), SapiSpeech.SpeakFlag.noInterrupt);
				now = r.ReadString();
			}
			if (changed)
			{
				// So the game logs on with the new one next time.
				if (!String.IsNullOrEmpty(Options.ipOrDomain))
					SavedServers.renameCallSign(Options.ipOrDomain, Options.callSign, now);
				Options.callSign = now;
				Options.writeToFile();
			}
		}

		/// <summary>
		/// Asks for the current password and a new one (twice), and has the server change it.
		/// </summary>
		private static void changePassword()
		{
			SapiSpeech.speak("Enter your current password, or the one-time code an admin gave you.", SapiSpeech.SpeakFlag.interruptable);
			String current = Common.mainGUI.receiveInput("", true, "Current password");
			if (String.IsNullOrEmpty(current))
				return;
			SapiSpeech.speak("Enter your new password. It needs at least 6 characters.", SapiSpeech.SpeakFlag.interruptable);
			String replacement = Common.mainGUI.receiveInput("", true, "New password");
			if (String.IsNullOrEmpty(replacement))
				return;
			SapiSpeech.speak("Enter your new password again.", SapiSpeech.SpeakFlag.interruptable);
			String again = Common.mainGUI.receiveInput("", true, "New password again");
			if (again == null || Common.mainGUI.inputCanceled)
				return;
			if (again != replacement)
			{
				SapiSpeech.speak("The two new passwords were different, so nothing was changed.", SapiSpeech.SpeakFlag.noInterrupt);
				return;
			}
			BinaryReader r;
			if (!Client.tryGetResponse(CSCommon.buildCMDString(CSCommon.cmd_changePassword, current, replacement), out r))
				return;
			bool changed;
			using (r)
			{
				changed = r.ReadBoolean();
				SapiSpeech.speak(r.ReadString(), SapiSpeech.SpeakFlag.noInterrupt);
			}
			if (changed)
			{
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
			String title;
			String[] lines;
			if (!getLines(request, out title, out lines))
				return;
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
			List<String> items = new List<String> {
				"Kick a player",
				"Ban a player",
				"Lift a ban",
				"Send an announcement to everyone",
				"Set the message of the day",
				"Restart the server",
				"Cancel a restart",
				"Reset a player's password",
				"Player accounts",
				"Chat rooms"
			};
			if (Client.serverHasRacing)
				items.Add("Race tracks");
			if (Client.serverHasCoopStrike)
				items.Add("Strike missions");
			int choice = 0;
			while (true)
			{
				choice = Common.GenerateMenu("Server admin", items.ToArray(), choice, Common.getIncDecVol());
				if (choice == -1 || Client.closed)
					return;
				if (items[choice] == "Player accounts")
				{
					manageAccounts();
					continue;
				}
				int action = choice > items.IndexOf("Player accounts") ? choice - 1 : choice;
				if (items[choice] == "Strike missions")
					action = 10; // Race tracks may be missing from the list
				switch (action)
				{
					case 0:
						kickOrBan(false);
						break;
					case 1:
						kickOrBan(true);
						break;
					case 2:
						unban();
						break;
					case 3:
						{
							String text = ask("Enter the announcement.");
							if (text != null)
								sendAdmin(AdminAction.announce, text);
							break;
						}
					case 4:
						{
							String text = ask("Enter the new message of the day. Leave it blank to clear it.", true);
							if (text != null)
								sendAdmin(AdminAction.setMessageOfTheDay, text);
							break;
						}
					case 5:
						{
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
					case 7:
						{
							String name = ask("Enter the call sign whose password to reset. You'll hear a one-time code to give them.");
							if (name != null)
								sendAdmin(AdminAction.resetPassword, name);
							break;
						}
					case 8:
						manageRooms();
						break;
					case 9:
						manageRaceTracks();
						break;
					case 10:
						manageStrikeMissions();
						break;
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
			if (players.Count == 0)
			{
				SapiSpeech.speak("Nobody else is on the server.", SapiSpeech.SpeakFlag.noInterrupt);
				return;
			}
			String[] names = players.ConvertAll(p => p.Value).ToArray();
			int who = Common.GenerateMenu(ban ? "Who do you want to ban?" : "Who do you want to kick?", names);
			if (who == -1)
				return;
			int minutes = 0;
			if (ban)
			{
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

		/// <summary>
		/// Lists the registered accounts. Choosing one offers to delete it, after asking to be sure.
		/// </summary>
		private static void manageAccounts()
		{
			while (!Client.closed)
			{
				List<KeyValuePair<String, String>> accounts;
				if (!sendAdmin(AdminAction.listAccounts, out accounts))
					return; // An older server, or no answer; it has said why.
				if (accounts.Count == 0)
				{
					SapiSpeech.speak("Nobody has registered yet.", SapiSpeech.SpeakFlag.noInterrupt);
					return;
				}
				int which = Common.GenerateMenu("Player accounts. " + accounts.Count + (accounts.Count == 1 ? " account." : " accounts.")
					+ " Choose one to delete it.", accounts.ConvertAll(a => a.Value).ToArray());
				if (which == -1)
					return;
				String name = accounts[which].Key;
				int sure = Common.GenerateMenu("Delete " + name + "'s account, password and stats for good? If they're on, they're disconnected. Anyone can register the call sign again.",
					new String[] { "No", "Yes, delete it" });
				if (sure == 1)
					sendAdmin(AdminAction.deleteAccount, name);
			}
		}

		/// <summary>
		/// Lists the chat rooms. Choosing one offers to remove it (anyone in it goes back to the lobby); the last item
		/// adds a permanent room, which the server saves.
		/// </summary>
		private static void manageRooms()
		{
			while (!Client.closed)
			{
				List<KeyValuePair<String, String>> rooms;
				if (!sendAdmin(AdminAction.listRooms, out rooms))
					return; // An older server, or no answer; it has said why.
				List<String> items = rooms.ConvertAll(r => r.Value);
				items.Add("Add a permanent room");
				int which = Common.GenerateMenu("Chat rooms. Choose one to remove it, or add a permanent room.", items.ToArray());
				if (which == -1)
					return;
				if (which == rooms.Count)
				{
					addRoom();
					continue;
				}
				String name = rooms[which].Value;
				int comma = name.IndexOf(',');
				if (comma > 0)
					name = name.Substring(0, comma);
				int sure = Common.GenerateMenu("Remove " + name + "? Anyone in it goes back to the lobby.", new String[] { "No", "Yes" });
				if (sure == 1)
					sendAdmin(AdminAction.removeRoom, rooms[which].Key);
			}
		}

		/// <summary>
		/// Lists the server's race tracks. Choosing one an admin added offers to remove it; the last item sends one of
		/// your own tracks (made with the track editor) to the server, for everyone's races.
		/// </summary>
		private static void manageRaceTracks()
		{
			while (!Client.closed)
			{
				BinaryReader r;
				if (!Client.tryGetResponse(CSCommon.buildCMDString(CSCommon.cmd_raceTracks), out r))
					return;
				List<String> names = new List<String>(), items = new List<String>();
				using (r)
				{
					int count = r.ReadInt16();
					for (int i = 0; i < count; i++)
					{
						names.Add(r.ReadString());
						items.Add(r.ReadString());
					}
				}
				items.Add("Add one of your own tracks");
				int which = Common.GenerateMenu("Race tracks on this server. Choose one an admin added to remove it, or add one of your own.", items.ToArray());
				if (which == -1)
					return;
				if (which == names.Count)
				{
					addRaceTrack();
					continue;
				}
				if (!items[which].Contains("added by the server"))
				{
					SapiSpeech.speak(names[which] + " is built in, so it can't be removed.", SapiSpeech.SpeakFlag.noInterrupt);
					continue;
				}
				if (Common.GenerateMenu("Remove " + names[which] + " from the server? Races already started on it carry on.", new String[] { "No", "Yes" }) == 1)
					sendTrackCommand(CSCommon.cmd_removeRaceTrack, names[which]);
			}
		}

		/// <summary>
		/// Lists the server's strike missions for co-op strikes. Choosing one an admin added offers to remove it; the last
		/// item sends one of your own missions (made with the mission editor, or shared with you) to the server.
		/// </summary>
		private static void manageStrikeMissions()
		{
			while (!Client.closed)
			{
				BinaryReader r;
				if (!Client.tryGetResponse(CSCommon.buildCMDString(CSCommon.cmd_strikeMissions), out r))
					return;
				List<String> names = new List<String>(), items = new List<String>();
				using (r)
				{
					int count = r.ReadInt16();
					for (int i = 0; i < count; i++)
					{
						names.Add(r.ReadString());
						items.Add(r.ReadString());
					}
				}
				items.Add("Add one of your own missions");
				int which = Common.GenerateMenu("Strike missions on this server. Choose one an admin added to remove it, or add one of your own.", items.ToArray());
				if (which == -1)
					return;
				if (which == names.Count)
				{
					addStrikeMission();
					continue;
				}
				if (!items[which].Contains("added by the server"))
				{
					SapiSpeech.speak(names[which] + " is built in, so it can't be removed.", SapiSpeech.SpeakFlag.noInterrupt);
					continue;
				}
				if (Common.GenerateMenu("Remove " + names[which] + " from the server? Co-op strikes already flying it carry on.", new String[] { "No", "Yes" }) == 1)
					sendTrackCommand(CSCommon.cmd_removeStrikeMission, names[which]);
			}
		}

		private static void addStrikeMission()
		{
			List<String> problems = new List<String>();
			List<StrikeMissionSpec> mine = StrikeMission.userMissions(problems);
			if (mine.Count == 0)
			{
				SapiSpeech.speak("You have no missions of your own yet. Make one with the mission editor under Mode selection, Strike missions, or put mission files in "
					+ StrikeMission.userFolder + ".", SapiSpeech.SpeakFlag.noInterrupt);
				return;
			}
			int which = Common.GenerateMenu("Which of your missions should the server have? A mission with the same name is replaced.", mine.ConvertAll(m => StrikeEditorPresets.summary(m)).ToArray());
			if (which == -1)
				return;
			String marks = StrikeRules.marksOnline(mine[which], Client.serverHasStrikeMarks) ?? StrikeRules.areasOnline(mine[which], Client.serverHasStrikeAreas)
				?? StrikeRules.unitsOnline(mine[which], Client.serverHasStrikeUnits);
			if (marks != null)
			{
				SapiSpeech.speak(marks, SapiSpeech.SpeakFlag.noInterrupt);
				return;
			}
			if (mine[which].hasOwnRespawnTime && !Client.serverHasStrikeRespawnTime)
				SapiSpeech.speak("This server is an older version, so shot-down pilots will wait 3 minutes to respawn in this mission.", SapiSpeech.SpeakFlag.noInterrupt);
			String changed = StrikeRules.onlineChanges(mine[which], Client.serverHasStrikeJets, Client.serverHasStrikeSkill, Client.serverHasStrikeChoppers, Client.serverHasStrikeRanks, Client.serverHasStrikeAllies);
			if (changed != null)
				SapiSpeech.speak(changed, SapiSpeech.SpeakFlag.noInterrupt);
			sendTrackCommand(CSCommon.cmd_addStrikeMission, mine[which].toText(true, Client.serverHasStrikeRespawnTime, Client.serverHasStrikeJets, Client.serverHasStrikeAllies, Client.serverHasStrikeSkill, Client.serverHasStrikeChoppers, Client.serverHasStrikeRanks));
		}

		private static void addRaceTrack()
		{
			List<String> problems = new List<String>();
			List<TrackLibrary.Entry> mine = TrackLibrary.from(TrackLibrary.Source.user, problems);
			if (mine.Count == 0)
			{
				SapiSpeech.speak("You have no tracks of your own yet. Make one with the Race track editor on the main menu.", SapiSpeech.SpeakFlag.noInterrupt);
				return;
			}
			int which = Common.GenerateMenu("Which of your tracks should the server have? A track with the same name is replaced.", mine.ConvertAll(e => e.summary()).ToArray());
			if (which == -1)
				return;
			sendTrackCommand(CSCommon.cmd_addRaceTrack, mine[which].file.toText());
		}

		private static void sendTrackCommand(byte command, String argument)
		{
			BinaryReader r;
			if (!Client.tryGetResponse(CSCommon.buildCMDString(command, argument), out r))
				return;
			using (r)
			{
				r.ReadBoolean();
				SapiSpeech.speak(r.ReadString(), SapiSpeech.SpeakFlag.noInterrupt);
			}
		}

		private static void addRoom()
		{
			String name = ask("Enter the name of the new permanent room.");
			if (name == null)
				return;
			int locked = Common.GenerateMenu("Should " + name + " need a password?", new String[] { "No", "Yes" });
			if (locked == -1)
				return;
			String password = "";
			if (locked == 1)
			{
				password = ask("Enter the room's password.");
				if (password == null)
					return;
			}
			sendAdmin(AdminAction.addRoom, name, password);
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
			// ESCAPE always cancels, even where a blank answer is allowed (so ESCAPE doesn't clear the message of
			// the day, or kick without a reason).
			if (text == null || Common.mainGUI.inputCanceled || (!allowBlank && text.Trim().Length == 0))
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
			using (r)
			{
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
