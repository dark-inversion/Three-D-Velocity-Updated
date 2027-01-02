using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using TDVNet;

static class Program
{
	static int failures;

	static void check(String name, bool ok, String detail = "")
	{
		Console.WriteLine((ok ? "PASS " : "FAIL ") + name + (ok || detail.Length == 0 ? "" : " (" + detail + ")"));
		if (!ok)
			failures++;
	}

	static byte[] frame(String text)
	{
		byte[] body = Encoding.UTF8.GetBytes(text);
		byte[] packet = new byte[body.Length + 4];
		BitConverter.GetBytes((uint)body.Length).CopyTo(packet, 0);
		body.CopyTo(packet, 4);
		return packet;
	}

	static String text(byte[] packet)
	{
		return packet == null ? null : Encoding.UTF8.GetString(packet);
	}

	/// <summary>A server that answers each connection the way the real one does, echoing packets back.</summary>
	sealed class EchoServer : IDisposable
	{
		readonly TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
		readonly X509Certificate2 certificate;
		readonly bool plainOnly;
		public PacketConnection last;
		public int Port { get { return ((IPEndPoint)listener.LocalEndpoint).Port; } }

		public EchoServer(X509Certificate2 certificate, bool plainOnly = false)
		{
			this.certificate = certificate;
			this.plainOnly = plainOnly;
			listener.Start();
			Task.Run(acceptLoop);
		}

		void acceptLoop()
		{
			while (true)
			{
				TcpClient c;
				try
				{
					c = listener.AcceptTcpClient();
				}
				catch (Exception)
				{
					return;
				}
				Task.Run(() =>
				{
					try
					{
						// An older server reads the TLS hello as a packet size, finds it absurd and closes.
						PacketConnection p = plainOnly ? PacketConnection.AttachPlain(c) : PacketConnection.AcceptServer(c, certificate, 5000);
						last = p;
						while (true)
						{
							byte[] packet = p.Receive(-1);
							p.Send(frame("echo " + text(packet)));
						}
					}
					catch (Exception)
					{
						c.Close();
					}
				});
			}
		}

		public void Dispose()
		{
			listener.Stop();
		}
	}

	static TcpClient dial(int port)
	{
		TcpClient c = new TcpClient();
		c.Connect(IPAddress.Loopback, port);
		return c;
	}

	static PacketConnection connect(int port, KnownServers known, out ConnectionSecurity security)
	{
		String fingerprint;
		TcpClient c = dial(port);
		PacketConnection p = PacketConnection.ConnectClient(c, "127.0.0.1", known, 5000, out security, out fingerprint);
		if (p == null)
			c.Close();
		return p;
	}

	static PacketConnection waitForServerSide(EchoServer server, PacketConnection previous)
	{
		for (int i = 0; i < 100; i++)
		{
			PacketConnection p = server.last;
			if (p != null && p != previous)
				return p;
			Thread.Sleep(20);
		}
		return null;
	}

	/// <summary>
	/// Idle players: keep-alives keep a quiet connection open, the server answers them, a connection whose keep-alives
	/// stop is closed, and older games and servers that never send them are left alone.
	/// </summary>
	static void keepAliveTests(X509Certificate2 cert, String dir)
	{
		PacketConnection.KeepAliveSeconds = 1;
		PacketConnection.SilenceSeconds = 3;
		try
		{
			ConnectionSecurity security;
			using (EchoServer server = new EchoServer(cert))
			{
				PacketConnection previous = server.last;
				PacketConnection p = connect(server.Port, new KnownServers(Path.Combine(dir, "keepalive.txt")), out security);
				p.StartKeepAlives();
				p.StartKeepAlives(); // A second call does nothing.
				PacketConnection serverSide = waitForServerSide(server, previous);
				Thread.Sleep(5000); // Longer than SilenceSeconds, with nothing but keep-alives.
				check("An idle game sending keep-alives stays connected", p.IsOpen && serverSide != null && serverSide.IsOpen);
				check("The server notices the keep-alives and answers them", serverSide != null && serverSide.PeerSendsKeepAlives && p.PeerSendsKeepAlives);
				check("Keep-alives never show up as packets", p.TryReceive() == null);
				p.Send(frame("still here"));
				check("and packets still go both ways after an idle spell", text(p.Receive(5000)) == "echo still here");
				p.Close();
			}

			using (EchoServer server = new EchoServer(cert))
			{
				// A game that sent keep-alives and then vanished without closing (a phone losing signal, a router reboot).
				PacketConnection previous = server.last;
				TcpClient raw = dial(server.Port);
				NetworkStream s = raw.GetStream();
				s.Write(frame("login"));
				PacketConnection serverSide = waitForServerSide(server, previous);
				s.Write(new byte[4]); // One keep-alive, then silence.
				Thread.Sleep(1000);
				check("The server sees a keep-alive from a plain connection", serverSide != null && serverSide.PeerSendsKeepAlives);
				Thread.Sleep(4000);
				check("A connection whose keep-alives stop is closed as dead", serverSide != null && !serverSide.IsOpen
					&& serverSide.CloseReason != null && serverSide.CloseReason.Contains("keep-alive"), serverSide?.CloseReason ?? "");
				raw.Close();

				// An older game that never sends keep-alives is never timed out for being idle.
				previous = serverSide;
				raw = dial(server.Port);
				s = raw.GetStream();
				s.Write(frame("old"));
				serverSide = waitForServerSide(server, previous);
				Thread.Sleep(5000);
				check("An older game that sends no keep-alives isn't dropped for being idle", serverSide != null && serverSide.IsOpen && !serverSide.PeerSendsKeepAlives);
				raw.Close();
			}

			// The ping key: a keep-alive's answer times the round trip, and twice in a row works despite the server
			// answering one keep-alive a second at most.
			PacketConnection.KeepAliveSeconds = 30;
			using (EchoServer server = new EchoServer(cert))
			{
				PacketConnection p = connect(server.Port, new KnownServers(Path.Combine(dir, "ping.txt")), out security);
				TimeSpan? first = p.MeasureRoundTrip(8000);
				TimeSpan? second = p.MeasureRoundTrip(8000);
				check("Ping: the server's answer to a keep-alive gives the round trip", first != null && first.Value.TotalMilliseconds < 1000, first?.ToString() ?? "no answer");
				check("Ping: asking again straight away still gets an answer", second != null && second.Value.TotalMilliseconds < 1000, second?.ToString() ?? "no answer");
				p.Send(frame("after ping"));
				check("Ping: packets still flow afterwards", text(p.Receive(5000)) == "echo after ping");
				p.Close();
			}
			TcpListener mute = new TcpListener(IPAddress.Loopback, 0);
			mute.Start();
			try
			{
				TcpClient c = dial(((IPEndPoint)mute.LocalEndpoint).Port);
				TcpClient serverEnd = mute.AcceptTcpClient();
				PacketConnection game = PacketConnection.AttachPlain(c);
				check("Ping: a server that never answers gives no ping", game.MeasureRoundTrip(1500) == null);
				serverEnd.Close();
			}
			finally
			{
				mute.Stop();
			}
			PacketConnection.KeepAliveSeconds = 1;

			// The game's side: a server that answered keep-alives and then went silent is noticed.
			TcpListener silent = new TcpListener(IPAddress.Loopback, 0);
			silent.Start();
			try
			{
				TcpClient c = dial(((IPEndPoint)silent.LocalEndpoint).Port);
				TcpClient serverEnd = silent.AcceptTcpClient();
				PacketConnection game = PacketConnection.AttachPlain(c);
				serverEnd.GetStream().Write(new byte[4]); // One answer, then nothing (no close).
				Thread.Sleep(5000);
				check("The game notices a server that stopped answering", !game.IsOpen, game.CloseReason ?? "");
				serverEnd.Close();
			}
			finally
			{
				silent.Stop();
			}
		}
		finally
		{
			PacketConnection.KeepAliveSeconds = 30;
			PacketConnection.SilenceSeconds = 120;
		}
	}

	static int Main()
	{
		String dir = Path.Combine(Path.GetTempPath(), "tdv-net-tests-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(dir);
		String otherDir = Path.Combine(dir, "other");
		Directory.CreateDirectory(otherDir);
		try
		{
			String keyPath;
			bool created;
			X509Certificate2 cert = PacketConnection.LoadOrCreateServerCertificate(dir, out keyPath, out created);
			check("The server makes its own key the first time", created && File.Exists(keyPath));
			X509Certificate2 again = PacketConnection.LoadOrCreateServerCertificate(dir, out keyPath, out created);
			check("and keeps the same key after that", !created && PacketConnection.Fingerprint(again) == PacketConnection.Fingerprint(cert));
			if (!OperatingSystem.IsWindows())
				check("The key file is readable only by the server's user", (File.GetUnixFileMode(keyPath) & (UnixFileMode.GroupRead | UnixFileMode.OtherRead)) == 0);
			X509Certificate2 otherCert = PacketConnection.LoadOrCreateServerCertificate(otherDir, out keyPath, out created);
			check("A different server gets a different key", PacketConnection.Fingerprint(otherCert) != PacketConnection.Fingerprint(cert));

			KnownServers known = new KnownServers(Path.Combine(dir, "known_servers.txt"));
			ConnectionSecurity security;
			using (EchoServer server = new EchoServer(cert))
			{
				PacketConnection p = connect(server.Port, known, out security);
				check("First connection is encrypted and remembers the key", p != null && p.Encrypted && security == ConnectionSecurity.encryptedFirstTime, security.ToString());
				check("The remembered key is the server's", known.Get("127.0.0.1") == PacketConnection.Fingerprint(cert));
				p.Send(frame("hello"));
				check("Packets go both ways over encryption", text(p.Receive(5000)) == "echo hello");
				for (int i = 0; i < 500; i++)
					p.Send(frame("n" + i));
				bool inOrder = true;
				for (int i = 0; i < 500 && inOrder; i++)
					inOrder = text(p.Receive(5000)) == "echo n" + i;
				check("500 packets arrive whole and in order", inOrder);
				p.Close();

				p = connect(server.Port, new KnownServers(Path.Combine(dir, "known_servers.txt")), out security);
				check("Next time it's encrypted with the remembered key", p != null && security == ConnectionSecurity.encrypted, security.ToString());
				p.Close();

				TcpClient plain = dial(server.Port);
				PacketConnection oldGame = PacketConnection.AttachPlain(plain);
				oldGame.Send(frame("old game"));
				check("The server still understands an older game that doesn't encrypt", text(oldGame.Receive(5000)) == "echo old game");
				oldGame.Close();
			}

			using (EchoServer impostor = new EchoServer(otherCert))
			{
				PacketConnection p = connect(impostor.Port, known, out security);
				check("A server with a different key is refused", p == null && security == ConnectionSecurity.keyChanged, security.ToString());
				check("and the remembered key is kept", known.Get("127.0.0.1") == PacketConnection.Fingerprint(cert));
				known.Forget("127.0.0.1");
				p = connect(impostor.Port, known, out security);
				check("After the player says to trust it, the new key is remembered", p != null && security == ConnectionSecurity.encryptedFirstTime
					&& known.Get("127.0.0.1") == PacketConnection.Fingerprint(otherCert), security.ToString());
				p?.Close();
			}

			using (EchoServer oldServer = new EchoServer(null, true))
			{
				PacketConnection p = connect(oldServer.Port, known, out security);
				check("A server that used to encrypt but now doesn't is refused", p == null && security == ConnectionSecurity.encryptionStopped, security.ToString());
				KnownServers fresh = new KnownServers(Path.Combine(dir, "fresh.txt"));
				p = connect(oldServer.Port, fresh, out security);
				check("An older server never seen encrypting is reported as unencrypted", p == null && security == ConnectionSecurity.unencrypted, security.ToString());
				PacketConnection plain = PacketConnection.AttachPlain(dial(oldServer.Port));
				plain.Send(frame("plain"));
				check("and a new plain connection to it works", text(plain.Receive(5000)) == "echo plain");
				plain.Close();
			}

			using (EchoServer server = new EchoServer(cert))
			{
				TcpClient raw = dial(server.Port);
				NetworkStream s = raw.GetStream();
				s.Write(BitConverter.GetBytes((uint)(PacketConnection.MaxPacketSize + 1)));
				s.Write(new byte[16]);
				Thread.Sleep(1000);
				check("A packet over the size limit closes the connection", server.last != null && !server.last.IsOpen);
				raw.Close();

				PacketConnection.PartialPacketSeconds = 1;
				raw = dial(server.Port);
				s = raw.GetStream();
				s.Write(BitConverter.GetBytes((uint)100));
				s.Write(new byte[10]);
				Thread.Sleep(2500);
				check("Half a packet that never finishes closes the connection", server.last != null && !server.last.IsOpen);
				raw.Close();
				PacketConnection.PartialPacketSeconds = 20;
			}

			using (EchoServer server = new EchoServer(cert))
			{
				PacketConnection p = connect(server.Port, new KnownServers(Path.Combine(dir, "closing.txt")), out security);
				p.Send(frame("last words"));
				PacketConnection serverSide = null;
				for (int i = 0; i < 50 && serverSide == null; i++)
				{
					serverSide = server.last;
					Thread.Sleep(20);
				}
				text(p.Receive(5000));
				serverSide.Send(frame("goodbye"));
				serverSide.CloseAfterSending();
				check("Closing after sending still delivers what was queued", text(p.Receive(5000)) == "goodbye");
				bool closedSeen = false;
				try
				{
					p.Receive(3000);
				}
				catch (IOException)
				{
					closedSeen = true;
				}
				catch (TimeoutException)
				{
				}
				check("and the other side sees the connection close", closedSeen && !p.IsOpen);
			}

			keepAliveTests(cert, dir);
		}
		finally
		{
			try
			{
				Directory.Delete(dir, true);
			}
			catch (Exception)
			{
			}
		}
		Console.WriteLine(failures == 0 ? "All network tests passed." : failures + " network test(s) failed.");
		return failures == 0 ? 0 : 1;
	}
}
