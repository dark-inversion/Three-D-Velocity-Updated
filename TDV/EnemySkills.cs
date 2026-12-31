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
	/// What a strike mission's enemy skill changes: how its ground targets and ships fire. Its aircraft go by their pilots'
	/// ranks alone (PilotSkill; Cory's decision, Dec 31 2026: with both, hard fighters fired more than their rank should).
	/// Normal is how they have always fired, so nothing here may change it. Allies, the story mission, death matches and races
	/// don't use any of this. Kept free of game state so the tests can check it.
	/// </summary>
	public static class EnemySkills
	{
		/// <summary>The chance, in percent a tick, that an enemy fires when it may: half as often on easy, twice on hard.</summary>
		public static int fireChance(int normal, Skill s)
		{
			return s == Skill.easy ? Math.Max(1, normal / 2) : s == Skill.hard ? Math.Min(100, normal * 2) : normal;
		}

		/// <summary>How many shots an enemy carries: twice as many on hard, or it would only run out sooner.</summary>
		public static int ammunition(int normal, Skill s)
		{
			return s == Skill.hard && normal < Int32.MaxValue / 4 ? normal * 2 : normal;
		}
	}
}
