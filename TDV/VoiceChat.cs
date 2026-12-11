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
		private const byte udpHello = 1, udpVoice = 2;
		private static readonly TimeSpan helloInterval = TimeSpan.FromSeconds(5);
		private static readonly TimeSpan keepAliveInterval = TimeSpan.FromSeconds(15);
		private static readonly TimeSpan udpTimeout = TimeSpan.FromSeconds(40);

		private static readonly object sync = new object();
		private static Thread thread, udpThread;
		private static volatile bool running;
		private static ulong token;
		private static UdpClient udp;
		private static DateTime lastUdpReply = DateTime.MinValue, lastHello = DateTime.MinValue;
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

		/// <summary>
		/// True while voice is getting through to the server over UDP.
		/// </summary>
		public static bool usingUdp
		{
			get { return DateTime.UtcNow - lastUdpReply < udpTimeout; }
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
			lock (sync) {
				token = voiceToken;
				sequence = 0;
				lastUdpReply = DateTime.MinValue;
				lastHello = DateTime.MinValue;
				try {
					udp = new UdpClient(server.AddressFamily);
					udp.Connect(server);
				}
				catch (SocketException e) {
					System.Diagnostics.Trace.WriteLine("Voice chat UDP unavailable, using TCP: " + e.Message);
					udp = null;
				}
				running = true;
				thread = new Thread(run) { IsBackground = true, Name = "Voice chat" };
				thread.Start();
				if (udp != null) {
					udpThread = new Thread(receiveUdp) { IsBackground = true, Name = "Voice chat UDP" };
					udpThread.Start();
				}
			}
		}

		/// <summary>
		/// Stops voice chat, for instance when leaving the server.
		/// </summary>
		public static void stop()
		{
			Thread t;
			lock (sync) {
				if (!running)
					return;
				running = false;
				t = thread;
				try {
					udp?.Close();
				}
				catch (Exception) {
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
			try {
				VoicePlayer p = talkers.GetOrAdd(senderTag, _ => new VoicePlayer(PlatformServices.Audio, AudioChannel.alwaysLoud));
				p.Receive(seq, frames);
			}
			catch (Exception e) {
				System.Diagnostics.Trace.WriteLine("Voice chat playback error: " + e.Message);
			}
		}

		/// <summary>
		/// Reads the frames of a voice packet: a byte count, then for each a ushort length and the Opus bytes.
		/// </summary>
		public static List<byte[]> readFrames(BinaryReader r)
		{
			int count = r.ReadByte();
			List<byte[]> frames = new List<byte[]>(count);
			for (int i = 0; i < count; i++) {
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
			foreach (byte[] f in frames) {
				w.Write((ushort)f.Length);
				w.Write(f);
			}
		}

		private static void run()
		{
			OpenAlCapture mic = null;
			VoiceEncoder encoder = new VoiceEncoder();
			short[] buffer = new short[VoiceFormat.SampleRate];
			bool talking = false, warnedNoMic = false;
			try {
				cues = PlatformServices.Audio.CreateStream(AudioChannel.alwaysLoud, VoiceFormat.SampleRate, 1);
			}
			catch (Exception) {
				cues = null;
			}
			while (running) {
				try {
					sendHelloIfDue();
					bool held = DXInput.isKeyHeldDown(pushToTalkKey, false);
					if (held && !talking) {
						if (mic == null) {
							try {
								// Opened on first use: on a Mac this is when the system asks for microphone permission.
								mic = new OpenAlCapture(AudioSettings.Current?.InputDevice, VoiceFormat.SampleRate);
							}
							catch (Exception e) {
								if (!warnedNoMic)
									SapiSpeech.speak("No microphone could be opened, so you can listen but not talk. You can choose a microphone under Audio devices in Options.", SapiSpeech.SpeakFlag.interruptable);
								warnedNoMic = true;
								System.Diagnostics.Trace.WriteLine("Voice chat: " + e.Message);
							}
						}
						if (mic != null) {
							mic.Start();
							talking = true;
							cue(true);
						}
					}
					if (talking) {
						int n = Math.Min(mic.Available, buffer.Length);
						if (n > 0) {
							mic.Read(buffer, n);
							foreach (List<byte[]> packet in encoder.Add(buffer, n))
								send(packet);
						}
						if (!held) {
							mic.Stop();
							n = Math.Min(mic.Available, buffer.Length);
							if (n > 0) {
								mic.Read(buffer, n);
								foreach (List<byte[]> packet in encoder.Add(buffer, n))
									send(packet);
							}
							List<byte[]> last = encoder.Flush();
							if (last != null)
								send(last);
							talking = false;
							cue(false);
						}
					}
					foreach (VoicePlayer p in talkers.Values)
						p.Tick();
				}
				catch (Exception e) {
					System.Diagnostics.Trace.WriteLine("Voice chat error: " + e.Message);
				}
				Thread.Sleep(10);
			}
			mic?.Dispose();
			cues?.Dispose();
			cues = null;
		}

		private static void send(List<byte[]> frames)
		{
			ushort seq = sequence++;
			UdpClient u = udp;
			if (u != null && usingUdp) {
				using (MemoryStream m = new MemoryStream()) {
					BinaryWriter w = new BinaryWriter(m);
					w.Write(udpVoice);
					w.Write(token);
					w.Write(seq);
					writeFrames(w, frames);
					w.Flush();
					try {
						u.Send(m.GetBuffer(), (int)m.Length);
						return;
					}
					catch (Exception e) when (e is SocketException || e is ObjectDisposedException) {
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
			byte[] hello = new byte[9];
			hello[0] = udpHello;
			BitConverter.GetBytes(token).CopyTo(hello, 1);
			try {
				u.Send(hello, hello.Length);
			}
			catch (Exception e) when (e is SocketException || e is ObjectDisposedException) {
			}
		}

		private static void receiveUdp()
		{
			IPEndPoint from = new IPEndPoint(IPAddress.Any, 0);
			while (running) {
				UdpClient u = udp;
				if (u == null)
					return;
				byte[] data;
				try {
					data = u.Receive(ref from);
				}
				catch (SocketException) {
					Thread.Sleep(100); // Usually "port unreachable" while the server's UDP is blocked; keep trying.
					continue;
				}
				catch (ObjectDisposedException) {
					return;
				}
				if (data.Length == 0)
					continue;
				lastUdpReply = DateTime.UtcNow;
				if (data[0] != udpVoice)
					continue;
				try {
					using (BinaryReader r = new BinaryReader(new MemoryStream(data, 1, data.Length - 1))) {
						ushort seq = r.ReadUInt16();
						String tag = r.ReadString();
						receive(tag, seq, readFrames(r));
					}
				}
				catch (Exception e) {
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
			for (int i = 0; i < samples; i++) {
				double fade = Math.Min(1.0, Math.Min(i, samples - i) / (VoiceFormat.SampleRate * 0.005));
				short v = (short)(Math.Sin(2 * Math.PI * frequency * i / VoiceFormat.SampleRate) * 6000 * fade);
				tone[i * 2] = (byte)v;
				tone[i * 2 + 1] = (byte)(v >> 8);
			}
			try {
				c.StopAndFlush();
				c.Submit(new List<byte[]> { tone });
				c.Start();
			}
			catch (Exception) {
			}
		}
	}
}
