/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*
* Changes (2026, security): New file, shared by the game and the server. Encrypted (TLS) connections with no setup:
* the server makes its own certificate the first time it starts, and the game remembers each server's key the
* first time it connects (like SSH) and refuses to log on if it later changes, unless the player says to trust it.
* Packets are read on a background task and sent through a queue, so neither side ever waits on a slow peer.
* Changes (2026): MeasureRoundTrip times a keep-alive and the server's answer, for the game's ping key.
*
* Changes (2026, idle players): keep-alives. A game that the server says understands them sends an empty packet
* (size 0) every 30 seconds, and the server answers each one, so routers, firewalls and mobile networks don't
* forget an idle connection. Once a side has had a keep-alive from the other, two minutes of silence means the
* connection has died (a "ghost") and it is closed. TCP keep-alive is also switched on as a backstop for older games.
*/
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace TDVNet
{
	/// <summary>
	/// How the game's connection to a server turned out.
	/// </summary>
	public enum ConnectionSecurity
	{
		/// <summary>Encrypted, with the key this game remembered for the server.</summary>
		encrypted,
		/// <summary>Encrypted, and the first time this game has seen the server: its key is now remembered.</summary>
		encryptedFirstTime,
		/// <summary>The server doesn't encrypt (an older server) and this game has never seen it encrypt.</summary>
		unencrypted,
		/// <summary>The server's key isn't the one this game remembered. Could be a reinstalled server, or someone in the middle.</summary>
		keyChanged,
		/// <summary>The server encrypted before but now doesn't. Could be a server downgrade, or someone in the middle.</summary>
		encryptionStopped,
		/// <summary>No answer, or the connection broke.</summary>
		failed
	}

	/// <summary>
	/// One connection that carries length-prefixed packets (a uint size, then that many bytes), plain or over TLS.
	/// Reads happen on a background task into a small queue; sends go through a queue written by one task at a time.
	/// </summary>
	public sealed class PacketConnection
	{
		/// <summary>The largest packet either side accepts. Real packets are a few kilobytes at most.</summary>
		public const int MaxPacketSize = 1024 * 1024;
		/// <summary>Bytes waiting to be sent before the other side is treated as gone (it stopped reading).</summary>
		public const int MaxQueuedBytes = 8 * 1024 * 1024;
		/// <summary>Packets read but not yet handled before reading pauses, so a flood can't use up memory.</summary>
		public const int MaxReceivedPackets = 256;
		/// <summary>Seconds the rest of a packet may take to arrive once it has started.</summary>
		public static int PartialPacketSeconds = 20;
		/// <summary>How often StartKeepAlives sends an empty packet.</summary>
		public static int KeepAliveSeconds = 30;
		/// <summary>
		/// Seconds with nothing at all from the other side, once it has sent a keep-alive, before the connection counts
		/// as dead. Several keep-alives fit in this, so a slow or briefly interrupted connection isn't dropped.
		/// </summary>
		public static int SilenceSeconds = 120;
		/// <summary>An empty packet: the size 0 and nothing else. Both sides skip these when reading.</summary>
		private static readonly byte[] keepAlivePacket = new byte[sizeof(uint)];

		private static readonly ConditionalWeakTable<TcpClient, PacketConnection> byClient = new ConditionalWeakTable<TcpClient, PacketConnection>();

		public TcpClient Client { get; private set; }
		public Stream Stream { get; private set; }
		public bool Encrypted { get; private set; }
		/// <summary>The server's key fingerprint, when encrypted (see Fingerprint).</summary>
		public string PeerFingerprint { get; private set; }
		/// <summary>Why the connection closed, if it did.</summary>
		public string CloseReason { get; private set; }
		/// <summary>
		/// True once the other side has sent a keep-alive. From then on, SilenceSeconds without anything from it closes
		/// the connection. Sides that never send keep-alives (older games and servers) are never timed out this way.
		/// </summary>
		public bool PeerSendsKeepAlives { get; private set; }
		/// <summary>Set on the server: each keep-alive is answered with one, so the game can tell the server is still there.</summary>
		public bool AnswerKeepAlives { get; set; }
		/// <summary>When anything (a packet or a keep-alive) last arrived.</summary>
		public DateTime LastReceivedUtc { get; private set; } = DateTime.UtcNow;

		private readonly ConcurrentQueue<byte[]> received = new ConcurrentQueue<byte[]>();
		private readonly AutoResetEvent arrived = new AutoResetEvent(false);
		private readonly SemaphoreSlim room = new SemaphoreSlim(MaxReceivedPackets, MaxReceivedPackets);
		private readonly object sendLock = new object();
		private readonly Queue<byte[]> sendQueue = new Queue<byte[]>();
		private long queuedBytes;
		private bool writing;
		private volatile bool closed;
		private volatile bool closing;
		private int keepAlivesStarted;
		private DateTime lastAnswer = DateTime.MinValue;
		/// <summary>When this side last sent a keep-alive, and the ping (MeasureRoundTrip) waiting for an answer, if any.</summary>
		private DateTime lastKeepAliveSent = DateTime.MinValue;
		private readonly object pingLock = new object();
		private TaskCompletionSource<DateTime> pingAnswer;

		private PacketConnection(TcpClient client, Stream stream, bool encrypted, string peerFingerprint)
		{
			Client = client;
			Stream = stream;
			Encrypted = encrypted;
			PeerFingerprint = peerFingerprint;
		}

		/// <summary>True until the connection closes or is asked to close.</summary>
		public bool IsOpen
		{
			get { return !closed && !closing; }
		}

		/// <summary>The connection that was set up for this TcpClient, or null.</summary>
		public static PacketConnection For(TcpClient client)
		{
			PacketConnection c;
			return client != null && byClient.TryGetValue(client, out c) ? c : null;
		}

		private static PacketConnection attach(TcpClient client, Stream stream, bool encrypted, string peerFingerprint)
		{
			EnableTcpKeepAlive(client);
			sendWithoutDelay(client);
			PacketConnection c = new PacketConnection(client, stream, encrypted, peerFingerprint);
			byClient.AddOrUpdate(client, c);
			Task.Run(c.readLoop);
			return c;
		}

		/// <summary>Uses the connection as it is, unencrypted.</summary>
		public static PacketConnection AttachPlain(TcpClient client)
		{
			return attach(client, client.GetStream(), false, null);
		}

		/// <summary>
		/// Sends each packet the moment it is written. Left alone, the system holds a small packet back while an
		/// earlier one is still unacknowledged (Nagle's algorithm), which can delay a jet's ten-a-second position
		/// updates and voice chat by tens of milliseconds. Every packet here goes out in one write, so there is
		/// nothing for the system to gather up by waiting.
		/// </summary>
		private static void sendWithoutDelay(TcpClient client)
		{
			try
			{
				client.NoDelay = true;
			}
			catch (Exception)
			{
				// A connection that is already closing; reading it will report that.
			}
		}

		/// <summary>
		/// Switches on TCP keep-alive: after a minute with no traffic the system checks the other side is still there,
		/// and gives up on it after about another minute of no answer. A backstop for games that don't send keep-alives.
		/// </summary>
		public static void EnableTcpKeepAlive(TcpClient client)
		{
			try
			{
				Socket s = client.Client;
				s.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive, true);
				try
				{
					s.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveTime, 60);
					s.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveInterval, 10);
					s.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveRetryCount, 6);
				}
				catch (Exception)
				{
					// Some systems don't let these be changed; keep-alive still runs with the system's timings.
				}
			}
			catch (Exception)
			{
			}
		}

		/// <summary>
		/// Sends a keep-alive every KeepAliveSeconds until the connection closes. Only call this when the other side
		/// is known to skip empty packets (the server says so at login). Calling it again does nothing.
		/// </summary>
		public void StartKeepAlives()
		{
			if (Interlocked.Exchange(ref keepAlivesStarted, 1) != 0)
				return;
			Task.Run(async () =>
			{
				while (!closed && !closing)
				{
					await Task.Delay(TimeSpan.FromSeconds(KeepAliveSeconds)).ConfigureAwait(false);
					lock (pingLock)
					{
						if (pingAnswer != null)
							continue; // A ping is under way and keeps the connection busy anyway.
						lastKeepAliveSent = DateTime.UtcNow;
					}
					if (!Send(keepAlivePacket))
						return;
				}
			});
		}

		// ---- Receiving ----

		private async Task readLoop()
		{
			byte[] header = new byte[sizeof(uint)];
			// One time limit, set again for each wait, instead of one or two new ones (each with its own timer) per packet.
			CancellationTokenSource limit = new CancellationTokenSource();
			try
			{
				while (!closed)
				{
					// Waiting for the next packet can take as long as it likes, unless the other side sends keep-alives:
					// then a long silence means the connection has died. The rest of a packet can't take long either way.
					int first;
					if (PeerSendsKeepAlives)
					{
						limit.CancelAfter(TimeSpan.FromSeconds(SilenceSeconds));
						try
						{
							first = await Stream.ReadAsync(header, 0, 1, limit.Token).ConfigureAwait(false);
						}
						catch (OperationCanceledException)
						{
							throw new TimeoutException("Nothing arrived for " + SilenceSeconds + " seconds, not even a keep-alive; the connection has died.");
						}
						limit = readyForNextWait(limit);
					}
					else
					{
						first = await Stream.ReadAsync(header, 0, 1).ConfigureAwait(false);
					}
					if (first <= 0)
						throw new EndOfStreamException("The other side closed the connection.");
					LastReceivedUtc = DateTime.UtcNow;
					byte[] body = null;
					limit.CancelAfter(TimeSpan.FromSeconds(PartialPacketSeconds));
					try
					{
						await Stream.ReadExactlyAsync(header, 1, header.Length - 1, limit.Token).ConfigureAwait(false);
						uint size = BitConverter.ToUInt32(header, 0);
						if (size > MaxPacketSize)
							throw new InvalidDataException("Packet size " + size + " exceeds the limit of " + MaxPacketSize + " bytes.");
						if (size > 0)
						{
							body = new byte[size];
							await Stream.ReadExactlyAsync(body, 0, body.Length, limit.Token).ConfigureAwait(false);
						}
					}
					catch (OperationCanceledException)
					{
						throw new TimeoutException("The rest of a packet didn't arrive within " + PartialPacketSeconds + " seconds.");
					}
					limit = readyForNextWait(limit);
					if (body == null)
					{
						keepAliveArrived();
						continue;
					}
					// Wait for room, so someone sending faster than they're handled is slowed down instead of using up memory.
					await room.WaitAsync().ConfigureAwait(false);
					received.Enqueue(body);
					arrived.Set();
				}
			}
			catch (Exception e)
			{
				if (CloseReason == null)
					CloseReason = e.Message;
			}
			finally
			{
				limit.Dispose();
				closeNow();
			}
		}

		/// <summary>Stops the time limit's clock so it can time the next wait; gives a new one if it ran out just now.</summary>
		private static CancellationTokenSource readyForNextWait(CancellationTokenSource limit)
		{
			limit.CancelAfter(Timeout.InfiniteTimeSpan);
			if (limit.TryReset())
				return limit;
			limit.Dispose();
			return new CancellationTokenSource();
		}

		private void keepAliveArrived()
		{
			PeerSendsKeepAlives = true;
			TaskCompletionSource<DateTime> waiting;
			lock (pingLock)
				waiting = pingAnswer;
			waiting?.TrySetResult(DateTime.UtcNow);
			// At most one answer a second, so sending a stream of keep-alives can't make the server do much work.
			DateTime now = DateTime.UtcNow;
			if (AnswerKeepAlives && now - lastAnswer >= TimeSpan.FromSeconds(1))
			{
				lastAnswer = now;
				Send(keepAlivePacket);
			}
		}

		/// <summary>
		/// Game side: measures the time for a keep-alive to reach the server and its answer to come back (the ping),
		/// or null if no answer came within timeoutMs. Only for servers that answer keep-alives (the keepAlive login
		/// flag). The answer comes back behind anything already queued for this game, so a backed-up connection
		/// shows up as a long ping, which is what the player feels. Blocks, so call it off the game thread.
		/// </summary>
		public TimeSpan? MeasureRoundTrip(int timeoutMs)
		{
			TaskCompletionSource<DateTime> answer = new TaskCompletionSource<DateTime>(TaskCreationOptions.RunContinuationsAsynchronously);
			DateTime deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
			lock (pingLock)
			{
				if (pingAnswer != null)
					return null; // One ping at a time.
				pingAnswer = answer;
			}
			try
			{
				// The server answers at most one keep-alive a second. Let the answer to a recent one of ours arrive
				// first, so it isn't taken for this ping's answer and this ping isn't the one left unanswered.
				TimeSpan sinceLast = DateTime.UtcNow - lastKeepAliveSent;
				if (sinceLast < AnswerGap)
					Thread.Sleep(AnswerGap - sinceLast);
				while (IsOpen && DateTime.UtcNow < deadline)
				{
					// Only answers that arrive after this send count.
					TaskCompletionSource<DateTime> fresh = new TaskCompletionSource<DateTime>(TaskCreationOptions.RunContinuationsAsynchronously);
					lock (pingLock)
						pingAnswer = fresh;
					DateTime sent = DateTime.UtcNow;
					lastKeepAliveSent = sent;
					if (!Send(keepAlivePacket))
						return null;
					int wait = (int)Math.Min((deadline - DateTime.UtcNow).TotalMilliseconds, ResendMs);
					if (wait > 0 && fresh.Task.Wait(wait))
						return fresh.Task.Result - sent;
					// No answer yet: the server may have just answered someone else's keep-alive from us. Ask again.
				}
				return null;
			}
			finally
			{
				lock (pingLock)
					pingAnswer = null;
			}
		}

		/// <summary>The server answers one keep-alive a second at most (keepAliveArrived); this leaves some slack.</summary>
		private static readonly TimeSpan AnswerGap = TimeSpan.FromMilliseconds(1100);
		/// <summary>How long a ping waits for an answer before sending again.</summary>
		private const int ResendMs = 2500;

		/// <summary>A packet that has arrived, or null if none is waiting.</summary>
		public byte[] TryReceive()
		{
			byte[] packet;
			if (received.TryDequeue(out packet))
			{
				room.Release();
				return packet;
			}
			return null;
		}

		/// <summary>
		/// Returns as soon as a packet is waiting or the connection closes, or after ms milliseconds if neither
		/// happens. For a loop that also has other things to check: it wakes the moment something arrives, where a
		/// sleep would leave the packet waiting until the sleep ran out.
		/// </summary>
		public void WaitForPacket(int ms)
		{
			if (received.IsEmpty && !closed)
				arrived.WaitOne(ms);
		}

		/// <summary>
		/// Waits up to ms milliseconds (-1 = forever) for a packet. Throws TimeoutException if none comes, or
		/// IOException if the connection closes first.
		/// </summary>
		public byte[] Receive(int ms)
		{
			DateTime deadline = ms < 0 ? DateTime.MaxValue : DateTime.UtcNow.AddMilliseconds(ms);
			while (true)
			{
				byte[] packet = TryReceive();
				if (packet != null)
					return packet;
				if (closed)
					throw new IOException("The connection closed. " + (CloseReason ?? ""));
				TimeSpan left = deadline == DateTime.MaxValue ? TimeSpan.FromMilliseconds(250) : deadline - DateTime.UtcNow;
				if (left <= TimeSpan.Zero)
					throw new TimeoutException("No data arrived within " + ms + " milliseconds.");
				arrived.WaitOne(left > TimeSpan.FromMilliseconds(250) ? TimeSpan.FromMilliseconds(250) : left);
			}
		}

		// ---- Sending ----

		/// <summary>
		/// Queues a packet that already has its size in front. Returns false if the connection is closed, or if the
		/// other side has stopped reading (too much is waiting), in which case the connection is closed.
		/// </summary>
		public bool Send(byte[] framedPacket)
		{
			lock (sendLock)
			{
				if (closed || closing)
					return false;
				if (queuedBytes + framedPacket.Length > MaxQueuedBytes)
				{
					CloseReason = "The other side stopped reading.";
					closeNow();
					return false;
				}
				sendQueue.Enqueue(framedPacket);
				queuedBytes += framedPacket.Length;
				if (!writing)
				{
					writing = true;
					Task.Run(writeLoop);
				}
			}
			return true;
		}

		private async Task writeLoop()
		{
			while (true)
			{
				byte[] next;
				lock (sendLock)
				{
					if (sendQueue.Count == 0 || closed)
					{
						writing = false;
						if (closing)
							closeNow();
						return;
					}
					next = sendQueue.Dequeue();
					queuedBytes -= next.Length;
				}
				try
				{
					await Stream.WriteAsync(next, 0, next.Length).ConfigureAwait(false);
				}
				catch (Exception e)
				{
					lock (sendLock)
						writing = false;
					if (CloseReason == null)
						CloseReason = e.Message;
					closeNow();
					return;
				}
			}
		}

		/// <summary>Waits up to ms milliseconds for everything queued to be sent.</summary>
		public void Flush(int ms)
		{
			DateTime deadline = DateTime.UtcNow.AddMilliseconds(ms);
			while (DateTime.UtcNow < deadline)
			{
				lock (sendLock)
				{
					if (!writing || closed)
						return;
				}
				Thread.Sleep(5);
			}
		}

		/// <summary>
		/// Closes the connection once everything already queued has been sent (or after a few seconds), without waiting.
		/// </summary>
		public void CloseAfterSending()
		{
			lock (sendLock)
			{
				closing = true;
				if (!writing)
				{
					closeNow();
					return;
				}
			}
			Task.Delay(3000).ContinueWith(t => closeNow());
		}

		/// <summary>Closes the connection now.</summary>
		public void Close()
		{
			closeNow();
		}

		private void closeNow()
		{
			if (closed)
				return;
			closed = true;
			lock (sendLock)
			{
				sendQueue.Clear();
				queuedBytes = 0;
			}
			try
			{
				Stream.Dispose();
			}
			catch (Exception)
			{
			}
			try
			{
				Client.Close();
			}
			catch (Exception)
			{
			}
			arrived.Set();
		}

		// ---- Keys and certificates ----

		/// <summary>
		/// A server's identity: the SHA-256 of its public key, as hex in groups of four. It stays the same if the
		/// certificate is renewed with the same key.
		/// </summary>
		public static string Fingerprint(X509Certificate certificate)
		{
			using (X509Certificate2 c = new X509Certificate2(certificate))
			{
				byte[] hash = SHA256.HashData(c.PublicKey.ExportSubjectPublicKeyInfo());
				string hex = Convert.ToHexString(hash);
				StringBuilder b = new StringBuilder();
				for (int i = 0; i < hex.Length; i += 4)
				{
					if (i > 0)
						b.Append(' ');
					b.Append(hex, i, 4);
				}
				return b.ToString();
			}
		}

		/// <summary>
		/// Loads the server's certificate from the data folder, making a new one (with a new key) the first time.
		/// </summary>
		public static X509Certificate2 LoadOrCreateServerCertificate(string directory, out string path, out bool created)
		{
			path = Path.Combine(directory, "tdvserver-key.pfx");
			created = false;
			if (!File.Exists(path))
			{
				using (ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256))
				{
					CertificateRequest request = new CertificateRequest("CN=Three-D Velocity server", key, HashAlgorithmName.SHA256);
					using (X509Certificate2 made = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(50)))
					{
						byte[] pfx = made.Export(X509ContentType.Pfx);
						string temp = path + ".tmp";
						File.WriteAllBytes(temp, pfx);
						if (!OperatingSystem.IsWindows())
							File.SetUnixFileMode(temp, UnixFileMode.UserRead | UnixFileMode.UserWrite);
						File.Move(temp, path, true);
					}
				}
				created = true;
			}
			return X509CertificateLoader.LoadPkcs12FromFile(path, null, X509KeyStorageFlags.Exportable);
		}

		/// <summary>
		/// Server side: works out whether a new connection starts with TLS (an encrypting game) or a plain packet (an
		/// older game), and sets it up either way. Throws TimeoutException, IOException or AuthenticationException.
		/// </summary>
		public static PacketConnection AcceptServer(TcpClient client, X509Certificate2 certificate, int timeoutMs)
		{
			Socket s = client.Client;
			DateTime deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
			byte[] first = new byte[2];
			while (true)
			{
				if (s.Available >= first.Length)
				{
					s.Receive(first, 0, first.Length, SocketFlags.Peek);
					break;
				}
				int left = (int)(deadline - DateTime.UtcNow).TotalMilliseconds;
				if (left <= 0)
					throw new TimeoutException("Nothing arrived within " + timeoutMs + " milliseconds.");
				if (s.Poll(Math.Min(left, 100) * 1000, SelectMode.SelectRead))
				{
					if (s.Available == 0)
						throw new IOException("The connection closed before any data arrived.");
					Thread.Sleep(10); // One byte so far.
				}
			}
			// A TLS handshake starts with 0x16 0x03. A plain login starts with its size, which is far below 0x0300 bytes.
			if (first[0] != 0x16 || first[1] != 0x03 || certificate == null)
			{
				PacketConnection plain = AttachPlain(client);
				plain.AnswerKeepAlives = true;
				return plain;
			}
			SslStream ssl = new SslStream(client.GetStream(), false);
			using (CancellationTokenSource limit = new CancellationTokenSource(Math.Max(1, (int)(deadline - DateTime.UtcNow).TotalMilliseconds)))
			{
				try
				{
					ssl.AuthenticateAsServerAsync(new SslServerAuthenticationOptions
					{
						ServerCertificate = certificate,
						ClientCertificateRequired = false,
						EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13
					}, limit.Token).GetAwaiter().GetResult();
				}
				catch (OperationCanceledException)
				{
					ssl.Dispose();
					throw new TimeoutException("The encryption handshake didn't finish in time.");
				}
				catch (Exception)
				{
					ssl.Dispose();
					throw;
				}
			}
			PacketConnection encrypted = attach(client, ssl, true, null);
			encrypted.AnswerKeepAlives = true;
			return encrypted;
		}

		/// <summary>
		/// Game side: starts encryption on a connected TcpClient and checks the server's key against the one
		/// remembered for host. Returns the connection, or null with security saying why not. For unencrypted
		/// (an older server this game has never seen encrypt), the TcpClient can't be used any more: connect a new
		/// one and use AttachPlain. fingerprint is the key the server showed, if it got that far.
		/// </summary>
		public static PacketConnection ConnectClient(TcpClient client, string host, KnownServers known, int timeoutMs,
			out ConnectionSecurity security, out string fingerprint)
		{
			string remembered = known.Get(host);
			string seen = null;
			SslStream ssl = new SslStream(client.GetStream(), false, (sender, certificate, chain, errors) =>
			{
				if (certificate == null)
					return false;
				seen = Fingerprint(certificate);
				// The certificate is the server's own (self-signed), so its key is what identifies it.
				return remembered == null || remembered == seen;
			});
			try
			{
				using (CancellationTokenSource limit = new CancellationTokenSource(timeoutMs))
				{
					ssl.AuthenticateAsClientAsync(new SslClientAuthenticationOptions
					{
						TargetHost = host,
						EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13
					}, limit.Token).GetAwaiter().GetResult();
				}
			}
			catch (Exception)
			{
				ssl.Dispose();
				fingerprint = seen;
				if (seen != null && remembered != null && seen != remembered)
					security = ConnectionSecurity.keyChanged;
				else if (seen != null)
					security = ConnectionSecurity.failed; // The handshake failed after the key was accepted.
				else if (remembered != null)
					security = ConnectionSecurity.encryptionStopped;
				else
					security = ConnectionSecurity.unencrypted;
				return null;
			}
			fingerprint = seen;
			if (remembered == null)
			{
				known.Set(host, seen);
				security = ConnectionSecurity.encryptedFirstTime;
			}
			else
			{
				security = ConnectionSecurity.encrypted;
			}
			return attach(client, ssl, true, seen);
		}
	}

	/// <summary>
	/// The servers this game has connected to with encryption, and each one's key fingerprint, kept in a text file
	/// (one "host fingerprint" per line).
	/// </summary>
	public sealed class KnownServers
	{
		private readonly string path;
		private readonly object sync = new object();
		private Dictionary<string, string> keys;

		public KnownServers(string path)
		{
			this.path = path;
		}

		private static string normalize(string host)
		{
			return (host ?? "").Trim().ToLowerInvariant();
		}

		private void load()
		{
			if (keys != null)
				return;
			keys = new Dictionary<string, string>();
			try
			{
				if (File.Exists(path))
				{
					foreach (string line in File.ReadAllLines(path))
					{
						int space = line.IndexOf(' ');
						if (space > 0)
							keys[normalize(line.Substring(0, space))] = line.Substring(space + 1).Trim();
					}
				}
			}
			catch (Exception)
			{
				// An unreadable file means starting fresh; the worst case is being asked again.
			}
		}

		private void save()
		{
			try
			{
				File.WriteAllLines(path, keys.OrderBy(k => k.Key).Select(k => k.Key + " " + k.Value));
			}
			catch (Exception)
			{
			}
		}

		/// <summary>The fingerprint remembered for this server, or null.</summary>
		public string Get(string host)
		{
			lock (sync)
			{
				load();
				string fingerprint;
				return keys.TryGetValue(normalize(host), out fingerprint) ? fingerprint : null;
			}
		}

		public void Set(string host, string fingerprint)
		{
			lock (sync)
			{
				load();
				keys[normalize(host)] = fingerprint;
				save();
			}
		}

		public void Forget(string host)
		{
			lock (sync)
			{
				load();
				if (keys.Remove(normalize(host)))
					save();
			}
		}
	}
}
