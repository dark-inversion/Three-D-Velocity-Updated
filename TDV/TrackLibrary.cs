/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Added in 2026: finds every race track the game can use.
*/
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;

namespace TDV
{
	/// <summary>
	/// Every race track the game knows, and where each one comes from:
	/// built in (plain text tracks compiled into the game, see the Tracks folder in the source),
	/// classic (the original tracks in the game's "tracks" folder),
	/// yours (tracks made with the track editor or written by hand, in "tracks" in the data folder),
	/// and server (tracks an online server sent).
	///
	/// A track is named by a reference string: "builtin:&lt;file&gt;", "user:&lt;file&gt;", "server:&lt;file&gt;", or a path
	/// for a classic track (as the game always used, such as tracks/track1.trk). Options.currentTrack holds one.
	/// The folders can be changed for the tests.
	/// </summary>
	public static partial class TrackLibrary
	{
		public enum Source { builtIn, classic, user, server }

		public class Entry
		{
			public String reference;
			public Source source;
			public String name;
			/// <summary>Null for an original binary track.</summary>
			public TrackFile file;
			public TrackFile.Segment[] segments;
			/// <summary>0 for the game's usual number.</summary>
			public int laps;

			public String summary()
			{
				if (file != null)
					return file.summary();
				float miles = 0;
				foreach (TrackFile.Segment s in segments)
					miles += s.miles;
				return name + ", classic, " + TrackFile.milesText(miles) + ", " + segments.Length + " sections";
			}

			public String sourceName()
			{
				switch (source)
				{
					case Source.builtIn: return "built in";
					case Source.classic: return "classic";
					case Source.user: return "yours";
					default: return "from the server";
				}
			}
		}

		private const String BuiltInPrefix = "builtin:", UserPrefix = "user:", ServerPrefix = "server:";

		/// <summary>The original tracks, relative to the game's folder (Common.trackDirectory).</summary>
		public static String classicFolder = "tracks";
		private static String m_userFolder, m_serverFolder;

		/// <summary>The game's data folder; filled in by TrackLibrary.Game.cs, which the tests leave out.</summary>
		static partial void gameDataFolder(ref String folder);

		private static String dataFolder()
		{
			String folder = null;
			gameDataFolder(ref folder);
			return folder ?? Path.GetTempPath();
		}

		/// <summary>Where the player's own tracks are saved: "tracks" in the data folder.</summary>
		public static String userFolder
		{
			get { return m_userFolder ?? Path.Combine(dataFolder(), "tracks"); }
			set { m_userFolder = value; }
		}

		/// <summary>Tracks the online server sent, kept apart from the player's own.</summary>
		public static String serverFolder
		{
			get { return m_serverFolder ?? Path.Combine(dataFolder(), "servertracks"); }
			set { m_serverFolder = value; }
		}

		/// <summary>The built-in tracks, as file name and text. Read from the game's own resources.</summary>
		public static Func<IEnumerable<KeyValuePair<String, String>>> builtInSource = readBuiltIns;

		private static IEnumerable<KeyValuePair<String, String>> readBuiltIns()
		{
			Assembly a = typeof(TrackLibrary).Assembly;
			List<String> names = new List<String>();
			foreach (String r in a.GetManifestResourceNames())
				if (r.StartsWith("tracks/") && r.EndsWith(TrackFile.Extension))
					names.Add(r);
			names.Sort(StringComparer.Ordinal);
			foreach (String r in names)
			{
				using (Stream s = a.GetManifestResourceStream(r))
				using (StreamReader reader = new StreamReader(s, Encoding.UTF8))
					yield return new KeyValuePair<String, String>(r.Substring("tracks/".Length), reader.ReadToEnd());
			}
		}

		/// <summary>
		/// All tracks: built in first (in file name order, which puts them easy to hard), then classic, then the
		/// player's own, then server tracks. A file that can't be read is left out, and its problem is added to
		/// <paramref name="problems"/> if given.
		/// </summary>
		public static List<Entry> all(List<String> problems = null)
		{
			List<Entry> list = new List<Entry>();
			foreach (Source s in new[] { Source.builtIn, Source.classic, Source.user, Source.server })
				list.AddRange(from(s, problems));
			return list;
		}

		public static List<Entry> from(Source source, List<String> problems = null)
		{
			List<Entry> list = new List<Entry>();
			if (source == Source.builtIn)
			{
				foreach (KeyValuePair<String, String> b in builtInSource())
				{
					try
					{
						list.Add(fromText(BuiltInPrefix + b.Key, Source.builtIn, b.Value));
					}
					catch (FormatException e)
					{
						problems?.Add(b.Key + ": " + e.Message);
					}
				}
				return list;
			}
			String folder = folderFor(source);
			if (!Directory.Exists(folder))
				return list;
			String[] files = Directory.GetFiles(folder);
			Array.Sort(files, StringComparer.OrdinalIgnoreCase);
			foreach (String f in files)
			{
				String ext = Path.GetExtension(f).ToLowerInvariant();
				if (ext != ".trk" && ext != TrackFile.Extension)
					continue;
				try
				{
					list.Add(load(referenceFor(source, f)));
				}
				catch (Exception e) when (e is IOException || e is FormatException || e is UnauthorizedAccessException || e is EndOfStreamException)
				{
					problems?.Add(Path.GetFileName(f) + ": " + e.Message);
				}
			}
			return list;
		}

		/// <summary>The original tracks only, as paths. The story campaign races on these, as it always did.</summary>
		public static String[] classicTracks()
		{
			if (!Directory.Exists(classicFolder))
				return new String[0];
			List<String> list = new List<String>();
			foreach (String f in Directory.GetFiles(classicFolder))
				if (Path.GetExtension(f).Equals(".trk", StringComparison.OrdinalIgnoreCase))
					list.Add(f);
			list.Sort(StringComparer.OrdinalIgnoreCase);
			return list.ToArray();
		}

		/// <summary>Loads a track by its reference. Throws if it can't be found or read.</summary>
		public static Entry load(String reference)
		{
			if (reference.StartsWith(BuiltInPrefix))
			{
				String file = reference.Substring(BuiltInPrefix.Length);
				foreach (KeyValuePair<String, String> b in builtInSource())
					if (b.Key == file)
						return fromText(reference, Source.builtIn, b.Value);
				throw new FileNotFoundException("There is no built-in track " + file);
			}
			Source source = Source.classic;
			String path = reference;
			if (reference.StartsWith(UserPrefix))
			{
				source = Source.user;
				path = Path.Combine(userFolder, safeFileName(reference.Substring(UserPrefix.Length)));
			}
			else if (reference.StartsWith(ServerPrefix))
			{
				source = Source.server;
				path = Path.Combine(serverFolder, safeFileName(reference.Substring(ServerPrefix.Length)));
			}
			if (Path.GetExtension(path).Equals(".trk", StringComparison.OrdinalIgnoreCase))
			{
				using (FileStream s = new FileStream(path, FileMode.Open, FileAccess.Read))
				{
					String name;
					TrackFile.Segment[] segments = TrackFile.readBinary(s, out name);
					if (segments.Length == 0)
						throw new FormatException("The track has no sections.");
					return new Entry { reference = reference, source = source, name = name, segments = segments };
				}
			}
			return fromText(reference, source, File.ReadAllText(path));
		}

		private static Entry fromText(String reference, Source source, String text)
		{
			TrackFile t = TrackFile.parse(text);
			return new Entry { reference = reference, source = source, name = t.name, file = t, segments = t.toSegments(), laps = t.laps };
		}

		public static String referenceFor(Source source, String path)
		{
			switch (source)
			{
				case Source.user: return UserPrefix + Path.GetFileName(path);
				case Source.server: return ServerPrefix + Path.GetFileName(path);
				case Source.builtIn: return BuiltInPrefix + Path.GetFileName(path);
				default: return path.Replace('\\', '/');
			}
		}

		/// <summary>The file a user or server track lives in, or null for others.</summary>
		public static String pathFor(String reference)
		{
			if (reference.StartsWith(UserPrefix))
				return Path.Combine(userFolder, safeFileName(reference.Substring(UserPrefix.Length)));
			if (reference.StartsWith(ServerPrefix))
				return Path.Combine(serverFolder, safeFileName(reference.Substring(ServerPrefix.Length)));
			return null;
		}

		private static String folderFor(Source source)
		{
			switch (source)
			{
				case Source.user: return userFolder;
				case Source.server: return serverFolder;
				default: return classicFolder;
			}
		}

		/// <summary>Keeps a reference from naming a file outside its folder.</summary>
		private static String safeFileName(String name)
		{
			name = Path.GetFileName(name.Replace('\\', '/'));
			if (name.Length == 0 || name == "." || name == "..")
				throw new FileNotFoundException("Bad track name.");
			return name;
		}

		/// <summary>
		/// Saves one of the player's tracks under a file named after the track, and returns its reference.
		/// <paramref name="oldReference"/> is the track's earlier reference, if it was saved before: if the name
		/// changed, the old file is removed.
		/// </summary>
		public static String saveUser(TrackFile t, String oldReference)
		{
			String fileName = TrackFile.fileNameFor(t.name);
			if (fileName == null)
				throw new FormatException("That name can't be used as a file name. Use letters, numbers and spaces.");
			Directory.CreateDirectory(userFolder);
			String path = Path.Combine(userFolder, fileName + TrackFile.Extension);
			String tmp = path + ".tmp";
			File.WriteAllText(tmp, t.toText(), new UTF8Encoding(false));
			File.Move(tmp, path, true);
			String reference = UserPrefix + fileName + TrackFile.Extension;
			if (oldReference != null && oldReference != reference && oldReference.StartsWith(UserPrefix))
			{
				String old = pathFor(oldReference);
				if (File.Exists(old))
					File.Delete(old);
			}
			return reference;
		}

		/// <summary>True if saving <paramref name="t"/> would replace one of the player's tracks other than <paramref name="ownReference"/>.</summary>
		public static bool wouldReplace(TrackFile t, String ownReference)
		{
			String fileName = TrackFile.fileNameFor(t.name);
			if (fileName == null)
				return false;
			String reference = UserPrefix + fileName + TrackFile.Extension;
			if (reference.Equals(ownReference, StringComparison.OrdinalIgnoreCase))
				return false;
			return File.Exists(Path.Combine(userFolder, fileName + TrackFile.Extension));
		}

		/// <summary>
		/// Keeps a track an online server sent for a race, so the race can load it and it shows up in the offline
		/// track list too ("from the server"). Returns its reference. Throws FormatException if it can't be read.
		/// </summary>
		public static String saveServer(String text)
		{
			TrackFile t = TrackFile.parse(text);
			String fileName = TrackFile.fileNameFor(t.name) ?? "Server track";
			Directory.CreateDirectory(serverFolder);
			String path = Path.Combine(serverFolder, fileName + TrackFile.Extension);
			String tmp = path + ".tmp";
			File.WriteAllText(tmp, t.toText(), new UTF8Encoding(false));
			File.Move(tmp, path, true);
			return ServerPrefix + fileName + TrackFile.Extension;
		}

		public static void deleteUser(String reference)
		{
			String path = pathFor(reference);
			if (path != null && reference.StartsWith(UserPrefix) && File.Exists(path))
				File.Delete(path);
		}
	}
}
