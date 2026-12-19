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
	}
}
