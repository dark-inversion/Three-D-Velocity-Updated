/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Added (Dec 2026): speaker levels for panned sounds, shared by the Windows and SDL sound code. The stereo levels are
* Olivier Bert's (munawarb/Three-D-Velocity pull request 119, 2020). Before, both sides of a stereo sound went to the
* left speaker, so the roll sounds came from the left whichever way the jet rolled.
*/
using System;

namespace BPCSharedComponent.Platform
{
	/// <summary>Works out how loud each channel of a panned sound is in each speaker.</summary>
	public static class PanLevels
	{
		/// <summary>
		/// The level table XAudio2 expects: [speaker * sourceChannels + source channel].
		/// Mono: left and right share the sound, half each in the center, all on one side when panned fully.
		/// Stereo: unchanged in the center; panned, the far channel moves over to the near side.
		/// </summary>
		/// <param name="sourceChannels">1 for mono, 2 for stereo.</param>
		/// <param name="speakers">How many speakers the table is for.</param>
		/// <param name="leftSpeakers">Indices of the speakers on the left.</param>
		/// <param name="rightSpeakers">Indices of the speakers on the right.</param>
		/// <param name="pan">-1 is fully left, 0 the center and 1 fully right.</param>
		public static float[] Calculate(int sourceChannels, int speakers, int[] leftSpeakers, int[] rightSpeakers, float pan)
		{
			float[] levels = new float[sourceChannels * speakers];
			if (sourceChannels == 2)
			{
				float toLeft = Math.Max(0f, -pan), toRight = Math.Max(0f, pan);
				set(levels, 2, leftSpeakers, 0, 1f - toRight - toLeft / 2);
				set(levels, 2, leftSpeakers, 1, toLeft / 2);
				set(levels, 2, rightSpeakers, 0, toRight / 2);
				set(levels, 2, rightSpeakers, 1, 1f - toLeft - toRight / 2);
			}
			else
			{
				set(levels, sourceChannels, leftSpeakers, 0, 0.5f - pan / 2);
				set(levels, sourceChannels, rightSpeakers, 0, 0.5f + pan / 2);
			}
			return levels;
		}

		private static void set(float[] levels, int sourceChannels, int[] speakers, int source, float level)
		{
			foreach (int speaker in speakers)
			{
				int i = speaker * sourceChannels + source;
				if (i < levels.Length)
					levels[i] = level;
			}
		}
	}
}
