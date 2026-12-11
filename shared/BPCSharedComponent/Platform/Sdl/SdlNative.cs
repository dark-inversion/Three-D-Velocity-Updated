/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Platform layer added for the cross-platform port (2026).
*/
using System;
using System.Runtime.InteropServices;
using System.Text;

namespace BPCSharedComponent.Platform.Sdl
{
	/// <summary>
	/// The few SDL3 functions the game uses, declared directly. The native library comes from the ppy.SDL3-CS package.
	/// Values and layouts follow SDL 3.2's headers.
	/// Also compiled into the Windows build, which uses SDL3 for gamepads only (see SdlGamepads).
	/// </summary>
	internal static unsafe class SDL
	{
		private const string lib = "SDL3";

		public const uint INIT_VIDEO = 0x20;
		public const uint INIT_JOYSTICK = 0x200;
		public const uint INIT_GAMEPAD = 0x2000;
		public const uint INIT_EVENTS = 0x4000;

		public const ulong WINDOW_RESIZABLE = 0x20;
		public const ulong WINDOW_INPUT_FOCUS = 0x200;

		public const uint EVENT_QUIT = 0x100;
		public const uint EVENT_WINDOW_FOCUS_GAINED = 0x20E;
		public const uint EVENT_WINDOW_FOCUS_LOST = 0x20F;
		public const uint EVENT_WINDOW_CLOSE_REQUESTED = 0x210;
		public const uint EVENT_KEY_DOWN = 0x300;
		public const uint EVENT_KEY_UP = 0x301;
		public const uint EVENT_TEXT_INPUT = 0x303;

		public const uint MESSAGEBOX_ERROR = 0x10;
		public const uint MESSAGEBOX_WARNING = 0x20;
		public const uint MESSAGEBOX_INFORMATION = 0x40;
		public const uint MESSAGEBOX_BUTTON_RETURNKEY_DEFAULT = 1;
		public const uint MESSAGEBOX_BUTTON_ESCAPEKEY_DEFAULT = 2;

		public const byte HAT_UP = 1, HAT_RIGHT = 2, HAT_DOWN = 4, HAT_LEFT = 8;

		/// <summary>SDL_Event: a 128-byte union.</summary>
		[StructLayout(LayoutKind.Explicit, Size = 128)]
		public struct Event
		{
			[FieldOffset(0)] public uint type;
			// SDL_KeyboardEvent
			[FieldOffset(24)] public uint keyScancode;
			[FieldOffset(28)] public uint keyKeycode;
			[FieldOffset(32)] public ushort keyMod;
			[FieldOffset(36)] public byte keyDown;
			[FieldOffset(37)] public byte keyRepeat;
			// SDL_TextInputEvent
			[FieldOffset(24)] public IntPtr text;
		}

		[StructLayout(LayoutKind.Sequential)]
		public struct MessageBoxButtonData
		{
			public uint flags;
			public int buttonID;
			public IntPtr text;
		}

		[StructLayout(LayoutKind.Sequential)]
		public struct MessageBoxData
		{
			public uint flags;
			public IntPtr window;
			public IntPtr title;
			public IntPtr message;
			public int numbuttons;
			public MessageBoxButtonData* buttons;
			public IntPtr colorScheme;
		}

		[StructLayout(LayoutKind.Sequential)]
		public struct Guid16
		{
			public fixed byte data[16];
		}

		[DllImport(lib)] public static extern byte SDL_Init(uint flags);
		[DllImport(lib)] public static extern void SDL_Quit();
		[DllImport(lib)] private static extern IntPtr SDL_GetError();
		[DllImport(lib)] public static extern void SDL_free(IntPtr mem);
		[DllImport(lib)] private static extern byte SDL_SetHint(byte* name, byte* value);

		[DllImport(lib)] private static extern IntPtr SDL_CreateWindow(byte* title, int w, int h, ulong flags);
		[DllImport(lib)] public static extern void SDL_DestroyWindow(IntPtr window);
		[DllImport(lib)] private static extern byte SDL_SetWindowTitle(IntPtr window, byte* title);
		[DllImport(lib)] public static extern ulong SDL_GetWindowFlags(IntPtr window);
		[DllImport(lib)] public static extern byte SDL_RaiseWindow(IntPtr window);
		[DllImport(lib)] public static extern byte SDL_StartTextInput(IntPtr window);
		[DllImport(lib)] public static extern byte SDL_StopTextInput(IntPtr window);

		[DllImport(lib)] public static extern byte SDL_WaitEventTimeout(Event* e, int timeoutMS);
		[DllImport(lib)] public static extern byte SDL_PushEvent(Event* e);
		[DllImport(lib)] public static extern byte* SDL_GetKeyboardState(int* numkeys);
		[DllImport(lib)] public static extern byte SDL_RunOnMainThread(delegate* unmanaged<IntPtr, void> callback, IntPtr userdata, byte waitComplete);
		[DllImport(lib)] public static extern byte SDL_IsMainThread();

		[DllImport(lib)] public static extern byte SDL_ShowMessageBox(MessageBoxData* data, int* buttonid);
		[DllImport(lib)] private static extern byte SDL_ShowSimpleMessageBox(uint flags, byte* title, byte* message, IntPtr window);
		[DllImport(lib)] private static extern byte SDL_SetClipboardText(byte* text);

		[DllImport(lib)] public static extern uint* SDL_GetJoysticks(int* count);
		[DllImport(lib)] public static extern IntPtr SDL_GetJoystickNameForID(uint instanceId);
		[DllImport(lib)] public static extern Guid16 SDL_GetJoystickGUIDForID(uint instanceId);
		[DllImport(lib)] public static extern IntPtr SDL_OpenJoystick(uint instanceId);
		[DllImport(lib)] public static extern void SDL_CloseJoystick(IntPtr joystick);
		[DllImport(lib)] public static extern uint SDL_GetJoystickProperties(IntPtr joystick);
		[DllImport(lib)] private static extern byte SDL_GetBooleanProperty(uint props, byte* name, byte defaultValue);
		[DllImport(lib)] public static extern int SDL_GetNumJoystickAxes(IntPtr joystick);
		[DllImport(lib)] public static extern int SDL_GetNumJoystickButtons(IntPtr joystick);
		[DllImport(lib)] public static extern int SDL_GetNumJoystickHats(IntPtr joystick);
		[DllImport(lib)] public static extern short SDL_GetJoystickAxis(IntPtr joystick, int axis);
		[DllImport(lib)] public static extern byte SDL_GetJoystickButton(IntPtr joystick, int button);
		[DllImport(lib)] public static extern byte SDL_GetJoystickHat(IntPtr joystick, int hat);
		[DllImport(lib)] public static extern byte SDL_RumbleJoystick(IntPtr joystick, ushort lowFrequency, ushort highFrequency, uint durationMS);
		[DllImport(lib)] public static extern void SDL_UpdateJoysticks();

		// Gamepads (Xbox, PlayStation, Switch and similar controllers with a known layout).
		[DllImport(lib)] public static extern byte SDL_IsGamepad(uint instanceId);
		[DllImport(lib)] public static extern IntPtr SDL_GetGamepadNameForID(uint instanceId);
		[DllImport(lib)] public static extern ushort SDL_GetJoystickVendorForID(uint instanceId);
		[DllImport(lib)] public static extern ushort SDL_GetJoystickProductForID(uint instanceId);
		[DllImport(lib)] public static extern IntPtr SDL_OpenGamepad(uint instanceId);
		[DllImport(lib)] public static extern void SDL_CloseGamepad(IntPtr gamepad);
		[DllImport(lib)] public static extern byte SDL_GamepadConnected(IntPtr gamepad);
		[DllImport(lib)] public static extern uint SDL_GetGamepadProperties(IntPtr gamepad);
		[DllImport(lib)] public static extern int SDL_GetGamepadType(IntPtr gamepad);
		[DllImport(lib)] public static extern int SDL_GetGamepadButtonLabel(IntPtr gamepad, int button);
		[DllImport(lib)] public static extern byte SDL_GamepadHasButton(IntPtr gamepad, int button);
		[DllImport(lib)] public static extern short SDL_GetGamepadAxis(IntPtr gamepad, int axis);
		[DllImport(lib)] public static extern byte SDL_GetGamepadButton(IntPtr gamepad, int button);
		[DllImport(lib)] public static extern byte SDL_RumbleGamepad(IntPtr gamepad, ushort lowFrequency, ushort highFrequency, uint durationMS);
		[DllImport(lib)] public static extern byte SDL_RumbleGamepadTriggers(IntPtr gamepad, ushort left, ushort right, uint durationMS);
		[DllImport(lib)] public static extern void SDL_UpdateGamepads();
		[DllImport(lib)] public static extern uint SDL_WasInit(uint flags);

		/// <summary>Converts a string to a zero-terminated UTF-8 byte array for passing to SDL.</summary>
		public static byte[] Utf8(string s)
		{
			return Encoding.UTF8.GetBytes((s ?? "") + "\0");
		}

		public static string FromUtf8(IntPtr p)
		{
			return p == IntPtr.Zero ? null : Marshal.PtrToStringUTF8(p);
		}

		public static string GetError()
		{
			return FromUtf8(SDL_GetError());
		}

		public static bool SetHint(string name, string value)
		{
			fixed (byte* n = Utf8(name))
			fixed (byte* v = Utf8(value))
				return SDL_SetHint(n, v) != 0;
		}

		public static IntPtr CreateWindow(string title, int w, int h, ulong flags)
		{
			fixed (byte* t = Utf8(title))
				return SDL_CreateWindow(t, w, h, flags);
		}

		public static bool SetWindowTitle(IntPtr window, string title)
		{
			fixed (byte* t = Utf8(title))
				return SDL_SetWindowTitle(window, t) != 0;
		}

		public static bool ShowSimpleMessageBox(uint flags, string title, string message, IntPtr window)
		{
			fixed (byte* t = Utf8(title))
			fixed (byte* m = Utf8(message))
				return SDL_ShowSimpleMessageBox(flags, t, m, window) != 0;
		}

		public static bool SetClipboardText(string text)
		{
			fixed (byte* t = Utf8(text))
				return SDL_SetClipboardText(t) != 0;
		}

		public static bool GetBooleanProperty(uint props, string name, bool defaultValue)
		{
			fixed (byte* n = Utf8(name))
				return SDL_GetBooleanProperty(props, n, defaultValue ? (byte)1 : (byte)0) != 0;
		}
	}
}
