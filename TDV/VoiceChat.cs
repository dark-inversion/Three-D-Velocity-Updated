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
using System.Threading;
using BPCSharedComponent.ExtendedAudio;
using BPCSharedComponent.Input;
using BPCSharedComponent.Platform;
using BPCSharedComponent.Platform.Sdl;
using BPCSharedComponent.Voice;

namespace TDV
{
	/// <summary>
	/// Push-to-talk voice chat while connected to a server that offers it.
	///
	/// Hold the push-to-talk key (backslash) to talk; a short high beep says the microphone is on and a lower one
	/// that it is off. In a game everyone in it hears you (in Team Death, only your team); in the lobby, the people
	/// in your chat room, or everyone outside chat rooms.
	///
	/// Voice goes to the server over UDP, to the same port number as the game connection (see TDVServer/VoiceRelay.cs
	/// for the packets). Until the server has answered over UDP (for example while a firewall blocks it), voice goes
	/// over the game connection instead (cmd_voice), so it keeps working either way.
	/// </summary>
	internal static class VoiceChat
	{
		public const Key pushToTalkKey = Key.Backslash;
		/// <summary>The character the push-to-talk key types, kept out of chat messages.</summary>
		public const char pushToTalkCharacter = '\\';
		private const byte udpHello = 1, udpVoice = 2;
		private static readonly TimeSpan helloInterval = TimeSpan.FromSeconds(5);
		private static readonly TimeSpan keepAliveInterval = TimeSpan.FromSeconds(15);
		private static readonly TimeSpan udpTimeout = TimeSpan.FromSeconds(40);

		private static readonly object sync = new object();
		private static Thread thread, udpThread;
		private static volatile bool running;
		private static ulong token;
		private static UdpClient udp;
		private static DateTime lastUdpReply = DateTime.MinValue, lastHello = DateTime.MinValue, startedAt;
		private static bool warnedNoUdp, loggedHelloError;
		private static ushort sequence;
		private static readonly ConcurrentDictionary<String, VoicePlayer> talkers = new ConcurrentDictionary<String, VoicePlayer>();
		private static IStreamVoice cues;

		/// <summary>
		/// True if the player hasn't turned voice chat off in Options.
		/// </summary>
		public static bool enabledInOptions
		{
			get { return AudioSettings.Current == null || AudioSettings.Current.VoiceChat; }
		}

		/// <summary>True while connected to a server with voice chat, and it's not turned off in Options.</summary>
		public static bool isRunning
		{
			get { return running; }
		}

		/// <summary>
		/// True while voice is getting through to the server over UDP.
		/// </summary>
		public static bool usingUdp
		{
			get { return DateTime.UtcNow - lastUdpReply < udpTimeout; }
		}

		/// <summary>Opens the microphone with this name at this sample rate; the Android version has its own.</summary>
		public static Func<String, int, IMicrophone> openMicrophone = (name, rate) => new OpenAlCapture(name, rate);

		/// <summary>A microphone switched on without a key to hold (Android) switches itself off after this long.</summary>
		public static readonly TimeSpan switchedOnLimit = TimeSpan.FromMinutes(2);
		private static volatile bool switchedOn;
		private static DateTime switchedOnUntil;

		/// <summary>
		/// Switches the microphone on until it's switched off again, for touch screens, where there is no key to hold.
		/// Switching it on once more starts its time limit again.
		/// </summary>
		/// <returns>False if there is no voice chat now: not on a server that offers it, or turned off in Options.</returns>
		public static bool switchMicrophone(bool on)
		{
			if (!running)
				return false;
			switchedOnUntil = DateTime.UtcNow + switchedOnLimit;
			switchedOn = on;
			return true;
		}

		private static int testing;

		/// <summary>
		/// Records a few seconds and plays them back the way another player would hear them: through the same recording,
		/// compression and playback, but without a server.
		/// </summary>
		public static void testMicrophone()
		{
			if (switchedOn)
			{
				SapiSpeech.speak("Your microphone is on for voice chat. Switch it off first.", SapiSpeech.SpeakFlag.interruptable);
				return;
			}
			if (Interlocked.Exchange(ref testing, 1) != 0)
				return;
			new Thread(() =>
			{
				try
				{
					recordAndPlay();
				}
				catch (Exception e)
				{
					System.Diagnostics.Trace.WriteLine("Microphone test: " + e.Message);
					SapiSpeech.speak("The microphone could not be opened.", SapiSpeech.SpeakFlag.interruptable);
				}
				finally
				{
					Volatile.Write(ref testing, 0);
				}
			})
			{ IsBackground = true, Name = "Microphone test" }.Start();
		}

		private static void recordAndPlay()
		{
			const int seconds = 4, packetMs = VoiceFormat.FramesPerPacket * VoicePlayer.FrameMs;
			VoiceEncoder encoder = new VoiceEncoder();
			short[] buffer = new short[VoiceFormat.SampleRate];
			List<List<byte[]>> packets = new List<List<byte[]>>();
			int peak = 0, recorded = 0;
			SapiSpeech.speak("Say something after this. You'll hear it back in four seconds.", SapiSpeech.SpeakFlag.interruptable);
			Thread.Sleep(4000); // so the microphone doesn't record the speech
			using (IMicrophone mic = openMicrophone(AudioSettings.Current?.InputDevice, VoiceFormat.SampleRate))
			{
				mic.Start();
				DateTime end = DateTime.UtcNow.AddSeconds(seconds);
				while (DateTime.UtcNow < end)
				{
					Thread.Sleep(20);
					int n = Math.Min(mic.Available, buffer.Length);
					if (n == 0)
						continue;
					mic.Read(buffer, n);
					measure(buffer, n, ref peak, ref recorded);
					packets.AddRange(encoder.Add(buffer, n));
				}
				mic.Stop();
			}
			System.Diagnostics.Trace.WriteLine("Microphone test: recorded " + recorded + " samples, loudest " + peak);
			if (recorded == 0 || peak < silentPeak)
			{
				SapiSpeech.speak((recorded == 0 ? "Your microphone didn't record anything. " : "Your microphone recorded only silence. ") + micPermissionHint(), SapiSpeech.SpeakFlag.interruptable);
				return;
			}
			using (VoicePlayer player = new VoicePlayer(PlatformServices.Audio, AudioChannel.menu))
			{
				ushort number = 0;
				foreach (List<byte[]> packet in packets)
				{
					player.Receive(number++, packet);
					Thread.Sleep(packetMs);
				}
				for (int i = 0; i < 50 && player.QueuedFrames > 0; i++)
				{
					player.Tick();
					Thread.Sleep(10);
				}
			}
			SapiSpeech.speak("That was your microphone, " + (peak < 1500 ? "which is very quiet." : "and it works.") + " In a game, only the others in that game hear you; in the hangar, the others in the hangar.", SapiSpeech.SpeakFlag.interruptable);
		}

		/// <summary>
		/// Starts voice chat after logging on to a server that offers it.
		/// </summary>
		/// <param name="voiceToken">The secret the server gave for this session's UDP packets.</param>
		/// <param name="server">The server's address and the port the game connection uses.</param>
		public static void start(ulong voiceToken, IPEndPoint server)
		{
			stop();
			if (!enabledInOptions)
				return;
			lock (sync)
			{
				token = voiceToken;
				sequence = 0;
				lastUdpReply = DateTime.MinValue;
				lastHello = DateTime.MinValue;
				startedAt = DateTime.UtcNow;
				// The game connection's socket takes both IPv4 and IPv6, so an IPv4 server shows up as an IPv6
				// address with the IPv4 one inside (::ffff:1.2.3.4). A UDP socket made for that IPv6 address can't
				// send to it on macOS, so voice never got through over UDP there. Use the plain IPv4 address.
				server = udpEndPoint(server);
				try
				{
					udp = new UdpClient(server.AddressFamily);
					udp.Connect(server);
				}
				catch (SocketException e)
				{
					System.Diagnostics.Trace.WriteLine("Voice chat UDP unavailable, using TCP: " + e.Message);
					udp = null;
				}
				running = true;
				System.Diagnostics.Trace.WriteLine("Voice chat started with " + server + (udp != null ? ", trying UDP" : ", game connection only"));
				thread = new Thread(run) { IsBackground = true, Name = "Voice chat" };
				thread.Start();
				if (udp != null)
				{
					udpThread = new Thread(receiveUdp) { IsBackground = true, Name = "Voice chat UDP" };
					udpThread.Start();
				}
			}
		}

		/// <summary>
		/// The address to send UDP to: an IPv4 address wrapped in IPv6 (::ffff:1.2.3.4) unwrapped to plain IPv4.
		/// </summary>
		internal static IPEndPoint udpEndPoint(IPEndPoint server)
		{
			if (server.Address.IsIPv4MappedToIPv6)
				return new IPEndPoint(server.Address.MapToIPv4(), server.Port);
			return server;
		}

		/// <summary>
		/// Stops voice chat, for instance when leaving the server.
		/// </summary>
		public static void stop()
		{
			Thread t;
			lock (sync)
			{
				if (!running)
					return;
				running = false;
				switchedOn = false;
				t = thread;
				try
				{
					udp?.Close();
				}
				catch (Exception)
				{
				}
				udp = null;
			}
			if (t != null && t != Thread.CurrentThread)
				t.Join(1000);
			foreach (VoicePlayer p in talkers.Values)
				p.Dispose();
			talkers.Clear();
		}

		/// <summary>
		/// Voice that arrived over the game connection (cmd_voice), already read by the network thread.
		/// </summary>
		public static void receive(String senderTag, ushort seq, List<byte[]> frames)
		{
			if (!running)
				return;
			if (Messaging.isMuted(senderTag))
				return; // Servers from v1.1.10 send the talker's call sign; the player muted them.
			try
			{
				VoicePlayer p = talkers.GetOrAdd(senderTag, _ => new VoicePlayer(PlatformServices.Audio, AudioChannel.menu));
				if (!p.Talking)
					announce(senderTag);
				p.Receive(seq, frames);
			}
			catch (Exception e)
			{
				System.Diagnostics.Trace.WriteLine("Voice chat playback error: " + e.Message);
			}
		}

		/// <summary>
		/// Says who just started talking, if the player wants that (Options, Audio devices).
		/// Servers from v1.1.10 send the talker's call sign; older ones send their server tag, which only
		/// the planes in a game can be matched to.
		/// </summary>
		private static void announce(String sender)
		{
			if (AudioSettings.Current != null && !AudioSettings.Current.AnnounceTalker)
				return;
			String name = Interaction.objectAt(sender)?.name;
			if (name == null && !Guid.TryParse(sender, out _))
				name = sender;
			if (!String.IsNullOrWhiteSpace(name))
				SapiSpeech.speak(name, SapiSpeech.SpeakFlag.none);
		}

		/// <summary>
		/// Reads the frames of a voice packet: a byte count, then for each a ushort length and the Opus bytes.
		/// </summary>
		public static List<byte[]> readFrames(BinaryReader r)
		{
			int count = r.ReadByte();
			List<byte[]> frames = new List<byte[]>(count);
			for (int i = 0; i < count; i++)
			{
				ushort length = r.ReadUInt16();
				byte[] f = r.ReadBytes(length);
				if (f.Length != length)
					throw new EndOfStreamException("Voice packet cut short.");
				frames.Add(f);
			}
			return frames;
		}

		private static void writeFrames(BinaryWriter w, List<byte[]> frames)
		{
			w.Write((byte)frames.Count);
			foreach (byte[] f in frames)
			{
				w.Write((ushort)f.Length);
				w.Write(f);
			}
		}

		private static void run()
		{
			IMicrophone mic = null;
			VoiceEncoder encoder = new VoiceEncoder();
			short[] buffer = new short[VoiceFormat.SampleRate];
			bool talking = false, warnedNoMic = false, warnedSilent = false;
			int peak = 0, recorded = 0;
			try
			{
				cues = PlatformServices.Audio.CreateStream(AudioChannel.menu, VoiceFormat.SampleRate, 1);
			}
			catch (Exception)
			{
				cues = null;
			}
			while (running)
			{
				try
				{
					sendHelloIfDue();
					warnIfNoUdp();
					// In a chat room nothing else reads the keyboard (the menus and the plane do everywhere else),
					// so read it here, or push-to-talk would never see the key go down.
					if (Interaction.inChat)
						DXInput.updateKeyboardState();
					if (switchedOn && DateTime.UtcNow > switchedOnUntil)
					{
						switchedOn = false;
						SapiSpeech.speak("Microphone off, after " + (int)switchedOnLimit.TotalMinutes + " minutes", SapiSpeech.SpeakFlag.none);
					}
					bool held = switchedOn || DXInput.isKeyHeldDown(pushToTalkKey, false);
					if (held && !talking)
					{
						if (mic == null)
						{
							try
							{
								// Opened on first use: on a Mac this is when the system asks for microphone permission.
								mic = openMicrophone(AudioSettings.Current?.InputDevice, VoiceFormat.SampleRate);
							}
							catch (Exception e)
							{
								if (!warnedNoMic)
									SapiSpeech.speak("No microphone could be opened, so you can listen but not talk. You can choose a microphone under Audio devices in Options.", SapiSpeech.SpeakFlag.interruptable);
								warnedNoMic = true;
								switchedOn = false;
								System.Diagnostics.Trace.WriteLine("Voice chat: " + e.Message);
							}
						}
						if (mic != null)
						{
							mic.Start();
							talking = true;
							peak = 0;
							recorded = 0;
							cue(true);
						}
					}
					if (talking)
					{
						int n = Math.Min(mic.Available, buffer.Length);
						if (n > 0)
						{
							mic.Read(buffer, n);
							measure(buffer, n, ref peak, ref recorded);
							foreach (List<byte[]> packet in encoder.Add(buffer, n))
								send(packet);
						}
						if (!held)
						{
							mic.Stop();
							n = Math.Min(mic.Available, buffer.Length);
							if (n > 0)
							{
								mic.Read(buffer, n);
								measure(buffer, n, ref peak, ref recorded);
								foreach (List<byte[]> packet in encoder.Add(buffer, n))
									send(packet);
							}
							List<byte[]> last = encoder.Flush();
							if (last != null)
								send(last);
							talking = false;
							cue(false);
							System.Diagnostics.Trace.WriteLine("Voice chat: sent " + recorded + " samples, loudest " + peak + ", " + (usingUdp ? "over UDP" : "over the game connection"));
							if (recorded == 0 && !warnedSilent)
							{
								warnedSilent = true;
								SapiSpeech.speak("Your microphone didn't record anything. " + micPermissionHint(), SapiSpeech.SpeakFlag.interruptable);
							}
							else if (recorded >= VoiceFormat.SampleRate / 2 && peak < silentPeak && !warnedSilent)
							{
								warnedSilent = true;
								SapiSpeech.speak("Your microphone is only sending silence. " + micPermissionHint(), SapiSpeech.SpeakFlag.interruptable);
							}
						}
					}
					foreach (VoicePlayer p in talkers.Values)
						p.Tick();
				}
				catch (Exception e)
				{
					System.Diagnostics.Trace.WriteLine("Voice chat error: " + e.Message);
				}
				Thread.Sleep(10);
			}
			mic?.Dispose();
			cues?.Dispose();
			cues = null;
		}

		/// <summary>A recording whose loudest sample stays under this is treated as silence (out of 32767).</summary>
		private const int silentPeak = 20;

		private static void measure(short[] samples, int count, ref int peak, ref int recorded)
		{
			for (int i = 0; i < count; i++)
			{
				int v = Math.Abs((int)samples[i]);
				if (v > peak)
					peak = v;
			}
			recorded += count;
		}

		/// <summary>
		/// Where to look when the microphone gives nothing but silence, which is what the system does when the game
		/// isn't allowed to use it.
		/// </summary>
		private static String micPermissionHint()
		{
			if (OperatingSystem.IsWindows())
				return "Check that Windows lets desktop apps use the microphone, under Settings, Privacy and security, Microphone, and that the right microphone is chosen under Audio devices in Options.";
			if (OperatingSystem.IsMacOS())
				return "Check that 3D Velocity is allowed to use the microphone, under System Settings, Privacy and Security, Microphone, and that the right microphone is chosen under Audio devices in Options.";
			if (OperatingSystem.IsAndroid())
				return "Check that the microphone isn't blocked in Android's quick settings, and that no other app is using it.";
			return "Check that the microphone isn't muted and that the right one is chosen under Audio devices in Options.";
		}

		private static void send(List<byte[]> frames)
		{
			ushort seq = sequence++;
			UdpClient u = udp;
			if (u != null && usingUdp)
			{
				using (MemoryStream m = new MemoryStream())
				{
					BinaryWriter w = new BinaryWriter(m);
					w.Write(udpVoice);
					w.Write(token);
					w.Write(seq);
					writeFrames(w, frames);
					w.Flush();
					try
					{
						u.Send(m.GetBuffer(), (int)m.Length);
						return;
					}
					catch (Exception e) when (e is SocketException || e is ObjectDisposedException)
					{
						// Fall back to the game connection.
					}
				}
			}
			MemoryStream payload = new MemoryStream();
			BinaryWriter pw = new BinaryWriter(payload);
			pw.Write(seq);
			writeFrames(pw, frames);
			pw.Flush();
			Client.sendData(CSCommon.buildCMDString(CSCommon.cmd_voice, payload));
		}

		/// <summary>
		/// Voice over the game connection works but lags and stutters whenever the connection is busy, so say once
		/// (per run of the game) if UDP hasn't got through 20 seconds after connecting.
		/// </summary>
		private static void warnIfNoUdp()
		{
			if (warnedNoUdp || usingUdp || DateTime.UtcNow - startedAt < TimeSpan.FromSeconds(20))
				return;
			warnedNoUdp = true;
			System.Diagnostics.Trace.WriteLine("Voice chat: no UDP reply from the server; using the game connection.");
			SapiSpeech.speak("Voice chat can't reach the server over UDP, so it is going through the game connection and may lag. The server needs its game port open for UDP as well as TCP.", SapiSpeech.SpeakFlag.none);
		}

		/// <summary>
		/// Says hello over UDP every few seconds until the server answers, then now and then to keep the way open
		/// through the player's router.
		/// </summary>
		private static void sendHelloIfDue()
		{
			UdpClient u = udp;
			if (u == null)
				return;
			TimeSpan interval = usingUdp ? keepAliveInterval : helloInterval;
			if (DateTime.UtcNow - lastHello < interval)
				return;
			lastHello = DateTime.UtcNow;
			byte[] hello = new byte[10];
			hello[0] = udpHello;
			BitConverter.GetBytes(token).CopyTo(hello, 1);
			hello[9] = (byte)(usingUdp ? 1 : 0); // Until its answers arrive, the server sends us voice over the game connection.
			try
			{
				u.Send(hello, hello.Length);
			}
			catch (Exception e) when (e is SocketException || e is ObjectDisposedException)
			{
				if (!loggedHelloError)
				{
					loggedHelloError = true;
					System.Diagnostics.Trace.WriteLine("Voice chat: UDP hello failed: " + e.Message);
				}
			}
		}

		private static void receiveUdp()
		{
			IPEndPoint from = new IPEndPoint(IPAddress.Any, 0);
			while (running)
			{
				UdpClient u = udp;
				if (u == null)
					return;
				byte[] data;
				try
				{
					data = u.Receive(ref from);
				}
				catch (SocketException)
				{
					Thread.Sleep(100); // Usually "port unreachable" while the server's UDP is blocked; keep trying.
					continue;
				}
				catch (ObjectDisposedException)
				{
					return;
				}
				if (data.Length == 0)
					continue;
				bool first = !usingUdp;
				lastUdpReply = DateTime.UtcNow;
				if (first)
					lastHello = DateTime.MinValue; // Tell the server at once that its answers arrive.
				if (data[0] != udpVoice)
					continue;
				try
				{
					using (BinaryReader r = new BinaryReader(new MemoryStream(data, 1, data.Length - 1)))
					{
						ushort seq = r.ReadUInt16();
						String tag = r.ReadString();
						receive(tag, seq, readFrames(r));
					}
				}
				catch (Exception e)
				{
					System.Diagnostics.Trace.WriteLine("Ignored a bad voice packet: " + e.Message);
				}
			}
		}

		/// <summary>
		/// A short beep: high when the microphone turns on, lower when it turns off.
		/// </summary>
		private static void cue(bool on)
		{
			IStreamVoice c = cues;
			if (c == null)
				return;
			int samples = VoiceFormat.SampleRate * 60 / 1000;
			double frequency = on ? 1200 : 800;
			byte[] tone = new byte[samples * 2];
			for (int i = 0; i < samples; i++)
			{
				double fade = Math.Min(1.0, Math.Min(i, samples - i) / (VoiceFormat.SampleRate * 0.005));
				short v = (short)(Math.Sin(2 * Math.PI * frequency * i / VoiceFormat.SampleRate) * 6000 * fade);
				tone[i * 2] = (byte)v;
				tone[i * 2 + 1] = (byte)(v >> 8);
			}
			try
			{
				c.StopAndFlush();
				c.Submit(new List<byte[]> { tone });
				c.Start();
			}
			catch (Exception)
			{
			}
		}
	}
}
