/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Added Dec 2026 (forum request): letters move through menus. Kept free of game state so the tests can check it.
*/
using System;

namespace TDV
{
	public static class MenuLetters
	{
		/// <summary>
		/// The letter that jumps to a menu item: the first letter of its words. A number in front is passed over, so in
		/// the lock list "2 Tank 12 o'clock" is found with T. '\0' if it has none.
		/// </summary>
		public static char letterOf(String words)
		{
			if (words != null)
				foreach (char c in words)
					if (Char.IsLetter(c))
						return Char.ToUpperInvariant(c);
			return '\0';
		}

		/// <summary>
		/// The item a letter moves to: the next one after the current item that starts with it, going round past the end.
		/// That is the current item again if it's the only one, and -1 if there are none.
		/// </summary>
		/// <param name="wordsAt">Gives the words of an item; empty for one that isn't shown.</param>
		public static int next(int count, int current, char letter, Func<int, String> wordsAt)
		{
			letter = Char.ToUpperInvariant(letter);
			for (int step = 1; step <= count; step++)
			{
				int i = (current + step) % count;
				if (letterOf(wordsAt(i)) == letter)
					return i;
			}
			return -1;
		}
	}
}
