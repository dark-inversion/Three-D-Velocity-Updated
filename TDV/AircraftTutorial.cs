/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Added in 2026: the spoken tutorial flight.
* Changes (2026, training flight): lessons say the right speeds and split-S advice when flown with realistic flight.
* Changes (2026, checkpoints): a crash offers to try the lesson again; the recorded training can start at a checkpoint; the landing lesson starts at 6,000 feet.
* Changes (2026, forum report): speeds are said in knots, as the speed key says them (the landing limit was given in mph).
*/
using System;
using System.Collections.Generic;
using BPCSharedComponent;
using BPCSharedComponent.ExtendedAudio;
using BPCSharedComponent.VectorCalculation;
using BPCSharedComponent.Input;
using TDV.Tutorial;

namespace TDV
{
	/// <summary>
	/// The spoken tutorial. It runs the training mode flight (the same stages, practice jets and landing as the
	/// recorded training), but speaks each instruction with the player's speech settings and names the player's
	/// own keys or buttons. It adds a basics lesson on the runway, a "finding your way" lesson with a
	/// turn-toward-the-sound exercise, hints for a player who seems stuck, and a tutorial menu to repeat or skip.
	/// </summary>
	public partial class Aircraft
	{
		/// <summary>
		/// A step the tutorial adds to the training stages.
		/// </summary>
		private class TutorialStep
		{
			public string text;
			public Func<bool> done; // null: just speak it and move on
			public Func<string> hint;
			public System.Action begin, end;
		}

		// The first training stage of each lesson. Lessons 0 and 4 are made of tutorial steps (before stages 0 and 21).
		private static readonly TrainingStages[] lessonStartStage = {
			TrainingStages.turnedOnAfterburners, TrainingStages.turnedOnAfterburners, TrainingStages.throttleTo0, TrainingStages.courseTo30,
			TrainingStages.barrelRoll, TrainingStages.barrelRoll, TrainingStages.lockOnFighter1, TrainingStages.descendTo5000
		};

		private bool tutorialStarted, basicsDone, navigationDone, tutorialSkipStep, tutorialSkipLesson, tutorialRepeat, tutorialEnded;
		private List<TutorialStep> tutorialSteps;
		private int tutorialStepIndex, tutorialLesson = -1;
		private bool tutorialStepSaid;
		private StuckTimer tutorialTimer;
		private TrainingStages lastSpokenStage = (TrainingStages)255;
		private bool skippedLast;
		private string lastTutorialText;
		private string airStartNote; // said before the first instruction of a lesson that starts in the air
		private ExtendedAudioBuffer quizBeacon;
		private int quizBearing = -1;

		private static readonly string[] praise = { "Good.", "Nice.", "Well done.", "That's it.", "Great." };

		/// <summary>
		/// Called each tick in place of the start of doTraining. Returns true if the tutorial handled this tick,
		/// so the training stage checks are skipped.
		/// </summary>
		private bool tutorialTick()
		{
			if (tutorialEnded)
				return true;
			long now = Environment.TickCount64;
			if (!tutorialStarted)
			{
				tutorialStarted = true;
				tutorialTimer = new StuckTimer(now);
				goToLesson(TutorialSession.startLesson, false);
			}
			if (cause == Interaction.Cause.stalled || cause == Interaction.Cause.destroyedByImpact)
			{
				if (cause == Interaction.Cause.stalled || currentStage != TrainingStages.land)
				{
					endTutorial("You crashed.", false); // the main menu then offers to try this lesson again (TrainingCheckpoint)
					return true;
				}
			}
			if (DXInput.isFirstPress(Key.F12, false))
				tutorialRepeat = true;

			if (tutorialSkipLesson)
			{
				tutorialSkipLesson = false;
				stopQuizBeacon();
				if (tutorialLesson + 1 >= TutorialSession.lessonTitles.Length)
				{
					endTutorial("That was the last lesson. The tutorial is finished.", true);
					return true;
				}
				goToLesson(tutorialLesson + 1, true);
			}

			// The basics, before the first training stage, and finding your way, before the barrel roll.
			if (tutorialSteps == null && !basicsDone && currentStage == TrainingStages.turnedOnAfterburners)
				startSteps(basicsSteps(), 0);
			if (tutorialSteps == null && !navigationDone && currentStage == TrainingStages.barrelRoll)
				startSteps(navigationSteps(), 4);
			if (tutorialSteps != null)
			{
				runStep(now);
				return true;
			}

			if (tutorialSkipStep)
			{
				tutorialSkipStep = false;
				skipStage();
				return true;
			}
			if (tutorialRepeat)
			{
				tutorialRepeat = false;
				sayAgain(lastTutorialText ?? Controls.fill(stageText(currentStage) ?? ""));
				tutorialTimer.reset(now);
			}
			// The keyboard pulls through the loop by itself, so the recorded training said nothing here.
			if (currentStage == TrainingStages.loop && !DXInput.isJSEnabled() && lastSpokenStage != TrainingStages.loop)
			{
				speakStage();
				saidInstructions = true;
			}
			if (saidInstructions && lastSpokenStage == currentStage && tutorialTimer.due(now))
			{
				string h = stageHint(currentStage);
				if (h != null)
					say("Hint: " + h);
			}
			return false;
		}

		/// <summary>
		/// Speaks the instruction for the current training stage, starting a lesson if this is its first stage.
		/// Replaces the recorded training messages.
		/// </summary>
		private void speakStage()
		{
			if (lastSpokenStage == currentStage)
				return;
			string text = stageText(currentStage);
			if (text == null)
				return;
			string start = "";
			int lesson = lessonOf(currentStage);
			if (lesson != tutorialLesson && lesson != 0 && lesson != 4)
				start = lessonIntro(lesson);
			else if ((int)lastSpokenStage != 255 && !skippedLast)
				start = praise[Common.getRandom(0, praise.Length - 1)] + " ";
			skippedLast = false;
			lastSpokenStage = currentStage;
			say(start + takeAirStartNote() + text);
			tutorialTimer.reset(Environment.TickCount64);
		}

		private void speakIncorrect()
		{
			string h = stageHint(currentStage);
			say("Not quite. " + (h ?? stageText(currentStage)));
			tutorialTimer.reset(Environment.TickCount64);
		}

		private string lessonIntro(int lesson)
		{
			tutorialLesson = lesson;
			TutorialSession.reached(lesson);
			return "Lesson " + (lesson + 1) + " of " + TutorialSession.lessonTitles.Length + ": " + TutorialSession.lessonTitles[lesson] + ". ";
		}

		private static int lessonOf(TrainingStages s)
		{
			if (s >= TrainingStages.descendTo5000)
				return 7;
			if (s >= TrainingStages.lockOnFighter1)
				return 6;
			if (s >= TrainingStages.barrelRoll)
				return 5;
			if (s >= TrainingStages.courseTo30)
				return 3;
			if (s >= TrainingStages.throttleTo0)
				return 2;
			return 1;
		}

		private long lastTutorialRepeatPress = long.MinValue;

		/// <summary>
		/// The repeat key (Backspace) in the tutorial: the first press repeats the last instruction or hint,
		/// and pressing again soon after goes back through the flight's other announcements as usual.
		/// Returns true if this press was taken for the instruction.
		/// </summary>
		private bool tutorialRepeatKey()
		{
			long now = Environment.TickCount64;
			bool again = now - lastTutorialRepeatPress < AnnouncementLog.StepBackWindowMs;
			lastTutorialRepeatPress = now;
			if (again || lastTutorialText == null)
				return false;
			tutorialRepeat = true;
			return true;
		}

		/// <summary>
		/// Says an instruction again. It's already in the announcement log, so it isn't added twice.
		/// </summary>
		private void sayAgain(string text)
		{
			if (string.IsNullOrEmpty(text))
				return;
			using (AnnouncementLog.quiet())
			{
				SapiSpeech.purge();
				SapiSpeech.speak(text, SapiSpeech.SpeakFlag.interruptable);
			}
		}

		private void say(string text)
		{
			text = Controls.fill(text);
			lastTutorialText = text;
			SapiSpeech.purge();
			SapiSpeech.speak(text, SapiSpeech.SpeakFlag.interruptable);
		}

		private void startSteps(List<TutorialStep> steps, int lesson)
		{
			tutorialSteps = steps;
			tutorialStepIndex = 0;
			tutorialStepSaid = false;
			lastStatusCommand = Status.none;
			string intro = lessonIntro(lesson);
			steps[0].text = intro + takeAirStartNote() + steps[0].text;
		}

		private string takeAirStartNote()
		{
			string n = airStartNote ?? "";
			airStartNote = null;
			return n;
		}

		private void runStep(long now)
		{
			TutorialStep step = tutorialSteps[tutorialStepIndex];
			if (!tutorialStepSaid)
			{
				step.begin?.Invoke();
				tutorialStepSaid = true;
				lastStatusCommand = Status.none;
				say(step.text);
				tutorialTimer.reset(now);
				acHistory.Clear();
				if (step.done == null)
				{
					nextStep();
					return;
				}
				return;
			}
			if (tutorialRepeat)
			{
				tutorialRepeat = false;
				sayAgain(lastTutorialText);
				tutorialTimer.reset(now);
			}
			bool skip = tutorialSkipStep;
			tutorialSkipStep = false;
			if (skip || step.done())
			{
				step.end?.Invoke();
				if (!skip && tutorialStepIndex + 1 < tutorialSteps.Count)
					tutorialSteps[tutorialStepIndex + 1].text = praise[Common.getRandom(0, praise.Length - 1)] + " " + tutorialSteps[tutorialStepIndex + 1].text;
				nextStep();
				return;
			}
			if (tutorialTimer.due(now) && step.hint != null)
				say("Hint: " + step.hint());
		}

		private void nextStep()
		{
			tutorialStepIndex++;
			tutorialStepSaid = false;
			if (tutorialStepIndex < tutorialSteps.Count)
				return;
			if (currentStage == TrainingStages.turnedOnAfterburners)
				basicsDone = true;
			else
				navigationDone = true;
			tutorialSteps = null;
			lastSpokenStage = (TrainingStages)255; // the next stage starts its lesson without praise
			skippedLast = true;
		}

		/// <summary>
		/// Starts a lesson: sets up the jet for it (in the air for any lesson after taking off) and its first stage.
		/// </summary>
		private void goToLesson(int lesson, bool announce)
		{
			lesson = Math.Clamp(lesson, 0, lessonStartStage.Length - 1);
			removeTrainer();
			tutorialSteps = null;
			basicsDone = lesson > 0;
			navigationDone = lesson > 4;
			currentStage = lessonStartStage[lesson];
			saidInstructions = false;
			completedTrainingStage = false;
			incorrectCommand = false;
			lastSpokenStage = (TrainingStages)255;
			skippedLast = true;
			tutorialLesson = lesson == 0 || lesson == 4 ? lesson - 1 : -1;
			if (lesson >= 2 && isOnRunway)
			{
				float height = airStartForLesson(lesson);
				// A controller's throttle is wherever the player left it, so ask for some throttle before anything else.
				airStartNote = "You're flying at " + height.ToString("#,0") + " feet. " + (DXInput.isJSEnabled() ? "First, set your throttle to about halfway with {throttleUp}, so you don't stall. " : "");
			}
			if (lesson == 4)
				startSteps(navigationSteps(), 4);
			if (announce && lesson != 4)
				SapiSpeech.purge();
		}

		/// <summary>
		/// Puts the jet in the air for a lesson that doesn't start on the runway. Returns the height in feet.
		/// </summary>
		private float airStartForLesson(int lesson)
		{
			float height = TrainingCheckpoint.startHeight(lesson);
			speed = 450;
			takeOff();
			startAtHeight(height);
			virtualNoseAngle = 0;
			bankAngle = 0;
			throttlePosition = Math.Max(minThrottlePosition, Math.Min(maxThrottlePosition, 7));
			playAlarms = true;
			return height;
		}

		/// <summary>
		/// The recorded training, started again from a checkpoint after a crash (TrainingCheckpoint): goes straight to
		/// that part of the flight, in the air. The recorded instructions for its first stage play as usual.
		/// </summary>
		private void startTrainingAtCheckpoint(int lesson)
		{
			if (lesson <= 0 || lesson >= lessonStartStage.Length || !isOnRunway)
				return;
			currentStage = lessonStartStage[lesson];
			saidInstructions = false;
			completedTrainingStage = false;
			incorrectCommand = false;
			lastStatusCommand = Status.none;
			if (lesson >= 2)
				airStartForLesson(lesson);
		}

		/// <summary>
		/// The lesson to come back to if the player crashes now: the lesson being taught, or for the recorded
		/// training (which has no lessons) the one its current stage belongs to.
		/// </summary>
		private int crashLesson()
		{
			if (TutorialSession.active)
				return Math.Max(0, tutorialLesson);
			return lessonOf(currentStage);
		}

		/// <summary>
		/// Moves past the current training stage without doing it.
		/// </summary>
		private void skipStage()
		{
			TrainingStages s = currentStage;
			if (s == TrainingStages.land || s >= TrainingStages.goodLanding)
			{
				say("This is the last step: land on the runway. Or leave the tutorial from the tutorial menu, {optionsMenu}.");
				return;
			}
			if (s >= TrainingStages.lockOnFighter1 && s <= TrainingStages.killFighter3)
			{
				say("Skipping a step in the combat lesson skips to the landing lesson.");
				goToLesson(7, true);
				return;
			}
			skippedLast = true;
			if (s == TrainingStages.takeoff && isOnRunway)
			{
				speed = 450;
				takeOff();
				startAtHeight(2000f);
				virtualNoseAngle = 0;
			}
			if (s == TrainingStages.splitS)
				s = TrainingStages.loop; // the loop is the second half of the split-S
			currentStage = s + 1;
			saidInstructions = false;
			completedTrainingStage = false;
			incorrectCommand = false;
			lastStatusCommand = Status.none;
			say("Skipped.");
		}

		/// <summary>
		/// The combat lesson waits at each step for something to happen to its practice jet: a lock, a distance,
		/// a split-S that ends facing it, and only the last step of each takedown waits for the kill. If the jet is
		/// shot down earlier (say, after a split-S at 3 miles instead of 6), those steps could never finish and the
		/// lesson stalled. So whenever the practice jet is gone, however and whenever it went, jump to the kill step,
		/// which then moves on to the next jet exactly as if it had been shot down there.
		/// </summary>
		private void checkPracticeJetDown()
		{
			Aircraft t = Mission.trainer;
			if (isAI || t == null || !(t.damage <= 0 || t.isRequestedTerminated))
				return;
			TrainingStages first, kill;
			switch (t.name)
			{
				case "f1":
					first = TrainingStages.lockOnFighter1;
					kill = TrainingStages.killFighter1;
					break;
				case "f2":
					first = TrainingStages.lockOnFighter2;
					kill = TrainingStages.killFighter2;
					break;
				case "f3":
					first = kill = TrainingStages.killFighter3;
					break;
				default:
					return;
			}
			// The old jet is still Mission.trainer for a moment after its kill step, until the next one is made:
			// only act while we're on that jet's own steps.
			if (currentStage < first || currentStage > kill)
				return;
			kf = true; // the kill step checks this; also covers a jet lost some other way than a weapon
			if (currentStage == kill)
				return;
			currentStage = kill;
			saidInstructions = false;
			completedTrainingStage = false;
			incorrectCommand = false;
			if (TutorialSession.active)
				say("Got it. You shot it down before the end of that drill, and that's fine.");
		}

		/// <summary>
		/// A good landing ends the flight, and the training only gets one more look at it (die calls doTraining
		/// once). That look only finished the landing if the lesson had already reached its last step, so a player who
		/// landed early, for example at 350 knots before the "slow down" step was done, or while still diving and
		/// never levelling off, was left sitting silent on the runway. Any good landing once you're cleared to land
		/// now counts as the landing step.
		/// </summary>
		private void checkLandedEarly()
		{
			if (isAI || cause != Interaction.Cause.successfulLanding)
				return;
			if (currentStage < TrainingStages.descendTo5000 || currentStage >= TrainingStages.land)
				return;
			currentStage = TrainingStages.land;
			saidInstructions = false;
			completedTrainingStage = false;
			incorrectCommand = false;
		}

		private void removeTrainer()
		{
			Aircraft t = Mission.trainer;
			Mission.trainer = null;
			if (t != null && !t.isRequestedTerminated && t.damage > 0)
			{
				try
				{
					t.hit(t.damage, Interaction.Cause.destroyedByWeapon); // the same way out as being shot down
				}
				catch (Exception e)
				{
					System.Diagnostics.Trace.WriteLine("Tutorial: could not remove the practice jet: " + e.Message);
				}
			}
		}

		private void endTutorial(string message, bool quit)
		{
			tutorialEnded = true;
			stopQuizBeacon();
			say(message);
			if (quit)
			{
				pauseInput();
				Interaction.stopAndMute(false);
				hit(0, Interaction.Cause.quitGame);
				Interaction.resumeWeapons();
			}
		}

		/// <summary>
		/// The tutorial menu, opened with the options menu key or button during the tutorial.
		/// </summary>
		private void tutorialMenu()
		{
			pauseInput();
			Interaction.stopAndMute(false);
			string[] items = {
				"Repeat the instruction",
				"Skip this step",
				"Skip to the next lesson",
				"Game options",
				"Try your controls",
				"Leave the tutorial"
			};
			int choice = Common.GenerateMenu("Tutorial menu, lesson " + (Math.Max(0, tutorialLesson) + 1) + ".", items, 0);
			switch (choice)
			{
				case 0:
					tutorialRepeat = true;
					break;
				case 1:
					tutorialSkipStep = true;
					break;
				case 2:
					tutorialSkipLesson = true;
					break;
				case 3:
					Interaction.resumeAndUnmute();
					resumeInput();
					optionsMenu();
					return;
				case 4:
					ButtonExplorer.run(minThrottlePosition, maxThrottlePosition);
					break;
				case 5:
					if (Common.GenerateMenu("Leave the tutorial? Next time you can carry on from lesson " + (Math.Max(0, tutorialLesson) + 1) + ".", new string[] { "No", "Yes" }) == 1)
					{
						tutorialEnded = true;
						stopQuizBeacon();
						hit(0, Interaction.Cause.quitGame);
						Interaction.resumeWeapons();
						return;
					}
					break;
			}
			Interaction.resumeAndUnmute();
			resumeInput();
		}

		// ---- The lessons the tutorial adds ----

		private List<TutorialStep> basicsSteps()
		{
			return new List<TutorialStep> {
				new TutorialStep {
					text = "Welcome to the 3D Velocity tutorial. You'll learn to fly with your {device}. You're sitting in your jet at the end of the runway, "
						+ "and in the tutorial nobody can shoot you down. While I'm talking the flight waits for me. Any time, press {optionsMenu} for the tutorial menu, "
						+ "to hear an instruction again or skip a step or a lesson. {repeatAnnouncement} repeats the last instruction; press it again quickly to go back through earlier announcements. F12 repeats it too. If you seem stuck, I'll give you a hint."
				},
				new TutorialStep {
					text = "First, pause the game with {pauseGame}, then press it again to carry on.",
					done = () => didAction(Action.pauseGame),
					hint = () => "Press {pauseGame} twice: once to pause, once to carry on."
				},
				new TutorialStep {
					text = "You can change volumes at any time. Music: {decreaseMusicVolume} and {increaseMusicVolume}. Game sounds: {decreaseSoundVolume} and {increaseSoundVolume}. "
						+ "Voice chat: {decreaseVoiceVolume} and {increaseVoiceVolume}. In online games, hold Backslash to talk to the other players. {stopSAPI} stops the game's own voice."
				},
				new TutorialStep {
					text = "The game tells you about your jet when you ask. Ask for your altitude now with {status:altitude}.",
					done = () => lastStatusCommand == Status.altimeter,
					hint = () => "Press {status:altitude} to hear your altitude."
				},
				new TutorialStep {
					text = "There are more: {status:speed} for speed, {status:fuel} for fuel, {status:damage} for damage, and the status menu, {status:statusMenu}, "
						+ "followed by a letter. To try any key or button safely, use Try your controls, in the tutorial menu."
				}
			};
		}

		private List<TutorialStep> navigationSteps()
		{
			List<TutorialStep> steps = new List<TutorialStep> {
				new TutorialStep {
					text = "Your course is the compass direction you're flying: 0 is north, 90 east, 180 south and 270 west. Check your course with {status:course}.",
					done = () => lastStatusCommand == Status.course,
					hint = () => "Press {status:course} to hear your course."
				},
				new TutorialStep {
					text = "The map is a grid of sectors, each named with a letter and a number. Check which sector you're in with {status:sector}.",
					done = () => lastStatusCommand == Status.sector,
					hint = () => "Press {status:sector} to hear your sector."
				},
				new TutorialStep {
					text = "Sector navigation, {sectorNav}, lets you type a sector's name, and the jet turns toward it. Press it again to stop. We won't use it now."
				},
				new TutorialStep {
					text = "Now a listening exercise. A beeping beacon will sound somewhere around you. Turn toward it with {turnLeft} and {turnRight}, "
						+ "or bank to turn faster, until it's straight ahead of you. Headphones help."
				}
			};
			string[] rounds = { "Here's the first beacon.", "Here's the next one.", "And the last one." };
			foreach (string r in rounds)
			{
				steps.Add(new TutorialStep
				{
					text = r,
					begin = startQuizRound,
					done = quizRoundDone,
					hint = () => "The beacon is " + Heading.describeTurn(Heading.turnNeeded(direction, quizBearing)) + ".",
					end = stopQuizBeacon
				});
			}
			steps.Add(new TutorialStep
			{
				text = "You found them all by ear. Level out with {level} if you need to."
			});
			return steps;
		}

		private void startQuizRound()
		{
			int offset = Common.getRandom(60, 160) * (Common.getRandom(0, 1) == 0 ? -1 : 1);
			quizBearing = Heading.normalize(direction + offset);
			if (quizBeacon == null)
				quizBeacon = DSound.LoadSound(soundPath + "alarm3.wav");
			updateQuizBeacon();
		}

		private bool quizRoundDone()
		{
			updateQuizBeacon();
			return Math.Abs(Heading.turnNeeded(direction, quizBearing)) <= 10;
		}

		/// <summary>
		/// Keeps the beacon three miles away on its compass bearing, wherever the jet goes.
		/// </summary>
		private void updateQuizBeacon()
		{
			if (quizBeacon == null || quizBearing < 0)
				return;
			float bx = x, by = y;
			Degrees.moveObject(ref bx, ref by, quizBearing, 1f, 3f);
			DSound.PlaySound3d(quizBeacon, false, true, bx, z, by);
		}

		private void stopQuizBeacon()
		{
			quizBearing = -1;
			if (quizBeacon != null)
				quizBeacon.stop();
		}

		// ---- Spoken versions of the training stages ----

		private string stageText(TrainingStages s)
		{
			switch (s)
			{
				case TrainingStages.turnedOnAfterburners:
					return "You're at the end of the runway with the engines running. Light the afterburners: hold {activateAfterburners} until you hear them roar.";
				case TrainingStages.turnedOffAfterburners:
					return "Afterburners give you a lot of extra thrust, but burn fuel fast. They stay lit only while you hold that, or while the throttle is all the way up. Let go to turn them off.";
				case TrainingStages.hudSpeed:
					return "Check your speed with {status:speed}.";
				case TrainingStages.takeoff:
					return "Time to take off. Push the throttle up with {throttleUp}. Once your speed passes 130 knots, pull the nose up with {ascend}.";
				case TrainingStages.levelOut:
					return "You're off the ground. Level the nose with {level}.";
				case TrainingStages.throttleUp:
					return "Push the throttle up some more with {throttleUp}.";
				case TrainingStages.stopAccelerating:
					return "The jet is speeding up to match the throttle. Wait, and I'll tell you when.";
				case TrainingStages.putInGear:
					return "Raise the landing gear with {retractLandingGear}. With the gear down, your speed is limited.";
				case TrainingStages.increaseAOA:
					return "Now climb above the hard deck, 10,000 feet. Below it you're an easy target for ground fire, and alarms warn you. Pull the nose up with {ascend} and climb past 10,500 feet. "
						+ "{status:altitude} says your altitude.";
				case TrainingStages.aboveHardDeck:
					return "Keep climbing past 10,500 feet.";
				case TrainingStages.levelOutAboveHardDeck:
					return "You're above the hard deck. Level off with {level}.";
				case TrainingStages.throttleTo0:
					return "Pull the throttle all the way back with {throttleDown}, and listen to the engines wind down."
						+ (isRealisticFlight ? " Your speed drops only slowly: a fighter carries a lot of momentum, so in level flight it takes a minute or more to lose a few hundred knots. Climbing slows you much faster, and diving speeds you up." : "");
				case TrainingStages.throttleBackUp:
					return "Now push the throttle all the way up with {throttleUp}. At full throttle the afterburners light by themselves. Stay there until you reach top speed.";
				case TrainingStages.checkSpeed:
					return (isRealisticFlight ? "That's close to top speed; a real jet takes minutes to find the last few knots." : "You're at top speed.")
						+ " Check it with {status:speed}.";
				case TrainingStages.backOffAfterburners:
					return "Pull the throttle back a little with {throttleDown}, to put out the afterburners and save fuel.";
				case TrainingStages.courseTo30:
					return "You're heading north, course 0. The rudder turns the jet gently. Turn right with {turnRight} until your course is 30. Course changes are announced as you turn.";
				case TrainingStages.bankRightTo30:
					return "Banking turns much faster. Bank right with {bankRight} until you're banked 30 degrees. {status:bankAngle} says your bank angle.";
				case TrainingStages.checkTurnRate:
					return "Check how fast you're turning with {status:turnRate}.";
				case TrainingStages.brake:
					return "The speed brake slows you and tightens the turn. Use it now: {brake}.";
				case TrainingStages.checkTurnRate2:
					return "Check your turn rate again with {status:turnRate}. It's quicker now.";
				case TrainingStages.levelOut2:
					return "Level out with {level}.";
				case TrainingStages.barrelRoll:
					return "A barrel roll is a quick corkscrew that's hard to hit. Do a right barrel roll: {rightBarrelRoll}, and keep holding it.";
				case TrainingStages.comeOutOfBarrelRoll:
					return "Now let go to come out of the roll.";
				case TrainingStages.splitS:
					return "A split-S turns you right around: you roll upside down, then pull through half a loop. "
						+ (isRealisticFlight ? "With realistic flight it costs thousands of feet, more the faster you go, so below 15,000 feet slow to about 350 knots first with {throttleDown} and {brake}. " : "")
						+ "Do one now: {splitS}.";
				case TrainingStages.loop:
					return DXInput.isJSEnabled() ? "You're upside down. Pull back on the stick and hold it, to pull through the bottom of the loop."
						: "You're upside down. The jet now pulls through the bottom of the loop by itself. Wait for it.";
				case TrainingStages.hudCourse:
					return "You've turned right around. Check your course with {status:course}.";
				case TrainingStages.lockOnFighter1:
					return "A practice jet is just ahead of you. Lock on to it with {registerLock}. You'll hear a tone when you're locked on. {status:target} says what you're locked on to.";
				case TrainingStages.autoElevateToFighter1:
					return "It's at a different height. Turn on auto-elevation with {autoelevation}, and the jet climbs or descends to the target's altitude.";
				case TrainingStages.matchFighter1Altitude:
					return "Wait while you match its altitude.";
				case TrainingStages.solidToneOnFighter1:
					return "The beeping tells you where the target is: the further off you are, the higher it beeps. It's a little to your right. Turn right with {turnRight} until the beeping becomes one steady tone.";
				case TrainingStages.killFighter1:
					return "Steady tone: it's lined up. Fire with {fireWeapon} until it's destroyed. To change weapons, use {weaponSwitch}.";
				case TrainingStages.lockOnFighter2:
					return "Another jet is right behind you. Lock on to it with {registerLock}.";
				case TrainingStages.distanceBetweenFighter2:
					return "It's too close to turn and fight. Fly straight on until it's at least 6 miles behind you. {status:target} says where it is and how many miles away.";
				case TrainingStages.splitS2:
					return "Now turn around to face it with a split-S: {splitS}."
						+ (isRealisticFlight ? " You'll lose a few thousand feet, so check your height first with {status:altitude}." : "");
				case TrainingStages.killFighter2:
					return "It's ahead of you. Line up on it and fire with {fireWeapon} until it's destroyed.";
				case TrainingStages.killFighter3:
					return "One more. This jet is ahead and to your left, about 7 miles away, and it moves. Use everything you've learned: lock on, turn toward it, match its height and shoot it down.";
				case TrainingStages.descendTo5000:
					return "You're heading for the runway, which is now your locked target. Descend to 5,000 feet with {descend}. {status:altitude} says your altitude.";
				case TrainingStages.levelOut3:
					return "Level off with {level}.";
				case TrainingStages.threeMilesAway:
					return "Fly toward the runway until it's less than 5 miles away. {status:target} says where it is and how many miles away.";
				case TrainingStages.slowToStallWarning:
					return "Slow down to " + LandingRules.knots(trainingApproachSpeed) / 5 * 5 + " knots or less with {throttleDown}, and the speed brake, {brake}, if you need it. {status:speed} says your speed in knots.";
				case TrainingStages.descendTo1000:
					return "Descend to 1,000 feet with {descend}.";
				case TrainingStages.takeOutGear:
					return "Lower the landing gear with {retractLandingGear}.";
				case TrainingStages.land:
					return isRealisticFlight
						? "Now land. Descend gently onto the runway with {descend}, keeping your speed at " + LandingRules.maxKnots(true) + " knots or less and the nose no more than " + LandingRules.RealisticMaxNoseDown + " degrees down. Use {throttleDown} to stop the dive speeding you up."
						: "Now land. Descend gently onto the runway with {descend}, keeping your speed at " + LandingRules.maxKnots(false) + " knots or less and the nose only a little down.";
				case TrainingStages.goodLanding:
					return "You've landed. That's the end of the tutorial, and you're ready to fly. Try death match mode for a real fight, or play online.";
				case TrainingStages.badLanding:
					return "That landing was too hard. Remember: gear down, speed at " + LandingRules.maxKnots(Options.useRealisticFlight) + " knots or less, and a gentle descent. You can try the landing again straight away.";
			}
			return null;
		}

		/// <summary>
		/// What to say if the player seems stuck: the instruction again, with how far along they are.
		/// </summary>
		private string stageHint(TrainingStages s)
		{
			int spd = LandingRules.knots(speed), alt = (int)z; // the speed key says knots, so the hints do too
			switch (s)
			{
				case TrainingStages.turnedOnAfterburners:
					return "Hold {activateAfterburners} for a moment until the afterburners roar.";
				case TrainingStages.turnedOffAfterburners:
					return "Let go of {activateAfterburners}, and pull the throttle back with {throttleDown} if it's all the way up.";
				case TrainingStages.takeoff:
					return speed < 150 ? "Your speed is " + spd + " knots. Keep pushing the throttle up with {throttleUp} until it passes 130." : "You're fast enough. Pull the nose up with {ascend}.";
				case TrainingStages.stopAccelerating:
					return "Still speeding up. Your speed is " + spd + " knots.";
				case TrainingStages.increaseAOA:
				case TrainingStages.aboveHardDeck:
					return "You're at " + alt + " feet. Keep climbing with {ascend} until you pass 10,500.";
				case TrainingStages.throttleBackUp:
					return "Your speed is " + spd + " knots. Keep the throttle all the way up, {throttleUp}, until you stop speeding up."
						+ (isRealisticFlight ? " With realistic flight the last few knots come slowly." : "");
				case TrainingStages.splitS:
					if (isRealisticFlight && speed > 450 && alt < 15000)
						return "You're at " + alt + " feet and " + spd + " knots. Slow to about 350 knots with {throttleDown} and {brake} before the split-S, then use {splitS}.";
					return stageText(s);
				case TrainingStages.courseTo30:
					int turn = Heading.turnNeeded(direction, 30);
					return "Your course is " + direction + ". Turn " + (turn > 0 ? "right with {turnRight}" : "left with {turnLeft}") + " to 30.";
				case TrainingStages.bankRightTo30:
					return "Bank right, not left: {bankRight}. You're banked " + bankAngle + " degrees.";
				case TrainingStages.barrelRoll:
					return "Use {rightBarrelRoll} for a right barrel roll, and keep holding it.";
				case TrainingStages.matchFighter1Altitude:
					return "Still matching altitude. Wait for the steady tone.";
				case TrainingStages.distanceBetweenFighter2:
					if (weapon.isValidLock())
						return "It's " + Math.Round(getPosition(weapon.getLockedTarget()).distance, 1) + " miles away. Keep flying straight until it's 6.";
					return "Lock on to it again with {registerLock}, then fly straight until it's 6 miles away.";
				case TrainingStages.splitS2:
					return "Use {splitS} to turn around and face the other jet.";
				case TrainingStages.killFighter2:
					if (!weapon.isValidLock())
						return "You've lost your lock. Lock on to it again with {registerLock}, then turn until the beeping becomes a steady tone and fire with {fireWeapon}.";
					return "Turn toward it until the beeping becomes a steady tone, then fire with {fireWeapon}. {status:target} says where it is.";
				case TrainingStages.killFighter3:
					return "Lock on with {registerLock}, use auto-elevation, {autoelevation}, turn until the beeping becomes a steady tone, then fire with {fireWeapon}.";
				case TrainingStages.descendTo5000:
				case TrainingStages.descendTo1000:
					return "You're at " + alt + " feet. Descend with {descend}.";
				case TrainingStages.threeMilesAway:
					return "The runway is " + Math.Round(getPosition(Mission.landingBeacon).distance, 1) + " miles away. Keep flying toward it.";
				case TrainingStages.slowToStallWarning:
					return "Your speed is " + spd + " knots. Slow down with {throttleDown} and {brake}.";
				case TrainingStages.land:
					return "You're at " + alt + " feet, speed " + spd + " knots. Check the gear is down, then descend gently with {descend}.";
			}
			return stageText(s);
		}
	}
}
