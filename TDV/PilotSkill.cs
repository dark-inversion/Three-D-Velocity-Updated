/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Changes (Dec 2026, balancing): new file. Ranks for a strike mission's computer pilots.
* Changes (Dec 2026, balancing): how quickly a pilot answers its group's call for help (callResponseSeconds).
* Changes (Dec 2026, balancing): only veterans and aces spread out on the way to a pilot (spreadMiles).
*/
using System;

namespace TDV
{
	/// <summary>How good a strike mission's chopper or fighter pilot is. Regular is how they have always flown.</summary>
	public enum PilotRank
	{
		rookie,
		regular,
		veteran,
		ace
	}

	/// <summary>
	/// What a computer pilot's rank changes: how quickly it reacts, how keen it is to fire and to reverse on a
	/// player behind it, and whether it breaks away when a player has it lined up. The aircraft itself (speed,
	/// armor, weapons) is the same for every rank. Kept free of game state so the tests can read it.
	/// </summary>
	public struct PilotSkill
	{
		/// <summary>The bank a pilot breaks away with, in degrees.</summary>
		public const int EvadeBank = 60;

		public PilotRank rank;
		/// <summary>Chance in 100, each tick, that the pilot moves the stick toward its target.</summary>
		public int reactPercent;
		/// <summary>Chance in 100, each tick, that the pilot tries a split-S with its target behind it.</summary>
		public int splitSPercent;
		/// <summary>The aircraft's chance to fire each tick is multiplied by this over 100.</summary>
		public int firePercent;
		/// <summary>The wait between bursts of gunfire is multiplied by this over 100.</summary>
		public int gunWaitPercent;
		/// <summary>Seconds a chopper waits between missiles.</summary>
		public int chopperMissileSeconds;
		/// <summary>Chance in 100, each tick a player has it locked in firing range, that the pilot breaks away. 0 never.</summary>
		public int evadePercent;
		/// <summary>How long a break lasts, in milliseconds.</summary>
		public int evadeMs;
		/// <summary>After breaking away, the pilot flies normally for this long before it may break again, in milliseconds.</summary>
		public int evadeRestMs;
		/// <summary>
		/// The bank the pilot turns after its target with, in degrees. The turn rate goes with the tangent of the bank,
		/// so 70 degrees turns about 1.6 times as fast as the regulars' 60, and 75 about 2.2 times.
		/// </summary>
		public int turnBank;
		/// <summary>
		/// Seconds before the pilot answers when another member of its group calls out a pilot it can't see itself
		/// (GroupTactics.knows).
		/// </summary>
		public int callResponseSeconds;
		/// <summary>
		/// How far apart, in miles, pilots of this rank fly side to side on their way to a pilot
		/// (GroupTactics.spreadAim). 0 for rookies and regulars, who come straight in as they always have.
		/// </summary>
		public float spreadMiles;

		/// <summary>
		/// The rank a pilot flies at when the mission's enemy skill isn't normal: a rookie, veteran or ace moves one
		/// step up on hard and one down on easy. A regular stays one, because the enemy skill already changes how they
		/// aim and fire (EnemySkills). Doing both to the same pilot made aces on hard hit three times as often again.
		/// </summary>
		public static PilotRank with(PilotRank rank, StrikeMissionSpec.Skill skill)
		{
			if (rank == PilotRank.regular || skill == StrikeMissionSpec.Skill.normal)
				return rank;
			int moved = (int)rank + (skill == StrikeMissionSpec.Skill.hard ? 1 : -1);
			return (PilotRank)Math.Clamp(moved, (int)PilotRank.rookie, (int)PilotRank.ace);
		}

		public static PilotSkill of(PilotRank rank)
		{
			PilotSkill s = new PilotSkill();
			s.rank = rank;
			switch (rank) {
				case PilotRank.rookie:
					s.reactPercent = 50; s.splitSPercent = 3; s.firePercent = 50; s.gunWaitPercent = 150;
					s.chopperMissileSeconds = 8; s.turnBank = 45; s.callResponseSeconds = 15;
					break;
				case PilotRank.veteran:
					s.reactPercent = 95; s.splitSPercent = 20; s.firePercent = 200; s.gunWaitPercent = 60;
					s.chopperMissileSeconds = 3; s.evadePercent = 8; s.evadeMs = 1500; s.evadeRestMs = 4000; s.turnBank = 70;
					s.callResponseSeconds = 5; s.spreadMiles = 0.75f;
					break;
				case PilotRank.ace:
					s.reactPercent = 100; s.splitSPercent = 30; s.firePercent = 300; s.gunWaitPercent = 30;
					s.chopperMissileSeconds = 2; s.evadePercent = 15; s.evadeMs = 2000; s.evadeRestMs = 2500; s.turnBank = 75;
					s.callResponseSeconds = 2; s.spreadMiles = 1f;
					break;
				default: // regular: the numbers the game has always used
					s.rank = PilotRank.regular;
					s.reactPercent = 80; s.splitSPercent = 10; s.firePercent = 100; s.gunWaitPercent = 100;
					s.chopperMissileSeconds = 5; s.turnBank = 60; s.callResponseSeconds = 10;
					break;
			}
			return s;
		}

		/// <summary>The chance in 100 to fire each tick, for an aircraft whose usual chance is <paramref name="basePercent"/>.</summary>
		public int fireChance(int basePercent)
		{
			if (basePercent <= 0)
				return 0;
			return Math.Clamp((int)Math.Round(basePercent * firePercent / 100.0, MidpointRounding.AwayFromZero), 1, 100);
		}

		/// <summary>Seconds between bursts of gunfire, for an aircraft that usually waits <paramref name="baseSeconds"/>.</summary>
		public int gunWaitSeconds(int baseSeconds)
		{
			return Math.Max(1, (int)Math.Round(baseSeconds * gunWaitPercent / 100.0, MidpointRounding.AwayFromZero));
		}

		/// <summary>The rank a mission file's word names ("rookie", "regular", "veteran" or "ace"); false if it isn't one.</summary>
		public static bool tryParse(String word, out PilotRank rank)
		{
			rank = PilotRank.regular;
			if (word == null)
				return false;
			foreach (PilotRank r in Enum.GetValues(typeof(PilotRank)))
				if (word.Trim().Equals(r.ToString(), StringComparison.OrdinalIgnoreCase)) {
					rank = r;
					return true;
				}
			return false;
		}

		/// <summary>What the mission editor says about a rank.</summary>
		public static String description(PilotRank rank)
		{
			switch (rank) {
				case PilotRank.rookie: return "Rookie: slow to react, slow to fire, and turns wide";
				case PilotRank.veteran: return "Veteran: turns tighter, fires twice as often, and breaks away when you line up a shot";
				case PilotRank.ace: return "Ace: turns twice as tight, fires three times as often, and seldom lets you hold a lock";
				default: return "Regular: as computer pilots have always flown";
			}
		}
	}
}
