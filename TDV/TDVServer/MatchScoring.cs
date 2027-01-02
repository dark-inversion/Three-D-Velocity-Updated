/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*
* Changes (2026): New file. Scoring rules a host picks for an online death match.
*/
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace TDVServer
{
	/// <summary>
	/// How an online death match is won. The host picks it when creating the game; the server's config sets the
	/// choice the host's menu starts on. Kept free of networking so the tests can check it.
	/// </summary>
	public enum ScoringRule : byte
	{
		/// <summary>The original game: shot-down pilots are out, and the last one flying wins.</summary>
		lastStanding = 0,
		/// <summary>Shot-down pilots come back; most kills when the time is up wins.</summary>
		timed = 1,
		/// <summary>Shot-down pilots come back; the first to the kill target wins.</summary>
		killTarget = 2
	}

	/// <summary>The kills in one game, and when it's over.</summary>
	public sealed class MatchScoring
	{
		public const int MinMinutes = 1, MaxMinutes = 60, MinTarget = 1, MaxTarget = 50;

		public ScoringRule rule = ScoringRule.lastStanding;
		public int minutes = 10;
		public int target = 5;
		/// <summary>When the game started, or DateTime.MinValue before then.</summary>
		public DateTime startedAt = DateTime.MinValue;
		private readonly Dictionary<String, int> kills = new Dictionary<String, int>();
		private readonly List<String> order = new List<String>(); // who scored first, for ties

		/// <summary>True if shot-down pilots come back in this game.</summary>
		public bool respawns
		{
			get { return rule != ScoringRule.lastStanding; }
		}

		/// <summary>Sets the rule, keeping the numbers within limits.</summary>
		public void set(ScoringRule r, int mins, int killTarget)
		{
			rule = Enum.IsDefined(typeof(ScoringRule), r) ? r : ScoringRule.lastStanding;
			minutes = Math.Clamp(mins, MinMinutes, MaxMinutes);
			target = Math.Clamp(killTarget, MinTarget, MaxTarget);
		}

		/// <summary>Counts a kill for a pilot. Returns their new total.</summary>
		public int addKill(String name)
		{
			if (!kills.ContainsKey(name))
			{
				kills[name] = 0;
				order.Add(name);
			}
			return ++kills[name];
		}

		public int killsOf(String name)
		{
			return kills.TryGetValue(name, out int k) ? k : 0;
		}

		/// <summary>Seconds left in a timed game, or -1 if it isn't timed or hasn't started.</summary>
		public int secondsLeft(DateTime now)
		{
			if (rule != ScoringRule.timed || startedAt == DateTime.MinValue)
				return -1;
			return Math.Max(0, (int)Math.Ceiling((startedAt.AddMinutes(minutes) - now).TotalSeconds));
		}

		/// <summary>True once a timed game's time is up or someone reaches the kill target.</summary>
		public bool isOver(DateTime now)
		{
			if (rule == ScoringRule.timed)
				return startedAt != DateTime.MinValue && now >= startedAt.AddMinutes(minutes);
			if (rule == ScoringRule.killTarget)
				return kills.Values.Any(k => k >= target);
			return false;
		}

		/// <summary>The pilots with the most kills (more than one if tied), or none if nobody scored.</summary>
		public List<String> leaders()
		{
			if (kills.Count == 0)
				return new List<String>();
			int best = kills.Values.Max();
			if (best == 0)
				return new List<String>();
			return order.Where(n => kills[n] == best).ToList();
		}

		/// <summary>Everyone's kills, best first, such as "Cory 4, Bob 2".</summary>
		public String scoreboard()
		{
			if (kills.Count == 0)
				return "No kills yet.";
			return String.Join(", ", order.OrderByDescending(n => kills[n]).Select(n => n + " " + kills[n])) + ".";
		}

		/// <summary>What the game is called in the list of games and when a player joins, such as "first to 5 kills".</summary>
		public String describe()
		{
			switch (rule)
			{
				case ScoringRule.timed:
					return "most kills in " + minutes + (minutes == 1 ? " minute" : " minutes");
				case ScoringRule.killTarget:
					return "first to " + target + (target == 1 ? " kill" : " kills");
				default:
					return "last jet standing";
			}
		}

		/// <summary>Said when a timed or kill target game ends.</summary>
		public String result(DateTime now)
		{
			List<String> top = leaders();
			String why = rule == ScoringRule.timed ? "Time's up! " : "";
			if (top.Count == 0)
				return why + "Nobody scored a kill.";
			int k = killsOf(top[0]);
			String kills = k + (k == 1 ? " kill" : " kills");
			if (top.Count == 1)
				return why + top[0] + " wins with " + kills + ". " + scoreboard();
			return why + "A tie between " + String.Join(" and ", top) + " with " + kills + " each. " + scoreboard();
		}

		/// <summary>Reads a rule name from the server's config: last-standing, timed or kill-target.</summary>
		public static ScoringRule parseRule(String s)
		{
			switch ((s ?? "").Trim().ToLowerInvariant().Replace("_", "-"))
			{
				case "last-standing":
				case "last-jet-standing":
				case "laststanding":
					return ScoringRule.lastStanding;
				case "timed":
					return ScoringRule.timed;
				case "kill-target":
				case "killtarget":
					return ScoringRule.killTarget;
			}
			throw new FormatException("use last-standing, timed or kill-target");
		}

		public static String ruleName(ScoringRule r)
		{
			switch (r)
			{
				case ScoringRule.timed: return "timed";
				case ScoringRule.killTarget: return "kill-target";
				default: return "last-standing";
			}
		}
	}
}
