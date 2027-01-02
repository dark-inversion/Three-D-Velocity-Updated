/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Changes (2026): New file. The race tracks this server offers: the game's built-in tracks plus tracks admins add.
*/
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using TDV;

namespace TDVServer
{
	/// <summary>
	/// The race tracks for online races: the built-in tracks (compiled in, the same as the game's), then the tracks
	/// admins added, saved as .track text files in the "tracks" folder of the data directory. An admin can add one
	/// from the game (F3, Race tracks) or the server window (addtrack), or simply copy .track files into that folder.
	/// Thread-safe: games, the lobby and the console all use it.
	/// </summary>
	public static class ServerTracks
	{
		public sealed class Entry
		{
			public TrackFile track;
			public bool builtIn;
			public string file;
		}

		private static readonly object sync = new object();
		private static List<Entry> builtIns;

		/// <summary>The most tracks admins can add, so the track menu stays usable.</summary>
		public const int MaxAddedTracks = 200;
		/// <summary>The largest track file accepted, in characters.</summary>
		public const int MaxTrackText = 32 * 1024;

		/// <summary>Where added tracks are saved. Can be changed for the tests.</summary>
		public static string Folder = null;

		private static string folder { get { return Folder ?? Path.Combine(Accounts.DataDir, "tracks"); } }

		private static List<Entry> readBuiltIns()
		{
			List<Entry> list = new List<Entry>();
			Assembly a = typeof(ServerTracks).Assembly;
			foreach (string r in a.GetManifestResourceNames().Where(n => n.StartsWith("tracks/")).OrderBy(n => n, StringComparer.Ordinal))
			{
				using (Stream s = a.GetManifestResourceStream(r))
				using (StreamReader reader = new StreamReader(s, Encoding.UTF8))
				{
					try
					{
						list.Add(new Entry { track = TrackFile.parse(reader.ReadToEnd()), builtIn = true, file = r });
					}
					catch (FormatException e)
					{
						Server.output(LoggingLevels.error, "Built-in track " + r + " can't be read: " + e.Message);
					}
				}
			}
			return list;
		}

		/// <summary>Every track, built in first. Added tracks are read from their folder each time, so files copied in show up at once.</summary>
		public static List<Entry> All(List<string> problems = null)
		{
			lock (sync)
			{
				if (builtIns == null)
					builtIns = readBuiltIns();
				List<Entry> list = new List<Entry>(builtIns);
				if (!Directory.Exists(folder))
					return list;
				foreach (string f in Directory.GetFiles(folder, "*" + TrackFile.Extension).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
				{
					try
					{
						FileInfo info = new FileInfo(f);
						if (info.Length > MaxTrackText)
							throw new FormatException("The file is too big.");
						TrackFile t = TrackFile.parse(File.ReadAllText(f));
						if (list.Any(e => e.track.name.Equals(t.name, StringComparison.OrdinalIgnoreCase)))
							throw new FormatException("Another track is already called " + t.name + ".");
						list.Add(new Entry { track = t, file = f });
					}
					catch (Exception e) when (e is FormatException || e is IOException || e is UnauthorizedAccessException)
					{
						problems?.Add(Path.GetFileName(f) + ": " + e.Message);
					}
				}
				return list;
			}
		}

		/// <summary>The track with this name (any case), or null.</summary>
		public static Entry Find(string name)
		{
			return All().FirstOrDefault(e => e.track.name.Equals(name ?? "", StringComparison.OrdinalIgnoreCase));
		}

		/// <summary>
		/// Adds (or replaces) an admin's track. Returns null if it was added, or what is wrong.
		/// </summary>
		public static string Add(string text, out TrackFile added)
		{
			added = null;
			if (text == null || text.Length > MaxTrackText)
				return "That track is too big.";
			TrackFile t;
			try
			{
				t = TrackFile.parse(text);
			}
			catch (FormatException e)
			{
				return "That track can't be used: " + e.Message;
			}
			string fileName = TrackFile.fileNameFor(t.name);
			if (fileName == null)
				return "That track's name can't be used. Use letters, numbers and spaces.";
			lock (sync)
			{
				List<Entry> all = All();
				Entry same = all.FirstOrDefault(e => e.track.name.Equals(t.name, StringComparison.OrdinalIgnoreCase));
				if (same != null && same.builtIn)
					return "A built-in track is already called " + t.name + ". Rename yours first.";
				if (same == null && all.Count(e => !e.builtIn) >= MaxAddedTracks)
					return "The server already has " + MaxAddedTracks + " added tracks. Remove one first.";
				Directory.CreateDirectory(folder);
				string path = Path.Combine(folder, fileName + TrackFile.Extension);
				if (same != null && same.file != path && File.Exists(same.file))
					File.Delete(same.file);
				string tmp = path + ".tmp";
				File.WriteAllText(tmp, t.toText(), new UTF8Encoding(false));
				File.Move(tmp, path, true);
			}
			added = t;
			return null;
		}

		/// <summary>Removes an added track. Returns null if it was removed, or why not.</summary>
		public static string Remove(string name)
		{
			lock (sync)
			{
				Entry e = Find(name);
				if (e == null)
					return "There is no track called " + name + ".";
				if (e.builtIn)
					return e.track.name + " is built in, so it can't be removed.";
				File.Delete(e.file);
				return null;
			}
		}

		/// <summary>The track's text for the players in a race, with the race's laps written in.</summary>
		public static string TextForRace(TrackFile t, int laps)
		{
			TrackFile copy = t.clone();
			copy.laps = laps;
			return copy.toText();
		}
	}
}
