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
*/
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TDV;

namespace TDVServer
{
	/// <summary>
	/// The server's side of a co-op strike (GameType coopStrike). Every pilot's game flies the same mission file;
	/// each enemy has a number (see <see cref="StrikeMissionSpec.enemyCount"/>, in file order). When a game destroys
	/// one it says which, the first report counts, and everyone else's copy goes too. The server keeps the clock and
	/// decides the end: every enemy destroyed, time up, the carrier sunk (defend missions), or no pilots left.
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
			allDown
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
		public int total { get { return destroyed.Length; } }
		public int destroyedCount { get { return destroyed.Count(d => d); } }

		public void begin(DateTime now)
		{
			if (!started)
				startedAt = now;
		}

		/// <summary>
		/// A game says enemy number <paramref name="index"/> was destroyed by <paramref name="pilot"/>.
		/// True if it counts (the first report of an enemy that exists, after the start).
		/// </summary>
		public bool destroy(int index, string pilot)
		{
			if (!started || index < 0 || index >= destroyed.Length || destroyed[index])
				return false;
			destroyed[index] = true;
			byPilot.TryGetValue(pilot, out int n);
			byPilot[pilot] = n + 1;
			return true;
		}

		/// <summary>The numbers of the enemies destroyed so far.</summary>
		public List<int> destroyedIndices()
		{
			List<int> list = new List<int>();
			for (int i = 0; i < destroyed.Length; i++)
				if (destroyed[i])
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

		public double minutes(DateTime now)
		{
			return started ? Math.Max(0, (now - startedAt).TotalMinutes) : 0;
		}

		/// <summary>How the mission stands; <paramref name="pilots"/> is how many are still flying it.</summary>
		public Outcome check(DateTime now, int pilots)
		{
			if (!started)
				return Outcome.none;
			if (total > 0 && destroyedCount >= total)
				return Outcome.won;
			if (carrierReached)
				return Outcome.carrierReached;
			if (mission.timeLimit > 0f && minutes(now) >= mission.timeLimit)
				return mission.goal == StrikeMissionSpec.Goal.defend ? Outcome.won : Outcome.outOfTime;
			if (pilots <= 0)
				return Outcome.allDown;
			return Outcome.none;
		}

		/// <summary>What everyone hears at the end, with who destroyed what.</summary>
		public string result(Outcome o, DateTime now)
		{
			string s;
			switch (o) {
				case Outcome.won:
					s = "Mission complete! " + sentence(mission.success);
					break;
				case Outcome.outOfTime:
					s = "Mission failed: time ran out. " + sentence(mission.failure);
					break;
				case Outcome.carrierReached:
					s = "Mission failed: the carrier was sunk. " + sentence(mission.failure);
					break;
				default:
					s = "Mission failed: no pilots are left. " + sentence(mission.failure);
					break;
			}
			s += "Your flight destroyed " + destroyedCount + " of " + total + (total == 1 ? " enemy" : " enemies")
				+ " in " + spokenMinutes(minutes(now)) + ".";
			List<string> credits = byPilot.OrderByDescending(p => p.Value).ThenBy(p => p.Key, StringComparer.OrdinalIgnoreCase)
				.Select(p => p.Key + " " + p.Value).ToList();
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

		private static string spokenMinutes(double m)
		{
			int whole = (int)Math.Floor(m);
			int seconds = (int)Math.Round((m - whole) * 60);
			if (seconds == 60) {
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
