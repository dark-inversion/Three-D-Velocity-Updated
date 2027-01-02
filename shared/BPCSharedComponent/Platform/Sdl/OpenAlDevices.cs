/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Audio device selection added for the cross-platform port (2026).
*/
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace BPCSharedComponent.Platform.Sdl
{
	/// <summary>
	/// Lists the sound devices OpenAL Soft can open. OpenAL Soft names devices "OpenAL Soft on " plus the
	/// system's name on some systems; the names shown to players leave that prefix out.
	/// </summary>
	public static unsafe class OpenAlDevices
	{
		private const string prefix = "OpenAL Soft on ";

		/// <summary>
		/// The output devices (speakers, headphones), as names to show. Empty if they can't be listed.
		/// </summary>
		public static IList<string> Outputs()
		{
			return names(AL.ALC_ALL_DEVICES_SPECIFIER);
		}

		/// <summary>
		/// The input devices (microphones), as names to show. Empty if they can't be listed.
		/// </summary>
		public static IList<string> Inputs()
		{
			return names(AL.ALC_CAPTURE_DEVICE_SPECIFIER);
		}

		/// <summary>
		/// OpenAL's own name for the output device shown as this name, or null for the default device.
		/// </summary>
		public static string OutputSpecifier(string name)
		{
			return specifier(AL.ALC_ALL_DEVICES_SPECIFIER, name);
		}

		/// <summary>
		/// OpenAL's own name for the input device shown as this name, or null for the default device.
		/// </summary>
		public static string InputSpecifier(string name)
		{
			return specifier(AL.ALC_CAPTURE_DEVICE_SPECIFIER, name);
		}

		/// <summary>
		/// The name to show for one of OpenAL's device names.
		/// </summary>
		public static string DisplayName(string specifier)
		{
			return specifier != null && specifier.StartsWith(prefix, StringComparison.Ordinal) ? specifier.Substring(prefix.Length) : specifier;
		}

		private static string specifier(int list, string name)
		{
			if (string.IsNullOrEmpty(name))
				return null;
			foreach (string s in raw(list))
				if (string.Equals(DisplayName(s), name, StringComparison.OrdinalIgnoreCase) || string.Equals(s, name, StringComparison.OrdinalIgnoreCase))
					return s;
			return null;
		}

		private static IList<string> names(int list)
		{
			List<string> result = new List<string>();
			foreach (string s in raw(list))
				result.Add(DisplayName(s));
			return result;
		}

		/// <summary>
		/// Reads one of OpenAL's device lists: names one after another, each ending in a zero byte, and an empty name at the end.
		/// </summary>
		private static List<string> raw(int list)
		{
			List<string> result = new List<string>();
			try
			{
				AL.EnsureLoaded();
				byte* p = (byte*)AL.alcGetString(IntPtr.Zero, list);
				if (p == null)
					return result;
				while (*p != 0)
				{
					string s = Marshal.PtrToStringUTF8((IntPtr)p);
					result.Add(s);
					while (*p != 0)
						p++;
					p++;
				}
			}
			catch (Exception e)
			{
				System.Diagnostics.Trace.WriteLine("Could not list OpenAL devices: " + e.Message);
			}
			return result;
		}
	}
}
