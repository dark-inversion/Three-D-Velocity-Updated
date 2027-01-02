/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*
* Changes (2026): New file. Admin commands typed into the server window (players, kick, ban, unban, announce,
* reset passwords, make and remove admins, restart), the same things admins can do in the game with F3.
* Changes (2026): motd shows, sets or clears the message of the day. rooms, addroom and removeroom manage chat rooms.
* Changes (2026, online racing): tracks, addtrack and removetrack.
* Changes (2026, co-op strike): missions, addmission and removemission.
* Changes (2026): version says which release of the server this is.
* Changes (2026): accounts lists every registered account; deleteaccount deletes one (asks to confirm).
*/
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace TDVServer
{
	/// <summary>
	/// Commands typed into the server window. Each returns the lines to print. Call signs may contain spaces, so a
	/// command that takes a name followed by more text uses the longest run of words that names a player.
	/// </summary>
	public static class ConsoleCommands
	{
		private const string By = "the server console";

		public const string Help =
@"Commands (names can be any case):
  players                      Who is on, and where.
  suspects                     What the anti-cheat has noticed since the server started.
  kick <name> [reason]         Disconnect a player.
  ban <name> [minutes] [reason]  Ban a call sign, and the address it's on if they're on now.
                               No minutes, or 0, means forever.
  bans                         List bans with their numbers.
  unban <number or name>       Lift a ban.
  announce <text>              Send an announcement to everyone.
  motd                         Say the message of the day.
  motd <text>                  Set the message of the day. Players get it when they log on.
  motd clear                   Remove the message of the day.
  rooms                        List the chat rooms with their numbers.
  addroom <name>               Add a permanent chat room. Saved, so it lasts after restarts.
  addroom <name> password <pw> Add a permanent chat room that needs a password.
  removeroom <number or name>  Remove a chat room (permanent or made by a player). Anyone in it goes back to the lobby.
  tracks                       List the race tracks for online races, and any track files that can't be read.
  addtrack <file>              Add a race track from a .track text file (copying .track files into the
                               tracks folder of the data directory works too).
  removetrack <name>           Remove a track an admin added. Built-in tracks stay.
  missions                     List the strike missions for co-op strikes, and any mission files that can't be read.
  addmission <file>            Add a strike mission from a .tdvm text file (copying .tdvm files into the
                               missions folder of the data directory works too).
  removemission <name>         Remove a mission an admin added. Built-in missions stay.
  accounts                     List every registered account.
  deleteaccount <name>         Delete an account and its stats for good (asks you to confirm).
  resetpassword <name>         Give a player a one-time code to log on with, then they pick a password.
  admins                       List admins.
  makeadmin <name>             Make a registered player an admin. Saved, so it lasts after restarts.
  removeadmin <name>           Take away admin.
  restart <minutes>            Restart after a countdown (0 cancels). Needs the system service to start it again.
  options                      Change how long a half-sent packet may take (not an idle timeout).
  shutdown                     Shut down after a five minute warning.
  exit                         Shut down now.
  version                      Which release of the server this is.
  help                         This list.";

		/// <summary>
		/// Runs one admin command. Returns null if the command isn't one of these (the caller handles
		/// options, shutdown and exit).
		/// </summary>
		public static List<string> Run(string line)
		{
			line = (line ?? "").Trim();
			int space = line.IndexOf(' ');
			string command = (space < 0 ? line : line.Substring(0, space)).ToLowerInvariant();
			string rest = space < 0 ? "" : line.Substring(space + 1).Trim();
			switch (command)
			{
				case "help":
				case "?":
					return new List<string> { Help };
				case "version":
					return lines(Server.VersionText);
				case "players":
				case "who":
					return players();
				case "suspects":
				case "cheats":
					return Suspects.Describe();
				case "kick":
					return kick(rest);
				case "ban":
					return ban(rest);
				case "bans":
					return bans();
				case "unban":
					return unban(rest);
				case "announce":
					if (rest.Length == 0)
						return lines("Type the announcement after the word announce.");
					Server.announce("Announcement from the server: " + rest);
					return lines("Announcement sent.");
				case "motd":
				case "message":
					return motd(rest);
				case "rooms":
					return rooms();
				case "addroom":
					return addRoom(rest);
				case "removeroom":
				case "deleteroom":
					return removeRoom(rest);
				case "tracks":
					return tracks();
				case "addtrack":
					return addTrack(rest);
				case "removetrack":
				case "deletetrack":
					return removeTrack(rest);
				case "missions":
					return missions();
				case "addmission":
					return addMission(rest);
				case "removemission":
				case "deletemission":
					return removeMission(rest);
				case "resetpassword":
					return resetPassword(rest);
				case "accounts":
					return accounts();
				case "deleteaccount":
					return deleteAccount(rest);
				case "admins":
					return admins();
				case "makeadmin":
				case "admin":
					return setAdmin(rest, true);
				case "removeadmin":
				case "unadmin":
					return setAdmin(rest, false);
				case "restart":
					{
						int minutes;
						if (!Int32.TryParse(rest, NumberStyles.Integer, CultureInfo.InvariantCulture, out minutes) || minutes < 0)
							return lines("Type how many minutes until the restart, for example: restart 5. Use restart 0 to cancel.");
						return lines(Server.requestRestart(minutes, By));
					}
			}
			return null;
		}

		private static List<string> lines(params string[] text)
		{
			return text.ToList();
		}

		private static List<string> players()
		{
			List<Player> online = Server.onlinePlayers().OrderBy(p => p.name, StringComparer.OrdinalIgnoreCase).ToList();
			if (online.Count == 0)
				return lines("Nobody is on.");
			List<string> result = lines(Accounts.plural(online.Count, "player") + " on:");
			foreach (Player p in online)
				result.Add("  " + ServerCommands.describePlayer(p) + (p.ip != null ? ", from " + p.ip : ""));
			return result;
		}

		/// <summary>
		/// Splits "name words..." where the name may have spaces: the longest leading run of words for which
		/// exists(name) is true. Returns null if no run of words matches.
		/// </summary>
		public static string SplitName(string text, Func<string, bool> exists, out string remainder)
		{
			remainder = "";
			string[] words = text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
			for (int n = words.Length; n >= 1; n--)
			{
				string name = String.Join(" ", words, 0, n);
				if (exists(name))
				{
					remainder = String.Join(" ", words, n, words.Length - n);
					return name;
				}
			}
			return null;
		}

		private static List<string> kick(string rest)
		{
			string reason;
			string name = SplitName(rest, n => Server.findOnlineByName(n) != null, out reason);
			if (name == null)
				return lines(rest.Length == 0 ? "Type the call sign to kick, for example: kick Maverick being rude." : "Nobody called " + rest + " is on.");
			Player target = Server.findOnlineByName(name);
			target.kick("You have been kicked from the server" + (reason.Length == 0 ? "." : ". Reason: " + reason));
			Server.output(LoggingLevels.info, "The server console kicked " + target.name + (reason.Length == 0 ? "" : ": " + reason));
			return lines(target.name + " has been kicked.");
		}

		private static List<string> ban(string rest)
		{
			if (rest.Length == 0)
				return lines("Type the call sign to ban, then minutes and a reason if you like, for example: ban Maverick 60 cheating.");
			string after;
			string name = SplitName(rest, n => Server.findOnlineByName(n) != null || Accounts.Find(n) != null, out after);
			if (name == null)
			{
				// Not on and not registered: still allow banning the call sign, as typed up to any number.
				string[] words = rest.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
				int n = 0;
				int ignored;
				while (n < words.Length && !Int32.TryParse(words[n], out ignored))
					n++;
				if (n == 0)
					return lines("Type the call sign before the minutes.");
				name = String.Join(" ", words, 0, n);
				after = String.Join(" ", words, n, words.Length - n);
			}
			int minutes = 0;
			string reason = after;
			int space = after.IndexOf(' ');
			string first = space < 0 ? after : after.Substring(0, space);
			if (first.Length > 0 && Int32.TryParse(first, NumberStyles.Integer, CultureInfo.InvariantCulture, out minutes))
				reason = space < 0 ? "" : after.Substring(space + 1).Trim();
			else
				minutes = 0;
			Player target = Server.findOnlineByName(name);
			string banName = target != null ? target.name : (Accounts.Find(name)?.Name ?? name);
			BanRecord record = Accounts.Ban(banName, target?.ip, minutes, reason, By);
			Accounts.Save();
			string length = minutes > 0 ? " for " + Accounts.describeDuration(minutes * 60L) : " permanently";
			if (target != null)
				target.kick("You have been banned from the server" + (minutes > 0 ? length : "") + (record.Reason == null ? "." : ". Reason: " + record.Reason));
			Server.output(LoggingLevels.info, "The server console banned " + banName + (target?.ip != null ? " (" + target.ip + ")" : "") + length + (record.Reason == null ? "" : ": " + record.Reason));
			return lines(banName + " has been banned" + length + (target != null ? " and disconnected." : "."));
		}

		private static List<string> bans()
		{
			List<KeyValuePair<string, string>> list = Accounts.ListBans();
			if (list.Count == 0)
				return lines("Nobody is banned.");
			List<string> result = new List<string>();
			for (int i = 0; i < list.Count; i++)
				result.Add("  " + (i + 1) + ": " + list[i].Value);
			result.Add("Use unban and the number, or unban and the call sign.");
			return result;
		}

		private static List<string> unban(string rest)
		{
			if (rest.Length == 0)
				return lines("Type the ban's number from the bans list, or the banned call sign.");
			List<KeyValuePair<string, string>> list = Accounts.ListBans();
			string id = null;
			int number;
			if (Int32.TryParse(rest, NumberStyles.Integer, CultureInfo.InvariantCulture, out number) && number >= 1 && number <= list.Count)
				id = list[number - 1].Key;
			else
				id = Accounts.FindBanIdByName(rest);
			BanRecord ban = id == null ? null : Accounts.Unban(id);
			if (ban == null)
				return lines("No ban matches " + rest + ". Type bans to see them.");
			Accounts.Save();
			Server.output(LoggingLevels.info, "The server console lifted the ban on " + Accounts.describeBanTarget(ban));
			return lines("The ban on " + Accounts.describeBanTarget(ban) + " is lifted.");
		}

		private static List<string> motd(string rest)
		{
			if (rest.Length == 0)
			{
				string current = Server.messageOfTheDay;
				return String.IsNullOrEmpty(current)
					? lines("There is no message of the day. Type motd and the text to set one.")
					: lines("The message of the day is: " + current, "Type motd and new text to change it, or motd clear to remove it.");
			}
			string lower = rest.ToLowerInvariant();
			if (lower == "clear" || lower == "none" || lower == "off")
			{
				Server.setMessageOfTheDayFromAdmin("", By);
				return lines("The message of the day is removed.");
			}
			Server.setMessageOfTheDayFromAdmin(rest, By);
			return lines("The message of the day is set. Players get it when they log on.");
		}

		private static List<string> tracks()
		{
			List<string> problems = new List<string>();
			List<ServerTracks.Entry> all = ServerTracks.All(problems);
			List<string> result = lines(Accounts.plural(all.Count, "race track") + " (added tracks are in " + System.IO.Path.Combine(Accounts.DataDir, "tracks") + "):");
			foreach (ServerTracks.Entry e in all)
				result.Add("  " + e.track.summary() + (e.builtIn ? ", built in" : ", added"));
			foreach (string problem in problems)
				result.Add("  Can't be read, left out: " + problem);
			return result;
		}

		private static List<string> addTrack(string file)
		{
			file = file.Trim().Trim('"');
			if (file.Length == 0)
				return lines("Type the track file's path, for example: addtrack /home/me/My Track.track");
			string text;
			try
			{
				if (new System.IO.FileInfo(file).Length > ServerTracks.MaxTrackText)
					return lines("That file is too big to be a track.");
				text = System.IO.File.ReadAllText(file);
			}
			catch (Exception e) when (e is System.IO.IOException || e is UnauthorizedAccessException || e is ArgumentException || e is NotSupportedException)
			{
				return lines("Couldn't read " + file + ": " + e.Message);
			}
			TDV.TrackFile added;
			string problem = ServerTracks.Add(text, out added);
			if (problem != null)
				return lines(problem);
			Server.output(LoggingLevels.info, "Race track " + added.name + " added by " + By + ".");
			return lines("Added " + added.summary() + ". It is in the track list for new races now.");
		}

		private static List<string> removeTrack(string name)
		{
			if (name.Trim().Length == 0)
				return lines("Type the track's name, for example: removetrack My Track");
			string problem = ServerTracks.Remove(name.Trim());
			return lines(problem ?? "Removed " + name.Trim() + ".");
		}

		private static List<string> missions()
		{
			List<string> problems = new List<string>();
			List<ServerMissions.Entry> all = ServerMissions.All(problems);
			List<string> result = lines(Accounts.plural(all.Count, "strike mission") + " (added missions are in " + System.IO.Path.Combine(Accounts.DataDir, "missions") + "):");
			foreach (ServerMissions.Entry e in all)
				result.Add("  " + (e.builtIn ? "(built in) " : "(added) ") + ServerMissions.Describe(e));
			foreach (string problem in problems)
				result.Add("  Can't be read, left out: " + problem);
			return result;
		}

		private static List<string> addMission(string file)
		{
			file = file.Trim().Trim('"');
			if (file.Length == 0)
				return lines("Type the mission file's path, for example: addmission /home/me/my-mission.tdvm");
			string text;
			try
			{
				if (new System.IO.FileInfo(file).Length > ServerMissions.MaxMissionText)
					return lines("That file is too big to be a mission.");
				text = System.IO.File.ReadAllText(file);
			}
			catch (Exception e) when (e is System.IO.IOException || e is UnauthorizedAccessException || e is ArgumentException || e is NotSupportedException)
			{
				return lines("Couldn't read " + file + ": " + e.Message);
			}
			TDV.StrikeMissionSpec added;
			string problem = ServerMissions.Add(text, out added);
			if (problem != null)
				return lines(problem);
			Server.output(LoggingLevels.info, "Strike mission " + added.name + " added by " + By + ".");
			return lines("Added " + added.name + ". It is in the mission list for new co-op strikes now.");
		}

		private static List<string> removeMission(string name)
		{
			if (name.Trim().Length == 0)
				return lines("Type the mission's name, for example: removemission My Mission");
			string problem = ServerMissions.Remove(name.Trim());
			return lines(problem ?? "Removed " + name.Trim() + ".");
		}

		private static List<string> rooms()
		{
			List<KeyValuePair<string, string>> list = Server.withLobby(Server.listRooms, null);
			if (list == null)
				return lines(ServerCommands.LobbyBusy);
			if (list.Count == 0)
				return lines("There are no chat rooms. Use addroom and a name to add one.");
			List<string> result = new List<string>();
			for (int i = 0; i < list.Count; i++)
				result.Add("  " + (i + 1) + ": " + list[i].Value);
			result.Add("Use removeroom and the number, or removeroom and the name.");
			return result;
		}

		private static List<string> addRoom(string rest)
		{
			if (rest.Length == 0)
				return lines("Type the room's name, for example: addroom Pilots Lounge. Add password and a password to lock it: addroom Pilots Lounge password secret.");
			string name = rest, password = null;
			int at = rest.LastIndexOf(" password ", StringComparison.OrdinalIgnoreCase);
			if (at > 0)
			{
				name = rest.Substring(0, at).Trim();
				password = rest.Substring(at + " password ".Length).Trim();
				if (password.Length == 0)
					return lines("Type the password after the word password.");
			}
			bool added = false;
			return lines(Server.withLobby(() => Server.addPermanentRoom(name, password, By, out added), ServerCommands.LobbyBusy));
		}

		private static List<string> removeRoom(string rest)
		{
			if (rest.Length == 0)
				return lines("Type the room's number from the rooms list, or its name.");
			bool removed = false;
			string message = Server.withLobby(() =>
			{
				List<KeyValuePair<string, string>> list = Server.listRooms();
				string id = null;
				int number;
				if (Int32.TryParse(rest, NumberStyles.Integer, CultureInfo.InvariantCulture, out number) && number >= 1 && number <= list.Count)
					id = list[number - 1].Key;
				else
				{
					// Descriptions start with the room's name and a comma.
					List<KeyValuePair<string, string>> named = list.Where(r => r.Value.StartsWith(rest + ",", StringComparison.OrdinalIgnoreCase)).ToList();
					if (named.Count > 1)
						return "More than one room is called " + rest + ". Type rooms, then removeroom and the number.";
					if (named.Count == 1)
						id = named[0].Key;
				}
				if (id == null)
					return "No room matches " + rest + ". Type rooms to see them.";
				return Server.removeRoom(id, By, out removed);
			}, ServerCommands.LobbyBusy);
			return lines(message);
		}

		private static List<string> resetPassword(string rest)
		{
			if (rest.Length == 0)
				return lines("Type the call sign, for example: resetpassword Maverick.");
			string code;
			string name = Accounts.ResetPassword(rest, out code);
			if (name == null)
				return lines("There is no registered player called " + rest + ".");
			Accounts.Save();
			Server.output(LoggingLevels.info, "The server console reset the password for " + name);
			return lines("The password for " + name + " is reset. Their one-time code is " + code
				+ ". Give it to them privately; they log on with it and then choose their own password.");
		}

		private static List<string> accounts()
		{
			List<string> list = Accounts.DescribeAccounts();
			if (list.Count == 0)
				return lines("Nobody has registered yet.");
			List<string> result = lines(Accounts.plural(list.Count, "registered account") + ":");
			result.AddRange(list.Select(l => "  " + l));
			return result;
		}

		private static List<string> deleteAccount(string rest)
		{
			if (rest.Length == 0)
				return lines("Type the call sign, for example: deleteaccount Maverick.");
			string after;
			string name = SplitName(rest, n => Accounts.Find(n) != null, out after);
			if (name == null)
				return lines("There is no registered player called " + rest + ". Type accounts to see them.");
			string saved = Accounts.Find(name).Name;
			if (!after.Equals("yes", StringComparison.OrdinalIgnoreCase))
				return lines("This deletes " + saved + "'s account, password and stats for good, and anyone can register the call sign again."
					+ " To go ahead, type: deleteaccount " + saved + " yes");
			Player online = Server.findOnlineByName(saved);
			if (online != null)
				online.kick("Your account on this server has been deleted.");
			if (Accounts.DeleteAccount(saved) == null)
				return lines("There is no registered player called " + saved + ".");
			Server.output(LoggingLevels.info, "The server console deleted the account " + saved);
			return lines(saved + "'s account is deleted" + (online != null ? ", and they were disconnected." : "."));
		}

		private static List<string> admins()
		{
			List<string> names = Accounts.AdminNames();
			if (names.Count == 0)
				return lines("There are no admins. Use makeadmin and a registered call sign.");
			return lines("Admins: " + String.Join(", ", names) + ".");
		}

		private static List<string> setAdmin(string rest, bool admin)
		{
			if (rest.Length == 0)
				return lines("Type the call sign, for example: " + (admin ? "makeadmin" : "removeadmin") + " Maverick.");
			string message;
			string name = Accounts.SetAdmin(rest, admin, out message);
			if (name != null)
			{
				Server.output(LoggingLevels.info, "The server console " + (admin ? "made " + name + " an admin." : "removed admin from " + name + "."));
				Player online = Server.findOnlineByName(name);
				if (online != null)
					online.admin = admin;
			}
			return lines(message);
		}
	}
}
