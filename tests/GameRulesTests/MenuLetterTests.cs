using System;
using TDV;

/// <summary>Letters in menus move to the next item starting with them (forum request, Dec 2026).</summary>
static class MenuLetterTests
{
	public static void run(Action<String, bool, bool> check)
	{
		String[] menu = { "Start a new game", "Load a saved game", "", "Settings", "Sound description", "Exit" };
		Func<int, char, int> go = (from, letter) => MenuLetters.next(menu.Length, from, letter, i => menu[i]);
		check("Menu letters: the only match is found", true, go(0, 'L') == 1);
		check("Menu letters: several matches are taken in turn", true, go(0, 'S') == 3 && go(3, 'S') == 4);
		check("Menu letters: after the last match comes the first", true, go(4, 'S') == 0);
		check("Menu letters: the only match stays put when it's already chosen", true, go(5, 'E') == 5);
		check("Menu letters: a letter nothing starts with does nothing", true, go(0, 'Q') == -1);
		check("Menu letters: small letters count too", true, go(0, 'l') == 1);
		check("Menu letters: a number in front is passed over", true, MenuLetters.letterOf("2 Tank 12 o'clock") == 'T');
		check("Menu letters: hidden items and plain numbers have no letter", true,
			MenuLetters.letterOf("") == '\0' && MenuLetters.letterOf(null) == '\0' && MenuLetters.letterOf("3") == '\0');
		// Recorded menus are lists of sound files, looked up by what they say, not by file name.
		String[] recorded = { "mainmenu_1.wav", "mainmenu_7.wav", "mainmenu_5.wav", "mainmenu_4.wav" };
		check("Menu letters: recorded items go by their words", true,
			MenuLetters.next(4, 0, 'E', i => RecordingWords.of(recorded[i])) == 3
			&& MenuLetters.next(4, 0, 'M', i => RecordingWords.of(recorded[i])) == -1);
	}
}
