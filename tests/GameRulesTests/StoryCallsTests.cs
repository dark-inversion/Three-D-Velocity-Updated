using System;
using TDV;

/// <summary>The story's F menu says the refueler calls left (forum report, Dec 2026).</summary>
static class StoryCallsTests
{
	public static void run(Action<String, bool, bool> check)
	{
		check("A new story has 7 calls left", true, StoryCalls.refuelerItem(0, 7) == "Call the refueler, 7 calls left");
		check("One call left says call, not calls", true, StoryCalls.refuelerItem(6, 7) == "Call the refueler, 1 call left");
		check("No calls left leaves the refueler out", true, StoryCalls.refuelerItem(7, 7) == "");
		check("An old save past the limit leaves it out too", true, StoryCalls.refuelerItem(9, 7) == "");
		check("Shift+F: 2 of 7 calls used leaves 5", true, StoryCalls.refuelerCallsLeft(2, 7) == 5);
		check("Shift+F never goes below 0", true, StoryCalls.refuelerCallsLeft(9, 7) == 0);
		check("Shift+F says calls left", true, StoryCalls.refuelerCallsLeftText(5) == "5 refueler calls left");
		check("Shift+F says one call left", true, StoryCalls.refuelerCallsLeftText(1) == "1 refueler call left");
	}
}
