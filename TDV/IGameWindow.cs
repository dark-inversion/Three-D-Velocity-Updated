/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Platform layer added for the cross-platform port (2026).
*/
using System;

namespace TDV
{
	/// <summary>
	/// The game window as the rest of the game sees it: text entry, the multiplayer chat panel and the busy cursor.
	/// On Windows this is the WinForms form in GUI.cs; another platform supplies its own.
	/// Every method may be called from game threads, not just the window's own thread.
	/// </summary>
	public interface IGameWindow
	{
		/// <summary>
		/// Lets the user type a line of text. Blocks until ENTER or ESCAPE is pressed.
		/// </summary>
		/// <param name="defaultText">Text to start with.</param>
		/// <param name="password">True to hide what is typed.</param>
		/// <returns>The text entered, or an empty string if ESCAPE was pressed.</returns>
		String receiveInput(String defaultText, bool password);

		/// <summary>
		/// Lets the user type a line of text, starting empty.
		/// </summary>
		String receiveInput();

		void startWaitCursor();
		void stopWaitCursor();

		/// <summary>
		/// Shows the chat panel with the given title.
		/// </summary>
		void startChat(String caption);

		/// <summary>
		/// Hides the chat panel.
		/// </summary>
		void leaveChat();

		/// <summary>
		/// Adds a line to the chat history, if the chat panel is showing.
		/// </summary>
		void addToHistory(String message);

		/// <summary>
		/// Copies the current chat message (Client.getCurrentMessage) to the clipboard.
		/// </summary>
		void copyMessage();

		/// <summary>
		/// Replaces the chat member list.
		/// </summary>
		void commit(ChatRoomMember[] members);

		void add(ChatRoomMember member);
		void remove(ChatRoomMember member);
	}
}
