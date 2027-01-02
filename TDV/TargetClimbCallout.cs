using System;

namespace TDV
{
	/// <summary>
	/// The "Target climb and dive announcements" setting: decides when to say that the target the player is locked on to
	/// climbs, dives or levels off. Each is said once, after a real change in its altitude, and not again until the
	/// target does something else. Speech already going on is waited for, and what the target does by then is said.
	/// Kept free of game state so the tests can check it.
	/// </summary>
	public sealed class TargetClimbCallout
	{
		public enum Trend : byte { level, climbing, diving }

		/// <summary>How many feet the target must go up or down, within WindowTicks, to count as climbing or diving.</summary>
		public const float LeastChange = 300f;
		/// <summary>How far back the target's altitude is looked at, in game ticks (tenths of a second).</summary>
		public const int WindowTicks = 50;
		/// <summary>The target has leveled off once its altitude stays within LevelBand feet for LevelTicks.</summary>
		public const int LevelTicks = 30;
		public const float LevelBand = 100f;
		/// <summary>Fewest ticks between two callouts.</summary>
		public const int GapTicks = 30;
		/// <summary>A change this big in one tick is a jet being put somewhere else, not flying there.</summary>
		public const float JumpFeet = 1000f;
		/// <summary>Longest wait for a recorded message to finish; they can follow each other without a pause.</summary>
		public const int LongestRecordingWait = 10;

		private readonly float[] heights = new float[WindowTicks + 1];
		private int count, newest, sinceSaid = GapTicks, waited;
		private object target;
		private Trend now, said;

		/// <summary>Forgets the target: nothing is locked, or the setting is off.</summary>
		public void reset()
		{
			target = null;
			count = 0;
			now = said = Trend.level;
			sinceSaid = GapTicks;
			waited = 0;
		}

		/// <summary>
		/// Call once a game tick while a target is locked. True if what the target does should be said now; it's in trend.
		/// </summary>
		/// <param name="lockedTarget">The locked target. Another one than last time starts afresh.</param>
		/// <param name="altitude">Its altitude in feet.</param>
		/// <param name="speaking">True while text is being spoken.</param>
		/// <param name="recordingPlaying">True while a recorded message is playing.</param>
		public bool tick(object lockedTarget, float altitude, bool speaking, bool recordingPlaying, out Trend trend)
		{
			if (!ReferenceEquals(lockedTarget, target))
			{
				reset();
				target = lockedTarget;
			}
			if (count > 0 && Math.Abs(altitude - heights[newest]) > JumpFeet)
				count = 0;
			newest = (newest + 1) % heights.Length;
			heights[newest] = altitude;
			count = Math.Min(count + 1, heights.Length);
			now = judge();
			trend = now;
			sinceSaid = Math.Min(sinceSaid + 1, GapTicks);
			if (now == said || sinceSaid < GapTicks)
			{
				waited = 0;
				return false;
			}
			if (speaking || (recordingPlaying && ++waited <= LongestRecordingWait))
				return false;
			said = now;
			sinceSaid = 0;
			waited = 0;
			return true;
		}

		/// <summary>What the target is doing, from its recent altitudes. In between, it's still doing what it did.</summary>
		private Trend judge()
		{
			float altitude = heights[newest];
			float low = altitude, high = altitude, steadyLow = altitude, steadyHigh = altitude;
			int lowAge = 0, highAge = 0;
			for (int age = 1; age < count; age++)
			{
				float h = heights[(newest - age + heights.Length) % heights.Length];
				if (h < low)
				{
					low = h;
					lowAge = age;
				}
				if (h > high)
				{
					high = h;
					highAge = age;
				}
				if (age <= LevelTicks)
				{
					steadyLow = Math.Min(steadyLow, h);
					steadyHigh = Math.Max(steadyHigh, h);
				}
			}
			if (count > LevelTicks && steadyHigh - steadyLow <= LevelBand)
				return Trend.level;
			bool rose = altitude - low >= LeastChange, fell = high - altitude >= LeastChange;
			if (rose && fell) // it went over the top or through the bottom: what came last counts
				return highAge < lowAge ? Trend.diving : Trend.climbing;
			return rose ? Trend.climbing : fell ? Trend.diving : now;
		}

		/// <summary>
		/// The words for what the target does. "Leveled off" and not "level", which is what the player's own jet is told.
		/// </summary>
		public static String describe(Trend trend)
		{
			return trend == Trend.climbing ? "Climbing" : trend == Trend.diving ? "Diving" : "Leveled off";
		}
	}
}
