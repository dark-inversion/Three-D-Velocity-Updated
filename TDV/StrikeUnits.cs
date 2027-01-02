/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Added Jan 2 2027 (player request): heavy bombers, supply trucks and enemy carriers in strike missions.
*/
using System;
using System.Collections.Generic;
using BPCSharedComponent.ExtendedAudio;
using BPCSharedComponent.VectorCalculation;

namespace TDV
{
	/// <summary>
	/// The part of StrikeMission for heavy bombers, supply trucks on either side, and enemy carriers with the fighters they launch.
	/// </summary>
	public static partial class StrikeMission
	{
		private static int nextBomber, nextTruck; // the numbers in their names
		private static bool saidConvoyUnderAttack;
		private static bool convoyTold; // the server knows how the convoy did
		private static float convoyDamageOwed;
		private static readonly HashSet<String> saidTrucksThere = new HashSet<String>();

		private static void resetUnits()
		{
			nextBomber = nextTruck = 0;
			saidConvoyUnderAttack = convoyTold = false;
			convoyDamageOwed = 0f;
			saidTrucksThere.Clear();
		}

		// ---- Enemy carriers ----

		/// <summary>True for what a group with settings sends somewhere. Trucks and enemy carriers keep to their own line.</summary>
		private static bool takesRoute(Projector p)
		{
			return p is Tank || (p is BattleShip && !(p is EnemyCarrier));
		}

		/// <summary>This enemy, if it is in the game and not destroyed.</summary>
		private static Live enemyNumbered(int index)
		{
			lock (sync)
				foreach (Live l in enemies.Values)
					if (l.index == index && l.obj.damage > 0 && !l.obj.isRequestedTerminated)
						return l;
			return null;
		}

		/// <summary>
		/// Puts in the fighters an enemy carrier launches, where the carrier is now. In a co-op strike with allies only the game that
		/// flies them does this; the others put them in when they hear of them (placeMissing).
		/// </summary>
		private static void placeLaunched(Holder h, StrikeMissionSpec.Placement p)
		{
			if (isShared && !flying)
				return;
			Live ship = enemyNumbered(firstIndexOf(p.launchedBy));
			StrikeMissionSpec.middleOf(p, out float lineX, out float lineY);
			float dx = ship == null ? 0f : ship.obj.x - lineX, dy = ship == null ? 0f : ship.obj.y - lineY;
			int index = firstIndexOf(p), nth = 0;
			ChopperGroup group = new ChopperGroup();
			foreach (float[] spot in StrikeMissionSpec.positions(p))
			{
				int mine = index++, place = nth++;
				lock (sync)
				{
					placedIndices.Add(mine);
					if (goneBeforeArrival.Remove(mine) || gone.Contains(mine) || hasEnemy(mine))
						continue;
				}
				placeOne(h, p, place, new float[] { spot[0] + dx, spot[1] + dy }, mine, group);
			}
		}

		/// <summary>An enemy carrier that is gone launches nothing more.</summary>
		private static void cancelLaunches()
		{
			lock (sync)
				waves.RemoveAll(w =>
				{
					if (w.arrived || w.placement.launchedBy == null)
						return false;
					int ship = firstIndexOf(w.placement.launchedBy);
					return placedIndices.Contains(ship) && !hasEnemy(ship);
				});
		}

		/// <summary>Online: another pilot hit an enemy carrier. Called on the network thread.</summary>
		public static void remoteCarrierHit(int index, int amount)
		{
			if (amount > 0)
				hitsElsewhere.Enqueue(new KeyValuePair<int, int>(index, amount));
		}

		private static readonly System.Collections.Concurrent.ConcurrentQueue<KeyValuePair<int, int>> hitsElsewhere = new System.Collections.Concurrent.ConcurrentQueue<KeyValuePair<int, int>>();

		/// <summary>Takes other pilots' hits off this game's enemy carriers. On the game thread.</summary>
		private static void applyRemoteHits()
		{
			while (hitsElsewhere.TryDequeue(out KeyValuePair<int, int> h))
				(enemyNumbered(h.Key)?.obj as EnemyCarrier)?.hitElsewhere(h.Value);
		}

		// ---- Heavy bombers ----

		private static Aircraft createBomber(StrikeMissionSpec.Placement p, float x, float y)
		{
			Aircraft b = new Aircraft(0, 1500, "bo", true, new Track(Options.currentTrack));
			b.listNumber = ++nextBomber;
			b.x = x;
			b.y = y;
			b.flyJet(Jets.HeavyBomber);
			b.startAtHeight(15000f);
			b.weapon.weaponIndex = WeaponTypes.cruiseMissile;
			b.giveStrikeOrder(p.order, p.patrol);
			if (p.destination != null)
				b.sendBomberTo(p.toX, p.toY);
			b.strikeSlot = nextAircraftSlot++;
			return b;
		}

		/// <summary>
		/// What attackers near this point go for: the carrier, or in an escort mission the nearest truck still on the road or parked.
		/// Null if nothing is left.
		/// </summary>
		public static Projector attackTarget(float x, float y)
		{
			if (current == null)
				return null;
			if (current.goal != StrikeMissionSpec.Goal.escort)
				return missionCarrier != null && carrier.damage > 0 && Weapons.isValidLock(carrier) ? carrier : null;
			Projector best = null;
			float nearest = Single.MaxValue;
			foreach (Truck t in convoy())
			{
				float d = Degrees.getDistanceBetween(x, y, t.x, t.y);
				if (d < nearest)
				{
					nearest = d;
					best = t;
				}
			}
			return best;
		}

		/// <summary>
		/// Heavy bombers in reach fire their cruise missiles. Every pilot's game fires them for its own copies, as it wears down its own
		/// copy of the carrier.
		/// </summary>
		private static void fireFromBombers(long now)
		{
			List<Live> bombers = new List<Live>();
			lock (sync)
				foreach (Live l in enemies.Values)
					if (l.kind == StrikeMissionSpec.Kind.bomber && l.attacks && now >= l.nextMissileMs && l.obj.damage > 0 && !l.obj.isRequestedTerminated)
						bombers.Add(l);
			foreach (Live l in bombers)
			{
				Projector target = attackTarget(l.obj.x, l.obj.y);
				if (target == null || Degrees.getDistanceBetween(l.obj.x, l.obj.y, target.x, target.y) > StrikeRules.BomberReachMiles)
					continue;
				l.nextMissileMs = now + (long)(StrikeRules.BomberReloadSeconds * 1000f);
				((Aircraft)l.obj).weapon.use(WeaponTypes.cruiseMissile, target, new BPCSharedComponent.VectorCalculation.Range(CruiseMissile.reachMiles, 1000f));
				say(Common.spokenNameOf(l.obj) + " launched a cruise missile at " + (target is Truck ? "the convoy!" : "the carrier!"));
			}
		}

		/// <summary>A heavy bomber's cruise missile reached the carrier or a truck.</summary>
		public static void bomberMissileHit(Projector bomber, Projector target)
		{
			if (target is Truck t)
			{
				hitTruck(t, bomber, (int)(StrikeRules.BomberMissileDamage * StrikeRules.ConvoyDamageShare));
				return;
			}
			if (current == null || carrierSunk || !ReferenceEquals(target, carrier) || carrier.damage <= 0)
				return;
			CombatRecorder.carrierHit(bomber, Math.Min(StrikeRules.BomberMissileDamage, carrier.damage));
			wearDownCarrier(StrikeRules.BomberMissileDamage);
		}

		// ---- Trucks ----

		/// <summary>The allied trucks that are left.</summary>
		private static List<Truck> convoy()
		{
			List<Truck> list = new List<Truck>();
			lock (sync)
				foreach (MissionObjectBase m in groundAllies.Keys)
					if (m is Truck t && t.damage > 0 && !t.isRequestedTerminated)
						list.Add(t);
			return list;
		}

		/// <summary>Sends a new truck where its line says. Trucks of one line keep their places beside each other, also where they stop.</summary>
		private static void sendTruck(Truck t, StrikeMissionSpec.Placement p)
		{
			if (p.destination == null)
				return;
			StrikeMissionSpec.middleOf(p, out float mx, out float my);
			float dx = t.x - mx, dy = t.y - my, out_ = (float)Math.Sqrt(dx * dx + dy * dy);
			float keep = out_ > MostParkedMiles ? MostParkedMiles / out_ : 1f;
			t.sendTo(p.toX + dx * keep, p.toY + dy * keep);
			if (joinedPartway)
				t.advance((float)(elapsedMinutes - p.after) * Truck.DrivingSpeed / 60f);
		}

		/// <summary>Trucks stop no further than this from the middle of the sector they drive to, in miles.</summary>
		public const float MostParkedMiles = 2f;

		/// <summary>How the convoy stands: trucks on the way (also those that set off later), trucks that are there, and how far the first has to go.</summary>
		private static void countConvoy(out int driving, out int arrived, out float milesToGo)
		{
			driving = arrived = 0;
			milesToGo = Single.MaxValue;
			foreach (Truck t in convoy())
				if (t.hasArrived)
					arrived++;
				else
				{
					driving++;
					milesToGo = Math.Min(milesToGo, t.milesToGo);
				}
			lock (sync)
				foreach (Wave w in waves)
					if (!w.arrived && w.placement.kind == StrikeMissionSpec.Kind.allytruck)
					{
						driving += w.placement.count;
						StrikeMissionSpec.middleOf(w.placement, out float x, out float y);
						milesToGo = Math.Min(milesToGo, Degrees.getDistanceBetween(x, y, w.placement.toX, w.placement.toY));
					}
		}

		/// <summary>What is left to do before the mission is won or its goal area counts: enemies, and the convoy of an escort mission.</summary>
		private static int leftToDo()
		{
			int left = Math.Max(0, leftToDestroy());
			if (current.goal != StrikeMissionSpec.Goal.escort)
				return left;
			countConvoy(out int driving, out int arrived, out _);
			return left + StrikeRules.convoyLeft(current, driving, arrived);
		}

		/// <summary>True once an escort mission has no trucks left.</summary>
		private static bool isConvoyLost
		{
			get
			{
				if (current.goal != StrikeMissionSpec.Goal.escort)
					return false;
				countConvoy(out int driving, out int arrived, out _);
				return driving + arrived == 0;
			}
		}

		private static String convoyText()
		{
			if (current.convoyCount == 0)
				return "";
			countConvoy(out int driving, out int arrived, out float milesToGo);
			return driving + arrived == 0 ? " The convoy is gone." : StrikeRules.convoyStatus(driving, arrived, milesToGo);
		}

		/// <summary>Says when trucks arrive, and in a co-op strike tells the server how the convoy did.</summary>
		private static void watchTrucks()
		{
			int there = 0;
			foreach (Truck t in convoy())
				if (t.hasArrived && !t.saidArrival)
				{
					t.saidArrival = true;
					there++;
				}
			if (there > 0)
			{
				countConvoy(out int driving, out _, out _);
				say((there == 1 ? "A truck of the convoy has" : there + " trucks of the convoy have") + " arrived." + (driving > 0 ? " " + driving + (driving == 1 ? " is" : " are") + " still on the way." : ""));
			}
			List<Live> trucks = new List<Live>();
			lock (sync)
				foreach (Live l in enemies.Values)
					if (l.obj is Truck { hasArrived: true, saidArrival: false })
						trucks.Add(l);
			foreach (Live l in trucks)
			{
				((Truck)l.obj).saidArrival = true;
				String to = current.enemyAt(l.index)?.destination;
				if (to != null && saidTrucksThere.Add(to))
					say("Enemy supply trucks have reached sector " + StrikeMissionSpec.sectorSpoken(to) + ".");
			}
			if (!isShared || !flying || convoyTold || current.goal != StrikeMissionSpec.Goal.escort)
				return;
			countConvoy(out int moving, out int parked, out _);
			if (moving > 0)
				return;
			convoyTold = true;
			Client.sendData(CSCommon.buildCMDString(CSCommon.cmd_strikeArea, CSCommon.area_convoy, parked > 0));
		}

		/// <summary>In an escort mission attackers close to a truck wear it down, as they do a carrier, and tanks and ships keep after the nearest one.</summary>
		private static void attackConvoy(double seconds)
		{
			if (current.goal != StrikeMissionSpec.Goal.escort)
				return;
			List<Live> attackers = new List<Live>();
			lock (sync)
				foreach (Live l in enemies.Values)
					if (l.attacks && l.obj.damage > 0 && !l.obj.isRequestedTerminated)
						attackers.Add(l);
			convoyDamageOwed += (float)seconds;
			bool due = convoyDamageOwed >= 1f; // once a second, so that whole points come off
			float time = convoyDamageOwed;
			if (due)
				convoyDamageOwed = 0f;
			foreach (Live l in attackers)
			{
				if (!(attackTarget(l.obj.x, l.obj.y) is Truck t))
					return;
				if (takesRoute(l.obj) && !l.patrols)
				{
					Instructions i = new Instructions();
					i.addNode(true, t.x, t.y);
					((MissionObjectBase)l.obj).instructions = i;
				}
				if (!due || Degrees.getDistanceBetween(l.obj.x, l.obj.y, t.x, t.y) > StrikeRules.CarrierAttackMiles)
					continue;
				int points = (int)Math.Round(StrikeRules.carrierDamagePerSecond(l.kind) * StrikeRules.ConvoyDamageShare * time);
				if (points > 0)
					hitTruck(t, l.obj, points);
			}
		}

		/// <summary>Takes this much off a truck of the convoy. In a co-op strike the game that flies the allies decides.</summary>
		private static void hitTruck(Truck t, Projector by, int points)
		{
			if (!saidConvoyUnderAttack)
			{
				saidConvoyUnderAttack = true;
				say("The convoy is under attack!");
			}
			if (t.damage <= 0 || (isShared && !flying))
				return;
			if (points >= t.damage)
				t.indicateDestroyedBy(by);
			t.hit(points, Interaction.Cause.destroyedByWeapon);
		}
	}
}
