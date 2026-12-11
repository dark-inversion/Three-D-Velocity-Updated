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
	/// The kind of message box to show.
	/// </summary>
	public enum MessageKind
	{
		information,
		question,
		error
	}

	/// <summary>
	/// Desktop services that are not sound, input or speech: message boxes and the window's event queue.
	/// One implementation per platform.
	/// </summary>
	public interface IDesktop
	{
		/// <summary>
		/// Shows a message with an OK button and waits for it to be closed.
		/// </summary>
		void ShowMessage(string text, string caption, MessageKind kind);

		/// <summary>
		/// Asks a yes or no question and waits for the answer.
		/// </summary>
		/// <returns>True for yes.</returns>
		bool AskYesNo(string text, string caption);

		/// <summary>
		/// Handles the window events waiting on the current thread (WinForms' Application.DoEvents on Windows).
		/// </summary>
		void ProcessEvents();

		/// <summary>
		/// Ends the program's event loop.
		/// </summary>
		void Exit();
	}
}
