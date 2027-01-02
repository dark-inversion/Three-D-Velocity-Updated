/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*/
using System;
using System.IO;
using System.Text.RegularExpressions;
using BPCSharedComponent.Input;

namespace TDV
{
	public struct KeyData
	{
		private long m_modifier;
		private long m_real;
		public long modifier
		{
			get { return (m_modifier); }
			set { m_modifier = value; }
		}
		public long real
		{
			get { return (m_real); }
			set { m_real = value; }
		}

		public bool isEmpty()
		{
			if (m_modifier == 0 && m_real == 0)
				return (true);
			return (false);
		}
		public long[] toArray()
		{
			long[] d = new long[2];
			d[0] = modifier;
			d[1] = real;
			return d;
		}
	}
}

namespace TDV
{

	////This class contains key mapping data.
	////Each assignable key has a key identifier, whose value is of the type BPCSharedComponent.Input.Key (the DirectInput scan codes).
	public class KeyMap
	{
		public enum Device
		{
			keyboard,
			joystick,
			both
		}

		private static KeyData[] m_keys;
		private static KeyData[] m_joystick;
		public static KeyData[] keysData
		{
			get { return (m_keys); }
			set { m_keys = value; }
		}
		public static KeyData[] joystickData
		{
			get { return (m_joystick); }
			set { m_joystick = value; }
		}

		public static string keyMapFile
		{
			get { return (Addendums.File.appPath + "/keymap.tdv"); }
		}

		/// <summary>
		/// Gamepads keep their own button map, since their buttons are numbered differently from a flight stick's.
		/// </summary>
		public static string joystickKeymapFile
		{
			get { return (Addendums.File.appPath + (DXInput.isGamepad() ? "/gpkeymap.tdv" : "/jskeymap.tdv")); }
		}

		public static void initialize(Device device)
		{
			if (device == Device.both
				|| device == Device.keyboard)
			{
				m_keys = (KeyData[])
					(Array.CreateInstance(typeof(KeyData),
					Aircraft.Action.GetValues(typeof(Aircraft.Action)).Length));
				addKey(Aircraft.Action.weaponsRadar, Key.R);
				addKey(Aircraft.Action.switchToWeapon1, Key.D1);
				addKey(Aircraft.Action.switchToWeapon2, Key.D2);
				addKey(Aircraft.Action.switchToWeapon3, Key.D3);
				addKey(Aircraft.Action.switchToWeapon4, Key.D4);
				addKey(Aircraft.Action.switchToWeapon5, Key.D5);
				addKey(Aircraft.Action.whoIs, Key.W);
				addKey(Aircraft.Action.replyPrivateMessage, Key.LeftShift, Key.W);
				addKey(Aircraft.Action.chat, Key.Grave);
				addKey(Aircraft.Action.prevMessage, Key.F8);
				addKey(Aircraft.Action.nextMessage, Key.F9);
				addKey(Aircraft.Action.copyMessage, Key.F10);
				addKey(Aircraft.Action.admin, Key.F3);
				addKey(Aircraft.Action.addBot, Key.M);
				addKey(Aircraft.Action.removeBot, Key.Comma);
				addKey(Aircraft.Action.requestRefuel, Key.F);
				addKey(Aircraft.Action.sectorNav, Key.N);
				addKey(Aircraft.Action.autoelevation, Key.E);
				addKey(Aircraft.Action.optionsMenu, Key.O);
				addKey(Aircraft.Action.exitGame, Key.Escape);
				addKey(Aircraft.Action.throttleUp, Key.Up);
				addKey(Aircraft.Action.turnLeft, Key.Left);
				addKey(Aircraft.Action.turnRight, Key.Right);
				addKey(Aircraft.Action.leftBarrelRoll, Key.LeftAlt, Key.Left);
				addKey(Aircraft.Action.rightBarrelRoll, Key.LeftAlt, Key.Right);
				addKey(Aircraft.Action.splitS, Key.LeftAlt, Key.Down);
				addKey(Aircraft.Action.throttleDown, Key.Down);
				addKey(Aircraft.Action.ascend, Key.PageDown);
				addKey(Aircraft.Action.descend, Key.PageUp);
				addKey(Aircraft.Action.level, Key.Home);
				addKey(Aircraft.Action.levelBank, Key.LeftShift, Key.Home);
				addKey(Aircraft.Action.levelNose, Key.End);
				addKey(Aircraft.Action.retractLandingGear, Key.G);
				addKey(Aircraft.Action.registerLock, Key.L);
				addKey(Aircraft.Action.fireWeapon, Key.Space);
				addKey(Aircraft.Action.bankLeft, Key.LeftShift, Key.Left);
				addKey(Aircraft.Action.bankRight, Key.LeftShift, Key.Right);
				addKey(Aircraft.Action.brake, Key.LeftControl);
				addKey(Aircraft.Action.activateAfterburners, Key.A);
				addKey(Aircraft.Action.togglePointOfView, Key.V);
				addKey(Aircraft.Action.pauseGame, Key.P);
				addKey(Aircraft.Action.stopSAPI, Key.Q);
				addKey(Aircraft.Action.decreaseMusicVolume, Key.F6);
				addKey(Aircraft.Action.increaseMusicVolume, Key.F7);
				addKey(Aircraft.Action.decreaseSoundVolume, Key.LeftShift, Key.F6);
				addKey(Aircraft.Action.increaseSoundVolume, Key.LeftShift, Key.F7);
				addKey(Aircraft.Action.decreaseVoiceVolume, Key.LeftAlt, Key.F6);
				addKey(Aircraft.Action.increaseVoiceVolume, Key.LeftAlt, Key.F7);
				addKey(Aircraft.Action.keyHelp, Key.H);
				addKey(Aircraft.Action.repeatAnnouncement, Key.Back);
				addKey(Aircraft.Action.speakPing, Key.LeftShift, Key.P);
				addKey(Aircraft.Action.nextTarget, Key.K);
				addKey(Aircraft.Action.previousTarget, Key.LeftShift, Key.K);
				addKey(Aircraft.Action.nextSideFilter, Key.Apostrophe);
				addKey(Aircraft.Action.previousSideFilter, Key.LeftShift, Key.Apostrophe);
				addKey(Aircraft.Action.nextKindFilter, Key.Semicolon);
				addKey(Aircraft.Action.previousKindFilter, Key.LeftShift, Key.Semicolon);
				addKey(Aircraft.Action.saveGame, Key.LeftAlt, Key.S);
				addKey(Aircraft.Action.loadGame, Key.LeftAlt, Key.L);
				addKey(Aircraft.Action.squadMenu, Key.S);
				addKey(Aircraft.Action.dispatchMenu, Key.D);
			}

			if (device == Device.both
				|| device == Device.joystick)
			{
				m_joystick = (KeyData[])
					(Array.CreateInstance(typeof(KeyData),
					Aircraft.Action.GetValues(typeof(Aircraft.Action)).Length));
				for (int i = 0; i < m_joystick.Length; i++)
					m_joystick[i].real = -2;
				if (DXInput.isGamepad())
					addGamepadDefaults();
				else
					addFlightStickDefaults();
			}
		}

		/// <summary>
		/// Default buttons on an Xbox, PlayStation or similar gamepad (SDL gamepad button numbers; Xbox name, then PlayStation name).
		/// The sticks, triggers and D-pad are read directly: left stick banks and pitches, right stick is the rudder,
		/// right trigger pushes the throttle up and left trigger pulls it back, D-pad up and down is music volume and
		/// left and right switches the point of view. Actions left out here stay on the keyboard until mapped.
		/// </summary>
		private static void addGamepadDefaults()
		{
			addKey(Aircraft.Action.fireWeapon, 0); // A / Cross
			addKey(Aircraft.Action.switchWeapon, 1); // B / Circle
			addKey(Aircraft.Action.registerLock, 2); // X / Square
			addKey(Aircraft.Action.weaponsRadar, 3); // Y / Triangle
			addKey(Aircraft.Action.optionsMenu, 4); // View / Create
			addKey(Aircraft.Action.pauseGame, 6); // Menu / Options
			addKey(Aircraft.Action.retractLandingGear, 7); // left stick click / L3
			addKey(Aircraft.Action.stopSAPI, 8); // right stick click / R3
			addKey(Aircraft.Action.brake, 9); // left bumper / L1
			addKey(Aircraft.Action.activateAfterburners, 10); // right bumper / R1
			addKey(Aircraft.Action.sectorNav, 20); // PlayStation touchpad
			addKey(Aircraft.Action.repeatAnnouncement, 15); // Xbox Share / PS5 mute button, where the pad has one
			addAxisActions();
			addKey(Aircraft.Action.togglePointOfView, -1); // D-pad left or right
		}

		private static void addFlightStickDefaults()
		{
			// Hold button 9 (free in the defaults) and the other buttons read the instruments.
			addKey(Aircraft.Action.readoutButton, 8);
			addKey(Aircraft.Action.readSpeed, 0);
			addKey(Aircraft.Action.readAltitude, 1);
			addKey(Aircraft.Action.readHeading, 2);
			addKey(Aircraft.Action.readFuel, 3);
			addKey(Aircraft.Action.readTarget, 4);
			addKey(Aircraft.Action.readDamage, 5);
			addKey(Aircraft.Action.readAmmunition, 6);
			addKey(Aircraft.Action.readSector, 7);
			addKey(Aircraft.Action.readClimbRate, 9);
			addKey(Aircraft.Action.readNoseAngle, 10);
			addKey(Aircraft.Action.readBankAngle, 11);
			addKey(Aircraft.Action.readDistance, 12);
			addKey(Aircraft.Action.readObjective, 13);
			addKey(Aircraft.Action.weaponsRadar, 10);
			addKey(Aircraft.Action.requestRefuel, 13);
			addKey(Aircraft.Action.sectorNav, 12);
			addKey(Aircraft.Action.autoelevation, 11);
			addKey(Aircraft.Action.optionsMenu, 3);
			addKey(Aircraft.Action.retractLandingGear, 7);
			addKey(Aircraft.Action.registerLock, 2);
			addKey(Aircraft.Action.fireWeapon, 0);
			addKey(Aircraft.Action.switchWeapon, 1);
			addKey(Aircraft.Action.brake, 6);
			addKey(Aircraft.Action.activateAfterburners, 5);
			addKey(Aircraft.Action.pauseGame, 4);
			addKey(Aircraft.Action.stopSAPI, 9);
			addAxisActions();
		}

		/// <summary>
		/// Actions done with the stick, throttle and hat rather than a button (see Aircraft.JSCheck).
		/// </summary>
		private static void addAxisActions()
		{
			addKey(Aircraft.Action.throttleDown, -1);
			addKey(Aircraft.Action.turnLeft, -1);
			addKey(Aircraft.Action.turnRight, -1);
			addKey(Aircraft.Action.bankLeft, -1);
			addKey(Aircraft.Action.bankRight, -1);
			addKey(Aircraft.Action.ascend, -1);
			addKey(Aircraft.Action.descend, -1);
			addKey(Aircraft.Action.decreaseMusicVolume, -1);
			addKey(Aircraft.Action.increaseMusicVolume, -1);
			addKey(Aircraft.Action.level, -1);
			addKey(Aircraft.Action.levelBank, -1);
			addKey(Aircraft.Action.levelNose, -1);
		}

		public static void initialize()
		{
			initialize(Device.both);
		}

		//this method should only be called by a joystick setup.
		public static void addKey(Aircraft.Action key, int value)
		{
			joystickData[(int)key - 1].real = value;
			joystickData[(int)key - 1].modifier = 0;
		}

		//Overloaded. For use with a keyboard only.
		//Sets modifier to 0 (eg. none)
		public static void addKey(Aircraft.Action key, Key value)
		{
			keysData[(int)key - 1].real = (long)value;
			keysData[(int)key - 1].modifier = -1;
		}

		public static void addKey(Aircraft.Action key, Key m, Key r)
		{
			keysData[(int)key - 1].modifier = (long)m;
			keysData[(int)key - 1].real = (long)r;
		}

		public static long[] getKey(Aircraft.Action key, bool fromJS)
		{
			if (!fromJS)
				return (keysData[(int)key - 1].real == 0) ? null : keysData[(int)key - 1].toArray();
			else
				return (joystickData[(int)key - 1].real == -2) ? null : joystickData[(int)key - 1].toArray();
		}

		//Overloaded. Reads key data from keyboard.
		public static long[] getKey(Aircraft.Action key)
		{
			return (getKey(key, false));
		}

		//The method below returns an array of all Aircraft.Action in string format for use in a menu or user friendly UI.
		//the Exclude array must be supplied and holds all keys which should not be programmed by the user (for instance, when using a joystick, it is not fit
		// to program the ascend and descend commands.)
		//Should there be no exclusion keys, a value of -1 should be supplied or the method call will fail.
		public static string[] getKeyStrings(params Aircraft.Action[] exclude)
		{
			string[] strArray = new string[keysData.Length];
			if (exclude == null)
			{
				for (int i = 0; i < keysData.Length; i++)
					strArray[i] = getStringValue(i + 1);
				return strArray;
			}

			for (int i = 0; i < strArray.Length; i++)
			{
				if (Array.IndexOf(exclude, ((Aircraft.Action)i + 1)) > -1)
				{
					strArray[i] = "";
				}
				else
				{
					strArray[i] = getStringValue(i + 1);
				}
			}
			return (strArray);
		}

		public static int getNumberOfKeys()
		{
			return keysData.Length;
		}

		//Returns the string representation of the parameter a.
		private static string getStringValue(long a)
		{
			if (a == -1)
				return "";
			return Common.returnSvOrSr(() =>
			{
				// Actions added after the original recordings have no keymapN.wav; "@" has the menu read them with speech
				// (Dec 2026: before, they were left out of recorded-voice menus, so they couldn't be mapped there).
				if (a > (long)Aircraft.Action.deCloak)
					return "@" + actionName(a);
				return ("keymap" + a + ".wav");
			}, () => actionName(a), Options.menuVoiceMode);
		}

		/// <summary>
		/// The words for an action as Map keys says it: what it does, such as "lock on to a target, or break the lock"
		/// for registerLock (Dec 2026; before, the enum name split up, such as "register lock", which was hard to find).
		/// </summary>
		public static string actionName(long a)
		{
			return KeyHelp.meaningOf(((Aircraft.Action)a).ToString());
		}

		public static void saveToFile()
		{
			BinaryWriter s = new BinaryWriter(new FileStream(keyMapFile, FileMode.Create));
			int i = 0;
			for (i = 0; i <= keysData.Length - 1; i++)
			{
				s.Write(i);
				s.Write(keysData[i].modifier);
				s.Write(keysData[i].real);
			}
			s.Close();
			s = null;

			s = new BinaryWriter(new FileStream(joystickKeymapFile, FileMode.Create));
			for (i = 0; i <= joystickData.Length - 1; i++)
			{
				s.Write(i);
				s.Write(joystickData[i].modifier);
				s.Write(joystickData[i].real);
			}
			s.Close();
		}

		/// <summary>
		/// Loads the saved key maps. Actions the files don't mention (for example ones added in a newer version
		/// of the game) keep their default keys, so updating never throws away the player's own key choices.
		/// </summary>
		/// <returns>False if a file could not be read, in which case the defaults are used.</returns>
		public static bool readFromFile()
		{
			bool ok = true;
			initialize(Device.keyboard);
			if (File.Exists(keyMapFile))
			{
				try
				{
					bool[] fromFile = new bool[keysData.Length];
					using (BinaryReader s = new BinaryReader(new FileStream(keyMapFile, FileMode.Open, FileAccess.Read)))
					{
						while (s.BaseStream.Length - s.BaseStream.Position >= 20)
						{
							int i = s.ReadInt32();
							long m = s.ReadInt64(), r = s.ReadInt64();
							if (i >= 0 && i < keysData.Length)
							{
								keysData[i].modifier = m;
								keysData[i].real = r;
								fromFile[i] = true;
							}
						}
					}
					// A new action's default key may be one the player already gave to something else
					// (for example H); the player's choice wins and the new action starts with no key.
					for (int i = 0; i < keysData.Length; i++)
					{
						if (fromFile[i] || keysData[i].real == 0)
							continue;
						for (int j = 0; j < keysData.Length; j++)
						{
							if (fromFile[j] && keysData[j].real == keysData[i].real && keysData[j].modifier == keysData[i].modifier)
							{
								keysData[i].real = 0;
								keysData[i].modifier = 0;
								break;
							}
						}
					}
				}
				catch (Exception)
				{
					initialize(Device.keyboard);
					ok = false;
				}
			}

			initialize(Device.joystick);
			if (File.Exists(joystickKeymapFile))
			{
				try
				{
					using (BinaryReader s = new BinaryReader(new FileStream(joystickKeymapFile, FileMode.Open, FileAccess.Read)))
					{
						bool[] fromFile = new bool[joystickData.Length];
						while (s.BaseStream.Length - s.BaseStream.Position >= 20)
						{
							int i = s.ReadInt32();
							s.ReadInt64();
							long r = s.ReadInt64();
							if (i >= 0 && i < joystickData.Length)
							{
								joystickData[i].modifier = 0;
								joystickData[i].real = r;
								fromFile[i] = true;
							}
						}
						// Split-S and the barrel rolls used to be marked as stick moves, which no stick move ever did, so they had no
						// button and their keyboard keys were shut off too. Now they are ordinary buttons, unassigned until mapped.
						foreach (Aircraft.Action a in new[] { Aircraft.Action.splitS, Aircraft.Action.leftBarrelRoll, Aircraft.Action.rightBarrelRoll })
							if (joystickData[(int)a - 1].real == -1)
								joystickData[(int)a - 1].real = -2;
						// A map saved before the readout button existed may already use its default button for something
						// else; then the readouts start with no readout button, so they can't take that button's job.
						int rb = (int)Aircraft.Action.readoutButton - 1;
						if (!fromFile[rb] && joystickData[rb].real >= 0)
						{
							for (int j = 0; j < joystickData.Length; j++)
							{
								if (fromFile[j] && joystickData[j].real == joystickData[rb].real)
								{
									joystickData[rb].real = -2;
									for (int k = 0; k < joystickData.Length; k++)
										if (!fromFile[k] && isReadout((Aircraft.Action)(k + 1)))
											joystickData[k].real = -2;
									break;
								}
							}
						}
					}
				}
				catch (Exception)
				{
					initialize(Device.joystick);
					ok = false;
				}
			}
			return ok;
		}

		/// <summary>
		/// True if a modifier key is held down. Either SHIFT, CTRL or ALT counts, whichever side was saved in the key map.
		/// </summary>
		public static bool isModifierDown(Key m)
		{
			switch (m)
			{
				case Key.LeftShift:
				case Key.RightShift:
					return DXInput.isKeyHeldDown(Key.LeftShift, false) || DXInput.isKeyHeldDown(Key.RightShift, false);
				case Key.LeftControl:
				case Key.RightControl:
					return DXInput.isKeyHeldDown(Key.LeftControl, false) || DXInput.isKeyHeldDown(Key.RightControl, false);
				case Key.LeftAlt:
				case Key.RightAlt:
					return DXInput.isKeyHeldDown(Key.LeftAlt, false) || DXInput.isKeyHeldDown(Key.RightAlt, false);
				default:
					return DXInput.isKeyHeldDown(m, false);
			}
		}

		/// <summary>
		/// True if another action uses this same key together with a modifier, and that modifier is held down.
		/// Used so that pressing SHIFT+F6 does what SHIFT+F6 is for, and not also what F6 on its own does.
		/// </summary>
		public static bool isOtherModifierHeld(long key, Aircraft.Action exclude)
		{
			for (int i = 0; i < keysData.Length; i++)
			{
				if (i + 1 == (int)exclude || keysData[i].real != key || keysData[i].modifier <= 0)
					continue;
				// Saving and loading don't exist online, so Alt+L there is still the lock key.
				if (Options.isPlayingOnline && (i + 1 == (int)Aircraft.Action.saveGame || i + 1 == (int)Aircraft.Action.loadGame))
					continue;
				if (isModifierDown((Key)keysData[i].modifier))
					return true;
			}
			return false;
		}

		////Returns true if another modifier for this same key assignment is pressed,
		////false otherwise
		public static bool isModifierHeldFor(Aircraft.Action a)
		{
			if (keysData[(int)a - 1].modifier > 0)
			{
				if (DXInput.isKeyHeldDown((Key)keysData[(int)a - 1].modifier))
				{
					return (true);
				}
			}
			return (false);
		}

		//returns an array which holds all keys that have the specified
		//key as their .real properties.
		public static KeyData[] getAllAssignmentsFor(long k, Aircraft.Action exclude)
		{
			System.Collections.Generic.List<KeyData> found = new System.Collections.Generic.List<KeyData>();
			for (int index = 0; index < keysData.Length; index++)
			{
				if (index + 1 != (int)exclude && k == keysData[index].real)
					found.Add(keysData[index]);
			}
			return found.Count == 0 ? null : found.ToArray();
		}

		public static void deleteKeymap(Device device)
		{
			if (device == Device.keyboard)
				File.Delete(keyMapFile);
			else
				File.Delete(joystickKeymapFile);
			initialize(device);
		}

		/*The two methods below return 0 if no match is found.
		 * If a match is found, the int value associated with the Aircraft.Action is returned.
		 * This value can be directly casted to Aircraft.Action and does not need to be incremented or decremented.
		 * To get the index in the keysData array where the match was found, minus 1 from the returned value.
		 * */
		public static int alreadyAssignedTo(Key modifier, Key key)
		{
			long a = (long)modifier;
			long b = (long)key;
			long[] data;
			for (int i = 0; i < keysData.Length; i++)
			{
				data = keysData[i].toArray();
				if (a == data[0] && b == data[1])
					return i + 1;
			} //for
			return 0;
		}

		public static int alreadyAssignedTo(Key key)
		{
			long a = (long)-1;
			long b = (long)key;
			long[] data;
			for (int i = 0; i < keysData.Length; i++)
			{
				data = keysData[i].toArray();
				if (a == data[0] && b == data[1])
					return i + 1;
			} //for
			return 0;
		}

		/// <summary>
		/// Determines whether the given key combination is reserved by the game or not.
		/// </summary>
		/// <param name="m">The modifier. If none, pass Key.Return.</param>
		/// <param name="r">The key in the combination.</param>
		/// <returns>True if the combination is reserved, false otherwise.</returns>
		public static bool isReserved(Key m, Key r)
		{
			if (m == Key.Return && r == Key.Return)
				return true;
			if (isF1ToF5(m) || isF1ToF5(r))
				return true;
			if (isNumber(r) && m == Key.Return)
				return true;
			if (m == Key.Return && (r == Key.W || r == Key.Comma || r == Key.M || r == Key.Grave || r == Key.F8 || r == Key.F9 || r == Key.F10))
				return true;
			return false;
		}
		private static bool isF1ToF5(Key k)
		{
			return k == Key.F1 || k == Key.F2 || k == Key.F3 || k == Key.F4 || k == Key.F5;
		}
		private static bool isNumber(Key k)
		{
			return k == Key.D1 || k == Key.D2 || k == Key.D3 || k == Key.D4 || k == Key.D5 || k == Key.D6;
		}

		public static void clearKeyboardAssignment(Aircraft.Action a)
		{
			addKey(a, Key.Unknown);
		}

		/// <summary>The readouts a controller button can give, in the order Map keys lists them.</summary>
		public static readonly Aircraft.Action[] Readouts = {
			Aircraft.Action.readSpeed, Aircraft.Action.readAltitude, Aircraft.Action.readHeading, Aircraft.Action.readFuel,
			Aircraft.Action.readTarget, Aircraft.Action.readDamage, Aircraft.Action.readAmmunition, Aircraft.Action.readSector,
			Aircraft.Action.readClimbRate, Aircraft.Action.readNoseAngle, Aircraft.Action.readBankAngle, Aircraft.Action.readTurnRate,
			Aircraft.Action.readDistance, Aircraft.Action.readObjective, Aircraft.Action.readEngine, Aircraft.Action.readPlace,
			Aircraft.Action.readLap
		};

		public static bool isReadout(Aircraft.Action a)
		{
			return a >= Aircraft.Action.readSpeed && a <= Aircraft.Action.readLap;
		}

		/// <summary>The button that switches the controller's buttons to readouts while held, or -1 if none is set.</summary>
		public static int readoutButton
		{
			get
			{
				if (joystickData == null)
					return -1;
				long b = joystickData[(int)Aircraft.Action.readoutButton - 1].real;
				return b >= 0 ? (int)b : -1;
			}
		}

		/// <summary>
		/// Which set of jobs a controller button belongs to: true for the readouts layer. With no readout button set,
		/// readouts sit on buttons directly like any other action, so there is only one layer.
		/// </summary>
		public static bool inReadoutLayer(Aircraft.Action a)
		{
			return readoutButton >= 0 && isReadout(a);
		}

		/// <summary>
		/// True if an action's controller button counts right now: the readout button itself never does anything on its
		/// own, and while it is held only readouts answer; while it is up, only the usual jobs do.
		/// </summary>
		public static bool buttonActiveNow(Aircraft.Action a)
		{
			return buttonActive(a, readoutButton, readoutButton >= 0 && DXInput.isJSButtonHeldDown(readoutButton));
		}

		/// <summary>The rule behind <see cref="buttonActiveNow"/>, without reading the controller, so it can be tested.</summary>
		public static bool buttonActive(Aircraft.Action a, int readoutButtonNumber, bool readoutHeld)
		{
			if (a == Aircraft.Action.readoutButton)
				return false;
			if (readoutButtonNumber < 0)
				return true;
			return isReadout(a) ? readoutHeld : !readoutHeld;
		}

		public static void clearJSAssignment(Aircraft.Action a)
		{
			addKey(a, -2);
		}

		/// <summary>
		/// The action a controller button is assigned to, or 0 if none.
		/// </summary>
		public static int jsButtonAssignedTo(int button)
		{
			return jsButtonAssignedTo(button, false);
		}

		/// <summary>
		/// The action a controller button has in one layer: the usual jobs, or (readouts true) what it reads while the
		/// readout button is held. The readout button itself belongs to the usual layer. 0 if none.
		/// </summary>
		public static int jsButtonAssignedTo(int button, bool readouts)
		{
			if (button < 0)
				return 0;
			for (int i = 0; i < joystickData.Length; i++)
				if (joystickData[i].real == button && inReadoutLayer((Aircraft.Action)(i + 1)) == readouts)
					return i + 1;
			return 0;
		}

		/// <summary>
		/// What an action is on the game controller, for speaking: a button name, or "not assigned".
		/// </summary>
		public static string describeJSAssignment(Aircraft.Action a)
		{
			long b = joystickData[(int)a - 1].real;
			if (b < 0)
				return "not assigned";
			if (inReadoutLayer(a))
				return "hold " + DXInput.getJSButtonName(readoutButton) + " and press " + DXInput.getJSButtonName((int)b);
			return DXInput.getJSButtonName((int)b);
		}

	}
}
