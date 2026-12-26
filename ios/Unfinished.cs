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
using BPCSharedComponent.Platform.Sdl;
using TDV.Touch;

namespace TDV
{
	// What the shared touch code expects of a phone, and this trial doesn't do yet. A real iPhone version needs all of it.

	/// <summary>Calls, headphones coming off and online games going on without the player: see android/Interruptions.cs.</summary>
	internal static class Interruptions
	{
		public static bool Waiting { get { return false; } }
		public static bool Away { get { return false; } }
		public static void GameReady() { }
		public static void SayWaiting() { }
		public static void GoOn() { }
	}

	/// <summary>Voice chat can be listened to, but there is no microphone.</summary>
	public sealed class PhoneMicrophone : IMicrophone
	{
		public PhoneMicrophone(int sampleRate)
		{
			throw new InvalidOperationException("The iPhone trial has no microphone yet.");
		}

		public void Start() { }
		public void Stop() { }
		public int Available { get { return 0; } }
		public void Read(short[] destination, int samples) { }
		public void Dispose() { }
	}
}
