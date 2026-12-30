// Allied fighters in mission files and what they do with their orders, and the jets enemy fighters fly (Dec 2026).
using System;
using System.Collections.Generic;
using System.Linq;
using TDV;
using Kind = TDV.StrikeMissionSpec.Kind;
using Goal = TDV.StrikeMissionSpec.AllyGoal;
using Order = TDV.SquadOrders.Order;
using Sort = TDV.SquadOrders.Sort;

static partial class Program
{
	const string AllyMission = "name: Squad\nrespawns: 2\nrespawn time: 30 seconds\nfriendly fire: yes\nsam: course 0, 40 miles, count 2\n"
		+ "fighter: course 10, 50 miles, count 2, jet Su-27, patrol 10\nfighter: course 20, 50 miles\n"
		+ "ally: course 0, 3 miles, count 3, jet f15, seeks ground\nally: sector c12, patrol 10\n";

	static SquadOrders.Contact Foe(string id, float x, float y, Sort sort = Sort.air, bool lockedOnMe = false)
	{
		return new SquadOrders.Contact { id = id, x = x, y = y, sort = sort, lockedOnMe = lockedOnMe };
	}

	static void AllyFails(string what, string lines, string because)
	{
		string said = null;
		try {
			StrikeMissionSpec.parse("name: T\nsam: course 0, 5 miles\n" + lines);
		} catch (FormatException e) {
			said = e.Message;
		}
		check(what, said != null && said.Contains(because));
	}

	static void Allies()
	{
		StrikeMissionSpec m = StrikeMissionSpec.parse(AllyMission);
		check("Allies are read", m.allyCount == 4 && m.placements[3].kind == Kind.ally && m.placements[3].jet == Jets.F15 && m.placements[3].seeks == Goal.ground
			&& m.placements[4].seeks == Goal.patrol && m.placements[4].patrol == 10f && m.placements[4].jet.isOriginal && m.friendlyFire);
		check("Enemy jets are read", m.placements[1].jet == Jets.Su27 && m.placements[2].jet.isOriginal && m.hasEnemyJets);
		check("Allies aren't enemies", m.enemyCount == 5);
		check("Allies and jets are written and read back", StrikeMissionSpec.parse(m.toText()).toText() == m.toText() && m.toText().Contains("jet su27") && m.toText().Contains("seeks ground"));
		foreach (Jet j in Jets.All)
			check("The file can name the " + j.Name, StrikeMissionSpec.parse("name: T\nfighter: course 0, 5 miles, jet " + j.SoundName + "\n").placements[0].jet == j);

		string online = m.toText(true, true, true, false), older = m.toText(true, true, false, false);
		check("Co-op missions leave the allies out", !online.Contains("ally:") && !online.Contains("friendly fire") && online.Contains("jet su27") && StrikeMissionSpec.parse(online).enemyCount == 5);
		check("Older games get no jets", !older.Contains("jet") && older.Contains("respawn time: 30") && StrikeMissionSpec.parse(older).enemyCount == 5);
		check("Missions without allies or jets are written as before", !StrikeMissionSpec.parse("name: T\nfighter: course 0, 5 miles, jet f16\n").toText().Contains("jet"));
		check("The host is told about both", StrikeRules.onlineChanges(m, false).Contains("without its 4 allied fighters") && StrikeRules.onlineChanges(m, false).Contains("F-16"));
		check("and only about what applies", !StrikeRules.onlineChanges(m, true).Contains("F-16") && StrikeRules.onlineChanges(StrikeMissionSpec.parse(online), true) == null);

		AllyFails("At most 8 allies", "ally: course 0, 3 miles, count 9\n", "");
		AllyFails("At most 8 allies in all", "ally: course 0, 3 miles, count 5\nally: course 9, 3 miles, count 4\n", "the most is 8");
		AllyFails("Allies can't arrive later", "ally: course 0, 3 miles, after 2\n", "from the start");
		AllyFails("Allies can't patrol and seek", "ally: course 0, 3 miles, patrol 5, seeks all\n", "not both");
		AllyFails("An unknown jet is refused", "fighter: course 0, 3 miles, jet zeppelin\n", "zeppelin");
		AllyFails("A tank has no jet", "tank: course 0, 3 miles, jet f15\n", "jet");
		AllyFails("Only allies seek", "fighter: course 0, 3 miles, seeks all\n", "seek");
		AllyFails("Allies need somebody to fight, and don't count as enemies", "goal: attack\n", "");

		check("Said: an ally", StrikeEditorPresets.describe(m.placements[3]).StartsWith("3 allied F-15 fighters, course 0, 3 miles") && StrikeEditorPresets.describe(m.placements[3]).EndsWith("seeking ground targets"));
		check("Said: an enemy jet", StrikeEditorPresets.describe(m.placements[1]).StartsWith("2 Su-27 fighters, course 10"));
		check("Said: the F-16 as before", StrikeEditorPresets.describe(m.placements[2]).StartsWith("1 fighter, course 20"));
		check("The briefing tells of the allies and the squad menu", StrikeRules.briefing(m, null, null, "S").Contains("You have 4 allied fighters.") && StrikeRules.briefing(m, null, null, "S").Contains("Press S for the squad menu"));
		check("The end counts their kills apart", StrikeRules.summary(m, StrikeRules.Outcome.won, 2, TimeSpan.FromMinutes(1), 3).Contains("You destroyed 2 enemies and your allies destroyed 3"));

		// Orders. The ally is at 0, 0.
		SquadOrders.Situation s = new SquadOrders.Situation { order = Order.patrol, radius = 5f };
		SquadOrders.Contact near = Foe("near", 0, 10), far = Foe("far", 0, 25), sam = Foe("sam", 0, 60, Sort.ground), ship = Foe("ship", 30, 0, Sort.surface);
		SquadOrders.Step Do(params SquadOrders.Contact[] foes) { return SquadOrders.decide(s, foes); }
		check("Patrol: attacks within 15 miles", Do(far, near).attack == "near" && Do(far).attack == null);
		s.centerY = -20;
		check("Patrol: doesn't leave its patrol far behind", Do(near).attack == null);
		s.centerY = 0;
		s.attacking = "b";
		check("It stays with whom it's attacking", Do(Foe("a", 0, 3), Foe("b", 0, 9)).attack == "b");
		s.attacking = null;
		s.order = Order.seekGround;
		check("Ground sweep: goes for a SAM however far, not the ship", Do(ship, sam).attack == "sam" && Do(ship).attack == null && Do(ship).nothingLeft);
		check("Ground sweep: fights what's close on the way", Do(near, sam).attack == "near");
		s.order = Order.seekSurface;
		check("Seek surface: goes for the ship", Do(ship, sam).attack == "ship");
		s.order = Order.seekAll;
		check("Seek all: goes for the nearest", Do(sam, ship, far).attack == "far");
		s.order = Order.kill;
		s.victim = "sam";
		check("Kill order: only that one, however far", Do(near, sam).attack == "sam" && Do(near).attack == null);

		s = new SquadOrders.Situation { order = Order.formUp, leaderFlying = true, centerY = 1f, radius = 5f };
		check("Form up: leaves enemies alone", Do(near).attack == null && Do(near).follow);
		check("Form up: turns on one that locks on to it", Do(near, Foe("locker", 0, 12, Sort.air, true)).attack == "locker");
		s.attacking = "near";
		check("Form up: sees that fight through", Do(near).attack == "near");
		check("Form up: goes back once it's over", Do().attack == null && Do().follow);
		s.centerY = 16f;
		check("Form up: gives up 15 miles from the leader", Do(near).attack == null && Do(near).follow && Do(near).returning);
		s.attacking = null;
		s.returning = true;
		s.centerY = 10f;
		check("Form up: ignores locks on its way back", Do(Foe("l", 0, 5, Sort.air, true)).attack == null);
		s.centerY = 1f;
		check("Form up: defends itself again once it's back", Do(Foe("l", 0, 5, Sort.air, true)).attack == "l");
		s.leaderFlying = false;
		s.returning = false;
		check("Form up: with the leader on the ground it circles and attacks what's near", Do(near).attack == "near" && !Do(near).follow);

		SquadOrders.Station st = SquadOrders.keepStation(0.7f, -0.5f, 0, 0, 0, 500, 0, 350, 1500);
		check("In its place it flies like the leader", st.course == 0 && Math.Abs(st.speed - 500) < 1f && st.away < 0.01f);
		check("Behind its place it catches up", SquadOrders.keepStation(0.7f, -1.5f, 0, 0, 0, 500, 0, 350, 1500).speed > 600);
		check("Ahead it slows down, but not to a stall", SquadOrders.keepStation(0.7f, 2f, 0, 0, 0, 400, 0, 350, 1500).speed == 350);
		check("Far off it flies fast toward the leader", SquadOrders.keepStation(0, -40, 0, 0, 0, 500, 1, 350, 1500).speed == 1500 && SquadOrders.keepStation(0, -40, 0, 0, 0, 500, 1, 350, 1500).course is >= 355 or <= 5);
		bool apart = true;
		for (int i = 0; i < StrikeMissionSpec.MaxAllies; i++)
			for (int k = 0; k < i; k++)
				apart &= SquadOrders.keepStation(0, 0, 0, 0, 0, 500, i, 350, 1500).away != SquadOrders.keepStation(0.01f, 0, 0, 0, 0, 500, k, 350, 1500).away;
		check("Every ally has a place of its own", apart);
	}
}
