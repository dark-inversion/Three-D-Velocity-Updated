/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Sound device recovery added (2026).
*/
using System;
using BPCSharedComponent.Platform;

namespace TDV
{
	/// <summary>
	/// Says when the sound device goes away and when sound is back. The sound backends reopen the device by
	/// themselves (see XAudio2Backend and OpenAlBackend); before that, sound stayed off until the game was restarted.
	/// </summary>
	internal static class SoundDeviceNotice
	{
		private static bool hooked;

		public static void Hook()
		{
			if (hooked)
				return;
			hooked = true;
			AudioDeviceEvents.Lost += () => say("Sound device lost. The game will reconnect to it when it comes back.");
			AudioDeviceEvents.Restored += () => say("Sound is back.");
		}

		private static void say(string text)
		{
			try
			{
				SapiSpeech.speak(text);
			}
			catch (Exception e)
			{
				System.Diagnostics.Trace.WriteLine("Could not speak sound device notice: " + e.Message);
			}
		}
	}
}
