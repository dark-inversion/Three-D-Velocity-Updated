/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Android version added in 2026.
*/
using System;
using System.Collections.Generic;

namespace TDV.Touch
{
	/// <summary>
	/// Notices the phone being shaken: several strong swings back and forth in quick succession. Turning the phone for a
	/// roll or a split-S swings it once or twice, which isn't enough.
	/// </summary>
	public sealed class ShakeDetector
	{
		// Metres per second squared, with gravity taken out.
		private const double strong = 12, still = 4;
		private const int swingsNeeded = 5, withinMs = 1500, stillMs = 300;

		private readonly Queue<long> swings = new Queue<long>();
		private double lastX, lastY, lastZ; // the direction of the swing going on
		private long lastMoved;

		/// <summary>True from when the shake is noticed until the phone has been still for a moment.</summary>
		public bool Shaking { get; private set; }

		/// <summary>Takes a reading of how the phone is being moved.</summary>
		/// <returns>True once, when a shake is over and the phone is still again.</returns>
		public bool Update(double x, double y, double z, long now)
		{
			double size = Math.Sqrt(x * x + y * y + z * z);
			if (size >= still)
				lastMoved = now;
			if (Shaking)
			{
				if (now - lastMoved < stillMs)
					return false;
				Reset();
				return true;
			}
			if (size >= strong)
			{
				if (swings.Count == 0 || x * lastX + y * lastY + z * lastZ < 0)
				{
					swings.Enqueue(now);
					lastX = x;
					lastY = y;
					lastZ = z;
				}
				while (now - swings.Peek() > withinMs && swings.Count > 1)
					swings.Dequeue();
				Shaking = swings.Count >= swingsNeeded;
			}
			return false;
		}

		public void Reset()
		{
			Shaking = false;
			swings.Clear();
		}
	}
}
