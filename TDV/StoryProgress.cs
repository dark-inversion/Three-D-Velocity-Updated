/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Added Dec 2026 (forum report): Enter or Q skips the refueler's radio calls.
* Added Dec 2026 (forum request): which story scenes play when, and the names of the save slots.
*/
using System;
using System.Globalization;

namespace TDV
{
	/// <summary>The rules for the story's opening scenes and save slots. No game state here, so the tests can use it.</summary>
	public static class StoryProgress
	{
		/// <summary>How many save slots there are.</summary>
		public const int Slots = 3;

		/// <summary>
		/// Whether the story's opening scenes play as Mission mode starts. They play for a new story, up to finishing
		/// the first race; then they are left out for the rest of the simulations, which each start a new game, and
		/// play again once the simulations are passed and the story mission itself starts.
		/// </summary>
		public static bool playsOpening(int racesFinished, int deathMatchesFinished, bool simulationsPassed)
		{
			return simulationsPassed || (racesFinished == 0 && deathMatchesFinished == 0);
		}

		/// <summary>A save slot in a menu: "1, empty" or "1, saved December 24, 6:28 AM".</summary>
		public static String slotName(int slot, DateTime? savedAt)
		{
			return slot + (savedAt == null ? ", empty"
				: ", saved " + savedAt.Value.ToString("MMMM d, h:mm tt", CultureInfo.InvariantCulture));
		}
	}
}
