/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Added in 2026: checkpoints after a crash in training or the spoken tutorial.
*/
using System;

namespace TDV.Tutorial
{
	/// <summary>
	/// Checkpoints for training and the spoken tutorial. A crash used to send the player back to the runway for the
	/// whole flight again (the landing, at the very end, was where most people crashed). Now the game remembers
	/// which section the crash was in, and back at the main menu offers to try that section again.
	/// The sections are the tutorial's lessons (TutorialSession.lessonTitles); the recorded training uses the same
	/// training stages, so it gets the same checkpoints, except that the tutorial-only lessons are left out.
	/// </summary>
	public static class TrainingCheckpoint
	{
		/// <summary>The lesson the last flight crashed in, or -1 if it didn't crash.</summary>
		public static int crashedLesson = -1;

		/// <summary>True if the crashed flight was the spoken tutorial, false for the recorded training.</summary>
		public static bool crashedInTutorial;

		/// <summary>
		/// The lesson the next recorded training flight starts at. 0 starts on the runway as before.
		/// The tutorial uses TutorialSession.startLesson instead.
		/// </summary>
		private static int trainingStartLesson;

		/// <summary>Called when the player's jet is destroyed in training or the tutorial.</summary>
		public static void recordCrash(int lesson, bool tutorial)
		{
			crashedInTutorial = tutorial;
			int count = TutorialSession.lessonTitles.Length;
			crashedLesson = Math.Clamp(tutorial ? lesson : CheckpointRules.trainingCheckpoint(lesson, count), 0, count - 1);
		}

		/// <summary>
		/// The lesson a recorded training flight should start at, used once: the next flight starts on the runway again.
		/// </summary>
		public static int takeTrainingStartLesson()
		{
			int l = trainingStartLesson;
			trainingStartLesson = 0;
			return l;
		}

		/// <summary>How high a flight starting at this lesson begins, in feet.</summary>
		public static float startHeight(int lesson)
		{
			return CheckpointRules.startHeight(lesson, TutorialSession.lessonTitles.Length);
		}

		/// <summary>
		/// Back at the main menu after a crash: offers to try the same section again. Returns true if a training or
		/// tutorial flight should start now (for the tutorial, TutorialSession.beginFlight has been called).
		/// </summary>
		public static bool offerRetry()
		{
			int lesson = crashedLesson;
			bool tutorial = crashedInTutorial;
			crashedLesson = -1;
			trainingStartLesson = 0;
			if (lesson < 0)
				return false;
			string question = CheckpointRules.question(lesson, tutorial, TutorialSession.lessonTitles);
			string[] items = CheckpointRules.choices(lesson, tutorial, BPCSharedComponent.Input.DXInput.isJSEnabled(), TutorialSession.lessonTitles);
			int choice = Common.GenerateMenu(question, items, 0);
			if (choice < 0 || choice == items.Length - 1)
				return false; // Escape, or back to the main menu
			int start = choice == 0 ? lesson : 0;
			Mission.trainer = null; // the practice jet left from the crashed flight
			Mission.trainingFinished = false;
			if (tutorial)
			{
				TutorialSession.startLesson = start;
				TutorialSession.beginFlight();
			}
			else
			{
				Options.mode = Options.Modes.training;
				trainingStartLesson = start;
			}
			return true;
		}
	}
}
