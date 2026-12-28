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
*/
using System;
using BPCSharedComponent.VectorCalculation;

namespace TDV
{
	public partial class Aircraft
	{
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
			StrikeOrders.OrderStep s = StrikeOrders.orderStep(strikeOrder, x, y, orderHomeX, orderHomeY, orderPatrolMiles,
				orderLeg, orderEngaged, Mission.player.x, Mission.player.y);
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
			Projector pilot = Mission.player;
			GroupTactics.Step s = GroupTactics.aircraftStep(station, x, y, pilot.x, pilot.y, groupEngaged, groupReturning, strikeSlot);
			groupEngaged = s.engaged;
			groupReturning = s.returning;
			if (orderAltitude < 0f)
				orderAltitude = z;
			if (s.pursue) {
				if (weapon.isValidLock())
					return false;
				// No lock yet (they lock on within 10 miles): head for the pilot, each from its own side, looking for one.
				float[] aim = GroupTactics.spreadAim(x, y, pilot.x, pilot.y, strikeSlot);
				flyToward(Degrees.GetDegreesBetween(x, y, aim[0], aim[1]), Math.Max(pilot.z, 1000f));
				actionsArray.Add(Action.registerLock);
				return true;
			}
			if (weapon.isValidLock() && weapon.getLockedTarget().Equals(Mission.player))
				weapon.clearLock(); // back to the group; the fight is over for now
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
			float pilotMiles = Degrees.getDistanceBetween(x, y, Mission.player.x, Mission.player.y);
			orderEngaged = StrikeOrders.carrierAttackerEngages(orderEngaged, pilotMiles);
			if (orderEngaged)
				return false;
			if (weapon.isValidLock() && weapon.getLockedTarget().Equals(Mission.player)) {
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
			float tx = Mission.player.x, ty = Mission.player.y, height = Math.Max(Mission.player.z, 1000f);
			if (afloat && StrikeMission.current != null && StrikeMission.current.goal == StrikeMissionSpec.Goal.defend) {
				tx = c.x;
				ty = c.y;
				height = orderAltitude >= 0f ? orderAltitude : z;
			}
			else {
				// Several heading for the pilot come in side by side, not one behind another (forum report, Dec 2026).
				float[] aim = GroupTactics.spreadAim(x, y, tx, ty, strikeSlot);
				tx = aim[0];
				ty = aim[1];
			}
			if (orderAltitude < 0f)
				orderAltitude = z;
			flyToward(Degrees.GetDegreesBetween(x, y, tx, ty), height);
			actionsArray.Add(Action.registerLock);
			return true;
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
				s.hardDeck = minAltitude;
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
