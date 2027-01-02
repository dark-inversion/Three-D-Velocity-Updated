/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*/
using System;
using System.Collections.Generic;

namespace TDV
{
	/// <summary>
	/// When a death match or one-on-one match is over. Kept apart from Interaction, with no game state, so the tests can check it.
	/// </summary>
	public static class MatchRules
	{
		/// <summary>
		/// True if an object id belongs to a bot that the server added in an online game ("B-" followed by the bot's number).
		/// </summary>
		public static bool isBotID(String id)
		{
			return id != null && id.StartsWith("B-", StringComparison.OrdinalIgnoreCase);
		}

		/// <summary>
		/// Decides whether a death match (or one-on-one) is over.
		/// </summary>
		/// <param name="online">True in an online game.</param>
		/// <param name="playerDead">True if the player's own jet has been destroyed.</param>
		/// <param name="deadIDs">The ids of the objects destroyed so far this match.</param>
		/// <param name="objectsLeft">How many listed objects are still in the game, the player's included.</param>
		/// <param name="playerLanded">True if the player landed to end the match.</param>
		/// <param name="respawns">True in an online game where shot-down pilots come back (timed or kill target scoring):
		/// then only the player's own jet going down or landing ends it here, and the server ends the game for everyone.</param>
		/// <param name="serverEnds">True online when the server ends a death match for everyone once one pilot is left
		/// (servers with scoring modes do). Then only the player's own jet going down or landing ends it here. Counting the
		/// jets left can't tell who won once more than two pilots play: with four, it ended the game for one of the last
		/// two while the other was still flying.</param>
		public static bool deathMatchOver(bool online, bool playerDead, IEnumerable<String> deadIDs, int objectsLeft, bool playerLanded,
			bool respawns = false, bool serverEnds = false)
		{
			if (playerDead || playerLanded)
				return true;
			if (respawns || (online && serverEnds))
				return false;
			bool anyoneDied = false;
			foreach (String id in deadIDs)
			{
				// Online, players add and drop bots whenever they like (M and comma), so shooting a bot down
				// doesn't end the match. Counting it used to end the match the moment another bot was added,
				// since that brought the count back to two; the player's jet then shut down and the game froze
				// with only the music playing, because nothing took the player back to the hangar.
				if (online && isBotID(id))
					continue;
				anyoneDied = true;
				break;
			}
			return anyoneDied && objectsLeft == 2;
		}

		/// <summary>
		/// Decides whether a team death is over: a team that was playing has no pilots left, and at most one team still
		/// does. With three or four teams, one of them going down doesn't end it.
		/// </summary>
		/// <param name="serverEnds">True when the server ends a team death for everyone and says who won. Then it's never
		/// decided here.</param>
		/// <param name="pilots">The pilots left on each team; -1 for a team nobody joined.</param>
		public static bool teamDeathOver(bool serverEnds, params int[] pilots)
		{
			if (serverEnds)
				return false;
			bool anyTeamDown = false;
			int flying = 0;
			foreach (int n in pilots)
			{
				if (n == 0)
					anyTeamDown = true;
				else if (n > 0)
					flying++;
			}
			return anyTeamDown && flying <= 1;
		}
	}
}
