/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Speech choices named for each system (2026).
*/
using System;

namespace TDV
{
	/// <summary>
	/// The "Speak with" choices in Options > Speech, named for the system the game runs on:
	/// there is no Microsoft SAPI on a Mac, and only the Mac has a VoiceOver choice.
	/// </summary>
	public static class SpeechChoices
	{
		public struct Choice
		{
			public string name;
			public SapiSpeech.SpeechSource source;

			public Choice(string name, SapiSpeech.SpeechSource source)
			{
				this.name = name;
				this.source = source;
			}
		}

		public enum Platform
		{
			windows,
			mac,
			linux,
			android
		}

		public static Platform current
		{
			get
			{
				if (OperatingSystem.IsWindows())
					return Platform.windows;
				if (OperatingSystem.IsAndroid())
					return Platform.android;
				return OperatingSystem.IsMacOS() ? Platform.mac : Platform.linux;
			}
		}

		/// <summary>What the platform's own speech engine is called (see ISpeechBackend.UsesEngineVoice).</summary>
		public static string engineName
		{
			get { return current == Platform.android ? "Phone speech" : "Apple speech"; }
		}

		/// <summary>Where to get more voices for that engine.</summary>
		public static string moreVoicesHelp
		{
			get
			{
				return current == Platform.android
					? "More voices can be downloaded in the phone's settings, under Accessibility, Text-to-speech output."
					: "More voices can be downloaded in System Settings, Accessibility, Spoken Content, System voice, Manage voices.";
			}
		}

		public static Choice[] forThisComputer()
		{
			return forPlatform(current);
		}

		public static Choice[] forPlatform(Platform p)
		{
			switch (p)
			{
				case Platform.mac:
					return new Choice[] {
						new Choice("Apple speech, the built-in speech engine, with its own voice and speed", SapiSpeech.SpeechSource.screenReader),
						new Choice("System voice, the say command, a backup", SapiSpeech.SpeechSource.SAPI),
						new Choice("VoiceOver announcements, a backup, which can cut long lines off", SapiSpeech.SpeechSource.announcements)
					};
				case Platform.android:
					return new Choice[] {
						new Choice("Phone speech, the phone's own text to speech, with its own voice and speed", SapiSpeech.SpeechSource.screenReader)
					};
				case Platform.linux:
					return new Choice[] {
						new Choice("System voice, through Speech Dispatcher", SapiSpeech.SpeechSource.SAPI),
						new Choice("Speech Dispatcher, for any Linux screen reader", SapiSpeech.SpeechSource.auto),
						new Choice("Orca, straight through Orca in its own voice (Orca 49 or later)", SapiSpeech.SpeechSource.orca),
						new Choice("Linda, straight through Linda in its own voice", SapiSpeech.SpeechSource.linda)
					};
				default:
					return new Choice[] {
						new Choice("Microsoft SAPI", SapiSpeech.SpeechSource.SAPI),
						new Choice("Auto detect: JAWS or NVDA when running, otherwise Microsoft SAPI", SapiSpeech.SpeechSource.auto),
						new Choice("Prism: JAWS, NVDA, ZoomText, PC-Talker and more when running, otherwise Microsoft SAPI", SapiSpeech.SpeechSource.prism)
					};
			}
		}

		/// <summary>
		/// The name of a choice on this computer. Mac-only choices read in a settings file copied to another system are auto detect there.
		/// </summary>
		public static string nameOf(SapiSpeech.SpeechSource source)
		{
			return nameOf(source, current);
		}

		public static string nameOf(SapiSpeech.SpeechSource source, Platform p)
		{
			source = asListed(source, p);
			Choice[] choices = forPlatform(p);
			foreach (Choice c in choices)
			{
				if (c.source == source)
					return c.name;
			}
			return source == SapiSpeech.SpeechSource.SAPI ? choices[0].name : "Auto detect";
		}

		/// <summary>
		/// The choice a source is listed as: on the Mac, auto detect (the first-start default) is Apple speech.
		/// </summary>
		public static SapiSpeech.SpeechSource asListed(SapiSpeech.SpeechSource source, Platform p)
		{
			// The Linux screen reader choices, read in a settings file copied to Windows or a Mac, are auto detect there.
			if (p != Platform.linux && (source == SapiSpeech.SpeechSource.orca || source == SapiSpeech.SpeechSource.linda))
				source = SapiSpeech.SpeechSource.auto;
			if (p != Platform.windows && source == SapiSpeech.SpeechSource.prism)
				source = SapiSpeech.SpeechSource.auto;
			if (p == Platform.android)
				return SapiSpeech.SpeechSource.screenReader;
			if (p == Platform.mac && (source == SapiSpeech.SpeechSource.auto || source == SapiSpeech.SpeechSource.notSet))
				return SapiSpeech.SpeechSource.screenReader;
			return source;
		}

		/// <summary>The position of a source in this computer's list, or 0.</summary>
		public static int indexOf(SapiSpeech.SpeechSource source)
		{
			Platform p = current;
			source = asListed(source, p);
			return Math.Max(0, Array.FindIndex(forPlatform(p), c => c.source == source));
		}

		/// <summary>
		/// A speed (-10 to 10) as spoken: "normal speed", "3 faster" or "5 slower".
		/// </summary>
		public static string rateName(int rate)
		{
			if (rate == 0)
				return "normal speed";
			return Math.Abs(rate) + (rate > 0 ? " faster" : " slower");
		}

		/// <summary>
		/// The screen reader speeds offered at first start and in Speech options, slowest first. The game can't tell when a
		/// Windows or Linux screen reader has finished talking, so it guesses from the number of words and this pace
		/// (milliseconds a word) before it speaks the next thing. Too slow a pace makes the game wait; too fast cuts speech off.
		/// </summary>
		public static readonly string[] ScreenReaderPaceNames = { "Slow", "Normal", "Fast", "Very fast" };
		/// <summary>Milliseconds a word for each of <see cref="ScreenReaderPaceNames"/>: about 150, 250, 400 and 600 words a minute.</summary>
		public static readonly float[] ScreenReaderPaceMs = { 400f, 240f, 150f, 100f };

		/// <summary>The pace a saved milliseconds-a-word value is closest to, as an index into <see cref="ScreenReaderPaceNames"/>.</summary>
		public static int nearestScreenReaderPace(float msPerWord)
		{
			int best = 1;
			for (int i = 0; i < ScreenReaderPaceMs.Length; i++)
				if (Math.Abs(ScreenReaderPaceMs[i] - msPerWord) < Math.Abs(ScreenReaderPaceMs[best] - msPerWord))
					best = i;
			return best;
		}

		/// <summary>How a saved pace is read out in Speech options: a preset's name, or "measured" for a test result between them.</summary>
		public static string screenReaderPaceName(float msPerWord)
		{
			if (msPerWord <= 0f)
				return "not set";
			int i = nearestScreenReaderPace(msPerWord);
			return Math.Abs(ScreenReaderPaceMs[i] - msPerWord) < 1f ? ScreenReaderPaceNames[i] : "measured, " + (int)Math.Round(60000f / msPerWord) + " words a minute";
		}
	}
}
