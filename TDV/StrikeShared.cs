/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*
* Added Dec 30 2026 (forum request): allies in co-op strikes. One pilot's game, chosen by the server, flies the allies and the
* enemy jets and choppers; the others' have copies of them, like the copies of other pilots' jets. This part says which game
* does what, and keeps the copies, the kills, the squad's orders and news the same everywhere.
* Changes (Jan 2 2027, player request): bombers, trucks, and fighters an enemy carrier launches in co-op strikes.
*/
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;

namespace TDV
{
	public static partial class StrikeMission
	{
		private static volatile bool shared; // a co-op strike with allies
		private static volatile String flyerTag, leaderTag, leaderName, secondName; // as the server last said
		private static volatile bool flying; // this game flies the allies and enemy aircraft
		private static readonly HashSet<int> gone = new HashSet<int>(); // the enemies everyone knows are destroyed
		private static readonly HashSet<int> lostAllies = new HashSet<int>();
		private static readonly ConcurrentQueue<Action> fromServer = new ConcurrentQueue<Action>(); // done on the game thread, by tick
		private static readonly ConcurrentDictionary<String, bool> missing = new ConcurrentDictionary<String, bool>();
		private static String lastGist;
		private static String lastStates;
		private static long statesSentMs;
		private static long ticked;

		/// <summary>True in a co-op strike with allies: one game flies its aircraft for everyone.</summary>
		public static bool isShared
		{
			get { return shared && isOnline; }
		}

		/// <summary>True if this game flies the allies and enemy aircraft for the others too.</summary>
		public static bool fliesForOthers
		{
			get { return flying && isShared; }
		}

		/// <summary>True if the player gives the squad its orders. In a co-op strike one pilot does, at first the host.</summary>
		public static bool leadsSquad
		{
			get { return !isShared || (leaderTag != null && leaderTag == Client.serverTag); }
		}

		/// <summary>The squad leader's name, or null if that is the player.</summary>
		public static String otherLeader
		{
			get { return leadsSquad ? null : String.IsNullOrEmpty(leaderName) ? "the squad leader" : leaderName; }
		}

		/// <summary>The name of the pilot chosen to lead the squad next, or null if nobody was.</summary>
		public static String secondInCommand
		{
			get { return String.IsNullOrEmpty(secondName) ? null : secondName; }
		}

		/// <summary>The squad leader's jet, or null while they are down.</summary>
		public static Projector squadLeader
		{
			get
			{
				if (!isShared)
					return Mission.player;
				Projector p = leadsSquad ? (downedWatching ? null : Mission.player) : leaderTag == null ? null : Interaction.objectAt(leaderTag);
				return p == null || p.damage <= 0 || p.isRequestedTerminated ? null : p;
			}
		}

		private static void resetShared()
		{
			while (fromServer.TryDequeue(out _)) { }
			missing.Clear();
			lock (sync)
			{
				gone.Clear();
				lostAllies.Clear();
			}
			flyerTag = leaderTag = leaderName = secondName = null;
			flying = false;
			lastGist = lastStates = null;
			statesSentMs = 0;
			shared = current != null && current.hasAllies;
			lock (sync)
				allyNames.Clear();
		}

		/// <summary>Whether this game flies the mission's aircraft, as its objects are about to be made.</summary>
		private static void chooseFlyer()
		{
			flying = isShared && !watchOnly && flyerTag != null && flyerTag == Client.serverTag;
		}

		/// <summary>True for a pilot's jet that another game flies, not an ally or enemy.</summary>
		private static bool isOtherPilot(Projector p)
		{
			return p is Aircraft && p.isReceiver() && !p.isStrikeCraft;
		}

		private static List<Aircraft> otherPilots()
		{
			List<Aircraft> list = new List<Aircraft>();
			foreach (Projector p in Interaction.getTargetObjects())
				if (isOtherPilot(p) && p.damage > 0 && !p.isRequestedTerminated)
					list.Add((Aircraft)p);
			return list;
		}

		/// <summary>The other pilots flying now, for choosing the second in command: their tags and call signs.</summary>
		public static List<KeyValuePair<String, String>> otherPilotNames()
		{
			return otherPilots().ConvertAll(a => new KeyValuePair<String, String>(a.id, a.name));
		}

		/// <summary>True if this enemy aircraft has more than the player to choose from.</summary>
		public static bool choosesOpponent(MissionObjectBase enemy)
		{
			return enemy is Aircraft ? hasAllies || isShared : hasAlliedUnits;
		}

		/// <summary>
		/// Online, in a strike: true if this game decides whether launcher's shot hits p. The game that flies something decides
		/// what hits it. Each pilot's game has its own ground targets, which only that pilot's shots hurt there; the allies'
		/// shots count in the game that flies them, and so do hits on allied ground units.
		/// </summary>
		public static bool decidesHit(Projector launcher, Projector p)
		{
			if (p.isSender())
				return true;
			if (p.role != OnlineRole.none)
				return false;
			if (isShared)
			{
				if (isAlly(p))
					return flying;
				if (isAlly(launcher))
					return flying;
			}
			return !launcher.isReceiver();
		}

		// ---- What the server says. On the network thread, so the game thread does it later. ----

		/// <summary>A cmd_strikeSquad message, past its command byte.</summary>
		public static void serverSquad(System.IO.BinaryReader r)
		{
			byte what = r.ReadByte();
			switch (what)
			{
				case CSCommon.squad_ping:
					// Straight back. It goes out behind everything already waiting to be sent, so the server sees a slow upload.
					Client.sendCommand(CSCommon.cmd_strikeSquad, CSCommon.squad_ping, r.ReadInt32());
					break;
				case CSCommon.squad_flyer:
					flyerTag = r.ReadString();
					break;
				case CSCommon.squad_leader:
					{
						String before = leaderTag;
						leaderTag = r.ReadString();
						leaderName = r.ReadString();
						bool second = r.ReadString() == Client.serverTag;
						String secondBefore = secondName;
						secondName = r.ReadString();
						if (!Client.hostStartedGame || before == null)
							break;
						if (before != leaderTag && leaderTag.Length > 0)
							say(leadsSquad ? "You lead the squad now." + (hasAllies ? " The squad menu gives your allies orders." : "") : leaderName + " leads the squad now.");
						else if (second && secondBefore != secondName)
							say(leaderName + " made you second in command. You lead the squad if they leave.");
						break;
					}
				case CSCommon.squad_kill:
					{
						int index = r.ReadInt16();
						String by = r.ReadString(), name = r.ReadString();
						if (watchOnly)
							remoteDestroyed(index, by.StartsWith("+") ? "Allies" : name);
						else
							fromServer.Enqueue(() => enemyGone(index, by, name));
						break;
					}
				case CSCommon.squad_news:
					{
						int ally = r.ReadByte();
						SquadLink.News n = (SquadLink.News)r.ReadByte();
						String by = r.ReadString();
						fromServer.Enqueue(() => allyNews(ally, n, by));
						break;
					}
				case CSCommon.squad_order:
					{
						SquadLink.Order o = SquadLink.Order.parse(r.ReadString());
						if (o != null)
							fromServer.Enqueue(() => carryOut(o));
						break;
					}
				case CSCommon.squad_state:
					{
						List<SquadLink.State> states = SquadLink.parseStates(r.ReadString());
						fromServer.Enqueue(() =>
						{
							if (flying)
								return; // from the game that flew them before this one
							foreach (SquadLink.State s in states)
								allyAt(s.ally)?.takeSquadState(s);
						});
						break;
					}
			}
		}

		/// <summary>
		/// An update came for an ally or enemy aircraft this game doesn't have: a spectator who joined has none, and a pilot's
		/// game may have lost one the others kept, when the flying was handed over. It's put in by the next tick. Network thread.
		/// </summary>
		public static void updateForMissing(String id)
		{
			if (isShared && (id.StartsWith("B-E", StringComparison.Ordinal) || id.StartsWith("B-A", StringComparison.Ordinal)))
				missing[id] = true;
		}

		/// <summary>The part of tick that keeps this game's allies and enemies the same as everyone's.</summary>
		private static void sharedTick()
		{
			if (!isShared)
				return;
			Interlocked.Exchange(ref ticked, Environment.TickCount64);
			while (fromServer.TryDequeue(out Action a))
				a();
			bool mine = !watchOnly && flyerTag != null && flyerTag == Client.serverTag;
			if (mine != flying)
				changeFlyer(mine);
			foreach (String id in missing.Keys)
			{
				missing.TryRemove(id, out _);
				if (!flying)
					placeMissing(id);
			}
			if (flying)
				sendStates();
		}

		/// <summary>
		/// Called by the holder of everything that flies: moves the mission on when the player's jet doesn't, because the player
		/// is in a menu or watching. The others would be kept waiting for it otherwise, or for this game to take over the flying.
		/// </summary>
		public static void keepGoing()
		{
			if (isShared && !watchOnly && Client.hostStartedGame && Environment.TickCount64 - Interlocked.Read(ref ticked) > 3 * Common.intervalMS)
				tick(null);
		}

		private static List<Aircraft> missionAircraft()
		{
			List<Aircraft> list = livingAllies();
			lock (sync)
				foreach (Live l in enemies.Values)
					if (l.obj is Aircraft a)
						list.Add(a);
			return list;
		}

		private static void changeFlyer(bool here)
		{
			flying = here;
			foreach (Aircraft a in missionAircraft())
				if (a.damage > 0 && !a.isRequestedTerminated)
					a.handOver(here);
			lastGist = lastStates = null;
			convoyTold = false; // the server may not have heard it from the game before this one
			if (!here)
				return;
			// Shot down here, but the game that flew it never got to say so.
			List<int> untold = new List<int>();
			lock (sync)
				foreach (int i in placedIndices)
					if (!gone.Contains(i) && current.enemyAt(i).isAircraft && !hasEnemy(i))
						untold.Add(i);
			foreach (int i in untold)
				tellGone(i, "", null, current.enemyAt(i).kind, current.enemyAt(i).mark);
			for (int n = 1; n <= current.allyCount; n++)
			{
				bool known;
				lock (sync)
					known = !allyNames.ContainsKey(n) || lostAllies.Contains(n) || allies.Exists(a => a.squadNumber == n);
				if (known)
					continue;
				Client.sendCommand(CSCommon.cmd_strikeSquad, CSCommon.squad_news, (byte)n, (byte)SquadLink.News.lost, "");
				allyNews(n, SquadLink.News.lost, "");
			}
		}

		private static bool hasEnemy(int index)
		{
			foreach (Live l in enemies.Values)
				if (l.index == index)
					return true;
			return false;
		}

		/// <summary>The ally with this place in the squad, or null.</summary>
		public static Aircraft allyAt(int number)
		{
			return livingAllies().Find(a => a.squadNumber == number);
		}

		private static void sendStates()
		{
			List<SquadLink.State> all = livingAllies().ConvertAll(a => a.squadState());
			String gist = String.Join(";", all.ConvertAll(s => s.gist)), whole = SquadLink.statesText(all);
			long now = Environment.TickCount64;
			if (all.Count == 0 || whole == lastStates || (gist == lastGist && now - statesSentMs < 1000))
				return;
			lastGist = gist;
			lastStates = whole;
			statesSentMs = now;
			Client.sendCommand(CSCommon.cmd_strikeSquad, CSCommon.squad_state, whole);
		}

		// ---- Orders ----

		/// <summary>
		/// The squad leader's order. In a co-op strike the server passes it to every game, this one too, so that whichever flies
		/// the allies next knows it.
		/// </summary>
		public static void giveOrder(SquadLink.Order o)
		{
			if (isShared)
				Client.sendCommand(CSCommon.cmd_strikeSquad, CSCommon.squad_order, o.ToString());
			else
				carryOut(o);
		}

		private static void carryOut(SquadLink.Order o)
		{
			List<Aircraft> squad = new List<Aircraft>();
			foreach (int n in o.allies)
			{
				Aircraft a = allyAt(n);
				if (a != null)
					squad.Add(a);
			}
			Aircraft on = o.on > 0 ? allyAt(o.on) : null;
			if (o.command == SquadLink.Command.formUp)
			{
				if (o.on > 0 && on == null)
					return; // it was shot down as the order was given
				on?.leadSquad(squad);
			}
			String victim = o.command == SquadLink.Command.kill ? enemyId(o.victim) : null;
			for (int i = 0; i < squad.Count; i++)
				switch (o.command)
				{
					case SquadLink.Command.takeOff: squad[i].orderTakeOff(i); break;
					case SquadLink.Command.formUp: squad[i].orderFormUp(on); break;
					case SquadLink.Command.kill:
						if (victim != null)
							squad[i].orderKill(victim);
						break;
					case SquadLink.Command.patrol: squad[i].orderPatrolAt(o.x, o.y, o.radius); break;
					case SquadLink.Command.sweep: squad[i].orderSweep(); break;
					case SquadLink.Command.rearm: squad[i].orderRearm(); break;
					case SquadLink.Command.land: squad[i].orderLand(); break;
				}
		}

		/// <summary>The number in the mission of the enemy with this id, or -1 if it's gone.</summary>
		public static int enemyNumber(String id)
		{
			lock (sync)
				return id != null && enemies.TryGetValue(id, out Live l) ? l.index : -1;
		}

		/// <summary>This game's id for enemy number <paramref name="index"/>, or null if it's gone.</summary>
		public static String enemyId(int index)
		{
			lock (sync)
				foreach (KeyValuePair<String, Live> e in enemies)
					if (e.Value.index == index)
						return e.Key;
			return null;
		}

		/// <summary>The squad leader chooses who takes over from them: a pilot's tag, or "" for whoever joined first.</summary>
		public static void chooseSecond(String tag)
		{
			Client.sendCommand(CSCommon.cmd_strikeSquad, CSCommon.squad_second, tag);
		}

		// ---- Enemies destroyed ----

		/// <summary>An enemy left this game. In a mission with allies its aircraft are only counted when the game that flies them says so.</summary>
		private static void sharedKill(Live l)
		{
			if (l.obj is Aircraft && !flying)
				return;
			Projector by = l.obj.destroyedBy;
			String who = "", ally = null;
			if (isAlly(by))
			{
				who = "+" + numberOf(by).ToString(CultureInfo.InvariantCulture);
				ally = Common.spokenNameOf(by);
			}
			else if (by is Aircraft && !by.isStrikeCraft)
				who = by.id;
			else if (by == null && !(l.obj is Aircraft))
				who = Client.serverTag;
			tellGone(l.index, who, ally, l.kind, l.mark);
		}

		/// <summary>This game saw an enemy destroyed: tells the player and the server.</summary>
		private static void tellGone(int index, String by, String ally, StrikeMissionSpec.Kind kind, StrikeMissionSpec.Mark mark)
		{
			lock (sync)
				if (!gone.Add(index))
					return;
			Client.sendCommand(CSCommon.cmd_strikeSquad, CSCommon.squad_kill, (short)index, by);
			sayGone(by, ally ?? (Interaction.objectAt(by) as Aircraft)?.name, kind, mark);
		}

		private static void sayGone(String by, String name, StrikeMissionSpec.Kind kind, StrikeMissionSpec.Mark mark)
		{
			bool me = by == Client.serverTag;
			int left;
			lock (sync)
				left = Math.Max(0, current.requiredCount - current.requiredAmong(gone));
			CombatRecorder.strikeKill(by.StartsWith("+") ? "Allies" : me ? null : String.IsNullOrEmpty(name) ? "Nobody" : name, kind);
			if (me)
				destroyed++;
			say((me || String.IsNullOrEmpty(name) ? "" : (by.StartsWith("+") ? name : Common.pilotWithJet(name)) + ": ") + StrikeRules.destroyedText(current, mark, kind, left));
		}

		/// <summary>The server says an enemy is destroyed.</summary>
		private static void enemyGone(int index, String by, String name)
		{
			StrikeMissionSpec.Placement p = current.enemyAt(index);
			if (p == null)
				return;
			Live found = null;
			lock (sync)
			{
				if (!gone.Add(index))
					return;
				foreach (Live l in enemies.Values)
					if (l.index == index)
						found = l;
				if (found != null)
					found.told = true;
				if (!placedIndices.Contains(index))
					goneBeforeArrival.Add(index);
			}
			if (by.StartsWith("+"))
				name = Int32.TryParse(by.Substring(1), out int number) ? allyName(number) : "Allies";
			sayGone(by, name, p.kind, p.mark);
			destroyCopy(found);
		}

		/// <summary>Removes what this game still has of an enemy that is destroyed.</summary>
		private static void destroyCopy(Live found)
		{
			if (found != null && found.obj.damage > 0)
				found.obj.hit(found.obj.damage + 1, Interaction.Cause.destroyedByWeapon);
		}

		// ---- Allies ----

		private static int numberOf(Projector ally)
		{
			return ally is Aircraft a ? a.squadNumber : ((MissionObjectBase)ally).groundNumber;
		}

		private static String allyName(int number)
		{
			lock (sync)
				return allyNames.TryGetValue(number, out String n) ? n : "An ally";
		}

		// By number, kept after they are down.
		private static readonly Dictionary<int, String> allyNames = new Dictionary<int, String>();

		/// <summary>Says something about an ally without stopping the game, and tells the other pilots' games.</summary>
		public static void sayForAlly(Aircraft a, SquadLink.News n)
		{
			if (isShared)
			{
				if (!flying)
					return; // the game that flies it says so
				Client.sendCommand(CSCommon.cmd_strikeSquad, CSCommon.squad_news, (byte)a.squadNumber, (byte)n, "");
			}
			say(SquadLink.newsText(n, Common.spokenNameOf(a), otherLeader, missionCarrier != null));
		}

		/// <summary>This game's ally was lost: tells the other pilots' games. False if the game that flies it will say so.</summary>
		private static bool tellLost(Projector ally, SquadLink.News n)
		{
			if (!isShared)
				return true;
			if (!flying)
				return false;
			lock (sync)
				lostAllies.Add(numberOf(ally));
			Projector by = ally.destroyedBy;
			Client.sendCommand(CSCommon.cmd_strikeSquad, CSCommon.squad_news, (byte)numberOf(ally), (byte)n, by is Aircraft && !by.isStrikeCraft ? by.id : "");
			return true;
		}

		/// <summary>The game that flies the allies says what happened to one.</summary>
		private static void allyNews(int number, SquadLink.News n, String by)
		{
			if (n != SquadLink.News.lost && n != SquadLink.News.wentDownWithCarrier)
			{
				say(SquadLink.newsText(n, allyName(number), otherLeader, missionCarrier != null));
				return;
			}
			MissionObjectBase lost;
			lock (sync)
			{
				if (!lostAllies.Add(number))
					return;
				if (number >= SquadLink.FirstGroundUnit)
				{
					lost = null;
					foreach (MissionObjectBase m in groundAllies.Keys)
						if (m.groundNumber == number)
							lost = m;
					if (lost != null)
						groundAllies.Remove(lost);
				}
				else
				{
					Aircraft a = allies.Find(x => x.squadNumber == number);
					if (a != null)
						allies.Remove(a);
					lost = a;
				}
			}
			String name = allyName(number);
			bool me = by == Client.serverTag;
			String other = me || by.Length == 0 ? null : (Interaction.objectAt(by) as Aircraft)?.name;
			sayLost(name, number >= SquadLink.FirstGroundUnit, n, me, other, lost is Truck);
			if (lost == null)
				return;
			if (lost is Aircraft leader)
				foreach (Aircraft follower in livingAllies())
					follower.leaderLost(leader);
			if (lost.damage > 0)
				lost.hit(lost.damage + 1, Interaction.Cause.destroyedByWeapon);
		}

		private static void sayLost(String name, bool ground, SquadLink.News n, bool me, String other, bool truck = false)
		{
			int left;
			lock (sync)
				left = ground ? groundAllies.Count : allies.Count;
			if (truck)
			{
				int trucks = convoy().Count;
				say((me ? "You hit your own side. " : other != null ? other + " hit your own side. " : "") + name + " is destroyed. "
					+ (trucks == 0 ? "It was the last truck of the convoy." : trucks + (trucks == 1 ? " truck left." : " trucks left.")));
			}
			else if (ground)
				say((me ? "You hit your own side. " : other != null ? other + " hit your own side. " : "") + GroundOrders.lostText(name, left));
			else if (n == SquadLink.News.wentDownWithCarrier)
				say(SquadLink.newsText(n, name, null, false));
			else
				say((me ? "You shot down " + name + ", your ally. " : other != null ? other + " shot down " + name + ", your ally. " : name + " is down. ")
					+ (left == 0 ? "You have no allies left." : left == 1 ? "1 ally left." : left + " allies left."));
		}

		// ---- Names and places that come out the same in every game ----

		/// <summary>How many of each came before a line of the mission.</summary>
		private struct Counts
		{
			public int fighters, choppers, bombers, trucks, slots, allies, allyFighters, allyChoppers, ground;
			public Dictionary<StrikeMissionSpec.Kind, int> units;
		}

		/// <summary>
		/// What is counted up as objects are made, as it stands when object number <paramref name="nth"/> of this line is made. The
		/// same in every game, whatever was destroyed before it arrived.
		/// </summary>
		private static void countTo(StrikeMissionSpec.Placement p, int nth)
		{
			Counts c = new Counts { units = new Dictionary<StrikeMissionSpec.Kind, int>() };
			foreach (StrikeMissionSpec.Placement q in current.lines)
			{
				int n = q == p ? nth : q.count;
				if (q.isAlliedGround)
				{
					c.ground += n;
					c.units[q.kind] = (c.units.TryGetValue(q.kind, out int u) ? u : 0) + n;
				}
				else if (q.isAlly)
				{
					c.allies += n;
					if (q.kind == StrikeMissionSpec.Kind.allychopper)
						c.allyChoppers += n;
					else
						c.allyFighters += n;
				}
				else if (q.isAircraft)
				{
					c.slots += n;
					if (q.kind == StrikeMissionSpec.Kind.chopper)
						c.choppers += n;
					else if (q.kind == StrikeMissionSpec.Kind.bomber)
						c.bombers += n;
					else
						c.fighters += n;
				}
				else if (q.kind == StrikeMissionSpec.Kind.truck)
					c.trucks += n;
				if (q == p)
					break;
			}
			nextFighter = c.fighters % 6;
			nextChopper = c.choppers;
			nextBomber = c.bombers;
			nextTruck = c.trucks;
			nextAircraftSlot = c.slots;
			nextAlly = c.allies;
			nextAllyFighter = c.allyFighters;
			nextAllyChopper = c.allyChoppers;
			nextGroundUnit = c.ground;
			groundNumbers.Clear();
			foreach (KeyValuePair<StrikeMissionSpec.Kind, int> u in c.units)
				groundNumbers[u.Key] = u.Value;
		}

		/// <summary>Gives something just made its id and says whose game flies it. Every game gives it the same id.</summary>
		private static void giveSharedId(Projector o, int enemyIndex)
		{
			String id;
			o.isStrikeCraft = o is Aircraft;
			if (o is Aircraft a)
			{
				id = enemyIndex >= 0 ? "B-E" + enemyIndex : "B-A" + a.squadNumber;
				if (flying)
					Client.addSender(id);
				a.role = flying ? OnlineRole.bot : OnlineRole.receiver;
				a.spreadUpdates(enemyIndex >= 0 ? enemyIndex : a.squadNumber);
			}
			else
				id = enemyIndex >= 0 ? "S-E" + enemyIndex : o is MissionObjectBase m && m.isAlliedGround ? "S-A" + m.groundNumber : "S-C";
			Interaction.removeFromObjectTable(id); // one left over from the last game
			o.setID(id);
		}

		/// <summary>Puts in an aircraft the other games have and this one doesn't. Its next update says where it is.</summary>
		private static void placeMissing(String id)
		{
			if (Interaction.objectAt(id) != null || !Int32.TryParse(id.Substring(3), NumberStyles.None, CultureInfo.InvariantCulture, out int number))
				return;
			bool enemy = id[2] == 'E';
			StrikeMissionSpec.Placement line = null;
			int nth = 0;
			lock (sync)
				if (enemy ? gone.Contains(number) || watchDestroyed.Contains(number) || (!watchOnly && !placedIndices.Contains(number) && current.enemyAt(number)?.launchedBy == null) : lostAllies.Contains(number))
					return;
			if (enemy)
			{
				line = current.enemyAt(number);
				nth = line == null ? 0 : number - firstIndexOf(line);
			}
			else
			{
				int n = 0;
				foreach (StrikeMissionSpec.Placement p in current.placements)
				{
					if (!p.isAlly)
						continue;
					if (number <= n + p.count)
					{
						line = p;
						nth = number - n - 1;
						break;
					}
					n += p.count;
				}
			}
			if (line == null || nth < 0 || (enemy ? !line.isAircraft : !line.isAlly))
				return;
			if (!watchOnly && !enemy && line.isWave && elapsedMinutes < line.after)
				return; // its wave is about to come here too
			List<float[]> spots = new List<float[]>(StrikeMissionSpec.positions(line));
			if (enemy)
				lock (sync)
					placedIndices.Add(number); // fighters a carrier launched only come here this way
			if (nth < spots.Count)
				placeOne(Interaction.holderAt(0), line, nth, spots[nth], enemy ? number : -1, new ChopperGroup());
			// An ally that comes in on its own is one that is flying; its next state says if it stands on the ground.
		}
	}
}
