/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Platform layer added for the cross-platform port (2026).
*/
using System;

namespace BPCSharedComponent.Platform
{
	/// <summary>
	/// Speaks text through a screen reader or a text-to-speech voice. One implementation per platform.
	/// </summary>
	public interface ISpeechBackend
	{
		/// <summary>
		/// Gets the screen readers ready, if any are installed. Safe to call more than once.
		/// </summary>
		void InitializeScreenReaders();

		/// <summary>
		/// Sends text to a running screen reader.
		/// </summary>
		/// <param name="text">What to say.</param>
		/// <param name="interrupt">True to stop what the screen reader is saying first.</param>
		/// <returns>True if a screen reader took the text; false if none is running.</returns>
		bool SpeakThroughScreenReader(string text, bool interrupt);

		/// <summary>
		/// Stops any screen reader speech.
		/// </summary>
		void StopScreenReader();

		/// <summary>
		/// Starts saying text with the system's text-to-speech voice and returns right away.
		/// </summary>
		void SpeakWithVoice(string text);

		/// <summary>
		/// Whether the text-to-speech voice is talking.
		/// </summary>
		bool IsVoiceSpeaking { get; }

		/// <summary>
		/// Stops the text-to-speech voice.
		/// </summary>
		void StopVoice();

		/// <summary>
		/// Whether the screen reader speech this program started is still being spoken, or null if the
		/// platform can't tell (Windows screen readers, VoiceOver announcements), in which case the game
		/// estimates it from the reading speed measured at first start.
		/// </summary>
		bool? IsScreenReaderSpeaking { get; }

		/// <summary>
		/// How screen reader speech is sent. Only the Mac has a choice; other platforms ignore it.
		/// </summary>
		ScreenReaderOutput ScreenReaderOutput { get; set; }

		/// <summary>
		/// The names of the installed text-to-speech voices, for the system voice. Empty if they can't be listed.
		/// </summary>
		string[] ListVoices();

		/// <summary>
		/// Sets the voice and speed of the system voice (not the screen reader).
		/// </summary>
		/// <param name="voice">A name from <see cref="ListVoices"/>, or null for the system's default voice.</param>
		/// <param name="rate">-10 (slowest) to 10 (fastest); 0 keeps the system's own speed.</param>
		void SetVoiceOptions(string voice, int rate);

		/// <summary>
		/// True if screen reader speech is spoken by the platform's own speech engine, whose voice and speed the
		/// game chooses (the Mac's "Apple speech"), rather than by a screen reader with its own settings.
		/// </summary>
		bool UsesEngineVoice { get; }

		/// <summary>
		/// The voices of that engine. Empty where there is none.
		/// </summary>
		EngineVoice[] ListEngineVoices();

		/// <summary>
		/// Sets the engine's voice (an <see cref="EngineVoice.Id"/>, or null for the default) and speed (-10 to 10, 0 = normal).
		/// </summary>
		void SetEngineVoice(string id, int rate);

		/// <summary>
		/// Lets the screen reader handle keys again (when the game loses the focus or quits).
		/// </summary>
		void EnableScreenReaderKeys();

		/// <summary>
		/// Stops the screen reader from taking the game's keys while the game has the focus.
		/// </summary>
		void DisableScreenReaderKeys();
	}

	/// <summary>
	/// A voice of the platform's speech engine.
	/// </summary>
	public struct EngineVoice
	{
		/// <summary>What the voice is saved as.</summary>
		public string Id;
		public string Name;
		/// <summary>Language code, such as en-US.</summary>
		public string Language;

		public EngineVoice(string id, string name, string language)
		{
			Id = id;
			Name = name;
			Language = language;
		}

		/// <summary>As the voice menu says it: "Samantha, en-US", plus "enhanced" or "premium" for the better downloads.</summary>
		public string SpokenName
		{
			get
			{
				string s = Name + (string.IsNullOrEmpty(Language) ? "" : ", " + Language);
				string id = (Id ?? "").ToLowerInvariant();
				if (id.Contains("premium"))
					s += ", premium";
				else if (id.Contains("enhanced"))
					s += ", enhanced";
				return s;
			}
		}
	}

	/// <summary>
	/// How screen reader speech is sent on the Mac.
	/// </summary>
	public enum ScreenReaderOutput
	{
		/// <summary>The screen reader if it is running, otherwise the system voice. On the Mac, Apple speech.</summary>
		AutoDetect,
		/// <summary>Mac: Apple speech (the built-in speech engine). Elsewhere the same as AutoDetect.</summary>
		ScreenReader,
		/// <summary>Mac only: VoiceOver announcements, the way the game spoke before; they can be cut off.</summary>
		Announcements,
		/// <summary>Linux only: straight through Orca (49 or later) over its D-Bus service, in Orca's own voice.</summary>
		Orca,
		/// <summary>Linux only: straight through the Linda screen reader (its Orca-style D-Bus service, or "linda say").</summary>
		Linda,
		/// <summary>Windows only: through whichever screen reader the Prism library finds, else the same as AutoDetect.</summary>
		Prism
	}
}
