using System;
using TDV;

// Flies the realistic flight computer pilot (TDV/ComputerPilot.cs) against a target, using the same rules
// Aircraft.cs applies to a computer jet: how far it may climb or dive in a tick, how fast a bank or the rudder
// turns it, what a split-S does, and the flight model for its speed.
static class ComputerPilotTests
{
	const float Dt = 0.1f;
	const float HardDeck = 10000f;
	static readonly float Weight = Airframe.Standard.weight(30000f); // full fuel and weapons

	/// <summary>A computer jet, moved the way Aircraft.cs moves one.</summary>
	class Jet
	{
		public float x, y, z, heading, speed;
		public int bank;
		public bool afterburner, groundAttack;
		public float afterburnerSeconds, lastZ = float.NaN, fallRate;
		public int brakeTicks, splitPhase, rollMs, splitSCount, stalledTicks;
		public float lowest = float.MaxValue;
		Random random;

		public Jet(int seed) { random = new Random(seed); }

		public float stall { get { return FlightModel.stallSpeed(z, Weight, false); } }
		float g { get { return FlightModel.availableG(speed, z, Weight, false); } }

		public ComputerPilot.Situation look(Jet target)
		{
			ComputerPilot.Situation s = new ComputerPilot.Situation();
			s.speed = speed;
			s.stallSpeed = stall;
			s.availableG = g;
			s.altitude = z;
			s.hardDeck = HardDeck;
			s.groundAttackRules = groundAttack;
			s.hasAfterburner = true;
			s.afterburnerOn = afterburner;
			s.fuelFraction = 1f;
			s.bank = bank;
			s.reacts = random.Next(1, 101) <= 80;
			s.considersSplitS = random.Next(0, 101) <= 10;
			if (target != null)
			{
				s.hasTarget = true;
				s.targetAltitude = target.z;
				float dx = target.x - x, dy = target.y - y;
				s.targetDistance = (float)Math.Sqrt(dx * dx + dy * dy);
				float off = (float)(Math.Atan2(dx, dy) * 180.0 / Math.PI) - heading;
				while (off > 180f) off -= 360f;
				while (off < -180f) off += 360f;
				s.angleOff = (int)Math.Abs(off);
				s.turnDirection = s.angleOff == 0 ? 0 : Math.Sign(off);
				s.targetBehind = s.angleOff >= 100;
			}
			return s;
		}

		public void tick(Jet target)
		{
			float vertical = 0f; // feet moved by a dive this tick
			if (splitPhase == 0)
			{
				ComputerPilot.Decision d = ComputerPilot.decide(look(target));
				afterburner = d.afterburner;
				if (d.splitS)
				{
					splitPhase = 1;
					splitSCount++;
					bank = 90;
					rollMs = 0;
				}
				else
				{
					bank = d.bank;
					if (d.brake)
						brakeTicks = 5;
					heading += d.rudder * 3f * Dt;
					float step = Math.Min(200f, speed * 5280f / 3600f * Dt * 0.866f);
					if (d.climb > 0)
					{
						float m = speed / stall;
						z += m < 1.4f ? 0f : m < 2f ? step * 0.3f : step;
						if (target != null && target.z > HardDeck && Math.Abs(z - target.z) <= step + 50f)
							z = target.z;
					}
					else if (d.climb < 0)
					{
						z -= step;
						if (target != null && Math.Abs(z - target.z) <= step + 50f)
							z = target.z;
						if (z < 1000f)
							z = 1000f;
					}
				}
			}
			else
				afterburner = false;

			// Move.
			float feet = speed * 5280f / 3600f * Dt;
			if (splitPhase == 2)
				vertical = -feet;
			else
			{
				x += (float)Math.Sin(heading * Math.PI / 180.0) * feet / 5280f;
				y += (float)Math.Cos(heading * Math.PI / 180.0) * feet / 5280f;
			}
			z += vertical;

			// Speed, as Aircraft.realisticSpeedStep works it out for a computer jet.
			bool stalled = speed < stall;
			afterburnerSeconds = afterburner ? afterburnerSeconds + Dt : 0f;
			float available = g;
			float pull = 1f;
			if (bank != 0)
				pull = Math.Min(FlightModel.gForBank(bank), available);
			if (splitPhase == 2)
				pull = available;
			float thrust = FlightModel.thrust(0.95f * FlightModel.MilitaryEngineSpeed, afterburnerSeconds, false, speed, z);
			float dz = float.IsNaN(lastZ) ? 0f : z - lastZ;
			float pitch = feet > 1f ? (float)(Math.Atan2(dz, feet) * 180.0 / Math.PI) : 0f;
			lastZ = z;
			speed = Math.Min(1500f, FlightModel.step(speed, z, pitch, Weight, Math.Max(pull, 0f), thrust, false, brakeTicks > 0, Dt));
			if (brakeTicks > 0)
				brakeTicks--;

			if (!stalled)
			{
				// Banking turns the jet, no faster than the g it can pull allows.
				if (bank != 0 && Math.Abs(bank) != 90)
				{
					float rate = (float)(Math.Tan(bank * Math.PI / 180.0) * 1091.0 / (speed * 0.868976242f));
					float limit = FlightModel.maxTurnRate(speed, available);
					if (Math.Abs(rate) > limit)
						rate = Math.Sign(rate) * limit;
					if (rate >= 0f && rate <= 1f)
						rate = 1f;
					heading += rate * Dt;
				}
				// The split-S: a one second roll onto its back, then straight down until it can pull out, facing the other way.
				if (splitPhase == 1 && (rollMs += 100) > 1000)
				{
					splitPhase = 2;
					bank = 0;
					rollMs = 0;
				}
				else if (splitPhase == 2 && (rollMs += 100) > FlightModel.quarterLoopSeconds(speed, available - 1f) * 1000f)
				{
					splitPhase = 0;
					heading += 180f;
				}
				fallRate = 0f;
			}
			else
			{
				stalledTicks++;
				fallRate -= FlightModel.Gravity * Dt;
				z += fallRate * Dt;
			}
			while (heading >= 360f) heading -= 360f;
			while (heading < 0f) heading += 360f;
			if (z < lowest)
				lowest = z;
		}

		/// <summary>The target: flies a steady circle at one height and speed.</summary>
		public void circle(float degreesPerSecond)
		{
			heading += degreesPerSecond * Dt;
			float feet = speed * 5280f / 3600f * Dt;
			x += (float)Math.Sin(heading * Math.PI / 180.0) * feet / 5280f;
			y += (float)Math.Cos(heading * Math.PI / 180.0) * feet / 5280f;
		}
	}

	static Jet Target(float altitude, float miles)
	{
		Jet t = new Jet(0);
		t.y = miles;
		t.z = altitude;
		t.speed = 450f;
		return t;
	}

	static Jet Chaser(int seed, float altitude, float speed, float heading)
	{
		Jet j = new Jet(seed);
		j.z = altitude;
		j.speed = speed;
		j.heading = heading;
		return j;
	}

	/// <summary>Seconds until the chaser is within 300 feet of the target's height, or -1 if it never is.</summary>
	static float Chase(Jet chaser, Jet target, float seconds, float targetTurn, out float secondsNoseOn)
	{
		float reached = -1f;
		int noseOn = 0;
		for (int i = 0; i < (int)(seconds / Dt); i++)
		{
			target.circle(targetTurn);
			chaser.tick(target);
			if (reached < 0f && Math.Abs(chaser.z - target.z) <= 300f)
				reached = i * Dt;
			ComputerPilot.Situation s = chaser.look(target);
			if (s.angleOff <= 20 && Math.Abs(chaser.z - target.z) <= 300f)
				noseOn++;
		}
		secondsNoseOn = noseOn * Dt;
		return reached;
	}

	public static void Run(Action<string, float, float, float> check)
	{
		Console.WriteLine("Computer pilot with realistic flight");

		// The fault this pilot was written for: the player at 20,000 feet and the computer jets stuck near the hard deck.
		for (int seed = 1; seed <= 5; seed++)
		{
			Jet target = Target(20000f, 5f);
			Jet chaser = Chaser(seed, 11000f, 400f, seed * 72f);
			float noseOn;
			float reached = Chase(chaser, target, 300f, 3f, out noseOn);
			string run = $" (run {seed})";
			check("Climbs from 11,000 ft to a circling target at 20,000 ft, seconds" + run, reached, 0f, 90f);
			check("Never stalls on the way or in the fight, ticks stalled" + run, chaser.stalledTicks, 0f, 0f);
			check("Stays above the hard deck, lowest height in feet" + run, chaser.lowest, HardDeck, 60000f);
			check("Spends time with its nose on the target at the target's height, seconds of 300" + run, noseOn, 20f, 300f);
		}

		// A target between the hard deck and the holding height used to be out of reach: the old rules climbed and
		// dived by the same amount each tick.
		{
			Jet target = Target(11000f, 3f);
			Jet chaser = Chaser(7, 12000f, 500f, 0f);
			float noseOn;
			float reached = Chase(chaser, target, 120f, 3f, out noseOn);
			check("Comes down to a target at 11,000 ft, seconds", reached, 0f, 30f);
			check("And stays above the hard deck, lowest height in feet", chaser.lowest, HardDeck, 60000f);
		}

		// A target far above, starting slow and turned away.
		{
			Jet target = Target(35000f, 10f);
			Jet chaser = Chaser(3, 12000f, 300f, 180f);
			float noseOn;
			float reached = Chase(chaser, target, 400f, 2f, out noseOn);
			check("Climbs from 12,000 ft to a target at 35,000 ft, seconds", reached, 0f, 240f);
			check("Without stalling, ticks stalled", chaser.stalledTicks, 0f, 0f);
		}

		// With nothing to chase it holds just above the hard deck, wings level.
		{
			Jet chaser = Chaser(2, 10500f, 350f, 0f);
			for (int i = 0; i < 1200; i++)
				chaser.tick(null);
			check("With no target, climbs to the holding height and stays, feet", chaser.z, HardDeck + ComputerPilot.HoldAboveDeck, HardDeck + ComputerPilot.HoldAboveDeck + 300f);
			check("With no target, wings level", chaser.bank, 0f, 0f);
		}

		// A death match target below the hard deck is left alone.
		{
			Jet target = Target(6000f, 3f);
			Jet chaser = Chaser(4, 14000f, 500f, 0f);
			float noseOn;
			Chase(chaser, target, 120f, 3f, out noseOn);
			check("Doesn't dive after a death match target below the hard deck, lowest height in feet", chaser.lowest, 12000f, 60000f);
		}

		// In a mission the hard deck rule is lifted.
		{
			Jet target = Target(6000f, 3f);
			Jet chaser = Chaser(4, 14000f, 500f, 0f);
			chaser.groundAttack = true;
			float noseOn;
			float reached = Chase(chaser, target, 120f, 3f, out noseOn);
			check("In a mission, follows a target below the hard deck, seconds", reached, 0f, 60f);
		}

		Decisions(check);
	}

	static ComputerPilot.Situation Flying(float altitude, float speed)
	{
		ComputerPilot.Situation s = new ComputerPilot.Situation();
		s.altitude = altitude;
		s.speed = speed;
		s.stallSpeed = FlightModel.stallSpeed(altitude, Weight, false);
		s.availableG = FlightModel.availableG(speed, altitude, Weight, false);
		s.hardDeck = HardDeck;
		s.hasAfterburner = true;
		s.fuelFraction = 1f;
		s.reacts = true;
		s.considersSplitS = true;
		return s;
	}

	static ComputerPilot.Situation Behind(ComputerPilot.Situation s, float targetAltitude)
	{
		s.hasTarget = true;
		s.targetAltitude = targetAltitude;
		s.targetDistance = 2f;
		s.angleOff = 170;
		s.turnDirection = 1;
		s.targetBehind = true;
		return s;
	}

	static void Decisions(Action<string, float, float, float> check)
	{
		ComputerPilot.Decision d;

		check("A split-S at 500 mph and 11,000 ft costs thousands of feet", ComputerPilot.splitSAltitudeLoss(500f, FlightModel.availableG(500f, 11000f, Weight, false)), 2500f, 6000f);

		d = ComputerPilot.decide(Behind(Flying(11000f, 500f), 20000f));
		check("No split-S for a target behind and above", d.splitS ? 1 : 0, 0, 0);
		check("It turns hard toward it instead, bank in degrees", d.bank, 60, 75);

		d = ComputerPilot.decide(Behind(Flying(13000f, 500f), 10500f));
		check("No split-S when the dive would end below the hard deck", d.splitS ? 1 : 0, 0, 0);

		d = ComputerPilot.decide(Behind(Flying(26000f, 500f), 18000f));
		check("A split-S for a target behind and far below, with height to spare", d.splitS ? 1 : 0, 1, 1);

		ComputerPilot.Situation slow = Behind(Flying(15000f, 0f), 20000f);
		slow.speed = slow.stallSpeed * 1.15f;
		slow.bank = 60;
		d = ComputerPilot.decide(slow);
		check("Close to a stall: wings level", d.bank, 0, 0);
		check("Close to a stall: no climbing", d.climb, 0, 0);
		check("Close to a stall: afterburner", d.afterburner ? 1 : 0, 1, 1);

		slow.speed = slow.stallSpeed * 1.05f;
		d = ComputerPilot.decide(slow);
		check("Almost stalled with height in hand: dives for speed", d.climb, -1, -1);
		slow.altitude = 10800f;
		d = ComputerPilot.decide(slow);
		check("Almost stalled just above the hard deck: doesn't dive below it", d.climb, 0, 0);

		ComputerPilot.Situation ahead = Flying(20000f, 550f);
		ahead.hasTarget = true;
		ahead.targetAltitude = 20000f;
		ahead.targetDistance = 3f;
		ahead.angleOff = 4;
		ahead.turnDirection = -1;
		ahead.bank = -60;
		d = ComputerPilot.decide(ahead);
		check("Target nearly dead ahead: wings level", d.bank, 0, 0);
		check("Target nearly dead ahead: rudder toward it", d.rudder, -1, -1);

		ComputerPilot.Situation runway = Flying(0f, 150f);
		runway.onRunway = true;
		runway.stallSpeed = FlightModel.stallSpeed(0f, Weight, true);
		d = ComputerPilot.decide(runway);
		check("On the runway at 150 mph: too slow to lift off yet", d.climb, 0, 0);
		runway.speed = 200f;
		d = ComputerPilot.decide(runway);
		check("On the runway at 200 mph: lifts off", d.climb, 1, 1);

		ComputerPilot.Situation dry = Behind(Flying(20000f, 600f), 20000f);
		dry.fuelFraction = 0.05f;
		d = ComputerPilot.decide(dry);
		check("Nearly out of fuel: no afterburner for a turn", d.afterburner ? 1 : 0, 0, 0);
	}
}
