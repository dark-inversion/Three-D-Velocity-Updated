/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*
* Changes (Dec 31 2026, forum request): new. Joining a co-op strike that is under way.
* Changes (Jan 2 2027, player request): fighters an enemy carrier launched are not counted among the enemies.
*/
using System;
using System.Collections.Generic;

namespace TDV
{
	/// <summary>
	/// The part of StrikeMission for a pilot who joins a co-op strike under way, because they missed the start or dropped out.
	/// The server says how it stands (cmd_strikeStanding) just before it starts us. Our game then makes the mission as it does
	/// at the start, but without what is gone, with the waves that have come, and on the server's clock. What moves or is worn down in each
	/// pilot's own game (tanks, ships, the carrier's health) starts from the beginning here.
	/// </summary>
	public static partial class StrikeMission
	{
		private sealed class Standing
		{
			public long startedAtMs;
			public List<int> gone, lostAllies;
		}

		private static volatile Standing standing; // from the network thread, until beginOnline takes it
		private static volatile bool joinedPartway;
		private static int goneAtJoining, requiredGoneAtJoining, lostAtJoining;
		/// <summary>Online: the mission's objects are in the game.</summary>
		private static volatile bool begun;

		private static void resetPartway()
		{
			standing = null;
			joinedPartway = false;
			goneAtJoining = requiredGoneAtJoining = lostAtJoining = 0;
			begun = false;
		}

		/// <summary>The server says how the strike we're joining stands. Called on the network thread, before the game is started.</summary>
		public static void serverStanding(int elapsedMs, bool carrierIsSunk, List<int> gone, List<int> lostAllies)
		{
			if (carrierIsSunk)
				remoteCarrierSunk(""); // the first tick sinks ours
			standing = new Standing { startedAtMs = Environment.TickCount64 - Math.Max(0, elapsedMs), gone = gone, lostAllies = lostAllies };
		}

		/// <summary>Sets up what the server said, before the mission's objects are made.</summary>
		private static void takeStanding()
		{
			Standing s = standing;
			standing = null;
			if (s == null)
				return;
			joinedPartway = true;
			startedAtMs = s.startedAtMs;
			goneAtJoining = s.gone.FindAll(i => i < current.placedEnemyCount).Count;
			requiredGoneAtJoining = current.requiredAmong(s.gone);
			lostAtJoining = s.lostAllies.Count;
			lock (sync)
			{
				foreach (int i in s.gone)
				{
					goneBeforeArrival.Add(i);
					StrikeMission.gone.Add(i);
				}
				foreach (int n in s.lostAllies)
					StrikeMission.lostAllies.Add(n);
			}
		}

		/// <summary>True if number <paramref name="nth"/> of this line is an ally or allied ground unit that was lost before we joined.</summary>
		private static bool isLostAlly(StrikeMissionSpec.Placement p, int nth)
		{
			if (!p.isAlly && !p.isAlliedGround)
				return false;
			int number = (p.isAlly ? 1 : SquadLink.FirstGroundUnit) + nth; // as countTo, createAlly and createAlliedGround number them
			foreach (StrikeMissionSpec.Placement q in current.placements)
			{
				if (q == p)
					break;
				if (q.isAlly == p.isAlly && q.isAlliedGround == p.isAlliedGround)
					number += q.count;
			}
			lock (sync)
				return lostAllies.Contains(number);
		}
	}
}
