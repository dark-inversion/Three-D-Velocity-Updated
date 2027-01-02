/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*
* Changes (2026, multiplayer stability): an error with one player's connection or data now removes only that
* player instead of ending the game, dropped players' connections are closed, the game list description no longer
* reads the player list from the lobby thread, and Team Death carrier/bot announcements include the team field the
* client expects.
* Changes (2026, accounts and admin tools): kills, deaths and match results go to the players' saved stats, stats,
* leaderboard and admin commands work in games too, and players kicked by an admin are removed.
* Changes (2026, co-op strike): GameType coopStrike. Every pilot flies the same mission file; the server counts the
* enemies destroyed (StrikeReferee), keeps the clock, and ends the mission for everyone with the result.
* Changes (2026, online racing): GameType race. The server sends the track, follows every racer with RaceReferee,
* announces laps and finishes, and ends the race with results and valor points for the places.
* Changes (2026, watching games): spectators can join a game under way and are started at once; a pilot shot down
* in a co-op strike can come back if the mission allows it (cmd_strikeRespawn), can stay to watch (cmd_strikeWatch) and spectators can ask how it stands (cmd_strikeProgress).
* Changes (2026, team death and hosts): the server ends a team death once one team has pilots left (with two, three or
* four teams), says and records which team won, and puts everyone back in the hangar. A death match or team death goes
* on when its host is shot down, only the host can start one, and players who join just as a game ends are put back in
* the hangar with everyone else.
* Changes (2026, online lag): each pass handles up to MaxPacketsPerPass messages from a player, not one.
* Changes (Dec 31 2026, forum request): pilots can join a co-op strike under way, or come back to one they dropped out of (canJoinPartway).
* Changes (Dec 30 2026, co-op allies): allies in co-op strikes: whose game flies them, who leads, and what they destroy (StrikeCrew.cs).
* Changes (Jan 2 2027, forum request): missions with must kill and don't kill targets.
* Changes (Jan 2 2027, forum request): missions with a goal area or a game over area (cmd_strikeArea).
*/
#define SERVER
using System;
using System.Diagnostics;
using System.Collections;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Text;
using System.Net;
using System.Net.Sockets;

namespace TDVServer
{
	public class Game
	{
		public enum GameType
		{
			freeForAll = 8,
			oneOnOne,
			teamDeath,
			// 11 is the game's own Options.Modes.testing; the game reads this number as its mode.
			race = 12,
			// The game's Options.Modes.onlineStrike has the same number.
			coopStrike = 13
		}
		private enum DisconnectMethod
		{
			gameEnded,
			midGame
		}
		public enum ObjectType : byte
		{
			aircraft,
			carrierBlue,
			carrierGreen,
			carrierRed,
			carrierYellow
		}

		private Object returnsLock;
		private List<Player> returns;
		private List<Player> unlockedReturns;
		private bool closed; // the game is over and takes no more players; guarded by returnsLock
		public event Server.gameFinishedHandler gameFinished;
		private bool modifiedClientList;
		private bool requestPause;
		private bool paused;
		private bool canEvaluateGameEnd; //if set, conditions to end the game will be evaluated.
										 //This flag is set either if this is an FFA game, or when the first player is added to a non-FFA game, since end-of-game
										 //is most often determined by if there are zero players remaining in the game.
		private bool forceGameEnd; //if true, this game has been forced to end.
								   //This may happen if a player in Team Death disconnects, giving the others an unfair advantage (used to thwart cheating!)
		private String reason; //If forceGameEnd is set, contains the reason why (optional)
		private string serverMessage; //used to send critical server messages
		private long next;
		private Dictionary<String, Player> clientList;
		private List<BotInfo> bots;
		private readonly AntiCheat antiCheat = new AntiCheat();
		// Team Death: the teams whose carrier is already out, and the pilots who were shot down but whose games haven't
		// left yet (they no longer count for their team). This game's thread only.
		private readonly HashSet<TeamColors> teamsWithCarrier = new HashSet<TeamColors>();
		private readonly HashSet<String> shotDown = new HashSet<String>();
		private DateTime teamDeathDecidedAt;
		/// <summary>The most seconds a decided team death waits for the last jets shot down to leave it.</summary>
		private const int TeamDeathEndSeconds = 6;
		private bool gameStarted;
		/// <summary>True once the host has started the game.</summary>
		public bool hasStarted { get { return gameStarted; } }
		private Object lockObject;
		private String m_id;
		private Thread ticker;
		private GameType m_type;
		// Player names for ToString(), which the lobby thread calls while this game's thread changes clientList.
		private volatile String[] playerNames = new String[0];
		private readonly Object criticalMessageLock = new Object();
		// Everyone who flew in this game (not spectators), for match results. This game's thread only.
		private List<Player> participants = new List<Player>();


		public GameType type
		{
			get { return m_type; }
			set { m_type = value; }
		}


		/// <summary>
		/// Unique identifier for this game. This is what clients will use to specify what game to connect to
		/// </summary>
		public string id
		{
			get { return m_id; }
			set { m_id = value; }
		}

		/// <summary>
		/// True if everyone in this game flies by the realistic flight model. The host picks it; free-for-all
		/// uses the server's realistic-flight option. Sent to each player as they join.
		/// </summary>
		public bool realisticFlight = true;
		/// <summary>Classic-flight missiles with a lock steer to their target (the host's "Missile guidance").</summary>
		public bool heatSeekingMissiles;
		/// <summary>Set when the host chose "same jet for everyone": the jet everyone in this game flies. Null means any jet.</summary>
		public byte? forcedJet;

		// Online racing (GameType race). The referee is used on this game's thread only.
		private TDV.TrackFile raceTrack;
		private int raceLaps;
		private RaceReferee referee;
		private bool raceResultsSent;

		/// <summary>Sets the track for a race. Call before anyone joins.</summary>
		public void setRace(TDV.TrackFile track, int laps)
		{
			raceTrack = track;
			raceLaps = laps > 0 ? Math.Min(laps, TDV.TrackFile.MaxLaps) : (track.laps > 0 ? track.laps : 3);
			referee = new RaceReferee(track.toSegments(), raceLaps);
		}

		/// <summary>How this death match is won: last jet standing (as before), timed or a kill target. The host sets it.</summary>
		public readonly MatchScoring scoring = new MatchScoring();
		// Said instead of "The game has ended" when the scoring ends the game (who won).
		private String resultMessage;
		// When a pilot last left to come back (shot down in a game with respawns), so the game waits for them.
		private DateTime lastRespawnLeave = DateTime.MinValue;
		// Since when at most one pilot has been in a game with respawns.
		private DateTime aloneSince = DateTime.MinValue;
		/// <summary>Seconds a shot-down pilot has to come back before the game stops waiting for them.</summary>
		private const int RespawnWaitSeconds = 20;
		/// <summary>Seconds a game with respawns goes on with one pilot left before it ends.</summary>
		private const int AloneSeconds = 30;

		// Co-op strike (GameType coopStrike). Used on this game's thread only.
		private StrikeReferee strike;
		private TDV.StrikeMissionSpec strikeSpec;
		private bool saidNobodyFlying;
		// Whose game flies the allies and enemy aircraft, and who leads the squad. Null for a mission without allies.
		private StrikeCrew crew;
		// For pilots who join partway: which allies are lost, and the last the flyer's game said of how the squad is doing.
		private readonly HashSet<byte> lostAllies = new HashSet<byte>();
		private String squadState;
		/// <summary>SquadLink.News: an ally went down with the carrier, or was lost.</summary>
		private const byte NewsWentDownWithCarrier = 8, NewsLost = 9;

		/// <summary>True for a co-op strike with allies, which only games that know them can join.</summary>
		public bool hasStrikeAllies { get { return crew != null; } }
		/// <summary>True for a co-op strike with more than 60 objects, which only games that know them can join.</summary>
		public bool hasBigStrike { get { return strikeSpec != null && strikeSpec.isBig; } }
		/// <summary>True if this is a co-op strike with must kill or don't kill targets, which games from before Jan 2027 can't read.</summary>
		public bool hasStrikeMarks { get { return strikeSpec != null && strikeSpec.hasMarks; } }
		/// <summary>True if this is a co-op strike with a goal area or a game over area, which older games can't read either.</summary>
		public bool hasStrikeAreas { get { return strikeSpec != null && strikeSpec.hasAreas; } }
		/// <summary>True for a co-op strike with bombers, trucks or an enemy carrier, which older games don't know.</summary>
		public bool hasStrikeUnits { get { return strikeSpec != null && strikeSpec.hasNewUnits; } }
		/// <summary>True if the host sent this co-op strike's mission from their own computer (it isn't saved on the server).</summary>
		public bool strikeFromHost;
		/// <summary>True if the host closed this co-op strike to new pilots once it starts. Those who were in it at the start can still come back.</summary>
		public bool closedPartway;

		/// <summary>Sets the mission for a co-op strike. Call before anyone joins.</summary>
		public void setStrike(TDV.StrikeMissionSpec mission)
		{
			strike = new StrikeReferee(mission);
			strikeSpec = mission;
			if (mission.hasAllies)
				crew = new StrikeCrew();
		}

		/// <summary>
		/// The mission as this pilot's game can read it: older games refuse words they don't know, so they get it without
		/// respawns, a respawn time, the enemies' jets, skill, ranks or groups. One with allies, must kill or don't kill targets, or areas is only joined by games that know them (Server.joinGame).
		/// </summary>
		private String strikeTextFor(Player p)
		{
			return strikeSpec.toText(p.knowsStrikeRespawn, p.knowsStrikeRespawnTime, p.knowsStrikeJets, p.knowsStrikeAllies, p.knowsStrikeSkill, p.knowsStrikeChoppers, p.knowsStrikeRanks);
		}

		/// <summary>
		/// Who a pilot is to a co-op strike, the same after they lost their connection and logged on again: their account, or a
		/// guest's call sign.
		/// </summary>
		private static String pilotKey(Player p)
		{
			String account = p.record?.Id;
			return account != null ? "account:" + account : "guest:" + p.name.ToLowerInvariant();
		}

		/// <summary>
		/// True if this player can join this co-op strike as a pilot although it's under way. If not, <paramref name="whyNot"/>
		/// is what to tell them, or null if it isn't a co-op strike under way. Called from the lobby thread.
		/// </summary>
		public bool canJoinPartway(Player p, out String whyNot)
		{
			whyNot = null;
			if (type != GameType.coopStrike || strike == null || !gameStarted)
				return false;
			if (forceGameEnd || resultMessage != null)
				whyNot = "That game has just ended.";
			else if (!p.knowsStrikePartway)
				whyNot = "That strike mission is under way, and your version of the game can't join one partway. Update your game to fly in it, or watch it as a spectator.";
			else if (closedPartway && !strike.hasFlown(pilotKey(p)))
				whyNot = "The host has closed that mission to new pilots now that it's under way, so you can only watch it.";
			else
			{
				int seconds = strike.secondsToRejoin(pilotKey(p), DateTime.UtcNow);
				if (seconds < 0)
					whyNot = "You were shot down in that mission and have no respawns left, so you can only watch it.";
				else if (seconds > 0)
					whyNot = "You were shot down in that mission. You can fly in it again in " + StrikeReferee.spokenMinutes(seconds / 60.0) + ". Until then you can watch it.";
			}
			return whyNot == null;
		}

		/// <summary>What the list of games says about a game under way, for this player.</summary>
		public String underWayText(Player p)
		{
			String s = ". Under way";
			if (type == GameType.coopStrike && strike != null)
				s += ", " + strike.progress(DateTime.UtcNow) + (playerNames.Length == 0 ? ", with nobody flying right now" : "");
			return s + (canJoinPartway(p, out _) ? ": you can join it, or watch as a spectator"
				: (closedPartway ? ", closed to new pilots" : "") + ": you can watch as a spectator");
		}

		public Game(String id, GameType type)
		{
			returnsLock = new Object();
			lockObject = new object();
			returns = new List<Player>();
			unlockedReturns = new List<Player>();
			serverMessage = "";
			next = 1;
			this.type = type;
			this.id = id;
			clientList = new Dictionary<String, Player>();
			bots = new List<BotInfo>();
			if (type == GameType.freeForAll)
				canEvaluateGameEnd = true;
			ticker = new Thread(startMonitoringForData);
			ticker.IsBackground = true; // Never keep the process alive after the server's main loop ends.
			ticker.Start();
		}

		/// <summary>
		/// Puts a player in line to enter this game. Called from the lobby thread.
		/// </summary>
		/// <param name="accepted">Run once it's certain the player gets in, before they do (to tell them so).</param>
		/// <returns>False if the game has just ended; the player then stays where they are.</returns>
		public bool add(Player p, Action accepted = null)
		{
			lock (returnsLock)
			{
				if (closed)
					return false;
				if (accepted != null)
					accepted();
				returns.Add(p);
			}
			return true;
		}

		/// <summary>
		/// Stops taking players. Anyone already told they're in enters now, so they leave with everyone else instead of
		/// waiting for a game that's gone.
		/// </summary>
		private void close()
		{
			lock (returnsLock)
				closed = true;
			enterPendingPlayers();
		}

		private void enterPendingPlayers()
		{
			lock (returnsLock)
			{
				foreach (Player player in returns)
					unlockedReturns.Add(player);
				returns.Clear();
			}

			foreach (Player player in unlockedReturns)
				add(player.tag, player);
			unlockedReturns.Clear();
		}

		/// <summary>
		/// This method will add a new player to this game.
		/// </summary>
		/// <param name="tag">The server tag of the player being added</param>
		/// <param name="p">The Player object representing the connection.</param>
		private bool add(String tag, Player p)
		{
			try
			{
				//pauseProcessing();
				output(LoggingLevels.debug, "Adding player " + tag + "...");
				lock (lockObject)
				{
					bool partway = type == GameType.coopStrike && strike != null && gameStarted && p.entryMode != 1;
					if (partway)
						strike.rejoin(pilotKey(p));
					if (clientList.Count == 0 && type != GameType.freeForAll) //This is first player being added, so this is the host.
						p.host = true;
					// Racers and spectators alike need the track before their jets are made.
					if (type == GameType.race && raceTrack != null)
						CSCommon.sendData(p.client, CSCommon.buildCMDString(CSCommon.cmd_raceTrack, ServerTracks.TextForRace(raceTrack, raceLaps)));
					// Co-op strike pilots (and spectators) need the mission before their jets are made.
					if (type == GameType.coopStrike && strikeSpec != null)
						CSCommon.sendData(p.client, CSCommon.buildCMDString(CSCommon.cmd_strikeMission, strikeTextFor(p)));
					//Create local player.
					if (p.entryMode != 1)
					{
						int maxWeight = 0;
						CSCommon.sendData(p.client, CSCommon.buildCMDString(CSCommon.cmd_position, next++, (short)0));
						if (p.knowsMissileGuidance) // older games don't know the command
							CSCommon.sendData(p.client, CSCommon.buildCMDString(CSCommon.cmd_missileGuidance, heatSeekingMissiles));
						CSCommon.sendData(p.client,
						CSCommon.buildCMDString(CSCommon.cmd_requestCreate, p.name, maxWeight, realisticFlight));
						// The jet they fly here: the host's if the host chose "same jet for everyone", else their own
						// (checked against their unlocks again, since stats can change). Their game is told first.
						TDV.Jet own = TDV.Jets.byId(p.jetType);
						p.flyingJet = forcedJet ?? (p.mayFly(own) ? own.Id : TDV.Jets.OriginalId);
						if (referee != null)
							referee.addRacer(tag, p.name, true, TDV.Jets.byId(p.flyingJet));
						if (p.knowsJets)
							CSCommon.sendData(p.client, CSCommon.buildCMDString(CSCommon.cmd_jetType, tag, p.flyingJet));

						//Give this player's info to all players.
						output(LoggingLevels.debug, "Propogating connection...");
						if (type != GameType.teamDeath)
						{
							propogate(CSCommon.buildCMDString(CSCommon.cmd_distributeServerTag, tag, p.name, (byte)ObjectType.aircraft, (short)0),
							 p.client);
						}
						else
						{ //if team death
							propogate(CSCommon.buildCMDString(CSCommon.cmd_distributeServerTag, tag, p.name, (byte)ObjectType.aircraft, (int)p.team, (short)0),
					  p.client);
						}
						// Then which jet they fly, to the games that understand it.
						foreach (Player other in clientList.Values)
						{
							if (other != p && other.knowsJets)
								CSCommon.sendData(other.client, CSCommon.buildCMDString(CSCommon.cmd_jetType, tag, p.flyingJet));
						}
					} //if entryMode != 1

					//Give this player info about all other players.
					output(LoggingLevels.debug, "Sending info about other clients to this client...");
					foreach (Player player in clientList.Values)
					{
						if (player.entryMode == 1)  //spectator
							continue;
						if (type != GameType.teamDeath)
						{
							CSCommon.sendData(p.client, CSCommon.buildCMDString(CSCommon.cmd_distributeServerTag, player.tag, player.name, (byte)ObjectType.aircraft, (short)0));
						}
						else
						{ //if team death
							CSCommon.sendData(p.client, CSCommon.buildCMDString(CSCommon.cmd_distributeServerTag, player.tag, player.name, (byte)ObjectType.aircraft,
								(int)player.team, (short)0));
						}
						if (p.knowsJets)
							CSCommon.sendData(p.client, CSCommon.buildCMDString(CSCommon.cmd_jetType, player.tag, player.flyingJet));
					} //foreach connected player

					foreach (BotInfo info in bots)
					{
						// A host coming back after being shot down flies their own bots again.
						if (info.creator == null || info.creator == tag)
						{
							info.creator = tag;
							CSCommon.sendData(p.client, CSCommon.buildCMDString(CSCommon.cmd_createBot, info.id, info.name, (byte)info.objectType));
							CSCommon.sendData(p.client, new MemoryStream(info.data));
							output(LoggingLevels.debug, "Created bot " + info.id);
						}
						else
							CSCommon.sendData(p.client, buildBotAnnouncement(info.id, info.name, info.objectType));
					}
					if (scoring.respawns && p.entryMode != 1)
					{
						CSCommon.sendData(p.client, CSCommon.buildCMDString(CSCommon.cmd_gameRules, (byte)scoring.rule, scoring.minutes,
							scoring.target, scoring.secondsLeft(DateTime.UtcNow)));
						if (gameStarted) // coming back after being shot down: straight into the fight
							CSCommon.sendData(p.client, CSCommon.buildCMDString(CSCommon.cmd_startGame));
					}
					if (type == GameType.freeForAll)
					{
						output(LoggingLevels.debug, "FFA, Starting local player...");
						CSCommon.sendData(p.client, CSCommon.buildCMDString(CSCommon.cmd_startGame));
					} //if FFA
					  // A spectator joining a game that's under way: start watching now. Otherwise they'd wait for a start
					  // that has already happened.
					if (type != GameType.freeForAll && gameStarted && p.entryMode == 1)
						CSCommon.sendData(p.client, CSCommon.buildCMDString(CSCommon.cmd_startGame));
					clientList[tag] = p;
					updatePlayerNames();
					if (crew != null && p.entryMode != 1)
					{
						if (partway)
							changeCrew(() => crew.add(tag, p.onPhone)); // they lead if everyone else is down for good
						else
							crew.add(tag, p.onPhone);
					}
					if (crew != null)
						sendCrew(p.client);
					if (partway)
					{
						// How the mission stands, then straight in.
						CSCommon.sendData(p.client, strikeStanding(DateTime.UtcNow));
						if (squadState != null)
							CSCommon.sendData(p.client, CSCommon.buildCMDString(CSCommon.cmd_strikeSquad, CSCommon.squad_state, squadState));
						CSCommon.sendData(p.client, CSCommon.buildCMDString(CSCommon.cmd_startGame));
					}
					lock (participants)
						if (p.entryMode != 1 && !participants.Contains(p))
						{
							// Back in a co-op strike after logging on again: one pilot, who gets one result.
							if (partway)
								participants.RemoveAll(old => pilotKey(old) == pilotKey(p));
							participants.Add(p);
						}
					p.location = (p.entryMode == 1 ? "watching " : "in ") + describeType();
					if (type == GameType.teamDeath)
						launchCarrier(tag, p.team);

					String entMessage = ".";
					if (type == GameType.teamDeath)
						entMessage = " for the " + p.team + " team.";
					entMessage = " in the " + TDV.Jets.byId(p.flyingJet).ShortName + entMessage;
					sendMessage(clientList[tag].name +
						String.Format(" has joined this game{0}",
						(p.entryMode == 1) ? " as a spectator" : entMessage),
					   p.client);
				} //lock
				if (type != GameType.freeForAll && !canEvaluateGameEnd
					&& (type == GameType.teamDeath && getNumberOfTeams() >= 2 || type != GameType.teamDeath))
					canEvaluateGameEnd = true;
				//resumeProcessing();
				return true;
			}
			catch (Exception e)
			{
				output(LoggingLevels.error, e.Message + Environment.NewLine + e.StackTrace);
			}
			return false;
		}

		[Conditional("DEBUG")]
		private void output(LoggingLevels l, String message)
		{
			Server.output(l, "Game " + id + ":" + message);
		}

		/// <summary>
		/// This method will periodically tick and check if a client has sent data.
		/// It will run on its own thread and is the main operation of the server.
		/// </summary>
		/// <summary>The most messages handled from one player in one pass of the game loop.</summary>
		private const int MaxPacketsPerPass = 32;

		private void startMonitoringForData()
		{
			const int waitTime = 10;
			while (true)
			{
				try
				{
					if (returns.Count > 0)
						enterPendingPlayers();
					//pause();
					lock (lockObject)
					{
						modifiedClientList = false;
						// Work on a copy so players can leave or be disconnected while we go through the list.
						foreach (String s in clientList.Keys.ToList())
						{
							Player player;
							if (!clientList.TryGetValue(s, out player))
								continue; // Removed by an earlier player's command this pass.
							try
							{
								if (!CSCommon.isLiveConnection(player.client))
									dropPlayer(s, player.name, "has been unexpectedly disconnected.");
								else if (player.processKick())
									dropPlayer(s, player.name, "has been removed from the server by an admin.", false);
								else
								{
									// Handle everything this player has sent since the last pass (up to a limit, so one
									// player can't hold up the rest). One message per pass fell behind once players
									// sent faster than the loop went round.
									for (int n = 0; n < MaxPacketsPerPass && clientList.ContainsKey(s); n++)
										if (!performCMDRCV(s, player.client))
											break;
									// Voice that came in over UDP since the last pass.
									if (clientList.ContainsKey(s))
										while (player.voiceIn.TryDequeue(out VoicePacket queued))
											sendVoice(s, queued);
								}
							}
							catch (Exception e)
							{
								// A broken connection or bad data from one player only affects that player.
								output(LoggingLevels.error, "Error handling data from " + player.name + "; disconnecting them. "
									+ e.GetType().Name + ": " + e.Message + e.StackTrace);
								dropPlayer(s, player.name, "has been disconnected.");
							}
						}  //for
					} //lock
					if (!modifiedClientList)
						Thread.Sleep(waitTime);
					checkScoring();
					checkStrike();
					checkCrew();
					checkTeamDeath();
					if (isGameEnd())
					{
						output(LoggingLevels.debug, "Doing game ended routine");
						if (type == GameType.race)
							sendRaceResults(); // does nothing if they were sent already
						forceGameEnd = true;
						close();
						if (resultMessage != null)
							sendResult(resultMessage);
						else if (reason == null)
							sendMessage("The game has ended.", null);
						else
							sendMessage("The game has ended because " + reason, null);
						// Everyone still here goes back to the hangar, spectators included.
						propogate(CSCommon.buildCMDString(CSCommon.cmd_gameEnded), null);
						while (clientList.Count != 0)
						{
							foreach (String s in clientList.Keys)
							{
								removeFromGame(s, true, DisconnectMethod.midGame); //remove clients one by one
								break; //release enumerator
							} //foreach
						} //while

						if (gameFinished != null)
							gameFinished(this);
						return;
					} //if game ended
					sendCriticalMessage();
				}
				catch (Exception e)
				{
					output(LoggingLevels.error, e.Message + e.StackTrace);
					setForceGameEnd("there was a problem with the game.");
					Thread.Sleep(waitTime); // Don't spin at full CPU if the same error repeats.
				}
			} //while
		}

		/// <summary>
		/// Removes a player whose connection broke or who sent data we could not handle, and tells everyone else.
		/// </summary>
		/// <param name="mayReturn">True if a co-op strike waits a while for this pilot when nobody else is flying.</param>
		private void dropPlayer(String tag, String name, String reason, bool mayReturn = true)
		{
			// Only for a pilot whose game can join a strike under way.
			if (mayReturn && strike != null && gameStarted && clientList.TryGetValue(tag, out Player lost) && lost.knowsStrikePartway && participants.Contains(lost))
				strike.lostConnection(pilotKey(lost), DateTime.UtcNow);
			try
			{
				if (clientList.ContainsKey(tag))
					removeFromGame(tag, false, DisconnectMethod.midGame);
			}
			catch (Exception e)
			{
				output(LoggingLevels.error, "Error removing " + name + ": " + e.Message + e.StackTrace);
				Player broken;
				if (clientList.TryGetValue(tag, out broken))
					Server.playerLeft(broken);
				if (broken != null)
					strike?.leave(pilotKey(broken));
				clientList.Remove(tag);
				leaveCrew(tag);
				updatePlayerNames();
				modifiedClientList = true;
			}
			sendMessage(name + " " + reason, null);
		}

		/// <summary>
		/// gets data from the TCPClient passed and does a command based on the given data. This command could result in information being passed to other TCPClient objects, for instance if we've recieved information about an aircraft's state that needs to be propogated.
		/// </summary>
		/// <param name="tag">The GUID of the player to perform commands on</param>
		/// <param name="client">The player's TcpClient object</param>
		private bool performCMDRCV(String tag, TcpClient client)
		{
			if (!CSCommon.isLiveConnection(client))
				return false;
			MemoryStream stream = CSCommon.getData(client);
			if (stream == null)
				return false;

			BinaryReader rcvData = new BinaryReader(stream);
			//rcvData is the list of serverCommands.
			sbyte c = 0;
			long start = 0L;
			byte command = 0;
			try
			{
				while (rcvData.BaseStream.Length > rcvData.BaseStream.Position)
				{
					start = rcvData.BaseStream.Position;
					c = rcvData.ReadSByte();
					if (c > 4)
						return true;
					if (c == 1)
					{
						command = rcvData.ReadByte();
						if (ServerCommands.TryHandle(command, rcvData, clientList[tag]))
							continue;

						switch (command)
						{
							case CSCommon.cmd_createBot:
								//The player who creates the bot will spawn a thread to control them.
								if (bots.Count >= Limits.MaxBotsPerGame)
								{
									CSCommon.sendData(client, CSCommon.buildCMDString(CSCommon.cmd_serverMessage, "This game already has " + Limits.MaxBotsPerGame + " bots, the most it can have."));
									break;
								}
								if (type == GameType.coopStrike)
								{
									CSCommon.sendData(client, CSCommon.buildCMDString(CSCommon.cmd_serverMessage, "Bots can't fly strike missions. Invite other pilots instead."));
									break;
								}
								if (type == GameType.race && gameStarted)
								{
									CSCommon.sendData(client, CSCommon.buildCMDString(CSCommon.cmd_serverMessage, "Bots can only join a race before it starts."));
									break;
								}
								createBot(tag, ObjectType.aircraft);
								break;

							case CSCommon.cmd_removeBot:
								String rBotId = removeBot(0);
								if (rBotId == null)
									break;
								sendMessage(rBotId + " has been dropped from the server", null);
								propogate(CSCommon.buildCMDString(CSCommon.cmd_forceDisconnect, rBotId), null);
								break;

							case CSCommon.cmd_whois:
								Server.sendWhoIs(client);
								break;

							case CSCommon.cmd_listPlayers:
								Server.sendPlayerList(client);
								break;

							case CSCommon.cmd_privateMessage:
								{
									String pmTag = rcvData.ReadString();
									String pmName = rcvData.ReadString();
									Server.deliverPrivateMessage(clientList[tag], pmTag, pmName, rcvData.ReadString());
									break;
								}

							case CSCommon.cmd_setGameRules:
								{
									byte rule = rcvData.ReadByte();
									int ruleMinutes = rcvData.ReadInt32();
									int ruleTarget = rcvData.ReadInt32();
									if (!clientList[tag].host || gameStarted || type != GameType.oneOnOne)
										break;
									scoring.set((ScoringRule)rule, ruleMinutes, ruleTarget);
									sendMessage("Scoring: " + scoring.describe() + (scoring.respawns ? ". Shot-down pilots come back." : "."), null);
									break;
								}

							case CSCommon.cmd_requestStartGame:
								// Only the host starts a game. A game that thought it was the host's could start someone else's.
								if (!clientList[tag].host)
								{
									CSCommon.sendResponse(client, gameStarted);
									break;
								}
								if (type == GameType.oneOnOne && (clientList.Count + bots.Count) > 1)
									gameStarted = true;
								if (type == GameType.race && (clientList.Values.Count(r => r.entryMode != 1) + bots.Count) > 1)
								{
									gameStarted = true;
									referee.begin(DateTime.UtcNow);
									sendMessage("The race on " + raceTrack.name + " has started: " + raceLaps + (raceLaps == 1 ? " lap." : " laps."), null);
								}
								if (type == GameType.coopStrike && !gameStarted)
								{
									// A co-op strike can be flown alone too.
									foreach (Player pilot in clientList.Values.Where(v => v.entryMode != 1))
										strike.tookOff(pilotKey(pilot));
									gameStarted = true;
									strike.begin(DateTime.UtcNow);
									if (crew != null)
										sendCrew(null); // before anyone's allies appear
									sendMessage("The strike mission " + strike.mission.name + " has started.", null);
								}
								if (type == GameType.teamDeath)
								{
									if (getNumberOfTeams() >= 2)
										gameStarted = true;
								} //if team death
								CSCommon.sendResponse(client, gameStarted);
								if (gameStarted)
								{
									propogate(CSCommon.buildCMDString(CSCommon.cmd_startGame), client);
									if (scoring.startedAt == DateTime.MinValue)
									{
										scoring.startedAt = DateTime.UtcNow;
										if (scoring.respawns) // now with the time left
											propogate(CSCommon.buildCMDString(CSCommon.cmd_gameRules, (byte)scoring.rule, scoring.minutes,
												scoring.target, scoring.secondsLeft(DateTime.UtcNow)), null);
									}
								}
								break;

							case CSCommon.cmd_updatePoints:
								// The sender was shot down, so they're out of a team death even before their game leaves it.
								if (type == GameType.teamDeath && gameStarted)
									shotDown.Add(tag);
								Player winner = getPlayerByID(rcvData.ReadString());
								if (winner == null || winner.tag == tag) //winner logged off (or shot themselves); kill doesn't count!
									break;
								if (!antiCheat.AllowKillCredit(clientList[tag], winner, objectsFlownBy(winner.tag), DateTime.UtcNow))
									break;
								//The client sending this command is the loser.
								int amount = recordWin(winner.tag, tag);
								CSCommon.sendData(winner.client, CSCommon.buildCMDString(CSCommon.cmd_newval, amount));
								if (scoring.respawns && gameStarted && !forceGameEnd)
								{
									int k = scoring.addKill(winner.name);
									sendMessage(winner.name + " has " + k + (k == 1 ? " kill" : " kills")
										+ (scoring.rule == ScoringRule.killTarget ? " of " + scoring.target : "") + ".", null);
									if (scoring.isOver(DateTime.UtcNow))
										endWithResult();
								}
								break;

							case CSCommon.cmd_strikeDestroyed:
								{
									int enemy = rcvData.ReadInt16();
									// With must kill or don't kill targets it matters whether a pilot did it. Only games that send this fly them.
									bool byNobody = hasStrikeMarks && rcvData.ReadByte() != 0;
									if (type != GameType.coopStrike || strike == null || forceGameEnd)
										break;
									if (crew != null)
										break; // they come as cmd_strikeSquad, with who did it
									String pilot = clientList[tag].name;
									if (byNobody)
										pilot = "";
									if (byNobody ? strike.destroyUncredited(enemy, false) : strike.destroy(enemy, pilot))
										propogate(CSCommon.buildCMDString(CSCommon.cmd_strikeDestroyed, (short)enemy, pilot), client);
									break;
								}

							case CSCommon.cmd_strikeSquad:
								handleSquad(tag, client, rcvData);
								break;

							case CSCommon.cmd_strikeCarrierReached:
								// A game's carrier was sunk: the first report counts, and everyone else's goes down too.
								if (type == GameType.coopStrike && strike != null && !forceGameEnd && strike.carrierSunk())
									propogate(CSCommon.buildCMDString(CSCommon.cmd_strikeCarrierReached, clientList[tag].name), client);
								break;

							case CSCommon.cmd_strikeArea:
								handleArea(tag, rcvData);
								break;

							case CSCommon.cmd_strikeWatch:
								{
									// Shot down in a co-op strike: they stay in it to watch, and no longer count as a pilot
									// (so "no pilots are left" still ends it), but they still get the result and the credit.
									Player watcher = clientList[tag];
									if (type != GameType.coopStrike || !gameStarted || forceGameEnd || watcher.entryMode == 1)
										break;
									watcher.entryMode = 1;
									updatePlayerNames(); // listed without a jet from now on
									watcher.location = "watching " + describeType();
									antiCheat.Forget(tag);
									// Their jet is gone; make sure it's gone from everyone else's game too.
									propogate(CSCommon.buildCMDString(CSCommon.cmd_forceDisconnect, tag), client);
									output(LoggingLevels.info, watcher.name + " was shot down and is watching the strike.");
									strike.pilotDown(pilotKey(watcher), DateTime.UtcNow, watcher.knowsStrikeRespawn);
									if (crew != null)
										changeCrew(() => crew.setCanCommand(tag, watcher.knowsStrikeRespawn && strike.respawnsLeft(pilotKey(watcher)) != 0));
									if (watcher.knowsStrikeRespawn && strike.mission.respawns != 0)
										CSCommon.sendData(client, strikeRespawnMessage(watcher, StrikeRespawnStatus.waiting));
									break;
								}

							case CSCommon.cmd_strikeRespawn:
								respawnInStrike(tag, client);
								break;

							case CSCommon.cmd_cockpit:
								handleCockpit(tag, CockpitMessage.Read(rcvData));
								break;

							case CSCommon.cmd_strikeProgress:
								// A spectator asks how the strike stands: the clock and which enemies are gone.
								if (type == GameType.coopStrike && strike != null)
									CSCommon.sendData(client, strikeProgress(DateTime.UtcNow));
								break;

							case CSCommon.cmd_startGame:
								//Send cmd_startGame to all clients so they can
								//signal start locally.
								if (!clientList[tag].host)
									break;
								propogate(CSCommon.buildCMDString(CSCommon.cmd_startGame), client);
								break;

							case CSCommon.cmd_chat:
								bool isPrivate = rcvData.ReadBoolean();
								String chatMsg = null;
								if (isPrivate)
								{
									String recipient = rcvData.ReadString();
									Server.deliverPrivateMessage(clientList[tag], recipient, null, rcvData.ReadString());
								}
								else
								{
									chatMsg = Limits.Clean(rcvData.ReadString());
									if (Limits.AllowMessage(clientList[tag]))
										sendChatMessage(tag, chatMsg, MessageType.normal);
									else
										Server.tooManyMessages(clientList[tag]);
								}
								break;

							case CSCommon.cmd_serverMessage:
								{
									// Games send these for flight events ("X was shot down by Y", "X's engine exploded"), which
									// always start with the name of a player or bot in this game. Anything else could be a
									// player pretending to be the server or an admin, so it is dropped.
									String eventText = Limits.Clean(rcvData.ReadString());
									if (startsWithParticipant(eventText) && Limits.AllowMessage(clientList[tag]))
										sendMessage(eventText, null);
									else
										output(LoggingLevels.debug, "Dropped a game event message from " + clientList[tag].name + ": " + eventText);
									break;
								}

							case CSCommon.cmd_voice:
								VoicePacket voice = Server.readVoicePacket(rcvData);
								if (voice != null)
									sendVoice(tag, voice);
								break;

							case CSCommon.cmd_disconnectMe:
								String name = clientList[tag].name;
								removeFromGame(tag, true, DisconnectMethod.midGame);
								sendMessage(name + " has left the game.", null);
								return true; //no need to process things further.

							case CSCommon.cmd_deleteFromGame: //silent exit
								removeFromGame(tag, true, DisconnectMethod.gameEnded); //delete will only be sent on successful game end
								return true; //no need to process data further.
						} //switch
					} //if explicit command
					else
					{
						// The update's size counts from its first byte. Check it against what actually arrived before
						// using it: a made-up size used to make the server set aside (and forward to everyone) up to 4 GB.
						uint updateSize = rcvData.ReadUInt32();
						long available = rcvData.BaseStream.Length - start;
						if (updateSize < 1 + sizeof(uint) + 1 || updateSize > available)
						{
							output(LoggingLevels.error, "Ignored a malformed update from " + clientList[tag].name + ": size " + updateSize
								+ ", but " + available + " bytes arrived.");
							return true;
						}
						byte[] buffer = new byte[updateSize];
						long afterSize = rcvData.BaseStream.Position;
						rcvData.BaseStream.Position = start;
						rcvData.BaseStream.Read(buffer, 0, buffer.Length);
						rcvData.BaseStream.Position = afterSize;
						string id = rcvData.ReadString();
						if (crew != null && (c == 2 || c == 3) && isMissionAircraft(id) && (!gameStarted || crew.flyer != tag))
						{
							// Only one game flies the mission's aircraft; this one was replaced and doesn't know it yet. (Any game says what hit its own jet.)
							rcvData.BaseStream.Position = start + updateSize;
							continue;
						}
						if ((c == 2 || c == 3) && !(crew != null && isMissionAircraft(id)) && !checkUpdate(tag, id, buffer))
						{
							rcvData.BaseStream.Position = start + updateSize;
							continue; // Dropped by the anti-cheat (only when it is enforcing).
						}
						if ((c == 2 || c == 3) && referee != null && referee.started)
							followRacer(tag, id, buffer);
						bool updateBot = false;
						int botIndex = 0;
						if (c == 3)
						{
							if ((botIndex = getBot(id)) > -1)
							{
								rcvData.ReadUInt16(); //passed numArgs
													  // Next, get bot's damage value
								while (rcvData.ReadSByte() != 1) ;
								int botDamage = rcvData.ReadInt32();
								if (botDamage > 0)
									updateBot = true;
								else
									removeBot(botIndex);
							} //if bot exists
						} //if this is a bot update
						rcvData.BaseStream.Position = start;
						rcvData.BaseStream.Read(buffer, 0, buffer.Length);
						if (updateBot)
							bots[botIndex].data = buffer;
						propogate(buffer, client);
					} //if something else besides cmd_command.
				} //foreach serverCommand
			}
			catch (Exception e)
			{
				output(LoggingLevels.error, "Error while reading data from " + tag + ". Char = " + c + Environment.NewLine + "Last command: " + command + Environment.NewLine + "Stack trace: " + e.Message + e.StackTrace);
			} //catch
			return true;
		}

		/// <summary>
		/// Passes a player's voice on to everyone else in the game, or in Team Death only to their own team.
		/// </summary>
		private void sendVoice(String sender, VoicePacket voice)
		{
			if (!clientList.TryGetValue(sender, out Player from))
				return;
			foreach (Player p in clientList.Values)
			{
				if (p == from)
					continue;
				if (type == GameType.teamDeath && p.team != from.team)
					continue;
				VoiceRelay.SendTo(p, from.name, voice); // The call sign, so listeners can say who is talking.
			}
		}

		/// <summary>
		/// Sends the specified string to all clients, excluding the one specified in exclude, using the specified MemoryStream.
		/// </summary>
		/// <param name="data">The MemoryStream containing data to send</param>
		/// <param name="exclude">Null if all clients should get this data</param>
		private void propogate(MemoryStream stream, TcpClient exclude)
		{
			foreach (Player p in clientList.Values)
			{
				if (p.client != exclude)
					CSCommon.sendData(p.client, stream);
			}
		}

		/// <summary>
		/// Sends the specified string to all clients, excluding the one specified in exclude, using the specified bye array.
		/// </summary>
		/// <param name="data">The byte array containing data to send</param>
		/// <param name="exclude">Null if all clients should get this data</param>
		private void propogate(byte[] data, TcpClient exclude)
		{
			propogate(new MemoryStream(data), exclude);
		}

		/// <summary>
		///    Sends a server message to all clients. To include everyone, send NULL to the exclude parameter.
		/// </summary>
		/// <param name="message">The message to send.</param>
		/// <param name="exclude">The client to exclude.</param>
		/// <summary>
		/// Runs the anti-cheat checks on a flight update from a player. Returns false if it should be dropped.
		/// </summary>
		private bool checkUpdate(String tag, String id, byte[] update)
		{
			if (AntiCheat.Mode == AntiCheatMode.off)
				return true;
			Player sender = clientList[tag];
			FlightUpdate parsed;
			try
			{
				parsed = FlightUpdate.Parse(update);
			}
			catch (Exception e) when (e is EndOfStreamException || e is IOException || e is InvalidDataException)
			{
				output(LoggingLevels.debug, "Couldn't read an update from " + sender.name + " for the anti-cheat: " + e.Message);
				return AntiCheat.Mode != AntiCheatMode.enforce;
			}
			// A co-op strike with a refueler or carrier landing repairs and rearms pilots in the air (Dec 2026).
			bool serviced = type == GameType.coopStrike && strike != null && strike.mission.canBeServiced;
			bool ok = antiCheat.CheckUpdate(sender, parsed, objectsFlownBy(tag).Contains(id), DateTime.UtcNow, serviced);
			if (antiCheat.ShouldKick(sender))
				sender.kick("You have been removed from the server because your game kept sending impossible flight data. If you haven't changed your game, please tell the server owner.");
			return ok;
		}

		/// <summary>
		/// Passes a racer's flight update to the referee, and tells everyone about new laps and finishes.
		/// Only the sender's own jet and bots count.
		/// </summary>
		private void followRacer(String tag, String id, byte[] update)
		{
			if (!objectsFlownBy(tag).Contains(id))
				return;
			FlightUpdate u;
			try
			{
				u = FlightUpdate.Parse(update);
			}
			catch (Exception e) when (e is EndOfStreamException || e is IOException || e is InvalidDataException)
			{
				return;
			}
			foreach (RaceReferee.RaceEvent e in referee.update(id, u.X, u.Y, u.Direction, u.OnRunway, DateTime.UtcNow))
			{
				if (e.kind == RaceReferee.EventKind.lap)
				{
					sendMessage(e.name + " is on lap " + e.number + (e.number == raceLaps ? ", the last lap." : "."), null);
				}
				else
				{
					propogate(CSCommon.buildCMDString(CSCommon.cmd_raceFinished, e.id, e.name, (byte)Math.Min(e.number, 255), (int)e.time.TotalMilliseconds), null);
					output(LoggingLevels.info, e.name + " finished the race " + RaceReferee.placeName(e.number).ToLowerInvariant() + " in " + RaceReferee.timeText(e.time));
				}
			}
		}

		/// <summary>
		/// Tells everyone who raced (including those who left the game but are still on the server) the results,
		/// and records each player's place in their stats.
		/// </summary>
		private void sendRaceResults()
		{
			if (raceResultsSent || referee == null || !referee.started)
				return;
			raceResultsSent = true;
			List<String> lines = referee.results();
			String text = "Race results on " + raceTrack.name + ": " + String.Join(" ", lines);
			MemoryStream message = CSCommon.buildCMDString(CSCommon.cmd_serverMessage, text);
			byte[] bytes = message.ToArray();
			foreach (Player p in participants)
			{
				if (p.client != null && CSCommon.isLiveConnection(p.client))
				{
					try
					{
						CSCommon.sendData(p.client, new MemoryStream(bytes));
					}
					catch (Exception e) when (e is IOException || e is ObjectDisposedException || e is InvalidOperationException)
					{
						// They just left; the results are in the log anyway.
					}
				}
			}
			output(LoggingLevels.chat, text);
			int humans = referee.all.Count(r => r.human);
			if (referee.all.Count() < 2)
				return; // A race against nobody doesn't count.
			foreach (RaceReferee.Racer r in referee.all)
			{
				if (!r.human)
					continue;
				Player p = participants.FirstOrDefault(x => x.tag == r.id);
				if (p != null && p.record != null)
					Accounts.RecordMatch(p.record, r.finished && r.place == 1, RaceReferee.valorFor(r));
			}
		}

		/// <summary>
		/// A spectator says whose jet they watch, or a pilot's game sends the cockpit of a jet that is watched. The cockpit
		/// goes only to those watching that jet, and only from the game that flies it.
		/// </summary>
		private void handleCockpit(String tag, CockpitMessage m)
		{
			Player from = clientList[tag];
			from.knowsCockpit = true;
			if (m == null)
				return;
			if (m.What == CSCommon.cockpit_watch)
			{
				if (from.entryMode != 1)
					return;
				String before = from.watching;
				from.watching = String.IsNullOrEmpty(m.Id) ? null : m.Id;
				if (before != from.watching)
					tellIfWatched(before);
				tellIfWatched(from.watching);
			}
			else if (m.What == CSCommon.cockpit_data)
			{
				if (from.entryMode == 1 || !objectsFlownBy(tag).Contains(m.Id))
					return;
				MemoryStream data = null;
				foreach (Player p in clientList.Values)
				{
					if (p.entryMode != 1 || p.watching != m.Id)
						continue;
					if (data == null)
						data = CSCommon.buildCMDString(CSCommon.cmd_cockpit, CSCommon.cockpit_data, m.Id, (short)m.Data.Length, new MemoryStream(m.Data));
					CSCommon.sendData(p.client, data);
				}
			}
		}

		/// <summary>Tells the game that flies this jet or bot whether anyone is watching it, so it sends its cockpit only then.</summary>
		private void tellIfWatched(String id)
		{
			if (id == null)
				return;
			if (!clientList.TryGetValue(id, out Player pilot))
			{
				String flownBy = bots.FirstOrDefault(b => b.id == id)?.creator;
				if (flownBy == null || !clientList.TryGetValue(flownBy, out pilot))
					return;
			}
			if (pilot.knowsCockpit)
				CSCommon.sendData(pilot.client, CSCommon.buildCMDString(CSCommon.cmd_cockpit, CSCommon.cockpit_watch, id,
					clientList.Values.Any(p => p.entryMode == 1 && p.watching == id)));
		}

		/// <summary>The player's own plane and the bots they fly.</summary>
		private List<String> objectsFlownBy(String tag)
		{
			List<String> ids = new List<String> { tag };
			foreach (BotInfo b in bots)
				if (b.creator == tag)
					ids.Add(b.id);
			return ids;
		}

		/// <summary>
		/// True if the text starts with the name of a player or bot in this game, followed by a space or apostrophe.
		/// </summary>
		private bool startsWithParticipant(String text)
		{
			IEnumerable<String> names = clientList.Values.Select(p => p.name).Concat(bots.Select(b => b.name));
			foreach (String name in names)
			{
				if (String.IsNullOrEmpty(name) || text.Length <= name.Length)
					continue;
				char next = text[name.Length];
				if (text.StartsWith(name, StringComparison.OrdinalIgnoreCase) && (next == ' ' || next == '\''))
					return true;
			}
			return false;
		}

		private void sendMessage(String message, TcpClient exclude)
		{
			propogate(CSCommon.buildCMDString(CSCommon.cmd_serverMessage, message),
			 exclude);
			output(LoggingLevels.chat, message);
		}

		/// <summary>
		/// Removes a player from this game. if disconnectFromServer == true, we'll assume player
		/// either did hard shutdown, or was dropped forcibly by the game because their connection timed out.
		/// In this case, we send cmd_forceDisconnect command to each client so they can get rid of that player's object.  Otherwise, we'll just put them back in the hangar.
		/// </summary>
		/// <param name="tag">The tag of the player to remove.</param>
		/// <param name="keepOnServer">If true, this player will not be dropped from the server.</param>
		/// <param name="d">The method by which this player is being disconnected. If the player was disconnected because they lost,
		/// this flag should be set to gameEnd. Otherwise, if the player hit escape or was dropped, this flag should be set to midGame.</param>
		private void removeFromGame(String tag, bool keepOnServer, DisconnectMethod d)
		{
			antiCheat.Forget(tag);
			Player leaving = clientList[tag];
			bool wasSpectator = leaving.entryMode == 1; // returnFromGame resets it
			String wasWatching = leaving.watching; // and this
			if (referee != null)
				referee.leave(tag);
			strike?.leave(pilotKey(leaving));
			// Shot down in a game with respawns: they'll be back, so the game goes on, even for the host.
			bool comingBack = scoring.respawns && gameStarted && d == DisconnectMethod.gameEnded && keepOnServer && !forceGameEnd;
			if (comingBack)
			{
				leaving.respawnGame = this;
				lastRespawnLeave = DateTime.UtcNow;
			}
			// In a race that has started, the host may finish and leave; the others race on.
			// In a co-op strike that has started, the host may be shot down; the others fly on.
			// So do they in a death match or team death, unless the host quits.
			bool outOfMatch = d == DisconnectMethod.gameEnded || shotDown.Contains(tag);
			bool hostMayLeave = gameStarted && (type == GameType.race || type == GameType.coopStrike
				|| ((type == GameType.oneOnOne || type == GameType.teamDeath) && outOfMatch));
			if (leaving.host && !comingBack && !hostMayLeave) //If this is the game host,
				forceGameEnd = true; //If they drop or disconnect, end the game.
			Server.returnFromGame(tag, leaving, keepOnServer);
			clientList.Remove(tag);
			leaveCrew(tag);
			shotDown.Remove(tag);
			tellIfWatched(wasWatching);
			updatePlayerNames();
			if (!keepOnServer)
			{
				Server.closeQuietly(leaving.client); // Otherwise the dropped connection is never closed.
				VoiceRelay.Unregister(leaving);
			}
			//In case this is a case where the client was disconnected without an in-game event,
			//IE: a connection drop, tell all clients that this object has disconnected so they can
			//clean it up.
			propogate(CSCommon.buildCMDString(CSCommon.cmd_forceDisconnect, tag), null);
			if (clientList.Count == 0)
				canEvaluateGameEnd = true;
			modifiedClientList = true;
			if (type == GameType.freeForAll)
				clearBotsFromPlayer(tag);
			//now game is unbalanced, so call it quit since players may cheat this way,
			//by starting a team death, disconnecting, and the other team gets all the points.
			//Or if there's a death match and only one player remains after this disconnect, just end the game since one player in a deth match is pointless!
			// Spectators don't count: one leaving doesn't end a team death, and a death match is down to its last jet
			// when one pilot is left, however many are watching.
			List<Player> pilotsLeft = clientList.Values.Where(p => p.entryMode != 1).ToList();
			if (wasSpectator)
			{
				// a spectator leaving changes nothing for the pilots
			}
			else if (type == GameType.teamDeath && !outOfMatch)
				forceGameEnd = true;
			else if (type == GameType.oneOnOne && pilotsLeft.Count == 1 && !scoring.respawns)
			{
				// Last jet standing: say who it is.
				Player last = pilotsLeft[0];
				if (!forceGameEnd && gameStarted && last.entryMode != 1 && participants.Count >= 2)
					resultMessage = last.name + " is the last jet standing and wins!";
				forceGameEnd = true;
			}
			else if (type == GameType.oneOnOne && !comingBack && !forceGameEnd && pilotsLeft.Count > 1)
				clearBotsFromPlayer(tag); // the others fight on, so someone else flies this pilot's bots
		}

		/// <summary>
		/// Returns the user-friendly description for this game.
		/// </summary>
		/// <returns>The type of the game as well as the players.</returns>
		public override string ToString()
		{
			String r = "";
			if (type == GameType.oneOnOne)
				r += "Death match, " + scoring.describe() + ", with ";
			else if (type == GameType.coopStrike)
				r += "Co-op strike, " + (strike == null ? "a mission" : strike.mission.name) + (strikeFromHost ? " (the host's own mission)" : "")
					+ (strike != null && strike.mission.enemySkill != TDV.StrikeMissionSpec.Skill.normal ? ", enemy skill " + strike.mission.enemySkill : "") + ", with ";
			else if (type == GameType.race)
				r += "Race on " + (raceTrack == null ? "a track" : raceTrack.summary(false)) + ", " + raceLaps + (raceLaps == 1 ? " lap" : " laps") + ", with ";
			else
				r += "Team death with ";
			String[] names = playerNames;
			if (names.Length == 0)
				r += "0 participants";
			else
			{
				foreach (String name in names)
					r += name + ", ";
			}
			r += realisticFlight ? " (realistic flight)" : heatSeekingMissiles ? " (classic flight, heat-seeking missiles)" : " (classic flight)";
			return r;
		}

		/// <summary>
		/// Refreshes the name list ToString() reads, each pilot with their jet ("Dana in the F-15") and spectators without.
		/// Not when everyone flies the host's jet: the game's description already says so.
		/// Call on this game's thread whenever clientList changes or a pilot becomes a spectator.
		/// </summary>
		private void updatePlayerNames()
		{
			playerNames = clientList.Values.Select(p => p.entryMode == 1 || forcedJet != null ? p.name : TDV.Jets.inJet(p.name, TDV.Jets.byId(p.flyingJet))).ToArray();
		}

		/// <summary>
		/// The team a carrier belongs to, for Team Death announcements.
		/// </summary>
		private static TeamColors teamOf(ObjectType objectType)
		{
			switch (objectType)
			{
				case ObjectType.carrierBlue:
					return TeamColors.blue;
				case ObjectType.carrierGreen:
					return TeamColors.green;
				case ObjectType.carrierRed:
					return TeamColors.red;
				case ObjectType.carrierYellow:
					return TeamColors.yellow;
				default:
					return TeamColors.none;
			}
		}

		/// <summary>
		/// Builds the message announcing a bot or carrier to players who don't control it.
		/// In Team Death the client always reads a team after the object type, so it must be included.
		/// </summary>
		private MemoryStream buildBotAnnouncement(String botId, String botName, ObjectType objectType)
		{
			if (type == GameType.teamDeath)
				return CSCommon.buildCMDString(CSCommon.cmd_distributeServerTag, botId, botName, (byte)objectType, (int)teamOf(objectType), (short)0);
			return CSCommon.buildCMDString(CSCommon.cmd_distributeServerTag, botId, botName, (byte)objectType, (short)0);
		}

		private bool isGameEnd()
		{
			if (forceGameEnd)
				return true;
			if (!canEvaluateGameEnd)
				return false;
			if (type == GameType.freeForAll)
				return false;
			// No pilots left (spectators alone don't keep a game going).
			if (!clientList.Values.Any(p => p.entryMode != 1))
			{
				// A co-op strike goes on while a pilot can still come back. checkStrike ends it, with the result.
				if (type == GameType.coopStrike && strike != null && gameStarted)
					return false;
				// Everyone may just have been shot down at once; give them time to come back.
				if (scoring.respawns && gameStarted && (DateTime.UtcNow - lastRespawnLeave).TotalSeconds < RespawnWaitSeconds)
					return false;
				return true;
			}
			if (type == GameType.race && referee != null && referee.over(DateTime.UtcNow))
			{
				sendRaceResults();
				setForceGameEnd("the race is over.");
				return true;
			}
			return false;
		}

		/// <summary>
		/// True if a pilot shot down in this game may come back into it (cmd_respawn). Called from the lobby thread.
		/// </summary>
		public bool canRespawn(String tag)
		{
			if (!scoring.respawns || !gameStarted || forceGameEnd || resultMessage != null)
				return false;
			lock (participants)
				return participants.Any(p => p.tag == tag);
		}

		/// <summary>Ends a timed game whose time is up, and one that has been down to one pilot for a while.</summary>
		private void checkScoring()
		{
			if (!scoring.respawns || !gameStarted || forceGameEnd)
				return;
			DateTime now = DateTime.UtcNow;
			if (scoring.isOver(now))
			{
				endWithResult();
				return;
			}
			int pilots = clientList.Values.Count(p => p.entryMode != 1);
			bool someoneComingBack = (now - lastRespawnLeave).TotalSeconds < RespawnWaitSeconds;
			if (pilots > 1 || someoneComingBack)
			{
				aloneSince = DateTime.MinValue;
				return;
			}
			if (aloneSince == DateTime.MinValue)
				aloneSince = now;
			else if ((now - aloneSince).TotalSeconds >= AloneSeconds)
			{
				reason = null;
				endWithResult("Everyone else has left. ");
			}
		}

		/// <summary>Tells a shot-down pilot whether and when they can come back.</summary>
		private MemoryStream strikeRespawnMessage(Player pilot, StrikeRespawnStatus status)
		{
			String key = pilotKey(pilot);
			return CSCommon.buildCMDString(CSCommon.cmd_strikeRespawn, (byte)status,
				Math.Max(0, strike.secondsToRespawn(key, DateTime.UtcNow)), strike.respawnsLeft(key));
		}

		/// <summary>A shot-down pilot asks to come back into the co-op strike they are watching.</summary>
		private void respawnInStrike(String tag, TcpClient client)
		{
			if (type != GameType.coopStrike || strike == null || !gameStarted || forceGameEnd || resultMessage != null)
				return;
			Player pilot = clientList[tag];
			if (pilot.entryMode != 1)
				return;
			if (!strike.respawn(pilotKey(pilot), DateTime.UtcNow))
			{
				CSCommon.sendData(client, strikeRespawnMessage(pilot, StrikeRespawnStatus.waiting));
				return;
			}
			pilot.entryMode = 0;
			String wasWatching = pilot.watching;
			pilot.watching = null;
			tellIfWatched(wasWatching);
			antiCheat.Forget(tag);
			updatePlayerNames();
			pilot.location = "in " + describeType();
			CSCommon.sendData(client, strikeRespawnMessage(pilot, StrikeRespawnStatus.back));
			// A new jet for them in everyone else's game, as when they joined.
			propogate(CSCommon.buildCMDString(CSCommon.cmd_distributeServerTag, tag, pilot.name, (byte)ObjectType.aircraft, (short)0), client);
			foreach (Player other in clientList.Values)
				if (other != pilot && other.knowsJets)
					CSCommon.sendData(other.client, CSCommon.buildCMDString(CSCommon.cmd_jetType, tag, pilot.flyingJet));
			sendMessage(pilot.name + " is back in the strike.", client);
		}

		/// <summary>True for an ally or an enemy aircraft of a co-op strike with allies.</summary>
		private static bool isMissionAircraft(String id)
		{
			return id.StartsWith("B-E", StringComparison.Ordinal) || id.StartsWith("B-A", StringComparison.Ordinal);
		}

		private String callSignOf(String tag)
		{
			return tag != null && clientList.TryGetValue(tag, out Player p) ? p.name : "";
		}

		/// <summary>Tells one game, or everyone's with null, whose game flies the mission's aircraft and who leads the squad.</summary>
		private void sendCrew(TcpClient only)
		{
			MemoryStream flyer = CSCommon.buildCMDString(CSCommon.cmd_strikeSquad, CSCommon.squad_flyer, crew.flyer ?? "");
			MemoryStream leader = CSCommon.buildCMDString(CSCommon.cmd_strikeSquad, CSCommon.squad_leader, crew.leader ?? "", callSignOf(crew.leader),
				crew.second ?? "", callSignOf(crew.second));
			foreach (MemoryStream m in new MemoryStream[] { flyer, leader })
				if (only == null)
					propogate(m, null);
				else
					CSCommon.sendData(only, m);
		}

		/// <summary>Does something that may give a pilot another job, and tells everyone if it did.</summary>
		private void changeCrew(Action change)
		{
			String flyer = crew.flyer, leader = crew.leader, second = crew.second;
			change();
			if (flyer == crew.flyer && leader == crew.leader && second == crew.second)
				return;
			if (flyer != crew.flyer)
				output(LoggingLevels.info, "The strike's allies and enemy aircraft are now flown by " + callSignOf(crew.flyer) + "'s game.");
			sendCrew(null);
		}

		private void leaveCrew(String tag)
		{
			if (crew != null)
				changeCrew(() => crew.remove(tag, DateTime.UtcNow));
		}

		/// <summary>Asks the games in a co-op strike with allies to answer, and hands the flying over from one that doesn't.</summary>
		private void checkCrew()
		{
			if (crew == null || forceGameEnd)
				return;
			DateTime now = DateTime.UtcNow;
			lock (lockObject)
			{
				if (crew.pingDue(now, out int number))
					propogate(CSCommon.buildCMDString(CSCommon.cmd_strikeSquad, CSCommon.squad_ping, number), null);
				if (!gameStarted)
					return;
				changeCrew(() => crew.handOverIfStuck(now));
				if (crew.warnFlyer(now) && crew.flyer != null && clientList.TryGetValue(crew.flyer, out Player slow))
					CSCommon.sendData(slow.client, CSCommon.buildCMDString(CSCommon.cmd_serverMessage,
						"Your connection is too slow for flying the allies and enemies for everyone, so other pilots see them late."));
			}
		}

		/// <summary>Something about a co-op strike's allies or enemy aircraft from one of its games (cmd_strikeSquad).</summary>
		private void handleSquad(String tag, TcpClient client, BinaryReader r)
		{
			byte what = r.ReadByte();
			DateTime now = DateTime.UtcNow;
			bool flying = crew != null && gameStarted && !forceGameEnd && crew.flyer == tag;
			switch (what)
			{
				case CSCommon.squad_kill:
					{
						int enemy = r.ReadInt16();
						String by = r.ReadString();
						if (crew == null || !gameStarted || forceGameEnd)
							break;
						TDV.StrikeMissionSpec.Placement p = strikeSpec.enemyAt(enemy);
						if (p == null || (p.isAircraft && !flying))
							break; // the aircraft are flown by one game, which says what happens to them
						if (!flying && !by.StartsWith("+")) // an allied ground unit destroys things in everyone's own game too
							by = by.Length == 0 ? "" : tag; // everyone's own game decides what they hit on the ground
						String name = by;
						if (by.Length > 0 && !by.StartsWith("+"))
						{
							lock (participants)
								name = participants.FirstOrDefault(x => x.tag == by)?.name;
							if (name == null)
								by = name = "";
						}
						if (by.Length == 0 || by.StartsWith("+") ? strike.destroyUncredited(enemy, by.Length > 0) : strike.destroy(enemy, name))
							propogate(CSCommon.buildCMDString(CSCommon.cmd_strikeSquad, CSCommon.squad_kill, (short)enemy, by, name), client);
						break;
					}
				case CSCommon.squad_news:
					{
						byte ally = r.ReadByte(), news = r.ReadByte();
						String by = r.ReadString();
						if (!flying)
							break;
						if (news == NewsLost || news == NewsWentDownWithCarrier)
							lostAllies.Add(ally);
						propogate(CSCommon.buildCMDString(CSCommon.cmd_strikeSquad, CSCommon.squad_news, ally, news, by), client);
						break;
					}
				case CSCommon.squad_state:
					{
						String state = r.ReadString();
						if (!flying)
							break;
						squadState = state;
						propogate(CSCommon.buildCMDString(CSCommon.cmd_strikeSquad, CSCommon.squad_state, state), client);
						break;
					}
				case CSCommon.squad_order:
					{
						String order = r.ReadString();
						// One who is down keeps the lead, but can't give orders until they're back.
						if (crew != null && gameStarted && !forceGameEnd && crew.leader == tag && clientList[tag].entryMode != 1)
							propogate(CSCommon.buildCMDString(CSCommon.cmd_strikeSquad, CSCommon.squad_order, order), null);
						break;
					}
				case CSCommon.squad_second:
					{
						String second = r.ReadString();
						if (crew != null)
							changeCrew(() => crew.chooseSecond(tag, second));
						break;
					}
				case CSCommon.squad_ping:
					{
						int number = r.ReadInt32();
						crew?.answered(tag, number, now);
						break;
					}
			}
		}

		/// <summary>
		/// cmd_strikeStanding for a pilot who joins partway: milliseconds since the start, whether the carrier is sunk, the
		/// destroyed enemies' numbers and the lost allies'.
		/// </summary>
		private MemoryStream strikeStanding(DateTime now)
		{
			List<int> gone = strike.destroyedIndices();
			MemoryStream lists = new MemoryStream();
			using (BinaryWriter w = new BinaryWriter(lists, System.Text.Encoding.UTF8, true))
			{
				w.Write((short)gone.Count);
				foreach (int i in gone)
					w.Write((short)i);
				w.Write((byte)lostAllies.Count);
				foreach (byte ally in lostAllies)
					w.Write(ally);
			}
			return CSCommon.buildCMDString(CSCommon.cmd_strikeStanding, (int)Math.Min(Int32.MaxValue, strike.minutes(now) * 60000.0),
				strike.isCarrierSunk, lists);
		}

		/// <summary>A game says its pilot entered or left the goal area, or that somebody entered the game over area (cmd_strikeArea).</summary>
		private void handleArea(String tag, BinaryReader r)
		{
			byte what = r.ReadByte();
			if (what == CSCommon.area_convoy)
			{
				bool there = r.ReadBoolean();
				if (type == GameType.coopStrike && strike != null && gameStarted && !forceGameEnd && resultMessage == null && crew != null && crew.flyer == tag)
					strike.convoy(there); // the game that flies the allies knows
				return;
			}
			if (what == CSCommon.area_carrierHit)
			{
				short ship = r.ReadInt16(), amount = r.ReadInt16();
				if (type == GameType.coopStrike && strike != null && gameStarted && !forceGameEnd && resultMessage == null
					&& amount > 0 && strikeSpec.enemyAt(ship)?.kind == TDV.StrikeMissionSpec.Kind.enemycarrier)
					propogate(CSCommon.buildCMDString(CSCommon.cmd_strikeArea, CSCommon.area_carrierHit, ship, amount), clientList[tag].client);
				return;
			}
			bool isGoal = what == CSCommon.area_goal;
			bool inside = false;
			byte who = 0;
			short enemy = -1;
			if (isGoal)
				inside = r.ReadBoolean();
			else
			{
				who = r.ReadByte();
				enemy = r.ReadInt16();
			}
			if (type != GameType.coopStrike || strike == null || !gameStarted || forceGameEnd || resultMessage != null)
				return;
			Player p = clientList[tag];
			if (!isGoal)
			{
				TDV.StrikeMissionSpec.Placement line = strikeSpec.enemyAt(enemy);
				if (who == (byte)TDV.StrikeMissionSpec.Destroyer.pilot && p.entryMode == 1)
					return; // on its way while they were shot down
				if (crew != null && crew.flyer != tag && line != null && line.isAircraft)
					return; // one game flies the enemy aircraft
				strike.enteredGameOver((TDV.StrikeMissionSpec.Destroyer)who, enemy, p.name);
				return;
			}
			if (p.entryMode == 1 || !strike.inGoalArea(pilotKey(p), inside))
				return;
			int pilots = clientList.Values.Count(x => x.entryMode != 1);
			if (strikeSpec.goalArea.everyone && pilots > 1 && strike.objectivesDone(DateTime.UtcNow))
				sendMessage(p.name + (inside ? " is in the goal area. " : " left the goal area. ") + strike.pilotsInGoalArea + " of " + pilots + " pilots are there.", null);
		}

		/// <summary>cmd_strikeProgress for a spectator: milliseconds since the start, then the destroyed enemies' numbers.</summary>
		private MemoryStream strikeProgress(DateTime now)
		{
			List<int> gone = strike.destroyedIndices();
			MemoryStream numbers = new MemoryStream();
			using (BinaryWriter w = new BinaryWriter(numbers, System.Text.Encoding.UTF8, true))
				foreach (int i in gone)
					w.Write((short)i);
			return CSCommon.buildCMDString(CSCommon.cmd_strikeProgress, (int)Math.Min(Int32.MaxValue, strike.minutes(now) * 60000.0),
				(short)gone.Count, numbers);
		}

		/// <summary>Ends a co-op strike when the referee says it's over, recording everyone's result.</summary>
		private void checkStrike()
		{
			if (type != GameType.coopStrike || strike == null || !gameStarted || forceGameEnd || resultMessage != null)
				return;
			DateTime now = DateTime.UtcNow;
			int pilots = clientList.Values.Count(p => p.entryMode != 1);
			StrikeReferee.Outcome o = strike.check(now, pilots);
			if (o == StrikeReferee.Outcome.none)
			{
				if (pilots > 0)
					saidNobodyFlying = false;
				else if (!saidNobodyFlying)
				{
					saidNobodyFlying = true;
					sendMessage(strike.someoneCanReturn ? "Every pilot is down. The mission goes on until someone respawns."
						: "Nobody is flying. The mission waits a couple of minutes in case a pilot who lost their connection comes back.", null);
				}
				return;
			}
			resultMessage = strike.result(o, now);
			lock (participants)
				foreach (Player p in participants)
					if (p.record != null)
						Accounts.RecordMatch(p.record, o == StrikeReferee.Outcome.won, strike.valorFor(p.name, o));
			output(LoggingLevels.info, "Co-op strike " + strike.mission.name + ": " + resultMessage);
			forceGameEnd = true;
		}

		/// <summary>
		/// Ends a team death once at most one team has pilots left, recording who won. Pilots who were shot down
		/// earlier win or lose with their team.
		/// </summary>
		private void checkTeamDeath()
		{
			if (type != GameType.teamDeath || !gameStarted || forceGameEnd)
				return;
			if (resultMessage != null)
			{
				// Decided. Give the last pilots shot down a moment to go down in everyone's game before it ends.
				if ((DateTime.UtcNow - teamDeathDecidedAt).TotalSeconds >= TeamDeathEndSeconds || !clientList.Keys.Any(shotDown.Contains))
					forceGameEnd = true;
				return;
			}
			List<TeamColors> left = teamsFlying();
			if (left.Count > 1)
				return;
			TeamColors winningTeam = left.Count == 1 ? left[0] : TeamColors.none;
			resultMessage = winningTeam == TeamColors.none ? "Every team is down. Nobody won this team death match."
				: "The " + winningTeam + " team has won this team death match!";
			lock (participants)
				foreach (Player p in participants)
				{
					bool won = winningTeam != TeamColors.none && p.team == winningTeam;
					if (p.record != null)
						Accounts.RecordMatch(p.record, won, won ? 10 : 0);
				}
			teamDeathDecidedAt = DateTime.UtcNow;
		}

		/// <summary>Records who won a timed or kill target game and ends it, saying the result.</summary>
		private void endWithResult(String prefix = "")
		{
			if (resultMessage != null)
				return;
			resultMessage = prefix + scoring.result(DateTime.UtcNow);
			List<String> top = scoring.leaders();
			lock (participants)
				foreach (Player p in participants)
				{
					bool won = top.Count == 1 && top[0] == p.name;
					if (p.record != null)
						Accounts.RecordMatch(p.record, won, won ? 10 : 0);
				}
			forceGameEnd = true;
		}

		/// <summary>
		/// Says the result to everyone in the game, and to pilots who were shot down and are on their way back,
		/// who are in the hangar for a moment. Pilots shot down earlier in a co-op strike or team death hear it too.
		/// </summary>
		private void sendResult(String text)
		{
			sendMessage(text, null);
			List<Player> away;
			lock (participants)
				away = participants.Where(p => !clientList.ContainsKey(p.tag)
					&& (p.respawnGame == this || ((type == GameType.coopStrike || type == GameType.teamDeath) && CSCommon.isLiveConnection(p.client)))).ToList();
			foreach (Player p in away)
			{
				p.respawnGame = null;
				try
				{
					CSCommon.sendData(p.client, CSCommon.buildCMDString(CSCommon.cmd_serverMessage, text));
				}
				catch (Exception)
				{
				}
			}
		}

		/// <summary>
		/// Launches a team's aircraft carrier when its first pilot joins.
		/// </summary>
		/// <param name="tag">The tag of the player just added, whose game controls the carrier.</param>
		/// <param name="c">The color of the team.</param>
		private void launchCarrier(String tag, TeamColors c)
		{
			ObjectType carrier;
			switch (c)
			{
				case TeamColors.blue:
					carrier = ObjectType.carrierBlue;
					break;
				case TeamColors.green:
					carrier = ObjectType.carrierGreen;
					break;
				case TeamColors.red:
					carrier = ObjectType.carrierRed;
					break;
				case TeamColors.yellow:
					carrier = ObjectType.carrierYellow;
					break;
				default: // a spectator
					return;
			}
			if (teamsWithCarrier.Add(c))
				createBot(tag, carrier);
		}

		/// <summary>
		/// Checks to see if players are allowed to connect or not
		/// </summary>
		/// <param name="tag">The tag of the player attempting to connect.</param>
		/// <param name="entryMode">An entry mode value.</param>
		/// <returns>True on success, false on failure.</returns>
		public bool isOpen(String tag, int entryMode)
		{
			if (entryMode == 1)
				return true;
			if (gameStarted)
				return false;
			// The original game's death match was one-on-one, so it closed at 2 players and the game list hid it.
			// Since shot-down pilots can come back and hosts add bots, a death match takes as many pilots as a team death.
			if ((type == GameType.oneOnOne || type == GameType.teamDeath)
				&& clientList.Values.Count(p => p.entryMode != 1) >= Limits.MaxPilotsPerGame)
				return false;
			return true;
		}

		/// <summary>The teams with at least one pilot in the game who hasn't been shot down.</summary>
		private List<TeamColors> teamsFlying()
		{
			return clientList.Values.Where(p => p.entryMode != 1 && p.team >= TeamColors.blue && p.team <= TeamColors.yellow
				&& !shotDown.Contains(p.tag)).Select(p => p.team).Distinct().ToList();
		}

		private int getNumberOfTeams()
		{
			return teamsFlying().Count;
		}

		/// <summary>
		/// Requests the game to stop processing incoming data.
		/// </summary>
		private void pauseProcessing()
		{
			requestPause = true;
			while (!paused)
				Thread.Sleep(0);
		}

		/// <summary>
		/// Resumes processing of incoming data.
		/// </summary>
		private void resumeProcessing()
		{
			requestPause = false;
		}

		/// <summary>
		/// Interrupts processing of incoming data.
		/// </summary>
		private void pause()
		{
			if (requestPause)
			{
				paused = true;
				while (requestPause)
					Thread.Sleep(50);
				paused = false;
			}
		}

		/// <summary>
		/// What kind of game this is, for the admin player list.
		/// </summary>
		private String describeType()
		{
			if (type == GameType.freeForAll)
				return realisticFlight ? "the realistic flight free-for-all" : "the classic flight free-for-all";
			return "a " + getTitle();
		}

		/// <summary>
		/// Gets the user-friendly title of this game without player count and listing.
		/// </summary>
		/// <returns>The title of this game such as Team Death.</returns>
		public String getTitle()
		{
			if (type == GameType.oneOnOne)
				return "death match";
			else if (type == GameType.teamDeath)
				return "team death";
			else if (type == GameType.coopStrike)
				return "co-op strike, " + (strike == null ? "a mission" : strike.mission.name);
			else if (type == GameType.race)
				return "race on " + (raceTrack == null ? "a track" : raceTrack.name);
			return null;
		}

		/// <summary>
		/// Records a win, and updates points as appropriate.
		/// </summary>
		/// <param name="winner">The ID of the winning player.</param>
		/// <param name="loser">The id of the losing player.</param>
		/// <returns>The amount by which the winner's valor points were updated.</returns>
		private int recordWin(String winner, String loser)
		{
			Player w = clientList[winner], l = clientList[loser];
			if (w.record == null || l.record == null)
				return 0;
			// In a one-on-one match, shooting down the other player wins the match.
			// With respawns, the match is decided at the end instead (endWithResult).
			int amount = Accounts.RecordKill(w.record, l.record, type == GameType.oneOnOne && !scoring.respawns);
			output(LoggingLevels.info, String.Format("{0} shot down {1} and got {2} points", w.name, l.name, amount));
			return amount;
		}


		/// <summary>
		/// Gets an id for a bot.
		/// </summary>
		/// <returns>The id to assign to a bot.</returns>
		private String getBotID()
		{
			Random r = new Random();
			bool validID = false;
			String theID = null;
			while (!validID)
			{
				char[] chars = new char[r.Next(1, 10)];
				int nextIndex = 0;
				do
				{
					//If set, we will select a number 0-9,
					//else a letter
					bool selectNumber =
						r.Next(1, 3) == 2;
					if (selectNumber)
						chars[nextIndex] = (char)r.Next('0', '9' + 1);
					else
						chars[nextIndex] = (char)r.Next('A', 'Z' + 1);
					nextIndex++;
				} while (nextIndex < chars.Length);
				theID = new String(chars);
				validID = !botIDExists(theID);
			} //while
			return theID;
		}

		/// <summary>
		/// Pushes the bot to a new player, in the event the previous host was disconnected. The bots list will always be modified after this method runs. Call this method after removing the player.
		/// </summary>
		/// <param name="index">The position in bots to remove.</param>
		private void pushBot(int index)
		{
			String botID = bots[index].id;
			String botName = bots[index].name;
			ObjectType objectType = bots[index].objectType;
			if (clientList.Count == 0)
			{
				bots[index].creator = null;
				return;
			}

			// A pilot rather than a spectator, if there is one.
			String[] ids = clientList.Where(c => c.Value.entryMode != 1).Select(c => c.Key).ToArray();
			if (ids.Length == 0)
				ids = clientList.Keys.ToArray();
			Random r = new Random();
			String pid = null; //ID of new host player for bot
			CSCommon.sendData(clientList[pid = ids[r.Next(0, ids.Length)]].client,
				CSCommon.buildCMDString(CSCommon.cmd_createBot, botID, botName, (byte)objectType));
			bots[index].creator = pid;
			if (clientList.Values.Any(p => p.watching == botID))
				tellIfWatched(botID); // its new pilot's game sends its cockpit now
		}

		/// <summary>
		/// If a player is disconnected who is hosting bots, this method reassigns those bots to a new host.
		/// </summary>
		/// <param name="id">The id of the player who was disconnected.</param>
		private void clearBotsFromPlayer(String id)
		{
			output(LoggingLevels.debug, "Clearing bots.");
			bool clear = true;
			do
			{
				clear = true;
				for (int i = 0; i < bots.Count; i++)
				{
					if (id.Equals(bots[i].creator))
					{
						pushBot(i);
						clear = false;
						break;
					} //if found player with bot
				} //for
			} while (!clear);
			output(LoggingLevels.debug, "Ok");
		}

		/// <summary>
		/// Checks to see if the given bot id exists already.
		/// </summary>
		/// <param name="id">The bot id to check</param>
		/// <returns>True if the id exists, false otherwise.</returns>
		private bool botIDExists(String id)
		{
			return getBot(id) > -1;
		}

		private bool isBotID(String id)
		{
			return id.StartsWith("B-");
		}

		/// <summary>
		/// Gets the index at which the given bot id resides.
		/// </summary>
		/// <param name="id">The bot id</param>
		/// <returns>The index in the bots array, or -1 if not found</returns>
		private int getBot(String id)
		{
			for (int i = 0; i < bots.Count; i++)
			{
				if (bots[i].id.Equals(id))
					return i;
			}
			return -1;
		}

		/// <summary>
		/// Drops this bot from the server.
		/// </summary>
		/// <param name="index">The index of the bot to remove</param>
		/// <returns>The id of the bot just removed</returns>
		private String removeBot(int index)
		{
			if (bots.Count == 0 || index >= bots.Count)
				return null;
			String id = bots[index].id;
			bots.RemoveAt(index);
			if (referee != null)
				referee.leave(id);
			return id;
		}

		/// <summary>
		/// Creates a bot.
		/// </summary>
		/// <param name="creator">The tag of the player that will hold the bot's data initially.</param>
		/// <param name="objectType">The type of the bot.</param>
		private void createBot(String creator, ObjectType objectType)
		{
			String id = getBotID();
			String botName = "Bot " + id;
			String botId = "B-" + id;
			CSCommon.sendData(clientList[creator].client, CSCommon.buildCMDString(CSCommon.cmd_createBot, botId, botName, (byte)objectType));
			//Other players will just see another spawn.
			propogate(buildBotAnnouncement(botId, botName, objectType), clientList[creator].client);
			if (objectType == ObjectType.aircraft)
				sendMessage(botName + " has been created.", null);
			bots.Add(new BotInfo(creator, botId, botName, objectType));
			if (referee != null && objectType == ObjectType.aircraft)
				referee.addRacer(botId, botName, false);
			bots.Sort();
			output(LoggingLevels.debug, "Bot " + botName + " created");
		}

		public void setForceGameEnd(String reason)
		{
			forceGameEnd = true;
			this.reason = reason;
		}

		public void queueCriticalMessage(String message)
		{
			lock (criticalMessageLock)
				serverMessage = message;
		}

		private void sendCriticalMessage()
		{
			if (String.IsNullOrEmpty(serverMessage))
				return;
			lock (criticalMessageLock)
			{
				foreach (Player p in clientList.Values)
					CSCommon.sendData(p.client, CSCommon.buildCMDString(CSCommon.cmd_chat, (byte)MessageType.critical, serverMessage));
				serverMessage = "";
			}
		}

		/// <summary>
		/// Sends a chat message
		/// </summary>
		/// <param name="tag">The tag of the player sending a message. Can be null</param>
		/// <param name="message">The message</param>
		/// <param name="type">The message type</param>
		private void sendChatMessage(String tag, String message, MessageType type)
		{
			if (tag != null)
				message = clientList[tag].name + ": " + message;
			propogate(CSCommon.buildCMDString(CSCommon.cmd_chat, (byte)type, message), (tag != null) ? clientList[tag].client : null);
			output(LoggingLevels.chat, message);
		}

		/// <summary>
		/// Gets the player belonging to the specified server tag. This method uses TryGetValue as a fail-safe.
		/// </summary>
		/// <param name="tag">The server tag.</param>
		/// <returns>The player object associated with the tag, or null if not found.</returns>
		private Player getPlayerByID(String tag)
		{
			Player p = null;
			clientList.TryGetValue(tag, out p);
			return p;
		}
	} //class
} //namespace
