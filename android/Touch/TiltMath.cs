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
	/// <summary>What the player is doing with the phone, beyond steering with it.</summary>
	public enum TiltMove { none, hardTurn, rollLeft, rollRight, splitS }

	/// <summary>
	/// Turns the way the phone is held into the stick positions the game reads: X is bank (-11 to 11, 8 degrees a step)
	/// and Y is the nose (-9 to 9, 10 degrees a step, up when positive). The phone acts like the jet: its right side down
	/// banks right, and its far edge up raises the nose. Everything is measured from a level position the player sets.
	/// Three larger movements do more. Pulled back and well over to one side is a hard turn. On its edge is a barrel roll,
	/// for as long as it stays there. Flipped up quickly until the screen faces the player is a split-S. A roll and a
	/// split-S need the phone back near level before the phone steers again or another can start.
	/// </summary>
	public sealed class TiltMath
	{
		/// <summary>Degrees either side of level that count as level, so a hand that isn't perfectly still flies straight.</summary>
		public const float DeadZone = 5f;
		/// <summary>Degrees of tilt for each step of the stick.</summary>
		public const float BankDegreesPerStep = 4.5f, NoseDegreesPerStep = 5f;
		/// <summary>72 degrees of bank. More is for the hard turn.</summary>
		public const int MaxBankSteps = 9;
		/// <summary>60 degrees of nose.</summary>
		public const int MaxNoseSteps = 6;
		/// <summary>The hard turn: 80 degrees of bank and all the way back, the tightest turn the jet can make.</summary>
		public const int HardBankSteps = 10, HardNoseSteps = 9;
		/// <summary>The split-S only starts if the phone was near level this recently; a slower pull is just a climb.</summary>
		public const int FlipMs = 800;
		// How far past the border between two steps the phone must go before the step changes, as a share of a step.
		private const float stickiness = 0.25f;
		// Degrees. Each movement ends well short of where it starts, so it doesn't stutter at the border.
		private const double nearLevel = 20, hardBank = 35, hardBankEnds = 27, hardPull = 12, hardPullEnds = 6,
			onEdge = 75, offEdge = 60, upright = 80, flip = 50;
		// With the phone nearly on its edge, which way its far edge points can't be told from gravity.
		private const double noseUnknown = 55;
		private const int splitSMs = 250; // long enough for the game to see it

		private double levelBank, levelNose, bank, nose, noseFromLevel;
		private bool known;
		private int x, y;
		private bool ready; // near level since the last roll or split-S
		private bool returning; // on the way back to level after one
		private long lastNearLevel, splitSUntil;

		public bool HasReading { get { return known; } }
		public TiltMove Move { get; private set; }

		public int X
		{
			get { return Move == TiltMove.hardTurn ? Math.Sign(bank - levelBank) * HardBankSteps : steers ? x : 0; }
		}

		public int Y
		{
			get { return Move == TiltMove.hardTurn ? HardNoseSteps : steers ? y : 0; }
		}

		private bool steers
		{
			get { return Move == TiltMove.none && !returning; }
		}

		/// <summary>
		/// Takes a gravity reading (it points up, away from the ground), turned to match the screen: right along the
		/// screen, up along the screen, and out of the screen towards the player. While the phone isn't flying the jet (in
		/// menus, or paused) no movement starts, nor when it goes on, until the phone has been near level.
		/// </summary>
		public void Update(double right, double up, double outward, long now, bool flying)
		{
			if (right * right + up * up + outward * outward < 1)
				return; // falling, or a broken reading
			bank = Math.Atan2(-right, Math.Sqrt(up * up + outward * outward)) * 180 / Math.PI;
			nose = Math.Atan2(up, outward) * 180 / Math.PI;
			if (!known) {
				known = true;
				SetLevel();
			}
			if (Math.Abs(bank) < noseUnknown)
				noseFromLevel = wrap(nose - levelNose);
			x = step(bank - levelBank, BankDegreesPerStep, MaxBankSteps, x);
			y = step(noseFromLevel, NoseDegreesPerStep, MaxNoseSteps, y);
			findMove(now, flying);
		}

		private void findMove(long now, bool flying)
		{
			double side = Math.Abs(bank - levelBank);
			if (!flying) {
				Move = TiltMove.none;
				ready = returning = false;
			}
			if (side < nearLevel && Math.Abs(noseFromLevel) < nearLevel) {
				ready = flying;
				returning = false;
				lastNearLevel = now;
			}
			if (!flying)
				return;
			if (Move == TiltMove.rollLeft || Move == TiltMove.rollRight) {
				if (Math.Abs(bank) >= offEdge)
					return;
				Move = TiltMove.none;
			}
			if (Move == TiltMove.splitS) {
				if (now < splitSUntil)
					return;
				Move = TiltMove.none;
			}
			if (ready && Math.Abs(bank) >= onEdge && side >= hardBank) {
				Move = bank < 0 ? TiltMove.rollLeft : TiltMove.rollRight;
				ready = false;
				returning = true;
				return;
			}
			if (ready && side < hardBank && now - lastNearLevel <= FlipMs && noseFromLevel >= flip && levelNose + noseFromLevel >= upright) {
				Move = TiltMove.splitS;
				splitSUntil = now + splitSMs;
				ready = false;
				returning = true;
				return;
			}
			bool already = Move == TiltMove.hardTurn;
			bool hard = !returning && side >= (already ? hardBankEnds : hardBank) && noseFromLevel >= (already ? hardPullEnds : hardPull);
			Move = hard ? TiltMove.hardTurn : TiltMove.none;
		}

		/// <summary>Makes the way the phone is held now level flight.</summary>
		public void SetLevel()
		{
			levelBank = bank;
			levelNose = nose;
			noseFromLevel = 0;
			x = y = 0;
			Move = TiltMove.none;
			returning = false;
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
