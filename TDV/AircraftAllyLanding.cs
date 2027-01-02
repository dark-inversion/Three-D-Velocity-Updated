/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*
* Added Dec 30 2026 (forum request): allied fighters on the ground: waiting on the runway or the carrier for an order to
* take off, landing on the carrier to rearm and repair or to stay there, and running out of ammunition. Choppers do the same, but rise straight up instead of rolling down the runway.
* Changes (Dec 30 2026, co-op allies): co-op strikes: every pilot hears about landings, rearming and ammunition.
*/
using System;
using BPCSharedComponent.VectorCalculation;

namespace TDV
{
	public partial class Aircraft
	{
		/// <summary>What sends an ally to the carrier. Its order waits meanwhile.</summary>
		public enum AllyErrand
		{
			none,
			/// <summary>Land, rearm and repair, then go back to its order.</summary>
			rearm,
			/// <summary>Land and wait there until it's told to take off.</summary>
			land
		}

		private AllyErrand allyErrand;
		private bool allyOnGround; // standing still on the runway or the carrier
		private bool allyAwaitsOrder; // until it's told to take off
		private bool allyOnCarrier; // which of the two it's on
		private int allyServiceTicks; // left until the deck crew is done with it
		private int allyLaunchWait; // ticks until it goes, so a squad leaves one after the other
		private bool allyGoingAround;
		private int allyGoAroundCourse;
		private bool allyUnarmed; // nothing left to fire
		private bool allyWithdrawn; // it ran out, and stays with the player until it's told something else
		private bool allySaidNoMissiles;

		/// <summary>How long rearming and repairing an ally on the carrier takes, in seconds.</summary>
		public const int AllyServiceSeconds = 15;
		/// <summary>How far apart the allies of a squad take off, in seconds.</summary>
		public const int AllyTakeoffGapSeconds = 3;
		/// <summary>The height an ally that started on the ground flies at, in feet.</summary>
		private const float AllyCruiseFeet = 10000f;

		/// <summary>True while an ally stands on the runway or the carrier.</summary>
		public bool isAllyOnGround
		{
			get { return allyOnGround; }
		}

		/// <summary>True while an ally stands on the carrier.</summary>
		public bool isAllyOnCarrier
		{
			get { return allyOnGround && allyOnCarrier; }
		}

		/// <summary>True for an ally on the ground that stays there until it's told to take off. It takes no other orders.</summary>
		public bool awaitsTakeoff
		{
			get { return allyOnGround && allyAwaitsOrder; }
		}

		/// <summary>True for an ally with nothing left to fire. One being rearmed on the carrier is as good as armed.</summary>
		public bool isUnarmed
		{
			get { return allyUnarmed && !(allyOnGround && allyServiceTicks > 0); }
		}

		public AllyErrand squadErrand
		{
			get { return allyErrand; }
		}

		/// <summary>True if this ally was on the carrier when it was sunk.</summary>
		public bool wentDownWithCarrier { get; private set; }

		/// <summary>Puts a new ally on the ground, where it waits to be told to take off.</summary>
		public void startLanded(int number, bool onCarrier)
		{
			// Beside the player's jet, on both sides of it.
			x = (number % 2 == 0 ? -0.05f : 0.05f) * ((number + 1) / 2);
			y = 0f;
			settle(onCarrier);
			allyAwaitsOrder = true;
			startAsAlly(number, SquadOrders.Order.patrol, SquadOrders.DefaultPatrolMiles);
			orderAltitude = isAlliedChopper ? ChopperCruiseFeet : AllyCruiseFeet;
		}

		private void settle(bool onCarrier)
		{
			allyOnGround = true;
			allyOnCarrier = onCarrier;
			AircraftCarrier c = StrikeMission.missionCarrier;
			if (onCarrier && c != null)
			{
				x = c.x;
				y = c.y;
			}
			z = 0f;
			speed = 0f;
			bankAngle = 0;
			throttlePosition = 0;
			isOnRunway = true; // so standing at height 0 isn't a crash
			isLandingGearRetracted = false;
		}

		/// <summary>
		/// Squad order: take off, and fly round where it did.
		/// </summary>
		/// <param name="place">How many others go before it.</param>
		public void orderTakeOff(int place)
		{
			if (!awaitsTakeoff)
				return;
			orderPatrolAt(x, y, SquadOrders.DefaultPatrolMiles);
			allyAwaitsOrder = false;
			allyLaunchWait = place * AllyTakeoffGapSeconds * 1000 / Common.intervalMS;
		}

		/// <summary>Squad order: land on the carrier, rearm and repair, then go back to what it was doing.</summary>
		public void orderRearm()
		{
			startErrand(AllyErrand.rearm);
		}

		/// <summary>Squad order: leave any fight, land on the carrier and wait there.</summary>
		public void orderLand()
		{
			startErrand(AllyErrand.land);
			if (isAllyOnCarrier) // it was there to rearm, and stays now
				allyAwaitsOrder = true;
		}

		private void startErrand(AllyErrand e)
		{
			allyErrand = e;
			allyGoingAround = false;
		}

		/// <summary>
		/// Flies an ally to the carrier if it has been sent there. False if it hasn't, or if the carrier is gone: then it goes
		/// back to its order, or follows the player if it was to stay on the carrier.
		/// </summary>
		private bool flyErrand()
		{
			if (allyErrand == AllyErrand.none)
				return false;
			AircraftCarrier c = StrikeMission.missionCarrier;
			if (c == null)
			{
				// One told to retreat isn't to go looking for a fight, so it follows the player and only fights back.
				bool follows = allyErrand == AllyErrand.land;
				if (follows)
					orderFormUp(null);
				allyErrand = AllyErrand.none;
				StrikeMission.sayForAlly(this, follows ? SquadLink.News.cantLandFollows : SquadLink.News.cantLand);
				return false;
			}
			allyAttacking = null;
			allyBreakingAway = false;
			if (!weapon.lockIndex.Equals("-"))
				weapon.clearLock();
			int course = Degrees.GetDegreesBetween(x, y, c.x, c.y);
			SquadOrders.Approach a = SquadOrders.approach(Degrees.getDistanceBetween(x, y, c.x, c.y), Degrees.getDifference(direction, course),
				z, Math.Max(orderAltitude, allyCruiseFloor), allyGoingAround, slowestAllySpeed());
			if (a.touchdown)
			{
				touchDown();
				return true;
			}
			if (a.goAround && !allyGoingAround)
				allyGoAroundCourse = direction;
			allyGoingAround = a.goAround;
			flySquad(a.goAround ? allyGoAroundCourse : course, a.height, a.speed);
			return true;
		}

		private void touchDown()
		{
			settle(true);
			allyAwaitsOrder = allyErrand == AllyErrand.land;
			allyServiceTicks = AllyServiceSeconds * 1000 / Common.intervalMS;
			allyLaunchWait = 0;
			gunFireCount = 0;
			quietOnDeck();
			if (!isAlliedChopper) // that's a jet's engines
				playSound(enginesLand, true, false);
			StrikeMission.sayForAlly(this, SquadLink.News.landed);
		}

		/// <summary>
		/// Each tick of an ally on the ground: stays with the carrier, is rearmed and repaired there, and leaves when it's
		/// time. True while it stays. One on the carrier goes down with it.
		/// </summary>
		private bool holdAllyOnGround()
		{
			if (!allyOnGround)
				return false;
			if (allyOnCarrier)
			{
				AircraftCarrier c = StrikeMission.missionCarrier;
				if (c == null)
				{
					if (isReceiver())
						return true; // the game that flies it says so
					wentDownWithCarrier = true;
					hit(damage, Interaction.Cause.destroyedByWeapon);
					return true;
				}
				x = c.x;
				y = c.y;
			}
			if (isReceiver())
				return true; // it leaves when its own game says (takeSquadState)
			if (allyServiceTicks > 0)
			{
				if (--allyServiceTicks == 0)
				{
					rearm();
					restoreDamage(0);
					allyUnarmed = allyWithdrawn = allySaidNoMissiles = false;
					allyErrand = AllyErrand.none;
					StrikeMission.sayForAlly(this, allyAwaitsOrder ? SquadLink.News.rearmed : SquadLink.News.rearmedLeaving);
				}
				return true;
			}
			if (allyAwaitsOrder)
				return true;
			if (allyLaunchWait > 0)
			{
				allyLaunchWait--;
				return true;
			}
			leaveGround();
			return false;
		}

		/// <summary>An ally starts its engine and goes: off the carrier's catapult, straight up, or down the runway.</summary>
		private void leaveGround()
		{
			allyOnGround = false;
			firstMove = false;
			loopsSilenced = false;
			playSound(engine, true, true);
			if (isAlliedChopper)
			{
				isOnRunway = false;
				isLandingGearRetracted = true;
				z = 10f;
				allyLastZ = z;
				return;
			}
			if (!allyOnCarrier)
				return; // from here it rolls down the runway by itself (followSquadOrders)
						// The catapult, as for the player's jet.
			startAtHeight(1000f);
			allyLastZ = z;
			lastRealisticZ = Single.NaN;
			playSound(enginesLaunch, true, false);
		}

		/// <summary>Says once when an ally has fired its last missile, and once when it has nothing left at all.</summary>
		private void watchAmmunition()
		{
			if (allyUnarmed || weapon.ammunitionFor(WeaponTypes.missile) > 0)
				return;
			if (weapon.ammunitionFor(WeaponTypes.guns) > 0)
			{
				if (!allySaidNoMissiles)
				{
					allySaidNoMissiles = true;
					StrikeMission.sayForAlly(this, SquadLink.News.outOfMissiles);
				}
				return;
			}
			allyUnarmed = true;
			gunFireCount = 0;
			allyWithdrawn = true;
			if (allyErrand == AllyErrand.none)
				StrikeMission.sayForAlly(this, SquadLink.News.outOfAmmunition);
		}

		/// <summary>
		/// True if a shot now has a chance: an ally can't fire all the time as enemies do, because it has only what its jet carries.
		/// </summary>
		private bool allyShotCounts()
		{
			if (!weapon.isValidLock())
				return false;
			if (weapon.weaponIndex != WeaponTypes.missile && weapon.weaponIndex != WeaponTypes.guns)
				return true;
			Projector t = weapon.getLockedTarget();
			return weapon.inFiringRange() && Degrees.getDistanceBetween(x, y, t.x, t.y) <= 6f
				&& Degrees.getDifference(direction, Degrees.GetDegreesBetween(x, y, t.x, t.y)) <= (weapon.weaponIndex == WeaponTypes.missile ? 5 : 10);
		}
	}
}
