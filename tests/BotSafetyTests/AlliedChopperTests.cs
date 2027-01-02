// Allied choppers in strike missions (Dec 30 2026, forum request): they take the same orders as allied fighters, and rise
// straight up when they take off. Flies the real game's objects, as AlliedFighterTests does.
using System;
using System.Collections.Generic;
using System.Linq;
using TDV;

static partial class Program
{
	static void AlliedChoppers(bool realistic)
	{
		String how = realistic ? " (realistic flight)" : " (classic flight)";
		Console.WriteLine("Allied choppers" + how);
		bool oldRealistic = Options.realisticFlight;
		Options.realisticFlight = realistic;
		Options.strikeMission = true;
		const string far = "sam: course 90, 200 miles\n";
		try
		{
			// Names, numbers and sides.
			List<Aircraft> allies = StartStrike(far + "chopper: course 90, 150 miles, patrol 10\nally: course 0, 3 miles\nally chopper: course 0, 5 miles, count 2, spread 1\nally: course 90, 3 miles\n");
			Check("Choppers and fighters are numbered apart" + how, String.Join("; ", allies.Select(Common.spokenNameOf)) == "Allied Fighter 1; Allied Chopper 1; Allied Chopper 2; Allied Fighter 2",
				String.Join("; ", allies.Select(Common.spokenNameOf)));
			Aircraft chopper = allies[1], foe = HolderObjects().OfType<Chopper>().First(c => !c.isAllied);
			Check("An allied chopper is on our side, and the enemy's isn't" + how, chopper is Chopper && StrikeMission.isOurs(chopper) && !StrikeMission.isMissionEnemy(chopper) && StrikeMission.isMissionEnemy(foe));
			Check("It carries jets' missiles, and a set number of them" + how, chopper.weapon.ammunitionFor(WeaponTypes.missile) == 8 && chopper.maxDamagePoints == 2500, chopper.weapon.ammunitionFor(WeaponTypes.missile) + "");
			Check("Shots between us pass by" + how, StrikeMission.shotsPassBy(Mission.player, chopper) && StrikeMission.shotsPassBy(chopper, allies[0]) && !StrikeMission.shotsPassBy(foe, chopper));

			// Form up on a slow player, through a turn, and then on one too fast for them.
			foreach (Aircraft a in allies)
				a.orderFormUp(Mission.player);
			float worst = 0f, left = 0f, foeTop = 0f, allyTop = 0f;
			Fly("Form up" + how, 300, t =>
			{
				FlyPlayer(t < 2400 ? 170f : 600f, t < 1200 ? 45 : t < 1290 ? 45 + (t - 1200) : 135);
				foeTop = Math.Max(foeTop, foe.speed);
				allyTop = Math.Max(allyTop, chopper.speed);
				if (t % 300 == 0)
					Show($"{t / 10}s " + String.Join("  ", allies.Select(a => $"{MilesBetween(a, Mission.player):0.0} mi {a.speed:0} mph {a.z:0} ft")));
				if (t == 2999)
					left = allies.OfType<Chopper>().Min(a => MilesBetween(a, Mission.player));
				if (t > 900 && t < 1200 || t > 2000 && t < 2400)
					foreach (Aircraft a in allies.OfType<Chopper>())
						worst = Math.Max(worst, MilesBetween(a, Mission.player));
			});
			Check("Choppers keep formation with a slow player" + how, worst < 4f, worst + " miles away at most");
			Check("and fall behind a fast one" + how, left > 4f && left < 15f, left + " miles");
			Check("They fly 200 mph at most, and the enemy's still faster" + how, allyTop > 195f && allyTop <= 200f && foeTop > 700f, allyTop + " mph, the enemy's " + foeTop);

			// Patrol.
			foreach (Aircraft a in allies)
			{
				a.x = 25f; // near there already: they need five minutes for 15 miles
				a.y = 15f;
				a.orderPatrolAt(30f, 20f, 5f);
			}
			float furthest = 0f, lowest = Single.MaxValue, highest = 0f;
			Fly("Patrol" + how, 500, t =>
			{
				if (t > 3000)
					foreach (Aircraft a in allies.OfType<Chopper>())
					{
						furthest = Math.Max(furthest, MilesFrom(a, 30f, 20f));
						lowest = Math.Min(lowest, a.z);
						highest = Math.Max(highest, a.z);
					}
			});
			Check("Choppers patrol where they're told" + how, furthest > 4f && furthest < 12f, "at most " + furthest + " miles from the middle");
			Check("without touching the ground" + how, lowest > 400f, lowest + " to " + highest + " feet");

			// Straight up off the runway, one after the other.
			allies = StartStrike(far + "ally chopper: landed runway, count 2\nally: landed runway\n", true);
			Fly("Waiting on the runway" + how, 30, null);
			Check("Choppers wait on the runway" + how, allies.All(a => a.awaitsTakeoff && a.isLanded() && a.damage > 0 && MilesBetween(a, Mission.player) < 1f));
			float fromX = allies[0].x, fromY = allies[0].y;
			allies[0].orderTakeOff(0);
			allies[1].orderTakeOff(1);
			Fly("Rising" + how, 2, null);
			Check("A chopper rises straight up" + how, allies[0].z > 50f && MilesFrom(allies[0], fromX, fromY) < 0.2f && allies[1].awaitsTakeoff == false && allies[1].isLanded(), allies[0].z + " ft, " + MilesFrom(allies[0], fromX, fromY) + " miles away");
			Fly("On patrol" + how, 200, null);
			Check("They fly on patrol, and the fighter waits" + how, StrikeMission.livingAllies().Count == 3 && allies.Take(2).All(a => a.z > 2000f && MilesBetween(a, Mission.player) < 12f) && allies[2].awaitsTakeoff,
				String.Join(" ", allies.Select(a => a.z)));

			// The carrier: off it, back to rearm, back to work, and there to stay.
			allies = StartStrike(far + "carrier: course 45, 30 miles\nally chopper: landed carrier, count 4\n");
			Projector ship = StrikeMission.missionCarrier;
			for (int i = 0; i < allies.Count; i++)
				allies[i].orderTakeOff(i);
			Fly("Off the carrier" + how, 90, null);
			Check("They take off from the carrier" + how, allies.All(a => !a.isAllyOnGround && a.z > 500f && a.damage > 0), String.Join(" ", allies.Select(a => a.z)));
			foreach (Aircraft a in allies)
			{
				a.orderPatrolAt(35f, 25f, 5f);
				a.damage /= 2;
				a.weapon.setAmmunitionFor(WeaponTypes.missile, 0);
			}
			Fly("Out on patrol" + how, 100, null);
			foreach (Aircraft a in allies)
				a.orderRearm();
			HashSet<Aircraft> landed = new HashSet<Aircraft>();
			bool back = Fly("Rearming" + how, 500, t =>
			{
				foreach (Aircraft a in allies.Where(a => a.isAllyOnCarrier))
					landed.Add(a);
				if (t % 200 == 0)
					Show($"{t / 10}s " + String.Join("  ", allies.Select(a => $"{a.squadDoing()} {a.z:0} ft {a.speed:0} mph {MilesBetween(a, ship):0.0} mi")));
			}, () => landed.Count == 4 && allies.All(a => !a.isAllyOnGround));
			Check("Every chopper lands on the carrier and leaves again" + how, back, landed.Count + " landed");
			Check("rearmed and repaired" + how, allies.All(a => a.damage == a.maxDamagePoints && a.weapon.ammunitionFor(WeaponTypes.missile) == 8 && a.squadOrder == SquadOrders.Order.patrol));
			foreach (Aircraft a in allies)
				a.orderLand();
			back = Fly("Retreat" + how, 400, null, () => allies.All(a => a.awaitsTakeoff));
			Check("They land from close by, and stay" + how, back, String.Join(" ", allies.Select(a => a.squadDoing())));

			// Ground sweep.
			allies = StartStrike(far + "sam: course 0, 25 miles, count 2, spread 2\ntank: course 10, 28 miles\nally chopper: course 0, 3 miles, count 4, spread 1, seeks ground\n", true);
			int before = StrikeMission.groundTargetsLeft();
			float low = Single.MaxValue;
			bool cleared = Fly("Ground sweep" + how, 700, t =>
			{
				foreach (Aircraft a in StrikeMission.livingAllies())
					low = Math.Min(low, a.z);
				if (t % 200 == 0)
					Show($"{t / 10}s " + String.Join("  ", StrikeMission.livingAllies().Select(a => $"({a.x:0.0},{a.y:0.0}) {a.speed:0} mph {a.z:0} ft {a.damage} hp {a.weapon.ammunitionFor(WeaponTypes.missile)} m")) + " left " + StrikeMission.groundTargetsLeft());
			}, () => StrikeMission.groundTargetsLeft() == 1);
			Check("Choppers find and destroy ground targets" + how, cleared, before + " then " + StrikeMission.groundTargetsLeft() + ", " + StrikeMission.livingAllies().Count + " choppers left");
			Check("without flying into the ground" + how, low > 200f, low + " feet");

			// A fight in the air. The player keeps out of it.
			allies = StartStrike(far + "fighter: course 0, 20 miles, count 2, spread 1\nally chopper: course 0, 5 miles, count 3, spread 1, seeks all\n", true);
			List<Aircraft> foes = HolderObjects().OfType<Aircraft>().Where(a => !a.isAllied).ToList();
			bool locked = false, hit = false;
			Fly("Dogfight" + how, 300, t =>
			{
				locked |= foes.Any(f => f.weapon.isValidLock() && f.weapon.getLockedTarget() is Chopper);
				hit |= foes.Any(f => f.damage < 2500);
				if (t % 100 == 0)
					Show($"{t / 10}s " + String.Join("  ", allies.Concat(foes).Select(a => $"{a.name} ({a.x:0.0},{a.y:0.0}) d{a.direction} {a.speed:0} mph {a.z:0} ft {a.damage} hp {a.weapon.ammunitionFor(WeaponTypes.missile)} m {a.weapon.ammunitionFor(WeaponTypes.guns)} g {(a.weapon.isValidLock() ? a.weapon.getLockedTarget().name : "-")}")));
			}, () => locked && hit);
			Check("Enemy fighters go for choppers" + how, locked);
			Check("Choppers hit enemy fighters" + how, hit);

			// With realistic flight enemy jets below the hard deck used to fly straight on, whoever they had locked on to.
			StartStrike(far + "fighter: course 0, 6 miles\n");
			Aircraft low1 = HolderObjects().OfType<Aircraft>().First(a => !ReferenceEquals(a, Mission.player));
			low1.z = 4000f;
			Mission.player.x = 0f; Mission.player.y = 0f; Mission.player.z = 3000f;
			bool turnedRound = Fly("A low chase" + how, 60, null, () => low1.weapon.isValidLock()
				&& BPCSharedComponent.VectorCalculation.Degrees.getDifference(low1.direction, BPCSharedComponent.VectorCalculation.Degrees.GetDegreesBetween(low1.x, low1.y, Mission.player.x, Mission.player.y)) <= 20);
			Check("An enemy jet turns after the player below 10,000 feet" + how, turnedRound, "direction " + low1.direction);

			// Out of ammunition, and shot down.
			allies = StartStrike(far + "fighter: course 0, 12 miles\nally chopper: course 0, 5 miles, seeks all\n");
			allies[0].weapon.setAmmunitionFor(WeaponTypes.missile, 0);
			allies[0].weapon.setAmmunitionFor(WeaponTypes.guns, 0);
			Fly("Out of ammunition" + how, 1, null);
			Check("A chopper with nothing left stays out of fights" + how, allies[0].isUnarmed && allies[0].squadTarget == null);
			allies = StartStrike(far + "ally chopper: course 0, 5 miles, count 2\n");
			allies[1].orderFormUp(allies[0]);
			allies[0].hit(1000000, Interaction.Cause.destroyedByWeapon);
			Fly("Shot down" + how, 5, null);
			Check("A chopper that is shot down leaves the squad" + how, StrikeMission.livingAllies().SequenceEqual(new[] { allies[1] }) && allies[1].squadOrder == SquadOrders.Order.patrol);
		}
		finally
		{
			Options.strikeMission = false;
			StrikeMission.current = null;
			Options.realisticFlight = oldRealistic;
		}
	}
}
