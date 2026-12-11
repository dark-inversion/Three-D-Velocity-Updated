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
		/// Lets the screen reader handle keys again (when the game loses the focus or quits).
		/// </summary>
		void EnableScreenReaderKeys();

		/// <summary>
		/// Stops the screen reader from taking the game's keys while the game has the focus.
		/// </summary>
		void DisableScreenReaderKeys();
	}
}
