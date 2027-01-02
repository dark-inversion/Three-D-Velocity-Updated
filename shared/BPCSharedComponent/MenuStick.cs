/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Added 2026 (forum request): a gamepad's left stick moves through menus like the D-pad.
*/
using System;

namespace BPCSharedComponent.Input
{
	/// <summary>
	/// Turns a gamepad's left stick into menu steps, like the D-pad or the arrow keys: push it up or left for the item
	/// before, down or right for the item after. One step per push; held past half a second it repeats, so long
	/// lists can be run through. The stick has to come back near the middle before a new push counts.
	/// </summary>
	public sealed class MenuStick
	{
		/// <summary>How far the stick must go, as a part of its full travel, to count as a push.</summary>
		public const double PushedAt = 0.6;
		/// <summary>Below this the stick counts as back in the middle.</summary>
		public const double CenteredBelow = 0.35;
		/// <summary>How long a push is held before it starts repeating, in milliseconds.</summary>
		public const long RepeatAfterMs = 500;
		/// <summary>Time between repeats, in milliseconds.</summary>
		public const long RepeatEveryMs = 180;

		private int held; // the step being held: -1, 1, or 0 for none
		private long nextRepeat;

		/// <summary>
		/// The menu step for this reading: -1 for the item before, 1 for the item after, 0 for nothing.
		/// </summary>
		/// <param name="x">Left/right, from -1 (full left) to 1 (full right).</param>
		/// <param name="y">Up/down, from -1 (full up) to 1 (full down).</param>
		/// <param name="nowMs">The time now, in milliseconds.</param>
		public int Step(double x, double y, long nowMs)
		{
			double ax = Math.Abs(x), ay = Math.Abs(y);
			double most = Math.Max(ax, ay);
			if (most < CenteredBelow)
			{
				held = 0;
				return 0;
			}
			if (most < PushedAt)
				return 0; // in between: neither a new push nor a let go
			int step = ay >= ax ? Math.Sign(y) : Math.Sign(x);
			if (step != held)
			{
				held = step;
				nextRepeat = nowMs + RepeatAfterMs;
				return step;
			}
			if (nowMs >= nextRepeat)
			{
				nextRepeat = nowMs + RepeatEveryMs;
				return step;
			}
			return 0;
		}

		/// <summary>
		/// Called when a menu opens: a stick already pushed (still flying, say) doesn't move the new menu until it has
		/// been let go.
		/// </summary>
		public void Prime(double x, double y)
		{
			double ax = Math.Abs(x), ay = Math.Abs(y);
			if (Math.Max(ax, ay) < CenteredBelow)
			{
				held = 0;
				return;
			}
			held = ay >= ax ? Math.Sign(y) : Math.Sign(x);
			nextRepeat = long.MaxValue;
		}
	}
}
