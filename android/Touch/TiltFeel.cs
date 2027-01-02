/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Android version added in 2026.
*/
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace TDV.Touch
{
	/// <summary>
	/// How the phone feels to fly: the settings under "Touch and tilt". Each has three choices, and the middle one is how the
	/// game is meant to fly.
	/// </summary>
	public sealed class TiltFeel
	{
		public sealed class Setting
		{
			internal string key;
			public string Name { get; internal set; }
			public string[] Choices { get; internal set; }
			/// <summary>Which of the choices is on.</summary>
			public int Choice
			{
				get { return choice; }
				internal set { choice = value; }
			}
			private volatile int choice = Normal;

			public string Describe()
			{
				return Name + ": " + Choices[Choice];
			}

			/// <summary>Goes on to the next choice, and from the last to the first.</summary>
			public void Next()
			{
				Choice = (Choice + 1) % Choices.Length;
			}

			internal T pick<T>(T first, T normal, T last)
			{
				return Choice == 0 ? first : Choice == Normal ? normal : last;
			}
		}

		public const string FileName = "touch.cfg";
		private const int Normal = 1;

		public readonly Setting Bank = new Setting { key = "bank", Name = "Bank sensitivity", Choices = new[] { "low", "normal", "high" } };
		public readonly Setting Nose = new Setting { key = "nose", Name = "Nose sensitivity", Choices = new[] { "low", "normal", "high" } };
		public readonly Setting Level = new Setting { key = "level", Name = "Level zone", Choices = new[] { "narrow", "normal", "wide" } };
		public readonly Setting Roll = new Setting { key = "roll", Name = "Barrel roll", Choices = new[] { "starts sooner", "normal", "starts later" } };
		public readonly Setting Flip = new Setting { key = "splits", Name = "Split-S", Choices = new[] { "easier to start", "normal", "harder to start" } };

		public IReadOnlyList<Setting> Settings { get; }

		public TiltFeel()
		{
			Settings = new[] { Bank, Nose, Level, Roll, Flip };
		}

		/// <summary>Degrees of tilt for each step of the stick.</summary>
		public float BankDegreesPerStep { get { return Bank.pick(6f, 4.5f, 3.25f); } }
		public float NoseDegreesPerStep { get { return Nose.pick(7f, 5f, 3.5f); } }

		/// <summary>Degrees either side of level that count as level, so a hand that isn't perfectly still flies straight.</summary>
		public float DeadZone { get { return Level.pick(5f, 8f, 12f); } }

		/// <summary>How far over to one side, in degrees, a barrel roll starts.</summary>
		public double RollDegrees { get { return Roll.pick(55, 65, 78); } }

		/// <summary>The split-S only starts if the phone was near level this recently; a slower pull is just a climb.</summary>
		public int FlipMs { get { return Flip.pick(1200, 800, 550); } }
		/// <summary>How far the flip must go, in degrees from level.</summary>
		public double FlipDegrees { get { return Flip.pick(45, 50, 55); } }
		/// <summary>How far up the screen must face, in degrees: 90 is upright.</summary>
		public double FlipUpright { get { return Flip.pick(70, 80, 88); } }

		public void Reset()
		{
			foreach (Setting s in Settings)
				s.Choice = Normal;
		}

		/// <summary>Reads what was saved. What's missing or makes no sense stays as it is.</summary>
		public void Load(string file)
		{
			if (!File.Exists(file))
				return;
			foreach (string line in File.ReadAllLines(file))
			{
				int equals = line.IndexOf('=');
				if (equals < 0 || !int.TryParse(line.Substring(equals + 1), NumberStyles.None, CultureInfo.InvariantCulture, out int choice))
					continue;
				foreach (Setting s in Settings)
					if (s.key == line.Substring(0, equals) && choice < s.Choices.Length)
						s.Choice = choice;
			}
		}

		public void Save(string file)
		{
			List<string> lines = new List<string>();
			foreach (Setting s in Settings)
				lines.Add(s.key + "=" + s.Choice.ToString(CultureInfo.InvariantCulture));
			File.WriteAllLines(file, lines);
		}
	}
}
