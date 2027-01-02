/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*
* Added Dec 29 2026 (forum request): allied fighters in strike missions: how they fly their orders.
* The menus that give them are in SquadMenus.cs.
* Changes (Dec 30 2026, forum request): they carry only their jet's weapons, and say when they run out;
* allied choppers fly the same orders, lower and slower.
* Changes (Dec 30 2026, forum request): co-op strikes, where the leader can be another pilot and another game may fly them (AircraftShared.cs).
* Changes (Dec 30 2026): allied choppers fly 200 mph at most (they were as fast as the enemy's 800).
* Changes (Dec 30 2026, co-op allies): co-op strikes: allies follow whoever leads the squad.
*/
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using BPCSharedComponent.Input;
using BPCSharedComponent.VectorCalculation;

namespace TDV
{
	public partial class Aircraft
	{
		/// <summary>True for an allied chopper.</summary>
		private bool isAlliedChopper
		{
			get { return isAllied && this is Chopper; }
		}

		/// <summary>The height an ally is at when it starts in the air, in feet.</summary>
		public float allyStartFeet
		{
			get { return isAlliedChopper ? ChopperCruiseFeet : 15000f; }
		}

		/// <summary>The lowest an ally flies when it has nothing to attack, in feet.</summary>
		private float allyCruiseFloor
		{
			get { return isAlliedChopper ? ChopperCruiseFeet : 5000f; }
		}

		/// <summary>The height it attacks ground targets from, in feet.</summary>
		private float groundRunFeet
		{
			get { return isAlliedChopper ? 1500f : GroundRunFeet; }
		}

		/// <summary>The fastest it flies, in mph.</summary>
		private float allyTopSpeed
		{
			get { return isAlliedChopper ? ChopperTopSpeed : m_jet.TopSpeed; }
		}

		private bool allyHasAfterburner
		{
			get { return m_jet.HasAfterburner && !isAlliedChopper; }
		}

		private int allyNumber; // its place in the squad, from 1
		private SquadOrders.Order allyOrder;
		private float allyCenterX, allyCenterY, allyRadius = SquadOrders.DefaultPatrolMiles;
		private bool allyFollowsLead; // it's forming up on the squad leader: the player, or in a co-op strike whoever leads now
		private Aircraft allyLeader; // or on this ally
		private float leadX = Single.NaN, leadY; // where the squad leader last was
		private String allyVictim; // kill order: the enemy to destroy
		private SquadOrders.Order orderBeforeKill; // what it goes back to once that is done
		private String allyAttacking; // the enemy it's attacking now
		private bool allyReturning; // on its way back to formation, so it leaves enemies alone
		private bool allyIdle; // it was looking for targets and ran out; it circles where that happened
		private int allyLeg;
		private bool allyBreakingAway; // past a ground target, flying clear before the next run
		private int allyBreakCourse;
		private int allyShotWait; // ticks before the next shot at a ground target
		private bool allySteers; // this file flew the jet this tick, not the combat pilot
		private float allyLastZ;

		/// <summary>The lowest an ally flies on its own account, in feet.</summary>
		public const float AllyFloorFeet = 1500f;
		/// <summary>The height an ally attacks ground targets from, in feet.</summary>
		public const float GroundRunFeet = 3000f;
		/// <summary>The height allied choppers fly at, in feet.</summary>
		public const float ChopperCruiseFeet = 3000f;
		/// <summary>The fastest allied choppers fly, in mph: about what a real attack helicopter does. The enemy's reach 800.</summary>
		public const float ChopperTopSpeed = 200f;
		/// <summary>Ticks between an ally's missiles at a ground target.</summary>
		private const int GroundShotTicks = 25;

		/// <summary>What this ally was last told to do.</summary>
		public SquadOrders.Order squadOrder
		{
			get { return allyOrder; }
		}

		/// <summary>The id of the enemy this ally is attacking now, or null.</summary>
		public String squadTarget
		{
			get { return allyAttacking; }
		}

		/// <summary>Makes a strike mission's fighter fly this jet, with its weapons, and has its name said with it. The F-16 changes nothing.</summary>
		public void flyJet(Jet j)
		{
			if (j == null || j.isOriginal)
				return;
			applyJet(j);
			weapon.arm();
			if (!isAllied)
				weapon.setInfiniteAmmunition();
			jetAnnounced = true;
		}

		/// <summary>Gives a new ally its number and its first order, from where it is now.</summary>
		public void startAsAlly(int number, SquadOrders.Order first, float patrolMiles)
		{
			allyNumber = number;
			allyLastZ = z;
			orderAltitude = z;
			orderPatrolAt(x, y, patrolMiles);
			allyOrder = first;
		}

		private void newSquadOrder(SquadOrders.Order o)
		{
			allyErrand = AllyErrand.none;
			allyWithdrawn = false;
			allyOrder = o;
			allyFollowsLead = false;
			allyLeader = null;
			allyVictim = null;
			allyIdle = false;
			allyReturning = false;
			allyLeg = 0;
		}

		/// <summary>Squad order: fly round this point, and attack enemies within 15 miles.</summary>
		public void orderPatrolAt(float atX, float atY, float radius)
		{
			newSquadOrder(SquadOrders.Order.patrol);
			allyCenterX = atX;
			allyCenterY = atY;
			allyRadius = radius;
		}

		/// <summary>Its order can't go on: it patrols there from now on. An errand to the carrier, or staying out of fights, isn't over.</summary>
		private void patrolInstead(float atX, float atY)
		{
			AllyErrand errand = allyErrand;
			bool withdrawn = allyWithdrawn;
			orderPatrolAt(atX, atY, SquadOrders.DefaultPatrolMiles);
			allyErrand = errand;
			allyWithdrawn = withdrawn;
		}

		/// <summary>Squad order: follow another ally, or with anything else the squad leader. One already fighting breaks off.</summary>
		public void orderFormUp(Projector leader)
		{
			if (ReferenceEquals(leader, this))
				return;
			newSquadOrder(SquadOrders.Order.formUp);
			allyLeader = leader is Aircraft a && a.isAllied ? a : null;
			allyFollowsLead = allyLeader == null;
			allyReturning = true;
			allyRadius = SquadOrders.DefaultPatrolMiles;
		}

		/// <summary>These allies are about to form up on this one: it carries on, unless it was following one of them.</summary>
		public void leadSquad(ICollection<Aircraft> followers)
		{
			// Through anyone in between too: 1 follows 2, who follows 3, who is about to follow 1.
			Aircraft a = this;
			for (int i = 0; i < StrikeMissionSpec.MaxAllies && a != null; i++)
			{
				if (a.allyOrder != SquadOrders.Order.formUp)
					return;
				a = a.allyLeader;
				if (a != null && followers.Contains(a))
				{
					patrolInstead(x, y);
					return;
				}
			}
		}

		/// <summary>Squad order: destroy this enemy, then go back to what it was doing.</summary>
		public void orderKill(String victim)
		{
			if (allyOrder != SquadOrders.Order.kill)
				orderBeforeKill = allyOrder;
			allyErrand = AllyErrand.none;
			allyWithdrawn = false;
			allyOrder = SquadOrders.Order.kill;
			allyVictim = victim;
		}

		/// <summary>Squad order: look for ground targets.</summary>
		public void orderSweep()
		{
			newSquadOrder(SquadOrders.Order.seekGround);
		}

		/// <summary>An ally went down. If this one was forming up on it, it patrols there.</summary>
		public void leaderLost(Aircraft leader)
		{
			if (allyLeader == null || !ReferenceEquals(allyLeader, leader))
				return;
			if (allyOrder == SquadOrders.Order.formUp)
				patrolInstead(leader.x, leader.y);
			else
			{ // it has a kill order now, and goes back to patrolling there after it
				allyLeader = null;
				orderBeforeKill = SquadOrders.Order.patrol;
				allyCenterX = leader.x;
				allyCenterY = leader.y;
				allyRadius = SquadOrders.DefaultPatrolMiles;
			}
		}

		/// <summary>
		/// Flies an ally for this tick. Returns false when it is in a dogfight, which the usual combat pilot flies.
		/// </summary>
		private bool followSquadOrders()
		{
			allySteers = false;
			pilotWantsAfterburner = false;
			if (allyShotWait > 0)
				allyShotWait--;
			if (allyOnGround)
				return true;
			if (isOnRunway)
			{ // on its way down the runway; ascend lifts it off once it's fast enough
				actionsArray.Add(Action.throttleUp);
				actionsArray.Add(Action.ascend);
				return allySteers = true;
			}
			if (inSplitS)
				return false;
			watchAmmunition();
			if (flyErrand())
				return allySteers = true;
			if (allyOrder == SquadOrders.Order.kill && !StrikeMission.enemyIsLeft(allyVictim))
			{
				allyOrder = orderBeforeKill;
				allyVictim = null;
				allyReturning = allyOrder == SquadOrders.Order.formUp;
			}
			// Whom it follows. A squad leader who is down leaves it circling where they were until they're back.
			Projector lead = StrikeMission.squadLeader;
			if (lead != null || Single.IsNaN(leadX))
			{
				leadX = (lead ?? this).x;
				leadY = (lead ?? this).y;
			}
			Projector leader = allyFollowsLead ? lead : allyLeader;
			if (allyOrder == SquadOrders.Order.formUp)
			{
				if (!allyFollowsLead && allyLeader == null)
					patrolInstead(x, y);
				else
				{
					allyCenterX = allyFollowsLead ? leadX : leader.x;
					allyCenterY = allyFollowsLead ? leadY : leader.y;
				}
			}
			// Out of ammunition it stays with the player and out of fights, until it is told something else or rearmed.
			// Its order waits, so it can go back to it.
			SquadOrders.Order order = allyOrder;
			float centerX = allyCenterX, centerY = allyCenterY, radius = allyRadius;
			if (allyWithdrawn)
			{
				order = SquadOrders.Order.formUp;
				leader = lead;
				centerX = leadX;
				centerY = leadY;
				radius = SquadOrders.DefaultPatrolMiles;
			}
			SquadOrders.Step step = SquadOrders.decide(new SquadOrders.Situation
			{
				order = order,
				unarmed = allyUnarmed,
				x = x,
				y = y,
				centerX = centerX,
				centerY = centerY,
				radius = radius,
				leaderFlying = leader != null && !leader.isLanded(),
				attacking = allyAttacking,
				victim = allyVictim,
				returning = allyReturning
			}, StrikeMission.enemyContacts(this));
			allyReturning = step.returning;
			if (step.attack != allyAttacking)
			{
				allyAttacking = step.attack;
				allyBreakingAway = false;
			}
			if (step.attack != null)
			{
				if (weapon.lockIndex != step.attack)
					weapon.lockIndex = step.attack;
				if (weapon.isValidLock())
				{
					allyIdle = false;
					Projector target = weapon.getLockedTarget();
					if (!(target is Aircraft))
					{
						attackOnGround(target);
						return allySteers = true;
					}
					if (Degrees.getDistanceBetween(x, y, target.x, target.y) > 10f)
					{
						flySquad(Degrees.GetDegreesBetween(x, y, target.x, target.y), target.z, Single.MaxValue);
						return allySteers = true;
					}
					if (gunFireCount == 0 && weapon.ammunitionFor(weapon.weaponIndex) == 0)
						weapon.weaponIndex = weapon.ammunitionFor(WeaponTypes.missile) > 0 ? WeaponTypes.missile : WeaponTypes.guns;
					return false;
				}
			}
			if (!weapon.lockIndex.Equals("-"))
				weapon.clearLock();
			allySteers = true;
			if (step.follow && leader != null)
			{
				SquadOrders.Station s = SquadOrders.keepStation(x, y, leader.x, leader.y, leader.direction, leader.getHorizontalSpeed(),
					allyNumber - 1, slowestAllySpeed(), allyTopSpeed);
				if (!isAlliedChopper) // choppers go back down once they leave the formation
					orderAltitude = leader.z;
				flySquad(s.course, leader.z, s.speed);
				return true;
			}
			if (step.nothingLeft && !allyIdle)
			{
				allyIdle = true;
				allyCenterX = x;
				allyCenterY = y;
				allyRadius = SquadOrders.DefaultPatrolMiles;
				centerX = x;
				centerY = y;
				radius = allyRadius;
			}
			// Round a square with the center in the middle.
			float cx, cy;
			StrikeOrders.patrolCorner(centerX - radius, centerY - radius, radius * 2f, allyLeg, out cx, out cy);
			if (Degrees.getDistanceBetween(x, y, cx, cy) <= StrikeOrders.CornerReachedMiles)
			{
				allyLeg = (allyLeg + 1) & 3;
				StrikeOrders.patrolCorner(centerX - radius, centerY - radius, radius * 2f, allyLeg, out cx, out cy);
			}
			bool far = Degrees.getDistanceBetween(x, y, cx, cy) > radius * 2f + 5f;
			flySquad(Degrees.GetDegreesBetween(x, y, cx, cy), Math.Max(orderAltitude, allyCruiseFloor), far ? Single.MaxValue : 500f);
			return true;
		}

		/// <summary>
		/// A run at something on the ground or at sea: in low toward it, a missile every few seconds while the nose is on it,
		/// then past it and clear before turning back for another.
		/// </summary>
		private void attackOnGround(Projector target)
		{
			float away = Degrees.getDistanceBetween(x, y, target.x, target.y);
			int course = Degrees.GetDegreesBetween(x, y, target.x, target.y);
			if (allyBreakingAway && away >= 5f)
				allyBreakingAway = false;
			else if (!allyBreakingAway && away < 1f)
			{
				allyBreakingAway = true;
				allyBreakCourse = direction;
			}
			if (allyBreakingAway)
			{
				flySquad(allyBreakCourse, groundRunFeet, 600f);
				return;
			}
			flySquad(course, away > 20f ? Math.Max(orderAltitude, groundRunFeet) : groundRunFeet, away > 15f ? Single.MaxValue : 500f);
			if (weapon.ammunitionFor(WeaponTypes.missile) == 0)
			{
				// Only the guns left: a burst each run, once it's near enough for them.
				if (gunFireCount != 0 || (away <= 3f && Degrees.getDifference(direction, course) <= 1))
				{
					weapon.weaponIndex = WeaponTypes.guns;
					actionsArray.Add(Action.fireWeapon);
				}
				return;
			}
			if (away <= 6f && Degrees.getDifference(direction, course) <= 1 && allyShotWait == 0)
			{
				allyShotWait = GroundShotTicks;
				gunFireCount = 0;
				weapon.weaponIndex = WeaponTypes.missile;
				actionsArray.Add(Action.fireWeapon);
			}
		}

		/// <summary>How low it may fly, in feet: lower while it comes in to land on the carrier.</summary>
		private float allyFloor()
		{
			return isAlliedChopper ? 500f : allyErrand != AllyErrand.none ? 1000f : AllyFloorFeet;
		}

		/// <summary>The slowest an ally flies in the air, in mph, so it doesn't stall.</summary>
		private float slowestAllySpeed()
		{
			if (isAlliedChopper)
				return 100f;
			return usesRealisticPilot() ? Math.Max(350f, realisticStallSpeed() * 1.7f) : 350f;
		}

		/// <summary>flyToward with a speed to hold: the throttle, afterburner and speed brake follow it.</summary>
		private void flySquad(int course, float height, float wantedSpeed)
		{
			flyToward(course, Math.Max(height, allyFloor()));
			actionsArray.RemoveAll(a => a == Action.throttleUp || a == Action.activateAfterburners || a == Action.brake);
			float want = Math.Min(wantedSpeed, allyTopSpeed);
			if (Degrees.getDifference(direction, course) > 45)
				want = Math.Min(want, 600f); // slow enough to turn; at full speed it would circle what it flies to
			float dry = 800f * (isRealisticFlight ? 1f : m_jet.ClassicPower);
			float off = want - speed;
			// Classic flight goes to the speed the engine asks for. With realistic flight the throttle makes thrust, so it's
			// pushed up or pulled back while the speed is off.
			float setting = isRealisticFlight ? 0f : engineSpeed * m_jet.ClassicPower;
			bool more = isRealisticFlight ? off > 10f : setting < want - 15f;
			bool less = isRealisticFlight ? off < -10f : setting > want + 15f;
			if (isAlliedChopper && want >= ChopperTopSpeed)
			{ // flat out: 15 mph short is a lot for a chopper, and throttle() holds it at its top speed
				more = setting < want;
				less = setting > want + 60f;
			}
			pilotWantsAfterburner = allyHasAfterburner && (isRealisticFlight ? off > 60f : want > dry && more);
			if (more)
				actionsArray.Add(Action.throttleUp);
			else if (less)
				actionsArray.Add(Action.throttleDown);
			if (pilotWantsAfterburner)
				actionsArray.Add(Action.activateAfterburners);
			if (off < -80f)
				actionsArray.Add(Action.brake);
		}

		/// <summary>
		/// Pulls an ally up when it's about to fly into the ground, as it can when it chases something low: the combat pilot
		/// only looks at its target's height.
		/// </summary>
		private void keepAllyClearOfGround()
		{
			float sink = (allyLastZ - z) / Common.interval; // feet per second
			allyLastZ = z;
			float ahead = allyErrand != AllyErrand.none ? 1f : 5f; // seconds; the way down to the carrier is a planned one
			if (isOnRunway || z - Math.Max(0f, sink) * ahead > allyFloor())
				return;
			bool inverted = facingState == FacingState.inverted;
			Action down = inverted ? Action.ascend : Action.descend, up = inverted ? Action.descend : Action.ascend;
			actionsArray.RemoveAll(a => a == down || a == Action.splitS || a == Action.level);
			if (!actionsArray.Contains(up))
				actionsArray.Add(up);
		}
	}
}
