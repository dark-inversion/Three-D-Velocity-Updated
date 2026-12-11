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

		Console.WriteLine(failures == 0 ? "All match rule tests passed." : failures + " match rule test(s) failed.");
		return failures == 0 ? 0 : 1;
	}
}
