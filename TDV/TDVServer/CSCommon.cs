/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Changes (Dec 30 2026, co-op allies): cmd_strikeSquad, allies in co-op strikes.
*/
#define SERVER
#define DEBUG
using System;
using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Runtime.CompilerServices;
#if SERVER
namespace TDVServer
#else
namespace TDV
#endif
{
	public static class CSCommon
	{
		public enum DataType
		{
			objectUpdate,
			weaponUpdate,
			command,
			none
		}
		public enum AddOns
		{
			extraCruiseMissiles = 1,
			extraFuel,
			flyingCruiseMissile,
			missileInterceptor
		}

		public const byte cmd_none = 0,
		 cmd_distributeServerTag = 1,
		 cmd_startGame = 2,
		 cmd_closeGame = 3,
		 cmd_requestCreate = 4,
		 cmd_createGame = 5,
		 cmd_joinGame = 6,
		 cmd_chat = 7,
		 cmd_serverMessage = 8,
		 cmd_joinFreeForAll = 9,
		 cmd_disconnectMe = 10,
				  cmd_forceDisconnect = 11,
				  cmd_requestGameList = 12,
				  cmd_deleteFromGame = 13,
				  cmd_position = 14,
				  cmd_whois = 15,
				  cmd_gameEnded = 16,
				  cmd_updatePoints = 17,
				  cmd_victory = 18,
				  cmd_requestStartGame = 19,
				  cmd_newval = 20,
				  cmd_createBot = 21,
				  cmd_removeBot = 22,
				  cmd_notifyDemo = 23,
				  cmd_viewAddOns = 24,
				  cmd_viewMyAddOns = 25,
				  cmd_incAddOn = 26,
				  cmd_decAddOn = 27,
		cmd_buyAddOn = 28,
		cmd_getStats = 29,
		cmd_createChatRoom = 30,
		cmd_joinChatRoom = 31,
		cmd_leaveChatRoom = 32,
		cmd_viewChatRooms = 33,
		cmd_reboot = 34,
		cmd_requestAdmin = 35,
		cmd_setMessage = 36,
		cmd_resp = 37,
		cmd_test = 38,
		cmd_addMember = 39,
		cmd_removeMember = 40,
		// Voice chat: client to server, a few Opus frames (see VoiceChat.cs); server to clients, the sender's tag and the same frames.
		cmd_voice = 41,
		// Accounts, stats and admin tools (protocol 4).
		cmd_getLeaderboards = 42, // -> short count, then each leaderboard's title
		cmd_getLeaderboard = 43, // byte index -> string title, short count, lines
		cmd_getPlayerStats = 44, // string call sign ("" for yourself) -> short count, lines
		cmd_admin = 45, // byte AdminAction, arguments -> see AdminAction
		cmd_changePassword = 46, // string current, string new -> bool changed, string message (servers that set LoginMessages.changePassword)
								 // Private messages to anyone on the server (servers that set LoginMessages.messaging; no protocol change).
		cmd_listPlayers = 47, // -> short count, then each player's tag, call sign, bool admin and where they are
		cmd_privateMessage = 48, // string tag, string call sign (either may find them), string text; sent as cmd_chat privateMessage
								 // Jet types (servers that set LoginMessages.jetTypes; no protocol change). Game to server: byte jet id, the
								 // jet this player will fly. Server to game: string tag, byte jet id, what that player (or you) flies in this game.
		cmd_jetType = 49,
		// Jet rules and unlocks (servers that set LoginMessages.jetUnlocks). Game to server: byte jets_*, then:
		// jets_setRule: byte rule (0 any jet, 1 everyone flies the host's jet), sent just before cmd_createGame; no reply.
		// jets_unlocked: reply byte count, then the ids of the jets this player may fly on this server.
		cmd_jets = 50,
		// Online racing (servers that set LoginMessages.racing; no protocol change). 49-50 are jet types, 60-69 strike missions.
		cmd_raceTracks = 51, // -> short count, then each track's name and spoken summary
		cmd_raceTrack = 52, // server to player joining a race: string track text (TrackFile format, laps line set to the race's laps)
		cmd_raceFinished = 54, // server to racers: string id, string name, byte place, int milliseconds (decided by the server)
		cmd_addRaceTrack = 55, // admin: string track text -> bool added, string message
		cmd_removeRaceTrack = 56, // admin: string track name -> bool removed, string message
								  // Scoring rules for online death matches (servers that set LoginMessages.scoringModes; no protocol change).
								  // Numbers 49-59 are taken by the jets and racing work.
		cmd_setGameRules = 60, // host to its game before it starts: byte rule, int minutes, int kill target
		cmd_gameRules = 61, // server to a player in a game with respawns: byte rule, int minutes, int kill target, int seconds left (-1 before the start)
		cmd_respawn = 62, // lobby: rejoin the game you were just shot down in -> bool
		cmd_ruleDefaults = 63, // lobby -> byte rule, int minutes, int kill target: the server's defaults for the host's menu
							   // Co-op strike missions (servers that set LoginMessages.coopStrike; no protocol change). Every pilot's game flies
							   // the same mission file; enemies are numbered in file order (StrikeMissionSpec.enemyCount), and the server decides the end.
		cmd_strikeMissions = 64, // lobby -> short count, then each mission's name and spoken summary
		cmd_strikeMission = 65, // server to player joining a co-op strike: string mission text (before their jet is made)
		cmd_strikeDestroyed = 66, // game to server: short enemy number, and in a mission with must kill or don't kill targets a byte: 0 a pilot destroyed it, 1 nobody did (it crashed, or its own side hit it). Server to the others: short enemy number, string pilot name
		cmd_strikeCarrierReached = 67, // game to server: the carrier was sunk (before Dec 2026: an attacker reached it). Server to the other games (Dec 2026): string pilot whose game sank it
		cmd_addStrikeMission = 68, // admin: string mission text -> bool added, string message
		cmd_removeStrikeMission = 69, // admin: string mission name -> bool removed, string message
									  // Watching a co-op strike (servers that set LoginMessages.strikeWatch; no protocol change).
		cmd_strikeWatch = 70, // game to server: this pilot was shot down and stays in the strike to watch it
		cmd_missileGuidance = 72, // game to server: bool heat-seeking, this player's choice for games they create (also says the game knows the command). Server to game: bool, the setting of the game being joined (sent before cmd_requestCreate)
		cmd_strikeRespawn = 73, // coming back into a co-op strike (servers that set LoginMessages.strikeRespawn). Game to server: from the lobby it says the game knows respawns (to servers that send MoreFeatures.strikeRespawnTime, with a bool: it knows missions with a respawn time too; to servers that send MoreFeatures.strikeJets, with a second: and with jets for enemy fighters; to servers that send MoreFeatures.strikeSkill, with a third: and with an enemy skill; to servers that send MoreFeatures.strikeChoppers, with a fourth: and with realistic enemy choppers; to servers that send MoreFeatures.strikeRanks, with a fifth: and with pilot ranks and enemy groups; to servers that send MoreFeatures.strikeAllies, with a sixth and seventh: it knows allies, and whether it is a phone; to servers that send MoreFeatures.strikeBig, with an eighth: and with more than 60 objects; to servers that send MoreFeatures.strikePartway, with a ninth: it can join a strike under way; to servers that send MoreFeatures.strikeMarks, with a tenth: and with must kill and don't kill targets; to servers that send MoreFeatures.strikeAreas, with an eleventh: and with a goal area or a game over area; to servers that send MoreFeatures.strikeUnits, with a twelfth: and with bombers, trucks and enemy carriers); with no arguments from a strike it asks to come back. Server to game: byte StrikeRespawnStatus, int seconds to wait, int respawns left (-1 unlimited)
								// Watching a pilot (servers that set LoginMessages.cockpit; no protocol change). Each starts with a byte cockpit_*:
								// cockpit_hello: game to server from the lobby, this game understands cmd_cockpit. No arguments.
								// cockpit_watch: game to server, string id: whose jet this spectator watches ("" for nobody). Server to the game
								// that flies a jet, string id, bool: whether anyone is watching it.
								// cockpit_data: string id, ushort length, then that many bytes (see CockpitState). The game that flies a watched
								// jet sends it, and the server passes it on, unread, to those watching.
		cmd_cockpit = 74,
		// Changing your call sign (servers that send MoreFeatures.changeCallSign after the log on). From the hangar:
		// string new call sign -> bool changed, string message, string the player's call sign now.
		cmd_changeCallSign = 75,
		// Which account each player is on (servers that send MoreFeatures.playerIds after the log on), so a mute lasts when
		// a call sign changes. An account's id never changes and says nothing else about it.
		// Game to server, once after the log on: short count, that many account ids it has muted; short count, that many
		// call signs it has muted. Server to game: short count, then pairs of string account id, string call sign. The
		// answer has the muted ids this server knows (with "" as the call sign), then the muted call signs that are or
		// were an account's, then everyone on the server with an account. After that, one pair whenever someone logs on
		// (id "" for a guest) or changes their call sign, before anything they say.
		cmd_playerIds = 76,
		// Allies in a co-op strike (servers that send MoreFeatures.strikeAllies, and games that say they know them with a sixth
		// bool on their lobby cmd_strikeRespawn; a seventh says it runs on a phone). One pilot's game, the flyer's, flies the allies and
		// the enemy jets and choppers; everyone else's has copies, like other pilots' jets, called "B-A" or "B-E" and a number.
		// Each starts with a byte squad_*:
		// squad_kill: short enemy number, string who destroyed it (a pilot's tag, "+" for the allies, "" for nobody). Server to game: also string call sign.
		// squad_news: byte ally (101 and up for ground units), byte what happened (SquadLink.News), string who did it, as above. The server passes it on.
		// squad_order: string, the leader's order (SquadLink.Order). The server passes it on to everyone, the leader too.
		// squad_state: string, how each ally is doing (SquadLink.State), from the flyer. The server passes it on.
		// squad_second: game to server: string tag of the pilot who takes over from the leader, "" for whoever joined first.
		// squad_flyer: server to game: string tag. squad_leader: server to game: string tag, call sign, second's tag, second's call sign.
		// squad_ping: server to game: int number, which the game sends straight back.
		cmd_strikeSquad = 77,
		// How a co-op strike stands, for a pilot who joins one under way, sent before cmd_startGame (servers that send
		// MoreFeatures.strikePartway): int milliseconds since the start, bool the carrier is sunk, short count and each destroyed
		// enemy's short number, byte count and each lost ally's byte number (SquadLink.FirstGroundUnit and up for ground units).
		cmd_strikeStanding = 78,
		// A mission's goal area and game over area, and its convoy and enemy carriers (servers that send MoreFeatures.strikeAreas). Each starts with a byte area_*:
		// area_goal: bool, whether this pilot is in the goal area now.
		// area_convoy: bool, from the game that flies the allies of an escort mission: true when every truck left has arrived, false when none are left.
		// area_carrierHit: short the enemy carrier's number, short how much this pilot's hit took off it. The server passes it on to the other pilots as it is. The others go from game to server only.
		// area_gameOver: byte who entered the game over area (StrikeMissionSpec.Destroyer: 0 this pilot, 1 an ally, 2 an enemy), short the enemy's number or -1.
		cmd_strikeArea = 79,
		cmd_strikeProgress = 71; // game to server: no arguments. Server to game: int milliseconds since the start, short count, then each destroyed enemy's short number
		public const byte jets_setRule = 0, jets_unlocked = 1;
		public const byte area_goal = 0, area_gameOver = 1, area_convoy = 2, area_carrierHit = 3;
		public const byte squad_kill = 1, squad_news = 2, squad_order = 3, squad_state = 4, squad_second = 5, squad_flyer = 6, squad_leader = 7, squad_ping = 8;
		public const byte cockpit_hello = 0, cockpit_watch = 1, cockpit_data = 2;
		/// <summary>
		/// Version of the messages between game and server. 2 added the "realistic flight" setting to games,
		/// 3 voice chat (cmd_voice), which a game older than 3 would misread, and 4 passwords at login, stats,
		/// leaderboards and admin commands.
		/// The server turns away games older than this, so every player in a game reads the setting the same way.
		/// </summary>
		public const int protocolVersion = 4;
		private static int m_secondsTimeout = 5;
		/// <summary>
		/// The largest packet either side will accept. Real packets are a few kilobytes at most.
		/// </summary>
		public const int maxPacketSize = 1024 * 1024;
		public static int secondsTimeout { get { return m_secondsTimeout; } }

		/// <summary>
		/// Sets how many seconds the rest of a packet may take to arrive once it has started. Never less than 20, so a
		/// slow connection isn't cut off. It has nothing to do with idle players, who are never timed out.
		/// </summary>
		/// <param name="secondsTimeout">Seconds for the rest of a packet</param>
		public static void initialize(int secondsTimeout)
		{
			m_secondsTimeout = secondsTimeout;
			TDVNet.PacketConnection.PartialPacketSeconds = Math.Max(20, secondsTimeout);
		}
		/* Returns a valid commandstring
		 * to the caller, in the format cmd:command|arg1&arg2&...&argN
		 * */
		public static MemoryStream buildCMDString(byte command, params Object[] args)
		{
			MemoryStream m = null;
			BinaryWriter b = new BinaryWriter(m = new MemoryStream());
			b.Write((sbyte)1);
			b.Write(command);
			if (args != null && args.Length > 0)
			{
				foreach (Object s in args)
				{
					if (s is long)
						b.Write((long)s);
					else if (s is bool)
						b.Write((bool)s);
					else if (s is String)
						b.Write((String)s);
					else if (s is int)
						b.Write((int)s);
					else if (s is short)
						b.Write((short)s);
					else if (s is byte)
						b.Write((byte)s);
					else if (s is MemoryStream)
						((MemoryStream)s).WriteTo(m);
					else
						throw new ArrayTypeMismatchException("The value supplied is not a supported type.");
				}
			}
			b.Flush();
			m.Position = 0;
			return m;
		}


		/// <summary>
		/// Outputs data to the TCP client.
		/// </summary>
		/// <param name="client">The TCP client to send data to.</param>
		/// <param name="data">The MemoryStream containing the data to transmit.</param>
		/// <returns>True on success, false on failure.</returns>
		public static bool sendData(TcpClient client, MemoryStream data)
		{
			bool success = false;
			data.Position = 0;
			// We need to make room for the data, + how ever many bytes are required to store the size of the payload.
			byte[] buffer = new byte[data.Length + sizeof(uint)];
			data.Read(buffer, sizeof(uint), (int)data.Length);
			byte[] size = BitConverter.GetBytes((uint)data.Length);
			for (int i = 0; i < sizeof(uint); i++)
				buffer[i] = size[i];
			TDVNet.PacketConnection connection = TDVNet.PacketConnection.For(client);
			if (connection != null)
				return connection.Send(buffer);
			try
			{
				// GetStream() throws once the socket has been marked as disconnected (for instance after a failed send
				// to a player whose connection dropped), so it must be inside the try. A failed send is reported as
				// false and the connection is cleaned up by the next isLiveConnection() check.
				if (client == null)
					return false;
				NetworkStream stream = client.GetStream();
#if SERVER
				stream.BeginWrite(buffer, 0, buffer.Length, new AsyncCallback(writeEnded), stream);
#else
				stream.Write(buffer, 0, buffer.Length);
#endif
				success = true;
			}
			catch
			{ //disconnected
				success = false;
			}
			return success;
		}

		private static void writeEnded(IAsyncResult r)
		{
			try
			{
				NetworkStream stream = (NetworkStream)r.AsyncState;
				stream.EndWrite(r);
			}
			catch (IOException)
			{
			}
			catch (ObjectDisposedException)
			{
			}
			catch (Exception e)
			{
#if SERVER
				Server.output(LoggingLevels.error, e.Message + e.StackTrace);
#endif
			}
		}

		public static bool sendData(TcpClient client, BinaryWriter data)
		{
			data.Flush();
			return sendData(client, (MemoryStream)data.BaseStream);
		}

		public static bool sendData(TcpClient client, String data)
		{
			return sendData(client, new MemoryStream(Encoding.ASCII.GetBytes(data)));
		}


		public static bool sendData(TcpClient client, byte data)
		{
			MemoryStream stream = new MemoryStream(new byte[] { data });
			return sendData(client, stream);
		}

		public static bool sendData(TcpClient client, bool data)
		{
			using (BinaryWriter w = new BinaryWriter(new MemoryStream()))
			{
				w.Write(data);
				return sendData(client, (MemoryStream)w.BaseStream);
			}
		}

		/* Reads the data from client,
		 * and returns it as a String[].
		 * Each position in the array is a separate command, sent separately.
		 * This way, we can have mutliple commands to execute on one call.
		 * Callers should crawl through the array to account for all commands.
		 * This method WILL NOT return empty commands. They will be ignored.
		 * */
		public static MemoryStream getData(TcpClient client, int ms, bool wait, bool ssl)
		{
			TDVNet.PacketConnection connection = TDVNet.PacketConnection.For(client);
			if (connection != null)
			{
				byte[] packet = wait ? connection.Receive(ms) : connection.TryReceive();
				return packet == null ? null : new MemoryStream(packet);
			}
			NetworkStream stream = client.GetStream();
			int msWaited = 0;
			MemoryStream s = null;
			SslStream secureStream = null;

			if (wait && !stream.DataAvailable)
			{
				while (!stream.DataAvailable)
				{
					// Readable with nothing to read means the other side closed the connection; don't wait it out.
					if (client.Client.Poll(0, SelectMode.SelectRead) && !stream.DataAvailable)
						throw new IOException("The connection closed before any data arrived.");
					Thread.Sleep(5);
					msWaited += 5;
					if (ms != -1 && msWaited > ms)
						throw new TimeoutException("Timeout occured while waiting for data in getData("
						+ ms + ")");
				} //while
			} //if we want to wait for data

			if (stream.DataAvailable)
			{
				if (ssl)
				{
					secureStream = new SslStream(stream, true);

					try
					{
						secureStream.AuthenticateAsServer(new X509Certificate2("bpcprograms.p12"));
					}
					catch (Exception e)
					{
#if SERVER
						Server.output(LoggingLevels.error, "While authenticating" + e.Message);
						Server.output(LoggingLevels.error, e.StackTrace);
						if (e.InnerException != null)
							Server.output(LoggingLevels.error, e.InnerException.Message);
#endif
						throw;
					}
				} //if ssl

				byte[] sizeBuffer = new byte[4];
				readExactly(stream, secureStream, sizeBuffer);
				uint sizeToRead = BitConverter.ToUInt32(sizeBuffer, 0); //How many bytes ultimately make up this packet?
																		// A size this large can only come from a corrupted or hostile stream. Trusting it would try to allocate
																		// gigabytes; stop reading from this connection instead.
				if (sizeToRead > maxPacketSize)
					throw new IOException("Packet size " + sizeToRead + " exceeds the limit of " + maxPacketSize + " bytes; the stream is corrupted.");
				if (sizeToRead == 0)
					return null;
				byte[] buffer = new byte[sizeToRead];
				readExactly(stream, secureStream, buffer);
				s = new MemoryStream(buffer);
			} //if data available

			if (s == null)
				return null;
			s.Position = 0;
			return s;
		}

		/// <summary>
		/// Fills buffer completely from the stream. Throws IOException if the connection closes, or if the rest of a
		/// packet does not arrive within secondsTimeout. Giving up part-way through a packet and carrying on would leave
		/// the next read starting in the middle of a message, so the caller must treat these errors as a lost connection.
		/// </summary>
		private static void readExactly(NetworkStream stream, SslStream secureStream, byte[] buffer)
		{
			int total = 0;
			DateTime startTime = DateTime.Now;
			while (total < buffer.Length)
			{
				if (secureStream == null && !stream.DataAvailable)
				{
					// Readable with nothing to read means the other side closed the connection.
					if (stream.Socket.Poll(0, SelectMode.SelectRead) && !stream.DataAvailable)
						throw new IOException("The connection closed in the middle of a packet.");
					if (DateTime.Now.Subtract(startTime).TotalSeconds > secondsTimeout)
						throw new IOException("Waited " + secondsTimeout + " seconds for the rest of a packet; giving up on this connection.");
					Thread.Sleep(1);
					continue;
				}
				int read = (secureStream != null) ? secureStream.Read(buffer, total, buffer.Length - total) : stream.Read(buffer, total, buffer.Length - total);
				if (read <= 0)
					throw new IOException("The connection closed in the middle of a packet.");
				total += read;
			}
		}

		public static MemoryStream getData(TcpClient client, int ms, bool wait)
		{
			return getData(client, ms, wait, false);
		}

		/// <summary>
		/// How long the rest of a packet may take to arrive once it has started, before the connection is dropped.
		/// </summary>
		public const int partialPacketSeconds = 20;

		/// <summary>
		/// A packet that has only partly arrived on a connection.
		/// </summary>
		private sealed class PartialPacket
		{
			public readonly byte[] header = new byte[sizeof(uint)];
			public int headerRead;
			public byte[] body;
			public int bodyRead;
			public DateTime started;
		}

		private static readonly ConditionalWeakTable<TcpClient, PartialPacket> partialPackets = new ConditionalWeakTable<TcpClient, PartialPacket>();

		/// <summary>
		/// Gets a whole packet if one has arrived, or null if not. Never waits: a packet that is only partly here is
		/// kept and finished on a later call, so one player sending half a packet can't hold up the lobby or a game
		/// for everyone else. Throws IOException if the connection closed, the size is too big, or the rest of a
		/// packet hasn't come within partialPacketSeconds.
		/// </summary>
		public static MemoryStream getData(TcpClient client)
		{
			TDVNet.PacketConnection connection = TDVNet.PacketConnection.For(client);
			if (connection != null)
			{
				// Packets are read in the background, so a half-sent one never holds anyone up. A closed connection is
				// noticed by isLiveConnection.
				byte[] packet = connection.TryReceive();
				return packet == null ? null : new MemoryStream(packet);
			}
			NetworkStream stream = client.GetStream();
			PartialPacket p = partialPackets.GetOrCreateValue(client);
			while (stream.DataAvailable)
			{
				if (p.body == null)
				{
					if (p.headerRead == 0)
						p.started = DateTime.UtcNow;
					int n = stream.Read(p.header, p.headerRead, p.header.Length - p.headerRead);
					if (n <= 0)
						throw new IOException("The connection closed in the middle of a packet.");
					p.headerRead += n;
					if (p.headerRead < p.header.Length)
						continue;
					p.headerRead = 0;
					uint size = BitConverter.ToUInt32(p.header, 0);
					if (size > maxPacketSize)
						throw new IOException("Packet size " + size + " exceeds the limit of " + maxPacketSize + " bytes; the stream is corrupted.");
					if (size == 0)
						continue;
					p.body = new byte[size];
					p.bodyRead = 0;
					continue;
				}
				int read = stream.Read(p.body, p.bodyRead, p.body.Length - p.bodyRead);
				if (read <= 0)
					throw new IOException("The connection closed in the middle of a packet.");
				p.bodyRead += read;
				if (p.bodyRead == p.body.Length)
				{
					MemoryStream s = new MemoryStream(p.body);
					p.body = null;
					return s;
				}
			}
			if ((p.headerRead > 0 || p.body != null) && (DateTime.UtcNow - p.started).TotalSeconds > partialPacketSeconds)
				throw new IOException("The rest of a packet didn't arrive within " + partialPacketSeconds + " seconds.");
			return null;
		}

		/*Waits for data for the indicated amount of milliseconds.
		 * Timeout will occur afterwards.
		 * */
		public static MemoryStream getData(TcpClient client, int ms)
		{
			return getData(client, ms, true);
		}

		public static bool isLiveConnection(TcpClient c)
		{
			TDVNet.PacketConnection connection = TDVNet.PacketConnection.For(c);
			if (connection != null)
				return connection.IsOpen;
			// A socket that has been closed, or that .NET has already marked as disconnected after a failed send,
			// is dead. Checking this first avoids GetStream() throwing, which used to end games or stop the server.
			try
			{
				if (c == null || c.Client == null || !c.Connected)
					return false;
				NetworkStream stream = c.GetStream();
				if (c.Client.Poll(1, SelectMode.SelectRead) && !stream.DataAvailable)
					return false;
				return true;
			}
			catch (Exception e) when (e is InvalidOperationException || e is ObjectDisposedException || e is SocketException || e is IOException)
			{
				return false;
			}
		}

		public static void sendResponse(TcpClient client, MemoryStream data)
		{
			data.Position = 0;
			sendData(client, buildCMDString(cmd_resp, (int)data.Length, data));
		}

		public static void sendResponse(TcpClient client, BinaryWriter w)
		{
			w.Flush();
			sendResponse(client, (MemoryStream)w.BaseStream);
		}

		public static void sendResponse(TcpClient client, bool data)
		{
			sendResponse(client, new MemoryStream((data) ? new byte[] { 1 } : new byte[] { 0 }));
		}

	}
}
