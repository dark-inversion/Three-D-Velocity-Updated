/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*
* Added Dec 30 2026 (forum request): allies in co-op strikes. What the pilots' games tell each other about the squad: the
* leader's orders, how each ally is doing, and what has happened to one.
*/
using System;
using System.Collections.Generic;
using System.Globalization;

namespace TDV
{
	/// <summary>
	/// The squad's messages in a co-op strike (cmd_strikeSquad), as text. Allies go by their place in the squad (from 1) and
	/// enemies by their number in the mission, which are the same in every game. Free of the game, so the tests can check it.
	/// </summary>
	public static class SquadLink
	{
		/// <summary>Allied ground units have numbers from here on, so they aren't taken for the squad's.</summary>
		public const int FirstGroundUnit = 101;

		/// <summary>Something that happened to an ally.</summary>
		public enum News : byte
		{
			landed = 1,
			rearmed,
			rearmedLeaving,
			outOfMissiles,
			outOfAmmunition,
			cantLand,
			cantLandFollows,
			wentDownWithCarrier,
			/// <summary>It was shot down or destroyed. Whoever tells the player adds who did it and how many are left.</summary>
			lost
		}

		/// <summary>What the player hears about it.</summary>
		/// <param name="leader">The squad leader's name, or null if that is the player.</param>
		/// <param name="carrier">True if there is a carrier to rearm on.</param>
		public static String newsText(News n, String ally, String leader, bool carrier)
		{
			switch (n)
			{
				case News.landed: return ally + " has landed on the carrier.";
				case News.rearmed: return ally + " is rearmed and repaired.";
				case News.rearmedLeaving: return ally + " is rearmed and repaired, and taking off again.";
				case News.outOfMissiles: return ally + " is out of missiles, and has only its guns left.";
				case News.outOfAmmunition:
					return ally + " is out of ammunition. It stays with " + (leader ?? "you") + " and out of fights"
						+ (!carrier ? "." : leader == null ? " until you send it to rearm." : " until it's sent to rearm.");
				case News.cantLand: return ally + " can't land, because the carrier is gone.";
				case News.cantLandFollows: return ally + " can't land, because the carrier is gone. It's following " + (leader ?? "you") + ".";
				case News.wentDownWithCarrier: return ally + " went down with the carrier.";
				default: return ally + " is down.";
			}
		}

		/// <summary>What the squad leader can tell allies to do.</summary>
		public enum Command
		{
			takeOff,
			formUp,
			kill,
			patrol,
			sweep,
			rearm,
			land
		}

		/// <summary>An order from the squad leader.</summary>
		public sealed class Order
		{
			public Command command;
			/// <summary>The allies it is for, by their places in the squad.</summary>
			public List<int> allies = new List<int>();
			/// <summary>Form up: the ally to follow, or 0 for the squad leader.</summary>
			public int on;
			/// <summary>Kill order: the enemy's number.</summary>
			public int victim = -1;
			/// <summary>Patrol: the middle and how far around it, in miles.</summary>
			public float x, y, radius;

			public override String ToString()
			{
				return String.Join(";", (int)command, String.Join(",", allies), on, victim, text(x), text(y), text(radius));
			}

			/// <summary>Reads what ToString wrote, or null if it's anything else.</summary>
			public static Order parse(String s)
			{
				String[] f = (s ?? "").Split(';');
				Order o = new Order();
				if (f.Length != 7 || !number(f[0], out int command) || !Enum.IsDefined(typeof(Command), command)
					|| !number(f[2], out o.on) || !number(f[3], out o.victim)
					|| !number(f[4], out o.x) || !number(f[5], out o.y) || !number(f[6], out o.radius))
					return null;
				o.command = (Command)command;
				foreach (String a in f[1].Split(','))
				{
					if (!number(a, out int ally) || ally < 1 || o.allies.Contains(ally))
						return null;
					o.allies.Add(ally);
				}
				return o;
			}
		}

		/// <summary>How an ally is doing: enough for another game to say it, and to fly the ally on from there.</summary>
		public sealed class State
		{
			[Flags]
			public enum Flag
			{
				none = 0,
				onGround = 1,
				onCarrier = 2,
				awaitsOrder = 4,
				servicing = 8,
				unarmed = 16,
				withdrawn = 32,
				saidNoMissiles = 64,
				followsLeader = 128,
				idle = 256
			}

			public int ally;
			public Flag flags;
			/// <summary>Aircraft.AllyErrand.</summary>
			public int errand;
			public SquadOrders.Order order, orderBeforeKill;
			/// <summary>The ally it follows, or 0.</summary>
			public int follows;
			/// <summary>The enemies it was told to destroy and is attacking now, or -1.</summary>
			public int victim = -1, attacking = -1;
			public float x, y, radius;
			public int missiles, guns;

			public bool has(Flag f)
			{
				return (flags & f) == f;
			}

			public override String ToString()
			{
				return String.Join(",", ally, (int)flags, errand, (int)order, (int)orderBeforeKill, follows, victim, attacking,
					text(x), text(y), text(radius), missiles, guns);
			}

			/// <summary>What the player can notice straight away: everything but how much ammunition is left and where it flies.</summary>
			public String gist
			{
				get { return String.Join(",", ally, (int)flags, errand, (int)order, follows, victim, attacking); }
			}

			public static State parse(String s)
			{
				String[] f = (s ?? "").Split(',');
				State a = new State();
				if (f.Length != 13 || !number(f[0], out a.ally) || a.ally < 1 || !number(f[1], out int flags) || !number(f[2], out a.errand)
					|| a.errand < 0 || a.errand > 2 || !number(f[3], out int order) || !Enum.IsDefined(typeof(SquadOrders.Order), order)
					|| !number(f[4], out int before) || !Enum.IsDefined(typeof(SquadOrders.Order), before)
					|| !number(f[5], out a.follows) || !number(f[6], out a.victim) || !number(f[7], out a.attacking)
					|| !number(f[8], out a.x) || !number(f[9], out a.y) || !number(f[10], out a.radius)
					|| !number(f[11], out a.missiles) || !number(f[12], out a.guns))
					return null;
				a.flags = (Flag)flags;
				a.order = (SquadOrders.Order)order;
				a.orderBeforeKill = (SquadOrders.Order)before;
				return a;
			}
		}

		/// <summary>The whole squad's states as one message.</summary>
		public static String statesText(List<State> states)
		{
			return String.Join(";", states);
		}

		/// <summary>Reads what statesText wrote, leaving out any that make no sense.</summary>
		public static List<State> parseStates(String s)
		{
			List<State> list = new List<State>();
			foreach (String one in (s ?? "").Split(';'))
			{
				State a = State.parse(one);
				if (a != null)
					list.Add(a);
			}
			return list;
		}

		private static String text(float v)
		{
			return v.ToString("0.###", CultureInfo.InvariantCulture);
		}

		private static bool number(String s, out int n)
		{
			return Int32.TryParse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out n);
		}

		private static bool number(String s, out float n)
		{
			return Single.TryParse(s, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out n) && Single.IsFinite(n);
		}
	}
}
