/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Added in 2026 (forum request): a strike mission's choppers and fighters can patrol or flee instead of chasing, and
* chasing ones that haven't found the player head for the carrier (defend missions) or the player.
* Changes (Dec 2026, forum request): choppers and fighters can attack the carrier: they fly for it and only turn on a
* pilot who comes within 5 miles (followCarrierAttack).
* Changes (Dec 2026, balancing): an aircraft in a group with settings flies as GroupTactics says (followGroup), and aircraft
* heading for a pilot come in spread out (strikeSlot, spreadsOut).
* Changes (Dec 2026, forum report): with the carrier sunk, they go looking for the player, however far away. Before, they
* flew straight on from where they were, so ones that arrived after it sank were never seen.
* Changes (Dec 2026, balancing): an aircraft in a group answers its group's call for help after a time that goes by its
* pilot's rank, and goes for the nearest pilot it knows of (pickGroupPilot, chasePilot); a patrol in a group leaves its
* square to answer. Only veterans and aces spread out on the way in (PilotSkill.spreadMiles).
* Changes (Dec 29 2026, forum request): "the player" is now the nearest of the player and any allied fighters (opponent).
* Changes (Dec 30 2026): a group fights allied fighters and choppers as it does the player, and realistic choppers fly with
* their group too (groupStep). A pilot's rank and the mission's enemy skill are joined in one place (pilot).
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
			GroupTactics.Station station;
			if (strikeGroup > 0 && isAI && !isReceiver() && StrikeMission.groupStation(strikeGroup, out station))
				return followGroup(station);
			if (seeksTarget())
				return true;
			if (strikeOrder == StrikeOrders.AircraftOrder.attackCarrier)
				return followCarrierAttack();
			if (strikeOrder == StrikeOrders.AircraftOrder.pursue || !isAI || isReceiver() || inSplitS || Mission.player == null)
				return false;
			if (strikeOrder == StrikeOrders.AircraftOrder.patrol && strikeGroup > 0 && !isOnRunway) {
				// A patrol in a group leaves its square for a pilot it sees, or one its group has called out.
				bool known;
				Projector seen = pickGroupPilot(false, out known);
				if (known) {
					orderEngaged = StrikeMission.isOurs(seen);
					if (orderAltitude < 0f)
						orderAltitude = z;
					return chasePilot(seen);
				}
			}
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
		/// This aircraft's number among a strike mission's choppers and fighters (Dec 2026): which side it comes in
		/// from when several head for a pilot, and which ring it circles on with its group (GroupTactics).
		/// </summary>
		public int strikeSlot;
		private bool groupEngaged, groupReturning;
		private Projector groupPilot; // the pilot it is going for, of those it knows

		/// <summary>The pilot this aircraft is going for on its group's word, or null (for tests).</summary>
		public Projector groupTarget
		{
			get { return groupPilot; }
		}

		/// <summary>
		/// The pilot this aircraft's group has it deal with (GroupTactics.pickPilot): the nearest one it knows of,
		/// because it sees them itself or has had time to answer its group's call. <paramref name="known"/> is false
		/// when it knows of none; it is then given the nearest pilot, whom it only fights if they come right up to it.
		/// </summary>
		/// <param name="knowsAll">True for a group that hunts the pilots.</param>
		protected Projector pickGroupPilot(bool knowsAll, out bool known)
		{
			known = false;
			StrikeMission.GroupSight sight;
			if (!StrikeMission.groupSight(strikeGroup, out sight) || sight.pilots.Length == 0) {
				groupPilot = null;
				return Mission.player;
			}
			GroupTactics.Contact[] c = new GroupTactics.Contact[sight.pilots.Length];
			int current = -1;
			for (int i = 0; i < c.Length; i++) {
				c[i].x = sight.pilots[i].x;
				c[i].y = sight.pilots[i].y;
				c[i].calledSecondsAgo = sight.calledSecondsAgo[i];
				if (ReferenceEquals(sight.pilots[i], groupPilot))
					current = i;
			}
			int pick = GroupTactics.pickPilot(x, y, c, pilot.callResponseSeconds, knowsAll, current);
			known = pick >= 0;
			groupPilot = known ? sight.pilots[pick] : null;
			return known ? groupPilot : sight.pilots[GroupTactics.nearest(x, y, c)];
		}

		/// <summary>
		/// Goes for a pilot. Returns false when the usual combat pilot should fly, which is once it has a lock on them.
		/// Until then it heads for them from its own side, looking for a lock. Another pilot's jet
		/// (a co-op strike) it flies at without a lock: that pilot's own game is where its enemies fight them.
		/// </summary>
		private bool chasePilot(Projector pilot)
		{
			bool here = StrikeMission.isOurs(pilot); // the player or an ally, not another pilot's jet
			if (weapon.isValidLock()) {
				Projector held = weapon.getLockedTarget();
				if (here && ReferenceEquals(held, pilot))
					return false;
				if (StrikeMission.isOurs(held))
					dropLock(); // it has turned to another pilot
			}
			float[] aim = GroupTactics.spreadAim(x, y, pilot.x, pilot.y, strikeSlot, this.pilot.spreadMiles);
			flyToward(Degrees.GetDegreesBetween(x, y, aim[0], aim[1]), Math.Max(pilot.z, 1000f));
			if (here)
				actionsArray.Add(Action.registerLock);
			return true;
		}

		/// <summary>Lets go of the target, and quiets its lock warning.</summary>
		protected void dropLock()
		{
			if (weapon.isValidLock())
				(weapon.getLockedTarget() as Aircraft)?.stopLockAlert();
			weapon.clearLock();
		}

		/// <summary>
		/// What its group has this aircraft do now (GroupTactics.aircraftStep), and the pilot it would fight.
		/// </summary>
		protected GroupTactics.Step groupStep(GroupTactics.Station station, out Projector pilot)
		{
			pilot = pickGroupPilot(station.chasesPilots, out bool known);
			station.alerted = known; // what this aircraft knows, not the group: it answers a call when its pilot's rank says
			GroupTactics.Step s = GroupTactics.aircraftStep(station, x, y, pilot.x, pilot.y, groupEngaged, groupReturning, strikeSlot);
			groupEngaged = s.engaged;
			groupReturning = s.returning;
			return s;
		}

		/// <summary>True while an aircraft that flies with a group is fighting a pilot (for tests).</summary>
		public bool isGroupEngaged
		{
			get { return groupEngaged; }
		}

		/// <summary>True while it is heading back to its group because it strayed too far (for tests).</summary>
		public bool isGroupReturning
		{
			get { return groupReturning; }
		}

		/// <summary>
		/// Flies as its group's settings say (GroupTactics.aircraftStep): circling what the group stays with, flying
		/// to the group's target, heading back because the fight drew it too far from the group, or fighting a pilot.
		/// Returns false while the usual combat pilot should fly.
		/// </summary>
		private bool followGroup(GroupTactics.Station station)
		{
			if (inSplitS || isOnRunway || Mission.player == null)
				return false;
			GroupTactics.Step s = groupStep(station, out Projector pilot);
			if (orderAltitude < 0f)
				orderAltitude = z;
			if (s.pursue)
				return chasePilot(pilot); // no lock yet (they lock on within 10 miles): it heads for the pilot, looking for one
			if (weapon.isValidLock() && StrikeMission.isOurs(weapon.getLockedTarget()))
				dropLock(); // back to the group; the fight is over for now
			flyToward(Degrees.GetDegreesBetween(x, y, s.toX, s.toY), Math.Max(orderAltitude, 1000f), true);
			return true;
		}

		/// <summary>
		/// True if this aircraft comes at this target from its own side rather than straight at it: a strike
		/// mission's enemy chopper or fighter heading for a pilot's jet.
		/// </summary>
		private bool spreadsOut(Projector target)
		{
			return target is Aircraft && chasesAnywhere();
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
			else {
				// Several heading for the pilot come in side by side, not one behind another (forum report, Dec 2026).
				float[] aim = GroupTactics.spreadAim(x, y, tx, ty, strikeSlot, pilot.spreadMiles);
				tx = aim[0];
				ty = aim[1];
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

		/// <summary>True if the mission's maker gave this pilot a rank other than regular.</summary>
		protected bool hasRank
		{
			get { return pilotRank != PilotRank.regular; }
		}

		/// <summary>
		/// How this pilot flies: its rank, moved one step by the enemy skill (PilotSkill.with). A pilot without a rank
		/// flies as a regular, and the enemy skill then works on it through EnemySkills instead, never both.
		/// </summary>
		protected PilotSkill pilot
		{
			get { return PilotSkill.of(PilotSkill.with(pilotRank, skill)); }
		}

		/// <summary>The chance, in percent a tick, that this pilot fires when it may.</summary>
		public override int fireChance
		{
			get { return hasRank ? pilot.fireChance(maxProbability) : base.fireChance; }
		}

		/// <summary>The chance, in percent a tick, that this pilot turns after its target.</summary>
		private int reactionChance
		{
			get { return this is JuliusAircraft ? 20 : hasRank ? pilot.reactPercent : EnemySkills.reactionChance(skill); }
		}

		/// <summary>
		/// True if this pilot would take a shot now. A hard strike mission pilot waits until the target is lined up, and
		/// first picks a weapon that can reach it and still has ammunition. Everyone else fires as they always have.
		/// </summary>
		private bool takesShot()
		{
			StrikeMissionSpec.Skill s = hasRank ? StrikeMissionSpec.Skill.normal : skill;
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
			EnemySkills.gunBurst(hasRank ? StrikeMissionSpec.Skill.normal : skill, out rounds, out wait);
			setStrafeTime(rounds, wait);
		}

		/// <summary>Turns toward a course and holds the height it had when it started following orders.</summary>
		private void flyToward(int course)
		{
			flyToward(course, orderAltitude);
		}

		/// <summary>Turns toward a course and holds a height.</summary>
		/// <param name="tight">Classic flight: use the speed brake in a hard turn, as a computer pilot does in a
		/// fight, so that it can circle a point a few miles across instead of swinging wide.</param>
		private void flyToward(int course, float height, bool tight = false)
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
					if (tight && speed >= 600.0)
						actionsArray.Add(Action.brake);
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
