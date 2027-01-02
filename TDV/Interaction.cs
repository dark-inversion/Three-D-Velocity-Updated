/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*
* Changes (2026, multiplayer stability): lookups in the object table are locked, and code that loops over it from
* the network or spectator thread works on a snapshot, so missiles being fired or destroyed can't crash it.
* Changes (2026, co-op strike): the mission's targets come in when the host starts a co-op strike; its end is said by the server.
* Changes (2026, forum report): your engine plays on, lowered, under the scene after the Dark Blaze falls (StoryEnding).
* Changes (Dec 2026, performance): getObjectsInRange reads the shared target list instead of locking and copying the
* object table, and works out each distance once and sorts, instead of rescanning the list for every place.
* Changes (Dec 22 2026, co-op respawns): a pilot shot down in a co-op strike that allows it comes back with a new jet (respawnInStrike).
* Changes (2026, watching games): a pilot shot down in a co-op strike watches the rest of it; in a strike the spectator
* list holds only pilots, and Tab then O gives the mission status. Escape works even when nobody can be tracked.
* Changes (Dec 22 2026, spectator sounds): a spectator is only given pilots' jets to watch, finds a pilot again who comes
* back in a new jet, and hears the game after crashing in a co-op strike.
* Changes (Dec 2026, forum report): anything left running from an earlier online game can't end the next one (gameNumber).
* Changes (Dec 30 2026, co-op allies): weapons don't wait for menus in a co-op strike with allies, and its aircraft can't be watched like a pilot.
*/
using BPCSharedComponent.ExtendedAudio;
using BPCSharedComponent.Input;
using BPCSharedComponent.VectorCalculation;
// .NET also has a System.Range type; this file means the game's own Range.
using Range = BPCSharedComponent.VectorCalculation.Range;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;

namespace TDV
{
	public class Interaction
	{
		public enum FightType : byte
		{
			betrayal,
			lastFight1,
			lastFight2,
			lastFight3
		}
		//flag for what object state is requested
		public enum RangeFlag : byte
		{
			existing = 0,
			existingButTerminated = 1,
			nonexistent = 2
		}
		//This enumerator defines in what context a Projector called the kill() method of this class.
		//For instance, if the Projector was shot down, the destroyedByWeapon value would be supplied to the appropriate method.
		public enum Cause : byte
		{
			none,
			finishedRace,
			lostRace,
			destroyedByWeapon,
			overWeight,
			destroyedByImpact,
			destroyedByClient,
			engineDestroyed,
			stalled,
			selfDestructed,
			sentForTermination,
			sentForLanding,
			quitGame,
			demoExpired,
			successfulLanding
		}
		public const float nextXIncrement = 0.2f;
		public static Person player;
		private static Thread spectatorThread, playersThread;
		private static bool m_determiningKillConditions;

		/// <summary>
		/// If an object is going through .kill(), this flag will be set to prevent other objects
		/// from prematurely determining and end state.
		/// </summary>
		public static bool determiningKillConditions
		{
			get { return Interaction.m_determiningKillConditions; }
			set { Interaction.m_determiningKillConditions = value; }
		}

		public static bool inChat
		{
			get;
			set;
		}

		private static bool m_inOnlineGame; //denotes whether an online game is currently in session. used to block hangar loop.

		public static bool inOnlineGame
		{
			get { return m_inOnlineGame; }
			set
			{
				// Quitting a game lowers the game sounds while it asks "Do you really want to quit?" and never puts
				// them back, since the game is over. Offline the main menu restores them; online the next game
				// starts from the lobby instead, so restore them here or every later game is much quieter.
				if (value)
					unmuteAllObjects();
				m_inOnlineGame = value;
			}
		}
		public static Dictionary<String, Projector> theArray;
		public static int bColor, gColor, yColor, rColor;
		private static int m_objectCount;
		private static String currentTrack;
		private static Projector trackedObject; // the very jet being watched; a pilot who comes back has a new one under the same id
		private static String[] sectorRows = {"a", "b", "c", "d",
	"e","f","g","h","i","j","k","l","m","n","o","p","q",
									 "r", "s", "t", "u", "v", "w", "x", "y", "z"};

		public static ArrayList holderArray;

		private static Object lockObject = new Object();
		private static List<Projector> deadArray;
		//Represents user-friendly name of player in an online game.
		private static string m_playerName;
		public static String playerName
		{
			get { return m_playerName; }
			set { m_playerName = value; }
		}

		public static bool isReadingDestroyed;

		private static bool requestedReadStop;
		private static string dName;
		private static List<Projector> terminatedArray;
		private static List<Aircraft> rankArray;
		private static float nextX;
		private static Int32 m_completeCount;
		private static int m_numberOfNonlisted;
		private static OggBuffer miscSound;

		public static int numberOfNonlisted
		{
			get { return (m_numberOfNonlisted); }
			set { m_numberOfNonlisted = value; }
		}


		public static Int32 completedCount
		{
			get { return (m_completeCount); }
			set { m_completeCount = value; }
		}
		public static String addToObjectTable(String id, Projector p)
		{
			lock (theArray)
			{
				if (theArray.ContainsKey(id))
					throw new ArgumentException("The key " + id + " already exists, "
						+ "with object name " + theArray[id].name + ".");
				theArray.Add(id, p);
				if (!(p is WeaponBase))
				{
					Interlocked.Increment(ref m_objectCount);
					Interlocked.Increment(ref targetListVersion);
				}
				return id;
			}
		}
		public static String addToObjectTable(Projector p)
		{
			return addToObjectTable(getID(), p);
		}
		public static void removeFromObjectTable(String id)
		{
			lock (theArray)
			{
				Projector p = objectAt(id);
				if (p == null)
					return;
				theArray.Remove(id);
				System.Diagnostics.Trace.WriteLineIf(p is WeaponBase, p.id + " removed.");
				if (!(p is WeaponBase))
				{
					Interlocked.Decrement(ref m_objectCount);
					Interlocked.Increment(ref targetListVersion);
				}
			}
		}

		public static void addToArray(ref Projector[] suppliedArray, ref Projector ac)
		{
			Monitor.Enter(theArray);
			if ((suppliedArray == null))
			{
				suppliedArray = new Projector[1];
			}
			if ((suppliedArray.GetUpperBound(0) == 0))
			{
				if ((suppliedArray[0] == null))
				{
					suppliedArray[0] = ac;
					Monitor.Exit(theArray);
					return;
				}
			}

			Array.Resize(ref suppliedArray, suppliedArray.Length + 1);
			////add one more slot
			suppliedArray[suppliedArray.GetUpperBound(0)] = ac;
			Monitor.Exit(theArray);
		}

		public static int length
		{
			get { return m_objectCount; }
		}

		public static int maxIndex
		{
			get { return (length - 1); }
		}

		public static List<Projector> getOtherObjects(Projector exclude)
		{
			lock (theArray)
			{
				List<Projector> objects = null;
				foreach (String i in getAllIDs())
				{
					Projector p = objectAt(i);
					if (p is WeaponBase)
						continue;
					if (!exclude.Equals(p))
					{
						if (objects == null)
							objects = new List<Projector>();
						objects.Add(p);
					}
				}

				return objects;
			}
		}
		public static List<Projector> getProjectiles(WeaponBase exclude, Projector target)
		{
			lock (theArray)
			{
				List<Projector> objects = null;
				foreach (String i in getAllIDs())
				{
					Projector p = objectAt(i);
					if (!(p is WeaponBase))
						continue;
					if (exclude != null && exclude.Equals(p))
						continue;
					WeaponBase w = (WeaponBase)p;
					if (target != null)
					{
						if (w.origTarget != null && target.Equals(w.origTarget))
						{
							if (objects == null)
								objects = new List<Projector>();
							objects.Add(p);
							continue;
						}
						if (w.target != null && target.Equals(w.target))
						{
							if (objects == null)
								objects = new List<Projector>();
							objects.Add(p);
							continue;
						}
					}
					else
					{ //target == null, so add anyway
						if (objects == null)
							objects = new List<Projector>();
						objects.Add(p);
					}
				} //foreach

				return objects;
			}
		}
		public static List<Projector> getProjectiles(Projector target)
		{
			return getProjectiles(null, target);
		}

		public static void addToDeadArray(Projector v)
		{
			lock (deadArray)
			{
				deadArray.Add(v);
			}
		}

		//The method below gets all alive objects
		//Warning: just because an isTerminated flag is true, does not mean
		//that the object is dead.
		public static List<Projector> getAliveObjects()
		{
			lock (theArray)
			{
				List<Projector> objects = null;

				foreach (String i in getAllIDs())
				{
					Projector p = objectAt(i);
					if (p is WeaponBase)
						continue;

					if (p.damage > 0)
					{
						if (objects == null)
							objects = new List<Projector>();
						objects.Add(p);
					} //if found
				} //foreach
				return objects;
			} //lock
		}

		/// <summary>
		/// Used during Racing Mode
		///   The method below gets all Projectors whose isTerminated flag is set to true.
		///Warning: just because isTerminated is true, the Projector may still be alive. To ensure that the Projector is destroyed, use the getDeadObjects() method instead.
		/// </summary>
		/// <returns>The terminated array</returns>
		public static List<Projector> getTerminatedObjects()
		{
			lock (terminatedArray)
			{
				if (terminatedArray.Count == 0)
					return null;
				return terminatedArray;
			}
		}

		/// <summary>
		/// Used during Racing Mode
		/// Gets the "dead array,"
		/// or the array where objects go once destroyed.
		/// IE: this array cotnains all objects that didn't finish the race.
		/// </summary>
		/// <returns>The losers</returns>
		public static List<Projector> getDeadObjects()
		{
			lock (deadArray)
			{
				if (deadArray.Count == 0)
					return null;
				return deadArray;
			}
		}

		public static float getAndUpdateX()
		{
			nextX += nextXIncrement;
			return (nextX);
		}

		///<summary>
		///The method below sorts the rankArray in terms of place.
		///the first place value is at the front of the Array
		///eg. getRanks()[0]
		///</summary>   
		///<returns>An array of Aircraft in rank order with the highest rank (first place) being at the upper bounds. Returns null if nothing has been ranked yet.</returns>
		public static List<Aircraft> getRanks()
		{
			if (rankArray.Count == 0)
				return null;
			return rankArray;
		}

		private static void announceRaceEnd()
		{
			List<Aircraft> v = getRanks();
			if (v == null)
				return;

			int i = 0;
			Aircraft o = null;
			SelfVoice.nStop = false;
			for (i = 0; i < v.Count; i++)
			{
				o = v[i];
				SelfVoice.resetPath();
				if (v.Count == 1
					|| i < v.Count - 1)
					SelfVoice.NLS(DSound.NSoundPath + "/o" + o.name + ".wav&"
						+ DSound.NSoundPath + "/p" + Common.convertToWordNumber(i + 1)
						+ ".wav");
				else if (i == v.Count - 1)
					SelfVoice.NLS(DSound.NSoundPath + "/o" + o.name + ".wav&"
						+ DSound.NSoundPath + "/plast"
						+ Common.getRandom(1, 3)
						+ ".wav");
			}
			SelfVoice.nStop = false;
			if (deadArray.Count > 0)
			{
				List<Projector> deaths = getDeadObjects();
				for (i = 0; i < deaths.Count; i++)
				{
					SelfVoice.NLS(DSound.NSoundPath + "/o" + deaths[i].name + ".wav&"
											+ DSound.NSoundPath + "/plast"
											+ Common.getRandom(1, 3)
											+ ".wav");
				}
			}
		}

		public static void addRank(Aircraft v)
		{
			lock (rankArray)
			{
				rankArray.Add(v);
			}
		}

		public static void kill(Projector v)
		{
			System.Diagnostics.Trace.WriteLine(v.name + " called Interaction.kill with cause " + v.cause);
			System.Diagnostics.Trace.WriteLineIf(v is Chopper, "Choppers remaining now " + Mission.chopperCount);
			Cause c = v.cause;
			if (v.damage <= 0 || c == Cause.lostRace)
				addToDeadArray(v);
			removeFromObjectTable(v.id); //All objects will be removed from table if they call kill
			addTerminated(v);
			if (Options.isStrikeMission)
				StrikeMission.onKilled(v); // counts the enemy and says what's left
			advanceToNextMission(v);
			switch (c)
			{
				case Cause.successfulLanding:
					rankArray.Insert(0, (Aircraft)v);
					break;
				case Cause.finishedRace:
					addRank((Aircraft)v);
					break;

				case Cause.destroyedByImpact:
				case Cause.destroyedByClient:
				case Cause.stalled:
				case Cause.destroyedByWeapon:
					if (Options.mode == Options.Modes.teamDeath)
					{
						if (v is Aircraft)
							decrementTeam(v.team);
						if (isGameFinished())
							Options.entryMode = 0; //reset the possible spectator flag which will be set by this craft before it calls .kill()
					}

					// Strike missions say what was destroyed themselves (StrikeMission.onKilled); there are no recordings
					// for ground targets.
					if (Options.mode == Options.Modes.mission || Options.isStrikeMission || v.cause != Cause.destroyedByWeapon)
						break;
					dName = v.name;
					Thread dThread = new Thread(readDestroyed);
					dThread.Start();
					break;
			} //switch

			// Shot down in a co-op strike: stay and watch the rest of it (the game already treats us as a spectator).
			if (v == Mission.player && StrikeMission.isWatchingAfterDown)
				StrikeMission.watchAfterDown();

			System.Diagnostics.Trace.WriteLine(v.name + " evaluating isGameFinished...");
			System.Diagnostics.Trace.WriteLine("Length is " + length + ", nonlisted is " + numberOfNonlisted
				+ ". isRaceFinished is " + isRaceFinished(true));
			if (!isGameFinished())
				return;
			if (Options.isStrikeMission && !StrikeMission.claimEnd())
				return; // the mission's own clock already ended it
			if (isMissionFinished())
				StoryEnding.rememberEngine(); // its engine plays on under the ending scene
			terminateAllProjectors(false);
			System.Diagnostics.Trace.WriteLine("Length - nonlisted is " + (length - numberOfNonlisted));
			System.Diagnostics.Trace.WriteLine(v.name + " called end game.");
			Thread t = new Thread(endGame);
			t.Start();
		}


		//In the case of an end game criteria,
		//The method below will only return if
		//all threads are stopped and have returned.
		//therefore, it is recommended
		//to call this method from a separate thread
		//rather than the main game thread
		public static void endGame()
		{
			// Online, a game ends once: the server's end, a spectator leaving and a last kill can all get here.
			if (Interlocked.Exchange(ref endGameStarted, 1) != 0 && Options.isPlayingOnline)
			{
				System.Diagnostics.Trace.WriteLine("End game called again; already ending.");
				return;
			}
			System.Diagnostics.Trace.WriteLine("End game called.");
			if (Options.isPlayingOnline && Options.mode == Options.Modes.oneOnOne)
				OnlineRules.noteLocalGameOver(Mission.player != null && Mission.player.damage <= 0); // come back if shot down
																									 //For racing and dm, no need to call terminated first since objects are terminated elsewhere
			if (Options.mode == Options.Modes.racing)
			{
				waitForAllProjectors(); //block until player lands
				if (!Options.abortGame)
				{ //don't announce ranks if exited game,
					announceRaceEnd(); //For instance, if player asked to land and pressed Escape.
					announceMissionRaceStatus();
				}
			}
			if (Options.mode == Options.Modes.deathMatch || Options.mode == Options.Modes.freeForAll || Options.mode == Options.Modes.teamDeath)
			{
				System.Diagnostics.Trace.WriteLine(Options.mode + " is complete.");
				waitForAllProjectors(); //block until player lands
				System.Diagnostics.Trace.WriteLine("Waited for all projectors.");
				if (Options.isPracticeRange)
					announcePracticeRangeEnd();
				else if (Options.isStrikeMission)
				{
					if (!Options.abortGame)
						StrikeMission.announceEnd();
				}
				else if (!Options.abortGame)
					announceMissionDMStatus();
			}

			if (Options.mode == Options.Modes.onlineStrike && !Options.abortGame)
				StrikeMission.announceEnd();

			if (deadArray.ToArray().Length == length - numberOfNonlisted)
			{
				repop();
				return;
			}

			terminateAllProjectors(true);
			//we're in mission mode.
			//isMissionFinished will be true if the player just beat
			//the game.
			if (isMissionFinished())
			{
				// The Dark Blaze is down: the music and every other sound stop, but your engine plays on, lowered,
				// through this scene, the end of the air stages (2026 forum report). It stops before the ground stages.
				Common.fadeMusic();
				StoryEnding.startLoweredEngine();
				Common.playUntilKeyPress(DSound.SoundPath + "/o"
										+ (int)Mission.missionNumber + ".ogg");
				StoryEnding.stopEngine();
				Common.fadeMusic(); //stop the music
				Common.playUntilKeyPress(DSound.SoundPath + "/v1.ogg");
				if (startFight(FightType.lastFight1))
				{
					Common.playUntilKeyPress(DSound.SoundPath + "/v4.ogg");
					Common.playUntilKeyPress(DSound.SoundPath + "/v5.ogg");
					Common.playUntilKeyPress(DSound.SoundPath + "/v6.ogg");
					Jets.storyMissionFinished(); // the story is won: unlock the X-29
				}
				Common.playUntilKeyPress(DSound.SoundPath + "/c.ogg");
			}
			repop();
		}

		// Set once endGame has run for this game; cleared by clearData.
		private static int endGameStarted;

		/// <summary>
		/// Goes up with every game, so a thread left over from an earlier one can tell that its game is over. A pilot
		/// watching a co-op strike with a menu open as it ended could end "the game" again on closing the menu: back in
		/// the hangar that was remembered, and the next game they joined could throw them straight back to the hangar while the
		/// server still had them in it (forum report, Dec 2026).
		/// </summary>
		private static int gameNumber;

		/// <summary>
		/// Called just before asking the server to put us in a game or chat room: forgets anything an earlier game said
		/// late about its own end.
		/// </summary>
		/// <param name="newGame">False for a pilot coming back into the game they were shot down in, which keeps its combat log.</param>
		public static void enteringOnlineGame(bool newGame = true)
		{
			if (newGame)
				CombatRecorder.begin();
			Interlocked.Increment(ref gameNumber);
			Interlocked.Exchange(ref endGameStarted, 0);
			Options.serverEndedGame = false;
			Options.abortGame = false;
			Common.onlineMenuNotifier?.Reset();
		}

		/// <summary>True if the game with this number is still the one being played.</summary>
		private static bool isCurrentGame(int number)
		{
			return Volatile.Read(ref gameNumber) == number;
		}

		/// <summary>
		/// The server ended our online game (cmd_gameEnded). Usually something in the game ends it here too, such as a
		/// jet going down. But when the server ends it with nothing happening in our game (a co-op strike won by the
		/// last kill, a timed match, the host leaving), nothing did, and the game sat there after the result was read.
		/// So if the game hasn't ended itself shortly after, end it, back to the hangar.
		/// </summary>
		public static void serverEndedOnlineGame()
		{
			int game = Volatile.Read(ref gameNumber);
			new Thread(() =>
			{
				Thread.Sleep(1500);
				if (!isCurrentGame(game))
					return;
				if (Volatile.Read(ref endGameStarted) != 0 || !inOnlineGame || Options.requestedShutdown)
					return;
				System.Diagnostics.Trace.WriteLine("The server ended the game and nothing here did; ending it.");
				terminateAllProjectors(false);
				endGame();
			})
			{ IsBackground = true }.Start();
		}

		/// <summary>
		/// Ends a strike mission that nothing was destroyed to end (time ran out, or the carrier was sunk),
		/// the same way kill() ends a game. The caller must have won StrikeMission.claimEnd().
		/// </summary>
		public static void endStrikeMission()
		{
			System.Diagnostics.Trace.WriteLine("Strike mission ended by its own rules.");
			terminateAllProjectors(false);
			new Thread(endGame).Start();
		}

		public static bool isRaceFinished(bool checkPlayer)
		{
			if (Options.mode != Options.Modes.racing)
				return false;

			return length - numberOfNonlisted == 0; //no more objects racing
		}

		/// <summary>
		/// Determines if the player finished the race.
		///This should not be a substitute for isRaceFinished, since it only validates
		///the player's state.
		///Method was implemented to eliminate wait times if player finished before all craft
		///were done racing.
		/// </summary>
		/// <returns>True if player finished, false otherwise</returns>
		public static bool playerFinishedRace()
		{
			if (Options.mode != Options.Modes.racing || Mission.player.damage <= 0)
				return false;
			if (Mission.player.isTerminated)
				return true;
			List<Projector> obj = getTerminatedObjects();
			if (obj == null)
				return false;
			//If the player finished the race, no need to wait for other
			//craft to finish racing.
			foreach (Projector p in obj)
			{
				if (p.Equals(Mission.player))
					return true;
			} //foreach
			return false;
		}

		public static bool isFFAFinished()
		{
			if (Options.mode != Options.Modes.freeForAll)
				return false;
			if (Mission.player == null) //if Spectator, player will be NULL
				return false; //Don't check entryMode specifically since it may be reset while objects are still terminating.
			return Mission.player.damage <= 0;
		}

		public static bool isTeamDeathFinished()
		{
			if (Options.mode != Options.Modes.teamDeath)
				return false;
			return MatchRules.teamDeathOver(Client.serverEndsTeamDeath, bColor, gColor, rColor, yColor);
		}

		public static bool isDeathMatchFinished()
		{
			if (Options.mode != Options.Modes.deathMatch && Options.mode != Options.Modes.oneOnOne)
				return false;
			if (Mission.player == null) // A spectator has no plane of their own (same as isFFAFinished).
				return false;
			if (Mission.player.requestedLand)
				return false;
			if (Options.isStrikeMission)
			{
				List<Projector> dead = getDeadObjects();
				return StrikeMission.isOver(dead != null && dead.Contains(Mission.player), Mission.player.cause == Cause.successfulLanding);
			}
			List<Projector> obj = getDeadObjects();
			if (obj == null)
				return false;
			List<String> deadIDs;
			lock (deadArray)
				deadIDs = obj.Select(p => p.id).ToList();
			return MatchRules.deathMatchOver(Options.isPlayingOnline, obj.Contains(Mission.player), deadIDs, length,
				Mission.player.cause == Cause.successfulLanding, Options.isPlayingOnline && OnlineRules.respawns,
				Options.isPlayingOnline && Client.serverHasScoring);
		}

		public static void startAllThreads()
		{
			for (int i = 0; i < holderArray.Count; i++)
			{
				holderAt(i).startThread();
				System.Diagnostics.Trace.WriteLine("Started holder " + i);
			}
		}


		//Returns an array that is populated with all objects in the specified range of the Projector requesting the data.
		//The requester parameter is casted down to Projector to allow for flexibility
		//since all objects that can move inherit the Projector class.
		public static List<Projector> getObjectsInRange(Projector requester, Range theRange,
				  RangeFlag flag, bool ordered)
		{
			if (flag != RangeFlag.existing)
				return null;
			// The shared list of everything that isn't a weapon: no lock and no copy of the object table for each call.
			Projector[] all = getTargetObjects();
			List<Projector> obj = new List<Projector>();
			List<float> miles = ordered ? new List<float>() : null;
			float rx = requester.x, ry = requester.y, rz = requester.z;
			foreach (Projector p in all)
			{
				if (p.unlisted || p.isRequestedTerminated || !p.showInList || requester.Equals(p))
					continue;
				float d = Degrees.getDistanceBetween(rx, ry, p.x, p.y);
				if (d > theRange.horizontalDistance || Math.Abs(rz - p.z) > theRange.verticalDistance)
					continue; // the same test as Weapons.inRange
				obj.Add(p);
				if (ordered)
					miles.Add(d);
			}
			if (obj.Count == 0)
				return null;
			if (!ordered) //don't want it sorted
				return obj;
			// Nearest first, each distance worked out once. Of two at the same distance the later in the table comes
			// first, as it always has.
			int[] order = new int[obj.Count];
			for (int i = 0; i < order.Length; i++)
				order[i] = i;
			Array.Sort(order, (a, b) =>
			{
				int c = miles[a].CompareTo(miles[b]);
				return c != 0 ? c : b.CompareTo(a);
			});
			List<Projector> projectorArray = new List<Projector>(order.Length);
			foreach (int i in order)
				projectorArray.Add(obj[i]);
			return (projectorArray);
		}

		//Overloaded. Does not sort objects based on
		//nearness to requester.
		public static List<Projector> getObjectsInRange(Projector requester, Range theRange, RangeFlag flag)
		{
			return (getObjectsInRange(requester, theRange, flag, false));
		}

		// Goes up each time an object that is not a weapon joins or leaves the object table.
		private static int targetListVersion;

		private sealed class TargetList
		{
			public int version;
			public Projector[] objects;
		}
		private static volatile TargetList targetList;

		/// <summary>
		/// Every object in the table that is not a weapon, as one array shared by all callers. It is only
		/// rebuilt after an object joins or leaves the table, so projectiles can look through it every tick
		/// without each one locking and copying the table. Callers must not change the array, and must still
		/// check unlisted and isRequestedTerminated, which can change without the table changing.
		/// </summary>
		public static Projector[] getTargetObjects()
		{
			TargetList current = targetList;
			if (current != null && current.version == Volatile.Read(ref targetListVersion))
				return current.objects;
			Dictionary<String, Projector> table = theArray;
			if (table == null)
				return Array.Empty<Projector>();
			lock (table)
			{
				List<Projector> found = new List<Projector>(table.Count);
				foreach (Projector p in table.Values)
				{
					if (!(p is WeaponBase))
						found.Add(p);
				}
				current = new TargetList();
				current.version = Volatile.Read(ref targetListVersion);
				current.objects = found.ToArray();
				if (ReferenceEquals(table, theArray))
					targetList = current;
				return current.objects;
			}
		}

		public static List<Projector> getNonterminatedObjects()
		{
			List<Projector> rangeArray = null;
			lock (theArray)
			{
				foreach (String i in getAllIDs())
				{
					Projector p = objectAt(i);
					if (p is WeaponBase)
						continue;

					if (!p.unlisted && !p.isRequestedTerminated)
					{
						if (rangeArray == null)
							rangeArray = new List<Projector>();
						rangeArray.Add(p);
					}
				}
			} //lock
			return rangeArray;
		}

		public static void clearData(bool unloadMusic)
		{
			DXInput.unloadEffect2(false); //stop effects that should not be stopped in game.
			clearServerData();
			terminateAllProjectors(true);
			Options.demoExpired = false;
			if (unloadMusic && !Common.failedConnect)
			{ //Don't fade music if failed connect since main menu music still playing
				if (Common.music != null)
					Common.fadeMusic();
			}
			Mission.reset(Options.Modes.mission);
			Common.exitMenus = false;
			Options.entryMode = 0;
			Interlocked.Increment(ref gameNumber);
			Interlocked.Exchange(ref endGameStarted, 0);
			currentTrack = null;
			trackedObject = null;
			rankArray = new List<Aircraft>();
			DSound.setListener(); //reset the listener, or create it
			nextX = 0f;
			m_completeCount = 0;
			resetObjectCount();
			theArray = null;
			theArray = new Dictionary<String, Projector>();
			Interlocked.Increment(ref targetListVersion);
			targetList = null;
			holderArray = null;
			holderArray = new ArrayList();
			registerHolder();
			registerHolder(new WeaponsHolder());
			deadArray = new List<Projector>();
			terminatedArray = new List<Projector>();
			Options.abortGame = false;
			playerName = "";
			if (Options.isPlayingOnline)
				Options.mode = Options.Modes.none;
		}

		public static void clearData()
		{
			clearData(true);
		}

		public static void resetObjectCount()
		{
			m_objectCount = 0;
			numberOfNonlisted = 0;
		}

		//stops all projectors.
		public static void terminateAllProjectors(bool wait)
		{
			if (theArray == null)
				return;
			System.Diagnostics.Trace.WriteLine("Terminating all holders...");
			foreach (Holder h in holderArray)
				h.stopNow();

			if (wait)
				waitForAllProjectors();
			System.Diagnostics.Trace.WriteLine("Done terminating, moving on");
		}


		private static void repop()
		{
			if (isReadingDestroyed)
			{
				while (isReadingDestroyed)
					Thread.Sleep(10);
			}

			terminateAllProjectors(false);
			Common.repop();
		}

		/// <summary>
		/// Stops weapons thread.
		/// </summary>
		/// <param name="waitTillHaulted">If true, method will block until weapons are stopped. If false, method will send halt command but will not block.</param>
		private static void stopWeapons(bool waitTillHaulted)
		{
			if (StrikeMission.isShared)
				return; // this game may fly the allies and enemies for everyone (now or in a moment), so the fight goes on
			holderAt(1).changeHaultStatus(true);
			if (!waitTillHaulted)
				return;
			// Spins briefly, then gives the processor away between looks, instead of keeping a core busy.
			SpinWait.SpinUntil(() => holderAt(1).haulted);
		}

		public static void resumeWeapons()
		{
			//The condition below is necessary since when a game loses focus, a pause command is sent to every holder.
			//However, an event could be executing that will resume
			//all holders after it is done.
			//To prevent that event from resuming holders while the game does not have focus,
			//we will block below until we are sure the game has focus.
			while (!Common.gameHasFocus)
				Thread.Sleep(1000);
			holderAt(1).changeHaultStatus(false);
		}

		private static void playNextMissionObjective()
		{
			stopWeapons(true);
			if (Options.demoExpired)
			{
				resumeWeapons();
				repop();
				return;
			}
			// The discovery and Julius scenes used to silence everything; now they lower the sound like the others, so the
			// engine keeps going (2026 forum report). The music still stops for them.
			muteAllObjects(false);
			Common.fadeMusic(Mission.missionNumber == Mission.Stage.discovery
				|| Mission.missionNumber == Mission.Stage.juliusBattle);
			System.Diagnostics.Trace.WriteLine("Made it past suspend threads");
			if (Mission.juliusDieCount == 0)
				Common.playUntilKeyPress(DSound.SoundPath + "/o" + (int)Mission.missionNumber + ".ogg");
			else if (Mission.juliusDieCount < Mission.maxJuliusDieCount)
				Common.playUntilKeyPress(DSound.SoundPath + "/j5-" + Mission.juliusDieCount + ".ogg");

			if (Mission.missionNumber == Mission.Stage.discovery)
			{
				if (!startFight(FightType.betrayal))
				{
					endGame();
					return;
				}
			}

			Mission.Stage prevMission = Mission.missionNumber;
			if (!Mission.isJuliusFight)
				Mission.missionNumber++;
			if (Mission.missionNumber == Mission.Stage.powerPlant ||
				Mission.missionNumber == Mission.Stage.chopperFight ||
				Mission.isJuliusFight)
			{
				Common.fadeMusic();
				Common.startMusic();
			}
			if (Mission.missionNumber != Mission.Stage.gameEnd)
			{
				Common.restoreMusic();
				resumeAndUnmute();
			}
			if (!Common.isValidLicense()
							&& prevMission == Mission.Stage.missileHit)
			{
				((Aircraft)Mission.player).endDemo();
				return;
			}
		}

		public static void advanceToNextMission(Projector v)
		{
			if (isGameFinished())
				return; //player could access this method if destroyed
			if (Options.mode == Options.Modes.mission)
			{
				if (v.Equals(Mission.player))
				{
					playNextMissionObjective();
					if (Mission.missionNumber == Mission.Stage.radarTowers)
						Mission.setUpBridge();
				}

				//Below, radar towers carry out missile attacks,
				//and also must be destroyed
				if (v == Mission.player || v is RadarTower)
				{
					if (Mission.isDestroyingRadar)
					{
						if (Mission.radarCount == 0)
						{
							Mission.isDestroyingRadar = false;
							Mission.createNewJuliusAircraft(208f, 210f);
							Mission.isJuliusFight = true;
							Mission.refueler.setJuliusHoverPosition();
							playNextMissionObjective();
						}
					} //if destroying radar
				} //if radar tower

				if (v is TrainingCamp)
				{
					playNextMissionObjective();
					Mission.setUpAirbase();
				}

				if (v is Bridge)
				{
					playNextMissionObjective();
					Mission.isDestroyingRadar = true;
					Mission.setUpRadarStations();
				}

				if (v is PowerPlant)
				{
					playNextMissionObjective();
					holderAt(0).add(new Chopper(300, 190));
					holderAt(0).add(new Chopper(313, 190));
					holderAt(0).add(new Chopper(308, 170));
					holderAt(0).add(new Chopper(308, 200));
					Mission.isSwarm = true;
				}

				if (v is AirBase)
				{
					playNextMissionObjective();
					for (int i = 1; i <= 2; i++)
						Mission.createNewFighter(Mission.airbase.x, Mission.airbase.y);
					Mission.setUpPowerPlant();
				}
				if (v is Chopper)
				{
					if (Mission.isJuliusFight)
						return;
					Mission.chopperCount--;
					if (Mission.chopperCount == 0)
					{
						Mission.isSwarm = false;
						playNextMissionObjective();
					}
				}

				if (v is JuliusAircraft)
				{
					//JuliusAircraft will update dieCount when it explodes, so no need to do it here.
					if (Mission.juliusDieCount == Mission.maxJuliusDieCount)
						Mission.isJuliusFight = false;
					//Need to negate juliusFight flag before calling playNextObjective, otherwise it will play
					//A julius reincarnation message.
					playNextMissionObjective();
				} //if juliusAircraft
			} //if mode is mission
		}

		/// <summary>Says how the practice range went: targets hit and the time taken.</summary>
		private static void announcePracticeRangeEnd()
		{
			List<Projector> dead = getDeadObjects();
			int hit = 0;
			bool playerDown = false;
			if (dead != null)
			{
				foreach (Projector p in dead)
				{
					if (p.Equals(Mission.player))
						playerDown = true;
					else if (p is Aircraft)
						hit++;
				}
			}
			TimeSpan elapsed = TimeSpan.FromMilliseconds(Math.Max(0, Environment.TickCount64 - PracticeRange.startedAtMs));
			SapiSpeech.speak(PracticeRange.summary(hit, elapsed, playerDown), SapiSpeech.SpeakFlag.interruptable);
		}

		private static void announceMissionDMStatus()
		{
			if (Mission.isMission)
			{
				SelfVoice.nStop = false;
				SelfVoice.NLS(DSound.NSoundPath + "/deathmatch.wav&#" + (++Mission.deathMatchesComplete));
				List<Projector> d = getDeadObjects();

				if (d != null
								&& !d.Contains(Mission.player))
				{
					Mission.deathMatchScore += Mission.pointsWorth;
					miscSound = DSound.loadOgg(DSound.SoundPath + "/win.ogg");
					miscSound.play();
				}
				else
				{
					miscSound = DSound.loadOgg(DSound.SoundPath + "/dl" + Common.getRandom(1, 6) + ".ogg");
					miscSound.play();
				} //if player won

				Common.waitUntilSkipped(miscSound); // Enter or Q skips the commentary
				SelfVoice.NLS(DSound.NSoundPath + "/score.wav&#" + Mission.deathMatchScore + "&" + DSound.NSoundPath + "/outof.wav&#" + Mission.passingDeathMatchScore);

				if (Mission.deathMatchScore >= Mission.passingDeathMatchScore)
				{
					miscSound = DSound.loadOgg(DSound.SoundPath + "/dv.ogg");
					Common.fadeMusic();
					miscSound.play();
					Common.waitUntilSkipped(miscSound);
				} //if pass

				SelfVoice.nStop = true;
				Mission.writeToFile();
			} //if isMission

			if (Options.mode == Options.Modes.teamDeath)
			{
				if (Client.serverEndsTeamDeath)
				{
					// The server says which team won, once it's over: with three teams it may go on after we're down.
					// Our own team hears the fanfare if it's the one left.
					if (Options.serverEndedGame && Mission.player != null && Mission.player.damage > 0
						&& MatchRules.teamDeathOver(false, bColor, gColor, rColor, yColor))
						playTeamWin();
					return;
				}
				//Find out which team value has > 0 players, this is winner
				int t = Math.Max(bColor, Math.Max(gColor, Math.Max(rColor, yColor)));
				Projector.TeamColors winningTeam;
				if (t == bColor)
					winningTeam = Projector.TeamColors.blue;
				else if (t == gColor)
					winningTeam = Projector.TeamColors.green;
				else if (t == rColor)
					winningTeam = Projector.TeamColors.red;
				else
					winningTeam = Projector.TeamColors.yellow;
				int winningTeamNum = (int)winningTeam;
				SelfVoice.NLS("t" + winningTeamNum + ".wav");
				playTeamWin();
			} //if team death
		}

		private static void playTeamWin()
		{
			OggBuffer teamWin = DSound.loadOgg(DSound.NSoundPath + "/tw" + Common.getRandom(1, 2) + ".ogg");
			teamWin.play();
			while (teamWin.isPlaying())
				Thread.Sleep(10);
		}

		private static void announceMissionRaceStatus()
		{
			System.Diagnostics.Trace.WriteLine("Checking announce race");
			if (Mission.isMission)
			{
				System.Diagnostics.Trace.WriteLine("Called announce race");
				SelfVoice.nStop = false;
				SelfVoice.NLS(DSound.NSoundPath + "/race.wav&#" + (++Mission.racesComplete));
				List<Aircraft> obj = getRanks();
				if (obj == null)
				{
					miscSound = DSound.loadOgg(DSound.SoundPath + "/rl" + Common.getRandom(1, 6) + ".ogg");
					miscSound.play();
				} //if player died and no crafts one the race
				else
				{
					if (Mission.player.Equals((Projector)obj[0]))
					{
						miscSound = DSound.loadOgg(DSound.SoundPath + "/win.ogg");
						miscSound.play();
					}
					else
					{ //if race done but player lost
						miscSound = DSound.loadOgg(DSound.SoundPath + "/rl" + Common.getRandom(1, 6) + ".ogg");
						miscSound.play();
					} //if player won race
				} //if getRank is null
				Common.waitUntilSkipped(miscSound); // Enter or Q skips the commentary
				System.Diagnostics.Trace.WriteLine("Done playing misc sound");
				SelfVoice.NLS(DSound.NSoundPath + "/score.wav&#" + Mission.racingScore + "&" + DSound.NSoundPath + "/outof.wav&#" + Mission.passingRacingScore);
				if ((Mission.racingScore >= Mission.passingRacingScore))
				{ //if won race sim.
					miscSound = DSound.loadOgg(DSound.SoundPath + "/rv.ogg");
					miscSound.play();
					Common.waitUntilSkipped(miscSound);
				} //if pass

				SelfVoice.nStop = true;
				Mission.writeToFile();
			} //if isMission
		}

		////This method haults the calling thread until
		////until all Projectors have signaled terminated.
		////This method is usually used to stop any moving Projectors
		////at game end.
		private static void waitForAllProjectors()
		{
			System.Diagnostics.Trace.WriteLine("Waiting for all objects to stop...");
			if (holderArray != null)
			{
				if (holderArray.Count > 0)
				{
					////if objects could still be accessing the array,
					////don't clear it until they have stopped.
					bool allClear = false;
					while (!allClear)
					{
						allClear = true;
						foreach (Holder h in holderArray)
						{
							System.Diagnostics.Trace.WriteLine(h.stopped);
							if (!h.stopped)
								allClear = false;
						} //for
						Thread.Sleep(10);
					} //while !allClear
				} //if things in holderArray
			} //if holderArray!=null
			System.Diagnostics.Trace.WriteLine("Done waiting, moving on.");
		}

		private static void waitForProjector(Projector p)
		{
			while (!p.isTerminated)
			{
				Thread.Sleep(Common.intervalMS);
			}
		}


		public static bool isGameFinished(bool checkPlayer)
		{
			if (Options.entryMode == 1)
				checkPlayer = false;
			return Options.requestedShutdown
	  || (Options.isPlayingOnline && Client.closed) //server down
			|| Options.abortGame
			|| Options.serverEndedGame
			|| isRaceFinished(checkPlayer)
					  || isDeathMatchFinished()
					  || isMissionFinished()
					  || isTrainingFinished()
					  || isTeamDeathFinished()
					  || (checkPlayer && isFFAFinished())
					  || (checkPlayer && Mission.player.damage <= 0)
					  || (Options.mode == Options.Modes.mission
					  && Mission.player.isRequestedTerminated)
					  || Options.demoExpired;
		}

		public static bool isGameFinished()
		{
			return isGameFinished(true);
		}

		public static void addTerminated(Projector p)
		{
			lock (terminatedArray)
			{
				terminatedArray.Add(p);
			}
		}
		public static bool isMissionFinished()
		{
			if (Options.mode != Options.Modes.mission)
				return false;
			if (Mission.missionNumber == Mission.Stage.gameEnd)
				return true;
			//lets you fight julius
			return false;
		}

		public static Projector getNearestObject(Projector requester, params Projector[] objects)
		{
			if (objects == null)
			{
				return (null);
			}
			RelativePosition[] r = new RelativePosition[objects.Length];
			RelativePosition[] rSorted = new RelativePosition[objects.Length];
			int i = 0;
			float x = requester.x;
			float y = requester.y;
			float z = requester.z;
			int direction = requester.direction;

			for (i = 0; i <= r.Length - 1; i++)
			{
				float tX = objects[i].x;
				float tY = objects[i].y;
				float tZ = objects[i].z;
				int tDirection = objects[i].direction;
				r[i] = Degrees.getPosition(x, y, z, direction, tX, tY, tZ, tDirection);
			}
			Array.Copy(r, rSorted, r.Length);
			Array.Sort(rSorted);
			for (i = 0; i <= r.Length - 1; i++)
			{
				if (rSorted[0].Equals(r[i]))
				{
					rSorted = null;
					r = null;
					return (objects[i]);
				}
			}
			return (null);
		}

		/// <summary>
		/// Retrieves the Projector with the specified tag.
		/// </summary>
		/// <param name="id">The ID or tag of the object to retrieve.</param>
		/// <returns>The object if it was found, or NULL otherwise. This method uses TryGetValue since it is possible to test for tags that don't exist, especially in an online game.</returns>
		public static Projector objectAt(String id)
		{
			Projector p = null;
			// Called from the network thread and every game thread while missiles are added and removed,
			// so it must hold the same lock as the code that changes the table.
			Dictionary<String, Projector> table = theArray;
			if (table == null || id == null)
				return null;
			lock (table)
				return (!table.TryGetValue(id, out p)) ? null : p;
		}

		/// <summary>
		/// Returns a copy of every object in the table, safe to loop over while other threads add or remove objects.
		/// </summary>
		public static List<KeyValuePair<String, Projector>> getObjectsSnapshot()
		{
			Dictionary<String, Projector> table = theArray;
			if (table == null)
				return new List<KeyValuePair<String, Projector>>();
			lock (table)
				return table.ToList();
		}

		/// <summary>Cuts off "... destroyed", if it is being read (the player is skipping their crash).</summary>
		public static void stopReadingDestroyed()
		{
			if (isReadingDestroyed)
				requestedReadStop = true;
		}

		private static void readDestroyed()
		{
			if (Options.mode == Options.Modes.training)
				return;
			if (!Options.isPlayingOnline)
			{
				if (isReadingDestroyed)
				{
					requestedReadStop = true;
					while (isReadingDestroyed)
						Thread.Sleep(5);
				}
				isReadingDestroyed = true;
				ExtendedAudioBuffer n = SelfVoice.startOrSay(DSound.NSoundPath + "/o" + dName + ".wav");
				while (n != null && DSound.isPlaying(n))
				{
					if (requestedReadStop)
						break;
					Thread.Sleep(5);
				}
				if (n != null)
					DSound.unloadSound(ref n);

				if (!requestedReadStop)
				{
					n = SelfVoice.startOrSay(DSound.NSoundPath + "/d"
					 + Common.getRandom(1, 4) + ".wav");
					while (n != null && DSound.isPlaying(n))
					{
						if (requestedReadStop)
							break;
						Thread.Sleep(5);
					}
					if (n != null)
						DSound.unloadSound(ref n);
				} //if ! readstop
			} // if !online
			  //Every call to this method is guaranteed to come across this block of code.
			requestedReadStop = false;
			isReadingDestroyed = false;
		}


		//Returns the index at which new holder was added
		public static int registerHolder()
		{
			return (holderArray.Add(new Holder()));
		}

		public static int registerHolder(Holder h)
		{
			return (holderArray.Add(h));
		}

		public static Holder holderAt(int index)
		{
			if (holderArray == null)
				return (null);
			return (
				(Holder)holderArray[index]
				);
		}

		public static void disposeAllProjectors()
		{
			if (theArray == null)
				return;
			foreach (Projector p in theArray.Values)
				p.Dispose();
		}

		public static String getSector(Projector p, bool returnFormatted)
		{
			int r = (int)p.x / 10;
			int c = (int)p.y / 10 + 1;
			if (r < 0
				|| c < 1
				|| c > sectorRows.Length * 10)
				return ((!returnFormatted) ? ""
					: "sec.wav"); //just sector with no designation
			int col = c;
			String sec = SectorMath.rowName(r) + "," + col;
			if (!returnFormatted)
				return (sec);
			return (Common.sectorToString(sec));
		}

		/// <summary>
		/// For a jet off the edge of the sector grid: which way to turn to get back, such as "head for course 90".
		/// Sector rows grow with x and columns with y; course 0 is toward +y and course 90 toward +x.
		/// </summary>
		public static String describeWayToMap(Projector p)
		{
			float tx = Math.Max(0f, p.x), ty = Math.Min(Math.Max(0f, p.y), sectorRows.Length * 100f - 1f);
			if (tx == p.x && ty == p.y)
				return "";
			int course = Degrees.GetDegreesBetween(p.x, p.y, tx, ty);
			return "head for course " + course;
		}

		//returns a self-voice formatted representation of sector
		public static String getSector(Projector p)
		{
			return getSector(p, true);
		}


		private static String getID()
		{
			bool validID = false;
			String theID = null;
			while (!validID)
			{
				char[] chars = new char[Common.getRandom(10, 30)];
				int n = chars.Length;
				for (int i = 0; i < n; i++)
				{
					//If set, we will select a number 0-9,
					//else a letter
					bool selectNumber = Common.getRandom(1, 2) == 2;
					if (selectNumber)
						chars[i] = (char)Common.getRandom('0', '9');
					else
						chars[i] = (char)Common.getRandom('A', 'Z');
				}
				theID = new String(chars);
				lock (theArray)
					validID = !theArray.ContainsKey(theID);
			} //while
			return theID;
		}

		/// <summary>
		///  Gets all IDs in the object table.
		///  This includes projectiles. You can enumerate over the collection using
		///  type String.
		/// </summary>
		/// <returns>KeyCollection containing all IDS</returns>
		public static Dictionary<String, Projector>.KeyCollection getAllIDs()
		{
			return theArray.Keys;
		}

		public static String[] getAllNonWeaponIDs()
		{
			// Built from a snapshot: looping over the live table from the spectator or save thread could fail
			// with "collection was modified" when a missile was fired at the same moment.
			return getObjectsSnapshot().Where(e => !(e.Value is WeaponBase)).Select(e => e.Key).ToArray();
		}

		public static void clearLocks(String id)
		{
			// Runs on the network thread when a player leaves or dies. Loop over a snapshot so missiles being
			// fired or destroyed on the game threads can't make this fail.
			foreach (KeyValuePair<String, Projector> entry in getObjectsSnapshot())
			{
				MissionObjectBase o = entry.Value as MissionObjectBase;
				if (o != null && o.weapon != null)
					o.removeLockIf(id);
			}
		}

		public static void incrementTeam(Projector.TeamColors c)
		{
			if (c == Projector.TeamColors.blue && ++bColor == 0)
				bColor++;
			else if (c == Projector.TeamColors.green && ++gColor == 0)
				gColor++;
			else if (c == Projector.TeamColors.red && ++rColor == 0)
				rColor++;
			else if (c == Projector.TeamColors.yellow && ++yColor == 0)
				yColor++;
		}
		public static void decrementTeam(Projector.TeamColors c)
		{
			if (c == Projector.TeamColors.blue)
				bColor--;
			else if (c == Projector.TeamColors.green)
				gColor--;
			else if (c == Projector.TeamColors.red)
				rColor--;
			else if (c == Projector.TeamColors.yellow)
				yColor--;
		}

		public static void clearServerData()
		{
			bColor = -1; rColor = -1; gColor = -1; yColor = -1;
			Options.serverEndedGame = false;
			Client.clearServerData();
		}

		/// <summary>
		///  Starts spectator mode. This method creates a new thread so the calling emthod doesn't block.
		/// </summary>
		/// <param name="intro">Said first, with the first player being tracked (or null).</param>
		public static void startSpectatorMode(String intro = null)
		{
			int game = Volatile.Read(ref gameNumber);
			spectatorThread = new Thread(() => startSpectatorModeThread(intro, game));
			spectatorThread.Start();
		}
		/// <summary>Q while watching: stops this spectator's own speech, never the pilot's.</summary>
		private static readonly ExtraItem[] spectatorKeys = { new ExtraItem(Aircraft.Action.stopSAPI, new ExtraItemFunction(Aircraft.stopSpeech)) };

		private static void startSpectatorModeThread(String intro, int game)
		{
			bool endSpectatorMode = false;
			bool leftWithEscape = false;
			bool dirtyTrack = true; //Pick random player to spectate when first entering mode.
									// In a co-op strike the list holds the other pilots' jets, not the mission's targets, and the mission goes on
									// (kills, waves, Tab then O) while we watch.
			bool strike = Options.mode == Options.Modes.onlineStrike;
			if (m_objectCount == 0 && !strike)
			{
				SapiSpeech.speak((intro == null ? "" : intro + " ") + "There are no players currently in the game. You can wait for players or press ESCAPE to exit.", SapiSpeech.SpeakFlag.interruptable);
				intro = null;
			}
			long lastPass = Environment.TickCount64;
			while (!endSpectatorMode)
			{
				if (!isCurrentGame(game))
					return; // that game ended while a menu was open here, and we're already out of it
				bool picked = true;
				if (m_objectCount > 0 //in case spectator has entered game with 0 players, IE: empty FFA
					&& (DXInput.isFirstPress(Key.L) || dirtyTrack))
					picked = chooseTracked(strike, dirtyTrack, ref intro);
				if (picked) // otherwise try again next time round, as before
					dirtyTrack = trackedJetGone();
				if (strike)
				{
					StrikeMission.spectatorTick();
					// With a pilot to watch, the status panel below answers Tab then O.
					if (trackedObject == null && DXInput.isKeyHeldDown(Key.Tab) && DXInput.isFirstPress(Key.O))
						SapiSpeech.speak(StrikeMission.statusText(null), SapiSpeech.SpeakFlag.interruptableButStop);
				}
				(trackedObject as Aircraft)?.spectatorStatusKeys(); // F1 to F5 and the Tab status panel
				if (!isCurrentGame(game))
					return;
				leftWithEscape = DXInput.isFirstPress(Key.Escape);
				if (leftWithEscape || isGameFinished())
					endSpectatorMode = true;
				else if (strike)
				{
					// A pass takes about 50 ms; a much longer one had a menu or text box open.
					long pass = Environment.TickCount64;
					bool wasBusy = pass - lastPass > 400;
					lastPass = pass;
					if (StrikeMission.respawnTick(DXInput.isKeyHeldDown(Key.Return), wasBusy))
					{
						respawnInStrike();
						return; // we're flying again
					}
				}
				Common.executeExtraCommands(Common.getServerItems());
				Common.executeExtraCommands(spectatorKeys);
				Thread.Sleep(50);
			} //while !endSpectatorMode
			if (Options.requestedShutdown || !isCurrentGame(game))
				return;
			// Leaving with Escape tells the server we're leaving the game (see Common.repop). When the server ended a
			// co-op strike, it has already put us back in the lobby, where "leaving" would log us off; so go back to the
			// hangar like the pilots do.
			if (leftWithEscape || !strike)
				Options.abortGame = true; //force local game to end and send disconnectMe command to server (see Common.repop)
			endGame();
		}

		/// <summary>
		/// The server let us back into the co-op strike we were shot down in: a new jet on the runway, full of fuel and
		/// weapons, with the mission's targets as they are. Runs on the spectator thread, which ends after it.
		/// </summary>
		private static void respawnInStrike()
		{
			// Stop following the pilot we were watching.
			Projector watched = String.IsNullOrEmpty(currentTrack) ? null : objectAt(currentTrack);
			watched?.removeSpectator();
			Client.watchCockpit(null);
			currentTrack = null;
			trackedObject = null;

			Aircraft old = (Aircraft)Mission.player;
			Aircraft mine = new Aircraft(0, 1500, old.name, false, new Track(Options.currentTrack), true);
			mine.role = OnlineRole.sender;
			mine.jetAnnounced = old.jetAnnounced;
			if (mine.jet != old.jet)
			{ // the jet the server had us fly in this game, such as the host's
				mine.applyJet(old.jet);
				mine.rearm();
			}
			mine.setID(Client.serverTag);
			Client.addSender(mine.id);
			// The new jet has to be the player before we stop being a spectator: a pilot whose jet is gone ends the game.
			Mission.player = mine;
			String text = StrikeMission.respawned();
			holderAt(0).add(mine);
			startAllThreads();
			SapiSpeech.speak(text, SapiSpeech.SpeakFlag.interruptable);
		}

		/// <summary>
		/// True if the jet we were watching is no longer in the game. Its pilot may be back already in a new jet with the
		/// same id; that used to pass for the old one, so the spectator went on listening from where the old jet crashed,
		/// hearing little or nothing, and L did nothing when it was the only jet left (forum report, Dec 2026).
		/// </summary>
		private static bool trackedJetGone()
		{
			if (String.IsNullOrEmpty(currentTrack) || objectAt(currentTrack) == trackedObject)
				return false;
			currentTrack = null;
			trackedObject = null;
			return true;
		}

		/// <summary>
		/// The spectator's player list (L): picks who to follow, at random the first time. Only the pilots' jets are
		/// listed. False if nobody was picked and it should be tried again.
		/// </summary>
		private static bool chooseTracked(bool strike, bool dirtyTrack, ref String intro)
		{
			// Players can join or leave while this runs, so size the menu from one snapshot of the table.
			String[] ids = getWatchablePilotIDs();
			if (ids.Length == 0)
			{
				if (strike && intro != null)
				{
					SapiSpeech.speak(intro + " No other pilots are flying right now.", SapiSpeech.SpeakFlag.interruptable);
					intro = null;
				}
				return false;
			}
			String[] names = new String[ids.Length];
			for (int i = 0; i < ids.Length; i++)
			{
				Projector tracked = objectAt(ids[i]);
				//Make current id tracked a blank option so it can't be selected.
				names[i] = (tracked == null || (!String.IsNullOrEmpty(currentTrack) && currentTrack.Equals(ids[i]))) ? "" : Common.spokenNameOf(tracked);
			} //for
			if (ids.Length == 1 && !string.IsNullOrEmpty(currentTrack) && currentTrack.Equals(ids[0]))
				return false;           //No need to present menu if we're spectating a craft and its the only craft in the game.

			int choice = (dirtyTrack) ? Common.getRandomItem(names) : Common.GenerateMenu(null, names);
			if (choice == -1)
				return false;
			Projector chosen = objectAt(ids[choice]);
			if (chosen == null)
				return false; // Left the game while the menu was open.
			Projector previous = String.IsNullOrEmpty(currentTrack) ? null : objectAt(currentTrack);
			if (previous != null && !dirtyTrack)
				previous.removeSpectator();
			currentTrack = ids[choice];
			trackedObject = chosen;
			chosen.setSpectator();
			Client.watchCockpit(currentTrack); // their game sends its cockpit while we watch
			SapiSpeech.speak((intro == null ? "" : intro + " ") + "You are now tracking " + names[choice], SapiSpeech.SpeakFlag.interruptable);
			intro = null;
			return true;
		}

		/// <summary>
		/// The other pilots' jets still flying. Not a co-op strike's own enemies, and not team death's carriers: a carrier
		/// has no cockpit to listen from, and a spectator sent to one at random heard nothing.
		/// </summary>
		private static String[] getWatchablePilotIDs()
		{
			return getObjectsSnapshot().Where(e => e.Value is Aircraft && e.Value != Mission.player
				&& e.Value.damage > 0 && !e.Value.isStrikeCraft && !StrikeMission.isMissionEnemy(e.Value)).Select(e => e.Key).ToArray();
		}

		/// <summary>
		/// This method will be called in response to  the cmd_requestCreate command sent before creating the player's aircraft.
		/// This method will be called from Client and will be in response to the cmd request.
		/// It will contain position for the player's aircraft. See Server.performCMDRCV for more information.
		/// </summary>
		/// <param name="name">The name of the player</param>
		/// <param name="maxWeight">The maximum weight capacity.</param>
		public static void createPlayer(String name, int maxWeight)
		{
			playerName = name;
			Track t = new Track(Options.currentTrack);
			holderAt(0).add(Mission.player = new Aircraft(0, 1500, name,
			   false, t));
			Mission.player.setWeight(maxWeight);
			Mission.player.role = OnlineRole.sender;
			Mission.player.setID(Client.serverTag);
			waitForPlayers();
		}

		/// <summary>
		/// This method will be called by Client.processRCV,
		/// and will create a copy of an aircraft created on the server.
		/// This method will only run as the result of a cmd_distributeServerTag command from another client.
		/// </summary>
		/// <param name="id">The ID of the object to create, sent by the server</param>
		/// <param name="name">The user-friendly name of this object, as sent by the server</param>
		/// <param name="role">The role, whether receiver or sender or bot.</param>
		/// <param name="type">The type of the object to create, defined by ObjectType found in the Client class.</param>
		/// <returns>The created object</returns>
		public static Projector createObjectFromServer(String id, String name, OnlineRole role, ObjectType type)
		{
			Projector obj = Interaction.objectAt(id);
			if (obj != null)
			{
				obj.stopRequestingTerminate();
				obj.role = role;
				Client.setNewJoin();
				return obj;
			}
			Track t = new Track(Options.currentTrack);
			Projector p = null;
			if (type == ObjectType.aircraft)
				p = new Aircraft(0, 1500, name, true, t);
			else if (type == ObjectType.carrierBlue)
				p = new AircraftCarrier(5f, 5f);
			else if (type == ObjectType.carrierGreen)
				p = new AircraftCarrier(5f, 10f);
			else if (type == ObjectType.carrierRed)
				p = new AircraftCarrier(8f, 5f);
			else if (type == ObjectType.carrierYellow)
				p = new AircraftCarrier(8f, 10f);
			p.role = role;
			holderAt(0).add(p);
			p.setID(id);
			//Client.setNewJoin();
			return p;
		}

		/// <summary>
		/// This method will be called when Client receives the cmd_startGame command.
		/// </summary>
		public static void startMultiplayerGame()
		{
			startAllThreads();
		}

		public static void waitForPlayers()
		{
			playersThread = new Thread(waitForPlayersThread);
			playersThread.Start();
		}

		private static void waitForPlayersThread()
		{
			if (Client.gameHost)
			{
				SelfVoice.playOrSay(DSound.NSoundPath + "/j.wav");
				while (DXInput.isKeyHeldDown(Key.Return))
					Thread.Sleep(5);
			}

			while (!Client.hostStartedGame)
			{
				if (isGameFinished()) //host pressed escape and ended game.
					break;
				Thread.Sleep(50);
			} //while

			giveSignal();
			// A co-op strike: the mission's targets come in once the host starts it.
			if (Options.mode == Options.Modes.onlineStrike && Options.entryMode != 1 && Client.hostStartedGame && !isGameFinished())
				StrikeMission.startOnline(holderAt(0));
			if (Options.entryMode == 1)
			{
				// Watching a co-op strike: follow the mission from its file and what the server says.
				String intro = null;
				if (Options.mode == Options.Modes.onlineStrike && Client.hostStartedGame && !isGameFinished())
					intro = StrikeMission.startWatchingOnly();
				startMultiplayerGame(); //Since spectators never receive a requestCreate command, see Client class for case CSCommon.cmd_requestCreate
				startSpectatorMode(intro);
			}
		}

		private static void giveSignal()
		{
			if (Options.mode != Options.Modes.freeForAll && Options.entryMode != 1 && !Client.gameHost)
			{
				ExtendedAudioBuffer go = DSound.LoadSound(DSound.SoundPath + "/cc6.wav");
				DSound.PlaySound(go, true, false);
				while (DSound.isPlaying(go))
				{
					if (DXInput.isKeyHeldDown() || DXInput.isJSButtonHeldDown())
						break;
					Thread.Sleep(10);
				}
				DSound.unloadSound(ref go);
			}
		}

		/// <summary>
		/// Checks to see if at most num objects remain.
		/// </summary>
		/// <param name="num">The number of objects that are considered maximum.</param>
		/// <returns>True if the number of objects alive is at most num, false otherwise.</returns>
		public static bool areAtMost(int num)
		{
			System.Diagnostics.Trace.WriteLine("Are at most...");
			System.Diagnostics.Trace.WriteLine(m_objectCount);
			return m_objectCount <= num;

		}

		private static bool isTrainingFinished()
		{
			return Mission.trainingFinished;
		}

		/// <summary>
		/// True only while a fist fight (brawl) is being played. The brawl music is chosen from this,
		/// not from the mission stage alone, so loading a game saved just before the brawl plays the normal music.
		/// </summary>
		public static bool isBrawling { get; private set; }

		private static bool startFight(FightType fightType)
		{
			// A brawl happens on foot, indoors: the fight's own sounds are on the always-loud channel and the scenes after it
			// on the cut scene channel, so the game sounds (jet engines and the like) are silenced until it is over. The cut
			// scene before the betrayal fight only lowers them now, and the engines went on under the fight between Colonel
			// Trust and Captain Chase (forum report, Dec 2026).
			float soundsBefore = DSound.getVolumeOfSounds();
			muteAllObjects(true);
			try
			{
				return runFight(fightType);
			}
			finally
			{
				DSound.setVolumeOfSounds(soundsBefore);
			}
		}

		private static bool runFight(FightType fightType)
		{
			Mission.fightType = fightType;
			isBrawling = true;
			Common.startMusic();
			bool won = false;
			bool lost = false;
			List<Person> people = new List<Person>();
			player = new Person(3, 3, 1000, false);
			if (fightType == FightType.betrayal)
			{
				player.initializePunchedSound("fp", 4, "fp1", 4);
				player.initializeSwingSound("fsw", 3, "fsw1", 3);
				player.initializeStepSound("fo", 2);
				player.initializeThrowSounds("ft", 3, "ft1", 2);
			}
			if (fightType == FightType.lastFight1)
			{
				player.initializePunchedSound("fp", 4, "fp-2", 4);
				player.initializeSwingSound("fsw", 3, "fsw-2", 3);
				player.initializeStepSound("fi", 4);
				player.initializeThrowSounds("fg", 1, "ft2", 1);
			}
			if (fightType == FightType.lastFight2)
			{
				player.initializePunchedSound("fp", 4, "fp-2", 4);
				player.initializeSwingSound("fsw", 3, "fsw-2", 3);
				player.initializeStepSound("fl", 4);
				player.initializeThrowSounds("ft", 3, "ft2", 1);
			}
			if (fightType == FightType.lastFight3)
			{
				player.initializePunchedSound("fp", 4, "fp-2", 4);
				player.initializeSwingSound("fsw", 3, "fsw-2", 3);
				player.initializeStepSound("fo", 2);
				player.initializeThrowSounds("ft", 3, "ft2", 1);
			}

			people.Add(player);
			Person opp = new Person(3, 15, 3000, true);
			people.Add(opp);
			if (fightType == FightType.betrayal)
			{
				opp.initializePunchedSound("fp", 4, "fp2", 2);
				opp.initializeSwingSound("fsw", 3, "fsw2", 3);
				opp.initializeStepSound("fo", 2);
				opp.initializeThrowSounds("ft", 3, "ft1", 2);
			}
			if (fightType == FightType.lastFight1)
			{
				opp.initializePunchedSound("fp", 4, "fp-2", 5);
				opp.initializeSwingSound("fsw", 3, "fsw-2", 3);
				opp.initializeStepSound("fi", 4);
				opp.initializeThrowSounds("fg", 1, "ft2", 3);
			}
			if (fightType == FightType.lastFight2)
			{
				opp.initializeStepSound("fl", 4);
				opp.initializePunchedSound("fp", 4, "fp-2", 5);
				opp.initializeSwingSound("fsw", 3, "fsw-2", 3);
				opp.initializeThrowSounds("ft", 3, "ft2", 3);
			}
			if (fightType == FightType.lastFight3)
			{
				opp.initializePunchedSound("fp", 4, "fp-2", 5);
				opp.initializeSwingSound("fsw", 3, "fsw-2", 3);
				opp.initializeStepSound("fo", 2);
				opp.initializeThrowSounds("ft", 3, "ft2", 3);
			}


			List<Furniture> furnishing = new List<Furniture>();
			if (fightType == FightType.betrayal)
			{
				furnishing.Add(new Wall(10, 10, 1000, 10, 0));
				furnishing.Add(new Wall(1, 10, 1000, 10, 0));
				furnishing.Add(new Wall(10, 1, 1000, 0, 10));
				furnishing.Add(new Wall(10, 20, 1000, 0, 10));
				furnishing.Add(new Shelf(3, 19, 1000, 0, 1));
				furnishing.Add(new Shelf(7, 19, 1000, 0, 1));
				furnishing.Add(new Desk(5, 5, 500, 1, 1));
				MapNode.buildMap(furnishing, 10, 20);
				MapNode.loadAStarFromFile("maps/map1.tdv");
			}
			else if (fightType == FightType.lastFight1)
			{
				furnishing.Add(new SandBar(10, 10, 1000, 10, 0));
				furnishing.Add(new SandBar(1, 10, 1000, 10, 0));
				furnishing.Add(new SandBar(10, 1, 1000, 0, 10));
				furnishing.Add(new SandBar(10, 20, 1000, 0, 10));
				furnishing.Add(new BurningWreckage(5, 5, 1, 1, 1));
				MapNode.buildMap(furnishing, 10, 20);
				MapNode.loadAStarFromFile("maps/map2.tdv");
			}
			else if (fightType == FightType.lastFight2)
			{
				furnishing.Add(new Wall(10, 10, 1000, 10, 0));
				furnishing.Add(new Wall(1, 10, 1000, 10, 0));
				furnishing.Add(new Wall(10, 1, 1000, 0, 10));
				furnishing.Add(new Wall(10, 20, 1000, 0, 10));
				furnishing.Add(new Shelf(6, 19, 1000, 0, 5));
				MapNode.buildMap(furnishing, 10, 20);
				MapNode.loadAStarFromFile("maps/map3.tdv");
			}
			else if (fightType == FightType.lastFight3)
			{
				furnishing.Add(new Wall(10, 10, 1000, 10, 0));
				furnishing.Add(new Wall(1, 10, 1000, 10, 0));
				furnishing.Add(new Wall(10, 1, 1000, 0, 10));
				furnishing.Add(new Wall(10, 20, 1000, 0, 10));
				furnishing.Add(new Shelf(3, 19, 1000, 0, 1));
				furnishing.Add(new Shelf(7, 19, 1000, 0, 1));
				furnishing.Add(new Desk(5, 5, 500, 1, 1));
				MapNode.buildMap(furnishing, 10, 20);
				MapNode.loadAStarFromFile("maps/map4.tdv");
			}

			DSound.setOrientation(0f, 0f, 1f, 0f, 1f, 0f);
			BrawlBeeps beeps = new BrawlBeeps();
			while (!won && !lost)
			{
				if (Options.isPaused && OperatingSystem.IsAndroid()) // a call, or the player is in another app
				{
					Thread.Sleep(50);
					continue;
				}
				foreach (Person person in people)
				{
					person.things.Clear();
					foreach (Person p in people)
						person.things.Add(p);
					foreach (Furniture f in furnishing)
						person.things.Add(f);
				}
				foreach (Person p in people)
					p.move();
				beeps.tick(player, opp);
				lost = player.damage <= 0;
				if (!lost)
					won = opp.damage <= 0;
				if (DXInput.isFirstPress(Key.H, false))
				{
					Common.executeSvOrSr(() =>
					{
						SelfVoice.setPathTo("n");
						SelfVoice.NLS("#" + player.getHealthPercentage() + "&p.wav", true, true);
					}, () => SapiSpeech.speak($"{player.getHealthPercentage()}%"), Options.statusVoiceMode);
				}
				if (DXInput.isFirstPress(Key.B, false))
					beeps.toggle();
				if (DXInput.isFirstPress(Key.T, false))
				{
					Common.executeSvOrSr(() =>
					{
						SelfVoice.setPathTo("n");
						SelfVoice.NLS("#" + opp.getHealthPercentage() + "&p.wav", true, true);
					}, () => SapiSpeech.speak($"{opp.getHealthPercentage()}%"), Options.statusVoiceMode);
				}
				Common.executeExtraCommands(Common.musicExtraItem);
				Thread.Sleep(5);
			} //while
			isBrawling = false;
			beeps.cleanUp();
			Common.fadeMusic();
			player.cleanUp();
			opp.cleanUp();
			foreach (Furniture f in furnishing)
				f.cleanUp();

			if (fightType == FightType.betrayal)
			{
				if (won)
				{
					Common.playUntilKeyPress(DSound.SoundPath + "/o5-1.ogg", 5, true);
					return true;
				}
				else
				{
					Common.playUntilKeyPress(DSound.SoundPath + "/o5-2.ogg", 5, true);
					return false;
				}
			}

			if (fightType >= FightType.lastFight1 && fightType <= FightType.lastFight3)
			{
				if (lost)
				{
					Common.playUntilKeyPress(DSound.SoundPath + "/vl1.ogg");
					Common.playUntilKeyPress(DSound.SoundPath + "/vl2.ogg");
					return false;
				}
				DSound.playAndWait(DSound.SoundPath + "/fdie" + ((int)fightType) + ".wav");
				if (fightType == FightType.lastFight3)
					return true;
				Common.playUntilKeyPress(DSound.SoundPath + "/v" + ((int)(++fightType)) + ".ogg", 5, true);
				return startFight(fightType);
			}
			return false;
		}

		/// <summary>
		/// Mutes everything, including weapons.
		/// </summary>
		/// <param name="hardMute">If true, an aggressive mute is performed. If false, just volume is lowered.</param>
		public static void muteAllObjects(bool hardMute)
		{
			DSound.setVolumeOfSounds(hardMute ? 0.0f : 0.2f);
		}

		/// <summary>
		/// Unmutes everything, including weapons.
		/// </summary>
		public static void unmuteAllObjects()
		{
			System.Diagnostics.Trace.WriteLine($"Called unmute at location {Environment.StackTrace}");
			DSound.setVolumeOfSounds(1.0f);
		}

		/// <summary>
		/// Stops weapons and mutes everything.
		/// </summary>
		/// <param name="hardMute">If true, sounds are stopped. If false, sounds are just lowered in volume.</param>
		public static void stopAndMute(bool waitUntilHalted, bool hardMute)
		{
			stopWeapons(waitUntilHalted);
			muteAllObjects(hardMute);
		}

		/// <summary>
		/// Stops weapons and mutes everything. This method implements a non-aggressive mute.
		/// </summary>
		/// <param name="waitUntilHalted">If true, method blocks until weapons are stopped; if false, method will not block, but halt command will be sent and method will return immediately.</param>
		public static void stopAndMute(bool waitUntilHalted)
		{
			stopAndMute(waitUntilHalted, false);
		}

		public static void resumeAndUnmute()
		{
			unmuteAllObjects();
			resumeWeapons();
		}

	} //class
}
