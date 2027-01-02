/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*
* Added in 2026: the "Choose your jet" menu (main menu and hangar), and which jet the player flies.
*/
using System;
using System.Collections.Generic;

namespace TDV
{
	public static partial class Jets
	{
		/// <summary>
		/// Set while a saved game is loading: the jet that game was saved with, so loading never swaps jets
		/// mid-mission. Null otherwise.
		/// </summary>
		public static Jet loadedGameJet;

		private static JetUnlocks m_unlocks;

		/// <summary>Jets unlocked for offline play (jet_unlocks.tdv).</summary>
		public static JetUnlocks unlocks
		{
			get
			{
				if (m_unlocks == null)
					m_unlocks = new JetUnlocks(Addendums.File.appPath + "/jet_unlocks.tdv");
				return m_unlocks;
			}
		}

		/// <summary>
		/// The jet the player flies in a new flight. A locked jet gives the original jet; online, the server then says
		/// which jet this player really flies (see Client, cmd_jetType for our own tag).
		/// </summary>
		public static Jet forPlayer()
		{
			if (loadedGameJet != null && Options.isLoading)
				return loadedGameJet;
			Jet j = byId(Options.jetType);
			return unlocks.has(j) ? j : Original;
		}

		/// <summary>Called when the player wins the story mission's final fight: unlocks the X-29 for offline play.</summary>
		public static void storyMissionFinished()
		{
			if (unlocks.unlock(X29))
				SapiSpeech.speak("You've unlocked the " + X29.Name + ". Choose it from Choose your jet in the main menu.", SapiSpeech.SpeakFlag.noInterruptButStop);
		}
	}

	/// <summary>The spoken "Choose your jet" menu.</summary>
	public static class JetMenu
	{
		/// <summary>
		/// The ids of the jets the player may pick: online on a server that checks unlocks, what that server allows
		/// (and anything it unlocks is kept for offline play too); otherwise what's unlocked on this computer.
		/// </summary>
		private static HashSet<byte> available()
		{
			HashSet<byte> open = new HashSet<byte>();
			if (Options.isPlayingOnline && Client.serverChecksJetUnlocks)
			{
				foreach (byte id in Client.getUnlockedJets())
				{
					open.Add(id);
					Jet j = Jets.find(id);
					if (j != null)
						Jets.unlocks.unlock(j);
				}
				return open;
			}
			foreach (Jet j in Jets.All)
				if (Jets.unlocks.has(j))
					open.Add(j.Id);
			return open;
		}

		/// <summary>
		/// Asks the host of a new online game whether everyone may fly any jet or must fly the host's, and tells the
		/// server (before the game is created). Returns false if they pressed Escape.
		/// </summary>
		public static bool askJetRule()
		{
			if (!Client.serverChecksJetUnlocks)
				return true;
			String mine = Jets.byId(Options.jetType).Name;
			int rule = GameFlow.spokenMenu("Which jets can players fly in this game?",
				new String[] { "Any jet: everyone flies their own choice", "Same jet for everyone: the " + mine + ", your jet" }, 0);
			if (rule < 0)
				return false;
			Client.sendCommand(CSCommon.cmd_jets, CSCommon.jets_setRule, (byte)rule);
			return true;
		}

		/// <summary>
		/// Lets the player pick a jet: the list says each jet's name and a few words, choosing one reads its
		/// description and figures, then asks to confirm. Saves the choice and, online, tells the server.
		/// </summary>
		public static void choose()
		{
			IList<Jet> jets = Jets.All;
			HashSet<byte> open = available();
			int index = 0;
			for (int i = 0; i < jets.Count; i++)
				if (jets[i].Id == Options.jetType)
					index = i;
			while (true)
			{
				String[] items = new String[jets.Count];
				for (int i = 0; i < jets.Count; i++)
					items[i] = jets[i].Name + (jets[i].Id == Options.jetType ? " (your jet)" : "")
						+ (open.Contains(jets[i].Id) ? "" : " (locked)") + ": " + jets[i].Summary;
				int choice = GameFlow.spokenMenu("Choose your jet. You're flying the " + Jets.byId(Options.jetType).Name + ".", items, index);
				if (choice < 0 || choice >= jets.Count)
					return;
				index = choice;
				Jet j = jets[choice];
				if (!open.Contains(j.Id))
				{
					GameFlow.spokenMenu(j.Name + " is locked. " + j.UnlockHint + " " + j.Description + " " + j.statsText(), new String[] { "Back to the jet list" }, 0);
					continue;
				}
				int confirm = GameFlow.spokenMenu(j.Name + ". " + j.Description + " " + j.statsText(),
					new String[] { "Fly the " + j.Name, "Back to the jet list", "Hear about the " + j.Name + " again" }, 0);
				while (confirm == 2)
					confirm = GameFlow.spokenMenu(j.Name + ". " + j.Description + " " + j.statsText(),
						new String[] { "Fly the " + j.Name, "Back to the jet list", "Hear about the " + j.Name + " again" }, 0);
				if (confirm != 0)
					continue;
				Options.jetType = j.Id;
				Options.writeToFile();
				if (Options.isPlayingOnline && Client.serverKnowsJets)
					Client.sendJetType();
				SapiSpeech.speak("You'll fly the " + j.Name + ". Training always uses the original jet.", SapiSpeech.SpeakFlag.interruptable);
				return;
			}
		}
	}
}
