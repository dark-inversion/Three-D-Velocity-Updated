/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*
* Added Dec 30 2026 (forum request): the allies and enemy aircraft of a co-op strike with allies. One pilot's game flies them
* for everyone, and another takes over if it leaves (StrikeShared.cs).
*/
using System;

namespace TDV
{
	public partial class Aircraft
	{
		/// <summary>An ally's place in the squad, from 1, or 0 for any other aircraft.</summary>
		public int squadNumber
		{
			get { return allyNumber; }
		}

		private String sharedLock = "-"; // the target the other games were last told of
		private int sharedLockTicks;

		/// <summary>
		/// Tells the other games whom this aircraft has locked on to when that changes, and every 5 seconds for one that has
		/// joined since. Their copies fire at what it fires at, and warn a pilot it has a lock on.
		/// </summary>
		private void shareLock()
		{
			String now = weapon.isValidLock() ? weapon.lockIndex : "-";
			if (now == sharedLock && ++sharedLockTicks < 5000 / Common.intervalMS)
				return;
			sharedLock = now;
			sharedLockTicks = 0;
			Client.addData(Action.registerLock, id, now);
		}

		/// <summary>Our copy of an aircraft another game flies locks on to what that game says.</summary>
		private void lockAsTold(String target)
		{
			if (target == weapon.lockIndex)
				return;
			if (weapon.isValidLock())
				(weapon.getLockedTarget() as Aircraft)?.stopLockAlert(); // it has let go of them
			weapon.lockIndex = target;
		}

		/// <summary>
		/// Our copy of an aircraft another game flies fires what that game fired. It doesn't ask whether it would hit from here:
		/// the copy can be a little way off.
		/// </summary>
		private void fireAsTold()
		{
			Projector target = weapon.isValidLock() ? weapon.getLockedTarget() : null;
			WeaponTypes w = weapon.weaponIndex;
			if (w == WeaponTypes.cruiseMissile && weapon.lCSTarget != null && Weapons.isValidLock(weapon.lCSTarget))
				target = weapon.lCSTarget;
			bool needsTarget = w != WeaponTypes.guns && w != WeaponTypes.missile;
			if (!needsTarget && target != null && Math.Abs(z - target.z) > weapon.firingRange.verticalDistance)
				target = null; // fired straight ahead, as fireWeapon does
			if (target != null || !needsTarget)
				weapon.use(w, target, weapon.firingRange);
			weapon.nextID = null; // if it wasn't fired, the next one mustn't get its id
		}

		/// <summary>This game starts to fly the aircraft for everyone, from where its copy is, or stops.</summary>
		public void handOver(bool here)
		{
			lock (dataLocker)
			{ // what the game before said and we haven't done yet
				stream.Position = 0;
				stream.SetLength(0);
			}
			lockTag = fireTag = null;
			receivedShots.Clear();
			weapon.nextID = null;
			weapon.setStrafe(false);
			gunFireCount = 0;
			if (!here)
			{
				role = OnlineRole.receiver;
				Client.removeSender(id);
				return;
			}
			Client.addSender(id);
			weapon.startOwnIds();
			sharedLock = null; // tell everyone again
			allyLastZ = z;
			lastRealisticZ = Single.NaN;
			role = OnlineRole.bot;
		}

		/// <summary>Has this aircraft send its full updates on other ticks than the rest, so they don't all go at once.</summary>
		public void spreadUpdates(int number)
		{
			startUpdatesAt(1 + number % 9);
		}

		/// <summary>How this ally is doing, for the other games.</summary>
		public SquadLink.State squadState()
		{
			SquadLink.State s = new SquadLink.State
			{
				ally = allyNumber,
				errand = (int)allyErrand,
				order = allyOrder,
				orderBeforeKill = orderBeforeKill,
				follows = allyLeader == null ? 0 : allyLeader.squadNumber,
				victim = StrikeMission.enemyNumber(allyVictim),
				attacking = StrikeMission.enemyNumber(allyAttacking),
				x = allyCenterX,
				y = allyCenterY,
				radius = allyRadius,
				missiles = weapon.ammunitionFor(WeaponTypes.missile),
				guns = weapon.ammunitionFor(WeaponTypes.guns)
			};
			void flag(bool on, SquadLink.State.Flag f)
			{
				if (on)
					s.flags |= f;
			}
			flag(allyOnGround, SquadLink.State.Flag.onGround);
			flag(allyOnCarrier, SquadLink.State.Flag.onCarrier);
			flag(allyAwaitsOrder, SquadLink.State.Flag.awaitsOrder);
			flag(allyServiceTicks > 0, SquadLink.State.Flag.servicing);
			flag(allyUnarmed, SquadLink.State.Flag.unarmed);
			flag(allyWithdrawn, SquadLink.State.Flag.withdrawn);
			flag(allySaidNoMissiles, SquadLink.State.Flag.saidNoMissiles);
			flag(allyFollowsLead, SquadLink.State.Flag.followsLeader);
			flag(allyIdle, SquadLink.State.Flag.idle);
			return s;
		}

		/// <summary>Takes over what the game that flies this ally says of it.</summary>
		public void takeSquadState(SquadLink.State s)
		{
			allyErrand = (AllyErrand)s.errand;
			allyOrder = s.order;
			orderBeforeKill = s.orderBeforeKill;
			allyFollowsLead = s.has(SquadLink.State.Flag.followsLeader);
			allyLeader = s.follows > 0 && s.follows != allyNumber ? StrikeMission.allyAt(s.follows) : null;
			allyVictim = StrikeMission.enemyId(s.victim);
			allyAttacking = StrikeMission.enemyId(s.attacking);
			allyCenterX = s.x;
			allyCenterY = s.y;
			allyRadius = s.radius;
			weapon.setAmmunitionFor(WeaponTypes.missile, s.missiles);
			weapon.setAmmunitionFor(WeaponTypes.guns, s.guns);
			allyAwaitsOrder = s.has(SquadLink.State.Flag.awaitsOrder);
			allyUnarmed = s.has(SquadLink.State.Flag.unarmed);
			allyWithdrawn = s.has(SquadLink.State.Flag.withdrawn);
			allySaidNoMissiles = s.has(SquadLink.State.Flag.saidNoMissiles);
			allyIdle = s.has(SquadLink.State.Flag.idle);
			bool serviced = s.has(SquadLink.State.Flag.servicing);
			if (!serviced)
				allyServiceTicks = 0;
			else if (allyServiceTicks == 0) // counted from the start if this game has to take over
				allyServiceTicks = AllyServiceSeconds * 1000 / Common.intervalMS;
			bool down = s.has(SquadLink.State.Flag.onGround), deck = s.has(SquadLink.State.Flag.onCarrier);
			if (down && !allyOnGround)
			{
				settle(deck);
				quietOnDeck();
				if (!isAlliedChopper)
					playSound(enginesLand, true, false);
			}
			else if (!down && allyOnGround)
				leaveGround();
			allyOnCarrier = deck;
		}
	}
}
