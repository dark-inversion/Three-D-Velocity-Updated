/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*/
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using BPCSharedComponent.Input;

namespace TDV
{
	/// <summary>
	/// Spoken help on demand: remembers the last few keys the player pressed in flight, so pressing the key help key
	/// (H by default) says what each of them does. Kept free of game state so the tests can check it.
	/// </summary>
	public static class KeyHelp
	{
		/// <summary>How many recent keys are said.</summary>
		public const int MaxShown = 5;

		private sealed class Item
		{
			public String Id;
			public String Description;
		}

		private static readonly object gate = new object();
		private static readonly List<Item> items = new List<Item>(); // newest first

		/// <summary>Forgets the keys pressed so far (a new flight is starting).</summary>
		public static void clear()
		{
			lock (gate)
				items.Clear();
		}

		/// <summary>
		/// Notes a key press. Holding a key down (or pressing it again) doesn't add it twice in a row; the description
		/// is only worked out for a new entry.
		/// </summary>
		/// <param name="id">What was pressed, such as the action's name, so repeats can be recognised.</param>
		/// <param name="describe">Gives the text to say, such as "Space: fire weapon".</param>
		public static void record(String id, Func<String> describe)
		{
			lock (gate)
			{
				if (items.Count > 0 && items[0].Id == id)
					return;
				// Pressing a key that was pressed a little earlier moves it to the front instead of repeating it.
				items.RemoveAll(i => i.Id == id);
			}
			String description;
			try
			{
				description = describe();
			}
			catch (Exception)
			{
				return;
			}
			if (String.IsNullOrEmpty(description))
				return;
			lock (gate)
			{
				items.Insert(0, new Item { Id = id, Description = description });
				if (items.Count > MaxShown)
					items.RemoveRange(MaxShown, items.Count - MaxShown);
			}
		}

		/// <summary>What the key help key says: the last few keys, newest first.</summary>
		public static String describe()
		{
			lock (gate)
			{
				if (items.Count == 0)
					return "You haven't pressed any flight keys yet. Press a key, then press this key again to hear what it does.";
				StringBuilder s = new StringBuilder(items.Count == 1 ? "Your last key: " : "Your last keys, newest first: ");
				for (int i = 0; i < items.Count; i++)
				{
					s.Append(items[i].Description);
					s.Append(". ");
				}
				return s.ToString().TrimEnd();
			}
		}

		/// <summary>What each action does, in plain words, by the action's name.</summary>
		private static readonly Dictionary<String, String> meanings = new Dictionary<String, String>
		{
			{ "throttleUp", "throttle up" },
			{ "throttleDown", "throttle down" },
			{ "ascend", "nose up, climb" },
			{ "descend", "nose down, dive" },
			{ "level", "level out" },
			{ "levelBank", "level the wings only, and keep climbing or descending" },
			{ "levelNose", "stop climbing or descending, and keep turning" },
			{ "turnLeft", "rudder left" },
			{ "turnRight", "rudder right" },
			{ "bankLeft", "bank left" },
			{ "bankRight", "bank right" },
			{ "leftBarrelRoll", "barrel roll left" },
			{ "rightBarrelRoll", "barrel roll right" },
			{ "splitS", "split S, roll over and dive to turn around" },
			{ "brake", "air brake" },
			{ "retractLandingGear", "landing gear up or down" },
			{ "registerLock", "lock on to a target, or break the lock" },
			{ "fireWeapon", "fire the selected weapon" },
			{ "switchWeapon", "switch to the next weapon" },
			{ "autoelevation", "climb or dive to the locked target's height" },
			{ "sectorNav", "fly to a sector" },
			{ "activateAfterburners", "afterburners" },
			{ "requestRefuel", "ask for mid-air refuelling" },
			{ "weaponsRadar", "weapons radar, lists missiles near you" },
			{ "togglePointOfView", "switch between cockpit and outside view" },
			{ "pauseGame", "pause" },
			{ "stopSAPI", "stop speech" },
			{ "increaseMusicVolume", "music louder" },
			{ "decreaseMusicVolume", "music quieter" },
			{ "optionsMenu", "in-flight options menu" },
			{ "whoIs", "players on the server: message them, see their stats or mute them" },
			{ "chat", "send a chat message" },
			{ "prevMessage", "previous chat message" },
			{ "nextMessage", "next chat message" },
			{ "copyMessage", "copy the chat message" },
			{ "exitGame", "leave the game" },
			{ "switchToWeapon1", "select weapon 1" },
			{ "switchToWeapon2", "select weapon 2" },
			{ "switchToWeapon3", "select weapon 3" },
			{ "switchToWeapon4", "select weapon 4" },
			{ "switchToWeapon5", "select weapon 5" },
			{ "admin", "server admin menu" },
			{ "addBot", "add a computer jet" },
			{ "removeBot", "remove a computer jet" },
			{ "increaseSoundVolume", "game sounds louder" },
			{ "decreaseSoundVolume", "game sounds quieter" },
			{ "increaseVoiceVolume", "voice chat louder" },
			{ "decreaseVoiceVolume", "voice chat quieter" },
			{ "keyHelp", "say what your last keys did" },
			{ "repeatAnnouncement", "repeat what the game just said; press again to go further back" },
			{ "replyPrivateMessage", "reply to the last private message" },
			{ "nextTarget", "lock on to the next target, nearest first" },
			{ "previousTarget", "lock on to the target before" },
			{ "nextSideFilter", "lock list shows: all, enemies or allies (players or computer jets in free for all and death match)" },
			{ "previousSideFilter", "lock list side filter, backwards" },
			{ "nextKindFilter", "lock list shows: all, air or surface targets" },
			{ "previousKindFilter", "lock list air or surface filter, backwards" },
			{ "saveGame", "save the story" },
			{ "loadGame", "load a saved story" },
			{ "squadMenu", "squad menu, orders for your allies in a strike mission" },
			{ "dispatchMenu", "dispatch menu, orders for one or some of your allies in a strike mission" },
			{ "readoutButton", "hold for readouts: the other buttons then say your speed, altitude and more" },
			{ "readSpeed", "say your airspeed" },
			{ "readAltitude", "say your altitude" },
			{ "readHeading", "say your heading" },
			{ "readFuel", "say your fuel" },
			{ "readTarget", "say where your target is" },
			{ "readDamage", "say your damage" },
			{ "readAmmunition", "say your ammunition" },
			{ "readSector", "say your sector" },
			{ "readClimbRate", "say your climb or descent rate" },
			{ "readNoseAngle", "say your nose angle" },
			{ "readBankAngle", "say your bank angle" },
			{ "readTurnRate", "say your turn rate" },
			{ "readDistance", "say the distance flown" },
			{ "readObjective", "say your mission objective" },
			{ "readEngine", "say your engine damage" },
			{ "readPlace", "say your place in the race" },
			{ "readLap", "say your lap" },
			{ "speakPing", "say your ping to the server, in milliseconds (online games)" },
		};

		private static readonly Regex camelSplit = new Regex(@"(?<=[a-z])(?=[A-Z0-9])|(?<=[0-9])(?=[A-Za-z])");

		/// <summary>What an action does, given its name (Aircraft.Action's ToString()).</summary>
		public static String meaningOf(String actionName)
		{
			String m;
			if (meanings.TryGetValue(actionName, out m))
				return m;
			return camelSplit.Replace(actionName, " ").ToLowerInvariant();
		}

		/// <summary>A key's name as a person would say it, such as "Page Down", "1" or "Backspace".</summary>
		public static String keyName(Key k)
		{
			switch (k)
			{
				case Key.Unknown: return "no key";
				case Key.Back: return "Backspace";
				case Key.Return: return "Enter";
				case Key.Grave: return "Grave accent";
				case Key.LeftControl:
				case Key.RightControl: return "Control";
				case Key.LeftShift:
				case Key.RightShift: return "Shift";
				case Key.LeftAlt:
				case Key.RightAlt: return "Alt";
				case Key.Up: return "Up arrow";
				case Key.Down: return "Down arrow";
				case Key.Left: return "Left arrow";
				case Key.Right: return "Right arrow";
				case Key.Capital: return "Caps Lock";
				case Key.Multiply: return "Numpad star";
				case Key.Subtract: return "Numpad minus";
				case Key.Add: return "Numpad plus";
				case Key.Decimal: return "Numpad decimal";
				case Key.Divide: return "Numpad slash";
			}
			String n = k.ToString();
			if (n.Length == 2 && n[0] == 'D' && Char.IsDigit(n[1]))
				return n.Substring(1);
			if (n.StartsWith("NumberPad"))
				return "Numpad " + camelSplit.Replace(n.Substring(9), " ");
			return camelSplit.Replace(n, " ");
		}

		/// <summary>
		/// A keyboard assignment as said aloud, such as "Shift+F6" or "Space". The modifier is -1 or 0 for none
		/// (the way the key map saves it).
		/// </summary>
		public static String assignmentName(long modifier, long key)
		{
			if (key <= 0)
				return null;
			String k = keyName((Key)key);
			if (modifier <= 0)
				return k;
			return keyName((Key)modifier) + "+" + k;
		}
	}
}
