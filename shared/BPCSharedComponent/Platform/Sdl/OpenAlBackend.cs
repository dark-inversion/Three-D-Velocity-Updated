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
using System.Runtime.InteropServices;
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
	///
	/// With the "Headphone 3D audio" option (HRTF), a mono sound also gets a third source that OpenAL Soft
	/// positions with HRTF. When the game positions the sound in 3D, that source plays instead of the two
	/// direct ones, at the same distance level X3DAudio would give it, so loudness and fading stay as they were
	/// and only the sense of direction changes (front, behind, above and below become audible). Panned,
	/// stereo, music and menu sounds keep playing exactly as without the option.
	/// </summary>
	public sealed unsafe class OpenAlBackend : IAudioBackend
	{
		// OpenAL Soft allows 256 sources unless asked for more; each loaded sound uses two or four.
		private const int maxSources = 8192;
		internal readonly object sync = new object();
		private IntPtr device, context;
		private readonly bool loopback;
		private readonly bool headphone3D;
		private readonly string outputDevice;
		private readonly int loopbackRate;
		private readonly float[] channelVolumes = { 1f, 1f, 1f, 1f, 1f };
		private readonly HashSet<OpenAlSoundVoice> voices = new HashSet<OpenAlSoundVoice>();
		private readonly HashSet<OpenAlStreamVoice> streams = new HashSet<OpenAlStreamVoice>();
		// Never lock sync inside it: a sound is released to it with sync held.
		private readonly SoundCache<SharedBuffers> files;
		private Vector3 listenerFront, listenerTop, listenerPosition;
		private Thread watcher;
		private volatile bool disposed;
		// The output device went away (ALC_EXT_disconnect) and hasn't been reopened yet.
		private volatile bool deviceLost;
		private long nextDeviceCheck;
		private const int deviceCheckMilliseconds = 1000, reopenRetryMilliseconds = 3000;

		/// <summary>
		/// How loud a sound positioned with HRTF plays, relative to the distance level X3DAudio gives it.
		/// X3DAudio splits a sound between the speakers (half on each side when it is ahead), while HRTF plays it
		/// in both ears at once, so it is scaled to keep the overall loudness about the same as without HRTF.
		/// The platform tests measure this against the classic mix.
		/// </summary>
		internal const float HeadphoneLevel = 1.2f;

		/// <summary>
		/// Plays through the default output device, mixed like XAudio2.
		/// </summary>
		public OpenAlBackend() : this(false)
		{
		}

		/// <summary>
		/// Plays through the default output device.
		/// </summary>
		/// <param name="headphone3D">True to position mono 3D sounds with HRTF (the "Headphone 3D audio" option).</param>
		/// <param name="outputDevice">The name of the output device to use (see <see cref="GetOutputDevices"/>), or null for the system default.</param>
		public OpenAlBackend(bool headphone3D, string outputDevice = null)
		{
			this.headphone3D = headphone3D;
			this.outputDevice = outputDevice;
			files = newCache();
		}

		/// <summary>
		/// Renders into memory instead of a device, for tests: call <see cref="Render"/> to get the mix.
		/// </summary>
		/// <param name="sampleRate">The output sample rate.</param>
		/// <param name="headphone3D">True to position mono 3D sounds with HRTF.</param>
		public OpenAlBackend(int sampleRate, bool headphone3D = false)
		{
			loopback = true;
			loopbackRate = sampleRate;
			this.headphone3D = headphone3D;
			files = newCache();
		}

		private SoundCache<SharedBuffers> newCache()
		{
			return new SoundCache<SharedBuffers>(name => new SharedBuffers(WavFile.Load(name), headphone3D));
		}

		/// <summary>
		/// True if the "Headphone 3D audio" option was asked for.
		/// </summary>
		public bool Headphone3D
		{
			get { return headphone3D; }
		}

		/// <summary>
		/// True once the device is open and OpenAL Soft reports that HRTF is actually in use.
		/// </summary>
		public bool HrtfActive { get; private set; }

		/// <summary>
		/// The name of the HRTF data set in use, or null.
		/// </summary>
		public string HrtfName { get; private set; }

		/// <summary>
		/// Stops all sound where it is, or carries on, when the game goes to the background on a phone.
		/// </summary>
		public void Suspend(bool suspended)
		{
			lock (sync)
			{
				if (device == IntPtr.Zero || disposed)
					return;
				if (suspended)
					AL.alcDevicePauseSOFT(device);
				else
					AL.alcDeviceResumeSOFT(device);
			}
		}

		private float masterLevel = 1;

		/// <summary>
		/// The level of all sound together, from 0 (silent, though everything goes on playing) to 1. For a phone, where
		/// other apps may need to be heard for a moment.
		/// </summary>
		public float MasterLevel
		{
			get { return masterLevel; }
			set
			{
				lock (sync)
				{
					if (context == IntPtr.Zero || disposed || value == masterLevel)
						return;
					masterLevel = value;
					AL.alListenerf(AL.GAIN, value);
				}
			}
		}

		public void Initialize()
		{
			if (context != IntPtr.Zero)
				return; // Already opened (the platform may open it early to check that it works).
			AL.EnsureLoaded();
			if (loopback)
			{
				device = AL.alcLoopbackOpenDeviceSOFT(null);
				if (device == IntPtr.Zero)
					throw new InvalidOperationException("OpenAL Soft could not open a loopback device.");
				int* attributes = stackalloc int[] {
					AL.ALC_FREQUENCY, loopbackRate,
					AL.ALC_FORMAT_CHANNELS_SOFT, AL.ALC_STEREO_SOFT,
					AL.ALC_FORMAT_TYPE_SOFT, AL.ALC_FLOAT_SOFT,
					AL.ALC_HRTF_SOFT, headphone3D ? 1 : 0,
					AL.ALC_MONO_SOURCES, maxSources,
					AL.ALC_STEREO_SOURCES, 0,
					0
				};
				context = AL.alcCreateContext(device, attributes);
			}
			else
			{
				string specifier = OpenAlDevices.OutputSpecifier(outputDevice);
				if (specifier != null)
				{
					byte[] name = System.Text.Encoding.UTF8.GetBytes(specifier + "\0");
					fixed (byte* n = name)
						device = AL.alcOpenDevice(n);
				}
				if (device == IntPtr.Zero) // The chosen device is gone or wasn't set: use the system default.
					device = AL.alcOpenDevice(null);
				if (device == IntPtr.Zero)
					throw new InvalidOperationException("No sound output device could be opened.");
				// Plain stereo output, without HRTF: the levels are worked out the way XAudio2 does it.
				// With the headphone option, HRTF stereo output: only the sources the game positions use it.
				int* attributes = stackalloc int[] {
					AL.ALC_HRTF_SOFT, headphone3D ? 1 : 0,
					AL.ALC_OUTPUT_MODE_SOFT, headphone3D ? AL.ALC_STEREO_HRTF_SOFT : AL.ALC_STEREO_BASIC_SOFT,
					AL.ALC_MONO_SOURCES, maxSources,
					AL.ALC_STEREO_SOURCES, 0,
					0
				};
				context = AL.alcCreateContext(device, attributes);
			}
			if (context == IntPtr.Zero || AL.alcMakeContextCurrent(context) == 0)
				throw new InvalidOperationException("OpenAL Soft could not create a sound context.");
			if (headphone3D)
			{
				// The game's distance fading is applied by this class, the X3DAudio way; OpenAL only adds direction.
				AL.alDistanceModel(AL.NONE);
				int status = 0;
				AL.alcGetIntegerv(device, AL.ALC_HRTF_STATUS_SOFT, 1, &status);
				HrtfActive = status == AL.ALC_HRTF_ENABLED_SOFT;
				IntPtr name = AL.alcGetString(device, AL.ALC_HRTF_SPECIFIER_SOFT);
				HrtfName = HrtfActive && name != IntPtr.Zero ? System.Runtime.InteropServices.Marshal.PtrToStringUTF8(name) : null;
			}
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
			lock (sync)
			{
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
			SharedBuffers shared = files.Acquire(fileName); // before the lock, which everything that makes sound waits for
			lock (sync)
			{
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
			lock (sync)
			{
				SharedBuffers shared = new SharedBuffers(wave, headphone3D) { Unshared = true };
				OpenAlSoundVoice v = new OpenAlSoundVoice(this, shared, channel, notificationsSupport);
				voices.Add(v);
				return v;
			}
		}

		internal void Release(OpenAlSoundVoice v, SharedBuffers shared)
		{
			voices.Remove(v);
			if (shared.Unshared)
				shared.Free();
			else
				files.Release(shared);
		}

		public void Preload(IEnumerable<string> fileNames)
		{
			files.Preload(fileNames);
		}

		public void FreeUnusedSounds()
		{
			files.FreeIdle();
		}

		internal void Release(OpenAlStreamVoice s)
		{
			streams.Remove(s);
		}

		public IStreamVoice CreateStream(AudioChannel channel, int sampleRate, int channels)
		{
			lock (sync)
			{
				OpenAlStreamVoice s = new OpenAlStreamVoice(this, channel, sampleRate, channels);
				streams.Add(s);
				return s;
			}
		}

		public void ResetListener()
		{
			lock (sync)
			{
				listenerFront = new Vector3(0, 0, 1);
				listenerTop = new Vector3(0, 1, 0);
				listenerPosition = Vector3.Zero;
			}
		}

		public void SetListenerOrientation(float frontX, float frontY, float frontZ, float topX, float topY, float topZ)
		{
			lock (sync)
			{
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

		public void Apply3D(ISoundVoice sound, float x, float y, float z, float vx, float vy, float vz, Sound3DFlags flags, float level)
		{
			OpenAlSoundVoice v = (OpenAlSoundVoice)sound;
			lock (sync)
			{
				if ((flags & Sound3DFlags.volume) == Sound3DFlags.volume)
				{
					Vector3 emitter = new Vector3(x, y, z);
					if (v.HasSpatialSource)
						v.SetSpatial(X3DAudioMath.Attenuation(listenerPosition, emitter) * level * HeadphoneLevel,
							X3DAudioMath.ToOpenAlDirection(listenerPosition, listenerFront, listenerTop, emitter));
					else
					{
						float[] m = X3DAudioMath.CalculateStereoMatrix(listenerPosition, listenerFront, listenerTop, emitter, v.Channels);
						for (int i = 0; i < m.Length; i++)
							m[i] *= level;
						v.SetOutputMatrix(m);
					}
				}
				// Doppler: X3DAudio's factor is always 1 for the game's emitters, and the Windows code multiplies
				// the pitch by it, so there is nothing to do.
			}
		}

		public void SetPan(ISoundVoice sound, float pan)
		{
			OpenAlSoundVoice v = (OpenAlSoundVoice)sound;
			// The same levels the Windows code sets for stereo speakers (XAudio2Backend.SetPan).
			float[] m = PanLevels.Calculate(v.Channels, 2, new[] { 0 }, new[] { 1 }, pan);
			lock (sync)
				v.SetOutputMatrix(m);
		}

		public void SetVolume(AudioChannel channel, float volume)
		{
			lock (sync)
			{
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

		public IList<string> GetOutputDevices()
		{
			return OpenAlDevices.Outputs();
		}

		/// <summary>
		/// Fires StreamEnd for sounds that finished playing by themselves, like XAudio2's voice callback does.
		/// </summary>
		private void watch()
		{
			List<OpenAlSoundVoice> ended = new List<OpenAlSoundVoice>();
			while (!disposed)
			{
				if (!loopback && Environment.TickCount64 >= nextDeviceCheck)
				{
					nextDeviceCheck = Environment.TickCount64 + (deviceLost ? reopenRetryMilliseconds : deviceCheckMilliseconds);
					checkDevice();
				}
				lock (sync)
				{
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

		/// <summary>
		/// True while the output device is gone and the backend is waiting to reopen it.
		/// </summary>
		public bool DeviceLost
		{
			get { return deviceLost; }
		}

		/// <summary>
		/// Notices when the output device goes away (the PC slept, the monitor with the speakers turned off,
		/// headphones were unplugged) and reopens it, or the default device, without losing any sounds.
		/// OpenAL Soft stops every source when its device disconnects; the looping ones are started again.
		/// </summary>
		private void checkDevice()
		{
			int connected = 1;
			lock (sync)
			{
				if (disposed || device == IntPtr.Zero)
					return;
				AL.alcGetIntegerv(device, AL.ALC_CONNECTED, 1, &connected);
			}
			if (connected != 0)
				return;
			if (!deviceLost)
			{
				deviceLost = true;
				System.Diagnostics.Trace.WriteLine("Sound device lost (OpenAL disconnect). Reopening it.");
				AudioDeviceEvents.RaiseLost();
			}
			if (!reopen())
				return;
			lock (sync)
			{
				foreach (OpenAlSoundVoice v in voices)
					v.ResumeAfterReopen();
				foreach (OpenAlStreamVoice s in streams)
					s.Service();
			}
			deviceLost = false;
			System.Diagnostics.Trace.WriteLine("Sound device reopened.");
			AudioDeviceEvents.RaiseRestored();
		}

		/// <summary>
		/// Moves the context to the chosen device, or the default one, with alcReopenDeviceSOFT
		/// (ALC_SOFT_reopen_device, OpenAL Soft 1.22 and later). Sources and buffers are kept.
		/// </summary>
		private bool reopen()
		{
			lock (sync)
			{
				if (disposed || device == IntPtr.Zero)
					return false;
				IntPtr proc;
				fixed (byte* n = System.Text.Encoding.ASCII.GetBytes("alcReopenDeviceSOFT\0"))
					proc = AL.alcGetProcAddress(device, n);
				if (proc == IntPtr.Zero)
				{
					System.Diagnostics.Trace.WriteLine("This OpenAL can't reopen a lost sound device.");
					return false;
				}
				delegate* unmanaged[Cdecl]<IntPtr, byte*, int*, byte> reopenDevice = (delegate* unmanaged[Cdecl]<IntPtr, byte*, int*, byte>)proc;
				int* attributes = stackalloc int[] {
					AL.ALC_HRTF_SOFT, headphone3D ? 1 : 0,
					AL.ALC_OUTPUT_MODE_SOFT, headphone3D ? AL.ALC_STEREO_HRTF_SOFT : AL.ALC_STEREO_BASIC_SOFT,
					AL.ALC_MONO_SOURCES, maxSources,
					AL.ALC_STEREO_SOURCES, 0,
					0
				};
				string specifier = OpenAlDevices.OutputSpecifier(outputDevice);
				if (specifier != null)
				{
					fixed (byte* n = System.Text.Encoding.UTF8.GetBytes(specifier + "\0"))
					{
						if (reopenDevice(device, n, attributes) != 0)
							return true;
					}
				}
				// The chosen device is gone (or none was chosen): the system default.
				return reopenDevice(device, null, attributes) != 0;
			}
		}

		public void Dispose()
		{
			disposed = true;
			lock (sync)
			{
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
	///
	/// The two are the same samples with silence in between (0 a 0 b 0 c 0): read from the start they are on the right,
	/// and from the second number on the left. So both buffers play from one block of memory, where OpenAL can play from
	/// the game's memory (AL_EXT_STATIC_BUFFER, which OpenAL Soft has); otherwise each keeps its own copy.
	/// </summary>
	internal sealed unsafe class SharedBuffers : ICachedSound
	{
		public readonly int Channels;
		public readonly uint[] Left, Right;
		/// <summary>
		/// For a mono sound with the headphone option: the samples as a mono buffer, which OpenAL positions with HRTF. Otherwise 0.
		/// </summary>
		public readonly uint Mono;
		/// <summary>True if it was made from samples rather than a file, so a single voice owns it.</summary>
		public bool Unshared;
		// The memory the buffers of each source channel play from; null where OpenAL made its own copies.
		private readonly IntPtr[] samples;

		public long Bytes { get; private set; }

		public SharedBuffers(WavFile wave, bool headphone3D)
		{
			int frames = wave.Frames;
			if (headphone3D && wave.Channels == 1)
			{
				uint buffer;
				AL.alGenBuffers(1, &buffer);
				fixed (short* p = wave.Samples)
					AL.alBufferData(buffer, AL.FORMAT_MONO16, p, frames * 2, wave.SampleRate);
				Mono = buffer;
				Bytes += frames * 2L;
			}
			Channels = wave.Channels;
			Left = new uint[Channels];
			Right = new uint[Channels];
			samples = new IntPtr[Channels];
			int size = frames * 4;
			for (int c = 0; c < Channels; c++)
			{
				short* spread = (short*)NativeMemory.Alloc((nuint)size + 2);
				fixed (short* w = wave.Samples)
				{
					short* from = w + c;
					short* to = spread;
					for (int f = 0; f < frames; f++, from += Channels)
					{
						*to++ = 0;
						*to++ = *from;
					}
					*to = 0;
				}
				uint left, right;
				AL.alGenBuffers(1, &left);
				AL.alGenBuffers(1, &right);
				Left[c] = left;
				Right[c] = right;
				if (playFrom(left, spread + 1, size, wave.SampleRate) && playFrom(right, spread, size, wave.SampleRate))
				{
					samples[c] = (IntPtr)spread;
					Bytes += size + 2;
				}
				else
				{
					AL.alBufferData(left, AL.FORMAT_STEREO16, spread + 1, size, wave.SampleRate);
					AL.alBufferData(right, AL.FORMAT_STEREO16, spread, size, wave.SampleRate);
					NativeMemory.Free(spread);
					Bytes += size * 2L;
				}
			}
		}

		/// <summary>Makes a buffer play straight from our memory. Returns false if this OpenAL can't.</summary>
		private static bool playFrom(uint buffer, short* data, int size, int rate)
		{
			if (size == 0 || AL.BufferDataStatic == null)
				return false;
			AL.BufferDataStatic(buffer, AL.FORMAT_STEREO16, data, size, rate);
			int set = 0;
			AL.alGetBufferi(buffer, AL.SIZE, &set);
			return set == size;
		}

		public void Free()
		{
			fixed (uint* l = Left)
				AL.alDeleteBuffers(Left.Length, l);
			fixed (uint* r = Right)
				AL.alDeleteBuffers(Right.Length, r);
			if (Mono != 0)
			{
				uint m = Mono;
				AL.alDeleteBuffers(1, &m);
			}
			// Only now that no buffer plays from it.
			foreach (IntPtr p in samples)
				NativeMemory.Free((void*)p);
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
		// sources[destination * Channels + source], like the matrix; then the HRTF source, if there is one.
		private readonly uint[] sources;
		private readonly bool hasSpatial;
		private bool spatial; // True while the HRTF source plays instead of the direct ones.
		private float spatialLevel;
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
			hasSpatial = buffers.Mono != 0;
			sources = new uint[buffers.Channels * 2 + (hasSpatial ? 1 : 0)];
			fixed (uint* s = sources)
				AL.alGenSources(sources.Length, s);
			if (hasSpatial)
			{
				uint source = sources[sources.Length - 1];
				AL.alSourcei(source, AL.BUFFER, (int)buffers.Mono);
				AL.alSourcei(source, AL.SOURCE_RELATIVE, 1);
				AL.alSourcef(source, AL.ROLLOFF_FACTOR, 0f);
				AL.alSourcef(source, AL.MAX_GAIN, 64f);
				AL.alSource3f(source, AL.POSITION, 0f, 0f, -1f);
			}
			for (int d = 0; d < 2; d++)
			{
				for (int c = 0; c < Channels; c++)
				{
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
			spatial = false;
			UpdateGains();
		}

		/// <summary>
		/// True if this sound can be positioned with HRTF (a mono sound, with the headphone option on).
		/// </summary>
		public bool HasSpatialSource
		{
			get { return hasSpatial; }
		}

		/// <summary>
		/// Plays the sound through its HRTF source from now on, until the next <see cref="SetOutputMatrix"/>.
		/// Call with the backend's lock held.
		/// </summary>
		/// <param name="level">The level before the voice and channel volumes.</param>
		/// <param name="direction">Where the sound is, relative to the listener, in OpenAL's coordinates.</param>
		public void SetSpatial(float level, Vector3 direction)
		{
			spatial = true;
			spatialLevel = level;
			AL.alSource3f(sources[sources.Length - 1], AL.POSITION, direction.X, direction.Y, direction.Z);
			UpdateGains();
		}

		public void UpdateGains()
		{
			float scale = volume * backend.ChannelVolume(Channel);
			for (int i = 0; i < matrix.Length; i++)
				AL.alSourcef(sources[i], AL.GAIN, spatial ? 0f : Math.Max(0f, matrix[i] * scale));
			if (hasSpatial)
				AL.alSourcef(sources[sources.Length - 1], AL.GAIN, spatial ? Math.Max(0f, spatialLevel * scale) : 0f);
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
			lock (backend.sync)
			{
				if (loop && !looping)
				{
					looping = true; // Sticks, like the AudioBuffer's LoopCount on Windows.
					foreach (uint s in sources)
						AL.alSourcei(s, AL.LOOPING, 1);
				}
				fixed (uint* s = sources)
				{
					if (restart)
					{
						AL.alSourceStopv(sources.Length, s);
						AL.alSourceRewindv(sources.Length, s);
						hasBuffer = true;
					}
					else if (state == AL.STOPPED)
					{
						if (looping)
						{
							// A looping sound only stops when the sound device disconnects (Stop pauses): start it again.
							AL.alSourceRewindv(sources.Length, s);
							hasBuffer = true;
						}
						else
						{
							hasBuffer = false; // Played out: XAudio2 would have nothing left to play.
						}
					}
					// alSourcePlay restarts a source that is already playing, but XAudio2's Start leaves a
					// playing voice alone. The game calls play on its engine sounds every frame, so only
					// start sources that aren't playing.
					if (hasBuffer && (restart || state != AL.PLAYING))
						AL.alSourcePlayv(sources.Length, s);
				}
				wasPlaying = hasBuffer;
			}
		}

		public void Stop()
		{
			lock (backend.sync)
			{
				if (state == AL.PLAYING)
				{
					fixed (uint* s = sources)
						AL.alSourcePausev(sources.Length, s);
				}
			}
		}

		public int BuffersQueued
		{
			get
			{
				lock (backend.sync)
				{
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
				lock (backend.sync)
				{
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
				lock (backend.sync)
				{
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
			// A looping sound never plays out; if it is stopped, the device disconnected and it resumes on reopen.
			if (!wasPlaying || looping)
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

		/// <summary>
		/// Starts a looping sound again after the device was reopened; OpenAL Soft stopped it when the device went away.
		/// Called by the backend with the lock held.
		/// </summary>
		public void ResumeAfterReopen()
		{
			if (disposed || !looping || !wasPlaying || state != AL.STOPPED)
				return;
			fixed (uint* s = sources)
			{
				AL.alSourceRewindv(sources.Length, s);
				AL.alSourcePlayv(sources.Length, s);
			}
			hasBuffer = true;
		}

		public void Dispose()
		{
			lock (backend.sync)
			{
				if (disposed)
					return;
				disposed = true;
				fixed (uint* s = sources)
				{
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
			lock (backend.sync)
			{
				freeProcessed();
				// A source that ran out of data is STOPPED, and OpenAL counts anything queued on a stopped source as
				// already played, so it would be thrown away unheard. Rewind it to the initial state first.
				if (get(AL.SOURCE_STATE) == AL.STOPPED)
				{
					uint s = source;
					AL.alSourceRewindv(1, &s);
				}
				foreach (byte[] piece in pieces)
				{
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
			if (st != AL.PLAYING && get(AL.BUFFERS_QUEUED) - get(AL.BUFFERS_PROCESSED) > 0)
			{
				if (st == AL.STOPPED)
					freeProcessed();
				AL.alSourcePlay(source);
			}
		}

		private short[] toStereo(byte[] piece)
		{
			int samples = piece.Length / 2;
			if (channels == 2)
			{
				short[] s = new short[samples];
				Buffer.BlockCopy(piece, 0, s, 0, samples * 2);
				return s;
			}
			int frames = samples / channels;
			short[] stereo = new short[frames * 2];
			for (int f = 0; f < frames; f++)
			{
				if (channels == 1)
				{
					short v = BitConverter.ToInt16(piece, f * 2);
					stereo[f * 2] = v;
					stereo[f * 2 + 1] = v;
				}
				else
				{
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
			for (int i = 0; i < processed; i++)
			{
				uint buffer;
				AL.alSourceUnqueueBuffers(source, 1, &buffer);
				AL.alDeleteBuffers(1, &buffer);
			}
		}

		public void Start()
		{
			lock (backend.sync)
			{
				started = true;
				// Don't restart a stream that is already playing (alSourcePlay would).
				if (get(AL.BUFFERS_QUEUED) > 0 && get(AL.SOURCE_STATE) != AL.PLAYING)
					AL.alSourcePlay(source);
			}
		}

		public void StopAndFlush()
		{
			lock (backend.sync)
			{
				started = false;
				AL.alSourceStop(source);
				freeProcessed();
				// Back to the initial state: on a stopped source OpenAL counts newly queued pieces as already played.
				uint s = source;
				AL.alSourceRewindv(1, &s);
			}
		}

		public void Dispose()
		{
			lock (backend.sync)
			{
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
