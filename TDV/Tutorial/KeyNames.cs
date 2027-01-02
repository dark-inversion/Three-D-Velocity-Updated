/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Added in 2026 for the spoken tutorial.
*/
using System;
using System.Text;
using BPCSharedComponent.Input;

namespace TDV.Tutorial
{
	/// <summary>
	/// Speakable names for keys and key combinations, such as "Shift plus Left arrow".
	/// </summary>
	public static class KeyNames
	{
		/// <summary>
		/// True on a Mac, where the Alt key is labelled Option.
		/// </summary>
		public static bool isMac = OperatingSystem.IsMacOS();

		/// <summary>
		/// The name of a key, or null for no key.
		/// </summary>
		public static string name(Key k)
		{
			switch (k)
			{
				case Key.Unknown: return null;
				case Key.Escape: return "Escape";
				case Key.Minus: return "Minus";
				case Key.Equals: return "Equals";
				case Key.Back: return "Backspace";
				case Key.Tab: return "Tab";
				case Key.LeftBracket: return "Left bracket";
				case Key.RightBracket: return "Right bracket";
				case Key.Return: return "Enter";
				case Key.LeftControl: return "Left Control";
				case Key.RightControl: return "Right Control";
				case Key.LeftShift: return "Left Shift";
				case Key.RightShift: return "Right Shift";
				case Key.LeftAlt: return isMac ? "Left Option" : "Left Alt";
				case Key.RightAlt: return isMac ? "Right Option" : "Right Alt";
				case Key.Semicolon: return "Semicolon";
				case Key.Apostrophe: return "Apostrophe";
				case Key.Grave: return "Grave accent";
				case Key.Backslash: return "Backslash";
				case Key.Oem102: return "the extra key next to Left Shift";
				case Key.Comma: return "Comma";
				case Key.Period: return "Period";
				case Key.Slash: return "Slash";
				case Key.Multiply: return "Number pad star";
				case Key.Space: return "Space";
				case Key.Capital: return "Caps Lock";
				case Key.NumberLock: return "Num Lock";
				case Key.ScrollLock: return "Scroll Lock";
				case Key.Subtract: return "Number pad minus";
				case Key.Add: return "Number pad plus";
				case Key.Decimal: return "Number pad period";
				case Key.Divide: return "Number pad slash";
				case Key.NumberPadEnter: return "Number pad Enter";
				case Key.NumberPadEquals: return "Number pad equals";
				case Key.NumberPadComma: return "Number pad comma";
				case Key.PrintScreen: return "Print Screen";
				case Key.Pause: return "Pause";
				case Key.Home: return "Home";
				case Key.End: return "End";
				case Key.PageUp: return "Page Up";
				case Key.PageDown: return "Page Down";
				case Key.Insert: return "Insert";
				case Key.Delete: return "Delete";
				case Key.Up: return "Up arrow";
				case Key.Down: return "Down arrow";
				case Key.Left: return "Left arrow";
				case Key.Right: return "Right arrow";
				case Key.LeftWindowsKey: return isMac ? "Left Command" : "Left Windows";
				case Key.RightWindowsKey: return isMac ? "Right Command" : "Right Windows";
				case Key.Applications: return "Applications";
			}
			string n = k.ToString();
			if (n.Length == 2 && n[0] == 'D' && char.IsDigit(n[1]))
				return n.Substring(1); // D1 is the 1 key
			if (n.StartsWith("NumberPad") && n.Length == 10 && char.IsDigit(n[9]))
				return "Number pad " + n[9];
			if (n.Length == 1)
				return n; // a letter
			if (n[0] == 'F' && n.Length <= 3 && char.IsDigit(n[1]))
				return n; // F1 to F15
			return splitWords(n);
		}

		/// <summary>
		/// The name of a modifier key on its own, without its side: "Shift", "Control" or "Alt" ("Option" on a Mac).
		/// </summary>
		public static string modifierName(Key k)
		{
			switch (k)
			{
				case Key.LeftShift:
				case Key.RightShift:
					return "Shift";
				case Key.LeftControl:
				case Key.RightControl:
					return "Control";
				case Key.LeftAlt:
				case Key.RightAlt:
					return isMac ? "Option" : "Alt";
			}
			return name(k);
		}

		public static bool isModifier(Key k)
		{
			return k == Key.LeftShift || k == Key.RightShift || k == Key.LeftControl || k == Key.RightControl
				|| k == Key.LeftAlt || k == Key.RightAlt;
		}

		/// <summary>
		/// A key as stored in the key map: a modifier (or -1 or 0 for none) and the key itself.
		/// Returns null when the key part is empty, meaning the action has no key.
		/// </summary>
		public static string combo(long modifier, long key)
		{
			if (key <= 0)
				return null;
			string k = name((Key)key);
			if (k == null)
				return null;
			if (modifier <= 0 || modifier == (long)Key.Return)
				return k;
			return modifierName((Key)modifier) + " plus " + k;
		}

		/// <summary>
		/// Splits a name such as "throttleUp" or "PageDown" into lower-case words: "throttle up", "page down".
		/// </summary>
		public static string splitWords(string s)
		{
			if (string.IsNullOrEmpty(s))
				return s;
			StringBuilder b = new StringBuilder();
			for (int i = 0; i < s.Length; i++)
			{
				char c = s[i];
				bool boundary = i > 0 && ((char.IsUpper(c) && !char.IsUpper(s[i - 1]))
					|| (char.IsDigit(c) && !char.IsDigit(s[i - 1]))
					|| (char.IsUpper(c) && i + 1 < s.Length && char.IsLower(s[i + 1]) && char.IsUpper(s[i - 1])));
				if (boundary)
					b.Append(' ');
				b.Append(char.ToLowerInvariant(c));
			}
			string r = b.ToString();
			return char.ToUpperInvariant(r[0]) + r.Substring(1);
		}
	}
}
