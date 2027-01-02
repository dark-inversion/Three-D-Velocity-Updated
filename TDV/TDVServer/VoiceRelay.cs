/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Voice chat added in 2026.
*/
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Threading;

namespace TDVServer
{
	/// <summary>
	/// Voice chat over UDP. The server listens for UDP on the same port numbers it uses for TCP. Each player is
	/// given a secret voice token when they log on; their game sends it with every UDP packet, which is how the
	/// server knows who is talking and where to send voice back to (this also gets through home routers, since
	/// the reply goes back the way the player's own packets came).
	///
	/// Packets from a game:   1 "hello"  [byte 1][ulong token][bool answers arrive]
	///                          The last byte is false until the game has had an answer. While it is, voice goes to that
	///                          player over TCP: a firewall may let their packets out but not ours in. Games before it
	///                          was added leave it out, which counts as true.
	///                        2 "voice"  [byte 2][ulong token][ushort sequence][byte frame count]([ushort length][Opus frame])...
	/// Packets to a game:     1 "hello received" [byte 1]
	///                        2 "voice"  [byte 2][ushort sequence][string sender tag][byte frame count]([ushort length][Opus frame])...
	///
	/// Voice that arrives here is queued on the player and passed on by the thread that looks after them (the
	/// lobby or their game), since only that thread knows who should hear it. A player whose UDP doesn't get
	/// through (a closed firewall) still gets voice over their TCP connection (cmd_voice), and can send it that way.
	/// </summary>
	public static class VoiceRelay
	{
		public const byte hello = 1, voice = 2;
		/// <summary>A player who hasn't sent UDP for this long is sent voice over TCP instead.</summary>
		private static readonly TimeSpan udpTimeout = TimeSpan.FromSeconds(45);
		private const int maxQueuedPackets = 50;

		private static readonly ConcurrentDictionary<ulong, Player> byToken = new ConcurrentDictionary<ulong, Player>();
		private static readonly List<UdpClient> sockets = new List<UdpClient>();
		private static volatile bool running;

		/// <summary>
		/// Starts listening for UDP on these ports. A port that can't be opened is logged and skipped:
		/// voice then still works over TCP.
		/// </summary>
		public static void Start(IPAddress bindAddress, int[] ports)
		{
			running = true;
			foreach (int port in ports)
			{
				try
				{
					UdpClient u = new UdpClient(new IPEndPoint(bindAddress, port));
					if (OperatingSystem.IsWindows())
					{
						// Don't let an ICMP "port unreachable" from a player who left break the socket.
						const int SIO_UDP_CONNRESET = -1744830452;
						u.Client.IOControl(SIO_UDP_CONNRESET, new byte[] { 0 }, null);
					}
					sockets.Add(u);
					Thread t = new Thread(() => receiveLoop(u)) { IsBackground = true, Name = "Voice UDP " + port };
					t.Start();
					Server.output(LoggingLevels.indiscriminate, "Voice chat listening on UDP port " + port);
				}
				catch (SocketException e)
				{
					Server.output(LoggingLevels.indiscriminate, "Voice chat could not use UDP port " + port + " (" + e.Message + "); voice will use TCP there.");
				}
			}
		}

		public static void Stop()
		{
			running = false;
			foreach (UdpClient u in sockets)
			{
				try
				{
					u.Close();
				}
				catch (Exception)
				{
				}
			}
			sockets.Clear();
		}

		/// <summary>
		/// Gives a newly logged-on player their voice token.
		/// </summary>
		public static ulong Register(Player p)
		{
			ulong token;
			do
			{
				token = BitConverter.ToUInt64(RandomNumberGenerator.GetBytes(8), 0);
			} while (token == 0 || !byToken.TryAdd(token, p));
			p.voiceToken = token;
			return token;
		}

		/// <summary>
		/// Forgets a player who left the server.
		/// </summary>
		public static void Unregister(Player p)
		{
			if (p != null && p.voiceToken != 0)
				byToken.TryRemove(p.voiceToken, out _);
		}

		private static void receiveLoop(UdpClient u)
		{
			IPEndPoint from = new IPEndPoint(IPAddress.Any, 0);
			while (running)
			{
				byte[] data;
				try
				{
					data = u.Receive(ref from);
				}
				catch (SocketException)
				{
					continue; // Usually a player's machine refusing an earlier packet; keep going.
				}
				catch (ObjectDisposedException)
				{
					return;
				}
				try
				{
					handle(u, data, from);
				}
				catch (Exception e)
				{
					Server.output(LoggingLevels.debug, "Ignored a bad voice packet from " + from + ": " + e.Message);
				}
			}
		}

		private static void handle(UdpClient u, byte[] data, IPEndPoint from)
		{
			if (data.Length < 9)
				return;
			ulong token = BitConverter.ToUInt64(data, 1);
			if (!byToken.TryGetValue(token, out Player p))
				return; // Not a logged-on player: ignore without answering.
			if (data[0] == hello && data.Length > 9 && data[9] == 0)
			{
				p.voiceEndPoint = null;
				u.Send(new byte[] { hello }, 1, from);
				return;
			}
			p.voiceSocket = u;
			p.voiceEndPoint = new IPEndPoint(from.Address, from.Port);
			p.lastVoiceUdp = DateTime.UtcNow;
			if (data[0] == hello)
			{
				u.Send(new byte[] { hello }, 1, from);
				return;
			}
			if (data[0] != voice || !Server.voiceChatEnabled)
				return;
			using (BinaryReader r = new BinaryReader(new MemoryStream(data, 9, data.Length - 9)))
			{
				ushort sequence = r.ReadUInt16();
				byte[] frames = Server.readVoiceFrames(r);
				if (p.voiceIn.Count < maxQueuedPackets)
					p.voiceIn.Enqueue(new VoicePacket(sequence, frames));
			}
		}

		/// <summary>
		/// True if this player's UDP is getting through, so voice can be sent to them that way.
		/// </summary>
		public static bool UsesUdp(Player p)
		{
			return p.voiceEndPoint != null && p.voiceSocket != null && DateTime.UtcNow - p.lastVoiceUdp < udpTimeout;
		}

		/// <summary>
		/// Sends one person's voice to a listener: over UDP if theirs gets through, otherwise over their TCP connection.
		/// </summary>
		public static void SendTo(Player listener, String senderTag, VoicePacket packet)
		{
			IPEndPoint to = listener.voiceEndPoint; // The UDP thread may clear it meanwhile.
			if (to != null && UsesUdp(listener))
			{
				byte[] datagram = packet.Datagram(senderTag);
				try
				{
					listener.voiceSocket.Send(datagram, datagram.Length, to);
					return;
				}
				catch (Exception e) when (e is SocketException || e is ObjectDisposedException)
				{
					// Fall through to TCP.
				}
			}
			CSCommon.sendData(listener.client, packet.TcpCommand(senderTag));
		}
	}

	/// <summary>
	/// A few frames of one person's voice, with their sequence number.
	/// </summary>
	public sealed class VoicePacket
	{
		public readonly ushort Sequence;
		/// <summary>The frame count followed by each frame's length and bytes.</summary>
		public readonly byte[] Frames;
		private byte[] datagram;
		private String datagramTag;

		public VoicePacket(ushort sequence, byte[] frames)
		{
			Sequence = sequence;
			Frames = frames;
		}

		public byte[] Datagram(String senderTag)
		{
			if (datagram == null || datagramTag != senderTag)
			{
				MemoryStream m = new MemoryStream();
				BinaryWriter w = new BinaryWriter(m);
				w.Write(VoiceRelay.voice);
				w.Write(Sequence);
				w.Write(senderTag);
				w.Write(Frames);
				w.Flush();
				datagram = m.ToArray();
				datagramTag = senderTag;
			}
			return datagram;
		}

		public MemoryStream TcpCommand(String senderTag)
		{
			return CSCommon.buildCMDString(CSCommon.cmd_voice, senderTag, (short)Sequence, new MemoryStream(Frames));
		}
	}
}
