/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Audio settings added for the cross-platform port (2026).
*/
using System;
using System.Collections.Generic;
using System.IO;

namespace BPCSharedComponent.Platform
{
	/// <summary>
	/// Sound settings that must be known before the sound device opens, so they live in their own small
	/// text file (audio.cfg in the data folder, one "name=value" per line) rather than in settings.tdv.
	/// Unknown lines are kept, so older and newer versions of the game can share the file.
	/// </summary>
	public sealed class AudioSettings
	{
		public const string FileName = "audio.cfg";
		private readonly Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		private string path;

		/// <summary>The folder the settings were loaded from (the game's data folder), or null.</summary>
		public string Folder
		{
			get { return path == null ? null : Path.GetDirectoryName(path); }
		}

		/// <summary>
		/// The settings the game started with, or null before start-up has read them.
		/// </summary>
		public static AudioSettings Current { get; set; }

		/// <summary>
		/// The "Headphone 3D audio" option: position sounds with HRTF through OpenAL Soft. Off by default.
		/// </summary>
		public bool Headphone3D
		{
			get { return values.TryGetValue("headphone3d", out string v) && v == "1"; }
			set { values["headphone3d"] = value ? "1" : "0"; }
		}

		/// <summary>
		/// The name of the output device (speakers or headphones) to play through, or null for the system default.
		/// </summary>
		public string OutputDevice
		{
			get { return get("output"); }
			set { set("output", value); }
		}

		/// <summary>
		/// The name of the microphone to use for voice chat, or null for the system default.
		/// </summary>
		public string InputDevice
		{
			get { return get("input"); }
			set { set("input", value); }
		}

		/// <summary>
		/// Whether to take part in voice chat on servers that offer it. On by default.
		/// </summary>
		public bool VoiceChat
		{
			get { return !values.TryGetValue("voicechat", out string v) || v != "0"; }
			set { values["voicechat"] = value ? "1" : "0"; }
		}

		/// <summary>
		/// Whether to say the call sign of each player who starts talking in voice chat. On by default.
		/// </summary>
		public bool AnnounceTalker
		{
			get { return !values.TryGetValue("announcetalker", out string v) || v != "0"; }
			set { values["announcetalker"] = value ? "1" : "0"; }
		}

		/// <summary>
		/// Whether brawls play alignment beeps when the opponent is lined up with the player. On by default; B toggles it in a brawl.
		/// </summary>
		public bool BrawlBeeps
		{
			get { return !values.TryGetValue("brawlbeeps", out string v) || v != "0"; }
			set { values["brawlbeeps"] = value ? "1" : "0"; }
		}

		/// <summary>The highest voice chat volume, in percent.</summary>
		public const int MaxVoiceVolume = 200;

		/// <summary>
		/// Game sound volume in percent, 0 to 100. 100 by default.
		/// </summary>
		public int SoundVolume
		{
			get { return percent("soundvolume", 100, 100); }
			set { values["soundvolume"] = Math.Max(0, Math.Min(100, value)).ToString(System.Globalization.CultureInfo.InvariantCulture); }
		}

		/// <summary>
		/// Voice chat volume in percent, 0 to <see cref="MaxVoiceVolume"/>. 100 by default.
		/// </summary>
		public int VoiceVolume
		{
			get { return percent("voicevolume", 100, MaxVoiceVolume); }
			set { values["voicevolume"] = Math.Max(0, Math.Min(MaxVoiceVolume, value)).ToString(System.Globalization.CultureInfo.InvariantCulture); }
		}

		/// <summary>
		/// The text-to-speech voice the game uses when it speaks with the system voice (not a screen reader),
		/// by name as the system lists it, or null for the system's default voice.
		/// </summary>
		public string SpeechVoice
		{
			get { return get("speechvoice"); }
			set { set("speechvoice", value); }
		}

		/// <summary>
		/// Mac: the voice for Apple speech, by its identifier (such as com.apple.voice.compact.en-US.Samantha),
		/// or null for the default. Kept apart from <see cref="SpeechVoice"/>, which names a "say" voice.
		/// </summary>
		public string AppleVoice
		{
			get { return get("applevoice"); }
			set { set("applevoice", value); }
		}

		/// <summary>The slowest and fastest <see cref="SpeechRate"/>.</summary>
		public const int MinSpeechRate = -10, MaxSpeechRate = 10;

		/// <summary>
		/// How fast the system voice and Apple speech talk, from -10 (slowest) to 10 (fastest). 0, the default,
		/// leaves the normal speed. Screen readers keep their own speed.
		/// </summary>
		public int SpeechRate
		{
			get
			{
				if (values.TryGetValue("speechrate", out string v)
					&& int.TryParse(v, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int n))
					return Math.Max(MinSpeechRate, Math.Min(MaxSpeechRate, n));
				return 0;
			}
			set { values["speechrate"] = Math.Max(MinSpeechRate, Math.Min(MaxSpeechRate, value)).ToString(System.Globalization.CultureInfo.InvariantCulture); }
		}

		private int percent(string key, int fallback, int max)
		{
			if (values.TryGetValue(key, out string v)
				&& int.TryParse(v, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int n))
				return Math.Max(0, Math.Min(max, n));
			return fallback;
		}

		private string get(string key)
		{
			return values.TryGetValue(key, out string v) && v.Length > 0 ? v : null;
		}

		private void set(string key, string value)
		{
			values[key] = value == null ? "" : value.Replace('\r', ' ').Replace('\n', ' ').Trim();
		}

		/// <summary>
		/// Reads the settings from the given data folder. Missing or unreadable files give the defaults.
		/// </summary>
		public static AudioSettings Load(string dataFolder)
		{
			AudioSettings s = new AudioSettings();
			s.path = Path.Combine(dataFolder, FileName);
			try
			{
				if (File.Exists(s.path))
				{
					foreach (string line in File.ReadAllLines(s.path))
					{
						int eq = line.IndexOf('=');
						if (eq > 0)
							s.values[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
					}
				}
			}
			catch (Exception)
			{
				// Defaults: the game must still start with sound.
			}
			return s;
		}

		/// <summary>
		/// Writes the settings back to the file they were loaded from.
		/// </summary>
		public void Save()
		{
			if (path == null)
				return;
			try
			{
				Directory.CreateDirectory(Path.GetDirectoryName(path));
				List<string> lines = new List<string>();
				foreach (KeyValuePair<string, string> kv in values)
					lines.Add(kv.Key + "=" + kv.Value);
				File.WriteAllLines(path, lines);
			}
			catch (Exception)
			{
				// Not being able to save a setting shouldn't stop the game.
			}
		}
	}
}
