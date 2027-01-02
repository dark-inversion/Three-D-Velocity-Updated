/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Added Dec 2026 (forum request): speech straight through Orca or Linda on Linux.
*/
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace BPCSharedComponent.Platform.Sdl
{
	/// <summary>
	/// Speaks through the screen reader itself, with its own voice, speed and settings, over its D-Bus service: the
	/// PresentMessage call that Orca 49 and later offer on org.gnome.Orca.Service. Linda (the NVDA port for Linux) answers
	/// the same call while it runs, for programs written for Orca. This is the same route the Prism speech library takes.
	///
	/// D-Bus is reached through GLib's GIO library (libgio-2.0.so.0), which every desktop with Orca or Linda already has,
	/// so the game needs nothing extra. Every call fails quietly (returns false) so the caller can fall back.
	/// </summary>
	public static class OrcaService
	{
		private const string lib = "libgio-2.0.so.0";
		private const string busName = "org.gnome.Orca.Service";
		private const string servicePath = "/org/gnome/Orca/Service";
		private const string serviceInterface = "org.gnome.Orca.Service";
		private const string speechPath = "/org/gnome/Orca/Service/SpeechAndVerbosityManager";
		private const string moduleInterface = "org.gnome.Orca.Module";
		private const int G_BUS_TYPE_SESSION = 2;
		private const int callTimeoutMs = 500;
		// After a failure (screen reader not running, too old), try again only after this long, so a missing
		// screen reader doesn't hold every line up for the call timeout.
		private const long retryAfterMs = 5000;

		[DllImport(lib)]
		private static extern IntPtr g_bus_get_sync(int busType, IntPtr cancellable, out IntPtr error);
		[DllImport(lib)]
		private static extern IntPtr g_variant_new_string([MarshalAs(UnmanagedType.LPUTF8Str)] string s);
		[DllImport(lib)]
		private static extern IntPtr g_variant_new_boolean(int value);
		[DllImport(lib)]
		private static extern IntPtr g_variant_new_tuple(IntPtr[] children, UIntPtr count);
		[DllImport(lib)]
		private static extern IntPtr g_dbus_connection_call_sync(IntPtr connection,
			[MarshalAs(UnmanagedType.LPUTF8Str)] string busName,
			[MarshalAs(UnmanagedType.LPUTF8Str)] string objectPath,
			[MarshalAs(UnmanagedType.LPUTF8Str)] string interfaceName,
			[MarshalAs(UnmanagedType.LPUTF8Str)] string methodName,
			IntPtr parameters, IntPtr replyType, int flags, int timeoutMs, IntPtr cancellable, out IntPtr error);
		[DllImport(lib)]
		private static extern void g_variant_unref(IntPtr variant);
		[DllImport(lib)]
		private static extern void g_error_free(IntPtr error);
		[DllImport(lib)]
		private static extern UIntPtr g_variant_n_children(IntPtr variant);
		[DllImport(lib)]
		private static extern IntPtr g_variant_get_child_value(IntPtr variant, UIntPtr index);
		[DllImport(lib)]
		private static extern IntPtr g_variant_get_type_string(IntPtr variant);
		[DllImport(lib)]
		private static extern int g_variant_get_boolean(IntPtr variant);

		private static readonly object sync = new object();
		private static IntPtr connection;
		private static bool noLibrary;
		private static long failedAt = -1;

		/// <summary>Says text through the screen reader. False if it isn't running or doesn't offer the call.</summary>
		public static bool Present(string text, bool interrupt)
		{
			lock (sync)
			{
				if (!readyLocked())
					return false;
				if (interrupt)
					callLocked(speechPath, moduleInterface, "ExecuteCommand", g_variant_new_string("InterruptSpeech"), g_variant_new_boolean(0));
				bool? ok = callLocked(servicePath, serviceInterface, "PresentMessage", g_variant_new_string(text ?? ""));
				if (ok == null)
				{
					failedAt = Environment.TickCount64;
					return false;
				}
				return ok.Value;
			}
		}

		/// <summary>Stops the screen reader talking. Older versions without the command just keep going.</summary>
		public static void Interrupt()
		{
			lock (sync)
			{
				if (readyLocked())
					callLocked(speechPath, moduleInterface, "ExecuteCommand", g_variant_new_string("InterruptSpeech"), g_variant_new_boolean(0));
			}
		}

		/// <summary>True if the screen reader's service answers now.</summary>
		public static bool IsRunning()
		{
			lock (sync)
			{
				if (!readyLocked())
					return false;
				return callLocked(servicePath, serviceInterface, "ListCommands") != null;
			}
		}

		private static bool readyLocked()
		{
			if (noLibrary)
				return false;
			if (failedAt >= 0 && Environment.TickCount64 - failedAt < retryAfterMs)
				return false;
			if (connection != IntPtr.Zero)
				return true;
			try
			{
				connection = g_bus_get_sync(G_BUS_TYPE_SESSION, IntPtr.Zero, out IntPtr error);
				if (error != IntPtr.Zero)
					g_error_free(error);
			}
			catch (Exception e)
			{
				// DllNotFoundException or EntryPointNotFoundException: no GLib here (not a Linux desktop).
				Trace.WriteLine("Orca speech: GIO could not be loaded: " + e.Message);
				noLibrary = true;
				return false;
			}
			if (connection == IntPtr.Zero)
			{
				Trace.WriteLine("Orca speech: no session bus.");
				failedAt = Environment.TickCount64;
				return false;
			}
			return true;
		}

		/// <summary>
		/// Calls a method with the given arguments (floating GVariants, which the call takes over). Returns null if the call
		/// failed, false if it answered with a single false, otherwise true.
		/// </summary>
		private static bool? callLocked(string path, string iface, string method, params IntPtr[] args)
		{
			IntPtr parameters = g_variant_new_tuple(args, (UIntPtr)args.Length);
			IntPtr reply = g_dbus_connection_call_sync(connection, busName, path, iface, method, parameters,
				IntPtr.Zero, 0, callTimeoutMs, IntPtr.Zero, out IntPtr error);
			if (error != IntPtr.Zero)
				g_error_free(error);
			if (reply == IntPtr.Zero)
				return null;
			bool result = true;
			try
			{
				if ((ulong)g_variant_n_children(reply) == 1)
				{
					IntPtr child = g_variant_get_child_value(reply, UIntPtr.Zero);
					if (Marshal.PtrToStringUTF8(g_variant_get_type_string(child)) == "b")
						result = g_variant_get_boolean(child) != 0;
					g_variant_unref(child);
				}
			}
			finally
			{
				g_variant_unref(reply);
			}
			return result;
		}
	}
}
