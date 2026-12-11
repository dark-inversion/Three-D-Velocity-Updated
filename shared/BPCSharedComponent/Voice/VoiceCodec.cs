/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Voice chat added for the cross-platform port (2026).
*/
using System;
using System.Collections.Generic;
using BPCSharedComponent.Platform;
using Concentus;
using Concentus.Enums;

namespace BPCSharedComponent.Voice
{
	/// <summary>
	/// The voice chat format: 16 kHz mono speech, compressed with Opus in 20 ms frames, three frames to a packet.
	/// At 20 kbit/s that is about 3 KB a second for each person talking.
	/// </summary>
	public static class VoiceFormat
	{
		public const int SampleRate = 16000;
		public const int FrameSamples = SampleRate / 50; // 20 ms
		public const int FramesPerPacket = 3;
		public const int Bitrate = 20000;
		public const int MaxFrameBytes = 1275;
	}

	/// <summary>
	/// Turns microphone samples into packets of Opus frames.
	/// </summary>
	public sealed class VoiceEncoder
	{
		private readonly IOpusEncoder encoder;
		private readonly short[] frame = new short[VoiceFormat.FrameSamples];
		private int frameFill;
		private readonly List<byte[]> pending = new List<byte[]>();
		private readonly byte[] output = new byte[VoiceFormat.MaxFrameBytes];

		public VoiceEncoder()
		{
			encoder = OpusCodecFactory.CreateEncoder(VoiceFormat.SampleRate, 1, OpusApplication.OPUS_APPLICATION_VOIP);
			encoder.Bitrate = VoiceFormat.Bitrate;
			encoder.Complexity = 5;
			encoder.SignalType = OpusSignal.OPUS_SIGNAL_VOICE;
		}

		/// <summary>
		/// Adds recorded samples. Returns the packets that are now complete (each a list of frames), possibly none.
		/// </summary>
		public List<List<byte[]>> Add(short[] samples, int count)
		{
			List<List<byte[]>> packets = new List<List<byte[]>>();
			int i = 0;
			while (i < count) {
				int n = Math.Min(count - i, frame.Length - frameFill);
				Array.Copy(samples, i, frame, frameFill, n);
				frameFill += n;
				i += n;
				if (frameFill == frame.Length) {
					encodeFrame();
					if (pending.Count == VoiceFormat.FramesPerPacket) {
						packets.Add(new List<byte[]>(pending));
						pending.Clear();
					}
				}
			}
			return packets;
		}

		/// <summary>
		/// Ends a stretch of talking: pads the last frame with silence and returns what is left as a packet, or null.
		/// </summary>
		public List<byte[]> Flush()
		{
			if (frameFill > 0) {
				Array.Clear(frame, frameFill, frame.Length - frameFill);
				frameFill = frame.Length;
				encodeFrame();
			}
			List<byte[]> last = pending.Count > 0 ? new List<byte[]>(pending) : null;
			pending.Clear();
			encoder.ResetState();
			return last;
		}

		private void encodeFrame()
		{
			int length = encoder.Encode(frame, VoiceFormat.FrameSamples, output, output.Length);
			byte[] packet = new byte[length];
			Array.Copy(output, packet, length);
			pending.Add(packet);
			frameFill = 0;
		}
	}

	/// <summary>
	/// Plays one person's voice: decodes their frames and feeds them to a sound stream, keeping a little
	/// in hand (about 100 ms) so that uneven arrival over the network doesn't cut the sound up.
	/// </summary>
	public sealed class VoicePlayer : IDisposable
	{
		/// <summary>How long to collect before starting to play.</summary>
		public const int StartDelayMs = 100;
		/// <summary>If more than this much is waiting (the network caught up in a burst), the oldest is dropped.</summary>
		public const int MaxQueuedFrames = 25; // 500 ms
		/// <summary>A gap this long ends a stretch of talking, so the next one starts fresh.</summary>
		public const int SilenceMs = 400;

		private readonly IOpusDecoder decoder;
		private readonly IStreamVoice stream;
		private readonly short[] pcm = new short[VoiceFormat.FrameSamples];
		private readonly object sync = new object();
		private bool playing;
		private ushort expected; // The sequence number of the next packet.
		private DateTime firstArrival, lastArrival;
		private bool disposed;

		public VoicePlayer(IAudioBackend audio, AudioChannel channel)
		{
			decoder = OpusCodecFactory.CreateDecoder(VoiceFormat.SampleRate, 1);
			stream = audio.CreateStream(channel, VoiceFormat.SampleRate, 1);
		}

		/// <summary>
		/// True while this person's voice is playing or about to.
		/// </summary>
		public bool Talking
		{
			get
			{
				lock (sync)
					return !disposed && (DateTime.UtcNow - lastArrival).TotalMilliseconds < SilenceMs;
			}
		}

		/// <summary>
		/// Adds a packet of frames that arrived from the network, with its sequence number.
		/// Late or repeated packets are dropped, and a few missing ones are covered by Opus's loss concealment.
		/// </summary>
		public void Receive(ushort sequence, IList<byte[]> frames)
		{
			Receive(sequence, frames, DateTime.UtcNow);
		}

		public void Receive(ushort sequence, IList<byte[]> frames, DateTime now)
		{
			lock (sync) {
				if (disposed)
					return;
				if ((now - lastArrival).TotalMilliseconds > SilenceMs) {
					// A new stretch of talking.
					stream.StopAndFlush();
					playing = false;
					decoder.ResetState();
					firstArrival = now;
					expected = sequence;
				}
				int missing = (short)(sequence - expected);
				if (missing < 0)
					return; // Arrived late, after the packets that followed it, or twice.
				expected = (ushort)(sequence + 1);
				lastArrival = now;
				if (stream.BuffersQueued + frames.Count > MaxQueuedFrames) {
					// Too far behind: skip ahead rather than lag further.
					stream.StopAndFlush();
					playing = false;
					firstArrival = now;
				}
				List<byte[]> pieces = new List<byte[]>(frames.Count);
				if (missing > 0 && missing <= 3) {
					// Lost on the way: let Opus fill the gap with a smooth guess instead of a click.
					for (int i = 0; i < missing * VoiceFormat.FramesPerPacket; i++) {
						int concealed = decoder.Decode(ReadOnlySpan<byte>.Empty, pcm, VoiceFormat.FrameSamples, false);
						if (concealed > 0) {
							byte[] piece = new byte[concealed * 2];
							Buffer.BlockCopy(pcm, 0, piece, 0, piece.Length);
							pieces.Add(piece);
						}
					}
				}
				foreach (byte[] f in frames) {
					int samples;
					try {
						samples = decoder.Decode(f, pcm, VoiceFormat.FrameSamples, false);
					} catch (Exception) {
						continue; // A damaged frame: leave it out.
					}
					if (samples <= 0)
						continue;
					byte[] piece = new byte[samples * 2];
					Buffer.BlockCopy(pcm, 0, piece, 0, piece.Length);
					pieces.Add(piece);
				}
				if (pieces.Count > 0)
					stream.Submit(pieces);
				Tick(now);
			}
		}

		/// <summary>
		/// Starts playing once enough has been collected. Call often (every 10 ms or so).
		/// </summary>
		public void Tick()
		{
			Tick(DateTime.UtcNow);
		}

		public void Tick(DateTime now)
		{
			lock (sync) {
				if (disposed || playing)
					return;
				if (stream.BuffersQueued > 0 && (now - firstArrival).TotalMilliseconds >= StartDelayMs) {
					stream.Start();
					playing = true;
				}
			}
		}

		/// <summary>
		/// How many 20 ms pieces are waiting to be played.
		/// </summary>
		public int QueuedFrames
		{
			get { lock (sync) return disposed ? 0 : stream.BuffersQueued; }
		}

		/// <summary>
		/// True once playback has started for the current stretch of talking.
		/// </summary>
		public bool Playing
		{
			get { lock (sync) return playing; }
		}

		public void Dispose()
		{
			lock (sync) {
				if (disposed)
					return;
				disposed = true;
				stream.Dispose();
			}
		}
	}
}
