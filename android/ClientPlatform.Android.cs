/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Android version added in 2026.
*/
using System;
using System.IO;
using BPCSharedComponent.Platform;
using BPCSharedComponent.Platform.Sdl;

namespace TDV
{
	/// <summary>
	/// The one place that picks the platform (see ClientPlatform.Windows.cs and ClientPlatform.Sdl.cs). This is the
	/// Android version: the phone's own speech, touch gestures and tilt, and OpenAL Soft for sound.
	/// </summary>
	internal static class ClientPlatform
	{
		private static OpenAlBackend sound;

		public static void Install()
		{
			AudioSettings.Current = AudioSettings.Load(Addendums.File.appPath);
			PhoneInput input = PhoneInput.Instance;
			PhoneSpeech speech = PhoneSpeech.Instance;
			speech.SetEngineVoice(AudioSettings.Current.AppleVoice, AudioSettings.Current.SpeechRate);
			SoundMemory.IdleLimit = 64L * 1024 * 1024; // phones close apps that take a lot of memory
			sound = new OpenAlBackend(AudioSettings.Current.Headphone3D);
			PlatformServices.Input = input;
			PlatformServices.Audio = sound;
			PlatformServices.Speech = speech;
			PlatformServices.Desktop = new PhoneDesktop();
			// No notices of lost sound devices (SoundDeviceNotice): on a phone that is only the sound moving to or from headphones.
			TDV.Tutorial.Controls.overrideScheme = new TouchScheme();
			GameFlow.settingsLoaded = firstStart;
			PhoneFiles.Hook();
			TDV.Tutorial.ButtonExplorer.ownControls = TouchControls.Instance.Explore;
			TDV.Tutorial.ButtonExplorer.ownIntro = TDV.Touch.GestureHelp.Intro;
			GameFlow.platformSettingsName = "Touch and tilt";
			GameFlow.platformSettings = TiltSettings.Menu;
			GameFlow.menuHelp = "Main menu. Swipe left or right to move through a menu, double tap to choose, and use the phone's back gesture to go back.";
		}

		public static void RunGameWindow()
		{
			PhoneGameWindow.Run();
		}

		/// <summary>Stops or restarts all sound when the game leaves or returns to the screen.</summary>
		public static void SuspendSound(bool suspended)
		{
			sound?.Suspend(suspended);
		}

		/// <summary>Gives back the memory of sounds nothing is playing, when the phone runs short.</summary>
		public static void FreeUnusedSounds()
		{
			sound?.FreeUnusedSounds();
		}

		/// <summary>Turns all sound down or up together, from 0 (silent) to 1, on top of the player's own volumes.</summary>
		public static void SetSoundLevel(float level)
		{
			if (sound != null)
				sound.MasterLevel = level;
		}

		/// <summary>
		/// A phone has one sensible answer to the first questions the other versions ask: its own speech for everything,
		/// and tilt for flying, which the game sees as a flight stick.
		/// </summary>
		private static void firstStart()
		{
			TiltSettings.Load();
			// The game opens a "stick" at start-up only if it was set up before; this is its centre position.
			String calibration = Path.Combine(Addendums.File.appPath, "dev_" + PhoneInput.TiltId + ".tdv");
			if (!File.Exists(calibration))
				File.WriteAllBytes(calibration, new byte[16]);
			if (Options.menuVoiceMode != Options.VoiceModes.none)
				return;
			Options.menuVoiceMode = Options.VoiceModes.screenReader;
			Options.statusVoiceMode = Options.VoiceModes.screenReader;
			Options.enabled = Options.Device.gameController;
			SapiSpeech.screenReaderRate = SpeechChoices.ScreenReaderPaceMs[1]; // not used: the phone says when it has finished
			SapiSpeech.setSource(SapiSpeech.SpeechSource.screenReader);
			Options.writeToFile();
			SapiSpeech.speak("Welcome to the Three-D Velocity test version for Android. " + TouchControls.MenuHelp
				+ " Hold the phone sideways to fly. Tap with three fingers at any time for a menu of commands, which also explains the flying gestures. Double tap to go on.",
				SapiSpeech.SpeakFlag.interruptable);
		}
	}
}
