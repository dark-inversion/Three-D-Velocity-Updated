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

	/// <summary>Easy, normal and hard enemies: in the file, as said, and what they change.</summary>
	static void EnemySkillLevels()
	{
		StrikeMissionSpec m = StrikeMissionSpec.parse("name: T\nEnemy skill: Hard\nsam: course 0, 5 miles\n");
		StrikeMissionSpec plain = StrikeMissionSpec.parse("name: T\nenemy skill: normal\nsam: course 0, 5 miles\n");
		check("Enemy skill is read", m.enemySkill == StrikeMissionSpec.Skill.hard && plain.enemySkill == StrikeMissionSpec.Skill.normal);
		check("and written and read back", m.toText().Contains("enemy skill: hard\n") && StrikeMissionSpec.parse(m.toText()).enemySkill == StrikeMissionSpec.Skill.hard);
		check("Normal isn't written, so older games can open the mission", !plain.toText().Contains("skill"));
		check("Older games get the mission without it", !m.toText(true, true, true, false, false).Contains("skill"));
		AllyFails("Only easy, normal or hard", "enemy skill: silly\n", "easy, normal or hard");
		check("The briefing says it when it isn't normal", StrikeRules.briefing(m, null, null).Contains("Enemy skill is hard.") && !StrikeRules.briefing(plain, null, null).Contains("skill"));
		check("and the player's own choice comes first", StrikeRules.briefing(m, null, null, null, null, StrikeMissionSpec.Skill.easy).Contains("Enemy skill is easy.")
			&& !StrikeRules.briefing(m, null, null, null, null, StrikeMissionSpec.Skill.normal).Contains("skill"));
		check("The editor's summary says it", StrikeEditorPresets.summary(m).Contains("Enemy skill: hard.") && !StrikeEditorPresets.summary(plain).Contains("skill"));
		check("The host of an older server is told", StrikeRules.onlineChanges(m, true, false).Contains("normal") && StrikeRules.onlineChanges(m, true, true) == null && StrikeRules.onlineChanges(plain, true, false) == null);
		check("The menu has a line for each level", StrikeEditorPresets.SkillChoices.Length == 3);

		StrikeMissionSpec.Skill easy = StrikeMissionSpec.Skill.easy, normal = StrikeMissionSpec.Skill.normal, hard = StrikeMissionSpec.Skill.hard;
		foreach (int chance in new[] { 2, 5, 30 })
			check("Fire chance " + chance + " goes down on easy, up on hard, and stays on normal", EnemySkills.fireChance(chance, easy) < chance && EnemySkills.fireChance(chance, easy) > 0
				&& EnemySkills.fireChance(chance, normal) == chance && EnemySkills.fireChance(chance, hard) == chance * 2);
		EnemySkills.gunBurst(normal, out int rounds, out int wait);
		check("Normal is how enemies always were", EnemySkills.reactionChance(normal) == 80 && EnemySkills.ammunition(8, normal) == 8 && rounds == 10 && wait == 10 && EnemySkills.takesShot(normal, true, false, 180, 15f));
		check("Hard has twice the ammunition, and endless stays endless", EnemySkills.ammunition(8, hard) == 16 && EnemySkills.ammunition(2000000000, hard) == 2000000000);
		check("A hard pilot waits until it's lined up", EnemySkills.takesShot(hard, true, false, 5, 3f) && !EnemySkills.takesShot(hard, true, false, 6, 3f) && !EnemySkills.takesShot(hard, true, false, 0, 5f)
			&& EnemySkills.takesShot(hard, false, true, 10, 12f) && !EnemySkills.takesShot(hard, false, false, 10, 12f));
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
		check("Older servers and games get missions without allies", !online.Contains("ally:") && !online.Contains("friendly fire") && online.Contains("jet su27") && StrikeMissionSpec.parse(online).enemyCount == 5);
		check("Older games get no jets", !older.Contains("jet") && older.Contains("respawn time: 30") && StrikeMissionSpec.parse(older).enemyCount == 5);
		check("Missions without allies or jets are written as before", !StrikeMissionSpec.parse("name: T\nfighter: course 0, 5 miles, jet f16\n").toText().Contains("jet"));
		check("The host is told about both", StrikeRules.onlineChanges(m, false, true, true, true, false).Contains("without its 4 allied fighters") && StrikeRules.onlineChanges(m, false, true, true, true, false).Contains("F-16"));
		check("and only about what applies", !StrikeRules.onlineChanges(m, true, true, true, true, false).Contains("F-16") && StrikeRules.onlineChanges(m, true) == null && StrikeRules.onlineChanges(StrikeMissionSpec.parse(online), true) == null);

		StrikeMissionSpec g = StrikeMissionSpec.parse("name: T\nsam: course 0, 5 miles\ncarrier: course 45, 12 miles\nally: landed runway, count 2, jet su27\nally: landed carrier\nally: course 0, 3 miles\n");
		check("Allies that start landed are read", g.placements[2].landed == StrikeMissionSpec.AllyStart.runway && g.placements[3].landed == StrikeMissionSpec.AllyStart.carrier
			&& g.alliesStarting(StrikeMissionSpec.AllyStart.runway) == 2 && g.alliesStarting(StrikeMissionSpec.AllyStart.carrier) == 1 && g.alliesStarting(StrikeMissionSpec.AllyStart.air) == 1);
		check("and written and read back", g.toText().Contains("ally: landed runway, count 2, jet su27\nally: landed carrier\n") && StrikeMissionSpec.parse(g.toText()).toText() == g.toText());
		check("Said: allies on the ground", StrikeEditorPresets.describe(g.placements[2]) == "2 allied Su-27 fighters, landed on the runway" && StrikeEditorPresets.describe(g.placements[3]) == "1 allied fighter, landed on the aircraft carrier");
		check("The briefing says who waits for an order", StrikeRules.briefing(g, null, null, "S", "D").Contains("2 on the runway and 1 on the carrier wait for your order to take off.")
			&& StrikeRules.briefing(g, null, null, "S", "D").Contains("or D to command some of them"));
		StrikeMissionSpec c = StrikeMissionSpec.parse("name: T\nsam: course 0, 5 miles\ncarrier: course 45, 12 miles\nally: course 0, 3 miles, count 2\nally chopper: course 5, 4 miles, count 2, spread 1, seeks ground\nally chopper: landed carrier\n");
		check("Allied choppers are read", c.placements[3].kind == Kind.allychopper && c.placements[3].seeks == Goal.ground && c.allyCount == 5 && c.enemyCount == 1
			&& c.placements[4].landed == StrikeMissionSpec.AllyStart.carrier && c.alliesStarting(StrikeMissionSpec.AllyStart.carrier) == 1);
		check("and written and read back", c.toText().Contains("ally chopper: course 5, 4 miles, count 2, spread 1, seeks ground\nally chopper: landed carrier\n") && StrikeMissionSpec.parse(c.toText()).toText() == c.toText());
		check("and left out on an older server, which the host is told", !c.toText(true, true, true, false).Contains("ally") && StrikeRules.onlineChanges(c, true, true, true, true, false).Contains("without its 2 allied fighters and 3 allied choppers."));
		check("Said: allied choppers", StrikeEditorPresets.describe(c.placements[3]) == "2 allied choppers, course 5, 4 miles, spread 1 mile, seeking ground targets" && StrikeEditorPresets.describe(c.placements[4]) == "1 allied chopper, landed on the aircraft carrier");
		check("The briefing tells of them", StrikeRules.briefing(c, null, null, "S", "D").Contains("You have 2 allied fighters and 3 allied choppers. 1 on the carrier waits for your order to take off."));
		check("The editor offers them", Array.IndexOf(StrikeEditorPresets.AlliedKinds, Kind.allychopper) >= 0 && StrikeEditorPresets.kindDescription(Kind.allychopper).StartsWith("Allied chopper"));
		AllyFails("Choppers have no jet", "ally chopper: course 0, 3 miles, jet f15\n", "have a jet");
		AllyFails("Choppers and fighters share the 8", "ally: course 0, 3 miles, count 5\nally chopper: course 9, 3 miles, count 4\n", "the most is 8");
		AllyFails("Choppers on a carrier need one too", "ally chopper: landed carrier\n", "need a carrier");
		AllyFails("Allied choppers can't arrive later", "ally chopper: course 0, 3 miles, after 2\n", "from the start");
		AllyFails("Landing on a carrier needs one", "ally: landed carrier\n", "need a carrier");
		AllyFails("Landed allies have no place of their own", "ally: landed runway, course 5, 3 miles\n", "can't have a course");
		AllyFails("Landed allies have no goal of their own", "ally: landed runway, seeks all\n", "told to take off");
		AllyFails("Only the runway or the carrier", "ally: landed beach\n", "landed runway");
		AllyFails("Enemies don't start landed", "fighter: landed runway\n", "only allied");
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
		String onPhone = StrikeRules.briefing(m, "Tab then O", "H", "S", "D", null, true);
		check("On a phone the briefing names menus, not keys", onPhone.Contains("You have 4 allied fighters.") && onPhone.Contains("The squad menu, under Weapons and targets")
			&& onPhone.Contains("dispatch menu") && !onPhone.Contains("Press"));
		check("and a pilot can double tap to respawn", StrikeRules.respawnText(0, -1, true) == "Double tap to respawn." && StrikeRules.respawnText(0, -1) == "Press Enter to respawn.");
		check("The briefing tells of the allies and the squad menu", StrikeRules.briefing(m, null, null, "S").Contains("You have 4 allied fighters.") && StrikeRules.briefing(m, null, null, "S").Contains("Press S for the squad menu"));
		check("The end counts their kills apart", StrikeRules.summary(m, StrikeRules.Outcome.won, 2, TimeSpan.FromMinutes(1), 3).Contains("You destroyed 2 enemies and your allies destroyed 3"));
		check("and those hit by their own side", StrikeRules.summary(m, StrikeRules.Outcome.won, 2, TimeSpan.FromMinutes(1), 3, 1).Contains("You destroyed 2 enemies, your allies destroyed 3 and 1 was hit by their own side in 1 minute")
			&& StrikeRules.summary(m, StrikeRules.Outcome.won, 1, TimeSpan.FromMinutes(1), 0, 4).Contains("You destroyed 1 enemy and 4 were hit by their own side"));
		StrikeMissionSpec told = StrikeMissionSpec.parse("name: T\nbriefing: Go.\nsam: course 0, 9 miles\nally: landed runway, count 2\nally: course 0, 3 miles\n");
		check("A mission's own briefing is followed by who is on your side", StrikeRules.briefing(told, null, null, "S").Contains("Go. You have 3 allied fighters. 2 on the runway wait for your order to take off."));
		check("but not in co-op, which flies without them", !StrikeRules.briefing(told, null, null).Contains("allied"));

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

		// Out of ammunition.
		s = new SquadOrders.Situation { order = Order.patrol, radius = 5f, unarmed = true };
		check("Out of ammunition: attacks nobody on patrol", Do(near).attack == null && !Do(near).follow);
		s.order = Order.formUp;
		s.leaderFlying = true;
		check("Out of ammunition: stays in formation even when locked on to", Do(Foe("l", 0, 5, Sort.air, true)).attack == null && Do(near).follow);

		// Landing on the carrier.
		SquadOrders.Approach ap = SquadOrders.approach(40f, 0, 12000f, 12000f, false, 350f);
		check("Far from the carrier it flies fast and high", ap.speed == Single.MaxValue && ap.height == 12000f && !ap.touchdown && !ap.goAround);
		ap = SquadOrders.approach(6f, 0, 5000f, 12000f, false, 350f);
		check("Near the carrier it slows and comes down", ap.speed == 450f && ap.height == 3000f);
		check("It never flies slower than it safely can", SquadOrders.approach(4f, 0, 3000f, 12000f, false, 520f).speed == 520f);
		check("Over the deck and low, it's down", SquadOrders.approach(0.5f, 90, 1600f, 12000f, false, 350f).touchdown);
		check("Over the deck but too high, it goes round again", SquadOrders.approach(0.5f, 0, 9000f, 12000f, false, 350f) is { touchdown: false, goAround: true });
		check("It goes round when it's too close to turn onto the deck", SquadOrders.approach(2f, 90, 1600f, 12000f, false, 350f).goAround && !SquadOrders.approach(2f, 10, 1600f, 12000f, false, 350f).goAround);
		check("and turns back once it has room", SquadOrders.approach(4f, 180, 1600f, 12000f, true, 350f).goAround && !SquadOrders.approach(5f, 180, 1600f, 12000f, true, 350f).goAround);

		check("Said: who got the order", SquadOrders.alliesAre(1, "Allied Fighter 2", 3) == "Allied Fighter 2 is" && SquadOrders.alliesAre(1, "Allied Fighter 2", 1) == "Your ally is"
			&& SquadOrders.alliesAre(3, "x", 3) == "Your 3 allies are" && SquadOrders.alliesAre(2, "x", 3) == "2 allies are");
		check("Said: where the allies are", SquadOrders.statusText(2, 1, 0) == "2 allies are flying. 1 ally is on the runway." && SquadOrders.statusText(0, 0, 3) == "3 allies are on the carrier."
			&& SquadOrders.statusText(0, 0, 0) == "You have no allies left.");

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
