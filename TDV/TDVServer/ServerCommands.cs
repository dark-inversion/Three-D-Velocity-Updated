/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*
* Changes (2026): New file. Stats, leaderboard and admin commands, answered the same way in the lobby and in games.
* Changes (2026): admins can list, add (permanent) and remove chat rooms.
* Changes (2026, online racing): cmd_raceTracks, and admins add and remove race tracks (cmd_addRaceTrack, cmd_removeRaceTrack).
* Changes (2026, co-op strike): cmd_strikeMissions, and admins add and remove strike missions (cmd_addStrikeMission, cmd_removeStrikeMission).
* Changes (2026): admins can list registered accounts and delete one (not their own or another admin's).
* Changes (2026, mutes): cmd_playerIds says which account each player is on.
*/
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace TDVServer
{
	/// <summary>
	/// What an admin asks for with cmd_admin. Every answer is: bool success, string message to speak,
	/// short count, then count pairs of strings (id, description). Only the list actions fill in pairs.
	/// </summary>
	public enum AdminAction : byte
	{
		listPlayers = 0,   // -> pairs of (server tag, description)
		kick = 1,          // string server tag, string reason
		ban = 2,           // string server tag, int minutes (0 = forever), string reason
		listBans = 3,      // -> pairs of (ban id, description)
		unban = 4,         // string ban id
		announce = 5,      // string message
		setMessageOfTheDay = 6, // string message ("" clears it)
		restart = 7,       // int minutes of warning, 0 cancels a restart in progress
		resetPassword = 8, // string call sign
		listRooms = 9,     // -> pairs of (room id, description)
		addRoom = 10,      // string name, string password ("" for an open room)
		removeRoom = 11,   // string room id
		listAccounts = 12, // -> pairs of (call sign, description)
		deleteAccount = 13 // string call sign
	}

	/// <summary>
	/// Commands that work the same in the lobby and in a game. They may run on the lobby thread or on any game's
	/// thread, so they only touch thread-safe state: Accounts (its own lock), the online-player registry and the
	/// requesting player's own connection. Anything else is queued for the lobby thread.
	/// </summary>
	public static class ServerCommands
	{
		public const string LobbyBusy = "The server is busy. Try again in a moment.";

		/// <summary>
		/// Handles the command if it is one of these shared commands.
		/// </summary>
		/// <returns>True if the command was handled (and its arguments read).</returns>
		public static bool TryHandle(byte command, BinaryReader args, Player p)
		{
			switch (command)
			{
				case CSCommon.cmd_requestAdmin:
					CSCommon.sendResponse(p.client, p.admin);
					return true;

				case CSCommon.cmd_getLeaderboards:
					using (BinaryWriter w = new BinaryWriter(new MemoryStream()))
					{
						string[] titles = Accounts.LeaderboardTitles();
						w.Write((short)titles.Length);
						foreach (string t in titles)
							w.Write(t);
						CSCommon.sendResponse(p.client, w);
					}
					return true;

				case CSCommon.cmd_getLeaderboard:
					{
						int index = args.ReadByte();
						string title;
						List<string> lines = Accounts.Leaderboard(index, p.record, out title);
						sendLines(p, title, lines);
						return true;
					}

				case CSCommon.cmd_getPlayerStats:
					{
						string name = args.ReadString().Trim();
						PlayerRecord who = name.Length == 0 ? p.record : Accounts.Find(name);
						if (who == null)
						{
							Player online = Server.findOnlineByName(name);
							if (online != null)
								who = online.record; // A guest who is on now.
						}
						if (who == null)
							sendLines(p, "Stats", new List<string> { "Nobody called " + name + " has played on this server." });
						else
							sendLines(p, "Stats for " + who.Name, Accounts.DescribeStats(who));
						return true;
					}

				case CSCommon.cmd_admin:
					handleAdmin(args, p);
					return true;

				case CSCommon.cmd_raceTracks:
					Server.sendRaceTrackList(p.client);
					return true;

				case CSCommon.cmd_addRaceTrack:
				case CSCommon.cmd_removeRaceTrack:
					{
						// Admins add a track from their game, or remove one an admin added. -> bool done, string message
						string argument = args.ReadString();
						bool done = false;
						string message;
						if (!p.admin)
							message = "Only admins can change the race tracks.";
						else if (command == CSCommon.cmd_addRaceTrack)
						{
							TDV.TrackFile added;
							message = ServerTracks.Add(argument, out added);
							done = message == null;
							if (done)
							{
								message = "Added " + added.name + ". It is in the track list for new races now.";
								Server.output(LoggingLevels.info, "Race track " + added.name + " added by " + p.name + ".");
							}
						}
						else
						{
							message = ServerTracks.Remove(argument);
							done = message == null;
							if (done)
							{
								message = "Removed " + argument + ".";
								Server.output(LoggingLevels.info, "Race track " + argument + " removed by " + p.name + ".");
							}
						}
						using (BinaryWriter w = new BinaryWriter(new MemoryStream()))
						{
							w.Write(done);
							w.Write(message);
							CSCommon.sendResponse(p.client, w);
						}
						return true;
					}

				case CSCommon.cmd_strikeMissions:
					Server.sendStrikeMissionList(p.client);
					return true;

				case CSCommon.cmd_addStrikeMission:
				case CSCommon.cmd_removeStrikeMission:
					{
						// Admins add a mission from their game, or remove one an admin added. -> bool done, string message
						string argument = args.ReadString();
						bool done = false;
						string message;
						if (!p.admin)
							message = "Only admins can change the strike missions.";
						else if (command == CSCommon.cmd_addStrikeMission)
						{
							TDV.StrikeMissionSpec added;
							message = ServerMissions.Add(argument, out added);
							done = message == null;
							if (done)
							{
								message = "Added " + added.name + ". It is in the mission list for new co-op strikes now.";
								Server.output(LoggingLevels.info, "Strike mission " + added.name + " added by " + p.name + ".");
							}
						}
						else
						{
							message = ServerMissions.Remove(argument);
							done = message == null;
							if (done)
							{
								message = "Removed " + argument + ".";
								Server.output(LoggingLevels.info, "Strike mission " + argument + " removed by " + p.name + ".");
							}
						}
						using (BinaryWriter w = new BinaryWriter(new MemoryStream()))
						{
							w.Write(done);
							w.Write(message);
							CSCommon.sendResponse(p.client, w);
						}
						return true;
					}

				case CSCommon.cmd_changePassword:
					{
						// -> bool changed, string message to speak
						string current = args.ReadString();
						string replacement = args.ReadString();
						string message;
						bool changed = Accounts.ChangePassword(p.record, p.ip, current, replacement, out message);
						if (changed)
							Server.output(LoggingLevels.info, p.name + " changed their password.");
						using (BinaryWriter w = new BinaryWriter(new MemoryStream()))
						{
							w.Write(changed);
							w.Write(message);
							CSCommon.sendResponse(p.client, w);
						}
						return true;
					}

				case CSCommon.cmd_changeCallSign:
					{
						// -> bool changed, string message to speak, string the call sign they have now
						string wanted = args.ReadString();
						string message;
						bool changed = Server.changeCallSign(p, wanted, out message);
						using (BinaryWriter w = new BinaryWriter(new MemoryStream()))
						{
							w.Write(changed);
							w.Write(message);
							w.Write(p.name);
							CSCommon.sendResponse(p.client, w);
						}
						return true;
					}

				case CSCommon.cmd_playerIds:
					{
						List<string> ids = readStrings(args);
						Server.sendPlayerIds(p, ids, readStrings(args));
						return true;
					}
			}
			return false;
		}

		/// <summary>Reads a short count, then that many strings.</summary>
		private static List<string> readStrings(BinaryReader args)
		{
			List<string> list = new List<string>();
			int count = args.ReadInt16();
			for (int i = 0; i < count; i++)
				list.Add(args.ReadString());
			return list;
		}

		private static void sendLines(Player p, string title, List<string> lines)
		{
			using (BinaryWriter w = new BinaryWriter(new MemoryStream()))
			{
				w.Write(title);
				w.Write((short)lines.Count);
				foreach (string line in lines)
					w.Write(line);
				CSCommon.sendResponse(p.client, w);
			}
		}

		private static void answer(Player p, bool success, string message, List<KeyValuePair<string, string>> pairs = null)
		{
			using (BinaryWriter w = new BinaryWriter(new MemoryStream()))
			{
				w.Write(success);
				w.Write(message ?? "");
				pairs = pairs ?? new List<KeyValuePair<string, string>>();
				w.Write((short)pairs.Count);
				foreach (KeyValuePair<string, string> pair in pairs)
				{
					w.Write(pair.Key);
					w.Write(pair.Value);
				}
				CSCommon.sendResponse(p.client, w);
			}
		}

		private static void handleAdmin(BinaryReader args, Player admin)
		{
			AdminAction action = (AdminAction)args.ReadByte();
			// Read every argument first, so a refused request still leaves the stream at the next command.
			string text = null, reason = null;
			int minutes = 0;
			switch (action)
			{
				case AdminAction.kick:
					text = args.ReadString();
					reason = args.ReadString();
					break;
				case AdminAction.ban:
					text = args.ReadString();
					minutes = args.ReadInt32();
					reason = args.ReadString();
					break;
				case AdminAction.unban:
				case AdminAction.announce:
				case AdminAction.setMessageOfTheDay:
				case AdminAction.resetPassword:
				case AdminAction.removeRoom:
				case AdminAction.deleteAccount:
					text = args.ReadString();
					break;
				case AdminAction.addRoom:
					text = args.ReadString();
					reason = args.ReadString(); // The password.
					break;
				case AdminAction.restart:
					minutes = args.ReadInt32();
					break;
			}
			if (!admin.admin)
			{
				answer(admin, false, "Only admins can do that.");
				return;
			}
			switch (action)
			{
				case AdminAction.listPlayers:
					answer(admin, true, "", Server.onlinePlayers()
						.OrderBy(o => o.name, StringComparer.OrdinalIgnoreCase)
						.Select(o => new KeyValuePair<string, string>(o.tag, describePlayer(o)))
						.ToList());
					break;

				case AdminAction.kick:
					{
						Player target = Server.findOnline(text);
						string refusal = checkTarget(admin, target);
						if (refusal != null)
						{
							answer(admin, false, refusal);
							break;
						}
						string message = "You have been kicked from the server by " + admin.name + (String.IsNullOrWhiteSpace(reason) ? "." : ". Reason: " + reason.Trim());
						target.kick(message);
						Server.output(LoggingLevels.info, admin.name + " kicked " + target.name + (String.IsNullOrWhiteSpace(reason) ? "" : ": " + reason));
						answer(admin, true, target.name + " has been kicked.");
						break;
					}

				case AdminAction.ban:
					{
						Player target = Server.findOnline(text);
						string refusal = checkTarget(admin, target);
						if (refusal != null)
						{
							answer(admin, false, refusal);
							break;
						}
						// Ban the call sign and the address it came from, so a new call sign doesn't get round it.
						BanRecord ban = Accounts.Ban(target.name, target.ip, minutes, reason, admin.name);
						Accounts.Save();
						string length = minutes > 0 ? " for " + Accounts.describeDuration(minutes * 60L) : "";
						target.kick("You have been banned from the server" + length + " by " + admin.name + (ban.Reason == null ? "." : ". Reason: " + ban.Reason));
						Server.output(LoggingLevels.info, admin.name + " banned " + target.name + " (" + target.ip + ")" + length + (ban.Reason == null ? "" : ": " + ban.Reason));
						answer(admin, true, target.name + " has been banned" + (minutes > 0 ? length : " permanently") + ".");
						break;
					}

				case AdminAction.listBans:
					List<KeyValuePair<string, string>> bans = Accounts.ListBans();
					answer(admin, true, bans.Count == 0 ? "Nobody is banned." : "", bans);
					break;

				case AdminAction.unban:
					{
						BanRecord ban = Accounts.Unban(text);
						if (ban == null)
						{
							answer(admin, false, "That ban has already ended.");
							break;
						}
						Accounts.Save();
						Server.output(LoggingLevels.info, admin.name + " lifted the ban on " + Accounts.describeBanTarget(ban));
						answer(admin, true, "The ban on " + Accounts.describeBanTarget(ban) + " is lifted.");
						break;
					}

				case AdminAction.announce:
					if (String.IsNullOrWhiteSpace(text))
					{
						answer(admin, false, "The announcement was empty.");
						break;
					}
					Server.announce("Announcement from " + admin.name + ": " + text.Trim());
					answer(admin, true, "Announcement sent.");
					break;

				case AdminAction.setMessageOfTheDay:
					Server.setMessageOfTheDayFromAdmin(text.Trim(), admin.name);
					answer(admin, true, text.Trim().Length == 0 ? "The message of the day is cleared." : "The message of the day is set.");
					break;

				case AdminAction.restart:
					answer(admin, true, Server.requestRestart(minutes, admin.name));
					break;

				case AdminAction.resetPassword:
					{
						PlayerRecord rec = Accounts.Find(text);
						if (rec == null)
						{
							answer(admin, false, "There is no registered player called " + text.Trim() + ".");
							break;
						}
						if (Accounts.IsAdmin(rec) && !String.Equals(rec.Name, admin.name, StringComparison.OrdinalIgnoreCase))
						{
							answer(admin, false, "You can't reset another admin's password.");
							break;
						}
						string code;
						string name = Accounts.ResetPassword(text, out code);
						Accounts.Save();
						Server.output(LoggingLevels.info, admin.name + " reset the password for " + name);
						answer(admin, true, "The password for " + name + " is reset. Their one-time code is " + Accounts.SpokenCode(code)
							+ ". Give it to them privately. They log on with it, then choose their own password.");
						break;
					}

				case AdminAction.listRooms:
					{
						List<KeyValuePair<string, string>> rooms = Server.withLobby(Server.listRooms, null);
						if (rooms == null)
							answer(admin, false, LobbyBusy);
						else
							answer(admin, true, rooms.Count == 0 ? "There are no chat rooms." : "", rooms);
						break;
					}

				case AdminAction.addRoom:
					{
						bool added = false;
						string message = Server.withLobby(() => Server.addPermanentRoom(text, reason, admin.name, out added), LobbyBusy);
						answer(admin, added, message);
						break;
					}

				case AdminAction.removeRoom:
					{
						bool removed = false;
						string message = Server.withLobby(() => Server.removeRoom(text, admin.name, out removed), LobbyBusy);
						answer(admin, removed, message);
						break;
					}

				case AdminAction.listAccounts:
					answer(admin, true, "", Accounts.ListAccounts());
					break;

				case AdminAction.deleteAccount:
					{
						PlayerRecord rec = Accounts.Find(text);
						if (rec == null)
						{
							answer(admin, false, "There is no registered player called " + text.Trim() + ".");
							break;
						}
						if (String.Equals(rec.Name, admin.name, StringComparison.OrdinalIgnoreCase))
						{
							answer(admin, false, "You can't delete your own account from the game.");
							break;
						}
						if (Accounts.IsAdmin(rec))
						{
							answer(admin, false, rec.Name + " is an admin. Only the server window can delete an admin's account.");
							break;
						}
						Player online = Server.findOnlineByName(rec.Name);
						if (online != null)
							online.kick("Your account on this server has been deleted by " + admin.name + ".");
						string deleted = Accounts.DeleteAccount(rec.Name);
						if (deleted == null)
						{
							answer(admin, false, "That account has already been deleted.");
							break;
						}
						Server.output(LoggingLevels.info, admin.name + " deleted the account " + deleted);
						answer(admin, true, deleted + "'s account is deleted" + (online != null ? ", and they were disconnected." : "."));
						break;
					}

				default:
					answer(admin, false, "This server doesn't know that admin command. It may need updating.");
					break;
			}
		}

		private static string checkTarget(Player admin, Player target)
		{
			if (target == null)
				return "That player has already left.";
			if (target == admin)
				return "You can't do that to yourself.";
			if (target.admin)
				return "You can't kick or ban another admin.";
			return null;
		}

		internal static string describePlayer(Player p)
		{
			string where = p.whereabouts;
			string kind = p.admin ? "admin" : (p.record != null && p.record.Guest ? "guest" : "registered");
			return p.name + ", " + kind + ", " + where;
		}
	}
}
