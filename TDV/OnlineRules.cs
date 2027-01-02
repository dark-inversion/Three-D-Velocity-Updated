/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*/
using System;
using System.IO;
using System.Threading;
using BPCSharedComponent.Input;

namespace TDV
{
	/// <summary>
	/// How an online death match is scored, chosen by its host: last jet standing (the original game), timed (most
	/// kills when time is up) or a kill target (first to so many kills). In the last two, shot-down pilots come back
	/// a few seconds later. The server keeps score and decides who won (TDVServer/MatchScoring.cs); this side picks
	/// the rule, says it, and brings the player back.
	/// </summary>
	public static class OnlineRules
	{
		/// <summary>Same numbers as the server's ScoringRule.</summary>
		public enum Rule : byte
		{
			lastStanding = 0,
			timed = 1,
			killTarget = 2
		}

		public static readonly int[] MinuteChoices = { 3, 5, 10, 15, 20, 30 };
		public static readonly int[] TargetChoices = { 3, 5, 10, 15, 20 };

		/// <summary>The rule of the game the player is in, from the server.</summary>
		public static Rule rule = Rule.lastStanding;
		public static int minutes, target;
		private static long endsAtMs = -1;
		private static bool wasHost;

		/// <summary>True while the player is in a game where shot-down pilots come back.</summary>
		public static bool respawns
		{
			get { return rule != Rule.lastStanding; }
		}

		/// <summary>Set when the player was shot down in a game with respawns, so the hangar brings them back.</summary>
		public static volatile bool respawnPending;

		/// <summary>The server told us the rule of the game we're in (cmd_gameRules).</summary>
		public static void received(byte r, int mins, int killTarget, int secondsLeft)
		{
			rule = Enum.IsDefined(typeof(Rule), r) ? (Rule)r : Rule.lastStanding;
			minutes = mins;
			target = killTarget;
			endsAtMs = secondsLeft >= 0 ? Environment.TickCount64 + secondsLeft * 1000L : -1;
		}

		/// <summary>The server ended the game: nothing to come back to.</summary>
		public static void gameEnded()
		{
			rule = Rule.lastStanding;
			respawnPending = false;
			endsAtMs = -1;
		}

		/// <summary>
		/// Called as the player's online death match ends on this side. If they were shot down in a game with
		/// respawns that is still going, the hangar brings them straight back.
		/// </summary>
		public static void noteLocalGameOver(bool playerDown)
		{
			respawnPending = shouldRespawn(respawns, playerDown, Options.serverEndedGame, Options.abortGame);
			if (respawnPending)
				wasHost = Client.gameHost;
			else
				rule = Rule.lastStanding;
		}

		/// <summary>True if a player whose game just ended should come back into it.</summary>
		public static bool shouldRespawn(bool respawns, bool playerDown, bool serverEnded, bool quit)
		{
			return respawns && playerDown && !serverEnded && !quit;
		}

		/// <summary>
		/// Brings a shot-down player back into their game: a short countdown they can stop with Escape, then
		/// cmd_respawn. True if they are back in.
		/// </summary>
		public static bool tryRespawn()
		{
			respawnPending = false;
			SapiSpeech.speak("You'll be back in the fight in 3 seconds. Press Escape to stay in the hangar.");
			long until = Environment.TickCount64 + 3000;
			while (Environment.TickCount64 < until)
			{
				if (DXInput.isFirstPress(Key.Escape))
				{
					SapiSpeech.speak("Staying in the hangar.", SapiSpeech.SpeakFlag.interruptable);
					rule = Rule.lastStanding;
					return false;
				}
				Thread.Sleep(20);
			}
			BinaryReader r;
			Interaction.enteringOnlineGame(false); // the same game: its combat log goes on
			if (!Client.tryGetResponse(CSCommon.buildCMDString(CSCommon.cmd_respawn), out r))
				return false;
			bool back;
			using (r)
				back = r.ReadBoolean();
			if (!back)
			{
				SapiSpeech.speak("That game has ended.", SapiSpeech.SpeakFlag.interruptable);
				rule = Rule.lastStanding;
				return false;
			}
			Options.mode = Options.Modes.oneOnOne;
			Options.entryMode = 0;
			Client.gameHost = wasHost;
			return true;
		}

		/// <summary>
		/// The host's choice when creating a death match. Sends nothing; returns false if the host backed out.
		/// Starts on the server's suggested rule.
		/// </summary>
		public static bool choose(out Rule chosen, out int mins, out int kills)
		{
			chosen = Rule.lastStanding;
			mins = 10;
			kills = 5;
			if (!Client.serverHasScoring)
				return true; // an older server: the original rules
			BinaryReader d;
			if (Client.tryGetResponse(CSCommon.buildCMDString(CSCommon.cmd_ruleDefaults), out d))
			{
				using (d)
				{
					byte r = d.ReadByte();
					chosen = Enum.IsDefined(typeof(Rule), r) ? (Rule)r : Rule.lastStanding;
					mins = d.ReadInt32();
					kills = d.ReadInt32();
				}
			}
			int c = Common.GenerateMenu("How is this death match won?", new[] {
				"Last jet standing: shot-down pilots are out, the last one flying wins",
				"Timed: most kills when the time is up wins. Shot-down pilots come back",
				"Kill target: first to a number of kills wins. Shot-down pilots come back"
			}, (int)chosen);
			if (c < 0)
				return false;
			chosen = (Rule)c;
			if (chosen == Rule.timed)
			{
				int m = pick("How many minutes?", MinuteChoices, mins, " minutes");
				if (m < 0)
					return false;
				mins = m;
			}
			else if (chosen == Rule.killTarget)
			{
				int k = pick("How many kills to win?", TargetChoices, kills, " kills");
				if (k < 0)
					return false;
				kills = k;
			}
			return true;
		}

		private static int pick(String intro, int[] choices, int suggested, String unit)
		{
			String[] items = Array.ConvertAll(choices, n => n + unit);
			int at = Array.IndexOf(choices, suggested);
			if (at < 0)
			{
				// The server suggests a number not in the list: offer it first.
				int[] withSuggested = new int[choices.Length + 1];
				withSuggested[0] = suggested;
				Array.Copy(choices, 0, withSuggested, 1, choices.Length);
				choices = withSuggested;
				items = Array.ConvertAll(choices, n => n + unit);
				at = 0;
			}
			int c = Common.GenerateMenu(intro, items, at);
			return c < 0 ? -1 : choices[c];
		}

		/// <summary>The game's rule, for the status key (Tab then O) and as the host creates it.</summary>
		public static String describe(Rule r, int mins, int kills, int secondsLeft)
		{
			switch (r)
			{
				case Rule.timed:
					return "Most kills in " + mins + " minutes wins." + (secondsLeft >= 0
						? " " + PracticeRange.spokenTime(TimeSpan.FromSeconds(secondsLeft)) + " left." : "");
				case Rule.killTarget:
					return "First to " + kills + " kills wins.";
				default:
					return "Last jet standing wins.";
			}
		}

		/// <summary>What the status key says during an online death match.</summary>
		public static String statusText()
		{
			int left = endsAtMs < 0 ? -1 : (int)Math.Max(0, (endsAtMs - Environment.TickCount64) / 1000);
			return describe(rule, minutes, target, left);
		}
	}
}
