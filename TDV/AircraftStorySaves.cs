/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Added Dec 2026 (forum report): Enter or Q skips the refueler's radio calls.
* Added Dec 2026 (forum request): Alt+S saves and Alt+L loads the story, with the same menus as the in-flight options.
*/
using System;
using System.IO;
using BPCSharedComponent.ExtendedAudio;
using BPCSharedComponent.Input;

namespace TDV
{
	public partial class Aircraft
	{
		/// <summary>The save key (Alt+S by default): stops the game, asks for a slot and saves.</summary>
		private void saveKey()
		{
			if (storyCanBeSaved())
				withGameStopped(() => saveStoryMenu());
		}

		/// <summary>The load key (Alt+L by default): stops the game, asks for a slot, asks if they're sure, and loads.</summary>
		private void loadKey()
		{
			if (storyCanBeSaved())
				withGameStopped(() => loadStoryMenu());
		}

		/// <summary>True in the story mission itself, the only game that can be saved; otherwise says why not.</summary>
		private static bool storyCanBeSaved()
		{
			if (Options.isPlayingOnline)
				return false;
			if (Options.mode == Options.Modes.mission && !Options.isDemo)
				return true;
			SapiSpeech.purge();
			SapiSpeech.speak(Mission.isMission
				? "The simulations keep your score by themselves as you finish each one. You can save and load once the story mission starts."
				: "Only the story, Mission mode, can be saved and loaded.");
			return false;
		}

		/// <summary>Runs a menu with the flight stopped, as the in-flight options do.</summary>
		private void withGameStopped(System.Action menu)
		{
			pauseInput();
			Interaction.stopAndMute(false);
			menu();
			Interaction.resumeAndUnmute();
			resumeInput();
			// The Escape that left the menu isn't also the one that leaves the game.
			while (DXInput.isKeyHeldDown(Key.Escape) || DXInput.isJSButtonHeldDown())
				System.Threading.Thread.Sleep(10);
		}

		/// <summary>Asks for a slot. Returns 1 to 3, or 0 if the player backed out.</summary>
		private static int chooseSlot(String question)
		{
			String[] recorded = new String[StoryProgress.Slots], spoken = new String[StoryProgress.Slots];
			for (int i = 0; i < StoryProgress.Slots; i++)
			{
				recorded[i] = DSound.NumPath + "/" + (i + 1) + ".wav";
				spoken[i] = StoryProgress.slotName(i + 1, Common.savedAt(i + 1));
			}
			return Common.returnSvOrSr(() => Common.sVGenerateMenu("", recorded), () => Common.GenerateMenu(question, spoken), Options.menuVoiceMode) + 1;
		}

		private static void saveStoryMenu()
		{
			int slot = chooseSlot("Save in which slot?");
			if (slot == 0)
				return;
			try
			{
				Common.saveGame(slot);
				SapiSpeech.speak("Saved in slot " + slot + ".");
			}
			catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
			{
				SapiSpeech.speak("The game couldn't be saved: " + e.Message);
			}
		}

		/// <summary>Returns true if a game was loaded.</summary>
		private static bool loadStoryMenu()
		{
			int slot = chooseSlot("Load which slot?");
			if (slot == 0)
				return false;
			if (Common.savedAt(slot) == null)
			{
				SapiSpeech.speak("Slot " + slot + " is empty.");
				return false;
			}
			if (Common.GenerateMenu("Load slot " + slot + "? Anything since your last save will be lost.", new String[] { "No", "Yes" }) != 1)
				return false;
			bool loaded = Common.loadGame(slot);
			SapiSpeech.speak(loaded ? "Loaded slot " + slot + "."
				: "Slot " + slot + " couldn't be loaded. The saved game may be damaged. Your current flight goes on.");
			return loaded;
		}
	}
}
