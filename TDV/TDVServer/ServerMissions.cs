/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Changes (2026): New file. The strike missions this server offers for co-op strikes: the game's built-in missions
* plus missions admins add.
* Changes (Dec 30 2026, co-op allies): missions are listed with their allies.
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
	/// The missions for online co-op strikes: the built-in missions (compiled in, the same as the game's), then the
	/// missions admins added, saved as .tdvm text files in the "missions" folder of the data directory. An admin can
	/// add one from the game (F3, Strike missions) or the server window (addmission), or copy .tdvm files into that
	/// folder. Thread-safe: games, the lobby and the console all use it.
	/// </summary>
	public static class ServerMissions
	{
		public sealed class Entry
		{
			public StrikeMissionSpec mission;
			public bool builtIn;
			public string file;
		}

		private static readonly object sync = new object();
		private static List<Entry> builtIns;

		/// <summary>The most missions admins can add, so the mission menu stays usable.</summary>
		public const int MaxAddedMissions = 200;
		/// <summary>The largest mission file accepted, in characters.</summary>
		public const int MaxMissionText = 32 * 1024;

		/// <summary>Where added missions are saved. Can be changed for the tests.</summary>
		public static string Folder = null;

		private static string folder { get { return Folder ?? Path.Combine(Accounts.DataDir, "missions"); } }

		private static List<Entry> readBuiltIns()
		{
			List<Entry> list = new List<Entry>();
			Assembly a = typeof(ServerMissions).Assembly;
			foreach (string r in a.GetManifestResourceNames().Where(n => n.StartsWith("missions/")).OrderBy(n => n, StringComparer.Ordinal))
			{
				using (Stream s = a.GetManifestResourceStream(r))
				using (StreamReader reader = new StreamReader(s, Encoding.UTF8))
				{
					try
					{
						list.Add(new Entry { mission = StrikeMissionSpec.parse(reader.ReadToEnd()), builtIn = true, file = r });
					}
					catch (FormatException e)
					{
						Server.output(LoggingLevels.error, "Built-in mission " + r + " can't be read: " + e.Message);
					}
				}
			}
			return list;
		}

		/// <summary>Every mission, built in first. Added missions are read from their folder each time, so files copied in show up at once.</summary>
		public static List<Entry> All(List<string> problems = null)
		{
			lock (sync)
			{
				if (builtIns == null)
					builtIns = readBuiltIns();
				List<Entry> list = new List<Entry>(builtIns);
				if (!Directory.Exists(folder))
					return list;
				foreach (string f in Directory.GetFiles(folder, "*" + StrikeMissionSpec.Extension).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
				{
					try
					{
						FileInfo info = new FileInfo(f);
						if (info.Length > MaxMissionText)
							throw new FormatException("The file is too big.");
						StrikeMissionSpec m = StrikeMissionSpec.parse(File.ReadAllText(f));
						if (list.Any(e => e.mission.name.Equals(m.name, StringComparison.OrdinalIgnoreCase)))
							throw new FormatException("Another mission is already called " + m.name + ".");
						list.Add(new Entry { mission = m, file = f });
					}
					catch (Exception e) when (e is FormatException || e is IOException || e is UnauthorizedAccessException)
					{
						problems?.Add(Path.GetFileName(f) + ": " + e.Message);
					}
				}
				return list;
			}
		}

		/// <summary>The mission with this name (any case), or null.</summary>
		public static Entry Find(string name)
		{
			return All().FirstOrDefault(e => e.mission.name.Equals(name ?? "", StringComparison.OrdinalIgnoreCase));
		}

		/// <summary>The spoken line for a mission in the lists: its summary, and whether an admin added it.</summary>
		public static string Describe(Entry e)
		{
			StrikeMissionSpec m = e.mission;
			int enemies = m.placedEnemyCount;
			string goal = StrikeEditorPresets.goal(m);
			goal = char.ToUpperInvariant(goal[0]) + goal.Substring(1);
			return m.name + ", " + StrikeEditorPresets.difficultyName(m.difficulty) + ". "
				+ goal + ", "
				+ enemies + (enemies == 1 ? " enemy" : " enemies")
				+ (m.hasAllies ? ", " + m.alliesSpoken() : "")
				+ (m.timeLimit > 0f ? ", " + StrikeEditorPresets.minutes(m.timeLimit) : ", no time limit")
				+ (m.night ? ", at night" : "")
				+ (m.enemySkill != StrikeMissionSpec.Skill.normal ? ", enemy skill " + m.enemySkill : "")
				+ (m.respawns != 0 ? ", respawns " + StrikeEditorPresets.respawns(m.respawns) : "")
				+ (m.hasOwnRespawnTime ? " after " + StrikeEditorPresets.respawnTime(m.respawnSeconds) : "")
				+ (e.builtIn ? "" : ", added by the server")
				+ (m.briefing.Length > 0 ? ". " + m.briefing : "");
		}

		/// <summary>
		/// Checks a mission a co-op strike host sent from their own computer. It is used for that one game only and
		/// never saved on the server. Returns null if it can be flown, or what is wrong.
		/// </summary>
		public static string CheckHostMission(string text, out StrikeMissionSpec mission)
		{
			mission = null;
			if (text == null || text.Length > MaxMissionText)
				return "That mission is too big to send.";
			try
			{
				mission = StrikeMissionSpec.parse(text);
			}
			catch (FormatException e)
			{
				mission = null;
				return "That mission can't be used: " + e.Message;
			}
			return null;
		}

		/// <summary>Adds (or replaces) an admin's mission. Returns null if it was added, or what is wrong.</summary>
		public static string Add(string text, out StrikeMissionSpec added)
		{
			added = null;
			if (text == null || text.Length > MaxMissionText)
				return "That mission is too big.";
			StrikeMissionSpec m;
			try
			{
				m = StrikeMissionSpec.parse(text);
			}
			catch (FormatException e)
			{
				return "That mission can't be used: " + e.Message;
			}
			string fileName = StrikeMissionSpec.fileNameFor(m.name);
			lock (sync)
			{
				List<Entry> all = All();
				Entry same = all.FirstOrDefault(e => e.mission.name.Equals(m.name, StringComparison.OrdinalIgnoreCase));
				if (same != null && same.builtIn)
					return "A built-in mission is already called " + m.name + ". Rename yours first.";
				if (same == null && all.Count(e => !e.builtIn) >= MaxAddedMissions)
					return "The server already has " + MaxAddedMissions + " added missions. Remove one first.";
				Directory.CreateDirectory(folder);
				string path = Path.Combine(folder, fileName);
				if (same != null && same.file != path && File.Exists(same.file))
					File.Delete(same.file);
				string tmp = path + ".tmp";
				File.WriteAllText(tmp, m.toText(), new UTF8Encoding(false));
				File.Move(tmp, path, true);
			}
			added = m;
			return null;
		}

		/// <summary>Removes an added mission. Returns null if it was removed, or why not.</summary>
		public static string Remove(string name)
		{
			lock (sync)
			{
				Entry e = Find(name);
				if (e == null)
					return "There is no mission called " + name + ".";
				if (e.builtIn)
					return e.mission.name + " is built in, so it can't be removed.";
				File.Delete(e.file);
				return null;
			}
		}
	}
}
