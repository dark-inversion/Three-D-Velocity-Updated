/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Added in 2027.
*/
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using BPCSharedComponent.ExtendedAudio;

namespace TDV
{
	/// <summary>
	/// The sounds of a fight that the game only loads when something happens: a shot, a hit, a warning, an explosion, an
	/// enemy that joins later. Reading one from disk right then held the game up for a moment, so they are all read while
	/// the fight starts (<see cref="DSound.Preload"/>).
	/// </summary>
	public static class FightSounds
	{
		/// <summary>
		/// File names without .wav, most important first: a phone has room for only part of them. A name starting with a_
		/// is the sound of someone else's aircraft, or of a fight on foot.
		/// </summary>
		private static readonly Regex[] groups = new[] {
			@"(a_)?(gun\d|m\d|cr\d|ci\d|ca\d|bsg\d|sam\d|tg\d)(-\d)?", // shots, and what they hit
			@"danger\d?|fox\d|he\d+|hh?\d|hg\d|h[bcd]|lk\d|lv\d|w\d|p\d|ae", // warnings and the crew
			@"(a_)?d[1-4]|a_d[78]", // explosions
			@"a_(a|e)\d.*", // the engines of aircraft and vehicles
			@"a_j\d.*|c[sle]|a_c[sle]", // Julius
		}.Select(g => new Regex("^(" + g + ")$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)).ToArray();

		/// <summary>Where a sound file comes in the order, or -1 if it isn't one of these.</summary>
		public static int group(String file)
		{
			if (!Path.GetExtension(file).Equals(".wav", StringComparison.OrdinalIgnoreCase))
				return -1;
			String name = Path.GetFileNameWithoutExtension(file);
			return Array.FindIndex(groups, g => g.IsMatch(name));
		}

		public static IEnumerable<String> files()
		{
			return Directory.EnumerateFiles(DSound.SoundPath).Where(f => group(f) >= 0).OrderBy(group).ThenBy(f => f, StringComparer.Ordinal).ToList();
		}
	}
}
