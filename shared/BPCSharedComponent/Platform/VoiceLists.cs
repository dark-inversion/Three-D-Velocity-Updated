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
using System.Diagnostics;
using System.Text.RegularExpressions;

namespace BPCSharedComponent.Platform
{
	/// <summary>
	/// Reads the voice lists of the Mac "say" command and Speech Dispatcher's "spd-say", and turns the game's
	/// speech speed (-10 to 10) into each command's own units.
	/// </summary>
	public static class VoiceLists
	{
		// "say -v ?" prints one voice a line: the name (which may hold spaces and brackets), the language code,
		// then "#" and a sample sentence. For example: "Eddy (English (US)) en_US    # Hello! My name is Eddy."
		private static readonly Regex sayLine = new Regex(@"^(?<name>.+?)\s+(?<lang>[a-z]{2,3}([_-][A-Za-z0-9]+)*)\s+#", RegexOptions.Compiled);

		/// <summary>
		/// The voice names in the output of "say -v ?".
		/// </summary>
		public static string[] ParseSayVoices(string output)
		{
			List<string> names = new List<string>();
			foreach (string line in lines(output))
			{
				Match m = sayLine.Match(line);
				if (m.Success)
				{
					string name = m.Groups["name"].Value.Trim();
					if (name.Length > 0 && !names.Contains(name))
						names.Add(name);
				}
			}
			return names.ToArray();
		}

		/// <summary>
		/// The voice names in the output of "spd-say -L": a heading line ("NAME LANGUAGE VARIANT"), then one voice a
		/// line. Names may hold spaces, so the last two columns (language and variant) are taken off.
		/// </summary>
		public static string[] ParseSpdVoices(string output)
		{
			List<string> names = new List<string>();
			foreach (string line in lines(output))
			{
				string trimmed = line.Trim();
				if (trimmed.Length == 0 || trimmed.StartsWith("NAME", StringComparison.Ordinal))
					continue;
				string[] parts = Regex.Split(trimmed, @"\s{2,}|\t");
				string name;
				if (parts.Length >= 3)
					name = string.Join(" ", parts, 0, parts.Length - 2);
				else
				{
					string[] words = trimmed.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
					name = words.Length >= 3 ? string.Join(" ", words, 0, words.Length - 2) : words[0];
				}
				name = name.Trim();
				if (name.Length > 0 && !names.Contains(name))
					names.Add(name);
			}
			return names.ToArray();
		}

		/// <summary>
		/// The words a minute for "say -r": 175 (about the Mac's normal speed) at 0, and 10% faster or slower a step,
		/// so -10 is about 67 and 10 about 454.
		/// </summary>
		public static int SayWordsPerMinute(int rate)
		{
			rate = Math.Max(AudioSettings.MinSpeechRate, Math.Min(AudioSettings.MaxSpeechRate, rate));
			return (int)Math.Round(175 * Math.Pow(1.1, rate));
		}

		/// <summary>
		/// AVSpeechUtterance's rate, 0 (slowest) to 1 (fastest), 0.5 being Apple's normal speed: 0.05 a step.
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
			Array.Sort(sorted, (a, b) =>
			{
				int c = rank(a).CompareTo(rank(b));
				if (c == 0)
					c = string.Compare(a.Language, b.Language, StringComparison.OrdinalIgnoreCase);
				return c != 0 ? c : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
			});
			return sorted;
		}

		/// <summary>
		/// Speech Dispatcher's rate, -100 to 100.
		/// </summary>
		public static int SpdRate(int rate)
		{
			return Math.Max(-100, Math.Min(100, rate * 10));
		}

		/// <summary>
		/// Runs a command and returns what it printed, or "" if it couldn't run.
		/// </summary>
		public static string Run(string program, params string[] args)
		{
			try
			{
				ProcessStartInfo info = new ProcessStartInfo(program);
				foreach (string a in args)
					info.ArgumentList.Add(a);
				info.UseShellExecute = false;
				info.CreateNoWindow = true;
				info.RedirectStandardOutput = true;
				info.RedirectStandardError = true;
				using (Process p = Process.Start(info))
				{
					p.StandardError.ReadToEndAsync();
					string output = p.StandardOutput.ReadToEnd();
					p.WaitForExit(5000);
					return output;
				}
			}
			catch (Exception e)
			{
				Trace.WriteLine("Could not run " + program + ": " + e.Message);
				return "";
			}
		}

		private static string[] lines(string output)
		{
			return (output ?? "").Replace("\r", "").Split('\n');
		}
	}
}
