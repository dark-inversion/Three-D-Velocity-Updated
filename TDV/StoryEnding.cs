/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Added (2026, forum report): your engine goes on, lowered, through the scene after the Dark Blaze falls.
*/
using System;
using BPCSharedComponent.ExtendedAudio;

namespace TDV
{
	/// <summary>
	/// The scene after Julius's Dark Blaze goes down for good (Orion breathing hard) is the end of the air stages.
	/// Every object is let go before it plays, which used to leave it in silence, your engine included. Now your engine
	/// keeps running under it, lowered like in the other scenes, while the music, missiles, alarms and the other
	/// aircraft stay stopped. The engine stops when the scene is over, before the ground stages.
	/// </summary>
	public static class StoryEnding
	{
		private static float engineFrequency;
		private static String engineFile;
		private static ExtendedAudioBuffer engine;

		/// <summary>Remembers the sound and pitch of the player's engine, before every object is let go.</summary>
		public static void rememberEngine()
		{
			Aircraft player = Mission.player as Aircraft;
			engineFrequency = player == null ? 0f : player.engineFrequency();
			engineFile = player?.engineSoundFile;
		}

		/// <summary>Starts the player's engine again on its own, lowered, for the scene.</summary>
		public static void startLoweredEngine()
		{
			stopEngine();
			try
			{
				engine = DSound.LoadSound(engineFile ?? DSound.SoundPath + "/e1.wav");
				if (engineFrequency > 0f)
					engine.setFrequency(engineFrequency);
				DSound.setVolumeOfSounds(0.2f); // the same lowering as the other scenes (Interaction.muteAllObjects)
				DSound.PlaySound(engine, true, true);
			}
			catch (Exception e)
			{
				// The scene goes on without the engine rather than ending the game.
				System.Diagnostics.Trace.WriteLine("Couldn't play the engine under the ending scene: " + e.Message);
				DSound.unloadSound(ref engine);
			}
		}

		public static void stopEngine()
		{
			if (engine == null)
				return;
			engine.stop();
			DSound.unloadSound(ref engine);
		}
	}
}
