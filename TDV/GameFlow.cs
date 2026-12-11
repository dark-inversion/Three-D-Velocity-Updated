/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* GameFlow was split out of GUI.cs for the cross-platform port (2026).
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
			while (index < Interaction.holderArray.Count) {
				if (!Interaction.holderAt(index).isEmpty()) {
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
			while (index < Interaction.holderArray.Count) {
				if (!Interaction.holderAt(index).isEmpty()) {
					thread = Interaction.holderAt(index).getAssociatedThread();
					if (thread != null && thread.ThreadState == ThreadState.Running)
						thread.Priority = ThreadPriority.Lowest;
				}
				index++;
			}
		}

		public static void startGame(bool firstTimeLoad)
		{
			if (!firstTimeLoad)
				return;

			try {
				Common.menuNotifier = new AutoResetEvent(false);
				Common.onlineMenuNotifier = new AutoResetEvent(false);
				// Looks for a newer release on GitHub while the intro plays; offered below, before the main menu.
				Updater.BeginCheck();
				Options.readFromFile();
				DSound.setVolumeOfMusic(Common.musicVolume);

				// If they haven't selected self-voicing options yet or are using an older version with no speech delay, we need to reconfigure them.
				if (Options.menuVoiceMode == Options.VoiceModes.none || ((Options.menuVoiceMode == Options.VoiceModes.screenReader || Options.statusVoiceMode == Options.VoiceModes.screenReader) && SapiSpeech.screenReaderRate == 0f))
					setSVMode();

				if (SapiSpeech.source == SapiSpeech.SpeechSource.notSet)
					SapiSpeech.setSource(SapiSpeech.SpeechSource.auto);
				// This might throw MissingMethodException. It won't harm anything, so ignore it.
				try {SapiSpeech.disableJAWSHook();} catch(MissingMethodException) {}


				if (Options.enabled == Options.Device.gameController)
					showDevices(true);

				KeyMap.initialize();
				register();
				OggBuffer introSound = null;

				introSound = DSound.loadOgg(DSound.SoundPath + "/tdvl.ogg");
				introSound.play();
				while (introSound.isPlaying() && !DXInput.isKeyHeldDown() && !DXInput.isJSButtonHeldDown() && DXInput.JSDirectionalPadIsCenter())
					Thread.Sleep(100);
				introSound.stopOgg();
				DateTime now = DateTime.Now;
				Options.hour = now.Hour;
				Options.day = now.Day;
				Options.year = now.Year;
				Options.writeToFile();
				Updater.OfferIfAvailable();
			}
			catch (Exception err) {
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
			while (true) {
				try {
					Interaction.unmuteAllObjects();
					if (!KeyMap.readFromFile() && Common.firstTimeLoad) {
						OggBuffer kError = DSound.loadOgg(DSound.NSoundPath + "/kme.ogg");
						kError.play();
						while (DXInput.isKeyHeldDown())
							Thread.Sleep(10);
						while (kError.isPlaying()) {
							if (DXInput.isKeyHeldDown())
								break;
							Thread.Sleep(10);
						} //while
						kError.stopOgg();
						kError = null;
					}

					Options.setDifficulty(Options.difficulties.easy);
					Interaction.clearData();
					if (Common.ACBMode) {
						OggBuffer introSound = DSound.loadOgg(DSound.SoundPath + "/tdvl.ogg");
						introSound.play();
						while (introSound.isPlaying()) {
							if (DXInput.isKeyHeldDown())
								break;
							Thread.Sleep(100);
						}
						introSound.stopOgg();
					} //if ACB mode
					mainMenu();
					if (!Options.requestedShutdown) {
						Common.startGame();
						if (Common.firstTimeLoad)
							Common.firstTimeLoad = false;
						Common.menuNotifier.WaitOne();
						//If the player pressed ALT+F4, requestedShutdown will be true and this wait handle will be set.
						if (Options.requestedShutdown)
							return;
					} //if not requested shutdown eg. player did not choose exit from main menu
					else { //if requested shutdown
						Options.requestedShutdown = false;
						Common.shutdown();
						return; //don't loop over
					} //if shutdown
				}
				catch (Exception e) {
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
			//writeTrack();
			//If we tried to connect and the connection failed, then the main menu music will still be playing
			if (!Common.failedConnect) {
				Common.startMusic(DSound.SoundPath + "/ms1.ogg");
			}
			Common.failedConnect = false;

			if (Common.ACBMode) {
				//If we're setting up the environment for the first time,
				//let us pick the game controller.
				if (Options.enabled != Options.Device.gameController)
					showDevices();
				long time = Environment.TickCount;
				bool a = false;
				while ((Environment.TickCount - time) / 1000 < 60) {
					if (DXInput.isKeyHeldDown(Key.Escape)) {
						Options.requestedShutdown = true;
						a = true;
						break;
					}
					if (DXInput.isKeyHeldDown(Key.T)) {
						a = true;
						Options.autoPlay = false;
						Options.mode = Options.Modes.testing;
						break;
					}
					if (DXInput.isKeyHeldDown(Key.P)) {
						a = true;
						Options.autoPlay = false;
						Options.mode = Options.Modes.deathMatch;
						break;
					}
					if (DXInput.isKeyHeldDown(Key.J))
						showDevices();
					Thread.Sleep(100);
				} //while
				if (!a) {
					Options.autoPlay = true;
					Options.mode = Options.Modes.deathMatch;
				} //if we didn't get a specific action to perform
			} else { //if not ACB
				string[] m1 = Common.returnSvOrSr(() => new string[] { "mainmenu_1.wav", "mainmenu_7.wav", "mainmenu_2.wav", "mainmenu_3.wav", "mainmenu_5.wav", "mainmenu_6.wav", "mainmenu_4.wav" },
				() => new string[] { "Start a new game", "Load a saved game", "Mode selection", "Test speakers", "Settings", "Sound description", "Exit" }, Options.menuVoiceMode);
				bool exitMenu = false;
				int index = 0;
				while (!exitMenu) {
					index = Common.returnSvOrSr(() => Common.sVGenerateMenu(!DXInput.isJSEnabled() ? "mainmenu_i.wav" : "mainmenu_ijs.wav", m1, index, Common.getIncDecVol()), () => Common.GenerateMenu(!DXInput.isJSEnabled() ? "Main Menu. Use your arrow keys to navigate the options. Press ESCAPE to back out of any menu. Pressing HOME or END will move you to the top or bottom of a menu." : DXInput.isGamepad() ? $"Main Menu. Press down or right on the D-pad to move forward, and up or left to move backward through a menu. {DXInput.getJSButtonName(0)} selects a choice, and {DXInput.getJSButtonName(1)} backs out of any menu." : "Main Menu. Press down or right on the View Finder to move forward, and up or left to move backward through a menu. The fire button will select a choice, and the switch weapons button will back out of any menu.", m1, index, Common.getIncDecVol()), Options.menuVoiceMode);
					switch (index) {
						case 0: //start game
							if (Options.mode == Options.Modes.none) { //start flight with no mode selected
								if (!selectMode())
									break; //escaped out of mode selection
							}
							if (Options.mode == Options.Modes.racing) {
								selectTrack();
								exitMenu = true;
							}
							if (Options.mode == Options.Modes.deathMatch)
								exitMenu = true;
							if (Options.mode == Options.Modes.mission)
								exitMenu = true;
							if (Options.mode == Options.Modes.training)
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
							string[] oArray = Common.returnSvOrSr(() => new string[] { "mainmenu_5_1.wav", "mainmenu_5_2.wav", "mainmenu_5_3.wav", "mainmenu_5_4.wav", "@Headphone 3D audio", "@Audio devices" }, () => new string[] { "Map keys", "Change input device", "Change performance options", "Select screen reader", "Headphone 3D audio", "Audio devices" }, Options.menuVoiceMode);

							int oIndex = 0;
							while (oIndex != -1) {
								oIndex = Common.returnSvOrSr(() => Common.sVGenerateMenu(null, oArray, oIndex, Common.getIncDecVol()), () => Common.GenerateMenu(null, oArray, oIndex, Common.getIncDecVol()), Options.menuVoiceMode);
								switch (oIndex) {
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
								}
							}
							break;
						case 5: //sound desc
							soundDescriptionMenu();
							break;
						case -1: //Exit
						default: //exit
							Options.requestedShutdown = true;
							exitMenu = true;
							break;
					}
				}
			} //if not ACB
			if (Options.mode != Options.Modes.multiplayer)
				Common.fadeMusic();
		}

		private static void switchScreenReader()
		{
			int choice = Common.returnSvOrSr(() => Common.sVGenerateMenu("mainmenu_5_4_i.wav", new String[] { "mainmenu_5_4_1.wav", "mainmenu_5_4_2.wav" }, (int)(SapiSpeech.source - 1), Common.getIncDecVol()), () => Common.GenerateMenu("Select a speech output source to use.", new String[] { "Microsoft SAPI", "Auto detect" }, (int)(SapiSpeech.source - 1), Common.getIncDecVol()), Options.menuVoiceMode);
			if (choice == -1)
				return;
			switch (choice) {
				case 0:
					SapiSpeech.setSource(SapiSpeech.SpeechSource.SAPI);
					break;
				default:
					SapiSpeech.setSource(SapiSpeech.SpeechSource.auto);
					break;
			}
			Options.writeToFile();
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
			while (true) {
				string[] items = {
					"Speakers or headphones: " + (settings.OutputDevice ?? "System default"),
					"Microphone: " + (settings.InputDevice ?? "System default"),
					"Voice chat: " + (settings.VoiceChat ? "on. Hold backslash to talk in multiplayer." : "off")
				};
				string[] svItems = Array.ConvertAll(items, i => "@" + i);
				index = Common.returnSvOrSr(() => Common.sVGenerateMenu(null, svItems, index, Common.getIncDecVol()), () => Common.GenerateMenu("Audio devices", items, index, Common.getIncDecVol()), Options.menuVoiceMode);
				if (index == -1)
					return;
				if (index == 0) {
					string chosen = chooseDevice(PlatformServices.Audio.GetOutputDevices(), settings.OutputDevice, "Choose the speakers or headphones to play the game through.");
					if (chosen == null)
						continue;
					settings.OutputDevice = chosen.Length == 0 ? null : chosen;
					settings.Save();
					SapiSpeech.speak((settings.OutputDevice ?? "System default") + ". This takes effect the next time you start the game.", SapiSpeech.SpeakFlag.interruptable);
				} else if (index == 2) {
					settings.VoiceChat = !settings.VoiceChat;
					settings.Save();
					SapiSpeech.speak("Voice chat " + (settings.VoiceChat ? "on. In multiplayer, hold backslash to talk. This takes effect the next time you connect to a server." : "off. This takes effect the next time you connect to a server."), SapiSpeech.SpeakFlag.interruptable);
				} else {
					string chosen = chooseDevice(BPCSharedComponent.Platform.Sdl.OpenAlDevices.Inputs(), settings.InputDevice, "Choose the microphone to use for voice chat.");
					if (chosen == null)
						continue;
					settings.InputDevice = chosen.Length == 0 ? null : chosen;
					settings.Save();
					SapiSpeech.speak((settings.InputDevice ?? "System default") + ".", SapiSpeech.SpeakFlag.interruptable);
				}
			}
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
			if (DXInput.isJSEnabled()) {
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
			while (index != 0) {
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
						Aircraft.Action.endStrafe, Aircraft.Action.cloak, Aircraft.Action.deCloak
					).CopyTo(strKeys, 0);
				else
					KeyMap.getKeyStrings(Aircraft.Action.throttleUp, Aircraft.Action.throttleDown, Aircraft.Action.turnLeft, Aircraft.Action.turnRight,
						Aircraft.Action.bankLeft, Aircraft.Action.bankRight, Aircraft.Action.leftBarrelRoll, Aircraft.Action.rightBarrelRoll, Aircraft.Action.splitS,
						Aircraft.Action.ascend, Aircraft.Action.descend, Aircraft.Action.level, Aircraft.Action.togglePointOfView,
						Aircraft.Action.increaseMusicVolume, Aircraft.Action.decreaseMusicVolume, Aircraft.Action.exitGame, Aircraft.Action.switchToWeapon1, Aircraft.Action.switchToWeapon2, Aircraft.Action.switchToWeapon3, Aircraft.Action.switchToWeapon4, Aircraft.Action.switchToWeapon5, Aircraft.Action.admin, Aircraft.Action.endStrafe, Aircraft.Action.removeBot, Aircraft.Action.addBot, Aircraft.Action.cloak, Aircraft.Action.deCloak
					).CopyTo(strKeys, 0);
				// With a screen reader, also say which button each action is on, such as "fire weapon: A".
				if (!mapKeyboard && Options.menuVoiceMode == Options.VoiceModes.screenReader) {
					for (int i = 0; i < strKeys.Length - 1; i++)
						if (!string.IsNullOrEmpty(strKeys[i]))
							strKeys[i] += ": " + KeyMap.describeJSAssignment((Aircraft.Action)(i + 1));
				}
				strKeys[strKeys.Length - 1] = Common.returnSvOrSr(() => "kd1.wav", () => "Restore default keymap", Options.menuVoiceMode);
				index = Common.returnSvOrSr(() => Common.sVGenerateMenu("ki.wav", strKeys, (index == -1) ? 0 : (index - 1), Common.getIncDecVol()), () => Common.GenerateMenu(mapKeyboard || !DXInput.isJSEnabled() ? "Select a key. Press ESCAPE, or button 2 to save your changes." : $"Select an action to change its button. Press ESCAPE, or {DXInput.getJSButtonName(1)}, to save your changes.", strKeys, (index == -1) ? 0 : (index - 1), Common.getIncDecVol()), Options.menuVoiceMode) + 1;
				if (index > 0) {
					if (index < strKeys.Length) {
						if (mapKeyboard) {
							m = null;
							r = null;
							OggBuffer prompt = null;
							Common.executeSvOrSr(() =>
							{
								DSound.loadOgg(DSound.NSoundPath + "/kmp1.ogg");
								prompt.play();
							}, () => SapiSpeech.speak("Press the modifier you would like to assign to this action; press ENTER for none.", SapiSpeech.SpeakFlag.interruptable), Options.menuVoiceMode);
							while (DXInput.isKeyHeldDown()) {
								//wait till the user lets up on enter.
								PlatformServices.Desktop.ProcessEvents();
							}
							while (m == null) {
								if (DXInput.isKeyHeldDown(Key.Escape)) {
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
							if (!canceledCurrent) {
								Common.executeSvOrSr(() =>
								{
									prompt = DSound.loadOgg(DSound.NSoundPath + "/kmp2.ogg");
									prompt.play();
								}, () => SapiSpeech.speak("Press the key you would like to assign to this action.", SapiSpeech.SpeakFlag.interruptable), Options.menuVoiceMode);
								while (DXInput.isKeyHeldDown()) {
									//wait till the user lets up on enter.
									PlatformServices.Desktop.ProcessEvents();
								}
								//Next, get a key
								while (r == null) {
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
								if (KeyMap.isReserved(m[0], r[0])) {
									Common.executeSvOrSr(() => DSound.playAndWait(DSound.NSoundPath + "/kd5.wav"), () => SapiSpeech.speak("This key combination is already reserved.", SapiSpeech.SpeakFlag.noInterrupt), Options.menuVoiceMode);
									break;
								}
								if (assigned != 0) {
									int overConf = 0;
									Common.executeSvOrSr(() =>
									{
										DSound.playAndWait(DSound.NSoundPath + "/kp1.wav");
										DSound.playAndWait(DSound.NSoundPath + "/" + strKeys[assigned - 1]);
										overConf = Common.sVGenerateMenu("kp2.wav", new String[] { "kd3.wav", "kd4.wav" }, Common.getIncDecVol());
									}, () => overConf = Common.GenerateMenu($"This command is already assigned to {strKeys[assigned - 1]}. In order to assign this command, you will have to reassign the mentioned command. Do you want to continue and assign this action?", new String[] { "No", "Yes" }, Common.getIncDecVol()), Options.menuVoiceMode);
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
						} else {
							//joystick
							OggBuffer prompt = null;
							Common.executeSvOrSr(() =>
							{
								prompt = DSound.loadOgg(DSound.NSoundPath + "/kmp3.ogg");
								prompt.play();
							}, () => SapiSpeech.speak((DXInput.isGamepad() ? "Press the gamepad button" : "Press the joystick button") + " you would like to assign to this action. Press ESCAPE to cancel."), Options.menuVoiceMode);
							while (DXInput.isJSButtonHeldDown() || DXInput.isKeyHeldDown()) {
								PlatformServices.Desktop.ProcessEvents();
							}
							while (jsKey == null) {
								if (DXInput.isKeyHeldDown(Key.Escape)) {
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
							if (!canceledCurrent) {
								int button = jsKey[0];
								// A button does one thing: take it off the action it was on before.
								int previous = KeyMap.jsButtonAssignedTo(button);
								if (previous != 0 && previous != index)
									KeyMap.clearJSAssignment((Aircraft.Action)previous);
								KeyMap.addKey((Aircraft.Action)index, button);
								if (Options.menuVoiceMode == Options.VoiceModes.screenReader) {
									string said = DXInput.getJSButtonName(button) + " assigned.";
									if (previous != 0 && previous != index)
										said += $" It was on {strKeys[previous - 1].Split(':')[0]}, which is now not assigned.";
									SapiSpeech.speak(said, SapiSpeech.SpeakFlag.noInterrupt);
								}
								while (DXInput.isJSButtonHeldDown())
									PlatformServices.Desktop.ProcessEvents();
							}
						} //joystick
					} //if index < .length
					else { //if we want to delete keymap
						int yesNo = Common.returnSvOrSr(() => Common.sVGenerateMenu("kd2.wav", new String[] { "kd3.wav", "kd4.wav" }, Common.getIncDecVol()), () => Common.GenerateMenu("Selecting Yes will restore the keymap for the currently selected device back to default. Are you sure you wish to do this?", new String[] { "No", "Yes" }, Common.getIncDecVol()), Options.menuVoiceMode);
						if (yesNo == 1) {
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
			string[] tracks = Directory.GetFiles(Common.trackDirectory);
			string[] trackNames = new string[tracks.Length];
			int i = 0;
			for (i = 0; i <= tracks.Length - 1; i++) {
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
			if (trackIndex > -1) {
				Options.currentTrack = Path.GetFileName(tracks[trackIndex]);
				////remove the leading relative directory name from the track filename
			}
		}

		private static void showDevices(bool silentMode)
		{
			IReadOnlyList<GameControllerInfo> controllers = DXInput.getGameControllers(); //all game controllers
			if (controllers.Count == 0 && silentMode)
				return;

			if (silentMode) {
				//Starting up with a controller chosen before: use the first one that was set up before.
				foreach (GameControllerInfo c in controllers) {
					if (configureJS(c.Id, true)) {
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
			for (int i = 0; i < shown; i++) {
				GameControllerInfo c = controllers[i];
				devList[i + 1] = c;
				devListSTR[i + 1] = Common.returnSvOrSr(() => "mainmenu_5_1_2.wav", () => (c.IsGamepad ? "Gamepad: " : "Joystick: ") + c.Name, Options.menuVoiceMode);
			}
			int mindex = Common.returnSvOrSr(() => Common.sVGenerateMenu(null, devListSTR, Common.getIncDecVol()), () => Common.GenerateMenu(null, devListSTR, Common.getIncDecVol()), Options.menuVoiceMode);
			if (mindex == -1)
				return;
			if (mindex > 0) {
				//chose joystick
				//so config it
				bool success = configureJS(devList[mindex].Id, silentMode);
				KeyMap.readFromFile();
				Options.enabled = Options.Device.gameController;
				if (success)
					DSound.playAndWait(DSound.NSoundPath + "/gce.wav");
			} else {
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
			if (!silentMode) {
				DXInput.ForceFeedbackStatus status=  DXInput.DInputInit(Common.guiHandle, guid);
				if (status == DXInput.ForceFeedbackStatus.couldNotInitialize) {
					Common.playUntilKeyPress(DSound.SoundPath + "/ffbd.ogg");
				}
			}

			if (!File.Exists(Addendums.File.appPath
						 + "/dev_" + guid.ToString() + ".tdv")) {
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
			} else {
				BinaryReader s = new BinaryReader(new FileStream(Addendums.File.appPath
								+ "/dev_" + guid.ToString() + ".tdv", FileMode.Open));
				DXInput.JSXCenter = s.ReadInt32();
				DXInput.JSYCenter = s.ReadInt32();
				DXInput.JSZCenter = s.ReadInt32();
				DXInput.JSRZCenter = s.ReadInt32();
				s.Close();
				//If we're in silent mode the joystick object wasn't created yet,
				//since we told it not to unless we're sure it's been configged before.
				if (silentMode) {
					DXInput.ForceFeedbackStatus status = DXInput.DInputInit(Common.guiHandle, guid);
					if (status == DXInput.ForceFeedbackStatus.couldNotInitialize) {
						Common.playUntilKeyPress(DSound.SoundPath + "/ffbd.ogg");
					}
				}
			}
			return true;
		}

		private static void register()
		{
			if (Common.isValidLicense()) {
				Options.isDemo = false;
				return;
			}
			if (Common.isRegistered()) {
				if (!Common.isValidLicense())
					Common.playUntilKeyPress(DSound.NSoundPath + "/reg2.ogg");
			} else { //if not license at all
				if (!Common.ACBMode)
					Common.playUntilKeyPress(DSound.NSoundPath + "/reg1.ogg");
			}
		}

		private static bool selectMode(bool resetMode)
		{
			if (resetMode) {
				Options.mode = Options.Modes.none;
				Options.autoPlay = false;
				Options.isPlayingOnline = false;
			}
			string[] modeOptions = Common.returnSvOrSr(() => new string[]{ "mainmenu_2_1.wav",
				"mainmenu_2_2.wav",
				(Options.mode != Options.Modes.autoPlay) ? "mainmenu_2_3.wav" : "",
				(Options.mode != Options.Modes.autoPlay) ? "mainmenu_2_4.wav" : "",
				(Options.mode != Options.Modes.autoPlay) ? "mainmenu_2_5.wav" : "",
				"mainmenu_2_6.wav"
			}, () => new string[] {"Racing mode", "Death match mode",
				(Options.mode != Options.Modes.autoPlay) ? "Training mode" : "",
				(Options.mode != Options.Modes.autoPlay) ? "Mission mode" : "",
				(Options.mode != Options.Modes.autoPlay) ? "Autoplay mode" : "",
				"Multiplayer mode"
			}, Options.menuVoiceMode);
			int modeIndex = Common.returnSvOrSr(() => Common.sVGenerateMenu("", modeOptions, Common.getIncDecVol()), () => Common.GenerateMenu("", modeOptions, Common.getIncDecVol()), Options.menuVoiceMode);
			if (modeIndex == -1)
				return false;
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
			if (Options.mode == Options.Modes.autoPlay) { //player selected autoplay, so next they need to select racing or dm to autoplay
				if (!selectMode(false)) {
					Options.mode = Options.Modes.none;
					return false;
				} else { //selected an autoplay mode
					Options.autoPlay = true;
					return true;
				} //if selected *an* autoplay mode
			} //if selected Modes.autoplay
			return true;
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
			do {
				choice = Common.returnSvOrSr(() => Common.sVGenerateMenu(intro, choices, choice, Common.getIncDecVol()), () => Common.GenerateMenu(intro, choices, choice, Common.getIncDecVol()), Options.menuVoiceMode);
				intro = null;
				if (choice != -1) {
					clip = DSound.LoadSound(DSound.SoundPath + "/" + s[choice]);
					DSound.PlaySound(clip, true, false);
					while (DXInput.isKeyHeldDown() || DXInput.isJSButtonHeldDown())
						Thread.Sleep(50);
					while (DSound.isPlaying(clip)) {
						if (DXInput.isKeyHeldDown() || DXInput.isJSButtonHeldDown())
							break;
						Thread.Sleep(50);
					}
				} //if choice != -1
				DSound.unloadSound(ref clip);
			} while (choice != -1);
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
			if (Common.loadGame(slot)) {
				Mission.isMission = true;
				return true;
			}
			DSound.playAndWait(DSound.NSoundPath + "/ldne.wav");
			Options.loadedFromMainMenu = false;
			Options.mode = oldMode;
			Options.isPlayingOnline = oldIsPlayingOnline;
			return false;
		}

		private static void setSVMode()
		{
			int choice = 0;
			while (choice == 0)
				choice = Common.GenerateMenu("Choose a self-voicing option for menus", new string[] { "Self-voicing: menus will be announced using recorded speech", "Screen-reader: Menus will be read using your screen-reader" }) + 1;
			Options.menuVoiceMode = (Options.VoiceModes)choice;
			// Don't commit to the options file until the second choice is also selected,
			// otherwise the user could exit the game before selecting the second choice, leaving the options in an undefined state.
			// So we either commit everything or nothing at all.
			int choice2 = 0;
			while (choice2 == 0)
				choice2 = Common.GenerateMenu("Choose a self-voicing option for status messages. These are in-game announcements such as fuel readouts and speed", new string[] { "Self-voicing: Status messages will be announced using recorded speech", "Screen-reader: Status messages will be read using your screen-reader" }) + 1;
			Options.statusVoiceMode = (Options.VoiceModes)choice2;
			if (Options.menuVoiceMode == Options.VoiceModes.screenReader || Options.statusVoiceMode == Options.VoiceModes.screenReader) {
				// Next, switch to the user's screen reader for the speed test.
				SapiSpeech.setSource(SapiSpeech.SpeechSource.auto);
				Common.GenerateMenu("Since you've opted to use a screen-reader, you'll be presented with a short piece of text on the next screen. Press ENTER when your screen-reader finishes speaking it.", new string[] { "Ok" });
				System.Diagnostics.Stopwatch w = System.Diagnostics.Stopwatch.StartNew();
				String testString = "I really have nothing interesting to put here not even the secret to life except this really long run on sentence that is probably the most boring thing you have ever read but that will help me get an idea of how fast your screen reader is speaking.";
				float wordCount = testString.Split().Length;
				Common.GenerateMenu(testString, new string[] { "Ok" });
				SapiSpeech.screenReaderRate = w.ElapsedMilliseconds / wordCount;
			}
			Options.writeToFile();
		}
	}
}
