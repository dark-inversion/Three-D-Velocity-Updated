/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Platform layer added for the cross-platform port (2026).
*/
using System;

namespace BPCSharedComponent.Platform
{
	/// <summary>
	/// The platform services the game runs on: audio, keyboard and controllers, speech and the desktop.
	/// The program installs one implementation of each at start-up (on Windows, see
	/// BPCSharedComponent.Platform.Windows.WindowsPlatform), before anything else uses them.
	/// </summary>
	public static class PlatformServices
	{
		private static IInputBackend input;
		private static IAudioBackend audio;
		private static ISpeechBackend speech;
		private static IDesktop desktop;

		public static IInputBackend Input
		{
			get { return Get(input, "input"); }
			set { input = value; }
		}

		public static IAudioBackend Audio
		{
			get { return Get(audio, "audio"); }
			set { audio = value; }
		}

		public static ISpeechBackend Speech
		{
			get { return Get(speech, "speech"); }
			set { speech = value; }
		}

		public static IDesktop Desktop
		{
			get { return Get(desktop, "desktop"); }
			set { desktop = value; }
		}

		private static T Get<T>(T service, string name) where T : class
		{
			if (service == null)
				throw new InvalidOperationException("No " + name + " backend is installed. Install the platform's services at start-up.");
			return service;
		}
	}
}
