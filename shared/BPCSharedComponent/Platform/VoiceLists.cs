/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Voice choice and speech speed added (2026).
*/
using System;
using System.Collections.Generic;

namespace BPCSharedComponent.Platform
{
	/// <summary>
	/// Turns the game's speech speed (-10 to 10) into Prism's rate, and orders engine voices for the voice menu.
	/// </summary>
	public static class VoiceLists
	{
		/// <summary>
		/// Prism's (and AVSpeechUtterance's) rate, 0 (slowest) to 1 (fastest), 0.5 being the normal speed: 0.05 a step.
		/// </summary>
		public static float AppleRate(int rate)
		{
			rate = Math.Max(AudioSettings.MinSpeechRate, Math.Min(AudioSettings.MaxSpeechRate, rate));
			return Math.Max(0f, Math.Min(1f, 0.5f + rate * 0.05f));
		}

		/// <summary>
		/// Voices in the given language first (en-US: en-US, then other English, then the rest), each group by name.
		/// </summary>
		public static EngineVoice[] SortEngineVoices(EngineVoice[] voices, string language)
		{
			string lang = (language ?? "").Replace('_', '-');
			string prefix = lang.Split('-')[0];
			int rank(EngineVoice v)
			{
				string l = (v.Language ?? "").Replace('_', '-');
				if (lang.Length > 0 && string.Equals(l, lang, StringComparison.OrdinalIgnoreCase))
					return 0;
				if (prefix.Length > 0 && l.Split('-')[0].Equals(prefix, StringComparison.OrdinalIgnoreCase))
					return 1;
				return 2;
			}
			EngineVoice[] sorted = (EngineVoice[])voices.Clone();
			Array.Sort(sorted, (a, b) => {
				int c = rank(a).CompareTo(rank(b));
				if (c == 0)
					c = string.Compare(a.Language, b.Language, StringComparison.OrdinalIgnoreCase);
				return c != 0 ? c : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
			});
			return sorted;
		}
	}
}
