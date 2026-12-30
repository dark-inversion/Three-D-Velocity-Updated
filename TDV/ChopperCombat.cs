/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*
* Added Dec 30 2026 (Cory's request): realistic enemy choppers in strike missions. The numbers are in ChopperTactics.cs.
* In a co-op strike each pilot's game flies them, as it does every enemy, so nothing here is sent to the server.
*/
using System;
using System.Collections.Generic;
using BPCSharedComponent.VectorCalculation;

namespace TDV
{
	/// <summary>The realistic choppers of one line of a mission. They help each other.</summary>
	public class ChopperGroup
	{
		private readonly object sync = new object();
		private int members;
		private double alarmUntil;
		private double clock;
		private double nextMissile;

		/// <summary>Adds a chopper and gives it its place in the group, from 0.</summary>
		public int join()
		{
			lock (sync)
				return members++;
		}

		/// <summary>
		/// Asks to fire a missile now. The group fires in turn, so a pilot hears each missile and has a chance to dodge it before the next.
		/// </summary>
		public bool takeTurn(float secondsApart)
		{
			lock (sync) {
				if (clock < nextMissile)
					return false;
				nextMissile = clock + secondsApart;
				return true;
			}
		}

		/// <summary>One of the group is being attacked.</summary>
		public void raiseAlarm()
		{
			lock (sync)
				alarmUntil = clock + ChopperTactics.AlarmSeconds;
		}

		/// <summary>True while the group is after whoever attacked it.</summary>
		public bool alarmed
		{
			get
			{
				lock (sync)
					return alarmUntil > clock;
			}
		}

		/// <summary>Moves the group's clock on. Each chopper calls it with its own flying time, and the furthest one counts, so shot-down ones don't stop it.</summary>
		public void tick(double flown)
		{
			lock (sync)
				clock = Math.Max(clock, flown);
		}
	}

	public partial class Chopper
	{
		private ChopperGroup group; // null for a classic chopper
		private int place; // in the group
		private double flown; // seconds since the group arrived
		private bool attacking;
		private double facingSince = -1; // when it got its nose on a pilot in range
		private double nextShot;
		private int burst; // rounds left in this burst of gunfire
		private int healthBefore;
		private float homeX, homeY;
		private int leg;
		private bool patrolEngaged;
		private MissionObjectBase cover;
		private double coverCheck;

		/// <summary>True for a strike mission's realistic chopper.</summary>
		public bool isRealistic
		{
			get { return group != null; }
		}

		/// <summary>True while it lies in wait. It is too low for radar then, except from close by.</summary>
		public bool isHiding { get; private set; }

		/// <summary>True while it is after a pilot (for tests).</summary>
		public bool isAttacking
		{
			get { return attacking; }
		}

		/// <summary>The speed it wants now, in mph; Aircraft.throttle brings it there.</summary>
		public float wantedSpeed { get; private set; }

		/// <summary>Makes this one a realistic chopper. Called as a strike mission places it, before its orders.</summary>
		public void flyRealistically(ChopperGroup g)
		{
			group = g;
			place = g.join();
			homeX = x;
			homeY = y;
			z = ChopperTactics.FlyFeet;
			speed = 0f;
			setDamagePoints(ChopperTactics.Health);
			healthBefore = damage;
			weapon.setAmmunitionFor(WeaponTypes.missile, ChopperTactics.Missiles);
			weapon.weaponIndex = WeaponTypes.missile;
		}

		/// <summary>How good this one's pilot is: its rank and the mission's enemy skill together.</summary>
		private ChopperTactics.Level level
		{
			get { return ChopperTactics.levelOf(pilotRank, skill); }
		}

		public override void armForSkill()
		{
			if (!isRealistic) {
				base.armForSkill();
				return;
			}
			weapon.setAmmunitionFor(WeaponTypes.missile, EnemySkills.ammunition(ChopperTactics.Missiles, skill));
		}

		/// <summary>True if this one's nose, height and reach let it fire at the target it has locked.</summary>
		private bool hasShot(Projector foe)
		{
			return weapon.isValidLock() && weapon.inFiringRange()
				&& Degrees.getDifference(direction, Degrees.GetDegreesBetween(x, y, foe.x, foe.y)) <= ChopperTactics.ShotDegrees;
		}

		/// <summary>
		/// Flies a realistic chopper for this tick. Returns true if it fires. It has no wings to bank, so it points its nose where it
		/// likes, whatever its speed.
		/// </summary>
		public bool flyAndAim()
		{
			flown += Common.interval;
			group.tick(flown);
			bool grouped = StrikeMission.groupStation(strikeGroup, out GroupTactics.Station station);
			Projector foe;
			GroupTactics.Step step = new GroupTactics.Step();
			if (grouped)
				step = groupStep(station, out foe); // its group's settings say whom it fights, and where it stays
			else
				foe = StrikeMission.opponentOf(this);
			bankAngle = 0;
			wantedSpeed = 0f;
			isHiding = false;
			bool pilotUp = foe != null && foe.damage > 0 && !foe.isLanded();
			float away = pilotUp ? Degrees.getDistanceBetween(x, y, foe.x, foe.y) : Single.MaxValue;
			// Being locked on to or hit is an attack on the whole group.
			if (damage < healthBefore || (pilotUp && away <= ChopperTactics.HelpMiles && (foe as Aircraft)?.weapon?.lockIndex == id))
				group.raiseAlarm();
			healthBefore = damage;

			bool wasAttacking = attacking;
			attacking = (grouped ? goesWithGroup(step, foe) : goesForPilot(foe, pilotUp, away)) && pilotUp;
			if (attacking) {
				if (weapon.isValidLock() && StrikeMission.isOurs(weapon.getLockedTarget()) && grouped && !ReferenceEquals(weapon.getLockedTarget(), foe))
					dropLock(); // it has turned to another pilot
				return attack(foe, away);
			}
			if (wasAttacking)
				dropLock();
			facingSince = -1;
			return false;
		}

		/// <summary>Decides whether to go for the pilot. If not, flies its orders for this tick.</summary>
		private bool goesForPilot(Projector foe, bool pilotUp, float away)
		{
			AircraftCarrier ship = StrikeMission.missionCarrier;
			bool afloat = ship != null && Weapons.isValidLock(ship);
			bool alarmed = group.alarmed && away <= ChopperTactics.HelpMiles;
			switch (order) {
				case StrikeOrders.AircraftOrder.patrol:
				case StrikeOrders.AircraftOrder.flee: {
						StrikeOrders.OrderStep s = StrikeOrders.orderStep(order, x, y, homeX, homeY, orderedPatrolMiles, leg, patrolEngaged,
							pilotUp ? foe.x : 1E6f, pilotUp ? foe.y : 1E6f); // one on the ground is out of the way
						leg = s.leg;
						bool called = false; // a member of its group has seen a pilot
						if (strikeGroup > 0 && order == StrikeOrders.AircraftOrder.patrol)
							pickGroupPilot(false, out called);
						patrolEngaged = s.engaged || ((alarmed || called) && order == StrikeOrders.AircraftOrder.patrol);
						if (patrolEngaged)
							return true;
						flyTo(s.toX, s.toY, ChopperTactics.FlyFeet, s.fleeing ? ChopperTactics.TopSpeed : ChopperTactics.PatrolSpeed);
						return false;
					}
				case StrikeOrders.AircraftOrder.attackCarrier:
					if (!afloat)
						return true;
					if (StrikeOrders.carrierAttackerEngages(attacking, away))
						return true;
					goToCarrier(ship);
					return false;
			}
			if (afloat && StrikeMission.current != null && StrikeMission.current.goal == StrikeMissionSpec.Goal.defend) {
				// As classic ones do, it makes for the carrier in a defend mission, and fights whoever comes to stop it.
				if (alarmed || away <= weapon.lockingRange.horizontalDistance)
					return true;
				goToCarrier(ship);
				return false;
			}
			MissionObjectBase by = lookForCover();
			if (ChopperTactics.comesOut(attacking, away, group.alarmed, by != null))
				return true;
			waitBy(by);
			return false;
		}

		/// <summary>
		/// Does what its group has it do (GroupTactics). Returns true to fight the pilot; otherwise it flies to its place with the
		/// group. Another pilot's jet in a co-op strike it only flies toward: that pilot's own game is where it fights them.
		/// </summary>
		private bool goesWithGroup(GroupTactics.Step step, Projector foe)
		{
			if (step.pursue && StrikeMission.isOurs(foe))
				return true;
			float toX = step.pursue ? foe.x : step.toX, toY = step.pursue ? foe.y : step.toY;
			flyTo(toX, toY, ChopperTactics.FlyFeet, Degrees.getDistanceBetween(x, y, toX, toY) > 5f ? ChopperTactics.TopSpeed : ChopperTactics.PatrolSpeed);
			return false;
		}

		private void goToCarrier(AircraftCarrier ship)
		{
			float left = Degrees.getDistanceBetween(x, y, ship.x, ship.y);
			flyTo(ship.x, ship.y, ChopperTactics.FlyFeet, left > 2f ? ChopperTactics.TopSpeed : 0f);
		}

		/// <summary>The missile site or tower it waits by: the nearest to where it was placed, looked for again every second.</summary>
		private MissionObjectBase lookForCover()
		{
			if (flown >= coverCheck || cover == null || cover.damage <= 0) {
				coverCheck = flown + 1;
				cover = StrikeMission.coverNear(homeX, homeY, ChopperTactics.CoverMiles);
			}
			return cover;
		}

		/// <summary>Flies low to its place beside the site, and hovers there.</summary>
		private void waitBy(MissionObjectBase site)
		{
			double at = place * 2.4; // spread round the site, about 137 degrees apart
			float toX = site.x + (float)Math.Sin(at) * ChopperTactics.BesideCoverMiles, toY = site.y + (float)Math.Cos(at) * ChopperTactics.BesideCoverMiles;
			float left = Degrees.getDistanceBetween(x, y, toX, toY);
			if (left > 0.1f)
				flyTo(toX, toY, ChopperTactics.HideFeet, left > 1f ? ChopperTactics.TopSpeed : 60f);
			else
				z = ChopperTactics.climbToward(z, ChopperTactics.HideFeet, Common.interval);
			isHiding = true;
		}

		private void flyTo(float toX, float toY, float height, float mph)
		{
			point(Degrees.GetDegreesBetween(x, y, toX, toY));
			z = ChopperTactics.climbToward(z, height, Common.interval);
			// It turns first and then flies, so it doesn't circle what it flies to.
			wantedSpeed = Degrees.getDifference(direction, Degrees.GetDegreesBetween(x, y, toX, toY)) > 45 ? Math.Min(mph, ChopperTactics.FightSpeed) : mph;
		}

		private void point(int course)
		{
			direction = ChopperTactics.turnToward(direction, course, ChopperTactics.turnRate(level) * Common.interval);
		}

		/// <summary>Closes in on the pilot, then keeps its nose on them and fires.</summary>
		private bool attack(Projector foe, float away)
		{
			if (!weapon.isTargetInRange())
				registerLock();
			bool guns = weapon.ammunitionFor(WeaponTypes.missile) == 0;
			weapon.weaponIndex = guns ? WeaponTypes.guns : WeaponTypes.missile;
			float range = guns ? ChopperTactics.GunMiles : ChopperTactics.MissileMiles;
			int course = Degrees.GetDegreesBetween(x, y, foe.x, foe.y);
			if (away > range) {
				int flanked = ((course + ChopperTactics.flankDegrees(place, away)) % 360 + 360) % 360;
				point(flanked);
				wantedSpeed = Degrees.getDifference(direction, flanked) > 45 ? ChopperTactics.FightSpeed : ChopperTactics.TopSpeed;
			} else {
				point(course);
				wantedSpeed = ChopperTactics.FightSpeed;
			}
			// The guns only reach a jet near its own height.
			z = ChopperTactics.climbToward(z, guns ? Math.Clamp(foe.z, ChopperTactics.FlyFeet, ChopperTactics.CeilingFeet) : ChopperTactics.fightFeet(foe.z), Common.interval);
			if (away > range || !hasShot(foe)) {
				facingSince = -1;
				burst = 0;
				return false;
			}
			if (facingSince < 0)
				facingSince = flown;
			if (burst > 0) {
				burst--;
				return true;
			}
			if (flown < nextShot || flown - facingSince < ChopperTactics.aimSeconds(level))
				return false;
			if (!guns && !group.takeTurn(ChopperTactics.secondsBetweenGroupShots(level)))
				return false;
			nextShot = flown + ChopperTactics.secondsBetweenShots(level);
			if (guns)
				burst = 9;
			return true;
		}
	}
}
