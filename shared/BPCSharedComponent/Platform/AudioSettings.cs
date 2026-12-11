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
			try {
				if (File.Exists(s.path)) {
					foreach (string line in File.ReadAllLines(s.path)) {
						int eq = line.IndexOf('=');
						if (eq > 0)
							s.values[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
					}
				}
			} catch (Exception) {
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
			try {
				Directory.CreateDirectory(Path.GetDirectoryName(path));
				List<string> lines = new List<string>();
				foreach (KeyValuePair<string, string> kv in values)
					lines.Add(kv.Key + "=" + kv.Value);
				File.WriteAllLines(path, lines);
			} catch (Exception) {
				// Not being able to save a setting shouldn't stop the game.
			}
		}
	}
}
