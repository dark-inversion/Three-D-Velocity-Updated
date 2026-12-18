using System;
using System.Collections.Generic;
using TDV;

/// <summary>Lock list filters and K stepping (forum request, Dec 2026).</summary>
static class LockFilterTests
{
	public static void run(Action<String, bool, bool> check)
	{
		// Side filter order, forward and back, by mode.
		check("Side filter goes all, enemies, allies", true,
			LockFilters.nextSide(LockSide.all, false, true) == LockSide.enemies
			&& LockFilters.nextSide(LockSide.enemies, false, true) == LockSide.allies
			&& LockFilters.nextSide(LockSide.allies, false, true) == LockSide.all);
		check("Shift goes back from all to allies", true, LockFilters.nextSide(LockSide.all, false, false) == LockSide.allies);
		check("Free for all goes all, players, bots", true,
			LockFilters.nextSide(LockSide.all, true, true) == LockSide.players
			&& LockFilters.nextSide(LockSide.players, true, true) == LockSide.bots
			&& LockFilters.nextSide(LockSide.bots, true, true) == LockSide.all);
		check("An enemies filter from another mode counts as all in free for all", true,
			LockFilters.effectiveSide(LockSide.enemies, true) == LockSide.all);
		check("Kind filter goes all, air, surface and back", true,
			LockFilters.nextKind(LockKind.all, true) == LockKind.air
			&& LockFilters.nextKind(LockKind.air, true) == LockKind.surface
			&& LockFilters.nextKind(LockKind.surface, true) == LockKind.all
			&& LockFilters.nextKind(LockKind.all, false) == LockKind.surface);

		LockCandidate enemyJet = new LockCandidate { isAir = true, isBot = true };
		LockCandidate playerJet = new LockCandidate { isAir = true, isPlayer = true };
		LockCandidate sam = new LockCandidate { isAir = false };
		LockCandidate carrier = new LockCandidate { isAir = false, isAlly = true };
		LockCandidate wingman = new LockCandidate { isAir = true, isAlly = true, isPlayer = true };

		check("Enemies hides the carrier", false, LockFilters.matches(carrier, LockSide.enemies, LockKind.all, false));
		check("Allies shows the carrier", true, LockFilters.matches(carrier, LockSide.allies, LockKind.all, false));
		check("Allies shows a wingman", true, LockFilters.matches(wingman, LockSide.allies, LockKind.air, false));
		check("Air hides a SAM", false, LockFilters.matches(sam, LockSide.all, LockKind.air, false));
		check("Surface shows a SAM", true, LockFilters.matches(sam, LockSide.enemies, LockKind.surface, false));
		check("Surface hides a jet", false, LockFilters.matches(enemyJet, LockSide.all, LockKind.surface, false));
		check("Players hides a bot", false, LockFilters.matches(enemyJet, LockSide.players, LockKind.all, true));
		check("Bots shows a bot", true, LockFilters.matches(enemyJet, LockSide.bots, LockKind.all, true));
		check("Players shows a pilot", true, LockFilters.matches(playerJet, LockSide.players, LockKind.air, true));
		check("Everything shows with no filters", true, LockFilters.matches(carrier, LockSide.all, LockKind.all, true));

		List<int> kept = LockFilters.filter(new List<LockCandidate> { carrier, enemyJet, sam, wingman }, LockSide.enemies, LockKind.all, false);
		check("Filter keeps nearest-first order", true, kept.Count == 2 && kept[0] == 1 && kept[1] == 2);

		// Stepping.
		check("K with no target starts at the nearest", true, LockFilters.step(-1, 3, true) == 0);
		check("Shift+K with no target starts at the farthest", true, LockFilters.step(-1, 3, false) == 2);
		check("K moves one farther", true, LockFilters.step(0, 3, true) == 1);
		check("K wraps from farthest to nearest", true, LockFilters.step(2, 3, true) == 0);
		check("Shift+K wraps from nearest to farthest", true, LockFilters.step(0, 3, false) == 2);
		check("Empty list gives nothing", true, LockFilters.step(-1, 0, true) == -1);
		check("A target that left the list starts again at the nearest", true, LockFilters.step(5, 3, true) == 0);

		// Words.
		check("Entries are numbered from 1", true, LockFilters.numbered(1, " Fighter 1 at 3 o'clock ") == "2. Fighter 1 at 3 o'clock");
		check("Unfiltered empty list says nothing in range", true, LockFilters.nothingInRange(LockSide.all, LockKind.all, false) == "Nothing in range");
		check("Filtered empty list names the filters", true, LockFilters.nothingInRange(LockSide.enemies, LockKind.air, false) == "No air enemies in range");
		check("Kind-only filter", true, LockFilters.nothingInRange(LockSide.all, LockKind.surface, false) == "No surface targets in range");
		check("Bots filter", true, LockFilters.nothingInRange(LockSide.bots, LockKind.all, true) == "No computer jets in range");
	}
}
