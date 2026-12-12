/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*
* Changes (2026): New file. Stats, leaderboard and admin commands, answered the same way in the lobby and in games.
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
		resetPassword = 8  // string call sign
	}

	/// <summary>
	/// Commands that work the same in the lobby and in a game. They may run on the lobby thread or on any game's
	/// thread, so they only touch thread-safe state: Accounts (its own lock), the online-player registry and the
	/// requesting player's own connection. Anything else is queued for the lobby thread.
	/// </summary>
	public static class ServerCommands
	{
		/// <summary>
		/// Handles the command if it is one of these shared commands.
		/// </summary>
		/// <returns>True if the command was handled (and its arguments read).</returns>
		public static bool TryHandle(byte command, BinaryReader args, Player p)
		{
			switch (command) {
				case CSCommon.cmd_requestAdmin:
					CSCommon.sendResponse(p.client, p.admin);
					return true;

				case CSCommon.cmd_getLeaderboards:
					using (BinaryWriter w = new BinaryWriter(new MemoryStream())) {
						string[] titles = Accounts.LeaderboardTitles();
						w.Write((short)titles.Length);
						foreach (string t in titles)
							w.Write(t);
						CSCommon.sendResponse(p.client, w);
					}
					return true;

				case CSCommon.cmd_getLeaderboard: {
						int index = args.ReadByte();
						string title;
						List<string> lines = Accounts.Leaderboard(index, p.record, out title);
						sendLines(p, title, lines);
						return true;
					}

				case CSCommon.cmd_getPlayerStats: {
						string name = args.ReadString().Trim();
						PlayerRecord who = name.Length == 0 ? p.record : Accounts.Find(name);
						if (who == null) {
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

				case CSCommon.cmd_changePassword: {
						// -> bool changed, string message to speak
						string current = args.ReadString();
						string replacement = args.ReadString();
						string message;
						bool changed = Accounts.ChangePassword(p.record, p.ip, current, replacement, out message);
						if (changed)
							Server.output(LoggingLevels.info, p.name + " changed their password.");
						using (BinaryWriter w = new BinaryWriter(new MemoryStream())) {
							w.Write(changed);
							w.Write(message);
							CSCommon.sendResponse(p.client, w);
						}
						return true;
					}
			}
			return false;
		}

		private static void sendLines(Player p, string title, List<string> lines)
		{
			using (BinaryWriter w = new BinaryWriter(new MemoryStream())) {
				w.Write(title);
				w.Write((short)lines.Count);
				foreach (string line in lines)
					w.Write(line);
				CSCommon.sendResponse(p.client, w);
			}
		}

		private static void answer(Player p, bool success, string message, List<KeyValuePair<string, string>> pairs = null)
		{
			using (BinaryWriter w = new BinaryWriter(new MemoryStream())) {
				w.Write(success);
				w.Write(message ?? "");
				pairs = pairs ?? new List<KeyValuePair<string, string>>();
				w.Write((short)pairs.Count);
				foreach (KeyValuePair<string, string> pair in pairs) {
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
			switch (action) {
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
					text = args.ReadString();
					break;
				case AdminAction.restart:
					minutes = args.ReadInt32();
					break;
			}
			if (!admin.admin) {
				answer(admin, false, "Only admins can do that.");
				return;
			}
			switch (action) {
				case AdminAction.listPlayers:
					answer(admin, true, "", Server.onlinePlayers()
						.OrderBy(o => o.name, StringComparer.OrdinalIgnoreCase)
						.Select(o => new KeyValuePair<string, string>(o.tag, describePlayer(o)))
						.ToList());
					break;

				case AdminAction.kick: {
						Player target = Server.findOnline(text);
						string refusal = checkTarget(admin, target);
						if (refusal != null) {
							answer(admin, false, refusal);
							break;
						}
						string message = "You have been kicked from the server by " + admin.name + (String.IsNullOrWhiteSpace(reason) ? "." : ". Reason: " + reason.Trim());
						target.kick(message);
						Server.output(LoggingLevels.info, admin.name + " kicked " + target.name + (String.IsNullOrWhiteSpace(reason) ? "" : ": " + reason));
						answer(admin, true, target.name + " has been kicked.");
						break;
					}

				case AdminAction.ban: {
						Player target = Server.findOnline(text);
						string refusal = checkTarget(admin, target);
						if (refusal != null) {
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

				case AdminAction.unban: {
						BanRecord ban = Accounts.Unban(text);
						if (ban == null) {
							answer(admin, false, "That ban has already ended.");
							break;
						}
						Accounts.Save();
						Server.output(LoggingLevels.info, admin.name + " lifted the ban on " + Accounts.describeBanTarget(ban));
						answer(admin, true, "The ban on " + Accounts.describeBanTarget(ban) + " is lifted.");
						break;
					}

				case AdminAction.announce:
					if (String.IsNullOrWhiteSpace(text)) {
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

				case AdminAction.resetPassword: {
						PlayerRecord rec = Accounts.Find(text);
						if (rec == null) {
							answer(admin, false, "There is no registered player called " + text.Trim() + ".");
							break;
						}
						if (Accounts.IsAdmin(rec) && !String.Equals(rec.Name, admin.name, StringComparison.OrdinalIgnoreCase)) {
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
			string where = p.location ?? "in the hangar";
			string kind = p.admin ? "admin" : (p.record != null && p.record.Guest ? "guest" : "registered");
			return p.name + ", " + kind + ", " + where;
		}
	}
}
