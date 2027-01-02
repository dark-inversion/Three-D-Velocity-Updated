/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*
* Changes (2026): New file. The permanent chat rooms, saved in rooms.json, which admins add and remove.
* They replace the rooms that were built into the server (including an "Admins" room whose password was public).
*/
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace TDVServer
{
	/// <summary>A permanent chat room as saved in rooms.json.</summary>
	public class RoomRecord
	{
		public string Name { get; set; }
		/// <summary>The room's password, or null for an open room.</summary>
		public string Password { get; set; }
	}

	/// <summary>
	/// The permanent chat rooms. Used only on the lobby thread (or with the lobby lock held).
	/// </summary>
	public static class SavedRooms
	{
		/// <summary>The rooms a new server starts with, as the original game had.</summary>
		private static readonly string[] defaults = { "Foo Bar", "For Your Kids" };
		private static readonly JsonSerializerOptions jsonOptions = new JsonSerializerOptions { WriteIndented = true };
		private static List<RoomRecord> rooms = new List<RoomRecord>();

		public static string RoomsPath { get { return Path.Combine(Accounts.DataDir, "rooms.json"); } }

		public static IReadOnlyList<RoomRecord> Rooms { get { return rooms; } }

		/// <summary>
		/// Reads rooms.json. If there is none yet, starts with the default rooms and saves them.
		/// </summary>
		/// <returns>A warning to log, or null.</returns>
		public static string Load()
		{
			string path = RoomsPath;
			if (!File.Exists(path) && !File.Exists(path + ".bak"))
			{
				rooms = defaults.Select(n => new RoomRecord { Name = n }).ToList();
				Save();
				return null;
			}
			try
			{
				rooms = Accounts.parseList<RoomRecord>(File.Exists(path) ? path : path + ".bak");
			}
			catch (Exception e) when (e is JsonException || e is IOException || e is NotSupportedException)
			{
				try
				{
					rooms = Accounts.parseList<RoomRecord>(path + ".bak");
				}
				catch (Exception)
				{
					rooms = new List<RoomRecord>();
					return "rooms.json is damaged (" + e.Message + "), so the server started with no permanent chat rooms. Fix or delete it.";
				}
				return "rooms.json is damaged (" + e.Message + "), so the previous save in rooms.json.bak was used.";
			}
			rooms.RemoveAll(r => String.IsNullOrWhiteSpace(r.Name));
			foreach (RoomRecord r in rooms)
			{
				r.Name = Limits.Clean(r.Name).Trim();
				if (r.Password != null && r.Password.Length == 0)
					r.Password = null;
			}
			return null;
		}

		public static RoomRecord Find(string name)
		{
			return rooms.FirstOrDefault(r => String.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase));
		}

		/// <summary>Adds a room and saves the list. Returns null, or why it couldn't be added.</summary>
		public static string Add(string name, string password)
		{
			if (Find(name) != null)
				return "There is already a permanent room called " + Find(name).Name + ".";
			rooms.Add(new RoomRecord { Name = name, Password = String.IsNullOrEmpty(password) ? null : password });
			Save();
			return null;
		}

		/// <summary>Removes a room from the saved list, if it is there.</summary>
		public static void Remove(string name)
		{
			if (rooms.RemoveAll(r => String.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase)) > 0)
				Save();
		}

		private static void Save()
		{
			try
			{
				Accounts.writeAtomically(RoomsPath, JsonSerializer.Serialize(rooms, jsonOptions));
			}
			catch (Exception e)
			{
				Server.output(LoggingLevels.error, "Could not save the chat rooms to " + RoomsPath + ": " + e.Message);
			}
		}
	}
}
