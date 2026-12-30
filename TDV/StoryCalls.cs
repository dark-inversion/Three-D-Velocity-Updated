/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Added (2026, forum report): the story's F menu says how many refueler calls are left, like strike missions do.
* Changes (Dec 2026): Shift+F says the calls left too, not the calls used (Olivier Bert's idea, 2020).
*/
namespace TDV
{
	/// <summary>Words for the story's F (call for) menu.</summary>
	public static class StoryCalls
	{
		/// <summary>
		/// The refueler item of the story's F menu: "Call the refueler, 3 calls left". Empty when no calls are left,
		/// which leaves the item out, as before.
		/// </summary>
		public static string refuelerItem(int callsUsed, int maxCalls)
		{
			int left = maxCalls - callsUsed;
			if (left <= 0)
				return "";
			return "Call the refueler, " + left + (left == 1 ? " call left" : " calls left");
		}

		/// <summary>Refueler calls left for the Shift+F readout, never below 0 (an old save can be past the limit).</summary>
		public static int refuelerCallsLeft(int callsUsed, int maxCalls)
		{
			return System.Math.Max(0, maxCalls - callsUsed);
		}

		/// <summary>What a screen reader says for Shift+F: "3 refueler calls left".</summary>
		public static string refuelerCallsLeftText(int left)
		{
			return left + (left == 1 ? " refueler call left" : " refueler calls left");
		}
	}
}
