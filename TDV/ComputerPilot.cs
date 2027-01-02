/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*/
using System;

namespace TDV
{
	/// <summary>
	/// How a computer pilot flies a jet in combat when "Realistic flight" is on. The jet itself is unchanged: it
	/// still turns, climbs, dives, brakes and rolls exactly as before. This only decides which of those to do,
	/// so that the pilot keeps enough speed to climb and turn, pulls out of a stall, and saves the split-S for
	/// when there is height to spare. With classic flight the original rules in Aircraft.getActions still fly the jet.
	/// The rules here are kept free of game state so the tests can fly them.
	/// </summary>
	public static class ComputerPilot
	{
		/// <summary>In a death match, a jet with nothing to chase holds this many feet above the hard deck.</summary>
		public const float HoldAboveDeck = 2000f;
		/// <summary>Computer pilots never chase a target above this height, in feet (Julius is the exception).</summary>
		public const float Ceiling = 50000f;
		/// <summary>Below this many times the stall speed the pilot stops turning and climbing and gets speed back.</summary>
		public const float RecoverMargin = 1.25f;
		/// <summary>Below this many times the stall speed the pilot also dives for speed, if there is height for it.</summary>
		public const float DiveMargin = 1.1f;
		/// <summary>The pilot lifts off at this many times the stall speed.</summary>
		public const float LiftOffMargin = 1.3f;
		/// <summary>The pilot only climbs at or above this many times the stall speed (the jet can't below 1.4).</summary>
		public const float ClimbMargin = 1.45f;
		/// <summary>With the target this many degrees or less off the nose, the pilot levels the wings and uses the rudder.</summary>
		public const int RudderOnlyDegrees = 10;
		/// <summary>The afterburner comes on for a target at least this many miles away, as it always has.</summary>
		public const float ChaseMiles = 8f;

		/// <summary>What the pilot can see on one tick.</summary>
		public struct Situation
		{
			/// <summary>Airspeed in mph.</summary>
			public float speed;
			/// <summary>The jet's stall speed right now, in mph.</summary>
			public float stallSpeed;
			/// <summary>The most g the jet can pull right now.</summary>
			public float availableG;
			/// <summary>Height in feet.</summary>
			public float altitude;
			/// <summary>The hard deck in feet. In a death match nobody fights below it.</summary>
			public float hardDeck;
			public bool onRunway;
			/// <summary>True in Mission Mode and strike missions, where the hard deck rule is lifted.</summary>
			public bool groundAttackRules;
			/// <summary>True for a pilot who follows the target above the ceiling (Julius).</summary>
			public bool followsAnyHeight;
			public bool hasAfterburner;
			public bool afterburnerOn;
			/// <summary>Fuel left, from 0 to 1.</summary>
			public float fuelFraction;
			/// <summary>The bank angle now, in degrees; negative is left.</summary>
			public int bank;
			public bool hasTarget;
			public float targetAltitude;
			/// <summary>Miles to the target along the ground.</summary>
			public float targetDistance;
			/// <summary>How far the target is off the nose, 0 to 180 degrees.</summary>
			public int angleOff;
			/// <summary>Which way is the shorter turn to the target: 1 right, -1 left, 0 dead ahead.</summary>
			public int turnDirection;
			/// <summary>True if the target is in the rear quarter.</summary>
			public bool targetBehind;
			/// <summary>False on a tick where the pilot is slow to react and leaves the stick alone.</summary>
			public bool reacts;
			/// <summary>True on a tick where the pilot would try a split-S if one makes sense.</summary>
			public bool considersSplitS;
		}

		/// <summary>What the pilot does on one tick.</summary>
		public struct Decision
		{
			/// <summary>The bank angle to hold, in degrees; negative is left.</summary>
			public int bank;
			/// <summary>1 to use right rudder, -1 left, 0 neither.</summary>
			public int rudder;
			/// <summary>1 to climb, -1 to descend, 0 to hold height.</summary>
			public int climb;
			public bool afterburner;
			public bool brake;
			public bool splitS;
		}

		/// <summary>
		/// About how many feet a split-S costs: the jet dives straight down until it can pull out, which takes
		/// longer the less g it has to spare.
		/// </summary>
		public static float splitSAltitudeLoss(float speed, float availableG)
		{
			float seconds = FlightModel.quarterLoopSeconds(speed, availableG - 1f);
			return speed * FlightModel.MphToFps * seconds * 1.1f; // it picks up speed on the way down
		}

		/// <summary>The steepest bank the pilot will use with this much speed in hand.</summary>
		public static int steepestBank(float margin)
		{
			if (margin >= 2.3f)
				return 75; // about 4 g
			if (margin >= 1.6f)
				return 60; // 2 g
			if (margin >= 1.35f)
				return 45; // 1.4 g
			return 0;
		}

		public static Decision decide(Situation s)
		{
			Decision d = new Decision();
			float margin = s.stallSpeed > 0f ? s.speed / s.stallSpeed : 10f;

			if (s.onRunway)
			{
				// Stay on the runway until there is speed to fly, not just to leave the ground.
				d.climb = margin >= LiftOffMargin ? 1 : 0;
				return d;
			}

			// Where the pilot wants to be. In a death match nobody fights below the hard deck: a jet climbs to
			// just above it and only goes after a target that is above it too.
			bool engaged = s.hasTarget && (s.groundAttackRules || (s.altitude > s.hardDeck && s.targetAltitude > s.hardDeck));
			bool mayFollowUp = s.targetAltitude <= Ceiling || s.followsAnyHeight;
			float holdHeight = s.hardDeck + HoldAboveDeck;
			float feetBelow = 0f; // how far under the height it wants
			bool wantDescend = false;
			if (engaged && mayFollowUp)
			{
				feetBelow = s.targetAltitude - s.altitude;
				wantDescend = feetBelow < 0f;
			}
			else if (engaged)
			{
				wantDescend = s.altitude > s.targetAltitude;
				if (!s.groundAttackRules && s.altitude <= holdHeight)
					feetBelow = holdHeight - s.altitude + 1f;
			}
			else if (!s.groundAttackRules && s.altitude <= holdHeight)
				feetBelow = holdHeight - s.altitude + 1f;
			bool wantClimb = feetBelow > 0f;

			// Too slow: wings level, no climbing, full power, and trade height for speed if there is any to trade.
			if (margin < RecoverMargin)
			{
				d.afterburner = s.hasAfterburner;
				float floor = s.groundAttackRules ? 2000f : s.hardDeck;
				if (margin < DiveMargin && s.altitude > floor + 1500f)
					d.climb = -1;
				return d;
			}

			// Steering. As always, a jet below the hard deck doesn't turn after anybody.
			bool steering = s.hasTarget && s.altitude > s.hardDeck;
			if (!steering)
				d.bank = 0;
			else if (!s.reacts)
				d.bank = Math.Sign(s.bank) * Math.Min(Math.Abs(s.bank), steepestBank(margin));
			else
			{
				int direction = s.turnDirection != 0 ? s.turnDirection : 1;
				if (s.targetBehind && s.considersSplitS && splitSIsWorthIt(s, margin))
				{
					d.splitS = true;
					d.afterburner = false;
					return d;
				}
				if (s.angleOff > RudderOnlyDegrees)
				{
					int want = s.angleOff >= 90 ? 75 : s.angleOff >= 30 ? 60 : 45;
					int limit = steepestBank(margin);
					// A hard turn costs the speed a climb needs, so go easier on the turn with a lot of height to make up.
					if (feetBelow > 2000f)
						limit = Math.Min(limit, margin >= 1.8f ? 60 : 45);
					d.bank = direction * Math.Min(want, limit);
					d.rudder = direction;
					// Faster than needed for the tightest turn, with no climb to save the speed for: open the speed brake.
					d.brake = s.angleOff >= 60 && s.speed >= 600f && margin >= 2.6f && feetBelow <= 500f;
				}
				else
				{
					d.bank = 0;
					d.rudder = s.angleOff >= 1 ? direction : 0;
				}
			}

			if (wantClimb)
				d.climb = margin >= ClimbMargin ? 1 : 0;
			else if (wantDescend)
				d.climb = -1;

			d.afterburner = wantsAfterburner(s, margin, steering ? feetBelow : 0f, Math.Abs(d.bank));
			return d;
		}

		/// <summary>
		/// A split-S turns the jet around quickly but costs thousands of feet. It is only worth it when the
		/// target is well below and the dive ends with height to spare.
		/// </summary>
		private static bool splitSIsWorthIt(Situation s, float margin)
		{
			if (margin < 1.5f)
				return false;
			float loss = splitSAltitudeLoss(s.speed, s.availableG);
			float floor = s.groundAttackRules ? 3000f : s.hardDeck + 1000f;
			return s.altitude - loss >= floor && s.targetAltitude <= s.altitude - loss * 0.5f;
		}

		/// <summary>
		/// The afterburner is for chasing a far-off target, for climbing up to one, and for getting speed back.
		/// Once lit it stays lit a little longer than the reason for it, so it doesn't flicker.
		/// </summary>
		private static bool wantsAfterburner(Situation s, float margin, float feetBelow, int bank)
		{
			if (!s.hasAfterburner)
				return false;
			if (s.fuelFraction < 0.1f)
				return false; // save what's left; a jet that is too slow lights it anyway, above
			bool chasing = s.hasTarget && s.targetDistance >= ChaseMiles;
			if (s.afterburnerOn)
				return chasing || margin < (s.hasTarget ? 2.4f : 2.0f) || feetBelow > 200f || (bank >= 60 && margin < 3f);
			return chasing || margin < (s.hasTarget ? 1.8f : 1.5f) || feetBelow > 1000f;
		}
	}
}
