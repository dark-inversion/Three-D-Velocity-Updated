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
		public static bool deathMatchOver(bool online, bool playerDead, IEnumerable<String> deadIDs, int objectsLeft, bool playerLanded)
		{
			if (playerDead || playerLanded)
				return true;
			bool anyoneDied = false;
			foreach (String id in deadIDs) {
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
	}
}
