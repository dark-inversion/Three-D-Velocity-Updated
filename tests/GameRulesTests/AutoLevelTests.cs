using System;
using TDV;

/// <summary>Auto-level: letting go of the bank or nose keys eases the jet back to level (Cory's report: it kept turning).</summary>
static class AutoLevelTests
{
	static int ticksToLevelBank(int bank)
	{
		int ticks = 0;
		while (bank != 0 && ticks < 100)
		{
			bank = AutoLevel.easeBank(bank);
			ticks++;
		}
		return ticks;
	}

	static int ticksToLevelNose(int nose)
	{
		int ticks = 0;
		while (nose != 0 && ticks < 100)
		{
			nose = AutoLevel.easeNose(nose, null);
			ticks++;
		}
		return ticks;
	}

	public static void run(Action<String, bool, bool> check)
	{
		check("Bank eases toward level from the right", true, AutoLevel.easeBank(50) == 40);
		check("Bank eases toward level from the left", true, AutoLevel.easeBank(-50) == -40);
		check("A small bank levels without crossing over", true, AutoLevel.easeBank(5) == 0 && AutoLevel.easeBank(-3) == 0);
		check("Level wings stay level", true, AutoLevel.easeBank(0) == 0);
		check("A full 90 degree bank levels in about a second", true, ticksToLevelBank(90) <= 10);

		check("A climbing nose comes down", true, AutoLevel.easeNose(20, null) == 16);
		check("A diving nose comes up", true, AutoLevel.easeNose(-20, null) == -16);
		check("An odd nose angle levels without crossing over", true, AutoLevel.easeNose(3, null) == 0 && AutoLevel.easeNose(-1, null) == 0);
		check("A 30 degree climb levels in under a second", true, ticksToLevelNose(30) <= 8);

		// Realistic flight's pitch rate can hold the nose back.
		check("A refused pitch leaves the nose alone", true, AutoLevel.easeNose(20, up => false) == 20);
		int asked = 0;
		bool askedUp = false;
		AutoLevel.easeNose(-20, up => { asked++; askedUp = up; return asked == 1; });
		check("Easing stops at the first refusal, and a diving nose asks to go up", true, asked == 2 && askedUp);
	}
}
