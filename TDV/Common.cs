/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*
* Changes (Jan 2027, from MG Bledig's fixes): a save that fails leaves the old one alone, and a damaged save is refused before
* the current flight is cleared (StorySave.cs).
* Changes (2026): a recorded-speech menu says a plain-text item instead of crashing on a missing recording.
* Changes (2026, forum request): a gamepad's left stick moves through menus (DXInput.menuStickStep).
* Changes (2026, multiplayer stability): added logError, which writes an error log without ending the program.
* Changes (2026): the optional trace log (TraceLog.cs) is started here; menu requests to the server use Client.tryGetResponse,
* which gives up when the server doesn't answer instead of waiting forever.
* Changes (2026, accounts and admin tools): online login asks for a password, and the hangar menu has
* "Stats and leaderboards" and, for admins, "Server admin" (see ServerMenus.cs).
* Changes (2026, saved servers): multiplayer starts with a list of saved servers (SavedServers.cs).
* Changes (2026): ESCAPE cancels creating or joining a chat room at every step, and cancels the online login password.
* Changes (2026, co-op strike): hosts can create a co-op strike with a mission from the server's list.
* Changes (2026, watching games): the hangar asks before logging out, and a spectator isn't logged off when the server
* ends the game.
* Changes (2026): "Who's online" in the hangar menu, the same list as W.
* Changes (Dec 30 2026, co-op allies): an older server flies a mission without its allies, which the host is told.
*/
using BPCSharedComponent.ExtendedAudio;
using BPCSharedComponent.Input;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using BPCSharedComponent.Platform;
using BPCSharedComponent.Voice;

namespace TDV
{

	public class Common
	{
		public static String applicationVersion = Assembly.GetExecutingAssembly().GetName().Version.Major + "." + Assembly.GetExecutingAssembly().GetName().Version.Minor;
		/// <summary>
		/// The time between frame updates, measured in seconds.
		/// </summary>
		public const float interval = 0.1f;
		/// <summary>
		/// The time between frame updates, expressed in milliseconds.
		/// </summary>
		public const int intervalMS = (int)(interval * 1000);
		public const string trackDirectory = "tracks";
		/// <summary>
		/// The length of one nautical mile.
		/// </summary>
		public const float KNOT = 0.868976242f;
		//Measurement of one mach.
		public const float mach = 761.2f;
		/// <summary>
		/// The length of a sector in miles. 
		/// </summary>
		public const float sectorLength = 0.1f;
		private static Random random = new Random();
		private static Dictionary<String, String> friendlyNames = new Dictionary<String, String>()
		{
			{"r1", "Racer 1" },
			{"r2", "Racer 2" },
			{"r3", "Racer 3" },
			{"r4", "Racer 4" },
			{"r5", "Racer 5" },
			{"r6", "Racer 6" },
			{"f1", "Fighter 1" },
			{"f2", "Fighter 2" },
			{"f3", "Fighter 3" },
			{"f4", "Fighter 4" },
			{"f5", "Fighter 5" },
			{"f6", "Fighter 6" },
			{"al1", "Allied Fighter 1" },
			{"al2", "Allied Fighter 2" },
			{"al3", "Allied Fighter 3" },
			{"al4", "Allied Fighter 4" },
			{"al5", "Allied Fighter 5" },
			{"al6", "Allied Fighter 6" },
			{"al7", "Allied Fighter 7" },
			{"al8", "Allied Fighter 8" },
			{"alc1", "Allied Chopper 1" },
			{"alc2", "Allied Chopper 2" },
			{"alc3", "Allied Chopper 3" },
			{"alc4", "Allied Chopper 4" },
			{"alc5", "Allied Chopper 5" },
			{"alc6", "Allied Chopper 6" },
			{"alc7", "Allied Chopper 7" },
			{"alc8", "Allied Chopper 8" },
			{"alsb", "Allied SAM Battery" }, // these are numbered with listNumber
			{"algt", "Allied Guard Tower" },
			{"alt", "Allied Tank" },
			{"albs", "Allied Battleship" },
			{"altr", "Allied Truck" },
			{"bo", "Heavy Bomber" },
			{"tr", "Supply Truck" },
			{"ec", "Enemy Carrier" },
			{"ab", "Airbase" },
			{"ac", "Aircraft Carrier" },
			{"bs", "Battleship" },
			{"b", "Bridge" },
			{ "c", "Chopper" },
			{"gt", "Guard Tower" },
			{"i", "Island" },
			{"db", "Dark Blaze" },
			{"lb", "Landing Beacon" },
			{"r", "Refueler" },
			{"pp", "Powerplant" },
			{"rs", "Radar Station" },
			{"sb", "SAM Battery" },
			{"t", "Tank" },
			{"tg", "Training Grounds" }
		};
		public static float volumeIncrementValue { get { return 0.25f; } }
		public static float volumeFadeValue { get { return 0.05f; } }
		public static bool error
		{
			get;
			set;
		}
		private static int nextErr = 0;
		private static bool loadedReg;
		public static bool ACBMode = false;
		public static bool failedConnect;
		public static ExtraItem[] musicExtraItem;
		private static ExtraItem[] serverExtraItem;
		public static IntPtr guiHandle;
		public static String input;
		public static String cmdLine;
		public interface Hittable
		{
			Interaction.Cause cause
			{
				get;
			}
			int maxDamagePoints
			{
				get;
				set;
			}

			//if this value is less than or equal to 0, the object is destroyed
			int damage
			{
				get;
				set;
			}
			////an object that is striking another object will call this method to give the object damage
			void hit(int damage, Interaction.Cause cause);
			bool hit();
			////Returns true if this object is destroyed, false otherwise
		}
		private const float defaultMusicVol = 0.5f;
		public static float musicVolume = defaultMusicVol, cutSceneVolume = 1.0f;
		private static ExtendedAudioBuffer menuWrapSound, menuMoveSound, menuSelectSound;
		private static bool m_previousFileVersion;

		public static bool previousFileVersion
		{
			get { return m_previousFileVersion; }
			set { m_previousFileVersion = value; }
		}
		private static float m_version = 0.0f;

		public static float version
		{
			get { return Common.m_version; }
			set { Common.m_version = value; }
		}
		private static bool m_gameHasFocus;
		public static BinaryReader inFile; //used for loading
		private static Thread sThread;
		public static OggBuffer music;
		public static AutoResetEvent musicNotifier, menuNotifier, onlineMenuNotifier;
		public static bool firstTimeLoad = true;
		public static IGameWindow mainGUI;
		private static bool m_exitMenus;

		public static bool exitMenus
		{
			get { return m_exitMenus; }
			set { m_exitMenus = value; }
		}

		public static bool gameHasFocus
		{
			get { return (m_gameHasFocus); }
			set { m_gameHasFocus = value; }
		}

		//returns a random integer from 0 to  max.
		public static int getRandom(int max)
		{
			////Since next returns a random number from 0 to 1 less than the supplied value,
			////increment supplied value so that it will be from 0 to max.
			return (new Random().Next(max + 1));
		}
		public static int getRandom(int min, int max)
		{
			return random.Next(min, max + 1);
		}




		[STAThread]
		public static void Main(String[] args)
		{
			GameReset.finishPending(Addendums.File.appPath); // before anything reads the settings
			TraceLog.startIfRequested(); // Detailed trace.log in the data folder, only when TDV_TRACE=1 is set.
			/*
			Mission.writeToFile();
			if (1 == 1)
				return;
			 */
			try
			{
				ClientPlatform.Install();
				if (args != null && args.Length == 1)

					cmdLine = args[0];
				if (Common.cmdLine != null && Common.cmdLine.Equals("reset"))
				{
					bool r =
						PlatformServices.Desktop.AskYesNo(@"Would you like to remove your mission data? Answering 'Yes' will not remove your saved game; it will only remove your simulation records.

If you do this, you will have to start over from Racing Mode. This process is NOT reversible.",
																							  "Remove Mission Data");
					if (r)
						File.Delete(Mission.missionFile);

					r =
						PlatformServices.Desktop.AskYesNo(@"Would you like to delete your configuration settings? Answering 'Yes' will delete settings set through the 'Options' menu during game play.

Answering 'Yes' will also delete your joystick calibration data if you have your joystick connected.",
																 "Remove Settings");
					if (r)
					{
						File.Delete(Addendums.File.appPath + "/settings.tdv");
						String[] files = Directory.GetFiles(Addendums.File.appPath);
						foreach (String f in files)
						{
							if (f.Contains("dev_"))
								File.Delete(f);
						}
					} //if yes

					PlatformServices.Desktop.ShowMessage("This program will now exit.",
						"Finished",
						MessageKind.information);
					PlatformServices.Desktop.Exit();
					return;
				} //if reset
				else
				{
					if (!Directory.Exists(Addendums.File.appPath))
						Directory.CreateDirectory(Addendums.File.appPath);
					if (!Directory.Exists(Addendums.File.commonAppPath))
						Directory.CreateDirectory(Addendums.File.commonAppPath);
					initializeRegistration();

					musicExtraItem = new ExtraItem[] {
		  new ExtraItem(Aircraft.Action.increaseSoundVolume, new ExtraItemFunction(increaseSoundVolume)),
		  new ExtraItem(Aircraft.Action.decreaseSoundVolume, new ExtraItemFunction(decreaseSoundVolume)),
		  new ExtraItem(Aircraft.Action.increaseVoiceVolume, new ExtraItemFunction(increaseVoiceVolume)),
		  new ExtraItem(Aircraft.Action.decreaseVoiceVolume, new ExtraItemFunction(decreaseVoiceVolume)),
		  new ExtraItem(Aircraft.Action.increaseMusicVolume, new ExtraItemFunction(increaseMusicVolume)),
		  new ExtraItem(Aircraft.Action.decreaseMusicVolume, new ExtraItemFunction(decreaseMusicVolume))};
					serverExtraItem = new ExtraItem[] {
		  new ExtraItem(Aircraft.Action.increaseSoundVolume, new ExtraItemFunction(increaseSoundVolume)),
		  new ExtraItem(Aircraft.Action.decreaseSoundVolume, new ExtraItemFunction(decreaseSoundVolume)),
		  new ExtraItem(Aircraft.Action.increaseVoiceVolume, new ExtraItemFunction(increaseVoiceVolume)),
		  new ExtraItem(Aircraft.Action.decreaseVoiceVolume, new ExtraItemFunction(decreaseVoiceVolume)),
		  new ExtraItem(Aircraft.Action.increaseMusicVolume, new ExtraItemFunction(increaseMusicVolume)),
		  new ExtraItem(Aircraft.Action.decreaseMusicVolume, new ExtraItemFunction(decreaseMusicVolume)),
					new ExtraItem(Aircraft.Action.chat, new ExtraItemFunction(serverChat)),
					new ExtraItem(Aircraft.Action.whoIs, new ExtraItemFunction(Client.whoIs)),
					new ExtraItem(Aircraft.Action.replyPrivateMessage, new ExtraItemFunction(Client.replyPrivateMessage)),
					new ExtraItem(Aircraft.Action.speakPing, new ExtraItemFunction(Client.speakPing)),
					new ExtraItem(Aircraft.Action.admin, new ExtraItemFunction(Client.adminMenu)),
					new ExtraItem(Aircraft.Action.prevMessage, new ExtraItemFunction(Client.prevMessage)),
					new ExtraItem(Aircraft.Action.nextMessage, new ExtraItemFunction(Client.nextMessage)),
					new ExtraItem(Aircraft.Action.copyMessage, new ExtraItemFunction(Client.copyMessage))};

					ClientPlatform.RunGameWindow();
				} //if no command lines
			}
			catch (Exception e)
			{
				handleError(e);
				System.Environment.Exit(0);
			}
		}

		/// <summary>
		/// Checks whether a sound name already includes its folder (for example "s/n/a.wav"), as opposed to
		/// a bare file name that still needs the narratives folder put in front of it.
		/// Either separator counts, since paths built by older code or returned by Windows use backslashes.
		/// </summary>
		public static bool hasDirectory(String fileName)
		{
			return fileName.IndexOf('/') >= 0 || fileName.IndexOf('\\') >= 0;
		}

		public static Hittable convertToHittable(Projector obj)
		{
			return (obj);
		}

		////Returns the miles that an object should move on each tick (intervalMS.)
		////Expects the MPH rating of the object (viz. 100 MPH).
		public static float convertToTickDistance(float miles)
		{
			float intervalMS = Common.intervalMS;
			return (convertToTickDistance(miles, intervalMS));
		}
		////Returns the MPH rating for the millisecond interval.
		////For instance, if 100 were passed to this method,
		////It would return the MPH rating in miles per 100 milliseconds.
		////Likewise, passing 1 to this method will return the MPH rating in terms of miles per 1 millisecond.
		public static float convertToTickDistance(float miles, float tick)
		{
			return miles / 60f / 60f / 1000f * tick;
		}

		////Returns the whole number "equivalent" of the float with the specified precision.
		////For instance, if the arguments 5.57, 2 were passed to this method,
		////it would return 557.
		public static int convertToWholeNumber(float number, int precision)
		{
			return ((int)(Math.Round(number, precision) * Math.Pow(10, precision)));
		}

		public static string convertToWordNumber(int number)
		{
			string[] numbers = { "first", "second", "third", "fourth", "fifth", "sixth", "seventh", "eighth", "ninth", "tenth"
	};
			return (numbers[number - 1]);
		}

		/// <summary>
		/// Generates a menu voiced by SAPI using the specified intro, menu, and key bindings.
		/// </summary>
		/// <param name="keys">Key bindings.</param>
		/// <returns>The index of the chosen option.</returns>
		public static int GenerateMenu(string intro, string[] menu, ExtraItem[] keys)
		{
			return sVGenerateMenu(intro, menu, 0, null, keys, true);
		}

		public static int GenerateMenu(string intro, string[] menu, int index, ExtraItem[] keys)
		{
			return sVGenerateMenu(intro, menu, index, null, keys, true);
		}

		public static int GenerateMenu(string intro, string[] menu, int index)
		{
			return GenerateMenu(intro, menu, index, null);
		}

		/// <summary>
		/// Generates a menu voiced by SAPI using the specified introduction and menu with no key bindings.
		/// </summary>
		/// <param name="intro">The text to use for the introduction.</param>
		/// <param name="menu">An array of menu options.</param>
		/// <returns>The index of the chosen option.</returns>
		public static int GenerateMenu(string intro, string[] menu)
		{
			return GenerateMenu(intro, menu, null);
		}

		/// <summary>
		///  Generates a self-voiced menu using the specified intro, menu options, position index, path, key bindings, and SAPI flag.
		/// </summary>
		/// <param name="intro">A string of a wave file path for the introduction, or a text prompt if this menu is voiced by SAPI.</param>
		/// <param name="menu">An array of strings resembling the menu options.</param>
		/// <param name="menuPos">The index on which the menu should start, zero-based.</param>
		/// <param name="nPath">The prepended path.</param>
		/// <param name="keys">An ExtraItem structure array populated with extra command that can be done inside a menu.</param>
		/// <param name="sapi">True if this menu should be voiced by SAPI, false otherwise.</param>
		/// <returns>The menu index on which ENTER was pressed.</returns>
		public static int sVGenerateMenu(string intro, string[] menu, int menuPos, String nPath, ExtraItem[] keys, bool sapi)
		{
			// What a menu says isn't an announcement, so the "what just happened" key leaves it out.
			using (AnnouncementLog.quiet())
			using (SelfVoice.menuScope())
			{ // recorded menu speech ignores the game sound volume
				Interlocked.Increment(ref menusOpen);
				try
				{
					return runMenu(intro, menu, menuPos, nPath, keys, sapi);
				}
				finally
				{
					Interlocked.Decrement(ref menusOpen);
				}
			}
		}

		/// <summary>
		/// A menu read by the screen reader in which SPACE (the third button on a stick or gamepad, a tap with two fingers on
		/// a phone) picks the option it's on, or lets go of it. ENTER ends the menu as usual.
		/// </summary>
		/// <param name="picked">Which options are picked, one for each. Changed as the player picks.</param>
		/// <returns>The option ENTER was pressed on, or -1.</returns>
		public static int GeneratePickMenu(string intro, string[] menu, int index, bool[] picked)
		{
			using (AnnouncementLog.quiet())
			using (SelfVoice.menuScope())
			{
				Interlocked.Increment(ref menusOpen);
				try
				{
					return runMenu(intro, menu, index, null, null, true, picked);
				}
				finally
				{
					Interlocked.Decrement(ref menusOpen);
				}
			}
		}

		private static int menusOpen;

		/// <summary>True while a menu is waiting for a choice. Touch gestures mean different things in menus and in flight.</summary>
		public static bool inMenu
		{
			get { return Volatile.Read(ref menusOpen) > 0; }
		}

		private static int runMenu(string intro, string[] menu, int menuPos, String nPath, ExtraItem[] keys, bool sapi, bool[] picked = null)
		{
			bool justEntered = true; // Used for screen reader menus so the prompt isn't cut off
			if (menuWrapSound == null)
			{
				menuWrapSound = DSound.LoadMenuSound(DSound.SoundPath + "/menumove.wav");
				menuMoveSound = DSound.LoadMenuSound(DSound.SoundPath + "/mc" + getRandom(1, 2) + ".wav");
				menuSelectSound = DSound.LoadMenuSound(DSound.SoundPath + "/mc3.wav");
			}
			bool wrap = false;
			while (DXInput.isKeyHeldDown(Key.Return) || DXInput.isKeyHeldDown(Key.Escape) || DXInput.isJSButtonHeldDown(0) || DXInput.isJSButtonHeldDown(1))
				Thread.Sleep(5);

			// A letter still held from opening this menu (L for the lock list, for example) doesn't move through it. One
			// pressed later, to cut the introduction short, does.
			DXInput.updateKeyboardState();
			Key[] heldLetters = Array.FindAll(letterKeys, k => DXInput.isKeyHeldDown(k, false));

			ExtendedAudioBuffer ISound = null;
			bool HasSaid = false;
			SapiSpeech.purge();
			SelfVoice.purge(true);
			int length = menu.Length;
			int max = length - 1;
			SelfVoice.nStop = false;
			if (!string.IsNullOrEmpty(intro))
			{
				if (!sapi)
				{
					string introFile = hasDirectory(intro) ? intro : DSound.NSoundPath + "/" + intro;
					if (SelfVoice.hasRecording(introFile))
					{
						ISound = DSound.LoadMenuSound(introFile);
						DSound.PlaySound(ISound, true, false);
					}
					else
						SelfVoice.sayIfKnown(SelfVoice.wordsOf(introFile), SapiSpeech.SpeakFlag.interruptable);
					while (ISound != null && DSound.isPlaying(ISound))
					{
						if (DXInput.isKeyHeldDown() || DXInput.isJSButtonHeldDown() || !DXInput.JSDirectionalPadIsCenter())
							break;
						Thread.Sleep(5);
					}

					if (ISound != null)
						DSound.unloadSound(ref ISound);
				}
				else // if SAPI
					SapiSpeech.speak(intro, SapiSpeech.SpeakFlag.interruptable);
			} //if intro not null

			DXInput.resetJSDP();
			DXInput.resetKeys();
			DXInput.resetJSB();
			DXInput.primeMenuStick();
			foreach (Key k in heldLetters)
				DXInput.isFirstPress(k, false);
			//prevents menu from starting on blank option
			while (menu[menuPos].Equals(""))
			{
				menuPos++;
			}

			while (!DXInput.isFirstPress(Key.Return) && !DXInput.isFirstPressJSB(0))
			{
				DXInput.updateJSState();
				int stick = DXInput.menuStickStep(); // a gamepad's left stick works like the D-pad
				if (exitMenus || DXInput.isFirstPress(Key.Escape, false) || DXInput.isFirstPressJSB(1))
				{
					SapiSpeech.purge();
					SelfVoice.purge(true);
					return -1;
				}
				if (DXInput.isFirstPress(Key.Up, false) || DXInput.isFirstPress(Key.Left, false) || DXInput.isFirstPressJSDP(DXInput.DirectionalPadPositions.up) || DXInput.isFirstPressJSDP(DXInput.DirectionalPadPositions.left) || stick < 0)
				{
					justEntered = false;
					menuPos--;
					if (menuPos < 0)
					{
						menuPos = max;
						wrap = true;
					}

					while (menu[menuPos].Equals(""))
					{
						if (--menuPos < 0)
						{
							menuPos = max;
							wrap = true;
						}
					}
					HasSaid = false;
				}

				if (DXInput.isFirstPress(Key.Down, false) || DXInput.isFirstPress(Key.Right, false) || DXInput.isFirstPressJSDP(DXInput.DirectionalPadPositions.down) || DXInput.isFirstPressJSDP(DXInput.DirectionalPadPositions.right) || stick > 0)
				{
					justEntered = false;
					wrap = (menuPos = (menuPos + 1) % length) == 0;

					while (menu[menuPos].Equals(""))
						wrap = (menuPos = (menuPos + 1) % length) == 0;
					HasSaid = false;
				}

				if (DXInput.isFirstPress(Key.Home, false))
				{
					justEntered = false;
					menuPos = 0;
					while (menu[menuPos].Equals(""))
						menuPos++;
					HasSaid = false;
				}

				if (DXInput.isFirstPress(Key.End, false))
				{
					justEntered = false;
					menuPos = max;
					while (menu[menuPos].Equals(""))
						menuPos--;

					HasSaid = false;
				}

				// A letter moves to the next option starting with it. It never chooses one; that takes ENTER.
				Key letter = pressedLetter(keys);
				if (letter != Key.Unknown)
				{
					int found = MenuLetters.next(length, menuPos, letter.ToString()[0], i => wordsOfMenuItem(menu[i], sapi));
					if (found != -1)
					{
						justEntered = false;
						wrap = found < menuPos;
						menuPos = found;
						HasSaid = false;
					}
				}

				if (menuPos < 0)
					menuPos = 0;
				if (menuPos > max)
					menuPos = max;

				if (!HasSaid)
				{
					SelfVoice.purge(true);
					//Purge resets the alternate path, which is bad in case we're reading each menu item as several strung sound files. See Aircraft.weaponsRadar();
					if (wrap)
						playMenuEffect(menuWrapSound);
					wrap = false;
					playMenuEffect(menuMoveSound);

					if (!sapi)
					{
						if (nPath != null)
							SelfVoice.setPathTo(nPath);
						if (menu[menuPos].StartsWith("@"))
							// An item with no recorded voice yet: "@" followed by text, read by the speech engine.
							SapiSpeech.speak(menu[menuPos].Substring(1), SapiSpeech.SpeakFlag.interruptable);
						else if (menu[menuPos].IndexOf('.') < 0 && menu[menuPos].IndexOf('&') < 0)
							// Plain text, not a sound file (a list made for the screen reader): say it rather than crash
							// looking for a recording that doesn't exist.
							SapiSpeech.speak(menu[menuPos], SapiSpeech.SpeakFlag.interruptable);
						else if (hasDirectory(menu[menuPos]))
							SelfVoice.NLS(menu[menuPos], true, true);
						else
							SelfVoice.NLS(DSound.NSoundPath + "/" + menu[menuPos], true, true);
					}
					else
					{ //if sapi
						if (!justEntered)
							SapiSpeech.purge();
						SapiSpeech.speak((picked != null && picked[menuPos] ? "Selected, " : "") + menu[menuPos]);
					}
					justEntered = false;
					HasSaid = true;
				}

				if (picked != null && (DXInput.isFirstPress(Key.Space, false) || DXInput.isFirstPressJSB(2)))
				{
					justEntered = false;
					picked[menuPos] = !picked[menuPos];
					int n = Array.FindAll(picked, p => p).Length;
					SapiSpeech.purge();
					SapiSpeech.speak((picked[menuPos] ? "Selected. " : "Not selected. ") + (n == 0 ? "None" : n.ToString()) + " selected in all.");
				}

				executeExtraCommands(keys);
				Thread.Sleep(30);
			}

			if (sapi)
				SapiSpeech.purge();
			SelfVoice.purge(true);
			playMenuEffect(menuSelectSound);
			return menuPos;
		}

		private static readonly Key[] letterKeys = {
			Key.A, Key.B, Key.C, Key.D, Key.E, Key.F, Key.G, Key.H, Key.I, Key.J, Key.K, Key.L, Key.M,
			Key.N, Key.O, Key.P, Key.Q, Key.R, Key.S, Key.T, Key.U, Key.V, Key.W, Key.X, Key.Y, Key.Z };

		/// <summary>
		/// The letter just pressed in a menu, or Key.Unknown. Letters pressed with a modifier or a screen reader's own key
		/// (Insert or Caps Lock) don't count, nor do ones that are a command in this menu, such as W in the hangar.
		/// </summary>
		private static Key pressedLetter(ExtraItem[] keys)
		{
			if (DXInput.isKeyHeldDown(Key.LeftControl, Key.RightControl, Key.LeftAlt, Key.RightAlt, Key.LeftShift, Key.RightShift,
				Key.LeftWindowsKey, Key.RightWindowsKey, Key.Insert, Key.NumberPad0, Key.Capital))
			{
				// Used up now, so letting go of the modifier first doesn't turn it into a plain letter. The menu's
				// own commands (SHIFT+W) are left for executeExtraCommands.
				foreach (Key k in letterKeys)
					if (!isMenuCommand(k, keys, true))
						DXInput.isFirstPress(k, false);
				return Key.Unknown;
			}
			foreach (Key k in letterKeys)
				if (!isMenuCommand(k, keys, false) && DXInput.isFirstPress(k, false))
					return k;
			return Key.Unknown;
		}

		/// <summary>True if the menu has a command on this key, by itself or (if withModifier) also with a modifier.</summary>
		private static bool isMenuCommand(Key k, ExtraItem[] keys, bool withModifier)
		{
			if (keys == null)
				return false;
			foreach (ExtraItem e in keys)
			{
				long[] keyInfo = KeyMap.getKey(e.action);
				if (keyInfo != null && keyInfo[1] == (long)k && (withModifier || keyInfo[0] == -1))
					return true;
			}
			return false;
		}

		/// <summary>What a menu option says, also when it's a recording.</summary>
		private static string wordsOfMenuItem(string item, bool sapi)
		{
			if (sapi || item.Length == 0)
				return item;
			if (item.StartsWith("@"))
				return item.Substring(1);
			if (item.IndexOf('.') < 0 && item.IndexOf('&') < 0)
				return item;
			return SelfVoice.wordsOf(item);
		}

		/// <summary>
		/// Plays a menu click, wrap-around beep or select sound at the player's game sound volume (Shift+F6 and Shift+F7).
		/// They share the menu channel with recorded menu speech and voice chat, which the game volume leaves alone, so they
		/// stayed at full volume (forum report, Dec 2026); each sound now carries the volume itself.
		/// </summary>
		private static void playMenuEffect(ExtendedAudioBuffer sound)
		{
			if (sound == null)
				return;
			sound.setVolume(DSound.getUserSoundVolume());
			DSound.PlaySound(sound, true, false);
		}

		public static int sVGenerateMenu(string intro, string[] menu, int menuPos, String nPath)
		{
			return sVGenerateMenu(intro, menu, 0, nPath, null, false);
		}


		/// <summary>
		///  Generates a self-voiced menu with the default narratives path.
		/// </summary>
		/// <param name="intro"></param>
		/// <param name="menu"></param>
		/// <param name="menuPos">If the menu should start somewhere else besides the top, indicate that position in this parameter.</param>
		/// <returns>The menu index on which ENTER was pressed.</returns>
		public static int sVGenerateMenu(string intro, string[] menu, int menuPos)
		{
			return sVGenerateMenu(intro, menu, menuPos, null, null, false);
		}

		/// <summary>
		///  Generates a self-voiced menu with the default narratives path.
		/// </summary>
		/// <param name="intro"></param>
		/// <param name="menu"></param>
		/// <param name="menuPos">If the menu should start somewhere else besides the top, indicate that position in this parameter.</param>
		/// <param name="keys">A keys structure array describing extra commands.</param>
		/// <returns>The menu index on which ENTER was pressed.</returns>
		public static int sVGenerateMenu(string intro, string[] menu, int menuPos, ExtraItem[] keys)
		{
			return sVGenerateMenu(intro, menu, menuPos, null, keys, false);
		}

		/// <summary>
		///  Generates a self-voiced menu, and assumes the index should start at the top of the list. Also uses default narratives path.
		/// </summary>
		/// <param name="intro">The sound file for the introduction. If no prompt exists, pass NULL.</param>
		/// <param name="menu">An array of strings naming the sound files for the menus. The narratives directory will be prepended automatically.</param>
		/// <returns>The menu index on which ENTER was pressed.</returns>
		public static int sVGenerateMenu(String intro, String[] menu)
		{
			return sVGenerateMenu(intro, menu, 0);
		}

		/// <summary>
		///  Generates a self-voiced menu, and assumes the index should start at the top of the list. Also uses default narratives path. Accepts extra commands.
		/// </summary>
		/// <param name="intro">The sound file for the introduction. If no prompt exists, pass NULL.</param>
		/// <param name="menu">An array of strings naming the sound files for the menus. The narratives directory will be prepended automatically.</param>
		/// <param name="keys">Extra commands.</param>
		/// <returns>The menu index on which ENTER was pressed.</returns>
		public static int sVGenerateMenu(String intro, String[] menu, ExtraItem[] keys)
		{
			return sVGenerateMenu(intro, menu, 0, keys);
		}

		public static float convertToKNOTS(float miles)
		{
			return (miles * KNOT);
		}

		////Returns a Projector array represented by the supplied arrayList.
		////Note: this method assumes that the supplied arrayList can be casted to Projector objects.
		public static Projector[] convertToProjectorArray(ArrayList objArray)
		{
			Projector[] projectors = new Projector[objArray.ToArray().Length];
			int i = 0;
			for (i = 0; i <= projectors.Length - 1; i++)
			{
				projectors[i] = (Projector)objArray[i];
			}
			return (projectors);
		}
		public static Aircraft[] convertToVehicleArray(ArrayList objArray)
		{
			Aircraft[] vehicles = new Aircraft[objArray.ToArray().Length];
			Aircraft[] finalArray = null;
			int nullCounter = 0;
			int i = 0;
			for (i = 0; i <= vehicles.Length - 1; i++)
			{
				if (objArray[i] is Aircraft)
					vehicles[i] = (Aircraft)objArray[i];
				else
				{
					vehicles[i] = null;
					nullCounter++;
				}
				finalArray = new Aircraft[vehicles.Length - nullCounter];
				int index = 0;
				for (i = 0; i < vehicles.Length; i++)
				{
					if (vehicles[i] != null)
					{
						finalArray[index] = vehicles[i];
						index++;
					}
				} //for
			} //lock
			return (finalArray);
		}

		public static float convertToFeet(float miles)
		{
			return miles * 5280f;
		}
		public static float convertToMiles(float feet)
		{
			return (feet / 5280f);
		}
		/// <summary>
		/// Writes an error log without ending the program. Used for errors the game can recover from,
		/// such as a lost or garbled connection to the multiplayer server.
		/// </summary>
		public static void logError(Exception e, String msg)
		{
			try
			{
				using (StreamWriter theFile = File.CreateText(Addendums.File.appPath +
					String.Format("/error{0}-{1}.log", DateTime.Now.ToString("MMM-d-yyyy h-m-s tt"), Interlocked.Increment(ref nextErr) - 1)))
				{
					theFile.Write("Error log, created with build version {0}: {1}", Addendums.File.FileVersion, Environment.NewLine);
					theFile.Write("Error base exception: {0}{1}Error Description: {2}{3}Stack trace: {4}", e.GetBaseException(), Environment.NewLine, e.Message, Environment.NewLine, e.StackTrace);
					if (msg != null)
						theFile.Write(Environment.NewLine + "Extra information: " + msg);
				}
			}
			catch (Exception)
			{
				// Never let a failure to write the log become a second error.
			}
		}

		public static void handleError(Exception e, String msg)
		{
			error = true;
			logError(e, msg);
			SapiSpeech.speak("An error has occurred in the program. An error log has been generated in error.log located in your application data directory. Press enter to terminate the program.", SapiSpeech.SpeakFlag.interruptable);
			PlatformServices.Desktop.ShowMessage("An error has occured. A log has been generated.", "TDV.exe - Application Error",
						 MessageKind.error);
			menuNotifier.Set();
			SapiSpeech.enableJAWSHook();
			Environment.Exit(0);
		}
		public static void handleError(Exception e)
		{
			handleError(e, null);
		}
		public static void shutdown()
		{
			if (!Options.requestedShutdown)
			{
				Options.requestedShutdown = true;
				sThread = new Thread(shutdownThread);
				sThread.Start();
			}
		}

		private static void shutdownThread()
		{
			Interaction.terminateAllProjectors(true);
			SapiSpeech.cleanUp();
			System.Diagnostics.Trace.WriteLine("Ended all projectors.");
			if (music != null)
			{
				music.stopOgg();
				music = null;
				DSound.unloadSound(ref menuWrapSound);
				DSound.unloadSound(ref menuMoveSound);
				DSound.unloadSound(ref menuSelectSound);
			}
			DSound.cleanUp();
			DXInput.cleanUp();
			onlineMenuNotifier.Set();
			menuNotifier.Set();
			System.Environment.Exit(0);
		}

		/* If playing online, will return to the hangar,
		 * else will return to main menu of game.
		 * */
		public static void repop()
		{
			if (Options.isPlayingOnline)
			{
				onlineMenuNotifier.Set();
				// Once the server has ended the game it has put us back in the lobby already, where "disconnect me"
				// means leaving the server. Spectators used to be logged off that way when a game ended.
				if (Options.abortGame && !Options.serverEndedGame && !Client.closed)
					Client.sendCommand(CSCommon.cmd_disconnectMe);
				else if (!Options.serverEndedGame && !Client.closed) //Don't send a command if the server shut down.
					Client.sendCommand(CSCommon.cmd_deleteFromGame); //if serverEndedGame, client has already been removed from game so no need to send delete command, or player may be removed from server since game removes player anyway.
			}
			else //if not playing online.
				menuNotifier.Set();
		}

		/// <summary>
		/// Asks the host of a new online race for the track (from the server's list) and the laps.
		/// Returns false if they backed out.
		/// </summary>
		private static bool chooseOnlineRace(out String track, out int laps)
		{
			track = null;
			laps = 0;
			BinaryReader r;
			if (!Client.tryGetResponse(CSCommon.buildCMDString(CSCommon.cmd_raceTracks), out r))
				return false;
			String[] names, summaries;
			using (r)
			{
				int count = r.ReadInt16();
				names = new String[count];
				summaries = new String[count];
				for (int i = 0; i < count; i++)
				{
					names[i] = r.ReadString();
					summaries[i] = r.ReadString();
				}
			}
			if (names.Length == 0)
			{
				SapiSpeech.speak("This server has no race tracks.", SapiSpeech.SpeakFlag.interruptable);
				return false;
			}
			int choice = GenerateMenu("Choose the race track.", summaries, getServerItems());
			if (choice == -1)
				return false;
			String[] lapItems = new String[TrackFile.MaxLaps + 1];
			lapItems[0] = "The track's own number of laps";
			for (int i = 1; i <= TrackFile.MaxLaps; i++)
				lapItems[i] = i + (i == 1 ? " lap" : " laps");
			int lapChoice = GenerateMenu("How many laps?", lapItems, getServerItems());
			if (lapChoice == -1)
				return false;
			track = names[choice];
			laps = lapChoice;
			return true;
		}

		/// <summary>
		/// Asks the host of a new co-op strike which mission to fly: one of the server's, or (on servers that take them)
		/// one of the host's own from the mission editor, which the server sends to everyone who joins. Returns its
		/// name, or null if they backed out. ownMissionText is the mission's text when it's one of the host's own.
		/// skill is how good the host wants the enemies: 0 for what the mission says, or a StrikeMissionSpec.Skill plus 1.
		/// </summary>
		private static String chooseOnlineStrike(out String ownMissionText, out byte skill, out bool openPartway)
		{
			ownMissionText = null;
			skill = 0;
			openPartway = true;
			BinaryReader r;
			if (!Client.tryGetResponse(CSCommon.buildCMDString(CSCommon.cmd_strikeMissions), out r))
				return null;
			String[] names, summaries;
			using (r)
			{
				int count = r.ReadInt16();
				names = new String[count];
				summaries = new String[count];
				for (int i = 0; i < count; i++)
				{
					names[i] = r.ReadString();
					summaries[i] = r.ReadString();
				}
			}
			List<StrikeMissionSpec> mine = Client.serverTakesHostMissions ? StrikeMission.userMissions(null) : new List<StrikeMissionSpec>();
			if (names.Length == 0 && mine.Count == 0)
			{
				SapiSpeech.speak("This server has no strike missions.", SapiSpeech.SpeakFlag.interruptable);
				return null;
			}
			List<String> items = new List<String>(summaries);
			foreach (StrikeMissionSpec m in mine)
				items.Add("Your mission: " + StrikeEditorPresets.summary(m));
			int choice = GenerateMenu("Choose the mission. Everyone who joins flies it with you; a target one of you destroys is gone for all."
				+ (mine.Count > 0 ? " Your own missions are at the end: the server sends them to the others." : "")
				+ " Press Enter to start once your flight has joined.", items.ToArray(), getServerItems());
			if (choice == -1)
				return null;
			StrikeMissionSpec own = choice < names.Length ? null : mine[choice - names.Length];
			if (Client.serverHasStrikeSkill)
			{
				List<String> skills = new List<String> { "As the mission says" + (own != null ? ": " + own.enemySkill : "") };
				skills.AddRange(StrikeEditorPresets.SkillChoices);
				int level = GenerateMenu("How good should enemy ground targets and ships be, for everyone in the strike? Choppers and fighters go by the pilots the mission gives them.", skills.ToArray(), getServerItems());
				if (level == -1)
					return null;
				skill = (byte)level;
			}
			if (Client.serverHasStrikePartway)
			{
				int late = GenerateMenu("Can pilots join after the mission has started?", new String[] {
					"Yes, anyone can join",
					"No, only pilots who were in it at the start, if they lose their connection or leave"
				}, getServerItems());
				if (late == -1)
					return null;
				openPartway = late == 0;
			}
			if (own == null)
				return names[choice];
			if (skill > 0)
				own.enemySkill = (StrikeMissionSpec.Skill)(skill - 1);
			String text = own.toText(Client.serverHasStrikeRespawn, Client.serverHasStrikeRespawnTime, Client.serverHasStrikeJets, Client.serverHasStrikeAllies, Client.serverHasStrikeSkill, Client.serverHasStrikeChoppers, Client.serverHasStrikeRanks);
			String tooBig = !own.isBig ? null : StrikeRules.tooBigOnline(StrikeMissionSpec.parse(text), Client.serverHasStrikeBig);
			if (tooBig != null)
			{
				SapiSpeech.speak(tooBig, SapiSpeech.SpeakFlag.interruptable);
				return null;
			}
			String marks = StrikeRules.marksOnline(own, Client.serverHasStrikeMarks) ?? StrikeRules.areasOnline(own, Client.serverHasStrikeAreas)
				?? StrikeRules.unitsOnline(own, Client.serverHasStrikeUnits);
			if (marks != null)
			{
				SapiSpeech.speak(marks, SapiSpeech.SpeakFlag.interruptable);
				return null;
			}
			if (own.respawns != 0 && !Client.serverHasStrikeRespawn)
				SapiSpeech.speak("This server is an older version, so shot-down pilots can't respawn in this mission.", SapiSpeech.SpeakFlag.noInterrupt);
			else if (own.hasOwnRespawnTime && !Client.serverHasStrikeRespawnTime)
				SapiSpeech.speak("This server is an older version, so shot-down pilots wait 3 minutes to respawn in this mission.", SapiSpeech.SpeakFlag.noInterrupt);
			String changed = StrikeRules.onlineChanges(own, Client.serverHasStrikeJets, Client.serverHasStrikeSkill, Client.serverHasStrikeChoppers, Client.serverHasStrikeRanks, Client.serverHasStrikeAllies);
			if (changed != null)
				SapiSpeech.speak(changed, SapiSpeech.SpeakFlag.noInterrupt);
			ownMissionText = text;
			return own.name;
		}

		/// <summary>
		/// After a failed connection: if the server's key changed, or it stopped encrypting, explains the risk and asks
		/// whether to go ahead. Returns true if the player chose to (the old key is then forgotten).
		/// </summary>
		private static bool askToTrustServer(String ip)
		{
			String question;
			String goAhead;
			if (Client.lastSecurity == TDVNet.ConnectionSecurity.keyChanged)
			{
				question = "Warning: the server at " + ip + " has a different security key from last time. That's expected if the server was "
					+ "reinstalled or moved to a new machine, but it can also mean someone is trying to intercept your connection and read your password. "
					+ "Only continue if the server owner told you the key changed.";
				goAhead = "Trust the new key and connect";
			}
			else if (Client.lastSecurity == TDVNet.ConnectionSecurity.encryptionStopped)
			{
				question = "Warning: the server at " + ip + " used to encrypt connections, but this time it didn't. That can happen if the server "
					+ "went back to an older version, but it can also mean someone is trying to read your password. Only continue if the server owner "
					+ "told you about the change.";
				goAhead = "Connect without encryption";
			}
			else
			{
				return false;
			}
			int choice = GenerateMenu(question, new String[] { "Don't connect", goAhead });
			if (choice != 1)
				return false;
			Client.forgetServerKey(ip);
			SapiSpeech.playOrSpeakMenu(DSound.NSoundPath + "/c1.wav", "Please wait...");
			return true;
		}

		/// <summary>
		/// Asks for the call sign and password to log on to a server with, filling in what's saved. Returns false if
		/// the player backed out.
		/// </summary>
		private static bool askForLogin(String ip, out String callSign, out String password)
		{
			password = null;
			List<String> savedCallSigns = SavedServers.callSignsFor(ip);
			SapiSpeech.speak("Enter your call sign. This is how you'll be known on the server."
				+ (savedCallSigns.Count > 1 ? " Call signs you've used here, each with its password saved: " + String.Join(", ", savedCallSigns) + "." : ""),
				SapiSpeech.SpeakFlag.interruptable);
			callSign = (Common.mainGUI.receiveInput(SavedServers.callSignFor(ip), false, "Call sign") ?? "").Trim();
			if (callSign.Equals(""))
				return false;
			String savedPassword = SavedServers.passwordFor(ip, callSign);
			// With a saved password the player is logging on to their account, so don't talk about registering:
			// that read as if a new account was being made each time.
			SapiSpeech.speak(savedPassword.Length > 0
				? "Your saved password for " + callSign + " is filled in. Press Enter to log on."
				: "Enter your password. If your call sign isn't registered on this server yet, this registers it and saves your stats. Leave it blank to play as a guest. Don't use a password you use anywhere else.",
				SapiSpeech.SpeakFlag.interruptable);
			password = Common.mainGUI.receiveInput(savedPassword, true, "Password") ?? "";
			// ESCAPE goes back to the menu. Pressing ENTER on a blank password still plays as a guest.
			return !Common.mainGUI.inputCanceled;
		}

		public static void startGame()
		{
			if (Options.isPlayingOnline)
			{
				/* We will add the player's craft here by requesting a create, but all subsequent adds will be done by Client.
				 * Once all adds are complete, client will receive a startGame command from the server.
				 * */
				bool connected = false;
				String ip = SavedServers.chooseAddress(out bool askLogin);
				if (ip == null)
				{
					menuNotifier.Set();
					return;
				}
				String callSign, password;
				// A saved server logs on by itself with the last call sign and its saved password.
				SavedLogin automatic = askLogin ? null : SavedServers.automaticLoginFor(ip);
				if (automatic != null)
				{
					callSign = automatic.CallSign;
					password = automatic.Password;
					SapiSpeech.speak("Logging on as " + callSign + ".", SapiSpeech.SpeakFlag.noInterrupt);
				}
				else if (!askForLogin(ip, out callSign, out password))
				{
					menuNotifier.Set();
					return;
				}
				Options.ipOrDomain = ip;
				Options.callSign = callSign;
				Options.onlinePassword = password;
				Options.writeToFile();
				SapiSpeech.playOrSpeakMenu(DSound.NSoundPath + "/c1.wav", "Please wait...");
				connected = Client.connect(ip, callSign, password, 4444);
				if (!connected && askToTrustServer(ip))
					connected = Client.connect(ip, callSign, password, 4444);
				if (!connected && automatic != null
					&& (Client.getMessages() & (Client.LoginMessages.wrongCredentials | Client.LoginMessages.loginRefused)) != 0)
				{
					// The saved password no longer works (changed, or reset by an admin): ask, as before.
					if (!askForLogin(ip, out callSign, out password))
					{
						menuNotifier.Set();
						return;
					}
					Options.callSign = callSign;
					Options.onlinePassword = password;
					SapiSpeech.playOrSpeakMenu(DSound.NSoundPath + "/c1.wav", "Please wait...");
					connected = Client.connect(ip, callSign, password, 4444);
				}
				failedConnect = !connected;
				if (connected && Client.lastSecurity == TDVNet.ConnectionSecurity.unencrypted)
					SapiSpeech.speak("Note: this server doesn't encrypt connections, so your password could be read by someone on the same network. Ask the server owner to update the server.", SapiSpeech.SpeakFlag.noInterrupt);
				if (!connected && (Client.lastSecurity == TDVNet.ConnectionSecurity.keyChanged || Client.lastSecurity == TDVNet.ConnectionSecurity.encryptionStopped))
				{
					// Already explained, and the player chose not to connect.
				}
				else if (!connected)
				{
					// The server already said why if it answered.
					if (Client.loginTimedOut)
						SapiSpeech.speak("The server didn't answer your log on in time. It may be busy or restarting. Try again in a moment.", SapiSpeech.SpeakFlag.noInterrupt);
					else if ((Client.getMessages() & (Client.LoginMessages.wrongCredentials | Client.LoginMessages.loginRefused | Client.LoginMessages.badVersion)) == 0)
						SapiSpeech.playOrSpeakMenu(DSound.NSoundPath + "/c2.wav", "Could not connect. Check your connection and try again. If you are running a firewall, make sure it allows all connection attempts for Three-D Velocity.");
				}
				else
				{ //connected
					if (!String.IsNullOrEmpty(Client.loggedOnAs) && Client.loggedOnAs != callSign)
					{
						// The call sign was changed from another computer, so use the new one here from now on.
						SavedServers.renameCallSign(ip, callSign, Client.loggedOnAs);
						callSign = Client.loggedOnAs;
						Options.callSign = callSign;
						Options.writeToFile();
					}
					SavedServers.remember(ip, callSign, password, Client.serverName, Client.lastMessageOfTheDay);
					fadeMusic();
					buildOnlineMenu();
				} //if connected
				if (Options.requestedShutdown)
					return;
				//If got down here, wants to exit menu or the connection failed
				if (connected)
				{
					Client.closeConnection();
					fadeMusic(); //hangar music
					SapiSpeech.playOrSpeakMenu(DSound.NSoundPath + "/c4.wav", "You have left the hangar");
				}
				menuNotifier.Set();
				return;
			} //if playing online

			CombatRecorder.begin(); // a new mission: the combat log starts afresh
			if (Mission.isMission && !Mission.enterMissionMode())
			{
				menuNotifier.Set(); // back to the main menu
				return;
			}
			//Initialize mission mode in case we need to start some music for a mode
			startMusic();
			System.Diagnostics.Trace.WriteLine("started music");
			Track t = null;
			int i = 0;
			if (!Mission.isMission && Options.isStrikeMission)
			{
				// A strike mission: the player's jet and the mission file's objects instead of computer jets.
				t = new Track(Options.currentTrack);
				StrikeMission.populate(Interaction.holderAt(0), t);
			}
			else if (!Mission.isMission)
			{
				t = new Track(Options.currentTrack);
				Holder h = Interaction.holderAt(0);
				int jets = (Options.mode == Options.Modes.testing || Options.mode == Options.Modes.training || TrackEditor.testFlightAlone) ? 1
					: Options.isPracticeRange ? PracticeRange.TargetCount + 1
					: getRandom(5, (Options.autoPlay) ? 7 : 5);
				for (i = 1; i <= jets; i++)
				{
					string name = null;
					if (i == 1)
						name = "o";
					else
						name = ((Options.mode == Options.Modes.deathMatch) ? "f" : "r") + (i - 1);
					Aircraft v = new Aircraft(0, 1500, name, (Options.autoPlay) ? true : (i > 1), t);
					if (Common.ACBMode && !Options.autoPlay)
						v.startAtHeight(15000);
					h.add(v);
					if (name == "o")
						Mission.player = (MissionObjectBase)Interaction.objectAt(v.id);
				}
			}
			else if (!Options.loadedFromMainMenu)
			{ //if mission mode
			  //If loading mission from main menu, all objects already exist. This code will create duplicate players otherwise.
				if (Options.mode == Options.Modes.racing)
				{
					SelfVoice.nStop = false;
					SelfVoice.NLS(DSound.NSoundPath + "/race.wav&#" + (Mission.racesComplete + 1));
					SelfVoice.nStop = true;
					GameFlow.selectTrack();
					t = new Track(Options.currentTrack);
					Holder h = Interaction.holderAt(0);
					for (i = 1; i <= Common.getRandom(2, 7); i++)
					{
						string name = null;
						if (i == 1)
							name = "o";
						else
						{
							name = "r" + (i - 1);
							Mission.pointsWorth++;
						}
						Projector a = null;
						h.add(a = new Aircraft(0, 1500, name, i > 1, t));
						if (name == "o")
							Mission.player = (MissionObjectBase)Interaction.objectAt(a.id);
					} //for random projector count
				} //if mode=racing

				if (Options.mode == Options.Modes.deathMatch)
				{
					SelfVoice.nStop = false;
					SelfVoice.NLS(DSound.NSoundPath + "/deathmatch.wav&#" + (Mission.deathMatchesComplete + 1));
					SelfVoice.nStop = true;
					t = new Track(Options.currentTrack);
					Holder h = Interaction.holderAt(0);
					for (i = 1; i <= Common.getRandom(2, 7); i++)
					{
						string name = null;
						if (i == 1)
							name = "o";
						else
						{
							name = "f" + (i - 1);
							Mission.pointsWorth++;
						}
						MissionObjectBase player = null;
						h.add(player = new Aircraft(0, 1500, name, i > 1, t));
						if (name == "o")
							Mission.player = (MissionObjectBase)Interaction.objectAt(player.id);
					}
				} //if deathmatch
				if (Options.mode == Options.Modes.mission)
					Interaction.holderAt(0).add(Mission.player = new Aircraft(0, 1500, "o", false, new Track(Options.currentTrack)));
			} //if mission

			if (!Options.loadedFromMainMenu)
				Interaction.holderAt(0).add(Mission.landingBeacon = new LandingBeacon());
			Options.loadedFromMainMenu = false;
			if (Options.isPracticeRange)
			{
				long[] lockKey = KeyMap.getKey(Aircraft.Action.registerLock), fireKey = KeyMap.getKey(Aircraft.Action.fireWeapon), helpKey = KeyMap.getKey(Aircraft.Action.keyHelp);
				Tutorial.IControlScheme touch = Tutorial.Controls.overrideScheme; // a phone has gestures instead of keys
				SapiSpeech.speak(touch != null ? PracticeRange.introduction(touch.describe(Aircraft.Action.nextTarget), touch.describe(Aircraft.Action.fireWeapon), null)
					: PracticeRange.introduction(lockKey == null ? null : KeyHelp.assignmentName(lockKey[0], lockKey[1]),
					fireKey == null ? null : KeyHelp.assignmentName(fireKey[0], fireKey[1]),
					helpKey == null ? null : KeyHelp.assignmentName(helpKey[0], helpKey[1])), SapiSpeech.SpeakFlag.interruptable);
				PracticeRange.startedAtMs = Environment.TickCount64;
			}
			if (Options.isStrikeMission)
			{
				SapiSpeech.speak(StrikeMission.briefingText(), SapiSpeech.SpeakFlag.interruptable);
				StrikeMission.startClock(); // the clock starts once the briefing is over
			}
			//all projectors are registered and ready to go, so start them.
			Interaction.startAllThreads();
		}

		/// <summary>
		///  Game loop for checking for key presses in online mode.
		/// </summary>
		private static void buildOnlineMenu()
		{
			String menuIntro = Common.returnSvOrSr(() => "c3.wav", () => "You're now in the hangar.", Options.menuVoiceMode);
			// Items starting with "@" have no recording yet, so self-voiced menus read them with speech.
			String statsItem = Client.serverHasStats ? "Stats and leaderboards" : "";
			String adminItem = Client.isAdmin && Client.serverHasStats ? "Server admin (also F3)" : "";
			String[] topLevelMenu = Common.returnSvOrSr(() => new string[] { "menuc_1.wav", "menuc_2.wav", "menuc_3.wav",
				(Options.preorder) ? "menuc_4.wav":"",
				statsItem.Length > 0 ? "@" + statsItem : "", "menuc_6.wav", "menuc_7.wav",
				adminItem.Length > 0 ? "@" + adminItem : "", "@Choose your jet", "@Who's online", "@Combat log"
			}, () => new string[] { "Connect to the free-for-all game", "Connect to an existing game", "Start a new game",
				"", statsItem, "Join chat room", "Create chat room", adminItem, "Choose your jet", "Who's online", "Combat log"
			}, Options.menuVoiceMode);
			bool exitOnline = false;
			bool startedMusic = false;
			int choice = 0;
			while (!exitOnline)
			{
				Interaction.clearData(false);

				while (!exitOnline)
				{
					if (!Client.askForSpectator())
					{
						if (!startedMusic)
						{
							startMusic(DSound.SoundPath + "/ms6.ogg");
							startedMusic = true;
						}
					} //if doesn't want spectator

					if (DXInput.isFirstPress(Key.Escape) && confirmLogOut())
					{
						exitOnline = true;
						break;
					}

					// Shot down in a death match where pilots come back: straight back in, unless they press Escape.
					bool respawned = OnlineRules.respawnPending && OnlineRules.tryRespawn();
					if (respawned)
						choice = RespawnChoice;
					else if (!Client.spectatorPending)
						choice = Common.returnSvOrSr(() => sVGenerateMenu(menuIntro, topLevelMenu, getServerItems()), () => GenerateMenu(menuIntro, topLevelMenu, getServerItems()), Options.menuVoiceMode);
					else
						choice = 0; //enter FFA
					if (choice != RespawnChoice)
						OnlineRules.rule = OnlineRules.Rule.lastStanding; // a new game: the server says its rule if it has one
					menuIntro = null; //Only say menu prompt first time user enters hangar
					switch (choice)
					{
						case RespawnChoice:
							Interaction.inOnlineGame = true;
							break;

						case 0: //join FFA
								// Servers with both kinds ask which; a pilot going back in to watch keeps the one they were in.
							if (Client.serverHasTwoFreeForAlls && !Client.spectatorPending && !chooseFreeForAll())
								break;
							Client.joinFFA();
							break;

						case 1: //Join an open game	
							BinaryReader gResp;
							if (!Client.tryGetResponse(CSCommon.buildCMDString(CSCommon.cmd_requestGameList), out gResp))
								break; // The server didn't answer; the online session has ended.
							int listLength = gResp.ReadInt16();
							if (listLength == 0)
							{
								SapiSpeech.playOrSpeakMenu(DSound.NSoundPath + "/ng.wav", "No games available");
								break;
							}

							//for menu, we just need the description;
							//the ID is sent by the client to the server but is irrelevant to the user.
							String[] menu = new String[listLength];
							GameInfoArgs[] gamesList = new GameInfoArgs[listLength];
							for (int k = 0; k < listLength; k++)
							{
								gamesList[k] = new GameInfoArgs(gResp.ReadString(), gResp.ReadString(), gResp.ReadInt32());
								menu[k] = gamesList[k].getDescription();
							}
							int option = GenerateMenu("", menu, getServerItems());
							//Next, send the ID to the server.
							//This is the id of the game we want to connect to.
							if (option == -1)
								break;
							Options.mode = gamesList[option].getGameType();
							int entryMode = Client.getEntryMode();
							if (entryMode == -1)
								break;
							int team = -1;
							BinaryReader resp = null;
							Client.gameHost = false; // someone else's game
							Interaction.enteringOnlineGame();
							if (Options.mode == Options.Modes.teamDeath)
							{ //if not spectator
								if (entryMode != 1)
								{ //if not spectator
								  // Recorded-only before; screen reader menus now get text (same order as Projector.TeamColors).
									team = returnSvOrSr(() => sVGenerateMenu("menuc_3_2_i.wav", new String[] { "menuc_3_2_1.wav", "menuc_3_2_2.wav",
						  "menuc_3_2_3.wav", "menuc_3_2_4.wav"}, getServerItems()),
										() => GenerateMenu("Choose your team.", new String[] { "Blue", "Green", "Red", "Yellow" }, getServerItems()),
										Options.menuVoiceMode);
									if (team == -1)
										break;
									Options.team = (Projector.TeamColors)team;
								} //if ! spectator
								Client.tryGetResponse(CSCommon.buildCMDString(CSCommon.cmd_joinGame, (byte)3, gamesList[option].getId(), team, entryMode), out resp);
							}
							else // no team death
								 // The server will return true if the player has been added to the game.
								Client.tryGetResponse(CSCommon.buildCMDString(CSCommon.cmd_joinGame, (byte)2, gamesList[option].getId(), entryMode), out resp);
							if (resp != null && resp.ReadBoolean())
								Interaction.inOnlineGame = true;
							break;

						case 2: //create game (we become its host only once it's really created, below)
								// "@" items have no recording, so self-voiced menus read them with speech.
							List<String> createSv = new List<String> { "menuc_3_1.wav", "menuc_3_2.wav" };
							List<String> createNames = new List<String> { "Death match", "Team death" };
							if (Client.serverHasRacing)
							{
								createSv.Add("@Race");
								createNames.Add("Race");
							}
							if (Client.serverHasCoopStrike)
							{
								createSv.Add("@Co-op strike mission");
								createNames.Add("Co-op strike mission");
							}
							int t = Common.returnSvOrSr(() => sVGenerateMenu("", createSv.ToArray(), getServerItems()),
								() => GenerateMenu("", createNames.ToArray(), getServerItems()), Options.menuVoiceMode); ;
							if (t == -1)
								break;
							if (createNames[t] == "Co-op strike mission")
								t = 3; // the menu skips Race on servers without racing
							if (!JetMenu.askJetRule()) // any jet, or everyone flies the host's
								break;
							bool inGame = true;
							Interaction.enteringOnlineGame();
							Client.sendMissileGuidance(); // the host's missile guidance applies to the game
							switch (t)
							{
								case 0: //create one-on-one game
										// How it's scored: last jet standing (as before), timed, or a kill target.
									if (!OnlineRules.choose(out OnlineRules.Rule scoring, out int scoringMinutes, out int scoringKills))
									{
										inGame = false;
										break;
									}
									Options.mode = Options.Modes.oneOnOne;
									Client.gameHost = true;
									Client.sendData(Client.serverKnowsRealisticFlight
										? CSCommon.buildCMDString(CSCommon.cmd_createGame, (byte)1, (int)Options.Modes.oneOnOne, Options.realisticFlight)
										: CSCommon.buildCMDString(CSCommon.cmd_createGame, (byte)1, (int)Options.Modes.oneOnOne));
									if (Client.serverHasScoring && scoring != OnlineRules.Rule.lastStanding)
										Client.sendData(CSCommon.buildCMDString(CSCommon.cmd_setGameRules, (byte)scoring, scoringMinutes, scoringKills));
									break;

								case 1: //create team death
									Options.mode = Options.Modes.teamDeath;
									int color = Common.returnSvOrSr(() => sVGenerateMenu("menuc_3_2_i.wav", new String[] { "menuc_3_2_1.wav", "menuc_3_2_2.wav", "menuc_3_2_3.wav", "menuc_3_2_4.wav" }, getServerItems()), () => GenerateMenu("What team would you like to play on?", new string[] { "Blue team", "Green team", "Red team", "Yellow team" }, getServerItems()), Options.menuVoiceMode);
									if (color == -1)
									{
										inGame = false;
										break;
									}
									Options.team = (Projector.TeamColors)color;
									Client.gameHost = true;
									Client.sendData(Client.serverKnowsRealisticFlight
										? CSCommon.buildCMDString(CSCommon.cmd_createGame, (byte)2, (int)Options.Modes.teamDeath, color, Options.realisticFlight)
										: CSCommon.buildCMDString(CSCommon.cmd_createGame, (byte)2, (int)Options.Modes.teamDeath, color));
									break;

								case 2: //create a race
									String raceTrack;
									int raceLaps;
									if (!chooseOnlineRace(out raceTrack, out raceLaps))
									{
										inGame = false;
										break;
									}
									Options.mode = Options.Modes.onlineRace;
									Client.gameHost = true;
									Client.sendData(CSCommon.buildCMDString(CSCommon.cmd_createGame, (byte)1, (int)Options.Modes.onlineRace, Options.realisticFlight, raceTrack, (byte)raceLaps));
									break;

								case 3: //create a co-op strike
									String strikeName = chooseOnlineStrike(out String ownMissionText, out byte strikeSkill, out bool openPartway);
									if (strikeName == null)
									{
										inGame = false;
										break;
									}
									Options.mode = Options.Modes.onlineStrike;
									Client.gameHost = true;
									Client.sendData(Client.serverHasStrikePartway
										? CSCommon.buildCMDString(CSCommon.cmd_createGame, (byte)1, (int)Options.Modes.onlineStrike, Options.realisticFlight, strikeName, ownMissionText ?? "", strikeSkill, openPartway)
										: ownMissionText != null
										? CSCommon.buildCMDString(CSCommon.cmd_createGame, (byte)1, (int)Options.Modes.onlineStrike, Options.realisticFlight, strikeName, ownMissionText)
										: strikeSkill > 0 // only on servers that know it
										? CSCommon.buildCMDString(CSCommon.cmd_createGame, (byte)1, (int)Options.Modes.onlineStrike, Options.realisticFlight, strikeName, "", strikeSkill)
										: CSCommon.buildCMDString(CSCommon.cmd_createGame, (byte)1, (int)Options.Modes.onlineStrike, Options.realisticFlight, strikeName));
									break;
							} //switch
							if (inGame)
								Interaction.inOnlineGame = true;
							break;

						case 3: //store
							String[] sOptions = new String[] { "menuc_4_1.wav", "menuc_4_2.wav" };
							String[] sNames = new String[] { "Buy add-ons", "My add-ons" };
							int sIndex = 0;
							while ((sIndex = returnSvOrSr(() => sVGenerateMenu(null, sOptions), () => GenerateMenu("Store", sNames), Options.menuVoiceMode)) != -1)
							{
								switch (sIndex)
								{
									case 0: //view add-ons
										ViewAddOnArgs[] vA = null;
										String[] vA2 = null;
										String vPrompt = null;
										BinaryReader viewAddOns;
										if (!Client.tryGetResponse(CSCommon.buildCMDString(CSCommon.cmd_viewAddOns), out viewAddOns))
											break;
										using (viewAddOns)
										{
											vA = new ViewAddOnArgs[viewAddOns.ReadInt16()];
											if (vA.Length == 0)
												break;
											vPrompt = String.Format("You have {0} valor points to spend", viewAddOns.ReadInt32());
											vA2 = new String[vA.Length];
											for (int vI = 0; vI < vA.Length; vI++)
											{
												vA[vI] = new ViewAddOnArgs(viewAddOns.ReadInt32(), viewAddOns.ReadString());
												vA2[vI] = vA[vI].getDescription();
											}
										} //using
										int vO = GenerateMenu(vPrompt, vA2, getServerItems());
										if (vO == -1)
											break;
										BinaryReader vResp;
										if (!Client.tryGetResponse(CSCommon.buildCMDString(CSCommon.cmd_buyAddOn, vA[vO].getId()), out vResp))
											break;
										using (vResp)
										{
											if (!vResp.ReadBoolean())
												SapiSpeech.speak(vResp.ReadString(), SapiSpeech.SpeakFlag.noInterrupt);
										} //using
										break;

									case 1: //browse my add-ons
										ViewAddOnArgs[] vMA = null;
										String[] vMA2 = null;
										short myAddonsLength = 0;
										BinaryReader vMReader;
										if (!Client.tryGetResponse(CSCommon.buildCMDString(CSCommon.cmd_viewMyAddOns), out vMReader))
											break;
										using (vMReader)
										{
											myAddonsLength = vMReader.ReadInt16();
											if (myAddonsLength == 0)
												break;

											vMA = new ViewAddOnArgs[myAddonsLength];
											vMA2 = new String[vMA.Length];
											for (int vMI = 0; vMI < vMA.Length; vMI++)
											{
												vMA[vMI] = new ViewAddOnArgs(vMReader.ReadInt32(), vMReader.ReadString(), vMReader.ReadBoolean(), vMReader.ReadBoolean(), vMReader.ReadBoolean(), vMReader.ReadBoolean());
												vMA2[vMI] = vMA[vMI].getDescription();
											}
										} //using
										int vMO = (myAddonsLength != 0) ? GenerateMenu(null, vMA2, getServerItems()) : -1;
										if (vMO == -1)
											break;
										int vMO2 = 0;
										String[] vMA3 = new String[] { "", "" };
										String[] vMA3Names = new String[] { "", "" };
										if (vMA[vMO].isEnabledOrDisabledType())
										{
											vMA3[0] = (vMA[vMO].showEnableText()) ? "a4.wav" : "a3.wav";
											vMA3Names[0] = (vMA[vMO].showEnableText()) ? "Turn on" : "Turn off";
										}
										else
										{
											if (vMA[vMO].showDecrement())
											{
												vMA3[0] = "a1.wav";
												vMA3Names[0] = "Decrease";
											}
											if (vMA[vMO].showIncrement())
											{
												vMA3[1] = "a2.wav";
												vMA3Names[1] = "Increase";
											}
										}
										if (vMA3[0] == "" && vMA3[1] == "")
											break; // nothing to change (the menu would have nothing to stop on)
										vMO2 = returnSvOrSr(() => sVGenerateMenu(null, vMA3, getServerItems()),
											() => GenerateMenu(vMA2[vMO], vMA3Names, getServerItems()), Options.menuVoiceMode);
										if (vMO2 == -1)
											break;
										//First, if this is a type "d" add-on and showEnabled is true then we'll enable the add-on,
										//otherwise disable it
										if (vMO2 == 0)
											Client.sendCommand((vMA[vMO].showEnableText()) ? CSCommon.cmd_incAddOn : CSCommon.cmd_decAddOn, vMA[vMO].getId());
										else
											Client.sendCommand(CSCommon.cmd_incAddOn, vMA[vMO].getId());
										break;
								} //switch
							} //while in store
							break;
						case 4: //stats and leaderboards
							ServerMenus.statsMenu();
							break;

						case 5: //join chat room
							Interaction.enteringOnlineGame();
							joinChatRoom();
							break;

						case 6: //create chat room
							Interaction.enteringOnlineGame();
							createChatRoom();
							break;

						case 7: //server admin
							ServerMenus.adminMenu();
							break;

						case 8: // choose your jet (sent to the server for the next game)
							JetMenu.choose();
							break;

						case 9: // who's online: the same list as W, for phones and gamepads, which have no W
							Client.whoIs();
							break;

						case 10: // the kills and damage of the last game (Dec 2026)
							CombatRecorder.show();
							break;

						default: // Escape in the hangar menu: log out, if they mean it
							exitOnline = confirmLogOut();
							break;
					} //switch choice
					if (Interaction.inOnlineGame || Interaction.inChat)
					{
						fadeMusic();
						startMusic();
						startedMusic = false;
						if (Options.entryMode == 1) //Throw game into capturing loop--usually done by
							Interaction.waitForPlayers(); //requestCreate, but spectators don't receive this command.
						Client.spectatorPending = false;
						onlineMenuNotifier.WaitOne();
						Interaction.inOnlineGame = false;
						Interaction.inChat = false;
						fadeMusic();
						break; //Came out of game so go back to parent loop for data clearing.
					}
					if (Client.closed || Options.requestedShutdown)
						exitOnline = true;
				} //while loop for menu
				  //Condition below won't be hit in the above loop if we're in a game and ALT+F4 is pressed to close it, so we need it
				  //here in case the child loop breaks so we will still hit this condition.
				if (Client.closed || Options.requestedShutdown)
					exitOnline = true;
			} //parent loop to control data clearing
		}


		/// <summary>
		/// Asks before leaving the server from the hangar, so a stray Escape doesn't log the player out. True to log
		/// out. No question if the connection is already gone or the game is closing.
		/// </summary>
		private static bool confirmLogOut()
		{
			if (Client.closed || Options.requestedShutdown)
				return true;
			return GenerateMenu("Are you sure you want to log out?", new String[] { "No", "Yes" }) == 1;
		}

		/// <summary>The hangar's "choice" when a shot-down pilot goes straight back into their game.</summary>
		private const int RespawnChoice = 1000;

		/// <summary>
		/// Asks which free-for-all to join, realistic or classic flight, starting on the player's own Realistic flight
		/// setting. Returns false if the player pressed Escape.
		/// </summary>
		private static bool chooseFreeForAll()
		{
			// Neither choice has a recording, so both voice modes speak this menu.
			string[] items = { "Realistic flight free for all", "Classic flight free for all" };
			int index = GenerateMenu("Which free for all?", items, Options.realisticFlight ? 0 : 1, getServerItems());
			if (index == -1)
				return false;
			Client.ffaRealistic = index == 0;
			return true;
		}

		public static void fadeMusic(bool stop)
		{
			// Closing the game frees the sound engine while a menu may still be fading the music.
			if (Options.requestedShutdown)
				return;
			float v;
			while ((v = DSound.getVolumeOfMusic()) > ((stop) ? 0.0f : 0.25f))
			{ //don't completely fade if not stopping
				if (Options.requestedShutdown)
					return;
				DSound.setVolumeOfMusic(v - volumeFadeValue);
				Thread.Sleep(100);
			}
			if (stop)
				music.stopOgg();
		}

		//Fades and stops music before starting new track
		public static void fadeMusic()
		{
			fadeMusic(true);
		}

		public static void restoreMusic()
		{
			float v;
			while ((v = DSound.getVolumeOfMusic()) < musicVolume)
			{
				DSound.setVolumeOfMusic(v + volumeFadeValue);
				Thread.Sleep(100);
			}
			DSound.setVolumeOfMusic(musicVolume);
		}


		//returns either on or off depending on the boolean value supplied
		public static string getOnOffStatus(bool value)
		{
			if (!value)
				return ("off");
			return ("on");
		}

		//Returns true if this game is a full version;
		//false otherwise
		public static bool isRegistered()
		{
			return true;
		}

		public static bool isLicensedForCurrentVersion()
		{
			return true;
		}

		public static String getLicensedName()
		{
			return "Opensource";
		}

		public static String getLicensedID()
		{
			return "";
		}

		public static bool isValidLicense()
		{
			return (isRegistered() && isLicensedForCurrentVersion());
		}



		public static void startMusic()
		{
			bool changedMusic = false;
			if (Options.isRacing)
			{
				music = DSound.loadMusicFile(DSound.SoundPath + "/ms2-1.ogg", DSound.SoundPath + "/ms2-2.ogg");
				changedMusic = true;
			}
			if (Options.mode == Options.Modes.deathMatch || Options.mode == Options.Modes.testing)
			{
				music = DSound.loadMusicFile(DSound.SoundPath + "/ms3.ogg");
				changedMusic = true;
			}
			if (Options.mode == Options.Modes.freeForAll || Options.mode == Options.Modes.oneOnOne || Options.mode == Options.Modes.teamDeath)
			{
				music = DSound.loadMusicFile(DSound.SoundPath + "/ms7.ogg");
				changedMusic = true;
			}
			if (Options.mode == Options.Modes.mission)
			{
				if (Mission.isJuliusFight)
				{
					if (Options.isLoading)
						fadeMusic();
					music = DSound.loadMusicFile(DSound.SoundPath + "/ms4-3.ogg");
					changedMusic = true;
				}
				// The discovery stage only means the Chase/Trask brawl is coming up; the brawl music
				// must wait for the brawl itself, or loading a save made before it plays the wrong music.
				if (!changedMusic
					&& Mission.missionNumber == Mission.Stage.discovery
					&& Interaction.isBrawling)
				{
					if (Options.isLoading)
						fadeMusic();
					music = DSound.loadMusicFile(DSound.SoundPath + "/ms8.ogg");
					changedMusic = true;
				}
				if (!changedMusic && Mission.missionNumber == Mission.Stage.gameEnd && Mission.fightType == Interaction.FightType.lastFight1)
				{
					music = DSound.loadMusicFile(DSound.SoundPath + "/ms8.ogg");
					changedMusic = true;
				}

				if (!changedMusic && Mission.missionNumber == Mission.Stage.gameEnd && Mission.fightType == Interaction.FightType.lastFight2)
				{
					music = DSound.loadMusicFile(DSound.SoundPath + "/ms9.ogg");
					changedMusic = true;
				}

				if (!changedMusic && Mission.missionNumber == Mission.Stage.gameEnd && Mission.fightType == Interaction.FightType.lastFight3)
				{
					music = DSound.loadMusicFile(DSound.SoundPath + "/ms10.ogg");
					changedMusic = true;
				}


				if (!changedMusic
					&& Mission.missionNumber <= Mission.Stage.powerPlant)
				{
					if (Options.isLoading)
						fadeMusic();
					music = DSound.loadMusicFile(DSound.SoundPath + "/ms4-1.ogg");
					changedMusic = true;
				}
				if (!changedMusic
					&& Mission.missionNumber >= Mission.Stage.chopperFight)
				{
					if (Options.isLoading)
						fadeMusic();
					music = DSound.loadMusicFile(DSound.SoundPath + "/ms4-2.ogg");
					changedMusic = true;
				}
			}
			if (changedMusic)
			{
				DSound.setVolumeOfMusic(musicVolume);
				music.play(true);
			}
		}

		public static void startMusic(String filename, float musicVolume)
		{
			DSound.setVolumeOfMusic(musicVolume);
			if (music != null)
				music.stopOgg();
			music = DSound.loadMusicFile(filename);
			music.play(true);
		}

		public static void startMusic(String filename)
		{
			startMusic(filename, musicVolume);
		}

		private static String saveFile(int slot)
		{
			return Addendums.File.appPath + String.Format("/mission_save{0}.tdv", slot);
		}

		/// <summary>When the game in a slot was saved, or null if the slot is empty.</summary>
		public static DateTime? savedAt(int slot)
		{
			String file = saveFile(slot);
			return File.Exists(file) ? File.GetLastWriteTime(file) : (DateTime?)null;
		}

		public static void saveGame(int slot)
		{
			if (!Interaction.holderAt(1).waitForHault())
				throw new IOException("The weapons didn't stop in time. Try again in a moment.");
			StorySave.replace(saveFile(slot), w =>
			{
				w.Write(float.Parse(applicationVersion, CultureInfo.InvariantCulture.NumberFormat));
				Mission.save(w);
				w.Write(Interaction.length);
				//Only save objects; don't save projectiles,
				//since each object will save its own projectiles.
				foreach (String s in Interaction.getAllNonWeaponIDs())
					Interaction.objectAt(s).save(w);
			});
			// The jet type goes in a file of its own, so the save format (and older saves) stay as they were.
			try
			{
				File.WriteAllBytes(jetSaveFile(slot), new byte[] { ((Mission.player as Aircraft)?.jet ?? Jets.byId(Options.jetType)).Id });
			}
			catch (Exception e)
			{
				logError(e, "Couldn't save the jet type with the game; it will load as the original jet.");
			}
		}

		/// <summary>Where the jet type of a saved game is kept, next to mission_save{slot}.tdv.</summary>
		private static String jetSaveFile(int slot)
		{
			return Addendums.File.appPath + String.Format("/mission_save{0}.jet", slot);
		}

		/// <summary>Loads a saved story. Returns false, leaving any game in progress as it was, if it can't be loaded.</summary>
		public static bool loadGame(int slot)
		{
			byte[] data;
			try
			{
				data = File.ReadAllBytes(saveFile(slot));
			}
			catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
			{
				System.Diagnostics.Trace.WriteLine("Couldn't read the saved game: " + e.Message);
				return false;
			}
			if (!StorySave.isWhole(data))
				return false;
			Common.mainGUI.startWaitCursor();
			try
			{
				return loadGame(slot, data);
			}
			finally
			{
				inFile = null;
				Options.initializingLoad = false;
				Options.isLoading = false;
				Common.mainGUI.stopWaitCursor();
			}
		}

		private static bool loadGame(int slot, byte[] data)
		{
			String name = null;
			System.Diagnostics.Trace.WriteLine("Entering load game...");
			Options.isLoading = true;
			Options.initializingLoad = true;
			Holder h = Interaction.holderAt(1);
			if (h.isRunning())
			{ //could be loading from main menu
				System.Diagnostics.Trace.WriteLine("Weapons holder running");
				if (!h.stopped && !h.waitForHault())
					return false;
				h.clear(); //clear all the weapons here since options menu does not wait for clear
				System.Diagnostics.Trace.WriteLine("Weapons cleared.");
			}
			Interaction.holderAt(0).clear();
			//If loading from main menu, following objects will be null
			//These objects will not be completely unloaded and reloaded, or this will break object references.
			/*
			if (Mission.player == null)
				Mission.player = new Aircraft(0, 1500, "o", false, new Track(Options.currentTrack));
			Interaction.holderAt(0).add(Mission.player);
			if (Mission.landingBeacon == null)
				Mission.landingBeacon = new LandingBeacon();
				Interaction.holderAt(0).add(Mission.landingBeacon);
			if (Mission.island == null)
				Mission.island = new Island();
				Interaction.holderAt(0).add(Mission.island);
			 * */
			if (!Options.loadedFromMainMenu)
				Mission.player.stopRequestingTerminate();
			Options.initializingLoad = false;

			inFile = new BinaryReader(new MemoryStream(data, false)); // the very bytes that were checked
			version = inFile.ReadSingle();
			System.Diagnostics.Trace.WriteLine("Loaded version " + version);
			// Games saved before jet types have no jet file and were flown in the original jet.
			Jets.loadedGameJet = Jets.Original;
			try
			{
				if (File.Exists(jetSaveFile(slot)))
				{
					byte[] jetBytes = File.ReadAllBytes(jetSaveFile(slot));
					if (jetBytes.Length > 0)
						Jets.loadedGameJet = Jets.byId(jetBytes[0]);
				}
			}
			catch (Exception e)
			{
				logError(e, "Couldn't read the saved jet type; loading the original jet.");
			}
			Mission.load();
			System.Diagnostics.Trace.WriteLine("During load, missionNumber is " + Mission.missionNumber);

			int numObj = inFile.ReadInt32();
			System.Diagnostics.Trace.WriteLine("Objects to load is " + numObj);
			Interaction.resetObjectCount();
			for (int i = 1; i <= numObj; i++)
			{
				name = inFile.ReadString();
				System.Diagnostics.Trace.WriteLine("Loading " + name);
				Projector p = null;
				if (!Options.loadedFromMainMenu)
				{
					/*If this is an in-game load, we will not reload the player object,
					 * otherwise this will break object references since the player calls load. We don't want
					 * a ghost object.
					 * */
					if (name.Equals("o"))
					{
						(Mission.player as Aircraft)?.applyJet(Jets.loadedGameJet);
						Mission.player.load();
						p = Mission.player;
					}
					else //Not player
						p = Mission.createNewObject(name);
				}
				else //Loading from mainmenu, so we can recreate all objects safely.
					p = Mission.createNewObject(name);
				if (p == null)
					throw new NullReferenceException("Null object during load, name = " + name);
				if (name.Equals("o") && Options.loadedFromMainMenu || !name.Equals("o"))
					p.load();
				Interaction.holderAt(0).add(p);
			} //for number objects
			Jets.loadedGameJet = null;

			if (Mission.isJuliusFight)
				Mission.refueler.setJuliusHoverPosition();
			startMusic();
			System.Diagnostics.Trace.WriteLine("Done loading.");
			return true;
		}

		//Returns formatted String representation of String sector.
		//The return value can be fed to the self-voicing API directly for processing.
		//Parameter should be in form "r,c"
		public static String sectorToString(String sec)
		{
			StringBuilder str = new StringBuilder();
			str.Append("sec.wav");
			//if given uncharted sector to translate,
			//return sec
			if (sec.Equals(""))
				return (str.ToString());
			char[] strchr = sec.ToCharArray();
			int index = 0;
			while (index < sec.Length)
			{
				if (strchr[index] != ',')
					str.Append("&" + DSound.NSoundPath + "/s_"
						+ strchr[index] + ".wav");
				else
					break; //comma
				index++;
			} //while
			str.Append("&#"
	+ sec.Split(',')[1]);

			return (str.ToString());
		}

		//We load license into byte array since it
		//doesn't seem as if Reactor closes the file
		//after it is done reading.
		//This would cause occasionalc orruption.
		private static void initializeRegistration()
		{
			loadedReg = true;
		}

		public static String cultureNeutralRound(float value, int precision)
		{
			return Convert.ToString(Math.Round(value, precision), CultureInfo.InvariantCulture);
		}

		public static String cultureNeutralRound(float value)
		{
			return Convert.ToString(value, CultureInfo.InvariantCulture);
		}

		public static float cultureNeutralRound(String value)
		{
			return Convert.ToSingle(value, CultureInfo.InvariantCulture);
		}


		/// <summary>
		/// Gets a random item from the array that is not a blank option.
		/// </summary>
		/// <param name="choices">An array of Strings from which to choose an item.</param>
		/// <returns>The index of the chosen item.</returns>
		public static int getRandomItem(params String[] choices)
		{
			int max = choices.Length - 1;
			String choice = null;
			int item = 0;
			do
			{
				choice = choices[item = getRandom(0, max)];
			} while (choice.Equals(""));
			return item;
		}

		public static void increaseMusicVolume()
		{
			DSound.setVolumeOfMusic(DSound.getVolumeOfMusic() + volumeIncrementValue);
			musicVolume = DSound.getVolumeOfMusic();
			Options.writeToFile();
		}
		public static void decreaseMusicVolume()
		{
			DSound.setVolumeOfMusic(DSound.getVolumeOfMusic() - volumeIncrementValue);
			musicVolume = DSound.getVolumeOfMusic();
			Options.writeToFile();
		}

		/// <summary>
		/// Puts back the game sound and voice chat volumes saved in audio.cfg. Called once the sound device is open.
		/// </summary>
		public static void applySavedVolumes()
		{
			AudioSettings s = AudioSettings.Current;
			if (s == null)
				return;
			DSound.setUserSoundVolume(s.SoundVolume / 100f);
			VoicePlayer.Gain = s.VoiceVolume / 100f;
		}

		/// <summary>
		/// Game sound volume (everything except music, speech, menus and voice chat), in steps of 10 percent,
		/// spoken and saved in audio.cfg.
		/// </summary>
		public static void increaseSoundVolume()
		{
			changeSoundVolume(+1);
		}
		public static void decreaseSoundVolume()
		{
			changeSoundVolume(-1);
		}
		private static void changeSoundVolume(int direction)
		{
			int percent = stepPercent(DSound.getUserSoundVolume(), direction, 100);
			DSound.setUserSoundVolume(percent / 100f);
			AudioSettings s = AudioSettings.Current;
			if (s != null)
			{
				s.SoundVolume = percent;
				s.Save();
			}
			SapiSpeech.speak("Sound " + percent + " percent", SapiSpeech.SpeakFlag.interruptable);
		}

		/// <summary>
		/// Voice chat volume, from 0 to 200 percent in steps of 10, spoken and saved in audio.cfg.
		/// Above 100 percent quiet microphones are boosted.
		/// </summary>
		public static void increaseVoiceVolume()
		{
			changeVoiceVolume(+1);
		}
		public static void decreaseVoiceVolume()
		{
			changeVoiceVolume(-1);
		}
		private static void changeVoiceVolume(int direction)
		{
			int percent = stepPercent(VoicePlayer.Gain, direction, AudioSettings.MaxVoiceVolume);
			VoicePlayer.Gain = percent / 100f;
			AudioSettings s = AudioSettings.Current;
			if (s != null)
			{
				s.VoiceVolume = percent;
				s.Save();
			}
			SapiSpeech.speak("Voice chat " + percent + " percent", SapiSpeech.SpeakFlag.interruptable);
		}

		private static int stepPercent(float current, int direction, int max)
		{
			int percent = (int)Math.Round(current * 10) * 10 + direction * 10;
			return Math.Max(0, Math.Min(max, percent));
		}

		private static void serverChat()
		{
			Client.sendChatMessage();
		}
		/// <summary>
		/// Executes the commands defined in the array.
		/// </summary>
		/// <param name="keys">An array of ExtraItem objects representing the action and associated delegate to execute.</param>
		public static void executeExtraCommands(ExtraItem[] keys)
		{
			if (keys == null)
				return;
			long[] keyInfo = null;
			foreach (ExtraItem e in keys)
			{
				keyInfo = KeyMap.getKey(e.action);
				if (keyInfo == null)
					continue; //no key assigned
				DXInput.updateKeyboardState();
				// The modifier only has to be held; the key itself must be a new press. A key without a modifier
				// is left alone while another command's modifier for it is held (SHIFT+F6 is not also F6).
				bool modifierOk = keyInfo[0] == -1
					? !KeyMap.isOtherModifierHeld(keyInfo[1], e.action)
					: KeyMap.isModifierDown((Key)keyInfo[0]);
				if (modifierOk && DXInput.isFirstPress((Key)keyInfo[1], false))
					e.extraItemProc();
			}
		}

		/// <summary>
		/// Gets an array populated with increase and decrease music volume functions, since this command will be so common.
		/// </summary>
		/// <returns>An array of type ExtraItem</returns>
		public static ExtraItem[] getIncDecVol()
		{
			return musicExtraItem;
		}

		public static ExtraItem[] getServerItems()
		{
			return serverExtraItem;
		}

		/// <summary>
		/// Plays an ogg file until a key is pressed.
		/// </summary>
		/// <param name="block">If true, the method waits the specified number of seconds before letting a key press or joystick button stop playback. If false, the method waits the specified number of seconds if a key is held down before stopping playback.</param>
		public static void playUntilKeyPress(String file, int wait, bool block)
		{
			int elapsed = 0;
			bool cameInPressed = DXInput.isKeyHeldDown() || DXInput.isJSButtonHeldDown();
			OggBuffer buffer = DSound.loadMenuOgg(file);
			buffer.play();
			while (buffer.isPlaying())
			{
				if (block)
				{
					if ((elapsed += 10) > wait && (DXInput.isKeyHeldDown(Key.Return)))
						break;
				}
				else
				{
					if (!cameInPressed && (DXInput.isKeyHeldDown(Key.Return)))
						break;
					if (cameInPressed && (elapsed += 10) / 1000 > wait)
						break;
					if (cameInPressed)
						cameInPressed = DXInput.isKeyHeldDown(Key.Return);
				}
				Thread.Sleep(10);
			}
			buffer.stopOgg();
		}

		/// <summary>
		/// Plays an ogg file until a key is pressed.
		/// If something is already held down, this method blocks for three seconds before stopping the ogg file.
		/// </summary>
		/// <param name="file">The file name to play.</param>
		public static void playUntilKeyPress(String file)
		{
			playUntilKeyPress(file, 3, false);
		}

		/// <summary>
		/// Plays an ogg file until a key is pressed.
		/// If something is already held down, this method blocks for the specified number of seconds before stopping the ogg file.
		/// </summary>
		/// <param name="wait">The number of seconds to wait if something is held down before stopping the file.</param>
		public static void playUntilKeyPress(String file, int wait)
		{
			playUntilKeyPress(file, wait, false);
		}

		/// <summary>
		/// Plays an ogg file until it ends, or until Enter or Q is pressed (one already held down has to be let go first).
		/// </summary>
		/// <returns>True if the player skipped it.</returns>
		public static bool playUntilSkipped(String file)
		{
			OggBuffer buffer = DSound.loadMenuOgg(file);
			buffer.play();
			return waitUntilSkipped(buffer);
		}

		/// <summary>Waits for an ogg file to end, or stops it when Enter or Q is pressed. Returns true if it was skipped.</summary>
		public static bool waitUntilSkipped(OggBuffer playing)
		{
			SceneSkip skip = new SceneSkip(false);
			bool skipped = false;
			while (!skipped && playing.isPlaying())
			{
				skipped = skip.pressed();
				if (!skipped)
					Thread.Sleep(10);
			}
			playing.stopOgg();
			return skipped;
		}

		private static void joinChatRoom()
		{
			ChatRoomArgs[] args = null;
			String[] rooms = null;
			BinaryReader r;
			if (!Client.tryGetResponse(CSCommon.buildCMDString(CSCommon.cmd_viewChatRooms), out r))
				return;
			using (r)
			{
				short numberOfRooms = r.ReadInt16();
				if (numberOfRooms == 0)
					return;
				args = new ChatRoomArgs[numberOfRooms];
				rooms = new String[numberOfRooms];
				for (int i = 0; i < numberOfRooms; i++)
				{
					args[i] = new ChatRoomArgs(r.ReadString(), r.ReadString(), r.ReadBoolean());
					rooms[i] = args[i].friendlyName;
				} //for
			} //using
			int choice = GenerateMenu(null, rooms, getServerItems());
			if (choice == -1)
				return;
			BinaryReader resp = null;
			if (args[choice].passworded)
			{
				ExtendedAudioBuffer enterPassword = SelfVoice.startOrSay(DSound.NSoundPath + "/pw1.wav");
				String pwd = mainGUI.receiveInput("", true, "Room password");
				enterPassword?.stop();
				if (pwd == null || mainGUI.inputCanceled || pwd.Length == 0)
					return;
				Client.tryGetResponse(CSCommon.buildCMDString(CSCommon.cmd_joinChatRoom, args[choice].id, pwd), out resp);
			}
			else
				Client.tryGetResponse(CSCommon.buildCMDString(CSCommon.cmd_joinChatRoom, args[choice].id), out resp);
			if (resp == null)
				return; // The server didn't answer; the online session has ended.
			using (resp)
			{
				bool entered = resp.ReadBoolean();
				if (entered)
				{
					int count = resp.ReadInt16();
					if (count > 0)
					{
						for (int i = 0; i < count; i++)
							Client.addMember(resp.ReadString(), resp.ReadString());
						Client.commitMembers();
					}
					enterChatRoom(args[choice].friendlyName);
				}
			}
		}

		private static void enterChatRoom(String name)
		{
			SapiSpeech.enableJAWSHook();
			Interaction.inChat = true;
			mainGUI.startChat(name);
		}

		private static void createChatRoom()
		{
			// ESCAPE at any step cancels creating the room. The text boxes give back an empty string for ESCAPE,
			// so a blank name is treated as cancelling too.
			ExtendedAudioBuffer enr = SelfVoice.startOrSay(DSound.NSoundPath + "/enr.wav");
			String name = mainGUI.receiveInput("", false, "Room name");
			enr?.stop();
			if (name == null || mainGUI.inputCanceled || name.Trim().Length == 0)
			{
				SapiSpeech.speak("Canceled", SapiSpeech.SpeakFlag.interruptable);
				return;
			}
			name = name.Trim();
			String password = null;
			int pwd = returnSvOrSr(() => sVGenerateMenu("pw3.wav", new String[] { "kd3.wav", "kd4.wav" }, getServerItems()),
				() => GenerateMenu("Should " + name + " need a password?", new String[] { "No", "Yes" }, getServerItems()), Options.menuVoiceMode);
			if (pwd == -1)
			{
				SapiSpeech.speak("Canceled", SapiSpeech.SpeakFlag.interruptable);
				return;
			}
			if (pwd == 1)
			{
				while (password == null)
				{
					enr = SelfVoice.startOrSay(DSound.NSoundPath + "/pw1.wav");
					String typed = mainGUI.receiveInput("", true, "Room password");
					enr?.stop();
					if (typed == null || mainGUI.inputCanceled)
					{
						SapiSpeech.speak("Canceled", SapiSpeech.SpeakFlag.interruptable);
						return;
					}
					if (typed.Length > 0)
						password = typed; // A blank password asks again; ESCAPE cancels.
				}
			}
			using (BinaryWriter w = new BinaryWriter(new MemoryStream()))
			{
				if (password == null)
					w.Write((byte)0);
				else
					w.Write((byte)1);
				w.Write(name);
				if (password != null)
					w.Write(password);
				Client.sendData(CSCommon.buildCMDString(CSCommon.cmd_createChatRoom, (MemoryStream)w.BaseStream));
			} //using
			enterChatRoom(name);
		}

		/// <summary>
		/// Executes a statement lambda according to self-voicing switches
		/// </summary>
		/// <param name="sv">The function to execute if self-voicing is used.</param>
		/// <param name="sr">The function to execute if a screen-reader is used.</param>
		/// <param name="s">The current sv value.</param>
		public static void executeSvOrSr(Action sv, Action sr, Options.VoiceModes s)
		{
			if (s == Options.VoiceModes.selfVoice)
				sv();
			else
				sr();
		}

		/// <summary>
		/// Executes a lambda function according to self-voicing switches
		/// </summary>
		/// <param name="sv">The function to execute if self-voicing is used.</param>
		/// <param name="sr">The function to execute if a screen-reader is used.</param>
		/// <param name="s">The current sv value.</param>
		/// <returns>The result of the function.</returns>
		public static T returnSvOrSr<T>(Func<T> sv, Func<T> sr, Options.VoiceModes s)
		{
			if (s == Options.VoiceModes.selfVoice)
				return sv();
			return sr();
		}

		/// <summary>
		/// Given an object short name (IE: one that's read by the self-voicing API,) returns a friendly name for the object.
		/// </summary>
		/// <param name="name">The short name.</param>
		/// <returns>A friendly name that can be voiced by a screen-reader.</returns>
		/// <summary>
		/// What screen reader speech calls an object, such as "Guard Tower" or "Chopper 2". Online, other players and
		/// bots are called by their call signs; the game's own objects (a co-op strike's targets, the carrier) used to be
		/// read out by their short codes, such as "gt" and "f1" (forum report, Dec 2026).
		/// </summary>
		public static String spokenNameOf(Projector p)
		{
			String name = p.ToString();
			if (Options.isPlayingOnline && p.role != OnlineRole.none && !p.isStrikeCraft)
				return Jets.withJet(name, (p as Aircraft)?.announcedJet); // "Dana, F-15"
			String friendly;
			if (!friendlyNames.TryGetValue(name, out friendly))
				friendly = name;
			// "Tank, don't kill": this is how a pilot hears it before locking on.
			String mark = p.strikeMark == StrikeMissionSpec.Mark.normal ? "" : ", " + StrikeMissionSpec.markName(p.strikeMark);
			if (p.listNumber > 0)
				return friendly + " " + p.listNumber + mark;
			// A strike mission's fighter that doesn't fly the F-16: "Fighter 3, Su-27".
			return Jets.withJet(friendly, (p as Aircraft)?.announcedJet) + mark;
		}

		/// <summary>
		/// The recordings that name an object for the recorded voice, such as "f3.wav" or, for a strike mission's fighter that
		/// doesn't fly the F-16, "f3.wav&jet-su27.wav". There are no recordings of the jets, of must kill and don't kill, or of allied fighters, so
		/// text to speech says those lines (RecordingWords).
		/// </summary>
		public static String recordedNameOf(Projector p)
		{
			Jet j = Options.isPlayingOnline ? null : (p as Aircraft)?.announcedJet;
			if (p is MissionObjectBase m && m.isAlliedGround)
				return p.name + ".wav&#" + p.listNumber; // "Allied Tank 2"
			return p.name + ".wav" + (j == null ? "" : "&jet-" + j.SoundName + ".wav")
				+ (p.strikeMark == StrikeMissionSpec.Mark.mustKill ? "&mustkill.wav" : p.strikeMark == StrikeMissionSpec.Mark.dontKill ? "&dontkill.wav" : "");
		}

		/// <summary>
		/// Online: a pilot's call sign with their jet, such as "Dana, F-15", when only the call sign is known. Just the
		/// call sign if their jet isn't in the game any more.
		/// </summary>
		public static String pilotWithJet(String callSign)
		{
			if (String.IsNullOrEmpty(callSign))
				return callSign;
			foreach (KeyValuePair<String, Projector> e in Interaction.getObjectsSnapshot())
			{
				Aircraft a = e.Value as Aircraft;
				if (a != null && a.jetAnnounced && String.Equals(a.name, callSign, StringComparison.Ordinal))
					return Jets.withJet(callSign, a.announcedJet);
			}
			return callSign;
		}

		public static String getFriendlyNameOf(String name)
		{
			if (Options.isPlayingOnline)
				return name;
			if (!friendlyNames.ContainsKey(name))
				throw new ArgumentException($"The name {name} was not found in the friendlyNames hash table.");
			return friendlyNames[name];
		}
	}
}
