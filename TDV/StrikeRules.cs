/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Changes (Dec 21 2026, forum request): attackers wear the carrier down instead of an attacker within 2 miles losing a
* defend mission; a defend mission is lost when the carrier sinks (CarrierAttackMiles, carrierDamagePerSecond).
* Changes (Dec 30 2026): co-op leaves out allied ground units too.
* Changes (Dec 30 2026, player request): offline, every briefing says who is on the player's side; the summary counts enemies
* hit by their own side apart from the player's.
* Changes (Dec 29 2026, forum request): allied fighters: the briefing names the squad menu's key, and the summary says
* what the allies destroyed. Groups are said with their jet ("2 Su-27 fighters").
* Changes (Dec 2026, forum report): the mission clock doesn't count time the game was stopped (stoppedFor), except on the carrier.
* Changes (Dec 30 2026, co-op allies): allies fly in co-op, on servers that know them.
* Changes (Jan 2 2027, forum request): must kill and don't kill targets: what is left to destroy, the briefing and the outcome.
* Changes (Jan 2 2027, forum request): a goal area and a game over area.
* Changes (Jan 2 2027, player request): heavy bombers, supply trucks, enemy carriers and the escort goal.
*/
using System;
using System.Collections.Generic;
using System.Text;

namespace TDV
{
	/// <summary>
	/// When a strike mission is won or lost, and what the game says about it. Kept free of game state so the
	/// tests can check it; StrikeMission feeds it what is happening in the game.
	/// </summary>
	public static class StrikeRules
	{
		/// <summary>How a strike mission turned out.</summary>
		public enum Outcome
		{
			/// <summary>Still going.</summary>
			none,
			won,
			/// <summary>The time ran out before every enemy was destroyed.</summary>
			outOfTime,
			/// <summary>The carrier was sunk (a defend mission). Before Dec 2026: an attacker reached it.</summary>
			carrierReached,
			/// <summary>The player's jet went down.</summary>
			playerDown,
			/// <summary>The player landed before finishing.</summary>
			landedEarly,
			/// <summary>A don't kill target was destroyed by someone it applies to.</summary>
			dontKillDestroyed,
			/// <summary>Somebody it applies to entered the game over area.</summary>
			gameOverArea,
			/// <summary>None of the trucks of an escort mission are left.</summary>
			convoyLost
		}

		/// <summary>
		/// An attacker this close to the carrier, in miles, fires on it (Dec 2026). Before, an attacker this close
		/// simply lost a defend mission.
		/// </summary>
		public const float CarrierAttackMiles = 3f;

		/// <summary>
		/// How much damage an attacker within CarrierAttackMiles does to the carrier each second. The carrier has 5,000
		/// points, so one battleship sinks it in a little over 3 minutes, and four attackers together in about a minute.
		/// </summary>
		public static float carrierDamagePerSecond(StrikeMissionSpec.Kind kind)
		{
			switch (kind)
			{
				case StrikeMissionSpec.Kind.battleship: return 25f;
				case StrikeMissionSpec.Kind.fighter: return 20f;
				case StrikeMissionSpec.Kind.chopper: return 15f;
				case StrikeMissionSpec.Kind.tank: return 10f;
				default: return 0f;
			}
		}

		/// <summary>
		/// A heavy bomber fires a cruise missile at the carrier from this many miles away, and another this many seconds later. One
		/// takes this much off the carrier, so a bomber left alone needs about 4 minutes to sink it.
		/// </summary>
		public const float BomberReachMiles = 10f, BomberReloadSeconds = 30f;
		public const int BomberMissileDamage = 750;

		/// <summary>In an escort mission attackers go for the trucks, and do this much of the damage they would do to a carrier: a fighter needs half a minute for one truck.</summary>
		public const float ConvoyDamageShare = 0.5f;

		/// <summary>A truck has arrived once it is this close to where it was sent, in miles.</summary>
		public const float TruckArrivedMiles = 0.2f;

		/// <summary>The carrier's health, in percent, at which the player is told how it's holding up.</summary>
		public static readonly int[] CarrierHealthWarnings = { 75, 50, 25 };

		/// <summary>The player is warned when an attacker comes this close to the carrier, in miles.</summary>
		public const float DefendWarningMiles = 6f;

		/// <summary>At night the player's radar only reaches this far, in miles.</summary>
		public const float NightRadarMiles = 8f;

		/// <summary>A gap between two moves of the mission longer than this means the game was stopped, not just slow.</summary>
		public const long StoppedGapMs = 1000;

		/// <summary>
		/// How long the game was stopped (paused, in a menu, or playing a scene) between two moves of the mission, in
		/// milliseconds. The mission clock is moved on by this, so waves and the time limit wait for the pilot.
		/// </summary>
		/// <param name="lastTickMs">When the mission last moved, or 0 if it hasn't yet.</param>
		/// <param name="nowMs">The time now.</param>
		public static long stoppedFor(long lastTickMs, long nowMs)
		{
			long gap = nowMs - lastTickMs;
			return lastTickMs != 0 && gap > StoppedGapMs ? gap : 0;
		}

		/// <summary>
		/// Decides how the mission stands now.
		/// </summary>
		/// <param name="spec">The mission.</param>
		/// <param name="playerDown">True if the player's jet was destroyed.</param>
		/// <param name="playerLanded">True if the player landed.</param>
		/// <param name="enemiesLeft">Enemies that still have to be destroyed, counting waves that haven't arrived yet, and in an escort mission one more until the convoy is there (<see cref="convoyLeft"/>).</param>
		/// <param name="carrierSunk">True once the mission's carrier has been sunk.</param>
		/// <param name="elapsedMinutes">Minutes since the mission started.</param>
		/// <param name="inGoalArea">True if the player is in the mission's goal area, which they have to be to win if it has one.</param>
		public static Outcome decide(StrikeMissionSpec spec, bool playerDown, bool playerLanded, int enemiesLeft,
			bool carrierSunk, double elapsedMinutes, bool inGoalArea = false, bool convoyLost = false)
		{
			if (playerDown)
				return Outcome.playerDown;
			if (convoyLost && spec.goal == StrikeMissionSpec.Goal.escort)
				return Outcome.convoyLost;
			bool there = spec.goalArea == null || inGoalArea;
			if (enemiesLeft <= 0 && there)
				return Outcome.won;
			if (spec.goal == StrikeMissionSpec.Goal.defend && carrierSunk)
				return Outcome.carrierReached;
			if (heldOut(spec, elapsedMinutes) && there)
				return Outcome.won;
			if (spec.goal != StrikeMissionSpec.Goal.defend && spec.timeLimit > 0f && elapsedMinutes >= spec.timeLimit)
				return Outcome.outOfTime;
			if (playerLanded)
				return Outcome.landedEarly;
			return Outcome.none;
		}

		/// <summary>1 while an escort mission's convoy is on its way: with trucks still driving, or none there yet. Otherwise 0.</summary>
		public static int convoyLeft(StrikeMissionSpec spec, int driving, int arrived)
		{
			return spec.goal == StrikeMissionSpec.Goal.escort && (driving > 0 || arrived == 0) ? 1 : 0;
		}

		/// <summary>The convoy in the mission status: how many trucks are on the way, how far the first still has to go, and how many are there.</summary>
		public static String convoyStatus(int driving, int arrived, float milesToGo)
		{
			String s = "";
			if (driving > 0)
				s = " Convoy: " + count(driving, "truck", "trucks") + " on the way, " + StrikeEditorPresets.miles((float)Math.Max(0.1, Math.Round(milesToGo, 1))) + " to go.";
			if (arrived > 0)
				s += " " + count(arrived, "truck has", "trucks have") + " arrived.";
			return s;
		}

		/// <summary>True once the carrier of a defend mission has been held for as long as the mission asks.</summary>
		private static bool heldOut(StrikeMissionSpec spec, double elapsedMinutes)
		{
			return spec.goal == StrikeMissionSpec.Goal.defend && spec.timeLimit > 0f && elapsedMinutes >= spec.timeLimit;
		}

		/// <summary>True once everything but reaching the goal area is done.</summary>
		public static bool objectivesDone(StrikeMissionSpec spec, int enemiesLeft, double elapsedMinutes)
		{
			return enemiesLeft <= 0 || heldOut(spec, elapsedMinutes);
		}

		/// <summary>The pilot hears how far the goal area is as they come within each of these, in miles.</summary>
		public static readonly float[] GoalAreaCalls = { 100f, 50f, 25f, 10f, 5f };

		/// <summary>A pilot is warned as they come this close to a game over area that applies to them, in miles.</summary>
		public static readonly float[] GameOverPilotWarnings = { 5f, 2f };

		/// <summary>An enemy or ally that comes this close to a game over area that applies to them is warned about, in miles.</summary>
		public static readonly float[] GameOverOtherWarnings = { 5f };

		/// <summary>Further away than this, the warnings start over, in miles.</summary>
		public const float GameOverRearmMiles = 8f;

		/// <summary>Says a distance once each time it gets below the next of a few limits.</summary>
		public sealed class DistanceCalls
		{
			private readonly float[] limits;
			private readonly float rearmMiles;
			private int passed;

			/// <param name="limits">The limits, furthest first.</param>
			/// <param name="rearmMiles">Beyond this they start over.</param>
			public DistanceCalls(float[] limits, float rearmMiles)
			{
				this.limits = limits;
				this.rearmMiles = rearmMiles;
			}

			/// <summary>True if this distance should be said now.</summary>
			public bool due(float miles)
			{
				if (miles > rearmMiles)
					passed = 0;
				int n = 0;
				while (n < limits.Length && miles <= limits[n])
					n++;
				bool closer = n > passed;
				passed = Math.Max(passed, n);
				return closer;
			}
		}

		/// <summary>
		/// Who has entered an area. Something that was in it when it first appeared, such as a pilot on a runway inside it, only
		/// counts once it has left and come back.
		/// </summary>
		public sealed class AreaEntries
		{
			private readonly HashSet<Object> beenOutside = new HashSet<Object>();

			/// <summary>True if this one has been outside, and so counts when it's inside.</summary>
			public bool counts(Object who, StrikeArea area, float x, float y)
			{
				if (!area.contains(x, y))
					beenOutside.Add(who);
				return beenOutside.Contains(who);
			}
		}

		/// <summary>
		/// Where the mission's areas are, for the status: from the pilot at (<paramref name="x"/>, <paramref name="y"/>), or only their sectors
		/// without one. Empty for a mission without any.
		/// </summary>
		public static String areasStatus(StrikeMissionSpec spec, bool objectivesDone, float? x = null, float? y = null)
		{
			String s = "";
			if (spec.goalArea != null)
				s = " " + (objectivesDone ? "Objectives complete, so go to the goal area: " : "Goal area, for when the rest is done: ") + where(spec.goalArea, x, y) + ".";
			if (spec.gameOverArea != null)
				s += " Game over area: " + where(spec.gameOverArea, x, y) + ".";
			return s;
		}

		private static String where(StrikeArea a, float? x, float? y)
		{
			return a.spoken + (x == null || y == null ? "" : a.contains(x.Value, y.Value) ? ", you're in it" : ", " + a.from(x.Value, y.Value));
		}

		/// <summary>True if the outcome is a win.</summary>
		public static bool isWin(Outcome o)
		{
			return o == Outcome.won;
		}

		/// <summary>What the game says as the mission starts: its name, briefing, goal and the keys that matter.</summary>
		/// <param name="statusKey">The key that says how the mission is going, such as "F5", or null.</param>
		/// <param name="helpKey">The key help key, such as "H", or null.</param>
		/// <param name="squadKey">The squad menu key, such as "S", or null when no allies are flying.</param>
		/// <param name="enemySkill">How good the enemies are, or null for what the mission says. Only said when it isn't normal and the mission has enemy ground targets or ships.</param>
		/// <param name="dispatchKey">The dispatch menu key, such as "D", or null. Only said when there is more than one ally to choose from.</param>
		/// <param name="phone">True on a phone, which has no keys: says where the commands are in its menu instead.</param>
		/// <param name="leader">In a co-op strike with allies, the pilot who gives them orders when that is another one, or null.</param>
		/// <param name="online">True in a co-op strike.</param>
		public static String briefing(StrikeMissionSpec spec, String statusKey, String helpKey, String squadKey = null, String dispatchKey = null,
			StrikeMissionSpec.Skill? enemySkill = null, bool phone = false, String leader = null, bool online = false)
		{
			StringBuilder s = new StringBuilder();
			s.Append("Strike mission: ").Append(spec.name).Append(". ");
			String text = spec.briefing.Length > 0 ? spec.briefing : StrikeEditorPresets.autoBriefing(spec);
			if (text.Length > 0)
				s.Append(endSentence(text)).Append(' ');
			// The game says this rather than the briefing, because an older server has a co-op strike fly without them.
			if ((squadKey != null || leader != null) && spec.briefing.Length > 0)
				s.Append(StrikeEditorPresets.alliesBriefing(spec)).Append(' ');
			if (leader != null)
				s.Append(leader).Append(" leads the squad and gives your allies their orders. ");
			s.Append(goalText(spec, online)).Append(' ');
			if (spec.hasMarks)
				s.Append("You hear which targets are " + (!spec.hasDontKill ? "must kill" : !spec.hasMustKill ? "don't kill" : "must kill or don't kill") + " when you choose one to lock on to. ");
			if (spec.night)
				s.Append($"It's night, so your radar only picks things up within {(int)NightRadarMiles} miles. ");
			StrikeMissionSpec.Skill skill = enemySkill ?? spec.enemySkill;
			if (skill != StrikeMissionSpec.Skill.normal && spec.hasEnemySurface)
				s.Append($"Enemy skill is {skill} for ground targets and ships. ");
			if (phone)
			{
				s.Append("Tap with three fingers for the menu of commands. Mission objective, under Readouts, says how the mission is going. ");
				if (squadKey != null)
					s.Append("The squad menu, under Weapons and targets, commands your allies"
						+ (spec.allyCount > 1 ? ", and the dispatch menu commands some of them. " : ". "));
				s.Append("Take off when you're ready.");
				return s.ToString();
			}
			if (statusKey != null)
				s.Append($"Press {statusKey} to hear how the mission is going. ");
			if (squadKey != null)
				s.Append($"Press {squadKey} for the squad menu, to command your allies"
					+ (dispatchKey != null && spec.allyCount > 1 ? $", or {dispatchKey} to command some of them. " : ". "));
			if (helpKey != null)
				s.Append($"Press {helpKey} to hear what your last keys did. ");
			s.Append("Take off when you're ready.");
			return s.ToString();
		}

		/// <summary>
		/// What a pilot shot down in a co-op strike with respawns hears about coming back: how long to wait
		/// (<paramref name="seconds"/>, 0 for now) and how many respawns they have (-1 for no limit).
		/// </summary>
		public static String respawnText(int seconds, int left, bool phone = false)
		{
			if (left == 0)
				return "You have no respawns left.";
			String s = seconds > 0 ? $"You can respawn in {spokenTime(TimeSpan.FromSeconds(seconds))}." : (phone ? "Double tap" : "Press Enter") + " to respawn.";
			if (left > 0)
				s += $" You have {count(left, "respawn", "respawns")} left.";
			return s;
		}

		/// <summary>Said after the briefing of a co-op strike with respawns, or empty for one without.</summary>
		public static String respawnBriefing(StrikeMissionSpec spec)
		{
			if (spec.respawns == 0)
				return "";
			return " If you're shot down, you can respawn after " + StrikeEditorPresets.respawnTime(spec.respawnSeconds)
				+ (spec.respawns > 0 ? ", up to " + count(spec.respawns, "time", "times") : "") + ".";
		}

		/// <summary>Said before the briefing to a pilot who joins a co-op strike under way.</summary>
		/// <param name="requiredDestroyed">How many of those had to be destroyed.</param>
		public static String partwayBriefing(StrikeMissionSpec spec, double elapsedMinutes, int destroyed, int alliesLost = 0, int requiredDestroyed = 0)
		{
			String s = "You're joining this mission partway. It started " + (elapsedMinutes < 1 ? "less than a minute" : count((int)elapsedMinutes, "minute", "minutes"))
				+ $" ago, and {destroyed} of {count(spec.placedEnemyCount, "enemy", "enemies")} {(destroyed == 1 ? "is" : "are")} destroyed{(spec.hasMustKill ? $", with {requiredDestroyed} of the {count(spec.requiredCount, "must kill target", "must kill targets")}" : "")}. ";
			if (alliesLost > 0)
				s += $"You have lost {count(alliesLost, "ally", "allies")}. ";
			if (spec.timeLimit > 0f)
				s += "Time left: " + spokenTime(TimeSpan.FromSeconds(Math.Max(0, Math.Round((spec.timeLimit - elapsedMinutes) * 60)))) + ". ";
			return s;
		}

		/// <summary>The goal in a few sentences, such as "Destroy all 4 enemies."</summary>
		/// <param name="online">True in a co-op strike, which says who has to reach a goal area.</param>
		public static String goalText(StrikeMissionSpec spec, bool online = false)
		{
			String time = spec.timeLimit > 0f ? spokenMinutes(spec.timeLimit) : null;
			String targets = targetsText(spec);
			String s;
			if (spec.goal == StrikeMissionSpec.Goal.defend)
			{
				s = "Defend the aircraft carrier: attackers that get within " + (int)CarrierAttackMiles + " miles of it fire on it. Don't let them sink it.";
				s += time != null ? $" Hold out for {time}, or destroy {targets}." : $" Destroy {targets}{(spec.goalArea == null ? " to win" : "")}.";
			}
			else if (spec.goal == StrikeMissionSpec.Goal.escort)
			{
				s = $"Escort the convoy: {convoySpoken(spec)}. ";
				s += spec.convoyCount == 1 ? "It has to get there." : "At least one truck has to get there, and the mission goes on until all that are left have.";
				if (spec.hasMustKill)
					s += $" Also destroy {targets}.";
				if (time != null && spec.goalArea == null)
					s += $" You have {time}.";
			}
			else
				s = "Destroy " + targets + (time != null && spec.goalArea == null ? $" within {time}." : ".");
			if (spec.goalArea != null)
			{
				s += $" Then go to the goal area to win: {spec.goalArea.placeSpoken}.";
				if (online)
					s += spec.goalArea.everyone ? " Every pilot still flying has to be there at the same time." : " One pilot is enough.";
				if (time != null && spec.goal != StrikeMissionSpec.Goal.defend)
					s += $" You have {time} for all of it.";
			}
			if (spec.hasMustKill)
			{
				s += $" Must kill: {spec.markedSpoken(StrikeMissionSpec.Mark.mustKill)}.";
				if (spec.placements.Exists(p => !p.isFriendly && p.mark == StrikeMissionSpec.Mark.normal))
					s += " The other enemies are optional.";
			}
			if (spec.hasEnemyCarrier)
				s += " The fighters that the enemy carrier launches are extra: they don't have to be destroyed, and it stops launching them once you sink it.";
			if (spec.hasDontKill)
				s += $" Don't kill: {spec.markedSpoken(StrikeMissionSpec.Mark.dontKill)}. " + dontKillRule(spec.dontKillFor);
			if (spec.gameOverArea != null)
				s += $" Game over area: {spec.gameOverArea.placeSpoken}. The mission fails when {spec.gameOverArea.setOffBy(!online)} enter it.";
			return s;
		}

		/// <summary>Where an escort mission's trucks are going: "4 allied trucks drive to sector C 12, 30 miles out on course 45".</summary>
		private static String convoySpoken(StrikeMissionSpec spec)
		{
			SortedDictionary<String, int> to = new SortedDictionary<String, int>(StringComparer.Ordinal);
			foreach (StrikeMissionSpec.Placement p in spec.placements)
				if (p.kind == StrikeMissionSpec.Kind.allytruck)
					to[p.destination] = (to.TryGetValue(p.destination, out int n) ? n : 0) + p.count;
			List<String> parts = new List<String>();
			foreach (KeyValuePair<String, int> d in to)
				parts.Add(count(d.Value, "allied truck drives", "allied trucks drive") + " to " + StrikeArea.at(d.Key).placeSpoken);
			return join(parts);
		}

		/// <summary>What has to be destroyed: "all 4 enemies", "all 2 must kill targets".</summary>
		private static String targetsText(StrikeMissionSpec spec)
		{
			int n = spec.requiredCount;
			if (spec.hasMustKill)
				return "the " + count(n, "must kill target", "must kill targets");
			return "all " + count(n, "enemy", "enemies") + (spec.hasDontKill ? " not marked don't kill" : "");
		}

		/// <summary>When destroying a don't kill target loses the mission, as a sentence.</summary>
		public static String dontKillRule(StrikeMissionSpec.DontKillFor w)
		{
			switch (w)
			{
				case StrikeMissionSpec.DontKillFor.pilots: return "The mission fails if a pilot destroys one.";
				case StrikeMissionSpec.DontKillFor.anyone: return "The mission fails if one is destroyed, whoever does it.";
				default: return "The mission fails if a pilot or an ally destroys one.";
			}
		}

		/// <summary>How the mission is going, for the status key: what's left and the time.</summary>
		/// <param name="left">Enemies left by kind, not counting waves still to come.</param>
		/// <param name="wavesToCome">Enemies in waves that haven't arrived yet.</param>
		public static String status(StrikeMissionSpec spec, IDictionary<StrikeMissionSpec.Kind, int> left, int wavesToCome,
			double elapsedMinutes, float nearestAttackerMiles, int carrierHealthPercent = -1)
		{
			EnemiesLeft all = new EnemiesLeft { toCome = wavesToCome };
			foreach (KeyValuePair<StrikeMissionSpec.Kind, int> k in left)
				all.add(StrikeMissionSpec.Mark.normal, k.Key, k.Value);
			return status(spec, all, elapsedMinutes, nearestAttackerMiles, carrierHealthPercent);
		}

		/// <summary>The enemies left, by mark and kind, for the status.</summary>
		public sealed class EnemiesLeft
		{
			/// <summary>Enemies in waves that haven't arrived yet, and how many of them are must kill.</summary>
			public int toCome, mustKillToCome;
			/// <summary>Fighters an enemy carrier has launched, and how many more it has. They never have to be destroyed.</summary>
			public int launched, aboard;
			private readonly Dictionary<StrikeMissionSpec.Mark, SortedDictionary<StrikeMissionSpec.Kind, int>> here =
				new Dictionary<StrikeMissionSpec.Mark, SortedDictionary<StrikeMissionSpec.Kind, int>>();

			public void add(StrikeMissionSpec.Mark mark, StrikeMissionSpec.Kind kind, int n = 1)
			{
				if (n <= 0)
					return;
				if (!here.TryGetValue(mark, out SortedDictionary<StrikeMissionSpec.Kind, int> kinds))
					here[mark] = kinds = new SortedDictionary<StrikeMissionSpec.Kind, int>();
				kinds[kind] = (kinds.TryGetValue(kind, out int before) ? before : 0) + n;
			}

			public void addToCome(StrikeMissionSpec.Mark mark, int n = 1)
			{
				toCome += n;
				if (mark == StrikeMissionSpec.Mark.mustKill)
					mustKillToCome += n;
			}

			/// <summary>"2 tanks and 1 chopper", or "" for none.</summary>
			public String spoken(StrikeMissionSpec.Mark mark)
			{
				List<String> parts = new List<String>();
				if (here.TryGetValue(mark, out SortedDictionary<StrikeMissionSpec.Kind, int> kinds))
					foreach (KeyValuePair<StrikeMissionSpec.Kind, int> k in kinds)
						parts.Add(k.Value + " " + StrikeMissionSpec.kindName(k.Key, k.Value != 1));
				return join(parts);
			}
		}

		/// <summary>How the mission is going, with must kill and don't kill targets apart from the others.</summary>
		public static String status(StrikeMissionSpec spec, EnemiesLeft left, double elapsedMinutes, float nearestAttackerMiles, int carrierHealthPercent = -1)
		{
			StringBuilder s = new StringBuilder();
			String must = left.spoken(StrikeMissionSpec.Mark.mustKill), normal = left.spoken(StrikeMissionSpec.Mark.normal), dont = left.spoken(StrikeMissionSpec.Mark.dontKill);
			if (must.Length + normal.Length + dont.Length == 0)
				s.Append(left.launched > 0 ? "" : "No enemies left in the area. ");
			else if (spec.goal == StrikeMissionSpec.Goal.escort && !spec.hasMustKill)
				s.Append(normal.Length > 0 ? "Enemies: " + normal + ". " : "");
			else if (spec.hasMustKill)
			{
				s.Append(must.Length > 0 ? "Must kill: " + must + " left. " : "No must kill targets left in the area. ");
				if (normal.Length > 0)
					s.Append("Optional: " + normal + ". ");
			}
			else
				s.Append(normal.Length > 0 ? normal + " left. " : "No enemies left to destroy in the area. ");
			if (dont.Length > 0)
				s.Append("Don't kill: " + dont + ". ");
			if (left.launched > 0)
				s.Append(count(left.launched, "fighter", "fighters") + " from the enemy carrier in the air. ");
			if (left.aboard > 0)
				s.Append("It has " + left.aboard + " more to launch. ");
			if (left.toCome > 0)
				s.Append(count(left.toCome, "more enemy is", "more enemies are") + " on the way"
					+ (left.mustKillToCome > 0 ? ", " + left.mustKillToCome + " must kill" : "") + ". ");
			if (spec.goal == StrikeMissionSpec.Goal.defend && nearestAttackerMiles < 1000f)
				s.Append($"Nearest attacker is {Math.Round(nearestAttackerMiles, 1).ToString(System.Globalization.CultureInfo.InvariantCulture)} miles from the carrier. ");
			if (carrierHealthPercent >= 0)
				s.Append($"Carrier health {carrierHealthPercent} percent. ");
			if (heldOut(spec, elapsedMinutes))
				s.Append("You held out long enough.");
			else if (spec.timeLimit > 0f)
			{
				double leftMin = Math.Max(0.0, spec.timeLimit - elapsedMinutes);
				s.Append(spokenTime(TimeSpan.FromMinutes(leftMin))).Append(" left.");
			}
			else
				s.Append(spokenTime(TimeSpan.FromMinutes(elapsedMinutes))).Append(" flown.");
			return s.ToString().Trim();
		}

		/// <summary>What the game says when the mission ends.</summary>
		/// <param name="destroyed">How many enemies the player destroyed.</param>
		/// <param name="byAllies">How many the allies destroyed.</param>
		/// <param name="byEachOther">How many went down to shots from their own side.</param>
		/// <param name="dontKillReason">For a don't kill target destroyed or the game over area entered: what happened (StrikeMissionSpec.dontKillDestroyed, StrikeArea.entered).</param>
		public static String summary(StrikeMissionSpec spec, Outcome outcome, int destroyed, TimeSpan elapsed, int byAllies = 0, int byEachOther = 0, String dontKillReason = null)
		{
			String took = spokenTime(elapsed);
			String kills = $"You destroyed {count(destroyed, "enemy", "enemies")}{(byAllies > 0 ? $"{(byEachOther > 0 ? "," : " and")} your allies destroyed {byAllies}" : "")}"
				+ (byEachOther > 0 ? $" and {count(byEachOther, "was", "were")} hit by their own side" : "");
			switch (outcome)
			{
				case Outcome.won:
					return "Mission complete! " + (spec.success.Length > 0 ? endSentence(spec.success) + " " : "")
						+ kills + $" in {took}. Start a new game to fly it again, or choose another mission under Mode selection.";
				case Outcome.outOfTime:
					return "Mission failed: time ran out. " + failText(spec) + kills + ".";
				case Outcome.carrierReached:
					return "Mission failed: the carrier was sunk. " + failText(spec) + kills + ".";
				case Outcome.dontKillDestroyed:
					return $"Mission failed: {dontKillReason ?? "a target marked don't kill was destroyed"}. " + failText(spec) + kills + $" in {took}.";
				case Outcome.gameOverArea:
					return $"Mission failed: {dontKillReason ?? "the game over area was entered"}. " + failText(spec) + kills + $" in {took}.";
				case Outcome.convoyLost:
					return "Mission failed: the convoy was destroyed. " + failText(spec) + kills + $" in {took}.";
				case Outcome.landedEarly:
					return "Mission incomplete: you landed before finishing. " + kills + $" in {took}.";
				default:
					return "Mission failed: your jet went down. " + failText(spec) + kills + $" in {took}.";
			}
		}

		/// <summary>Said when an enemy is destroyed, such as "SAM battery destroyed. 3 enemies left."</summary>
		public static String destroyedText(StrikeMissionSpec.Kind kind, int enemiesLeft)
		{
			String what = StrikeMissionSpec.kindName(kind, false);
			what = Char.ToUpperInvariant(what[0]) + what.Substring(1);
			if (what.StartsWith("Sam"))
				what = "SAM" + what.Substring(3);
			if (enemiesLeft <= 0)
				return what + " destroyed.";
			return $"{what} destroyed. {count(enemiesLeft, "enemy", "enemies")} left.";
		}

		/// <summary>
		/// Said when an enemy with this mark is destroyed, such as "Must kill tank destroyed. 2 must kill targets left.", "Optional
		/// tank destroyed. ..." or "Don't kill tank destroyed! ...". The same as above in a mission without marks.
		/// <paramref name="left"/> is how many still have to be destroyed.
		/// </summary>
		public static String destroyedText(StrikeMissionSpec spec, StrikeMissionSpec.Mark mark, StrikeMissionSpec.Kind kind, int left)
		{
			if (!spec.hasMarks)
				return destroyedText(kind, left);
			String s;
			if (mark == StrikeMissionSpec.Mark.normal && !spec.hasMustKill)
				s = destroyedText(kind, 0);
			else
				s = (mark == StrikeMissionSpec.Mark.mustKill ? "Must kill " : mark == StrikeMissionSpec.Mark.dontKill ? "Don't kill " : "Optional ")
					+ StrikeMissionSpec.kindName(kind, false) + " destroyed" + (mark == StrikeMissionSpec.Mark.dontKill ? "!" : ".");
			if (left > 0)
				s += " " + (spec.hasMustKill ? count(left, "must kill target", "must kill targets") + " left." : count(left, "enemy", "enemies") + " left to destroy.");
			return s;
		}

		/// <summary>Why this server can't take a mission, or null if it can: one from before Jan 2027 doesn't know must kill and don't kill targets.</summary>
		public static String marksOnline(StrikeMissionSpec spec, bool serverKnowsMarks)
		{
			return serverKnowsMarks || !spec.hasMarks ? null
				: "This server is an older version, so it doesn't take missions with must kill or don't kill targets.";
		}

		/// <summary>Why this server can't take a mission, or null if it can: one from before areas doesn't know them.</summary>
		public static String areasOnline(StrikeMissionSpec spec, bool serverKnowsAreas)
		{
			return serverKnowsAreas || !spec.hasAreas ? null
				: "This server is an older version, so it doesn't take missions with a goal area or a game over area.";
		}

		/// <summary>Why this server can't take a mission, or null if it can: one from before bombers, trucks and enemy carriers doesn't know them.</summary>
		public static String unitsOnline(StrikeMissionSpec spec, bool serverKnowsUnits)
		{
			return serverKnowsUnits || !spec.hasNewUnits ? null
				: "This server is an older version, so it doesn't take missions with bombers, trucks or enemy carriers.";
		}

		/// <summary>
		/// Why this server can't take a host's own mission, or null if it can: one from before Dec 31 2026 refuses more than 60
		/// objects. <paramref name="sent"/> is the mission as it would be sent, without what the server doesn't know.
		/// </summary>
		public static String tooBigOnline(StrikeMissionSpec sent, bool serverKnowsBig)
		{
			return serverKnowsBig || !sent.isBig ? null
				: $"This server is an older version, so it only takes missions with up to {StrikeMissionSpec.OldMaxObjects} objects, and this one has {sent.objectCount}.";
		}

		/// <summary>
		/// What changes when this mission is flown in co-op, or null if nothing does: servers from before allies in co-op
		/// leave them out, those from before jets for enemy fighters give them all the F-16, those from before enemy skill make it normal, and
		/// those from before realistic choppers make them classic, and those from before ranks and groups have neither.
		/// </summary>
		public static String onlineChanges(StrikeMissionSpec spec, bool serverKnowsJets, bool serverKnowsSkill = true, bool serverKnowsRealistic = true, bool serverKnowsRanks = true, bool serverKnowsAllies = true)
		{
			String s = null;
			if (!serverKnowsAllies && spec.hasAllies)
				s = "This server is an older version, so this mission will be flown without its "
					+ (spec.allyCount + spec.alliedGroundCount == 1 ? spec.alliesSpoken().Substring(2) : spec.alliesSpoken()) + ".";
			if (!serverKnowsJets && spec.hasEnemyJets)
				s = (s == null ? "" : s + " ") + "This server is an older version, so all the enemy fighters will fly the F-16.";
			if (!serverKnowsSkill && spec.enemySkill != StrikeMissionSpec.Skill.normal)
				s = (s == null ? "" : s + " ") + "This server is an older version, so the enemy skill will be normal.";
			if (!serverKnowsRealistic && spec.hasRealisticChoppers)
				s = (s == null ? "" : s + " ") + "This server is an older version, so the enemy choppers will be classic, not realistic.";
			if (!serverKnowsRanks && (spec.hasRanks || spec.groups.Count > 0))
				s = (s == null ? "" : s + " ") + "This server is an older version, so "
					+ (spec.hasRanks && spec.groups.Count > 0 ? "all the enemy pilots will be regular, and the enemies won't act as groups."
					: spec.hasRanks ? "all the enemy pilots will be regular." : "the enemies won't act as groups.");
			return s;
		}

		/// <summary>Said when a wave arrives, such as "Radar contact: 2 fighters inbound from course 10."</summary>
		public static String waveText(StrikeMissionSpec.Placement p)
		{
			if (p.launchedBy != null)
				return "The enemy carrier launched " + StrikeMissionSpec.groupName(p) + ".";
			String mark = p.mark == StrikeMissionSpec.Mark.normal ? "" : ", " + StrikeMissionSpec.markName(p.mark) + ",";
			return $"Radar contact: {StrikeMissionSpec.groupName(p)}{mark} inbound, course {p.course} from the runway, {(int)Math.Round(p.miles)} miles{(p.sector != null ? ", " + p.whereText : "")}.";
		}

		private static String failText(StrikeMissionSpec spec)
		{
			return spec.failure.Length > 0 ? endSentence(spec.failure) + " " : "";
		}

		private static String endSentence(String s)
		{
			s = s.Trim();
			if (s.Length == 0)
				return s;
			char last = s[s.Length - 1];
			return last == '.' || last == '!' || last == '?' ? s : s + ".";
		}

		private static String count(int n, String one, String many)
		{
			return n + " " + (n == 1 ? one : many);
		}

		private static String join(List<String> parts)
		{
			if (parts.Count == 0)
				return "";
			if (parts.Count == 1)
				return parts[0];
			return String.Join(", ", parts.GetRange(0, parts.Count - 1)) + " and " + parts[parts.Count - 1];
		}

		/// <summary>
		/// The group enemy number <paramref name="index"/> belongs to (enemies are numbered in file order, as the
		/// server counts them), or null for a number the mission doesn't have.
		/// </summary>
		public static StrikeMissionSpec.Placement enemyAt(StrikeMissionSpec spec, int index)
		{
			return spec?.enemyAt(index);
		}

		/// <summary>
		/// A co-op strike as a spectator hears it, from the mission file alone: who is left by kind (waves that have
		/// arrived by <paramref name="elapsedMinutes"/> count, later ones are "on the way") and the clock.
		/// <paramref name="destroyed"/> holds the numbers of the enemies destroyed so far.
		/// </summary>
		public static String watchStatus(StrikeMissionSpec spec, ICollection<int> destroyed, double elapsedMinutes)
		{
			EnemiesLeft left = new EnemiesLeft();
			int index = 0;
			foreach (StrikeMissionSpec.Placement p in spec.lines)
			{
				if (p.isFriendly)
					continue;
				for (int i = 0; i < p.count; i++, index++)
				{
					if (destroyed.Contains(index))
						continue;
					if (p.launchedBy != null)
					{
						if (p.after > elapsedMinutes)
							left.aboard++;
						else
							left.launched++;
					}
					else if (p.after > elapsedMinutes)
						left.addToCome(p.mark);
					else
						left.add(p.mark, p.kind);
				}
			}
			return status(spec, left, elapsedMinutes, Single.MaxValue)
				+ areasStatus(spec, objectivesDone(spec, spec.requiredCount - spec.requiredAmong(destroyed), elapsedMinutes));
		}

		/// <summary>Minutes as said aloud, such as "5 minutes" or "1 minute 30 seconds".</summary>
		public static String spokenMinutes(float minutes)
		{
			return spokenTime(TimeSpan.FromMinutes(minutes));
		}

		/// <summary>A duration as said aloud, such as "2 minutes 5 seconds".</summary>
		public static String spokenTime(TimeSpan t)
		{
			return PracticeRange.spokenTime(t);
		}
	}
}
