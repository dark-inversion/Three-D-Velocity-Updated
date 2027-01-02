/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*/
using System;
using System.Text;
using System.Diagnostics;
using BPCSharedComponent.ExtendedAudio;
using BPCSharedComponent.Input;
using BPCSharedComponent.Platform;
using System.Threading;

namespace TDV
{
	/// <summary>
	/// Output speech using a common screen reader or the system's text-to-speech voice (SAPI on Windows).
	/// Talking to the screen readers and the voice is done by the platform's <see cref="ISpeechBackend"/>.
	/// </summary>
	public class SapiSpeech
	{
		/// <summary>
		/// Describes speaking methods.
		/// </summary>
		public enum SpeakFlag
		{
			/// <summary>
			/// Start the message and immediately return.
			/// </summary>
			none,
			/// <summary>
			/// The thread blocks until the message finishes speaking.
			/// </summary>
			noInterrupt,
			/// <summary>
			/// The thread blocks until the message finishes speaking, and the currently speaking message, if any, will be flushed.
			/// </summary>
			noInterruptButStop,
			/// <summary>
			/// The thread blocks until a key is pressed or the message finishes speaking.
			/// </summary>
			interruptable,
			/// <summary>
			/// The thread blocks until a key is pressed or the message finishes speaking, and the currently speaking message, if any, will be flushed.
			/// </summary>
			interruptableButStop
		}

		/// <summary>
		/// Defines what screen reader to use.
		/// </summary>
		public enum SpeechSource
		{
			notSet,
			SAPI,
			auto,
			/// <summary>Mac: Apple speech, the built-in speech engine with the game's own voice and speed choice. Elsewhere like auto.</summary>
			screenReader,
			/// <summary>Mac: VoiceOver announcements, the way the game spoke before 2026's fix; they can be cut off.</summary>
			announcements,
			/// <summary>Linux: straight through Orca, in its own voice (Speech Dispatcher when Orca isn't running).</summary>
			orca,
			/// <summary>Linux: straight through Linda, in its own voice (Speech Dispatcher when Linda isn't running).</summary>
			linda,
			/// <summary>Windows: through whichever screen reader the Prism library finds, otherwise the system voice.</summary>
			prism
		}

		/// <summary>The highest SpeechSource value this version knows; settings files with more fall back to auto.</summary>
		public const int lastSource = (int)SpeechSource.prism;

		/// <summary>True for every choice that speaks through a screen reader rather than the system voice.</summary>
		public static bool usesScreenReader(SpeechSource s)
		{
			return s == SpeechSource.auto || s == SpeechSource.screenReader || s == SpeechSource.announcements
				|| s == SpeechSource.orca || s == SpeechSource.linda || s == SpeechSource.prism;
		}

		/// <summary>How the platform should send screen reader speech for a choice (only the Mac has more than one way).</summary>
		public static ScreenReaderOutput outputFor(SpeechSource s)
		{
			switch (s)
			{
				case SpeechSource.screenReader:
					return ScreenReaderOutput.ScreenReader;
				case SpeechSource.announcements:
					return ScreenReaderOutput.Announcements;
				case SpeechSource.orca:
					return OperatingSystem.IsLinux() ? ScreenReaderOutput.Orca : ScreenReaderOutput.AutoDetect;
				case SpeechSource.linda:
					return OperatingSystem.IsLinux() ? ScreenReaderOutput.Linda : ScreenReaderOutput.AutoDetect;
				case SpeechSource.prism:
					return OperatingSystem.IsWindows() ? ScreenReaderOutput.Prism : ScreenReaderOutput.AutoDetect;
				default:
					return ScreenReaderOutput.AutoDetect;
			}
		}

		// True while the platform reports when screen reader speech ends (Mac), so no estimate is needed.
		private static volatile bool screenReaderTracked;
		private static Stopwatch watch = new Stopwatch();
		public static float screenReaderRate = 0f; // How many ms to speak one word.
		private static long timeRequiredToSpeak = 0; // How many ms will be required to speak the current string of text?
		private static string lastSpokenString = "";
		/// <summary>The last thing spoken, before its numbers were written out as words.</summary>
		public static string lastText { get; private set; } = "";
		private static SpeechSource m_source;
		public static SpeechSource source
		{
			get { return m_source; }
		}

		private static ISpeechBackend backend
		{
			get { return PlatformServices.Speech; }
		}

		/// <summary>
		/// Sets the screen reader to use.
		/// </summary>
		/// <param name="source">The speaking source, such as SpeechSource.JAWS</param>
		public static void setSource(SpeechSource source)
		{
			m_source = source;
			System.Diagnostics.Trace.WriteLine("Set speech source to " + source);
			backend.ScreenReaderOutput = outputFor(source);
			if (source != SpeechSource.SAPI)
				backend.InitializeScreenReaders();
		}

		public static void speak(String sayString)
		{
			speak(sayString, SpeakFlag.none);
		}

		/// <summary>
		/// Expands a string so that numbers are written out in their word equivalents. This function is used to give the API an idea of how many words are in a number in the given string so that speech delays can be properly assessed. This function does not insert hyphens between number words, since we use white space to count the number of words in a string. So fifty-five is returned as fifty five.
		/// </summary>
		/// <param name="text">The string to process.</param>
		/// <returns>The expanded string. For example, 'there are 55 lines to go' would be expanded to 'there are fifty five lines to go'</returns>
		private static String processText(String text)
		{
			// This used to send any word that parsed as a number, such as "1," from a stats line, to a converter
			// that only understood plain digits, and the game crashed.
			try
			{
				return SpokenNumbers.expand(text);
			}
			catch (Exception)
			{
				return text; // Speak it as it is rather than end the game.
			}
		}

		/// <summary>
		/// Says something through the speech source.
		/// </summary>
		/// <param name="sayString">The string to speak</param>
		/// <param name="flag">The way the string should be spoken. For example, if noInterrupt is passed, then the thread is halted until the message is finished speaking. See the flags enum for a description of each flag.</param>
		public static void speak(string sayString, SpeakFlag flag, bool replaceCurrent = false)
		{
			lastText = sayString;
			if (replaceCurrent)
				purge();
			if (flag == SpeakFlag.interruptableButStop || flag == SpeakFlag.noInterruptButStop)
			{
				purge();
			}
			AnnouncementLog.addText(sayString); // kept for the "what just happened" key while flying
			sayString = processText(sayString);
			lastSpokenString = sayString;
			if (usesScreenReader(source))
			{
				if (backend.SpeakThroughScreenReader(sayString, flag == SpeakFlag.interruptableButStop || flag == SpeakFlag.noInterruptButStop))
				{
					if (backend.IsScreenReaderSpeaking.HasValue)
					{
						// The platform says when it's done (the Mac's speech synthesizer), so wait for that instead of
						// guessing from the reading speed. The guess was short, and the next line cut this one off.
						watch.Reset();
						timeRequiredToSpeak = 0;
						screenReaderTracked = true;
						if (flag != SpeakFlag.none)
						{
							Stopwatch startWait = Stopwatch.StartNew();
							while (!isSpeaking() && startWait.ElapsedMilliseconds < 1000)
								Thread.Sleep(5);
						}
					}
					else
					{
						screenReaderTracked = false;
						startSpeakTimerOn(sayString);
					}
				}
				else
				{
					// No screen reader took it (Windows, with none running). Before, the line was simply lost.
					watch.Reset(); // the last line's estimate, which would hide what the voice reports
					speakWithVoice(sayString);
				}
			}
			else
			{
				speakWithVoice(sayString);
			}
			if (flag == SpeakFlag.none)
				return;
			if (flag == SpeakFlag.interruptable || flag == SpeakFlag.interruptableButStop)
			{
				while (DXInput.isKeyHeldDown() || DXInput.isJSButtonHeldDown())
				{ // So the loop doesn't break if we hold ENTER for too long.
					if (!isSpeaking())
						break;
					Thread.Sleep(0);
				}
			}
			while (isSpeaking())
			{
				if (flag == SpeakFlag.interruptable || flag == SpeakFlag.interruptableButStop)
				{
					if (DXInput.isKeyHeldDown() || DXInput.isJSButtonHeldDown())
						break;
				}
				Thread.Sleep(10);
			}
		}

		private static void speakWithVoice(string text)
		{
			screenReaderTracked = false;
			backend.SpeakWithVoice(text);
			// Wait for SAPI to actually begin speaking, otherwise we'll get a race condition where a query to isSpeaking will return false if
			// SAPI takes a little while to start speaking the string.
			// Give up after a second, in case the voice could not start at all (it would never report speaking).
			Stopwatch startWait = Stopwatch.StartNew();
			while (!isSpeaking() && startWait.ElapsedMilliseconds < 1000)
				Thread.Sleep(0);
		}

		/// <summary>
		/// Gets the last spoken string.
		/// </summary>
		/// <returns>The last string to be spoken by the speech source</returns>
		public static string getRepeat()
		{
			return lastSpokenString;
		}

		/// <summary>
		/// Applicable to SpeechSource.SAPI only.
		/// </summary>
		/// <returns>True if the TTS is speaking, false otherwise</returns>
		public static bool isSpeaking()
		{
			if (watch.IsRunning)
				return watch.ElapsedMilliseconds < timeRequiredToSpeak;
			if (screenReaderTracked)
				return backend.IsScreenReaderSpeaking == true;
			return backend.IsVoiceSpeaking;
		}

		/// <summary>
		/// Stops speech. This method guarantees that when it returns, both SAPI and the screen reader will be stopped. We achieve this by blocking on the asyncCancel function for SAPI.
		/// </summary>
		public static void purge()
		{
			watch.Reset();
			timeRequiredToSpeak = 0;
			screenReaderTracked = false;
			backend.StopVoice();
			// Block here so we don't get a race condition while canceling the voice.
			while (isSpeaking())
				Thread.Sleep(0);
			backend.StopScreenReader();
		}

		/// <summary>
		/// This method should be run just before the program shuts down. It will reinstate the JAWS keyboard hook.
		/// </summary>
		public static void cleanUp()
		{
			enableJAWSHook();
		}

		/// <summary>
		/// Reinstates the JAWS keyboard hook.
		/// </summary>
		public static void enableJAWSHook()
		{
			backend.EnableScreenReaderKeys();
		}

		/// <summary>
		/// Disables the JAWS keyboard hook.
		/// </summary>
		public static void disableJAWSHook()
		{
			backend.DisableScreenReaderKeys();
		}

		public static void playOrSpeakMenu(String soundFile, String text)
		{
			Common.executeSvOrSr(() => SelfVoice.playOrSay(soundFile, text), () => speak(text, SpeakFlag.noInterrupt), Options.menuVoiceMode);
		}

		public static void playOrSpeakStatus(String soundFile, String text)
		{
			Common.executeSvOrSr(() => SelfVoice.playOrSay(soundFile, text), () => speak(text, SpeakFlag.noInterrupt), Options.statusVoiceMode);
		}

		private static void startSpeakTimerOn(String text)
		{
			timeRequiredToSpeak = (long)(text.Split(' ').Length * screenReaderRate);
			watch.Reset();
			watch.Start();
		}

	}
}
