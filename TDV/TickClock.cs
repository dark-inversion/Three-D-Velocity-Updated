/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
*/
using System.Diagnostics;
using System.Threading;

namespace TDV
{
	/// <summary>
	/// Keeps a loop running at one pass per tick of real time.
	/// The loops used to time each pass and sleep for what was left of the tick. A sleep nearly always lasts a little
	/// longer than asked (up to about 15 milliseconds on Windows), and nothing made up for it, so every tick ran long
	/// and the game's clock fell behind real time, by a different amount on each computer. This clock aims at fixed
	/// moments instead: a pass that ends late is followed by a shorter wait, so the ticks keep step with real time.
	/// </summary>
	public sealed class TickClock
	{
		private readonly long tickLength; // in Stopwatch ticks
		private long nextTick;

		/// <param name="intervalMS">The length of one tick in milliseconds.</param>
		public TickClock(int intervalMS)
		{
			tickLength = Stopwatch.Frequency * intervalMS / 1000;
			restart();
		}

		/// <summary>
		/// Starts counting from now: the next tick is due one interval from this moment.
		/// </summary>
		public void restart()
		{
			nextTick = Stopwatch.GetTimestamp() + tickLength;
		}

		/// <summary>
		/// Waits until the next tick is due. Returns at once if it already is.
		/// </summary>
		public void waitForNextTick()
		{
			long left = nextTick - Stopwatch.GetTimestamp();
			if (left < -tickLength)
			{
				// More than a whole tick late: the game was paused, or something took very long. Running extra
				// passes to catch up would make everything jump, so the count starts again from here.
				restart();
				return;
			}
			if (left > 0)
				Thread.Sleep((int)(left * 1000 / Stopwatch.Frequency));
			nextTick += tickLength;
		}
	}
}
