/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Platform layer added for the cross-platform port (2026).
*/
using System.Windows.Forms;
using BPCSharedComponent.Platform;
using BPCSharedComponent.Platform.Windows;

namespace TDV
{
	/// <summary>
	/// The one place that picks the platform: Windows services (SharpDX, SAPI/NVDA/JAWS) and the WinForms window.
	/// ClientPlatform.Sdl.cs is the macOS version; the project file compiles one or the other.
	/// </summary>
	internal static class ClientPlatform
	{
		/// <summary>
		/// Installs sound, input, speech and desktop services. Call first thing at start-up.
		/// </summary>
		public static void Install()
		{
			AudioSettings.Current = AudioSettings.Load(Addendums.File.appPath);
			WindowsPlatform.Install(AudioSettings.Current);
		}

		/// <summary>
		/// Opens the game window and runs it until the game exits. The window starts GameFlow.startGame.
		/// </summary>
		public static void RunGameWindow()
		{
			Application.Run(new GUI());
		}
	}
}
