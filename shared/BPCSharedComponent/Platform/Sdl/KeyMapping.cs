/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Platform layer added for the cross-platform port (2026).
*/
using BPCSharedComponent.Input;

namespace BPCSharedComponent.Platform.Sdl
{
	/// <summary>
	/// Maps SDL scancodes (USB HID usage codes) to the game's Key values,
	/// which are DirectInput scan codes. Scancodes name the physical key
	/// position, so the layout matches what DirectInput reports on Windows.
	/// </summary>
	internal static class KeyMapping
	{
		private static readonly Key[] table = Build();

		public static Key FromSdlScancode(int scancode)
		{
			if (scancode < 0 || scancode >= table.Length)
				return Key.Unknown;
			return table[scancode];
		}

		private static Key[] Build()
		{
			Key[] t = new Key[300];
			Key[] letters = {
				Key.A, Key.B, Key.C, Key.D, Key.E, Key.F, Key.G, Key.H, Key.I, Key.J, Key.K, Key.L, Key.M,
				Key.N, Key.O, Key.P, Key.Q, Key.R, Key.S, Key.T, Key.U, Key.V, Key.W, Key.X, Key.Y, Key.Z };
			for (int i = 0; i < letters.Length; i++)
				t[4 + i] = letters[i]; // SDL_SCANCODE_A = 4 .. Z = 29
			Key[] digits = { Key.D1, Key.D2, Key.D3, Key.D4, Key.D5, Key.D6, Key.D7, Key.D8, Key.D9, Key.D0 };
			for (int i = 0; i < digits.Length; i++)
				t[30 + i] = digits[i]; // 1 = 30 .. 0 = 39
			t[40] = Key.Return;
			t[41] = Key.Escape;
			t[42] = Key.Back;
			t[43] = Key.Tab;
			t[44] = Key.Space;
			t[45] = Key.Minus;
			t[46] = Key.Equals;
			t[47] = Key.LeftBracket;
			t[48] = Key.RightBracket;
			t[49] = Key.Backslash;
			t[50] = Key.Backslash; // NONUSHASH sits where backslash does on ISO boards
			t[51] = Key.Semicolon;
			t[52] = Key.Apostrophe;
			t[53] = Key.Grave;
			t[54] = Key.Comma;
			t[55] = Key.Period;
			t[56] = Key.Slash;
			t[57] = Key.Capital;
			Key[] f = { Key.F1, Key.F2, Key.F3, Key.F4, Key.F5, Key.F6, Key.F7, Key.F8, Key.F9, Key.F10, Key.F11, Key.F12 };
			for (int i = 0; i < f.Length; i++)
				t[58 + i] = f[i]; // F1 = 58 .. F12 = 69
			t[70] = Key.PrintScreen;
			t[71] = Key.ScrollLock;
			t[72] = Key.Pause;
			t[73] = Key.Insert;
			t[74] = Key.Home;
			t[75] = Key.PageUp;
			t[76] = Key.Delete;
			t[77] = Key.End;
			t[78] = Key.PageDown;
			t[79] = Key.Right;
			t[80] = Key.Left;
			t[81] = Key.Down;
			t[82] = Key.Up;
			t[83] = Key.NumberLock; // on Macs this is the keypad Clear key
			t[84] = Key.Divide;
			t[85] = Key.Multiply;
			t[86] = Key.Subtract;
			t[87] = Key.Add;
			t[88] = Key.NumberPadEnter;
			Key[] pad = { Key.NumberPad1, Key.NumberPad2, Key.NumberPad3, Key.NumberPad4, Key.NumberPad5,
				Key.NumberPad6, Key.NumberPad7, Key.NumberPad8, Key.NumberPad9, Key.NumberPad0 };
			for (int i = 0; i < pad.Length; i++)
				t[89 + i] = pad[i]; // KP_1 = 89 .. KP_0 = 98
			t[99] = Key.Decimal;
			t[100] = Key.Oem102;
			t[101] = Key.Applications;
			t[102] = Key.Power;
			t[103] = Key.NumberPadEquals;
			t[104] = Key.F13;
			t[105] = Key.F14;
			t[106] = Key.F15;
			t[120] = Key.Stop;
			t[127] = Key.Mute;
			t[128] = Key.VolumeUp;
			t[129] = Key.VolumeDown;
			t[133] = Key.NumberPadComma;
			t[134] = Key.NumberPadEquals; // KP_EQUALSAS400
			t[135] = Key.AbntC1;  // INTERNATIONAL1 (Ro)
			t[136] = Key.Kana;    // INTERNATIONAL2
			t[137] = Key.Yen;     // INTERNATIONAL3
			t[138] = Key.Convert; // INTERNATIONAL4
			t[139] = Key.NoConvert; // INTERNATIONAL5
			t[224] = Key.LeftControl;
			t[225] = Key.LeftShift;
			t[226] = Key.LeftAlt;
			t[227] = Key.LeftWindowsKey; // Command on a Mac
			t[228] = Key.RightControl;
			t[229] = Key.RightShift;
			t[230] = Key.RightAlt;
			t[231] = Key.RightWindowsKey;
			return t;
		}
	}
}
