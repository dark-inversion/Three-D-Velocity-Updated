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
			stereo = Speakers.FrontLeft|Speakers.FrontRight,
			twoPointOne = Speakers.FrontLeft|Speakers.FrontRight|Speakers.LowFrequency,
			surround = Speakers.FrontLeft|Speakers.FrontRight|Speakers.FrontCenter|Speakers.BackCenter,
			quad = Speakers.FrontLeft|Speakers.FrontRight|Speakers.BackLeft|Speakers.BackRight,
			fourPointOne = Speakers.FrontLeft|Speakers.FrontRight|Speakers.LowFrequency|Speakers.BackLeft|Speakers.BackRight,
			fivePointOne = Speakers.FrontLeft|Speakers.FrontRight|Speakers.FrontCenter|Speakers.LowFrequency|Speakers.BackLeft|Speakers.BackRight,
			// SharpDX doesn't define constants for leftOfCenter and rightOfCenter. These constants were obtained from https://devel.nuclex.org/external/svn/directx/trunk/include/audiodefs.h
			sevenPointOne = Speakers.FrontLeft|Speakers.FrontRight|Speakers.FrontCenter|Speakers.LowFrequency|Speakers.BackLeft|Speakers.BackRight | 0x00000040 | 0x00000080,
			fivePointOneSurround = Speakers.FrontLeft | Speakers.FrontRight | Speakers.FrontCenter | Speakers.LowFrequency | Speakers.SideLeft | Speakers.SideRight,
			sevenPointOneSurround = Speakers.FrontLeft | Speakers.FrontRight | Speakers.FrontCenter | Speakers.LowFrequency | Speakers.BackLeft|Speakers.BackRight| Speakers.SideLeft | Speakers.SideRight
		}

		// Each channel has its own XAudio2 engine and mastering voice, as the game always did.
		private XAudio2 mainSoundDevice, musicDevice, alwaysLoudDevice, cutScenesDevice;
		private MasteringVoice mainMasteringVoice, musicMasteringVoice, alwaysLoudMasteringVoice, cutScenesMasteringVoice;
		private X3DAudio x3DAudio;
		private Listener listener;
		// Set once the engines are freed at shutdown. A menu thread may still be fading the music then;
		// the freed voices would throw, so volume calls do nothing from that point on.
		private volatile bool disposed;

		private readonly string outputDevice;
		private string outputDeviceId;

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
			outputDeviceId = WindowsAudioDevices.OutputId(outputDevice);
			mainSoundDevice = new XAudio2();
			mainMasteringVoice = master(mainSoundDevice);
			x3DAudio = new X3DAudio((Speakers)mainMasteringVoice.ChannelMask);
			musicDevice = new XAudio2();
			musicMasteringVoice = master(musicDevice);
			alwaysLoudDevice = new XAudio2();
			alwaysLoudMasteringVoice = master(alwaysLoudDevice);
			cutScenesDevice = new XAudio2();
			cutScenesMasteringVoice = master(cutScenesDevice);
			ResetListener();
		}

		/// <summary>
		/// The mastering voice on the chosen output device, or on the default one if the chosen device can't be opened.
		/// </summary>
		private MasteringVoice master(XAudio2 engine)
		{
			if (outputDeviceId != null) {
				try {
					return new MasteringVoice(engine, 0, 0, outputDeviceId);
				} catch (SharpDXException e) {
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
			switch (channel) {
				case AudioChannel.music:
					return musicDevice;
				case AudioChannel.alwaysLoud:
					return alwaysLoudDevice;
				case AudioChannel.cutScenes:
					return cutScenesDevice;
				default:
					return mainSoundDevice;
			}
		}

		private MasteringVoice masteringVoice(AudioChannel channel)
		{
			switch (channel) {
				case AudioChannel.music:
					return musicMasteringVoice;
				case AudioChannel.alwaysLoud:
					return alwaysLoudMasteringVoice;
				case AudioChannel.cutScenes:
					return cutScenesMasteringVoice;
				default:
					return mainMasteringVoice;
			}
		}

		public ISoundVoice LoadSound(string fileName, AudioChannel channel, bool notificationsSupport)
		{
			SoundStream stream = new SoundStream(File.OpenRead(fileName));
			WaveFormat format = stream.Format; // So we don't lose reference to it when we close the stream.
			AudioBuffer buffer = new AudioBuffer { Stream = stream.ToDataStream(), AudioBytes = (int)stream.Length, Flags = SharpDX.XAudio2.BufferFlags.EndOfStream };
			// We can now safely close the stream.
			stream.Close();
			SourceVoice sv = new SourceVoice(device(channel), format, VoiceFlags.None, 5.0f, notificationsSupport);
			return new XAudio2SoundVoice(buffer, sv);
		}

		public IStreamVoice CreateStream(AudioChannel channel, int sampleRate, int channels)
		{
			WaveFormat waveFormat = new WaveFormat(sampleRate, 16, channels);
			return new XAudio2StreamVoice(new SourceVoice(device(channel), waveFormat, false));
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

		public void Apply3D(ISoundVoice sound, float x, float y, float z, float vx, float vy, float vz, Sound3DFlags flags)
		{
			SourceVoice voice = ((XAudio2SoundVoice)sound).voice;
			CalculateFlags calculateFlags = 0;
			if ((flags & Sound3DFlags.volume) == Sound3DFlags.volume)
				calculateFlags |= CalculateFlags.Matrix;
			if ((flags & Sound3DFlags.doppler) == Sound3DFlags.doppler)
				calculateFlags |= CalculateFlags.Doppler;
			Emitter emitter = new Emitter {
				ChannelCount = 1,
				CurveDistanceScaler = 1.0f,
				OrientFront = new Vector3(0, 0, 1),
				OrientTop = new Vector3(0, 1, 0),
				Position = new Vector3(x, y, z),
				Velocity = new Vector3(vx, vy, vz)
			};
			int sourceChannels = voice.VoiceDetails.InputChannelCount;
			int destinationChannels = mainMasteringVoice.VoiceDetails.InputChannelCount;
			DspSettings dspSettings = x3DAudio.Calculate(listener, emitter, calculateFlags, sourceChannels, destinationChannels);
			voice.SetOutputMatrix(sourceChannels, destinationChannels, dspSettings.MatrixCoefficients);
			if ((calculateFlags & CalculateFlags.Doppler) == CalculateFlags.Doppler) {
				voice.GetFrequencyRatio(out float freq);
				voice.SetFrequencyRatio(dspSettings.DopplerFactor * freq);
			}
		}

		/// <summary>
		/// This method was written using the guide at https://docs.microsoft.com/en-us/windows/win32/xaudio2/how-to--pan-a-sound
		/// </summary>
		public void SetPan(ISoundVoice sound, float pan)
		{
			SourceVoice voice = ((XAudio2SoundVoice)sound).voice;
			SpeakerConfiguration mask = (SpeakerConfiguration)mainMasteringVoice.ChannelMask;
			float[] outputMatrix = new float[8];
			float left = 0.5f - pan / 2;
			float right = 0.5f + pan / 2;
			switch(mask) {
				case SpeakerConfiguration.mono:
					outputMatrix[0] = 1.0f;
					break;
				case SpeakerConfiguration.stereo:
				case SpeakerConfiguration.twoPointOne:
				case SpeakerConfiguration.surround:
					outputMatrix[0] = left;
					outputMatrix[1] = right;
					break;
				case SpeakerConfiguration.quad:
					outputMatrix[0] = outputMatrix[2] = left;
					outputMatrix[1] = outputMatrix[3] = right;
					break;
				case SpeakerConfiguration.fourPointOne:
					outputMatrix[0] = outputMatrix[3] = left;
					outputMatrix[1] = outputMatrix[4] = right;
					break;
				case SpeakerConfiguration.fivePointOne:
				case SpeakerConfiguration.sevenPointOne:
				case SpeakerConfiguration.fivePointOneSurround:
					outputMatrix[0] = outputMatrix[4] = left;
					outputMatrix[1] = outputMatrix[5] = right;
					break;
				case SpeakerConfiguration.sevenPointOneSurround:
					outputMatrix[0] = outputMatrix[4] = outputMatrix[6] = left;
					outputMatrix[1] = outputMatrix[5] = outputMatrix[7] = right;
					break;
			}
			VoiceDetails soundDetails = voice.VoiceDetails;
			VoiceDetails masteringDetails = mainMasteringVoice.VoiceDetails;
			voice.SetOutputMatrix(soundDetails.InputChannelCount, masteringDetails.InputChannelCount, outputMatrix);
		}

		public void SetVolume(AudioChannel channel, float volume)
		{
			if (disposed)
				return;
			masteringVoice(channel).SetVolume(volume);
		}

		public float GetVolume(AudioChannel channel)
		{
			if (disposed)
				return 0f;
			masteringVoice(channel).GetVolume(out float v);
			return v;
		}

		/// <summary>
		/// Frees the music and main channels, which is all the game ever freed at shutdown.
		/// </summary>
		public void Dispose()
		{
			if (disposed)
				return;
			disposed = true;
			musicMasteringVoice.Dispose();
			musicDevice.Dispose();
			mainMasteringVoice.Dispose();
			mainSoundDevice.Dispose();
		}
	}

	/// <summary>
	/// A wave file loaded into an XAudio2 source voice.
	/// </summary>
	internal sealed class XAudio2SoundVoice : ISoundVoice
	{
		private AudioBuffer buffer;
		internal readonly SourceVoice voice;
		private bool disposed;

		public event Action StreamEnd;

		public XAudio2SoundVoice(AudioBuffer buffer, SourceVoice voice)
		{
			this.buffer = buffer;
			this.voice = voice;
			// Will only fire if callback support is enabled.
			voice.StreamEnd += () => StreamEnd?.Invoke();
		}

		public void Play(bool restart, bool loop)
		{
			if (loop) {
				buffer.LoopCount = AudioBuffer.LoopInfinite;
			}
			if (restart) {
				voice.Stop();
				voice.FlushSourceBuffers();
				buffer.Stream.Position = 0;
				voice.SubmitSourceBuffer(buffer, null);
			}
			voice.Start();
		}

		public void Stop()
		{
			voice.Stop();
		}

		public int BuffersQueued
		{
			get { return voice.State.BuffersQueued; }
		}

		public float FrequencyRatio
		{
			get
			{
				voice.GetFrequencyRatio(out float freq);
				return freq;
			}
			set { voice.SetFrequencyRatio(value); }
		}

		public float Volume
		{
			get
			{
				voice.GetVolume(out float volume);
				return volume;
			}
			set { voice.SetVolume(value); }
		}

		public void Dispose()
		{
			if (disposed)
				return;
			voice.Dispose();
			buffer.Stream.Dispose();
			disposed = true;
		}
	}

	/// <summary>
	/// An XAudio2 source voice fed decoded PCM data in pieces.
	/// </summary>
	internal sealed class XAudio2StreamVoice : IStreamVoice
	{
		private readonly SourceVoice sourceVoice;
		// Holds the AudioBuffers until XAudio2 is done playing them.
		private readonly List<AudioBuffer> memories = new List<AudioBuffer>();

		public XAudio2StreamVoice(SourceVoice sourceVoice)
		{
			this.sourceVoice = sourceVoice;
		}

		public int BuffersQueued
		{
			get { return sourceVoice.State.BuffersQueued; }
		}

		public void Submit(IList<byte[]> buffers)
		{
			// The buffers that are already played can now be removed.
			int played = memories.Count - BuffersQueued;
			for (int i = 0; i < played; i++)
				memories[i].Stream.Close();
			memories.RemoveRange(0, played);
			foreach (byte[] data in buffers) {
				DataStream s = DataStream.Create<byte>(data, true, false);
				AudioBuffer a = new AudioBuffer { Stream = s, Flags = BufferFlags.None, AudioBytes = (int)s.Length };
				memories.Add(a);
				sourceVoice.SubmitSourceBuffer(a, null);
			}
		}

		public void Start()
		{
			sourceVoice.Start();
		}

		public void StopAndFlush()
		{
			sourceVoice.Stop();
			sourceVoice.FlushSourceBuffers();
			for (int i = 0; i < memories.Count; i++)
				memories[i].Stream.Close();
			memories.Clear();
		}

		public void Dispose()
		{
			StopAndFlush();
		}
	}
}
