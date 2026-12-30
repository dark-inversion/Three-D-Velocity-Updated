/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*
* Added Dec 30 2026 (Cory's request): how a strike mission's realistic enemy choppers fight ("realistic" in the mission file).
*/
using System;
using Skill = TDV.StrikeMissionSpec.Skill;

namespace TDV
{
	/// <summary>
	/// The numbers and decisions behind realistic enemy choppers: slow, but able to turn on the spot; they wait low beside
	/// a missile site or tower and come out as a group. Classic choppers use only how loud they are. Kept free of game state so
	/// the tests can check it.
	/// </summary>
	public static class ChopperTactics
	{
		/// <summary>The fastest they fly, in mph, as allied choppers do.</summary>
		public const float TopSpeed = 200f;
		/// <summary>The speed of a chopper on patrol, in mph.</summary>
		public const float PatrolSpeed = 120f;
		/// <summary>How fast they drift while they face a pilot in range, in mph.</summary>
		public const float FightSpeed = 40f;
		/// <summary>The height they wait at, in feet.</summary>
		public const float HideFeet = 200f;
		/// <summary>The height they travel and fight at, in feet, unless the pilot is too high for their missiles.</summary>
		public const float FlyFeet = 500f;
		/// <summary>The highest they climb, in feet.</summary>
		public const float CeilingFeet = 15000f;
		/// <summary>How fast they climb and descend, in feet a second (3,000 feet a minute).</summary>
		public const float ClimbFeetPerSecond = 50f;

		/// <summary>Their health. Classic ones have 2,500, but they are far harder to hit than something that hovers.</summary>
		public const int Health = 1500;

		/// <summary>How far their missiles are fired from, in miles.</summary>
		public const float MissileMiles = 4f;
		/// <summary>How far above or below them a pilot can be for their missiles, in feet. Weapons reach them from as far.</summary>
		public const float MissileFeet = 12000f;
		/// <summary>How far such a missile flies before it is spent, in miles.</summary>
		public const float MissileFlightMiles = 8f;
		/// <summary>How far above or below the missile a jet can be and still be hit, in feet, as with missiles from guard towers.</summary>
		public const float MissileHeightWindowFeet = 300f;
		/// <summary>How many missiles each carries.</summary>
		public const int Missiles = 16;
		/// <summary>They fire with the pilot this close to the nose, in degrees.</summary>
		public const int ShotDegrees = 5;
		/// <summary>Without missiles they use the guns, from this close, in miles.</summary>
		public const float GunMiles = 2f;

		/// <summary>How far from where it is placed a chopper looks for a missile site or tower to wait by, in miles.</summary>
		public const float CoverMiles = 10f;
		/// <summary>How far from that site it waits, in miles.</summary>
		public const float BesideCoverMiles = 0.5f;
		/// <summary>A waiting chopper only shows on radar from this close, in miles.</summary>
		public const float HiddenRadarMiles = 8f;
		/// <summary>It comes out when a pilot is this close, in miles.</summary>
		public const float AmbushMiles = 5f;
		/// <summary>It gives up and goes back to wait once the pilot is this far away, in miles.</summary>
		public const float GiveUpMiles = 15f;
		/// <summary>The whole group helps one that is attacked, if the pilot is this close to them, in miles.</summary>
		public const float HelpMiles = 15f;
		/// <summary>How long the group stays after a pilot who attacked one of them, in seconds, once out of ambush range.</summary>
		public const float AlarmSeconds = 60f;

		/// <summary>From this close a strike mission's enemy chopper, classic or realistic, is heard in full, in miles.</summary>
		public const float HeardMiles = 8f;
		/// <summary>From this far away it isn't heard at all, in miles.</summary>
		public const float SilentMiles = 10f;
		/// <summary>
		/// How loud any chopper's engine plays, the story's and allied ones too, before distance. The recording (a_e6.wav) is about 20 dB louder than a jet's outside
		/// one, so at 20 miles each was as loud as the player's own engine. At this level that is so at 8 miles.
		/// </summary>
		public const float EngineLevel = 0.35f;

		/// <summary>The volume of a strike mission's enemy chopper, this many miles from whoever is listening. The game fades it with distance as well.</summary>
		public static float engineVolume(float miles)
		{
			return EngineLevel * Math.Clamp((SilentMiles - miles) / (SilentMiles - HeardMiles), 0f, 1f);
		}

		/// <summary>
		/// How good a realistic chopper's pilot is, from the worst to the best. Veterans are between normal and hard, and an ace is as
		/// good as any pilot on hard. Better than that and nobody gets past them: a missile takes about half a jet.
		/// </summary>
		public enum Level
		{
			easy,
			normal,
			veteran,
			hard
		}

		/// <summary>
		/// The level a pilot of this rank flies at with this enemy skill. One without a rank goes by the enemy skill alone; for the
		/// others, the skill moves the rank a step (PilotSkill.with).
		/// </summary>
		public static Level levelOf(PilotRank rank, Skill s)
		{
			if (rank == PilotRank.regular)
				return s == Skill.easy ? Level.easy : s == Skill.hard ? Level.hard : Level.normal;
			switch (PilotSkill.with(rank, s)) {
				case PilotRank.rookie: return Level.easy;
				case PilotRank.veteran: return Level.veteran;
				case PilotRank.ace: return Level.hard;
				default: return Level.normal;
			}
		}

		private static float pick(Level l, float easy, float normal, float veteran, float hard)
		{
			return l == Level.easy ? easy : l == Level.hard ? hard : l == Level.veteran ? veteran : normal;
		}

		/// <summary>How fast they turn on the spot, in degrees a second.</summary>
		public static float turnRate(Level l)
		{
			return pick(l, 40f, 60f, 75f, 90f);
		}

		/// <summary>How long a chopper keeps its nose on a pilot in range before the first missile, in seconds.</summary>
		public static float aimSeconds(Level l)
		{
			return pick(l, 4f, 2f, 1.5f, 1f);
		}

		/// <summary>The seconds between one chopper's missiles.</summary>
		public static float secondsBetweenShots(Level l)
		{
			return pick(l, 20f, 10f, 8.5f, 7f);
		}

		/// <summary>The seconds between a group's missiles, whoever fires them.</summary>
		public static float secondsBetweenGroupShots(Level l)
		{
			return pick(l, 18f, 9f, 7.5f, 6f);
		}

		/// <summary>
		/// What a missile takes off a target with this much health when whole: 40 to 55 percent. A jet in good shape
		/// survives one and not two. roll is from 0 to 1.
		/// </summary>
		public static int missileDamage(int wholeHealth, double roll)
		{
			return Math.Max(1, (int)Math.Round(wholeHealth * (0.40 + 0.15 * Math.Clamp(roll, 0.0, 1.0))));
		}

		/// <summary>The next heading on the way from one to another, turning the short way by at most this many degrees.</summary>
		public static int turnToward(int from, int to, float most)
		{
			int off = ((to - from) % 360 + 540) % 360 - 180;
			int step = Math.Min(Math.Abs(off), Math.Max(1, (int)Math.Round(most)));
			return ((from + Math.Sign(off) * step) % 360 + 360) % 360;
		}

		/// <summary>The next height on the way to another, after this many seconds.</summary>
		public static float climbToward(float from, float to, float seconds)
		{
			float step = ClimbFeetPerSecond * seconds;
			return Math.Abs(to - from) <= step ? to : from + Math.Sign(to - from) * step;
		}

		/// <summary>The height to fight a pilot from: low, or just high enough for the missiles to reach.</summary>
		public static float fightFeet(float pilotFeet)
		{
			return Math.Clamp(pilotFeet - MissileFeet + 500f, FlyFeet, CeilingFeet);
		}

		/// <summary>
		/// True while a chopper lying in wait should be out after the pilot. attacking is what it decided last tick,
		/// alarmed is whether one of its group was attacked in the last AlarmSeconds. With nothing left to hide by it goes after the pilot.
		/// </summary>
		public static bool comesOut(bool attacking, float pilotMiles, bool alarmed, bool hasCover)
		{
			if (!hasCover || pilotMiles <= AmbushMiles)
				return true;
			if (alarmed)
				return pilotMiles <= (attacking ? GiveUpMiles + 5f : HelpMiles);
			return attacking && pilotMiles <= MissileMiles * 2f;
		}

		/// <summary>
		/// How far to the side of the pilot's course chopper number place of its group flies, in degrees, so a group closes in from
		/// several sides. Straight in once it is nearly in range.
		/// </summary>
		public static int flankDegrees(int place, float pilotMiles)
		{
			if (pilotMiles <= MissileMiles + 2f)
				return 0;
			int side = place % 2 == 0 ? 1 : -1;
			return place % 4 == 0 ? 0 : side * (place % 4 == 3 ? 20 : 30);
		}
	}
}
