// Allied fighters that start on the ground, take off, run out of ammunition, and land on the carrier (Dec 30 2026, forum
// request). Flies the real game's objects, as AlliedFighterTests does.
using System;
using System.Collections.Generic;
using System.Linq;
using TDV;

static partial class Program
{
	static void AlliesOnTheGround(bool realistic)
	{
		String how = realistic ? " (realistic flight)" : " (classic flight)";
		Console.WriteLine("Allied fighters on the ground" + how);
		bool oldRealistic = Options.realisticFlight;
		Options.realisticFlight = realistic;
		Options.strikeMission = true;
		const string far = "sam: course 90, 200 miles\n";
		try
		{
			// Every jet, off the runway.
			List<Aircraft> allies = StartStrike(far + "ally: landed runway\n" + String.Concat(Jets.All.Skip(1).Select(j => "ally: landed runway, jet " + j.SoundName + "\n")), true);
			Fly("Waiting on the runway" + how, 30, null);
			Check("Allies wait on the runway" + how, allies.Count == Jets.All.Count && allies.All(a => a.awaitsTakeoff && !a.isAllyOnCarrier && a.isLanded() && a.damage > 0 && MilesBetween(a, Mission.player) < 1f));
			Check("The status says so" + how, StrikeMission.statusText(null).Contains("7 allies are on the runway"), StrikeMission.statusText(null));
			StrikeMission.livingAllies()[0].orderTakeOff(0);
			Fly("The first takes off" + how, 60, null);
			Check("Only the one told to takes off" + how, allies[0].z > 500f && allies.Skip(1).All(a => a.awaitsTakeoff), allies[0].z + " ft");
			for (int i = 1; i < allies.Count; i++)
				allies[i].orderTakeOff(i - 1);
			float furthest = 0f;
			Fly("The others take off" + how, 400, t =>
			{
				if (t % 300 == 0)
					Show($"{t / 10}s " + String.Join("  ", allies.Select(a => $"{a.z:0} ft {a.speed:0} mph {MilesBetween(a, Mission.player):0.0} mi")));
				if (t > 2500)
					furthest = Math.Max(furthest, allies.Max(a => MilesBetween(a, Mission.player)));
			});
			Check("Every jet takes off and climbs" + how, StrikeMission.livingAllies().Count == 7 && allies.All(a => a.z > 4000f), String.Join(" ", allies.Select(a => $"{a.jet.ShortName}:{a.z:0}")));
			Check("and patrols around the runway" + how, furthest > 3f && furthest < 12f, "at most " + furthest);

			// What their jets carry.
			Check("They carry what their jet does" + how, allies.All(a => a.weapon.ammunitionFor(WeaponTypes.missile) == a.jet.Missiles && a.weapon.ammunitionFor(WeaponTypes.guns) == a.jet.Guns));

			// On the carrier: off it, and back again to rearm and repair, all jets at once.
			allies = StartStrike(far + "carrier: course 45, 30 miles\nally: landed carrier\n" + String.Concat(Jets.All.Skip(1).Select(j => "ally: landed carrier, jet " + j.SoundName + "\n")));
			Projector ship = StrikeMission.missionCarrier;
			Fly("Waiting on the carrier" + how, 5, null);
			Check("Allies wait on the carrier" + how, allies.All(a => a.isAllyOnCarrier && a.awaitsTakeoff && MilesBetween(a, ship) < 0.1f));
			for (int i = 0; i < allies.Count; i++)
				allies[i].orderTakeOff(i);
			Fly("Off the carrier" + how, 90, null);
			Check("They take off from the carrier" + how, allies.All(a => !a.isAllyOnGround && a.z > 1000f && a.damage > 0), String.Join(" ", allies.Select(a => $"{a.jet.ShortName}:{a.z:0}")));
			foreach (Aircraft a in allies)
			{
				a.orderPatrolAt(60f, 40f, 5f);
				a.damage /= 2;
				a.weapon.setAmmunitionFor(WeaponTypes.missile, 0);
			}
			Fly("Out on patrol" + how, 200, null);
			foreach (Aircraft a in allies)
				a.orderRearm();
			HashSet<Aircraft> landed = new HashSet<Aircraft>();
			int took = 0;
			bool back = Fly("Rearming" + how, 600, t =>
			{
				took = t / 10;
				foreach (Aircraft a in allies.Where(a => a.isAllyOnCarrier))
					landed.Add(a);
				if (t % 200 == 0)
					Show($"{t / 10}s " + String.Join("  ", allies.Select(a => $"{a.squadDoing()} {a.z:0} ft {a.speed:0} mph {MilesBetween(a, ship):0.0} mi")));
			}, () => landed.Count == 7 && allies.All(a => !a.isAllyOnGround));
			Check("Every jet lands on the carrier and leaves again" + how, back, landed.Count + " landed");
			Show("took " + took + " s");
			Check("rearmed and repaired" + how, allies.All(a => a.damage == a.maxDamagePoints && a.weapon.ammunitionFor(WeaponTypes.missile) == a.jet.Missiles));
			Fly("Back to work" + how, 300, null);
			Check("They go back to what they were doing" + how, allies.All(a => a.squadOrder == SquadOrders.Order.patrol && a.squadErrand == Aircraft.AllyErrand.none && MilesFrom(a, 60f, 40f) < 15f),
				String.Join(" ", allies.Select(a => $"{MilesFrom(a, 60f, 40f):0}")));

			// From right beside the carrier, where there is no room to turn onto the deck.
			allies = StartStrike(far + "carrier: course 45, 30 miles\nally: course 45, 31 miles, count 4, spread 1\n");
			foreach (Aircraft a in allies)
				a.orderLand();
			back = Fly("Landing from close by" + how, 400, null, () => allies.All(a => a.awaitsTakeoff));
			Check("They land from close by, and stay" + how, back, String.Join(" ", allies.Select(a => a.squadDoing())));
			Fly("On the deck" + how, 30, null);
			Check("They're still there later, and take off when told" + how, allies.All(a => a.awaitsTakeoff && a.isAllyOnCarrier));
			allies[3].orderTakeOff(0);
			Fly("One leaves" + how, 20, null);
			allies[2].orderTakeOff(0);
			allies[2].orderLand();
			StrikeMission.missionCarrier.hit(1000000, Interaction.Cause.destroyedByWeapon);
			Fly("The carrier sinks" + how, 20, null);
			Check("Allies on the carrier go down with it, and the one in the air doesn't" + how, StrikeMission.isCarrierSunk && StrikeMission.livingAllies().SequenceEqual(new[] { allies[3] }),
				String.Join(", ", StrikeMission.livingAllies()));
			allies[3].orderLand();
			Fly("Nowhere to land" + how, 1, null);
			Check("With the carrier gone an ally told to retreat follows the player" + how, allies[3].squadErrand == Aircraft.AllyErrand.none && allies[3].squadOrder == SquadOrders.Order.formUp && allies[3].damage > 0);

			// The carrier sinks while they're on their way to it, with enemies near that they would go after on patrol.
			allies = StartStrike(far + "carrier: course 90, 30 miles\nchopper: course 0, 14 miles, count 2, patrol 1\nally: course 0, 5 miles, count 2\nally chopper: course 0, 5 miles\n");
			allies[0].orderLand();
			allies[1].orderRearm();
			allies[2].orderLand();
			Fly("On their way" + how, 15, t => FlyPlayer(500f, 180));
			StrikeMission.missionCarrier.hit(1000000, Interaction.Cause.destroyedByWeapon);
			bool picked = false;
			Fly("The carrier sinks on their way" + how, 60, t =>
			{
				FlyPlayer(500f, 180);
				picked |= t > 0 && (allies[0].squadTarget != null || allies[2].squadTarget != null);
			});
			Check("Retreating allies follow the player when the carrier sinks, and pick no fights" + how, !picked && new[] { allies[0], allies[2] }.All(a => a.damage > 0
				&& a.squadErrand == Aircraft.AllyErrand.none && a.squadOrder == SquadOrders.Order.formUp), $"{allies[0].squadDoing()}, {allies[2].squadDoing()}, picked {picked}");
			Check("One sent to rearm goes back to its order" + how, allies[1].squadErrand == Aircraft.AllyErrand.none && allies[1].squadOrder == SquadOrders.Order.patrol);

			// A retreat out of a fight.
			allies = StartStrike(far + "carrier: course 270, 30 miles\nfighter: course 0, 12 miles, count 2\nally: course 0, 5 miles, seeks all\n", true);
			Fly("A fight" + how, 15, null);
			allies[0].damage = 1000000;
			bool fought = allies[0].squadTarget != null, turned = false;
			allies[0].orderLand();
			back = Fly("Retreat" + how, 400, t => turned |= t > 0 && !allies[0].isAllyOnGround && allies[0].squadTarget != null, () => allies[0].awaitsTakeoff);
			Check("A retreating ally leaves the fight and lands" + how, fought && back && !turned, $"fought {fought}, landed {back}, turned back {turned}");

			// Out of ammunition.
			allies = StartStrike(far + "fighter: course 0, 20 miles, count 2\nally: course 0, 5 miles, count 2, seeks all\n");
			allies[0].weapon.setAmmunitionFor(WeaponTypes.missile, 0);
			allies[0].weapon.setAmmunitionFor(WeaponTypes.guns, 0);
			turned = false;
			allies[0].damage = Mission.player.damage = 1000000;
			Fly("Out of ammunition" + how, 90, t =>
			{
				FlyPlayer(500f, 180);
				turned |= t > 0 && allies[0].squadTarget != null;
			});
			Check("An ally out of ammunition attacks nobody and stays with the player" + how, allies[0].isUnarmed && !turned && MilesBetween(allies[0], Mission.player) < 4f, MilesBetween(allies[0], Mission.player) + " miles");
			Check("but keeps its order for later" + how, allies[0].squadOrder == SquadOrders.Order.seekAll);

			// The guns do for ground targets once the missiles are gone.
			allies = StartStrike(far + "sam: course 0, 20 miles\nally: course 0, 5 miles, seeks ground\n", true);
			allies[0].weapon.setAmmunitionFor(WeaponTypes.missile, 0);
			allies[0].damage = 1000000;
			Projector near = StrikeMission.enemiesNearestFirst(0f, 0f)[0];
			int full = near.damage;
			Fly("Guns only" + how, 200, null, () => near.damage < full);
			Check("An ally with only its guns left hits ground targets with them" + how, near.damage < full && allies[0].weapon.ammunitionFor(WeaponTypes.guns) < allies[0].jet.Guns, near.damage + "");

			// Following in a ring isn't possible.
			allies = StartStrike(far + "ally: course 0, 5 miles, count 3\n");
			allies[1].orderFormUp(allies[0]);
			allies[2].orderFormUp(allies[1]);
			allies[2].leadSquad(new[] { allies[0] });
			allies[0].orderFormUp(allies[2]);
			Check("Allies can't follow each other in a ring" + how, allies[2].squadOrder == SquadOrders.Order.patrol && allies[1].squadOrder == SquadOrders.Order.formUp);
		}
		finally
		{
			Options.strikeMission = false;
			StrikeMission.current = null;
			Options.realisticFlight = oldRealistic;
		}
	}

	static float MilesFrom(Projector a, float x, float y)
	{
		return BPCSharedComponent.VectorCalculation.Degrees.getDistanceBetween(a.x, a.y, x, y);
	}
}
