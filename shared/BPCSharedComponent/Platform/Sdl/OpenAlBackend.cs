/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Platform layer added for the cross-platform port (2026).
*/
using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Threading;

namespace BPCSharedComponent.Platform.Sdl
{
	/// <summary>
	/// Sound through OpenAL Soft, set up to mix exactly like the Windows version's XAudio2:
	/// every voice has an XAudio2-style output matrix (levels from each source channel to the left and right
	/// speakers), the four channels have their own volumes, and positioned sounds get the levels X3DAudio
	/// would give them (see <see cref="X3DAudioMath"/>). OpenAL's own 3D positioning is not used.
	///
	/// A matrix entry is played by its own OpenAL source, with the "direct channels" option so OpenAL doesn't
	/// pan it: the source plays a stereo buffer holding one source channel on one side and silence on the other.
	/// A mono sound therefore uses two sources, started together, and a stereo sound four.
	/// </summary>
	public sealed unsafe class OpenAlBackend : IAudioBackend
	{
		// OpenAL Soft allows 256 sources unless asked for more; each loaded sound uses two or four.
		private const int maxSources = 8192;
		internal readonly object sync = new object();
		private IntPtr device, context;
		private readonly bool loopback;
		private readonly int loopbackRate;
		private readonly float[] channelVolumes = { 1f, 1f, 1f, 1f };
		private readonly HashSet<OpenAlSoundVoice> voices = new HashSet<OpenAlSoundVoice>();
		private readonly HashSet<OpenAlStreamVoice> streams = new HashSet<OpenAlStreamVoice>();
		private readonly Dictionary<string, SharedBuffers> bufferCache = new Dictionary<string, SharedBuffers>();
		private Vector3 listenerFront, listenerTop, listenerPosition;
		private Thread watcher;
		private volatile bool disposed;

		/// <summary>
		/// Plays through the default output device.
		/// </summary>
		public OpenAlBackend()
		{
		}

		/// <summary>
		/// Renders into memory instead of a device, for tests: call <see cref="Render"/> to get the mix.
		/// </summary>
		/// <param name="sampleRate">The output sample rate.</param>
		public OpenAlBackend(int sampleRate)
		{
			loopback = true;
			loopbackRate = sampleRate;
		}

		public void Initialize()
		{
			if (loopback) {
				device = AL.alcLoopbackOpenDeviceSOFT(null);
				if (device == IntPtr.Zero)
					throw new InvalidOperationException("OpenAL Soft could not open a loopback device.");
				int* attributes = stackalloc int[] {
					AL.ALC_FREQUENCY, loopbackRate,
					AL.ALC_FORMAT_CHANNELS_SOFT, AL.ALC_STEREO_SOFT,
					AL.ALC_FORMAT_TYPE_SOFT, AL.ALC_FLOAT_SOFT,
					AL.ALC_HRTF_SOFT, 0,
					AL.ALC_MONO_SOURCES, maxSources,
					AL.ALC_STEREO_SOURCES, 0,
					0
				};
				context = AL.alcCreateContext(device, attributes);
			} else {
				device = AL.alcOpenDevice(null);
				if (device == IntPtr.Zero)
					throw new InvalidOperationException("No sound output device could be opened.");
				// Plain stereo output, without HRTF: the levels are worked out the way XAudio2 does it.
				int* attributes = stackalloc int[] {
					AL.ALC_HRTF_SOFT, 0,
					AL.ALC_OUTPUT_MODE_SOFT, AL.ALC_STEREO_BASIC_SOFT,
					AL.ALC_MONO_SOURCES, maxSources,
					AL.ALC_STEREO_SOURCES, 0,
					0
				};
				context = AL.alcCreateContext(device, attributes);
			}
			if (context == IntPtr.Zero || AL.alcMakeContextCurrent(context) == 0)
				throw new InvalidOperationException("OpenAL Soft could not create a sound context.");
			ResetListener();
			watcher = new Thread(watch) { IsBackground = true, Name = "Sound end watcher" };
			watcher.Start();
		}

		/// <summary>
		/// Renders the next frames of the mix (loopback mode only): interleaved stereo floats.
		/// </summary>
		public void Render(float[] destination, int frames)
		{
			if (!loopback)
				throw new InvalidOperationException("Render only works on a loopback backend.");
			lock (sync) {
				fixed (float* d = destination)
					AL.alcRenderSamplesSOFT(device, d, frames);
			}
		}

		internal float ChannelVolume(AudioChannel channel)
		{
			return channelVolumes[(int)channel];
		}

		public ISoundVoice LoadSound(string fileName, AudioChannel channel, bool notificationsSupport)
		{
			lock (sync) {
				string key = Path.GetFullPath(fileName);
				if (!bufferCache.TryGetValue(key, out SharedBuffers shared)) {
					shared = new SharedBuffers(WavFile.Load(fileName), key);
					bufferCache.Add(key, shared);
				}
				shared.References++;
				OpenAlSoundVoice v = new OpenAlSoundVoice(this, shared, channel, notificationsSupport);
				voices.Add(v);
				return v;
			}
		}

		/// <summary>
		/// Loads samples that are already in memory (for tests).
		/// </summary>
		public ISoundVoice LoadSound(WavFile wave, AudioChannel channel, bool notificationsSupport)
		{
			lock (sync) {
				SharedBuffers shared = new SharedBuffers(wave, null);
				shared.References++;
				OpenAlSoundVoice v = new OpenAlSoundVoice(this, shared, channel, notificationsSupport);
				voices.Add(v);
				return v;
			}
		}

		internal void Release(OpenAlSoundVoice v, SharedBuffers shared)
		{
			voices.Remove(v);
			if (--shared.References == 0) {
				if (shared.Key != null)
					bufferCache.Remove(shared.Key);
				shared.Delete();
			}
		}

		internal void Release(OpenAlStreamVoice s)
		{
			streams.Remove(s);
		}

		public IStreamVoice CreateStream(AudioChannel channel, int sampleRate, int channels)
		{
			lock (sync) {
				OpenAlStreamVoice s = new OpenAlStreamVoice(this, channel, sampleRate, channels);
				streams.Add(s);
				return s;
			}
		}

		public void ResetListener()
		{
			lock (sync) {
				listenerFront = new Vector3(0, 0, 1);
				listenerTop = new Vector3(0, 1, 0);
				listenerPosition = Vector3.Zero;
			}
		}

		public void SetListenerOrientation(float frontX, float frontY, float frontZ, float topX, float topY, float topZ)
		{
			lock (sync) {
				listenerFront = new Vector3(frontX, frontY, frontZ);
				listenerTop = new Vector3(topX, topY, topZ);
			}
		}

		public void SetListenerPosition(float x, float y, float z)
		{
			lock (sync)
				listenerPosition = new Vector3(x, y, z);
		}

		public void SetListenerVelocity(float x, float y, float z)
		{
			// Velocity only matters for Doppler, which X3DAudio never applies for the game (see X3DAudioMath).
		}

		public void Apply3D(ISoundVoice sound, float x, float y, float z, float vx, float vy, float vz, Sound3DFlags flags)
		{
			OpenAlSoundVoice v = (OpenAlSoundVoice)sound;
			lock (sync) {
				if ((flags & Sound3DFlags.volume) == Sound3DFlags.volume)
					v.SetOutputMatrix(X3DAudioMath.CalculateStereoMatrix(listenerPosition, listenerFront, listenerTop, new Vector3(x, y, z), v.Channels));
				// Doppler: X3DAudio's factor is always 1 for the game's emitters, and the Windows code multiplies
				// the pitch by it, so there is nothing to do.
			}
		}

		public void SetPan(ISoundVoice sound, float pan)
		{
			OpenAlSoundVoice v = (OpenAlSoundVoice)sound;
			// The same levels the Windows code sets for stereo speakers (XAudio2Backend.SetPan).
			float[] outputMatrix = new float[8];
			outputMatrix[0] = 0.5f - pan / 2;
			outputMatrix[1] = 0.5f + pan / 2;
			float[] m = new float[v.Channels * 2];
			Array.Copy(outputMatrix, m, Math.Min(m.Length, outputMatrix.Length));
			lock (sync)
				v.SetOutputMatrix(m);
		}

		public void SetVolume(AudioChannel channel, float volume)
		{
			lock (sync) {
				channelVolumes[(int)channel] = volume;
				foreach (OpenAlSoundVoice v in voices)
					if (v.Channel == channel)
						v.UpdateGains();
				foreach (OpenAlStreamVoice s in streams)
					if (s.Channel == channel)
						s.UpdateGain();
			}
		}

		public float GetVolume(AudioChannel channel)
		{
			lock (sync)
				return channelVolumes[(int)channel];
		}

		/// <summary>
		/// Fires StreamEnd for sounds that finished playing by themselves, like XAudio2's voice callback does.
		/// </summary>
		private void watch()
		{
			List<OpenAlSoundVoice> ended = new List<OpenAlSoundVoice>();
			while (!disposed) {
				lock (sync) {
					foreach (OpenAlSoundVoice v in voices)
						if (v.CheckEnded())
							ended.Add(v);
					foreach (OpenAlStreamVoice s in streams)
						s.Service();
				}
				foreach (OpenAlSoundVoice v in ended)
					v.RaiseStreamEnd();
				ended.Clear();
				Thread.Sleep(5);
			}
		}

		public void Dispose()
		{
			disposed = true;
			lock (sync) {
				AL.alcMakeContextCurrent(IntPtr.Zero);
				if (context != IntPtr.Zero)
					AL.alcDestroyContext(context);
				if (device != IntPtr.Zero)
					AL.alcCloseDevice(device);
				context = device = IntPtr.Zero;
			}
		}
	}

	/// <summary>
	/// One wave file's OpenAL buffers, shared by every voice that loads the same file:
	/// for each source channel, a stereo buffer with it on the left and one with it on the right.
	/// </summary>
	internal sealed unsafe class SharedBuffers
	{
		public readonly int Channels;
		public readonly uint[] Left, Right;
		public readonly string Key;
		public int References;

		public SharedBuffers(WavFile wave, string key)
		{
			Key = key;
			Channels = wave.Channels;
			Left = new uint[Channels];
			Right = new uint[Channels];
			int frames = wave.Frames;
			short[] stereo = new short[frames * 2];
			for (int c = 0; c < Channels; c++) {
				for (int side = 0; side < 2; side++) {
					Array.Clear(stereo, 0, stereo.Length);
					for (int f = 0; f < frames; f++)
						stereo[f * 2 + side] = wave.Samples[f * Channels + c];
					uint buffer;
					AL.alGenBuffers(1, &buffer);
					fixed (short* p = stereo)
						AL.alBufferData(buffer, AL.FORMAT_STEREO16, p, stereo.Length * 2, wave.SampleRate);
					if (side == 0)
						Left[c] = buffer;
					else
						Right[c] = buffer;
				}
			}
		}

		public void Delete()
		{
			fixed (uint* l = Left)
				AL.alDeleteBuffers(Left.Length, l);
			fixed (uint* r = Right)
				AL.alDeleteBuffers(Right.Length, r);
		}
	}

	/// <summary>
	/// A loaded wave file, behaving like an XAudio2 source voice with one submitted buffer.
	/// </summary>
	internal sealed unsafe class OpenAlSoundVoice : ISoundVoice
	{
		// XAudio2 clamps frequency ratios to this range; the game's sounds were created with a maximum of 5.
		private const float minimumRatio = 1f / 1024f;
		private const float maximumRatio = 5f;

		private readonly OpenAlBackend backend;
		private readonly SharedBuffers buffers;
		private readonly bool notifications;
		// sources[destination * Channels + source], like the matrix.
		private readonly uint[] sources;
		private float[] matrix;
		private float volume = 1f;
		private float ratio = 1f;
		private bool looping;
		private bool hasBuffer; // Like XAudio2: false until the buffer is submitted, and again once it has played out.
		private bool wasPlaying;
		private bool disposed;

		public event Action StreamEnd;

		public int Channels
		{
			get { return buffers.Channels; }
		}

		public AudioChannel Channel { get; }

		public OpenAlSoundVoice(OpenAlBackend backend, SharedBuffers buffers, AudioChannel channel, bool notifications)
		{
			this.backend = backend;
			this.buffers = buffers;
			this.notifications = notifications;
			Channel = channel;
			sources = new uint[buffers.Channels * 2];
			fixed (uint* s = sources)
				AL.alGenSources(sources.Length, s);
			for (int d = 0; d < 2; d++) {
				for (int c = 0; c < Channels; c++) {
					uint source = sources[d * Channels + c];
					AL.alSourcei(source, AL.BUFFER, (int)(d == 0 ? buffers.Left[c] : buffers.Right[c]));
					AL.alSourcei(source, AL.DIRECT_CHANNELS_SOFT, 1);
					AL.alSourcei(source, AL.SOURCE_RELATIVE, 1);
					AL.alSourcef(source, AL.ROLLOFF_FACTOR, 0f);
					AL.alSourcef(source, AL.MAX_GAIN, 64f);
				}
			}
			matrix = X3DAudioMath.DefaultStereoMatrix(Channels);
			UpdateGains();
		}

		/// <summary>
		/// Sets the levels from each source channel to each speaker: matrix[destination * Channels + source].
		/// Call with the backend's lock held.
		/// </summary>
		public void SetOutputMatrix(float[] m)
		{
			matrix = m;
			UpdateGains();
		}

		public void UpdateGains()
		{
			float scale = volume * backend.ChannelVolume(Channel);
			for (int i = 0; i < sources.Length; i++)
				AL.alSourcef(sources[i], AL.GAIN, Math.Max(0f, matrix[i] * scale));
		}

		private int state
		{
			get
			{
				int st;
				AL.alGetSourcei(sources[0], AL.SOURCE_STATE, &st);
				return st;
			}
		}

		public void Play(bool restart, bool loop)
		{
			lock (backend.sync) {
				if (loop && !looping) {
					looping = true; // Sticks, like the AudioBuffer's LoopCount on Windows.
					foreach (uint s in sources)
						AL.alSourcei(s, AL.LOOPING, 1);
				}
				fixed (uint* s = sources) {
					if (restart) {
						AL.alSourceStopv(sources.Length, s);
						AL.alSourceRewindv(sources.Length, s);
						hasBuffer = true;
					} else if (state == AL.STOPPED) {
						hasBuffer = false; // Played out: XAudio2 would have nothing left to play.
					}
					if (hasBuffer)
						AL.alSourcePlayv(sources.Length, s);
				}
				wasPlaying = hasBuffer;
			}
		}

		public void Stop()
		{
			lock (backend.sync) {
				if (state == AL.PLAYING) {
					fixed (uint* s = sources)
						AL.alSourcePausev(sources.Length, s);
				}
			}
		}

		public int BuffersQueued
		{
			get
			{
				lock (backend.sync) {
					int st = state;
					return (st == AL.PLAYING || st == AL.PAUSED || (st == AL.INITIAL && hasBuffer)) ? 1 : 0;
				}
			}
		}

		public float FrequencyRatio
		{
			get { lock (backend.sync) return ratio; }
			set
			{
				lock (backend.sync) {
					ratio = Math.Clamp(value, minimumRatio, maximumRatio);
					foreach (uint s in sources)
						AL.alSourcef(s, AL.PITCH, ratio);
				}
			}
		}

		public float Volume
		{
			get { lock (backend.sync) return volume; }
			set
			{
				lock (backend.sync) {
					volume = value;
					UpdateGains();
				}
			}
		}

		/// <summary>
		/// Called by the backend's watcher with the lock held. True once when the sound has just played out.
		/// </summary>
		public bool CheckEnded()
		{
			if (!wasPlaying)
				return false;
			if (state != AL.STOPPED)
				return false;
			wasPlaying = false;
			hasBuffer = false;
			return notifications;
		}

		public void RaiseStreamEnd()
		{
			StreamEnd?.Invoke();
		}

		public void Dispose()
		{
			lock (backend.sync) {
				if (disposed)
					return;
				disposed = true;
				fixed (uint* s = sources) {
					AL.alSourceStopv(sources.Length, s);
					AL.alDeleteSources(sources.Length, s);
				}
				backend.Release(this, buffers);
			}
		}
	}

	/// <summary>
	/// A voice fed 16-bit PCM in pieces, behaving like an XAudio2 source voice: it keeps playing as more data arrives.
	/// Mono data plays on both speakers at full level and stereo data left to left and right to right,
	/// which is XAudio2's default matrix.
	/// </summary>
	internal sealed unsafe class OpenAlStreamVoice : IStreamVoice
	{
		private readonly OpenAlBackend backend;
		private readonly int sampleRate, channels;
		private uint source;
		private bool started;
		private bool disposed;

		public AudioChannel Channel { get; }

		public OpenAlStreamVoice(OpenAlBackend backend, AudioChannel channel, int sampleRate, int channels)
		{
			this.backend = backend;
			this.sampleRate = sampleRate;
			this.channels = channels;
			Channel = channel;
			uint s;
			AL.alGenSources(1, &s);
			source = s;
			AL.alSourcei(source, AL.DIRECT_CHANNELS_SOFT, 1);
			AL.alSourcei(source, AL.SOURCE_RELATIVE, 1);
			AL.alSourcef(source, AL.ROLLOFF_FACTOR, 0f);
			AL.alSourcef(source, AL.MAX_GAIN, 64f);
			UpdateGain();
		}

		public void UpdateGain()
		{
			AL.alSourcef(source, AL.GAIN, backend.ChannelVolume(Channel));
		}

		private int get(int param)
		{
			int v;
			AL.alGetSourcei(source, param, &v);
			return v;
		}

		public int BuffersQueued
		{
			get
			{
				lock (backend.sync)
					return get(AL.BUFFERS_QUEUED) - get(AL.BUFFERS_PROCESSED);
			}
		}

		public void Submit(IList<byte[]> pieces)
		{
			lock (backend.sync) {
				freeProcessed();
				foreach (byte[] piece in pieces) {
					short[] stereo = toStereo(piece);
					uint buffer;
					AL.alGenBuffers(1, &buffer);
					fixed (short* p = stereo)
						AL.alBufferData(buffer, AL.FORMAT_STEREO16, p, stereo.Length * 2, sampleRate);
					AL.alSourceQueueBuffers(source, 1, &buffer);
				}
				Service();
			}
		}

		/// <summary>
		/// Keeps a started voice playing: OpenAL stops a source that runs out of data, XAudio2 doesn't.
		/// Called with the lock held.
		/// </summary>
		public void Service()
		{
			if (!started || disposed)
				return;
			int st = get(AL.SOURCE_STATE);
			if (st != AL.PLAYING && get(AL.BUFFERS_QUEUED) - get(AL.BUFFERS_PROCESSED) > 0) {
				if (st == AL.STOPPED)
					freeProcessed();
				AL.alSourcePlay(source);
			}
		}

		private short[] toStereo(byte[] piece)
		{
			int samples = piece.Length / 2;
			if (channels == 2) {
				short[] s = new short[samples];
				Buffer.BlockCopy(piece, 0, s, 0, samples * 2);
				return s;
			}
			int frames = samples / channels;
			short[] stereo = new short[frames * 2];
			for (int f = 0; f < frames; f++) {
				if (channels == 1) {
					short v = BitConverter.ToInt16(piece, f * 2);
					stereo[f * 2] = v;
					stereo[f * 2 + 1] = v;
				} else {
					// More than two channels: XAudio2's default sends the first two to left and right.
					stereo[f * 2] = BitConverter.ToInt16(piece, (f * channels) * 2);
					stereo[f * 2 + 1] = BitConverter.ToInt16(piece, (f * channels + 1) * 2);
				}
			}
			return stereo;
		}

		private void freeProcessed()
		{
			int processed = get(AL.BUFFERS_PROCESSED);
			for (int i = 0; i < processed; i++) {
				uint buffer;
				AL.alSourceUnqueueBuffers(source, 1, &buffer);
				AL.alDeleteBuffers(1, &buffer);
			}
		}

		public void Start()
		{
			lock (backend.sync) {
				started = true;
				if (get(AL.BUFFERS_QUEUED) > 0)
					AL.alSourcePlay(source);
			}
		}

		public void StopAndFlush()
		{
			lock (backend.sync) {
				started = false;
				AL.alSourceStop(source);
				freeProcessed();
			}
		}

		public void Dispose()
		{
			lock (backend.sync) {
				if (disposed)
					return;
				StopAndFlush();
				disposed = true;
				uint s = source;
				AL.alDeleteSources(1, &s);
				backend.Release(this);
			}
		}
	}
}
