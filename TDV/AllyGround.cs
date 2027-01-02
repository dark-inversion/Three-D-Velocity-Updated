/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*
* Added Dec 30 2026 (forum request): SAM batteries, guard towers, tanks and battleships on the player's side in
* strike missions. GroundOrders decides what they do.
* Changes (Dec 30 2026, co-op allies): allied ground units have numbers, for co-op strikes.
* Changes (Jan 2 2027, player request): allied supply trucks.
*/
using System;
using BPCSharedComponent.VectorCalculation;

namespace TDV
{
	public partial class MissionObjectBase
	{
		/// <summary>True for an ally in a strike mission. Set before anything else is, so making its name and weapons already knows.</summary>
		public readonly bool isAllied = StrikeMission.isCreatingAlly;

		/// <summary>
		/// How often, in percent per tick, an allied ground unit fires: about once every 5 seconds, since it never runs out.
		/// A battleship fires as often as the enemy's.
		/// </summary>
		public const int AllyFireChance = 2, AllyShipFireChance = 5;
		/// <summary>What allied ground units can take. Enemy ones have 100 points and nearly always go down with one hit.</summary>
		public const int AlliedUnitPoints = 300, AlliedShipPoints = 1000, AlliedTruckPoints = 600;

		/// <summary>An allied ground unit's number, the same in every pilot's game (SquadLink.FirstGroundUnit).</summary>
		public int groundNumber;

		private GroundOrders.Order groundOrder;
		private float groundHomeX, groundHomeY, groundPatrolMiles, groundSpeed;
		private int groundLeg;
		private GroundOrders.Step groundStep;

		/// <summary>True for an allied SAM battery, guard tower, tank or battleship.</summary>
		public bool isAlliedGround
		{
			get { return isAllied && !(this is Aircraft); }
		}

		/// <summary>How far, in miles, this ground unit or ship can lock on and fire.</summary>
		public float groundReach
		{
			get { return Math.Min(weapon.lockingRange.horizontalDistance, weapon.firingRange.horizontalDistance); }
		}

		/// <summary>Makes a new ground unit or ship an ally with this number and order. A guard's home is the carrier.</summary>
		public void startAsAlliedGround(int number, GroundOrders.Order order, float patrolMiles, float homeX, float homeY)
		{
			listNumber = number;
			groundOrder = order;
			groundPatrolMiles = patrolMiles;
			groundHomeX = homeX;
			groundHomeY = homeY;
			groundSpeed = speed;
			neutralizeSpeed(0f); // until it decides to move
			weapon.setInfiniteAmmunition(weapon.weaponIndex);
			maxProbability = this is BattleShip ? AllyShipFireChance : AllyFireChance;
			setDamagePoints(this is BattleShip ? AlliedShipPoints : this is Truck ? AlliedTruckPoints : AlliedUnitPoints);
		}

		/// <summary>Decides what an allied ground unit does this tick, and locks on to whom it fires at.</summary>
		private bool lockAsAlly()
		{
			bool moves = this is Tank || this is BattleShip;
			groundStep = GroundOrders.decide(new GroundOrders.Situation
			{
				order = groundOrder,
				firesAtAircraft = !(this is Tank),
				surfaceFirst = moves,
				reach = groundReach,
				x = x,
				y = y,
				homeX = groundHomeX,
				homeY = groundHomeY,
				patrolMiles = groundPatrolMiles,
				leg = groundLeg,
				attacking = weapon.lockIndex
			}, StrikeMission.enemyContacts(this));
			groundLeg = groundStep.leg;
			if (groundStep.attack == null)
			{
				if (!weapon.lockIndex.Equals("-"))
					weapon.clearLock();
			}
			else if (weapon.lockIndex != groundStep.attack)
				weapon.lockIndex = groundStep.attack;
			return weapon.isValidLock();
		}

		private void driveAsAlly()
		{
			float want = groundStep.moves ? groundSpeed : 0f;
			if (speed != want)
				neutralizeSpeed(want);
			if (groundStep.moves)
				direction = Degrees.GetDegreesBetween(x, y, groundStep.toX, groundStep.toY);
		}

		/// <summary>
		/// True for a shot from one ground unit or ship at another, which only happens when one of them is an ally. Shells
		/// fired at jets last only as long as their sound: a tank's gets a tenth of a mile. One like this flies until it gets there.
		/// </summary>
		public static bool isGroundDuel(Projector launcher, Projector target)
		{
			return launcher is MissionObjectBase a && target is MissionObjectBase b && !(a is Aircraft) && !(b is Aircraft)
				&& (a.isAlliedGround || b.isAlliedGround);
		}
	}
}
