/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*/
/* Added Dec 2026 (forum request): filters for the lock list, and stepping through it with K and Shift+K.
* Kept free of game state so the tests can check it. Aircraft.LockList.cs applies it to the game's objects. */
using System;
using System.Collections.Generic;

namespace TDV
{
	/// <summary>
	/// Which side's targets the lock list shows. Free for all and death match have no teams, so there the choice is
	/// between pilots and computer jets; everywhere else it is between enemies and allies.
	/// </summary>
	public enum LockSide
	{
		all,
		enemies,
		allies,
		players,
		bots
	}

	/// <summary>Whether the lock list shows aircraft, things on the ground or sea, or both.</summary>
	public enum LockKind
	{
		all,
		air,
		surface
	}

	/// <summary>What the lock list needs to know about one target.</summary>
	public struct LockCandidate
	{
		public bool isAir;
		public bool isAlly;
		/// <summary>A jet flown by a person (online). Only used where the side choice is pilots or computer jets.</summary>
		public bool isPlayer;
		/// <summary>A computer-flown jet. Things that are neither (a carrier, say) only show under "all".</summary>
		public bool isBot;
	}

	public static class LockFilters
	{
		/// <summary>The side choices, in the order the filter key goes through them.</summary>
		public static LockSide[] sideChoices(bool pilotsOrBots)
		{
			return pilotsOrBots
				? new[] { LockSide.all, LockSide.players, LockSide.bots }
				: new[] { LockSide.all, LockSide.enemies, LockSide.allies };
		}

		/// <summary>The next side choice (forward) or the one before it (back), wrapping round.</summary>
		public static LockSide nextSide(LockSide current, bool pilotsOrBots, bool forward)
		{
			LockSide[] c = sideChoices(pilotsOrBots);
			int i = Array.IndexOf(c, current);
			if (i < 0)
				return forward ? c[1] : c[c.Length - 1]; // the mode changed under the filter; start again
			return c[(i + (forward ? 1 : c.Length - 1)) % c.Length];
		}

		public static LockKind nextKind(LockKind current, bool forward)
		{
			int n = 3;
			return (LockKind)(((int)current + (forward ? 1 : n - 1)) % n);
		}

		/// <summary>
		/// A side choice left over from another mode (enemies in a free for all, say) reads as "all".
		/// </summary>
		public static LockSide effectiveSide(LockSide side, bool pilotsOrBots)
		{
			return Array.IndexOf(sideChoices(pilotsOrBots), side) < 0 ? LockSide.all : side;
		}

		public static bool matches(LockCandidate c, LockSide side, LockKind kind, bool pilotsOrBots)
		{
			switch (kind)
			{
				case LockKind.air:
					if (!c.isAir)
						return false;
					break;
				case LockKind.surface:
					if (c.isAir)
						return false;
					break;
			}
			switch (effectiveSide(side, pilotsOrBots))
			{
				case LockSide.enemies: return !c.isAlly;
				case LockSide.allies: return c.isAlly;
				case LockSide.players: return c.isPlayer;
				case LockSide.bots: return c.isBot;
				default: return true;
			}
		}

		/// <summary>
		/// Where K (forward) or Shift+K (back) moves to in a list ordered nearest first. current is the position of
		/// the present target in the list, or -1 if there is none or it isn't in the list: then K starts at the
		/// nearest and Shift+K at the farthest. Returns -1 for an empty list.
		/// </summary>
		public static int step(int current, int count, bool forward)
		{
			if (count <= 0)
				return -1;
			if (current < 0 || current >= count)
				return forward ? 0 : count - 1;
			return (current + (forward ? 1 : count - 1)) % count;
		}

		/// <summary>What the side filter key says, such as "Enemies" or "All targets".</summary>
		public static String describeSide(LockSide side)
		{
			switch (side)
			{
				case LockSide.enemies: return "Enemies";
				case LockSide.allies: return "Allies";
				case LockSide.players: return "Players";
				case LockSide.bots: return "Computer jets";
				default: return "All targets";
			}
		}

		public static String describeKind(LockKind kind)
		{
			switch (kind)
			{
				case LockKind.air: return "Air targets";
				case LockKind.surface: return "Surface targets";
				default: return "Air and surface";
			}
		}

		/// <summary>What the list is filtered to, for "no targets" messages, such as "air enemies"; null when unfiltered.</summary>
		public static String filterWords(LockSide side, LockKind kind, bool pilotsOrBots)
		{
			side = effectiveSide(side, pilotsOrBots);
			String who;
			switch (side)
			{
				case LockSide.enemies: who = "enemies"; break;
				case LockSide.allies: who = "allies"; break;
				case LockSide.players: who = "players"; break;
				case LockSide.bots: who = "computer jets"; break;
				default: who = null; break;
			}
			String what = kind == LockKind.air ? "air" : kind == LockKind.surface ? "surface" : null;
			if (who == null && what == null)
				return null;
			if (who == null)
				return what + " targets";
			return what == null ? who : what + " " + who;
		}

		/// <summary>What is said when nothing in range passes the filters.</summary>
		public static String nothingInRange(LockSide side, LockKind kind, bool pilotsOrBots)
		{
			String f = filterWords(side, kind, pilotsOrBots);
			return f == null ? "Nothing in range" : "No " + f + " in range";
		}

		/// <summary>A lock list entry with its number, such as "2. Fighter 1 at 3 o'clock, 4 miles".</summary>
		public static String numbered(int position, String entry)
		{
			return (position + 1) + ". " + entry.Trim();
		}

		/// <summary>The entries that pass the filters, keeping their order.</summary>
		public static List<int> filter(IList<LockCandidate> list, LockSide side, LockKind kind, bool pilotsOrBots)
		{
			List<int> keep = new List<int>();
			for (int i = 0; i < list.Count; i++)
				if (matches(list[i], side, kind, pilotsOrBots))
					keep.Add(i);
			return keep;
		}
	}
}
