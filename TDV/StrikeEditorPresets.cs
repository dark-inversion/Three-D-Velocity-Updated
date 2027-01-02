/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Changes (Dec 29 2026, forum request): allied fighters and jets for fighters; the kinds are split into hostile and allied.
* Changes (Dec 30 2026, forum request): allies that start landed.
* Changes (Jan 2 2027, forum request): must kill and don't kill targets.
* Changes (Jan 2 2027, forum request): a goal area and a game over area.
* Changes (Jan 2 2027, player request): heavy bombers, supply trucks, enemy carriers and the escort goal.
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

		/// <summary>What "Add hostile forces" offers.</summary>
		public static readonly StrikeMissionSpec.Kind[] HostileKinds = {
			StrikeMissionSpec.Kind.sam, StrikeMissionSpec.Kind.tower, StrikeMissionSpec.Kind.radar, StrikeMissionSpec.Kind.tank,
			StrikeMissionSpec.Kind.battleship, StrikeMissionSpec.Kind.chopper, StrikeMissionSpec.Kind.fighter,
			StrikeMissionSpec.Kind.bomber, StrikeMissionSpec.Kind.truck, StrikeMissionSpec.Kind.enemycarrier
		};

		/// <summary>What "Add allied forces" offers.</summary>
		public static readonly StrikeMissionSpec.Kind[] AlliedKinds = {
			StrikeMissionSpec.Kind.ally, StrikeMissionSpec.Kind.allychopper, StrikeMissionSpec.Kind.allysam, StrikeMissionSpec.Kind.allytower,
			StrikeMissionSpec.Kind.allytank, StrikeMissionSpec.Kind.allybattleship, StrikeMissionSpec.Kind.allytruck, StrikeMissionSpec.Kind.carrier
		};

		/// <summary>How many fighters an enemy carrier can launch at a time, how many minutes apart, and how many it can have, in the editor.</summary>
		public static readonly int[] Launches = { 1, 2, 3, 4, 6 };
		public static readonly float[] LaunchEvery = { 1, 2, 3, 5, 8, 10 };
		public static readonly int[] Planes = { 2, 4, 6, 8, 10, 12, 16, 20, 24, 30 };

		/// <summary>How far an ally can be told to patrol, in miles, in the editor and the squad menu.</summary>
		public static readonly float[] AllyPatrols = { 5, 10, 15, 20 };

		/// <summary>What an ally is after at the start, for the editor's menu.</summary>
		public static String allyGoal(StrikeMissionSpec.AllyGoal g)
		{
			switch (g)
			{
				case StrikeMissionSpec.AllyGoal.ground: return "Seek ground targets: SAM batteries, guard towers, radar stations, tanks and supply trucks";
				case StrikeMissionSpec.AllyGoal.surface: return "Seek surface targets: battleships and enemy carriers";
				case StrikeMissionSpec.AllyGoal.all: return "Seek all targets, aircraft too";
				default: return "Patrol an area";
			}
		}

		/// <summary>Where allies start, for the editor's menu.</summary>
		public static String allyStart(StrikeMissionSpec.AllyStart a)
		{
			switch (a)
			{
				case StrikeMissionSpec.AllyStart.runway: return "Landed on the runway, until you order them to take off";
				case StrikeMissionSpec.AllyStart.carrier: return "Landed on the aircraft carrier, until you order them to take off";
				default: return "In the air";
			}
		}

		/// <summary>The setting for whether shots hit allies, as said aloud.</summary>
		public static String friendlyFire(bool hits)
		{
			return hits ? "no, shots hit them" : "yes, shots pass through them";
		}

		/// <summary>What each kind of object does, for the editor's menu.</summary>
		public static String kindDescription(StrikeMissionSpec.Kind k)
		{
			switch (k)
			{
				case StrikeMissionSpec.Kind.sam: return "SAM battery: fires surface-to-air missiles";
				case StrikeMissionSpec.Kind.tower: return "Guard tower: fires missiles";
				case StrikeMissionSpec.Kind.radar: return "Radar station: fires missiles";
				case StrikeMissionSpec.Kind.tank: return "Tank: drives about and fires missiles; can patrol or attack the carrier";
				case StrikeMissionSpec.Kind.battleship: return "Battleship: big guns; can patrol or attack the carrier";
				case StrikeMissionSpec.Kind.chopper: return "Chopper: tough; classic or realistic; can chase you, patrol or run away";
				case StrikeMissionSpec.Kind.fighter: return "Fighter: an enemy jet; can chase you, patrol or run away";
				case StrikeMissionSpec.Kind.bomber: return "Heavy bomber: slow, and tougher than any fighter. Doesn't fight pilots; fires cruise missiles at the carrier, patrols, or flies to a sector";
				case StrikeMissionSpec.Kind.truck: return "Supply truck: unarmed, and drives at 60 miles an hour. Goes to a sector and stops there, patrols, or stays parked";
				case StrikeMissionSpec.Kind.enemycarrier: return "Enemy carrier: takes several cruise missiles to sink, has big guns, and keeps launching fighters until you sink it";
				case StrikeMissionSpec.Kind.allytruck: return "Allied supply truck: unarmed, and drives at 60 miles an hour to a sector you choose. Protect them on the way; the escort goal is for that";
				case StrikeMissionSpec.Kind.carrier: return "Aircraft carrier: yours, to defend";
				case StrikeMissionSpec.Kind.ally: return "Allied fighter: a jet on your side; you command them with the squad menu. Offline only for now";
				case StrikeMissionSpec.Kind.allychopper: return "Allied chopper: slower than a jet and flies low; takes the same orders as allied fighters. Offline only for now";
				case StrikeMissionSpec.Kind.allysam: return "Allied SAM battery: stays put, and fires at enemies within 5 miles. Offline only for now";
				case StrikeMissionSpec.Kind.allytower: return "Allied guard tower: stays put, and fires missiles at enemies within 10 miles. Offline only for now";
				case StrikeMissionSpec.Kind.allytank: return "Allied tank: drives at 20 miles an hour and fires at ground targets and battleships within 10 miles, but not at aircraft. Fights on its own. Offline only for now";
				case StrikeMissionSpec.Kind.allybattleship: return "Allied battleship: sails at 50 miles an hour, fires at enemies within 5 miles, and can guard the carrier. Fights on its own. Offline only for now";
			}
			return k.ToString();
		}

		/// <summary>How enemy choppers can fly, for the editor's menu: classic, then realistic.</summary>
		public static readonly String[] ChopperChoices = {
			"Classic: as fast as a jet, and one missile brings you down",
			"Realistic: 200 miles an hour at most, but turns on the spot. They wait low by missile sites and towers, fight as a group, and their missiles take off about half your health"
		};

		/// <summary>What an enemy chopper or fighter without other orders does, for the editor's menu.</summary>
		public static String chasing(StrikeMissionSpec.Placement p)
		{
			return p.realistic ? "Lie in wait: hide by a SAM battery, guard tower or radar station within " + miles(ChopperTactics.CoverMiles)
				+ ", and attack when you come within " + miles(ChopperTactics.AmbushMiles) + ". With nothing to hide by, they come after you"
				: "Chase you wherever you go";
		}

		public static String difficultyName(int d)
		{
			switch (d)
			{
				case 1: return "easy";
				case 2: return "medium";
				case 3: return "hard";
				case 4: return "very hard";
				default: return "expert";
			}
		}

		/// <summary>The enemy skill levels, for menus, with what each means. In the order of StrikeMissionSpec.Skill.</summary>
		public static readonly String[] SkillChoices = {
			"Easy: ground defenses, tanks and ships fire about half as often",
			"Normal",
			"Hard: ground defenses, tanks and ships fire about twice as often"
		};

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
			return p.hunts && p.rank != PilotRank.regular ? p.rank.ToString() + " " : "";
		}

		/// <summary>One line of objects as said aloud, such as "4 SAM batteries, course 10, 18 miles, spread 1.5 miles".</summary>
		public static String describe(StrikeMissionSpec.Placement p)
		{
			if (p.landed != StrikeMissionSpec.AllyStart.air)
				return StrikeMissionSpec.groupName(p) + ", landed on the " + (p.landed == StrikeMissionSpec.AllyStart.runway ? "runway" : "aircraft carrier");
			String s = StrikeMissionSpec.groupName(p) + ", "
				+ (p.sector != null ? p.whereText : "course " + p.course + ", " + miles(p.miles));
			if (p.count > 1 && p.spread > 0f)
				s += ", spread " + miles(p.spread);
			if (p.isAlly)
				s += p.seeks == StrikeMissionSpec.AllyGoal.ground ? ", seeking ground targets"
					: p.seeks == StrikeMissionSpec.AllyGoal.surface ? ", seeking surface targets"
					: p.seeks == StrikeMissionSpec.AllyGoal.all ? ", seeking all targets"
					: ", patrolling " + miles(p.patrol > 0f ? p.patrol : StrikeMissionSpec.DefaultAllyPatrolMiles) + " around";
			else if (p.isAlliedGround && p.seeks != StrikeMissionSpec.AllyGoal.patrol)
				s += p.seeks == StrikeMissionSpec.AllyGoal.ground ? ", going after ground targets"
					: p.seeks == StrikeMissionSpec.AllyGoal.surface ? ", going after battleships"
					: ", going after ground targets and battleships";
			else if (p.patrol > 0f)
				s += ", patrolling " + miles(p.patrol);
			if (p.guards)
				s += ", guarding the carrier";
			if (p.flees)
				s += ", running away";
			if (p.destination != null)
				s += ", going to sector " + StrikeMissionSpec.sectorSpoken(p.destination);
			if (p.kind == StrikeMissionSpec.Kind.enemycarrier)
				s += ", launching " + p.launches + (p.rank != PilotRank.regular ? " " + p.rank : "") + (p.jet.isOriginal ? "" : " " + p.jet.ShortName)
					+ (p.launches == 1 ? " fighter" : " fighters") + " every " + minutes(p.every) + ", " + p.planes + " in all";
			if (p.attacks)
				s += ", attacking the carrier";
			if (p.realistic)
				s += ", realistic";
			if (p.after > 0f)
				s += ", arriving after " + minutes(p.after);
			if (p.mark != StrikeMissionSpec.Mark.normal)
				s += ", " + StrikeMissionSpec.markName(p.mark);
			if (p.group > 0)
				s += ", group " + p.group; // last: describeGroup takes it off
			return s;
		}

		/// <summary>The marks an enemy can have, for the editor's menu, in the order of StrikeMissionSpec.Mark.</summary>
		public static readonly String[] MarkChoices = {
			"Normal: destroy them to win, unless other enemies are must kill, which makes these optional",
			"Must kill: destroy them to win. Enemies that aren't marked become optional",
			"Don't kill: leave them alone. The mission can fail if one is destroyed"
		};

		/// <summary>Who a don't kill target applies to, for the editor's menu, in the order of StrikeMissionSpec.DontKillFor.</summary>
		public static readonly String[] DontKillChoices = {
			"A pilot or an ally destroys one",
			"A pilot destroys one. Allies don't count",
			"Anyone destroys one, even the enemy by accident, or it crashes"
		};

		/// <summary>Who has to reach a goal area in co-op, for the editor's menu: one pilot, then everyone.</summary>
		public static readonly String[] GoalAreaChoices = {
			"One pilot is enough",
			"Everyone: every pilot still flying has to be there at the same time"
		};

		/// <summary>Who sets off a game over area, for the editor's menu, as an area file line says them.</summary>
		public static readonly KeyValuePair<String, String>[] GameOverChoices = {
			new KeyValuePair<String, String>("Enemies", "enemies"),
			new KeyValuePair<String, String>("Pilots: you, or anyone who flies with you in co-op", "pilots"),
			new KeyValuePair<String, String>("Allies", "allies"),
			new KeyValuePair<String, String>("Enemies and pilots", "enemies, pilots"),
			new KeyValuePair<String, String>("Enemies and allies", "enemies, allies"),
			new KeyValuePair<String, String>("Pilots and allies", "pilots, allies"),
			new KeyValuePair<String, String>("Anyone: enemies, pilots and allies", "enemies, pilots, allies"),
			new KeyValuePair<String, String>("Enemy supply trucks only, so fighters can chase you over it", "trucks"),
			new KeyValuePair<String, String>("Enemy bombers only, so fighters can chase you over it", "bombers")
		};

		/// <summary>A goal area as the editor says it, or "none".</summary>
		public static String goalArea(StrikeArea a)
		{
			return a == null ? "none" : a.spoken + ", in co-op " + (a.everyone ? "everyone still flying has to get there" : "one pilot is enough");
		}

		/// <summary>A game over area as the editor says it, or "none".</summary>
		public static String gameOverArea(StrikeArea a)
		{
			return a == null ? "none" : a.spoken + ", set off by " + a.setOffBy();
		}

		/// <summary>The goal in a few words, such as "destroy every enemy".</summary>
		public static String goal(StrikeMissionSpec m)
		{
			String then = m.goalArea != null ? ", then reach the goal area" : "";
			if (m.goal == StrikeMissionSpec.Goal.defend)
				return "defend the carrier" + then;
			if (m.goal == StrikeMissionSpec.Goal.escort)
				return "escort the allied trucks" + (m.hasMustKill ? ", and destroy the " + m.requiredCount + (m.requiredCount == 1 ? " must kill target" : " must kill targets") : "") + then;
			if (m.hasMustKill)
				return "destroy the " + m.requiredCount + (m.requiredCount == 1 ? " must kill target" : " must kill targets") + then;
			return "destroy every enemy" + (m.hasDontKill ? " not marked don't kill" : "") + then;
		}

		/// <summary>What the editor says about each way a group can act.</summary>
		public static String stanceDescription(GroupStance s)
		{
			switch (s)
			{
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
			foreach (StrikeMissionSpec.Placement p in members)
			{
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

		/// <summary>The choices for how long a shot-down pilot waits to come back in a co-op strike, in seconds.</summary>
		public static readonly int[] RespawnTimes = { 10, 30, 60, 120, 180, 300, 600 };

		/// <summary>A respawn time as said aloud, such as "30 seconds", "3 minutes" or "1 minute 30 seconds".</summary>
		public static String respawnTime(int seconds)
		{
			int whole = seconds / 60, rest = seconds % 60;
			String s = whole > 0 ? whole + (whole == 1 ? " minute" : " minutes") : "";
			if (rest > 0 || whole == 0)
				s += (s.Length > 0 ? " " : "") + rest + (rest == 1 ? " second" : " seconds");
			return s;
		}

		/// <summary>The whole mission in a few sentences, for the editor's "Hear the mission" item.</summary>
		public static String summary(StrikeMissionSpec m)
		{
			List<String> parts = new List<String>();
			parts.Add($"{(m.name.Length > 0 ? m.name : "Unnamed mission")}, {difficultyName(m.difficulty)}.");
			parts.Add("Goal: " + goal(m) + ".");
			parts.Add("Time limit: " + minutes(m.timeLimit) + ".");
			if (m.enemySkill != StrikeMissionSpec.Skill.normal)
				parts.Add("Enemy skill: " + m.enemySkill + " for ground targets and ships.");
			if (m.night)
				parts.Add("At night.");
			if (m.refuels > 0)
				parts.Add($"Mid-air refueler: {m.refuels} {(m.refuels == 1 ? "call" : "calls")}.");
			if (m.carrierLanding)
				parts.Add("Pilots can land on the carrier to rearm.");
			if (m.respawns != 0)
				parts.Add("Respawns in co-op: " + respawns(m.respawns) + ", after " + respawnTime(m.respawnSeconds) + ".");
			if (m.hasDontKill)
				parts.Add("Don't kill targets apply to " + StrikeMissionSpec.dontKillForName(m.dontKillFor) + ".");
			if (m.goalArea != null)
				parts.Add("Goal area: " + goalArea(m.goalArea) + ".");
			if (m.gameOverArea != null)
				parts.Add("Game over area: " + gameOverArea(m.gameOverArea) + ".");
			if (m.hasAllies)
				parts.Add("Shots pass through allies: " + (m.friendlyFire ? "no" : "yes") + ".");
			if (m.placements.Count == 0)
				parts.Add("No objects yet.");
			else
			{
				parts.Add(m.objectCount + (m.objectCount == 1 ? " object:" : " objects:"));
				foreach (StrikeMissionSpec.Placement p in m.placements)
					parts.Add(describe(p) + ".");
			}
			if (m.briefing.Length > 0)
				parts.Add("Briefing: " + m.briefing);
			return String.Join(" ", parts);
		}

		/// <summary>When objects arrive, as the editor says it.</summary>
		public static String arrival(float after)
		{
			return after == 0f ? "There from the start" : "After " + minutes(after);
		}

		/// <summary>The arrival times to choose from, with this one among them: a mission file can have any time.</summary>
		public static float[] arrivalsWith(float after)
		{
			if (Array.IndexOf(Arrivals, after) >= 0)
				return Arrivals;
			List<float> times = new List<float>(Arrivals) { after };
			times.Sort();
			return times.ToArray();
		}

		/// <summary>A warning for the mission maker when so many enemy fighters arrive together that the sound can distort, or null.</summary>
		public static String crowdWarning(StrikeMissionSpec m)
		{
			int n = m.mostFightersTogether;
			return n <= StrikeMissionSpec.CrowdedFighters ? null
				: $"Warning: {n} enemy fighters arrive at about the same time. With more than {StrikeMissionSpec.CrowdedFighters} close to you, the sound can distort. "
					+ $"To avoid that, have some of them arrive at least {minutes(StrikeMissionSpec.TogetherMinutes)} later.";
		}

		/// <summary>What to tell the mission maker after adding <paramref name="added"/> (already in the mission), or null if there is nothing.</summary>
		public static String addedNote(StrikeMissionSpec m, StrikeMissionSpec.Placement added)
		{
			String s = added.kind == StrikeMissionSpec.Kind.fighter || added.kind == StrikeMissionSpec.Kind.enemycarrier ? crowdWarning(m) : null;
			if (m.isBig && m.objectCount - added.objects <= StrikeMissionSpec.OldMaxObjects)
				s = (s == null ? "" : s + " ") + $"The mission has more than {StrikeMissionSpec.OldMaxObjects} objects now, so older games can't open it, and older servers can't run it.";
			return s;
		}

		/// <summary>
		/// What stops the mission being saved, in a sentence, or null if it's fine. Uses the same checks as reading a
		/// file, so a mission the editor saves always loads.
		/// </summary>
		public static String problem(StrikeMissionSpec m)
		{
			try
			{
				StrikeMissionSpec.parse(m.toText());
				return null;
			}
			catch (FormatException e)
			{
				return e.Message;
			}
		}

		/// <summary>Who fights on the player's side, and who of them waits to be told to take off.</summary>
		public static String alliesBriefing(StrikeMissionSpec m)
		{
			String s = $"You have {m.alliesSpoken()}.";
			int onRunway = m.alliesStarting(StrikeMissionSpec.AllyStart.runway), onCarrier = m.alliesStarting(StrikeMissionSpec.AllyStart.carrier);
			if (onRunway + onCarrier > 0)
				s += " " + (onRunway > 0 ? onRunway + (onCarrier > 0 ? " on the runway and " + onCarrier + " on the carrier" : " on the runway") : onCarrier + " on the carrier")
					+ (onRunway + onCarrier == 1 ? " waits" : " wait") + " for your order to take off.";
			return s;
		}

		/// <summary>A briefing written from the mission's objects, for when the author doesn't write one.</summary>
		public static String autoBriefing(StrikeMissionSpec m)
		{
			List<String> now = new List<String>(), later = new List<String>();
			foreach (StrikeMissionSpec.Placement p in m.placements)
			{
				if (p.isFriendly)
					continue;
				String what = StrikeMissionSpec.groupName(p) + " "
					+ (p.sector != null ? p.whereText + ", " : "") + miles(p.miles) + " out on course " + p.course
					+ (p.destination != null ? ", heading for sector " + StrikeMissionSpec.sectorSpoken(p.destination) : "")
					+ (p.mark == StrikeMissionSpec.Mark.normal ? "" : ", " + StrikeMissionSpec.markName(p.mark));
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
			if (m.hasAllies)
				s += " " + alliesBriefing(m);
			foreach (StrikeMissionSpec.Placement p in m.placements)
				if (p.kind == StrikeMissionSpec.Kind.carrier)
					s += $" Our carrier is at anchor {(p.sector != null ? p.whereText + ", " : "")}{miles(p.miles)} out on course {p.course}.";
			return s.Trim();
		}
	}
}
