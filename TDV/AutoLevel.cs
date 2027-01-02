using System;

namespace TDV
{
	/// <summary>
	/// The "Auto-level" setting: when the player lets go of the bank keys, the wings ease back to level, and when they
	/// let go of the nose keys (Page Up and Page Down), the nose eases back to level, each over about a second. Without it
	/// the bank and nose stay wherever they were left, so the jet keeps turning or climbing until Home is pressed,
	/// which players who can't feel the bank found confusing. Keyboard only; a stick or gamepad already centres.
	/// </summary>
	public static class AutoLevel
	{
		/// <summary>Degrees of bank taken off each game tick (a tenth of a second): 90 degrees levels in about a second.</summary>
		public const int BankStepPerTick = 10;

		/// <summary>
		/// Most degrees the nose comes back each tick (in 2 degree steps, as the keys move it): 30 degrees levels in
		/// under a second. Realistic flight can make it slower, since the nose moves no faster than the jet can pitch.
		/// </summary>
		public const int NoseStepPerTick = 4;

		/// <summary>
		/// Ticks without the key before easing starts. The keys are read about twice a tick, so one tick with no
		/// reading can happen while a key is still held; waiting for two means holding a key never fights with this.
		/// </summary>
		public const int TicksBeforeEasing = 2;

		/// <summary>Moves a bank angle toward 0 by at most one tick's step, never past level.</summary>
		public static int easeBank(int bank)
		{
			if (bank > 0)
				return Math.Max(0, bank - BankStepPerTick);
			if (bank < 0)
				return Math.Min(0, bank + BankStepPerTick);
			return 0;
		}

		/// <summary>
		/// Moves a nose angle toward 0 in 2 degree steps, at most NoseStepPerTick this tick, never past level.
		/// <paramref name="mayPitch"/> is asked before each step with true when the nose angle goes up, and may refuse
		/// (realistic flight's pitch rate); easing stops at the first refusal.
		/// </summary>
		public static int easeNose(int nose, Func<bool, bool> mayPitch)
		{
			for (int moved = 0; moved < NoseStepPerTick && nose != 0; moved += 2)
			{
				bool up = nose < 0;
				if (mayPitch != null && !mayPitch(up))
					break;
				nose = up ? Math.Min(0, nose + 2) : Math.Max(0, nose - 2);
			}
			return nose;
		}
	}
}
