/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Changes (2026, forum request): new file. Plays the brawl alignment beeps worked out in BrawlAlignment.
*/
using System;
using System.IO;
using BPCSharedComponent.ExtendedAudio;
using BPCSharedComponent.Platform;

namespace TDV
{
	/// <summary>
	/// The alignment beeps for one brawl. B turns them off and on; the choice is saved in audio.cfg.
	/// </summary>
	public sealed class BrawlBeeps
	{
		private readonly BrawlAlignment.Watcher watcher = new BrawlAlignment.Watcher();
		private ExtendedAudioBuffer ahead, behind, side;
		private bool loadFailed;
		private readonly DateTime start = DateTime.Now;

		public static bool enabled
		{
			get { return AudioSettings.Current == null || AudioSettings.Current.BrawlBeeps; }
		}

		public void toggle()
		{
			bool on = !enabled;
			AudioSettings s = AudioSettings.Current;
			if (s != null)
			{
				s.BrawlBeeps = on;
				try
				{
					s.Save();
				}
				catch (Exception e)
				{
					System.Diagnostics.Trace.WriteLine("Couldn't save the brawl beeps setting: " + e.Message);
				}
			}
			SapiSpeech.speak("Alignment beeps " + (on ? "on" : "off"), SapiSpeech.SpeakFlag.interruptable);
		}

		public void tick(FightObject player, FightObject opponent)
		{
			BrawlAlignment.Line line = BrawlAlignment.lineFrom(player.x, player.y, opponent.x, opponent.y);
			// Keep watching while switched off, so switching back on doesn't beep for a line held all along.
			BrawlAlignment.Line beep = watcher.update(line, (DateTime.Now - start).TotalMilliseconds);
			if (beep == BrawlAlignment.Line.none || !enabled || !load())
				return;
			ExtendedAudioBuffer sound;
			switch (beep)
			{
				case BrawlAlignment.Line.ahead:
					sound = ahead;
					break;
				case BrawlAlignment.Line.behind:
					sound = behind;
					break;
				default:
					sound = side;
					DSound.setPan(side, beep == BrawlAlignment.Line.left ? -0.8f : 0.8f);
					break;
			}
			DSound.PlaySound(sound, true, false);
		}

		private bool load()
		{
			if (side != null)
				return true;
			if (loadFailed)
				return false;
			try
			{
				ahead = loadTone(BrawlAlignment.Line.ahead, "brawl-ahead.wav");
				behind = loadTone(BrawlAlignment.Line.behind, "brawl-behind.wav");
				side = loadTone(BrawlAlignment.Line.left, "brawl-side.wav");
				DSound.setPan(ahead, 0f);
				DSound.setPan(behind, 0f);
				return true;
			}
			catch (Exception e)
			{
				// A missing beep must never stop the brawl.
				System.Diagnostics.Trace.WriteLine("Couldn't make the brawl beeps: " + e.Message);
				loadFailed = true;
				cleanUp();
				return false;
			}
		}

		private static ExtendedAudioBuffer loadTone(BrawlAlignment.Line line, String name)
		{
			String folder = Path.Combine(Path.GetTempPath(), "three-d-velocity");
			Directory.CreateDirectory(folder);
			String path = Path.Combine(folder, name);
			File.WriteAllBytes(path, BrawlAlignment.makeWave(line));
			// Brawl sounds are on the always loud channel: the main channel is muted for the whole brawl.
			return DSound.LoadSoundAlwaysLoud(path);
		}

		public void cleanUp()
		{
			DSound.unloadSound(ref ahead);
			DSound.unloadSound(ref behind);
			DSound.unloadSound(ref side);
		}
	}
}
