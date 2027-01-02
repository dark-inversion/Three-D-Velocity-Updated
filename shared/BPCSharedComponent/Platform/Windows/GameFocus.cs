/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Added for the cross-platform port (2026).
*/
using System;
using System.Runtime.InteropServices;

namespace BPCSharedComponent.Platform.Windows
{
	/// <summary>
	/// Tells whether one of the game's own windows is the window in front, the one that gets the keys.
	/// </summary>
	/// <remarks>
	/// DirectInput's "foreground only" mode was meant to stop the game reading the keyboard while another program is
	/// in front, but the game acquires the keyboard again on every read, and on current Windows that read can still
	/// see keys typed into other programs. Asking Windows which program owns the front window is a check that doesn't
	/// depend on DirectInput. Any window of this process counts (the main window, its text boxes, message boxes the
	/// game opens), so nothing the game shows itself is cut off.
	/// </remarks>
	internal static class GameFocus
	{
		[DllImport("user32.dll")]
		private static extern IntPtr GetForegroundWindow();

		[DllImport("user32.dll")]
		private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

		private static readonly uint ownProcessId = (uint)Environment.ProcessId;

		/// <summary>
		/// True when the window in front belongs to the game. False while another program is in front, and in the
		/// moment during Alt+Tab when no window is in front.
		/// </summary>
		public static bool GameIsInFront
		{
			get
			{
				try
				{
					IntPtr front = GetForegroundWindow();
					if (front == IntPtr.Zero)
						return false;
					GetWindowThreadProcessId(front, out uint processId);
					return processId == ownProcessId;
				}
				catch (DllNotFoundException)
				{
					return true; // Not on Windows: never block input because of this check.
				}
				catch (EntryPointNotFoundException)
				{
					return true;
				}
			}
		}
	}
}
