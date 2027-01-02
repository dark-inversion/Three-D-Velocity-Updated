/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Added in 2026 for the spoken tutorial.
* Changes (Dec 2026, balancing): key help knows the Equals key (nearest ally).
*/
using System;
using System.Collections.Generic;
using System.Threading;
using BPCSharedComponent.Input;
using Action = TDV.Aircraft.Action;

namespace TDV.Tutorial
{
	/// <summary>
	/// "Try your controls": press any key, button, stick, trigger or D-pad direction and hear what it does in a
	/// flight, without anything happening. Escape twice in a row (or the controller's back button twice) leaves.
	/// </summary>
	public static class ButtonExplorer
	{
		private const int stickX = 6, stickY = 5, rudder = 3; // how far a stick must move to count, out of 11, 9 and 5
		private const int throttleRange = 100, throttleStep = 8;

		/// <summary>
		/// Set by a device with controls of its own, such as a phone's gestures: called with true as the explorer starts and
		/// false as it ends. In between, the device says itself what those do. Null elsewhere.
		/// </summary>
		public static Action<bool> ownControls;
		/// <summary>What the explorer says first on such a device.</summary>
		public static string ownIntro;
		/// <summary>Set by such a device to leave the explorer.</summary>
		public static volatile bool leave;

		/// <summary>
		/// Runs the explorer. In a flight, pass the jet's throttle range, which the explorer borrows and gives back.
		/// </summary>
		public static void run(int flightThrottleMin = -1, int flightThrottleMax = -1)
		{
			try
			{
				leave = false;
				ownControls?.Invoke(true);
				explore();
			}
			finally
			{
				ownControls?.Invoke(false);
				if (DXInput.isJSEnabled() && flightThrottleMax > flightThrottleMin)
				{
					DXInput.setJSSliderRange(flightThrottleMin, flightThrottleMax);
					DXInput.setJSZRange(flightThrottleMin, flightThrottleMax);
				}
				SapiSpeech.purge();
				// So the Escape or back press that left isn't also taken by the menu or the flight.
				waitForRelease();
				DXInput.resetKeys();
				DXInput.resetJSB();
			}
		}

		private static void explore()
		{
			bool controller = DXInput.isJSEnabled();
			bool gamepad = controller && DXInput.isGamepad();
			string backButton = controller ? DXInput.getJSButtonName(1) : null;
			if (controller)
			{
				DXInput.setJSSliderRange(0, throttleRange);
				DXInput.setJSZRange(0, throttleRange);
			}
			say(ownIntro ?? "Try your controls. Press any key" + (controller ? (gamepad ? ", button, stick, trigger or D-pad direction" : ", button, stick, throttle or hat direction") : "")
				+ ", and I'll say what it does in a flight. Nothing will actually happen. To leave, press Escape twice in a row"
				+ (controller ? ", or " + backButton + " twice in a row" : "") + ".", true);
			waitForRelease();

			HashSet<Key> keysDown = new HashSet<Key>();
			HashSet<int> buttonsDown = new HashSet<int>();
			DXInput.DirectionalPadPositions lastPad = DXInput.DirectionalPadPositions.neutral;
			string xZone = "", yZone = "", rzZone = "";
			int lastThrottle = controller ? readThrottle() : 0;
			string lastInput = null; // so pressing the back control twice in a row leaves

			while (!leave)
			{
				Thread.Sleep(20);
				// Keyboard
				Key[] keys = DXInput.getKeys() ?? new Key[0];
				HashSet<Key> now = new HashSet<Key>(keys);
				foreach (Key k in keys)
				{
					if (keysDown.Contains(k))
						continue;
					string id = "key " + k;
					if (k == Key.Escape && lastInput == id)
						return;
					lastInput = id;
					say(describeKey(k, now) + (k == Key.Escape ? " Press Escape again to leave the explorer." : ""), false);
				}
				keysDown = now;
				if (!controller)
					continue;

				DXInput.updateJSState();
				// Buttons
				int[] buttons = DXInput.getJSKeys() ?? new int[0];
				HashSet<int> pressed = new HashSet<int>(buttons);
				foreach (int b in buttons)
				{
					if (buttonsDown.Contains(b))
						continue;
					string id = "button " + b;
					if (b == 1 && lastInput == id)
						return;
					lastInput = id;
					say(describeButton(b) + (b == 1 ? " Press it again to leave the explorer." : ""), false);
				}
				buttonsDown = pressed;

				// D-pad or hat
				DXInput.DirectionalPadPositions pad = DXInput.JSDirectionalPad();
				if (pad != lastPad && pad != DXInput.DirectionalPadPositions.neutral && Enum.IsDefined(typeof(DXInput.DirectionalPadPositions), pad))
				{
					lastInput = "pad " + pad;
					say(describePad(pad, gamepad), false);
				}
				lastPad = pad;

				// Sticks
				string zone = DXInput.JSXAxis() <= -stickX ? "left" : DXInput.JSXAxis() >= stickX ? "right" : "";
				if (zone != xZone && zone != "")
				{
					lastInput = "x " + zone;
					say(capitalize(ControllerScheme.describeAnalog(zone == "left" ? Action.bankLeft : Action.bankRight, gamepad)) + ": "
						+ (zone == "left" ? "bank left" : "bank right") + ". Pull back to tighten the turn. Pull back and push a little over halfway to the side for a barrel roll.", false);
				}
				xZone = zone;
				zone = DXInput.JSYAxis() >= stickY ? "back" : DXInput.JSYAxis() <= -stickY ? "forward" : "";
				if (zone != yZone && zone != "")
				{
					lastInput = "y " + zone;
					say(capitalize(ControllerScheme.describeAnalog(zone == "back" ? Action.ascend : Action.descend, gamepad)) + ": "
						+ Controls.whatItDoes(zone == "back" ? Action.ascend : Action.descend) + ". Let go to level the nose.", false);
				}
				yZone = zone;
				zone = DXInput.JSRZAxis() <= -rudder ? "left" : DXInput.JSRZAxis() >= rudder ? "right" : "";
				if (zone != rzZone && zone != "")
				{
					lastInput = "rz " + zone;
					say((gamepad ? "Right stick, pushed " + zone : "Rudder, " + zone) + ": turn " + zone + " without banking.", false);
				}
				rzZone = zone;

				// Throttle
				int t = readThrottle();
				if (Math.Abs(t - lastThrottle) >= throttleStep)
				{
					bool up = t > lastThrottle;
					lastInput = "throttle";
					say(capitalize(ControllerScheme.describeAnalog(up ? Action.throttleUp : Action.throttleDown, gamepad)) + ": "
						+ (up ? "throttle up" : "throttle down") + ", now " + (t * 100 / throttleRange) + " percent."
						+ (up ? " Full throttle lights the afterburners." : ""), false);
					lastThrottle = t;
				}
			}
		}

		private static int readThrottle()
		{
			try
			{
				return DXInput.useSlider ? DXInput.JSSlider() : DXInput.useZ ? DXInput.JSZAxis() : 0;
			}
			catch (Exception)
			{
				return 0;
			}
		}

		/// <summary>
		/// What a key does, with whichever modifiers are held, the way the game reads it in a flight.
		/// </summary>
		public static string describeKey(Key k, ICollection<Key> held)
		{
			if (KeyNames.isModifier(k))
				return KeyNames.modifierName(k) + ". Hold it and press another key to hear that combination.";
			string shift = held.Contains(Key.LeftShift) || held.Contains(Key.RightShift) ? "Shift" : null;
			string ctrl = held.Contains(Key.LeftControl) || held.Contains(Key.RightControl) ? "Control" : null;
			string alt = held.Contains(Key.LeftAlt) || held.Contains(Key.RightAlt) ? KeyNames.modifierName(Key.LeftAlt) : null;
			string prefix = (ctrl != null ? ctrl + " plus " : "") + (alt != null ? alt + " plus " : "") + (shift != null ? shift + " plus " : "");
			string spoken = prefix + KeyNames.name(k);

			string fixedMeaning = fixedKey(k, shift != null, alt != null);

			List<string> does = new List<string>();
			List<string> plain = new List<string>();
			foreach (Action a in Controls.playerActions())
			{
				if (KeyMap.keysData == null || (int)a - 1 >= KeyMap.keysData.Length)
					continue;
				KeyData d = KeyMap.keysData[(int)a - 1];
				if (d.real != (long)k)
					continue;
				if (d.modifier > 0 && d.modifier != (long)Key.Return)
				{
					if (held.Contains((Key)d.modifier) || heldSameKind((Key)d.modifier, held))
						does.Add(Controls.whatItDoes(a));
				}
				else
					plain.Add(Controls.whatItDoes(a));
			}
			// An action on the key alone still happens with a modifier held, unless the modifier makes it a different action.
			if (does.Count == 0)
				does = plain;
			if (fixedMeaning != null)
				does.Insert(0, fixedMeaning);
			if (does.Count == 0)
				return spoken + ": does nothing in a flight.";
			return spoken + ": " + string.Join(", and ", does) + ".";
		}

		private static bool heldSameKind(Key modifier, ICollection<Key> held)
		{
			string kind = KeyNames.modifierName(modifier);
			foreach (Key h in held)
				if (KeyNames.isModifier(h) && KeyNames.modifierName(h) == kind)
					return true;
			return false;
		}

		/// <summary>
		/// Keys the game always uses for the same thing, which can't be changed in the key map.
		/// </summary>
		private static string fixedKey(Key k, bool shift, bool alt)
		{
			if (shift)
			{
				switch (k)
				{
					case Key.F1: return "say your sector";
					case Key.F2: return "say your lap, in a race";
					case Key.F3: return "say how many miles you've flown (in a race, along this part of the course). For the distance to your target, use F1";
					case Key.F4: return "say your course";
					case Key.F5: return "say your target's damage";
				}
			}
			else if (alt)
			{
				switch (k)
				{
					case Key.F1: return "say your fuel";
					case Key.F2: return "say your ammunition";
					case Key.F3: return "say your rank";
					case Key.F5: return "say your engine damage";
				}
			}
			else
			{
				switch (k)
				{
					case Key.F1: return "say your target";
					case Key.F2: return "say your speed";
					case Key.F3: return "say your altitude";
					case Key.F4: return "say your angle of attack, how far the nose is up or down";
					case Key.F5: return "say your damage";
					case Key.Equals: return "say where your nearest ally is: an allied fighter or chopper, another pilot in a co-op strike or on your team, or else your carrier";
					case Key.Tab: return "status menu: press Tab, then a letter, such as S for speed, A for altitude, C for course, F for fuel, E for turn rate. Press Tab twice for your target's status";
					case Key.F12: return "repeat the instruction, in the tutorial";
					case Key.Backslash: return "push to talk: hold it to talk to the other players in voice chat, in online games";
					case Key.T: return "in a hand-to-hand fight, say your opponent's health";
					case Key.H: return "in a hand-to-hand fight, say your health";
					case Key.L: return "while spectating an online game, choose which player to follow";
					case Key.Return: return "choose, in menus";
				}
			}
			return null;
		}

		public static string describeButton(int b)
		{
			string name = DXInput.getJSButtonName(b);
			// While the readout button is held, say what the button reads instead.
			bool readouts = KeyMap.readoutButton >= 0 && b != KeyMap.readoutButton && DXInput.isJSButtonHeldDown(KeyMap.readoutButton);
			int a = KeyMap.jsButtonAssignedTo(b, readouts);
			if (readouts)
				return name + (a == 0 ? ", with the readout button held: no readout." : ", with the readout button held: " + Controls.whatItDoes((Action)a) + ".");
			string menu = b == 0 ? " In menus, it chooses." : b == 1 ? " In menus, it goes back." : "";
			if (a == 0)
				return name + ": does nothing in a flight." + menu;
			return name + ": " + Controls.whatItDoes((Action)a) + "." + menu;
		}

		private static string describePad(DXInput.DirectionalPadPositions pad, bool gamepad)
		{
			string name = (gamepad ? "D-pad " : "Hat ") + pad;
			switch (pad)
			{
				case DXInput.DirectionalPadPositions.up:
					return name + ": music louder. In menus, moves up.";
				case DXInput.DirectionalPadPositions.down:
					return name + ": music quieter. In menus, moves down.";
				default:
					return name + ": switch between cockpit and outside view. In menus, moves " + (pad == DXInput.DirectionalPadPositions.left ? "up." : "down.");
			}
		}

		private static string capitalize(string s)
		{
			if (string.IsNullOrEmpty(s))
				return s;
			if (s.StartsWith("the "))
				s = s.Substring(4);
			return char.ToUpperInvariant(s[0]) + s.Substring(1);
		}

		private static void say(string text, bool wait)
		{
			SapiSpeech.purge();
			SapiSpeech.speak(text, wait ? SapiSpeech.SpeakFlag.interruptable : SapiSpeech.SpeakFlag.none);
		}

		private static void waitForRelease()
		{
			while (DXInput.isKeyHeldDown() || DXInput.isJSButtonHeldDown())
				Thread.Sleep(10);
		}

		/// <summary>
		/// Every action and how to do it with the controls in use, as a menu to scroll through, then the readouts.
		/// </summary>
		public static void controlsList()
		{
			IControlScheme s = Controls.current;
			List<string> items = new List<string>();
			foreach (Action a in Controls.playerActions())
			{
				string how = s.describe(a);
				items.Add(capitalize(Controls.whatItDoes(a)) + ": " + (how ?? "not assigned"));
			}
			foreach (Readout r in Enum.GetValues(typeof(Readout)))
			{
				string what = r == Readout.statusMenu ? "Status menu, then a letter" : "Say your " + KeyNames.splitWords(r.ToString()).ToLowerInvariant();
				items.Add(what + ": " + s.describe(r));
			}
			Common.GenerateMenu("Your " + s.deviceName + " controls. Use the arrows to read them, and Escape to go back.", items.ToArray(), 0);
		}
	}
}
