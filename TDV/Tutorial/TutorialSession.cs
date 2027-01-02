/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Added in 2026 for the spoken tutorial.
*/
using System;
using System.IO;

namespace TDV.Tutorial
{
	/// <summary>
	/// The "Tutorial and controls" menu, and the state of a spoken tutorial flight.
	/// The lessons run in training mode (one jet, can't be shot down, realistic or classic flight as the player picks), spoken with the player's
	/// speech settings instead of the old recorded training messages, and naming the player's own controls.
	/// The flight itself is driven by Aircraft (AircraftTutorial.cs).
	/// </summary>
	public static class TutorialSession
	{
		public static readonly string[] lessonTitles = {
			"The basics",
			"Taking off",
			"Speed and throttle",
			"Turning and banking",
			"Finding your way",
			"Aerobatics",
			"Combat",
			"Landing"
		};

		/// <summary>
		/// True while a spoken tutorial flight is running.
		/// </summary>
		public static bool active;

		/// <summary>
		/// The lesson the next tutorial flight starts at.
		/// </summary>
		public static int startLesson;

		/// <summary>
		/// The furthest lesson reached, kept between games so the player can carry on.
		/// </summary>
		public static int lastLesson;

		/// <summary>
		/// True once the game has offered the tutorial at start-up.
		/// </summary>
		public static bool offered;

		/// <summary>
		/// Set when the main menu should start the tutorial flight straight away (the first-start offer).
		/// </summary>
		public static bool startRequested;

		private static Options.Modes savedMode;
		private static bool savedIsMission, savedOnline, savedAutoPlay, loaded;

		private static string progressFile
		{
			get { return Addendums.File.appPath + "/tutorial.tdv"; }
		}

		public static void load()
		{
			if (loaded)
				return;
			loaded = true;
			try
			{
				if (!File.Exists(progressFile))
					return;
				using (BinaryReader r = new BinaryReader(new FileStream(progressFile, FileMode.Open, FileAccess.Read)))
				{
					offered = r.ReadBoolean();
					lastLesson = Math.Clamp(r.ReadInt32(), 0, lessonTitles.Length - 1);
				}
			}
			catch (Exception e)
			{
				System.Diagnostics.Trace.WriteLine("Tutorial progress not read: " + e.Message);
			}
		}

		public static void save()
		{
			try
			{
				using (BinaryWriter w = new BinaryWriter(new FileStream(progressFile, FileMode.Create)))
				{
					w.Write(offered);
					w.Write(lastLesson);
				}
			}
			catch (Exception e)
			{
				System.Diagnostics.Trace.WriteLine("Tutorial progress not saved: " + e.Message);
			}
		}

		/// <summary>
		/// Records that the player reached a lesson.
		/// </summary>
		public static void reached(int lesson)
		{
			if (lesson > lastLesson)
			{
				lastLesson = lesson;
				save();
			}
		}

		/// <summary>
		/// Asks once, at the first start, whether to take the tutorial now.
		/// </summary>
		public static void offerAtFirstStart()
		{
			load();
			if (offered)
				return;
			offered = true;
			save();
			int choice = Common.GenerateMenu("Would you like a spoken tutorial that teaches you to fly, using your own "
				+ Controls.current.deviceName + " controls? You can find it any time in the main menu, under Tutorial and controls.",
				new string[] { "Yes, start the tutorial", "Not now" });
			if (choice == 0)
			{
				startLesson = 0;
				startRequested = true;
			}
		}

		/// <summary>
		/// The "Tutorial and controls" menu. Returns true if a tutorial flight should start.
		/// </summary>
		public static bool menu()
		{
			load();
			int index = 0;
			while (true)
			{
				string[] items = {
					"Start the tutorial from the beginning",
					lastLesson > 0 ? "Carry on from lesson " + (lastLesson + 1) + ", " + lessonTitles[lastLesson] : "",
					"Choose a lesson",
					"Try your controls: press anything to hear what it does",
					"List all controls",
					"Online play basics",
					"About the jets",
					"Back"
				};
				index = Common.GenerateMenu("Tutorial and controls. The tutorial is a practice flight that talks you through flying and combat, step by step, with your "
					+ Controls.current.deviceName + " controls.", items, index);
				switch (index)
				{
					case 0:
						startLesson = 0;
						return true;
					case 1:
						startLesson = lastLesson;
						return true;
					case 2:
						int lesson = chooseLesson();
						if (lesson >= 0)
						{
							startLesson = lesson;
							return true;
						}
						break;
					case 3:
						ButtonExplorer.run();
						break;
					case 4:
						ButtonExplorer.controlsList();
						break;
					case 5:
						onlineBasics();
						break;
					case 6:
						aboutJets();
						break;
					default:
						return false;
				}
			}
		}

		private static int chooseLesson()
		{
			string[] items = new string[lessonTitles.Length];
			for (int i = 0; i < items.Length; i++)
				items[i] = "Lesson " + (i + 1) + ": " + lessonTitles[i];
			return Common.GenerateMenu("Choose a lesson. Lessons after taking off start you in the air.", items, 0);
		}

		/// <summary>
		/// Spoken only, since it needs a server: how online play works, with the player's own keys.
		/// </summary>
		private static void onlineBasics()
		{
			string[] paragraphs = {
				"Online play basics. Use the arrows to read this a paragraph at a time, and Escape to go back.",
				"Choose Multiplayer mode under Mode selection, then Start a new game. Pick or type a server address, then your call sign and password. A new call sign is registered with that password, so use one you don't use anywhere else.",
				"In the hangar you can create or join a game. Free for all, death match and team death are played against other people. The host can add computer players.",
				"In a game, {chat} opens chat. {prevMessage} and {nextMessage} read earlier and later messages, and {copyMessage} copies one. {whoIs} says who's playing.",
				"If you're the host, you can add a computer player with {addBot} and remove one with {removeBot}. Server admins have an admin menu on {admin}.",
				"Voice chat, if the server allows it: hold Backslash to talk, and let go when you're done. The game says each player's call sign when they start talking. Voice chat has its own volume: {decreaseVoiceVolume} and {increaseVoiceVolume}.",
				"Everything from the flying lessons works the same online, but nobody pauses for you, and other pilots shoot back."
			};
			for (int i = 0; i < paragraphs.Length; i++)
				paragraphs[i] = Controls.fill(paragraphs[i]);
			Common.GenerateMenu(null, paragraphs, 0);
		}

		/// <summary>
		/// Spoken only: the jet types, a paragraph each, from the same descriptions the jet menu uses.
		/// </summary>
		private static void aboutJets()
		{
			var paragraphs = new System.Collections.Generic.List<string>();
			paragraphs.Add("About the jets. Use the arrows to read this a paragraph at a time, and Escape to go back.");
			paragraphs.Add("Choose your jet from the main menu, or from the hangar when you're online. Your choice is saved, and it's used in every mode except the tutorial and training, which always use the original jet. Online, other players hear your jet's engine, and your jet's armor and weapons count there too.");
			paragraphs.Add("Each jet has its own top speed, acceleration, armor and weapons, and its own handling when realistic flight is on. Each jet also has its own engine sound, both when you fly it and when you hear another player fly it.");
			foreach (TDV.Jet jet in TDV.Jets.All)
				paragraphs.Add(jet.Name + ". " + jet.Description + " " + jet.statsText() + (jet.NeedsUnlock ? " How to unlock it: " + jet.UnlockHint : ""));
			Common.GenerateMenu(null, paragraphs.ToArray(), 0);
		}

		/// <summary>
		/// Sets up a tutorial flight: training mode, offline. The player's own mode comes back afterwards.
		/// </summary>
		public static void beginFlight()
		{
			savedMode = Options.mode;
			savedIsMission = Mission.isMission;
			savedOnline = Options.isPlayingOnline;
			savedAutoPlay = Options.autoPlay;
			Options.mode = Options.Modes.training;
			Mission.isMission = false;
			Options.isPlayingOnline = false;
			Options.autoPlay = false;
			Mission.trainingFinished = false;
			Mission.trainer = null; // a practice jet left from an earlier training flight
			active = true;
			reached(startLesson);
		}

		/// <summary>
		/// Called when the main menu comes back after a game: puts the player's own mode back if the game was the tutorial.
		/// </summary>
		public static void endFlight()
		{
			if (!active)
				return;
			active = false;
			Options.mode = savedMode;
			Mission.isMission = savedIsMission;
			Options.isPlayingOnline = savedOnline;
			Options.autoPlay = savedAutoPlay;
			Mission.trainingFinished = false;
		}
	}
}
