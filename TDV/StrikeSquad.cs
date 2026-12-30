/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*
* Added Dec 29 2026 (forum request): the player's side in an offline strike mission: allied fighters, whom enemies go
* for now that there is more than the player to choose from, and the squad's orders. Co-op strikes have no allies yet.
* Changes (Dec 30 2026, forum request): allies can start on the runway or the carrier (AircraftAllyLanding.cs); allied choppers.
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

		/// <summary>The allied fighters still flying, in number order.</summary>
		public static List<Aircraft> livingAllies()
		{
			lock (sync)
				return new List<Aircraft>(allies);
		}

		private static void resetAllies()
		{
			lock (sync)
				allies = new List<Aircraft>();
			nextAlly = nextAllyFighter = nextAllyChopper = 0;
			destroyedByAllies = 0;
		}

		/// <summary>Makes one allied fighter or chopper. It joins the squad once it is in the game (addAlly).</summary>
		private static Aircraft createAlly(StrikeMissionSpec.Placement p, float x, float y)
		{
			Aircraft a;
			creatingAlly = true;
			try {
				a = p.kind == StrikeMissionSpec.Kind.allychopper ? new Chopper(x, y, "alc" + ++nextAllyChopper)
					: new Aircraft(0, 1500, "al" + ++nextAllyFighter, true, new Track(Options.currentTrack));
			} finally {
				creatingAlly = false;
			}
			nextAlly++;
			a.flyJet(p.jet);
			if (p.landed != StrikeMissionSpec.AllyStart.air) {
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
				allies.Add(a);
		}

		/// <summary>True for the player's side: the player and the allied fighters.</summary>
		public static bool isOurs(Projector p)
		{
			return p != null && (ReferenceEquals(p, Mission.player) || (p is Aircraft a && a.isAllied));
		}

		/// <summary>True if this launcher's shots pass by p because both are on the player's side and the mission doesn't have friendly fire.</summary>
		public static bool shotsPassBy(Projector launcher, Projector p)
		{
			return current != null && !current.friendlyFire && Options.isStrikeMission && !isOnline
				&& (p is Aircraft a && a.isAllied || (launcher is Aircraft l && l.isAllied)) && isOurs(launcher) && isOurs(p);
		}

		/// <summary>
		/// Whom this enemy goes for: the player, or with allies flying, whoever of the player's side is nearest. One it has
		/// locked on to stays its target. Somebody on the ground is only chosen when nobody is in the air.
		/// </summary>
		public static Projector opponentOf(MissionObjectBase enemy)
		{
			Projector player = Mission.player;
			List<Aircraft> side;
			lock (sync) {
				if (allies.Count == 0)
					return player;
				side = new List<Aircraft>(allies);
			}
			if (enemy.weapon != null && enemy.weapon.isValidLock()) {
				Projector held = enemy.weapon.getLockedTarget();
				if (held != null && isOurs(held) && !held.isLanded())
					return held;
			}
			Projector best = null;
			float nearest = Single.MaxValue;
			if (player != null && !player.isLanded() && player.damage > 0) {
				best = player;
				nearest = Degrees.getDistanceBetween(enemy.x, enemy.y, player.x, player.y);
			}
			foreach (Aircraft a in side) {
				if (a.damage <= 0 || a.isRequestedTerminated || a.isLanded())
					continue;
				float d = Degrees.getDistanceBetween(enemy.x, enemy.y, a.x, a.y);
				if (d < nearest) {
					nearest = d;
					best = a;
				}
			}
			return best ?? player;
		}

		/// <summary>The mission's enemies now, as an ally sees them.</summary>
		public static List<SquadOrders.Contact> enemyContacts(Aircraft ally)
		{
			List<SquadOrders.Contact> list = new List<SquadOrders.Contact>();
			lock (sync)
				foreach (KeyValuePair<String, Live> e in enemies) {
					Projector o = e.Value.obj;
					if (o.damage <= 0 || o.isRequestedTerminated || o.isTerminated)
						continue;
					list.Add(new SquadOrders.Contact {
						id = e.Key,
						sort = SquadOrders.sortOf(e.Value.kind),
						x = o.x,
						y = o.y,
						lockedOnMe = (o as MissionObjectBase)?.weapon?.lockIndex == ally.id
					});
				}
			return list;
		}

		/// <summary>The enemies in the mission now, nearest to this point first.</summary>
		public static List<Projector> enemiesNearestFirst(float x, float y)
		{
			List<Projector> list = new List<Projector>();
			lock (sync)
				foreach (Live l in enemies.Values)
					if (l.obj.damage > 0 && !l.obj.isRequestedTerminated)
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
					if (SquadOrders.sortOf(l.kind) == SquadOrders.Sort.ground)
						n++;
			return n;
		}

		/// <summary>An allied fighter left the game: says so, and whoever was forming up on it patrols where it went down.</summary>
		private static bool allyKilled(Projector v)
		{
			Aircraft a = v as Aircraft;
			if (a == null || !a.isAllied)
				return false;
			int left;
			lock (sync) {
				if (!allies.Remove(a))
					return true;
				left = allies.Count;
			}
			if (v.damage > 0)
				return true; // the game is over
			foreach (Aircraft other in livingAllies())
				other.leaderLost(a);
			bool byYou = v.destroyedBy != null && ReferenceEquals(v.destroyedBy, Mission.player);
			if (a.wentDownWithCarrier) {
				sayForAlly(Common.spokenNameOf(v) + " went down with the carrier.");
				return true;
			}
			say((byYou ? "You shot down " + Common.spokenNameOf(v) + ", your ally. " : Common.spokenNameOf(v) + " is down. ")
				+ (left == 0 ? "You have no allies left." : left == 1 ? "1 ally left." : left + " allies left."));
			return true;
		}

		/// <summary>Says something about an ally, such as that it has landed, without stopping the game.</summary>
		public static void sayForAlly(String text)
		{
			say(text);
		}

		private static String keyName(Aircraft.Action a)
		{
			long[] key = KeyMap.getKey(a);
			return key == null ? null : KeyHelp.assignmentName(key[0], key[1]);
		}

		/// <summary>The allies' part of the mission status, or empty for a mission without any.</summary>
		private static String alliesText()
		{
			if (isOnline || current == null || current.allyCount == 0)
				return "";
			int flying = 0, runway = 0, onCarrier = 0;
			foreach (Aircraft a in livingAllies())
				if (!a.isAllyOnGround)
					flying++;
				else if (a.isAllyOnCarrier)
					onCarrier++;
				else
					runway++;
			return " " + SquadOrders.statusText(flying, runway, onCarrier);
		}
	}
}
