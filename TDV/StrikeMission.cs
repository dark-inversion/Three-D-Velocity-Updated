/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*
* Changes (2026, forum report): mission tanks get endless shells (Tank.armForStrikeMission).
* Changes (2026, forum request): choppers and fighters get their pursue, patrol or flee orders (giveStrikeOrder); the carrier is on the lock list.
* Changes (Dec 2026, forum reports): the refueler flies from the carrier; waves of aircraft arrive at least 10 miles from
* the player (StrikeMissionSpec.clearOf); choppers are numbered (Projector.listNumber).
* Changes (2026, co-op strike): online co-op strikes (Options.Modes.onlineStrike). Every pilot's game runs the same
* mission; enemies are numbered in file order, a destroyed enemy is reported to the server and removed from everyone
* else's game, and the server ends the mission.
* Changes (Dec 31 2026, forum request): a pilot can join a co-op strike under way (StrikePartway.cs).
* Changes (2026, watching a co-op strike): a pilot shot down in a co-op strike stays in it as a spectator, and their game
* keeps running the mission (and, if it allows respawns, lets them come back with Enter after its respawn time) so they hear the kills, Tab then O and the result. A spectator who joins a co-op strike
* follows it from the mission file and what the server says (cmd_strikeProgress, cmd_strikeDestroyed).
* Changes (Dec 2026, forum report): offline, the mission clock stops while the game does (pause, menus).
* Changes (Dec 2026, forum report): the clock keeps running while the player is on the carrier (countStop); ships and tanks
* that arrive to attack a carrier already sunk patrol where it went down.
* Changes (Dec 2026, balancing): every group, with settings or not, keeps track of the pilots its members have seen
* (GroupSight), so that its aircraft can answer a call for help and go for the nearest pilot; online that counts the other pilots too.
* Changes (Dec 2026, balancing): every enemy destroyed is written to the combat log (CombatRecorder.strikeKill).
* Changes (Dec 2026, balancing): what wears the carrier down and what sinks it is written to the combat log too.
* Changes (Dec 30 2026, forum request): allied ground units and ships.
* Changes (Dec 30 2026, player request): how good the enemies are (enemySkill).
* Changes (Dec 30 2026, player request): enemies shot down by their own side aren't counted as the player's.
* Changes (Dec 29 2026, forum request): enemy fighters can fly any jet; allied fighters (StrikeSquad.cs).
* Changes (Dec 30 2026, forum request): allies fly in co-op strikes too, where one game flies the aircraft (StrikeShared.cs).
* Changes (Jan 2 2027, forum request): must kill and don't kill targets (StrikeMissionSpec.Mark).
* Changes (Jan 2 2027, forum request): a goal area and a game over area (StrikeAreas.cs).
* Changes (Jan 2 2027, player request): heavy bombers, supply trucks and enemy carriers (StrikeUnits.cs).
*/
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using BPCSharedComponent.VectorCalculation;

namespace TDV
{
	/// <summary>
	/// Runs a strike mission in the game. The mission is an offline death match (Options.mode is deathMatch, like the
	/// practice range) whose objects come from a mission file instead of a set of computer jets. It ends when
	/// StrikeRules says so. The story mission (Mission.cs) is a different mode and never comes here.
	/// </summary>
	public static partial class StrikeMission
	{
		/// <summary>The mission chosen under Mode selection, flown when a new game starts.</summary>
		public static StrikeMissionSpec current;

		/// <summary>
		/// How good enemy ground targets and ships are in the mission being flown: what the player set for every mission (Options.enemySkill),
		/// or else what the mission says. Online it's always the mission's, which the server sends to every pilot with the
		/// host's choice in it. Normal when no strike mission is being flown.
		/// </summary>
		public static StrikeMissionSpec.Skill enemySkill
		{
			get
			{
				StrikeMissionSpec m = current;
				if (m == null || !Options.isStrikeMission)
					return StrikeMissionSpec.Skill.normal;
				return isOnline ? m.enemySkill : Options.enemySkill ?? m.enemySkill;
			}
		}

		private class Live
		{
			public Projector obj;
			public StrikeMissionSpec.Kind kind;
			public bool attacks;
			public bool patrols;
			public StrikeMissionSpec.Mark mark;
			/// <summary>It has to be destroyed to win.</summary>
			public bool required;
			/// <summary>A fighter an enemy carrier launched.</summary>
			public bool launched;
			/// <summary>A heavy bomber: when it can fire its next cruise missile.</summary>
			public long nextMissileMs;
			/// <summary>The enemy's number in the mission (file order), the same in every pilot's game.</summary>
			public int index;
			/// <summary>Online: the pilot whose game destroyed it, if it wasn't ours.</summary>
			public String remoteBy;
			/// <summary>A co-op strike with allies: everyone has been told it's destroyed.</summary>
			public bool told;
		}

		private class Wave
		{
			public StrikeMissionSpec.Placement placement;
			public bool arrived;
		}

		private static readonly object sync = new object();
		private static Dictionary<String, Live> enemies = new Dictionary<String, Live>();
		private static List<Wave> waves = new List<Wave>();
		private static AircraftCarrier carrier;

		/// <summary>The mission's carrier, or null if it has none (or it was sunk).</summary>
		public static AircraftCarrier missionCarrier
		{
			get { return carrierSunk ? null : carrier; }
		}

		/// <summary>True once the mission's carrier has been sunk, here or (online) in another pilot's game.</summary>
		public static bool isCarrierSunk
		{
			get { return carrierSunk; }
		}
		private static long startedAtMs;
		private static long lastCheckMs;
		private static long lastTickMs; // offline: when the mission last moved, to tell when the game was stopped
		private static int destroyed;
		private static int destroyedByEachOther; // enemies hit by their own side's shots, which fly at whatever is in front
		private static StrikeRules.Outcome outcome;
		private static String failReason; // offline: how a don't kill target was lost or who entered the game over area, for the summary
		private static int endClaimed;
		private static bool warnedAttacker;
		private static bool warnedMinute;
		private static int nextFighter;
		private static int nextChopper;

		// Co-op strike (online).
		[ThreadStatic] private static bool creatingEnemy;
		private static readonly HashSet<int> goneBeforeArrival = new HashSet<int>();
		private static readonly HashSet<int> placedIndices = new HashSet<int>();
		private static readonly ConcurrentQueue<KeyValuePair<int, String>> remoteKills = new ConcurrentQueue<KeyValuePair<int, String>>();
		private static bool reportedCarrier;
		private static volatile bool carrierSunk;
		private static volatile String carrierSunkBy; // online: the pilot whose game sank it, from the server
		private static float carrierDamageOwed; // fractions of a point not yet taken off the carrier
		private static int carrierWarnings; // how many of StrikeRules.CarrierHealthWarnings have been said
		private static bool saidCarrierUnderAttack;

		// Watching a co-op strike. A pilot who was shot down stays to watch, and their game keeps running the mission
		// (downedWatching). A spectator who joined has no mission objects; they follow it from the mission file and
		// the server's reports (watchOnly).
		private static volatile bool downedWatching;
		private static int watchStarted;
		// Coming back after being shot down, as the server says (serverRespawn, on the network thread).
		private static volatile bool respawnKnown; // the server has said when, or that we can't
		private static volatile int respawnsLeft; // -1 for no limit
		private static long respawnAtMs; // when Enter works
		private static volatile bool saidRespawnReady;
		private static volatile bool respawnGranted;
		private static long respawnAskedMs;
		private static bool enterReleased; // so the Enter that closed a menu or sent a chat message isn't taken for a respawn
		private static volatile bool watchOnly;
		private static volatile bool progressKnown;
		private static bool wavesPrimed;
		private static readonly HashSet<int> watchDestroyed = new HashSet<int>();
		private static readonly HashSet<StrikeMissionSpec.Placement> wavesSaid = new HashSet<StrikeMissionSpec.Placement>();
		private static long lastWatchTickMs;

		/// <summary>True while flying an online co-op strike.</summary>
		public static bool isOnline
		{
			get { return Options.mode == Options.Modes.onlineStrike; }
		}

		/// <summary>
		/// True if the rules for computer enemies apply to this object. Offline that is every computer pilot; online
		/// only the mission's own enemies, not the copies of other players' jets (which are computer-flown here too).
		/// Never an allied fighter.
		/// </summary>
		public static bool isMissionEnemy(Projector p)
		{
			if (creatingAlly || (p is MissionObjectBase a && a.isAllied))
				return false;
			if (!Options.isPlayingOnline)
				return true;
			if (creatingEnemy)
				return true; // being made right now, by place()
			if (p == null || p.id == null)
				return false;
			lock (sync)
				return enemies.ContainsKey(p.id);
		}

		/// <summary>
		/// The id another pilot's or spectator's game can find this object by. Each game makes its own copies of a co-op
		/// strike's targets, carrier and refueler, with ids of its own, so those go by what they are instead.
		/// </summary>
		public static String sharedId(Projector p)
		{
			if (p == null || p.id == null)
				return "-";
			if (!isOnline)
				return p.id;
			if (p == carrier)
				return "#carrier";
			if (p == Mission.refueler)
				return "#refueler";
			lock (sync)
				return enemies.TryGetValue(p.id, out Live l) ? "#" + l.index : p.id;
		}

		/// <summary>This game's own id for what sharedId gave, or null if it isn't here.</summary>
		public static String localId(String shared)
		{
			if (String.IsNullOrEmpty(shared) || shared == "-")
				return null;
			if (shared[0] != '#')
				return shared;
			if (!isOnline)
				return null;
			if (shared == "#carrier")
				return missionCarrier?.id;
			if (shared == "#refueler")
				return Mission.refueler?.id;
			if (!Int32.TryParse(shared.Substring(1), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int index))
				return null;
			lock (sync)
				foreach (KeyValuePair<String, Live> e in enemies)
					if (e.Value.index == index)
						return e.Key;
			return null;
		}

		/// <summary>
		/// Online: the server sent the mission for the co-op strike we are joining. Returns false if it can't be read.
		/// </summary>
		public static bool setOnlineMission(String text)
		{
			try
			{
				current = StrikeMissionSpec.parse(text);
			}
			catch (FormatException e)
			{
				System.Diagnostics.Trace.WriteLine("The server's strike mission can't be read: " + e.Message);
				current = null;
			}
			reset();
			resetShared();
			resetPartway();
			lock (sync)
			{
				goneBeforeArrival.Clear();
				placedIndices.Clear();
				watchDestroyed.Clear();
				wavesSaid.Clear();
			}
			downedWatching = false;
			watchStarted = 0;
			clearRespawn();
			watchOnly = false;
			progressKnown = false;
			wavesPrimed = false;
			lastWatchTickMs = 0;
			while (remoteKills.TryDequeue(out _)) { }
			return current != null;
		}

		/// <summary>
		/// Online: the host started the co-op strike. Puts the mission's objects in (our jet is already there), says
		/// the briefing and starts the clock.
		/// </summary>
		public static void startOnline(Holder h)
		{
			if (current == null)
			{
				SapiSpeech.speak("The server's strike mission couldn't be read, so there is nothing to attack. Press Escape to leave.", SapiSpeech.SpeakFlag.interruptable);
				return;
			}
			beginOnline(h);
			if (joinedPartway)
			{
				SapiSpeech.speak(StrikeRules.partwayBriefing(current, elapsedMinutes, goneAtJoining, lostAtJoining, requiredGoneAtJoining) + briefingText() + StrikeRules.respawnBriefing(current), SapiSpeech.SpeakFlag.interruptable);
				return; // the clock is the server's
			}
			SapiSpeech.speak(briefingText() + StrikeRules.respawnBriefing(current), SapiSpeech.SpeakFlag.interruptable);
			startClock();
		}

		/// <summary>Puts a co-op strike's objects in, without the briefing.</summary>
		private static void beginOnline(Holder h)
		{
			lock (tickGuard)
			{ // a tick in between would find half a mission
				String sunkBy = carrierSunkBy; // the carrier can have gone down before we got here
				reset();
				carrierSunkBy = sunkBy;
				chooseFlyer();
				takeStanding();
				placeAll(h);
				if (!joinedPartway)
					startClock();
				begun = true;
			}
		}

		/// <summary>Online: another pilot's game destroyed enemy number <paramref name="index"/>. Called on the network thread.</summary>
		public static void remoteDestroyed(int index, String pilot)
		{
			remoteKills.Enqueue(new KeyValuePair<int, String>(index, pilot));
		}

		/// <summary>
		/// True if the player's jet, going down now in a co-op strike, can stay in it to watch: the server keeps
		/// shot-down pilots in the strike (older servers send them back to the hangar instead).
		/// </summary>
		public static bool canWatchAfterDown
		{
			get { return isOnline && current != null && Client.serverHasStrikeWatch && Client.hostStartedGame && Options.entryMode != 1; }
		}

		/// <summary>True once the player was shot down in this co-op strike and is watching the rest of it.</summary>
		public static bool isWatchingAfterDown
		{
			get { return downedWatching; }
		}

		/// <summary>
		/// The player's jet is going down (from Aircraft.hit, before its damage drops): from now on the game treats them
		/// as a spectator, so it doesn't end when their jet does. Their game keeps running the mission.
		/// </summary>
		public static void beginWatchingAfterDown()
		{
			downedWatching = true;
			leftAreas();
			Options.entryMode = 1;
		}

		/// <summary>
		/// The player's jet has gone (from Interaction.kill): tells the server they're watching now, and starts the
		/// spectator keys. Once only.
		/// </summary>
		public static void watchAfterDown()
		{
			if (!downedWatching || Interlocked.Exchange(ref watchStarted, 1) != 0)
				return;
			if (Interaction.isGameFinished())
				return; // the strike ended as the jet went down; the game is already on its way back to the hangar
						// The message after a crash mutes the game, which was over by then. Now it goes on, so it has to be heard again
						// (forum report, Dec 2026: sometimes no sounds at all while watching, or in the new jet after a respawn).
			Interaction.unmuteAllObjects();
			// A refueler or carrier landing we had asked for is off.
			Mission.refueler?.uncall();
			missionCarrier?.abort();
			clearRespawn();
			Client.sendCommand(CSCommon.cmd_strikeWatch); // if the mission has respawns, the answer is cmd_strikeRespawn
			Interaction.startSpectatorMode("You were shot down. You're watching the rest of your flight: L chooses whose jet you hear, Tab then O gives the mission status, and Escape takes you back to the hangar.");
		}

		private static void clearRespawn()
		{
			respawnKnown = false;
			respawnsLeft = 0;
			saidRespawnReady = false;
			respawnGranted = false;
			respawnAskedMs = 0;
			enterReleased = false;
		}

		/// <summary>
		/// The server says whether and when we can come back (cmd_strikeRespawn). Called on the network thread.
		/// <paramref name="status"/> is the server's StrikeRespawnStatus: 0 still down, 1 we're back.
		/// </summary>
		public static void serverRespawn(byte status, int seconds, int left)
		{
			if (!downedWatching)
				return;
			respawnsLeft = left;
			if (status == 1)
			{
				respawnGranted = true; // the spectator loop makes the new jet
				return;
			}
			Interlocked.Exchange(ref respawnAtMs, Environment.TickCount64 + Math.Max(0, seconds) * 1000L);
			respawnKnown = true;
			saidRespawnReady = left == 0 || seconds <= 0;
			say(StrikeRules.respawnText(seconds, left, PhoneEditing.on));
		}

		private static int secondsToRespawn
		{
			get { return (int)Math.Ceiling(Math.Max(0, Interlocked.Read(ref respawnAtMs) - Environment.TickCount64) / 1000.0); }
		}

		/// <summary>
		/// The respawn part of the spectator loop: says when Enter will bring us back, and asks the server when it's
		/// pressed. True once the server has agreed. <paramref name="enterHeld"/> is whether Enter is down;
		/// <paramref name="wasBusy"/> is true if a menu or text box was open since the last call.
		/// </summary>
		public static bool respawnTick(bool enterHeld, bool wasBusy)
		{
			if (!downedWatching)
				return false;
			if (respawnGranted)
				return true;
			bool pressed = enterHeld && enterReleased && !wasBusy;
			enterReleased = !enterHeld;
			if (!respawnKnown)
				return false; // no respawns in this mission, or an older server
			int seconds = secondsToRespawn;
			if (seconds <= 0 && !saidRespawnReady)
			{
				saidRespawnReady = true;
				say(StrikeRules.respawnText(0, respawnsLeft, PhoneEditing.on));
			}
			if (!pressed)
				return false;
			if (respawnsLeft == 0 || seconds > 0)
			{
				say(StrikeRules.respawnText(seconds, respawnsLeft, PhoneEditing.on));
				return false;
			}
			long now = Environment.TickCount64;
			if (respawnAskedMs != 0 && now - respawnAskedMs < 3000)
				return false; // asked already; the answer is on its way
			respawnAskedMs = now;
			Client.sendCommand(CSCommon.cmd_strikeRespawn);
			return false;
		}

		/// <summary>
		/// Our new jet is ready: we're a pilot again, and going down again works as it did the first time. Returns what to say.
		/// </summary>
		public static String respawned()
		{
			int left = respawnsLeft;
			Options.entryMode = 0;
			downedWatching = false;
			Interlocked.Exchange(ref watchStarted, 0);
			clearRespawn();
			return "You're back on the runway with a new jet."
				+ (left == 0 ? " That was your last respawn." : left > 0 ? $" You have {left} {(left == 1 ? "respawn" : "respawns")} left." : "");
		}

		/// <summary>
		/// A spectator who joined a co-op strike: once it has started, follow it from the mission file and what the
		/// server says. Returns what to say first, or null if there is no mission to follow.
		/// </summary>
		public static String startWatchingOnly()
		{
			if (!isOnline || current == null)
				return null;
			startClock();
			watchOnly = true;
			if (Client.serverHasStrikeWatch)
				Client.sendCommand(CSCommon.cmd_strikeProgress); // the clock and what's gone come back as cmd_strikeProgress
			else
				progressKnown = true; // an older server can't say; count from now
			return "You're watching the strike mission " + current.name + ". " + StrikeRules.goalText(current, true)
				+ " L chooses whose jet you hear, Tab then O gives the mission status, and Escape takes you back to the hangar.";
		}

		/// <summary>The server says how the strike we're watching stands. Called on the network thread.</summary>
		public static void serverProgress(int elapsedMs, List<int> destroyedSoFar)
		{
			lock (sync)
			{
				foreach (int i in destroyedSoFar)
					watchDestroyed.Add(i);
				startedAtMs = Environment.TickCount64 - Math.Max(0, elapsedMs);
			}
			progressKnown = true;
		}

		/// <summary>
		/// Keeps a watched co-op strike going while there is no jet of our own to do it: called over and over by the
		/// spectator loop. A shot-down pilot's game runs the mission as before; a spectator who joined hears the kills,
		/// waves and the clock warning.
		/// </summary>
		public static void spectatorTick()
		{
			if (!isOnline || current == null)
				return;
			long now = Environment.TickCount64;
			if (now - lastWatchTickMs < Common.intervalMS)
				return;
			lastWatchTickMs = now;
			if (downedWatching)
			{
				tick(null);
				return;
			}
			sharedTick(); // the copies of the allies and enemy aircraft
			if (!watchOnly || !progressKnown)
				return; // the kills wait in the queue until we know what had gone before we joined
			double minutes = elapsedMinutes;
			while (remoteKills.TryDequeue(out KeyValuePair<int, String> k))
			{
				StrikeMissionSpec.Placement p = StrikeRules.enemyAt(current, k.Key);
				int left;
				lock (sync)
				{
					if (p == null || !watchDestroyed.Add(k.Key))
						continue;
					left = current.requiredCount - current.requiredAmong(watchDestroyed);
				}
				Live copy = null;
				lock (sync)
					foreach (Live l in enemies.Values)
						if (l.index == k.Key)
							copy = l;
				if (copy != null)
				{
					copy.told = true;
					destroyCopy(copy);
				}
				CombatRecorder.strikeKill(String.IsNullOrEmpty(k.Value) ? "Nobody" : k.Value, p.kind);
				say((String.IsNullOrEmpty(k.Value) ? "" : Common.pilotWithJet(k.Value) + ": ") + StrikeRules.destroyedText(current, p.mark, p.kind, left));
			}
			List<StrikeMissionSpec.Placement> arrived = new List<StrikeMissionSpec.Placement>();
			lock (sync)
			{
				foreach (StrikeMissionSpec.Placement p in current.lines)
					if (p.isWave && !p.isFriendly && p.after <= minutes && !(p.launchedBy != null && watchDestroyed.Contains(firstIndexOf(p.launchedBy))) && wavesSaid.Add(p))
						arrived.Add(p);
			}
			if (!wavesPrimed)
			{
				wavesPrimed = true; // waves that came before we started watching aren't news
				arrived.Clear();
			}
			foreach (StrikeMissionSpec.Placement p in arrived)
				say(StrikeRules.waveText(p));
			if (current.goalArea != null && !saidObjectivesDone && current.goal != StrikeMissionSpec.Goal.escort)
			{ // only the pilots' games know how far the convoy is
				int toDo;
				lock (sync)
					toDo = current.requiredCount - current.requiredAmong(watchDestroyed);
				if (StrikeRules.objectivesDone(current, toDo, minutes))
				{
					saidObjectivesDone = true;
					say("Objectives complete. Now the pilots have to reach the goal area.");
				}
			}
			if (!warnedMinute && current.timeLimit >= 2f && current.timeLimit - minutes <= 1.0 && current.timeLimit - minutes > 0)
			{
				warnedMinute = true;
				say("One minute left.");
			}
		}

		/// <summary>Removes the enemies other pilots destroyed. On the game thread, from tick().</summary>
		private static void applyRemoteKills()
		{
			while (remoteKills.TryDequeue(out KeyValuePair<int, String> k))
			{
				Live found = null;
				lock (sync)
				{
					foreach (Live l in enemies.Values)
						if (l.index == k.Key)
						{
							found = l;
							break;
						}
					if (found == null)
					{
						if (!placedIndices.Contains(k.Key))
							goneBeforeArrival.Add(k.Key); // a wave that hasn't come in here yet
						continue;
					}
					found.remoteBy = k.Value;
				}
				if (found.obj.damage > 0)
					found.obj.hit(found.obj.damage + 1, Interaction.Cause.destroyedByWeapon);
			}
		}

		/// <summary>True if the running mission is at night (short radar).</summary>
		public static bool isNight
		{
			get { return Options.isStrikeMission && current != null && current.night; }
		}

		/// <summary>The missions that come with the game, easiest first.</summary>
		public static List<StrikeMissionSpec> builtIn()
		{
			List<StrikeMissionSpec> list = new List<StrikeMissionSpec>();
			Assembly a = typeof(StrikeMission).Assembly;
			foreach (String res in a.GetManifestResourceNames())
			{
				if (!res.StartsWith("missions/") || !res.EndsWith(StrikeMissionSpec.Extension))
					continue;
				try
				{
					using (Stream s = a.GetManifestResourceStream(res))
					using (StreamReader r = new StreamReader(s))
					{
						StrikeMissionSpec m = StrikeMissionSpec.parse(r.ReadToEnd());
						m.source = res.Substring("missions/".Length);
						list.Add(m);
					}
				}
				catch (Exception e)
				{
					System.Diagnostics.Trace.WriteLine("Built-in mission " + res + " didn't load: " + e.Message);
				}
			}
			list.Sort((x, y) => x.difficulty != y.difficulty ? x.difficulty.CompareTo(y.difficulty)
				: String.Compare(x.source, y.source, StringComparison.Ordinal));
			return list;
		}

		/// <summary>The folder where the player's own and shared missions are kept.</summary>
		public static String userFolder
		{
			get { return Path.Combine(Addendums.File.appPath, "missions"); }
		}

		/// <summary>
		/// The player's own missions (from the mission editor, or files someone shared) in <see cref="userFolder"/>.
		/// A file that doesn't read is listed in <paramref name="problems"/> instead.
		/// </summary>
		public static List<StrikeMissionSpec> userMissions(List<String> problems)
		{
			List<StrikeMissionSpec> list = new List<StrikeMissionSpec>();
			try
			{
				if (!Directory.Exists(userFolder))
					return list;
				String[] files = Directory.GetFiles(userFolder, "*" + StrikeMissionSpec.Extension);
				Array.Sort(files, StringComparer.OrdinalIgnoreCase);
				foreach (String f in files)
				{
					try
					{
						StrikeMissionSpec m = StrikeMissionSpec.parse(File.ReadAllText(f));
						m.source = f;
						list.Add(m);
					}
					catch (Exception e)
					{
						problems?.Add(Path.GetFileName(f) + ": " + e.Message);
					}
				}
			}
			catch (Exception e)
			{
				problems?.Add(e.Message);
			}
			return list;
		}

		/// <summary>The number of the first enemy in this placement (enemies are numbered in file order).</summary>
		private static int firstIndexOf(StrikeMissionSpec.Placement p)
		{
			return current.firstIndexOf(p);
		}

		/// <summary>Clears what is left of the last mission. Called as a new one is set up.</summary>
		private static void reset()
		{
			lock (sync)
			{
				enemies = new Dictionary<String, Live>();
				waves = new List<Wave>();
			}
			carrier = null;
			resetAllies();
			destroyed = 0;
			destroyedByEachOther = 0;
			outcome = StrikeRules.Outcome.none;
			failReason = null;
			resetAreas();
			endClaimed = 0;
			warnedAttacker = false;
			warnedMinute = false;
			nextFighter = 0;
			nextChopper = 0;
			nextAircraftSlot = 0;
			groupLive = new Dictionary<int, GroupLive>();
			stations = new Dictionary<int, GroupTactics.Station>();
			sights = new Dictionary<int, GroupSight>();
			lastCheckMs = 0;
			reportedCarrier = false;
			carrierSunk = false;
			carrierSunkBy = null;
			carrierDamageOwed = 0f;
			carrierWarnings = 0;
			saidCarrierUnderAttack = false;
			resetUnits();
		}

		/// <summary>Online: another pilot's game sank the carrier (cmd_strikeCarrierReached from the server). Network thread.</summary>
		public static void remoteCarrierSunk(String pilot)
		{
			carrierSunkBy = pilot ?? "";
		}

		/// <summary>
		/// Puts the player's jet and the mission's objects into the game. Called by Common when a strike mission
		/// game starts, in place of adding computer jets.
		/// </summary>
		public static void populate(Holder h, Track t)
		{
			reset();
			Aircraft player = new Aircraft(0, 1500, "o", false, t);
			h.add(player);
			Mission.player = (MissionObjectBase)Interaction.objectAt(player.id);
			placeAll(h);
		}

		/// <summary>The mission's objects, carrier first; waves wait for their time.</summary>
		private static void placeAll(Holder h)
		{
			// The carrier goes in first, so attackers know where to head.
			List<StrikeMissionSpec.Placement> order = new List<StrikeMissionSpec.Placement>(current.lines);
			order.Sort((a, b) => (b.kind == StrikeMissionSpec.Kind.carrier).CompareTo(a.kind == StrikeMissionSpec.Kind.carrier));
			foreach (StrikeMissionSpec.Placement p in order)
			{
				if (p.isWave)
				{
					bool here = joinedPartway && elapsedMinutes >= p.after; // it came before we did
					lock (sync)
						waves.Add(new Wave { placement = p, arrived = here });
					if (here && p.launchedBy != null)
						placeLaunched(h, p);
					else if (here)
						placeNear(h, p, Mission.player);
					continue;
				}
				place(h, p);
			}
			addServices(h);
			if (!joinedPartway)
				startedAtMs = Environment.TickCount64;
		}

		/// <summary>
		/// The mission's mid-air refueler, if it has refuels (Dec 2026). It waits out of sight until a pilot calls it.
		/// Online each pilot's game has its own, like the carrier; the server never hears of it.
		/// </summary>
		private static void addServices(Holder h)
		{
			Mission.refueler = null;
			Mission.refuelCount = 0;
			if (current.refuels <= 0)
				return;
			// It flies off the carrier when the mission has one (forum request, Dec 2026); otherwise it is parked 20 miles
			// south-west of the runway, off the sector map, where nothing is fighting.
			MidAirRefueler r = carrier != null ? new MidAirRefueler(carrier.x, carrier.y) : new MidAirRefueler(-14f, -14f);
			if (r.id == null)
				r.setID(); // online, objects wait for an id from the server; this one exists only here
			h.add(r);
			Mission.refueler = r;
		}

		/// <summary>Refueler calls left after this many were used: 0 if the mission has no refueler or it was lost.</summary>
		public static int refuelerCallsLeft(int callsUsed)
		{
			if (current == null)
				return 0;
			// A spectator's game may have no refueler of its own, which doesn't mean the pilot's is lost.
			MidAirRefueler r = Mission.refueler;
			if (r != null && (r.isRequestedTerminated || r.damage <= 0))
				return 0;
			return StoryCalls.refuelerCallsLeft(callsUsed, current.refuels);
		}

		/// <summary>True if the mission lets pilots call the refueler and some calls are left.</summary>
		public static bool canCallRefueler
		{
			get
			{
				return current != null && current.refuels > 0 && Mission.refueler != null
					&& !Mission.refueler.isRequestedTerminated && Mission.refueler.damage > 0 && Mission.refuelCount < current.refuels;
			}
		}

		/// <summary>True if the mission lets pilots land on its carrier, and the carrier is still afloat.</summary>
		public static bool canLandOnCarrier
		{
			get { return current != null && current.carrierLanding && carrier != null && !carrier.isRequestedTerminated && carrier.damage > 0; }
		}

		private static void place(Holder h, StrikeMissionSpec.Placement p)
		{
			placeNear(h, p, null);
		}

		/// <summary>Places objects; a wave of aircraft is kept at least WaveClearMiles from arrivingNear (the player), if given.</summary>
		private static void placeNear(Holder h, StrikeMissionSpec.Placement p, Projector arrivingNear)
		{
			int index = firstIndexOf(p), nth = 0;
			ChopperGroup group = new ChopperGroup(); // one for each line that arrives; only realistic choppers use it
			foreach (float[] spot in StrikeMissionSpec.positions(p))
			{
				float[] pos = spot;
				// A wave of choppers or fighters that would appear right on top of the player (who may well be over the
				// spot the mission maker chose) comes in from further out, so it can be heard flying in (forum report, Dec 2026).
				if (p.isAircraft && arrivingNear != null)
					pos = StrikeMissionSpec.clearOf(spot[0], spot[1], arrivingNear.x, arrivingNear.y, StrikeMissionSpec.WaveClearMiles);
				int mine = p.isFriendly ? -1 : index++, place = nth++;
				lock (sync)
				{
					if (mine >= 0)
						placedIndices.Add(mine);
					if (mine >= 0 && goneBeforeArrival.Remove(mine))
						continue; // another pilot already destroyed it
				}
				if (joinedPartway && isLostAlly(p, place))
					continue;
				placeOne(h, p, place, pos, mine, group);
			}
		}

		/// <summary>Places one object: number <paramref name="nth"/> of its line, and enemy number <paramref name="index"/>, or -1.</summary>
		private static void placeOne(Holder h, StrikeMissionSpec.Placement p, int nth, float[] pos, int index, ChopperGroup group)
		{
			if (isShared || joinedPartway) // so that they are called the same as in the other pilots' games
				countTo(p, nth);
			Projector o;
			creatingEnemy = !p.isFriendly;
			try
			{
				o = create(p, pos[0], pos[1], group);
				if (o == null)
					return;
				o.strikeGroup = p.group;
				o.strikeMark = p.mark;
				if (!p.isFriendly)
					((MissionObjectBase)o).armForSkill();
				if (isShared)
					giveSharedId(o, index); // the same in every pilot's game
				else if (o.id == null)
					o.setID(); // online, objects wait for an id from the server; the mission's own exist only here
				h.add(o);
			}
			finally
			{
				creatingEnemy = false;
			}
			if (p.isAlly)
				addAlly((Aircraft)o);
			if (p.isAlliedGround)
				addAlliedGround((MissionObjectBase)o, p.kind);
			if (!p.isFriendly)
				lock (sync)
					enemies[o.id] = new Live { obj = o, kind = p.kind, mark = p.mark, required = current.isRequired(p), attacks = current.attacksCarrier(p), patrols = !p.isAircraft && p.destination == null && (p.patrol > 0f || (current.attacksCarrier(p) && carrierSunk)), index = index, launched = p.launchedBy != null };
			if (o is EnemyCarrier ship && isOnline)
				ship.tellHit = amount => Client.sendData(CSCommon.buildCMDString(CSCommon.cmd_strikeArea, CSCommon.area_carrierHit, (short)index, (short)Math.Min(amount, EnemyCarrier.MostFromOneHit)));
		}

		// ---- Groups (Dec 2026): see GroupTactics for the rules. ----

		/// <summary>What is remembered about a group from one look to the next. Only tick() touches it.</summary>
		private class GroupLive
		{
			public bool hasHome;
			public float homeX, homeY;
			/// <summary>The pilots its members have seen: when the call went out, and until when the group knows of them.</summary>
			public Dictionary<Projector, long[]> sightings = new Dictionary<Projector, long[]>();
			public bool provoked;
			public int lastCount;
			public long lastHealth;
			public bool routed;
			public float routeX, routeY;
		}

		private static Dictionary<int, GroupLive> groupLive = new Dictionary<int, GroupLive>();
		/// <summary>Where each group's aircraft should be, worked out twice a second. Replaced whole, never changed.</summary>
		private static volatile Dictionary<int, GroupTactics.Station> stations = new Dictionary<int, GroupTactics.Station>();
		private static int nextAircraftSlot;

		/// <summary>The pilots in the game, and which of them a group knows of. Replaced whole, never changed.</summary>
		public sealed class GroupSight
		{
			/// <summary>Every pilot still flying: this game's own, and online the other pilots' jets.</summary>
			public Projector[] pilots;
			/// <summary>
			/// For each pilot, the seconds since a member of the group called them out, or -1 if the group doesn't know
			/// of them (GroupTactics.Contact).
			/// </summary>
			public float[] calledSecondsAgo;
		}

		private static volatile Dictionary<int, GroupSight> sights = new Dictionary<int, GroupSight>();

		/// <summary>What a group knows of the pilots, worked out twice a second. False for a group with nobody left.</summary>
		public static bool groupSight(int group, out GroupSight sight)
		{
			return sights.TryGetValue(group, out sight);
		}

		/// <summary>
		/// The pilots still flying: this game's own and any allied fighters and choppers, and in a co-op strike the other
		/// pilots' jets. Someone on the ground only counts while nobody is in the air.
		/// </summary>
		private static List<Projector> pilotsUp(Projector local)
		{
			List<Projector> list = new List<Projector>();
			foreach (Aircraft a in livingAllies())
				if (a.damage > 0 && !a.isRequestedTerminated && !a.isLanded())
					list.Add(a);
			if (local != null && local.damage > 0 && !local.isRequestedTerminated && (list.Count == 0 || !local.isLanded()))
				list.Insert(0, local);
			if (!isOnline)
				return list;
			List<Projector> all = Interaction.getNonterminatedObjects();
			if (all != null)
				foreach (Projector o in all)
					if (isOtherPilot(o) && o.damage > 0 && !ReferenceEquals(o, local))
						list.Add(o);
			return list;
		}

		/// <summary>
		/// A member of the group has seen this pilot. If the group didn't know of them, that is a call for help, and
		/// each of its aircraft answers when its pilot's rank says (PilotSkill.callResponseSeconds).
		/// </summary>
		private static void noteSighting(GroupLive g, Projector pilot, long now)
		{
			long[] s;
			if (!g.sightings.TryGetValue(pilot, out s) || now >= s[1])
				g.sightings[pilot] = s = new long[] { now, 0 };
			s[1] = now + GroupTactics.AlertSeconds * 1000L;
		}

		/// <summary>
		/// An aircraft in a group with settings takes its orders from the group, not from its own line: on its own it
		/// just chases, which is also what it does for the moment before the group has been looked at.
		/// </summary>
		private static StrikeOrders.AircraftOrder orderFor(StrikeMissionSpec.Placement p)
		{
			return current != null && current.planFor(p.group) != null ? StrikeOrders.AircraftOrder.pursue : p.order;
		}

		/// <summary>Where a group's aircraft should be now. False for a group without settings, or with nobody left.</summary>
		public static bool groupStation(int group, out GroupTactics.Station station)
		{
			return stations.TryGetValue(group, out station);
		}

		/// <summary>The square a group's tanks and ships drive once they reach the place they were sent, in miles across.</summary>
		public const float GroupHoldSquareMiles = 2f;

		/// <summary>
		/// Looks at every group: which pilots its members have seen, or been hit by (GroupSight), and for a group with
		/// settings where its ground objects are and so where its aircraft should be (GroupTactics.Station). Sends the
		/// tanks and ships of a group that goes for a sector, or protects a sector or another group, to that place.
		/// </summary>
		private static void updateGroups(Projector pilot, long now)
		{
			if (current == null)
				return;
			Dictionary<int, List<Live>> members = new Dictionary<int, List<Live>>();
			lock (sync)
				foreach (Live l in enemies.Values)
				{
					if (l.obj == null || l.obj.strikeGroup <= 0 || l.obj.damage <= 0 || l.obj.isRequestedTerminated)
						continue;
					List<Live> list;
					if (!members.TryGetValue(l.obj.strikeGroup, out list))
						members[l.obj.strikeGroup] = list = new List<Live>();
					list.Add(l);
				}
			// Where each group is: the middle of its ground objects, or of its aircraft if it has none.
			Dictionary<int, float[]> anchors = new Dictionary<int, float[]>();
			foreach (KeyValuePair<int, List<Live>> m in members)
				anchors[m.Key] = middle(m.Value, l => !(l.obj is Aircraft)) ?? middle(m.Value, l => true);

			// What one member sees, all know, though each aircraft takes its time to answer. A radar station sees much further.
			List<Projector> pilots = pilotsUp(pilot);
			Dictionary<int, GroupSight> seenBy = new Dictionary<int, GroupSight>();
			foreach (KeyValuePair<int, List<Live>> m in members)
			{
				List<Live> list = m.Value;
				GroupLive g;
				if (!groupLive.TryGetValue(m.Key, out g))
					groupLive[m.Key] = g = new GroupLive();
				float spot = list.Exists(l => l.obj is RadarTower) ? GroupTactics.RadarSpotMiles : GroupTactics.SpotMiles;
				foreach (Projector p in pilots)
					if (list.Exists(l => Degrees.getDistanceBetween(l.obj.x, l.obj.y, p.x, p.y) <= spot))
						noteSighting(g, p, now);
				long health = 0;
				foreach (Live l in list)
					health += l.obj.damage;
				if (g.lastCount > 0 && (list.Count < g.lastCount || (list.Count == g.lastCount && health < g.lastHealth)))
				{
					// One of them was hit or lost: the group takes it to be the pilot nearest to it.
					g.provoked = true;
					float[] at = anchors[m.Key];
					Projector by = null;
					foreach (Projector p in pilots)
						if (by == null || Degrees.getDistanceBetween(at[0], at[1], p.x, p.y) < Degrees.getDistanceBetween(at[0], at[1], by.x, by.y))
							by = p;
					if (by != null)
						noteSighting(g, by, now);
				}
				g.lastCount = list.Count;
				g.lastHealth = health;
				foreach (Projector old in new List<Projector>(g.sightings.Keys))
					if (now >= g.sightings[old][1])
						g.sightings.Remove(old);
				GroupSight sight = new GroupSight { pilots = pilots.ToArray(), calledSecondsAgo = new float[pilots.Count] };
				for (int i = 0; i < pilots.Count; i++)
				{
					long[] s;
					sight.calledSecondsAgo[i] = g.sightings.TryGetValue(pilots[i], out s) ? (now - s[0]) / 1000f : -1f;
				}
				seenBy[m.Key] = sight;
			}
			sights = seenBy;

			Dictionary<int, GroupTactics.Station> result = new Dictionary<int, GroupTactics.Station>();
			foreach (GroupPlan plan in current.groupPlans.Values)
			{
				List<Live> list;
				if (plan.stance == GroupStance.none || !members.TryGetValue(plan.number, out list))
					continue;
				GroupLive g = groupLive[plan.number];
				float[] anchor = anchors[plan.number];
				if (!g.hasHome)
				{
					g.hasHome = true;
					g.homeX = anchor[0];
					g.homeY = anchor[1];
				}
				bool ground = list.Exists(l => !(l.obj is Aircraft));
				float[] movers = middle(list, l => takesRoute(l.obj));
				// Its own ground objects if it has any; a group of aircraft alone stays where it started.
				float[] own = ground ? anchor : new float[] { g.homeX, g.homeY };

				GroupTactics.Station s = new GroupTactics.Station();
				s.stance = plan.stance;
				s.alerted = g.sightings.Count > 0; // each aircraft goes by what it knows itself (Aircraft.pickGroupPilot)
				s.provoked = g.provoked;
				float[] sendTo = null; // where its tanks and ships are sent, if anywhere
				float sx = 0f, sy = 0f;
				bool sector = plan.objective == GroupObjective.sector && SectorMath.tryParseCenter(plan.sector, out sx, out sy);
				switch (plan.stance)
				{
					case GroupStance.offensive:
						{
							Projector victim = plan.objective == GroupObjective.carrier ? attackTarget(anchor[0], anchor[1]) : null; // the carrier, or the convoy
							float[] target = victim != null ? new float[] { victim.x, victim.y }
								: sector ? new float[] { sx, sy } : null;
							if (target == null)
							{
								s.chasesPilots = true; // the pilots are the target, or the carrier is gone
								break;
							}
							// With tanks or ships on the way there, the aircraft stay over them; alone, they fly straight to it.
							s.tethered = movers != null;
							s.x = movers != null ? movers[0] : target[0];
							s.y = movers != null ? movers[1] : target[1];
							if (sector)
								sendTo = target;
							break;
						}
					case GroupStance.defensive:
						{
							float[] other;
							float[] protects = sector ? new float[] { sx, sy }
								: plan.objective == GroupObjective.group && anchors.TryGetValue(plan.otherGroup, out other) ? other : own;
							s.tethered = true;
							s.x = protects[0];
							s.y = protects[1];
							if (!ReferenceEquals(protects, own))
								sendTo = protects;
							break;
						}
					default:
						s.tethered = true;
						s.x = own[0];
						s.y = own[1];
						break;
				}
				result[plan.number] = s;

				// Send the tanks and ships; again whenever the place has moved a mile (a group they protect drives on).
				if (sendTo != null && movers != null
					&& (!g.routed || Degrees.getDistanceBetween(g.routeX, g.routeY, sendTo[0], sendTo[1]) > 1f))
				{
					g.routed = true;
					g.routeX = sendTo[0];
					g.routeY = sendTo[1];
					lock (sync)
						foreach (Live l in list)
							if (takesRoute(l.obj))
							{
								((MissionObjectBase)l.obj).instructions = squareRoute(sendTo[0] - GroupHoldSquareMiles / 2f,
									sendTo[1] - GroupHoldSquareMiles / 2f, GroupHoldSquareMiles);
								l.patrols = true;
							}
				}
			}
			stations = result;
		}

		/// <summary>The middle of the objects that pass, or null if none do.</summary>
		private static float[] middle(List<Live> list, Predicate<Live> which)
		{
			float x = 0f, y = 0f;
			int n = 0;
			foreach (Live l in list)
				if (which(l))
				{
					x += l.obj.x;
					y += l.obj.y;
					n++;
				}
			return n == 0 ? null : new float[] { x / n, y / n };
		}

		/// <summary>
		/// The enemies of a group that are in the game and still alive, for group tactics. Members in a wave that
		/// hasn't arrived aren't there yet. Empty for group 0 (no group).
		/// </summary>
		public static List<Projector> groupMembers(int group)
		{
			List<Projector> list = new List<Projector>();
			if (group <= 0)
				return list;
			lock (sync)
				foreach (Live l in enemies.Values)
					if (l.obj != null && l.obj.strikeGroup == group && l.obj.damage > 0 && !l.obj.isRequestedTerminated)
						list.Add(l.obj);
			return list;
		}

		private static Projector create(StrikeMissionSpec.Placement p, float x, float y, ChopperGroup group)
		{
			switch (p.kind)
			{
				case StrikeMissionSpec.Kind.sam:
					return new SAM(x, y);
				case StrikeMissionSpec.Kind.tower:
					return new GuardTower(x, y);
				case StrikeMissionSpec.Kind.radar:
					return new RadarTower(x, y, false);
				case StrikeMissionSpec.Kind.tank:
					{
						Tank t = new Tank(x, y, route(p, x, y));
						t.armForStrikeMission();
						return t;
					}
				case StrikeMissionSpec.Kind.battleship:
					return new BattleShip(x, y, route(p, x, y));
				case StrikeMissionSpec.Kind.chopper:
					{
						Chopper c = new Chopper(x, y);
						c.listNumber = ++nextChopper; // "Chopper 3", as fighters are numbered (forum request)
						if (p.realistic)
							c.flyRealistically(group);
						c.giveStrikeOrder(orderFor(p), p.patrol);
						c.pilotRank = p.rank;
						c.strikeSlot = nextAircraftSlot++;
						return c;
					}
				case StrikeMissionSpec.Kind.fighter:
					{
						nextFighter = nextFighter % 6 + 1;
						Aircraft f = new Aircraft(0, 1500, "f" + nextFighter, true, new Track(Options.currentTrack));
						f.x = x;
						f.y = y;
						f.flyJet(p.jet);
						f.startAtHeight(p.launchedBy != null ? EnemyCarrier.LaunchFeet : 15000f);
						f.giveStrikeOrder(orderFor(p), p.patrol);
						f.pilotRank = p.rank;
						f.strikeSlot = nextAircraftSlot++;
						return f;
					}
				case StrikeMissionSpec.Kind.bomber:
					return createBomber(p, x, y);
				case StrikeMissionSpec.Kind.truck:
					{
						Truck t = new Truck(x, y, route(p, x, y));
						t.listNumber = ++nextTruck;
						sendTruck(t, p);
						return t;
					}
				case StrikeMissionSpec.Kind.enemycarrier:
					return new EnemyCarrier(x, y, route(p, x, y));
				case StrikeMissionSpec.Kind.ally:
				case StrikeMissionSpec.Kind.allychopper:
					return createAlly(p, x, y);
				case StrikeMissionSpec.Kind.allysam:
				case StrikeMissionSpec.Kind.allytower:
				case StrikeMissionSpec.Kind.allytank:
				case StrikeMissionSpec.Kind.allybattleship:
				case StrikeMissionSpec.Kind.allytruck:
					return createAlliedGround(p, x, y);
				case StrikeMissionSpec.Kind.carrier:
					{
						AircraftCarrier c = new AircraftCarrier(x, y);
						c.neutralizeSpeed(0f); // at anchor, so there is a fixed point to defend
						c.showInList = true; // on the lock list, so the player can check where it is (your weapons won't fire at it)
						carrier = c;
						CombatRecorder.carrierPlaced();
						return c;
					}
			}
			return null;
		}

		/// <summary>
		/// The route a tank or battleship drives: to the carrier if it attacks, round a square if it patrols, or
		/// round its own spot.
		/// </summary>
		private static Instructions route(StrikeMissionSpec.Placement p, float x, float y)
		{
			Instructions i = new Instructions();
			bool attacks = current != null ? current.attacksCarrier(p) : p.attacks; // its own line, or its group's settings
			if (attacks && carrier != null && carrierSunk)
			{
				return squareRoute(carrier.x, carrier.y, AfterCarrierPatrolMiles); // too late to attack it
			}
			else if (attacks && carrier != null)
			{
				i.addNode(true, carrier.x, carrier.y);
			}
			else if (p.patrol > 0f)
			{
				i.addNode(true, x + p.patrol, y);
				i.addNode(true, x + p.patrol, y + p.patrol);
				i.addNode(true, x, y + p.patrol);
				i.addNode(true, x, y);
			}
			else
				i.addNode(true, x, y);
			return i;
		}

		/// <summary>Starts the mission clock. Called once the briefing has been said.</summary>
		public static void startClock()
		{
			startedAtMs = Environment.TickCount64;
			lastTickMs = 0;
		}

		/// <summary>
		/// Counts the time since the mission last moved on the mission clock, instead of taking it for a pause. Called
		/// after a landing on the carrier: the game stops for it, but rearming takes time (forum report, Dec 2026).
		/// </summary>
		public static void countStop()
		{
			if (lastTickMs != 0)
				lastTickMs = Environment.TickCount64;
		}

		/// <summary>Seconds into the mission, for the combat log.</summary>
		public static double elapsedSeconds
		{
			get { return elapsedMinutes * 60.0; }
		}

		private static double elapsedMinutes
		{
			get { return Math.Max(0, Environment.TickCount64 - startedAtMs) / 60000.0; }
		}

		/// <summary>The SAM battery, guard tower or radar station of the enemy's nearest to this point, or null if none is within this many miles.</summary>
		public static MissionObjectBase coverNear(float x, float y, float miles)
		{
			MissionObjectBase best = null;
			lock (sync)
				foreach (Live l in enemies.Values)
				{
					if (l.kind != StrikeMissionSpec.Kind.sam && l.kind != StrikeMissionSpec.Kind.tower && l.kind != StrikeMissionSpec.Kind.radar)
						continue;
					if (l.obj.damage <= 0 || l.obj.isRequestedTerminated)
						continue;
					float d = Degrees.getDistanceBetween(x, y, l.obj.x, l.obj.y);
					if (d <= miles)
					{
						miles = d;
						best = (MissionObjectBase)l.obj;
					}
				}
			return best;
		}

		/// <summary>How many enemies still have to be destroyed, here now or in waves to come.</summary>
		private static int leftToDestroy()
		{
			int n = 0;
			lock (sync)
			{
				foreach (Live l in enemies.Values)
					if (l.required)
						n++;
				foreach (Wave w in waves)
					if (!w.arrived && current.isRequired(w.placement))
						n += w.placement.count;
				return n - current.requiredAmong(goneBeforeArrival); // only online: waves another pilot destroyed before they came in here
			}
		}

		/// <summary>Who destroyed this enemy, which decides what happens if it's marked don't kill.</summary>
		private static StrikeMissionSpec.Destroyer destroyerOf(Projector v)
		{
			Projector by = v.destroyedBy;
			if (by == null) // an aircraft that flew into the ground; nothing else goes down by itself
				return v is Aircraft ? StrikeMissionSpec.Destroyer.nobody : StrikeMissionSpec.Destroyer.pilot;
			if (isAlly(by))
				return StrikeMissionSpec.Destroyer.ally;
			// Online also by role, because a pilot's missile can hit after they came back in a new jet.
			bool pilot = ReferenceEquals(by, Mission.player) || (isOnline && by is Aircraft && by.role != OnlineRole.none && !by.isStrikeCraft);
			return pilot ? StrikeMissionSpec.Destroyer.pilot : StrikeMissionSpec.Destroyer.nobody;
		}

		private static float nearestAttackerMiles()
		{
			float best = Single.MaxValue;
			if (carrier == null || carrierSunk)
				return best;
			lock (sync)
			{
				foreach (Live l in enemies.Values)
				{
					if (!l.attacks)
						continue;
					float d = Degrees.getDistanceBetween(l.obj.x, l.obj.y, carrier.x, carrier.y);
					if (d < best)
						best = d;
				}
			}
			return best;
		}

		/// <summary>
		/// Attackers within StrikeRules.CarrierAttackMiles of the carrier fire on it, wearing it down (Dec 2026); before,
		/// an attacker that got within 2 miles simply lost a defend mission. Online every pilot's game wears down its own
		/// copy, and the first to sink it tells the server, which sinks everyone else's.
		/// </summary>
		private static void attackCarrier(double seconds)
		{
			if (carrier == null || carrierSunk || carrier.isRequestedTerminated || carrier.damage <= 0 || current.goal == StrikeMissionSpec.Goal.escort)
				return;
			float perSecond = 0f;
			List<KeyValuePair<Projector, float>> firing = new List<KeyValuePair<Projector, float>>();
			lock (sync)
				foreach (Live l in enemies.Values)
					if (l.attacks && l.obj.damage > 0
						&& Degrees.getDistanceBetween(l.obj.x, l.obj.y, carrier.x, carrier.y) <= StrikeRules.CarrierAttackMiles)
					{
						float rate = StrikeRules.carrierDamagePerSecond(l.kind);
						perSecond += rate;
						if (rate > 0f)
							firing.Add(new KeyValuePair<Projector, float>(l.obj, rate));
					}
			if (perSecond <= 0f)
				return;
			if (!saidCarrierUnderAttack)
			{
				saidCarrierUnderAttack = true;
				say("The carrier is under attack!");
			}
			carrierDamageOwed += (float)(perSecond * seconds);
			int whole = (int)carrierDamageOwed;
			if (whole <= 0)
				return;
			carrierDamageOwed -= whole;
			// The combat log says who took it off: each attacker its share.
			int taken = Math.Min(whole, carrier.damage);
			foreach (KeyValuePair<Projector, float> f in firing)
				CombatRecorder.carrierHit(f.Key, taken * (double)f.Value / perSecond);
			wearDownCarrier(whole);
		}

		/// <summary>Takes this much off the carrier, and says how it's holding up.</summary>
		private static void wearDownCarrier(int points)
		{
			carrier.hit(Math.Min(points, carrier.damage), Interaction.Cause.destroyedByWeapon);
			int health = carrier.getHealthPercent();
			int before = carrierWarnings;
			while (carrierWarnings < StrikeRules.CarrierHealthWarnings.Length && health > 0
				&& health <= StrikeRules.CarrierHealthWarnings[carrierWarnings])
				carrierWarnings++;
			if (carrierWarnings > before)
				say($"The carrier is at {health} percent!");
		}

		/// <summary>
		/// The carrier went down (here, or online in another pilot's game). Landing on it is over, its refueler goes with
		/// it, ships and tanks that were attacking it patrol where it was, and choppers and fighters chase the pilots.
		/// </summary>
		private static void carrierLost(String byPilot)
		{
			if (carrierSunk)
				return;
			carrierSunk = true;
			CombatRecorder.carrierNote(byPilot == null ? "The carrier was sunk in this game."
				: "The carrier was sunk in " + (byPilot.Length > 0 ? byPilot + "'s" : "another pilot's") + " game. Here it had "
					+ (carrier != null ? Math.Max(0, carrier.getHealthPercent()) : 0) + " percent left.");
			say((byPilot != null && byPilot.Length > 0 ? Common.pilotWithJet(byPilot) + ": " : "") + "The carrier has been sunk!"
				+ (Mission.refueler != null && !Mission.refueler.isRequestedTerminated ? " The refueler is lost with it." : ""));
			if (Mission.refueler != null && !Mission.refueler.isRequestedTerminated && Mission.refueler.damage > 0)
				Mission.refueler.hit(Mission.refueler.damage + 1, Interaction.Cause.destroyedByWeapon);
			lock (sync)
				foreach (Live l in enemies.Values)
					if (l.attacks && l.obj is MissionObjectBase m && !(l.obj is Aircraft) && current.goal != StrikeMissionSpec.Goal.escort)
					{
						m.instructions = squareRoute(l.obj.x, l.obj.y, AfterCarrierPatrolMiles);
						l.patrols = true;
					}
			if (isOnline && byPilot == null && !reportedCarrier)
			{
				reportedCarrier = true;
				Client.sendData(CSCommon.buildCMDString(CSCommon.cmd_strikeCarrierReached));
			}
		}

		/// <summary>Ships and tanks that were attacking the carrier patrol a square this size where it went down.</summary>
		public const float AfterCarrierPatrolMiles = 3f;

		private static Instructions squareRoute(float x, float y, float size)
		{
			Instructions i = new Instructions();
			i.addNode(true, x + size, y);
			i.addNode(true, x + size, y + size);
			i.addNode(true, x, y + size);
			i.addNode(true, x, y);
			return i;
		}

		/// <summary>
		/// Called on every move of the player's jet: brings in waves, moves patrols along, warns about attackers
		/// and the clock, and ends the mission when time runs out or the carrier is sunk.
		/// </summary>
		public static void tick(Aircraft player = null)
		{
			// In a co-op strike with allies two threads can call it (keepGoing). One at a time.
			if (!Monitor.TryEnter(tickGuard))
				return;
			try
			{
				moveOn(player);
			}
			finally
			{
				Monitor.Exit(tickGuard);
			}
		}

		private static readonly object tickGuard = new object();

		private static void moveOn(Aircraft player)
		{
			if (current == null || outcome != StrikeRules.Outcome.none)
				return;
			if (isOnline && !begun)
				return; // our jet is in the game but the mission isn't yet; what the server says waits until it is
			sharedTick();
			if (isOnline)
			{
				applyRemoteKills();
				applyRemoteHits();
			}
			String sunkBy = carrierSunkBy;
			if (sunkBy != null && !carrierSunk)
			{
				// Another pilot's game sank it: ours goes down too.
				carrierLost(sunkBy);
				if (carrier != null && carrier.damage > 0)
					carrier.hit(carrier.damage + 1, Interaction.Cause.destroyedByWeapon);
			}
			List<Live> movers = new List<Live>();
			lock (sync)
				foreach (Live l in enemies.Values)
					if (l.patrols)
						movers.Add(l);
			foreach (Live l in movers)
				((MissionObjectBase)l.obj).moveNext();

			long now = Environment.TickCount64;
			if (!isOnline)
			{
				// Online nothing pauses, and the server keeps the clock.
				startedAtMs += StrikeRules.stoppedFor(lastTickMs, now);
				lastTickMs = now;
			}
			if (now - lastCheckMs < 500)
				return;
			double since = lastCheckMs == 0 ? 0.5 : (now - lastCheckMs) / 1000.0;
			lastCheckMs = now;
			double minutes = elapsedMinutes;
			updateGroups(player ?? (Projector)Mission.player, now);
			attackCarrier(Math.Min(since, 2.0));
			attackConvoy(Math.Min(since, 2.0));
			fireFromBombers(now);
			cancelLaunches();

			List<Wave> due = new List<Wave>();
			lock (sync)
				foreach (Wave w in waves)
					if (!w.arrived && minutes >= w.placement.after)
					{
						w.arrived = true;
						due.Add(w);
					}
			foreach (Wave w in due)
			{
				Projector me = player ?? (Projector)Mission.player;
				if (w.placement.launchedBy != null)
					placeLaunched(Interaction.holderAt(0), w.placement);
				else
					placeNear(Interaction.holderAt(0), w.placement, me);
				say(StrikeRules.waveText(w.placement));
			}

			float attacker = nearestAttackerMiles();
			if (!warnedAttacker && current.goal == StrikeMissionSpec.Goal.defend && attacker <= StrikeRules.DefendWarningMiles)
			{
				warnedAttacker = true;
				say($"Warning: an attacker is {(int)Math.Ceiling(attacker)} miles from the carrier!");
			}
			if (!warnedMinute && current.timeLimit >= 2f && current.timeLimit - minutes <= 1.0)
			{
				warnedMinute = true;
				say("One minute left.");
			}

			watchTrucks();
			bool lostOverArea = updateAreas(player ?? (Projector)Mission.player, minutes);
			if (isOnline)
				return; // the server keeps the clock and ends the mission for everyone (carrierLost tells it of a sinking)
			StrikeRules.Outcome o = lostOverArea ? outcome : StrikeRules.decide(current, false, false, leftToDo(), carrierSunk, minutes, inGoalArea, isConvoyLost);
			if (lostOverArea || o == StrikeRules.Outcome.outOfTime || o == StrikeRules.Outcome.carrierReached || o == StrikeRules.Outcome.convoyLost
				|| (o == StrikeRules.Outcome.won && (current.goal != StrikeMissionSpec.Goal.destroy || current.goalArea != null)))
			{
				outcome = o;
				// Nothing was destroyed to end the game, so start the end here, as Interaction.kill does.
				if (claimEnd())
					Interaction.endStrikeMission();
			}
		}

		/// <summary>Called by Interaction.kill for every object that leaves the game.</summary>
		public static void onKilled(Projector v)
		{
			if (current == null)
				return;
			if (carrier != null && ReferenceEquals(v, carrier) && v.damage <= 0)
			{
				carrierLost(carrierSunkBy);
				return;
			}
			if (allyKilled(v))
				return;
			Live l;
			int left;
			lock (sync)
			{
				if (!enemies.TryGetValue(v.id, out l))
					return;
				enemies.Remove(v.id);
			}
			if (v.damage > 0)
				return; // removed without being destroyed, such as at the end of the game
			if (isShared)
			{
				if (!l.told)
					sharedKill(l);
				return;
			}
			Projector by = v.destroyedBy;
			bool byAlly = by is MissionObjectBase ally && ally.isAllied;
			if (byAlly)
				destroyedByAllies++;
			else if (!isOnline && by is MissionObjectBase && !isOurs(by))
				destroyedByEachOther++;
			else
				destroyed++;
			CombatRecorder.strikeKill(byAlly ? "Allies" : l.remoteBy == "" ? "Nobody" : l.remoteBy, l.kind);
			left = leftToDestroy();
			String text = StrikeRules.destroyedText(current, l.mark, l.kind, Math.Max(0, left));
			if (isOnline)
			{
				// Also after we were shot down: a missile we fired before that can still destroy something.
				if (l.remoteBy == null && current.hasMarks) // a server that took this mission reads who did it
					Client.sendData(CSCommon.buildCMDString(CSCommon.cmd_strikeDestroyed, (short)l.index,
						(byte)(destroyerOf(v) == StrikeMissionSpec.Destroyer.pilot ? 0 : 1)));
				else if (l.remoteBy == null)
					Client.sendData(CSCommon.buildCMDString(CSCommon.cmd_strikeDestroyed, (short)l.index));
				say((String.IsNullOrEmpty(l.remoteBy) ? "" : Common.pilotWithJet(l.remoteBy) + ": ") + text);
				return; // the server decides when the mission is won
			}
			StrikeMissionSpec.Destroyer who = destroyerOf(v);
			if (outcome == StrikeRules.Outcome.none && current.losesMission(l.mark, who))
			{
				failReason = StrikeMissionSpec.dontKillDestroyed(l.kind, byAlly ? Common.spokenNameOf(by) : who == StrikeMissionSpec.Destroyer.pilot ? "you" : null);
				outcome = StrikeRules.Outcome.dontKillDestroyed; // Interaction.kill ends the game, as for a win
			}
			if (leftToDo() <= 0 && outcome == StrikeRules.Outcome.none && current.goalArea == null)
				outcome = StrikeRules.Outcome.won;
			say((byAlly ? Common.spokenNameOf(by) + ": " : "") + text);
		}

		/// <summary>
		/// True once the mission is over, for Interaction.isDeathMatchFinished.
		/// </summary>
		public static bool isOver(bool playerDown, bool playerLanded)
		{
			if (outcome != StrikeRules.Outcome.none)
				return true;
			if (current == null)
				return playerDown || playerLanded;
			return StrikeRules.decide(current, playerDown, playerLanded, 1, false, 0) != StrikeRules.Outcome.none;
		}

		/// <summary>
		/// Only the first caller gets true, so the end of the game is started once whatever ends it.
		/// </summary>
		public static bool claimEnd()
		{
			return Interlocked.Exchange(ref endClaimed, 1) == 0;
		}

		/// <summary>What the status key says: enemies left, waves to come, the carrier and the clock.</summary>
		public static String statusText(Aircraft player)
		{
			if (current == null)
				return "";
			if (watchOnly)
			{
				List<int> gone;
				lock (sync)
					gone = new List<int>(watchDestroyed);
				return StrikeRules.watchStatus(current, gone, elapsedMinutes);
			}
			StrikeRules.EnemiesLeft left = new StrikeRules.EnemiesLeft();
			lock (sync)
			{
				foreach (Live l in enemies.Values)
					if (l.launched)
						left.launched++;
					else
						left.add(l.mark, l.kind);
				foreach (Wave w in waves)
					if (!w.arrived && w.placement.launchedBy != null)
						left.aboard += w.placement.count;
					else if (!w.arrived && !w.placement.isFriendly)
						left.addToCome(w.placement.mark, w.placement.count);
			}
			AircraftCarrier afloat = missionCarrier;
			String s = StrikeRules.status(current, left, elapsedMinutes, nearestAttackerMiles(),
				afloat != null ? afloat.getHealthPercent() : -1);
			s += areasText(player);
			s += alliesText();
			if (carrier != null && carrierSunk)
				s += " The carrier has been sunk.";
			else if (carrier != null && player != null)
			{
				int course = Degrees.GetDegreesBetween(player.x, player.y, carrier.x, carrier.y);
				float miles = Degrees.getDistanceBetween(player.x, player.y, carrier.x, carrier.y);
				s += $" The carrier is on course {course}, {Math.Round(miles, 1).ToString(System.Globalization.CultureInfo.InvariantCulture)} miles.";
			}
			if (downedWatching && respawnKnown)
				s += " " + StrikeRules.respawnText(secondsToRespawn, respawnsLeft, PhoneEditing.on);
			return s;
		}

		/// <summary>Says how the mission went. Called by Interaction.endGame.</summary>
		public static void announceEnd()
		{
			if (current == null)
				return;
			Projector p = Mission.player;
			if (isOnline)
			{
				// The server says how the mission went, to everyone at once.
				if (downedWatching || watchOnly)
					return; // they were watching; the server's result is what they hear
				if (!Options.serverEndedGame && p != null && p.damage <= 0 && p.cause != Interaction.Cause.quitGame)
					SapiSpeech.speak("You were shot down. The rest of your flight fights on; you'll hear how the mission ends.", SapiSpeech.SpeakFlag.interruptable);
				return;
			}
			StrikeRules.Outcome o = outcome;
			if (o == StrikeRules.Outcome.none)
			{
				bool down = p == null || p.damage <= 0;
				o = down ? StrikeRules.Outcome.playerDown : StrikeRules.Outcome.landedEarly;
				if (p != null && p.cause == Interaction.Cause.quitGame)
					return;
			}
			TimeSpan elapsed = TimeSpan.FromMilliseconds(Math.Max(0, Environment.TickCount64 - startedAtMs));
			SapiSpeech.speak(StrikeRules.summary(current, o, destroyed, elapsed, destroyedByAllies, destroyedByEachOther, failReason), SapiSpeech.SpeakFlag.interruptable);
		}

		/// <summary>The opening briefing, with the player's own keys.</summary>
		public static String briefingText()
		{
			long[] helpKey = KeyMap.getKey(Aircraft.Action.keyHelp);
			return StrikeRules.briefing(current, "Tab then O",
				helpKey == null ? null : KeyHelp.assignmentName(helpKey[0], helpKey[1]),
				current.allyCount == 0 || !leadsSquad ? null : keyName(Aircraft.Action.squadMenu), keyName(Aircraft.Action.dispatchMenu), enemySkill, PhoneEditing.on,
				current.allyCount == 0 ? null : otherLeader, isOnline);
		}

		private static void say(String text)
		{
			// Off the game thread, so the jets keep flying while it's said.
			ThreadPool.QueueUserWorkItem(_ => SapiSpeech.speak(text));
		}
	}
}
