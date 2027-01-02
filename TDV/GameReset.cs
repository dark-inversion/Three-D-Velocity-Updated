/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Added Dec 2026 (forum report): Enter or Q skips the refueler's radio calls.
* Added Dec 2026 (forum request): Settings, Reset clears the story's progress or everything the game keeps.
*/
using System;
using System.Collections.Generic;
using System.IO;

namespace TDV
{
	/// <summary>
	/// The full reset: deletes the game's settings, key maps, story progress and saves from its data folder. Only files
	/// the game is known to write are deleted, never the whole folder, and the player's own tracks and missions are kept.
	/// No game state here, so the tests can check it with a temporary folder.
	/// </summary>
	public static class GameReset
	{
		/// <summary>
		/// Left in the data folder by a full reset until the next start, which clears once more: the game saves some
		/// settings as it closes, and Windows won't delete a file that is still open.
		/// </summary>
		public const String PendingFile = "reset-pending.txt";

		private static readonly String[] files = {
			"settings.tdv*", "audio.cfg", "keymap.tdv", "gpkeymap.tdv", "jskeymap.tdv", "dev_*.tdv",
			"mission.tdv", "mission_save*.tdv", "mission_save*.jet", "jet_unlocks.tdv", "tutorial.tdv",
			"servers.json", "known_servers.txt", "muted*.txt", "update_skip.txt", "touch.cfg",
			"server_output.log", "trace.log", "error*.log"
		};

		/// <summary>Settings profiles, and copies of tracks that servers sent.</summary>
		private static readonly String[] folders = { "profiles", "servertracks" };

		/// <summary>
		/// Clears everything now and has the next start clear it again. Returns the names of what couldn't be
		/// deleted yet; the next start tries those again.
		/// </summary>
		public static List<String> start(String dataFolder)
		{
			File.WriteAllText(Path.Combine(dataFolder, PendingFile), "The game was reset. It finishes clearing its settings the next time it starts.\n");
			return clear(dataFolder);
		}

		/// <summary>Call first thing at start-up, before any settings are read: finishes a full reset, if there was one.</summary>
		/// <returns>True if there was a reset to finish.</returns>
		public static bool finishPending(String dataFolder)
		{
			String pending = Path.Combine(dataFolder, PendingFile);
			try
			{
				if (!File.Exists(pending))
					return false;
				// First, so that if it can't be deleted the game doesn't clear itself at every start.
				File.Delete(pending);
			}
			catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
			{
				return false;
			}
			clear(dataFolder);
			return true;
		}

		private static List<String> clear(String dataFolder)
		{
			List<String> failed = new List<String>();
			foreach (String pattern in files)
				foreach (String f in Directory.GetFiles(dataFolder, pattern))
					attempt(f, () => File.Delete(f), failed);
			foreach (String name in folders)
			{
				String folder = Path.Combine(dataFolder, name);
				if (Directory.Exists(folder))
					attempt(folder, () => Directory.Delete(folder, true), failed);
			}
			return failed;
		}

		private static void attempt(String path, Action delete, List<String> failed)
		{
			try
			{
				delete();
			}
			catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
			{
				failed.Add(Path.GetFileName(path));
			}
		}
	}
}
