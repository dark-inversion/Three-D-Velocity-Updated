/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Changes (2026, race tracks): Racing mode has a track menu, the main menu has the race track editor (TrackEditor.cs), and the story campaign races only on the original tracks.
* Changes (Dec 2026, forum request): the story never asks for a track; Settings has Reset.
* Changes (Dec 2026, balancing): the main menu has the combat log (CombatRecorder.show).
* GameFlow was split out of GUI.cs for the cross-platform port (2026).
* Changes (2026, forum request): Settings, Speech has "Game speech", to change recorded speech or screen reader after the first start.
* Changes (2026, training flight): training and the tutorial ask whether to fly with realistic or classic flight.
*/
using System;
using System.IO;
using System.Text;
using System.Net;
using System.Threading;
using BPCSharedComponent.ExtendedAudio;
using BPCSharedComponent.Input;
using BPCSharedComponent.Platform;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Globalization;
using System.Security.Authentication;
using System.Runtime.InteropServices;

namespace TDV
{
	/// <summary>
	/// The game's start-up, main menu and focus handling. This used to live in the WinForms window (GUI);
	/// it is separate now so that any platform's window can run it. The window starts <see cref="startGame()"/>
	/// on its own thread and reports focus changes through <see cref="windowActivated"/> and <see cref="windowDeactivated"/>.
	/// </summary>
	public static class GameFlow
	{
		private static bool wasPaused;

		/// <summary>
		/// Set by a platform with its own first start (the phone): called once the settings are read, before the game asks
		/// how it should speak.
		/// </summary>
		public static Action settingsLoaded;

		/// <summary>
		/// What the main menu says about how to use it, for a device without arrow keys or a hat switch. Null elsewhere.
		/// </summary>
		public static string menuHelp;

		/// <summary>
		/// A menu of settings that only this platform has (the phone), and its name. It comes first in Settings. Null elsewhere.
		/// </summary>
		public static Action platformSettings;
		public static string platformSettingsName;

		/// <summary>
		/// Call when the game window gets the focus.
		/// </summary>
		public static void windowActivated()
		{
			Common.gameHasFocus = true;
			if (!Common.error)
				try { SapiSpeech.disableJAWSHook(); } catch (MissingMethodException) { }
			if (!wasPaused) //We paused the game when we lost focus, it wasn't an in game event.
				Options.isPaused = false;
			wasPaused = false;
			if (Common.music != null)
				Common.restoreMusic();
			int index = 0;
			Thread thread = null;
			if (Interaction.holderAt(0) == null)
				return;
			while (index < Interaction.holderArray.Count)
			{
				if (!Interaction.holderAt(index).isEmpty())
				{
					thread = Interaction.holderAt(index).getAssociatedThread();
					if (thread != null && thread.ThreadState == ThreadState.Running)
						thread.Priority = ThreadPriority.Normal;
				}
				index++;
			}
		}

		/// <summary>
		/// Call when the game window loses the focus.
		/// </summary>
		public static void windowDeactivated()
		{
			if (Options.requestedShutdown) //so both Common.shutdown() and this handler don't try to clean
				return; //up resources simultaneously.
			Common.gameHasFocus = false;
			SapiSpeech.enableJAWSHook();
			wasPaused = Options.isPaused;
			//if this flag is not set, we won't unpause the game
			//when the game regains focus.
			//wasPaused indicates whether the game was already paused before we lost focus.
			if (!wasPaused)
				Options.isPaused = true;

			if (Common.music != null)
				Common.fadeMusic(false);
			int index = 0;
			Thread thread = null;
			if (Interaction.holderAt(0) == null)
				return;
			while (index < Interaction.holderArray.Count)
			{
				if (!Interaction.holderAt(index).isEmpty())
				{
					thread = Interaction.holderAt(index).getAssociatedThread();
					if (thread != null && thread.ThreadState == ThreadState.Running)
						thread.Priority = ThreadPriority.Lowest;
				}
				index++;
			}
		}

		/// <summary>
		/// Asks before closing the game from the main menu, whether by Exit or a stray ESCAPE (Cory's request, Dec 2026).
		/// No question if the game is closing already.
		/// </summary>
		private static bool confirmExit()
		{
			if (Options.requestedShutdown || Common.exitMenus)
				return true;
			return Common.returnSvOrSr(() => Common.sVGenerateMenu("q.wav", new String[] { "kd3.wav", "kd4.wav" }, Common.getIncDecVol()),
				() => Common.GenerateMenu("Do you really want to quit the game?", new String[] { "No", "Yes" }, Common.getIncDecVol()), Options.menuVoiceMode) == 1;
		}

		public static void startGame(bool firstTimeLoad)
		{
			if (!firstTimeLoad)
				return;

			try
			{
				Common.menuNotifier = new AutoResetEvent(false);
				Common.onlineMenuNotifier = new AutoResetEvent(false);
				// Looks for a newer release on GitHub while the settings load; offered below, before the intro music.
				Updater.BeginCheck();
				Options.readFromFile();
				DSound.setVolumeOfMusic(Common.musicVolume);
				settingsLoaded?.Invoke();

				// If they haven't selected self-voicing options yet or are using an older version with no speech delay, we need to reconfigure them.
				if (Options.menuVoiceMode == Options.VoiceModes.none || ((Options.menuVoiceMode == Options.VoiceModes.screenReader || Options.statusVoiceMode == Options.VoiceModes.screenReader) && SapiSpeech.screenReaderRate == 0f))
					setSVMode();

				if (SapiSpeech.source == SapiSpeech.SpeechSource.notSet)
					SapiSpeech.setSource(SapiSpeech.SpeechSource.auto);
				// This might throw MissingMethodException. It won't harm anything, so ignore it.
				try { SapiSpeech.disableJAWSHook(); } catch (MissingMethodException) { }


				if (Options.enabled == Options.Device.gameController)
					showDevices(true);

				KeyMap.initialize();
				register();
				// An update is offered before the intro music, and the music is skipped if there was one to offer:
				// a player who is about to update shouldn't have to sit through it, or reach for a key to stop it.
				// The check gets a few seconds; one that is still going is offered after the music or at the main menu.
				Updater.ReportFailedUpdate();
				bool offeredUpdate = Updater.OfferIfAvailable(3000);
				if (!offeredUpdate)
				{
					OggBuffer introSound = DSound.loadMenuOgg(DSound.SoundPath + "/tdvl.ogg");
					introSound.play();
					while (introSound.isPlaying() && !DXInput.isKeyHeldDown() && !DXInput.isJSButtonHeldDown() && DXInput.JSDirectionalPadIsCenter())
						Thread.Sleep(100);
					introSound.stopOgg();
				}
				DateTime now = DateTime.Now;
				Options.hour = now.Hour;
				Options.day = now.Day;
				Options.year = now.Year;
				Options.writeToFile();
				Updater.OfferIfAvailable();
				TDV.Tutorial.TutorialSession.offerAtFirstStart();
			}
			catch (Exception err)
			{
				if (err.Message.Contains("REGDB_E_CLASSNOTREG"))
					PlatformServices.Desktop.ShowMessage("You do not have the latest DirectX components installed. " +
						"You can download them from the following address:\r\n" +
						"http://www.bpcprograms.com/programs/utilities/," +
					" or directly from Microsoft at the following address: \r\nhttp://www.microsoft.com/directx.",
						"Prerequisites",
						MessageKind.error);
				else
					Common.handleError(err);
			}
		}

		public static void startGame()
		{
			if (Common.firstTimeLoad)
				startGame(true);
			while (true)
			{
				try
				{
					Interaction.unmuteAllObjects();
					if (!KeyMap.readFromFile() && Common.firstTimeLoad)
					{
						OggBuffer kError = DSound.loadMenuOgg(DSound.NSoundPath + "/kme.ogg");
						kError.play();
						while (DXInput.isKeyHeldDown())
							Thread.Sleep(10);
						while (kError.isPlaying())
						{
							if (DXInput.isKeyHeldDown())
								break;
							Thread.Sleep(10);
						} //while
						kError.stopOgg();
						kError = null;
					}

					Options.setDifficulty(Options.difficulties.easy);
					Interaction.clearData();
					if (Common.ACBMode)
					{
						OggBuffer introSound = DSound.loadMenuOgg(DSound.SoundPath + "/tdvl.ogg");
						introSound.play();
						while (introSound.isPlaying())
						{
							if (DXInput.isKeyHeldDown())
								break;
							Thread.Sleep(100);
						}
						introSound.stopOgg();
					} //if ACB mode
					mainMenu();
					if (!Options.requestedShutdown)
					{
						Common.startGame();
						if (Common.firstTimeLoad)
							Common.firstTimeLoad = false;
						Common.menuNotifier.WaitOne();
						//If the player pressed ALT+F4, requestedShutdown will be true and this wait handle will be set.
						if (Options.requestedShutdown)
							return;
					} //if not requested shutdown eg. player did not choose exit from main menu
					else
					{ //if requested shutdown
						Options.requestedShutdown = false;
						Common.shutdown();
						return; //don't loop over
					} //if shutdown
				}
				catch (Exception e)
				{
					Common.handleError(e);
				}
			} //while
		}

		private static void writeTrack()
		{
			BinaryWriter s = new BinaryWriter(new FileStream("tracks/track1.trk", FileMode.Create));
			s.Write("short run");
			s.Write((byte)2);
			s.Write((short)5);
			s.Write(3.0);
			s.Write((byte)0);

			s.Write((short)20);
			s.Write(5.0);
			s.Write((byte)0);

			s.Flush();
			s.Close();
		}

		public static void mainMenu()
		{
			// Back from a tutorial flight: put the player's own game mode back.
			TDV.Tutorial.TutorialSession.endFlight();
			// A start-up update check that wasn't finished before the first menu is offered once it is.
			Updater.OfferIfAvailable(0);
			//writeTrack();
			//If we tried to connect and the connection failed, then the main menu music will still be playing
			if (!Common.failedConnect)
			{
				Common.startMusic(DSound.SoundPath + "/ms1.ogg");
			}
			Common.failedConnect = false;

			if (Common.ACBMode)
			{
				//If we're setting up the environment for the first time,
				//let us pick the game controller.
				if (Options.enabled != Options.Device.gameController)
					showDevices();
				long time = Environment.TickCount;
				bool a = false;
				while ((Environment.TickCount - time) / 1000 < 60)
				{
					if (DXInput.isKeyHeldDown(Key.Escape))
					{
						Options.requestedShutdown = true;
						a = true;
						break;
					}
					if (DXInput.isKeyHeldDown(Key.T))
					{
						a = true;
						Options.autoPlay = false;
						Options.mode = Options.Modes.testing;
						break;
					}
					if (DXInput.isKeyHeldDown(Key.P))
					{
						a = true;
						Options.autoPlay = false;
						Options.mode = Options.Modes.deathMatch;
						break;
					}
					if (DXInput.isKeyHeldDown(Key.J))
						showDevices();
					Thread.Sleep(100);
				} //while
				if (!a)
				{
					Options.autoPlay = true;
					Options.mode = Options.Modes.deathMatch;
				} //if we didn't get a specific action to perform
			}
			else
			{ //if not ACB
			  // Built again each time round, since Settings, Speech, Game speech can switch between recorded speech and the
			  // screen reader while the menu is open (a list built for one, read by the other, crashed the game).
				Func<string[]> mainItems = () => Common.returnSvOrSr(() => new string[] { "mainmenu_1.wav", "mainmenu_7.wav", "mainmenu_2.wav", "mainmenu_3.wav", "mainmenu_5.wav", "@Tutorial and controls", "@Race track editor", "mainmenu_6.wav", "@Choose your jet", "@Combat log", "mainmenu_4.wav" },
				() => new string[] { "Start a new game", "Load a saved game", "Mode selection", "Test speakers", "Settings", "Tutorial and controls", "Race track editor", "Sound description", "Choose your jet", "Combat log", "Exit" }, Options.menuVoiceMode);
				bool exitMenu = false;
				int index = 0;
				// Back from a crash in training or the tutorial: offer to try that part again.
				if (TDV.Tutorial.TrainingCheckpoint.offerRetry())
					exitMenu = true;
				// Yes to the tutorial at first start goes straight into it.
				if (!exitMenu && TDV.Tutorial.TutorialSession.startRequested)
				{
					TDV.Tutorial.TutorialSession.startRequested = false;
					if (chooseTrainingFlight())
					{
						TDV.Tutorial.TutorialSession.beginFlight();
						exitMenu = true;
					}
				}
				// Back from a track editor test flight: the editor opens again on the same track.
				if (!exitMenu && TrackEditor.afterGame())
					exitMenu = true;
				while (!exitMenu)
				{
					string[] m1 = mainItems();
					int startedAt = index;
					index = Common.returnSvOrSr(() => Common.sVGenerateMenu(!DXInput.isJSEnabled() ? "mainmenu_i.wav" : "mainmenu_ijs.wav", m1, index, Common.getIncDecVol()), () => Common.GenerateMenu(menuHelp != null ? menuHelp : !DXInput.isJSEnabled() ? "Main Menu. Use your arrow keys to navigate the options. Press ESCAPE to back out of any menu. Pressing HOME or END will move you to the top or bottom of a menu." : DXInput.isGamepad() ? $"Main Menu. Press down or right on the D-pad to move forward, and up or left to move backward through a menu. {DXInput.getJSButtonName(0)} selects a choice, and {DXInput.getJSButtonName(1)} backs out of any menu." : "Main Menu. Press down or right on the View Finder to move forward, and up or left to move backward through a menu. The fire button will select a choice, and the switch weapons button will back out of any menu.", m1, index, Common.getIncDecVol()), Options.menuVoiceMode);
					switch (index)
					{
						case 0: //start game
							if (Options.mode == Options.Modes.none)
							{ //start flight with no mode selected
								if (!selectMode())
									break; //escaped out of mode selection
							}
							// The story picks its own simulation and track (Mission.enterMissionMode, selectTrack). After a story
							// race the mode is still racing, and this asked for a track, even before a death match.
							if (Mission.isMission)
							{
								exitMenu = true;
								break;
							}
							if (Options.mode == Options.Modes.racing)
							{
								if (TrackEditor.chooseRaceTrack())
									exitMenu = true;
							}
							if (Options.mode == Options.Modes.deathMatch)
								exitMenu = true;
							if (Options.mode == Options.Modes.mission)
								exitMenu = true;
							if (Options.mode == Options.Modes.training && chooseTrainingFlight())
								exitMenu = true;
							if (Options.mode == Options.Modes.multiplayer)
								exitMenu = true;
							break;
						case 1: //loadGame
							if (loadGameMenu())
								exitMenu = true;
							break;
						case 2:
							selectMode();
							break;
						case 3: //speaker test
							Common.playUntilKeyPress(DSound.SoundPath + "/speakertest.ogg");
							break;
						case 4: //options
							Func<string[]> settingsItems = () => Common.returnSvOrSr(() => new string[] { "mainmenu_5_1.wav", "mainmenu_5_2.wav", "mainmenu_5_3.wav", "mainmenu_5_4.wav", "@Headphone 3D audio", "@Audio devices", "@Settings profiles", "@Check for updates", "@Auto-level when you let go", "@Nose angle announcements", "@Realistic flight", "@Missile guidance for classic flight", "@Ground defenses in the final fight", "@Saved servers and logins", "@Reset" }, () => new string[] { "Map keys", "Change input device", "Change performance options", "Speech", "Headphone 3D audio", "Audio devices", "Settings profiles", "Check for updates", "Auto-level when you let go", "Nose angle announcements", "Realistic flight", "Missile guidance for classic flight", "Ground defenses in the final fight", "Saved servers and logins", "Reset" }, Options.menuVoiceMode);

							int oIndex = 0;
							while (oIndex != -1)
							{
								string[] oArray = settingsItems(); // again each time: Game speech may have changed how menus speak
								if (platformSettings != null)
								{
									string first = Common.returnSvOrSr(() => "@", () => "", Options.menuVoiceMode) + platformSettingsName;
									List<string> withPlatform = new List<string>(oArray);
									withPlatform.Insert(0, first);
									oArray = withPlatform.ToArray();
								}
								oIndex = Common.returnSvOrSr(() => Common.sVGenerateMenu(null, oArray, oIndex, Common.getIncDecVol()), () => Common.GenerateMenu(null, oArray, oIndex, Common.getIncDecVol()), Options.menuVoiceMode);
								if (platformSettings != null && oIndex == 0)
								{
									platformSettings();
									continue;
								}
								switch (platformSettings != null ? oIndex - 1 : oIndex)
								{
									case 0: //map keys
										buildKeyMapMenu();
										break;

									case 1: //switch device
										showDevices();
										break;

									case 2: //performance options
										changePerformance();
										break;

									case 3: //switch screen reader
										switchScreenReader();
										break;

									case 4:
										toggleHeadphone3D();
										break;

									case 5:
										audioDevicesMenu();
										break;

									case 6:
										settingsProfilesMenu();
										break;

									case 7:
										Updater.CheckNow();
										break;

									case 8:
										SapiSpeech.speak(Options.toggleAutoLevel(), SapiSpeech.SpeakFlag.interruptable);
										Options.writeToFile();
										break;

									case 9:
										SapiSpeech.speak(Options.toggleNoseAngle(), SapiSpeech.SpeakFlag.interruptable);
										Options.writeToFile();
										break;

									case 10:
										// Before, this could only be changed from the in-flight menu.
										SapiSpeech.speak(Options.toggleRealisticFlight(), SapiSpeech.SpeakFlag.interruptable);
										Options.writeToFile();
										break;

									case 11:
										SapiSpeech.speak(Options.toggleMissileGuidance(), SapiSpeech.SpeakFlag.interruptable);
										Options.writeToFile();
										break;

									case 12:
										SapiSpeech.speak(Options.toggleGroundFireInFinalFight(), SapiSpeech.SpeakFlag.interruptable);
										Options.writeToFile();
										break;

									case 13:
										SavedServers.settingsMenu();
										break;

									case 14:
										if (resetMenu())
										{
											// Everything was cleared: close, so the next start is a first start.
											Options.requestedShutdown = true;
											exitMenu = true;
											oIndex = -1;
										}
										break;
								}
							}
							break;
						case 5:
							if (TDV.Tutorial.TutorialSession.menu() && chooseTrainingFlight())
							{
								TDV.Tutorial.TutorialSession.beginFlight();
								exitMenu = true;
							}
							break;
						case 6:
							if (TrackEditor.editorMenu())
								exitMenu = true;
							break;
						case 7: //sound desc
							soundDescriptionMenu();
							break;
						case 8:
							JetMenu.choose();
							break;
						case 9: // the kills and damage of the last mission (Dec 2026)
							CombatRecorder.show();
							break;
						case -1: //Exit
						default: //exit
							if (!confirmExit())
							{
								if (index == -1) // ESCAPE, which isn't an option to go back to
									index = startedAt;
								break;
							}
							Options.requestedShutdown = true;
							exitMenu = true;
							break;
					}
				}
			} //if not ACB
			if (Options.mode != Options.Modes.multiplayer)
				Common.fadeMusic();
		}

		/// <summary>
		/// The Speech options: recorded speech or the screen reader (Game speech), what speaks for the screen reader,
		/// and the system voice's voice and speed.
		/// </summary>
		private static void switchScreenReader()
		{
			AudioSettings settings = AudioSettings.Current ?? AudioSettings.Load(Addendums.File.appPath);
			int index = 0;
			while (true)
			{
				// The voice and speed items are for what speaks now: Apple speech on the Mac, otherwise the system voice.
				bool engine = usesEngineVoice();
				string[] items = {
					"Game speech: " + voiceModeChoices[currentVoiceModeChoice()],
					"Speak with: " + SpeechChoices.nameOf(SapiSpeech.source),
					engine ? SpeechChoices.engineName + " voice: " + appleVoiceName(settings.AppleVoice) : "System voice: " + (settings.SpeechVoice ?? "System default"),
					(engine ? SpeechChoices.engineName + " speed: " : "System voice speed: ") + SpeechChoices.rateName(settings.SpeechRate),
					"Screen reader speed: " + SpeechChoices.screenReaderPaceName(SapiSpeech.screenReaderRate)
				};
				string[] svItems = Array.ConvertAll(items, i => "@" + i);
				string intro = engine ? "Speech options." : "Speech options. VoiceOver, NVDA and JAWS keep their own voice and speed.";
				index = Common.returnSvOrSr(() => Common.sVGenerateMenu(null, svItems, index, Common.getIncDecVol()), () => Common.GenerateMenu(intro, items, index, Common.getIncDecVol()), Options.menuVoiceMode);
				if (index == -1)
					return;
				if (index == 0)
					chooseVoiceModes();
				else if (index == 1)
					chooseSpeechSource();
				else if (index == 2)
				{
					if (engine)
						chooseAppleVoice(settings);
					else
						chooseSystemVoice(settings);
				}
				else if (index == 3)
					chooseSpeechRate(settings);
				else
					askScreenReaderPace(true);
			}
		}

		private static bool usesEngineVoice()
		{
			return SapiSpeech.usesScreenReader(SapiSpeech.source) && PlatformServices.Speech.UsesEngineVoice;
		}

		private static string appleVoiceName(string id)
		{
			if (id == null)
				return "Default";
			foreach (EngineVoice v in PlatformServices.Speech.ListEngineVoices())
			{
				if (v.Id == id)
					return v.SpokenName;
			}
			return "Default";
		}

		private static void chooseAppleVoice(AudioSettings settings)
		{
			EngineVoice[] voices = PlatformServices.Speech.ListEngineVoices();
			if (voices.Length == 0)
			{
				SapiSpeech.speak("The game couldn't get the list of voices on this computer.", SapiSpeech.SpeakFlag.interruptableButStop);
				return;
			}
			string[] items = new string[voices.Length + 1];
			items[0] = "Default";
			for (int i = 0; i < voices.Length; i++)
				items[i + 1] = voices[i].SpokenName;
			int current = settings.AppleVoice == null ? 0 : Array.FindIndex(voices, v => v.Id == settings.AppleVoice) + 1;
			int choice = spokenMenu("Choose the voice for " + SpeechChoices.engineName + ". " + SpeechChoices.moreVoicesHelp, items, current);
			if (choice == -1)
				return;
			settings.AppleVoice = choice == 0 ? null : voices[choice - 1].Id;
			applyVoiceSettings(settings);
		}

		private static void chooseSpeechSource()
		{
			SpeechChoices.Choice[] choices = SpeechChoices.forThisComputer();
			string[] names = Array.ConvertAll(choices, c => c.name);
			int current = SpeechChoices.indexOf(SapiSpeech.source);
			int choice = spokenMenu("Select a speech output source to use.", names, current);
			if (choice == -1)
				return;
			SapiSpeech.setSource(choices[choice].source);
			Options.writeToFile();
			SapiSpeech.speak(choices[choice].name, SapiSpeech.SpeakFlag.interruptableButStop);
		}

		private static void chooseSystemVoice(AudioSettings settings)
		{
			string[] voices = PlatformServices.Speech.ListVoices();
			if (voices.Length == 0)
			{
				SapiSpeech.speak("The game couldn't get the list of voices on this computer.", SapiSpeech.SpeakFlag.interruptableButStop);
				return;
			}
			string[] items = new string[voices.Length + 1];
			items[0] = "System default";
			Array.Copy(voices, 0, items, 1, voices.Length);
			int current = settings.SpeechVoice == null ? 0 : Math.Max(0, Array.IndexOf(items, settings.SpeechVoice));
			int choice = spokenMenu("Choose the voice for the system voice.", items, current);
			if (choice == -1)
				return;
			settings.SpeechVoice = choice == 0 ? null : items[choice];
			applyVoiceSettings(settings);
		}

		private static void chooseSpeechRate(AudioSettings settings)
		{
			int count = AudioSettings.MaxSpeechRate - AudioSettings.MinSpeechRate + 1;
			string[] items = new string[count];
			for (int i = 0; i < count; i++)
				items[i] = SpeechChoices.rateName(AudioSettings.MinSpeechRate + i);
			int choice = spokenMenu(usesEngineVoice() ? "Choose how fast " + SpeechChoices.engineName + " talks." : "Choose how fast the system voice talks.", items, settings.SpeechRate - AudioSettings.MinSpeechRate);
			if (choice == -1)
				return;
			settings.SpeechRate = AudioSettings.MinSpeechRate + choice;
			applyVoiceSettings(settings);
		}

		/// <summary>
		/// Saves the system voice settings, uses them from now on, and says a sample with the system voice so it can be heard.
		/// </summary>
		private static void applyVoiceSettings(AudioSettings settings)
		{
			settings.Save();
			PlatformServices.Speech.SetVoiceOptions(settings.SpeechVoice, settings.SpeechRate);
			PlatformServices.Speech.SetEngineVoice(settings.AppleVoice, settings.SpeechRate);
			SapiSpeech.purge();
			if (usesEngineVoice())
			{
				SapiSpeech.speak("This is " + SpeechChoices.engineName + ", " + appleVoiceName(settings.AppleVoice) + ", at " + SpeechChoices.rateName(settings.SpeechRate) + ".", SapiSpeech.SpeakFlag.interruptableButStop);
				return;
			}
			string sample = "This is the system voice" + (settings.SpeechVoice != null ? ", " + settings.SpeechVoice : "") + ", at " + SpeechChoices.rateName(settings.SpeechRate) + ".";
			if (SapiSpeech.usesScreenReader(SapiSpeech.source))
				sample += " The game is set to speak with your screen reader, so you'll hear this voice only if you choose the system voice under Speak with" + (OperatingSystem.IsWindows() ? ", or when no screen reader is running." : ".");
			PlatformServices.Speech.SpeakWithVoice(sample);
		}


		/// <summary>
		/// Turns the "Headphone 3D audio" (HRTF) option on or off. The sound device opens once at start-up,
		/// so the change is heard the next time the game starts.
		/// </summary>
		private static void toggleHeadphone3D()
		{
			AudioSettings settings = AudioSettings.Current ?? AudioSettings.Load(Addendums.File.appPath);
			settings.Headphone3D = !settings.Headphone3D;
			settings.Save();
			bool active = PlatformServices.Audio is BPCSharedComponent.Platform.Sdl.OpenAlBackend openAl && openAl.HrtfActive;
			string message;
			if (settings.Headphone3D == active)
				message = "Headphone 3D audio " + (active ? "on." : "off.");
			else
				message = "Headphone 3D audio will be " + (settings.Headphone3D ? "on" : "off") + " the next time you start the game.";
			if (settings.Headphone3D)
				message += " Use headphones: it gives sounds above, below, ahead and behind you their own direction.";
			SapiSpeech.speak(message, SapiSpeech.SpeakFlag.interruptable);
		}

		/// <summary>
		/// Lets the player choose the speakers or headphones the game plays through, and the microphone for voice chat.
		/// </summary>
		private static void audioDevicesMenu()
		{
			AudioSettings settings = AudioSettings.Current ?? AudioSettings.Load(Addendums.File.appPath);
			int index = 0;
			while (true)
			{
				string[] items = {
					"Speakers or headphones: " + (settings.OutputDevice ?? "System default"),
					"Microphone: " + (settings.InputDevice ?? "System default"),
					"Voice chat: " + (settings.VoiceChat ? "on. Hold backslash to talk in multiplayer." : "off"),
					"Say who is talking in voice chat: " + (settings.AnnounceTalker ? "on" : "off")
				};
				string[] svItems = Array.ConvertAll(items, i => "@" + i);
				index = Common.returnSvOrSr(() => Common.sVGenerateMenu(null, svItems, index, Common.getIncDecVol()), () => Common.GenerateMenu("Audio devices", items, index, Common.getIncDecVol()), Options.menuVoiceMode);
				if (index == -1)
					return;
				if (index == 0)
				{
					string chosen = chooseDevice(PlatformServices.Audio.GetOutputDevices(), settings.OutputDevice, "Choose the speakers or headphones to play the game through.");
					if (chosen == null)
						continue;
					settings.OutputDevice = chosen.Length == 0 ? null : chosen;
					settings.Save();
					SapiSpeech.speak((settings.OutputDevice ?? "System default") + ". This takes effect the next time you start the game.", SapiSpeech.SpeakFlag.interruptable);
				}
				else if (index == 3)
				{
					settings.AnnounceTalker = !settings.AnnounceTalker;
					settings.Save();
					SapiSpeech.speak(settings.AnnounceTalker ? "The game will say each player's call sign when they start talking." : "The game won't say who is talking.", SapiSpeech.SpeakFlag.interruptable);
				}
				else if (index == 2)
				{
					settings.VoiceChat = !settings.VoiceChat;
					settings.Save();
					SapiSpeech.speak("Voice chat " + (settings.VoiceChat ? "on. In multiplayer, hold backslash to talk. This takes effect the next time you connect to a server." : "off. This takes effect the next time you connect to a server."), SapiSpeech.SpeakFlag.interruptable);
				}
				else
				{
					string chosen = chooseDevice(BPCSharedComponent.Platform.Sdl.OpenAlDevices.Inputs(), settings.InputDevice, "Choose the microphone to use for voice chat.");
					if (chosen == null)
						continue;
					settings.InputDevice = chosen.Length == 0 ? null : chosen;
					settings.Save();
					SapiSpeech.speak((settings.InputDevice ?? "System default") + ".", SapiSpeech.SpeakFlag.interruptable);
				}
			}
		}

		/// <summary>Shows a menu read by speech in either voice mode ("@" items are spoken in self-voiced menus).</summary>
		internal static int spokenMenu(String intro, String[] items, int start)
		{
			String[] svItems = Array.ConvertAll(items, i => i.Length == 0 ? "" : "@" + i);
			if (Options.menuVoiceMode != Options.VoiceModes.screenReader && intro != null)
				SapiSpeech.speak(intro, SapiSpeech.SpeakFlag.interruptable);
			return Common.returnSvOrSr(() => Common.sVGenerateMenu(null, svItems, start, Common.getIncDecVol()), () => Common.GenerateMenu(intro, items, start, Common.getIncDecVol()), Options.menuVoiceMode);
		}

		/// <summary>
		/// Settings profiles: save the current controls (key and button maps, keyboard or game controller) under a
		/// name, and switch to a saved set in one step. See SettingsProfiles.
		/// </summary>
		private static void settingsProfilesMenu()
		{
			String data = Addendums.File.appPath;
			String intro = "Settings profiles keep your key map, your gamepad or joystick buttons, and whether you play with the keyboard or a game controller, so you can switch setups in one step.";
			int index = 0;
			while (true)
			{
				List<String> names = SettingsProfiles.list(data);
				List<String> items = new List<String> { "Save your current controls as a new profile" };
				foreach (String n in names)
					items.Add(n + (SettingsProfiles.usesGameController(data, n) ? ", game controller" : ", keyboard"));
				if (names.Count == 0 && intro != null)
					intro += " You have no profiles yet.";
				index = spokenMenu(intro, items.ToArray(), Math.Min(index, items.Count - 1));
				intro = null;
				if (index == -1)
					return;
				if (index == 0)
					saveNewProfile(data);
				else
					profileMenu(data, names[index - 1]);
			}
		}

		private static void saveNewProfile(String data)
		{
			bool controller = DXInput.isJSEnabled();
			String suggested = controller ? (DXInput.isGamepad() ? "Gamepad" : "Joystick") : "Keyboard";
			String typed = Common.mainGUI.receiveInput(suggested, false, "Profile name");
			if (String.IsNullOrWhiteSpace(typed))
			{
				SapiSpeech.speak("Canceled.", SapiSpeech.SpeakFlag.interruptable);
				return;
			}
			String name = SettingsProfiles.cleanName(typed);
			if (name == null)
			{
				SapiSpeech.speak("That name can't be used. Use letters, numbers and spaces.", SapiSpeech.SpeakFlag.interruptable);
				return;
			}
			if (SettingsProfiles.exists(data, name))
			{
				int replace = spokenMenu($"There is already a profile called {name}. Replace it with your current controls?", new String[] { "No", "Yes" }, 0);
				if (replace != 1)
					return;
			}
			try
			{
				SettingsProfiles.save(data, name, controller);
				SapiSpeech.speak($"Saved {name}, with your current {(controller ? "game controller" : "keyboard")} setup.", SapiSpeech.SpeakFlag.interruptable);
			}
			catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
			{
				SapiSpeech.speak("The profile couldn't be saved: " + e.Message, SapiSpeech.SpeakFlag.interruptable);
			}
		}

		private static void profileMenu(String data, String name)
		{
			int choice = spokenMenu(name, new String[] { "Use this profile", "Replace it with your current controls", "Delete it" }, 0);
			try
			{
				switch (choice)
				{
					case 0:
						useProfile(data, name);
						break;
					case 1:
						bool controller = DXInput.isJSEnabled();
						SettingsProfiles.save(data, name, controller);
						SapiSpeech.speak($"{name} now has your current {(controller ? "game controller" : "keyboard")} setup.", SapiSpeech.SpeakFlag.interruptable);
						break;
					case 2:
						if (spokenMenu($"Delete {name}? Your current controls stay as they are.", new String[] { "No", "Yes" }, 0) == 1)
						{
							SettingsProfiles.delete(data, name);
							SapiSpeech.speak($"Deleted {name}.", SapiSpeech.SpeakFlag.interruptable);
						}
						break;
				}
			}
			catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
			{
				SapiSpeech.speak("That didn't work: " + e.Message, SapiSpeech.SpeakFlag.interruptable);
			}
		}

		/// <summary>Puts a profile's key maps in place and switches to its keyboard or game controller.</summary>
		private static void useProfile(String data, String name)
		{
			bool controller;
			if (!SettingsProfiles.load(data, name, out controller))
			{
				SapiSpeech.speak($"{name} couldn't be found.", SapiSpeech.SpeakFlag.interruptable);
				return;
			}
			String said;
			if (controller)
			{
				if (!DXInput.isJSEnabled())
					showDevices(true); // takes a connected controller that was set up before
									   // Keep the choice even if no controller is connected now, so it is picked up the next time the game starts.
				Options.enabled = Options.Device.gameController;
				if (DXInput.isJSEnabled())
					said = $"Using {name}, with your {(DXInput.isGamepad() ? "gamepad" : "joystick")}.";
				else
					said = $"Using {name}. It is set up for a game controller, but none that was set up before is connected, so the keyboard works for now. Connect it, or choose it under Change input device.";
			}
			else
			{
				if (DXInput.isJSEnabled())
					DXInput.unacquireJoystick(true);
				Options.enabled = Options.Device.keyboard;
				said = $"Using {name}, with the keyboard.";
			}
			KeyMap.readFromFile();
			Options.writeToFile();
			SapiSpeech.speak(said, SapiSpeech.SpeakFlag.interruptable);
		}

		/// <summary>
		/// Shows "System default" and the given devices. Returns the chosen name, "" for the system default, or null if the player backed out.
		/// </summary>
		private static string chooseDevice(IList<string> devices, string current, string intro)
		{
			List<string> names = new List<string> { "System default" };
			names.AddRange(devices);
			int start = current == null ? 0 : Math.Max(0, names.IndexOf(current));
			string[] items = names.ToArray();
			string[] svItems = Array.ConvertAll(items, n => "@" + n);
			int choice = Common.returnSvOrSr(() => Common.sVGenerateMenu(null, svItems, start, Common.getIncDecVol()), () => Common.GenerateMenu(intro, items, start, Common.getIncDecVol()), Options.menuVoiceMode);
			if (choice == -1)
				return null;
			return choice == 0 ? "" : items[choice];
		}

		private static void changePerformance()
		{
			String[] options = Common.returnSvOrSr(() => new string[] { "mainmenu_5_3_1.wav", "mainmenu_5_3_2.wav", "mainmenu_5_3_3.wav" }, () => new string[] { "Yes, always", "Occasionally", "No, there is no stuttering" }, Options.menuVoiceMode);
			String intro = Common.returnSvOrSr(() => "mainmenu_5_3_i.wav", () => "Are you experiencing audio stuttering?", Options.menuVoiceMode);
			int choice = Common.returnSvOrSr(() => Common.sVGenerateMenu(intro, options, Common.getIncDecVol()), () => Common.GenerateMenu(intro, options, Common.getIncDecVol()), Options.menuVoiceMode);
			if (choice == -1)
				return;
			Options.writeToFile();
			Common.fadeMusic(true);
			Common.startMusic(DSound.SoundPath + "/ms1.ogg");
		}

		private static void buildKeyMapMenu()
		{
			bool deletedMap = false;
			int dO = 0; //keyboard by default
						//Only display the menu below if we have a joystick connected,
						//else skip it and assume keyboard mapping.
			if (DXInput.isJSEnabled())
			{
				string[] devices = Common.returnSvOrSr(() => new string[] { "mainmenu_5_1_1.wav", "mainmenu_5_1_2.wav" }, () => new string[] { "Keyboard", DXInput.isGamepad() ? "Gamepad" : "Joystick or flight simulation controller" }, Options.menuVoiceMode);
				dO = Common.returnSvOrSr(() => Common.sVGenerateMenu("mainmenu_5_1_i.wav", devices, Common.getIncDecVol()), () => Common.GenerateMenu("What device would you like to map?", devices, Common.getIncDecVol()), Options.menuVoiceMode);
				if (dO == -1)
					return;
			} //if a joystick is connected

			bool mapKeyboard = false;
			if (dO == 0)
				mapKeyboard = true;

			int index = -1;
			Key[] r = null;
			Key[] m = null;
			//modifiers will only be assigned if keyboard is used
			int[] jsKey = null;
			bool canceledCurrent = false;
			int assigned = 0;
			while (index != 0)
			{
				r = null;
				m = null;
				jsKey = null;
				string[] strKeys = new string[KeyMap.getNumberOfKeys() + 1];
				canceledCurrent = false;
				assigned = 0;
				if (mapKeyboard)
					KeyMap.getKeyStrings(Aircraft.Action.exitGame, Aircraft.Action.switchWeapon,
						Aircraft.Action.switchToWeapon1,
						Aircraft.Action.switchToWeapon2, Aircraft.Action.switchToWeapon3,
						Aircraft.Action.switchToWeapon4, Aircraft.Action.switchToWeapon5,
						Aircraft.Action.admin, Aircraft.Action.addBot, Aircraft.Action.removeBot,
						Aircraft.Action.endStrafe, Aircraft.Action.cloak, Aircraft.Action.deCloak,
						// The F keys and Tab give readouts on the keyboard; these are for controller buttons.
						Aircraft.Action.readoutButton, Aircraft.Action.readSpeed, Aircraft.Action.readAltitude, Aircraft.Action.readHeading,
						Aircraft.Action.readFuel, Aircraft.Action.readTarget, Aircraft.Action.readDamage, Aircraft.Action.readAmmunition,
						Aircraft.Action.readSector, Aircraft.Action.readClimbRate, Aircraft.Action.readNoseAngle, Aircraft.Action.readBankAngle,
						Aircraft.Action.readTurnRate, Aircraft.Action.readDistance, Aircraft.Action.readObjective, Aircraft.Action.readEngine,
						Aircraft.Action.readPlace, Aircraft.Action.readLap
					).CopyTo(strKeys, 0);
				else
					KeyMap.getKeyStrings(Aircraft.Action.throttleUp, Aircraft.Action.throttleDown, Aircraft.Action.turnLeft, Aircraft.Action.turnRight,
						Aircraft.Action.bankLeft, Aircraft.Action.bankRight,
						Aircraft.Action.ascend, Aircraft.Action.descend, Aircraft.Action.level, Aircraft.Action.levelBank, Aircraft.Action.levelNose, Aircraft.Action.togglePointOfView,
						Aircraft.Action.increaseMusicVolume, Aircraft.Action.decreaseMusicVolume, Aircraft.Action.exitGame, Aircraft.Action.switchToWeapon1, Aircraft.Action.switchToWeapon2, Aircraft.Action.switchToWeapon3, Aircraft.Action.switchToWeapon4, Aircraft.Action.switchToWeapon5, Aircraft.Action.admin, Aircraft.Action.endStrafe, Aircraft.Action.removeBot, Aircraft.Action.addBot, Aircraft.Action.cloak, Aircraft.Action.deCloak
					).CopyTo(strKeys, 0);
				// With a screen reader, also say which button each action is on, such as "fire weapon: A".
				if (!mapKeyboard && Options.menuVoiceMode == Options.VoiceModes.screenReader)
				{
					for (int i = 0; i < strKeys.Length - 1; i++)
						if (!string.IsNullOrEmpty(strKeys[i]))
							strKeys[i] += ": " + KeyMap.describeJSAssignment((Aircraft.Action)(i + 1));
				}
				strKeys[strKeys.Length - 1] = Common.returnSvOrSr(() => "kd1.wav", () => "Restore default keymap", Options.menuVoiceMode);
				index = Common.returnSvOrSr(() => Common.sVGenerateMenu("ki.wav", strKeys, (index == -1) ? 0 : (index - 1), Common.getIncDecVol()), () => Common.GenerateMenu(mapKeyboard || !DXInput.isJSEnabled() ? "Select a key. Press ESCAPE, or button 2 to save your changes." : $"Select an action to change its button. Press ESCAPE, or {DXInput.getJSButtonName(1)}, to save your changes.", strKeys, (index == -1) ? 0 : (index - 1), Common.getIncDecVol()), Options.menuVoiceMode) + 1;
				if (index > 0)
				{
					if (index < strKeys.Length)
					{
						if (mapKeyboard)
						{
							m = null;
							r = null;
							OggBuffer prompt = null;
							Common.executeSvOrSr(() =>
							{
								prompt = DSound.loadMenuOgg(DSound.NSoundPath + "/kmp1.ogg");
								prompt.play();
							}, () => SapiSpeech.speak("Press the modifier you would like to assign to this action; press ENTER for none.", SapiSpeech.SpeakFlag.interruptable), Options.menuVoiceMode);
							while (DXInput.isKeyHeldDown())
							{
								//wait till the user lets up on enter.
								PlatformServices.Desktop.ProcessEvents();
							}
							while (m == null)
							{
								if (DXInput.isKeyHeldDown(Key.Escape))
								{
									canceledCurrent = true;
									break;
								}
								m = DXInput.getKeys();
								PlatformServices.Desktop.ProcessEvents();
							}
							Common.executeSvOrSr(() =>
							{
								prompt.stopOgg();
								prompt = null;
							}, () => SapiSpeech.purge(), Options.menuVoiceMode);
							if (!canceledCurrent)
							{
								Common.executeSvOrSr(() =>
								{
									prompt = DSound.loadMenuOgg(DSound.NSoundPath + "/kmp2.ogg");
									prompt.play();
								}, () => SapiSpeech.speak("Press the key you would like to assign to this action.", SapiSpeech.SpeakFlag.interruptable), Options.menuVoiceMode);
								while (DXInput.isKeyHeldDown())
								{
									//wait till the user lets up on enter.
									PlatformServices.Desktop.ProcessEvents();
								}
								//Next, get a key
								while (r == null)
								{
									r = DXInput.getKeys();
									PlatformServices.Desktop.ProcessEvents();
								}
								Common.executeSvOrSr(() =>
								{
									prompt.stopOgg();
									prompt = null;
								}, () => SapiSpeech.purge(), Options.menuVoiceMode);
								bool noModifier = m[0] == Key.Return;
								if (noModifier)
									assigned = KeyMap.alreadyAssignedTo(r[0]);
								else
									assigned = KeyMap.alreadyAssignedTo(m[0], r[0]);
								if (KeyMap.isReserved(m[0], r[0]))
								{
									Common.executeSvOrSr(() => SelfVoice.playOrSay(DSound.NSoundPath + "/kd5.wav"), () => SapiSpeech.speak("This key combination is already reserved.", SapiSpeech.SpeakFlag.noInterrupt), Options.menuVoiceMode);
									break;
								}
								if (assigned != 0)
								{
									int overConf = 0;
									Common.executeSvOrSr(() =>
									{
										SelfVoice.playOrSay(DSound.NSoundPath + "/kp1.wav");
										// Actions with no recording (newer ones, or ones left out of this list) have no name to play;
										// playing the empty name loaded the narratives folder as a sound and crashed.
										if (strKeys[assigned - 1].EndsWith(".wav"))
											SelfVoice.playOrSay(DSound.NSoundPath + "/" + strKeys[assigned - 1]);
										overConf = Common.sVGenerateMenu("kp2.wav", new String[] { "kd3.wav", "kd4.wav" }, Common.getIncDecVol());
									}, () => overConf = Common.GenerateMenu($"This command is already assigned to {KeyMap.actionName(assigned)}. In order to assign this command, you will have to reassign the mentioned command. Do you want to continue and assign this action?", new String[] { "No", "Yes" }, Common.getIncDecVol()), Options.menuVoiceMode);
									if (overConf == 0 || overConf == -1)
										break; //loop over, doesn't want to modify assignment
								}
								if (noModifier)
									KeyMap.addKey((Aircraft.Action)index, r[0]);
								else
									KeyMap.addKey((Aircraft.Action)index, m[0], r[0]);
								if (assigned != 0)
									KeyMap.clearKeyboardAssignment((Aircraft.Action)assigned);
							} //if !canceledCurrent
						}
						else
						{
							//joystick
							OggBuffer prompt = null;
							Common.executeSvOrSr(() =>
							{
								prompt = DSound.loadMenuOgg(DSound.NSoundPath + "/kmp3.ogg");
								prompt.play();
							}, () => SapiSpeech.speak((DXInput.isGamepad() ? "Press the gamepad button" : "Press the joystick button") + " you would like to assign to this action. Press ESCAPE to cancel."), Options.menuVoiceMode);
							while (DXInput.isJSButtonHeldDown() || DXInput.isKeyHeldDown())
							{
								PlatformServices.Desktop.ProcessEvents();
							}
							while (jsKey == null)
							{
								if (DXInput.isKeyHeldDown(Key.Escape))
								{
									canceledCurrent = true;
									break;
								}
								jsKey = DXInput.getJSKeys();
								PlatformServices.Desktop.ProcessEvents();
							}
							Common.executeSvOrSr(() =>
							{
								prompt.stopOgg();
								prompt = null;
							}, () => SapiSpeech.purge(), Options.menuVoiceMode);
							if (!canceledCurrent)
							{
								int button = jsKey[0];
								Aircraft.Action chosen = (Aircraft.Action)index;
								// A button does one job in each layer (its usual job, and its readout while the readout button
								// is held): take it off the action it was on before in that layer.
								int previous = KeyMap.jsButtonAssignedTo(button, KeyMap.inReadoutLayer(chosen));
								if (previous != 0 && previous != index)
									KeyMap.clearJSAssignment((Aircraft.Action)previous);
								if (chosen == Aircraft.Action.readoutButton)
								{
									// The button held for readouts can't also be a readout.
									int readout = KeyMap.jsButtonAssignedTo(button, true);
									if (readout != 0)
										KeyMap.clearJSAssignment((Aircraft.Action)readout);
								}
								KeyMap.addKey(chosen, button);
								if (Options.menuVoiceMode == Options.VoiceModes.screenReader)
								{
									string said = DXInput.getJSButtonName(button) + " assigned.";
									if (previous != 0 && previous != index)
										said += $" It was on {KeyMap.actionName(previous)}, which is now not assigned.";
									SapiSpeech.speak(said, SapiSpeech.SpeakFlag.noInterrupt);
								}
								while (DXInput.isJSButtonHeldDown())
									PlatformServices.Desktop.ProcessEvents();
							}
						} //joystick
					} //if index < .length
					else
					{ //if we want to delete keymap
						int yesNo = Common.returnSvOrSr(() => Common.sVGenerateMenu("kd2.wav", new String[] { "kd3.wav", "kd4.wav" }, Common.getIncDecVol()), () => Common.GenerateMenu("Selecting Yes will restore the keymap for the currently selected device back to default. Are you sure you wish to do this?", new String[] { "No", "Yes" }, Common.getIncDecVol()), Options.menuVoiceMode);
						if (yesNo == 1)
						{
							KeyMap.deleteKeymap((mapKeyboard) ? KeyMap.Device.keyboard : KeyMap.Device.joystick);
							index = 0; //exit keymap
							deletedMap = true;
						} //if answered YES to delete keymap
					} //if want to delte keymap
				} //index>=0
			}

			//Since the parent loop has been broken, the user has pressed escape.
			//We need to save the new keymap data to a file now so that it will be restored when the game loads
			if (!deletedMap)
				KeyMap.saveToFile();
		}

		public static void selectTrack()
		{
			// The story campaign races on the original tracks only, so new and home-made tracks don't change its difficulty.
			string[] tracks = TrackLibrary.classicTracks();
			string[] trackNames = new string[tracks.Length];
			int i = 0;
			for (i = 0; i <= tracks.Length - 1; i++)
			{
				trackNames[i] = Area.getName(Common.trackDirectory + '/' + Path.GetFileName(tracks[i]));
				////getFiles() returns tracks\filename,
				////and we want only file name. So splitting the return value is necessary.
			}
			short trackIndex = 0;
			//if (Mission.isMission) {
			trackIndex = (short)Common.getRandom(trackNames.Length - 1);
			//}
			/*else {
			 trackIndex = Common.GenerateMenu("Select a track", trackNames);
			}
			 * */
			if (trackIndex > -1)
			{
				Options.currentTrack = Path.GetFileName(tracks[trackIndex]);
				////remove the leading relative directory name from the track filename
			}
		}

		private static void showDevices(bool silentMode)
		{
			IReadOnlyList<GameControllerInfo> controllers = DXInput.getGameControllers(); //all game controllers
			if (controllers.Count == 0 && silentMode)
				return;

			if (silentMode)
			{
				//Starting up with a controller chosen before: use the first one that was set up before.
				foreach (GameControllerInfo c in controllers)
				{
					if (configureJS(c.Id, true))
					{
						KeyMap.readFromFile();
						return;
					}
				}
				return;
			}

			//The keyboard has no entry of its own: choosing it just releases the joystick.
			//With self-voiced menus there is one recorded name for a controller, so only the first is offered;
			//with a screen reader every controller is listed by name.
			bool screenReader = Options.menuVoiceMode == Options.VoiceModes.screenReader;
			int shown = controllers.Count == 0 ? 0 : (screenReader ? controllers.Count : 1);
			GameControllerInfo[] devList = new GameControllerInfo[1 + shown];
			string[] devListSTR = new string[1 + shown];
			devListSTR[0] = Common.returnSvOrSr(() => "mainmenu_5_1_1.wav", () => "Keyboard", Options.menuVoiceMode);
			for (int i = 0; i < shown; i++)
			{
				GameControllerInfo c = controllers[i];
				devList[i + 1] = c;
				devListSTR[i + 1] = Common.returnSvOrSr(() => "mainmenu_5_1_2.wav", () => (c.IsGamepad ? "Gamepad: " : "Joystick: ") + c.Name, Options.menuVoiceMode);
			}
			int mindex = Common.returnSvOrSr(() => Common.sVGenerateMenu(null, devListSTR, Common.getIncDecVol()), () => Common.GenerateMenu(null, devListSTR, Common.getIncDecVol()), Options.menuVoiceMode);
			if (mindex == -1)
				return;
			if (mindex > 0)
			{
				//chose joystick
				//so config it
				bool success = configureJS(devList[mindex].Id, silentMode);
				KeyMap.readFromFile();
				Options.enabled = Options.Device.gameController;
				if (success)
					SelfVoice.playOrSay(DSound.NSoundPath + "/gce.wav");
			}
			else
			{
				DXInput.unacquireJoystick(true);
				KeyMap.readFromFile();
				Options.enabled = Options.Device.keyboard;
			} //if chose keyboard
			Options.writeToFile();
		}

		private static void showDevices()
		{
			showDevices(false);
		}

		private static bool configureJS(Guid guid, bool silentMode)
		{
			//Don't acquire joystick in case we find out
			//that it was never configged below.
			//silentMode means that the device was configged but this is the first time loading the game
			//so we'll automatically enable the joystick
			if (!silentMode)
			{
				DXInput.ForceFeedbackStatus status = DXInput.DInputInit(Common.guiHandle, guid);
				if (status == DXInput.ForceFeedbackStatus.couldNotInitialize)
				{
					Common.playUntilKeyPress(DSound.SoundPath + "/ffbd.ogg");
				}
			}

			if (!File.Exists(Addendums.File.appPath
						 + "/dev_" + guid.ToString() + ".tdv"))
			{
				if (silentMode)
					return false;
				DXInput.JSXCenter = DXInput.JSState.X;
				DXInput.JSYCenter = DXInput.JSState.Y;
				DXInput.JSZCenter = DXInput.JSState.Z;
				DXInput.JSRZCenter = DXInput.JSState.RotationZ;
				BinaryWriter s = new BinaryWriter(
								new FileStream(Addendums.File.appPath
								+ "/dev_" + guid.ToString() + ".tdv",
								FileMode.Create));
				s.Write(DXInput.JSXCenter);
				s.Write(DXInput.JSYCenter);
				s.Write(DXInput.JSZCenter);
				s.Write(DXInput.JSRZCenter);
				s.Close();
			}
			else
			{
				BinaryReader s = new BinaryReader(new FileStream(Addendums.File.appPath
								+ "/dev_" + guid.ToString() + ".tdv", FileMode.Open));
				DXInput.JSXCenter = s.ReadInt32();
				DXInput.JSYCenter = s.ReadInt32();
				DXInput.JSZCenter = s.ReadInt32();
				DXInput.JSRZCenter = s.ReadInt32();
				s.Close();
				//If we're in silent mode the joystick object wasn't created yet,
				//since we told it not to unless we're sure it's been configged before.
				if (silentMode)
				{
					DXInput.ForceFeedbackStatus status = DXInput.DInputInit(Common.guiHandle, guid);
					if (status == DXInput.ForceFeedbackStatus.couldNotInitialize)
					{
						Common.playUntilKeyPress(DSound.SoundPath + "/ffbd.ogg");
					}
				}
			}
			return true;
		}

		private static void register()
		{
			if (Common.isValidLicense())
			{
				Options.isDemo = false;
				return;
			}
			if (Common.isRegistered())
			{
				if (!Common.isValidLicense())
					Common.playUntilKeyPress(DSound.NSoundPath + "/reg2.ogg");
			}
			else
			{ //if not license at all
				if (!Common.ACBMode)
					Common.playUntilKeyPress(DSound.NSoundPath + "/reg1.ogg");
			}
		}

		/// <summary>
		/// Asks how training or the tutorial should fly: with realistic flight, as the rest of the game does, or with
		/// the classic handling the training was first made for. The player's "Realistic flight" setting is picked to
		/// start with. Returns false if the player pressed Escape.
		/// </summary>
		private static bool chooseTrainingFlight()
		{
			const string question = "How should your jet fly in training?";
			string realistic = "Realistic flight, like the rest of the game: speed builds and bleeds off like a real jet, it can stall, and a split-S costs thousands of feet";
			string classic = "Classic flight, the simpler original handling the training was first made for";
			// Neither choice has a recording, so both voice modes speak this menu.
			string[] items = { realistic, classic };
			int index = Common.GenerateMenu(question, items, Options.realisticFlight ? 0 : 1);
			if (index == -1)
				return false;
			Options.trainingRealisticFlight = index == 0;
			return true;
		}

		private static bool selectMode(bool resetMode)
		{
			if (resetMode)
			{
				Options.mode = Options.Modes.none;
				Options.autoPlay = false;
				Options.isPlayingOnline = false;
			}
			Options.practiceRange = false;
			Options.strikeMission = false;
			// "@" items have no recording, so self-voiced menus read them with speech.
			string[] modeOptions = Common.returnSvOrSr(() => new string[]{ "mainmenu_2_1.wav",
				"mainmenu_2_2.wav",
				(Options.mode != Options.Modes.autoPlay) ? "mainmenu_2_3.wav" : "",
				(Options.mode != Options.Modes.autoPlay) ? "mainmenu_2_4.wav" : "",
				(Options.mode != Options.Modes.autoPlay) ? "mainmenu_2_5.wav" : "",
				(Options.mode != Options.Modes.autoPlay) ? "mainmenu_2_6.wav" : "",
				(Options.mode != Options.Modes.autoPlay) ? "@Practice range: slow targets that don't fire back" : "",
				(Options.mode != Options.Modes.autoPlay) ? "@Strike missions: short missions against ground targets" : ""
			}, () => new string[] {"Racing mode", "Death match mode",
				(Options.mode != Options.Modes.autoPlay) ? "Training mode" : "",
				(Options.mode != Options.Modes.autoPlay) ? "Mission mode" : "",
				(Options.mode != Options.Modes.autoPlay) ? "Autoplay mode" : "",
				// Autoplay watches computer jets race or fight offline, so it has no online game to offer.
				(Options.mode != Options.Modes.autoPlay) ? "Multiplayer mode" : "",
				(Options.mode != Options.Modes.autoPlay) ? "Practice range: slow targets that don't fire back" : "",
				(Options.mode != Options.Modes.autoPlay) ? "Strike missions: short missions against ground targets" : ""
			}, Options.menuVoiceMode);
			int modeIndex = Common.returnSvOrSr(() => Common.sVGenerateMenu("", modeOptions, Common.getIncDecVol()), () => Common.GenerateMenu("", modeOptions, Common.getIncDecVol()), Options.menuVoiceMode);
			if (modeIndex == -1)
				return false;
			if (modeIndex == PracticeRangeMenuIndex)
			{
				// An offline death match against slow targets; see PracticeRange.
				Options.mode = Options.Modes.deathMatch;
				Options.practiceRange = true;
				Options.autoPlay = false;
				Options.isPlayingOnline = false;
				Mission.isMission = false;
				return true;
			}
			if (modeIndex == StrikeMissionMenuIndex)
			{
				// An offline death match against a mission file's objects; see StrikeMission.
				StrikeMissionSpec m = chooseStrikeMission();
				if (m == null)
					return selectMode(resetMode);
				StrikeMission.current = m;
				Options.mode = Options.Modes.deathMatch;
				Options.strikeMission = true;
				Options.autoPlay = false;
				Options.isPlayingOnline = false;
				Mission.isMission = false;
				return true;
			}
			Options.mode = (Options.Modes)(modeIndex + 1);
			if (Options.mode == Options.Modes.mission)
				Mission.isMission = true;
			else
				Mission.isMission = false;
			//reset in case coming out of mission mode
			if (Options.mode == Options.Modes.multiplayer)
				Options.isPlayingOnline = true;
			else
				Options.isPlayingOnline = false;
			if (Options.mode == Options.Modes.autoPlay)
			{ //player selected autoplay, so next they need to select racing or dm to autoplay
				if (!selectMode(false))
				{
					Options.mode = Options.Modes.none;
					return false;
				}
				else
				{ //selected an autoplay mode
					Options.autoPlay = true;
					return true;
				} //if selected *an* autoplay mode
			} //if selected Modes.autoplay
			return true;
		}

		/// <summary>Where "Practice range" is in the Mode selection menu.</summary>
		private const int PracticeRangeMenuIndex = 6;

		/// <summary>Where "Strike missions" is in the Mode selection menu.</summary>
		private const int StrikeMissionMenuIndex = 7;

		/// <summary>
		/// Lists the strike missions, the game's own first (easiest first), then the player's own and shared ones.
		/// Returns the one picked, or null if the player backed out.
		/// </summary>
		private static StrikeMissionSpec chooseStrikeMission()
		{
			int pos = 0;
			bool returning = false; // from the enemy skill menu: no need to hear the introduction again
			while (true)
			{
				List<StrikeMissionSpec> missions = StrikeMission.builtIn();
				int ownStart = missions.Count;
				List<String> problems = new List<String>();
				missions.AddRange(StrikeMission.userMissions(problems));
				List<String> items = new List<String>();
				for (int i = 0; i < missions.Count; i++)
				{
					StrikeMissionSpec m = missions[i];
					items.Add(m.name + ", " + StrikeEditorPresets.difficultyName(m.difficulty) + (i >= ownStart ? ", your mission" : "")
						+ (Options.enemySkill == null && m.enemySkill != StrikeMissionSpec.Skill.normal ? ", enemy skill " + m.enemySkill : "")
						+ ". " + StrikeRules.goalText(m));
				}
				int skillItem = items.Count;
				items.Add("Enemy skill: " + (Options.enemySkill == null ? "as each mission says, usually normal" : Options.enemySkill + " in every mission"));
				int editorItem = items.Count;
				items.Add(PhoneEditing.on ? "Mission editor: make, change, delete, share or open missions" : "Mission editor: make, change or delete missions");
				int folderItem = items.Count;
				if (!PhoneEditing.on)
					items.Add("Where to put mission files");
				String intro = "Strike missions. Choose a mission, or " + (PhoneEditing.on ? "use the back gesture" : "press Escape") + " to go back.";
				if (problems.Count > 0)
					intro += " " + problems.Count + (problems.Count == 1 ? " mission file couldn't be read: " : " mission files couldn't be read: ")
						+ String.Join(" ", problems);
				int choice = Common.GenerateMenu(returning ? "" : intro, items.ToArray(), pos);
				pos = 0;
				returning = false;
				if (choice < 0)
					return null;
				if (choice < skillItem)
					return missions[choice];
				if (choice == skillItem)
				{
					chooseEnemySkill();
					pos = skillItem;
					returning = true;
					continue;
				}
				if (choice == editorItem)
				{
					StrikeMissionSpec made = StrikeMissionEditor.run();
					if (made != null)
						return made;
					continue;
				}
				try
				{
					System.IO.Directory.CreateDirectory(StrikeMission.userFolder);
				}
				catch (Exception)
				{
				}
				SapiSpeech.speak("Mission files end in " + StrikeMissionSpec.Extension + ". Put them in " + StrikeMission.userFolder
					+ ", and they'll be listed here. To share one, send someone the file.", SapiSpeech.SpeakFlag.interruptable);
			}
		}

		/// <summary>Sets how good the enemies are in every strike mission flown offline, or leaves it to each mission.</summary>
		private static void chooseEnemySkill()
		{
			List<String> items = new List<String> { "As each mission says. The missions that come with the game are normal" };
			items.AddRange(StrikeEditorPresets.SkillChoices);
			int c = Common.GenerateMenu("How good should enemy ground targets and ships be? Choppers and fighters go by the pilots each mission gives them. This is for every strike mission you fly offline. In a co-op strike, the host chooses.",
				items.ToArray(), Options.enemySkill == null ? 0 : (int)Options.enemySkill + 1);
			if (c < 0)
				return;
			Options.enemySkill = c == 0 ? null : (StrikeMissionSpec.Skill)(c - 1);
			Options.writeToFile();
		}

		private static bool selectMode()
		{
			return selectMode(true);
		}

		public static ArrayList getJSGuid()
		{
			ArrayList d = new ArrayList();
			//Check to see if we have any controlers attached.
			foreach (GameControllerInfo t in DXInput.getGameControllers())
				d.Add(t.Id);
			if (d.Count == 0)
				return null;
			else
				return d;
		}

		private static void soundDescriptionMenu()
		{
			String[] s = {"alarm5.wav","alarm7.wav",
								 "alarm2.wav", "alarm3.wav",
								 "alarm1.wav", "alarm4.wav",
								 "alarm6.wav", "ca1-1.wav",
								 "m2.wav", "bsg2.wav", "cr2.wav",
							 "alarm8.wav", "rad2.wav", "alarm10.wav",
							 "alarm9.wav"};

			String[] choices = null;
			String intro = null;
			int choice = 0;
			Common.executeSvOrSr(() =>
			{
				choices = new string[15];
				for (int i = 0; i < choices.Length; i++)
					choices[i] = "s" + (i + 1) + ".wav";
				intro = (!DXInput.isJSEnabled()) ? "mainmenu_6_i.wav" : "mainmenu_6_ij.wav";
			}, () =>
			{
				choices = new string[] {"Target solution",
					"Solid lock tone",
					"Within vertical range of target",
					"Turn signal",
					"Altitude too low or too high",
					"Stall warning",
					"Stalling",
					"Enemy has tagged you",
					"Semi-radar-guided missile",
					"Projectile",
					"Active-radar-guided missile",
					"Enemy has partial or full lock on you",
					"Player canceled lock",
					"Fuel warning",
					"Rogue warning"
				};
				intro = (!DXInput.isJSEnabled()) ? "Press ENTER on a sound to hear it" : "Press the fire button on a sound to hear it";
			}, Options.menuVoiceMode);
			ExtendedAudioBuffer clip = null;
			do
			{
				choice = Common.returnSvOrSr(() => Common.sVGenerateMenu(intro, choices, choice, Common.getIncDecVol()), () => Common.GenerateMenu(intro, choices, choice, Common.getIncDecVol()), Options.menuVoiceMode);
				intro = null;
				if (choice != -1)
				{
					clip = DSound.LoadSound(DSound.SoundPath + "/" + s[choice]);
					DSound.PlaySound(clip, true, false);
					while (DXInput.isKeyHeldDown() || DXInput.isJSButtonHeldDown())
						Thread.Sleep(50);
					while (DSound.isPlaying(clip))
					{
						if (DXInput.isKeyHeldDown() || DXInput.isJSButtonHeldDown())
							break;
						Thread.Sleep(50);
					}
				} //if choice != -1
				DSound.unloadSound(ref clip);
			} while (choice != -1);
		}

		/// <summary>
		/// Settings, Reset: starts the story over, or clears everything the game keeps on this computer.
		/// Returns true after a full reset, when the game has to close.
		/// </summary>
		private static bool resetMenu()
		{
			int choice = Common.GenerateMenu("Reset", new String[] {
				"Reset story progress: start again from the first race, and keep everything else",
				"Full reset: clear your settings, controls, story progress and saved games"
			}, Common.getIncDecVol());
			if (choice == 0)
				resetStory();
			return choice == 1 && fullReset();
		}

		private static void resetStory()
		{
			if (!confirmed("Reset your story progress? Your race and death match simulation scores will be cleared, and the story will start again from the first race. "
				+ "Your saved games, settings, unlocked jets and online accounts are kept.", "Yes, start the story over"))
				return;
			try
			{
				Mission.resetStory();
				SapiSpeech.speak("Story progress reset. Mission mode starts from the first race.", SapiSpeech.SpeakFlag.interruptable);
			}
			catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
			{
				SapiSpeech.speak("Your story progress couldn't be reset: " + e.Message, SapiSpeech.SpeakFlag.interruptable);
			}
		}

		private static bool fullReset()
		{
			if (!confirmed("Warning: a full reset clears everything the game keeps on this computer: your settings, key maps, controller setup and profiles, "
				+ "story progress, all your saved games, unlocked jets, tutorial progress, muted players, and saved servers with their passwords. "
				+ "Make sure you know your online passwords first, because the game won't remember them. "
				+ "Your online accounts and stats, and tracks and missions you made, are kept.", "Yes, clear everything"))
				return false;
			if (!confirmed("Are you sure? This can't be undone, and the game will close.", "Yes, clear everything and close the game"))
				return false;
			try
			{
				SavedServers.forgetAll();
				foreach (String left in GameReset.start(Addendums.File.appPath))
					System.Diagnostics.Trace.WriteLine("Full reset: the next start will delete " + left);
			}
			catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
			{
				SapiSpeech.speak("The reset didn't finish: " + e.Message, SapiSpeech.SpeakFlag.interruptable);
				return false;
			}
			Common.GenerateMenu("Everything is cleared. Start the game again to set it up from the beginning.", new String[] { "Close the game" });
			return true;
		}

		/// <summary>Asks a yes or no question, starting on No. Neither has a recording, so both voice modes speak it.</summary>
		private static bool confirmed(String question, String yes)
		{
			return Common.GenerateMenu(question, new String[] { "No", yes }, 0) == 1;
		}

		private static bool loadGameMenu()
		{
			String[] ops = Common.returnSvOrSr(() => new String[] { "l_1.wav", "l_2.wav", "l_3.wav" }, () => new string[] { "1", "2", "3" }, Options.menuVoiceMode);
			int slot = Common.returnSvOrSr(() => Common.sVGenerateMenu("mainmenu_7_i.wav", ops, Common.getIncDecVol()), () => Common.GenerateMenu("Select a slot from which to load", ops, Common.getIncDecVol()), Options.menuVoiceMode) + 1;
			if (slot == 0)
				return false;
			Options.loadedFromMainMenu = true; //so loadGame knows we're loading from the main screen.
			Options.Modes oldMode = Options.mode;
			bool oldIsPlayingOnline = Options.isPlayingOnline;
			Options.isPlayingOnline = false;
			Options.mode = Options.Modes.mission; //Some loading code like weapons needs this to be set.
			if (Common.loadGame(slot))
			{
				Mission.isMission = true;
				return true;
			}
			SelfVoice.playOrSay(DSound.NSoundPath + "/ldne.wav");
			Options.loadedFromMainMenu = false;
			Options.mode = oldMode;
			Options.isPlayingOnline = oldIsPlayingOnline;
			return false;
		}

		/// <summary>The four answers to "How should the game speak?", in menu order.</summary>
		private static readonly string[] voiceModeChoices = {
			"Screen-reader for everything",
			"Recorded speech for everything",
			"Screen-reader for menus, recorded speech for status messages",
			"Recorded speech for menus, screen-reader for status messages" };

		/// <summary>Which of <see cref="voiceModeChoices"/> is in use now.</summary>
		private static int currentVoiceModeChoice()
		{
			bool menusSr = Options.menuVoiceMode == Options.VoiceModes.screenReader;
			bool statusSr = Options.statusVoiceMode == Options.VoiceModes.screenReader;
			if (menusSr && statusSr)
				return 0;
			if (!menusSr && !statusSr)
				return 1;
			return menusSr ? 2 : 3;
		}

		private static void setSVMode()
		{
			// One question instead of two near-identical ones (menus, then status messages),
			// which players heard as the same prompt being asked twice.
			int choice = -1;
			while (choice < 0)
				choice = Common.GenerateMenu("How should the game speak? Status messages are in-game announcements such as fuel readouts and speed. You can change this later in Settings, Speech.", voiceModeChoices);
			applyVoiceModeChoice(choice, true);
		}

		/// <summary>
		/// Uses an answer to "How should the game speak?" and saves it. If the screen reader is used now and the game
		/// doesn't know how fast it talks, asks that too (it must at first start; from Settings it may be left).
		/// </summary>
		private static void applyVoiceModeChoice(int choice, bool firstStart)
		{
			Options.menuVoiceMode = (choice == 0 || choice == 2) ? Options.VoiceModes.screenReader : Options.VoiceModes.selfVoice;
			Options.statusVoiceMode = (choice == 0 || choice == 3) ? Options.VoiceModes.screenReader : Options.VoiceModes.selfVoice;
			if (Options.menuVoiceMode == Options.VoiceModes.screenReader || Options.statusVoiceMode == Options.VoiceModes.screenReader)
			{
				if (firstStart)
				{
					// Next, switch to the user's screen reader and ask how fast it talks. This used to be a long timed sentence
					// that everyone had to sit through; now it's one quick question, and the timed test is in Speech options.
					SapiSpeech.setSource(SapiSpeech.SpeechSource.auto);
					int pace = -1;
					while (pace < 0)
						pace = askScreenReaderPace(false);
				}
				else if (SapiSpeech.screenReaderRate == 0f)
					askScreenReaderPace(false);
			}
			Options.writeToFile();
		}

		/// <summary>
		/// Settings, Speech, Game speech: asks "How should the game speak?" again, with the current answer selected.
		/// </summary>
		private static void chooseVoiceModes()
		{
			int choice = Common.returnSvOrSr(
				() => Common.sVGenerateMenu(null, Array.ConvertAll(voiceModeChoices, c => "@" + c), currentVoiceModeChoice()),
				() => Common.GenerateMenu("How should the game speak? Status messages are in-game announcements such as fuel readouts and speed.", voiceModeChoices, currentVoiceModeChoice()),
				Options.menuVoiceMode);
			if (choice < 0)
				return;
			applyVoiceModeChoice(choice, false);
			SapiSpeech.speak(voiceModeChoices[choice], SapiSpeech.SpeakFlag.interruptableButStop);
		}

		/// <summary>
		/// Asks how fast the screen reader talks and saves the answer, so the game knows how long to wait before speaking
		/// again. With a test offered, the last item times the player's screen reader reading a sentence instead.
		/// Returns the item chosen, or -1 if the menu was left.
		/// </summary>
		private static int askScreenReaderPace(bool offerTest)
		{
			string[] items = new string[SpeechChoices.ScreenReaderPaceNames.Length + (offerTest ? 1 : 0)];
			Array.Copy(SpeechChoices.ScreenReaderPaceNames, items, SpeechChoices.ScreenReaderPaceNames.Length);
			if (offerTest)
				items[items.Length - 1] = "Measure it: time my screen reader reading a sentence";
			int current = SapiSpeech.screenReaderRate > 0f ? SpeechChoices.nearestScreenReaderPace(SapiSpeech.screenReaderRate) : 1;
			int choice = Common.GenerateMenu("How fast does your screen reader talk? The game waits about that long for your screen reader before it speaks again, so pick a slower setting if speech gets cut off, or a faster one if the game is slow to go on. You can change this later in Settings, Speech.", items, current);
			if (choice < 0)
				return -1;
			if (choice < SpeechChoices.ScreenReaderPaceMs.Length)
				SapiSpeech.screenReaderRate = SpeechChoices.ScreenReaderPaceMs[choice];
			else
				measureScreenReaderPace();
			Options.writeToFile();
			return choice;
		}

		/// <summary>Times the screen reader reading a sentence, from showing it to the player pressing ENTER.</summary>
		private static void measureScreenReaderPace()
		{
			Common.GenerateMenu("You'll hear a sentence on the next screen. Press ENTER as soon as your screen reader finishes speaking it.", new string[] { "Ok" });
			System.Diagnostics.Stopwatch w = System.Diagnostics.Stopwatch.StartNew();
			String testString = "This sentence is here only to time your screen reader, so the game knows how long to wait before it speaks again, and nothing you hear later gets cut off half way through.";
			float wordCount = testString.Split().Length;
			Common.GenerateMenu(testString, new string[] { "Ok" });
			SapiSpeech.screenReaderRate = w.ElapsedMilliseconds / wordCount;
		}
	}
}
