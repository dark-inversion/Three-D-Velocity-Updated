// Allied ground units and ships in mission files, and what they do on their own (Dec 30 2026).
using System;
using System.Collections.Generic;
using TDV;
using Kind = TDV.StrikeMissionSpec.Kind;
using Goal = TDV.StrikeMissionSpec.AllyGoal;
using Order = TDV.GroundOrders.Order;
using Sort = TDV.SquadOrders.Sort;

static partial class Program
{
	static void AlliedGroundUnits()
	{
		const string units = "ally sam: course 90, 1 miles, count 2, spread 1\nally tower: sector c12\nally tank: course 0, 3 miles, count 9, spread 1, seeks all\n"
			+ "ally battleship: course 45, 12 miles, guards\nally battleship: course 45, 14 miles, patrol 2\n";
		StrikeMissionSpec m = StrikeMissionSpec.parse("name: T\nfriendly fire: yes\nsam: course 0, 5 miles\ncarrier: course 45, 12 miles\n" + units);
		check("Allied ground units are read", m.placements[2].kind == Kind.allysam && m.placements[3].kind == Kind.allytower && m.placements[4].seeks == Goal.all && m.placements[5].guards && m.placements[6].patrol == 2f);
		check("They aren't enemies, or part of the squad's 8", m.enemyCount == 1 && m.allyCount == 0 && m.alliedGroundCount == 14 && m.hasAllies);
		check("and written and read back", m.toText().Contains(units) && m.toText().Contains("friendly fire: yes") && StrikeMissionSpec.parse(m.toText()).toText() == m.toText());
		check("and left out on an older server, which the host is told", !m.toText(true, true, true, false).Contains("ally")
			&& StrikeRules.onlineChanges(m, true, true, true, true, false).Contains("without its 2 allied SAM batteries, 1 allied guard tower, 9 allied tanks and 2 allied battleships."));
		check("Said", StrikeEditorPresets.describe(m.placements[5]) == "1 allied battleship, course 45, 12 miles, guarding the carrier"
			&& StrikeEditorPresets.describe(m.placements[4]) == "9 allied tanks, course 0, 3 miles, spread 1 mile, going after ground targets and battleships"
			&& StrikeEditorPresets.describe(m.placements[6]) == "1 allied battleship, course 45, 14 miles, patrolling 2 miles");
		check("The briefing tells of them", StrikeRules.briefing(m, null, null).Contains("You have 2 allied SAM batteries, 1 allied guard tower, 9 allied tanks and 2 allied battleships."));
		check("Their orders", GroundOrders.orderFor(m.placements[2]) == Order.hold && GroundOrders.orderFor(m.placements[4]) == Order.seekAll && GroundOrders.orderFor(m.placements[5]) == Order.guard && GroundOrders.orderFor(m.placements[6]) == Order.patrol);
		foreach (Kind k in new[] { Kind.allysam, Kind.allytower, Kind.allytank, Kind.allybattleship })
			check("The editor offers the " + StrikeMissionSpec.kindName(k, false), Array.IndexOf(StrikeEditorPresets.AlliedKinds, k) >= 0 && StrikeEditorPresets.kindDescription(k).StartsWith("Allied"));
		AllyFails("Guarding needs a carrier", "ally tank: course 0, 3 miles, guards\n", "need a carrier");
		AllyFails("SAM batteries can't guard", "ally sam: course 0, 3 miles, guards\n", "only allied tanks");
		AllyFails("or patrol", "ally sam: course 0, 3 miles, patrol 2\n", "can't patrol");
		AllyFails("or seek", "ally tower: course 0, 3 miles, seeks all\n", "can seek");
		AllyFails("One order at a time", "carrier: course 0, 5 miles\nally tank: course 0, 3 miles, patrol 2, guards\n", "only one of them");
		AllyFails("They can't arrive later", "ally tank: course 0, 3 miles, after 2\n", "from the start");
		AllyFails("or start landed", "ally tank: landed runway\n", "only allied fighters");
		AllyFails("Enemies don't guard", "tank: course 0, 3 miles, guards\n", "only allied tanks");

		// What they do.
		GroundOrders.Situation tank = new GroundOrders.Situation { order = Order.hold, surfaceFirst = true, reach = 10f };
		List<SquadOrders.Contact> foes = new List<SquadOrders.Contact> { Foe("jet", 0f, 2f), Foe("sam", 0f, 9f, Sort.ground), Foe("ship", 0f, 12f, Sort.surface) };
		GroundOrders.Step s = GroundOrders.decide(tank, foes);
		check("A tank fires at the ground, not at a nearer jet, and stays put", s.attack == "sam" && !s.moves);
		check("and at nothing with only a jet there", GroundOrders.decide(tank, new List<SquadOrders.Contact> { foes[0] }).attack == null);
		GroundOrders.Situation ship = new GroundOrders.Situation { order = Order.seekSurface, surfaceFirst = true, firesAtAircraft = true, reach = 5f };
		s = GroundOrders.decide(ship, foes);
		check("A ship fires at a jet on its way to another ship", s.attack == "jet" && s.moves && s.toY == 12f);
		ship.y = 8.5f;
		s = GroundOrders.decide(ship, foes);
		check("It stops when that is well in reach", !s.moves && s.attack == "sam");
		ship.attacking = "ship";
		check("and keeps firing at what it was firing at", GroundOrders.decide(ship, foes).attack == "ship");
		check("With nothing left to seek it stays", !GroundOrders.decide(ship, new List<SquadOrders.Contact> { foes[1] }).moves);
		GroundOrders.Situation guard = new GroundOrders.Situation { order = Order.guard, surfaceFirst = true, firesAtAircraft = true, reach = 5f, homeX = 0f, homeY = 0f, y = 1f };
		check("A guard goes after what comes near", GroundOrders.decide(guard, foes).toY == 9f);
		s = GroundOrders.decide(guard, new List<SquadOrders.Contact> { foes[2] });
		check("not what is further off: it circles", s.moves && Math.Abs(s.toX) == 1f && Math.Abs(s.toY) == 1f && s.attack == null);
		GroundOrders.Situation site = new GroundOrders.Situation { order = Order.hold, firesAtAircraft = true, reach = 5f };
		check("A SAM battery fires at the nearest, jets too", GroundOrders.decide(site, foes).attack == "jet");
		check("The status", GroundOrders.statusText(new SortedDictionary<Kind, int> { { Kind.allytank, 2 }, { Kind.allybattleship, 1 } }) == "2 allied tanks and 1 allied battleship are fighting on."
			&& GroundOrders.statusText(new SortedDictionary<Kind, int>()) == "You have no allied ground units or ships left.");
	}
}
