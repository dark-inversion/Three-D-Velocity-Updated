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

	// A forum player pulled the throttle to idle at about 500 knots, zoomed up at 76 degrees until the speed key said
	// 80 knots, levelled off and heard the speed "climb" back toward 500 knots. The speed key read only the level part of
	// the speed; the jet itself kept slowing all along. This flies the same thing and checks the jet never speeds up.
	static void IdleZoomClimb()
	{
		Console.WriteLine("Idle zoom climb");
		float mph = 575f, alt = 10500f, pitch = 0f, highest = mph;
		float idle = FlightModel.IdleEngineSpeed;
		bool sped = false;
		float horizontalAtTop = 0f, trueAtTop = 0f;
		void tick()
		{
			float before = mph;
			float t = FlightModel.thrust(idle, 0f, false, mph, alt);
			mph = FlightModel.step(mph, alt, pitch, Weight, 1f, t, false, false, Dt);
			alt += mph * FlightModel.MphToFps * (float)Math.Sin(pitch * Math.PI / 180.0) * Dt;
			if (mph > before + 0.01f)
				sped = true;
		}
		while (pitch < 76f) { pitch += 2f; tick(); }
		while (mph * Math.Cos(pitch * Math.PI / 180.0) / 1.15078 > 85.0) tick();
		horizontalAtTop = mph * (float)Math.Cos(pitch * Math.PI / 180.0) / 1.15078f;
		trueAtTop = mph / 1.15078f;
		while (pitch > 0f) { pitch -= 1f; tick(); }
		for (int i = 0; i < 600; i++) tick();
		Check("Top of the zoom: level part of the speed, knots (what the speed key used to say)", horizontalAtTop, 70f, 86f);
		Check("Top of the zoom: true airspeed, knots (what the speed key says now)", trueAtTop, 250f, 450f);
		Check("Top of the zoom: true airspeed is above the stall speed, knots", trueAtTop - FlightModel.stallSpeed(alt, Weight, false) / 1.15078f, 50f, 400f);
		Check("Jet never sped up at idle without diving (1 = it did)", sped ? 1f : 0f, 0f, 0f);
		Check("A minute of level flight at idle after the zoom, knots (still slowing)", mph / 1.15078f, 100f, 260f);
	}

	// Flies level at full power until the speed stops changing; returns the top speed in mph.
	static float TopSpeed(float altitude, bool afterburner)
	{
		float mph = 400f;
		float ab = 0f;
		for (int i = 0; i < 20000; i++)
		{
			if (afterburner)
				ab += Dt;
			float t = FlightModel.thrust(FlightModel.MilitaryEngineSpeed, ab, false, mph, altitude);
			mph = FlightModel.step(mph, altitude, 0f, Weight, 1f, t, false, false, Dt);
		}
		return mph;
	}

	// Level flight at full power for a jet type, capped at its top speed like the game does.
	static float JetTopSpeed(Jet jet, float altitude, float gameLoad)
	{
		float mph = 300f, ab = 0f, weight = jet.Airframe.weight(gameLoad);
		for (int i = 0; i < 20000; i++)
		{
			ab += Dt;
			float t = FlightModel.thrust(FlightModel.MilitaryEngineSpeed, ab, false, mph, altitude, jet.Airframe);
			mph = Math.Min(jet.TopSpeed, FlightModel.step(mph, altitude, 0f, weight, 1f, t, false, false, Dt, jet.Airframe));
		}
		return mph;
	}

	static void JetChecks()
	{
		Console.WriteLine("Jet types");
		Check("The original jet's airframe is FlightModel's own numbers", Jets.Original.Airframe == Airframe.Standard ? 1 : 0, 1, 1);
		Check("Leaving out the airframe gives the same thrust as the original jet's",
			FlightModel.thrust(500f, 1f, false, 600f, 10000f) - FlightModel.thrust(500f, 1f, false, 600f, 10000f, Jets.Original.Airframe), 0f, 0f);
		var ids = new System.Collections.Generic.HashSet<byte>();
		foreach (Jet jet in Jets.All)
		{
			Check(jet.Name + ": id is unique", ids.Add(jet.Id) ? 1 : 0, 1, 1);
			Check(jet.Name + ": found by its id", Jets.byId(jet.Id) == jet ? 1 : 0, 1, 1);
			// Full game fuel (27,000) plus a typical weapon load (about 3,000): it must still lift off at the game's speeds.
			float full = 30000f;
			Check(jet.Name + ": gear-down stall speed with full fuel, mph (takeoff is at about 150-200)",
				FlightModel.stallSpeed(0f, jet.Airframe.weight(full), true, jet.Airframe), 90f, 175f);
			Check(jet.Name + ": clean stall speed at 30,000 ft, mph", FlightModel.stallSpeed(30000f, jet.Airframe.weight(20000f), false, jet.Airframe), 150f, 330f);
			float high = JetTopSpeed(jet, 36000f, 20000f);
			Check(jet.Name + ": reaches near its top speed at 36,000 ft, mph", high, Math.Min(jet.TopSpeed, 1150f) * 0.8f, jet.TopSpeed);
			Check(jet.Name + ": wing can pull its g limit at 500 mph, sea level", FlightModel.availableG(500f, 0f, jet.Airframe.weight(20000f), false, jet.Airframe), jet.Airframe.MaxG - 0.01f, jet.Airframe.MaxG);
			Check(jet.Name + ": toughness", jet.Toughness, 0.5f, 2.5f);
			Check(jet.Name + ": engine pitch within the sound system's range, semitones", jet.EngineSemitones, -4f, 4f);
			Check(jet.Name + ": spoken description present", string.IsNullOrWhiteSpace(jet.Description) || string.IsNullOrWhiteSpace(jet.Summary) ? 0 : 1, 1, 1);
		}
		Check("X-29 turns faster than the Gripen at 250 mph, 15,000 ft, degrees per second",
			FlightModel.maxTurnRate(250f, FlightModel.availableG(250f, 15000f, Jets.X29.Airframe.weight(20000f), false, Jets.X29.Airframe))
			- FlightModel.maxTurnRate(250f, FlightModel.availableG(250f, 15000f, Jets.Gripen.Airframe.weight(20000f), false, Jets.Gripen.Airframe)), 0.3f, 20f);
		Console.WriteLine("Jet unlocks");
		{
			string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "tdv-unlocks-" + Guid.NewGuid().ToString("N"));
			System.IO.Directory.CreateDirectory(dir);
			string file = System.IO.Path.Combine(dir, "jet_unlocks.tdv");
			var u = new JetUnlocks(file, "pilot@pc");
			Check("Open jets need no unlock", u.has(Jets.F22) ? 1 : 0, 1, 1);
			Check("The X-29 starts locked", u.has(Jets.X29) ? 0 : 1, 1, 1);
			u.unlock(Jets.X29);
			Check("Unlocked X-29 is kept after restarting", new JetUnlocks(file, "pilot@pc").has(Jets.X29) ? 1 : 0, 1, 1);
			Check("Someone else's unlock file unlocks nothing", new JetUnlocks(file, "other@pc").has(Jets.X29) ? 0 : 1, 1, 1);
			System.IO.File.WriteAllLines(file, new[] { "6", "made-up signature" });
			Check("An edited unlock file unlocks nothing", new JetUnlocks(file, "pilot@pc").has(Jets.X29) ? 0 : 1, 1, 1);
			Check("Server unlock: 25 kills opens the X-29", Jets.unlockedOnline(Jets.X29, 25, false) ? 1 : 0, 1, 1);
			Check("Server unlock: 24 kills doesn't", Jets.unlockedOnline(Jets.X29, 24, false) ? 0 : 1, 1, 1);
			Check("Server unlock: never for guests", Jets.unlockedOnline(Jets.X29, 100, true) ? 0 : 1, 1, 1);
			Check("Server unlock: open jets for everyone", Jets.unlockedOnline(Jets.A10, 0, true) ? 1 : 0, 1, 1);
			System.IO.Directory.Delete(dir, true);
		}
		Check("Unknown id falls back to the original jet", Jets.byId(250) == Jets.Original ? 1 : 0, 1, 1);
		Check("A-10 has no afterburner", Jets.A10.HasAfterburner ? 0 : 1, 1, 1);
		Check("A-10 missiles", Jets.A10.Missiles, 16, 16);
		Check("A-10 cruise missiles", Jets.A10.CruiseMissiles, 0, 0);
		Check("A-10 top speed, mph", JetTopSpeed(Jets.A10, 0f, 20000f), 400f, 450f);
		// The F-22's engines carry it well past the speed of sound without afterburner, faster than the original jet.
		{
			float f22 = 600f, orig = 600f;
			for (int i = 0; i < 20000; i++)
			{
				f22 = FlightModel.step(f22, 36000f, 0f, Jets.F22.Airframe.weight(15000f), 1f,
					FlightModel.thrust(800f, 0f, false, f22, 36000f, Jets.F22.Airframe), false, false, Dt, Jets.F22.Airframe);
				orig = FlightModel.step(orig, 36000f, 0f, FlightModel.EmptyWeight + 15000f, 1f,
					FlightModel.thrust(800f, 0f, false, orig, 36000f), false, false, Dt);
			}
			Check("F-22 Mach number without afterburner at 36,000 ft", FlightModel.mach(f22, 36000f), 1.3f, 2.2f);
			Check("F-22 is faster than the original jet without afterburner, Mach", FlightModel.mach(f22, 36000f) - FlightModel.mach(orig, 36000f), 0.1f, 1f);
		}
		// Small jets turn tighter at low speed than the heavy original jet.
		Check("Gripen turns faster than the original jet at 300 mph, 15,000 ft, degrees per second",
			FlightModel.maxTurnRate(300f, FlightModel.availableG(300f, 15000f, Jets.Gripen.Airframe.weight(20000f), false, Jets.Gripen.Airframe))
			- FlightModel.maxTurnRate(300f, FlightModel.availableG(300f, 15000f, FlightModel.EmptyWeight + 20000f, false)), 0.5f, 20f);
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

		Console.WriteLine("Missiles (realistic flight)");
		foreach (float launcher in new[] { 0f, 600f, 1200f })
		{
			// A missile that misses: fly it until it is spent, as the game does each tick.
			float speed = 1500f + launcher, seconds = 0f, miles = 0f;
			while (!FlightModel.missileSpent(speed, seconds) && seconds < 600f)
			{
				seconds += Dt;
				speed = FlightModel.missileSpeed(speed, seconds, Dt);
				miles += speed / 3600f * Dt;
			}
			Check("A missed missile fired at " + launcher + " mph ends (seconds of flight)", seconds, 10f, FlightModel.MissileMaxFlightSeconds);
			Check("It still reaches a useful range first (miles)", miles, 5f, 15f);
		}

		Console.WriteLine("Energy");
		{
			// Straight up at 500 mph, full afterburner: speed must fall.
			float mph = 500f, ab = 10f, alt = 15000f;
			for (int i = 0; i < 100; i++)
			{
				float t = FlightModel.thrust(800f, ab, false, mph, alt);
				mph = FlightModel.step(mph, alt, 90f, Weight, 1f, t, false, false, Dt);
				alt += mph * FlightModel.MphToFps * Dt;
			}
			Check("Speed after 10 s climbing straight up from 500 mph in afterburner, mph", mph, 200f, 420f);
		}
		{
			// 45 degree dive at idle from 400 mph: speed must rise.
			float mph = 400f, alt = 30000f;
			for (int i = 0; i < 100; i++)
			{
				float t = FlightModel.thrust(30f, 0f, false, mph, alt);
				mph = FlightModel.step(mph, alt, -45f, Weight, 1f, t, false, false, Dt);
				alt -= mph * FlightModel.MphToFps * 0.707f * Dt;
			}
			Check("Speed after 10 s in a 45 degree dive at idle from 400 mph, mph", mph, 480f, 650f);
		}
		{
			// Sustained 7 g turn at 450 mph, 15,000 ft, full power without afterburner: bleeds speed.
			float mph = 450f, alt = 15000f;
			for (int i = 0; i < 50; i++)
			{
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

		{
			// Knocked down to 0 mph at 12,000 ft (a cruise missile hit in a race), full power, wings level: the jet
			// must pick up speed again and fly before it falls far. It used to stay at about 1 mph and hit the ground.
			float mph = 0f, alt = 12000f, fall = 0f, seconds = 0f;
			while (mph < FlightModel.stallSpeed(alt, Weight, false) && seconds < 60f)
			{
				seconds += Dt;
				fall += FlightModel.Gravity * Dt;
				alt -= fall * Dt;
				mph = FlightModel.step(mph, alt, 0f, Weight, 1f, FlightModel.thrust(800f, 0f, false, mph, alt), false, false, Dt);
			}
			Check("Seconds to get flying speed back from 0 mph at 12,000 ft, full power, level", seconds, 3f, 20f);
			Check("Height lost doing it without diving for speed, feet", 12000f - alt, 0f, 6000f);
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

		IdleZoomClimb();

		JetChecks();

		ComputerPilotTests.Run(Check);

		Console.WriteLine(failures == 0 ? "All flight model checks passed." : $"{failures} flight model check(s) failed.");
		return failures == 0 ? 0 : 1;
	}
}
