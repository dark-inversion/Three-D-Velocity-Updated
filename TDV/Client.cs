/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*
* Changes (2026, private messages): W and SHIFT+W go through Messaging (anyone on the server, reply, mute).
* Changes (2026): SHIFT+P says the ping to the server (speakPing, timed with a keep-alive and its answer).
* Changes (2026, multiplayer stability): losing the connection to the server, or receiving a message the game
* can't read, now ends the online session with a spoken message instead of closing the program. The list of
* objects this client sends updates for is thread-safe, bots are registered before this client starts flying
* them, and all sends go through one lock so their bytes can't interleave.
* Changes (2026, response time limit): menu requests that wait for the server's reply (tryGetResponse) give up
* after a time limit, or as soon as the connection closes, and the game says "The server didn't respond" and
* returns to the main menu instead of waiting forever.
* Changes (2026, accounts and admin tools): the login sends the protocol version and a password, and the game
* says why the server turned a login down (wrong password, banned...). The admin menu moved to ServerMenus.cs.
* Changes (2026, chat rooms): when an admin removes the room we are in, the server says so and the chat room closes.
* Changes (2026, co-op strike): the mission from the server (cmd_strikeMission) and enemies other pilots destroyed (cmd_strikeDestroyed).
* Changes (Dec 2026): a carrier another pilot's game sank (cmd_strikeCarrierReached).
* Changes (2026, online lag): the receive loop handles every waiting message instead of one per 50 ms (see processRCV).
* Changes (2026, online racing): the race track from the server (cmd_raceTrack) and server-decided finishes (cmd_raceFinished).
* Changes (Dec 31 2026, forum request): joining a co-op strike that is under way (cmd_strikeStanding).
* Changes (Dec 29 2026, forum request): co-op strike missions can say which jets enemy fighters fly (MoreFeatures.strikeJets).
* Changes (Dec 30 2026, co-op allies): allies in co-op strikes: cmd_strikeSquad, and telling the server this game knows them.
* Changes (Jan 2 2027, forum request): must kill and don't kill targets in co-op strikes (MoreFeatures.strikeMarks).
* Changes (Jan 2 2027, forum request): goal areas and game over areas in co-op strikes (MoreFeatures.strikeAreas).
* Changes (Jan 2 2027, player request): bombers, trucks and enemy carriers in co-op strikes (MoreFeatures.strikeUnits).
*/
using System;
using BPCSharedComponent.Platform;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Text;
using System.Threading;
using System.Net;
using System.Net.Sockets;
using System.Linq;
using System.Threading.Tasks;
using System.Net.Security;
using System.IO;
using BPCSharedComponent.ExtendedAudio;
using BPCSharedComponent.ExtendedAudio;
namespace TDV
{
	public enum MessageType : byte
	{
		normal,
		enterRoom,
		leaveRoom,
		critical,
		privateMessage
	}

	class ClientRecord
	{
		private MemoryStream m_data, m_deferred;
		private MemoryStream m_previousObjectUpdate;
		private int m_dataCount, m_deferredCount;
		public void setPreviousObjectUpdate(MemoryStream stream)
		{
			m_previousObjectUpdate.SetLength(0);
			m_previousObjectUpdate.Position = 0;
			stream.WriteTo(m_previousObjectUpdate);
			m_previousObjectUpdate.Position = 0;
		}
		public MemoryStream previousObjectUpdate
		{
			get { return m_previousObjectUpdate; }
		}
		/// <summary>True if the update completeBuild last made for this object carried actions (fire, turn and so on).</summary>
		public bool lastBuildHadActions;



		public int dataCount
		{
			get { return m_dataCount; }
			set { m_dataCount = value; }
		}
		public int deferredCount
		{
			get { return m_deferredCount; }
			set { m_deferredCount = value; }
		}


		public MemoryStream deferred
		{
			get { return m_deferred; }
		}

		public MemoryStream data
		{
			get { return m_data; }
		}


		public ClientRecord()
		{
			deferredCount = 0;
			dataCount = 0;
			m_deferred = new MemoryStream();
			m_data = new MemoryStream();
			m_previousObjectUpdate = new MemoryStream();
		}

	}

	public enum OnlineRole : byte
	{
		none,
		receiver,
		sender,
		bot
	}
	public enum ObjectType : byte
	{
		aircraft,
		carrierBlue,
		carrierGreen,
		carrierRed,
		carrierYellow
	}

	public static class Client
	{
		/// <summary>Matches MoreFeatures on the server: what it can do beyond LoginMessages, whose bits are all used.</summary>
		[Flags]
		public enum MoreFeatures
		{
			none = 0,
			/// <summary>Registered players can change their call sign (cmd_changeCallSign).</summary>
			changeCallSign = 1,
			/// <summary>The server says which account each player is on, so mutes last when call signs change (cmd_playerIds).</summary>
			playerIds = 2,
			/// <summary>A co-op strike mission can say how long a shot-down pilot waits to come back (its "respawn time").</summary>
			strikeRespawnTime = 4,
			/// <summary>A co-op strike mission can say which jet its enemy fighters fly (its "jet").</summary>
			strikeJets = 8,
			/// <summary>A co-op strike mission can say how good its enemies are (its "enemy skill"), and its host can choose that for one game.</summary>
			strikeSkill = 16,
			/// <summary>A co-op strike mission can have realistic enemy choppers (its "realistic").</summary>
			strikeChoppers = 32,
			/// <summary>A co-op strike mission can have pilot ranks and enemy groups (its "rookie", "veteran", "ace" and "group").</summary>
			strikeRanks = 64,
			/// <summary>Allies fly in co-op strikes (cmd_strikeSquad); before that they were left out.</summary>
			strikeAllies = 128,
			/// <summary>A co-op strike mission can have more than 60 objects, up to StrikeMissionSpec.MaxObjects.</summary>
			strikeBig = 256,
			/// <summary>Pilots can join a co-op strike that is under way (cmd_strikeStanding).</summary>
			strikePartway = 512,
			/// <summary>A co-op strike mission can have must kill and don't kill targets.</summary>
			strikeMarks = 1024,
			/// <summary>A co-op strike mission can have a goal area and a game over area (cmd_strikeArea).</summary>
			strikeAreas = 2048,
			/// <summary>A co-op strike mission can have heavy bombers, supply trucks, enemy carriers and the escort goal.</summary>
			strikeUnits = 4096
		}

		[Flags]
		public enum LoginMessages
		{
			none = 0,
			noCallSign = 1,
			demo = 2,
			wrongCredentials = 4,
			unauthorized = 8,
			serverAssignedTag = 16,
			badVersion = 32,
			messageOfTheDay = 64,
			realisticFlight = 128, // the server knows the per-game realistic flight setting (protocol 2)
			voiceChat = 256, // the server passes voice chat on; a voice token follows the message of the day (protocol 3)
			/// <summary>The login was turned down; the message-of-the-day string says why.</summary>
			loginRefused = 512,
			/// <summary>Playing as a guest: stats aren't saved.</summary>
			guest = 1024,
			/// <summary>An account note follows the message of the day.</summary>
			accountNote = 2048,
			/// <summary>This player is a server admin.</summary>
			admin = 4096,
			/// <summary>The server has stats, leaderboards and admin commands.</summary>
			statsAndAdmin = 8192,
			/// <summary>Players can change their own password (cmd_changePassword).</summary>
			changePassword = 16384,
			/// <summary>Private messages reach anyone on the server (cmd_listPlayers, cmd_privateMessage).</summary>
			messaging = 32768,
			/// <summary>The server passes on each player's jet type (cmd_jetType).</summary>
			jetTypes = 65536,
			/// <summary>The server runs online races (cmd_raceTracks and friends).</summary>
			racing = 131072,
			/// <summary>The server checks jet unlocks against its stats and lets hosts set a jet rule (cmd_jets).</summary>
			jetUnlocks = 4194304,
			/// <summary>Hosts pick how a death match is scored, and shot-down pilots can come back (see OnlineRules).</summary>
			scoringModes = 1 << 20,
			/// <summary>Pilots can fly strike missions together (see StrikeMission, Options.Modes.onlineStrike).</summary>
			coopStrike = 1 << 21,
			/// <summary>The server skips and answers keep-alives, so the game sends one every 30 seconds while connected.</summary>
			keepAlive = 1 << 23,
			/// <summary>The server's name follows everything else in the login response.</summary>
			serverName = 1 << 24,
			/// <summary>A pilot shot down in a co-op strike stays to watch it, and spectators can ask how it stands (cmd_strikeWatch, cmd_strikeProgress).</summary>
			strikeWatch = 1 << 25,
			/// <summary>Each game has a missile guidance setting chosen by its host (cmd_missileGuidance).</summary>
			missileGuidance = 1 << 26,
			/// <summary>The server has a realistic and a classic flight free-for-all (cmd_joinFreeForAll says which).</summary>
			twoFreeForAlls = 1 << 27,
			/// <summary>A co-op strike host can fly a mission of their own; the server sends it to everyone who joins.</summary>
			hostMissions = 1 << 28,
			/// <summary>The server ends a team death for everyone and says which team won.</summary>
			teamDeathResults = 1 << 29,
			/// <summary>
			/// Co-op strikes can let shot-down pilots come back (the mission's "respawns" setting, cmd_strikeRespawn).
			/// Missions with the setting are sent without it to games that don't know it.
			/// </summary>
			strikeRespawn = 1 << 30,
			/// <summary>The server passes a pilot's cockpit on to the spectators watching them (cmd_cockpit). The last free bit.</summary>
			cockpit = 1 << 31
		}

		/// <summary>The welcome message the server sent at the last log on ("" if none), saved so it isn't read again.</summary>
		public static String lastMessageOfTheDay { get; private set; } = "";

		/// <summary>True if the last connection attempt reached the server but it didn't answer the log on in time.</summary>
		public static bool loginTimedOut { get; private set; }

		/// <summary>The name the server gave itself at log on, or null if it's too old to say.</summary>
		public static String serverName { get; private set; }

		/// <summary>True if the server decides which jets each player may fly, and hosts can choose "same jet for everyone".</summary>
		public static bool serverChecksJetUnlocks
		{
			get { return (m_messages & LoginMessages.jetUnlocks) == LoginMessages.jetUnlocks; }
		}

		/// <summary>The ids of the jets the server lets this player fly; empty if it didn't answer.</summary>
		public static List<byte> getUnlockedJets()
		{
			List<byte> ids = new List<byte>();
			BinaryReader r;
			if (!tryGetResponse(CSCommon.buildCMDString(CSCommon.cmd_jets, CSCommon.jets_unlocked), out r))
				return ids;
			using (r)
			{
				int count = r.ReadByte();
				for (int i = 0; i < count; i++)
					ids.Add(r.ReadByte());
			}
			return ids;
		}

		/// <summary>True if the server passes on which jet each player flies.</summary>
		public static bool serverKnowsJets
		{
			get { return (m_messages & LoginMessages.jetTypes) == LoginMessages.jetTypes; }
		}

		/// <summary>True if a co-op strike host may send a mission of their own (cmd_createGame carries its text).</summary>
		public static bool serverTakesHostMissions
		{
			get { return (m_messages & LoginMessages.hostMissions) == LoginMessages.hostMissions; }
		}

		/// <summary>True if the server has both a realistic and a classic flight free-for-all.</summary>
		public static bool serverHasTwoFreeForAlls
		{
			get { return (m_messages & LoginMessages.twoFreeForAlls) == LoginMessages.twoFreeForAlls; }
		}

		/// <summary>
		/// The free-for-all the player last chose (true = realistic flight), so a pilot who chose to watch after being
		/// shot down goes back into the same one.
		/// </summary>
		public static bool ffaRealistic = true;

		/// <summary>True if the server passes on each game's missile guidance setting.</summary>
		public static bool serverHasMissileGuidance
		{
			get { return (m_messages & LoginMessages.missileGuidance) == LoginMessages.missileGuidance; }
		}

		/// <summary>Tells the server this player's missile guidance choice, for the games they create.</summary>
		public static void sendMissileGuidance()
		{
			if (serverHasMissileGuidance)
				sendCommand(CSCommon.cmd_missileGuidance, Options.heatSeekingMissiles);
		}

		/// <summary>Tells the server which jet this player has picked, for the next game they join.</summary>
		public static void sendJetType()
		{
			if (serverKnowsJets)
				sendCommand(CSCommon.cmd_jetType, Options.jetType);
		}

		/// <summary>Says who finished a race, and where; for our own jet, it also stops waiting for the result.</summary>
		private static void announceRaceFinish(String id, String name, int place, int milliseconds)
		{
			String placeText = place >= 1 && place <= 10 ? Common.convertToWordNumber(place) : place + "th";
			TimeSpan t = TimeSpan.FromMilliseconds(milliseconds);
			int minutes = (int)t.TotalMinutes;
			String time = (minutes > 0 ? minutes + (minutes == 1 ? " minute " : " minutes ") : "")
				+ (t.TotalSeconds - minutes * 60).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " seconds";
			Aircraft mine = Mission.player as Aircraft;
			if (mine != null && mine.id == id)
			{
				mine.raceComplete = true;
				SapiSpeech.speak("You finished " + placeText + ", in " + time + ". Press Escape to go back to the hangar, or stay to hear the others finish.", SapiSpeech.SpeakFlag.noInterrupt);
			}
			else
			{
				Aircraft other = Interaction.objectAt(id) as Aircraft;
				if (other != null)
					other.raceComplete = true;
				SapiSpeech.speak(Jets.inJet(name, other?.announcedJet) + " finished " + placeText + ", in " + time + ".", SapiSpeech.SpeakFlag.noInterrupt);
			}
		}

		/// <summary>True if the server can run online races.</summary>
		public static bool serverHasRacing
		{
			get { return (m_messages & LoginMessages.racing) == LoginMessages.racing; }
		}

		/// <summary>True if the server can pass private messages to anyone on it, wherever they are.</summary>
		/// <summary>True if a pilot shot down in a co-op strike can stay in it to watch (see StrikeMission.canWatchAfterDown).</summary>
		public static bool serverHasStrikeRespawn
		{
			get { return (m_messages & LoginMessages.strikeRespawn) == LoginMessages.strikeRespawn; }
		}

		/// <summary>True if the server passes a pilot's cockpit on to those watching (cmd_cockpit).</summary>
		public static bool serverHasCockpit
		{
			get { return (m_messages & LoginMessages.cockpit) == LoginMessages.cockpit; }
		}

		/// <summary>The jets this game flies (its own, and any bots) that somebody is watching.</summary>
		private static readonly System.Collections.Concurrent.ConcurrentDictionary<String, bool> watchedJets = new System.Collections.Concurrent.ConcurrentDictionary<String, bool>();

		public static bool isCockpitWatched(String id)
		{
			return id != null && watchedJets.ContainsKey(id);
		}

		/// <summary>Tells the server whose jet this spectator watches now, or null for nobody.</summary>
		public static void watchCockpit(String id)
		{
			if (serverHasCockpit)
				sendCommand(CSCommon.cmd_cockpit, CSCommon.cockpit_watch, id ?? "");
		}

		/// <summary>Sends a watched jet's cockpit (see CockpitState) to its spectators.</summary>
		public static void sendCockpit(String id, byte[] data)
		{
			if (serverHasCockpit && data.Length <= CockpitState.MaxBytes)
				sendCommand(CSCommon.cmd_cockpit, CSCommon.cockpit_data, id, (short)data.Length, new MemoryStream(data));
		}

		/// <summary>True if shot-down pilots stay in a co-op strike to watch it.</summary>
		public static bool serverHasStrikeWatch
		{
			get { return (m_messages & LoginMessages.strikeWatch) == LoginMessages.strikeWatch; }
		}

		/// <summary>True if the server runs co-op strike missions.</summary>
		public static bool serverHasCoopStrike
		{
			get { return (m_messages & LoginMessages.coopStrike) == LoginMessages.coopStrike; }
		}

		public static bool serverEndsTeamDeath
		{
			get { return (m_messages & LoginMessages.teamDeathResults) == LoginMessages.teamDeathResults; }
		}

		public static bool serverHasScoring
		{
			get { return (m_messages & LoginMessages.scoringModes) == LoginMessages.scoringModes; }
		}

		/// <summary>True if the server answers keep-alives, which is how the ping key measures the round trip.</summary>
		public static bool serverAnswersPings
		{
			get { return (m_messages & LoginMessages.keepAlive) == LoginMessages.keepAlive; }
		}

		public static bool serverHasMessaging
		{
			get { return (m_messages & LoginMessages.messaging) == LoginMessages.messaging; }
		}

		/// <summary>True if the server lets players change their own password.</summary>
		public static bool serverHasPasswordChange
		{
			get { return (m_messages & LoginMessages.changePassword) == LoginMessages.changePassword; }
		}

		/// <summary>True if the server has stats, leaderboards and admin commands.</summary>
		public static bool serverHasStats
		{
			get { return (m_messages & LoginMessages.statsAndAdmin) == LoginMessages.statsAndAdmin; }
		}

		/// <summary>True if the server says this player is an admin.</summary>
		public static bool isAdmin
		{
			get { return (m_messages & LoginMessages.admin) == LoginMessages.admin; }
		}

		/// <summary>True if the player logged on without a password, so their stats aren't saved.</summary>
		public static bool isGuest
		{
			get { return (m_messages & LoginMessages.guest) == LoginMessages.guest; }
		}

		public enum Fields : byte
		{
			damage = 1,
			direction = 2,
			x = 3,
			y = 4,
			z = 5,
			speed = 6,
			throttlePosition = 7,
			isOnRunway = 8,
			afterburnersActive = 9,
			cloakStatus = 10
		}

		private static List<ChatRoomMember> members;
		private static bool m_spec;
		public static bool spectatorPending
		{
			get { return m_spec; }
			set
			{
				if (value)
				{
					System.Diagnostics.Trace.WriteLine("Set spectator pending to true!");
					System.Diagnostics.StackTrace trace = new System.Diagnostics.StackTrace();
					System.Diagnostics.Trace.WriteLine(trace.ToString());
				}
				m_spec = value;
			}
		}

		public static int chatPointer
		{
			get;
			set;
		}
		private static List<String> chatMessages;

		private static ExtendedAudioBuffer chatSound, chatEnterSound, chatLeaveSound, privateMessageSound, serverMessageSound;
		private static byte[] responseStream;
		private static AutoResetEvent waitingForResponse;
		private static LoginMessages m_messages;
		private static AddOnArgs[] addOns;
		private static bool m_hostStartedGame;

		/// <summary>
		/// Indicates whether or not the host has started the game yet.
		/// </summary>
		public static bool hostStartedGame
		{
			get { return Client.m_hostStartedGame; }
			set { Client.m_hostStartedGame = value; }
		}
		// Written by the network thread (new bots) and read by the flight threads, so it must be thread-safe.
		private static ConcurrentDictionary<String, ClientRecord> senders;
		private static int[] ports = null;
		private static ulong voiceToken;
		/// <summary>
		/// True if the server sends each game's realistic flight setting. An older server doesn't, and then online
		/// games use classic flight.
		/// </summary>
		public static bool serverKnowsRealisticFlight
		{
			get { return (m_messages & LoginMessages.realisticFlight) == LoginMessages.realisticFlight; }
		}

		private static MoreFeatures moreFeatures;

		/// <summary>True if registered players can change their call sign on this server.</summary>
		public static bool serverHasCallSignChange
		{
			get { return (moreFeatures & MoreFeatures.changeCallSign) == MoreFeatures.changeCallSign; }
		}

		/// <summary>True if the server says which account each player is on (cmd_playerIds).</summary>
		public static bool serverHasPlayerIds
		{
			get { return (moreFeatures & MoreFeatures.playerIds) == MoreFeatures.playerIds; }
		}

		/// <summary>True if the server lets a mission set how long shot-down pilots wait to respawn; before that it's always 3 minutes.</summary>
		public static bool serverHasStrikeRespawnTime
		{
			get { return (moreFeatures & MoreFeatures.strikeRespawnTime) == MoreFeatures.strikeRespawnTime; }
		}

		/// <summary>True if the server takes missions whose enemy fighters fly other jets; before that they all fly the F-16.</summary>
		public static bool serverHasStrikeJets
		{
			get { return (moreFeatures & MoreFeatures.strikeJets) == MoreFeatures.strikeJets; }
		}

		/// <summary>True if the server takes missions with an enemy skill, and lets a co-op strike's host choose it; before that it's always normal.</summary>
		public static bool serverHasStrikeSkill
		{
			get { return (moreFeatures & MoreFeatures.strikeSkill) == MoreFeatures.strikeSkill; }
		}

		/// <summary>True if the server takes missions with realistic enemy choppers; before that they are all classic.</summary>
		public static bool serverHasStrikeChoppers
		{
			get { return (moreFeatures & MoreFeatures.strikeChoppers) == MoreFeatures.strikeChoppers; }
		}

		/// <summary>True if the server takes missions with pilot ranks and enemy groups; before that all pilots are regulars, on their own.</summary>
		public static bool serverHasStrikeRanks
		{
			get { return (moreFeatures & MoreFeatures.strikeRanks) == MoreFeatures.strikeRanks; }
		}

		/// <summary>True if allies fly in this server's co-op strikes; before that they were left out.</summary>
		public static bool serverHasStrikeAllies
		{
			get { return (moreFeatures & MoreFeatures.strikeAllies) == MoreFeatures.strikeAllies; }
		}

		/// <summary>True if the server takes missions with more than 60 objects; before that it refused them.</summary>
		public static bool serverHasStrikeBig
		{
			get { return (moreFeatures & MoreFeatures.strikeBig) == MoreFeatures.strikeBig; }
		}

		/// <summary>True if pilots can join this server's co-op strikes partway; before that they could only watch.</summary>
		public static bool serverHasStrikePartway
		{
			get { return (moreFeatures & MoreFeatures.strikePartway) == MoreFeatures.strikePartway; }
		}

		/// <summary>True if the server takes missions with must kill and don't kill targets; before that it refused them.</summary>
		public static bool serverHasStrikeMarks
		{
			get { return (moreFeatures & MoreFeatures.strikeMarks) == MoreFeatures.strikeMarks; }
		}

		/// <summary>True if the server takes missions with bombers, trucks and enemy carriers; before that it refused them.</summary>
		public static bool serverHasStrikeUnits
		{
			get { return (moreFeatures & MoreFeatures.strikeUnits) == MoreFeatures.strikeUnits; }
		}

		/// <summary>True if the server takes missions with a goal area or a game over area; before that it refused them.</summary>
		public static bool serverHasStrikeAreas
		{
			get { return (moreFeatures & MoreFeatures.strikeAreas) == MoreFeatures.strikeAreas; }
		}

		/// <summary>
		/// The call sign the server logged us on with, or null if it's too old to say. It isn't the one we sent if the
		/// player has changed it since, from another computer.
		/// </summary>
		public static String loggedOnAs { get; private set; }

		private static bool m_gameHost;
		public static bool gameHost
		{
			get { return m_gameHost; }
			set { m_gameHost = value; }
		}
		private static int m_port;
		public static int port
		{
			get { return m_port; }
			set { m_port = value; }
		}
		private static StreamWriter theFile;
		private static bool log = false;
		private static bool isConnected, error;
		private static bool live;
		private static TcpClient client;
		private static String m_serverTag;
		private static Thread processThread;
		private static long m_next;
		public static object dataLocker, chatLocker;
		public static bool closed
		{
			get { return !live; }
		}
		public static long next { get { return m_next; } set { m_next = value; } }
		public static string serverTag
		{
			get { return m_serverTag; }
			set { m_serverTag = value; }
		}

		public static bool connect(String host, String callSign, String password, int port)
		{
			m_messages = LoginMessages.none;
			moreFeatures = MoreFeatures.none;
			loggedOnAs = null;
			loginTimedOut = false;
			Messaging.reset();
			ports = new int[] { 4444, 4445, 4567, 6969, 32000 };
			if (dataLocker == null)
				dataLocker = new object();
			if (chatLocker == null)
				chatLocker = new object();
			if (chatMessages == null)
				chatMessages = new List<String>();
			if (members == null)
				members = new List<ChatRoomMember>();
			chatPointer = 0;
			chatSound = DSound.LoadSound(DSound.SoundPath + "/chat1.wav");
			chatEnterSound = DSound.LoadSound(DSound.SoundPath + "/chat2.wav");
			chatLeaveSound = DSound.LoadSound(DSound.SoundPath + "/chat3.wav");
			privateMessageSound = DSound.LoadSound(DSound.SoundPath + "/chat4.wav");
			serverMessageSound = DSound.LoadSound(DSound.SoundPath + "/chat5.wav");
			senders = new ConcurrentDictionary<string, ClientRecord>();
			waitingForResponse = new AutoResetEvent(false);
			isConnected = false; error = false;
			live = false;
			client = null;
			int i = (port != 0) ? Math.Max(0, Array.IndexOf(ports, port)) : 0;
			// Look the name up once, with plenty of time: a name the computer hasn't looked up before (such as a
			// dynamic DNS name like tdvserver.duckdns.org) can take several seconds, which used to eat into the
			// few seconds each port gets and make the first try fail.
			IPAddress[] addresses = resolve(host);
			if (addresses == null || addresses.Length == 0)
				return false;
			while (i < ports.Length)
			{
				// A fresh connection for each port, so an attempt that is still pending can't get in the way of the next.
				TcpClient attempt = new TcpClient(addresses[0].AddressFamily);
				int tryPort = ports[i++];
				Task connecting = attempt.ConnectAsync(addresses, tryPort);
				if (waitWhilePumping(connecting, 3000) && connecting.Status == TaskStatus.RanToCompletion)
				{
					client = attempt;
					port = tryPort;
					isConnected = true;
					break;
				}
				// Observe any failure so it isn't reported later as unobserved, then give up on this port.
				connecting.ContinueWith(t => { var ignored = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
				attempt.Dispose();
			} //search ports
			if (!isConnected)
				return false;
			if (!secure(host, port))
				return false;
			Options.writeToFile();
			try
			{
				using (BinaryWriter writer = new BinaryWriter(new MemoryStream()))
				{
					writer.Write(callSign);
					writer.Write(CSCommon.protocolVersion);
					writer.Write(password ?? "");
					writer.Flush();
					CSCommon.sendData(client, writer);
				} //using
				LoginMessages resp = LoginMessages.none;
				String messageOfTheDay = "", accountNote = "";
				voiceToken = 0;
				serverName = null;
				// A server that has just started can take a few seconds over its first log on (setting up encryption and
				// checking the password), so this waits as long as other replies do rather than giving up after 5 seconds.
				using (BinaryReader reader = new BinaryReader(CSCommon.getData(client, responseTimeoutMs)))
				{
					resp = (LoginMessages)reader.ReadInt32();
					m_messages = resp;
					if ((resp & LoginMessages.serverAssignedTag) == LoginMessages.serverAssignedTag)
						serverTag = reader.ReadString();
					if (reader.BaseStream.Position < reader.BaseStream.Length)
						messageOfTheDay = reader.ReadString();
					if ((resp & LoginMessages.accountNote) == LoginMessages.accountNote)
						accountNote = reader.ReadString();
					// Protocol 4 order: message of the day, account note (if accountNote), voice token (if voiceChat).
					if ((resp & LoginMessages.serverAssignedTag) == LoginMessages.serverAssignedTag && (resp & LoginMessages.voiceChat) == LoginMessages.voiceChat)
						voiceToken = reader.ReadUInt64();
					if ((resp & LoginMessages.serverName) == LoginMessages.serverName && reader.BaseStream.Position < reader.BaseStream.Length)
					{
						serverName = reader.ReadString().Trim();
						if (serverName.Length == 0)
							serverName = null;
						// Servers from Dec 2026: what else they can do, and our call sign there.
						if (reader.BaseStream.Position < reader.BaseStream.Length)
						{
							moreFeatures = (MoreFeatures)reader.ReadInt32();
							loggedOnAs = reader.ReadString();
						}
					}
				} //using
				if ((resp & LoginMessages.loginRefused) == LoginMessages.loginRefused)
				{
					SapiSpeech.speak(messageOfTheDay, SapiSpeech.SpeakFlag.noInterrupt);
					client.Close();
					return false;
				}
				// Keep the connection open while the player sits idle (reading the welcome message, in the lobby,
				// a chat room or a quiet game), so routers and mobile networks don't drop it. The server answers each
				// one, so a server that has gone away is noticed within a couple of minutes too.
				if ((resp & LoginMessages.keepAlive) == LoginMessages.keepAlive)
					TDVNet.PacketConnection.For(client)?.StartKeepAlives();
				lastMessageOfTheDay = (resp & LoginMessages.messageOfTheDay) == LoginMessages.messageOfTheDay ? messageOfTheDay : "";
				if ((resp & LoginMessages.serverAssignedTag) == LoginMessages.serverAssignedTag)
				{
					System.Diagnostics.Trace.WriteLine("Server sent tag: " + serverTag);
					if (serverName != null)
						SapiSpeech.speak("Connected to " + serverName + ".", SapiSpeech.SpeakFlag.noInterrupt);
					String welcome = "";
					if (accountNote.Length > 0)
						welcome = accountNote + " ";
					// A welcome message the player has already heard from this server isn't read again.
					if ((resp & LoginMessages.messageOfTheDay) == LoginMessages.messageOfTheDay && messageOfTheDay != SavedServers.lastMotdFor(host))
						welcome += "[Welcome message]: " + messageOfTheDay;
					if (welcome.Length > 0)
					{
						// We now need to speak the message and then show an input box for the user to
						// press ENTER to continue. This is because some screen readers
						// Don't have a way to stop the running thread.
						SapiSpeech.speak(welcome + " (press ENTER to continue)", SapiSpeech.SpeakFlag.interruptable);
						Common.mainGUI.receiveInput();
					}
				}
				if ((resp & LoginMessages.demo) == LoginMessages.demo)
					SelfVoice.playOrSay(BPCSharedComponent.ExtendedAudio.DSound.NSoundPath + "/cd" + Common.getRandom(1, 2) + ".wav");
				if ((resp & LoginMessages.noCallSign) == LoginMessages.noCallSign)
					SelfVoice.playOrSay(BPCSharedComponent.ExtendedAudio.DSound.NSoundPath + "/ncs.wav");
				if ((resp & LoginMessages.badVersion) == LoginMessages.badVersion)
				{
					SapiSpeech.speak("There is a newer version of TDV available. Please update before logging on.", SapiSpeech.SpeakFlag.noInterrupt);
					return false;
				}
				if ((resp & LoginMessages.wrongCredentials) == LoginMessages.wrongCredentials)
				{
					SelfVoice.playOrSay(BPCSharedComponent.ExtendedAudio.DSound.NSoundPath + "/pw2.wav");
					return false;
				}
			}
			catch (IOException)
			{
				error = true;
			}
			catch (TimeoutException)
			{
				error = true;
				loginTimedOut = true;
			}
			catch (Exception e) when (e is FormatException || e is ArgumentException)
			{
				// The log-on reply made no sense (a faulty server, or not a TDV server at all).
				Common.logError(e, "Could not read the server's reply to the log on.");
				error = true;
			}
			if (error)
			{
				// Don't leave a half-logged-on connection behind: the server would count it as this player still being on.
				try
				{
					client.Close();
				}
				catch (Exception)
				{
				}
				return false;
			}

			if (log)
				theFile = new StreamWriter(Addendums.File.appPath + "/server_output.log");
			live = true;
			processThread = new Thread(processRCV);
			processThread.Start();
			sendJetType(); // so the server can tell the other players which jet we fly
			Options.onlineHeatSeekingMissiles = false; // until a game we join says otherwise
			sendMissileGuidance();
			if (serverHasStrikeUnits) // and bombers, trucks and enemy carriers
				sendCommand(CSCommon.cmd_strikeRespawn, true, true, true, true, true, true, OperatingSystem.IsAndroid() || OperatingSystem.IsIOS(), true, true, true, true, true);
			else if (serverHasStrikeAreas) // and a goal area and a game over area
				sendCommand(CSCommon.cmd_strikeRespawn, true, true, true, true, true, true, OperatingSystem.IsAndroid() || OperatingSystem.IsIOS(), true, true, true, true);
			else if (serverHasStrikeMarks) // and must kill and don't kill targets
				sendCommand(CSCommon.cmd_strikeRespawn, true, true, true, true, true, true, OperatingSystem.IsAndroid() || OperatingSystem.IsIOS(), true, true, true);
			else if (serverHasStrikePartway) // and strikes that are under way
				sendCommand(CSCommon.cmd_strikeRespawn, true, true, true, true, true, true, OperatingSystem.IsAndroid() || OperatingSystem.IsIOS(), true, true);
			else if (serverHasStrikeBig) // and missions with more than 60 objects
				sendCommand(CSCommon.cmd_strikeRespawn, true, true, true, true, true, true, OperatingSystem.IsAndroid() || OperatingSystem.IsIOS(), true);
			else if (serverHasStrikeAllies) // and allies; phones are the last to fly them for everyone
				sendCommand(CSCommon.cmd_strikeRespawn, true, true, true, true, true, true, OperatingSystem.IsAndroid() || OperatingSystem.IsIOS());
			else if (serverHasStrikeRanks)
				sendCommand(CSCommon.cmd_strikeRespawn, true, true, true, true, true); // and missions with pilot ranks and enemy groups
			else if (serverHasStrikeChoppers)
				sendCommand(CSCommon.cmd_strikeRespawn, true, true, true, true); // and missions with realistic enemy choppers
			else if (serverHasStrikeSkill)
				sendCommand(CSCommon.cmd_strikeRespawn, true, true, true); // and missions with an enemy skill
			else if (serverHasStrikeJets)
				sendCommand(CSCommon.cmd_strikeRespawn, true, true); // and missions with a jet for each group of enemy fighters
			else if (serverHasStrikeRespawnTime)
				sendCommand(CSCommon.cmd_strikeRespawn, true); // we can come back in co-op strikes, and know missions with a respawn time
			else if (serverHasStrikeRespawn)
				sendCommand(CSCommon.cmd_strikeRespawn); // so the server knows we can come back in co-op strikes
			if (serverHasCockpit)
				sendCommand(CSCommon.cmd_cockpit, CSCommon.cockpit_hello); // so the server knows we understand it
			if (serverHasPlayerIds)
				Messaging.sendMutes(); // so the server tells us which accounts they are, whatever they're called now
			if (voiceToken != 0)
			{
				try
				{
					VoiceChat.start(voiceToken, (IPEndPoint)client.Client.RemoteEndPoint);
				}
				catch (Exception e)
				{
					Common.logError(e, "Voice chat could not start; the game carries on without it.");
				}
			}
			return true;
		}

		/// <summary>How the last connection attempt turned out for encryption. Common.startGame explains problems.</summary>
		public static TDVNet.ConnectionSecurity lastSecurity { get; private set; }
		/// <summary>The key fingerprint the server showed on the last attempt, if any.</summary>
		public static String lastFingerprint { get; private set; }

		private static TDVNet.KnownServers knownServers
		{
			get { return new TDVNet.KnownServers(Addendums.File.appPath + "/known_servers.txt"); }
		}

		/// <summary>
		/// Forgets the key remembered for a server, after the player has said to trust its new one (or to connect
		/// without encryption). The next connection remembers whatever key it shows.
		/// </summary>
		public static void forgetServerKey(String host)
		{
			knownServers.Forget(host);
		}

		/// <summary>
		/// Starts encryption on the connected socket, checking the server's key against the one remembered for it.
		/// An older server that doesn't encrypt, and that this game has never seen encrypt, gets a new plain connection.
		/// Returns false if the connection can't be used; lastSecurity says why.
		/// </summary>
		private static bool secure(String host, int port)
		{
			TDVNet.ConnectionSecurity security;
			String fingerprint;
			TDVNet.PacketConnection connection = TDVNet.PacketConnection.ConnectClient(client, host, knownServers, 10000, out security, out fingerprint);
			lastSecurity = security;
			lastFingerprint = fingerprint;
			if (connection != null)
				return true;
			try
			{
				client.Close();
			}
			catch (Exception)
			{
			}
			if (security != TDVNet.ConnectionSecurity.unencrypted)
				return false;
			// The handshake used up that connection, so make a new, plain one.
			try
			{
				client = new TcpClient();
				if (!client.ConnectAsync(host, port).Wait(5000))
					throw new TimeoutException("Couldn't reconnect to " + host + ".");
				TDVNet.PacketConnection.AttachPlain(client);
				return true;
			}
			catch (Exception e)
			{
				Common.logError(e, "Reconnecting without encryption failed.");
				lastSecurity = TDVNet.ConnectionSecurity.failed;
				return false;
			}
		}

		/// <summary>Waits up to ms milliseconds for the task, keeping the window responsive. True if it finished.</summary>
		private static bool waitWhilePumping(Task task, int ms)
		{
			DateTime deadline = DateTime.UtcNow.AddMilliseconds(ms);
			while (!task.IsCompleted && DateTime.UtcNow < deadline)
			{
				PlatformServices.Desktop.ProcessEvents();
				task.Wait(50);
			}
			return task.IsCompleted;
		}

		/// <summary>The server's addresses (IPv4 first), or null if the name can't be found within 15 seconds.</summary>
		private static IPAddress[] resolve(String host)
		{
			IPAddress literal;
			if (IPAddress.TryParse(host, out literal))
				return new IPAddress[] { literal };
			try
			{
				Task<IPAddress[]> lookup = Dns.GetHostAddressesAsync(host);
				if (!waitWhilePumping(lookup, 15000) || lookup.Status != TaskStatus.RanToCompletion)
				{
					lookup.ContinueWith(t => { var ignored = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
					return null;
				}
				IPAddress[] found = lookup.Result
					.Where(a => a.AddressFamily == AddressFamily.InterNetwork || a.AddressFamily == AddressFamily.InterNetworkV6)
					.OrderBy(a => a.AddressFamily == AddressFamily.InterNetwork ? 0 : 1).ToArray();
				// One address family per connection; IPv4 first, as the server listens on IPv4.
				return found.Where(a => a.AddressFamily == found.FirstOrDefault()?.AddressFamily).ToArray();
			}
			catch (Exception e)
			{
				System.Diagnostics.Trace.WriteLine("Could not look up " + host + ": " + e.Message);
				return null;
			}
		}

		/// <param name="forceUpdate">Set to true if you want to send the data, even if it is a duplicate. This is useful if you want to send
		/// the final data string to the server.</param>
		public static void sendObjectUpdate(MemoryStream stream, String id, bool forceUpdate)
		{
			ClientRecord cr;
			if (stream == null || senders == null || !senders.TryGetValue(id, out cr))
				return; // Not (or no longer) an object this client sends updates for.
						// An update that says exactly what the last one said, and carries no actions, tells the others nothing new.
						// (This test used to run only when the two lengths differed, when they could never match, so nothing was
						// ever held back.) Updates with actions always go out, even repeated ones: a held key is the same action
						// every tick, and the other players' copies of this jet act on each one. The full update, with position,
						// still goes out every second, since it never matches the shorter update before it.
			if (!forceUpdate && !cr.lastBuildHadActions && sameBytes(stream, cr.previousObjectUpdate))
			{
				stream.Close();
				return;
			}
			cr.setPreviousObjectUpdate(stream);
			sendData(stream);
			stream.Close();
		}

		private static bool sameBytes(MemoryStream a, MemoryStream b)
		{
			ArraySegment<byte> x, y;
			if (a.Length != b.Length || !a.TryGetBuffer(out x) || !b.TryGetBuffer(out y))
				return false;
			return x.AsSpan(0, (int)a.Length).SequenceEqual(y.AsSpan(0, (int)b.Length));
		}

		/// <summary>
		/// Sends data to the server.  Appropriate tags will be prepended to the data,
		/// so all the client has to do is send the update.
		/// This method will also take care of duplicates. We don't need to flood the server with objects whose states are not changing,
		/// so this method will not send data if it is the same as what it sent last time. This is useful for consecutive, repeated commands.
		/// </summary>
		/// <param name="info">The data to send, usually obtained by calling CompleteBuild()</param>
		/// <param name="id">The client ID of the sender.</param>
		public static void sendObjectUpdate(MemoryStream stream, String id)
		{
			sendObjectUpdate(stream, id, false);
		}

		public static void sendCommand(byte command, params Object[] args)
		{
			sendData(CSCommon.buildCMDString(command, args));
		}

		/// <summary>The longest the receive loop rests when no message is waiting, in milliseconds. A message that arrives wakes it at once.</summary>
		private const int idleWaitMs = 25;

		private static void processRCV()
		{
			try
			{
				while (live)
				{
					if (!CSCommon.isLiveConnection(client))
					{
						connectionLost();
						return;
					}
					MemoryStream stream = null;
					//Bytes have to be explicitly copied into new stream since cmds is closed to save memory later on, so we'll lose rcvPauseData.
					stream = CSCommon.getData(client);
					BinaryReader cmds = null;
					if (stream != null)
						cmds = new BinaryReader(stream);
					if (cmds != null)
					{
						sbyte t;
						long start = 0; //start position of current packet
						while (cmds.BaseStream.Length > cmds.BaseStream.Position)
						{
							start = cmds.BaseStream.Position;
							System.Diagnostics.Trace.WriteLine(String.Format("S: {0}, L: {1}", start, cmds.BaseStream.Length));
							t = cmds.ReadSByte();
							if (t == 1)
							{
								byte command = cmds.ReadByte();
								System.Diagnostics.Trace.WriteLine("co " + command);
								switch (command)
								{
									case CSCommon.cmd_addMember:
										addMember(cmds.ReadString(), cmds.ReadString());
										break;

									case CSCommon.cmd_removeMember:
										removeMember(cmds.ReadString());
										break;

									case CSCommon.cmd_resp:
										int respLength = cmds.ReadInt32();
										if (respLength < 0 || respLength > cmds.BaseStream.Length - cmds.BaseStream.Position)
											throw new InvalidDataException("Response length " + respLength + " doesn't match the data that arrived.");
										responseStream = new byte[respLength];
										cmds.BaseStream.Read(responseStream, 0, respLength);
										waitingForResponse.Set();
										break;

									case CSCommon.cmd_notifyDemo:
										DSound.PlaySound(DSound.LoadSound(DSound.NSoundPath + "/cd3.wav"), true, false);
										break;

									case CSCommon.cmd_newval:
										SelfVoice.purge(true);
										int amount = cmds.ReadInt32();
										SelfVoice.NLS("#" + amount + "&points.wav", true, true);
										addChatMessage(String.Format("You earned {0} point{1}", amount, (amount == 1) ? "" : "s"));
										break;

									case CSCommon.cmd_position:
										next = cmds.ReadInt64();
										addOns = processAddOns(cmds);
										break;

									case CSCommon.cmd_chat:
										MessageType type = (MessageType)cmds.ReadByte();
										String incomingChatMessage = cmds.ReadString();
										// Messages from muted players are dropped; a private message also sets who the reply key answers.
										if (!Messaging.accept(type, incomingChatMessage))
											break;
										if (type == MessageType.normal)
											DSound.PlaySound(chatSound, true, false);
										else if (type == MessageType.enterRoom)
											DSound.PlaySound(chatEnterSound, true, false);
										else if (type == MessageType.leaveRoom)
											DSound.PlaySound(chatLeaveSound, true, false);
										else if (type == MessageType.privateMessage)
											DSound.PlaySound(privateMessageSound, true, false);
										else
											DSound.PlaySound(serverMessageSound, true, false);
										SapiSpeech.speak(incomingChatMessage, SapiSpeech.SpeakFlag.interruptable);
										addChatMessage(incomingChatMessage);
										Common.mainGUI.addToHistory(incomingChatMessage);
										break;

									case CSCommon.cmd_leaveChatRoom:
										// The server closed the room we're in (an admin removed it). It sends the reason first.
										if (Interaction.inChat)
											Common.mainGUI.leaveChat();
										break;

									case CSCommon.cmd_serverMessage:
										String incomingServerMessage = cmds.ReadString();
										SapiSpeech.speak(incomingServerMessage, SapiSpeech.SpeakFlag.interruptable);
										addChatMessage(incomingServerMessage);
										break;

									case CSCommon.cmd_forceDisconnect: //Player was disconnected from the server
																	   //By the server itself and not through an in-game event,
																	   //so if we receive this command, we are being told to wipe our copy of the player in question.
																	   //Still, the server will send forceDisconnect even if object has already been disconnected
																	   //due to in-game event. This is ok since if the object is already gone,
																	   //this command will do nothing. It is just a redundancy check, more or less.
										String idToTerminate = cmds.ReadString();
										Projector pToTerm = Interaction.objectAt(idToTerminate);
										if (pToTerm != null)
											pToTerm.requestingTerminate();
										Interaction.clearLocks(idToTerminate);
										break;

									case CSCommon.cmd_missileGuidance: // The game we're joining: do classic-flight missiles steer?
										Options.onlineHeatSeekingMissiles = cmds.ReadBoolean();
										break;

									case CSCommon.cmd_requestCreate: //Response from server for requestCreate command sent by client.
										Interaction.createPlayer(cmds.ReadString(), cmds.ReadInt32());
										// Everyone in the game flies by the setting the host (or server) chose.
										Options.onlineRealisticFlight = serverKnowsRealisticFlight && cmds.ReadBoolean();
										addSender(Mission.player.id);
										if (addOns != null)
											Mission.player.setAddOns(addOns);
										addOns = null;
										if (Options.mode == Options.Modes.teamDeath)
											Mission.player.team = Options.team;
										Interaction.startMultiplayerGame();
										break;

									case CSCommon.cmd_distributeServerTag:
										Projector o = Interaction.createObjectFromServer(cmds.ReadString(), cmds.ReadString(), OnlineRole.receiver, (ObjectType)cmds.ReadByte());
										System.Diagnostics.Trace.WriteLine("Received request to create opponent " + o.name);
										if (Options.mode == Options.Modes.teamDeath)
											o.team = (Projector.TeamColors)cmds.ReadInt32();
										AddOnArgs[] distAdd = processAddOns(cmds);
										if (distAdd != null)
											o.setAddOns(distAdd);
										break;

									case CSCommon.cmd_createBot:
										String createBotId = cmds.ReadString();
										String createBotName = cmds.ReadString();
										ObjectType createBotType = (ObjectType)cmds.ReadByte();
										// Register the bot for sending before it switches to "this client flies it", or its first
										// update can run before it is registered.
										addSender(createBotId);
										Projector bot = Interaction.createObjectFromServer(createBotId, createBotName, OnlineRole.bot, createBotType); //will create bot or update current receiver to bot status.
										break;

									case CSCommon.cmd_startGame:
										hostStartedGame = true;

										System.Diagnostics.Trace.WriteLine("Host started game");
										break;

									case CSCommon.cmd_gameEnded:
										Options.serverEndedGame = true;
										OnlineRules.gameEnded();
										Interaction.serverEndedOnlineGame();
										break;

									case CSCommon.cmd_gameRules:
										OnlineRules.received(cmds.ReadByte(), cmds.ReadInt32(), cmds.ReadInt32(), cmds.ReadInt32());
										break;

									case CSCommon.cmd_jetType:
										{ // What another player flies, so their engine sounds right and their toughness is known.
											String jetTag = cmds.ReadString();
											Jet jetOf = Jets.byId(cmds.ReadByte());
											Aircraft jetCraft = Interaction.objectAt(jetTag) as Aircraft;
											if (jetCraft != null)
												jetCraft.jetAnnounced = true; // their name is now said with their jet
											if (jetCraft != null && jetCraft == Mission.player)
											{
												// Our own tag: the jet the server says we fly in this game (the host's rule,
												// or the original jet if ours isn't unlocked on this server).
												if (jetCraft.jet != jetOf)
												{
													jetCraft.applyJet(jetOf);
													jetCraft.rearm();
												}
												if (jetOf.Id != Options.jetType)
													SapiSpeech.speak("In this game you fly the " + jetOf.Name
														+ (jetOf.isOriginal && Jets.byId(Options.jetType).NeedsUnlock ? ", because the " + Jets.byId(Options.jetType).Name + " isn't unlocked on this server yet." : "."),
														SapiSpeech.SpeakFlag.noInterrupt);
											}
											else if (jetCraft != null)
												jetCraft.applyJet(jetOf);
											break;
										}

									case CSCommon.cmd_raceTrack: // The track for the race we're joining, before our jet is made.
										String raceText = cmds.ReadString();
										try
										{
											Options.currentTrack = TrackLibrary.saveServer(raceText);
										}
										catch (Exception e) when (e is FormatException || e is System.IO.IOException || e is UnauthorizedAccessException)
										{
											System.Diagnostics.Trace.WriteLine("Couldn't use the server's race track: " + e.Message);
											Options.currentTrack = "server:missing.track"; // Track falls back to a plain straight.
										}
										break;

									case CSCommon.cmd_strikeMission: // The co-op strike we're joining, before our jet is made.
										StrikeMission.setOnlineMission(cmds.ReadString());
										break;

									case CSCommon.cmd_strikeDestroyed: // Another pilot's game destroyed one of the mission's enemies.
										short strikeEnemy = cmds.ReadInt16();
										StrikeMission.remoteDestroyed(strikeEnemy, cmds.ReadString());
										break;

									case CSCommon.cmd_strikeSquad: // The allies and enemy aircraft of a co-op strike with allies.
										StrikeMission.serverSquad(cmds);
										break;

									case CSCommon.cmd_strikeArea: // Another pilot's hit on an enemy carrier in a co-op strike.
										if (cmds.ReadByte() == CSCommon.area_carrierHit)
										{
											short hitCarrier = cmds.ReadInt16();
											StrikeMission.remoteCarrierHit(hitCarrier, cmds.ReadInt16());
										}
										break;

									case CSCommon.cmd_strikeCarrierReached: // Another pilot's game sank the co-op strike's carrier (Dec 2026).
										StrikeMission.remoteCarrierSunk(cmds.ReadString());
										break;

									case CSCommon.cmd_strikeRespawn: // Whether and when we can come back into the co-op strike.
										StrikeMission.serverRespawn(cmds.ReadByte(), cmds.ReadInt32(), cmds.ReadInt32());
										break;

									case CSCommon.cmd_strikeStanding:
										{ // The co-op strike we're joining is under way: how it stands.
											int standingMs = cmds.ReadInt32();
											bool standingSunk = cmds.ReadBoolean();
											List<int> standingGone = new List<int>(), standingLost = new List<int>();
											for (int g = cmds.ReadInt16(); g > 0; g--)
												standingGone.Add(cmds.ReadInt16());
											for (int g = cmds.ReadByte(); g > 0; g--)
												standingLost.Add(cmds.ReadByte());
											StrikeMission.serverStanding(standingMs, standingSunk, standingGone, standingLost);
											break;
										}

									case CSCommon.cmd_playerIds:
										{ // Which accounts players are on, for mutes.
											int idCount = cmds.ReadInt16();
											for (int n = 0; n < idCount; n++)
												Messaging.accountIs(cmds.ReadString(), cmds.ReadString());
											break;
										}

									case CSCommon.cmd_cockpit:
										{ // Watching a pilot, or being watched.
											byte cockpitWhat = cmds.ReadByte();
											String cockpitId = cmds.ReadString();
											if (cockpitWhat == CSCommon.cockpit_watch)
											{
												if (cmds.ReadBoolean())
													watchedJets[cockpitId] = true;
												else
													watchedJets.TryRemove(cockpitId, out _);
											}
											else if (cockpitWhat == CSCommon.cockpit_data)
											{
												byte[] cockpitData = cmds.ReadBytes(cmds.ReadUInt16());
												(Interaction.objectAt(cockpitId) as Aircraft)?.queueCockpit(cockpitData);
											}
											break;
										}

									case CSCommon.cmd_strikeProgress:
										{ // How the co-op strike we're watching stands: its clock and what's gone.
											int strikeElapsedMs = cmds.ReadInt32();
											int strikeGone = cmds.ReadInt16();
											List<int> strikeGoneList = new List<int>();
											for (int g = 0; g < strikeGone; g++)
												strikeGoneList.Add(cmds.ReadInt16());
											StrikeMission.serverProgress(strikeElapsedMs, strikeGoneList);
											break;
										}

									case CSCommon.cmd_raceFinished: // The server decided a racer's place.
										announceRaceFinish(cmds.ReadString(), cmds.ReadString(), cmds.ReadByte(), cmds.ReadInt32());
										break;

									case CSCommon.cmd_voice: // Voice chat over the game connection (when UDP isn't getting through).
										String voiceFrom = cmds.ReadString();
										ushort voiceSeq = cmds.ReadUInt16();
										VoiceChat.receive(voiceFrom, voiceSeq, VoiceChat.readFrames(cmds));
										break;
								} //switch
								System.Diagnostics.Trace.WriteLine("Command: " + t);
								continue;
							} //if command

							System.Diagnostics.Trace.Write(String.Format("Stream position: {0}, start: {1}, Char: {2} ", (int)cmds.BaseStream.Position, start, t));
							int size = cmds.ReadInt32(); //total update size
							System.Diagnostics.Trace.WriteLine("Size: " + size);
							int temSize = size;
							String tag = cmds.ReadString();
							System.Diagnostics.Trace.WriteLine(tag + " queuing data...");
							Projector p = null;
							size = size - (int)(cmds.BaseStream.Position - start);
							// The size comes from another player's game. Check it against what actually arrived, so a
							// made-up size can't make this game set aside gigabytes or read past the end.
							if (size < 0 || size > cmds.BaseStream.Length - cmds.BaseStream.Position)
							{
								Common.logError(new InvalidDataException(String.Format("Size: {0}, Stream position: {1}, start: {2}, original size: {3} Char: {4}", size, (int)cmds.BaseStream.Position, start, temSize, t)),
									"Ignored a malformed update from the server.");
								break; // The rest of this packet can't be trusted; the next one starts fresh.
							}
							byte[] buffer = new byte[size];
							cmds.BaseStream.Read(buffer, 0, size);

							//Object could have been deleted by the time this command is reached
							if ((p = Interaction.objectAt(tag)) != null)
							{
								System.Diagnostics.Trace.WriteLine("Object found. sending queue");
								p.queueData(t, buffer);
							} //if object exists
							else
							{
								System.Diagnostics.Trace.WriteLine("Object not found.");
								if (t != 4)
									StrikeMission.updateForMissing(tag);
							}
						} //while more data to read
						cmds.Close();
					} //if got data
					  // The original read one message and then slept 50 ms, so the game took in at most 20 messages a
					  // second. Each jet sends about 10 updates a second, so with three or more other players the
					  // messages piled up: other jets lagged further and further behind (ghosts), and replies the game
					  // waited for (respawn, player list) were stuck behind the pile until the request timed out.
					  // Now everything waiting is handled straight away, and the loop only rests when nothing is left.
					  // It rests until the next message arrives (or a moment passes, to notice the session ending). It used
					  // to sleep 5 ms, which Windows stretches to about 15, so every message waited that long to be read.
					if (stream == null)
					{
						TDVNet.PacketConnection connection = TDVNet.PacketConnection.For(client);
						if (connection != null)
							connection.WaitForPacket(idleWaitMs);
						else
							Thread.Sleep(5);
					}
				} //while live connection
			}
			catch (Exception e)
			{
				// A dropped connection or a message we couldn't read ends the online session, not the whole program.
				// The log is still written so the cause can be tracked down.
				Common.logError(e, "Multiplayer connection error; the online session was ended.");
				connectionLost();
			} //catch
			finally
			{
				releaseConnection();
			}
		}

		/// <summary>
		/// Ends the online session after the connection to the server was lost or became unusable.
		/// Flight threads see Client.closed and end the game; menus return to the main menu.
		/// </summary>
		private static void connectionLost()
		{
			endSession("Lost connection to the server.");
		}

		/// <summary>
		/// Ends the online session, speaks the reason, and sends menus back to the main menu.
		/// The monitoring thread sees live is false and closes the connection.
		/// </summary>
		private static void endSession(String reason)
		{
			if (!live)
				return; // Already closing, for example because the player left.
			live = false;
			System.Diagnostics.Trace.WriteLine("Ending the online session: " + reason);
			SapiSpeech.speak(reason, SapiSpeech.SpeakFlag.noInterrupt);
			Common.exitMenus = true;
			Common.repop();
		}

		public static MemoryStream completeBuild(Projector source,
		 bool includeCommonAttributes)
		{
			ClientRecord cr;
			if (senders == null || !senders.TryGetValue(source.id, out cr))
				return null; // Not (or no longer) an object this client sends updates for.
			MemoryStream mem = new MemoryStream();
			BinaryWriter writer = new BinaryWriter(mem);
			Aircraft a = null;
			if (source is Aircraft)
				a = (Aircraft)source;
			System.Diagnostics.Trace.WriteLine("Called complete build");
			if (a != null)
				System.Diagnostics.Trace.WriteLine("with " + a.name);
			if (includeCommonAttributes && source.role == OnlineRole.bot)
				writer.Write((sbyte)3);
			else
				writer.Write((sbyte)2);
			writer.Flush();
			long pos = mem.Position;
			writer.Write((uint)0);
			writer.Write(source.id);
			writer.Flush();
			long numArgs = mem.Position;
			writer.Write((ushort)0);
			ushort size = 2;
			writer.Write((byte)Fields.damage);
			writer.Write(source.damage);
			writer.Write((byte)Fields.direction);
			writer.Write(source.direction);
			if (includeCommonAttributes)
			{
				writer.Write((byte)Fields.x);
				writer.Write(source.x);
				writer.Write((byte)Fields.y);
				writer.Write(source.y);
				writer.Write((byte)Fields.z);
				writer.Write(source.z);
				writer.Write((byte)Fields.speed);
				writer.Write(source.speed);
				size += 4;
				if (a != null)
				{ //If this is object update for aircraft, need to send
				  //throttle and afterburner status also
					writer.Write((byte)Fields.throttlePosition);
					writer.Write(a.getThrottle());
					writer.Write((byte)Fields.isOnRunway);
					writer.Write(a.getRunwayStatus());
					writer.Write((byte)Fields.afterburnersActive);
					writer.Write(a.getAfterburnerStatus());
					writer.Write((byte)Fields.cloakStatus);
					writer.Write(a.getCloakStatus());
					size += 4;
				} //if sending update for aircraft
			}

			if (includeCommonAttributes)
				cr.dataCount += cr.deferredCount;
			writer.Write((short)cr.dataCount);
			cr.lastBuildHadActions = cr.dataCount > 0;
			if (cr.dataCount > 0)
			{
				writer.Flush();
				cr.data.WriteTo(mem);
				cr.data.SetLength(0);
				cr.dataCount = 0;
			}

			if (includeCommonAttributes && cr.deferredCount > 0)
			{
				writer.Flush();
				cr.deferred.WriteTo(mem);
				cr.deferred.SetLength(0);
				cr.deferredCount = 0;
			}
			mem.Position = numArgs;
			writer.Write(size);
			mem.Position = pos;
			writer.Write((uint)mem.Length);
			writer.Flush();
			mem.Position = 0;
			return mem;
		}

		private static void addData(Aircraft.Action command, MemoryStream stream, params Object[] args)
		{
			BinaryWriter writer = new BinaryWriter(stream);
			writer.Write((byte)command);
			if (args.Length > 0)
			{
				foreach (Object s in args)
				{
					if (s is byte)
						writer.Write((byte)s);
					else if (s is String)
						writer.Write((String)s);
					else
						throw new ArrayTypeMismatchException("The supplied value is not of a supported type.");
				}
			} //if args
			writer.Flush();
		}

		/// <summary>
		/// Adds object data to the given ID's catalog.
		/// </summary>
		/// <param name="command">The action to add.</param>
		/// <param name="id">The ID of the object to catalog.</param>
		/// <param name="args">A list of arguments.</param>
		public static void addData(Aircraft.Action command, String id, params Object[] args)
		{
			ClientRecord cr;
			if (senders == null || !senders.TryGetValue(id, out cr))
				return;
			addData(command, cr.data, args);
			cr.dataCount++;
		}

		public static void addDeferred(Aircraft.Action command, String id, params Object[] args)
		{
			ClientRecord cr;
			if (senders == null || !senders.TryGetValue(id, out cr))
				return;
			addData(command, cr.deferred, args);
			cr.deferredCount++;
		}

		public static void sendData(MemoryStream data)
		{
			lock (dataLocker)
				CSCommon.sendData(client, data);
		}

		public static void sendData(String data)
		{
			lock (dataLocker)
				CSCommon.sendData(client, data);
		}

		public static MemoryStream getData(int ms)
		{
			MemoryStream data = null;
			while (data == null)
				data = CSCommon.getData(client, ms, true);
			return data;
		}

		public static void closeConnection()
		{
			live = false;
		}

		private static void releaseConnection()
		{
			live = false;
			VoiceChat.stop();
			TcpClient c = client;
			client = null; // Senders on other threads see null and skip sending instead of failing.
			if (c != null)
			{
				try
				{
					c.Close();
				}
				catch (Exception)
				{
				}
			}
			DSound.unloadSound(ref chatEnterSound);
			DSound.unloadSound(ref chatLeaveSound);
			DSound.unloadSound(ref privateMessageSound);
			DSound.unloadSound(ref chatSound);
			DSound.unloadSound(ref serverMessageSound);
			chatMessages.Clear();
			chatPointer = 0;
			if (log)
				theFile.Close();
			Common.mainGUI.leaveChat();
		}
		/// <summary>
		/// How long a menu request waits for the server's reply before giving up, in milliseconds.
		/// 20 seconds by default; set the TDV_RESPONSE_TIMEOUT environment variable to a number of seconds to change it.
		/// </summary>
		private static int responseTimeoutMs = readResponseTimeout();

		private static int readResponseTimeout()
		{
			int seconds;
			String value = Environment.GetEnvironmentVariable("TDV_RESPONSE_TIMEOUT");
			if (!String.IsNullOrEmpty(value) && Int32.TryParse(value.Trim(), out seconds) && seconds > 0)
				return seconds * 1000;
			return 20000;
		}

		/// <summary>
		/// Use this method for calls that require immediate responses from the server, such as an
		/// acknowledgement of success or another condition.
		/// This method sends the command to the server and waits for the response, which the monitoring thread hands over.
		/// If the connection closes, or the server doesn't answer within the time limit, the online session is ended
		/// (the player hears why and goes back to the main menu) and this method returns false.
		/// </summary>
		/// <param name="cmd">The command stream to send</param>
		/// <param name="reader">The response from the server, or null if there was none.</param>
		/// <returns>True if the server responded.</returns>
		public static bool tryGetResponse(MemoryStream cmd, out BinaryReader reader)
		{
			reader = null;
			if (closed)
				return false;
			byte command = 0; // Second byte of the command stream, after the command marker; used only in the trace log.
			if (cmd.Length > 1)
			{
				cmd.Position = 1;
				command = (byte)cmd.ReadByte();
			}
			System.Diagnostics.Trace.WriteLine("Waiting for the server's response to command " + command);
			sendData(cmd);
			System.Diagnostics.Stopwatch waited = System.Diagnostics.Stopwatch.StartNew();
			while (!waitingForResponse.WaitOne(250))
			{
				if (closed)
				{
					// connectionLost has already told the player.
					System.Diagnostics.Trace.WriteLine("Connection closed while waiting for the response to command " + command);
					return false;
				}
				if (waited.ElapsedMilliseconds >= responseTimeoutMs)
				{
					System.Diagnostics.Trace.WriteLine(String.Format("No response to command {0} after {1} ms; ending the online session.", command, waited.ElapsedMilliseconds));
					// A late reply would be taken as the answer to the next request, so the session can't safely continue.
					endSession("The server didn't respond. Returning to the main menu.");
					return false;
				}
			}
			System.Diagnostics.Trace.WriteLine(String.Format("Got the response to command {0} after {1} ms", command, waited.ElapsedMilliseconds));
			MemoryStream stream = new MemoryStream(responseStream);
			stream.Position = 0;
			reader = new ReplyReader(stream);
			return true;
		}

		/// <summary>
		/// Reads a server's reply for the menus. A reply that is cut short or makes no sense (a faulty or hostile
		/// server) must not bring the game down: the first read that fails ends the online session, the same way a
		/// reply that never arrives does, and that read and every later one give an empty value (0, false, "") so
		/// the menu that asked finds nothing and returns.
		/// </summary>
		private sealed class ReplyReader : BinaryReader
		{
			private bool failed;

			public ReplyReader(Stream input) : base(input) { }

			private T guard<T>(Func<T> read, T empty)
			{
				if (failed)
					return empty;
				try
				{
					return read();
				}
				catch (Exception e) when (e is IOException || e is FormatException || e is ArgumentException)
				{
					fail(e);
					return empty;
				}
			}

			private void fail(Exception e)
			{
				failed = true;
				Common.logError(e, "Could not read a reply from the server; ending the online session.");
				endSession("The server sent a reply the game could not read. Returning to the main menu.");
			}

			public override bool ReadBoolean() { return guard(base.ReadBoolean, false); }
			public override byte ReadByte() { return guard(base.ReadByte, (byte)0); }
			public override sbyte ReadSByte() { return guard(base.ReadSByte, (sbyte)0); }
			public override byte[] ReadBytes(int count) { return guard(() => base.ReadBytes(count), new byte[0]); }
			public override ushort ReadUInt16() { return guard(base.ReadUInt16, (ushort)0); }
			public override int ReadInt32() { return guard(base.ReadInt32, 0); }
			public override uint ReadUInt32() { return guard(base.ReadUInt32, 0u); }
			public override long ReadInt64() { return guard(base.ReadInt64, 0L); }
			public override ulong ReadUInt64() { return guard(base.ReadUInt64, 0ul); }
			public override float ReadSingle() { return guard(base.ReadSingle, 0f); }
			public override double ReadDouble() { return guard(base.ReadDouble, 0d); }
			public override string ReadString() { return guard(base.ReadString, ""); }

			/// <summary>Replies use 16-bit numbers only to say how many items follow, so a negative one is a bad reply.</summary>
			public override short ReadInt16()
			{
				short value = guard(base.ReadInt16, (short)0);
				if (value < 0 && !failed)
				{
					fail(new InvalidDataException("The reply gave " + value + " as a number of items."));
					return 0;
				}
				return value;
			}
		}

		/// <summary>
		/// Same as tryGetResponse(MemoryStream, out BinaryReader), for a command string.
		/// </summary>
		public static bool tryGetResponse(String cmd, out BinaryReader reader)
		{
			return tryGetResponse(new MemoryStream(Encoding.ASCII.GetBytes(cmd)), out reader);
		}


		/// <summary>
		/// Signals whether or not a new player has joined this game. This flag can be used to determine
		/// whether or not to send initialization data so the newly joined player can sync with this object.
		/// </summary>
		public static void setNewJoin()
		{
			//newJoin = true;
		}

		/// <summary>
		/// Sends a chat message to the room.
		/// </summary>
		public static void sendChatMessage()
		{
			SapiSpeech.speak("Enter message", SapiSpeech.SpeakFlag.interruptable);
			String chatMsg = Common.mainGUI.receiveInput();
			if (!chatMsg.Equals(""))
				sendPublicChatMessage(chatMsg);
			else //canceled chat
				SapiSpeech.speak("Canceled", SapiSpeech.SpeakFlag.interruptable);
		}

		public static void sendPublicChatMessage(String message)
		{
			if (!String.IsNullOrEmpty(message))
			{
				SapiSpeech.speak("You say: " + message, SapiSpeech.SpeakFlag.interruptable);
				sendCommand(CSCommon.cmd_chat, false, message);
			}
		}

		/// <summary>
		/// Sends a chat message to the specified tag.
		/// </summary>
		/// <param name="tag">The ID of the player to send the message to</param>
		public static void sendChatMessage(String tag)
		{
			SapiSpeech.speak("Enter message", SapiSpeech.SpeakFlag.interruptable);
			String chatMsg = Common.mainGUI.receiveInput();
			if (!chatMsg.Equals(""))
			{
				SapiSpeech.speak("You say: " + chatMsg, SapiSpeech.SpeakFlag.interruptable);
				sendCommand(CSCommon.cmd_chat, true, tag, chatMsg);
			}
			else //canceled chat
				SapiSpeech.speak("Canceled", SapiSpeech.SpeakFlag.interruptable);
		}

		/// <summary>
		/// Joins FFA. If the player lost and confirmed that they want spectator mode,
		/// we essentially reenter them into the game with the spectator flag.
		/// </summary>
		public static void joinFFA()
		{
			int entryModeFFA = getEntryMode();
			if (entryModeFFA == -1)
				return;
			Interaction.enteringOnlineGame();
			if (serverHasTwoFreeForAlls)
				sendCommand(CSCommon.cmd_joinFreeForAll, entryModeFFA, ffaRealistic);
			else
				sendCommand(CSCommon.cmd_joinFreeForAll, entryModeFFA);
			Options.mode = Options.Modes.freeForAll;
			Interaction.inOnlineGame = true;
		}

		/// <summary>
		///  Gets the desired entry mode such as Pilot or Spectator.
		/// </summary>
		/// <returns>The entry mode.</returns>
		public static int getEntryMode()
		{
			if (spectatorPending)
				return Options.entryMode = 1;
			int s = Common.returnSvOrSr(() => Common.sVGenerateMenu("", new String[] { "menuc_2_1.wav", "menuc_2_2.wav" }), () => Common.GenerateMenu("", new string[] { "Be a pilot", "Act as spectator" }), Options.menuVoiceMode);
			if (s == -1)
				return -1;
			Options.entryMode = s;
			return s;
		}

		private static AddOnArgs[] processAddOns(BinaryReader reader)
		{
			short addOnLength = reader.ReadInt16();
			if (addOnLength == 0)
				return null;

			AddOnArgs[] addOnsCol = new AddOnArgs[addOnLength];
			for (int addOnIndex = 0; addOnIndex < addOnsCol.Length; addOnIndex++)
				addOnsCol[addOnIndex] = new AddOnArgs(reader.ReadInt32(), reader.ReadInt32());
			return addOnsCol;
		}

		/// <summary>
		/// Adds a catalog for the given id.
		/// </summary>
		/// <param name="id">The id to add</param>
		public static void addSender(String id)
		{
			senders[id] = new ClientRecord();
		}

		/// <summary>Stops sending updates for an object, which another game sends from now on.</summary>
		public static void removeSender(String id)
		{
			senders?.TryRemove(id, out _);
		}

		/// <summary>
		/// Sends a create bot command to the server.
		/// </summary>
		public static void addBot()
		{
			if (Options.mode == Options.Modes.teamDeath)
				return;
			Client.sendData(CSCommon.buildCMDString(CSCommon.cmd_createBot));
		}

		/// <summary>
		/// Sends a remove bot command to the server.
		/// </summary>
		public static void removeBot()
		{
			if (Options.mode == Options.Modes.teamDeath)
				return;
			Client.sendData(CSCommon.buildCMDString(CSCommon.cmd_removeBot));
		}

		public static void clearServerData()
		{
			gameHost = false;
			hostStartedGame = false;
			watchedJets.Clear();
			if (senders != null)
				senders.Clear();
		}

		public static LoginMessages getMessages()
		{
			return m_messages;
		}

		/// <summary>
		/// W: everyone on the server, to message, see their stats or mute (see Messaging).
		/// </summary>
		public static void whoIs()
		{
			Messaging.whoIs();
		}

		/// <summary>
		/// SHIFT+W: answers the last private message.
		/// </summary>
		public static void replyPrivateMessage()
		{
			Messaging.reply();
		}

		private static int pingRunning;

		/// <summary>
		/// SHIFT+P: says how long a message takes to reach the server and come back (the ping), in milliseconds.
		/// Measured on another thread so the game keeps running while it waits.
		/// </summary>
		public static void speakPing()
		{
			if (!live || client == null)
				return;
			if (!serverAnswersPings)
			{
				SapiSpeech.speak("This server can't measure ping. It needs updating.");
				return;
			}
			TDVNet.PacketConnection connection = TDVNet.PacketConnection.For(client);
			if (connection == null || Interlocked.Exchange(ref pingRunning, 1) != 0)
				return;
			Task.Run(() =>
			{
				try
				{
					TimeSpan? rtt = connection.MeasureRoundTrip(PingTimeoutMs);
					SapiSpeech.speak(describePing(rtt));
				}
				catch (Exception e)
				{
					Common.logError(e, "Ping failed.");
				}
				finally
				{
					Interlocked.Exchange(ref pingRunning, 0);
				}
			});
		}

		/// <summary>How long the ping key waits for the server's answer.</summary>
		public const int PingTimeoutMs = 8000;

		/// <summary>What the ping key says for a measured round trip, or for no answer (null).</summary>
		public static String describePing(TimeSpan? rtt)
		{
			if (rtt == null)
				return "No answer from the server within " + (PingTimeoutMs / 1000) + " seconds.";
			int ms = Math.Max(1, (int)Math.Round(rtt.Value.TotalMilliseconds));
			return "Ping " + ms + (ms == 1 ? " millisecond" : " milliseconds");
		}

		public static void adminMenu()
		{
			ServerMenus.adminMenu();
		}

		public static void prevMessage()
		{
			using (AnnouncementLog.quiet())
			{ // repeating a chat message isn't a new announcement
				lock (chatLocker)
				{
					if (chatMessages.Count == 0)
						return;
					SapiSpeech.speak(chatMessages[(chatPointer == 0) ? 0 : --chatPointer], SapiSpeech.SpeakFlag.interruptableButStop);
				}
			}
		}
		public static void nextMessage()
		{
			using (AnnouncementLog.quiet())
			{ // repeating a chat message isn't a new announcement
				lock (chatLocker)
				{
					if (chatMessages.Count == 0)
						return;
					SapiSpeech.speak(chatMessages[(chatPointer == chatMessages.Count - 1) ? chatPointer : ++chatPointer], SapiSpeech.SpeakFlag.interruptableButStop);
				}
			}
		}

		public static void copyMessage()
		{
			using (AnnouncementLog.quiet())
			{ // repeating a chat message isn't a new announcement
				if (chatMessages.Count == 0)
					return;
				Common.mainGUI.copyMessage();
				SapiSpeech.speak("Copied message " + chatMessages[chatPointer], SapiSpeech.SpeakFlag.interruptableButStop);
			}
		}

		public static String getCurrentMessage()
		{
			return chatMessages[chatPointer];
		}

		/// <summary>
		/// Ask the player if they want to enter spectator mode
		/// </summary>
		/// <returns>True if they do, false otherwise</returns>
		public static bool askForSpectator()
		{
			if (spectatorPending)
			{
				int choice = Common.returnSvOrSr(() => Common.sVGenerateMenu("aspec.wav", new String[] { "kd4.wav", "kd3.wav" }),
					() => Common.GenerateMenu("You're out of this game. Do you want to watch the rest of it as a spectator?", new String[] { "Yes", "No" }),
					Options.menuVoiceMode);
				spectatorPending = choice == 0;
			}
			return spectatorPending;
		}

		public static void addChatMessage(String message)
		{
			lock (chatLocker)
				chatMessages.Add(message);
		}

		public static void commitMembers()
		{
			Common.mainGUI.commit(members.ToArray());
		}

		/// <summary>
		/// Adds a member to the chat room.
		/// </summary>
		/// <param name="id">The id of the member to add</param>
		/// <param name="name">The name of the member</param>
		public static void addMember(String id, String name)
		{
			ChatRoomMember member = new ChatRoomMember(id, name);
			members.Add(member);
			Common.mainGUI.add(member);
		}

		/// <summary>
		/// Removes the member with the specified id.
		/// </summary>
		/// <param name="id">The id to remove</param>
		public static void removeMember(String id)
		{
			ChatRoomMember m = new ChatRoomMember(id, null);
			members.Remove(m);
			Common.mainGUI.remove(m);
		}


	} //class
} //namespace
