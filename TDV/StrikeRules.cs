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
			landedEarly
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
			switch (kind) {
				case StrikeMissionSpec.Kind.battleship: return 25f;
				case StrikeMissionSpec.Kind.fighter: return 20f;
				case StrikeMissionSpec.Kind.chopper: return 15f;
				case StrikeMissionSpec.Kind.tank: return 10f;
				default: return 0f;
			}
		}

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
		/// <param name="enemiesLeft">Enemies still to destroy, counting waves that haven't arrived yet.</param>
		/// <param name="carrierSunk">True once the mission's carrier has been sunk.</param>
		/// <param name="elapsedMinutes">Minutes since the mission started.</param>
		public static Outcome decide(StrikeMissionSpec spec, bool playerDown, bool playerLanded, int enemiesLeft,
			bool carrierSunk, double elapsedMinutes)
		{
			if (playerDown)
				return Outcome.playerDown;
			if (enemiesLeft <= 0)
				return Outcome.won;
			if (spec.goal == StrikeMissionSpec.Goal.defend && carrierSunk)
				return Outcome.carrierReached;
			if (spec.timeLimit > 0f && elapsedMinutes >= spec.timeLimit)
				return spec.goal == StrikeMissionSpec.Goal.defend ? Outcome.won : Outcome.outOfTime;
			if (playerLanded)
				return Outcome.landedEarly;
			return Outcome.none;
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
		public static String briefing(StrikeMissionSpec spec, String statusKey, String helpKey, String squadKey = null, String dispatchKey = null,
			StrikeMissionSpec.Skill? enemySkill = null, bool phone = false, String leader = null)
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
			s.Append(goalText(spec)).Append(' ');
			if (spec.night)
				s.Append($"It's night, so your radar only picks things up within {(int)NightRadarMiles} miles. ");
			StrikeMissionSpec.Skill skill = enemySkill ?? spec.enemySkill;
			if (skill != StrikeMissionSpec.Skill.normal && spec.hasEnemySurface)
				s.Append($"Enemy skill is {skill} for ground targets and ships. ");
			if (phone) {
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
		public static String partwayBriefing(StrikeMissionSpec spec, double elapsedMinutes, int destroyed, int alliesLost = 0)
		{
			String s = "You're joining this mission partway. It started " + (elapsedMinutes < 1 ? "less than a minute" : count((int)elapsedMinutes, "minute", "minutes"))
				+ $" ago, and {destroyed} of {count(spec.enemyCount, "enemy", "enemies")} {(destroyed == 1 ? "is" : "are")} destroyed. ";
			if (alliesLost > 0)
				s += $"You have lost {count(alliesLost, "ally", "allies")}. ";
			if (spec.timeLimit > 0f)
				s += "Time left: " + spokenTime(TimeSpan.FromSeconds(Math.Max(0, Math.Round((spec.timeLimit - elapsedMinutes) * 60)))) + ". ";
			return s;
		}

		/// <summary>The goal in one or two sentences, such as "Destroy all 4 enemies."</summary>
		public static String goalText(StrikeMissionSpec spec)
		{
			int enemies = spec.enemyCount;
			String time = spec.timeLimit > 0f ? spokenMinutes(spec.timeLimit) : null;
			if (spec.goal == StrikeMissionSpec.Goal.defend) {
				String s = "Defend the aircraft carrier: attackers that get within " + (int)CarrierAttackMiles + " miles of it fire on it. Don't let them sink it.";
				if (time != null)
					return s + $" Hold out for {time}, or destroy all {count(enemies, "enemy", "enemies")}.";
				return s + $" Destroy all {count(enemies, "enemy", "enemies")} to win.";
			}
			if (time != null)
				return $"Destroy all {count(enemies, "enemy", "enemies")} within {time}.";
			return $"Destroy all {count(enemies, "enemy", "enemies")}.";
		}

		/// <summary>How the mission is going, for the status key: what's left and the time.</summary>
		/// <param name="left">Enemies left by kind, not counting waves still to come.</param>
		/// <param name="wavesToCome">Enemies in waves that haven't arrived yet.</param>
		public static String status(StrikeMissionSpec spec, IDictionary<StrikeMissionSpec.Kind, int> left, int wavesToCome,
			double elapsedMinutes, float nearestAttackerMiles, int carrierHealthPercent = -1)
		{
			StringBuilder s = new StringBuilder();
			List<String> parts = new List<String>();
			int total = 0;
			foreach (KeyValuePair<StrikeMissionSpec.Kind, int> k in left) {
				if (k.Value <= 0)
					continue;
				total += k.Value;
				parts.Add(k.Value + " " + StrikeMissionSpec.kindName(k.Key, k.Value != 1));
			}
			if (total == 0)
				s.Append("No enemies left in the area. ");
			else
				s.Append(join(parts)).Append(total == 1 ? " left. " : " left. ");
			if (wavesToCome > 0)
				s.Append($"{count(wavesToCome, "more enemy is", "more enemies are")} on the way. ");
			if (spec.goal == StrikeMissionSpec.Goal.defend && nearestAttackerMiles < 1000f)
				s.Append($"Nearest attacker is {Math.Round(nearestAttackerMiles, 1).ToString(System.Globalization.CultureInfo.InvariantCulture)} miles from the carrier. ");
			if (carrierHealthPercent >= 0)
				s.Append($"Carrier health {carrierHealthPercent} percent. ");
			if (spec.timeLimit > 0f) {
				double leftMin = Math.Max(0.0, spec.timeLimit - elapsedMinutes);
				s.Append(spokenTime(TimeSpan.FromMinutes(leftMin))).Append(" left.");
			} else
				s.Append(spokenTime(TimeSpan.FromMinutes(elapsedMinutes))).Append(" flown.");
			return s.ToString().Trim();
		}

		/// <summary>What the game says when the mission ends.</summary>
		/// <param name="destroyed">How many enemies the player destroyed.</param>
		/// <param name="byAllies">How many the allies destroyed.</param>
		/// <param name="byEachOther">How many went down to shots from their own side.</param>
		public static String summary(StrikeMissionSpec spec, Outcome outcome, int destroyed, TimeSpan elapsed, int byAllies = 0, int byEachOther = 0)
		{
			String took = spokenTime(elapsed);
			String kills = $"You destroyed {count(destroyed, "enemy", "enemies")}{(byAllies > 0 ? $"{(byEachOther > 0 ? "," : " and")} your allies destroyed {byAllies}" : "")}"
				+ (byEachOther > 0 ? $" and {count(byEachOther, "was", "were")} hit by their own side" : "");
			switch (outcome) {
				case Outcome.won:
					return "Mission complete! " + (spec.success.Length > 0 ? endSentence(spec.success) + " " : "")
						+ kills + $" in {took}. Start a new game to fly it again, or choose another mission under Mode selection.";
				case Outcome.outOfTime:
					return "Mission failed: time ran out. " + failText(spec) + kills + ".";
				case Outcome.carrierReached:
					return "Mission failed: the carrier was sunk. " + failText(spec) + kills + ".";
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
			return $"Radar contact: {StrikeMissionSpec.groupName(p)} inbound, course {p.course} from the runway, {(int)Math.Round(p.miles)} miles{(p.sector != null ? ", " + p.whereText : "")}.";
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
			SortedDictionary<StrikeMissionSpec.Kind, int> left = new SortedDictionary<StrikeMissionSpec.Kind, int>();
			int toCome = 0, index = 0;
			foreach (StrikeMissionSpec.Placement p in spec.placements) {
				if (p.isFriendly)
					continue;
				for (int i = 0; i < p.count; i++, index++) {
					if (destroyed.Contains(index))
						continue;
					if (p.after > elapsedMinutes)
						toCome++;
					else
						left[p.kind] = (left.TryGetValue(p.kind, out int k) ? k : 0) + 1;
				}
			}
			return status(spec, left, toCome, elapsedMinutes, Single.MaxValue);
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
