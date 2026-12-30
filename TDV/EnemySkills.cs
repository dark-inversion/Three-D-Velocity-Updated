/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*
* Added Dec 30 2026 (player request): how good a strike mission's enemies are, easy, normal or hard.
*/
using System;
using Skill = TDV.StrikeMissionSpec.Skill;

namespace TDV
{
	/// <summary>
	/// What a strike mission's enemy skill changes. Normal is how enemies have always flown and fired, so nothing here
	/// may change it. Allies, the story mission, death matches and races don't use any of this. Kept free of game state
	/// so the tests can check it.
	/// </summary>
	public static class EnemySkills
	{
		/// <summary>A hard pilot only fires a heat-seeking missile with the target this close to the nose, in degrees.</summary>
		public const int HardMissileDegrees = 10;
		/// <summary>The same for a missile that flies straight, measured from where it has to be aimed.</summary>
		public const int HardStraightMissileDegrees = 2;
		/// <summary>A hard pilot only starts a burst of gunfire with the target this close to the nose, in degrees.</summary>
		public const int HardGunDegrees = 5;
		/// <summary>How far the guns reach, in miles.</summary>
		public const float GunMiles = 4f;

		/// <summary>The chance, in percent a tick, that an enemy fires when it may: half as often on easy, twice on hard.</summary>
		public static int fireChance(int normal, Skill s)
		{
			return s == Skill.easy ? Math.Max(1, normal / 2) : s == Skill.hard ? Math.Min(100, normal * 2) : normal;
		}

		/// <summary>The chance, in percent a tick, that a pilot keeps turning after the target; lower lags behind it more.</summary>
		public static int reactionChance(Skill s)
		{
			return s == Skill.easy ? 50 : s == Skill.hard ? 100 : 80;
		}

		/// <summary>How many shots an enemy carries: twice as many on hard, or it would only run out sooner.</summary>
		public static int ammunition(int normal, Skill s)
		{
			return s == Skill.hard && normal < Int32.MaxValue / 4 ? normal * 2 : normal;
		}

		/// <summary>The rounds in a fighter's burst of gunfire, and the seconds before the next one.</summary>
		public static void gunBurst(Skill s, out int rounds, out int waitSeconds)
		{
			rounds = s == Skill.easy ? 5 : s == Skill.hard ? 15 : 10;
			waitSeconds = s == Skill.easy ? 15 : s == Skill.hard ? 5 : 10;
		}

		/// <summary>True if a pilot would take the shot. Easy and normal ones fire wherever the target is; hard ones wait until it's lined up.</summary>
		public static bool takesShot(Skill s, bool guns, bool homes, int degreesOff, float miles)
		{
			if (s != Skill.hard)
				return true;
			return guns ? degreesOff <= HardGunDegrees && miles <= GunMiles : degreesOff <= (homes ? HardMissileDegrees : HardStraightMissileDegrees);
		}
	}
}
