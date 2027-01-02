/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Platform layer added for the cross-platform port (2026).
*/
using System;
using System.Text;
using System.Threading;

namespace BPCSharedComponent.Platform.Sdl
{
	/// <summary>
	/// A line of text being typed into the game window (a name, a server address, a chat message).
	/// SDL has no accessible text box, so the window speaks each character as it is typed instead:
	/// backspace says the character it removed, and the up or down arrow (or F2) reads the whole line.
	/// </summary>
	public sealed class TextEntry
	{
		/// <summary>Speak stars instead of the characters typed.</summary>
		public bool Password;

		/// <summary>
		/// What the field is, said when typing starts (with the text already in it), the way a screen reader
		/// announces a text box on Windows. For example "Edit text" or "Chat message".
		/// </summary>
		public string Label = "Edit text";

		/// <summary>
		/// Called with the text when ENTER is pressed. Return true to keep typing (the line is cleared, as in chat),
		/// or false to end the entry.
		/// </summary>
		public Func<string, bool> Enter;

		/// <summary>Called when ESCAPE is pressed. The entry ends.</summary>
		public Action Escape;

		/// <summary>
		/// Called first for every key pressed, if set, with the SDL scancode, whether SHIFT is held and the line typed so far.
		/// Return null to let the entry handle the key as usual, or the text to say (empty to say nothing) if it was used.
		/// </summary>
		public Func<int, bool, string, string> KeyPressed;

		/// <summary>
		/// Called for a key pressed with CTRL held, if set, with the SDL scancode. Return null to handle the key as
		/// usual, or the text to say (empty to say nothing) if it was used; any character it would type is dropped.
		/// </summary>
		public Func<int, string> ControlKeyPressed;

		/// <summary>
		/// Called first for typed text, if set. Return null to add it to the line as usual, or the text to say
		/// (empty to say nothing) if it was used for something else.
		/// </summary>
		public Func<string, string> TextTyped;

		internal readonly StringBuilder Text = new StringBuilder();
	}

	/// <summary>
	/// The game window on macOS: an SDL window and its event loop, which must run on the main thread.
	/// The game itself runs on other threads, like on Windows.
	/// </summary>
	public sealed unsafe class SdlWindowHost
	{
		private readonly object entryLock = new object();
		private TextEntry entry;
		private readonly IntPtr window;

		/// <summary>Called on the main thread when the window gets (true) or loses (false) the keyboard focus.</summary>
		public event Action<bool> FocusChanged;

		/// <summary>Called on the main thread when the user closes the window or presses Command-Q.</summary>
		public event Action CloseRequested;

		/// <summary>Says something, for example a character that was typed. Set by the game.</summary>
		public Action<string> Speak;

		public IntPtr Handle
		{
			get { return window; }
		}

		/// <summary>
		/// Opens the window. Call on the main thread, after SdlPlatform.Install.
		/// </summary>
		public SdlWindowHost(string title)
		{
			window = SDL.CreateWindow(title, 916, 367, SDL.WINDOW_RESIZABLE);
			if (window == IntPtr.Zero)
				throw new InvalidOperationException("The game window could not be opened: " + SDL.GetError());
			SdlPlatform.Window = window;
			SDL.SDL_StopTextInput(window); // SDL may start with text input on; the game reads keys until it asks for text.
			SDL.SDL_RaiseWindow(window);
			SdlInputBackend.WindowHasFocus = true; // As on Windows; focus events correct it.
		}

		public void SetTitle(string title)
		{
			SdlPlatform.RunOnMainThread(() => SDL.SetWindowTitle(window, title));
		}

		/// <summary>
		/// Starts taking typed text, replacing any entry in progress. May be called from any thread.
		/// </summary>
		public void BeginTextEntry(TextEntry newEntry, string initialText)
		{
			lock (entryLock)
			{
				newEntry.Text.Clear();
				newEntry.Text.Append(initialText ?? "");
				entry = newEntry;
			}
			SdlPlatform.RunOnMainThread(() => SDL.SDL_StartTextInput(window));
			say(describe(newEntry, initialText ?? ""));
		}

		private static string describe(TextEntry e, string text)
		{
			string label = e.Password && e.Label == "Edit text" ? "Password" : e.Label;
			if (text.Length == 0)
				return label + ", blank";
			return label + ", " + (e.Password ? text.Length + " characters" : text);
		}

		/// <summary>
		/// Stops taking typed text. May be called from any thread.
		/// </summary>
		public void EndTextEntry()
		{
			lock (entryLock)
				entry = null;
			SdlPlatform.RunOnMainThread(() => SDL.SDL_StopTextInput(window));
		}

		/// <summary>
		/// Runs the event loop until SdlPlatform.RequestQuit is called.
		/// </summary>
		public void Run()
		{
			SDL.Event e;
			while (!SdlPlatform.QuitRequested)
			{
				if (SDL.SDL_WaitEventTimeout(&e, 50) == 0)
					continue;
				switch (e.type)
				{
					case SDL.EVENT_QUIT:
						if (!SdlPlatform.QuitRequested)
							CloseRequested?.Invoke();
						break;
					case SDL.EVENT_WINDOW_CLOSE_REQUESTED:
						CloseRequested?.Invoke();
						break;
					case SDL.EVENT_WINDOW_FOCUS_GAINED:
						SdlInputBackend.WindowHasFocus = true;
						FocusChanged?.Invoke(true);
						break;
					case SDL.EVENT_WINDOW_FOCUS_LOST:
						SdlInputBackend.WindowHasFocus = false;
						FocusChanged?.Invoke(false);
						break;
					case SDL.EVENT_TEXT_INPUT:
						typed(SDL.FromUtf8(e.text));
						break;
					case SDL.EVENT_KEY_DOWN:
						keyDown((int)e.keyScancode, (e.keyMod & 0x0003) != 0, // SDL_KMOD_LSHIFT | SDL_KMOD_RSHIFT
							(e.keyMod & 0x00C0) != 0); // SDL_KMOD_LCTRL | SDL_KMOD_RCTRL
						break;
				}
			}
			SDL.SDL_DestroyWindow(window);
			SdlPlatform.Window = IntPtr.Zero;
		}

		private void say(string text)
		{
			try
			{
				Speak?.Invoke(text);
			}
			catch (Exception)
			{
				// Echo is a convenience; never let it take down the event loop.
			}
		}

		private static string nameOf(string s)
		{
			if (s == " ")
				return "space";
			return s;
		}

		private void typed(string text)
		{
			if (string.IsNullOrEmpty(text))
				return;
			TextEntry current;
			lock (entryLock)
				current = entry;
			if (current == null)
				return;
			if (swallowText)
			{
				swallowText = false; // The character from a CTRL key the entry used.
				return;
			}
			if (current.TextTyped != null)
			{
				string handled = null;
				try
				{
					handled = current.TextTyped(text);
				}
				catch (Exception)
				{
				}
				if (handled != null)
				{
					if (handled.Length > 0)
						say(handled);
					return;
				}
			}
			lock (entryLock)
			{
				if (entry != current)
					return;
				current.Text.Append(text);
			}
			say(current.Password ? "star" : nameOf(text));
		}

		// Set when a CTRL key was used, so a character it produces isn't typed; cleared by the next key.
		private bool swallowText;

		private void keyDown(int scancode, bool shift, bool ctrl)
		{
			TextEntry current;
			string line;
			swallowText = false;
			lock (entryLock)
			{
				current = entry;
				if (current == null)
					return;
				line = current.Text.ToString();
			}
			if (ctrl && current.ControlKeyPressed != null)
			{
				string used = null;
				try
				{
					used = current.ControlKeyPressed(scancode);
				}
				catch (Exception)
				{
				}
				if (used != null)
				{
					swallowText = true;
					if (used.Length > 0)
						say(used);
					return;
				}
			}
			if (current.KeyPressed != null)
			{
				string handled = null;
				try
				{
					handled = current.KeyPressed(scancode, shift, line);
				}
				catch (Exception)
				{
					// A review key must never take down the event loop.
				}
				if (handled != null)
				{
					if (handled.Length > 0)
						say(handled);
					return;
				}
			}
			switch (scancode)
			{
				case 40: // Return
				case 88: // keypad Enter
					bool keepGoing = current.Enter != null && current.Enter(line);
					lock (entryLock)
					{
						if (entry == current)
						{
							current.Text.Clear();
							if (!keepGoing)
								entry = null;
						}
					}
					if (!keepGoing)
						stopTextInputIfIdle();
					break;
				case 41: // Escape
					lock (entryLock)
					{
						if (entry == current)
							entry = null;
					}
					stopTextInputIfIdle();
					current.Escape?.Invoke();
					break;
				case 42: // Backspace
					string removed = null;
					lock (entryLock)
					{
						if (current.Text.Length > 0)
						{
							// Remove a whole surrogate pair if the last character is one.
							int n = current.Text.Length >= 2 && char.IsLowSurrogate(current.Text[current.Text.Length - 1]) ? 2 : 1;
							removed = current.Text.ToString(current.Text.Length - n, n);
							current.Text.Remove(current.Text.Length - n, n);
						}
					}
					if (removed != null)
						say(current.Password ? "star" : nameOf(removed));
					break;
				case 81: // Down
				case 82: // Up
				case 59: // F2, the same key as on Windows
					say(line.Length == 0 ? "blank" : current.Password ? line.Length + " characters" : line);
					break;
			}
		}

		private void stopTextInputIfIdle()
		{
			lock (entryLock)
			{
				if (entry != null)
					return;
			}
			SDL.SDL_StopTextInput(window);
		}

		/// <summary>
		/// Puts text on the clipboard. May be called from any thread.
		/// </summary>
		public static void SetClipboardText(string text)
		{
			SdlPlatform.RunOnMainThread(() => SDL.SetClipboardText(text ?? ""));
		}
	}
}
