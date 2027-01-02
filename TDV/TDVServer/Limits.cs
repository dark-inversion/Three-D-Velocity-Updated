/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*
* Changes (2026, security): New file. Limits that stop one address from tying up the server: connections
* waiting to log on, wrong-password guessing, and new accounts.
*/
using System;
using System.Collections.Generic;
using System.Linq;

namespace TDVServer
{
	/// <summary>
	/// Limits on what one address (or everyone together) can do, so a script can't freeze logins, guess
	/// passwords or fill players.json. All methods are thread-safe.
	/// </summary>
	public static class Limits
	{
		/// <summary>Connections that have connected but not finished logging on, from everyone together.</summary>
		public const int MaxPendingLogins = 64;
		/// <summary>Seconds a new connection has to send its call sign and password.</summary>
		public const int LoginSeconds = 10;
		/// <summary>Wrong passwords one address may send in FailWindow before it has to wait.</summary>
		public const int MaxFailuresPerAddress = 5;
		public static readonly TimeSpan FailWindow = TimeSpan.FromMinutes(1);
		/// <summary>Wrong passwords for one call sign, from anywhere, in AccountFailWindow before it is locked
		/// for addresses it hasn't logged on from.</summary>
		public const int MaxFailuresPerAccount = 20;
		public static readonly TimeSpan AccountFailWindow = TimeSpan.FromMinutes(15);
		public static readonly TimeSpan RegistrationWindow = TimeSpan.FromHours(1);
		/// <summary>The longest chat message, server message or room name passed on to others.</summary>
		public const int MaxMessageLength = 500;
		/// <summary>Chat (and in-game event) messages one player may send in MessageWindow.</summary>
		public const int MaxMessagesPerWindow = 8;
		public static readonly TimeSpan MessageWindow = TimeSpan.FromSeconds(10);
		/// <summary>The most bots one game can have.</summary>
		public const int MaxBotsPerGame = 16;
		/// <summary>The most pilots (not counting spectators or bots) one death match or team death can have.</summary>
		public const int MaxPilotsPerGame = 16;

		private static readonly object sync = new object();
		private static readonly Dictionary<string, int> pendingByAddress = new Dictionary<string, int>();
		private static int pendingTotal;
		private static readonly Dictionary<string, List<DateTime>> failuresByAddress = new Dictionary<string, List<DateTime>>();
		private static readonly Dictionary<string, List<DateTime>> failuresByAccount = new Dictionary<string, List<DateTime>>(StringComparer.OrdinalIgnoreCase);
		/// <summary>Addresses each call sign has logged on from with its password since the server started.</summary>
		private static readonly Dictionary<string, HashSet<string>> knownAddresses = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
		private static readonly Dictionary<string, List<DateTime>> registrationsByAddress = new Dictionary<string, List<DateTime>>();

		/// <summary>Most connections (logging on or playing) from one address. 0 = no limit.</summary>
		public static int MaxPerAddress = 8;
		/// <summary>Most players on the server at once. 0 = no limit.</summary>
		public static int MaxPlayers = 100;
		/// <summary>New accounts one address may register per hour. 0 = no limit.</summary>
		public static int MaxRegistrationsPerHour = 5;

		/// <summary>
		/// Called when a connection arrives. Returns false (and counts nothing) if it should be closed straight away:
		/// too many connections are logging on, or this address already has too many open.
		/// </summary>
		public static bool TryStartLogin(string address, int onlineFromAddress)
		{
			address = address ?? "";
			lock (sync)
			{
				if (pendingTotal >= MaxPendingLogins)
					return false;
				int pending;
				pendingByAddress.TryGetValue(address, out pending);
				if (MaxPerAddress > 0 && pending + onlineFromAddress >= MaxPerAddress)
					return false;
				pendingByAddress[address] = pending + 1;
				pendingTotal++;
				return true;
			}
		}

		private static readonly Dictionary<string, (DateTime logged, int count)> turnedAway = new Dictionary<string, (DateTime, int)>();
		/// <summary>How often "turned away" is logged for one address; the ones in between are counted into the next line.</summary>
		public static readonly TimeSpan TurnedAwayLogEvery = TimeSpan.FromMinutes(1);

		/// <summary>
		/// Counts a connection turned away from this address. Returns how many to log now (this one plus any since the
		/// last line), or 0 to stay quiet, so a flood from one address is one log line a minute.
		/// </summary>
		public static int CountTurnedAway(string address)
		{
			address = address ?? "";
			DateTime now = DateTime.UtcNow;
			lock (sync)
			{
				if (turnedAway.Count > 1000)
					turnedAway.Clear();
				(DateTime logged, int count) entry;
				if (turnedAway.TryGetValue(address, out entry) && now - entry.logged < TurnedAwayLogEvery)
				{
					turnedAway[address] = (entry.logged, entry.count + 1);
					return 0;
				}
				int pending = turnedAway.ContainsKey(address) ? entry.count : 0;
				turnedAway[address] = (now, 0);
				return pending + 1;
			}
		}

		/// <summary>Called once for every TryStartLogin that returned true, when the login has finished either way.</summary>
		public static void EndLogin(string address)
		{
			address = address ?? "";
			lock (sync)
			{
				int pending;
				if (pendingByAddress.TryGetValue(address, out pending))
				{
					if (pending <= 1)
						pendingByAddress.Remove(address);
					else
						pendingByAddress[address] = pending - 1;
				}
				if (pendingTotal > 0)
					pendingTotal--;
			}
		}

		/// <summary>
		/// Returns why this address may not try a password for this call sign right now, or null if it may.
		/// </summary>
		/// <param name="shown">The call sign to say, if it isn't the account's current one.</param>
		public static string CheckPasswordAllowed(string name, string address, string shown = null)
		{
			address = address ?? "";
			DateTime now = DateTime.UtcNow;
			lock (sync)
			{
				if (recent(failuresByAddress, address, now - FailWindow) >= MaxFailuresPerAddress)
					return "Too many wrong passwords. Wait a minute, then try again.";
				if (recent(failuresByAccount, name, now - AccountFailWindow) >= MaxFailuresPerAccount)
				{
					HashSet<string> known;
					if (!knownAddresses.TryGetValue(name, out known) || !known.Contains(address))
						return "Someone has tried too many wrong passwords for " + (shown ?? name) + ", so it is locked for a few minutes. Try again later.";
				}
				return null;
			}
		}

		public static void PasswordFailed(string name, string address)
		{
			DateTime now = DateTime.UtcNow;
			lock (sync)
			{
				add(failuresByAddress, address ?? "", now);
				add(failuresByAccount, name, now);
			}
		}

		public static void PasswordAccepted(string name, string address)
		{
			lock (sync)
			{
				HashSet<string> known;
				if (!knownAddresses.TryGetValue(name, out known))
					knownAddresses[name] = known = new HashSet<string>();
				known.Add(address ?? "");
			}
		}

		/// <summary>Returns why this address can't register another account now, or null if it can.</summary>
		public static string CheckRegistrationAllowed(string address)
		{
			if (MaxRegistrationsPerHour <= 0)
				return null;
			lock (sync)
			{
				if (recent(registrationsByAddress, address ?? "", DateTime.UtcNow - RegistrationWindow) >= MaxRegistrationsPerHour)
					return "Too many new call signs have been registered from your address. Try again in an hour, or log on with one you already have.";
				return null;
			}
		}

		public static void Registered(string address)
		{
			lock (sync)
				add(registrationsByAddress, address ?? "", DateTime.UtcNow);
		}

		/// <summary>
		/// Counts a message from a player. Returns false if they have sent too many recently, so it should be dropped.
		/// </summary>
		public static bool AllowMessage(Player p)
		{
			DateTime now = DateTime.UtcNow;
			lock (p.messageTimes)
			{
				while (p.messageTimes.Count > 0 && p.messageTimes.Peek() < now - MessageWindow)
					p.messageTimes.Dequeue();
				if (p.messageTimes.Count >= MaxMessagesPerWindow)
					return false;
				p.messageTimes.Enqueue(now);
				return true;
			}
		}

		/// <summary>Cuts text to MaxMessageLength and turns line breaks and other control characters into spaces.</summary>
		public static string Clean(string text)
		{
			if (text == null)
				return "";
			if (text.Length > MaxMessageLength)
				text = text.Substring(0, MaxMessageLength);
			if (text.Any(Char.IsControl))
				text = new string(text.Select(c => Char.IsControl(c) ? ' ' : c).ToArray());
			return text;
		}

		/// <summary>Forgets everything (for tests).</summary>
		public static void Reset()
		{
			lock (sync)
			{
				pendingByAddress.Clear();
				pendingTotal = 0;
				failuresByAddress.Clear();
				failuresByAccount.Clear();
				knownAddresses.Clear();
				registrationsByAddress.Clear();
			}
		}

		private static int recent(Dictionary<string, List<DateTime>> table, string key, DateTime since)
		{
			List<DateTime> times;
			if (!table.TryGetValue(key, out times))
				return 0;
			times.RemoveAll(t => t < since);
			if (times.Count == 0)
				table.Remove(key);
			return times.Count;
		}

		private static void add(Dictionary<string, List<DateTime>> table, string key, DateTime when)
		{
			List<DateTime> times;
			if (!table.TryGetValue(key, out times))
				table[key] = times = new List<DateTime>();
			times.Add(when);
			// Old entries are pruned when checked; keep the lists from growing without bound in between.
			if (times.Count > 200)
				times.RemoveRange(0, times.Count - 200);
			if (table.Count > 5000)
			{
				DateTime since = when - RegistrationWindow; // The longest window kept.
				foreach (string k in table.Keys.ToList())
					recent(table, k, since);
			}
		}
	}
}
