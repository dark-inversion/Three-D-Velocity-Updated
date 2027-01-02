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

namespace BPCSharedComponent.Platform
{
	/// <summary>
	/// The separate mixes the game plays sounds on. Each has its own volume.
	/// </summary>
	public enum AudioChannel
	{
		/// <summary>Game sounds. Follow the player's game sound volume, and the game lowers or mutes them
		/// itself at the end of a game.</summary>
		main,
		/// <summary>Background music.</summary>
		music,
		/// <summary>Game sounds the game never lowers or mutes itself, such as the player's own explosion
		/// and recorded status announcements. They still follow the player's game sound volume.</summary>
		alwaysLoud,
		/// <summary>Radio messages, game results, weather and other streamed game sounds. They follow the
		/// player's game sound volume.</summary>
		cutScenes,
		/// <summary>Menu sounds, recorded menu prompts and voice chat. The game sound volume never changes
		/// them (voice chat has its own volume).</summary>
		menu
	}

	/// <summary>
	/// What to work out when a sound is positioned in 3D.
	/// </summary>
	[Flags]
	public enum Sound3DFlags
	{
		/// <summary>Volume and panning between the speakers.</summary>
		volume = 1,
		/// <summary>Doppler shift from the listener's and the sound's velocity.</summary>
		doppler = 2
	}

	/// <summary>
	/// Plays sound. One implementation per platform.
	/// </summary>
	public interface IAudioBackend : IDisposable
	{
		/// <summary>
		/// Opens the sound device. Called once before anything else.
		/// </summary>
		void Initialize();

		/// <summary>
		/// Loads a whole wave file.
		/// </summary>
		/// <param name="fileName">The wave file, which must exist.</param>
		/// <param name="channel">The mix to play it on.</param>
		/// <param name="notificationsSupport">True if <see cref="ISoundVoice.StreamEnd"/> must fire.</param>
		ISoundVoice LoadSound(string fileName, AudioChannel channel, bool notificationsSupport);

		/// <summary>
		/// Reads wave files into memory before they are needed, most important first, as far as the limit for unused
		/// files allows (<see cref="SoundMemory.IdleLimit"/>). Takes a while; call it on a thread of its own.
		/// </summary>
		void Preload(IEnumerable<string> fileNames);

		/// <summary>
		/// Frees the sound files kept in memory that nothing is using.
		/// </summary>
		void FreeUnusedSounds();

		/// <summary>
		/// Creates a voice that plays 16-bit PCM data handed to it in pieces, for decoded Ogg files.
		/// </summary>
		IStreamVoice CreateStream(AudioChannel channel, int sampleRate, int channels);

		/// <summary>
		/// Puts the listener back at the origin, facing +z with +y up, not moving.
		/// </summary>
		void ResetListener();

		void SetListenerOrientation(float frontX, float frontY, float frontZ, float topX, float topY, float topZ);
		void SetListenerPosition(float x, float y, float z);
		void SetListenerVelocity(float x, float y, float z);

		/// <summary>
		/// Positions a main-channel sound relative to the listener.
		/// </summary>
		/// <param name="level">How much quieter to play it than its distance alone makes it: 1 for no change. Kept apart from the sound's own volume.</param>
		void Apply3D(ISoundVoice sound, float x, float y, float z, float vx, float vy, float vz, Sound3DFlags flags, float level);

		/// <summary>
		/// Pans a main-channel sound. -1 is fully left, 0 the center and 1 fully right.
		/// </summary>
		void SetPan(ISoundVoice sound, float pan);

		void SetVolume(AudioChannel channel, float volume);
		float GetVolume(AudioChannel channel);

		/// <summary>
		/// The output devices (speakers, headphones) the player can choose from, by the names to show and save.
		/// </summary>
		IList<string> GetOutputDevices();
	}

	/// <summary>
	/// A loaded sound.
	/// </summary>
	public interface ISoundVoice : IDisposable
	{
		/// <summary>
		/// Starts playing.
		/// </summary>
		/// <param name="restart">True to rewind to the start first; false to resume.</param>
		/// <param name="loop">True to loop. Once a sound has been looped it keeps looping on later restarts, as it always did.</param>
		void Play(bool restart, bool loop);

		/// <summary>
		/// Pauses playback. Playing again without restarting resumes from here.
		/// </summary>
		void Stop();

		/// <summary>
		/// How many buffers are still waiting to be played; 0 once a non-looping sound has finished.
		/// </summary>
		int BuffersQueued { get; }

		/// <summary>
		/// The playback speed and pitch as a ratio: 1 is normal, 2 an octave higher.
		/// </summary>
		float FrequencyRatio { get; set; }

		float Volume { get; set; }

		/// <summary>
		/// Fires when the sound reaches its end, if it was loaded with notifications support. May fire on an audio thread.
		/// </summary>
		event Action StreamEnd;
	}

	/// <summary>
	/// A voice that is fed 16-bit PCM data in pieces.
	/// </summary>
	public interface IStreamVoice : IDisposable
	{
		/// <summary>
		/// Queues more data, after freeing the pieces that have finished playing.
		/// </summary>
		void Submit(IList<byte[]> buffers);

		/// <summary>
		/// How many pieces are still waiting to be played.
		/// </summary>
		int BuffersQueued { get; }

		void Start();

		/// <summary>
		/// Stops playback, drops everything queued and frees it.
		/// </summary>
		void StopAndFlush();
	}

	/// <summary>
	/// Tells the game when the sound device stops working (the PC slept, the monitor or TV with the speakers turned off,
	/// headphones were unplugged) and when the backend has it playing again. Raised on an audio thread.
	/// </summary>
	public static class AudioDeviceEvents
	{
		/// <summary>Sound stopped because the output device went away. The backend keeps trying to reopen it.</summary>
		public static event Action Lost;

		/// <summary>Sound is playing again, on the same device or the system default.</summary>
		public static event Action Restored;

		public static void RaiseLost()
		{
			raise(Lost);
		}

		public static void RaiseRestored()
		{
			raise(Restored);
		}

		private static void raise(Action handlers)
		{
			if (handlers == null)
				return;
			foreach (Action a in handlers.GetInvocationList())
			{
				try
				{
					a();
				}
				catch (Exception e)
				{
					System.Diagnostics.Trace.WriteLine("Sound device event handler failed: " + e.Message);
				}
			}
		}
	}
}
