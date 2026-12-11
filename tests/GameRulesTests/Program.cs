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
		try {
			foreach (String odd in new[] { "1,", ",", "-", "1e5", "NaN", "∞", "1.", ".5", "--3", "1,,000", "٣", "", "   " })
				SpokenNumbers.expand(odd);
		} catch (Exception) {
			threw = true;
		}
		check("Odd text never throws", false, threw);

		Console.WriteLine(failures == 0 ? "All match rule tests passed." : failures + " match rule test(s) failed.");
		return failures == 0 ? 0 : 1;
	}
}
