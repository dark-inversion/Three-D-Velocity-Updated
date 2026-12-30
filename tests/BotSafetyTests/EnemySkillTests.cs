// How good a strike mission's enemies are: easy, normal or hard (Dec 2026, player request). Flies the real game's
// enemies at a player who weaves, and measures what they do to them.
using System;
using System.Collections.Generic;
using System.Linq;
using TDV;
using Skill = TDV.StrikeMissionSpec.Skill;

static partial class Program
{
	/// <summary>The damage a player takes in this many seconds of flying a weaving course through these enemies.</summary>
	static int DamageTaken(string enemies, Skill skill, int seconds, out int shots)
	{
		StartStrike("enemy skill: " + skill + "\nsam: course 90, 250 miles\n" + enemies);
		int health = Mission.player.damage, taken = 0, course = 0;
		HashSet<WeaponBase> seen = new HashSet<WeaponBase>();
		Fly("Enemies on " + skill, seconds, t => {
			// A classic chopper's missile takes all the health there is. Count it as one jet's, or a single lucky hit (about one
			// in 250 flights) outweighs everything else.
			taken += Math.Min(health - Mission.player.damage, 2500);
			Mission.player.damage = health;
			if (t / 100 % 2 == 1) // ten seconds straight, then ten turning
				course = (course + (t / 200 % 2 == 0 ? 1 : 359)) % 360;
			FlyPlayer(600f, course);
			foreach (MissionObjectBase o in HolderObjects().OfType<MissionObjectBase>().Where(o => o.isAI))
				foreach (WeaponBase w in ((System.Collections.IEnumerable)GetField(o.weapon, "validWeaponsArray")).Cast<WeaponBase>().ToArray())
					if (!(w is Guns g && g.followUpRound))
						seen.Add(w);
		});
		shots = seen.Count;
		return taken;
	}

	static void EnemySkillLevels(bool realistic)
	{
		String how = realistic ? " (realistic flight)" : " (classic flight)";
		Console.WriteLine("Enemy skill" + how);
		bool oldRealistic = Options.realisticFlight;
		Options.realisticFlight = realistic;
		Options.strikeMission = true;
		try {
			List<Aircraft> allies = StartStrike("enemy skill: hard\nsam: course 0, 200 miles\nfighter: course 0, 150 miles\ntank: course 0, 160 miles\nally: course 0, 3 miles\nally sam: course 0, 2 miles\n");
			Aircraft foe = HolderObjects().OfType<Aircraft>().First(a => !a.isAllied);
			SAM foeSam = HolderObjects().OfType<SAM>().First(a => !a.isAllied), friendSam = HolderObjects().OfType<SAM>().First(a => a.isAllied);
			Check("Hard enemies fire twice as often" + how, foe.fireChance == 10 && foeSam.fireChance == 10 && HolderObjects().OfType<Tank>().First().fireChance == 4);
			Check("and ones that can run out carry twice as much" + how, foeSam.weapon.ammunitionFor(WeaponTypes.samMissile) == 60, foeSam.weapon.ammunitionFor(WeaponTypes.samMissile) + "");
			Check("Allies stay as they are" + how, allies[0].fireChance == 5 && allies[0].weapon.ammunitionFor(WeaponTypes.missile) == 8 && friendSam.weapon.hasInfiniteAmmunition(WeaponTypes.samMissile) && friendSam.fireChance == MissionObjectBase.AllyFireChance);
			Options.enemySkill = Skill.easy;
			Check("The player's setting comes before the mission's" + how, StrikeMission.enemySkill == Skill.easy && foe.fireChance == 2);
			Options.enemySkill = null;
			Check("and leaving it to the mission goes back" + how, StrikeMission.enemySkill == Skill.hard && foe.fireChance == 10);
			Options.strikeMission = false;
			Check("Other modes don't use it" + how, StrikeMission.enemySkill == Skill.normal && foe.fireChance == 5);
			Options.strikeMission = true;

			// Damage varies a lot from flight to flight: easy and normal fighters came out the wrong way round now and then with 3
			// flights each. Choppers rarely hit a weaving player, so they need the most flights for luck to even out.
			foreach (var (what, line, atOnce) in new[] { ("fighters", "fighter: course 0, 12 miles, count 4, spread 3\n", 12), ("choppers", "chopper: course 0, 12 miles, count 4, spread 3\n", 36),
				("SAM batteries", "sam: course 0, 3 miles, count 6, spread 3\n", 6), ("guard towers", "tower: course 0, 3 miles, count 4, spread 3\n", 3) }) {
				int[] damage = new int[3], shots = new int[3];
				foreach (Skill s in new[] { Skill.easy, Skill.normal, Skill.hard })
					for (int i = 0; i < atOnce; i++) {
						damage[(int)s] += DamageTaken(line, s, 240, out int n);
						shots[(int)s] += n;
					}
				damage = Array.ConvertAll(damage, d => d / atOnce);
				shots = Array.ConvertAll(shots, n => n / atOnce);
				String measured = $"damage {String.Join(", ", damage)}; shots {String.Join(", ", shots)}";
				Show(what + ": " + measured);
				Check($"Harder {what} do more damage" + how, damage[0] < damage[1] && damage[1] < damage[2], measured);
			}
		} finally {
			Options.enemySkill = null;
			Options.strikeMission = false;
			StrikeMission.current = null;
			Options.realisticFlight = oldRealistic;
		}
	}
}
