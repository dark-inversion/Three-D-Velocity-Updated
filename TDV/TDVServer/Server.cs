/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*
* Changes (2026): Ported to .NET 10 for Linux. Removed the upstream update check
* and Windows-only Updater launch, added non-interactive startup (see ServerConfig.cs),
* SIGTERM/SIGINT handling, a configurable data directory, and null-safe console input.
* Changes (2026, multiplayer stability): an error with one player's connection or data now disconnects only that
* player instead of shutting down the server. Lists shared between the lobby, game and connection threads are
* only changed on the lobby thread (other threads queue work for it), the FFA game is recreated if it ever ends,
* and chat-room lookups tolerate members who are in a game.
* Changes (2026, accounts and admin tools): call signs can be registered with a password, stats are saved per player
* (see Accounts.cs) and shown as leaderboards, and admins can kick, ban, announce, set the message of the day,
* restart the server and reset passwords (see ServerCommands.cs).
* Changes (2026, server window): admin commands can be typed into the server window (see ConsoleCommands.cs).
* Changes (2026, online racing): races (GameType race) are created with a track from ServerTracks; the login says so (LoginMessages.racing).
* Changes (2026, co-op strike): co-op strikes (GameType coopStrike) are created with a mission from ServerMissions (LoginMessages.coopStrike).
* Changes (2026, chat rooms): the permanent rooms come from rooms.json (SavedRooms.cs) instead of being built in; admins
* can add permanent rooms and remove any room, which sends anyone in it back to the lobby.
* Changes (2026): prints its release version (such as v1.2.0, or dev) at startup, with --version and the version command.
* Changes (2026, watching games): games under way are listed for spectators, and late packets from a game that just
* ended no longer disconnect the player (the lobby used to read a flight update's bytes as commands).
* Changes (2026, mutes): tells games which account each player is on, so a mute lasts when a call sign changes.
* Changes (Dec 30 2026, co-op allies): allies in co-op strikes, for games that know them.
* Changes (Jan 2 2027, forum request): missions with must kill and don't kill targets (MoreFeatures.strikeMarks).
* Changes (Jan 2 2027, forum request): missions with a goal area or a game over area (MoreFeatures.strikeAreas).
* Changes (Jan 2 2027, player request): missions with bombers, trucks and enemy carriers (MoreFeatures.strikeUnits).
*/
#define DEBUG
using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Text;
using System.Net; //for IPAddress
using System.Net.Sockets; //for TcpClient and listener
using System.Collections; //for ArrayList
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Authentication;
using TDVNet;

namespace TDVServer
{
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
		/// <summary>
		/// This server speaks protocol version 2: games carry a "realistic flight" setting (in cmd_createGame and
		/// cmd_requestCreate). Clients only send or read that setting when they see this flag.
		/// </summary>
		realisticFlight = 128,
		/// <summary>
		/// This server passes voice chat (cmd_voice) between players. Clients only send voice when they see this flag.
		/// </summary>
		voiceChat = 256,
		/// <summary>
		/// The login was turned down; the message-of-the-day string says why (wrong password, banned...).
		/// </summary>
		loginRefused = 512,
		/// <summary>Logged in as a guest: stats are not saved.</summary>
		guest = 1024,
		/// <summary>
		/// A note about the account (just registered, new password set) follows the message of the day.
		/// </summary>
		accountNote = 2048,
		/// <summary>This player is an admin.</summary>
		admin = 4096,
		/// <summary>The server keeps stats and has leaderboards and admin commands (protocol 4).</summary>
		statsAndAdmin = 8192,
		/// <summary>Players can change their own password (cmd_changePassword).</summary>
		changePassword = 16384,
		/// <summary>
		/// Private messages reach anyone on the server, wherever they are (cmd_listPlayers, cmd_privateMessage),
		/// and the sender hears when the other player has left.
		/// </summary>
		messaging = 32768,
		/// <summary>This server passes on each player's jet type (cmd_jetType).</summary>
		jetTypes = 65536,
		/// <summary>The server runs online races (GameType race, cmd_raceTracks..cmd_removeRaceTrack).</summary>
		racing = 131072,
		/// <summary>This server checks jet unlocks against its stats and takes hosts' jet rules (cmd_jets).</summary>
		jetUnlocks = 4194304,
		/// <summary>
		/// Hosts can pick how a death match is scored (cmd_setGameRules): last jet standing, timed or a kill target,
		/// and shot-down pilots come back in the last two (cmd_gameRules, cmd_respawn). 65536 to 524288 and 1 &lt;&lt; 22
		/// are taken by the jets and racing work.
		/// </summary>
		scoringModes = 1 << 20,
		/// <summary>Pilots can fly strike missions together (GameType coopStrike, cmd_strikeMissions..cmd_removeStrikeMission).</summary>
		coopStrike = 1 << 21,
		/// <summary>
		/// This server skips and answers keep-alives (empty packets, see PacketConnection.StartKeepAlives), so the game
		/// may send them to keep an idle connection open.
		/// </summary>
		keepAlive = 1 << 23,
		/// <summary>The server's name (server-name in its config) follows everything else in the login response.</summary>
		serverName = 1 << 24,
		/// <summary>
		/// A pilot shot down in a co-op strike stays in it to watch (cmd_strikeWatch), and spectators can ask how the
		/// strike stands (cmd_strikeProgress).
		/// </summary>
		strikeWatch = 1 << 25,
		/// <summary>Each game has a classic-flight missile guidance setting chosen by its host (cmd_missileGuidance).</summary>
		missileGuidance = 1 << 26,
		/// <summary>
		/// There are two free-for-alls, one with realistic flight and one with classic flight. cmd_joinFreeForAll may
		/// carry a bool after the entry mode: true for the realistic one. Without it, the player joins the one the
		/// server's realistic-flight setting picks, as before.
		/// </summary>
		twoFreeForAlls = 1 << 27,
		/// <summary>
		/// A co-op strike host may fly a mission of their own: cmd_createGame for a co-op strike may carry the mission's
		/// text after its name. The server checks it, keeps it only for that game, and sends it to everyone who joins.
		/// </summary>
		hostMissions = 1 << 28,
		/// <summary>
		/// The server ends a team death for everyone once one team has pilots left, and says which team won. Clients then
		/// leave that to the server instead of counting the teams themselves.
		/// </summary>
		teamDeathResults = 1 << 29,
		/// <summary>
		/// Co-op strikes can let shot-down pilots come back (the mission's "respawns" setting, cmd_strikeRespawn).
		/// Missions with the setting are sent without it to games that don't know it.
		/// </summary>
		strikeRespawn = 1 << 30,
		/// <summary>A pilot's cockpit is passed on to the spectators watching them (cmd_cockpit). The last free bit: see MoreFeatures.</summary>
		cockpit = 1 << 31
	}

	/// <summary>
	/// What the server can do beyond LoginMessages, whose bits are all used. Sent as an int after the server's name in
	/// the log on answer, where older games don't look; new features take the next bit here.
	/// </summary>
	[Flags]
	public enum MoreFeatures
	{
		none = 0,
		/// <summary>Registered players can change their call sign (cmd_changeCallSign).</summary>
		changeCallSign = 1,
		/// <summary>The server says which account each player is on, so mutes last when call signs change (cmd_playerIds).</summary>
		playerIds = 2,
		/// <summary>
		/// A co-op strike mission can say how long a shot-down pilot waits to come back (its "respawn time"). A game that
		/// knows it says so with a bool on its lobby cmd_strikeRespawn; others are sent the mission without it.
		/// </summary>
		strikeRespawnTime = 4,
		/// <summary>A co-op strike mission can say which jet its enemy fighters fly (its "jet"). Older games get F-16s.</summary>
		strikeJets = 8,
		/// <summary>
		/// A co-op strike mission can say how good its enemies are (its "enemy skill"); older games get normal ones. The
		/// host can choose it for one game too: a byte after the (empty) mission text in cmd_createGame, 0 for what the
		/// mission says, or 1 easy, 2 normal, 3 hard.
		/// </summary>
		strikeSkill = 16,
		/// <summary>A co-op strike mission can have realistic enemy choppers (its "realistic"). Older games get classic ones.</summary>
		strikeChoppers = 32,
		/// <summary>
		/// A co-op strike mission can have pilot ranks ("rookie", "veteran", "ace") and enemy groups ("group"). Older games get
		/// the mission without them: regular pilots, each on its own.
		/// </summary>
		strikeRanks = 64,
		/// <summary>
		/// Co-op strikes can have allies (cmd_strikeSquad). A game that doesn't know them can't join a mission that has any, and
		/// one it hosts is flown without them.
		/// </summary>
		strikeAllies = 128,
		/// <summary>
		/// A co-op strike mission can have more than 60 objects. A game that doesn't say it knows them (an eighth bool on its lobby
		/// cmd_strikeRespawn) can't read such a mission, so it can't host, join or watch one.
		/// </summary>
		strikeBig = 256,
		/// <summary>
		/// Pilots can join a co-op strike that is under way (cmd_strikeStanding). A game that knows it says so with a ninth bool
		/// on its lobby cmd_strikeRespawn; others can only watch. The host can close a strike to new pilots once it starts: a
		/// bool after the skill byte in cmd_createGame (which then follows a mission of the host's own too), false for closed.
		/// </summary>
		strikePartway = 512,
		/// <summary>
		/// A co-op strike mission can have must kill and don't kill targets. A game that doesn't say it knows them (a tenth bool on
		/// its lobby cmd_strikeRespawn) can't host, join or watch one. In those missions cmd_strikeDestroyed says who did it.
		/// </summary>
		strikeMarks = 1024,
		/// <summary>
		/// A co-op strike mission can have a goal area and a game over area (cmd_strikeArea). A game that doesn't say it knows them
		/// (an eleventh bool on its lobby cmd_strikeRespawn) can't host, join or watch one.
		/// </summary>
		strikeAreas = 2048,
		/// <summary>
		/// A co-op strike mission can have heavy bombers, supply trucks, enemy carriers and the escort goal. A game that doesn't say it
		/// knows them (a twelfth bool on its lobby cmd_strikeRespawn) can't host, join or watch one.
		/// </summary>
		strikeUnits = 4096
	}

	[Flags]
	public enum LoggingLevels
	{
		indiscriminate = 0,
		info = 1,
		debug = 2,
		error = 4,
		chat = 8,
		messages = 16
	}

	public enum MessageType : byte
	{
		normal,
		enterRoom,
		leaveRoom,
		critical,
		privateMessage
	}
	public enum Points
	{
		wins,
		losses,
		valor
	}

	public enum TeamColors
	{
		none = -1,
		blue = 0,
		green = 1,
		red = 2,
		yellow = 3
	}

	public enum RoomTypes
	{
		Open,
		closed,
		password
	}
	public class ChatRoom : IComparable
	{
		private List<String> ids;

		public String id
		{
			get;
			set;
		}

		public RoomTypes type
		{
			get;
			set;
		}

		public String password
		{
			get;
			set;
		}

		public String friendlyName
		{
			get;
			set;
		}
		private bool alwaysOpen = true;

		/// <summary>True for a room saved in rooms.json, which stays after restarts.</summary>
		public bool permanent
		{
			get;
			set;
		}


		/// <summary>
		/// Creates a new chat room.
		/// </summary>
		/// <param name="id">The id of the chat room.</param>
		/// <param name="friendlyName">The user-friendly name of the chat room.</param>
		/// <param name="id1">The id of the host</param>
		/// <param name="id2">The second participant in a two-person, closed chat, or null. </param>
		/// <param name="password">The room's password, or null for no password.</param>
		public ChatRoom(String id, String friendlyName, String id1, String id2, String password)
		{
			this.id = id;
			this.friendlyName = friendlyName;
			ids = new List<string>();
			if (id1 != null)
			{
				alwaysOpen = false;
				ids.Add(id1);
			}
			if (id2 != null)
			{
				ids.Add(id2);
				type = RoomTypes.closed;
			}
			if (password != null)
			{
				this.password = password;
				type = RoomTypes.password;
			}
		}


		public void add(String tag)
		{
			ids.Add(tag);
		}

		public bool remove(String tag)
		{
			ids.Remove(tag);
			return !alwaysOpen && ids.Count == 0;
		}

		public List<String> getIds()
		{
			return ids;
		}

		public override bool Equals(object obj)
		{
			return id.Equals((String)obj);
		}

		public override int GetHashCode()
		{
			return base.GetHashCode();
		}

		public int CompareTo(object obj)
		{
			return id.CompareTo(obj);
		}
	}



	public class Player
	{
		// Voice chat (see VoiceRelay). The UDP fields are written by the voice thread and read by the lobby or game thread.
		public ulong voiceToken;
		public volatile System.Net.Sockets.UdpClient voiceSocket;
		public volatile System.Net.IPEndPoint voiceEndPoint;
		public DateTime lastVoiceUdp;
		public readonly System.Collections.Concurrent.ConcurrentQueue<VoicePacket> voiceIn = new System.Collections.Concurrent.ConcurrentQueue<VoicePacket>();
		/// <summary>When this player's recent chat messages were sent, for Limits.AllowMessage.</summary>
		public readonly Queue<DateTime> messageTimes = new Queue<DateTime>();
		public DateTime lastFloodWarning = DateTime.MinValue;
		/// <summary>The jet this player will fly in the next game they join (a TDV.Jet id); see cmd_jetType.</summary>
		public volatile byte jetType = TDV.Jets.OriginalId;
		/// <summary>True once this player's game has sent cmd_jetType, so it understands cmd_jetType from the server.</summary>
		public volatile bool knowsJets;
		/// <summary>The jet this player flies in the game they're in: their own, or the host's under "same jet for everyone".</summary>
		public volatile byte flyingJet = TDV.Jets.OriginalId;
		/// <summary>The jet rule this player asked for (cmd_jets jets_setRule) for the next game they create.</summary>
		public volatile bool wantsSameJet;
		/// <summary>True once this player's game has sent cmd_missileGuidance, so it understands it from the server.</summary>
		public volatile bool knowsMissileGuidance;
		/// <summary>True once this player's game has sent cmd_strikeRespawn, so it knows about respawns in co-op strikes.</summary>
		public volatile bool knowsStrikeRespawn;
		/// <summary>True once this player's game has said it knows missions with a respawn time.</summary>
		public volatile bool knowsStrikeRespawnTime;
		/// <summary>True once this player's game has said it knows missions with a jet for each group of enemy fighters.</summary>
		public volatile bool knowsStrikeJets;
		/// <summary>True once this player's game has said it knows missions with an enemy skill.</summary>
		public volatile bool knowsStrikeSkill;
		/// <summary>True once this player's game has said it knows missions with realistic enemy choppers.</summary>
		public volatile bool knowsStrikeChoppers;
		/// <summary>True once this player's game has said it knows missions with pilot ranks and enemy groups.</summary>
		public volatile bool knowsStrikeRanks;
		/// <summary>True once this player's game has said it knows allies in co-op strikes.</summary>
		public volatile bool knowsStrikeAllies;
		/// <summary>True once this player's game has said it knows missions with more than 60 objects.</summary>
		public volatile bool knowsStrikeBig;
		/// <summary>True once this player's game has said it can join a co-op strike that is under way.</summary>
		public volatile bool knowsStrikePartway;
		/// <summary>True once this player's game has said it knows missions with must kill and don't kill targets.</summary>
		public volatile bool knowsStrikeMarks;
		/// <summary>True once this player's game has said it knows missions with a goal area or a game over area.</summary>
		public volatile bool knowsStrikeAreas;
		/// <summary>True once this player's game has said it knows missions with bombers, trucks and enemy carriers.</summary>
		public volatile bool knowsStrikeUnits;
		/// <summary>True if this player's game said it runs on a phone.</summary>
		public volatile bool onPhone;
		/// <summary>True once this player's game has sent cmd_cockpit, so it can be told about watching and being watched.</summary>
		public volatile bool knowsCockpit;
		/// <summary>The id of the jet this spectator is watching, or null.</summary>
		public volatile String watching;
		/// <summary>This player's missile guidance choice (true = heat-seeking) for the games they create.</summary>
		public volatile bool wantsHeatSeeking;

		/// <summary>True if this player may fly the jet on this server: open jets, or unlocked by their saved stats.</summary>
		public bool mayFly(TDV.Jet jet)
		{
			PlayerRecord r = record;
			lock (Accounts.Lock)
				return TDV.Jets.unlockedOnline(jet, r == null ? 0 : r.Kills, r == null || r.Guest);
		}

		public DateTime logOnTime
		{
			get;
			set;
		}

		public bool admin
		{
			get;
			set;
		}
		public bool firstTick
		{
			get;
			set;
		}

		public String chatID
		{
			get;
			set;
		}

		/// <summary>
		/// This player's stats: their saved account, or for a guest a record that is never saved.
		/// </summary>
		public PlayerRecord record
		{
			get;
			set;
		}

		/// <summary>The address the player connected from, for bans.</summary>
		public String ip
		{
			get;
			set;
		}

		/// <summary>Where the player is, for the admin player list. Null means the hangar.</summary>
		public volatile String location;

		/// <summary>True once the player's game has asked which accounts players are on (cmd_playerIds), so it's told of changes.</summary>
		public volatile bool knowsPlayerIds;

		/// <summary>The name of the chat room the player is in, or null. Set by the lobby thread, read by any.</summary>
		public volatile String roomName;

		/// <summary>
		/// Where the player is and their jet, said in player lists: "in the hangar, F-15 selected", "in a death match,
		/// flying the F-15"... Spectators, and players in the hangar whose game doesn't know jet types, have no jet.
		/// </summary>
		public String whereabouts
		{
			get
			{
				String where = location;
				if (where != null)
					return entryMode == 1 ? where : where + ", flying the " + TDV.Jets.byId(flyingJet).ShortName;
				String room = roomName;
				where = room == null ? "in the hangar" : (room.Length == 0 ? "in a private chat" : "in the chat room " + room);
				return knowsJets ? where + ", " + TDV.Jets.byId(jetType).ShortName + " selected" : where;
			}
		}

		/// <summary>
		/// Set by an admin from any thread. The thread that owns this player (lobby or game) tells them and then
		/// disconnects them, so two threads never write to the same connection.
		/// </summary>
		private volatile String m_kickMessage;
		private DateTime kickNotifiedAt = DateTime.MinValue;

		/// <summary>When play time was last added to the record. Lobby thread only.</summary>
		public DateTime playTimeCountedTo = DateTime.UtcNow;

		/// <summary>True once the player has been kicked, banned or replaced by a newer log on, while they hear why.</summary>
		public bool beingKicked { get { return m_kickMessage != null; } }

		public void kick(String message)
		{
			m_kickMessage = message;
		}

		/// <summary>
		/// Call from the thread that owns this player. Returns true once the player has been told they're kicked
		/// and has had a moment to hear it, so the caller should disconnect them now.
		/// </summary>
		/// <summary>
		/// The death match this player was just shot down in, if it brings pilots back (see MatchScoring). Set by the
		/// game as they leave it; cmd_respawn uses it once.
		/// </summary>
		public volatile Game respawnGame;

		public bool processKick()
		{
			String message = m_kickMessage;
			if (message == null)
				return false;
			if (kickNotifiedAt == DateTime.MinValue)
			{
				kickNotifiedAt = DateTime.UtcNow;
				CSCommon.sendData(client, CSCommon.buildCMDString(CSCommon.cmd_chat, (byte)MessageType.critical, message));
				return false;
			}
			return DateTime.UtcNow - kickNotifiedAt > TimeSpan.FromSeconds(1);
		}

		public int entryMode
		{
			get;
			set;
		}

		public TcpClient client
		{
			get;
			set;
		}

		public String name
		{
			get;
			set;
		}

		public TeamColors team
		{
			get;
			set;
		}
		private MemoryStream m_addOnStream;

		public MemoryStream addOnStream
		{
			get { return m_addOnStream; }
			set { m_addOnStream = value; }
		}
		private bool m_host;

		public bool host
		{
			get { return m_host; }
			set { m_host = value; }
		}

		public String tag
		{
			get;
			set;
		}


		/// <summary>
		/// Creates a new Player
		/// </summary>
		/// <param name="tag">The global unique identifier for this player.</param>
		/// <param name="name">The player's call sign</param>
		/// <param name="expired">Whether the account is expired or not</param>
		/// <param name="admin">The admin flag</param>
		public Player(String tag, String name, bool admin)
		{
			this.logOnTime = DateTime.Now;
			this.tag = tag;
			this.name = name;
			this.admin = admin;
			this.client = null;
			this.entryMode = 0;
			this.team = TeamColors.none;
			m_host = false;
			firstTick = true;
		}


		/// <summary>
		/// Creates a new Player using the specified TcpClient object.
		/// </summary>
		/// <param name="client">The TcpClient representing the connection</param>
		public Player(String tag, String name, bool admin, TcpClient client)
			: this(tag, name, admin)
		{
			this.client = client;
		}
	}

	public static class Server
	{
		private static String serverVersion = "";

		/// <summary>
		/// The release this server was built as, such as v1.2.0, or "dev" for a build the Release workflow didn't
		/// make (ReleaseTag in TDVServer.csproj).
		/// </summary>
		public static String ReleaseTag
		{
			get
			{
				foreach (AssemblyMetadataAttribute a in typeof(Server).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>())
				{
					if (a.Key == "ReleaseTag" && !String.IsNullOrWhiteSpace(a.Value))
						return a.Value.Trim();
				}
				return "dev";
			}
		}

		/// <summary>What the server says about its version: the release, then the server's own build number.</summary>
		public static String VersionText => "Three-D Velocity server " + ReleaseTag + " (build " + serverVersion + ")";
		public delegate void gameFinishedHandler(Game sender);
		private static ServerConfig config;

		/// <summary>
		/// True if this server passes voice chat between players.
		/// </summary>
		public static bool voiceChatEnabled
		{
			get { return config == null || config.VoiceChat; }
		}

		/// <summary>The scoring the host's menu starts on, from the server's config.</summary>
		public static ScoringRule defaultScoring { get { return config == null ? ScoringRule.lastStanding : config.Scoring; } }
		public static int defaultTimeLimit { get { return config == null ? 10 : config.TimeLimit; } }
		public static int defaultKillTarget { get { return config == null ? 5 : config.KillTarget; } }

		/// <summary>
		/// The most Opus frames one voice packet may carry, and the largest frame Opus can produce.
		/// </summary>
		private const int maxVoiceFrames = 10, maxVoiceFrameBytes = 1275;

		/// <summary>
		/// Reads a voice packet a player sent with cmd_voice over TCP (a sequence number, then the frames).
		/// Returns null if voice chat is off on this server (the frames are still read, so the rest of the data stays in step).
		/// </summary>
		public static VoicePacket readVoicePacket(BinaryReader r)
		{
			ushort sequence = r.ReadUInt16();
			byte[] frames = readVoiceFrames(r);
			return voiceChatEnabled ? new VoicePacket(sequence, frames) : null;
		}

		/// <summary>
		/// Reads and checks voice frames: a byte count, then for each a ushort length and the Opus bytes.
		/// Returns them exactly as read. Throws InvalidDataException for a malformed packet.
		/// </summary>
		public static byte[] readVoiceFrames(BinaryReader r)
		{
			byte frames = r.ReadByte();
			if (frames == 0 || frames > maxVoiceFrames)
				throw new InvalidDataException("Bad voice packet: " + frames + " frames.");
			MemoryStream payload = new MemoryStream();
			BinaryWriter w = new BinaryWriter(payload);
			w.Write(frames);
			for (int i = 0; i < frames; i++)
			{
				ushort length = r.ReadUInt16();
				if (length == 0 || length > maxVoiceFrameBytes)
					throw new InvalidDataException("Bad voice frame length " + length + ".");
				byte[] data = r.ReadBytes(length);
				if (data.Length != length)
					throw new EndOfStreamException("Voice packet cut short.");
				w.Write(length);
				w.Write(data);
			}
			w.Flush();
			return payload.ToArray();
		}
		private static String dataDir = ".";
		/// <summary>The server's own certificate for encrypted connections, made the first time it starts. Null if that failed.</summary>
		private static System.Security.Cryptography.X509Certificates.X509Certificate2 serverCertificate;
		private static bool logToFile = true;
		private static PosixSignalRegistration sigTerm, sigInt;
		private static List<Player> returns;
		// Work queued by other threads (connections, games) to run on the lobby thread, under lockObject.
		// The lobby's player, game and chat room lists are only touched there, so they need no extra locking.
		private static List<Action> pendingActions;
		private static bool testing = false;
		private static volatile bool crash = false;
		private static volatile bool rebooting = false;
		private static DateTime totalRebootTime;
		private static int elapsedRebootTime = -1;
		private static DateTime serverStartTime;
		private static DateTime currentDay;
		private static String dayMsg = null;
		private static int[] ports = null;
		private static StreamWriter theFile, theChatFile;
		private static Dictionary<String, Player> clientList;
		private static Thread checkThread;
		private static Object lockObject, fileLock, chatFileLocker, returnLock;
		private static Dictionary<String, Game> gameList;
		private static Dictionary<String, ChatRoom> chatRooms;
		private static TcpListener[] connections;
		private static Thread inputThread;
		private static LoggingLevels logLevel = LoggingLevels.indiscriminate;
		// Everyone logged on, in the lobby or in a game, by server tag. Any thread may read it.
		private static ConcurrentDictionary<String, Player> online = new ConcurrentDictionary<String, Player>();
		private static DateTime lastStatsTick = DateTime.UtcNow;
		private static int rebootMinutes = 5;
		// Exit code when the server stops. An admin restart exits with 3 so systemd (Restart=on-failure) starts it again.
		private static int exitCode = 0;
		public const int RestartExitCode = 3;

		public static int Main(String[] args)
		{
			lockObject = new object();
			fileLock = new Object();
			chatFileLocker = new Object();
			AssemblyName name = typeof(Server).Assembly.GetName();
			serverVersion = name.Version.Major.ToString() + "." + name.Version.Minor.ToString();
			try
			{
				config = ServerConfig.Load(args);
			}
			catch (ConfigException e)
			{
				Console.Error.WriteLine(e.Message);
				Console.Error.WriteLine("Run with --help for usage.");
				return 2;
			}
			if (config.ShowHelp)
			{
				Console.WriteLine(ServerConfig.Usage);
				return 0;
			}
			if (config.ShowVersion)
			{
				Console.WriteLine(VersionText);
				return 0;
			}
			logLevel = config.LogLevel;
			dataDir = config.DataDirectory;
			logToFile = config.LogToFile;
			try
			{
				Directory.CreateDirectory(dataDir);
				currentDay = DateTime.Now;
				createLogs();
			}
			catch (Exception e)
			{
				Console.Error.WriteLine("Cannot use data directory " + dataDir + ": " + e.Message);
				return 1;
			}
			output(LoggingLevels.indiscriminate, "Running " + VersionText);
			output(LoggingLevels.indiscriminate, "Configuration: " + config.Describe());
			if (config.DataDirectoryNote != null)
				output(LoggingLevels.indiscriminate, config.DataDirectoryNote);
			if (logLevel != LoggingLevels.indiscriminate)
				output(LoggingLevels.indiscriminate, "Logging levels in effect: " + logLevel);
			dayMsg = "";
			loadSettings();
			Limits.MaxPlayers = config.MaxPlayers;
			Limits.MaxPerAddress = config.MaxPerAddress;
			Limits.MaxRegistrationsPerHour = config.NewAccountsPerHour;
			AntiCheat.Mode = config.AntiCheat;
			// Each connection waiting to log on can hold a thread pool thread for a few seconds; have enough ready
			// that a burst of them doesn't hold up games and other logins while the pool grows.
			int minWorkers, minIo;
			ThreadPool.GetMinThreads(out minWorkers, out minIo);
			ThreadPool.SetMinThreads(Math.Max(minWorkers, Limits.MaxPendingLogins + 16), minIo);
			try
			{
				Accounts.Load(dataDir, config.Admins);
			}
			catch (Exception e)
			{
				// Never start with an empty player list and then save over the real one.
				output(LoggingLevels.indiscriminate, "Cannot read players.json or bans.json in " + dataDir + ": " + e.Message);
				closeLogs();
				return 1;
			}
			if (config.ResetPassword != null)
			{
				String resetCode;
				String resetName = Accounts.ResetPassword(config.ResetPassword, out resetCode);
				if (resetName == null)
				{
					output(LoggingLevels.indiscriminate, "There is no registered player called " + config.ResetPassword + ".");
					closeLogs();
					return 1;
				}
				Accounts.MarkDirty();
				Accounts.Save();
				output(LoggingLevels.indiscriminate, "The password for " + resetName + " is reset. Their one-time code is " + resetCode
					+ ". Give it to them privately; they log on with it and then choose their own password.");
				closeLogs();
				return 0;
			}
			if (Accounts.LoadWarning != null)
			{
				output(LoggingLevels.indiscriminate, Accounts.LoadWarning);
				Accounts.Save(); // Put the restored copy back in players.json now, not at the next save.
			}
			try
			{
				String keyPath;
				bool newKey;
				serverCertificate = PacketConnection.LoadOrCreateServerCertificate(dataDir, out keyPath, out newKey);
				output(LoggingLevels.indiscriminate, (newKey ? "Made a new encryption key in " : "Encryption key: ") + keyPath
					+ ". Fingerprint: " + PacketConnection.Fingerprint(serverCertificate)
					+ (newKey ? ". Back this file up with players.json: games remember it, and warn players if it changes." : "."));
			}
			catch (Exception e)
			{
				output(LoggingLevels.indiscriminate, "Could not load or make the encryption key in " + dataDir + ": " + e.Message
					+ (config.AllowUnencrypted ? " Connections won't be encrypted." : ""));
				if (!config.AllowUnencrypted)
				{
					closeLogs();
					return 1;
				}
			}
			output(LoggingLevels.indiscriminate, "Anti-cheat: " + config.AntiCheat
				+ (config.AntiCheat == AntiCheatMode.watch ? " (logs suspected cheating but blocks nothing; type suspects to see it, set anti-cheat = enforce to act on it)." : "."));
			if (config.AllowUnencrypted)
				output(LoggingLevels.indiscriminate, "Older games that don't encrypt can still log on (allow-unencrypted = true). Once players have updated, set it to false.");
			List<String> adminNames = Accounts.AdminNames();
			output(LoggingLevels.indiscriminate, Accounts.plural(Accounts.Count, "registered player") + " in " + Accounts.PlayersPath + ". Admins: "
				+ (adminNames.Count == 0 ? "none (use makeadmin in this window, or the admins option)" : String.Join(", ", adminNames)) + ".");
			foreach (String pending in Accounts.PendingConfigAdmins)
				output(LoggingLevels.indiscriminate, "Note: " + pending + " is in the admins option but isn't registered, so isn't an admin. "
					+ "Log on as " + pending + " with a password to register it, then type makeadmin " + pending + " here (or restart the server).");
			output(LoggingLevels.indiscriminate, "Server name: " + config.ServerName
				+ (config.ServerName == ServerConfig.DefaultServerName ? " (the default; set server-name in the config to change it)." : "."));
			bool settingsChanged = false;
			if (config.MessageOfTheDay != null)
			{
				setMessage(config.MessageOfTheDay);
				settingsChanged = true;
			}
			if (config.TimeoutSeconds.HasValue)
			{
				CSCommon.initialize(config.TimeoutSeconds.Value);
				settingsChanged = true;
			}
			if (settingsChanged)
				saveSettings();
			sigTerm = PosixSignalRegistration.Create(PosixSignal.SIGTERM, onShutdownSignal);
			sigInt = PosixSignalRegistration.Create(PosixSignal.SIGINT, onShutdownSignal);
			try
			{
				ports = ((testing) ? new int[] { 31111 } : config.Ports);
				connections = new TcpListener[ports.Length];
				returnLock = new Object();
				returns = new List<Player>();
				pendingActions = new List<Action>();
				serverStartTime = DateTime.Now;
				output(LoggingLevels.indiscriminate, "Initializing...");
				clientList = new Dictionary<String, Player>();
				gameList = new Dictionary<String, Game>();
				chatRooms = new Dictionary<String, ChatRoom>();
				createFFA(true);
				createFFA(false);
				String roomWarning = SavedRooms.Load();
				if (roomWarning != null)
					output(LoggingLevels.error, roomWarning);
				foreach (RoomRecord saved in SavedRooms.Rooms)
					createPermanentRoom(saved.Name, saved.Password);
				checkThread = new Thread(startMonitoringForData);
				checkThread.Name = "TDVServer main loop";
				for (int i = 0; i < ports.Length; i++)
				{
					connections[i] = new TcpListener(config.BindAddress, ports[i]);
					connections[i].Start();
					output(LoggingLevels.indiscriminate, "Server listening on port " + ports[i]);
					connections[i].BeginAcceptTcpClient(new AsyncCallback(whenConnectionMade),
					 connections[i]);
				}
				if (voiceChatEnabled)
					VoiceRelay.Start(config.BindAddress, ports);
				checkThread.Start();
			}
			catch (Exception e)
			{
				output(LoggingLevels.indiscriminate, "Startup failed: " + e.Message);
				output(LoggingLevels.error, e.StackTrace);
				if (connections != null)
					foreach (TcpListener l in connections)
						if (l != null)
							l.Stop();
				closeLogs();
				return 1;
			}
			if (config.IsInteractive)
			{
				// Background thread so a blocked ReadLine never keeps the process alive after shutdown.
				inputThread = new Thread(inputHandler);
				inputThread.IsBackground = true;
				inputThread.Start();
			}
			else
				output(LoggingLevels.indiscriminate, "Running non-interactively. Send SIGTERM or SIGINT to stop.");
			checkThread.Join();
			output(LoggingLevels.indiscriminate, exitCode == RestartExitCode ? "Server stopped for a restart." : "Server stopped.");
			closeLogs();
			return exitCode;
		} //startServer

		/// <summary>
		/// Handles SIGTERM/SIGINT (Ctrl+C, systemctl stop, docker stop) by ending all games and closing connections.
		/// </summary>
		private static void onShutdownSignal(PosixSignalContext context)
		{
			context.Cancel = true; // Let the main loop clean up and exit on its own.
			if (crash)
				return;
			Console.WriteLine("Received " + context.Signal + ", shutting down.");
			crash = true;
		}

		private static void closeLogs()
		{
			lock (fileLock)
			{
				if (theFile != null)
				{
					theFile.Flush();
					theFile.Close();
					theFile = null;
				}
			}
			lock (chatFileLocker)
			{
				if (theChatFile != null)
				{
					theChatFile.Flush();
					theChatFile.Close();
					theChatFile = null;
				}
			}
		}

		/// <summary>
		/// This method will fire as a callback to TCPListener.BeginAcceptTCPClient(),
		/// and will fire when someone connects.
		/// So we'll add their TCPClient to the connectedClients' list,
		/// and tell the caller we just accepted someone.
		/// </summary>
		/// <param name="result">The async callback object</param>
		private static void whenConnectionMade(IAsyncResult result)
		{
			TcpListener listener = (TcpListener)result.AsyncState;
			TcpClient c = null;
			try
			{
				c = listener.EndAcceptTcpClient(result);
			}
			catch (ObjectDisposedException) when (crash)
			{
				return; // The listener was closed because the server is shutting down.
			}
			catch (Exception e)
			{
				output(LoggingLevels.error, "Accepting a connection failed: " + e.Message);
			}
			// Start accepting the next connection now. The login itself runs separately, so one slow or silent
			// client can't hold up everyone else's (this callback can run straight inside clientConnected when
			// connections are already waiting).
			clientConnected(listener);
			if (c != null)
			{
				TcpClient accepted = c;
				ThreadPool.QueueUserWorkItem(_ => logOn(accepted));
			}
		}

		/// <summary>
		/// Reads a new connection's call sign and password, and lets them on or turns them away.
		/// </summary>
		private static void logOn(TcpClient c)
		{
			bool error = false;
			bool accepted = false;
			bool counted = false;
			String ip = null;
			try
			{
				ip = (c.Client.RemoteEndPoint as IPEndPoint)?.Address.ToString();
				// Turn away floods straight away, before waiting on them: too many connections logging on at once,
				// or too many from one address.
				String countIp = ip;
				int fromAddress = online.Values.Count(o => o.ip == countIp);
				if (!Limits.TryStartLogin(ip, fromAddress))
				{
					int turnedAway = Limits.CountTurnedAway(ip);
					if (turnedAway > 0)
						output(LoggingLevels.info, "Turned away " + (turnedAway == 1 ? "a connection" : turnedAway + " connections") + " from " + ip + ": too many connections.");
					return;
				}
				counted = true;
				String callSign = null;
				String password = "";
				int clientProtocol = 1;
				output(LoggingLevels.debug, "Client connected!");
				//Next, client will send call sign to server.
				//Wait for it.
				output(LoggingLevels.debug, "Waiting for call sign.");
				PacketConnection connection;
				try
				{
					// Encrypting games start with a TLS handshake; older games send their call sign straight away.
					connection = PacketConnection.AcceptServer(c, serverCertificate, Limits.LoginSeconds * 1000);
				}
				catch (Exception e) when (e is TimeoutException || e is IOException || e is SocketException || e is AuthenticationException)
				{
					output(LoggingLevels.debug, "Connection from " + ip + " didn't start: " + e.Message);
					return;
				}
				try
				{
					MemoryStream signData = CSCommon.getData(c, Limits.LoginSeconds * 1000, true);
					if (signData == null)
						return;
					using (BinaryReader signReader = new BinaryReader(signData))
					{
						callSign = signReader.ReadString().Trim();
						// Newer games send their protocol version after the call sign, then (from protocol 4) a password.
						if (signReader.BaseStream.Position < signReader.BaseStream.Length)
							clientProtocol = signReader.ReadInt32();
						if (clientProtocol >= 4 && signReader.BaseStream.Position < signReader.BaseStream.Length)
							password = signReader.ReadString();
					} //using
				}
				catch (System.TimeoutException)
				{
					output(LoggingLevels.debug, "Connection from " + ip + " never sent a call sign; closed it.");
					return;
				}
				catch (Exception e) when (e is SocketException || e is IOException)
				{
					output(LoggingLevels.debug, e.Message + " Closing connection.");
					return;
				} //try/catch
				if (!connection.Encrypted && !config.AllowUnencrypted)
				{
					output(LoggingLevels.info, callSign + " tried to log on without encryption from " + ip + "; asked to update.");
					sendConnectResponse(c, LoginMessages.loginRefused, "", "This server only accepts encrypted connections, which protect your password. Please update your game, then log on again.");
					return;
				}
				if (clientProtocol < CSCommon.protocolVersion)
				{
					output(LoggingLevels.info, (callSign.Length == 0 ? "A connection with no call sign" : callSign) + " from " + ip + " has an older version of the game (protocol " + clientProtocol + "); asked to update.");
					sendConnectResponse(c, LoginMessages.badVersion, "", "");
					return;
				}
				if (Limits.MaxPlayers > 0 && online.Count >= Limits.MaxPlayers)
				{
					sendConnectResponse(c, LoginMessages.loginRefused, "", "The server is full. Try again later.");
					return;
				}
				String nameProblem = Accounts.CheckName(callSign);
				if (nameProblem != null)
				{
					sendConnectResponse(c, LoginMessages.loginRefused, "", nameProblem);
					return;
				}
				PlayerRecord record;
				String note;
				LoginOutcome outcome = Accounts.Login(callSign, password, ip, config.AllowGuests, out record, out note);
				if (outcome == LoginOutcome.refused)
				{
					output(LoggingLevels.info, "Refused login for " + callSign + " from " + ip + ": " + note);
					sendConnectResponse(c, LoginMessages.loginRefused, "", note);
					return;
				}
				if (outcome == LoginOutcome.guest)
				{
					if (findOnlineByName(callSign) != null)
					{
						sendConnectResponse(c, LoginMessages.loginRefused, "", "Someone called " + callSign + " is already on this server. Pick another call sign.");
						return;
					}
				}
				else
				{
					callSign = record.Name; // The registered spelling.
											// Someone logging on to an account that's already on is most likely the same person after a dropped
											// connection, so the old session gives way.
					Player old = findOnlineByName(callSign);
					if (old != null)
						old.kick("You have logged on from somewhere else.");
				}
				if (outcome == LoginOutcome.registered)
					Accounts.Save();
				output(LoggingLevels.info, "New connection, call sign is " + callSign + " (" + outcome + ") from " + ip
					+ (connection.Encrypted ? ", encrypted." : ", not encrypted (older game)."));
				bool admin = Accounts.IsAdmin(record);
				String loggedOnMessage = callSign + " has logged on.";
				queueAction(() => sendChatMessage(null, loggedOnMessage, MessageType.enterRoom, true));
				String serverTag = Guid.NewGuid().ToString();
				LoginMessages responses = LoginMessages.serverAssignedTag | LoginMessages.realisticFlight | LoginMessages.statsAndAdmin | LoginMessages.changePassword | LoginMessages.messaging | LoginMessages.jetTypes | LoginMessages.racing | LoginMessages.jetUnlocks | LoginMessages.scoringModes | LoginMessages.coopStrike | LoginMessages.keepAlive | LoginMessages.serverName | LoginMessages.strikeWatch | LoginMessages.missileGuidance | LoginMessages.twoFreeForAlls | LoginMessages.hostMissions | LoginMessages.teamDeathResults | LoginMessages.strikeRespawn | LoginMessages.cockpit;
				if (admin)
					responses |= LoginMessages.admin;
				if (outcome == LoginOutcome.guest)
					responses |= LoginMessages.guest;
				Player p = new Player(serverTag, callSign, admin, c);
				p.record = record;
				p.ip = ip;
				ulong voiceToken = 0;
				if (voiceChatEnabled)
				{
					responses |= LoginMessages.voiceChat;
					voiceToken = VoiceRelay.Register(p);
				}
				// Here, even if we have not set a message of the day, we send a second string to kepe things consistent.
				// It will not be processed by the client if messageOfTheDay is not set.
				if (!dayMsg.Equals(""))
					responses |= LoginMessages.messageOfTheDay;
				if (note != null)
					responses |= LoginMessages.accountNote;
				sendConnectResponse(c, responses, serverTag, dayMsg, note ?? "", voiceToken, callSign);
				online[serverTag] = p;
				sendPlayerId(p); // Before they can say anything.
				lock (returnLock)
				{
					returns.Add(p);
				} //lock
				accepted = true;
			}
			catch (Exception e)
			{
				output(LoggingLevels.error, e.Message + e.StackTrace);
				error = true;
			}
			finally
			{
				if (counted)
					Limits.EndLogin(ip);
				if (!accepted)
				{
					// Refused, timed out or broken: don't leave the connection open for the other side to hold.
					if (c != null)
						closeQuietly(c);
					if (error)
						output(LoggingLevels.error, "Closed due to error.");
				}
				else
				{
					output(LoggingLevels.debug, "ok");
				} //if !error
			}
		}

		private static void clientConnected(TcpListener listener)
		{
			if (crash || listener == null)
				return; // Shutting down; the listener has been or is about to be stopped.
			try
			{
				int port = ((IPEndPoint)listener.LocalEndpoint).Port;
				listener.BeginAcceptTcpClient(new AsyncCallback(whenConnectionMade),
				   listener);
				// Said once per port at startup; repeating it after every connection only floods the log.
				output(LoggingLevels.debug, "Listening for connection on port " + port);
			}
			catch (Exception e) when (e is ObjectDisposedException || e is InvalidOperationException || e is SocketException)
			{
				output(LoggingLevels.debug, "Listener closed: " + e.Message);
			}
		}

		/// <summary>
		/// Sends the data to all clients in the lobby, excluding the one specified in exclude, using the specified MemoryStream.
		/// </summary>
		/// <param name="data">The MemoryStream containing data to send</param>
		/// <param name="exclude">Null if all clients should get this data</param>
		private static void propogate(MemoryStream stream, TcpClient exclude)
		{
			foreach (Player p in clientList.Values)
			{
				if (p.client != exclude && p.chatID == null)
					CSCommon.sendData(p.client, stream);
			}
		}


		/// <summary>
		/// Sends the data to all clients in the lobby, excluding the one specified in exclude, using the specified bye array.
		/// </summary>
		/// <param name="data">The byte array containing data to send</param>
		/// <param name="exclude">Null if all clients should get this data</param>
		private static void propogate(byte[] data, TcpClient exclude)
		{
			propogate(new MemoryStream(data), exclude);
		}

		/// <summary>
		/// this method will periodically tick and check if a client has sent data.
		/// It will run on its own thread, and is the main operation of the server.
		/// </summary>
		private static void startMonitoringForData()
		{
			const int waitTime = 10;
			while (true)
			{
				if (DateTime.Now.Day != currentDay.Day)
				{
					currentDay = DateTime.Now;
					nextDay();
				}
				lock (lockObject)
				{
					try
					{
						enterReturningPlayers();
						runPendingActions();
						statsTick(false);
						if (prepareForReboot())
							crash = true;
					}
					catch (Exception e)
					{
						output(LoggingLevels.error, "ERROR: startMonitoringForData\n" + e.Message + e.StackTrace);
					}
					// Work on a copy so players can join games, leave or be disconnected while we go through the list.
					foreach (Player p in clientList.Values.ToList())
					{
						if (!clientList.ContainsKey(p.tag))
							continue; // Already moved to a game or removed by an earlier command this pass.
						try
						{
							if (crash || !CSCommon.isLiveConnection(p.client) || p.processKick())
								removeFromServer(p.tag);
							else
							{
								performCMDRCV(p.client, p.tag);
								if (clientList.ContainsKey(p.tag))
									relayQueuedVoice(p);
							}
						}
						catch (Exception e)
						{
							// A broken connection or bad data from one player only affects that player.
							output(LoggingLevels.error, "Error handling data from " + p.name + "; disconnecting them. "
								+ e.GetType().Name + ": " + e.Message + e.StackTrace);
							try
							{
								removeFromServer(p.tag);
							}
							catch (Exception removeError)
							{
								output(LoggingLevels.error, "Error disconnecting " + p.name + ": " + removeError.Message + removeError.StackTrace);
								clientList.Remove(p.tag);
							}
						}
					} //foreach
				} //lock
				Thread.Sleep(waitTime);
				if (crash && clientList.Count == 0 && returns.Count == 0)
				{
					cleanUp();
					return;
				}
			} //while true
		}

		/// <summary>
		/// Moves players who have just logged on or come back from a game into the lobby. Lobby thread only.
		/// </summary>
		private static void enterReturningPlayers()
		{
			List<Player> entering;
			lock (returnLock)
			{
				if (returns.Count == 0)
					return;
				entering = new List<Player>(returns);
				returns.Clear();
			}
			foreach (Player player in entering)
				clientList[player.tag] = player;
		}

		/// <summary>
		/// Queues work from another thread to run on the lobby thread.
		/// </summary>
		private static void queueAction(Action a)
		{
			lock (returnLock)
				pendingActions.Add(a);
		}

		/// <summary>
		/// Runs work queued by other threads. Lobby thread only, under lockObject.
		/// </summary>
		private static void runPendingActions()
		{
			List<Action> actions;
			lock (returnLock)
			{
				if (pendingActions.Count == 0)
					return;
				actions = new List<Action>(pendingActions);
				pendingActions.Clear();
			}
			foreach (Action a in actions)
			{
				try
				{
					a();
				}
				catch (Exception e)
				{
					output(LoggingLevels.error, "ERROR: queued action\n" + e.Message + e.StackTrace);
				}
			}
		}

		/// <summary>
		/// Gets data from the TCPClient passed,
		/// and does a command based on the given data.
		/// This command could result in information being passed to other TCPClient objects,
		/// for instance if we've recieved information about an aircraft's state that needs to be propogated.
		/// </summary>
		/// <param name="client">The TcpClient representing a client's connection.</param>
		/// <param name="tag">The server tag of the client.</param>
		private static void performCMDRCV(TcpClient client, String tag)
		{
			if (!CSCommon.isLiveConnection(client))
				return;
			MemoryStream stream = CSCommon.getData(client);
			/*
			if (clientList[tag].firstTick && DateTime.Now.Subtract(clientList[tag].logOnTime).Seconds >= 10) {
				sendMessageOfTheDay(tag);
				clientList[tag].firstTick = false;
			}
			*/

			if (stream == null)
				return;
			BinaryReader rcvData = new BinaryReader(stream);
			//rcvData is the list of serverCommands.
			//so we'll crawl through each one.
			//We're given them as separate commands since getData()
			//already split them.
			sbyte c;
			while (rcvData.BaseStream.Length > rcvData.BaseStream.Position)
			{
				// An earlier command in this packet may have moved the player into a game or disconnected them.
				if (!clientList.ContainsKey(tag))
					return;
				c = rcvData.ReadSByte();
				// Not a command: a flight update from a game that has just ended reaching the lobby late. Its bytes used
				// to be read as commands, which could throw and disconnect the player when a game ended.
				if (c != 1)
					return;
				if (c == 1)
				{
					byte command = rcvData.ReadByte();
					if (ServerCommands.TryHandle(command, rcvData, clientList[tag]))
						continue;
					switch (command)
					{
						case CSCommon.cmd_setMessage:
							String msgOfTheDay = rcvData.ReadString();
							break;

						case CSCommon.cmd_reboot:
							break;

						case CSCommon.cmd_viewChatRooms:
							int numRooms = 0;
							using (BinaryWriter wChats = new BinaryWriter(new MemoryStream()))
							{
								wChats.Write((short)0);
								foreach (ChatRoom chatRoom in chatRooms.Values)
								{
									if (chatRoom.type != RoomTypes.closed)
									{
										wChats.Write(chatRoom.id);
										wChats.Write(chatRoom.friendlyName);
										wChats.Write(chatRoom.type == RoomTypes.password);
										numRooms++;
									}
								} //foreach
								wChats.BaseStream.Position = 0;
								wChats.Write((short)numRooms);
								CSCommon.sendResponse(client, wChats);
							}
							break;

						case CSCommon.cmd_joinChatRoom:
							String joinChatId = rcvData.ReadString();
							String joinPassword = (isPassworded(joinChatId)) ? rcvData.ReadString() : null;
							bool joinedChat = joinChatRoom(tag, joinChatId, joinPassword);
							using (BinaryWriter joinChatW = new BinaryWriter(new MemoryStream()))
							{
								joinChatW.Write(joinedChat);
								if (joinedChat)
								{
									ChatRoom roomToJoin = chatRooms[joinChatId];
									// Members who are currently in a game are not in the lobby list, so leave them out.
									List<Player> roomMembers = new List<Player>();
									foreach (String playerID in roomToJoin.getIds())
									{
										Player member = getPlayerByID(playerID);
										if (member != null && !playerID.Equals(tag))
											roomMembers.Add(member);
									} //foreach
									joinChatW.Write((short)roomMembers.Count);
									foreach (Player member in roomMembers)
									{
										joinChatW.Write(member.tag);
										joinChatW.Write(member.name);
									} //foreach
								} //if joined chat room
								CSCommon.sendResponse(client, (MemoryStream)joinChatW.BaseStream);
							} //using
							break;

						case CSCommon.cmd_leaveChatRoom:
							leaveRoom(tag, true);
							break;

						case CSCommon.cmd_createChatRoom:
							int createArg = rcvData.ReadByte();
							String roomName = Limits.Clean(rcvData.ReadString());
							String roomPassword = createArg == 0 ? null : rcvData.ReadString();
							createChatRoom(roomName, tag, roomPassword);
							break;

						case CSCommon.cmd_whois:
							sendWhoIs(client);
							break;

						case CSCommon.cmd_listPlayers:
							sendPlayerList(client);
							break;

						case CSCommon.cmd_missileGuidance:
							{
								Player guidancePlayer = clientList[tag];
								guidancePlayer.wantsHeatSeeking = rcvData.ReadBoolean();
								guidancePlayer.knowsMissileGuidance = true;
								break;
							}

						case CSCommon.cmd_strikeRespawn:
							clientList[tag].knowsStrikeRespawn = true;
							if (rcvData.BaseStream.Position < rcvData.BaseStream.Length)
								clientList[tag].knowsStrikeRespawnTime = rcvData.ReadBoolean();
							if (rcvData.BaseStream.Position < rcvData.BaseStream.Length)
								clientList[tag].knowsStrikeJets = rcvData.ReadBoolean();
							if (rcvData.BaseStream.Position < rcvData.BaseStream.Length)
								clientList[tag].knowsStrikeSkill = rcvData.ReadBoolean();
							if (rcvData.BaseStream.Position < rcvData.BaseStream.Length)
								clientList[tag].knowsStrikeChoppers = rcvData.ReadBoolean();
							if (rcvData.BaseStream.Position < rcvData.BaseStream.Length)
								clientList[tag].knowsStrikeRanks = rcvData.ReadBoolean();
							if (rcvData.BaseStream.Position < rcvData.BaseStream.Length)
								clientList[tag].knowsStrikeAllies = rcvData.ReadBoolean();
							if (rcvData.BaseStream.Position < rcvData.BaseStream.Length)
								clientList[tag].onPhone = rcvData.ReadBoolean();
							if (rcvData.BaseStream.Position < rcvData.BaseStream.Length)
								clientList[tag].knowsStrikeBig = rcvData.ReadBoolean();
							if (rcvData.BaseStream.Position < rcvData.BaseStream.Length)
								clientList[tag].knowsStrikePartway = rcvData.ReadBoolean();
							if (rcvData.BaseStream.Position < rcvData.BaseStream.Length)
								clientList[tag].knowsStrikeMarks = rcvData.ReadBoolean();
							if (rcvData.BaseStream.Position < rcvData.BaseStream.Length)
								clientList[tag].knowsStrikeAreas = rcvData.ReadBoolean();
							if (rcvData.BaseStream.Position < rcvData.BaseStream.Length)
								clientList[tag].knowsStrikeUnits = rcvData.ReadBoolean();
							break;

						case CSCommon.cmd_cockpit:
							// From the lobby it only says the game knows the command. One sent just as a game ended is read and dropped.
							CockpitMessage.Read(rcvData);
							clientList[tag].knowsCockpit = true;
							break;

						case CSCommon.cmd_jetType:
							{
								byte jetId = rcvData.ReadByte();
								Player jetPlayer = clientList[tag];
								// Unknown ids (a newer game) and jets this player hasn't unlocked here fly the original jet.
								TDV.Jet picked = TDV.Jets.find(jetId);
								jetPlayer.jetType = picked != null && jetPlayer.mayFly(picked) ? jetId : TDV.Jets.OriginalId;
								jetPlayer.knowsJets = true;
								break;
							}

						case CSCommon.cmd_jets:
							{
								Player jetsPlayer = clientList[tag];
								byte jetsWhat = rcvData.ReadByte();
								if (jetsWhat == CSCommon.jets_setRule)
									jetsPlayer.wantsSameJet = rcvData.ReadByte() == 1;
								else if (jetsWhat == CSCommon.jets_unlocked)
								{
									using (BinaryWriter jw = new BinaryWriter(new MemoryStream()))
									{
										List<byte> open = new List<byte>();
										foreach (TDV.Jet j in TDV.Jets.All)
											if (jetsPlayer.mayFly(j))
												open.Add(j.Id);
										jw.Write((byte)open.Count);
										foreach (byte id in open)
											jw.Write(id);
										CSCommon.sendResponse(client, jw);
									}
								}
								break;
							}

						case CSCommon.cmd_privateMessage:
							{
								String pmTag = rcvData.ReadString();
								String pmName = rcvData.ReadString();
								deliverPrivateMessage(clientList[tag], pmTag, pmName, rcvData.ReadString());
								break;
							}

						case CSCommon.cmd_createGame:
							int gameListArgs = rcvData.ReadByte();
							String nc = clientList[tag].name;
							Game createdGame = null;
							Game.GameType gameType = (Game.GameType)rcvData.ReadInt32();
							if (gameListArgs == 1)
								clientList[tag].team = TeamColors.none;
							else
								clientList[tag].team = (TeamColors)rcvData.ReadInt32();
							bool hostRealistic = rcvData.ReadBoolean(); // the host's "Realistic flight" setting
							TDV.TrackFile raceTrack = null;
							int raceLaps = 0;
							TDV.StrikeMissionSpec strikeMission = null;
							bool hostsOwnMission = false;
							bool openPartway = true;
							if (gameType == Game.GameType.race)
							{
								// Races also carry the track's name and the laps (0 for the track's own number).
								ServerTracks.Entry chosenTrack = ServerTracks.Find(rcvData.ReadString());
								raceLaps = rcvData.ReadByte();
								if (chosenTrack == null)
									chosenTrack = ServerTracks.All().FirstOrDefault();
								if (chosenTrack == null)
								{
									refuseNewGame(client, "This server has no race tracks.");
									break;
								}
								raceTrack = chosenTrack.track;
							}
							else if (gameType == Game.GameType.coopStrike)
							{
								// Co-op strikes also carry the mission's name.
								String missionName = rcvData.ReadString();
								// Newer games may send a mission of the host's own after its name (hostMissions).
								String hostMissionText = rcvData.BaseStream.Position < rcvData.BaseStream.Length ? rcvData.ReadString() : "";
								int hostSkill = rcvData.BaseStream.Position < rcvData.BaseStream.Length ? rcvData.ReadByte() : 0;
								if (rcvData.BaseStream.Position < rcvData.BaseStream.Length)
									openPartway = rcvData.ReadBoolean();
								if (hostMissionText.Length > 0)
								{ // it has the host's choice of skill in it
									String problem = ServerMissions.CheckHostMission(hostMissionText, out strikeMission);
									if (problem != null)
									{
										refuseNewGame(client, problem);
										break;
									}
									hostsOwnMission = true;
									output(LoggingLevels.info, nc + " is hosting a co-op strike with their own mission, " + strikeMission.name + ".");
								}
								else
								{
									ServerMissions.Entry chosenMission = ServerMissions.Find(missionName);
									if (chosenMission == null)
										chosenMission = ServerMissions.All().FirstOrDefault();
									if (chosenMission == null)
									{
										refuseNewGame(client, "This server has no strike missions.");
										break;
									}
									strikeMission = chosenMission.mission;
									if (hostSkill >= 1 && hostSkill <= 3)
									{
										// A copy: the server's own mission stays as it is.
										strikeMission = TDV.StrikeMissionSpec.parse(strikeMission.toText());
										strikeMission.enemySkill = (TDV.StrikeMissionSpec.Skill)(hostSkill - 1);
									}
								}
								if (strikeMission.hasAllies && !clientList[tag].knowsStrikeAllies)
									strikeMission = TDV.StrikeMissionSpec.parse(strikeMission.toText(withAllies: false)); // an older game hosts it as before, without them
								if (strikeMission.isBig && !clientList[tag].knowsStrikeBig)
								{
									refuseNewGame(client, bigMissionText);
									break;
								}
								if (strikeMission.hasMarks && !clientList[tag].knowsStrikeMarks)
								{
									refuseNewGame(client, markedMissionText);
									break;
								}
								if (strikeMission.hasAreas && !clientList[tag].knowsStrikeAreas)
								{
									refuseNewGame(client, areasMissionText);
									break;
								}
								if (strikeMission.hasNewUnits && !clientList[tag].knowsStrikeUnits)
								{
									refuseNewGame(client, unitsMissionText);
									break;
								}
							}
							else if (gameType != Game.GameType.oneOnOne && gameType != Game.GameType.teamDeath)
							{
								gameType = Game.GameType.oneOnOne; // Not a type players can create.
							}
							createdGame = createNewGame(tag, gameType, hostRealistic, raceTrack, raceLaps, strikeMission);
							createdGame.strikeFromHost = hostsOwnMission;
							createdGame.closedPartway = !openPartway;
							sendMessage(nc + " Has created a new " + createdGame.getTitle() + ". The game is open to new players.", client);
							break;

						case CSCommon.cmd_requestGameList:
							using (BinaryWriter gLWriter = new BinaryWriter(new MemoryStream()))
							{
								int numberOfGames = 0;
								gLWriter.Write((byte)0);
								gLWriter.Write((byte)0);
								foreach (Game g in gameList.Values)
								{
									// A game under way is listed too: it can be watched, and a co-op strike can be joined.
									bool underWay = g.type != Game.GameType.freeForAll && g.hasStarted;
									if (g.type == Game.GameType.freeForAll || (!g.isOpen(tag, 0) && !underWay))
										continue;
									numberOfGames++;
									gLWriter.Write(g.id);
									gLWriter.Write(g.ToString() + (g.forcedJet.HasValue ? ". Everyone flies the " + TDV.Jets.byId(g.forcedJet.Value).Name : "")
										+ (underWay ? g.underWayText(clientList[tag]) : g.closedPartway ? ". Closed to new pilots once it starts" : ""));
									gLWriter.Write((int)g.type);
								}
								gLWriter.Flush();
								gLWriter.BaseStream.Position = 0;
								gLWriter.Write((short)numberOfGames);
								CSCommon.sendResponse(client, gLWriter);
							} //using
							break;

						case CSCommon.cmd_ruleDefaults:
							using (BinaryWriter rw = new BinaryWriter(new MemoryStream()))
							{
								rw.Write((byte)defaultScoring);
								rw.Write(defaultTimeLimit);
								rw.Write(defaultKillTarget);
								CSCommon.sendResponse(client, rw);
							}
							break;

						case CSCommon.cmd_respawn:
							{
								// Back into the death match this player was just shot down in, if it's still going.
								Player rp = clientList[tag];
								Game back = rp.respawnGame;
								rp.respawnGame = null;
								if (back == null || !gameList.ContainsKey(back.id) || !back.canRespawn(tag))
								{
									CSCommon.sendResponse(client, false);
									break;
								}
								rp.entryMode = 0;
								if (back.add(rp, () => CSCommon.sendResponse(client, true)))
									clientList.Remove(tag);
								else // it ended this very moment
									CSCommon.sendResponse(client, false);
								break;
							}

						case CSCommon.cmd_joinFreeForAll:
							{
								clientList[tag].entryMode = rcvData.ReadInt32();
								// Newer games say which free-for-all; older ones get the one the server's setting picks.
								bool ffaRealistic = rcvData.BaseStream.Position < rcvData.BaseStream.Length
									? rcvData.ReadBoolean()
									: config == null || config.RealisticFlight;
								sendMessage(clientList[tag].name + " has joined the " + (ffaRealistic ? "realistic" : "classic") + " flight F F A", client);
								joinFFA(tag, ffaRealistic);
								break;
							}

						case CSCommon.cmd_joinGame:
							int joinLen = rcvData.ReadByte();
							String n = clientList[tag].name;
							String joinId = rcvData.ReadString();
							clientList[tag].team = ((joinLen == 2) ? TeamColors.none : (TeamColors)rcvData.ReadInt32());
							clientList[tag].entryMode = rcvData.ReadInt32();
							String gameName = joinGame(tag, joinId); //will send success flag to player.
							if (gameName != null)
								sendMessage(n + " has joined a " + gameName, client);
							break;

						case CSCommon.cmd_serverMessage:
							{
								// Games only send these from a flight (who shot down whom). In the hangar one would just let a
								// player pretend to be the server, so only admins may, and it says who sent it.
								String serverText = Limits.Clean(rcvData.ReadString());
								Player sender = clientList[tag];
								if (sender.admin && serverText.Trim().Length > 0 && Limits.AllowMessage(sender))
									propogate(CSCommon.buildCMDString(command, sender.name + ": " + serverText), client);
								break;
							}

						case CSCommon.cmd_chat:
							bool isPrivate = rcvData.ReadBoolean();
							String chatMsg = null;
							if (isPrivate)
							{
								String recipient = rcvData.ReadString();
								deliverPrivateMessage(clientList[tag], recipient, null, rcvData.ReadString());
							}
							else
							{
								chatMsg = Limits.Clean(rcvData.ReadString());
								if (Limits.AllowMessage(clientList[tag]))
									sendChatMessage(tag, chatMsg, MessageType.normal, false);
								else
									tooManyMessages(clientList[tag]);
							}
							break;

						case CSCommon.cmd_disconnectMe:
							closeClientConnection(tag);
							break;

						case CSCommon.cmd_voice:
							VoicePacket voice = readVoicePacket(rcvData);
							if (voice != null)
								sendVoice(tag, voice);
							break;

						default:
							// A command the lobby doesn't take, such as one a game sent just before it ended (a strike
							// kill, a flight event). Its arguments can't be read as commands, so the rest is dropped.
							return;
					} //switch
				} //if explicit command
			} //foreach serverCommand
		}

		/// <summary>
		/// Tells a player their chat message was dropped because they sent too many, once per burst.
		/// </summary>
		public static void tooManyMessages(Player p)
		{
			DateTime now = DateTime.UtcNow;
			if (now - p.lastFloodWarning < Limits.MessageWindow)
				return;
			p.lastFloodWarning = now;
			CSCommon.sendData(p.client, CSCommon.buildCMDString(CSCommon.cmd_serverMessage, "You're sending messages too quickly. Wait a few seconds."));
		}

		/// <summary>
		/// Puts this player back in the lobby after they have returned from a game.
		/// </summary>
		/// <param name="tag">The player's GUID</param>
		/// <param name="p">The player</param>
		/// <param name="keepOnServer">If true, the player will be put in the lobby, otherwise the player instance will be deleted and the connection closed</param>
		public static void returnFromGame(String tag, Player p, bool keepOnServer)
		{
			// Called on a game's thread, so only queue the player; the lobby thread adds them and tells everyone.
			if (!keepOnServer)
			{
				playerLeft(p);
				return;
			}
			p.host = false;
			p.location = null;
			p.watching = null;
			// Back in the lobby as a pilot: someone who watched their last game used to create their next one as a
			// spectator, with no jet of their own.
			p.entryMode = 0;
			lock (returnLock)
			{
				returns.Add(p);
			}
			if (!crash)
			{
				String message = p.name + " Has returned from a game.";
				TcpClient returningClient = p.client;
				queueAction(() => sendMessage(message, returningClient));
			}
		}

		/// <summary>
		/// Removes the specified player from the server.
		/// </summary>
		/// <param name="tag">The tag of the player to remove</param>
		private static void removeFromServer(String tag)
		{
			Player p = getPlayerByID(tag);
			if (p == null)
				return;
			String name = p.name;
			PacketConnection connection = PacketConnection.For(p.client);
			if (connection != null && connection.CloseReason != null)
				output(LoggingLevels.info, name + "'s connection closed: " + connection.CloseReason);
			closeQuietly(p.client);
			VoiceRelay.Unregister(p);
			try
			{
				leaveRoom(tag, false);
			}
			catch (Exception e)
			{
				output(LoggingLevels.error, "Error removing " + name + " from their chat room: " + e.Message + e.StackTrace);
			}
			finally
			{
				clientList.Remove(tag);
				playerLeft(p);
			}
			sendChatMessage(null, name + " has left the server.", MessageType.leaveRoom, true);
			output(LoggingLevels.debug, name + " disconnected");
		}

		/// <summary>
		/// Creates a new game.
		/// </summary>
		/// <param name="tag">The GUID of the player creating the game. If null, the method will create an FFA game.</param>
		/// <param name="type">The type of game to create</param>
		/// <returns>The created game instance</returns>
		/// <summary>Answers cmd_raceTracks: short count, then each track's name and spoken summary.</summary>
		public static void sendRaceTrackList(TcpClient client)
		{
			List<ServerTracks.Entry> tracks = ServerTracks.All();
			using (BinaryWriter w = new BinaryWriter(new MemoryStream()))
			{
				w.Write((short)tracks.Count);
				foreach (ServerTracks.Entry e in tracks)
				{
					w.Write(e.track.name);
					w.Write(e.track.summary() + (e.builtIn ? "" : ", added by the server") + (e.track.about.Length > 0 ? ". " + e.track.about : ""));
				}
				w.Flush();
				CSCommon.sendResponse(client, w);
			}
		}

		/// <summary>Answers cmd_strikeMissions: short count, then each mission's name and spoken summary.</summary>
		public static void sendStrikeMissionList(TcpClient client)
		{
			List<ServerMissions.Entry> missions = ServerMissions.All();
			using (BinaryWriter w = new BinaryWriter(new MemoryStream()))
			{
				w.Write((short)missions.Count);
				foreach (ServerMissions.Entry e in missions)
				{
					w.Write(e.mission.name);
					w.Write(ServerMissions.Describe(e));
				}
				w.Flush();
				CSCommon.sendResponse(client, w);
			}
		}

		private const String markedMissionText = "This mission has must kill or don't kill targets, which your version of the game doesn't know. Update your game to use it.";

		private const String areasMissionText = "This mission has a goal area or a game over area, which your version of the game doesn't know. Update your game to use it.";
		private const String unitsMissionText = "This mission has bombers, trucks or an enemy carrier, which your game doesn't know. Update your game to fly it.";

		private static readonly String bigMissionText = "This mission has more than " + TDV.StrikeMissionSpec.OldMaxObjects
			+ " objects, which your version of the game can't fly. Update your game to use it.";

		/// <summary>
		/// Tells a player why the game they asked for wasn't created. Their game is already waiting to be put in it, so
		/// it's also told that the game is over, which takes them back to the hangar menu.
		/// </summary>
		private static void refuseNewGame(TcpClient client, String why)
		{
			CSCommon.sendData(client, CSCommon.buildCMDString(CSCommon.cmd_serverMessage, "Your game wasn't created. " + why));
			CSCommon.sendData(client, CSCommon.buildCMDString(CSCommon.cmd_gameEnded));
		}

		private static Game createNewGame(String tag, Game.GameType type)
		{
			return createNewGame(tag, type, config == null || config.RealisticFlight);
		}

		/// <param name="realisticFlight">True if everyone in this game flies by the realistic flight model.</param>
		private static Game createNewGame(String tag, Game.GameType type, bool realisticFlight, TDV.TrackFile raceTrack = null, int raceLaps = 0,
			TDV.StrikeMissionSpec strikeMission = null)
		{
			if (tag != null)
				output(LoggingLevels.debug, "creating game at request of " + tag);
			else
				output(LoggingLevels.debug, "Creating FFA.");
			String id = getID(gameList);
			Game g = new Game(id, type);
			g.realisticFlight = realisticFlight;
			// The host's missile guidance for classic flight; free-for-all keeps the original straight missiles.
			g.heatSeekingMissiles = tag != null && clientList[tag].knowsMissileGuidance && clientList[tag].wantsHeatSeeking;
			if (raceTrack != null)
				g.setRace(raceTrack, raceLaps);
			if (tag != null && clientList[tag].wantsSameJet) // "same jet for everyone": the host's jet
				g.forcedJet = clientList[tag].jetType;
			if (tag != null)
				clientList[tag].wantsSameJet = false;
			if (strikeMission != null)
				g.setStrike(strikeMission);
			g.gameFinished += gameFinishedEvent;
			gameList.Add(id, g);
			if (tag != null)
			{
				g.add(clientList[tag]);
				clientList.Remove(tag);
			}
			output(LoggingLevels.debug, "ok");
			return g;
		}

		/// <summary>
		/// Creates a free-for-all. There is always one with realistic flight and one with classic flight.
		/// </summary>
		private static void createFFA(bool realisticFlight)
		{
			createNewGame(null, Game.GameType.freeForAll, realisticFlight);
		}

		/// <summary>
		/// An event to notify the server that a game has finished and should be flushed.
		/// </summary>
		/// <param name="sender">The game instance to flush</param>
		private static void gameFinishedEvent(Game sender)
		{
			// Raised on the game's own thread; the game list belongs to the lobby thread.
			sender.gameFinished -= gameFinishedEvent;
			queueAction(() =>
			{
				gameList.Remove(sender.id);
				output(LoggingLevels.debug, "Game " + sender.id + " ended.");
				// The free-for-all must always exist, or nobody can join it until the server restarts.
				if (sender.type == Game.GameType.freeForAll && !crash)
				{
					output(LoggingLevels.error, "The free-for-all game ended unexpectedly; starting a new one.");
					createFFA(sender.realisticFlight);
				}
			});
		}

		/// <summary>
		/// Adds the client to the specified game.
		/// </summary>
		/// <param name="tag">The GUID of the client to add</param>
		/// <param name="id">The ID of the game to add to.</param>
		/// <returns>If the player could be added, returns the name of the game. else NULL.</returns>
		private static String joinGame(String tag, String id)
		{
			output(LoggingLevels.debug, "Joining game " + id + " using client " + tag);
			if (!gameList.ContainsKey(id))
			{
				output(LoggingLevels.error, "ERROR: id " + id + " doesn't exist.");
				CSCommon.sendData(clientList[tag].client, CSCommon.buildCMDString(CSCommon.cmd_serverMessage, "That game has ended."));
				CSCommon.sendResponse(clientList[tag].client, false);
				return null;
			}
			String name = gameList[id].ToString();
			if (!gameList[id].isOpen(tag, clientList[tag].entryMode) && !gameList[id].canJoinPartway(clientList[tag], out String whyNot))
			{
				if (whyNot != null)
					CSCommon.sendData(clientList[tag].client, CSCommon.buildCMDString(CSCommon.cmd_serverMessage, whyNot));
				else if (gameList[id].type != Game.GameType.freeForAll && gameList[id].hasStarted)
					CSCommon.sendData(clientList[tag].client, CSCommon.buildCMDString(CSCommon.cmd_serverMessage,
						"That game is under way, so you can only watch it as a spectator."));
				CSCommon.sendResponse(clientList[tag].client, false);
				return null;
			}
			if (gameList[id].hasStrikeAllies && !clientList[tag].knowsStrikeAllies)
			{
				CSCommon.sendData(clientList[tag].client, CSCommon.buildCMDString(CSCommon.cmd_serverMessage,
					"This mission has allies, which your version of the game doesn't know in online missions. Update your game to join it."));
				CSCommon.sendResponse(clientList[tag].client, false);
				return null;
			}
			if (gameList[id].hasBigStrike && !clientList[tag].knowsStrikeBig)
			{
				CSCommon.sendData(clientList[tag].client, CSCommon.buildCMDString(CSCommon.cmd_serverMessage, bigMissionText));
				CSCommon.sendResponse(clientList[tag].client, false);
				return null;
			}
			if (gameList[id].hasStrikeMarks && !clientList[tag].knowsStrikeMarks)
			{
				CSCommon.sendData(clientList[tag].client, CSCommon.buildCMDString(CSCommon.cmd_serverMessage, markedMissionText));
				CSCommon.sendResponse(clientList[tag].client, false);
				return null;
			}
			if (gameList[id].hasStrikeAreas && !clientList[tag].knowsStrikeAreas)
			{
				CSCommon.sendData(clientList[tag].client, CSCommon.buildCMDString(CSCommon.cmd_serverMessage, areasMissionText));
				CSCommon.sendResponse(clientList[tag].client, false);
				return null;
			}
			if (gameList[id].hasStrikeUnits && !clientList[tag].knowsStrikeUnits)
			{
				CSCommon.sendData(clientList[tag].client, CSCommon.buildCMDString(CSCommon.cmd_serverMessage, unitsMissionText));
				CSCommon.sendResponse(clientList[tag].client, false);
				return null;
			}
			TcpClient joining = clientList[tag].client;
			if (!gameList[id].add(clientList[tag], () => CSCommon.sendResponse(joining, true)))
			{
				// It ended this very moment, such as when its host backed out.
				CSCommon.sendData(joining, CSCommon.buildCMDString(CSCommon.cmd_serverMessage, "That game has just ended."));
				CSCommon.sendResponse(joining, false);
				return null;
			}
			clientList.Remove(tag);
			output(LoggingLevels.debug, "ok");
			return name;
		}

		/// <summary>
		/// Allows a pleyr to join the FFA game.
		/// </summary>
		/// <param name="tag">The GUID of the player to add to FFA</param>
		/// <param name="realisticFlight">True for the realistic flight free-for-all, false for the classic one.</param>
		/// <returns>True on success, false on failure</returns>
		private static bool joinFFA(String tag, bool realisticFlight)
		{
			foreach (Game g in gameList.Values)
			{
				if (g.type == Game.GameType.freeForAll && g.realisticFlight == realisticFlight)
				{
					if (!g.add(clientList[tag]))
						return false;
					clientList.Remove(tag);
					return true;
				}
			}
			return false;
		}

		/// <summary>
		/// Closes the specified client and removes the player from the server.
		/// </summary>
		/// <param name="tag">The GUID of the player to remove</param>
		private static void closeClientConnection(String tag)
		{
			Player p = getPlayerByID(tag);
			if (p == null)
				return;
			removeFromServer(tag);
		}

		/// <summary>
		/// Closes a connection, ignoring errors from one that is already broken or closed.
		/// </summary>
		public static void closeQuietly(TcpClient c)
		{
			if (c == null)
				return;
			PacketConnection connection = PacketConnection.For(c);
			if (connection != null)
			{
				connection.CloseAfterSending(); // Anything already queued, like a kick message, still goes out.
				return;
			}
			try
			{
				c.Close();
			}
			catch (Exception)
			{
			}
		}

		public static void outputChat(String text)
		{
			if ((logLevel & LoggingLevels.chat) == LoggingLevels.chat)
			{
				Console.WriteLine(DateTime.Now.ToString("MMMM/d/yyyy", CultureInfo.InvariantCulture) + ": " + text + " [chat]");
				lock (chatFileLocker)
				{
					if (theChatFile != null)
					{
						theChatFile.WriteLine(DateTime.Now.ToString("MMMM/d/yyyy", CultureInfo.InvariantCulture));
						theChatFile.WriteLine(text);
						theChatFile.WriteLine();
						theChatFile.Flush();
					}
				}
			}
		}

		public static void output(LoggingLevels l, String text)
		{
			if ((logLevel & l) == l)
			{
				String outputString = text + ((l != LoggingLevels.indiscriminate) ? (" [" + l.ToString() + "]") : "");
				System.Console.WriteLine(outputString);
				lock (fileLock)
				{
					if (theFile != null)
					{
						theFile.Write(outputString + Environment.NewLine);
						theFile.Flush();
					}
				}
			}
		}


		/// <summary>
		/// Sends the message to all clients except the one specified.
		/// </summary>
		/// <param name="message">The message to send</param>
		/// <param name="exclude">The TcpClient to exclude in the message sending.</param>
		private static void sendMessage(String message, TcpClient exclude)
		{
			output(LoggingLevels.messages, message);
			output(LoggingLevels.debug, "Sending message: " + message);
			MemoryStream sendStream = CSCommon.buildCMDString(CSCommon.cmd_serverMessage, message);
			propogate(sendStream, exclude);
			output(LoggingLevels.debug, "Success");
		}

		/// <summary>
		/// Sends the message to all clients.
		/// </summary>
		/// <param name="message">The message to send.</param>
		private static void sendMessage(String message)
		{
			sendMessage(message, null);
		}

		/// <summary>
		/// Gets a random character String.
		/// </summary>
		/// <param name="d">The collection to check against to make sure this ID doesn't exist</param>
		/// <returns>An unused ID</returns>
		private static String getID(IDictionary d)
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
				validID = !d.Contains(theID);
			} //while
			return theID;
		}

		/// <summary>Everyone logged on, in the lobby or in a game. Safe from any thread.</summary>
		public static List<Player> onlinePlayers()
		{
			return online.Values.ToList();
		}

		public static Player findOnline(String tag)
		{
			Player p;
			return tag != null && online.TryGetValue(tag, out p) ? p : null;
		}

		/// <summary>The player who is on with this call sign, or whose call sign it was before they changed it.</summary>
		public static Player findOnlineByName(String name)
		{
			Player found = online.Values.FirstOrDefault(p => String.Equals(p.name, name, StringComparison.OrdinalIgnoreCase));
			if (found != null || String.IsNullOrWhiteSpace(name))
				return found;
			PlayerRecord account = Accounts.Find(name);
			return account == null ? null : online.Values.FirstOrDefault(p => p.record == account);
		}

		/// <summary>
		/// Changes a player's call sign, keeping their account, and tells the hangar. Only from the hangar: chat rooms
		/// and games have given everyone in them the old one. Call from the thread that owns the player.
		/// </summary>
		/// <returns>True if it changed; message says what happened either way.</returns>
		public static bool changeCallSign(Player p, String wanted, out String message)
		{
			if (p.location != null || p.chatID != null || p.beingKicked)
			{
				message = "You can only change your call sign in the hangar.";
				return false;
			}
			// A timed or kill target death match keeps score by call sign.
			Game back = p.respawnGame;
			if (back != null && gameList.ContainsKey(back.id))
			{
				message = "The match you were shot down in is still going. Change your call sign when it's over.";
				return false;
			}
			wanted = (wanted ?? "").Trim();
			Player other = findOnlineByName(wanted);
			if (other != null && other != p && String.Equals(other.name, wanted, StringComparison.OrdinalIgnoreCase))
			{
				message = "Someone called " + wanted + " is on this server. Please pick another call sign.";
				return false;
			}
			String old = p.name;
			if (!Accounts.ChangeCallSign(p.record, wanted, out message))
				return false;
			p.name = wanted;
			sendPlayerId(p);
			Limits.PasswordAccepted(wanted, p.ip); // As for the old call sign, someone else's wrong passwords don't lock them out here.
			output(LoggingLevels.info, old + " changed their call sign to " + wanted + ".");
			sendMessage(old + " is now called " + wanted + ".", p.client);
			return true;
		}

		/// <summary>The most muted accounts, and the most muted call signs, that are looked up for one player.</summary>
		private const int maxMutesLookedUp = 500;

		/// <summary>
		/// Answers cmd_playerIds, and from then on keeps the player's game told (see sendPlayerId). Safe from any thread.
		/// </summary>
		/// <param name="mutedIds">Account ids the player has muted.</param>
		/// <param name="mutedNames">Call signs the player has muted.</param>
		public static void sendPlayerIds(Player p, List<String> mutedIds, List<String> mutedNames)
		{
			if (p.knowsPlayerIds)
				return; // Games ask once.
			p.knowsPlayerIds = true; // Before the list is made, so nobody logging on meanwhile is missed.
			List<String> pairs = new List<String>();
			foreach (String id in Accounts.KnownIds(mutedIds.Take(maxMutesLookedUp)))
			{
				pairs.Add(id);
				pairs.Add("");
			}
			foreach (String name in mutedNames.Take(maxMutesLookedUp))
			{
				PlayerRecord account = Accounts.Find(name);
				if (account != null)
				{
					pairs.Add(account.Id);
					pairs.Add(name); // Not the call sign they have now: the player only learns that when they're on.
				}
			}
			foreach (Player other in onlinePlayers())
			{
				if (other.record?.Id != null)
				{
					pairs.Add(other.record.Id);
					pairs.Add(other.name);
				}
			}
			using (BinaryWriter w = new BinaryWriter(new MemoryStream()))
			{
				w.Write((short)(pairs.Count / 2));
				foreach (String s in pairs)
					w.Write(s);
				w.Flush();
				CSCommon.sendData(p.client, CSCommon.buildCMDString(CSCommon.cmd_playerIds, (MemoryStream)w.BaseStream));
			}
		}

		/// <summary>Tells the games that want to know which account a player is on, after they log on or change their call sign.</summary>
		private static void sendPlayerId(Player p)
		{
			foreach (Player to in onlinePlayers())
				if (to != p && to.knowsPlayerIds)
					CSCommon.sendData(to.client, CSCommon.buildCMDString(CSCommon.cmd_playerIds, (short)1, p.record?.Id ?? "", p.name));
		}

		/// <summary>
		/// Called when a player leaves the server for good, from the lobby or a game. Safe from any thread.
		/// </summary>
		public static void playerLeft(Player p)
		{
			if (p == null)
				return;
			Player removed;
			if (online.TryRemove(p.tag, out removed) && removed.record != null)
			{
				lock (removed)
				{
					DateTime now = DateTime.UtcNow;
					Accounts.AddPlayTime(removed.record, (long)(now - removed.playTimeCountedTo).TotalSeconds);
					removed.playTimeCountedTo = now;
				}
			}
		}

		/// <summary>
		/// Every 30 seconds (and at shutdown): adds play time, forgets players whose connection is gone, and saves
		/// stats. Lobby thread only.
		/// </summary>
		private static void statsTick(bool force)
		{
			DateTime now = DateTime.UtcNow;
			if (!force && (now - lastStatsTick).TotalSeconds < 30)
				return;
			lastStatsTick = now;
			foreach (Player p in online.Values.ToList())
			{
				bool gone;
				try
				{
					gone = p.client == null || p.client.Client == null || !p.client.Connected;
				}
				catch (ObjectDisposedException)
				{
					gone = true;
				}
				if (gone || force)
				{
					playerLeft(p);
					continue;
				}
				lock (p)
				{
					long seconds = (long)(now - p.playTimeCountedTo).TotalSeconds;
					if (seconds > 0 && p.record != null)
					{
						Accounts.AddPlayTime(p.record, seconds);
						p.playTimeCountedTo = p.playTimeCountedTo.AddSeconds(seconds);
					}
				}
			}
			Accounts.Save();
		}

		/// <summary>Sends an announcement to everyone, in the lobby, chat rooms and games. Safe from any thread.</summary>
		public static void announce(String message)
		{
			output(LoggingLevels.info, message);
			queueAction(() => sendCriticalMessage(message));
		}

		/// <summary>The current message of the day, or an empty string if there is none.</summary>
		public static String messageOfTheDay { get { return dayMsg ?? ""; } }

		public static void setMessageOfTheDayFromAdmin(String message, String admin)
		{
			Action change = () =>
			{
				setMessage(message);
				saveSettings();
				output(LoggingLevels.info, admin + (message.Length == 0 ? " removed the message of the day." : " set the message of the day."));
			};
			// Done straight away under the lobby lock, so asking for it right after shows the new message.
			// If the lobby is busy for a long time, leave it for the lobby thread instead.
			if (!withLobby(() => { change(); return true; }, false))
				queueAction(change);
		}

		/// <summary>
		/// Starts (or with minutes = 0 cancels) a restart with a spoken countdown. The server exits with
		/// RestartExitCode, so systemd starts it again. Safe from any thread.
		/// </summary>
		/// <returns>A message for the admin.</returns>
		public static String requestRestart(int minutes, String admin)
		{
			if (minutes <= 0)
			{
				if (!rebooting)
					return "No restart was planned.";
				queueAction(() =>
				{
					rebooting = false;
					elapsedRebootTime = -1;
					sendCriticalMessage("The server restart is cancelled.");
				});
				output(LoggingLevels.info, admin + " cancelled the restart.");
				return "Restart cancelled.";
			}
			if (rebooting)
				return "A restart or shutdown is already counting down. Cancel it first to change the time.";
			minutes = Math.Min(minutes, 60);
			queueAction(() =>
			{
				rebootMinutes = minutes;
				exitCode = RestartExitCode;
				totalRebootTime = DateTime.Now;
				elapsedRebootTime = -1;
				rebooting = true;
				sendCriticalMessage(admin + " is restarting the server. It will be back a few seconds after the countdown ends.");
			});
			output(LoggingLevels.info, admin + " asked for a restart in " + minutes + " minutes.");
			return "The server will restart in " + Accounts.plural(minutes, "minute") + ".";
		}

		/// <summary>
		/// Sends a private message to someone anywhere on the server: in the lobby, a chat room or a game.
		/// Called from the sender's own thread (lobby or game); sending to another player's connection is safe from
		/// any thread, as it only queues the packet. The sender hears why if it can't be delivered.
		/// </summary>
		/// <param name="sender">Who sent it.</param>
		/// <param name="targetTag">The recipient's server tag, or empty.</param>
		/// <param name="targetName">The recipient's call sign, or null; used when the tag isn't found, for example
		/// after they logged on again.</param>
		/// <param name="text">The message.</param>
		public static void deliverPrivateMessage(Player sender, String targetTag, String targetName, String text)
		{
			text = Limits.Clean(text);
			if (sender == null || String.IsNullOrWhiteSpace(text))
				return;
			if (!Limits.AllowMessage(sender))
			{
				tooManyMessages(sender);
				return;
			}
			Player to = findOnline(targetTag);
			if (to == null && !String.IsNullOrWhiteSpace(targetName))
				to = findOnlineByName(targetName.Trim());
			String problem = null;
			if (to == null)
			{
				String who = String.IsNullOrWhiteSpace(targetName) ? "That player" : Limits.Clean(targetName.Trim());
				problem = who + " isn't on the server any more, so your message wasn't sent.";
			}
			else if (to == sender)
				problem = "You can't send a private message to yourself.";
			else if (!CSCommon.sendData(to.client, CSCommon.buildCMDString(CSCommon.cmd_chat, (byte)MessageType.privateMessage, sender.name + " (private): " + text)))
				problem = to.name + " has just lost their connection, so your message wasn't sent.";
			if (problem != null)
				CSCommon.sendData(sender.client, CSCommon.buildCMDString(CSCommon.cmd_chat, (byte)MessageType.critical, problem));
		}

		/// <summary>Everyone on the server, by call sign, for player lists.</summary>
		private static List<Player> everyoneByName()
		{
			List<Player> all = onlinePlayers();
			all.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.name, b.name));
			return all;
		}

		/// <summary>
		/// Answers cmd_whois (games before the messaging update): everyone on the server, so their W key can message
		/// anyone too. Call sign with (GM) for admins, as those games expect.
		/// </summary>
		public static void sendWhoIs(TcpClient client)
		{
			List<Player> all = everyoneByName();
			using (BinaryWriter w = new BinaryWriter(new MemoryStream()))
			{
				w.Write((short)all.Count);
				foreach (Player p in all)
				{
					w.Write(p.tag);
					w.Write(p.name + (p.admin ? " (GM)" : ""));
				}
				CSCommon.sendResponse(client, w);
			}
		}

		/// <summary>Answers cmd_listPlayers: everyone on the server, with whether they're an admin and where they are.</summary>
		public static void sendPlayerList(TcpClient client)
		{
			List<Player> all = everyoneByName();
			using (BinaryWriter w = new BinaryWriter(new MemoryStream()))
			{
				w.Write((short)all.Count);
				foreach (Player p in all)
				{
					w.Write(p.tag);
					w.Write(p.name);
					w.Write(p.admin);
					w.Write(p.whereabouts);
				}
				CSCommon.sendResponse(client, w);
			}
		}

		/// <summary>
		/// Passes a player's voice on to the people in the lobby who would see their text chat:
		/// everyone in the same chat room, or everyone in the lobby outside chat rooms.
		/// </summary>
		private static void sendVoice(String sender, VoicePacket voice)
		{
			Player p = getPlayerByID(sender);
			if (p == null)
				return;
			if (p.chatID == null || !chatRooms.TryGetValue(p.chatID, out ChatRoom room))
			{
				foreach (Player listener in clientList.Values)
					if (listener != p && listener.chatID == null)
						VoiceRelay.SendTo(listener, p.name, voice); // The call sign, so listeners can say who is talking.
				return;
			}
			foreach (String id in room.getIds())
			{
				if (sender.Equals(id))
					continue;
				Player member = getPlayerByID(id);
				if (member != null)
					VoiceRelay.SendTo(member, p.name, voice);
			}
		}

		/// <summary>
		/// Passes on the voice a lobby player sent over UDP since the last pass.
		/// </summary>
		private static void relayQueuedVoice(Player p)
		{
			while (p.voiceIn.TryDequeue(out VoicePacket voice))
				sendVoice(p.tag, voice);
		}

		/// <summary>
		/// Sends a chat message to everyone in the room to which the player belongs.
		/// </summary>
		/// <param name="sender">The tag of the sender. If this message is from the server, this parameter should contain the id of the chat room to which to send the message</param>
		/// <param name="message">The message to send</param>
		/// <param name="type">The message type</param>
		/// <param name="fromServer">True if the message is generated by the server (with no name prefix), and false otherwise</param>
		private static void sendChatMessage(String sender, String message, MessageType type, bool fromServer)
		{
			ChatRoom room = null;
			String chatId = null;
			Player p = null;
			if (fromServer)
				chatId = sender;
			else
			{
				p = getPlayerByID(sender);
				chatId = p.chatID;
			}
			if (!fromServer)
				message = p.name + ": " + message;

			if (chatId == null)
				propogate(CSCommon.buildCMDString(CSCommon.cmd_chat, (byte)type, message), (p == null) ? null : p.client);
			else
			{
				if (!chatRooms.TryGetValue(chatId, out room))
				{
					if (p != null)
						CSCommon.sendData(p.client, CSCommon.buildCMDString(CSCommon.cmd_leaveChatRoom));
					return;
				} //if the chat room no longer exists.
				foreach (String id in room.getIds())
				{
					if (!fromServer && sender.Equals(id))
						continue; //so sender doesn't get their own message
					Player member = getPlayerByID(id);
					if (member == null)
						continue; // In a game, so not in the lobby to hear room chat.
					CSCommon.sendData(member.client, CSCommon.buildCMDString(CSCommon.cmd_chat, (byte)type, message));
				}
			}
			String writeMsg = "";
			if (p != null)
				writeMsg = p.name + Environment.NewLine + p.tag;
			if (!String.IsNullOrEmpty(writeMsg))
				writeMsg += Environment.NewLine;
			if (room == null)
				writeMsg += "Lobby";
			else
				writeMsg += room.friendlyName;
			writeMsg += Environment.NewLine + message;
			outputChat(writeMsg);
		}

		/// <summary>
		/// Gets the player belonging to the specified server tag. This method uses TryGetValue as a fail-safe.
		/// </summary>
		/// <param name="tag">The server tag.</param>
		/// <returns>The player object associated with the tag, or null if not found.</returns>
		private static Player getPlayerByID(String tag)
		{
			Player p = null;
			clientList.TryGetValue(tag, out p);
			return p;
		}

		private static void createChatRoom(String friendlyName, String tag1, String tag2, String password)
		{
			String id = getID(chatRooms);
			chatRooms.Add(id, new ChatRoom(id, friendlyName, tag1, tag2, password));
			String shownName = (tag2 != null || String.IsNullOrEmpty(friendlyName)) ? "" : friendlyName; // "" = a private chat
			if (tag2 != null)
			{
				clientList[tag2].chatID = id;
				clientList[tag2].roomName = shownName;
			}
			if (tag1 != null)
			{
				clientList[tag1].chatID = id;
				clientList[tag1].roomName = shownName;
				sendChatMessage(id, "Room created", MessageType.enterRoom, true);
			}
		}

		/// <summary>
		/// Creates a room with nobody in it that stays when everyone leaves.
		/// </summary>
		private static ChatRoom createPermanentRoom(String friendlyName, String password)
		{
			String id = getID(chatRooms);
			ChatRoom room = new ChatRoom(id, friendlyName, null, null, password) { permanent = true };
			chatRooms.Add(id, room);
			return room;
		}

		/// <summary>
		/// Runs work that touches the lobby (such as the chat rooms) from another thread, such as the server window
		/// or a game, by taking the lobby's lock. Gives up after a few seconds rather than risk waiting forever.
		/// </summary>
		/// <returns>The work's answer, or a "busy" message if the lobby couldn't be reached.</returns>
		public static T withLobby<T>(Func<T> work, T busy)
		{
			if (!Monitor.TryEnter(lockObject, 5000))
				return busy;
			try
			{
				return work();
			}
			finally
			{
				Monitor.Exit(lockObject);
			}
		}

		private static String describeRoom(ChatRoom room)
		{
			int people = room.getIds().Count;
			return room.friendlyName
				+ (room.permanent ? ", permanent" : ", made by a player")
				+ (room.type == RoomTypes.password ? ", password protected" : "")
				+ ", " + (people == 0 ? "empty" : people == 1 ? "1 person" : people + " people");
		}

		/// <summary>The chat rooms people can see, as (id, description) by name. Hold the lobby lock (see withLobby).</summary>
		public static List<KeyValuePair<String, String>> listRooms()
		{
			return chatRooms.Values.Where(r => r.type != RoomTypes.closed && !String.IsNullOrEmpty(r.friendlyName))
				.OrderBy(r => r.friendlyName, StringComparer.OrdinalIgnoreCase)
				.ThenBy(r => r.id, StringComparer.Ordinal)
				.Select(r => new KeyValuePair<String, String>(r.id, describeRoom(r)))
				.ToList();
		}

		/// <summary>
		/// Adds a permanent room and saves it. Hold the lobby lock (see withLobby).
		/// </summary>
		/// <returns>What to tell the admin.</returns>
		public static String addPermanentRoom(String name, String password, String by, out bool added)
		{
			added = false;
			name = Limits.Clean(name ?? "").Trim();
			if (name.Length == 0)
				return "Type a name for the room.";
			if (name.Length > 60)
				return "That name is too long. Use 60 letters or fewer.";
			if (password != null && password.Length == 0)
				password = null;
			String refusal = SavedRooms.Add(name, password);
			if (refusal != null)
				return refusal;
			createPermanentRoom(name, password);
			added = true;
			output(LoggingLevels.info, by + " added the permanent chat room " + name + (password != null ? " (password protected)." : "."));
			return "The room " + name + " is added" + (password != null ? " with a password" : "") + ". It stays after restarts.";
		}

		/// <summary>
		/// Removes a chat room (permanent or made by a player). Anyone in it goes back to the lobby and is told why.
		/// Hold the lobby lock (see withLobby).
		/// </summary>
		/// <returns>What to tell the admin.</returns>
		public static String removeRoom(String id, String by, out bool removed)
		{
			removed = false;
			ChatRoom room;
			if (id == null || !chatRooms.TryGetValue(id, out room) || room.type == RoomTypes.closed)
				return "That room has already gone.";
			chatRooms.Remove(id);
			if (room.permanent)
				SavedRooms.Remove(room.friendlyName);
			String note = "The chat room " + room.friendlyName + " was closed by " + by + ". You're back in the lobby.";
			int moved = 0;
			foreach (Player p in onlinePlayers())
			{
				if (p.chatID != id)
					continue;
				p.chatID = null;
				p.roomName = null;
				moved++;
				if (clientList.ContainsKey(p.tag))
				{
					// In the lobby: say why, then close the chat room on their screen.
					CSCommon.sendData(p.client, CSCommon.buildCMDString(CSCommon.cmd_serverMessage, note));
					CSCommon.sendData(p.client, CSCommon.buildCMDString(CSCommon.cmd_leaveChatRoom));
				}
			}
			removed = true;
			output(LoggingLevels.info, by + " removed the chat room " + room.friendlyName + (moved > 0 ? " and sent " + moved + " back to the lobby." : "."));
			return "The room " + room.friendlyName + " is removed" + (moved == 1 ? ", and the person in it is back in the lobby."
				: moved > 1 ? ", and the " + moved + " people in it are back in the lobby." : ".");
		}

		/// <summary>
		/// </summary>
		/// <param name="tag1">The person who created the room</param>
		/// <param name="tag2">The other participant in a two-way closed chat</param>
		private static void createChatRoom(String tag1, String tag2)
		{
			createChatRoom(null, tag1, tag2, null);
		}

		///<summary>
		///Creates a chat room with the friendly name, host (null for no host), and password (null for no password).
		///</summary>
		/// <param name="password">The password, or null for open</param>
		private static void createChatRoom(String friendlyName, String tag, String password)
		{
			createChatRoom(friendlyName, tag, null, password);
		}

		/// <summary>
		/// Joins a chat room.
		/// </summary>
		/// <param name="tag">The GUID of the player to join</param>
		/// <param name="id">The id of the room to join</param>
		/// <param name="password">Any password, null for no password. If the chatroom requires no password this parameter will be ignored</param>
		/// <returns>True if the join was successful, false otherwise</returns>
		private static bool joinChatRoom(String tag, String id, String password)
		{
			ChatRoom room = null;
			if (!chatRooms.TryGetValue(id, out room))
				return false;
			if (room.password != null && !String.Equals(password, room.password))
				return false;
			sendChatMessage(id, clientList[tag].name + " has joined the room!", MessageType.enterRoom, true);
			sendToRoom(id, CSCommon.buildCMDString(CSCommon.cmd_addMember, tag, clientList[tag].name));
			room.add(tag);
			clientList[tag].chatID = id;
			clientList[tag].roomName = room.type == RoomTypes.closed || String.IsNullOrEmpty(room.friendlyName) ? "" : room.friendlyName;
			return true;
		}

		/// <summary>
		/// Causes player to exit room.
		/// </summary>
		/// <param name="tag">The tag of the player wanting to leave</param>
		/// <param name="playerAlive">True if the player is still on the server, false otherwise</param>
		private static void leaveRoom(String tag, bool playerAlive)
		{
			ChatRoom room = null;
			Player p = getPlayerByID(tag);
			if (p == null)
				return;
			if (p.chatID == null)
				return; //protect against potential multiple presses of "leave" button
			if (!chatRooms.TryGetValue(p.chatID, out room))
				return;
			String id = room.id;
			if (room.remove(tag)) //return true if this is the last member to be removed.
				chatRooms.Remove(room.id);
			if (playerAlive)
				CSCommon.sendData(p.client, CSCommon.buildCMDString(CSCommon.cmd_leaveChatRoom));
			p.chatID = null;
			p.roomName = null;
			sendChatMessage(id, p.name + " has left the room!", MessageType.leaveRoom, true);
			sendToRoom(id, CSCommon.buildCMDString(CSCommon.cmd_removeMember, tag));
		}

		/// <summary>
		/// Sends the data to the specified room.
		/// </summary>
		/// <param name="id">The id of the room</param>
		/// <param name="data">The MemoryStream containing the data</param>
		private static void sendToRoom(String id, MemoryStream data)
		{
			ChatRoom c;
			Player p;
			if (chatRooms.TryGetValue(id, out c))
			{
				foreach (String s in c.getIds())
				{
					if ((p = getPlayerByID(s)) != null)
						CSCommon.sendData(p.client, data);
				}
			}
			data.Close();
		}

		/// <summary>
		/// Determines if the given chat room is password protected.
		/// </summary>
		/// <param name="id">The id to check</param>
		/// <returns>True if protected, false otherwise</returns>
		private static bool isPassworded(String id)
		{
			ChatRoom room = null;
			if (!chatRooms.TryGetValue(id, out room))
				return false;
			return room.type == RoomTypes.password;
		}

		private static void cleanUp()
		{
			try
			{
				output(LoggingLevels.debug, "Cleaning up...");
				VoiceRelay.Stop();
				foreach (Game g in gameList.Values.ToList())
					g.setForceGameEnd((rebooting) ? null : "there was a problem with the server.");
				DateTime deadline = DateTime.Now.AddSeconds(15);
				while (gameList.Count != 0 && DateTime.Now < deadline)
				{
					lock (lockObject)
						runPendingActions(); // Games report that they ended through the queue.
					Thread.Sleep(10);
				}
				if (gameList.Count != 0)
					output(LoggingLevels.error, gameList.Count + " game(s) did not end within 15 seconds.");
				output(LoggingLevels.debug, "All games ended.");
				for (int i = 0; i < connections.Length; i++)
					connections[i].Stop();
				output(LoggingLevels.debug, "Connections closed.");

				statsTick(true);
				output(LoggingLevels.debug, "Cleaned up, ending server process.");
			}
			catch (Exception e)
			{
				output(LoggingLevels.error, e.Message + e.StackTrace);
			}
		}

		private static bool prepareForReboot()
		{
			if (rebooting)
			{
				if (elapsedRebootTime == -1)
				{
					elapsedRebootTime = 0;
					return false;
				}
				DateTime d = DateTime.Now;
				int current = (int)d.Subtract(totalRebootTime).TotalMinutes;
				if (current < rebootMinutes && current != elapsedRebootTime)
				{
					int remainder = rebootMinutes - current;
					sendCriticalMessage("Server " + (exitCode == RestartExitCode ? "restarting" : "shutting down") + " in " + remainder + ((remainder > 1) ? " minutes." : " minute."));
					elapsedRebootTime = current;
				}
				return current >= rebootMinutes;
			}
			return false;
		}

		/// <summary>
		/// Sends the critical server message to everyone.
		/// </summary>
		/// <param name="message">The message to send</param>
		private static void sendCriticalMessage(String message)
		{
			output(LoggingLevels.messages, message);
			sendChatMessage(null, message, MessageType.critical, true);
			foreach (ChatRoom room in chatRooms.Values)
				sendChatMessage(room.id, message, MessageType.critical, true);
			foreach (Game g in gameList.Values)
				g.queueCriticalMessage(message);
		}

		public static void createLogs()
		{
			if (!logToFile)
				return;
			String day = currentDay.ToString("MMMM-d-yyyy", CultureInfo.InvariantCulture);
			lock (fileLock)
			{
				if (theFile != null)
				{
					theFile.Flush();
					theFile.Close();
				}
				theFile = new StreamWriter(Path.Combine(dataDir, "log" + day + ".log"), true);
			}
			lock (chatFileLocker)
			{
				if (theChatFile != null)
				{
					theChatFile.Flush();
					theChatFile.Close();
				}
				theChatFile = new StreamWriter(Path.Combine(dataDir, "chat" + day + ".log"), true);
			}
			output(LoggingLevels.info, "New log created on " + DateTime.Now.ToString("MMMM/d/yyyy", CultureInfo.InvariantCulture));
		}

		private static void nextDay()
		{
			createLogs();
		}

		private static void setMessage(String msg)
		{
			dayMsg = msg;
			output(LoggingLevels.info, "Message of the day now set to " + dayMsg);
		}

		private static void sendMessageOfTheDay(String tag)
		{
			if (!dayMsg.Equals(""))
				CSCommon.sendData(clientList[tag].client, CSCommon.buildCMDString(CSCommon.cmd_chat, (byte)MessageType.normal, "[Message of the day]: " + dayMsg));
		}

		private static void clearDayMsg()
		{
			dayMsg = "";
		}

		/// <summary>
		/// Answers a login: the flags, the server tag (if assigned), the message of the day (or, for a refused login,
		/// the reason), an account note when accountNote is set, and the voice token when voiceChat is set.
		/// A refused login is closed after the answer has been sent.
		/// </summary>
		/// <param name="voiceToken">With the voiceChat flag: the player's secret for voice chat over UDP, sent after the account note.</param>
		/// <param name="callSign">The call sign the player is logged on with, which isn't what they typed if they've changed it.</param>
		private static void sendConnectResponse(TcpClient c, LoginMessages l, String serverTag, String messageOfTheDay, String accountNote = "", ulong voiceToken = 0, String callSign = "")
		{
			if ((l & LoginMessages.unauthorized) == LoginMessages.unauthorized)
			{
				c.Close();
				return;
			}
			bool refused = (l & (LoginMessages.wrongCredentials | LoginMessages.badVersion | LoginMessages.loginRefused)) != 0;
			using (BinaryWriter writer = new BinaryWriter(new MemoryStream()))
			{
				writer.Write((int)l);
				if ((l & LoginMessages.serverAssignedTag) == LoginMessages.serverAssignedTag)
					writer.Write(serverTag);
				writer.Write(messageOfTheDay ?? ""); // Could be empty string
				if ((l & LoginMessages.accountNote) == LoginMessages.accountNote)
					writer.Write(accountNote ?? "");
				if ((l & LoginMessages.voiceChat) == LoginMessages.voiceChat)
					writer.Write(voiceToken);
				// Last, so older games that don't know about these simply don't read them. New ones go at the end.
				if ((l & LoginMessages.serverName) == LoginMessages.serverName)
				{
					writer.Write(config.ServerName);
					writer.Write((int)(MoreFeatures.changeCallSign | MoreFeatures.playerIds | MoreFeatures.strikeRespawnTime | MoreFeatures.strikeJets | MoreFeatures.strikeSkill | MoreFeatures.strikeChoppers | MoreFeatures.strikeRanks | MoreFeatures.strikeAllies | MoreFeatures.strikeBig | MoreFeatures.strikePartway | MoreFeatures.strikeMarks | MoreFeatures.strikeAreas | MoreFeatures.strikeUnits));
					writer.Write(callSign);
				}
				writer.Flush();
				MemoryStream body = (MemoryStream)writer.BaseStream;
				// Written synchronously (not with sendData's BeginWrite) so a refused player hears why before we close.
				CSCommon.sendData(c, body);
			} //using
			if (refused)
				closeQuietly(c); // After the answer has gone, so the player hears why.
		}

		private static void inputHandler()
		{
			String input = "";
			while (!input.Equals("exit") && !input.Equals("shutdown"))
			{
				System.Console.WriteLine("Type a command, or help to list them.");
				String line = System.Console.ReadLine();
				if (line == null)
				{
					output(LoggingLevels.indiscriminate, "Console input closed; admin commands disabled. Send SIGTERM or SIGINT to stop.");
					return;
				}
				input = line.Trim().ToLower();
				if (input.Length == 0)
					continue;
				List<String> answer;
				try
				{
					answer = ConsoleCommands.Run(line);
				}
				catch (Exception e)
				{
					answer = new List<String> { "That command failed: " + e.Message };
				}
				if (answer != null)
				{
					foreach (String text in answer)
						System.Console.WriteLine(text);
					continue;
				}
				switch (input)
				{
					case "shutdown":
						totalRebootTime = DateTime.Now;
						rebootMinutes = 5;
						exitCode = 0;
						rebooting = true;
						lock (lockObject)
							sendCriticalMessage("Admins have issued a shutdown on the server. The server will go offline in five minutes.");
						break;
					case "exit":
						crash = true;
						break;
					case "options":
						int resp = menu("Select an option:", "Set server timeout");
						switch (resp)
						{
							case 1:
								System.Console.WriteLine("Enter the timeout in seconds. Press ENTER for " + CSCommon.secondsTimeout + " seconds.");
								String sec = System.Console.ReadLine();
								int seconds;
								if (sec == null || sec.Trim().Equals(""))
									break;
								if (!Int32.TryParse(sec.Trim(), out seconds) || seconds <= 0)
								{
									System.Console.WriteLine("Invalid number of seconds.");
									break;
								}
								CSCommon.initialize(seconds);
								break;
						}
						saveSettings();
						break;
					default:
						System.Console.WriteLine("Unknown command " + line.Trim() + ". Type help to list commands.");
						continue;
				}
				System.Console.WriteLine("Ok");
			}
		}

		private static int menu(String prompt, params String[] options)
		{
			while (!crash)
			{
				System.Console.WriteLine(prompt);
				int i = 0;
				foreach (String option in options)
					System.Console.WriteLine((++i) + ": " + option);
				String line = System.Console.ReadLine();
				if (line == null)
					return 0;
				int resp;
				if (!Int32.TryParse(line.Trim(), out resp))
				{
					System.Console.WriteLine("Invalid choice.");
					continue;
				}
				if (resp == 0)
					return 0;
				if (resp < 0 || resp > options.Length)
				{
					System.Console.WriteLine("Invalid choice.");
					continue;
				}
				return resp;
			}
			return 0;
		}

		private static String settingsPath
		{
			get { return Path.Combine(dataDir, "settings"); }
		}

		private static void saveSettings()
		{
			try
			{
				using (MemoryStream m = new MemoryStream())
				using (BinaryWriter s = new BinaryWriter(m))
				{
					s.Write(dayMsg ?? "");
					s.Write(CSCommon.secondsTimeout);
					s.Flush();
					// Written to a temporary file and moved into place, so a crash or a server stopped mid-save
					// can't leave a cut-off settings file behind.
					Accounts.writeAtomically(settingsPath, m.ToArray());
				}
			}
			catch (Exception e)
			{
				output(LoggingLevels.error, "Could not save settings to " + settingsPath + ": " + e.Message);
			}
		}

		private static void loadSettings()
		{
			String path = settingsPath;
			if (!File.Exists(path) && File.Exists(path + ".bak"))
				path += ".bak";
			if (!File.Exists(path))
				return;
			String message = null;
			int? timeout = null;
			try
			{
				using (BinaryReader s = new BinaryReader(new FileStream(path, FileMode.Open, FileAccess.Read)))
				{
					// Read as much as is there: a file cut short (for example by a crash while saving, before saves
					// were made safe) keeps the message of the day if it got that far.
					if (s.BaseStream.Length > 0)
						message = s.ReadString();
					if (s.BaseStream.Length - s.BaseStream.Position >= 4)
						timeout = s.ReadInt32();
				}
			}
			catch (Exception e) when (e is EndOfStreamException || e is IOException || e is FormatException)
			{
				message = null;
			}
			if (message != null)
				setMessage(message);
			if (timeout.HasValue && timeout.Value > 0)
				CSCommon.initialize(timeout.Value);
			if (message == null || !timeout.HasValue)
			{
				output(LoggingLevels.indiscriminate, "The settings file " + settingsPath + " was incomplete, so "
					+ (message == null ? "there is no message of the day and " : "the message of the day was kept and ")
					+ "the connection timeout is " + CSCommon.secondsTimeout + " seconds. It has been saved again in full.");
				saveSettings();
			}
		}

	}    //class
} //namespace
