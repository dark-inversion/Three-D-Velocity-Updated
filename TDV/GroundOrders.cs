/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*
* Added Dec 30 2026 (forum request): what allied SAM batteries, guard towers, tanks and battleships in strike missions do.
*/
using System;
using System.Collections.Generic;

namespace TDV
{
	/// <summary>
	/// What an allied ground unit or ship does: whom it fires at and where it drives. They follow what the mission file
	/// says and take no squad orders. Kept free of game state so the tests can check it; AllyGround.cs does what this decides.
	/// </summary>
	public static class GroundOrders
	{
		public enum Order
		{
			/// <summary>Stay put.</summary>
			hold,
			/// <summary>Drive round a square from where it started.</summary>
			patrol,
			/// <summary>Circle the carrier, and go after ships and ground units that come near it.</summary>
			guard,
			/// <summary>Go after the nearest SAM battery, guard tower, radar station or tank.</summary>
			seekGround,
			/// <summary>Go after the nearest battleship.</summary>
			seekSurface,
			/// <summary>Go after the nearest of all of those.</summary>
			seekAll
		}

		/// <summary>A guard goes after enemies this close to what it guards.</summary>
		public const float GuardMiles = 10f;
		/// <summary>A guard circles this far from what it guards.</summary>
		public const float GuardCircleMiles = 1f;
		/// <summary>It drives up to this much of its guns' reach from an enemy, then stops and fires.</summary>
		public const float CloseEnough = 0.8f;
		/// <summary>How close counts as having reached a corner of its square.</summary>
		public const float CornerMiles = 0.2f;

		public struct Situation
		{
			public Order order;
			/// <summary>False for a tank, whose shells can't reach aircraft.</summary>
			public bool firesAtAircraft;
			/// <summary>True for a tank or ship: enemies on the ground or at sea come before aircraft.</summary>
			public bool surfaceFirst;
			/// <summary>How far its weapon reaches, in miles.</summary>
			public float reach;
			public float x, y;
			/// <summary>Where it started, or for a guard, the middle of what it guards.</summary>
			public float homeX, homeY;
			public float patrolMiles;
			/// <summary>The corner of its square it is heading for.</summary>
			public int leg;
			/// <summary>The enemy it was firing at last tick, or null.</summary>
			public String attacking;
		}

		public struct Step
		{
			/// <summary>The enemy to fire at, or null.</summary>
			public String attack;
			/// <summary>True to drive to (toX, toY), false to stay where it is.</summary>
			public bool moves;
			public float toX, toY;
			public int leg;
		}

		/// <summary>The order the mission file gives.</summary>
		public static Order orderFor(StrikeMissionSpec.Placement p)
		{
			switch (p.seeks)
			{
				case StrikeMissionSpec.AllyGoal.ground: return Order.seekGround;
				case StrikeMissionSpec.AllyGoal.surface: return Order.seekSurface;
				case StrikeMissionSpec.AllyGoal.all: return Order.seekAll;
			}
			return p.guards ? Order.guard : p.patrol > 0f ? Order.patrol : Order.hold;
		}

		public static Step decide(Situation s, IList<SquadOrders.Contact> enemies)
		{
			Step r = new Step { leg = s.leg & 3 };
			bool inReach(SquadOrders.Contact c) => miles(c.x, c.y, s.x, s.y) <= s.reach;
			if (s.surfaceFirst)
				r.attack = nearest(s, enemies, c => c.sort != SquadOrders.Sort.air && inReach(c));
			if (r.attack == null)
				r.attack = nearest(s, enemies, c => (s.firesAtAircraft || c.sort != SquadOrders.Sort.air) && inReach(c));

			String after = null; // the enemy it drives to
			switch (s.order)
			{
				case Order.hold:
					return r;
				case Order.guard:
					after = nearest(s, enemies, c => c.sort != SquadOrders.Sort.air && miles(c.x, c.y, s.homeX, s.homeY) <= GuardMiles);
					break;
				case Order.seekGround:
					after = nearest(s, enemies, c => c.sort == SquadOrders.Sort.ground);
					break;
				case Order.seekSurface:
					after = nearest(s, enemies, c => c.sort == SquadOrders.Sort.surface);
					break;
				case Order.seekAll:
					after = nearest(s, enemies, c => c.sort != SquadOrders.Sort.air);
					break;
			}
			if (after != null)
			{
				foreach (SquadOrders.Contact c in enemies)
					if (c.id == after)
					{
						r.moves = miles(c.x, c.y, s.x, s.y) > s.reach * CloseEnough;
						r.toX = c.x;
						r.toY = c.y;
					}
				return r;
			}
			if (s.order != Order.patrol && s.order != Order.guard)
				return r; // nothing left to look for: it stays there
			float size = s.order == Order.guard ? GuardCircleMiles * 2f : s.patrolMiles;
			float fromX = s.order == Order.guard ? s.homeX - GuardCircleMiles : s.homeX, fromY = s.order == Order.guard ? s.homeY - GuardCircleMiles : s.homeY;
			StrikeOrders.patrolCorner(fromX, fromY, size, r.leg, out r.toX, out r.toY);
			if (miles(s.x, s.y, r.toX, r.toY) <= CornerMiles)
			{
				r.leg = (r.leg + 1) & 3;
				StrikeOrders.patrolCorner(fromX, fromY, size, r.leg, out r.toX, out r.toY);
			}
			r.moves = true;
			return r;
		}

		/// <summary>The enemy it was already firing at if that one counts, or else the nearest that does.</summary>
		private static String nearest(Situation s, IList<SquadOrders.Contact> enemies, Predicate<SquadOrders.Contact> counts)
		{
			String best = null;
			float least = Single.MaxValue;
			foreach (SquadOrders.Contact c in enemies)
			{
				if (!counts(c))
					continue;
				if (c.id == s.attacking)
					return c.id;
				float d = miles(c.x, c.y, s.x, s.y);
				if (d < least)
				{
					least = d;
					best = c.id;
				}
			}
			return best;
		}

		/// <summary>The ground units and ships in the mission status, such as "2 allied tanks and 1 allied battleship are fighting on."</summary>
		public static String statusText(IDictionary<StrikeMissionSpec.Kind, int> left)
		{
			List<String> parts = new List<String>();
			int n = 0;
			foreach (KeyValuePair<StrikeMissionSpec.Kind, int> k in left)
				if (k.Value > 0)
				{
					n += k.Value;
					parts.Add(k.Value + " " + StrikeMissionSpec.kindName(k.Key, k.Value != 1));
				}
			return n == 0 ? "You have no allied ground units or ships left." : StrikeMissionSpec.joined(parts) + (n == 1 ? " is" : " are") + " fighting on.";
		}

		/// <summary>Said when one is destroyed.</summary>
		public static String lostText(String name, int left)
		{
			return name + " is destroyed. " + (left == 0 ? "It was the last of your ground units and ships." : left + " of your ground units and ships left.");
		}

		private static float miles(float x1, float y1, float x2, float y2)
		{
			float dx = x2 - x1, dy = y2 - y1;
			return (float)Math.Sqrt(dx * dx + dy * dy);
		}
	}
}
