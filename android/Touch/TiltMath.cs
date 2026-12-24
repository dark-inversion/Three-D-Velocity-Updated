/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Android version added in 2026.
*/
using System;

namespace TDV.Touch
{
	/// <summary>
	/// Turns the way the phone is held into the stick positions the game reads: X is bank (-11 to 11, 8 degrees a step)
	/// and Y is the nose (-9 to 9, 10 degrees a step, up when positive). The phone acts like the jet: its right side down
	/// banks right, and its far edge up raises the nose. Everything is measured from a level position the player sets.
	/// </summary>
	public sealed class TiltMath
	{
		/// <summary>Degrees either side of level that count as level, so a hand that isn't perfectly still flies straight.</summary>
		public const float DeadZone = 5f;
		/// <summary>Degrees of tilt for each step of the stick.</summary>
		public const float BankDegreesPerStep = 4.5f, NoseDegreesPerStep = 5f;
		/// <summary>72 degrees of bank. The last steps (80 degrees, and the roll at 11) are too easy to reach by accident.</summary>
		public const int MaxBankSteps = 9;
		/// <summary>60 degrees of nose.</summary>
		public const int MaxNoseSteps = 6;
		// How far past the border between two steps the phone must go before the step changes, as a share of a step.
		private const float stickiness = 0.25f;

		private double levelBank, levelNose, bank, nose;
		private bool known;
		private int x, y;

		public bool HasReading { get { return known; } }
		public int X { get { return x; } }
		public int Y { get { return y; } }

		/// <summary>
		/// Takes a gravity reading (it points up, away from the ground), turned to match the screen: right along the
		/// screen, up along the screen, and out of the screen towards the player.
		/// </summary>
		public void Update(double right, double up, double outward)
		{
			if (right * right + up * up + outward * outward < 1)
				return; // falling, or a broken reading
			bank = Math.Atan2(-right, Math.Sqrt(up * up + outward * outward)) * 180 / Math.PI;
			nose = Math.Atan2(up, outward) * 180 / Math.PI;
			if (!known) {
				known = true;
				SetLevel();
			}
			x = step(bank - levelBank, BankDegreesPerStep, MaxBankSteps, x);
			y = step(wrap(nose - levelNose), NoseDegreesPerStep, MaxNoseSteps, y);
		}

		/// <summary>Makes the way the phone is held now level flight.</summary>
		public void SetLevel()
		{
			levelBank = bank;
			levelNose = nose;
			x = y = 0;
		}

		private static double wrap(double a)
		{
			while (a > 180)
				a -= 360;
			while (a < -180)
				a += 360;
			return a;
		}

		private static int step(double degrees, float perStep, int max, int before)
		{
			// Stay on the step from before until clearly past its border, so a tremble doesn't flicker between two.
			double margin = stickiness * perStep;
			if (before == 0) {
				if (Math.Abs(degrees) < DeadZone + margin)
					return 0;
			} else {
				double along = degrees * Math.Sign(before) - DeadZone; // into the dead zone when negative
				int n = Math.Abs(before);
				if (along > (n - 1) * perStep - margin && (n == max || along < n * perStep + margin))
					return before;
			}
			double past = Math.Abs(degrees) - DeadZone;
			if (past <= 0)
				return 0;
			// Up to one step past the dead zone is step 1, and so on.
			return Math.Sign(degrees) * Math.Min(max, (int)Math.Ceiling(past / perStep));
		}
	}
}
