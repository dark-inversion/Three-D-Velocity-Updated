/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*/
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace TDV
{
	/// <summary>
	/// Saved settings profiles: named copies of the player's controls (the keyboard key map, the gamepad and joystick
	/// button maps, and whether the game is played with the keyboard or a game controller), so they can switch
	/// between, say, a keyboard setup and a gamepad setup in one step from the Settings menu.
	/// Each profile is a folder under "profiles" in the game's data folder. Nothing here touches game state,
	/// so the tests can check it with a temporary folder.
	/// </summary>
	public static class SettingsProfiles
	{
		/// <summary>The key map files a profile holds, as named in the data folder.</summary>
		public static readonly String[] KeyMapFiles = { "keymap.tdv", "gpkeymap.tdv", "jskeymap.tdv" };

		private const String InfoFile = "profile.cfg";

		/// <summary>The longest name a profile may have.</summary>
		public const int MaxNameLength = 40;

		public static String profilesFolder(String dataFolder)
		{
			return Path.Combine(dataFolder, "profiles");
		}

		/// <summary>
		/// Makes a typed name safe to use as a folder name: keeps letters, digits, spaces, hyphens and underscores,
		/// trims it, and shortens it. Returns null if nothing usable is left.
		/// </summary>
		public static String cleanName(String typed)
		{
			if (typed == null)
				return null;
			StringBuilder s = new StringBuilder();
			foreach (char c in typed)
			{
				if (Char.IsLetterOrDigit(c) || c == ' ' || c == '-' || c == '_')
					s.Append(c);
			}
			String name = s.ToString().Trim();
			while (name.Contains("  "))
				name = name.Replace("  ", " ");
			if (name.Length > MaxNameLength)
				name = name.Substring(0, MaxNameLength).TrimEnd();
			return name.Length == 0 ? null : name;
		}

		/// <summary>The saved profiles, sorted by name.</summary>
		public static List<String> list(String dataFolder)
		{
			List<String> names = new List<String>();
			String root = profilesFolder(dataFolder);
			if (!Directory.Exists(root))
				return names;
			foreach (String d in Directory.GetDirectories(root))
			{
				if (File.Exists(Path.Combine(d, InfoFile)))
					names.Add(Path.GetFileName(d));
			}
			names.Sort(StringComparer.OrdinalIgnoreCase);
			return names;
		}

		public static bool exists(String dataFolder, String name)
		{
			return name != null && File.Exists(Path.Combine(profilesFolder(dataFolder), name, InfoFile));
		}

		/// <summary>
		/// Saves the current controls as a profile, replacing one of the same name.
		/// </summary>
		/// <param name="dataFolder">The game's data folder, where keymap.tdv and the others are.</param>
		/// <param name="name">A name already passed through <see cref="cleanName"/>.</param>
		/// <param name="useGameController">True if the game is being played with a game controller.</param>
		public static void save(String dataFolder, String name, bool useGameController)
		{
			String folder = Path.Combine(profilesFolder(dataFolder), name);
			Directory.CreateDirectory(folder);
			foreach (String f in KeyMapFiles)
			{
				String from = Path.Combine(dataFolder, f), to = Path.Combine(folder, f);
				if (File.Exists(from))
					File.Copy(from, to, true);
				else if (File.Exists(to))
					File.Delete(to); // the default map is in use, so the profile uses the default too
			}
			File.WriteAllText(Path.Combine(folder, InfoFile), "device=" + (useGameController ? "gameController" : "keyboard") + "\n");
		}

		/// <summary>
		/// Puts a profile's key maps in place in the data folder. A map the profile doesn't have is removed, so
		/// the game goes back to its default keys for it.
		/// </summary>
		/// <param name="useGameController">Whether the profile is played with a game controller.</param>
		/// <returns>False if there is no such profile.</returns>
		public static bool load(String dataFolder, String name, out bool useGameController)
		{
			useGameController = false;
			if (!exists(dataFolder, name))
				return false;
			String folder = Path.Combine(profilesFolder(dataFolder), name);
			useGameController = usesGameController(dataFolder, name);
			foreach (String f in KeyMapFiles)
			{
				String from = Path.Combine(folder, f), to = Path.Combine(dataFolder, f);
				if (File.Exists(from))
					File.Copy(from, to, true);
				else if (File.Exists(to))
					File.Delete(to);
			}
			return true;
		}

		/// <summary>Deletes a profile. Returns false if there was none of that name.</summary>
		public static bool delete(String dataFolder, String name)
		{
			if (!exists(dataFolder, name))
				return false;
			Directory.Delete(Path.Combine(profilesFolder(dataFolder), name), true);
			return true;
		}

		/// <summary>Whether a saved profile is played with a game controller, for saying in the menu.</summary>
		public static bool usesGameController(String dataFolder, String name)
		{
			String info = Path.Combine(profilesFolder(dataFolder), name, InfoFile);
			try
			{
				foreach (String line in File.ReadAllLines(info))
				{
					String l = line.Trim();
					if (l.StartsWith("device=", StringComparison.OrdinalIgnoreCase))
						return l.Substring(7).Trim().Equals("gameController", StringComparison.OrdinalIgnoreCase);
				}
			}
			catch (IOException)
			{
			}
			return false;
		}
	}
}
