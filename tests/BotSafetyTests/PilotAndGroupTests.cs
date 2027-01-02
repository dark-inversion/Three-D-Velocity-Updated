// Pilot ranks and enemy groups joined with allies, the enemy skill and realistic choppers, and the story's own weapon strengths
// (Dec 30 2026). Flies the real game's objects, as AlliedFighterTests does.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using TDV;
using Skill = TDV.StrikeMissionSpec.Skill;

static partial class Program
{
	/// <summary>Flies the mission with its groups looked at twice a second in the test's own time, which runs faster than the clock's.</summary>
	static bool FlyGroups(string what, double seconds, Action<int> each, Func<bool> done = null)
	{
		BindingFlags hidden = BindingFlags.Static | BindingFlags.NonPublic;
		MethodInfo look = typeof(StrikeMission).GetMethod("updateGroups", hidden);
		FieldInfo checkedAt = typeof(StrikeMission).GetField("lastCheckMs", hidden);
		return Fly(what, seconds, t =>
		{
			checkedAt.SetValue(null, long.MaxValue / 2); // the mission's own look would use the real clock
			if (t % 5 == 0)
				look.Invoke(null, new object[] { Mission.player, 1000000L + t * 100L });
			each?.Invoke(t);
		}, done);
	}

	static void PilotsAndGroups(bool realistic)
	{
		String how = realistic ? " (realistic flight)" : " (classic flight)";
		Console.WriteLine("Pilots and groups with allies" + how);
		bool oldRealistic = Options.realisticFlight;
		Options.realisticFlight = realistic;
		Options.strikeMission = true;
		const string far = "sam: course 90, 250 miles\n";
		try
		{
			// The ranks alone say how pilots fly and fire, whatever the enemy skill.
			(int fires, int reacts) Pilot(string rank, Skill skill)
			{
				StartStrike(far + "fighter: course 0, 40 miles" + rank + "\nenemy skill: " + skill + "\n");
				Aircraft a = HolderObjects().OfType<Aircraft>().Single(o => !o.isAllied && o.isAI);
				return (a.fireChance, (int)Call(a, "get_reactionChance"));
			}
			int usual = Pilot("", Skill.normal).fires;
			foreach (var (rank, fires, reacts) in new[] { ("rookie", usual / 2.0, 50), ("regular", usual, 80), ("veteran", usual * 2, 95), ("ace", usual * 3, 100) })
				foreach (Skill s in new[] { Skill.easy, Skill.normal, Skill.hard })
					Check($"Pilot rank {rank} is the same with enemy skill {s}" + how, Pilot(", " + rank, s) == ((int)Math.Round(fires, MidpointRounding.AwayFromZero), reacts), Pilot(", " + rank, s) + "");
			Check("A pilot without a rank is a regular" + how, Pilot("", Skill.hard) == Pilot(", regular", Skill.normal));
			// The forum report: regulars on hard hurt more than aces, and veterans on hard fired as aces.
			int Hurt(string rank, out int missiles)
			{
				int sum = missiles = 0;
				for (int i = 0; i < 6; i++)
				{
					sum += DamageTaken("fighter: course 0, 12 miles, count 4, spread 3, " + rank + "\n", Skill.hard, 240, out int fired, out int gunShots);
					missiles += fired;
				}
				return sum / 6;
			}
			int regular = Hurt("regular", out int regularMissiles), veteran = Hurt("veteran", out int veteranMissiles), ace = Hurt("ace", out int aceMissiles);
			string flown = $"damage {regular}, {veteran}, {ace}; missiles {regularMissiles}, {veteranMissiles}, {aceMissiles}";
			Show("Regular, veteran and ace fighters on hard: " + flown);
			Check("Aces hurt more than regulars and fire more missiles, on hard too" + how, regular < ace && regularMissiles < veteranMissiles && veteranMissiles < aceMissiles, flown);

			// Groups fight allies. The player is far off, so before, defensive and neutral groups let the squad shoot at them.
			foreach (string stance in new[] { "defensive", "neutral" })
			{
				List<Aircraft> squad = StartWithJet("group 1: " + stance + "\nsam: course 0, 60 miles, group 1\nfighter: course 0, 61 miles, count 2, spread 1, group 1\nally: course 0, 52 miles, count 2, spread 1, seeks ground\n");
				List<Aircraft> guards = HolderObjects().OfType<Aircraft>().Where(a => !a.isAllied && a.isAI && a.strikeGroup == 1).ToList();
				bool fought = false, locked = false;
				FlyGroups("A " + stance + " group meets allies" + how, 90, t =>
				{
					PutPlayer(0f, 0f, 12000f, 0, 0f);
					foreach (Aircraft a in squad)
						a.damage = 100000;
					foreach (Aircraft g in guards)
						g.damage = 100000;
					fought |= guards.Any(g => g.isGroupEngaged);
					locked |= guards.Any(g => g.weapon.isValidLock() && squad.Contains(g.weapon.getLockedTarget()));
				});
				Check("A " + stance + " group's fighters go for allies who come near" + how, guards.Count == 2 && fought && locked, fought + " " + locked);
			}

			// Realistic choppers in a group with settings.
			StartWithJet("group 1: defensive\nsam: course 0, 60 miles, group 1\nchopper: course 0, 62 miles, count 2, spread 1, realistic, veteran, group 1\n");
			List<Chopper> choppers = EnemyChoppers();
			FlyGroups("Realistic choppers in a group" + how, 90, t => PutPlayer(0f, 0f, 6000f, 0, 0f));
			Check("Realistic choppers of a defensive group stay by what it protects" + how, choppers.Count == 2 && choppers.All(c => c.isRealistic && !c.isAttacking && c.speed > 0f && MilesFrom(c, 0f, 60f) < 6f), String.Join(" ", choppers.Select(c => MilesFrom(c, 0f, 60f))));
			bool came = FlyGroups("A pilot near them" + how, 60, t => PutPlayer(0f, 54f, 6000f, 0, 0f), () => Mission.player.damage < 1000000);
			Check("and fight a pilot who comes near" + how, came && choppers.Any(c => c.isAttacking));
			FlyGroups("The pilot leaves" + how, 90, t => PutPlayer(0f, 20f, 6000f, 0, 0f));
			Check("and go back when the pilot leaves" + how, choppers.All(c => !c.isAttacking && MilesFrom(c, 0f, 60f) < 9f), String.Join(" ", choppers.Select(c => MilesFrom(c, 0f, 60f))));

			// The nearest ally key.
			List<Aircraft> allies = StartWithJet(far + "ally: course 0, 20 miles\nally: course 90, 8 miles\ncarrier: course 180, 3 miles\n");
			Check("The nearest ally is the allied fighter nearest you, not your carrier or an enemy" + how, ReferenceEquals(Call(Mission.player, "nearestAlly"), allies[1]));
			StartWithJet(far + "ally: landed runway\nfighter: course 0, 5 miles\ncarrier: course 180, 3 miles\n");
			Check("With none in the air it's your carrier" + how, Call(Mission.player, "nearestAlly") is AircraftCarrier);
		}
		finally
		{
			Options.realisticFlight = oldRealistic;
			Options.strikeMission = false;
			StrikeMission.current = null;
		}
	}

	/// <summary>Prints the damage of each rank with each enemy skill, for a person to compare: "ranks classic|realistic".</summary>
	static void MeasureRanks(bool realistic, int flights)
	{
		Options.realisticFlight = realistic;
		Options.strikeMission = true;
		foreach (string line in new[] { "fighter: course 0, 12 miles, count 4, spread 3", "chopper: course 0, 12 miles, count 4, spread 3, realistic" })
			foreach (string rank in new[] { "rookie", "regular", "veteran", "ace" })
				Console.WriteLine(line.Substring(0, 7) + " " + rank + ", easy, normal and hard: " + String.Join("; ", new[] { Skill.easy, Skill.normal, Skill.hard }.Select(s =>
				{
					int sum = 0, fired = 0, rounds = 0;
					for (int i = 0; i < flights; i++)
					{
						sum += DamageTaken(line + ", " + rank + "\n", s, 240, out int missiles, out int gunShots);
						fired += missiles;
						rounds += gunShots;
					}
					return $"damage {sum / flights}, each fires {fired / (16.0 * flights):0.0} missiles and {rounds / (16.0 * flights):0.0} gun shots a minute";
				})));
	}

	/// <summary>The story keeps the original guns, shells and cruise missiles; everything else has the new ones.</summary>
	static void StoryWeapons()
	{
		Console.WriteLine("The story's weapons");
		Options.Modes old = Options.mode;
		try
		{
			foreach (bool story in new[] { false, true })
			{
				string where = story ? "In the story" : "Elsewhere";
				Options.mode = story ? Options.Modes.mission : Options.Modes.deathMatch;
				NewGame();
				Options.mode = story ? Options.Modes.mission : Options.Modes.deathMatch;
				Aircraft me = NewComputerJet("me");
				Mission.player = me;
				me.weapon.weaponIndex = WeaponTypes.guns;
				WithSounds(() => me.weapon.use(WeaponTypes.guns, null, new BPCSharedComponent.VectorCalculation.Range(4f, 300f)));
				Check(where + " a burst has " + (story ? 11 : 10) + " bullets", ShotsOf(me).OfType<Guns>().Count() == (story ? 11 : 10), ShotsOf(me).Count + "");
				me.weapon.weaponIndex = WeaponTypes.cruiseMissile;
				Check(where + " cruise missiles reach " + (story ? 30 : 22.5) + " miles, and so does their solid tone",
					CruiseMissile.reachMiles == (story ? 30f : 22.5f) && me.weapon.firingRange.horizontalDistance == CruiseMissile.reachMiles);
				me.weapon.weaponIndex = WeaponTypes.missileInterceptor;
				Check(where + " interceptors keep their range", me.weapon.firingRange.horizontalDistance == 30f);
				me = NewComputerJet("me2"); // the burst above is still in the air
				me.x = 50f;
				Mission.player = me;
				int hit = 0;
				for (int i = 0; i < 40 && hit == 0; i++)
				{
					Aircraft foe = NewComputerJet("foe" + i);
					Interaction.holderAt(0).add(foe);
					foe.x = me.x;
					foe.y = me.y + 0.2f;
					foe.z = me.z;
					me.direction = 0;
					me.weapon.weaponIndex = WeaponTypes.guns;
					int whole = foe.damage;
					WithSounds(() => me.weapon.use(WeaponTypes.guns, foe, new BPCSharedComponent.VectorCalculation.Range(4f, 300f)));
					for (int t = 0; t < 30 && foe.damage == whole; t++)
						WithSounds(me.weapon.use);
					hit = whole - foe.damage;
				}
				Check(where + " a burst that hits does " + (story ? 30 : 32), hit == (story ? 30 : 32), hit + "");
			}
		}
		finally
		{
			Options.mode = old;
		}
	}
}
