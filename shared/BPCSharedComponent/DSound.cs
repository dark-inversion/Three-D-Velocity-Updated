/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Changes (Dec 2026, balancing): heights are scaled before a sound is positioned (FeetPerSoundMile), so a sound above or
* below the listener fades with height instead of going silent a few feet away.
*/
using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading;
using BPCSharedComponent.Platform;

namespace BPCSharedComponent.ExtendedAudio
{
	public class DSound
	{
		private static String rootDir;
		public static string SFileName;
		private static IAudioBackend backend
		{
			get { return PlatformServices.Audio; }
		}
		//used to hold sounds path
		public static string SoundPath;
		//used to hold narratives
		public static string NSoundPath;
		//used to hold numbers
		public static string NumPath;

		/// <summary>
		/// How many feet of height count as one mile of distance when a sound is positioned. The game gives a sound's
		/// place as miles east and north and feet up, and a sound fades as 1 over its distance, at full volume within
		/// 1. Taken as they are, a chopper 100 feet below the listener was as quiet as one 100 miles away, so things
		/// were silent until they were level with the listener and then at full volume at once. With 1,000 feet to the
		/// mile, a sound 1,000 feet above or below is as loud as one a mile off, 5,000 feet as one 5 miles off.
		/// Set it to 1 for the old behaviour.
		/// </summary>
		public static float FeetPerSoundMile = 1000f;

		private static float height(float feet)
		{
			return FeetPerSoundMile > 0f ? feet / FeetPerSoundMile : feet;
		}

		/// <summary>
		/// Initializes the sound library for playback.
		/// </summary>
		/// <param name="root">The root directory of the sounds.</param>
		public static void initialize(String root)
		{
			setRootDirectory(root);
			SoundPath = "s";
			NSoundPath = SoundPath + "/n";
			NumPath = NSoundPath + "/ns";
			backend.Initialize();
			//get the listener:
			setListener();
		}

		/// <summary>
		/// Loads a wave file.
		/// </summary>
		/// <param name="FileName">The path of the file to load.</param>
		/// <param name="channel">The mix to load the sound on.</param>
		/// <param name="notificationsSupport">True to enable receiving notifications on this buffer, false otherwise. A notification might include an event when this buffer starts processing data, or when the buffer has finished playing. Set this parameter to true if you wish to receive a notification when the buffer is done playing by means of the function passed to setOnEnd.</param>
		/// <returns>A populated ExtendedAudioBuffer.</returns>
		public static ExtendedAudioBuffer LoadSound(string FileName, AudioChannel channel, bool notificationsSupport)
		{
			FileName = GameFiles.Find(FileName);
			if (!File.Exists(FileName)) {
				throw (new ArgumentException("The sound " + FileName + " could not be found."));
			}
			return new ExtendedAudioBuffer(backend.LoadSound(FileName, channel, notificationsSupport));
		}

		/// <summary>
		/// Loads a wave file into a sound on the main channel, with notifications disabled.
		/// </summary>
		/// <param name="FileName">The path of the file to load.</param>
		/// <returns>A populated ExtendedAudioBuffer.</returns>
		public static ExtendedAudioBuffer LoadSound(string FileName)
		{
			return LoadSound(FileName, AudioChannel.main, false);
		}

		/// <summary>
		/// Loads a wave file into a sound on the main channel, with the given notificationsSupport flag.
		/// </summary>
		/// <param name="FileName">The path of the file to load.</param>
		/// <param name="notificationsSupport">True to enable receiving notifications on this buffer, false otherwise. A notification might include an event when this buffer starts processing data, or when the buffer has finished playing. Set this parameter to true if you wish to receive a notification when the buffer is done playing by means of the function passed to setOnEnd.</param>
		/// <returns>A populated ExtendedAudioBuffer.</returns>
		public static ExtendedAudioBuffer LoadSound(string FileName, bool notificationsSupport)
		{
			return LoadSound(FileName, AudioChannel.main, notificationsSupport);
		}

		/// <summary>
		/// Loads a wave file into a sound on the always loud channel.
		/// </summary>
		/// <param name="FileName">The path of the file to load.</param>
		/// <param name="notificationsSupport">True to enable receiving notifications on this buffer, false otherwise. A notification might include an event when this buffer starts processing data, or when the buffer has finished playing. Set this parameter to true if you wish to receive a notification when the buffer is done playing by means of the function passed to setOnEnd.</param>
		/// <returns>A populated ExtendedAudioBuffer.</returns>
		public static ExtendedAudioBuffer LoadSoundAlwaysLoud(string FileName, bool notificationsSupport = false)
		{
			return LoadSound(FileName, AudioChannel.alwaysLoud, notificationsSupport);
		}

		/// <summary>
		/// Loads a wave file into a sound on the menu channel, which the game sound volume never changes.
		/// </summary>
		public static ExtendedAudioBuffer LoadMenuSound(string FileName, bool notificationsSupport = false)
		{
			return LoadSound(FileName, AudioChannel.menu, notificationsSupport);
		}

		/// <summary>
		/// Creates a new listener object with all of its values set to the default unit vectors per the documentation.
		/// </summary>
		public static void setListener()
		{
			backend.ResetListener();
		}

		/// <summary>
		/// Orients the listener. The x, y and z values are the respective components of the front and top vectors of the listener. For instance, to orient the listener to its default orientation, one should call setOrientation(0,0,1,0,1,0), IE: the default orientation vectors.
		/// </summary>
		/// <param name="x1"></param>
		/// <param name="y1"></param>
		/// <param name="z1"></param>
		/// <param name="x2"></param>
		/// <param name="y2"></param>
		/// <param name="z2"></param>
		public static void setOrientation(float x1, float y1, float z1, float x2=0, float y2=1, float z2=0)
		{
			backend.SetListenerOrientation(x1, y1, z1, x2, y2, z2);
		}

		/// <summary>
		/// Sets the velocity of the listener.
		/// </summary>
		/// <param name="x">The x component of the velocity vector.</param>
		/// <param name="y">The y component of the velocity vector.</param>
		/// <param name="z">The z component of the velocity vector.</param>
		public static void setVelocity(float x, float y, float z)
		{
			backend.SetListenerVelocity(x, height(y), z);
		}

		/// <summary>
		/// Plays a sound.
		/// </summary>
		/// <param name="sound">The ExtendedAudioBuffer to play.</param>
		/// <param name="stop">If true, will stop the sound and return its position to 0 before playing it. Passing false will have the effect of resuming the sound from the last position it was stopped at.</param>
		/// <param name="loop">Whether or not to loop the sound.</param>
		public static void PlaySound(ExtendedAudioBuffer sound, bool stop, bool loop)
		{
			if (sound == null)
				return; // A sound that was never loaded (or was already unloaded) is silent, not a crash.
			sound.play(stop, loop);
		}

		/// <summary>
		/// Positions a sound in 3-D space
		/// </summary>
		/// <param name="sound">The ExtendedAudioBuffer to play.</param>
		/// <param name="stop">If true, will stop the sound and return its position to 0 before playing it. Passing false will have the effect of resuming the sound from the last position it was stopped at.</param>
		/// <param name="loop">Whether or not to loop the sound.</param>
		/// <param name="x">The x coordinate of the source.</param>
		/// <param name="y">The y coordinate of the source.</param>
		/// <param name="z">The z coordinate of the source.</param>
		/// <param name="vx">The x component of the velocity vector.</param>
		/// <param name="vy">The y component of the velocity  vector.</param>
		/// <param name="vz">The z component of the velocity vector.</param>
		/// <param name="flags">What to calculate. The default calculates volume and doppler shift. This parameter is useful if it is not desirable to calculate doppler on sounds that modify their own frequencies as an example; in this case, the flags should omit doppler.</param>
		public static void PlaySound3d(ExtendedAudioBuffer sound, bool stop, bool loop, float x, float y, float z, float vx=0, float vy=0, float vz=0, Sound3DFlags flags = Sound3DFlags.volume | Sound3DFlags.doppler)
		{
			if (sound == null)
				return;
			sound.play(stop, loop);
			backend.Apply3D(sound.Voice, x, height(y), z, vx, height(vy), vz, flags);
		}

		/// <summary>
		/// Sets the position of the listener.
		/// </summary>
		/// <param name="x">The x coordinate of the listener.</param>
		/// <param name="y">The y coordinate of the listener.</param>
		/// <param name="z">The z coordinate of the listener.</param>
		public static void SetCoordinates(float x, float y, float z)
		{
			backend.SetListenerPosition(x, height(y), z);
		}

		/// <summary>
		/// Used to create a playing chain. The last files will be looped indefinitely and the files before it will only play once, in order.
		/// </summary>
		/// <param name="channel">The mix to play the files on.</param>
		/// <param name="fileNames">A list of file names to play, where the last one is looped indefinitely if more than one file is provided.</param>
		/// <returns>An ogg buffer that is ready to be played.</returns>
		public static OggBuffer loadOgg(AudioChannel channel, params string[] fileNames)
		{
			for (int i = 0; i < fileNames.Length; i++) {
				fileNames[i] = GameFiles.Find(fileNames[i]);
				if (!File.Exists(fileNames[i]))
					throw (new ArgumentException("The sound " + fileNames[i] + " could not be found."));
			}
			return new OggBuffer(channel, fileNames);
		}

		/// <summary>
		/// Loads a music file using the musicDevice.
		/// </summary>
		/// <param name="filenames">The file names to load. For multi-track files, these should be passed in the order in which they are to be played. The last one will be looped.</param>
		/// <returns>An OggBuffer.</returns>
		public static OggBuffer loadMusicFile(params String[] filenames)
		{
			return loadOgg(AudioChannel.music, filenames);
		}

		/// <summary>
		/// Loads the specified Ogg files onto the cut scenes channel.
		/// </summary>
		/// <param name="filenames">The list of file names to loads.</param>
		/// <returns>An OggBuffer.</returns>
		public static OggBuffer loadOgg(params String[] filenames)
		{
			return loadOgg(AudioChannel.cutScenes, filenames);
		}

		/// <summary>
		/// Loads the specified Ogg files onto the menu channel, for recorded menu and setup prompts that the
		/// game sound volume shouldn't change.
		/// </summary>
		public static OggBuffer loadMenuOgg(params String[] filenames)
		{
			return loadOgg(AudioChannel.menu, filenames);
		}

		/// <summary>
		/// Unloads the sound from memory. The memory will be freed and the object reference will be set to NULL. The sound will also be stopped if it is playing.
		/// </summary>
		/// <param name="sound">The sound to unload.</param>
		[MethodImplAttribute(MethodImplOptions.Synchronized)]
		public static void unloadSound(ref ExtendedAudioBuffer sound)
		{
			if (sound == null) {
				return;
			}
			sound.stop();
			sound.Dispose();
			sound = null;
		}

		/// <summary>
		///  Checks to see if a sound is playing.
		/// </summary>
		/// <param name="s">The sound to check</param>
		/// <returns>True if the sound is playing, false otherwise</returns>
		public static bool isPlaying(ExtendedAudioBuffer s)
		{
			return s != null && s.state == ExtendedAudioBuffer.State.playing;
		}

		/// <summary>
		///  Loads and plays the specified wave file, and disposes it after it is done playing.
		/// </summary>
		/// <param name="fn">The name of the file to play.</param>
		public static void playAndWait(String fn)
		{
			ExtendedAudioBuffer s = LoadSound(fn);
			PlaySound(s, true, false);
			while (isPlaying(s))
				Thread.Sleep(100);
			s.Dispose();
			s = null;
		}

		/// <summary>
		/// Gets rid of audio objects.
		/// </summary>
		public static void cleanUp()
		{
			backend.Dispose();
		}

		/// <summary>
		/// Sets the root directory for sounds.
		/// </summary>
		/// <param name="root">The path of the root directory.</param>
		public static void setRootDirectory(String root)
		{
			rootDir = root;
		}

		/// <summary>
		/// Pans a sound.
		/// </summary>
		/// <param name="sound">The sound to pan.</param>
		/// <param name="pan">The value by which to pan the sound. -1.0f is completely left, and 1.0f is completely right. 0.0f is center.</param>
		public static void setPan(ExtendedAudioBuffer sound, float pan)
		{
			backend.SetPan(sound.Voice, pan);
		}

		/// <summary>
		/// Sets the volume of the background music. This method will clamp the volume between the allowable range.
		/// </summary>
		/// <param name="v">The volume to set the music to.</param>
		public static void setVolumeOfMusic(float v)
		{
			if (v < 0.0f)
				v = 0.0f;
			else if (v > 1.0f)
				v = 1.0f;
			backend.SetVolume(AudioChannel.music, v);
		}

		/// <summary>
		/// Gets the volume of the music.
		/// </summary>
		/// <returns>The volume.</returns>
		public static float getVolumeOfMusic()
		{
			return backend.GetVolume(AudioChannel.music);
		}

		/// <summary>
		/// Sets the volume of the sounds excluding music. This method will clamp the volume between the allowable range.
		/// </summary>
		/// <param name="v">The volume to set the sounds to.</param>
		public static void setVolumeOfSounds(float v)
		{
			soundsLevel = v;
			applySoundVolumes();
		}

		/// <summary>The level the game itself has set for the sounds (setVolumeOfSounds), before the player's own volume.</summary>
		public static float getVolumeOfSounds()
		{
			return soundsLevel;
		}

		private static float soundsLevel = 1.0f, userSoundVolume = 1.0f;

		/// <summary>
		/// Sets the player's own game sound volume, from 0 to 1. It scales the game sounds on top of the
		/// muting and lowering the game does itself (setVolumeOfSounds), so the two never undo each other.
		/// </summary>
		public static void setUserSoundVolume(float v)
		{
			userSoundVolume = Math.Max(0.0f, Math.Min(1.0f, v));
			if (backend != null)
				applySoundVolumes();
		}

		/// <summary>
		/// Every game sound channel follows the player's game sound volume. Only the main channel is also
		/// lowered or muted by the game itself; the always-loud and cut scene channels exist so some sounds
		/// (the player's explosion, radio messages, game results) are still heard while it is. Music, the
		/// menu channel (menu sounds, menu prompts, voice chat) and screen reader speech are left alone.
		/// </summary>
		private static void applySoundVolumes()
		{
			backend.SetVolume(AudioChannel.main, soundsLevel * userSoundVolume);
			backend.SetVolume(AudioChannel.alwaysLoud, userSoundVolume);
			backend.SetVolume(AudioChannel.cutScenes, userSoundVolume);
		}

		/// <summary>
		/// The player's own game sound volume, from 0 to 1.
		/// </summary>
		public static float getUserSoundVolume()
		{
			return userSoundVolume;
		}
	}
}
