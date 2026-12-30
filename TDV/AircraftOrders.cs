/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Added in 2026 (forum request): a strike mission's choppers and fighters can patrol or flee instead of chasing, and
* chasing ones that haven't found the player head for the carrier (defend missions) or the player.
* Changes (Dec 2026, forum request): choppers and fighters can attack the carrier: they fly for it and only turn on a
* pilot who comes within 5 miles (followCarrierAttack).
* Changes (Dec 2026, forum report): with the carrier sunk, they go looking for the player, however far away. Before, they
* flew straight on from where they were, so ones that arrived after it sank were never seen.
* Changes (Dec 29 2026, forum request): "the player" is now the nearest of the player and any allied fighters (opponent).
* Changes (Dec 30 2026, player request): how well a strike mission's enemy pilots aim (takesShot, reactionChance, armForSkill).
*/
using System;
using BPCSharedComponent.VectorCalculation;

namespace TDV
{
	public partial class Aircraft
	{
		/// <summary>Whom this enemy is after: the player, or the nearest of the player and the allied fighters.</summary>
		private Projector opponent
		{
			get { return StrikeMission.opponentOf(this); }
		}

		private StrikeOrders.AircraftOrder strikeOrder = StrikeOrders.AircraftOrder.pursue;
		private float orderHomeX, orderHomeY, orderPatrolMiles;
		private float orderAltitude = -1f;
		private int orderLeg;
		private bool orderEngaged;

		/// <summary>What this aircraft was told to do in a strike mission; pursue unless the mission file says otherwise.</summary>
		public StrikeOrders.AircraftOrder order
		{
			get { return strikeOrder; }
		}

		/// <summary>The size of the square it patrols, in miles.</summary>
		protected float orderedPatrolMiles
		{
			get { return orderPatrolMiles; }
		}

		/// <summary>True while a fleeing aircraft is running from the player (for tests).</summary>
		public bool isFleeing { get; private set; }

		/// <summary>True while a patrolling aircraft has spotted the player and is attacking.</summary>
		public bool isEngaged
		{
			get { return orderEngaged; }
		}

		/// <summary>Gives a strike mission's chopper or fighter its orders; its square starts where it is now.</summary>
		public void giveStrikeOrder(StrikeOrders.AircraftOrder o, float patrolMiles)
		{
			strikeOrder = o;
			orderHomeX = x;
			orderHomeY = y;
			orderPatrolMiles = patrolMiles;
			orderLeg = 0;
			orderEngaged = false;
		}

		/// <summary>
		/// Flies this tick's patrol or flight from the player, if its orders say so and it isn't attacking. Returns
		/// false when the usual combat pilot should fly instead (pursue orders, or a patrol that spotted the player).
		/// While it follows orders it doesn't fire or look for a new lock.
		/// </summary>
		private bool followStrikeOrder()
		{
			isFleeing = false;
			if (seeksTarget())
				return true;
			if (strikeOrder == StrikeOrders.AircraftOrder.attackCarrier)
				return followCarrierAttack();
			if (strikeOrder == StrikeOrders.AircraftOrder.pursue || !isAI || isReceiver() || inSplitS || Mission.player == null)
				return false;
			Projector foe = opponent;
			StrikeOrders.OrderStep s = StrikeOrders.orderStep(strikeOrder, x, y, orderHomeX, orderHomeY, orderPatrolMiles,
				orderLeg, orderEngaged, foe.x, foe.y);
			orderLeg = s.leg;
			orderEngaged = s.engaged;
			isFleeing = s.fleeing;
			if (s.pursue)
				return false;
			if (isOnRunway)
				return false;
			if (orderAltitude < 0f)
				orderAltitude = z;
			flyToward(Degrees.GetDegreesBetween(x, y, s.toX, s.toY));
			return true;
		}

		/// <summary>
		/// A chopper or fighter told to attack the carrier flies for it, and fights a pilot only while they are close
		/// (within 5 miles, until they are 8 miles away). Reaching the carrier counts as for tanks and battleships: in a
		/// defend mission, attackers within 3 miles wear it down (StrikeMission.attackCarrier). With the carrier gone it chases like any other.
		/// Returns false while the usual combat pilot should fly.
		/// </summary>
		private bool followCarrierAttack()
		{
			AircraftCarrier c = StrikeMission.missionCarrier;
			if (!isAI || isReceiver() || inSplitS || isOnRunway || Mission.player == null || c == null || !Weapons.isValidLock(c))
				return false;
			Projector foe = opponent;
			float pilotMiles = Degrees.getDistanceBetween(x, y, foe.x, foe.y);
			orderEngaged = StrikeOrders.carrierAttackerEngages(orderEngaged, pilotMiles);
			if (orderEngaged)
				return false;
			if (weapon.isValidLock() && weapon.getLockedTarget().Equals(foe)) {
				weapon.clearLock(); // back to the carrier; the pilot is out of reach
			}
			if (orderAltitude < 0f)
				orderAltitude = z;
			flyToward(Degrees.GetDegreesBetween(x, y, c.x, c.y), Math.Max(orderAltitude, 1000f));
			return true;
		}

		/// <summary>True while a carrier attacker has turned on a pilot (for tests).</summary>
		public bool isFightingPilot
		{
			get { return strikeOrder == StrikeOrders.AircraftOrder.attackCarrier && orderEngaged; }
		}

		/// <summary>
		/// A strike mission's chasing chopper or fighter that hasn't found the player yet (they only lock on within 10
		/// miles) heads for the carrier in a defend mission, and for the player otherwise, looking for a lock as it goes.
		/// Before, it flew straight on from where it appeared, often away from the fight (forum report). One told to
		/// attack the carrier does the same once the carrier is gone.
		/// </summary>
		private bool seeksTarget()
		{
			AircraftCarrier c = StrikeMission.missionCarrier;
			bool afloat = c != null && Weapons.isValidLock(c);
			bool chases = strikeOrder == StrikeOrders.AircraftOrder.pursue
				|| (strikeOrder == StrikeOrders.AircraftOrder.attackCarrier && !afloat);
			if (!chases || !chasesAnywhere() || weapon.isValidLock()
				|| isOnRunway || inSplitS || Mission.player == null)
				return false;
			Projector foe = opponent;
			float tx = foe.x, ty = foe.y, height = Math.Max(foe.z, 1000f);
			if (afloat && StrikeMission.current != null && StrikeMission.current.goal == StrikeMissionSpec.Goal.defend) {
				tx = c.x;
				ty = c.y;
				height = orderAltitude >= 0f ? orderAltitude : z;
			}
			if (orderAltitude < 0f)
				orderAltitude = z;
			flyToward(Degrees.GetDegreesBetween(x, y, tx, ty), height);
			actionsArray.Add(Action.registerLock);
			return true;
		}

		/// <summary>True if locked missiles steer to their target: always with realistic flight, and in classic flight if they are heat-seeking.</summary>
		private static bool missilesSteer
		{
			get { return Options.useRealisticFlight || Options.missilesSeekHeat; }
		}

		/// <summary>The chance, in percent a tick, that this pilot turns after its target.</summary>
		private int reactionChance
		{
			get { return this is JuliusAircraft ? 20 : EnemySkills.reactionChance(skill); }
		}

		/// <summary>
		/// True if this pilot would take a shot now. A hard strike mission pilot waits until the target is lined up, and
		/// first picks a weapon that can reach it and still has ammunition. Everyone else fires as they always have.
		/// </summary>
		private bool takesShot()
		{
			StrikeMissionSpec.Skill s = skill;
			if (s != StrikeMissionSpec.Skill.hard || !weapon.isValidLock())
				return true;
			Projector target = weapon.getLockedTarget();
			RelativePosition p = getPosition(target);
			if (!(this is Chopper)) {
				bool guns = weapon.weaponIndex == WeaponTypes.guns;
				bool canGun = gunWaitTime == 0 && p.distance <= EnemySkills.GunMiles;
				bool canMissile = weapon.ammunitionFor(WeaponTypes.missile) > 0;
				if (guns ? !canGun && canMissile : weapon.weaponIndex != WeaponTypes.missile || !canMissile)
					weapon.weaponIndex = canMissile ? WeaponTypes.missile : WeaponTypes.guns;
			}
			bool gun = weapon.weaponIndex == WeaponTypes.guns, homes = !gun && missilesSteer;
			return weapon.inFiringRange()
				&& EnemySkills.takesShot(s, gun, homes, homes ? p.degreesDifference : Degrees.getDifference(direction, aimDegrees()), p.distance);
		}

		/// <summary>
		/// The course a pilot in classic flight steers in a fight: straight at the target, or, for a hard strike mission
		/// jet whose missiles fly straight, at where the target will be when one gets there.
		/// </summary>
		private int aimDegrees()
		{
			if (this is Chopper || skill != StrikeMissionSpec.Skill.hard)
				return targetDegrees();
			// Not for guns: led as well, a few of them bring a player down in seconds.
			if (weapon.weaponIndex != WeaponTypes.missile || missilesSteer)
				return targetDegrees();
			Projector t = weapon.getLockedTarget();
			return RadarTower.aimAt(x, y, t.x, t.y, t.direction, t.speed, RadarTower.MissileSpeed + Math.Max(0f, getHorizontalSpeed()));
		}

		public override void armForSkill()
		{
			WeaponTypes w = this is Chopper ? WeaponTypes.explosiveMissile : WeaponTypes.missile;
			weapon.setAmmunitionFor(w, EnemySkills.ammunition(weapon.ammunitionFor(w), skill));
			int rounds, wait;
			EnemySkills.gunBurst(skill, out rounds, out wait);
			setStrafeTime(rounds, wait);
		}

		/// <summary>Turns toward a course and holds the height it had when it started following orders.</summary>
		private void flyToward(int course)
		{
			flyToward(course, orderAltitude);
		}

		/// <summary>Turns toward a course and holds a height.</summary>
		private void flyToward(int course, float height)
		{
			if (maxThrottlePosition - throttlePosition > 1)
				actionsArray.Add(Action.throttleUp);
			int off = Degrees.getDifference(direction, course);
			Degrees.Rotation r = Degrees.getShortestRotation(direction, course);
			int turn = r == Degrees.Rotation.clockwise ? 1 : r == Degrees.Rotation.counterClockwise ? -1 : 0;
			if (usesRealisticPilot()) {
				ComputerPilot.Situation s = new ComputerPilot.Situation();
				s.speed = speed;
				s.stallSpeed = realisticStallSpeed();
				s.availableG = FlightModel.availableG(speed, z, currentWeight(), !isLandingGearRetracted, airframe);
				s.altitude = z;
				s.hardDeck = chasesAnywhere() ? 0f : minAltitude; // a strike mission's jets turn at any height, on both sides
				s.onRunway = isOnRunway;
				s.groundAttackRules = Options.groundAttackRules;
				s.followsAnyHeight = true;
				s.hasAfterburner = m_jet.HasAfterburner && !enginesOff;
				s.afterburnerOn = afterburnersActive;
				s.fuelFraction = getMaxFuelWeight() > 0f ? getFuelWeight() / getMaxFuelWeight() : 1f;
				s.bank = bankAngle;
				// The point it flies to stands in for a target at its own patrol height.
				s.hasTarget = true;
				s.targetAltitude = height;
				s.targetDistance = 5f;
				s.angleOff = off;
				s.turnDirection = turn;
				s.targetBehind = off > 90;
				s.reacts = true;
				s.considersSplitS = false;
				ComputerPilot.Decision d = ComputerPilot.decide(s);
				pilotWantsAfterburner = d.afterburner;
				bankAngle = d.bank;
				if (d.brake)
					actionsArray.Add(Action.brake);
				if (d.rudder > 0)
					actionsArray.Add(Action.turnRight);
				else if (d.rudder < 0)
					actionsArray.Add(Action.turnLeft);
				if (d.climb > 0)
					actionsArray.Add(facingState == FacingState.inverted ? Action.descend : Action.ascend);
				else if (d.climb < 0)
					actionsArray.Add(facingState == FacingState.inverted ? Action.ascend : Action.descend);
				if (pilotWantsAfterburner)
					actionsArray.Add(Action.activateAfterburners);
			} else {
				if (off > 45) {
					bankAngle = turn > 0 ? 60 : -60;
				} else {
					bankAngle = 0;
					if (turn > 0)
						actionsArray.Add(Action.turnRight);
					else if (turn < 0)
						actionsArray.Add(Action.turnLeft);
				}
				if (z < height - 500f)
					actionsArray.Add(facingState == FacingState.inverted ? Action.descend : Action.ascend);
				else if (z > height + 500f)
					actionsArray.Add(facingState == FacingState.inverted ? Action.ascend : Action.descend);
				else if (noseAngle != 0 && !isLeveling)
					actionsArray.Add(Action.level);
			}
			if (!isLandingGearRetracted)
				actionsArray.Add(Action.retractLandingGear);
		}
	}
}
