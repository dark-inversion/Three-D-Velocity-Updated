/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Changes (Dec 2026, balancing): the respawn wait choices and how they are said (RespawnWaits, seconds, respawnWait).
*/
using System;
using System.Collections.Generic;
using System.Globalization;

namespace TDV
{
	/// <summary>
	/// The choices the spoken mission editor offers, and how it describes a mission and its objects. Kept free of
	/// game state so the tests can check them; StrikeMissionEditor puts them in menus.
	/// </summary>
	public static class StrikeEditorPresets
	{
		public static readonly int[] Counts = { 1, 2, 3, 4, 5, 6, 8, 10, 12 };

		/// <summary>Directions from the runway, as spoken and as courses. The map covers north to east.</summary>
		public static readonly KeyValuePair<String, int>[] Directions = {
			new KeyValuePair<String, int>("North, course 0", 0),
			new KeyValuePair<String, int>("North, a little east, course 15", 15),
			new KeyValuePair<String, int>("North-north-east, course 30", 30),
			new KeyValuePair<String, int>("North-east, course 45", 45),
			new KeyValuePair<String, int>("East-north-east, course 60", 60),
			new KeyValuePair<String, int>("East, a little north, course 75", 75),
			new KeyValuePair<String, int>("East, course 90", 90)
		};

		public static readonly float[] Distances = { 5, 8, 10, 12, 15, 20, 25, 30, 35, 40, 50, 60, 75, 100, 125, 150, 200, 250, 300 };
		public static readonly float[] Spreads = { 0.5f, 1, 2, 3, 5 };
		public static readonly float[] Patrols = { 1, 2, 3 };
		/// <summary>Patrol squares for choppers and fighters, which need more room to turn.</summary>
		public static readonly float[] AircraftPatrols = { 5, 10, 20 };
		public static readonly float[] Arrivals = { 0, 1, 2, 3, 4, 5, 8, 10, 15, 20, 25, 30, 35, 40, 45, 50, 55, 60 };
		public static readonly float[] TimeLimits = { 0, 3, 5, 8, 10, 15, 20, 30, 45, 60 };

		public static readonly StrikeMissionSpec.Kind[] Kinds = {
			StrikeMissionSpec.Kind.sam, StrikeMissionSpec.Kind.tower, StrikeMissionSpec.Kind.radar, StrikeMissionSpec.Kind.tank,
			StrikeMissionSpec.Kind.battleship, StrikeMissionSpec.Kind.chopper, StrikeMissionSpec.Kind.fighter, StrikeMissionSpec.Kind.carrier
		};

		/// <summary>What each kind of object does, for the editor's menu.</summary>
		public static String kindDescription(StrikeMissionSpec.Kind k)
		{
			switch (k) {
				case StrikeMissionSpec.Kind.sam: return "SAM battery: fires surface-to-air missiles";
				case StrikeMissionSpec.Kind.tower: return "Guard tower: fires missiles";
				case StrikeMissionSpec.Kind.radar: return "Radar station: fires missiles";
				case StrikeMissionSpec.Kind.tank: return "Tank: drives about and fires missiles; can patrol or attack the carrier";
				case StrikeMissionSpec.Kind.battleship: return "Battleship: big guns; can patrol or attack the carrier";
				case StrikeMissionSpec.Kind.chopper: return "Chopper: slow and tough; can chase you, patrol or run away";
				case StrikeMissionSpec.Kind.fighter: return "Fighter: an enemy jet; can chase you, patrol or run away";
				case StrikeMissionSpec.Kind.carrier: return "Aircraft carrier: yours, to defend";
			}
			return k.ToString();
		}

		public static String difficultyName(int d)
		{
			switch (d) {
				case 1: return "easy";
				case 2: return "medium";
				case 3: return "hard";
				case 4: return "very hard";
				default: return "expert";
			}
		}

		public static String miles(float m)
		{
			String s = m.ToString("0.#", CultureInfo.InvariantCulture);
			return s + (s == "1" ? " mile" : " miles");
		}

		public static String minutes(float m)
		{
			if (m <= 0f)
				return "none";
			String s = m.ToString("0.#", CultureInfo.InvariantCulture);
			return s + (s == "1" ? " minute" : " minutes");
		}

		/// <summary>The ranks a mission's chopper and fighter pilots can have, easiest first.</summary>
		public static readonly PilotRank[] Ranks = { PilotRank.rookie, PilotRank.regular, PilotRank.veteran, PilotRank.ace };

		/// <summary>"ace " and so on before the name of choppers or fighters whose pilots aren't regulars; otherwise empty.</summary>
		public static String rankWord(StrikeMissionSpec.Placement p)
		{
			return p.isAircraft && p.rank != PilotRank.regular ? p.rank.ToString() + " " : "";
		}

		/// <summary>One line of objects as said aloud, such as "4 SAM batteries, course 10, 18 miles, spread 1.5 miles".</summary>
		public static String describe(StrikeMissionSpec.Placement p)
		{
			String s = p.count + " " + rankWord(p) + StrikeMissionSpec.kindName(p.kind, p.count != 1) + ", "
				+ (p.sector != null ? p.whereText : "course " + p.course + ", " + miles(p.miles));
			if (p.count > 1 && p.spread > 0f)
				s += ", spread " + miles(p.spread);
			if (p.patrol > 0f)
				s += ", patrolling " + miles(p.patrol);
			if (p.flees)
				s += ", running away";
			if (p.attacks)
				s += ", attacking the carrier";
			if (p.after > 0f)
				s += ", arriving after " + minutes(p.after);
			if (p.group > 0)
				s += ", group " + p.group;
			return s;
		}

		/// <summary>What the editor says about each way a group can act.</summary>
		public static String stanceDescription(GroupStance s)
		{
			switch (s) {
				case GroupStance.offensive: return "Offensive: goes to its target and attacks it. Its aircraft stay over its tanks and ships on the way";
				case GroupStance.defensive: return "Defensive: stays with what it protects. Its aircraft circle there, fight pilots who come near, and turn back rather than be drawn away";
				case GroupStance.neutral: return "Neutral: stays where it is, and fights only when hit or when a pilot comes very close";
				default: return "No group tactics: each object follows its own orders";
			}
		}

		/// <summary>A group as said aloud, such as "Group 2: 6 objects. 2 ace fighters, ...; 4 tanks, ...".</summary>
		public static String describeGroup(StrikeMissionSpec m, int group)
		{
			List<StrikeMissionSpec.Placement> members = m.groupMembers(group);
			int objects = 0;
			List<String> parts = new List<String>();
			foreach (StrikeMissionSpec.Placement p in members) {
				objects += p.count;
				String d = describe(p);
				parts.Add(d.Substring(0, d.Length - (", group " + group).Length)); // the group is already named
			}
			GroupPlan plan = m.planFor(group);
			return "Group " + group + (plan != null ? ", " + plan.spoken() : "") + ": " + objects + (objects == 1 ? " object. " : " objects. ") + String.Join("; ", parts);
		}

		/// <summary>The choices for how often each pilot can come back in a co-op strike.</summary>
		public static readonly int[] Respawns = { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, StrikeMissionSpec.UnlimitedRespawns };

		/// <summary>A respawns setting as said aloud: "none", "3 for each pilot" or "unlimited".</summary>
		public static String respawns(int n)
		{
			return n == 0 ? "none" : n == StrikeMissionSpec.UnlimitedRespawns ? "unlimited" : n + " for each pilot";
		}

		/// <summary>The choices for how long a shot-down pilot waits before coming back, in seconds.</summary>
		public static readonly int[] RespawnWaits = { 15, 30, 45, 60, 90, 120, 150, 180, 210, 240, 270, 300 };

		/// <summary>A number of seconds as said aloud: "45 seconds", "3 minutes", "1 minute 30 seconds".</summary>
		public static String seconds(int n)
		{
			int m = n / 60, s = n % 60;
			String sec = s + (s == 1 ? " second" : " seconds");
			if (m == 0)
				return sec;
			return m + (m == 1 ? " minute" : " minutes") + (s == 0 ? "" : " " + sec);
		}

		/// <summary>A mission's respawn wait as said aloud: "3 minutes", or "45 seconds, and 30 seconds longer each time".</summary>
		public static String respawnWait(StrikeMissionSpec m)
		{
			return seconds(m.respawnWait) + (m.respawnWaitGrows ? ", and " + seconds(StrikeMissionSpec.RespawnWaitStep) + " longer each time" : "");
		}

		/// <summary>The whole mission in a few sentences, for the editor's "Hear the mission" item.</summary>
		public static String summary(StrikeMissionSpec m)
		{
			List<String> parts = new List<String>();
			parts.Add($"{(m.name.Length > 0 ? m.name : "Unnamed mission")}, {difficultyName(m.difficulty)}.");
			parts.Add(m.goal == StrikeMissionSpec.Goal.defend ? "Goal: defend the carrier." : "Goal: destroy every enemy.");
			parts.Add("Time limit: " + minutes(m.timeLimit) + ".");
			if (m.night)
				parts.Add("At night.");
			if (m.refuels > 0)
				parts.Add($"Mid-air refueler: {m.refuels} {(m.refuels == 1 ? "call" : "calls")}.");
			if (m.carrierLanding)
				parts.Add("Pilots can land on the carrier to rearm.");
			if (m.respawns != 0)
				parts.Add("Respawns in co-op: " + respawns(m.respawns) + ", after " + respawnWait(m) + ".");
			if (m.placements.Count == 0)
				parts.Add("No objects yet.");
			else {
				parts.Add(m.objectCount + (m.objectCount == 1 ? " object:" : " objects:"));
				foreach (StrikeMissionSpec.Placement p in m.placements)
					parts.Add(describe(p) + ".");
			}
			if (m.briefing.Length > 0)
				parts.Add("Briefing: " + m.briefing);
			return String.Join(" ", parts);
		}

		/// <summary>
		/// What stops the mission being saved, in a sentence, or null if it's fine. Uses the same checks as reading a
		/// file, so a mission the editor saves always loads.
		/// </summary>
		public static String problem(StrikeMissionSpec m)
		{
			try {
				StrikeMissionSpec.parse(m.toText());
				return null;
			} catch (FormatException e) {
				return e.Message;
			}
		}

		/// <summary>A briefing written from the mission's objects, for when the author doesn't write one.</summary>
		public static String autoBriefing(StrikeMissionSpec m)
		{
			List<String> now = new List<String>(), later = new List<String>();
			foreach (StrikeMissionSpec.Placement p in m.placements) {
				if (p.isFriendly)
					continue;
				String what = p.count + " " + rankWord(p) + StrikeMissionSpec.kindName(p.kind, p.count != 1) + " "
					+ (p.sector != null ? p.whereText + ", " : "") + miles(p.miles) + " out on course " + p.course;
				if (p.isWave)
					later.Add(what + " after " + minutes(p.after));
				else
					now.Add(what);
			}
			String s = "";
			if (now.Count > 0)
				s += "Enemy forces: " + String.Join("; ", now) + ".";
			if (later.Count > 0)
				s += (s.Length > 0 ? " " : "") + "Expect more: " + String.Join("; ", later) + ".";
			foreach (StrikeMissionSpec.Placement p in m.placements)
				if (p.kind == StrikeMissionSpec.Kind.carrier)
					s += $" Our carrier is at anchor {(p.sector != null ? p.whereText + ", " : "")}{miles(p.miles)} out on course {p.course}.";
			return s.Trim();
		}
	}
}
