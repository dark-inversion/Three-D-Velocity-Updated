/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Platform layer added for the cross-platform port (2026).
*/
using System;
using System.IO;
using System.Runtime.InteropServices;

namespace BPCSharedComponent.Platform.Sdl
{
	/// <summary>
	/// Message boxes through SDL. They are shown on the main thread, where macOS requires them;
	/// a game thread that asks for one waits until it is closed, just as with WinForms.
	/// </summary>
	public sealed unsafe class SdlDesktop : IDesktop
	{
		public void ShowMessage(string text, string caption, MessageKind kind)
		{
			uint flags = kind == MessageKind.error ? SDL.MESSAGEBOX_ERROR : SDL.MESSAGEBOX_INFORMATION;
			announce(caption + ". " + text + " Press Return to close.");
			// No parent window: a free-standing dialog that VoiceOver moves to, rather than a sheet on the game window.
			SdlPlatform.RunOnMainThread(() => SDL.ShowSimpleMessageBox(flags, caption, text, IntPtr.Zero));
		}

		public bool AskYesNo(string text, string caption)
		{
			bool yes = false;
			announce(caption + ". " + text + " Return for yes, Escape for no.");
			SdlPlatform.RunOnMainThread(() =>
			{
				byte[] yesText = SDL.Utf8("Yes"), noText = SDL.Utf8("No"), title = SDL.Utf8(caption), message = SDL.Utf8(text);
				fixed (byte* y = yesText, n = noText, t = title, m = message)
				{
					SDL.MessageBoxButtonData* buttons = stackalloc SDL.MessageBoxButtonData[2];
					buttons[0] = new SDL.MessageBoxButtonData { flags = SDL.MESSAGEBOX_BUTTON_RETURNKEY_DEFAULT, buttonID = 1, text = (IntPtr)y };
					buttons[1] = new SDL.MessageBoxButtonData { flags = SDL.MESSAGEBOX_BUTTON_ESCAPEKEY_DEFAULT, buttonID = 0, text = (IntPtr)n };
					SDL.MessageBoxData data = new SDL.MessageBoxData
					{
						flags = SDL.MESSAGEBOX_INFORMATION,
						window = IntPtr.Zero,
						title = (IntPtr)t,
						message = (IntPtr)m,
						numbuttons = 2,
						buttons = buttons,
						colorScheme = IntPtr.Zero
					};
					int pressed = 0;
					if (SDL.SDL_ShowMessageBox(&data, &pressed) != 0)
						yes = pressed == 1;
				}
			});
			return yes;
		}

		/// <summary>
		/// The game window has nothing VoiceOver can read, and a dialog doesn't always get VoiceOver's
		/// attention, so say what the dialog says before showing it.
		/// </summary>
		private static void announce(string text)
		{
			try
			{
				ISpeechBackend speech = PlatformServices.Speech;
				speech.StopVoice();
				speech.SpeakThroughScreenReader(text, true);
			}
			catch (Exception)
			{
				// Speech is a help here; the dialog still shows.
			}
		}

		/// <summary>
		/// Nothing to do: SDL's events are handled by the window's loop on the main thread, not by game threads.
		/// </summary>
		public void ProcessEvents()
		{
		}

		public void Exit()
		{
			SdlPlatform.RequestQuit();
		}
	}

	/// <summary>
	/// Installs the SDL3/OpenAL Soft implementations of the platform services (the Mac and Linux games).
	/// </summary>
	public static unsafe class SdlPlatform
	{
		/// <summary>
		/// The game window, once it is open. Message boxes are attached to it.
		/// </summary>
		public static IntPtr Window;

		/// <summary>
		/// Set when something asked the program to end; the window's loop stops.
		/// </summary>
		public static volatile bool QuitRequested;

		/// <summary>
		/// Call once at start-up on the main thread, before the game uses sound, input, speech or message boxes.
		/// </summary>
		/// <param name="audioSettings">The sound settings; null for the defaults.</param>
		public static void Install(AudioSettings audioSettings = null)
		{
			useGameDataFolder();
			// Keep reading the joystick while another window (such as a VoiceOver dialog) has the focus,
			// as DirectInput did in background mode.
			SDL.SetHint("SDL_JOYSTICK_ALLOW_BACKGROUND_EVENTS", "1");
			// Keep Command-Q and the window's close button working, but don't let SDL quit on its own.
			SDL.SetHint("SDL_QUIT_ON_LAST_WINDOW_CLOSE", "0");
			if (SDL.SDL_Init(SDL.INIT_VIDEO | SDL.INIT_JOYSTICK | SDL.INIT_GAMEPAD | SDL.INIT_EVENTS) == 0)
				throw new InvalidOperationException("SDL could not start: " + SDL.GetError());
			PlatformServices.Input = new SdlInputBackend();
			PlatformServices.Audio = new OpenAlBackend(audioSettings != null && audioSettings.Headphone3D, audioSettings?.OutputDevice);
			PlatformServices.Speech = OperatingSystem.IsMacOS() ? new MacSpeech() : new LinuxSpeech();
			if (audioSettings != null)
			{
				PlatformServices.Speech.SetVoiceOptions(audioSettings.SpeechVoice, audioSettings.SpeechRate);
				PlatformServices.Speech.SetEngineVoice(audioSettings.AppleVoice, audioSettings.SpeechRate);
			}
			PlatformServices.Desktop = new SdlDesktop();
		}

		/// <summary>
		/// The game opens its sounds, maps and tracks relative to the working directory. Started from Finder,
		/// a Mac app's working directory is "/", and on Linux a desktop launcher or AppImage may start it anywhere,
		/// so switch to the folder that holds the game data: Contents/Resources inside a Mac app bundle, or the
		/// program's own folder (the Linux tarball and AppImage keep the sounds next to the program).
		/// </summary>
		private static void useGameDataFolder()
		{
			string exeDir = AppContext.BaseDirectory;
			string[] candidates = {
				Path.GetFullPath(Path.Combine(exeDir, "..", "Resources")),
				exeDir
			};
			foreach (string dir in candidates)
			{
				if (Directory.Exists(Path.Combine(dir, "s")))
				{
					Directory.SetCurrentDirectory(dir);
					return;
				}
			}
		}

		/// <summary>
		/// Asks the window's loop to end.
		/// </summary>
		public static void RequestQuit()
		{
			QuitRequested = true;
			SDL.Event e = default;
			e.type = SDL.EVENT_QUIT;
			SDL.SDL_PushEvent(&e);
		}

		/// <summary>
		/// Runs an action on the main thread and waits for it to finish.
		/// </summary>
		public static void RunOnMainThread(Action action)
		{
			if (SDL.SDL_IsMainThread() != 0)
			{
				action();
				return;
			}
			Exception error = null;
			Action wrapped = () =>
			{
				try
				{
					action();
				}
				catch (Exception e)
				{
					error = e;
				}
			};
			GCHandle handle = GCHandle.Alloc(wrapped);
			try
			{
				if (SDL.SDL_RunOnMainThread(&invoke, GCHandle.ToIntPtr(handle), 1) == 0)
					throw new InvalidOperationException("Could not reach the main thread: " + SDL.GetError());
			}
			finally
			{
				handle.Free();
			}
			if (error != null)
				throw error;
		}

		[UnmanagedCallersOnly]
		private static void invoke(IntPtr userdata)
		{
			((Action)GCHandle.FromIntPtr(userdata).Target)();
		}
	}
}
