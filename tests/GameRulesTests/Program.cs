using System;
using TDV;

static class Program
{
	static int failures;

	static void check(String name, bool expected, bool actual)
	{
		Console.WriteLine((expected == actual ? "PASS " : "FAIL ") + name);
		if (expected != actual)
			failures++;
	}

	static void checkText(String name, String expected, String input)
	{
		String actual = SpokenNumbers.expand(input);
		check(name + (actual == expected ? "" : " (got \"" + actual + "\")"), true, actual == expected);
	}

	static int Main()
	{
		String[] none = new String[0];
		String[] deadBot = { "B-W90TTC3D" };
		String[] deadPlayer = { "4ee30516-b409-4a3c-8e8e-73feb745d5e3" };

		// The freeze Cory found: online, shoot a bot down, then add another bot. Two jets are in the game
		// again (the player and the new bot), which used to end the match.
		check("Online: adding a bot after shooting one down keeps the match going", false,
			MatchRules.deathMatchOver(true, false, deadBot, 2, false));
		check("Online: shooting the only bot down keeps the match going", false,
			MatchRules.deathMatchOver(true, false, deadBot, 1, false));
		check("Online: the player being shot down ends the match", true,
			MatchRules.deathMatchOver(true, true, deadBot, 2, false));
		check("Online: landing ends the match", true,
			MatchRules.deathMatchOver(true, false, deadBot, 3, true));
		check("Online: another player shot down with two left behaves as before", true,
			MatchRules.deathMatchOver(true, false, deadPlayer, 2, false));
		check("Online: nobody shot down", false,
			MatchRules.deathMatchOver(true, false, none, 2, false));

		// Offline games are unchanged.
		check("Offline: a computer jet shot down with two left ends the match, as before", true,
			MatchRules.deathMatchOver(false, false, new[] { "B-1" }, 2, false));
		check("Offline: a computer jet shot down with three left keeps going", false,
			MatchRules.deathMatchOver(false, false, new[] { "x" }, 3, false));

		// Online death matches where shot-down pilots come back (timed or kill target): only the player's own jet
		// ends their game; the server ends it for everyone.
		check("Respawns: another player shot down with two left keeps going", false,
			MatchRules.deathMatchOver(true, false, deadPlayer, 2, false, true));
		check("Respawns: the player shot down ends their game (they come back)", true,
			MatchRules.deathMatchOver(true, true, deadPlayer, 2, false, true));
		check("Respawns: landing ends it", true, MatchRules.deathMatchOver(true, false, none, 3, true, true));

		// Death matches with more than two pilots, on servers that end the game for everyone.
		check("Four pilots: two shot down, two left, the game goes on until the server ends it", false,
			MatchRules.deathMatchOver(true, false, new[] { "a", "b" }, 2, false, false, true));
		check("Four pilots: the player shot down ends their game", true,
			MatchRules.deathMatchOver(true, true, new[] { "a" }, 3, false, false, true));
		check("Four pilots: landing ends it", true, MatchRules.deathMatchOver(true, false, none, 3, true, false, true));
		check("serverEnds only counts online", true,
			MatchRules.deathMatchOver(false, false, new[] { "x" }, 2, false, false, true));

		// Team death: over when one team is left, not when any team goes down.
		check("Team death: nobody down", false, MatchRules.teamDeathOver(false, 1, 1, -1, -1));
		check("Team death: waiting with one team", false, MatchRules.teamDeathOver(false, 2, -1, -1, -1));
		check("Team death: two teams, one down", true, MatchRules.teamDeathOver(false, 1, 0, -1, -1));
		check("Team death: three teams, one down", false, MatchRules.teamDeathOver(false, 1, 0, 2, -1));
		check("Team death: three teams, two down", true, MatchRules.teamDeathOver(false, 0, 0, 2, -1));
		check("Team death: the server decides", false, MatchRules.teamDeathOver(true, 1, 0, -1, -1));

		// The server's scoring.
		TDVServer.MatchScoring ms = new TDVServer.MatchScoring();
		check("Last jet standing has no respawns", false, ms.respawns);
		ms.set(TDVServer.ScoringRule.killTarget, 10, 3);
		check("Kill target respawns", true, ms.respawns);
		ms.addKill("Ann"); ms.addKill("Bob"); ms.addKill("Ann");
		check("Two of three kills isn't over", false, ms.isOver(DateTime.UtcNow));
		ms.addKill("Ann");
		check("Three kills wins", true, ms.isOver(DateTime.UtcNow));
		check("The result names the winner and the scores (" + ms.result(DateTime.UtcNow) + ")", true,
			ms.result(DateTime.UtcNow) == "Ann wins with 3 kills. Ann 3, Bob 1.");
		TDVServer.MatchScoring timed = new TDVServer.MatchScoring();
		timed.set(TDVServer.ScoringRule.timed, 5, 99);
		check("A timed game isn't over before it starts", false, timed.isOver(DateTime.UtcNow.AddHours(1)));
		DateTime t0 = new DateTime(2026, 12, 13, 22, 0, 0, DateTimeKind.Utc);
		timed.startedAt = t0;
		check("Seconds left", true, timed.secondsLeft(t0.AddMinutes(4)) == 60);
		check("Not over at 4 minutes", false, timed.isOver(t0.AddMinutes(4)));
		check("Over at 5 minutes", true, timed.isOver(t0.AddMinutes(5)));
		check("Nobody scored", true, timed.result(t0.AddMinutes(5)) == "Time's up! Nobody scored a kill.");
		timed.addKill("Cy"); timed.addKill("Di");
		check("A tie is said as a tie (" + timed.result(t0) + ")", true, timed.result(t0).StartsWith("Time's up! A tie between Cy and Di with 1 kill each."));
		ms.set((TDVServer.ScoringRule)9, 500, -3);
		check("Bad rule numbers are kept within limits", true, ms.rule == TDVServer.ScoringRule.lastStanding && ms.minutes == 60 && ms.target == 1);
		check("Config names read", true, TDVServer.MatchScoring.parseRule("kill-target") == TDVServer.ScoringRule.killTarget
			&& TDVServer.MatchScoring.parseRule("Timed") == TDVServer.ScoringRule.timed && TDVServer.MatchScoring.parseRule("last-standing") == TDVServer.ScoringRule.lastStanding);
		check("Descriptions", true, new TDVServer.MatchScoring().describe() == "last jet standing");

		check("Bot ids are recognised", true, MatchRules.isBotID("B-7UG69PQ"));
		check("Player ids are not bots", false, MatchRules.isBotID("Darkinversion"));
		check("No id is not a bot", false, MatchRules.isBotID(null));

		// Sector grid: every row name reads back as the same row, and N aims at the middle of the sector.
		bool roundTrip = true;
		for (int r = 0; r < 200; r++)
			if (SectorMath.rowNumber(SectorMath.rowName(r)) != r && !(r == 26 && SectorMath.rowName(r) == "z"))
				roundTrip = false;
		check("Row names read back as the same row (a..z, za.., zz..)", true, roundTrip);
		float x, y;
		check("a1 is a sector", true, SectorMath.tryParseCenter("a1", out x, out y));
		check("a1's middle is 5, 5", true, x == 5f && y == 5f);
		check("c9 is a sector (numbers starting with 9 used to be refused)", true, SectorMath.tryParseCenter("c9", out x, out y));
		check("c9's middle is 25, 85", true, x == 25f && y == 85f);
		check("Capital letters work: ZA90", true, SectorMath.tryParseCenter("ZA90", out x, out y) && x == 275f && y == 895f);
		check("z1 is row 25", true, SectorMath.tryParseCenter("z1", out x, out y) && x == 255f);
		check("No number is refused", false, SectorMath.tryParseCenter("c", out x, out y));
		check("No letter is refused", false, SectorMath.tryParseCenter("12", out x, out y));
		check("Column 0 is refused", false, SectorMath.tryParseCenter("a0", out x, out y));
		check("Column 261 is off the map", false, SectorMath.tryParseCenter("a261", out x, out y));
		check("Letters after the number are refused", false, SectorMath.tryParseCenter("a9e", out x, out y));
		check("Two letters other than z first are refused", false, SectorMath.tryParseCenter("ab3", out x, out y));
		check("Sector key says \"Sector A1\"", true, SectorMath.spoken("a,1") == "Sector A1");
		check("Sector key says \"Sector ZA90\"", true, SectorMath.spoken("za,90") == "Sector ZA90");
		check("Off the grid stays empty", true, SectorMath.spoken("") == "");

		// Numbers in spoken text. "1," from the stats screen used to crash the game.
		checkText("Stats line with 1,", "Kills: one, deaths: two. ", "Kills: 1, deaths: 2.");
		checkText("Thousands separators", "one thousand two hundred thirty four points ", "1,234 points");
		checkText("Decimals", "speed three point five ", "speed 3.5");
		checkText("Negative", "negative seven feet ", "-7 feet");
		checkText("Brackets kept", "(forty two) ", "(42)");
		checkText("Teens", "nineteen ", "19");
		checkText("Zeros inside", "one million five ", "1000005");
		checkText("Zero", "zero ", "0");
		checkText("Letters and digits left alone", "F16 at 12:30 ", "F16 at 12:30");
		checkText("Too big left alone", "12345678901234 ", "12345678901234");
		checkText("Odd commas left alone", "1,2,3 ", "1,2,3");
		bool threw = false;
		try
		{
			foreach (String odd in new[] { "1,", ",", "-", "1e5", "NaN", "∞", "1.", ".5", "--3", "1,,000", "٣", "", "   " })
				SpokenNumbers.expand(odd);
		}
		catch (Exception)
		{
			threw = true;
		}
		check("Odd text never throws", false, threw);

		HelperFeatureTests.run(check);

		// Other players' shots (forum report: guns sounded far longer than they were fired, while spectating).
		check("Replay: nothing waiting fires nothing", true, new FireReplay().shotsThisTick(0, true) == 0);
		check("Replay: a single shot fires at once", true, new FireReplay().shotsThisTick(1, true) == 1);
		check("Replay: a batch of 8 goes one a tick", true, new FireReplay().shotsThisTick(8, true) == 1);
		check("Replay: a batch of 18 (two bursts a tick for 9 ticks) goes three a tick", true, new FireReplay().shotsThisTick(18, true) == 3);
		bool alwaysInTime = true;
		for (int batch = 1; batch <= 60; batch++)
		{
			FireReplay pace = new FireReplay();
			int waiting = batch, ticks = 0;
			bool first = true;
			while (waiting > 0)
			{
				waiting -= pace.shotsThisTick(waiting, first);
				first = false;
				ticks++;
			}
			if (ticks > FireReplay.BatchTicks)
				alwaysInTime = false;
		}
		check("Replay: every batch up to 60 shots is played before the next batch arrives", true, alwaysInTime);
		FireReplay steady = new FireReplay();
		steady.shotsThisTick(9, true);
		check("Replay: a batch that arrives while one is still playing speeds the pace up", true, steady.shotsThisTick(25, true) == 4);
		TrackTests.run(check, System.IO.Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "TDV", "Tracks"));
		RaceRefereeTests.run(check);
		SavedLoginTests.run(check);
		LandingRulesTests.run(check);
		BrawlAlignmentTests.run(check);
		AutoLevelTests.run(check);
		NoseAngleCalloutTests.run(check);
		TargetClimbCalloutTests.run(check);
		StickBankTests.run(check);
		LockFilterTests.run(check);
		StoryCallsTests.run(check);
		StoryProgressTests.run(check);
		SpeechTextTests.run(check);
		MenuLetterTests.run(check);
		CockpitStateTests.run(check);

		Console.WriteLine(failures == 0 ? "All match rule tests passed." : failures + " match rule test(s) failed.");
		return failures == 0 ? 0 : 1;
	}
}
