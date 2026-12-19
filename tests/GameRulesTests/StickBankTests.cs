using System;
using TDV;

/// <summary>Flight stick bank: finer steps, 80 degrees before the roll, full stick still rolls (forum report).</summary>
static class StickBankTests
{
	public static void run(Action<String, bool, bool> check)
	{
		check("Centred stick is wings level", true, StickBank.bankAngle(0) == 0);
		check("A small push banks a little", true, StickBank.bankAngle(1) == 8);
		check("Left is negative bank", true, StickBank.bankAngle(-3) == -24);
		check("Just short of full stick is 80 degrees, still turning", true, StickBank.bankAngle(10) == 80 && StickBank.bankAngle(-10) == -80);
		check("Full stick still rolls (90 degrees)", true, StickBank.bankAngle(11) == 90 && StickBank.bankAngle(-11) == -90);
		check("Out-of-range readings are clamped", true, StickBank.bankAngle(40) == 90);
		bool increasing = true;
		for (int x = 1; x <= StickBank.Range; x++)
			if (StickBank.bankAngle(x) <= StickBank.bankAngle(x - 1))
				increasing = false;
		check("More stick always banks more", true, increasing);

		// Back stick in a bank: turn rate in degrees a second at 434 knots (500 mph), 60 degrees of bank.
		float level = (float)(Math.Tan(Math.PI / 3) * 1091 / 434);
		check("No pull keeps the level turn rate", true, StickBank.pullTurnRate(level, 60, 0f, 9f) == level);
		check("Pulling back tightens the turn", true, StickBank.pullTurnRate(level, 60, 0.5f, 9f) > level * 1.5f);
		float full = StickBank.pullTurnRate(level, 60, 1f, 9f);
		float real9g = (float)(1091 * Math.Sqrt(80) / 434); // the real turn rate at 9 g
		check("Full back stick turns like a 9 g turn", true, Math.Abs(full - real9g) < 0.05f);
		check("More pull, tighter turn", true, StickBank.pullTurnRate(level, 60, 0.3f, 9f) < StickBank.pullTurnRate(level, 60, 0.6f, 9f));
		check("No spare g, no tighter turn", true, StickBank.pullTurnRate(level, 60, 1f, 1.5f) == level);
		check("Left turns stay left", true, StickBank.pullTurnRate(-level, -60, 1f, 9f) < -level);
		check("Wings level: pull is all climb", true, Math.Abs(StickBank.pullClimbShare(0) - 1f) < 0.001f);
		check("60 degrees: half the pull climbs", true, Math.Abs(StickBank.pullClimbShare(60) - 0.5f) < 0.001f);
		check("80 degrees: little of the pull climbs", true, StickBank.pullClimbShare(-80) < 0.2f);
	}
}
