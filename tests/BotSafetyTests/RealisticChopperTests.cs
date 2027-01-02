// Realistic enemy choppers in strike missions (Dec 30 2026): they wait low by a missile site, come out as a group, turn on the
// spot, and hurt without killing at once. Flies the real game's objects, as AlliedFighterTests does.
using System;
using System.Collections.Generic;
using System.Linq;
using BPCSharedComponent.ExtendedAudio;
using BPCSharedComponent.VectorCalculation;
using TDV;

static partial class Program
{
	static List<Chopper> EnemyChoppers()
	{
		return HolderObjects().OfType<Chopper>().Where(c => !c.isAllied).ToList();
	}

	static void PutPlayer(float x, float y, float z, int course, float mph)
	{
		Mission.player.x = x;
		Mission.player.y = y;
		Mission.player.z = z;
		Mission.player.direction = course;
		Mission.player.neutralizeSpeed(mph);
	}

	/// <summary>StartStrike, with a real jet for the player instead of a plain object, because missiles and radar treat jets their own way.</summary>
	static List<Aircraft> StartWithJet(string text, bool onRunway = false)
	{
		List<Aircraft> allies = StartStrike(text);
		Interaction.holderAt(0).remove(Mission.player);
		Aircraft jet = NewComputerJet("o"); // the player's own would start reading the keyboard
		jet.isAI = false;
		if (!onRunway) // every jet is made standing on it
			jet.startAtHeight(12000f);
		else
			jet.z = 0f;
		jet.x = jet.y = 0f;
		jet.damage = 1000000;
		Interaction.holderAt(0).add(jet);
		Mission.player = jet;
		return allies;
	}

	static List<WeaponBase> ShotsOf(Aircraft a)
	{
		return ((System.Collections.IEnumerable)GetField(a.weapon, "validWeaponsArray")).Cast<WeaponBase>().ToList();
	}

	static void RealisticChoppers(bool realistic)
	{
		String how = realistic ? " (realistic flight)" : " (classic flight)";
		Console.WriteLine("Realistic enemy choppers" + how);
		bool oldRealistic = Options.realisticFlight;
		Options.realisticFlight = realistic;
		Options.strikeMission = true;
		const string far = "sam: course 90, 250 miles\n", ambush = far + "sam: course 0, 40 miles\nchopper: course 0, 42 miles, count 4, spread 3, realistic\n";
		try
		{
			// Lying in wait beside the SAM battery, out of radar's sight.
			StartWithJet(ambush + "chopper: course 90, 200 miles\n");
			List<Chopper> all = EnemyChoppers(), group = all.Where(c => c.isRealistic).ToList();
			Chopper classic = all.Single(c => !c.isRealistic);
			Projector sam = HolderObjects().OfType<SAM>().OrderBy(s => s.y).Last();
			Check("Only the ones the mission says are realistic" + how, group.Count == 4 && classic.weapon.weaponIndex != WeaponTypes.missile && classic.weapon.ammunitionFor(WeaponTypes.explosiveMissile) == 50 && classic.maxDamagePoints == 2500);
			float top = 0f, lowest = Single.MaxValue;
			Fly("Lying in wait" + how, 120, t =>
			{
				PutPlayer(0f, 28f, 8000f, 0, 0f);
				top = Math.Max(top, group.Max(c => c.speed));
				if (t > 0)
					lowest = Math.Min(lowest, group.Min(c => c.z));
			});
			Check("They wait beside the SAM battery" + how, group.All(c => c.isHiding && !c.isAttacking && MilesBetween(c, sam) < 1f && c.speed < 1f), String.Join("; ", group.Select(c => $"{MilesBetween(c, sam):0.0} mi {c.speed:0} mph")));
			Check("low, without touching the ground" + how, group.All(c => c.z == ChopperTactics.HideFeet) && lowest >= ChopperTactics.HideFeet, lowest + " feet");
			Check("They fly 200 mph at most" + how, top > 190f && top <= 200f, top + " mph");
			List<Projector> List() => (List<Projector>)Call(Mission.player, "filteredLockList");
			PutPlayer(0f, 30f, 8000f, 0, 0f);
			Check("10 miles away they aren't on the lock list, and the SAM battery is" + how, !List().OfType<Chopper>().Any() && List().Contains(sam));
			PutPlayer(0f, 33f, 8000f, 0, 0f);
			Check("and 7 miles away they are" + how, List().OfType<Chopper>().Count() == 4, List().Count + "");

			// How loud they are, for a listener 20 miles from them, 9 and 6.5 (Cory heard all four from the runway).
			List<ExtendedAudioBuffer> engines = group.Select(c => (ExtendedAudioBuffer)GetField(c, "engine")).ToList();
			float Loudest(float y)
			{
				DSound.SetCoordinates(0f, 8000f, y);
				Fly("Listening" + how, 0.3f, t => PutPlayer(0f, 28f, 8000f, 0, 0f));
				return engines.Max(e => e.getVolume());
			}
			Check("A chopper's engine starts turned down" + how, Math.Abs(((ExtendedAudioBuffer)GetField(new Chopper(0f, 0f, "alc1"), "engine")).getVolume() - ChopperTactics.EngineLevel) < 0.01f);
			Check("From 20 miles away you don't hear them" + how, Loudest(20f) == 0f);
			float at9 = Loudest(31f), near = Loudest(33.5f);
			Check("They fade in from 10 miles" + how, at9 > 0f && at9 < near && Math.Abs(near - ChopperTactics.EngineLevel) < 0.01f, at9 + " and " + near);

			// Locking on to one brings all of them.
			Mission.player.weapon.lockIndex = group[0].id;
			Fly("Going for one" + how, 3, t => PutPlayer(0f, 33f, 8000f, 0, 0f));
			Check("Go for one, and they all come" + how, group.All(c => c.isAttacking && !c.isHiding), group.Count(c => c.isAttacking) + "");
			Check("and are on radar from further away" + how, WithPlayerAt(0f, 28f, () => List().OfType<Chopper>().Count()) == 4);
			Mission.player.weapon.clearLock();
			Fly("Getting away" + how, 200, t => PutPlayer(0f, 5f, 8000f, 0, 0f));
			Check("They go back to hiding once you're gone" + how, group.All(c => c.isHiding && !c.weapon.isValidLock() && MilesBetween(c, sam) < 2f));

			// A hit does the same, and so does losing the battery.
			group[1].hit(10, Interaction.Cause.destroyedByWeapon);
			Fly("Hitting one" + how, 1, t => PutPlayer(0f, 28f, 8000f, 0, 0f));
			Check("Hit one, and they all come" + how, group.All(c => c.isAttacking));
			StartWithJet(ambush);
			group = EnemyChoppers();
			Fly("Before losing the battery" + how, 5, t => PutPlayer(0f, 5f, 8000f, 0, 0f));
			bool waited = group.All(c => c.isHiding);
			float[] from = group.Select(c => MilesFrom(c, 0f, 5f)).ToArray();
			sam = HolderObjects().OfType<SAM>().OrderBy(s => s.y).Last();
			sam.hit(sam.damage, Interaction.Cause.destroyedByWeapon);
			Fly("Losing the battery" + how, 60, t => PutPlayer(0f, 5f, 8000f, 0, 0f));
			Check("With their hiding place gone they come out" + how, waited && group.Select((c, i) => c.isAttacking && MilesFrom(c, 0f, 5f) < from[i] - 2f).All(b => b), String.Join(" ", group.Select((c, i) => from[i] - MilesFrom(c, 0f, 5f))));

			// Before the player takes off.
			StartWithJet(ambush + "carrier: course 90, 60 miles\nchopper: course 90, 70 miles, attacks, realistic\n", true);
			group = EnemyChoppers();
			Fly("With the player on the runway" + how, 140, null);
			Check("They hide while the player is still on the runway" + how, Mission.player.isLanded() && group.Take(4).All(c => c.isHiding && c.speed < 1f), Mission.player.isLanded() + " " + String.Join("; ", group.Select(c => $"{c.isHiding} {c.speed} {c.order} {c.y}")));
			Check("and one sent for the carrier is on its way" + how, MilesBetween(group[4], StrikeMission.missionCarrier) < 6f, MilesBetween(group[4], StrikeMission.missionCarrier) + "");

			// Turning on the spot.
			StartWithJet(far + "chopper: course 0, 3 miles, realistic\n");
			Chopper one = EnemyChoppers()[0];
			one.direction = 0;
			float fromX = one.x, fromY = one.y;
			int ticks = 0;
			bool faced = Fly("Turning on the spot" + how, 10, t => { PutPlayer(0f, 0f, 6000f, 180, 0f); ticks = t; }, () => Degrees.getDifference(one.direction, 180) <= 5);
			Check("One turns right round in about three seconds, where it is" + how, faced && ticks <= 35 && MilesFrom(one, fromX, fromY) < 0.1f, ticks / 10f + " s, " + MilesFrom(one, fromX, fromY) + " miles");

			// Its missile: 4 miles, half a jet's health, and time to get out of the way.
			int health = Mission.player.maxDamagePoints;
			Mission.player.damage = health;
			HashSet<WeaponBase> missiles = new HashSet<WeaponBase>(ReferenceEqualityComparer.Instance);
			bool hit = Fly("Its first missile" + how, 40, t => PutPlayer(0f, 0f, 6000f, 180, 0f), () => { missiles.UnionWith(ShotsOf(one)); return Mission.player.damage < health; });
			Check("Its missile hits a jet that flies on, 5,500 feet above it" + how, hit && missiles.Count == 1 && missiles.All(w => w is Missile));
			Check("and leaves a whole jet flying" + how, Mission.player.damage >= health * 0.44f && Mission.player.damage <= health * 0.61f, Mission.player.damage + " of " + health);
			Mission.player.damage = 1000000;
			foreach (bool dodges in new[] { false, true })
			{
				StartWithJet(far + "chopper: course 0, 4 miles, realistic\n");
				one = EnemyChoppers()[0];
				WeaponBase shot = null;
				float height = 6000f;
				Mission.player.x = 0f;
				Mission.player.y = 0f;
				Fly("A jet that " + (dodges ? "climbs" : "flies on") + how, 25, t =>
				{
					if (shot != null && dodges)
						height += 25f; // a 17 degree climb at 600 mph
					PutPlayer(Mission.player.x, Mission.player.y, height, 90, 0f);
				}, () => { shot = shot ?? ShotsOf(one).FirstOrDefault(); return shot != null && shot.isFinished(); });
				Check((dodges ? "A jet that climbs when it hears the launch gets away" : "One that doesn't is hit") + how, shot != null && (Mission.player.damage < 1000000) == !dodges, Mission.player.damage + "");
			}

			// Out of reach, sideways and upwards.
			StartWithJet(far + "chopper: course 0, 12 miles, count 2, realistic\n");
			group = EnemyChoppers();
			int fired = 0;
			float closest = 0f;
			Fly("Beyond 4 miles" + how, 200, t =>
			{
				if (group.Min(c => MilesFrom(c, 0f, 0f)) > 4.2f) fired += group.Sum(c => ShotsOf(c).Count);
				PutPlayer(0f, 0f, 6000f, 0, 0f);
			});
			closest = group.Min(c => MilesFrom(c, 0f, 0f));
			Check("With nothing to hide by they come for you, and fire within 4 miles" + how, fired == 0 && closest < 4f && Mission.player.damage < 1000000, fired + " shots from further, closest " + closest);
			StartWithJet(far + "chopper: course 0, 3 miles, count 2, realistic\n");
			Fly("High above" + how, 200, t => PutPlayer(0f, 0f, 35000f, 0, 0f));
			group = EnemyChoppers();
			Check("A pilot at 35,000 feet is out of their reach" + how, Mission.player.damage == 1000000 && group.All(c => c.z <= ChopperTactics.CeilingFeet), Mission.player.damage + "");

			// The group fires in turn, and doesn't hit itself.
			StartWithJet(far + "chopper: course 0, 3 miles, count 4, spread 1, realistic\n");
			group = EnemyChoppers();
			missiles.Clear();
			List<int> times = new List<int>();
			Fly("Four at once" + how, 60, t =>
			{
				PutPlayer(0f, 0f, 6000f, 0, 0f);
				foreach (WeaponBase w in group.SelectMany(ShotsOf))
					if (missiles.Add(w))
						times.Add(t);
			});
			Check("Four of them fire in turn" + how, times.Count >= 5 && times.Zip(times.Skip(1), (a, b) => b - a).Min() >= 85, String.Join(" ", times));
			Check("and never hit each other" + how, group.All(c => c.damage == ChopperTactics.Health), String.Join(" ", group.Select(c => c.damage)));

			// The player's own missile, from above.
			StartWithJet(far + "chopper: course 0, 7 miles, realistic\n");
			one = EnemyChoppers()[0];
			PutPlayer(0f, 0f, 10000f, 0, 500f);
			Mission.player.weapon.weaponIndex = WeaponTypes.missile;
			Mission.player.weapon.lockIndex = one.id;
			Check("You can fire at one from 9,500 feet above it" + how, Mission.player.weapon.inFiringRange());
			WithSounds(() => Mission.player.weapon.use(WeaponTypes.missile, one, Mission.player.weapon.firingRange));
			Fly("The player's missile" + how, 30, null, () => one.damage < ChopperTactics.Health);
			Check("and hit it" + how, one.damage < ChopperTactics.Health);

			// Out of missiles it uses the guns.
			StartWithJet(far + "chopper: course 0, 2 miles, realistic\n");
			one = EnemyChoppers()[0];
			one.weapon.setAmmunitionFor(WeaponTypes.missile, 0);
			Fly("Guns" + how, 60, t => PutPlayer(0f, 0f, 1500f, 0, 0f), () => Mission.player.damage < 1000000);
			Check("Without missiles they use their guns" + how, Mission.player.damage < 1000000 && 1000000 - Mission.player.damage <= Guns.BurstDamage * 10, $"{1000000 - Mission.player.damage} damage, at {one.z} feet, {MilesBetween(one, Mission.player)} miles, {one.weapon.ammunitionFor(WeaponTypes.guns)} rounds");

			// Orders: patrol, flee, the carrier.
			StartWithJet(far + "chopper: course 90, 40 miles, patrol 5, realistic\nchopper: course 0, 10 miles, flees, realistic\n");
			group = EnemyChoppers();
			float furthest = 0f;
			Fly("Orders" + how, 300, t => { PutPlayer(0f, 0f, 6000f, 0, 0f); furthest = Math.Max(furthest, MilesFrom(group[0], 42.5f, 2.5f)); });
			Check("A patrol flies its square" + how, furthest > 2.5f && furthest < 6f && !group[0].isAttacking, furthest + "");
			Check("One that flees gets away from a jet that waits" + how, MilesFrom(group[1], 0f, 0f) > 11.5f && !group[1].isAttacking, MilesFrom(group[1], 0f, 0f) + "");
			Fly("Near the patrol" + how, 5, t => PutPlayer(42f, -4f, 6000f, 0, 0f));
			Check("A patrol attacks a pilot who comes near" + how, group[0].isAttacking);
			StartWithJet(far + "carrier: course 0, 20 miles\nchopper: course 0, 30 miles, attacks, realistic\n");
			one = EnemyChoppers()[0];
			Fly("Attacking the carrier" + how, 200, t => PutPlayer(0f, -30f, 6000f, 0, 0f));
			Check("One sent for the carrier gets there and stays" + how, MilesBetween(one, StrikeMission.missionCarrier) < 2.2f, MilesBetween(one, StrikeMission.missionCarrier) + " miles");
			Fly("Defending it" + how, 5, t => PutPlayer(0f, 24f, 6000f, 0, 0f));
			Check("and turns on a pilot who comes near" + how, one.isAttacking);

			// Allies.
			List<Aircraft> allies = StartWithJet(far + "chopper: course 0, 14 miles, count 2, spread 1, realistic\nally: course 0, 5 miles, count 3, spread 1, seeks all\n");
			group = EnemyChoppers();
			bool allyHit = false, chopperHit = false;
			Fly("Against allies" + how, 400, t =>
			{
				allyHit |= allies.Any(a => a.damage < a.maxDamagePoints);
				chopperHit |= group.Any(c => c.damage < ChopperTactics.Health);
			}, () => allyHit && chopperHit);
			Check("They fight allied fighters" + how, allyHit);
			Check("who hit them too" + how, chopperHit);
		}
		finally
		{
			Options.strikeMission = false;
			StrikeMission.current = null;
			Options.realisticFlight = oldRealistic;
		}
	}

	static T WithPlayerAt<T>(float x, float y, Func<T> f)
	{
		PutPlayer(x, y, Mission.player.z, Mission.player.direction, 0f);
		return f();
	}
}
