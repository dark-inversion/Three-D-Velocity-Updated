using System;
using TDV;

// Flies the realistic flight model on its own and compares it with published figures for
// twin-engine fighters such as the F-15. Ranges are wide on purpose: the model is meant to
// feel right, not to match one aircraft exactly.
static class Program
{
	const float Dt = 0.1f; // the game's tick
	const float Weight = FlightModel.EmptyWeight + 20000f; // jet with most of its fuel
	static int failures;

	static void Check(string what, float value, float low, float high)
	{
		bool ok = value >= low && value <= high;
		if (!ok)
			failures++;
		Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}: {value:0.##} (expected {low}..{high})");
	}

	// Flies level at full power until the speed stops changing; returns the top speed in mph.
	static float TopSpeed(float altitude, bool afterburner)
	{
		float mph = 400f;
		float ab = 0f;
		for (int i = 0; i < 20000; i++) {
			if (afterburner)
				ab += Dt;
			float t = FlightModel.thrust(FlightModel.MilitaryEngineSpeed, ab, false, mph, altitude);
			mph = FlightModel.step(mph, altitude, 0f, Weight, 1f, t, false, false, Dt);
		}
		return mph;
	}

	static int Main()
	{
		Console.WriteLine("Air");
		Check("Density at 36,000 ft (fraction of sea level)", FlightModel.densityRatio(36000f), 0.29f, 0.31f);
		Check("Speed of sound at sea level, mph", FlightModel.speedOfSound(0f), 755f, 770f);
		Check("Speed of sound at 36,000 ft, mph", FlightModel.speedOfSound(36000f), 655f, 670f);

		Console.WriteLine("Stall");
		Check("Stall speed, sea level, clean, mph", FlightModel.stallSpeed(0f, Weight, false), 140f, 180f);
		Check("Stall speed, sea level, gear down, mph", FlightModel.stallSpeed(0f, Weight, true), 120f, 150f);
		Check("Stall speed, 30,000 ft, clean, mph", FlightModel.stallSpeed(30000f, Weight, false), 230f, 300f);
		Check("Game takeoff speed (150 mph) is above the gear-down stall speed of a jet with full fuel",
			150f - FlightModel.stallSpeed(0f, FlightModel.EmptyWeight + 27000f, true), 0f, 30f);

		Console.WriteLine("Top speed");
		Check("Full afterburner, sea level, mph", TopSpeed(0f, true), 850f, 1000f);
		Check("Full afterburner, 40,000 ft, mph", TopSpeed(40000f, true), 1250f, 1700f);
		Check("Full power without afterburner, sea level, mph", TopSpeed(0f, false), 650f, 800f);

		Console.WriteLine("Energy");
		{
			// Straight up at 500 mph, full afterburner: speed must fall.
			float mph = 500f, ab = 10f, alt = 15000f;
			for (int i = 0; i < 100; i++) {
				float t = FlightModel.thrust(800f, ab, false, mph, alt);
				mph = FlightModel.step(mph, alt, 90f, Weight, 1f, t, false, false, Dt);
				alt += mph * FlightModel.MphToFps * Dt;
			}
			Check("Speed after 10 s climbing straight up from 500 mph in afterburner, mph", mph, 200f, 420f);
		}
		{
			// 45 degree dive at idle from 400 mph: speed must rise.
			float mph = 400f, alt = 30000f;
			for (int i = 0; i < 100; i++) {
				float t = FlightModel.thrust(30f, 0f, false, mph, alt);
				mph = FlightModel.step(mph, alt, -45f, Weight, 1f, t, false, false, Dt);
				alt -= mph * FlightModel.MphToFps * 0.707f * Dt;
			}
			Check("Speed after 10 s in a 45 degree dive at idle from 400 mph, mph", mph, 480f, 650f);
		}
		{
			// Sustained 7 g turn at 450 mph, 15,000 ft, full power without afterburner: bleeds speed.
			float mph = 450f, alt = 15000f;
			for (int i = 0; i < 50; i++) {
				float t = FlightModel.thrust(800f, 0f, false, mph, alt);
				mph = FlightModel.step(mph, alt, 0f, Weight, 7f, t, false, false, Dt);
			}
			Check("Speed after 5 s of a 7 g turn from 450 mph, mph", mph, 250f, 420f);
		}
		{
			float mph = 500f, alt = 15000f;
			float before = mph;
			for (int i = 0; i < 50; i++)
				mph = FlightModel.step(mph, alt, 0f, Weight, 1f, FlightModel.thrust(30f, 0f, false, mph, alt), false, true, Dt);
			Check("Speed lost in 5 s at idle with the speed brake from 500 mph, mph", before - mph, 30f, 120f);
		}

		Console.WriteLine("Turning");
		// Real fighters reach their 9 g limit at about 400 to 450 knots near sea level (the "corner speed").
		float g450 = FlightModel.availableG(450f, 0f, Weight, false);
		Check("G available at 450 mph, sea level (capped at the 9 g limit)", g450, 8.9f, 9.0f);
		Check("Best turn rate at 450 mph, sea level, degrees per second", FlightModel.maxTurnRate(450f, g450), 17f, 26f);
		Check("G available at 450 mph, 15,000 ft (thinner air)", FlightModel.availableG(450f, 15000f, Weight, false), 5f, 7.5f);
		float g200 = FlightModel.availableG(200f, 15000f, Weight, false);
		Check("G available at 200 mph, 15,000 ft", g200, 1.1f, 2.5f);
		Check("Best turn rate at 200 mph, degrees per second", FlightModel.maxTurnRate(200f, g200), 3f, 15f);
		Check("G for a 60 degree bank", FlightModel.gForBank(60f), 1.99f, 2.01f);

		Console.WriteLine("Loops");
		Check("Pull out of a vertical dive at 450 mph pulling 8 g over gravity, seconds",
			FlightModel.quarterLoopSeconds(450f, 8f), 2f, 5f);

		Console.WriteLine(failures == 0 ? "All flight model checks passed." : $"{failures} flight model check(s) failed.");
		return failures == 0 ? 0 : 1;
	}
}
