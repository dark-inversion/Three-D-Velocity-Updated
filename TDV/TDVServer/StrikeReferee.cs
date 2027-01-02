/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*
* Changes (2026): New file. Keeps score in an online co-op strike and decides how it ends.
* Changes (Dec 21 2026): the carrier can be sunk (carrierSunk); the first game to report it counts, and a defend
* mission is lost then. Before, a game reported an attacker within 2 miles of it.
* Changes (Dec 22 2026): respawns. It counts how often each shot-down pilot may come back and how long they wait, and
* a strike with no pilots flying goes on while one of them still can.
* Changes (Dec 29 2026): the mission can set how long they wait.
* Changes (Dec 30 2026): enemies the mission's allies destroy.
* Changes (Jan 2 2027): must kill and don't kill targets.
* Changes (Jan 2 2027): a goal area and a game over area.
*/
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TDV;

namespace TDVServer
{
	/// <summary>What cmd_strikeRespawn tells a shot-down pilot's game. The game's StrikeMission.serverRespawn uses the same numbers.</summary>
	public enum StrikeRespawnStatus : byte
	{
		/// <summary>Still down. The seconds say when they may come back; with no respawns left they can't.</summary>
		waiting = 0,
		/// <summary>They're back: their game makes them a new jet.</summary>
		back = 1
	}

	/// <summary>
	/// The server's side of a co-op strike (GameType coopStrike). Every pilot's game flies the same mission file;
	/// each enemy has a number (see <see cref="StrikeMissionSpec.enemyCount"/>, in file order). When a game destroys
	/// one it says which, the first report counts, and everyone else's copy goes too. The server keeps the clock and
	/// decides the end: every enemy that has to be destroyed gone, a don't kill target destroyed, time up, the carrier sunk (defend missions), or no pilots left.
	/// Kept free of networking so the tests can check it.
	/// </summary>
	public sealed class StrikeReferee
	{
		public enum Outcome
		{
			none,
			won,
			outOfTime,
			carrierReached,
			allDown,
			/// <summary>A don't kill target was destroyed by someone it applies to.</summary>
			dontKillDestroyed,
			/// <summary>Somebody it applies to entered the game over area.</summary>
			gameOverArea,
			/// <summary>None of the trucks of an escort mission are left.</summary>
			convoyLost
		}

		public readonly StrikeMissionSpec mission;
		private readonly bool[] destroyed;
		private readonly Dictionary<string, int> byPilot = new Dictionary<string, int>(StringComparer.Ordinal);
		private DateTime startedAt = DateTime.MinValue;
		private bool carrierReached;

		public StrikeReferee(StrikeMissionSpec mission)
		{
			this.mission = mission;
			destroyed = new bool[mission.enemyCount];
		}

		public bool started { get { return startedAt != DateTime.MinValue; } }
		/// <summary>How many enemies there are to speak of: of the fighters an enemy carrier launches, only those destroyed count.</summary>
		public int total { get { return mission.placedEnemyCount + destroyedIndices(false).Count(i => i >= mission.placedEnemyCount); } }
		public int destroyedCount { get { return destroyed.Count(d => d); } }
		/// <summary>How many of the enemies destroyed had to be.</summary>
		public int requiredDestroyed { get { return mission.requiredAmong(destroyedIndices()); } }
		private bool allRequiredDestroyed { get { return destroyed.Length > 0 && requiredDestroyed >= mission.requiredCount && (mission.goal != StrikeMissionSpec.Goal.escort || convoyThere); } }

		private bool convoyThere, convoyLost;

		/// <summary>
		/// The game that flies the allies says every truck left of an escort mission's convoy has arrived (<paramref name="there"/>), or that
		/// none are left. The first of the two counts.
		/// </summary>
		public void convoy(bool there)
		{
			if (!started || mission.goal != StrikeMissionSpec.Goal.escort || convoyThere || convoyLost)
				return;
			convoyThere = there;
			convoyLost = !there;
		}

		// Fighters that a sunk enemy carrier never launched. Games are told they're gone, but nobody destroyed them.
		private readonly HashSet<int> neverLaunched = new HashSet<int>();
		private string dontKillReason; // how a don't kill target was lost, or null

		public void begin(DateTime now)
		{
			if (!started)
				startedAt = now;
		}

		/// <summary>
		/// A game says enemy number <paramref name="index"/> was destroyed by <paramref name="pilot"/>.
		/// True if it counts (the first report of an enemy that exists, after the start).
		/// </summary>
		public bool destroy(int index, string pilot, DateTime? now = null)
		{
			if (!started || index < 0 || index >= destroyed.Length || destroyed[index])
				return false;
			destroyed[index] = true;
			byPilot.TryGetValue(pilot, out int n);
			byPilot[pilot] = n + 1;
			neverLaunched.UnionWith(mission.neverLaunched(index, minutes(now ?? DateTime.UtcNow)));
			noteDontKill(index, StrikeMissionSpec.Destroyer.pilot, pilot);
			return true;
		}

		/// <summary>The mission is lost if this was a don't kill target, unless it was already won.</summary>
		private void noteDontKill(int index, StrikeMissionSpec.Destroyer by, string who)
		{
			StrikeMissionSpec.Placement p = mission.enemyAt(index);
			if (dontKillReason == null && mission.losesMission(p.mark, by) && !(allRequiredDestroyed && mission.goalArea == null))
				dontKillReason = StrikeMissionSpec.dontKillDestroyed(p.kind, who);
		}

		private string gameOverReason;

		/// <summary>
		/// A game says somebody entered the game over area: the pilot <paramref name="pilot"/>, an ally, or enemy number
		/// <paramref name="enemy"/> (then <paramref name="who"/> is nobody). The mission is lost if the area applies to them.
		/// </summary>
		public void enteredGameOver(StrikeMissionSpec.Destroyer who, int enemy, string pilot)
		{
			StrikeArea area = mission.gameOverArea;
			if (!started || area == null || gameOverReason != null)
				return;
			if (who == StrikeMissionSpec.Destroyer.pilot && area.pilots)
				gameOverReason = StrikeArea.entered(pilot);
			else if (who == StrikeMissionSpec.Destroyer.ally && area.allies)
				gameOverReason = StrikeArea.entered("an ally");
			else if (who == StrikeMissionSpec.Destroyer.nobody && enemy >= 0 && enemy < destroyed.Length && !destroyed[enemy] && area.isFor(mission.enemyAt(enemy).kind))
				gameOverReason = StrikeArea.entered(StrikeArea.anEnemy(mission.enemyAt(enemy).kind));
		}

		// The pilots in the goal area now, by pilotKey. Under a lock on downed.
		private readonly HashSet<string> inGoal = new HashSet<string>(StringComparer.Ordinal);

		/// <summary>A pilot entered or left the goal area. True if that's news.</summary>
		public bool inGoalArea(string tag, bool inside)
		{
			if (!started || mission.goalArea == null)
				return false;
			lock (downed)
				return inside ? inGoal.Add(tag) : inGoal.Remove(tag);
		}

		public int pilotsInGoalArea { get { lock (downed) return inGoal.Count; } }

		private bool goalReached(int pilots)
		{
			if (mission.goalArea == null)
				return true;
			int there = pilotsInGoalArea;
			return there > 0 && (!mission.goalArea.everyone || there >= pilots);
		}

		/// <summary>True once everything but reaching the goal area is done.</summary>
		public bool objectivesDone(DateTime now)
		{
			return started && (allRequiredDestroyed || heldOut(now));
		}

		private bool heldOut(DateTime now)
		{
			return mission.goal == StrikeMissionSpec.Goal.defend && mission.timeLimit > 0f && minutes(now) >= mission.timeLimit;
		}

		/// <summary>
		/// An enemy was destroyed by the mission's allies, or by nobody (it crashed, or its own side hit it). It counts for
		/// the mission, but no pilot gets credit for it.
		/// </summary>
		public bool destroyUncredited(int index, bool byAllies, DateTime? now = null)
		{
			if (!started || index < 0 || index >= destroyed.Length || destroyed[index])
				return false;
			destroyed[index] = true;
			if (byAllies)
				destroyedByAllies++;
			neverLaunched.UnionWith(mission.neverLaunched(index, minutes(now ?? DateTime.UtcNow)));
			noteDontKill(index, byAllies ? StrikeMissionSpec.Destroyer.ally : StrikeMissionSpec.Destroyer.nobody, byAllies ? "an ally" : null);
			return true;
		}

		/// <summary>How many enemies the allies destroyed.</summary>
		public int destroyedByAllies { get; private set; }

		/// <summary>The numbers of the enemies destroyed so far, and, unless <paramref name="all"/> is false, of the fighters that will never be launched.</summary>
		public List<int> destroyedIndices(bool all = true)
		{
			List<int> list = new List<int>();
			for (int i = 0; i < destroyed.Length; i++)
				if (destroyed[i] || (all && neverLaunched.Contains(i)))
					list.Add(i);
			return list;
		}

		/// <summary>How many enemies this pilot destroyed.</summary>
		public int destroyedBy(string pilot)
		{
			return byPilot.TryGetValue(pilot, out int n) ? n : 0;
		}

		private bool sunk;

		/// <summary>True once a game has said the carrier was sunk.</summary>
		public bool isCarrierSunk { get { return sunk; } }

		/// <summary>
		/// A game says the carrier was sunk (cmd_strikeCarrierReached; games before Dec 2026 sent it when an attacker
		/// got within 2 miles in a defend mission). True the first time, so the server can tell the other games.
		/// A defend mission is lost.
		/// </summary>
		public bool carrierSunk()
		{
			if (!started || !mission.hasCarrier || sunk)
				return false;
			sunk = true;
			if (mission.goal == StrikeMissionSpec.Goal.defend)
				carrierReached = true;
			return true;
		}

		/// <summary>
		/// How long a shot-down pilot watches before they can come back when the mission doesn't say, in seconds: 3 minutes, unless the
		/// TDV_STRIKE_RESPAWN_WAIT environment variable says otherwise (the tests use it to wait less).
		/// </summary>
		public static int RespawnWaitSeconds =
			int.TryParse(Environment.GetEnvironmentVariable("TDV_STRIKE_RESPAWN_WAIT"), out int wait) && wait >= 0 ? wait : StrikeMissionSpec.DefaultRespawnSeconds;

		/// <summary>How long a shot-down pilot waits in this mission, in seconds.</summary>
		private int respawnWait
		{
			get { return mission.hasOwnRespawnTime ? mission.respawnSeconds : RespawnWaitSeconds; }
		}

		private sealed class Down
		{
			public DateTime since;
			public bool canReturn;
			/// <summary>False once they left the strike. They can still join it again (<see cref="secondsToRejoin"/>).</summary>
			public bool here = true;
		}

		// Both by pilot (Game.pilotKey), and kept when a pilot leaves, so that leaving and joining again doesn't get round the
		// mission's respawns. The lobby's thread asks about them too, so they are used under a lock on downed.
		private readonly Dictionary<string, Down> downed = new Dictionary<string, Down>(StringComparer.Ordinal);
		private readonly Dictionary<string, int> respawnsUsed = new Dictionary<string, int>(StringComparer.Ordinal);

		/// <summary>The pilots who were in it as it started, by pilotKey, also used under a lock on downed.</summary>
		private readonly HashSet<string> flown = new HashSet<string>(StringComparer.Ordinal);

		/// <summary>A pilot is flying in the strike as it starts, so they may come back to it even if it's closed to new pilots.</summary>
		public void tookOff(string tag)
		{
			lock (downed)
				flown.Add(tag);
		}

		/// <summary>True if this pilot was in the strike when it started.</summary>
		public bool hasFlown(string tag)
		{
			lock (downed)
				return flown.Contains(tag);
		}

		/// <summary>How many respawns this pilot has left: 0 for none, StrikeMissionSpec.UnlimitedRespawns for no limit.</summary>
		public int respawnsLeft(string tag)
		{
			if (mission.respawns == StrikeMissionSpec.UnlimitedRespawns)
				return StrikeMissionSpec.UnlimitedRespawns;
			lock (downed)
			{
				respawnsUsed.TryGetValue(tag, out int used);
				return Math.Max(0, mission.respawns - used);
			}
		}

		/// <summary>
		/// A pilot was shot down and is watching. <paramref name="knowsRespawn"/> is false for a game from before
		/// respawns, whose pilot can't come back, so nobody waits for them.
		/// </summary>
		public void pilotDown(string tag, DateTime now, bool knowsRespawn)
		{
			lock (downed)
			{
				inGoal.Remove(tag);
				downed[tag] = new Down { since = now, canReturn = knowsRespawn && respawnsLeft(tag) != 0 };
			}
		}

		/// <summary>Seconds until this shot-down pilot may come back (0 for now), or -1 if they can't.</summary>
		public int secondsToRespawn(string tag, DateTime now)
		{
			lock (downed)
				return downed.TryGetValue(tag, out Down d) && d.here && d.canReturn ? secondsLeft(d, now) : -1;
		}

		private int secondsLeft(Down d, DateTime now)
		{
			return Math.Max(0, (int)Math.Ceiling(respawnWait - (now - d.since).TotalSeconds));
		}

		/// <summary>
		/// Seconds until this pilot may join the strike while it's under way: 0 for now, or -1 for not at all. One who was never
		/// shot down in it, or who left while flying, always may. One who was shot down waits as long as if they had stayed, and
		/// needs a respawn.
		/// </summary>
		public int secondsToRejoin(string tag, DateTime now)
		{
			lock (downed)
			{
				if (!downed.TryGetValue(tag, out Down d))
					return 0;
				return respawnsLeft(tag) == 0 ? -1 : secondsLeft(d, now);
			}
		}

		/// <summary>A pilot joins the strike while it's under way. Uses up a respawn if they had been shot down in it.</summary>
		public void rejoin(string tag)
		{
			lock (downed)
			{
				dropped.Remove(tag);
				if (downed.Remove(tag))
					useRespawn(tag);
			}
		}

		private void useRespawn(string tag)
		{
			respawnsUsed.TryGetValue(tag, out int used);
			respawnsUsed[tag] = used + 1;
		}

		/// <summary>A shot-down pilot comes back, using up one respawn. False if they may not, or not yet.</summary>
		public bool respawn(string tag, DateTime now)
		{
			lock (downed)
			{
				if (secondsToRespawn(tag, now) != 0)
					return false;
				downed.Remove(tag);
				useRespawn(tag);
				return true;
			}
		}

		/// <summary>A pilot or watcher left the strike, so nobody waits for them.</summary>
		public void leave(string tag)
		{
			lock (downed)
			{
				inGoal.Remove(tag);
				if (downed.TryGetValue(tag, out Down d))
					d.here = false;
			}
		}

		/// <summary>
		/// How long a strike goes on with nobody flying for a pilot whose connection dropped, in seconds: 2 minutes, unless the
		/// TDV_STRIKE_HOLD environment variable says otherwise (the tests use it to wait less).
		/// </summary>
		public static int HoldSeconds =
			int.TryParse(Environment.GetEnvironmentVariable("TDV_STRIKE_HOLD"), out int hold) && hold >= 0 ? hold : 120;

		// Pilots whose connection dropped, by pilotKey, and until when the strike waits for them. Under a lock on downed too.
		private readonly Dictionary<string, DateTime> dropped = new Dictionary<string, DateTime>(StringComparer.Ordinal);

		/// <summary>
		/// A pilot's connection dropped, or their game crashed. They get some time to come back, which starts when their wait to
		/// respawn is over if they had been shot down. Nobody waits for one who is out of respawns.
		/// </summary>
		public void lostConnection(string tag, DateTime now)
		{
			lock (downed)
			{
				int wait = secondsToRejoin(tag, now);
				if (wait >= 0)
					dropped[tag] = now.AddSeconds(wait + HoldSeconds);
			}
		}

		/// <summary>True while the strike waits for a pilot whose connection dropped.</summary>
		public bool holding(DateTime now)
		{
			lock (downed)
				return dropped.Values.Any(until => now < until);
		}

		/// <summary>True while a shot-down pilot who is still here has a respawn left.</summary>
		public bool someoneCanReturn { get { lock (downed) return downed.Values.Any(d => d.here && d.canReturn); } }

		public double minutes(DateTime now)
		{
			return started ? Math.Max(0, (now - startedAt).TotalMinutes) : 0;
		}

		/// <summary>How far along it is, for the list of games, such as "12 minutes in, 5 of 20 enemies destroyed".</summary>
		public string progress(DateTime now)
		{
			int whole = (int)minutes(now);
			return (whole == 0 ? "just started" : whole + (whole == 1 ? " minute in" : " minutes in"))
				+ ", " + destroyedCount + " of " + total + (total == 1 ? " enemy" : " enemies") + " destroyed" + mustKillProgress() + (mission.goalArea != null && objectivesDone(now) ? ", on the way to the goal area" : "");
		}

		/// <summary>", including 1 of 2 must kill targets", or nothing in a mission without any.</summary>
		private string mustKillProgress()
		{
			if (!mission.hasMustKill)
				return "";
			int n = mission.requiredCount;
			return ", including " + requiredDestroyed + " of " + n + " must kill " + (n == 1 ? "target" : "targets");
		}

		/// <summary>How the mission stands; <paramref name="pilots"/> is how many are still flying it.</summary>
		public Outcome check(DateTime now, int pilots)
		{
			if (!started)
				return Outcome.none;
			if (dontKillReason != null)
				return Outcome.dontKillDestroyed;
			if (gameOverReason != null)
				return Outcome.gameOverArea;
			if (convoyLost)
				return Outcome.convoyLost;
			if (allRequiredDestroyed && goalReached(pilots))
				return Outcome.won;
			if (carrierReached)
				return Outcome.carrierReached;
			if (heldOut(now) && goalReached(pilots))
				return Outcome.won;
			if (mission.goal != StrikeMissionSpec.Goal.defend && mission.timeLimit > 0f && minutes(now) >= mission.timeLimit)
				return Outcome.outOfTime;
			if (pilots <= 0 && !someoneCanReturn && !holding(now))
				return Outcome.allDown;
			return Outcome.none;
		}

		/// <summary>What everyone hears at the end, with who destroyed what.</summary>
		public string result(Outcome o, DateTime now)
		{
			string s;
			switch (o)
			{
				case Outcome.won:
					s = "Mission complete! " + sentence(mission.success);
					break;
				case Outcome.outOfTime:
					s = "Mission failed: time ran out. " + sentence(mission.failure);
					break;
				case Outcome.carrierReached:
					s = "Mission failed: the carrier was sunk. " + sentence(mission.failure);
					break;
				case Outcome.dontKillDestroyed:
					s = "Mission failed: " + dontKillReason + ". " + sentence(mission.failure);
					break;
				case Outcome.convoyLost:
					s = "Mission failed: the convoy was destroyed. " + sentence(mission.failure);
					break;
				case Outcome.gameOverArea:
					s = "Mission failed: " + gameOverReason + ". " + sentence(mission.failure);
					break;
				default:
					s = "Mission failed: no pilots are left. " + sentence(mission.failure);
					break;
			}
			s += "Your flight destroyed " + destroyedCount + " of " + total + (total == 1 ? " enemy" : " enemies") + mustKillProgress()
				+ (mission.hasMustKill ? ", in " : " in ") + spokenMinutes(minutes(now)) + ".";
			List<string> credits = byPilot.OrderByDescending(p => p.Value).ThenBy(p => p.Key, StringComparer.OrdinalIgnoreCase)
				.Select(p => p.Key + " " + p.Value).ToList();
			if (destroyedByAllies > 0)
				credits.Add("your allies " + destroyedByAllies);
			if (credits.Count > 0)
				s += " " + string.Join(", ", credits) + ".";
			return s;
		}

		/// <summary>Valor for a pilot: 2 for each enemy, and 10 more for a win.</summary>
		public int valorFor(string pilot, Outcome o)
		{
			return destroyedBy(pilot) * 2 + (o == Outcome.won ? 10 : 0);
		}

		private static string sentence(string s)
		{
			s = (s ?? "").Trim();
			if (s.Length == 0)
				return "";
			return s + (s.EndsWith(".") || s.EndsWith("!") || s.EndsWith("?") ? " " : ". ");
		}

		public static string spokenMinutes(double m)
		{
			int whole = (int)Math.Floor(m);
			int seconds = (int)Math.Round((m - whole) * 60);
			if (seconds == 60)
			{
				whole++;
				seconds = 0;
			}
			string text = whole > 0 ? whole + (whole == 1 ? " minute" : " minutes") : "";
			if (seconds > 0 || whole == 0)
				text += (text.Length > 0 ? " " : "") + seconds + (seconds == 1 ? " second" : " seconds");
			return text;
		}
	}
}
