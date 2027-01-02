/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Added Dec 2026 (Cory's request): the words of the recorded voice's clips, so text to speech can say a line when
* one of its recordings is missing. Kept free of game state so the tests can check it.
*/
using System;
using System.Collections.Generic;
using System.Text;

namespace TDV
{
	public static class RecordingWords
	{
		private static readonly Dictionary<String, String> words = new Dictionary<String, String>(StringComparer.OrdinalIgnoreCase) {
			// Targets
			{ "ab", "Airbase" }, { "ac", "Aircraft Carrier" }, { "bs", "Battleship" }, { "b", "Bridge" }, { "c", "Chopper" },
			{ "gt", "Guard Tower" }, { "i", "Island" }, { "island", "Island" }, { "db", "Dark Blaze" }, { "lb", "Landing Beacon" },
			{ "r", "Refueler" }, { "pp", "Powerplant" }, { "rs", "Radar Station" }, { "sb", "SAM Battery" }, { "t", "Tank" },
			{ "tg", "Training Grounds" }, { "ta", "Target" }, { "wm", "Missile" }, { "wcm", "Cruise Missile" },
			{ "oo", "Orion" }, { "oc", "Chopper" },
			// Allied fighters and the jets of a strike mission's fighters (Common.recordedNameOf). None of these are recorded.
			{ "al1", "Allied Fighter 1" }, { "al2", "Allied Fighter 2" }, { "al3", "Allied Fighter 3" }, { "al4", "Allied Fighter 4" },
			{ "al5", "Allied Fighter 5" }, { "al6", "Allied Fighter 6" }, { "al7", "Allied Fighter 7" }, { "al8", "Allied Fighter 8" },
			{ "alc1", "Allied Chopper 1" }, { "alc2", "Allied Chopper 2" }, { "alc3", "Allied Chopper 3" }, { "alc4", "Allied Chopper 4" },
			{ "alc5", "Allied Chopper 5" }, { "alc6", "Allied Chopper 6" }, { "alc7", "Allied Chopper 7" }, { "alc8", "Allied Chopper 8" },
			{ "alsb", "Allied SAM Battery" }, { "algt", "Allied Guard Tower" }, { "alt", "Allied Tank" }, { "albs", "Allied Battleship" },
			{ "altr", "Allied Truck" }, { "bo", "Heavy Bomber" }, { "tr", "Supply Truck" }, { "ec", "Enemy Carrier" },
			{ "jet-f16", "F-16," }, { "jet-f15", "F-15," }, { "jet-su27", "Su-27," }, { "jet-a10", "A-10," }, { "jet-f22", "F-22," },
			{ "jet-gripen", "Gripen," }, { "jet-x29", "X-29," },
			// A strike mission's marked targets. Not recorded either.
			{ "mustkill", "must kill," }, { "dontkill", "don't kill," },
			// Readouts
			{ "at", "at" }, { "and", "and" }, { "mc", "miles closure" }, { "nov", "nose on" }, { "tov", "tail on" }, { "wov", "wing on" },
			{ "above", "above" }, { "below", "below" }, { "abt", "above target" }, { "bt", "below target" }, { "feet", "feet" },
			{ "fpm", "feet per minute" }, { "dps", "degree per second" }, { "dsps", "degrees per second" }, { "p", "percent" },
			{ "pof", "pounds of fuel" }, { "mi", "mile" }, { "mis", "miles" }, { "miu", "minute" }, { "mius", "minutes" },
			{ "knots", "knots" }, { "rpm", "RPM" }, { "as", "Airspeed" }, { "es", "Engine speed" }, { "st", "Status" },
			{ "unknown", "Unknown" }, { "i0", "Upright" }, { "i1", "Inverted" }, { "sec", "Sector" }, { "ens", "Enter a sector" },
			{ "is", "Invalid sector" }, { "vs", "Heading for" }, { "yai", "You are in" }, { "pl", "place" }, { "points", "points" },
			{ "score", "Score" }, { "outof", "out of" }, { "race", "Race" }, { "deathmatch", "Death match" },
			{ "d1", "destroyed" }, { "d2", "destroyed" }, { "d3", "destroyed" }, { "d4", "destroyed" },
			{ "plast1", "last place" }, { "plast2", "last place" }, { "plast3", "last place" },
			{ "t0", "Blue team" }, { "t1", "Green team" }, { "t2", "Red team" }, { "t3", "Yellow team" },
			// Menus: main menu and settings
			{ "mainmenu_i", "Main Menu. Use your arrow keys to navigate the options. Press ESCAPE to back out of any menu." },
			{ "mainmenu_ijs", "Main Menu." }, { "mainmenu_1", "Start a new game" }, { "mainmenu_7", "Load a saved game" },
			{ "mainmenu_2", "Mode selection" }, { "mainmenu_3", "Test speakers" }, { "mainmenu_5", "Settings" },
			{ "mainmenu_6", "Sound description" }, { "mainmenu_4", "Exit" },
			{ "mainmenu_2_1", "Racing mode" }, { "mainmenu_2_2", "Death match mode" }, { "mainmenu_2_3", "Training mode" },
			{ "mainmenu_2_4", "Mission mode" }, { "mainmenu_2_5", "Autoplay mode" }, { "mainmenu_2_6", "Multiplayer mode" },
			{ "mainmenu_5_1", "Map keys" }, { "mainmenu_5_2", "Change input device" }, { "mainmenu_5_3", "Change performance options" },
			{ "mainmenu_5_4", "Speech" }, { "mainmenu_5_1_i", "What device would you like to map?" }, { "mainmenu_5_1_1", "Keyboard" },
			{ "mainmenu_5_1_2", "Game controller" }, { "mainmenu_5_3_i", "Are you experiencing audio stuttering?" },
			{ "mainmenu_5_3_1", "Yes, always" }, { "mainmenu_5_3_2", "Occasionally" }, { "mainmenu_5_3_3", "No, there is no stuttering" },
			{ "mainmenu_6_i", "Press ENTER on a sound to hear it" }, { "mainmenu_6_ij", "Press the fire button on a sound to hear it" },
			{ "mainmenu_7_i", "Select a slot from which to load" }, { "l_1", "1" }, { "l_2", "2" }, { "l_3", "3" },
			{ "ldne", "That slot could not be loaded" }, { "gce", "Game controller enabled" },
			{ "s1", "Target solution" }, { "s2", "Solid lock tone" }, { "s3", "Within vertical range of target" }, { "s4", "Turn signal" },
			{ "s5", "Altitude too low or too high" }, { "s6", "Stall warning" }, { "s7", "Stalling" }, { "s8", "Enemy has tagged you" },
			{ "s9", "Semi-radar-guided missile" }, { "s10", "Projectile" }, { "s11", "Active-radar-guided missile" },
			{ "s12", "Enemy has partial or full lock on you" }, { "s13", "Player canceled lock" }, { "s14", "Fuel warning" }, { "s15", "Rogue warning" },
			// Menus: map keys, and questions
			{ "ki", "Select a key. Press ESCAPE to save your changes." }, { "kd1", "Restore default keymap" },
			{ "kd2", "Selecting Yes will restore the default keymap. Are you sure you wish to do this?" }, { "kd3", "No" }, { "kd4", "Yes" },
			{ "kd5", "This key combination is already reserved." }, { "kp1", "This key is already assigned to" },
			{ "kp2", "Do you want to continue and assign it to this action instead?" },
			{ "q", "Do you really want to quit the game?" }, { "aspec", "You're out of this game. Do you want to watch the rest of it as a spectator?" },
			// Menus: in flight
			{ "o_i", "Ok Orion, here are your options." }, { "o_1", "Vertical range announcements" }, { "o_2", "Course change announcements" },
			{ "o_3", "Relative position auto trigger" }, { "o_7", "RIO announcements" }, { "o_4", "Save game" }, { "o_5", "Load game" },
			{ "o_6", "Exit" }, { "o_c", "Settings updated" }, { "o_1_5", "5 seconds" }, { "o_1_10", "10 seconds" }, { "o_1_15", "15 seconds" },
			{ "o_1_20", "20 seconds" }, { "o_1_25", "25 seconds" }, { "o_1_30", "30 seconds" }, { "on", "On" }, { "off", "Off" },
			// Online
			{ "c1", "Please wait..." }, { "c2", "Could not connect." }, { "c3", "You're now in the hangar." }, { "c4", "You have left the hangar" },
			{ "ng", "No games available" }, { "menuc_1", "Connect to the free-for-all game" }, { "menuc_2", "Connect to an existing game" },
			{ "menuc_3", "Start a new game" }, { "menuc_4", "Store" }, { "menuc_6", "Join chat room" }, { "menuc_7", "Create chat room" },
			{ "menuc_2_1", "Be a pilot" }, { "menuc_2_2", "Act as spectator" }, { "menuc_3_1", "Death match" }, { "menuc_3_2", "Team death" },
			{ "menuc_3_2_i", "What team would you like to play on?" }, { "menuc_3_2_1", "Blue team" }, { "menuc_3_2_2", "Green team" },
			{ "menuc_3_2_3", "Red team" }, { "menuc_3_2_4", "Yellow team" }, { "menuc_4_1", "Buy add-ons" }, { "menuc_4_2", "My add-ons" },
			{ "a1", "Decrease" }, { "a2", "Increase" }, { "a3", "Turn off" }, { "a4", "Turn on" },
			{ "j", "Waiting for players. Press ENTER to start the game." }, { "cn", "The game can't start yet" },
			{ "pw2", "Wrong call sign or password" }, { "ncs", "You need a call sign" },
			{ "enr", "Enter the name of the room" }, { "pw1", "Enter the password" }, { "pw3", "Should this room need a password?" }
		};

		private static readonly String[] places = { "first", "second", "third", "fourth", "fifth", "sixth", "seventh" };

		/// <summary>
		/// The words of one line given to recorded speech (pieces joined with '&amp;', numbers starting with "#"), such as
		/// "2 Guard Tower 12 o'clock 21.5 miles closure". Null if it has a clip whose words aren't known.
		/// </summary>
		/// <param name="keyName">Gives the words of keymapN.wav, the names in Map keys; may be null.</param>
		public static String of(String line, Func<int, String> keyName = null)
		{
			StringBuilder text = new StringBuilder();
			bool afterLetter = false;
			foreach (String piece in line.Split('&'))
			{
				if (piece.Length == 0)
					continue;
				bool letter = false;
				String w;
				if (piece.Contains('#'))
					w = piece.Substring(piece.IndexOf('#') + 1);
				else
					w = ofClip(piece, keyName, out letter);
				if (w == null)
					return null;
				// A sector's letters and number go together: "Sector C12".
				if (text.Length > 0 && !afterLetter)
					text.Append(' ');
				text.Append(w);
				afterLetter = letter;
			}
			return text.Length == 0 ? null : text.ToString();
		}

		private static String ofClip(String path, Func<int, String> keyName, out bool letter)
		{
			letter = false;
			String name = path.Substring(path.LastIndexOf('/') + 1);
			int dot = name.LastIndexOf('.');
			if (dot >= 0)
				name = name.Substring(0, dot);
			String w;
			if (words.TryGetValue(name, out w))
				return w;
			if (path.Contains("/ns/"))
				return ofNumber(name);
			int n;
			if (name.EndsWith("o") && int.TryParse(name.Substring(0, name.Length - 1), out n))
				return n + " o'clock";
			if (name.Length == 3 && name.StartsWith("s_"))
			{
				letter = true;
				return name.Substring(2).ToUpperInvariant();
			}
			if (name.StartsWith("keymap") && int.TryParse(name.Substring(6), out n))
				return keyName == null ? null : keyName(n);
			if (Array.IndexOf(places, name) >= 0)
				return name;
			if (name.StartsWith("p") && Array.IndexOf(places, name.Substring(1)) >= 0)
				return name.Substring(1) + " place";
			// Fighters and racers: f1 and r1, and of1 and or1 where the game says who was shot down or finished.
			String jet = name.StartsWith("o") ? name.Substring(1) : name;
			if (jet.Length == 2 && Char.IsDigit(jet[1]) && (jet[0] == 'f' || jet[0] == 'r'))
				return (jet[0] == 'f' ? "Fighter " : "Racer ") + jet[1];
			return null;
		}

		// A number's own clip, such as "20", "n20" or "npoint" ("n" is the radar's voice).
		private static String ofNumber(String name)
		{
			if (name.StartsWith("n"))
				name = name.Substring(1);
			if (name == "point")
				return "point";
			if (name == "-")
				return "minus";
			long n;
			return long.TryParse(name, out n) ? name : null;
		}
	}
}
