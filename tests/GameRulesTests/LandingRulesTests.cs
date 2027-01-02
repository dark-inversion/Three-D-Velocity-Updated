using System;
using TDV;

/// <summary>The landing rules and the spoken reason for a crash on landing (forum report: crashing at "250").</summary>
static class LandingRulesTests
{
	static LandingRules.Touchdown good(bool realistic)
	{
		return new LandingRules.Touchdown
		{
			realistic = realistic,
			gearDown = true,
			speed = realistic ? 240f : 380f,
			noseAngle = -5,
			clearedToLand = true,
			milesFromBeacon = 2f
		};
	}

	public static void run(Action<String, bool, bool> check)
	{
		check("Speeds are said in knots: 250 mph", true, LandingRules.knots(250f) == 217);
		check("The realistic landing speed is a round number of knots below the limit", true, LandingRules.maxKnots(true) == 215);
		check("The classic landing speed too", true, LandingRules.maxKnots(false) == 345);
		check("A good realistic landing", true, LandingRules.jetReady(good(true)) && LandingRules.crashReason(good(true)) == null);
		check("A good classic landing", true, LandingRules.jetReady(good(false)) && LandingRules.crashReason(good(false)) == null);

		// The forum report: 250 on the speed key is 250 knots, about 288 mph, too fast for realistic flight.
		LandingRules.Touchdown t = good(true);
		t.speed = 288f;
		t.noseAngle = -10;
		String why = LandingRules.crashReason(t);
		check("250 knots is too fast with realistic flight", false, LandingRules.jetReady(t));
		check("The reason says the speed in knots and the limit", true, why != null && why.Contains("too fast, 250 knots") && why.Contains("215 or less"));
		check("Nose 10 degrees down is allowed", false, why.Contains("nose"));

		t = good(true);
		t.noseAngle = -15;
		t.gearDown = false;
		why = LandingRules.crashReason(t);
		check("Gear up and nose too far down are both said", true, why.Contains("gear was up") && why.Contains("15 degrees down") && why.Contains(", and "));

		t = good(false);
		t.clearedToLand = false;
		why = LandingRules.crashReason(t);
		check("Landing without being sent in says so", true, why != null && why.Contains("weren't cleared to land"));

		t = good(true);
		t.milesFromBeacon = 7.25f;
		why = LandingRules.crashReason(t);
		check("Too far from the beacon says how far", true, why != null && why.Contains("7.2") && why.Contains("within 5 miles"));

		t = good(true);
		t.inverted = true;
		check("Upside down is a crash", false, LandingRules.jetReady(t));
		t = good(false);
		t.carrier = true;
		t.speed = 650f;
		t.noseAngle = -40;
		t.clearedToLand = false;
		check("Classic carrier landing allows 700 mph and any nose angle", true, LandingRules.jetReady(t) && LandingRules.crashReason(t) == null);
		t.speed = 720f;
		why = LandingRules.crashReason(t);
		check("Too fast for the carrier says its limit", true, why != null && why.Contains("605 or less") && !why.Contains("cleared"));
		t.realistic = true;
		t.speed = 240f;
		t.noseAngle = -5;
		check("Realistic carrier landing uses the realistic rules", true, LandingRules.jetReady(t));
		check("A stall says the speed in knots", true, LandingRules.stallReason(115f).Contains("100 knots"));
	}
}
