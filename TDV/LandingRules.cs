/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Changes (2026, forum report): new file. The landing rules in one place, and the spoken reason for a crash on landing.
*/
using System;

namespace TDV
{
	/// <summary>
	/// What the game asks of a landing, and why a touchdown became a crash. The speed key says knots, so every
	/// speed the player hears here is in knots too (the game works in miles per hour inside).
	/// This class only does math and wording (no game state), so the tests can run it on its own.
	/// </summary>
	public static class LandingRules
	{
		/// <summary>Realistic flight: the fastest touchdown, in mph (about 217 knots).</summary>
		public const float RealisticMaxSpeed = 250f;
		/// <summary>Realistic flight: the furthest the nose may point down at touchdown, in degrees.</summary>
		public const int RealisticMaxNoseDown = 10;
		/// <summary>Classic flight: the fastest touchdown on a runway, in mph (about 348 knots).</summary>
		public const float ClassicMaxSpeed = 400f;
		/// <summary>Classic flight: the furthest the nose may point down at touchdown, in degrees.</summary>
		public const int ClassicMaxNoseDown = 30;
		/// <summary>Classic flight: the fastest landing on the aircraft carrier, in mph (no nose rule).</summary>
		public const float ClassicCarrierMaxSpeed = 700f;
		/// <summary>The touchdown has to be this close to the landing beacon, in miles.</summary>
		public const float BeaconMiles = 5f;

		/// <summary>What happened as the wheels (or the jet) met the ground.</summary>
		public struct Touchdown
		{
			public bool realistic;
			/// <summary>True for a landing on the aircraft carrier in the story, where the beacon and clearance don't apply.</summary>
			public bool carrier;
			public bool inverted;
			public bool gearDown;
			/// <summary>Airspeed in mph, as the game keeps it.</summary>
			public float speed;
			/// <summary>Nose angle in degrees; negative is nose down.</summary>
			public int noseAngle;
			/// <summary>True if the game had sent the player to land (after a race, in training, when a fight ends).</summary>
			public bool clearedToLand;
			public float milesFromBeacon;
		}

		/// <summary>A speed in mph as the speed key says it: whole knots.</summary>
		public static int knots(float mph)
		{
			return (int)Math.Round(mph * 0.868976242f);
		}

		/// <summary>The fastest touchdown in knots, rounded down to a multiple of 5 so it is easy to remember and safe.</summary>
		public static int maxKnots(bool realistic)
		{
			int k = (int)(knots(realistic ? RealisticMaxSpeed : ClassicMaxSpeed) / 5) * 5;
			return k;
		}

		public static int maxNoseDown(bool realistic)
		{
			return realistic ? RealisticMaxNoseDown : ClassicMaxNoseDown;
		}

		/// <summary>True if the jet itself was set up to land: right way up, gear down, slow enough, nose not too far down.</summary>
		public static bool jetReady(Touchdown t)
		{
			if (t.inverted || !t.gearDown)
				return false;
			if (t.realistic)
				return t.speed <= RealisticMaxSpeed && t.noseAngle >= -RealisticMaxNoseDown;
			if (t.carrier)
				return t.speed <= ClassicCarrierMaxSpeed;
			return t.speed <= ClassicMaxSpeed && t.noseAngle >= -ClassicMaxNoseDown;
		}

		/// <summary>
		/// Why this touchdown was a crash, in words, or null if it was a good landing. Names every rule that was broken,
		/// jet first, then where and when.
		/// </summary>
		public static String crashReason(Touchdown t)
		{
			System.Collections.Generic.List<String> why = new System.Collections.Generic.List<String>();
			if (t.inverted)
				why.Add("you were upside down");
			if (!t.gearDown)
				why.Add("the landing gear was up");
			float max = t.realistic ? RealisticMaxSpeed : t.carrier ? ClassicCarrierMaxSpeed : ClassicMaxSpeed;
			if (t.speed > max)
				why.Add("you were too fast, " + knots(t.speed) + " knots; land at " + (int)(knots(max) / 5) * 5 + " or less");
			int nose = maxNoseDown(t.realistic);
			if ((t.realistic || !t.carrier) && t.noseAngle < -nose)
				why.Add("the nose was " + (-t.noseAngle) + " degrees down; keep it " + nose + " or less");
			if (why.Count == 0 && !t.carrier)
			{
				if (!t.clearedToLand)
					why.Add("you weren't cleared to land. You can only land when the game sends you in to land, such as at the end of a race or a fight, or in training");
				else if (t.milesFromBeacon > BeaconMiles)
					why.Add("you were " + Math.Round(t.milesFromBeacon, 1) + " miles from the landing beacon; touch down within " + (int)BeaconMiles + " miles of it");
			}
			if (why.Count == 0)
				return null;
			String text = why[0];
			for (int i = 1; i < why.Count; i++)
				text += (i == why.Count - 1 ? ", and " : ", ") + why[i];
			return "Crashed on landing: " + text + ".";
		}

		/// <summary>What to say when the jet came down in the sea on its way in to land on the carrier.</summary>
		public static String missedCarrierReason(float milesFromCarrier)
		{
			return "Crashed on landing: you came down in the sea " + Math.Round(milesFromCarrier, 1).ToString(System.Globalization.CultureInfo.InvariantCulture)
				+ " miles from the carrier. Touch down on its deck, within about 2 miles of it.";
		}

		/// <summary>What to say when the jet stalled and fell into the ground.</summary>
		public static String stallReason(float speed)
		{
			return "Crashed after a stall: you were at " + knots(speed) + " knots, too slow to stay in the air. Keep your speed up, and lower the nose to recover from a stall.";
		}
	}
}
