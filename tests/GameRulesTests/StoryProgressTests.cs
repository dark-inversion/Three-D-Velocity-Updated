using System;
using System.IO;
using System.Linq;
using TDV;

/// <summary>When the story's opening plays, save slot names, and the full reset (forum requests, Dec 2026).</summary>
static class StoryProgressTests
{
	public static void run(Action<String, bool, bool> check)
	{
		check("A new story plays the opening", true, StoryProgress.playsOpening(0, 0, false));
		check("Race 2 doesn't", false, StoryProgress.playsOpening(1, 0, false));
		check("The first death match doesn't", false, StoryProgress.playsOpening(4, 0, false));
		check("A later death match doesn't", false, StoryProgress.playsOpening(4, 2, false));
		check("The story mission after the simulations does", true, StoryProgress.playsOpening(4, 5, true));

		check("An empty slot says so", true, StoryProgress.slotName(2, null) == "2, empty");
		check("A used slot says when", true, StoryProgress.slotName(1, new DateTime(2026, 12, 24, 18, 5, 0)) == "1, saved December 24, 6:05 PM");

		String data = Path.Combine(Path.GetTempPath(), "tdv-reset-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(data);
		try
		{
			String[] cleared = { "settings.tdv", "settings.tdv.tmp", "audio.cfg", "keymap.tdv", "gpkeymap.tdv", "jskeymap.tdv", "dev_123.tdv", "mission.tdv",
				"mission_save1.tdv", "mission_save3.jet", "jet_unlocks.tdv", "tutorial.tdv", "servers.json", "known_servers.txt", "muted.txt",
				"profiles/Pad/profile.cfg", "servertracks/a.track" };
			String[] kept = { "tracks/mine.track", "missions/mine.tdvm", "something else.txt" };
			Action fill = () =>
			{
				foreach (String f in cleared.Concat(kept))
				{
					Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(data, f)));
					File.WriteAllText(Path.Combine(data, f), "x");
				}
			};
			Func<bool> isClear = () => !cleared.Any(f => File.Exists(Path.Combine(data, f)));

			fill();
			check("A normal start clears nothing", false, GameReset.finishPending(data));
			check("and leaves the files", true, cleared.All(f => File.Exists(Path.Combine(data, f))));
			check("A full reset deletes everything it should", true, GameReset.start(data).Count == 0 && isClear());
			check("and keeps the player's tracks and missions, and files that aren't the game's", true, kept.All(f => File.Exists(Path.Combine(data, f))));
			fill(); // the game saving its settings as it closes
			check("The next start clears again", true, GameReset.finishPending(data) && isClear());
			check("and keeps them again", true, kept.All(f => File.Exists(Path.Combine(data, f))));
			fill();
			check("The start after that doesn't", true, !GameReset.finishPending(data) && !isClear());
		}
		finally
		{
			Directory.Delete(data, true);
		}
	}
}
