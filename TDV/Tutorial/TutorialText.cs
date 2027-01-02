/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Added in 2026 for the spoken tutorial.
*/
using System;
using System.Text;

namespace TDV.Tutorial
{
	/// <summary>
	/// Fills lesson text in. Lessons name actions, not keys: "{fireWeapon}" becomes "Space" on a keyboard
	/// or "A" on an Xbox gamepad, so the same lessons work with any controller, and later with touch.
	/// </summary>
	public static class TutorialText
	{
		/// <summary>
		/// Replaces each {token} with what resolve returns for it. A token resolve returns null for is left as it is.
		/// </summary>
		public static string fill(string template, Func<string, string> resolve)
		{
			if (string.IsNullOrEmpty(template))
				return template;
			StringBuilder b = new StringBuilder();
			int i = 0;
			while (i < template.Length)
			{
				int open = template.IndexOf('{', i);
				if (open < 0)
				{
					b.Append(template, i, template.Length - i);
					break;
				}
				int close = template.IndexOf('}', open + 1);
				if (close < 0)
				{
					b.Append(template, i, template.Length - i);
					break;
				}
				b.Append(template, i, open - i);
				string token = template.Substring(open + 1, close - open - 1);
				string value = resolve(token);
				b.Append(value ?? template.Substring(open, close - open + 1));
				i = close + 1;
			}
			return b.ToString();
		}
	}

	/// <summary>
	/// Decides when to repeat a hint for a player who seems stuck: 20 seconds after the instruction,
	/// then after 30 more seconds, then every 45 seconds.
	/// </summary>
	public class StuckTimer
	{
		public const int firstHintMs = 20000;
		private long started;
		private int hintsGiven;

		public StuckTimer(long now)
		{
			reset(now);
		}

		public int hints
		{
			get { return hintsGiven; }
		}

		public void reset(long now)
		{
			started = now;
			hintsGiven = 0;
		}

		private int waitBefore(int hint)
		{
			if (hint == 0)
				return firstHintMs;
			if (hint == 1)
				return 30000;
			return 45000;
		}

		/// <summary>
		/// True once it's time for the next hint. Each true moves the timer on to the hint after.
		/// </summary>
		public bool due(long now)
		{
			if (now - started < waitBefore(hintsGiven))
				return false;
			started = now;
			hintsGiven++;
			return true;
		}
	}

	/// <summary>
	/// Compass sums for the "turn toward the sound" exercise.
	/// </summary>
	public static class Heading
	{
		/// <summary>
		/// Puts a compass heading in the range 0 to 359.
		/// </summary>
		public static int normalize(int degrees)
		{
			int d = degrees % 360;
			return d < 0 ? d + 360 : d;
		}

		/// <summary>
		/// How far to turn from one heading to another: positive to the right, negative to the left, from -179 to 180.
		/// </summary>
		public static int turnNeeded(int from, int to)
		{
			int d = normalize(to - from);
			return d > 180 ? d - 360 : d;
		}

		/// <summary>
		/// Spoken direction of a turn, such as "to your left" or "behind you".
		/// </summary>
		public static string describeTurn(int turn)
		{
			int a = Math.Abs(turn);
			if (a <= 10)
				return "straight ahead";
			if (a >= 150)
				return "behind you";
			string side = turn < 0 ? "left" : "right";
			if (a <= 45)
				return "a little to your " + side;
			return "to your " + side;
		}
	}
}
