/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* iPhone trial added in 2026.
*/
using System;
using System;
using System.IO;
using BPCSharedComponent.Input;
using BPCSharedComponent.Platform;
using BPCSharedComponent.Platform.Sdl;

namespace TDV
{
	/// <summary>
	/// The one place that picks the platform (see ClientPlatform.Android.cs). This is the iPhone trial: the phone's own
	/// speech, the Android version's gestures and tilt, and OpenAL Soft for sound.
	/// </summary>
	internal static class ClientPlatform
	{
		private static OpenAlBackend sound;

		public static void Install()
		{
			AudioSettings.Current = AudioSettings.Load(Addendums.File.appPath);
			PhoneSpeech speech = PhoneSpeech.Instance;
			speech.SetEngineVoice(AudioSettings.Current.AppleVoice, AudioSettings.Current.SpeechRate);
			sound = new OpenAlBackend(AudioSettings.Current.Headphone3D);
			PlatformServices.Input = PhoneInput.Instance;
			PlatformServices.Audio = sound;
			PlatformServices.Speech = speech;
			PlatformServices.Desktop = new PhoneDesktop();
			TDV.Tutorial.Controls.overrideScheme = new TouchScheme();
			GameFlow.settingsLoaded = firstStart;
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

		/// <summary>As on Android: the phone's own speech for everything, and tilt as the flight stick.</summary>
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
			SapiSpeech.speak("Welcome to the Three-D Velocity trial version for iPhone. " + TouchControls.MenuHelp
				+ " Hold the phone sideways to fly. Tap with three fingers at any time for a menu of commands, which also explains the flying gestures. Double tap to go on.",
				SapiSpeech.SpeakFlag.interruptable);
		}
	}
}
