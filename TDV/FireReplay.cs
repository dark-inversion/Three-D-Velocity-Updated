/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Added in 2026 (forum report: other players' guns sounded for much longer than they were fired, most noticeably
* while spectating).
*/
using System;

namespace TDV
{
	/// <summary>
	/// How fast another player's shots are replayed on this game. A player's game sends its fire actions in a batch
	/// with the full position update, which goes out once every BatchTicks game ticks, and holding the trigger can
	/// make more than one burst a tick. The original game replayed one shot a tick, so a batch could take two or
	/// three times as long to play as the shooting did, with the gun sound running all that time.
	/// </summary>
	public class FireReplay
	{
		/// <summary>
		/// Ticks between batches: MissionObjectBase.sendObjectUpdate sends the full update on every ninth tick. One
		/// less, so a batch is always played out before the next one comes.
		/// </summary>
		public const int BatchTicks = 8;

		private int rate;

		/// <summary>
		/// How many of the waiting shots to fire this tick. When a batch has just arrived (newBatch), the pace is set so
		/// that everything waiting is fired within BatchTicks ticks; at least one shot a tick either way.
		/// </summary>
		public int shotsThisTick(int waiting, bool newBatch)
		{
			if (waiting <= 0)
			{
				rate = 0;
				return 0;
			}
			if (newBatch || rate == 0)
				rate = Math.Max(1, (waiting + BatchTicks - 1) / BatchTicks);
			return Math.Min(waiting, rate);
		}
	}
}
