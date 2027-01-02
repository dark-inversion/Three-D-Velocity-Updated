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
using System.Threading;
using SharpDX;
using SharpDX.Multimedia;
using SharpDX.X3DAudio;
using SharpDX.XAudio2;

namespace BPCSharedComponent.Platform.Windows
{
	/// <summary>
	/// Sound through XAudio2 and X3DAudio (SharpDX). This is the code the game always used, moved here from DSound
	/// and ExtendedAudioBuffer.
	/// </summary>
	public sealed class XAudio2Backend : IAudioBackend
	{
		/// <summary>
		/// Various speaker configurations. The configuration of the system can be gotten from MasteringVoice.ChannelMask.
		/// This enum was built with the help of https://devel.nuclex.org/external/svn/directx/trunk/include/audiodefs.h and the SharpDX MasteringVoice source.
		/// </summary>
		private enum SpeakerConfiguration
		{
			mono = Speakers.FrontCenter,
			stereo = Speakers.FrontLeft | Speakers.FrontRight,
			twoPointOne = Speakers.FrontLeft | Speakers.FrontRight | Speakers.LowFrequency,
			surround = Speakers.FrontLeft | Speakers.FrontRight | Speakers.FrontCenter | Speakers.BackCenter,
			quad = Speakers.FrontLeft | Speakers.FrontRight | Speakers.BackLeft | Speakers.BackRight,
			fourPointOne = Speakers.FrontLeft | Speakers.FrontRight | Speakers.LowFrequency | Speakers.BackLeft | Speakers.BackRight,
			fivePointOne = Speakers.FrontLeft | Speakers.FrontRight | Speakers.FrontCenter | Speakers.LowFrequency | Speakers.BackLeft | Speakers.BackRight,
			// SharpDX doesn't define constants for leftOfCenter and rightOfCenter. These constants were obtained from https://devel.nuclex.org/external/svn/directx/trunk/include/audiodefs.h
			sevenPointOne = Speakers.FrontLeft | Speakers.FrontRight | Speakers.FrontCenter | Speakers.LowFrequency | Speakers.BackLeft | Speakers.BackRight | 0x00000040 | 0x00000080,
			fivePointOneSurround = Speakers.FrontLeft | Speakers.FrontRight | Speakers.FrontCenter | Speakers.LowFrequency | Speakers.SideLeft | Speakers.SideRight,
			sevenPointOneSurround = Speakers.FrontLeft | Speakers.FrontRight | Speakers.FrontCenter | Speakers.LowFrequency | Speakers.BackLeft | Speakers.BackRight | Speakers.SideLeft | Speakers.SideRight
		}

		// Each channel has its own XAudio2 engine and mastering voice, as the game always did.
		private XAudio2 mainSoundDevice, musicDevice, alwaysLoudDevice, cutScenesDevice, menuDevice;
		private MasteringVoice mainMasteringVoice, musicMasteringVoice, alwaysLoudMasteringVoice, cutScenesMasteringVoice, menuMasteringVoice;
		private X3DAudio x3DAudio;
		private Listener listener;
		// Set once the engines are freed at shutdown. A menu thread may still be fading the music then;
		// the freed voices would throw, so volume calls do nothing from that point on.
		private volatile bool disposed;

		private readonly string outputDevice;
		private string outputDeviceId;

		// Guards the engines and mastering voices, which are replaced when the sound device is lost (see recover).
		// Always taken before a voice's own lock, never after it.
		internal readonly object sync = new object();
		// Every sound and stream that is loaded, so they can be moved to new engines when the device comes back.
		private readonly HashSet<XAudio2SoundVoice> sounds = new HashSet<XAudio2SoundVoice>();
		private readonly HashSet<XAudio2StreamVoice> streams = new HashSet<XAudio2StreamVoice>();
		// Wave files already read from disk, by full path, shared by every sound loaded from the same file. A file
		// no sound is using any more is kept (see idleWaves) so the next missile or hit doesn't read it again.
		private readonly Dictionary<string, SharedWave> waveCache = new Dictionary<string, SharedWave>(StringComparer.OrdinalIgnoreCase);
		// The cached files no sound is using, least recently used first, and how many bytes they hold.
		private readonly LinkedList<SharedWave> idleWaves = new LinkedList<SharedWave>();
		private long idleBytes;
		// Guards waveCache, idleWaves and the counts in each SharedWave. Never held while reading a file, and never
		// taken together with sync.
		private readonly object cacheLock = new object();

		/// <summary>
		/// How much wave data may stay in memory with no sound using it. Past this the files unused for longest are freed.
		/// </summary>
		private const long maxIdleBytes = 64L * 1024 * 1024;
		// The channel volumes the game set, put back on new mastering voices.
		private readonly float[] channelVolumes = { 1f, 1f, 1f, 1f, 1f };
		// True while the engines are dead: XAudio2 stops for good when its device goes away (the PC sleeps, a monitor
		// or TV with the speakers turns off, headphones are unplugged, a Bluetooth headset drops). Everything goes
		// silent until the engines are made again, so a watcher thread does that.
		private volatile bool lost;
		private readonly AutoResetEvent lostSignal = new AutoResetEvent(false);
		private Thread recoveryThread;

		/// <summary>
		/// How long to wait between tries to reopen a lost sound device.
		/// </summary>
		private const int retryMilliseconds = 3000;

		/// <summary>
		/// Plays through the system's default output device.
		/// </summary>
		public XAudio2Backend() : this(null)
		{
		}

		/// <summary>
		/// Plays through the named output device (see <see cref="GetOutputDevices"/>), or the system default if it is null or not found.
		/// </summary>
		public XAudio2Backend(string outputDevice)
		{
			this.outputDevice = outputDevice;
		}

		public void Initialize()
		{
			lock (sync)
			{
				outputDeviceId = WindowsAudioDevices.OutputId(outputDevice);
				createEngines();
				ResetListener();
			}
			recoveryThread = new Thread(watchForLostDevice) { IsBackground = true, Name = "Sound device watcher" };
			recoveryThread.Start();
		}

		/// <summary>
		/// True while the sound device is lost and the game is waiting for it to come back.
		/// </summary>
		public bool DeviceLost
		{
			get { return lost; }
		}

		/// <summary>
		/// Makes the five engines and their mastering voices. Throws if no output device can be opened;
		/// anything made before that is freed again.
		/// </summary>
		private void createEngines()
		{
			try
			{
				mainSoundDevice = newEngine();
				mainMasteringVoice = master(mainSoundDevice);
				x3DAudio = new X3DAudio((Speakers)mainMasteringVoice.ChannelMask);
				musicDevice = newEngine();
				musicMasteringVoice = master(musicDevice);
				alwaysLoudDevice = newEngine();
				alwaysLoudMasteringVoice = master(alwaysLoudDevice);
				cutScenesDevice = newEngine();
				cutScenesMasteringVoice = master(cutScenesDevice);
				menuDevice = newEngine();
				menuMasteringVoice = master(menuDevice);
			}
			catch (Exception)
			{
				freeEngines();
				throw;
			}
			for (int i = 0; i < channelVolumes.Length; i++)
				masteringVoice((AudioChannel)i).SetVolume(channelVolumes[i]);
		}

		private XAudio2 newEngine()
		{
			XAudio2 engine = new XAudio2();
			engine.CriticalError += onCriticalError;
			return engine;
		}

		/// <summary>
		/// Frees the engines and mastering voices, ignoring errors from ones whose device is already gone.
		/// </summary>
		private void freeEngines()
		{
			foreach (IDisposable d in new IDisposable[] { mainMasteringVoice, musicMasteringVoice, alwaysLoudMasteringVoice, cutScenesMasteringVoice, menuMasteringVoice })
			{
				try
				{
					d?.Dispose();
				}
				catch (Exception)
				{
				}
			}
			foreach (XAudio2 engine in new[] { mainSoundDevice, musicDevice, alwaysLoudDevice, cutScenesDevice, menuDevice })
			{
				if (engine == null)
					continue;
				try
				{
					engine.CriticalError -= onCriticalError;
					engine.StopEngine();
					engine.Dispose();
				}
				catch (Exception)
				{
				}
			}
			mainMasteringVoice = musicMasteringVoice = alwaysLoudMasteringVoice = cutScenesMasteringVoice = menuMasteringVoice = null;
			mainSoundDevice = musicDevice = alwaysLoudDevice = cutScenesDevice = menuDevice = null;
		}

		/// <summary>
		/// XAudio2 calls this on its own thread when the device is lost. The engine can't be freed from here,
		/// so the watcher thread does the work.
		/// </summary>
		private void onCriticalError(object sender, SharpDX.XAudio2.ErrorEventArgs e)
		{
			if (disposed)
				return;
			System.Diagnostics.Trace.WriteLine("Sound device lost (XAudio2 critical error " + e.ErrorCode + "). Reopening it.");
			lost = true;
			lostSignal.Set();
		}

		/// <summary>
		/// Waits for the device to be lost, then makes new engines and moves every sound onto them. If no device can
		/// be opened yet (the monitor with the speakers is still asleep), tries again every few seconds.
		/// </summary>
		private void watchForLostDevice()
		{
			bool announced = false;
			while (!disposed)
			{
				lostSignal.WaitOne(lost ? retryMilliseconds : Timeout.Infinite);
				if (disposed || !lost)
					continue;
				if (!announced)
				{
					announced = true;
					AudioDeviceEvents.RaiseLost();
				}
				if (recover())
				{
					announced = false;
					AudioDeviceEvents.RaiseRestored();
				}
			}
		}

		/// <summary>
		/// Replaces the engines and gives every loaded sound a new voice on them. Returns false if no output device
		/// could be opened yet.
		/// </summary>
		private bool recover()
		{
			List<XAudio2SoundVoice> ended = new List<XAudio2SoundVoice>();
			lock (sync)
			{
				if (disposed)
					return false;
				foreach (XAudio2SoundVoice s in sounds)
					s.Detach();
				foreach (XAudio2StreamVoice s in streams)
					s.Detach();
				freeEngines();
				// The chosen device may have been unplugged for good; then the default one is used.
				outputDeviceId = WindowsAudioDevices.OutputId(outputDevice);
				try
				{
					createEngines();
				}
				catch (Exception e)
				{
					System.Diagnostics.Trace.WriteLine("Sound device still unavailable: " + e.Message);
					return false;
				}
				lost = false;
				int speakerChannels = mainMasteringVoice.VoiceDetails.InputChannelCount;
				foreach (XAudio2SoundVoice s in sounds)
				{
					try
					{
						if (s.Attach(device(s.Channel), speakerChannels))
							ended.Add(s);
					}
					catch (Exception e)
					{
						System.Diagnostics.Trace.WriteLine("Could not move a sound to the new sound device: " + e.Message);
					}
				}
				foreach (XAudio2StreamVoice s in streams)
				{
					try
					{
						s.Attach(device(s.Channel));
					}
					catch (Exception e)
					{
						System.Diagnostics.Trace.WriteLine("Could not move a stream to the new sound device: " + e.Message);
					}
				}
				System.Diagnostics.Trace.WriteLine("Sound device reopened; " + sounds.Count + " sounds and " + streams.Count + " streams moved to it.");
			}
			// Sounds cut off part way would never report their end, and the game may be waiting for that.
			foreach (XAudio2SoundVoice s in ended)
				s.RaiseStreamEnd();
			return true;
		}

		/// <summary>
		/// The mastering voice on the chosen output device, or on the default one if the chosen device can't be opened.
		/// </summary>
		private MasteringVoice master(XAudio2 engine)
		{
			if (outputDeviceId != null)
			{
				try
				{
					return new MasteringVoice(engine, 0, 0, outputDeviceId);
				}
				catch (SharpDXException e)
				{
					System.Diagnostics.Trace.WriteLine("Could not open sound device " + outputDevice + ", using the default: " + e.Message);
					outputDeviceId = null;
				}
			}
			return new MasteringVoice(engine);
		}

		public IList<string> GetOutputDevices()
		{
			List<string> names = new List<string>();
			foreach (WindowsAudioDevices.Device d in WindowsAudioDevices.Outputs())
				names.Add(d.Name);
			return names;
		}

		private XAudio2 device(AudioChannel channel)
		{
			switch (channel)
			{
				case AudioChannel.music:
					return musicDevice;
				case AudioChannel.alwaysLoud:
					return alwaysLoudDevice;
				case AudioChannel.cutScenes:
					return cutScenesDevice;
				case AudioChannel.menu:
					return menuDevice;
				default:
					return mainSoundDevice;
			}
		}

		private MasteringVoice masteringVoice(AudioChannel channel)
		{
			switch (channel)
			{
				case AudioChannel.music:
					return musicMasteringVoice;
				case AudioChannel.alwaysLoud:
					return alwaysLoudMasteringVoice;
				case AudioChannel.cutScenes:
					return cutScenesMasteringVoice;
				case AudioChannel.menu:
					return menuMasteringVoice;
				default:
					return mainMasteringVoice;
			}
		}

		public ISoundVoice LoadSound(string fileName, AudioChannel channel, bool notificationsSupport)
		{
			SharedWave wave = acquireWave(fileName);
			lock (sync)
			{
				XAudio2SoundVoice v = new XAudio2SoundVoice(this, wave, channel, notificationsSupport);
				// While the device is lost there is no engine to play on; the sound gets its voice when it comes back.
				if (!lost)
					v.Attach(device(channel), mainMasteringVoice.VoiceDetails.InputChannelCount);
				sounds.Add(v);
				return v;
			}
		}

		public IStreamVoice CreateStream(AudioChannel channel, int sampleRate, int channels)
		{
			WaveFormat waveFormat = new WaveFormat(sampleRate, 16, channels);
			lock (sync)
			{
				XAudio2StreamVoice s = new XAudio2StreamVoice(this, waveFormat, channel);
				if (!lost)
					s.Attach(device(channel));
				streams.Add(s);
				return s;
			}
		}

		internal void Release(XAudio2SoundVoice v)
		{
			lock (sync)
				sounds.Remove(v);
		}

		/// <summary>
		/// Gives the wave data of a file, reading it from disk only if it isn't in memory already. Each call must be
		/// matched by one <see cref="ReleaseWave"/>.
		/// </summary>
		private SharedWave acquireWave(string fileName)
		{
			string key = Path.GetFullPath(fileName);
			lock (cacheLock)
			{
				SharedWave cached = useCached(key);
				if (cached != null)
					return cached;
			}
			// Read outside the lock, so one slow read doesn't hold up every other sound being loaded.
			SharedWave loaded;
			using (SoundStream stream = new SoundStream(File.OpenRead(fileName)))
				loaded = new SharedWave(key, stream.ToDataStream(), (int)stream.Length, stream.Format);
			lock (cacheLock)
			{
				// Another thread may have read the same file in the meantime; then its copy is the one to share.
				SharedWave cached = useCached(key);
				if (cached != null)
				{
					loaded.Free();
					return cached;
				}
				loaded.References = 1;
				waveCache.Add(key, loaded);
				return loaded;
			}
		}

		/// <summary>
		/// Counts one more sound using a cached file and returns it, or returns null if the file isn't cached.
		/// Called with cacheLock held.
		/// </summary>
		private SharedWave useCached(string key)
		{
			SharedWave wave;
			if (!waveCache.TryGetValue(key, out wave))
				return null;
			if (wave.References++ == 0)
			{
				idleWaves.Remove(wave.IdleNode);
				idleBytes -= wave.Bytes;
			}
			return wave;
		}

		/// <summary>
		/// Called when a sound is done with its wave data, after its voice has been freed (XAudio2 reads the data for
		/// as long as a voice plays it). The data stays in memory for the next sound loaded from the same file.
		/// </summary>
		internal void ReleaseWave(SharedWave wave)
		{
			lock (cacheLock)
			{
				if (--wave.References > 0)
					return;
				idleWaves.AddLast(wave.IdleNode);
				idleBytes += wave.Bytes;
				while (idleBytes > maxIdleBytes && idleWaves.Count > 0)
				{
					SharedWave oldest = idleWaves.First.Value;
					idleWaves.RemoveFirst();
					idleBytes -= oldest.Bytes;
					waveCache.Remove(oldest.Key);
					oldest.Free();
				}
			}
		}

		internal void Release(XAudio2StreamVoice s)
		{
			lock (sync)
				streams.Remove(s);
		}

		public void ResetListener()
		{
			listener = new Listener
			{
				OrientFront = new Vector3(0, 0, 1),
				OrientTop = new Vector3(0, 1, 0),
				Position = new Vector3(0, 0, 0),
				Velocity = new Vector3(0, 0, 0)
			};
		}

		public void SetListenerOrientation(float frontX, float frontY, float frontZ, float topX, float topY, float topZ)
		{
			listener.OrientFront = new Vector3(frontX, frontY, frontZ);
			listener.OrientTop = new Vector3(topX, topY, topZ);
		}

		public void SetListenerPosition(float x, float y, float z)
		{
			listener.Position = new Vector3(x, y, z);
		}

		public void SetListenerVelocity(float x, float y, float z)
		{
			listener.Velocity = new Vector3(x, y, z);
		}

		public void Apply3D(ISoundVoice sound, float x, float y, float z, float vx, float vy, float vz, Sound3DFlags flags, float level)
		{
			XAudio2SoundVoice v = (XAudio2SoundVoice)sound;
			CalculateFlags calculateFlags = 0;
			if ((flags & Sound3DFlags.volume) == Sound3DFlags.volume)
				calculateFlags |= CalculateFlags.Matrix;
			if ((flags & Sound3DFlags.doppler) == Sound3DFlags.doppler)
				calculateFlags |= CalculateFlags.Doppler;
			Emitter emitter = new Emitter
			{
				ChannelCount = 1,
				CurveDistanceScaler = 1.0f,
				OrientFront = new Vector3(0, 0, 1),
				OrientTop = new Vector3(0, 1, 0),
				Position = new Vector3(x, y, z),
				Velocity = new Vector3(vx, vy, vz)
			};
			lock (sync)
			{
				if (lost || disposed)
					return;
				lock (v.sync)
				{
					SourceVoice voice = v.voice;
					if (voice == null)
						return;
					try
					{
						int sourceChannels = voice.VoiceDetails.InputChannelCount;
						int destinationChannels = mainMasteringVoice.VoiceDetails.InputChannelCount;
						DspSettings dspSettings = x3DAudio.Calculate(listener, emitter, calculateFlags, sourceChannels, destinationChannels);
						if ((calculateFlags & CalculateFlags.Matrix) == CalculateFlags.Matrix)
							for (int i = 0; i < dspSettings.MatrixCoefficients.Length; i++)
								dspSettings.MatrixCoefficients[i] *= level;
						voice.SetOutputMatrix(sourceChannels, destinationChannels, dspSettings.MatrixCoefficients);
						v.SaveOutputMatrix(sourceChannels, destinationChannels, dspSettings.MatrixCoefficients);
						if ((calculateFlags & CalculateFlags.Doppler) == CalculateFlags.Doppler)
						{
							voice.GetFrequencyRatio(out float freq);
							voice.SetFrequencyRatio(dspSettings.DopplerFactor * freq);
						}
					}
					catch (SharpDXException)
					{
						// The device went away between the check and the call; the watcher is already on it.
					}
				}
			}
		}

		/// <summary>
		/// This method was written using the guide at https://docs.microsoft.com/en-us/windows/win32/xaudio2/how-to--pan-a-sound
		/// </summary>
		public void SetPan(ISoundVoice sound, float pan)
		{
			XAudio2SoundVoice v = (XAudio2SoundVoice)sound;
			lock (sync)
			{
				if (lost || disposed)
					return;
				lock (v.sync)
				{
					if (v.voice == null)
						return;
					try
					{
						setPan(v, pan);
					}
					catch (SharpDXException)
					{
					}
				}
			}
		}

		private void setPan(XAudio2SoundVoice v, float pan)
		{
			SourceVoice voice = v.voice;
			SpeakerConfiguration mask = (SpeakerConfiguration)mainMasteringVoice.ChannelMask;
			int sourceChannels = voice.VoiceDetails.InputChannelCount;
			int speakers = mainMasteringVoice.VoiceDetails.InputChannelCount;
			// Which speakers are on each side, in the order Windows numbers them.
			int[] left = { }, right = { };
			switch (mask)
			{
				case SpeakerConfiguration.stereo:
				case SpeakerConfiguration.twoPointOne:
				case SpeakerConfiguration.surround:
					left = new[] { 0 };
					right = new[] { 1 };
					break;
				case SpeakerConfiguration.quad:
					left = new[] { 0, 2 };
					right = new[] { 1, 3 };
					break;
				case SpeakerConfiguration.fourPointOne:
					left = new[] { 0, 3 };
					right = new[] { 1, 4 };
					break;
				case SpeakerConfiguration.fivePointOne:
				case SpeakerConfiguration.sevenPointOne:
				case SpeakerConfiguration.fivePointOneSurround:
					left = new[] { 0, 4 };
					right = new[] { 1, 5 };
					break;
				case SpeakerConfiguration.sevenPointOneSurround:
					left = new[] { 0, 4, 6 };
					right = new[] { 1, 5, 7 };
					break;
			}
			float[] outputMatrix = PanLevels.Calculate(sourceChannels, speakers, left, right, pan);
			if (mask == SpeakerConfiguration.mono)
			{ // one speaker plays everything, whatever the pan
				for (int i = 0; i < sourceChannels; i++)
					outputMatrix[i] = 1f / sourceChannels;
			}
			voice.SetOutputMatrix(sourceChannels, speakers, outputMatrix);
			v.SaveOutputMatrix(sourceChannels, speakers, outputMatrix);
		}

		public void SetVolume(AudioChannel channel, float volume)
		{
			lock (sync)
			{
				if (disposed)
					return;
				channelVolumes[(int)channel] = volume;
				if (lost)
					return;
				try
				{
					masteringVoice(channel).SetVolume(volume);
				}
				catch (SharpDXException)
				{
				}
			}
		}

		public float GetVolume(AudioChannel channel)
		{
			lock (sync)
			{
				if (disposed)
					return 0f;
				// The volume the game set, which is what the mastering voice holds while the device works.
				return channelVolumes[(int)channel];
			}
		}

		/// <summary>
		/// Frees the music and main channels, which is all the game ever freed at shutdown.
		/// </summary>
		public void Dispose()
		{
			lock (sync)
			{
				if (disposed)
					return;
				disposed = true;
				lostSignal.Set();
				try
				{
					musicMasteringVoice?.Dispose();
					musicDevice?.Dispose();
					mainMasteringVoice?.Dispose();
					mainSoundDevice?.Dispose();
				}
				catch (SharpDXException)
				{
				}
			}
		}
	}



	/// <summary>
	/// A wave file loaded into an XAudio2 source voice. The source voice is replaced when the sound device is lost
	/// and comes back (see <see cref="XAudio2Backend"/>); until then the sound is silent.
	/// </summary>
	internal sealed class XAudio2SoundVoice : ISoundVoice
	{
		private readonly XAudio2Backend backend;
		// The wave data, shared with every other sound loaded from the same file.
		private readonly SharedWave wave;
		// This sound's own view of that data: looping is set on it, so it can't be shared.
		private readonly AudioBuffer buffer;
		private readonly WaveFormat format;
		private readonly bool notificationsSupport;
		internal readonly object sync = new object();
		// Null while the device is lost.
		internal SourceVoice voice;
		// The data is on the current voice; false after a new voice is made, so the next play starts it again.
		private bool submitted;
		private bool looping, playing, disposed;
		private float volume = 1f, frequencyRatio = 1f;
		private float[] outputMatrix;
		private int matrixSource, matrixDestination;

		public event Action StreamEnd;

		public XAudio2SoundVoice(XAudio2Backend backend, SharedWave wave, AudioChannel channel, bool notificationsSupport)
		{
			this.backend = backend;
			this.wave = wave;
			buffer = new AudioBuffer { AudioDataPointer = wave.Data.DataPointer, AudioBytes = wave.Bytes, Flags = SharpDX.XAudio2.BufferFlags.EndOfStream };
			format = wave.Format;
			Channel = channel;
			this.notificationsSupport = notificationsSupport;
		}

		public AudioChannel Channel { get; }

		/// <summary>
		/// Gives the sound a voice on a (new) engine, with its volume, pitch and speaker levels, and starts it again
		/// if it is a looping sound that was playing.
		/// </summary>
		/// <param name="speakerChannels">The new mastering voice's channel count; old speaker levels only fit if it is the same.</param>
		/// <returns>True if it is a non-looping sound that was cut off part way and should report its end.</returns>
		internal bool Attach(XAudio2 engine, int speakerChannels)
		{
			lock (sync)
			{
				if (disposed)
					return false;
				SourceVoice v = new SourceVoice(engine, format, VoiceFlags.None, 5.0f, notificationsSupport);
				// Will only fire if callback support is enabled.
				v.StreamEnd += () => StreamEnd?.Invoke();
				v.SetVolume(volume);
				v.SetFrequencyRatio(frequencyRatio);
				if (outputMatrix != null && matrixDestination == speakerChannels)
					v.SetOutputMatrix(matrixSource, matrixDestination, outputMatrix);
				voice = v;
				submitted = false;
				bool cutOff = false;
				if (playing)
				{
					if (looping)
					{
						submit();
						voice.Start();
					}
					else
					{
						playing = false;
						cutOff = notificationsSupport;
					}
				}
				return cutOff;
			}
		}

		/// <summary>
		/// Frees the voice on the dead engine, keeping what is needed to make a new one.
		/// </summary>
		internal void Detach()
		{
			lock (sync)
			{
				if (voice == null)
					return;
				try
				{
					voice.GetVolume(out volume);
					voice.GetFrequencyRatio(out frequencyRatio);
					if (!looping && playing && voice.State.BuffersQueued == 0)
						playing = false; // It had finished anyway.
				}
				catch (Exception)
				{
				}
				try
				{
					voice.Dispose();
				}
				catch (Exception)
				{
				}
				voice = null;
				submitted = false;
			}
		}

		internal void RaiseStreamEnd()
		{
			StreamEnd?.Invoke();
		}

		/// <summary>
		/// Remembers the speaker levels last set, to put them on a new voice.
		/// </summary>
		internal void SaveOutputMatrix(int sourceChannels, int destinationChannels, float[] matrix)
		{
			matrixSource = sourceChannels;
			matrixDestination = destinationChannels;
			outputMatrix = (float[])matrix.Clone();
		}

		private void submit()
		{
			voice.Stop();
			voice.FlushSourceBuffers();
			voice.SubmitSourceBuffer(buffer, null);
			submitted = true;
		}

		public void Play(bool restart, bool loop)
		{
			bool endNow = false;
			lock (sync)
			{
				if (disposed)
					return;
				if (loop)
				{
					buffer.LoopCount = AudioBuffer.LoopInfinite;
					looping = true;
				}
				playing = true;
				if (voice == null)
				{
					// The device is lost. A looping sound starts when it comes back; a one-shot is simply missed.
					if (!looping)
					{
						playing = false;
						endNow = notificationsSupport;
					}
				}
				else
				{
					try
					{
						if (restart || !submitted)
							submit();
						voice.Start();
					}
					catch (SharpDXException)
					{
						// The device went away just now; the backend is already making a new one.
					}
				}
			}
			if (endNow)
				StreamEnd?.Invoke();
		}

		public void Stop()
		{
			lock (sync)
			{
				playing = false;
				try
				{
					voice?.Stop();
				}
				catch (SharpDXException)
				{
				}
			}
		}

		public int BuffersQueued
		{
			get
			{
				lock (sync)
				{
					if (voice == null)
						return 0;
					try
					{
						return voice.State.BuffersQueued;
					}
					catch (SharpDXException)
					{
						return 0;
					}
				}
			}
		}

		public float FrequencyRatio
		{
			get
			{
				lock (sync)
				{
					if (voice != null)
					{
						try
						{
							voice.GetFrequencyRatio(out float freq);
							return freq;
						}
						catch (SharpDXException)
						{
						}
					}
					return frequencyRatio;
				}
			}
			set
			{
				lock (sync)
				{
					frequencyRatio = value;
					try
					{
						voice?.SetFrequencyRatio(value);
					}
					catch (SharpDXException)
					{
					}
				}
			}
		}

		public float Volume
		{
			get
			{
				lock (sync)
				{
					if (voice != null)
					{
						try
						{
							voice.GetVolume(out float v);
							return v;
						}
						catch (SharpDXException)
						{
						}
					}
					return volume;
				}
			}
			set
			{
				lock (sync)
				{
					volume = value;
					try
					{
						voice?.SetVolume(value);
					}
					catch (SharpDXException)
					{
					}
				}
			}
		}

		public void Dispose()
		{
			backend.Release(this);
			lock (sync)
			{
				if (disposed)
					return;
				disposed = true;
				try
				{
					voice?.Dispose();
				}
				catch (SharpDXException)
				{
				}
				voice = null;
			}
			// Only now, with the voice gone, may the data be freed.
			backend.ReleaseWave(wave);
		}
	}

	/// <summary>
	/// The wave data of one file, read from disk once and played by every sound loaded from that file.
	/// </summary>
	internal sealed class SharedWave
	{
		public readonly string Key;
		public readonly DataStream Data;
		public readonly int Bytes;
		public readonly WaveFormat Format;
		/// <summary>How many sounds use the data. Guarded by the backend's cache lock.</summary>
		public int References;
		/// <summary>This file's place in the backend's list of unused files.</summary>
		public readonly LinkedListNode<SharedWave> IdleNode;

		public SharedWave(string key, DataStream data, int bytes, WaveFormat format)
		{
			Key = key;
			Data = data;
			Bytes = bytes;
			Format = format;
			IdleNode = new LinkedListNode<SharedWave>(this);
		}

		public void Free()
		{
			Data.Dispose();
		}
	}

	/// <summary>
	/// An XAudio2 source voice fed decoded PCM data in pieces. Like <see cref="XAudio2SoundVoice"/>, it gets a new
	/// source voice when the sound device comes back; the music player and voice chat then simply refill it.
	/// </summary>
	internal sealed class XAudio2StreamVoice : IStreamVoice
	{
		private readonly XAudio2Backend backend;
		private readonly WaveFormat format;
		private readonly object sync = new object();
		// Null while the device is lost.
		private SourceVoice sourceVoice;
		private bool started, disposed;
		// Holds the AudioBuffers until XAudio2 is done playing them.
		private readonly List<AudioBuffer> memories = new List<AudioBuffer>();

		public XAudio2StreamVoice(XAudio2Backend backend, WaveFormat format, AudioChannel channel)
		{
			this.backend = backend;
			this.format = format;
			Channel = channel;
		}

		public AudioChannel Channel { get; }

		internal void Attach(XAudio2 engine)
		{
			lock (sync)
			{
				if (disposed)
					return;
				sourceVoice = new SourceVoice(engine, format, false);
				if (started)
					sourceVoice.Start();
			}
		}

		internal void Detach()
		{
			lock (sync)
			{
				freeMemories();
				if (sourceVoice == null)
					return;
				try
				{
					sourceVoice.Dispose();
				}
				catch (Exception)
				{
				}
				sourceVoice = null;
			}
		}

		private void freeMemories()
		{
			for (int i = 0; i < memories.Count; i++)
				memories[i].Stream.Close();
			memories.Clear();
		}

		public int BuffersQueued
		{
			get
			{
				lock (sync)
				{
					if (sourceVoice == null)
						return 0;
					try
					{
						return sourceVoice.State.BuffersQueued;
					}
					catch (SharpDXException)
					{
						return 0;
					}
				}
			}
		}

		public void Submit(IList<byte[]> buffers)
		{
			lock (sync)
			{
				if (sourceVoice == null)
					return; // The device is lost: the data is dropped, as if it had played.
				try
				{
					// The buffers that are already played can now be removed.
					int played = memories.Count - sourceVoice.State.BuffersQueued;
					for (int i = 0; i < played; i++)
						memories[i].Stream.Close();
					memories.RemoveRange(0, played);
					foreach (byte[] data in buffers)
					{
						DataStream s = DataStream.Create<byte>(data, true, false);
						AudioBuffer a = new AudioBuffer { Stream = s, Flags = BufferFlags.None, AudioBytes = (int)s.Length };
						memories.Add(a);
						sourceVoice.SubmitSourceBuffer(a, null);
					}
				}
				catch (SharpDXException)
				{
				}
			}
		}

		public void Start()
		{
			lock (sync)
			{
				started = true;
				try
				{
					sourceVoice?.Start();
				}
				catch (SharpDXException)
				{
				}
			}
		}

		public void StopAndFlush()
		{
			lock (sync)
			{
				started = false;
				if (sourceVoice != null)
				{
					try
					{
						sourceVoice.Stop();
						sourceVoice.FlushSourceBuffers();
					}
					catch (SharpDXException)
					{
					}
				}
				freeMemories();
			}
		}

		public void Dispose()
		{
			backend.Release(this);
			lock (sync)
			{
				if (disposed)
					return;
				StopAndFlush();
				disposed = true;
				// The voice used to be left behind here, one for every piece of music and every voice chat talker.
				try
				{
					sourceVoice?.Dispose();
				}
				catch (SharpDXException)
				{
				}
				sourceVoice = null;
			}
		}
	}
}
