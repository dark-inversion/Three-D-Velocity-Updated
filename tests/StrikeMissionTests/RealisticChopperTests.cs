// Realistic enemy choppers: the mission file's word for them, and their numbers and decisions (Dec 30 2026).
using System;
using System.Linq;
using TDV;
using Skill = TDV.StrikeMissionSpec.Skill;

static partial class Program
{
	static void RealisticChoppers()
	{
		StrikeMissionSpec m = StrikeMissionSpec.parse("name: T\nsam: course 0, 20 miles\nchopper: course 0, 20 miles, count 4, spread 1, patrol 5, Realistic, after 2\nchopper: course 0, 30 miles\n");
		StrikeMissionSpec.Placement p = m.placements[1];
		check("Realistic choppers are read, and others stay classic", p.realistic && p.patrol == 5f && !m.placements[2].realistic && m.hasRealisticChoppers);
		check("and written and read back", m.toText().Contains(", realistic\n") && StrikeMissionSpec.parse(m.toText()).toText() == m.toText() && StrikeMissionSpec.parse(m.toText()).placements[1].realistic);
		string older = m.toText(true, true, true, false, true, false);
		check("Older games get them as classic ones", !older.Contains("realistic") && StrikeMissionSpec.parse(older).enemyCount == m.enemyCount);
		check("Classic isn't written, so older games can open the mission", !StrikeMissionSpec.parse("name: T\nchopper: course 0, 5 miles\n").toText().Contains("realistic"));
		AllyFails("Fighters can't be realistic choppers", "fighter: course 0, 5 miles, realistic\n", "only enemy choppers");
		AllyFails("nor allied choppers", "ally chopper: course 0, 5 miles, realistic\n", "only enemy choppers");
		check("The editor says which they are", StrikeEditorPresets.describe(p).Contains("realistic") && !StrikeEditorPresets.describe(m.placements[2]).Contains("realistic") && StrikeEditorPresets.ChopperChoices.Length == 2);
		check("and what they do without other orders", StrikeEditorPresets.chasing(p).StartsWith("Lie in wait") && StrikeEditorPresets.chasing(m.placements[2]).StartsWith("Chase"));
		check("The host of an older server is told", StrikeRules.onlineChanges(m, true, true, false).Contains("classic") && StrikeRules.onlineChanges(m, true, true, true) == null);

		foreach (int health in new[] { 2000, 2500, 1600 })
			check("One missile leaves a whole jet with " + health + " health flying, and it hurts",
				ChopperTactics.missileDamage(health, 1) <= health * 0.55 + 1 && ChopperTactics.missileDamage(health, 0) >= health * 0.4 - 1);
		ChopperTactics.Level[] levels = { ChopperTactics.Level.easy, ChopperTactics.Level.normal, ChopperTactics.Level.veteran, ChopperTactics.Level.hard };
		for (int i = 1; i < levels.Length; i++)
			check($"A {levels[i]} chopper turns, aims and fires faster than a {levels[i - 1]} one", ChopperTactics.turnRate(levels[i]) > ChopperTactics.turnRate(levels[i - 1])
				&& ChopperTactics.aimSeconds(levels[i]) < ChopperTactics.aimSeconds(levels[i - 1]) && ChopperTactics.secondsBetweenShots(levels[i]) < ChopperTactics.secondsBetweenShots(levels[i - 1])
				&& ChopperTactics.secondsBetweenGroupShots(levels[i]) < ChopperTactics.secondsBetweenGroupShots(levels[i - 1]));
		check("Choppers without a rank go by the enemy skill", ChopperTactics.levelOf(PilotRank.regular, Skill.easy) == ChopperTactics.Level.easy && ChopperTactics.levelOf(PilotRank.regular, Skill.normal) == ChopperTactics.Level.normal
			&& ChopperTactics.levelOf(PilotRank.regular, Skill.hard) == ChopperTactics.Level.hard);
		check("and the skill moves the others a step", ChopperTactics.levelOf(PilotRank.veteran, Skill.normal) == ChopperTactics.Level.veteran && ChopperTactics.levelOf(PilotRank.veteran, Skill.hard) == ChopperTactics.Level.hard
			&& ChopperTactics.levelOf(PilotRank.ace, Skill.hard) == ChopperTactics.Level.hard && ChopperTactics.levelOf(PilotRank.ace, Skill.easy) == ChopperTactics.Level.veteran && ChopperTactics.levelOf(PilotRank.rookie, Skill.hard) == ChopperTactics.Level.normal);
		check("They turn the short way", ChopperTactics.turnToward(350, 20, 6f) == 356 && ChopperTactics.turnToward(356, 20, 6f) == 2 && ChopperTactics.turnToward(10, 350, 6f) == 4
			&& ChopperTactics.turnToward(4, 350, 6f) == 358 && ChopperTactics.turnToward(18, 20, 6f) == 20 && ChopperTactics.turnToward(20, 20, 6f) == 20);
		check("They climb a little at a time", ChopperTactics.climbToward(200f, 500f, 1f) == 250f && ChopperTactics.climbToward(480f, 500f, 1f) == 500f && ChopperTactics.climbToward(500f, 200f, 1f) == 450f);
		check("They fight low, and climb only as far as their missiles need", ChopperTactics.fightFeet(3000f) == ChopperTactics.FlyFeet && ChopperTactics.fightFeet(20000f) == 8500f && ChopperTactics.fightFeet(60000f) == ChopperTactics.CeilingFeet);
		check("They wait until a pilot is near", !ChopperTactics.comesOut(false, 6f, false, true) && ChopperTactics.comesOut(false, 5f, false, true));
		check("or goes for one of the group", ChopperTactics.comesOut(false, 14f, true, true) && !ChopperTactics.comesOut(false, 16f, true, true) && ChopperTactics.comesOut(true, 18f, true, true) && !ChopperTactics.comesOut(true, 21f, true, true));
		check("and go back once the pilot is away", ChopperTactics.comesOut(true, 7f, false, true) && !ChopperTactics.comesOut(true, 9f, false, true));
		check("With nothing to hide by they go after the pilot", ChopperTactics.comesOut(false, 200f, false, false));
		check("A group closes in from several sides, then points at the pilot", Enumerable.Range(0, 4).Select(i => ChopperTactics.flankDegrees(i, 12f)).Distinct().Count() == 4 && Enumerable.Range(0, 4).All(i => ChopperTactics.flankDegrees(i, 5f) == 0));
	}
}
