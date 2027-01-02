using System;
using System.IO;
using BPCSharedComponent.Input;
using TDV;

/// <summary>
/// Checks the practice range rules, key help, the "what just happened" announcement log and settings profiles.
/// </summary>
static class HelperFeatureTests
{
	public static void run(Action<String, bool, bool> check)
	{
		// Key names as a person would say them.
		check("D1 is said as 1", true, KeyHelp.keyName(Key.D1) == "1");
		check("Back is Backspace", true, KeyHelp.keyName(Key.Back) == "Backspace");
		check("PageDown is Page Down", true, KeyHelp.keyName(Key.PageDown) == "Page Down");
		check("F6 stays F6", true, KeyHelp.keyName(Key.F6) == "F6");
		check("Shift+F6 with modifier", true, KeyHelp.assignmentName((long)Key.LeftShift, (long)Key.F6) == "Shift+F6");
		check("No modifier saved as -1", true, KeyHelp.assignmentName(-1, (long)Key.Space) == "Space");
		check("No key gives nothing", true, KeyHelp.assignmentName(-1, 0) == null);
		check("Known action meaning", true, KeyHelp.meaningOf("fireWeapon") == "fire the selected weapon");
		check("Unknown action falls back to words", true, KeyHelp.meaningOf("someNewThing") == "some new thing");

		// Key help: newest first, held keys counted once, at most five.
		KeyHelp.clear();
		check("Nothing pressed yet", true, KeyHelp.describe().StartsWith("You haven't pressed"));
		int described = 0;
		KeyHelp.record("throttleUp", () => { described++; return "Up arrow: throttle up"; });
		KeyHelp.record("throttleUp", () => { described++; return "Up arrow: throttle up"; });
		KeyHelp.record("throttleUp", () => { described++; return "Up arrow: throttle up"; });
		check("Holding a key describes it once", true, described == 1);
		check("One key", true, KeyHelp.describe() == "Your last key: Up arrow: throttle up.");
		KeyHelp.record("fireWeapon", () => "Space: fire the selected weapon");
		check("Newest first", true, KeyHelp.describe() == "Your last keys, newest first: Space: fire the selected weapon. Up arrow: throttle up.");
		KeyHelp.record("throttleUp", () => "Up arrow: throttle up");
		check("Pressing an earlier key again moves it to the front without repeating it", true,
			KeyHelp.describe() == "Your last keys, newest first: Up arrow: throttle up. Space: fire the selected weapon.");
		for (int i = 0; i < 10; i++)
			KeyHelp.record("k" + i, () => "key");
		check("At most five keys", true, KeyHelp.describe().Split("key.").Length - 1 == KeyHelp.MaxShown);
		KeyHelp.record("bad", () => throw new InvalidOperationException());
		check("A failing description is skipped", true, KeyHelp.describe().Split("key.").Length - 1 == KeyHelp.MaxShown);

		// Announcement log.
		int pos;
		bool oldest;
		AnnouncementLog.end();
		AnnouncementLog.addText("before the flight");
		AnnouncementLog.begin();
		check("Nothing kept outside a flight", true, AnnouncementLog.count == 0);
		check("Empty log says nothing", true, AnnouncementLog.stepBack(0, out pos, out oldest) == null && !oldest);
		AnnouncementLog.addText("one");
		AnnouncementLog.addText("two");
		AnnouncementLog.addFiles("s/n/a.wav&s/n/b.wav");
		using (AnnouncementLog.quiet())
			AnnouncementLog.addText("menu item");
		check("Menus are left out", true, AnnouncementLog.count == 3);
		AnnouncementLog.Entry e = AnnouncementLog.stepBack(1000, out pos, out oldest);
		check("First press: newest", true, e.Files == "s/n/a.wav&s/n/b.wav" && pos == 1);
		AnnouncementLog.markReplaying(e.Files);
		AnnouncementLog.addFiles(e.Files);
		check("Replaying a recording doesn't keep it again", true, AnnouncementLog.count == 3);
		e = AnnouncementLog.stepBack(2000, out pos, out oldest);
		check("Second press soon after: one back", true, e.Text == "two" && pos == 2);
		e = AnnouncementLog.stepBack(3000, out pos, out oldest);
		check("Third press: oldest", true, e.Text == "one" && pos == 3);
		e = AnnouncementLog.stepBack(4000, out pos, out oldest);
		check("Past the oldest says so", true, e == null && oldest);
		e = AnnouncementLog.stepBack(5000, out pos, out oldest);
		check("Then starts from the newest again", true, e != null && pos == 1);
		e = AnnouncementLog.stepBack(5000 + AnnouncementLog.StepBackWindowMs + 1, out pos, out oldest);
		check("A press long after starts from the newest", true, pos == 1);
		AnnouncementLog.stepBack(5000 + AnnouncementLog.StepBackWindowMs + 2, out pos, out oldest);
		AnnouncementLog.addText("three");
		e = AnnouncementLog.stepBack(5000 + AnnouncementLog.StepBackWindowMs + 3, out pos, out oldest);
		check("Something new resets to the newest", true, e.Text == "three" && pos == 1);
		for (int i = 0; i < 40; i++)
			AnnouncementLog.addText("x" + i);
		check("Log keeps a fixed number", true, AnnouncementLog.count == AnnouncementLog.Capacity);
		AnnouncementLog.end();

		// Practice range rules.
		check("Slow target speeds up", true, PracticeRange.throttleChange(200f) == 1);
		check("Fast target slows down", true, PracticeRange.throttleChange(600f) == -1);
		check("Cruising target leaves the throttle", true, PracticeRange.throttleChange(PracticeRange.CruiseSpeed) == 0);
		check("Target climbs from the runway", true, PracticeRange.shouldClimb(0f, 10000f));
		check("Target holds above the deck", false, PracticeRange.shouldClimb(13500f, 10000f));
		check("Spoken time", true, PracticeRange.spokenTime(TimeSpan.FromSeconds(125)) == "2 minutes 5 seconds");
		check("Spoken time, seconds only", true, PracticeRange.spokenTime(TimeSpan.FromSeconds(1)) == "1 second");
		check("Summary when all are down", true, PracticeRange.summary(3, TimeSpan.FromSeconds(60), false).StartsWith("Range clear! You shot down all 3 targets in 1 minute."));
		check("Summary when the player went down", true, PracticeRange.summary(1, TimeSpan.FromSeconds(30), true) == "Practice over. Your jet went down. You hit 1 target of 3 in 30 seconds.");
		check("Introduction names the keys", true, PracticeRange.introduction("L", "Space", "H").Contains("lock on with L and fire with Space"));

		// Settings profiles, in a temporary folder.
		check("Names are cleaned", true, SettingsProfiles.cleanName("  My  pad / ..x ") == "My pad x");
		check("Unusable names are refused", true, SettingsProfiles.cleanName("../..") == null);
		String data = Path.Combine(Path.GetTempPath(), "tdv-profiles-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(data);
		try
		{
			File.WriteAllText(Path.Combine(data, "keymap.tdv"), "keyboard A");
			File.WriteAllText(Path.Combine(data, "gpkeymap.tdv"), "pad A");
			SettingsProfiles.save(data, "Gamepad", true);
			File.WriteAllText(Path.Combine(data, "keymap.tdv"), "keyboard B");
			File.Delete(Path.Combine(data, "gpkeymap.tdv"));
			SettingsProfiles.save(data, "Keyboard", false);
			check("Both profiles listed, sorted", true, String.Join(",", SettingsProfiles.list(data)) == "Gamepad,Keyboard");
			check("Device remembered", true, SettingsProfiles.usesGameController(data, "Gamepad") && !SettingsProfiles.usesGameController(data, "Keyboard"));
			bool controller;
			check("Loading the gamepad profile works", true, SettingsProfiles.load(data, "Gamepad", out controller) && controller);
			check("Its key maps are put back", true, File.ReadAllText(Path.Combine(data, "keymap.tdv")) == "keyboard A" && File.ReadAllText(Path.Combine(data, "gpkeymap.tdv")) == "pad A");
			check("Loading the keyboard profile works", true, SettingsProfiles.load(data, "Keyboard", out controller) && !controller);
			check("A map the profile lacks goes back to the default", false, File.Exists(Path.Combine(data, "gpkeymap.tdv")));
			check("Loading a missing profile fails", false, SettingsProfiles.load(data, "Nope", out controller));
			check("Deleting works", true, SettingsProfiles.delete(data, "Gamepad") && String.Join(",", SettingsProfiles.list(data)) == "Keyboard");
		}
		finally
		{
			Directory.Delete(data, true);
		}
	}
}
