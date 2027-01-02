/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*
* Added Dec 29 2026 (forum request): the player's side in a strike mission: allied fighters, whom enemies go
* for now that there is more than the player to choose from, and the squad's orders. Co-op strikes: StrikeShared.cs.
* Changes (Dec 30 2026, forum request): allies can start on the runway or the carrier (AircraftAllyLanding.cs); allied choppers;
* allied ground units and ships, which fight on their own (AllyGround.cs).
* Changes (Dec 30 2026, co-op allies): in co-op strikes with allies, enemies go for every pilot.
* Changes (Jan 2 2027, player request): allied supply trucks.
*/
using System;
using System.Collections.Generic;
using BPCSharedComponent.VectorCalculation;

namespace TDV
{
	public static partial class StrikeMission
	{
		private static List<Aircraft> allies = new List<Aircraft>(); // in number order; ones shot down are taken out
		private static int nextAlly; // each ally's place in the squad
		private static int nextAllyFighter, nextAllyChopper; // the numbers in their names
		private static int nextGroundUnit; // each allied ground unit's place among them
		private static int destroyedByAllies;

		/// <summary>True while an allied fighter is being made on this thread, so it knows its side from the start (Aircraft.isAllied).</summary>
		[ThreadStatic] private static bool creatingAlly;
		public static bool isCreatingAlly
		{
			get { return creatingAlly; }
		}

		/// <summary>True if any allied fighters are still flying.</summary>
		public static bool hasAllies
		{
			get
			{
				lock (sync)
					return allies.Count > 0;
			}
		}

		// Allied ground units and ships (Dec 30 2026). They fight on their own, so the squad doesn't know them.
		private static Dictionary<MissionObjectBase, StrikeMissionSpec.Kind> groundAllies = newGroundAllies();
		private static readonly Dictionary<StrikeMissionSpec.Kind, int> groundNumbers = new Dictionary<StrikeMissionSpec.Kind, int>();

		private static Dictionary<MissionObjectBase, StrikeMissionSpec.Kind> newGroundAllies()
		{
			return new Dictionary<MissionObjectBase, StrikeMissionSpec.Kind>(ReferenceEqualityComparer.Instance);
		}

		/// <summary>True if any allies are left, in the air, on the ground or at sea.</summary>
		public static bool hasAlliedUnits
		{
			get
			{
				lock (sync)
					return allies.Count > 0 || groundAllies.Count > 0;
			}
		}

		/// <summary>The allied ground units and ships still in the mission.</summary>
		public static List<MissionObjectBase> livingGroundAllies()
		{
			lock (sync)
				return new List<MissionObjectBase>(groundAllies.Keys);
		}

		private static MissionObjectBase createAlliedGround(StrikeMissionSpec.Placement p, float x, float y)
		{
			MissionObjectBase m;
			creatingAlly = true;
			try
			{
				switch (p.kind)
				{
					case StrikeMissionSpec.Kind.allysam: m = new SAM(x, y); break;
					case StrikeMissionSpec.Kind.allytower: m = new GuardTower(x, y); break;
					case StrikeMissionSpec.Kind.allytruck: m = new Truck(x, y, null); break;
					case StrikeMissionSpec.Kind.allytank: m = new Tank(x, y, new Instructions()); break;
					default: m = new BattleShip(x, y, new Instructions()); break;
				}
			}
			finally
			{
				creatingAlly = false;
			}
			int number = groundNumbers[p.kind] = (groundNumbers.TryGetValue(p.kind, out int n) ? n : 0) + 1;
			bool guards = p.guards && carrier != null;
			m.groundNumber = SquadLink.FirstGroundUnit + nextGroundUnit++;
			m.startAsAlliedGround(number, GroundOrders.orderFor(p), p.patrol, guards ? carrier.x : x, guards ? carrier.y : y);
			if (m is Truck t)
				sendTruck(t, p);
			return m;
		}

		private static void addAlliedGround(MissionObjectBase m, StrikeMissionSpec.Kind kind)
		{
			lock (sync)
			{
				groundAllies[m] = kind;
				allyNames[m.groundNumber] = Common.spokenNameOf(m);
			}
		}

		/// <summary>The nearest allied ground unit this enemy ground unit's weapon reaches, or null. Enemy aircraft don't go for them.</summary>
		private static MissionObjectBase groundTargetOf(MissionObjectBase enemy, out float away)
		{
			away = Single.MaxValue;
			if (enemy is Aircraft)
				return null;
			MissionObjectBase best = null;
			float reach = enemy.groundReach;
			foreach (MissionObjectBase m in livingGroundAllies())
			{
				if (m.damage <= 0 || m.isRequestedTerminated)
					continue;
				float d = Degrees.getDistanceBetween(enemy.x, enemy.y, m.x, m.y);
				if (d <= reach && d < away)
				{
					away = d;
					best = m;
				}
			}
			return best;
		}

		/// <summary>True if this enemy stays locked on to what it has: a jet in the air, or a ground unit its weapon reaches.</summary>
		public static bool keepsTarget(MissionObjectBase enemy, Projector held)
		{
			if (!isOurs(held))
				return false;
			if (held is MissionObjectBase m && m.isAlliedGround)
				return Degrees.getDistanceBetween(enemy.x, enemy.y, held.x, held.y) <= enemy.groundReach;
			// Still chosen on the ground only if there's nobody else.
			if (held.isLanded())
				return ReferenceEquals(opponentOf(enemy), held);
			// A tank's shells can't reach a jet, so it turns to a ground unit when there is one.
			return !(enemy is Tank && groundTargetOf(enemy, out _) != null);
		}

		/// <summary>The allied fighters still flying, in number order.</summary>
		public static List<Aircraft> livingAllies()
		{
			lock (sync)
				return new List<Aircraft>(allies);
		}

		private static void resetAllies()
		{
			lock (sync)
			{
				allies = new List<Aircraft>();
				groundAllies = newGroundAllies();
			}
			groundNumbers.Clear();
			nextAlly = nextAllyFighter = nextAllyChopper = nextGroundUnit = 0;
			destroyedByAllies = 0;
		}

		/// <summary>Makes one allied fighter or chopper. It joins the squad once it is in the game (addAlly).</summary>
		private static Aircraft createAlly(StrikeMissionSpec.Placement p, float x, float y)
		{
			Aircraft a;
			creatingAlly = true;
			try
			{
				a = p.kind == StrikeMissionSpec.Kind.allychopper ? new Chopper(x, y, "alc" + ++nextAllyChopper)
					: new Aircraft(0, 1500, "al" + ++nextAllyFighter, true, new Track(Options.currentTrack));
			}
			finally
			{
				creatingAlly = false;
			}
			nextAlly++;
			a.flyJet(p.jet);
			if (p.landed != StrikeMissionSpec.AllyStart.air)
			{
				a.startLanded(nextAlly, p.landed == StrikeMissionSpec.AllyStart.carrier);
				return a;
			}
			a.x = x;
			a.y = y;
			a.startAtHeight(a.allyStartFeet);
			a.startAsAlly(nextAlly, SquadOrders.orderFor(p.seeks), p.patrol > 0f ? p.patrol : StrikeMissionSpec.DefaultAllyPatrolMiles);
			return a;
		}

		private static void addAlly(Aircraft a)
		{
			lock (sync)
			{
				allies.Add(a);
				allies.Sort((p, q) => p.squadNumber.CompareTo(q.squadNumber));
				allyNames[a.squadNumber] = Common.spokenNameOf(a);
			}
		}

		/// <summary>True for the player's side: the player and the allies, and in a co-op strike with allies the other pilots.</summary>
		public static bool isOurs(Projector p)
		{
			return p != null && (ReferenceEquals(p, Mission.player) || isAlly(p) || (isShared && isOtherPilot(p)));
		}

		private static bool isAlly(Projector p)
		{
			return p is MissionObjectBase m && m.isAllied;
		}

		/// <summary>
		/// True if this launcher's shots pass by p because both are on the player's side and the mission doesn't have friendly
		/// fire. In a mission with allied ground units, enemy ground units' shots pass by each other too: they stand in the way
		/// of shots along the ground, which only ever went up at jets before.
		/// </summary>
		public static bool shotsPassBy(Projector launcher, Projector p)
		{
			// An enemy carrier's ships fire at pilots among the fighters it has just launched.
			if (current != null && Options.isStrikeMission && current.hasEnemyCarrier && launcher is BattleShip ship && !ship.isAllied && !isOurs(p) && isMissionEnemy(p))
				return true;
			if (current == null || !Options.isStrikeMission || (isOnline && !isShared))
				return false;
			if (current.alliedGroundCount > 0 && launcher is MissionObjectBase && !(launcher is Aircraft) && !isOurs(launcher) && !isOurs(p))
				return true;
			return !current.friendlyFire && (isAlly(p) || isAlly(launcher)) && isOurs(launcher) && isOurs(p);
		}

		/// <summary>
		/// Whom this enemy goes for: the player, or with allies flying, whoever of the player's side is nearest. One it has
		/// locked on to stays its target. A pilot on the ground is only chosen when nobody else is in reach. Enemy ground units
		/// also go for allied ground units their weapon reaches.
		/// </summary>
		public static Projector opponentOf(MissionObjectBase enemy)
		{
			Projector player = Mission.player;
			// In a co-op strike with allies its enemy aircraft are flown by one game, and go for every pilot.
			bool everyPilot = isShared && enemy is Aircraft;
			List<Aircraft> side;
			lock (sync)
			{
				if (!everyPilot && allies.Count == 0 && (groundAllies.Count == 0 || enemy is Aircraft))
					return player;
				side = new List<Aircraft>(allies);
			}
			if (everyPilot)
				side.AddRange(otherPilots());
			if (enemy.weapon != null && enemy.weapon.isValidLock())
			{
				Projector held = enemy.weapon.getLockedTarget();
				if (held != null && isOurs(held) && !held.isLanded())
					return held;
			}
			// An aircraft in a group goes for the one its group has it deal with.
			Projector picked = (enemy as Aircraft)?.groupTarget;
			if (picked != null && isOurs(picked) && picked.damage > 0 && !picked.isRequestedTerminated && !picked.isLanded())
				return picked;
			Projector best = groundTargetOf(enemy, out float nearest);
			if (best != null && enemy is Tank)
				return best;
			if (player != null && !player.isLanded() && player.damage > 0)
			{
				best = player;
				nearest = Degrees.getDistanceBetween(enemy.x, enemy.y, player.x, player.y);
			}
			foreach (Aircraft a in side)
			{
				if (a.damage <= 0 || a.isRequestedTerminated || a.isLanded())
					continue;
				float d = Degrees.getDistanceBetween(enemy.x, enemy.y, a.x, a.y);
				if (d < nearest)
				{
					nearest = d;
					best = a;
				}
			}
			if (best == null && everyPilot && (player == null || player.damage <= 0))
				best = side.Find(a => isOtherPilot(a)); // the player is down, so another pilot, even one on the ground
			return best ?? player;
		}

		/// <summary>The mission's enemies now, as an ally sees them. Allies leave don't kill targets alone, so those aren't among them.</summary>
		public static List<SquadOrders.Contact> enemyContacts(Projector ally)
		{
			List<SquadOrders.Contact> list = new List<SquadOrders.Contact>();
			lock (sync)
				foreach (KeyValuePair<String, Live> e in enemies)
				{
					Projector o = e.Value.obj;
					if (o.damage <= 0 || o.isRequestedTerminated || o.isTerminated || e.Value.mark == StrikeMissionSpec.Mark.dontKill)
						continue;
					list.Add(new SquadOrders.Contact
					{
						id = e.Key,
						sort = SquadOrders.sortOf(e.Value.kind),
						x = o.x,
						y = o.y,
						lockedOnMe = (o as MissionObjectBase)?.weapon?.lockIndex == ally.id
					});
				}
			return list;
		}

		/// <summary>The enemies allies can be sent after now, nearest to this point first.</summary>
		public static List<Projector> enemiesNearestFirst(float x, float y)
		{
			List<Projector> list = new List<Projector>();
			lock (sync)
				foreach (Live l in enemies.Values)
					if (l.obj.damage > 0 && !l.obj.isRequestedTerminated && l.mark != StrikeMissionSpec.Mark.dontKill)
						list.Add(l.obj);
			// Measured once each, because the enemies move while the list is sorted.
			Dictionary<Projector, float> away = new Dictionary<Projector, float>(ReferenceEqualityComparer.Instance);
			foreach (Projector p in list)
				away[p] = Degrees.getDistanceBetween(x, y, p.x, p.y);
			list.Sort((a, b) => away[a].CompareTo(away[b]));
			return list;
		}

		/// <summary>True if the enemy with this id is still in the mission.</summary>
		public static bool enemyIsLeft(String id)
		{
			lock (sync)
				return id != null && enemies.ContainsKey(id);
		}

		/// <summary>How many enemies of the sort a ground sweep looks for are here now.</summary>
		public static int groundTargetsLeft()
		{
			int n = 0;
			lock (sync)
				foreach (Live l in enemies.Values)
					if (SquadOrders.sortOf(l.kind) == SquadOrders.Sort.ground && l.mark != StrikeMissionSpec.Mark.dontKill)
						n++;
			return n;
		}

		/// <summary>An allied fighter left the game: says so, and whoever was forming up on it patrols where it went down.</summary>
		private static bool allyKilled(Projector v)
		{
			if (v is MissionObjectBase g && g.isAlliedGround)
			{
				lock (sync)
					if (!groundAllies.Remove(g))
						return true;
				if (v.damage <= 0 && tellLost(v, SquadLink.News.lost))
					sayLost(Common.spokenNameOf(v), true, SquadLink.News.lost, byPlayer(v), byOther(v), v is Truck);
				return true;
			}
			Aircraft a = v as Aircraft;
			if (a == null || !a.isAllied)
				return false;
			lock (sync)
				if (!allies.Remove(a))
					return true;
			if (v.damage > 0)
				return true; // the game is over
			foreach (Aircraft other in livingAllies())
				other.leaderLost(a);
			SquadLink.News n = a.wentDownWithCarrier ? SquadLink.News.wentDownWithCarrier : SquadLink.News.lost;
			if (tellLost(a, n))
				sayLost(Common.spokenNameOf(v), false, n, byPlayer(v), byOther(v));
			return true;
		}

		private static bool byPlayer(Projector lost)
		{
			return lost.destroyedBy != null && ReferenceEquals(lost.destroyedBy, Mission.player);
		}

		/// <summary>The call sign of the other pilot who shot down an ally, or null.</summary>
		private static String byOther(Projector lost)
		{
			return isShared && isOtherPilot(lost.destroyedBy) ? lost.destroyedBy.name : null;
		}

		private static String keyName(Aircraft.Action a)
		{
			long[] key = KeyMap.getKey(a);
			return key == null ? null : KeyHelp.assignmentName(key[0], key[1]);
		}

		/// <summary>The allies' part of the mission status, or empty for a mission without any.</summary>
		private static String alliesText()
		{
			if (current == null || !current.hasAllies || (isOnline && !isShared))
				return "";
			String s = "";
			s = convoyText();
			if (current.alliedGroundCount > current.convoyCount)
			{
				SortedDictionary<StrikeMissionSpec.Kind, int> left = new SortedDictionary<StrikeMissionSpec.Kind, int>();
				lock (sync)
					foreach (StrikeMissionSpec.Kind k in groundAllies.Values)
						if (k != StrikeMissionSpec.Kind.allytruck)
							left[k] = (left.TryGetValue(k, out int n) ? n : 0) + 1;
				s += " " + GroundOrders.statusText(left);
			}
			if (current.allyCount == 0)
				return s;
			int flying = 0, runway = 0, onCarrier = 0;
			foreach (Aircraft a in livingAllies())
				if (!a.isAllyOnGround)
					flying++;
				else if (a.isAllyOnCarrier)
					onCarrier++;
				else
					runway++;
			String leader = otherLeader;
			return " " + SquadOrders.statusText(flying, runway, onCarrier)
				+ (!isShared ? "" : leader == null ? " You lead the squad." : " " + leader + " leads the squad.") + s;
		}
	}
}
