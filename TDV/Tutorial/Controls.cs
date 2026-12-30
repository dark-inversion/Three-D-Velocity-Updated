/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Added in 2026 for the spoken tutorial.
*/
using System;
using System.Collections.Generic;
using BPCSharedComponent.Input;
using Action = TDV.Aircraft.Action;

namespace TDV.Tutorial
{
	/// <summary>
	/// The spoken readouts the tutorial teaches. On a keyboard they're the F1 to F5 keys and the Tab status menu.
	/// </summary>
	public enum Readout
	{
		speed,
		altitude,
		course,
		sector,
		turnRate,
		target,
		fuel,
		damage,
		angleOfAttack,
		distance,
		bankAngle,
		statusMenu
	}

	/// <summary>
	/// One way of playing: keyboard, gamepad, flight stick, and later touch. Each says, from the player's own
	/// key map, how to do an action, so the lessons and the button explorer never name a key themselves.
	/// To add touch, write another IControlScheme and return it from <see cref="Controls.current"/>.
	/// </summary>
	public interface IControlScheme
	{
		/// <summary>
		/// What the player is holding, for speech: "keyboard", "gamepad" or "joystick".
		/// </summary>
		string deviceName { get; }

		/// <summary>
		/// How to do an action, such as "Space", "Shift plus Left arrow" or "the right trigger". Null if nothing does it.
		/// </summary>
		string describe(Action a);

		/// <summary>
		/// How to hear a readout, such as "F2".
		/// </summary>
		string describe(Readout r);
	}

	/// <summary>
	/// The keyboard, read from keymap.tdv.
	/// </summary>
	public class KeyboardScheme : IControlScheme
	{
		public string deviceName
		{
			get { return "keyboard"; }
		}

		public string describe(Action a)
		{
			if (KeyMap.keysData == null || (int)a - 1 >= KeyMap.keysData.Length)
				return null;
			KeyData d = KeyMap.keysData[(int)a - 1];
			return KeyNames.combo(d.modifier, d.real);
		}

		public string describe(Readout r)
		{
			string shift = "Shift plus ", alt = KeyNames.isMac ? "Option plus " : "Alt plus ";
			switch (r) {
				case Readout.speed: return "F2, or Tab then S";
				case Readout.altitude: return "F3, or Tab then A";
				case Readout.course: return shift + "F4, or Tab then C";
				case Readout.sector: return shift + "F1, or Tab then X";
				case Readout.turnRate: return "Tab then E";
				case Readout.target: return "F1";
				case Readout.fuel: return alt + "F1, or Tab then F";
				case Readout.damage: return "F5, or Tab then H";
				case Readout.angleOfAttack: return "F4, or Tab then N";
				case Readout.distance: return shift + "F3, or Tab then D";
				case Readout.bankAngle: return "Tab then B";
				case Readout.statusMenu: return "Tab";
			}
			return null;
		}
	}

	/// <summary>
	/// A gamepad (gpkeymap.tdv) or flight stick (jskeymap.tdv). Sticks, triggers and the D-pad are read directly
	/// by the game; buttons come from the key map; anything with no button falls back to the keyboard.
	/// </summary>
	public class ControllerScheme : IControlScheme
	{
		private readonly bool gamepad;
		private readonly KeyboardScheme keyboard = new KeyboardScheme();

		public ControllerScheme(bool gamepad)
		{
			this.gamepad = gamepad;
		}

		public string deviceName
		{
			get { return gamepad ? "gamepad" : "joystick"; }
		}

		/// <summary>
		/// The button number an action is on, -1 for a stick or trigger, or -2 for nothing.
		/// </summary>
		public static long assignment(Action a)
		{
			if (KeyMap.joystickData == null || (int)a - 1 >= KeyMap.joystickData.Length)
				return -2;
			return KeyMap.joystickData[(int)a - 1].real;
		}

		public string describe(Action a)
		{
			// A button mapped to split-S or a barrel roll is the quick way; without one, the stick still does them.
			long b = assignment(a);
			if (b >= 0)
				return DXInput.getJSButtonName((int)b);
			string analog = describeAnalog(a, gamepad);
			if (analog != null)
				return analog;
			string k = keyboard.describe(a);
			return k == null ? null : k + " on the keyboard";
		}

		/// <summary>
		/// Actions done with the sticks, triggers, throttle or D-pad rather than a button.
		/// </summary>
		public static string describeAnalog(Action a, bool gamepad)
		{
			string stick = gamepad ? "the left stick" : "the stick";
			string hat = gamepad ? "the D-pad" : "the hat switch";
			switch (a) {
				case Action.throttleUp:
					return gamepad ? "the right trigger" : "the throttle lever, pushed forward";
				case Action.throttleDown:
					return gamepad ? "the left trigger" : "the throttle lever, pulled back";
				case Action.turnLeft:
					return gamepad ? "the right stick, pushed left" : "the rudder: twist the stick left, or press the left pedal";
				case Action.turnRight:
					return gamepad ? "the right stick, pushed right" : "the rudder: twist the stick right, or press the right pedal";
				case Action.bankLeft:
					return stick + ", pushed left";
				case Action.bankRight:
					return stick + ", pushed right";
				case Action.ascend:
					return stick + ", pulled back";
				case Action.descend:
					return stick + ", pushed forward";
				case Action.level:
				case Action.levelBank:
				case Action.levelNose:
					return stick + ", let go back to the center";
				case Action.leftBarrelRoll:
					return stick + ", pulled back and pushed a little over halfway left";
				case Action.rightBarrelRoll:
					return stick + ", pulled back and pushed a little over halfway right";
				case Action.splitS:
					return stick + ", pushed all the way to one side to roll upside down, then pulled back";
				case Action.increaseMusicVolume:
					return hat + ", up";
				case Action.decreaseMusicVolume:
					return hat + ", down";
				case Action.togglePointOfView:
					return hat + ", left or right";
			}
			return null;
		}

		public string describe(Readout r)
		{
			return keyboard.describe(r) + " on the keyboard";
		}
	}

	/// <summary>
	/// The controls in use now, and what each action is for.
	/// </summary>
	public static class Controls
	{
		/// <summary>
		/// Set by tests, or by a future touch scheme, to use instead of the connected device.
		/// </summary>
		public static IControlScheme overrideScheme;

		public static IControlScheme current
		{
			get
			{
				if (overrideScheme != null)
					return overrideScheme;
				if (DXInput.isJSEnabled())
					return new ControllerScheme(DXInput.isGamepad());
				return new KeyboardScheme();
			}
		}

		/// <summary>
		/// What a lesson token stands for: an action name such as "fireWeapon", or "status:speed" for a readout.
		/// </summary>
		public static string resolve(string token)
		{
			return resolve(token, current);
		}

		public static string resolve(string token, IControlScheme scheme)
		{
			if (token == "device")
				return scheme.deviceName;
			if (token == "weaponSwitch") {
				// The keyboard picks a weapon by number; controllers step through them with one button.
				string next = scheme.describe(Action.switchWeapon);
				string first = scheme.describe(Action.switchToWeapon1), last = scheme.describe(Action.switchToWeapon5);
				if (scheme is ControllerScheme && ControllerScheme.assignment(Action.switchWeapon) >= 0)
					return next;
				if (first != null && last != null) {
					const string kb = " on the keyboard";
					bool onKeyboard = first.EndsWith(kb);
					return first.Replace(kb, "") + " to " + last.Replace(kb, "") + (onKeyboard ? kb : "") + ", one key for each weapon";
				}
				return next ?? "(not assigned; you can set it under Settings, Map keys)";
			}
			if (token.StartsWith("status:")) {
				Readout r;
				if (Enum.TryParse(token.Substring(7), out r))
					return scheme.describe(r);
				return null;
			}
			Action a;
			if (!Enum.TryParse(token, out a))
				return null;
			return scheme.describe(a) ?? "(not assigned; you can set it under Settings, Map keys)";
		}

		/// <summary>
		/// Lesson text with every {token} replaced by the player's own controls.
		/// </summary>
		public static string fill(string template)
		{
			IControlScheme s = current;
			return TutorialText.fill(template, t => resolve(t, s));
		}

		private static readonly Dictionary<string, string> descriptions = new Dictionary<string, string> {
			{ "throttleUp", "throttle up" },
			{ "throttleDown", "throttle down" },
			{ "ascend", "pull the nose up and climb" },
			{ "descend", "push the nose down and descend" },
			{ "level", "level the nose" },
			{ "levelBank", "level the wings only, and keep climbing or descending" },
			{ "levelNose", "stop climbing or descending, and keep turning" },
			{ "turnLeft", "turn left with the rudder" },
			{ "turnRight", "turn right with the rudder" },
			{ "bankLeft", "bank left" },
			{ "bankRight", "bank right" },
			{ "leftBarrelRoll", "barrel roll to the left" },
			{ "rightBarrelRoll", "barrel roll to the right" },
			{ "splitS", "split-S: roll upside down and pull through, to turn right around" },
			{ "brake", "speed brake" },
			{ "retractLandingGear", "raise or lower the landing gear" },
			{ "registerLock", "lock on to the next target" },
			{ "fireWeapon", "fire the selected weapon" },
			{ "switchWeapon", "switch weapon" },
			{ "autoelevation", "auto-elevation: climb or descend to the locked target's height" },
			{ "sectorNav", "sector navigation: type a sector to fly to it" },
			{ "activateAfterburners", "afterburners" },
			{ "requestRefuel", "call the refuelling plane" },
			{ "weaponsRadar", "weapons radar: hear incoming missiles" },
			{ "togglePointOfView", "switch between cockpit and outside view" },
			{ "pauseGame", "pause the game" },
			{ "stopSAPI", "stop speech" },
			{ "increaseMusicVolume", "music louder" },
			{ "decreaseMusicVolume", "music quieter" },
			{ "optionsMenu", "in-game options menu" },
			{ "whoIs", "players on the server, to message, see stats or mute (online games)" },
			{ "chat", "chat (online games)" },
			{ "prevMessage", "previous chat message (online games)" },
			{ "nextMessage", "next chat message (online games)" },
			{ "copyMessage", "copy chat message (online games)" },
			{ "exitGame", "leave the game" },
			{ "switchToWeapon1", "switch to weapon 1" },
			{ "switchToWeapon2", "switch to weapon 2" },
			{ "switchToWeapon3", "switch to weapon 3" },
			{ "switchToWeapon4", "switch to weapon 4" },
			{ "switchToWeapon5", "switch to weapon 5" },
			{ "admin", "admin menu (online games)" },
			{ "addBot", "add a computer player (online games)" },
			{ "removeBot", "remove a computer player (online games)" },
			{ "increaseSoundVolume", "game sounds louder" },
			{ "decreaseSoundVolume", "game sounds quieter" },
			{ "increaseVoiceVolume", "voice chat louder" },
			{ "decreaseVoiceVolume", "voice chat quieter" },
			{ "keyHelp", "say what your last few key presses did" },
			{ "repeatAnnouncement", "repeat recent announcements; in the tutorial, the last instruction first" },
			{ "replyPrivateMessage", "reply to the last private message (online games)" },
			{ "speakPing", "say your ping to the server, in milliseconds (online games)" },
			{ "nextTarget", "lock on to the next target in the lock list, nearest first, and hear its number" },
			{ "previousTarget", "lock on to the previous target in the lock list" },
			{ "nextSideFilter", "change which side the lock list shows: all, enemies or allies; in free for all and death match, all, players or computer jets" },
			{ "previousSideFilter", "change the lock list's side filter, backwards" },
			{ "nextKindFilter", "change whether the lock list shows all targets, air targets or surface targets" },
			{ "previousKindFilter", "change the lock list's air or surface filter, backwards" },
			{ "saveGame", "save the story, in Mission mode" },
			{ "loadGame", "load a saved story, in Mission mode; it asks first" },
			{ "squadMenu", "open the squad menu, to command your allied fighters in a strike mission" },
			{ "dispatchMenu", "open the dispatch menu, to command one or some of your allied fighters in a strike mission" }
		};

		/// <summary>
		/// What an action does, in plain words. Actions added later without a description here are read from their name.
		/// </summary>
		public static string whatItDoes(Action a)
		{
			string d;
			if (descriptions.TryGetValue(a.ToString(), out d))
				return d;
			return KeyHelp.meaningOf(a.ToString());
		}

		/// <summary>
		/// Actions that only exist inside the game's own workings, not for the player.
		/// </summary>
		public static bool isInternal(Action a)
		{
			return a == Action.endStrafe || a == Action.cloak || a == Action.deCloak;
		}

		/// <summary>
		/// Every action the player can do, in the key map's order.
		/// </summary>
		public static List<Action> playerActions()
		{
			List<Action> list = new List<Action>();
			foreach (Action a in Enum.GetValues(typeof(Action)))
				if (!isInternal(a))
					list.Add(a);
			return list;
		}
	}
}
