using System;

namespace TDV
{
	/// <summary>
	/// The "Nose angle announcements" setting: decides when to say how far the nose is above or below level as the player
	/// moves it. While it keeps moving, it's said every 10 degrees or so and at most once a second; once it stops, where it
	/// stopped is said, and back at level always is. Nothing is said while the nose stays put, and speech already going on is waited for, not cut off.
	/// Kept free of game state so the tests can check it.
	/// </summary>
	public sealed class NoseAngleCallout
	{
		/// <summary>How far the nose must have moved since the last callout to be said while it's still moving.</summary>
		public const int MovingStep = 10;
		/// <summary>Game ticks (tenths of a second) without movement before the nose counts as stopped.</summary>
		public const int SettledTicks = 3;
		/// <summary>Fewest ticks between two callouts, except for level.</summary>
		public const int GapTicks = 10;
		/// <summary>
		/// Longest wait for a recorded number to finish. In a hard turn the recorded courses follow each other without a
		/// pause, and the nose angle would never be said.
		/// </summary>
		public const int LongestRecordingWait = 10;
		/// <summary>
		/// The smallest change worth saying with a stick or a tilted phone, whose nose also shifts a few degrees by itself as
		/// the bank changes. With the keys, every change is one the player made.
		/// </summary>
		public const int StickLeastChange = 5, KeysLeastChange = 1;

		private int said, last, stillTicks = SettledTicks, sinceSaid = GapTicks, waited;

		/// <summary>Takes this angle as known, so it isn't said: the setting is off, or the game is flying a manoeuvre.</summary>
		public void skip(int nose)
		{
			said = last = nose;
			stillTicks = SettledTicks;
			waited = 0;
		}

		/// <summary>
		/// Call once a game tick. True if this angle should be said now.
		/// </summary>
		/// <param name="nose">The nose angle in degrees, up when positive.</param>
		/// <param name="stillMoving">True while the player is still moving the nose, even if the jet is slow to follow.</param>
		/// <param name="leastChange">The smallest change to say once the nose stops. Level is always said.</param>
		/// <param name="speaking">True while text is being spoken.</param>
		/// <param name="recordingPlaying">True while a recorded number is playing.</param>
		public bool tick(int nose, bool stillMoving, int leastChange, bool speaking, bool recordingPlaying)
		{
			stillTicks = nose != last || stillMoving ? 0 : Math.Min(stillTicks + 1, SettledTicks);
			last = nose;
			sinceSaid = Math.Min(sinceSaid + 1, GapTicks);
			int change = Math.Abs(nose - said);
			bool stopped = stillTicks >= SettledTicks;
			// Level is only said once the nose stops there, not on the way through, and then without the gap: with a tilted
			// phone nothing else tells the player they're back at level.
			bool backToLevel = nose == 0 && stopped && change > 0;
			bool elsewhere = nose != 0 && sinceSaid >= GapTicks && (change >= MovingStep || (stopped && change >= leastChange));
			if (!backToLevel && !elsewhere)
			{
				waited = 0;
				return false;
			}
			if (speaking || (recordingPlaying && ++waited <= LongestRecordingWait))
				return false;
			said = nose;
			sinceSaid = 0;
			waited = 0;
			return true;
		}

		/// <summary>The words for a nose angle, such as "Nose up 20".</summary>
		public static String describe(int nose)
		{
			return nose == 0 ? "Nose level" : "Nose " + (nose > 0 ? "up " : "down ") + Math.Abs(nose);
		}
	}
}
