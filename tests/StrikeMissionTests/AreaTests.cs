// A mission's goal area and game over area: the mission file, who wins and loses, and what is said (Jan 2 2027).
using System;
using System.Collections.Generic;
using TDV;
using By = TDV.StrikeMissionSpec.Destroyer;
using Out = TDV.StrikeRules.Outcome;
using Ref = TDVServer.StrikeReferee;

static partial class Program
{
	// Sector c4 is 20 to 30 miles east and 30 to 40 miles north of the runway, a9 straight north.
	const string WithGoal = "name: G\ngoal area: sector C 4\nsam: course 0, 20 miles, count 2\n";
	const string WithBoth = "name: B\ngoal area: sector c4, everyone\ngame over area: sector a9, pilots, enemies\nsam: course 0, 20 miles, count 2\ntank: course 0, 60 miles\n";

	static void Areas()
	{
		// The file.
		StrikeMissionSpec g = StrikeMissionSpec.parse(WithGoal), b = StrikeMissionSpec.parse(WithBoth), plain = StrikeMissionSpec.parse("name: P\nsam: course 0, 20 miles\n");
		check("Areas: read", g.goalArea.sector == "c4" && !g.goalArea.everyone && g.gameOverArea == null && b.goalArea.everyone && b.gameOverArea.pilots && b.gameOverArea.enemies && !b.gameOverArea.allies);
		check("Areas: written and read back", StrikeMissionSpec.parse(b.toText()).toText() == b.toText() && b.toText().Contains("goal area: sector c4, everyone\n") && b.toText().Contains("game over area: sector a9, enemies, pilots\n"));
		check("Areas: a mission without them is written as before", !plain.toText().Contains("area") && !plain.hasAreas);
		check("Areas: enemies set it off when the file doesn't say", StrikeArea.parse("sector a9", false).toText(false) == "sector a9, enemies");
		AllyFails("Areas: a sector is needed", "goal area: course 5\n", "starts with a sector");
		AllyFails("Areas: on the map", "goal area: sector a999\n", "starts with a sector");
		AllyFails("Areas: who reaches it", "goal area: sector c4, enemies\n", "one pilot or everyone");
		AllyFails("Areas: who sets it off", "game over area: sector c4, everyone\n", "enemies, pilots or allies");
		AllyFails("Areas: not the same sector", "goal area: sector c4\ngame over area: sector c4\n", "can't be the same");
		foreach (KeyValuePair<String, String> c in StrikeEditorPresets.GameOverChoices)
			check("Areas: the editor's choice " + c.Key, StrikeArea.parse("sector a9, " + c.Value, false).toText(false) == "sector a9, " + c.Value);

		// Where it is.
		StrikeArea a = g.goalArea;
		check("Areas: the middle", a.x == 25f && a.y == 35f && a.contains(21f, 39f) && !a.contains(19.9f, 35f));
		check("Areas: distance and course", a.milesFrom(25f, 0f) == 30f && a.courseFrom(25f, 0f) == 0 && a.courseFrom(60f, 35f) == 270 && a.milesFrom(17f, 26f) == 5f);

		// Winning.
		Func<StrikeMissionSpec, int, double, bool, Out> decide = (m, left, minutes, inside) => StrikeRules.decide(m, false, false, left, false, minutes, inside);
		check("Areas: both are needed to win", decide(g, 0, 1, false) == Out.none && decide(g, 1, 1, true) == Out.none && decide(g, 0, 1, true) == Out.won);
		g.timeLimit = 5f;
		check("Areas: the time counts for both", decide(g, 0, 5, false) == Out.outOfTime);
		said("goal with a time limit", StrikeRules.goalText(g), "Destroy all 2 enemies. Then go to the goal area to win: sector C 4, 43 miles out on course 36. You have 5 minutes for all of it.");
		g.timeLimit = 0f;
		StrikeMissionSpec d = StrikeMissionSpec.parse("name: D\ngoal: defend\ntime limit: 5\ngoal area: sector c4\ncarrier: course 0, 5 miles\ntank: course 0, 50 miles, attacks\n");
		check("Areas: a defend mission, held out", decide(d, 1, 5, false) == Out.none && decide(d, 1, 5, true) == Out.won && decide(d, 1, 4, true) == Out.none);
		check("Areas: the carrier can still be lost then", StrikeRules.decide(d, false, false, 1, true, 6, false) == Out.carrierReached);
		said("status, held out", StrikeRules.watchStatus(d, new List<int>(), 6), "1 tank left. You held out long enough. Objectives complete, so go to the goal area: sector C 4.");

		// What the game says.
		said("goal, both", StrikeRules.goalText(b), "Destroy all 3 enemies. Then go to the goal area to win: sector C 4, 43 miles out on course 36. Game over area: sector A 9, 85 miles out on course 3. The mission fails when you or enemies enter it.");
		said("goal, co-op", StrikeRules.goalText(b, true), "Destroy all 3 enemies. Then go to the goal area to win: sector C 4, 43 miles out on course 36. Every pilot still flying has to be there at the same time. Game over area: sector A 9, 85 miles out on course 3. The mission fails when pilots or enemies enter it.");
		said("status", StrikeRules.areasStatus(b, false, 25f, 0f), " Goal area, for when the rest is done: sector C 4, course 0, 30 miles. Game over area: sector A 9, course 347, 81.4 miles.");
		said("status, in it", StrikeRules.areasStatus(g, true, 25f, 31f), " Objectives complete, so go to the goal area: sector C 4, you're in it.");
		said("the end", StrikeRules.summary(b, Out.gameOverArea, 1, TimeSpan.FromMinutes(2), 0, 0, StrikeArea.entered(StrikeArea.anEnemy(StrikeMissionSpec.Kind.tank))),
			"Mission failed: an enemy tank entered the game over area. You destroyed 1 enemy in 2 minutes.");
		said("the editor's goal", StrikeEditorPresets.goal(g), "destroy every enemy, then reach the goal area");
		check("Areas: the editor's summary", StrikeEditorPresets.summary(b).Contains("Goal area: sector C 4, in co-op everyone still flying has to get there. Game over area: sector A 9, set off by pilots or enemies."));
		check("Areas: older servers don't take them", StrikeRules.areasOnline(g, false) != null && StrikeRules.areasOnline(g, true) == null && StrikeRules.areasOnline(plain, false) == null);

		// Calls and entries.
		StrikeRules.DistanceCalls calls = new StrikeRules.DistanceCalls(StrikeRules.GameOverPilotWarnings, StrikeRules.GameOverRearmMiles);
		String heard = "";
		foreach (float miles in new[] { 9f, 5.1f, 4.9f, 4f, 6f, 4.9f, 1.9f, 1f, 9f, 1f })
			heard += calls.due(miles) ? "1" : "0";
		check("Areas: each warning once until they're well away: " + heard, heard == "0010001001");
		StrikeRules.AreaEntries e = new StrikeRules.AreaEntries();
		object who = new object();
		check("Areas: one that starts inside counts after leaving", !e.counts(who, a, 25f, 35f) && e.counts(who, a, 0f, 0f) && e.counts(who, a, 25f, 35f));

		// The server.
		DateTime t0 = new DateTime(2027, 1, 2, 12, 0, 0, DateTimeKind.Utc);
		Ref r = started(WithGoal, t0);
		r.inGoalArea("ann", true);
		r.destroy(0, "Ann");
		check("Areas: co-op, not before the rest is done", r.check(t0, 2) == Ref.Outcome.none);
		r.inGoalArea("ann", false);
		r.destroy(1, "Ann");
		check("Areas: co-op, goes on until someone is there", r.check(t0, 2) == Ref.Outcome.none && r.progress(t0).EndsWith("on the way to the goal area"));
		check("Areas: co-op, only changes are news", r.inGoalArea("bob", true) && !r.inGoalArea("bob", true));
		check("Areas: co-op, one pilot wins it", r.check(t0, 2) == Ref.Outcome.won);
		r = started(WithBoth, t0);
		for (int i = 0; i < 3; i++)
			r.destroy(i, "Ann");
		r.inGoalArea("ann", true);
		check("Areas: co-op, everyone is needed", r.check(t0, 2) == Ref.Outcome.none);
		r.inGoalArea("bob", true);
		check("Areas: co-op, and both win it", r.check(t0, 2) == Ref.Outcome.won);
		r.pilotDown("bob", t0, true);
		check("Areas: co-op, one shot down isn't waited for or counted", r.pilotsInGoalArea == 1 && r.check(t0, 1) == Ref.Outcome.won);
		r.leave("ann");
		check("Areas: co-op, one who left isn't counted", r.pilotsInGoalArea == 0);
		r = started(WithBoth, t0);
		r.enteredGameOver(By.ally, -1, "Ann");
		r.enteredGameOver(By.nobody, 7, "Ann");
		check("Areas: co-op, allies don't set this one off, nor an enemy that isn't there", r.check(t0, 1) == Ref.Outcome.none);
		r.enteredGameOver(By.pilot, -1, "Ann");
		check("Areas: co-op, a pilot does", r.check(t0, 1) == Ref.Outcome.gameOverArea && r.result(Ref.Outcome.gameOverArea, t0).StartsWith("Mission failed: Ann entered the game over area. "));
		r = started(WithBoth, t0);
		r.enteredGameOver(By.nobody, 2, "Ann");
		check("Areas: co-op, an enemy does", r.result(r.check(t0, 1), t0).StartsWith("Mission failed: an enemy tank entered the game over area. "));
	}
}
