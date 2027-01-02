/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*
* Added Dec 29 2026 (forum request): what allied fighters in strike missions do with their orders.
* Changes (Dec 30 2026, forum request): out of ammunition they leave enemies alone; how they come in to the carrier.
*/
using System;
using System.Collections.Generic;

namespace TDV
{
	/// <summary>
	/// What an allied fighter does with its orders: whom it attacks, whom it follows and where it circles. Kept free of
	/// game state so the tests can check it; AircraftAlly flies what this decides.
	/// </summary>
	public static class SquadOrders
	{
		/// <summary>The orders an allied fighter can have.</summary>
		public enum Order
		{
			/// <summary>Fly round a point.</summary>
			patrol,
			/// <summary>Follow the squad leader or another ally, and only fight back.</summary>
			formUp,
			/// <summary>Attack one enemy until it's destroyed.</summary>
			kill,
			/// <summary>Look for SAM batteries, guard towers, radar stations and tanks.</summary>
			seekGround,
			/// <summary>Look for battleships.</summary>
			seekSurface,
			/// <summary>Look for every enemy.</summary>
			seekAll
		}

		/// <summary>The sorts of enemy an ally can be told to look for.</summary>
		public enum Sort
		{
			air,
			ground,
			surface
		}

		/// <summary>Allies attack enemies this close to them, unless they're forming up.</summary>
		public const float EngageMiles = 15f;
		/// <summary>An ally that left formation to defend itself gives up this far from whom it follows.</summary>
		public const float DefendMiles = 15f;
		/// <summary>An ally on its way back to formation doesn't leave it again until it's this close.</summary>
		public const float RejoinedMiles = 3f;
		/// <summary>How far round a point allies fly when nobody chose a distance.</summary>
		public const float DefaultPatrolMiles = StrikeMissionSpec.DefaultAllyPatrolMiles;

		/// <summary>An enemy as an ally sees it.</summary>
		public struct Contact
		{
			public String id;
			public Sort sort;
			public float x, y;
			/// <summary>True if this enemy has locked on to the ally asking.</summary>
			public bool lockedOnMe;
		}

		/// <summary>What the ally knows this tick. Positions in miles.</summary>
		public struct Situation
		{
			public Order order;
			public float x, y;
			/// <summary>The middle of its patrol, or where it follows somebody to.</summary>
			public float centerX, centerY;
			public float radius;
			/// <summary>Forming up: true if whom it follows is flying, false if they are on the ground.</summary>
			public bool leaderFlying;
			/// <summary>The enemy it was attacking last tick, or null.</summary>
			public String attacking;
			/// <summary>Kill order: the enemy to destroy.</summary>
			public String victim;
			/// <summary>It has nothing left to fire, so it attacks nobody.</summary>
			public bool unarmed;
			/// <summary>It was going back to formation last tick, and doesn't turn on anybody until it gets there.</summary>
			public bool returning;
		}

		/// <summary>What the ally does this tick.</summary>
		public struct Step
		{
			/// <summary>The enemy to attack, or null.</summary>
			public String attack;
			/// <summary>With nobody to attack: true to fly in formation, false to fly round the center.</summary>
			public bool follow;
			public bool returning;
			/// <summary>Looking for targets, but there are none left of that sort anywhere.</summary>
			public bool nothingLeft;
		}

		/// <summary>True if an order to look for targets is after this sort.</summary>
		public static bool seeks(Order o, Sort s)
		{
			return o == Order.seekAll || (o == Order.seekGround && s == Sort.ground) || (o == Order.seekSurface && s == Sort.surface);
		}

		/// <summary>The sort of target an enemy is, for "seek ground targets" and "seek surface targets".</summary>
		public static Sort sortOf(StrikeMissionSpec.Kind k)
		{
			switch (k)
			{
				case StrikeMissionSpec.Kind.chopper:
				case StrikeMissionSpec.Kind.fighter:
				case StrikeMissionSpec.Kind.bomber:
					return Sort.air;
				case StrikeMissionSpec.Kind.battleship:
				case StrikeMissionSpec.Kind.enemycarrier:
					return Sort.surface;
				default:
					return Sort.ground;
			}
		}

		/// <summary>The order an ally starts a mission with.</summary>
		public static Order orderFor(StrikeMissionSpec.AllyGoal g)
		{
			switch (g)
			{
				case StrikeMissionSpec.AllyGoal.ground: return Order.seekGround;
				case StrikeMissionSpec.AllyGoal.surface: return Order.seekSurface;
				case StrikeMissionSpec.AllyGoal.all: return Order.seekAll;
				default: return Order.patrol;
			}
		}

		public static Step decide(Situation s, IList<Contact> enemies)
		{
			Step r = new Step();
			if (s.unarmed)
			{
				r.follow = s.order == Order.formUp && s.leaderFlying;
				return r;
			}
			switch (s.order)
			{
				case Order.kill:
					foreach (Contact c in enemies)
						if (c.id == s.victim)
							r.attack = c.id;
					return r;

				case Order.formUp:
					if (!s.leaderFlying)
					{
						// They landed: stay up and look after the place until they take off again.
						r.attack = pick(s, enemies, c => miles(c.x, c.y, s.x, s.y) <= EngageMiles
							&& miles(c.x, c.y, s.centerX, s.centerY) <= EngageMiles + s.radius);
						return r;
					}
					r.follow = true;
					float away = miles(s.x, s.y, s.centerX, s.centerY);
					r.returning = s.returning && away > RejoinedMiles;
					if (r.returning)
						return r;
					if (away > DefendMiles)
					{
						r.returning = s.attacking != null; // chased too far: back to formation, and no more fights on the way
						return r;
					}
					// Whoever it is fighting stays its target until it's gone, even if it has shaken off their lock.
					foreach (Contact c in enemies)
						if (c.id == s.attacking && miles(c.x, c.y, s.x, s.y) <= DefendMiles)
							r.attack = c.id;
					if (r.attack == null)
						r.attack = pick(s, enemies, c => c.lockedOnMe && miles(c.x, c.y, s.x, s.y) <= DefendMiles);
					return r;

				case Order.patrol:
					// Not beyond 15 miles of the patrol either, or an enemy running away would draw it off for good.
					r.attack = pick(s, enemies, c => miles(c.x, c.y, s.x, s.y) <= EngageMiles
						&& miles(c.x, c.y, s.centerX, s.centerY) <= EngageMiles + s.radius);
					return r;

				default:
					{
						bool any = false;
						foreach (Contact c in enemies)
							any |= seeks(s.order, c.sort);
						r.nothingLeft = !any;
						// What it's looking for comes first; then anything close; then what it's looking for, however far.
						r.attack = pick(s, enemies, c => seeks(s.order, c.sort) && miles(c.x, c.y, s.x, s.y) <= EngageMiles)
							?? pick(s, enemies, c => miles(c.x, c.y, s.x, s.y) <= EngageMiles)
							?? pick(s, enemies, c => seeks(s.order, c.sort));
						return r;
					}
			}
		}

		/// <summary>The enemy it was already attacking if that one still counts, or else the nearest that does.</summary>
		private static String pick(Situation s, IList<Contact> enemies, Predicate<Contact> counts)
		{
			String best = null;
			float nearest = Single.MaxValue;
			foreach (Contact c in enemies)
			{
				if (!counts(c))
					continue;
				if (c.id == s.attacking)
					return c.id;
				float d = miles(c.x, c.y, s.x, s.y);
				if (d < nearest)
				{
					nearest = d;
					best = c.id;
				}
			}
			return best;
		}

		/// <summary>How an ally flies to the carrier to land on it.</summary>
		public struct Approach
		{
			/// <summary>It's down: over the deck and low enough.</summary>
			public bool touchdown;
			/// <summary>It missed the deck, and flies straight on to come round again.</summary>
			public bool goAround;
			public float height, speed;
		}

		/// <summary>An ally this close to the carrier, and no higher than TouchdownFeet, is on its deck.</summary>
		public const float TouchdownMiles = 0.75f;
		public const float TouchdownFeet = 2200f;
		/// <summary>An ally that missed the deck flies on until it's this far away.</summary>
		public const float GoAroundMiles = 5f;

		/// <summary>
		/// Comes in to the carrier: fast and at its own height while far away, then slower and down a slope to its deck.
		/// </summary>
		/// <param name="miles">How far away the carrier is.</param>
		/// <param name="offCourse">How far the carrier is from where the ally's nose points, in degrees.</param>
		/// <param name="height">How high the ally is, and <paramref name="cruise"/> how high it likes to fly, in feet.</param>
		/// <param name="goingAround">What this said last time.</param>
		/// <param name="slowest">The slowest it may fly, in mph.</param>
		public static Approach approach(float miles, int offCourse, float height, float cruise, bool goingAround, float slowest)
		{
			Approach a = new Approach();
			if (miles <= TouchdownMiles && height <= TouchdownFeet)
			{
				a.touchdown = true;
				return a;
			}
			// Too close to turn onto, or right over it but too high.
			a.goAround = goingAround ? miles < GoAroundMiles : miles <= TouchdownMiles || (miles < 3f && offCourse > 45);
			a.height = a.goAround ? 1500f : Math.Clamp((miles - 3f) * 1000f, 1500f, Math.Max(cruise, 1500f));
			a.speed = !a.goAround && miles > 20f ? Single.MaxValue : Math.Max(slowest, a.goAround || miles > 5f ? 450f : 350f);
			return a;
		}

		/// <summary>How an ally flies to its place in the formation.</summary>
		public struct Station
		{
			public int course;
			public float speed;
			/// <summary>How far it is from its place, in miles.</summary>
			public float away;
		}

		/// <summary>
		/// Where an ally flies to keep its place: number 0 goes right of and behind the leader, 1 left, 2 further right and
		/// so on. Far away it cuts the corner toward where the leader will be; close, it flies the leader's course and
		/// speed and slides into place.
		/// </summary>
		/// <param name="slowest">The slowest it may fly, in mph, so it doesn't stall behind a slow leader.</param>
		/// <param name="fastest">The fastest it can fly, in mph.</param>
		public static Station keepStation(float x, float y, float leaderX, float leaderY, int leaderCourse, float leaderSpeed,
			int number, float slowest, float fastest)
		{
			int rank = number / 2 + 1;
			float side = (number % 2 == 0 ? 0.7f : -0.7f) * rank, behind = 0.5f * rank;
			double a = leaderCourse * Math.PI / 180.0;
			float fx = (float)Math.Sin(a), fy = (float)Math.Cos(a); // the leader's way
			float px = leaderX - fx * behind + fy * side, py = leaderY - fy * behind - fx * side;
			float dx = px - x, dy = py - y;
			Station r = new Station { away = (float)Math.Sqrt(dx * dx + dy * dy) };
			if (r.away > 3f)
			{
				float lead = Math.Min(r.away, r.away * leaderSpeed / Math.Max(fastest, 1f) * 0.7f);
				r.course = heading(dx + fx * lead, dy + fy * lead);
				r.speed = fastest;
				return r;
			}
			float ahead = dx * fx + dy * fy; // its place is this far in front of it
			float right = dx * fy - dy * fx; // and this far to its right
			r.course = ((int)Math.Round(leaderCourse + Math.Clamp(right * 25f, -40f, 40f)) % 360 + 360) % 360;
			r.speed = Math.Clamp(leaderSpeed + ahead * 200f, slowest, Math.Max(slowest, fastest));
			return r;
		}

		private static int heading(float dx, float dy)
		{
			return ((int)Math.Round(Math.Atan2(dx, dy) * 180.0 / Math.PI) % 360 + 360) % 360;
		}

		private static float miles(float x1, float y1, float x2, float y2)
		{
			float dx = x2 - x1, dy = y2 - y1;
			return (float)Math.Sqrt(dx * dx + dy * dy);
		}

		/// <summary>The allies given an order, as said aloud: "Allied Fighter 2 is", "Your 3 allies are" for all of them, or "3 allies are".</summary>
		/// <param name="name">The name of the first of them.</param>
		/// <param name="all">How many allies there are.</param>
		public static String alliesAre(int n, String name, int all)
		{
			return n == 1 ? (all == 1 ? "Your ally" : name) + " is" : (n == all ? "Your " : "") + n + " allies are";
		}

		/// <summary>The allies' part of the mission status: how many are flying, and how many wait on the ground.</summary>
		public static String statusText(int flying, int runway, int carrier)
		{
			if (flying + runway + carrier == 0)
				return "You have no allies left.";
			String s = "";
			void add(int n, String where)
			{
				if (n > 0)
					s += (s.Length > 0 ? " " : "") + n + (n == 1 ? " ally is " : " allies are ") + where + ".";
			}
			add(flying, "flying");
			add(runway, "on the runway");
			add(carrier, "on the carrier");
			return s;
		}
	}
}
