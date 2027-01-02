/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*
* Changes (2026): New file. Private messages to anyone on the server, a reply key, your own messages kept in the
* F8/F9 history, muting players, and a player's stats from the player list.
* Changes (2026): mutes follow the player's account, so changing call sign doesn't get round one.
*/
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace TDV
{
	/// <summary>
	/// Private messages and the things you can do with another player: message them, see their stats, mute them.
	/// W (and SHIFT+W to reply) work in the hangar and in games; the chat room windows use the same calls.
	/// Mutes are kept on this computer and silence that player's chat, private messages and voice. They follow the
	/// player's account if they change their call sign; guests, and players on older servers, are muted by call sign.
	/// </summary>
	public static class Messaging
	{
		/// <summary>Someone on the server, from the player list.</summary>
		public sealed class OnlinePlayer
		{
			public String tag;
			public String name;
			public bool admin;
			/// <summary>Where they are ("in the hangar"), or empty if the server doesn't say.</summary>
			public String where = "";
		}

		/// <summary>What can be done with another player, in the order the menus list them.</summary>
		public enum PlayerAction
		{
			message,
			stats,
			mute
		}

		/// <summary>The server puts this between the sender's call sign and the text of a private message.</summary>
		public const String PrivateMarker = " (private): ";

		private static readonly object sync = new object();
		private static String lastFromName, lastFromTag;
		private static List<MutedPlayer> muted;
		/// <summary>The account each call sign belongs to on this server, as far as the server has said (cmd_playerIds).</summary>
		private static readonly Dictionary<String, String> accountOf = new Dictionary<String, String>(StringComparer.OrdinalIgnoreCase);
		/// <summary>Accounts that are on this server, whether or not we know their call sign now.</summary>
		private static readonly HashSet<String> accountsHere = new HashSet<String>();
		private static int backgroundBusy;

		private static String mutedFile
		{
			get { return Path.Combine(Addendums.File.appPath, "muted.txt"); }
		}

		/// <summary>Forgets who last messaged us and whose call signs are whose, for a new online session.</summary>
		public static void reset()
		{
			lock (sync)
			{
				lastFromName = null;
				lastFromTag = null;
				accountOf.Clear();
				accountsHere.Clear();
			}
		}

		/// <summary>
		/// Called for every incoming chat line. Returns false if it should be dropped because the sender is muted.
		/// A private message also becomes the one the reply key answers.
		/// </summary>
		public static bool accept(MessageType type, String text)
		{
			if (text == null)
				return true;
			if (type == MessageType.privateMessage)
			{
				String from = senderOfPrivate(text);
				if (from == null)
					return true;
				if (fromMuted(text, PrivateMarker))
					return false;
				lock (sync)
				{
					if (!String.Equals(lastFromName, from, StringComparison.OrdinalIgnoreCase))
						lastFromTag = null; // The server finds them by call sign.
					lastFromName = from;
				}
				return true;
			}
			return type != MessageType.normal || !fromMuted(text, ": ");
		}

		/// <summary>The call sign in "Name (private): text", or null.</summary>
		public static String senderOfPrivate(String text)
		{
			int i = text == null ? -1 : text.IndexOf(PrivateMarker, StringComparison.Ordinal);
			return i > 0 ? text.Substring(0, i) : null;
		}

		/// <summary>The call sign in a chat line "Name: text", or null.</summary>
		public static String senderOfChat(String text)
		{
			int i = text == null ? -1 : text.IndexOf(": ", StringComparison.Ordinal);
			return i > 0 ? text.Substring(0, i) : null;
		}

		/// <summary>Who the reply key answers, or null if nobody has messaged us yet.</summary>
		public static String lastSender
		{
			get { lock (sync) return lastFromName; }
		}

		public static String lastSenderTag
		{
			get { lock (sync) return lastFromTag; }
		}

		// ---- Muting ----

		/// <summary>Someone the player has muted: their call sign then, and their account on each server that has said it.</summary>
		private sealed class MutedPlayer
		{
			public String name;
			public readonly List<String> ids = new List<String>();
		}

		/// <summary>The most accounts and call signs we ask the server about; it looks up no more.</summary>
		private const int maxMutesSent = 500;

		private static List<MutedPlayer> mutedList()
		{
			if (muted != null)
				return muted;
			List<MutedPlayer> list = new List<MutedPlayer>();
			try
			{
				// One player a line: the call sign, then any account ids after tabs. Older games saved only call signs.
				if (File.Exists(mutedFile))
					foreach (String line in File.ReadAllLines(mutedFile))
					{
						String[] parts = line.Split('\t');
						if (parts[0].Trim().Length == 0)
							continue;
						MutedPlayer m = new MutedPlayer { name = parts[0].Trim() };
						for (int i = 1; i < parts.Length; i++)
							if (isAccountId(parts[i]))
								m.ids.Add(parts[i]);
						list.Add(m);
					}
			}
			catch (Exception e)
			{
				System.Diagnostics.Trace.WriteLine("Couldn't read the muted players: " + e.Message);
			}
			muted = list;
			return muted;
		}

		private static void saveMuted()
		{
			try
			{
				List<String> lines = mutedList().ConvertAll(m => m.ids.Count == 0 ? m.name : m.name + "\t" + String.Join("\t", m.ids));
				lines.Sort(StringComparer.OrdinalIgnoreCase);
				File.WriteAllLines(mutedFile, lines);
			}
			catch (Exception e)
			{
				System.Diagnostics.Trace.WriteLine("Couldn't save the muted players: " + e.Message);
			}
		}

		/// <summary>Ids come from the server and go into a file, so only plain ones are taken.</summary>
		private static bool isAccountId(String id)
		{
			if (String.IsNullOrEmpty(id) || id.Length > 64)
				return false;
			foreach (char c in id)
				if (!Char.IsAsciiLetterOrDigit(c) && c != '-')
					return false;
			return true;
		}

		/// <summary>
		/// Whether a mute is for the player with this call sign. If we know the muted player's account on this server,
		/// only that account counts: they may have given up the call sign, and someone else may have it now.
		/// Otherwise (guests, older servers, servers we haven't met them on) the call sign counts. Call under sync.
		/// </summary>
		private static bool matches(MutedPlayer m, String callSign)
		{
			String id;
			if (accountOf.TryGetValue(callSign, out id) && m.ids.Contains(id))
				return true;
			return String.Equals(m.name, callSign, StringComparison.OrdinalIgnoreCase) && !m.ids.Exists(accountsHere.Contains);
		}

		public static bool isMuted(String callSign)
		{
			if (String.IsNullOrWhiteSpace(callSign))
				return false;
			callSign = callSign.Trim();
			lock (sync)
				return mutedList().Exists(m => matches(m, callSign));
		}

		/// <summary>
		/// Whether a chat line is from a muted player. Call signs may have the separator in them, so every place it
		/// appears could be the end of the call sign.
		/// </summary>
		private static bool fromMuted(String text, String separator)
		{
			for (int i = text.IndexOf(separator, StringComparison.Ordinal); i != -1; i = text.IndexOf(separator, i + 1, StringComparison.Ordinal))
				if (isMuted(text.Substring(0, i)))
					return true;
			return false;
		}

		/// <summary>Asks the server which accounts the muted players are, whatever they're called now (cmd_playerIds).</summary>
		public static void sendMutes()
		{
			List<Object> args = new List<Object>();
			lock (sync)
			{
				List<String> ids = new List<String>(), names = new List<String>();
				foreach (MutedPlayer m in mutedList())
				{
					ids.AddRange(m.ids);
					names.Add(m.name);
				}
				foreach (List<String> list in new[] { ids, names })
				{
					int count = Math.Min(list.Count, maxMutesSent);
					args.Add((short)count);
					args.AddRange(list.GetRange(0, count));
				}
			}
			Client.sendCommand(CSCommon.cmd_playerIds, args.ToArray());
		}

		/// <summary>
		/// The server says that a call sign is, or was, an account's. A mute that only had the call sign becomes a mute
		/// of the account, so it lasts when they change it.
		/// </summary>
		/// <param name="id">The account, or empty for a guest.</param>
		/// <param name="callSign">The call sign, or empty if the server is only saying that it knows the account.</param>
		public static void accountIs(String id, String callSign)
		{
			callSign = (callSign ?? "").Trim();
			lock (sync)
			{
				if (!isAccountId(id))
				{
					accountOf.Remove(callSign); // A guest, who may have a call sign that an account gave up.
					return;
				}
				accountsHere.Add(id);
				if (callSign.Length == 0)
					return;
				accountOf[callSign] = id;
				bool changed = false;
				foreach (MutedPlayer m in mutedList())
					if (!m.ids.Contains(id) && matches(m, callSign))
					{
						m.ids.Add(id);
						changed = true;
					}
				if (changed)
					saveMuted();
			}
		}

		/// <summary>Mutes or unmutes a player, saves the list and says which.</summary>
		public static void toggleMute(String callSign)
		{
			if (String.IsNullOrWhiteSpace(callSign))
				return;
			callSign = callSign.Trim();
			bool nowMuted;
			lock (sync)
			{
				nowMuted = mutedList().RemoveAll(m => matches(m, callSign)) == 0;
				if (nowMuted)
				{
					MutedPlayer m = new MutedPlayer { name = callSign };
					String id;
					if (accountOf.TryGetValue(callSign, out id))
						m.ids.Add(id);
					mutedList().Add(m);
				}
				saveMuted();
			}
			SapiSpeech.speak(nowMuted
				? callSign + " is muted. You won't hear their chat, private messages or voice, on any server, until you unmute them."
				: callSign + " is unmuted.", SapiSpeech.SpeakFlag.interruptable);
		}

		// ---- The player list ----

		/// <summary>
		/// Everyone on the server, from the server. Waits for the server, so don't call it on the window's thread.
		/// </summary>
		/// <returns>The players, or null if the server didn't answer.</returns>
		public static List<OnlinePlayer> allPlayers()
		{
			BinaryReader r;
			bool full = Client.serverHasMessaging;
			if (!Client.tryGetResponse(CSCommon.buildCMDString(full ? CSCommon.cmd_listPlayers : CSCommon.cmd_whois), out r))
				return null;
			List<OnlinePlayer> list = new List<OnlinePlayer>();
			using (r)
			{
				int count = r.ReadInt16();
				for (int i = 0; i < count; i++)
				{
					OnlinePlayer p = new OnlinePlayer();
					p.tag = r.ReadString();
					p.name = r.ReadString();
					if (full)
					{
						p.admin = r.ReadBoolean();
						p.where = r.ReadString();
					}
					else if (p.name.EndsWith(" (GM)", StringComparison.Ordinal))
					{
						// Older servers mark admins in the name.
						p.name = p.name.Substring(0, p.name.Length - 5);
						p.admin = true;
					}
					list.Add(p);
				}
			}
			list.Sort((a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(a.name, b.name));
			return list;
		}

		/// <summary>Everyone on the server except you. Null if the server didn't answer.</summary>
		public static List<OnlinePlayer> otherPlayers()
		{
			List<OnlinePlayer> all = allPlayers();
			if (all != null)
				all.RemoveAll(p => String.Equals(p.tag, Client.serverTag, StringComparison.Ordinal));
			return all;
		}

		/// <summary>"Name, admin, in the hangar, muted".</summary>
		public static String describe(OnlinePlayer p)
		{
			String text = p.name;
			if (p.admin)
				text += ", admin";
			if (!String.IsNullOrEmpty(p.where))
				text += ", " + p.where;
			if (isMuted(p.name))
				text += ", muted";
			return text;
		}

		/// <summary>The actions for another player: message, stats (if the server keeps them), mute.</summary>
		public static List<PlayerAction> actions()
		{
			List<PlayerAction> list = new List<PlayerAction>();
			list.Add(PlayerAction.message);
			if (Client.serverHasStats)
				list.Add(PlayerAction.stats);
			list.Add(PlayerAction.mute);
			return list;
		}

		public static String label(PlayerAction a, String callSign)
		{
			switch (a)
			{
				case PlayerAction.message:
					return "Send a private message";
				case PlayerAction.stats:
					return "View stats";
				default:
					return isMuted(callSign) ? "Unmute" : "Mute";
			}
		}

		public static String[] labels(List<PlayerAction> list, String callSign)
		{
			return list.ConvertAll(a => label(a, callSign)).ToArray();
		}

		// ---- The hangar and game menus (W, SHIFT+W) ----

		/// <summary>
		/// W: everyone else on the server, wherever they are. ENTER on a name offers a private message, their stats
		/// and muting them.
		/// </summary>
		public static void whoIs()
		{
			List<OnlinePlayer> others = otherPlayers();
			if (others == null)
				return;
			if (others.Count == 0)
			{
				SapiSpeech.speak("Nobody else is on the server right now.", SapiSpeech.SpeakFlag.interruptable);
				return;
			}
			String[] names = others.ConvertAll(describe).ToArray();
			int choice = Common.GenerateMenu("Players on the server. Press ENTER on a name to message them, see their stats or mute them.",
				names, Common.getIncDecVol());
			if (choice == -1)
				return;
			playerMenu(others[choice].tag, others[choice].name);
		}

		/// <summary>What to do with one player, as a menu.</summary>
		public static void playerMenu(String tag, String callSign)
		{
			List<PlayerAction> list = actions();
			int choice = Common.GenerateMenu(callSign, labels(list, callSign), Common.getIncDecVol());
			if (choice == -1 || Client.closed)
				return;
			switch (list[choice])
			{
				case PlayerAction.message:
					askAndSend(tag, callSign, "Private message to " + callSign);
					break;
				case PlayerAction.stats:
					ServerMenus.showPlayerStats(callSign);
					break;
				default:
					toggleMute(callSign);
					break;
			}
		}

		/// <summary>SHIFT+W: answers whoever sent the last private message.</summary>
		public static void reply()
		{
			String name, tag;
			lock (sync)
			{
				name = lastFromName;
				tag = lastFromTag;
			}
			if (name == null)
			{
				SapiSpeech.speak("Nobody has sent you a private message yet.", SapiSpeech.SpeakFlag.interruptable);
				return;
			}
			askAndSend(tag, name, "Reply to " + name);
		}

		private static void askAndSend(String tag, String callSign, String label)
		{
			SapiSpeech.speak(label, SapiSpeech.SpeakFlag.interruptable);
			String text = Common.mainGUI.receiveInput("", false, label);
			if (String.IsNullOrWhiteSpace(text))
			{
				SapiSpeech.speak("Canceled", SapiSpeech.SpeakFlag.interruptable);
				return;
			}
			send(tag, callSign, text);
		}

		/// <summary>
		/// Sends a private message and keeps a copy in your history. The server says if it couldn't be delivered.
		/// May wait for the server (with an older server, to find a player by call sign), so call it off the
		/// window's thread.
		/// </summary>
		/// <param name="tag">The player's server tag, or null to find them by call sign.</param>
		public static void send(String tag, String callSign, String text)
		{
			text = text == null ? "" : text.Trim();
			if (text.Length == 0 || String.IsNullOrWhiteSpace(callSign) || Client.closed)
				return;
			if (Client.serverHasMessaging)
				Client.sendCommand(CSCommon.cmd_privateMessage, tag ?? "", callSign, text);
			else
			{
				// Older servers only find players by tag.
				if (tag == null)
				{
					List<OnlinePlayer> all = allPlayers();
					OnlinePlayer found = all == null ? null : all.Find(p => String.Equals(p.name, callSign, StringComparison.OrdinalIgnoreCase));
					if (found == null)
					{
						if (all != null)
							SapiSpeech.speak(callSign + " isn't on the server any more, so your message wasn't sent.", SapiSpeech.SpeakFlag.interruptable);
						return;
					}
					tag = found.tag;
				}
				Client.sendCommand(CSCommon.cmd_chat, true, tag, text);
			}
			lock (sync)
			{
				if (String.Equals(lastFromName, callSign, StringComparison.OrdinalIgnoreCase) && tag != null)
					lastFromTag = tag;
			}
			SapiSpeech.speak("You say to " + callSign + ": " + text, SapiSpeech.SpeakFlag.interruptable);
			String record = "You to " + callSign + PrivateMarker + text;
			Client.addChatMessage(record);
			Common.mainGUI.addToHistory(record);
		}

		// ---- The chat room windows ----

		/// <summary>
		/// Runs a request to the server on a worker thread, for the chat room windows, which must not wait.
		/// One at a time, as the server's answers come back in order.
		/// </summary>
		public static void inBackground(Action work)
		{
			if (Interlocked.CompareExchange(ref backgroundBusy, 1, 0) != 0)
			{
				SapiSpeech.speak("Just a moment.", SapiSpeech.SpeakFlag.interruptable);
				return;
			}
			ThreadPool.QueueUserWorkItem(_ =>
			{
				try
				{
					work();
				}
				catch (Exception e)
				{
					System.Diagnostics.Trace.WriteLine("Chat room request failed: " + e.Message);
				}
				finally
				{
					Interlocked.Exchange(ref backgroundBusy, 0);
				}
			});
		}

		/// <summary>
		/// In a chat room: reads a player's stats aloud and adds them to the chat history so they can be read again.
		/// </summary>
		public static void sayStatsInChat(String callSign)
		{
			inBackground(() =>
			{
				String title;
				String[] lines;
				if (!ServerMenus.getPlayerStats(callSign, out title, out lines))
					return;
				Common.mainGUI.addToHistory(title);
				foreach (String line in lines)
					Common.mainGUI.addToHistory(line);
				SapiSpeech.speak(title + ". " + String.Join(". ", lines), SapiSpeech.SpeakFlag.interruptable);
			});
		}

		/// <summary>In a chat room: sends a private message without holding up the window.</summary>
		public static void sendFromChat(String tag, String callSign, String text)
		{
			if (String.IsNullOrWhiteSpace(text))
				return;
			if (tag != null || Client.serverHasMessaging)
				send(tag, callSign, text); // Only queues the message.
			else
				inBackground(() => send(tag, callSign, text));
		}

		/// <summary>In a chat room: gets everyone else on the server on a worker thread and hands them to show.</summary>
		public static void othersForChat(Action<List<OnlinePlayer>> show)
		{
			inBackground(() =>
			{
				List<OnlinePlayer> others = otherPlayers();
				if (others == null)
					return;
				if (others.Count == 0)
				{
					SapiSpeech.speak("Nobody else is on the server right now.", SapiSpeech.SpeakFlag.interruptable);
					return;
				}
				show(others);
			});
		}
	}
}
