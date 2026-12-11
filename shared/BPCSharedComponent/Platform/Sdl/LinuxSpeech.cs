/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Platform layer added for the cross-platform port (2026).
*/
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace BPCSharedComponent.Platform.Sdl
{
	/// <summary>
	/// Speech on Linux, through Speech Dispatcher: the speech service the Orca screen reader itself uses, so the
	/// game speaks with the same synthesizer, voice and rate that Orca is set to (spd-conf or Orca's preferences).
	///
	/// Screen reader speech goes to Speech Dispatcher directly through libspeechd, which is fast and can be
	/// interrupted. The text-to-speech voice (the "SAPI" choice in the game's options) uses the spd-say command
	/// with --wait, so the game can tell when it has finished talking, which it needs for that mode.
	/// If libspeechd can't be loaded, screen reader speech falls back to spd-say too, so the game is never silent.
	/// </summary>
	public sealed class LinuxSpeech : ISpeechBackend
	{
		private readonly object voiceLock = new object();
		private Process sayProcess;

		public void InitializeScreenReaders()
		{
			SpeechDispatcher.Open();
		}

		public bool SpeakThroughScreenReader(string text, bool interrupt)
		{
			if (SpeechDispatcher.Say(text, interrupt))
				return true;
			if (interrupt)
				StopVoice();
			SpeakWithVoice(text);
			return true;
		}

		public void StopScreenReader()
		{
			SpeechDispatcher.Cancel();
			StopVoice();
		}

		public void SpeakWithVoice(string text)
		{
			lock (voiceLock) {
				stopVoiceLocked();
				try {
					ProcessStartInfo info = new ProcessStartInfo("spd-say");
					info.ArgumentList.Add("--wait");
					info.ArgumentList.Add("--application-name");
					info.ArgumentList.Add("Three-D Velocity");
					// "--" so text starting with a dash is not read as an option.
					info.ArgumentList.Add("--");
					info.ArgumentList.Add(text);
					info.UseShellExecute = false;
					info.CreateNoWindow = true;
					info.RedirectStandardOutput = true;
					info.RedirectStandardError = true;
					sayProcess = Process.Start(info);
				} catch (Exception e) {
					Trace.WriteLine("Could not start spd-say (install the speech-dispatcher package): " + e.Message);
					sayProcess = null;
				}
			}
		}

		public bool IsVoiceSpeaking
		{
			get
			{
				lock (voiceLock) {
					try {
						return sayProcess != null && !sayProcess.HasExited;
					} catch (InvalidOperationException) {
						return false;
					}
				}
			}
		}

		public void StopVoice()
		{
			lock (voiceLock)
				stopVoiceLocked();
		}

		private void stopVoiceLocked()
		{
			if (sayProcess == null)
				return;
			try {
				if (!sayProcess.HasExited) {
					// Killing spd-say leaves its message playing, so cancel what this program said too.
					sayProcess.Kill();
					sayProcess.WaitForExit(500);
					cancelSpdSay();
				}
			} catch (Exception) {
				// It finished on its own.
			}
			sayProcess.Dispose();
			sayProcess = null;
		}

		/// <summary>
		/// spd-say speaks through its own connection, so a killed spd-say keeps talking. "spd-say -C" cancels
		/// all messages from every client, which is what the game wants here: silence before the next line.
		/// </summary>
		private static void cancelSpdSay()
		{
			try {
				ProcessStartInfo info = new ProcessStartInfo("spd-say");
				info.ArgumentList.Add("-C");
				info.UseShellExecute = false;
				info.CreateNoWindow = true;
				using (Process p = Process.Start(info))
					p.WaitForExit(500);
			} catch (Exception) {
			}
		}

		// Orca only takes its own modifier key (Insert or Caps Lock) while the game has the focus; there is nothing to switch.
		public void EnableScreenReaderKeys()
		{
		}

		public void DisableScreenReaderKeys()
		{
		}

		/// <summary>
		/// The few libspeechd functions the game needs. libspeechd.so.2 comes with the speech-dispatcher package
		/// (libspeechd2 on Debian and Ubuntu), which every desktop with Orca already has.
		/// </summary>
		private static class SpeechDispatcher
		{
			private const string lib = "libspeechd.so.2";
			private const int SPD_MODE_SINGLE = 0;
			private const int SPD_MESSAGE = 2;

			[DllImport(lib)]
			private static extern IntPtr spd_open([MarshalAs(UnmanagedType.LPUTF8Str)] string clientName,
				[MarshalAs(UnmanagedType.LPUTF8Str)] string connectionName, IntPtr userName, int mode);
			[DllImport(lib)]
			private static extern int spd_say(IntPtr connection, int priority, [MarshalAs(UnmanagedType.LPUTF8Str)] string text);
			[DllImport(lib)]
			private static extern int spd_cancel(IntPtr connection);
			[DllImport(lib)]
			private static extern void spd_close(IntPtr connection);

			private static readonly object sync = new object();
			private static IntPtr connection;
			private static bool failed;

			public static void Open()
			{
				lock (sync)
					openLocked();
			}

			private static bool openLocked()
			{
				if (connection != IntPtr.Zero)
					return true;
				if (failed)
					return false;
				try {
					connection = spd_open("Three-D Velocity", "main", IntPtr.Zero, SPD_MODE_SINGLE);
				} catch (Exception e) {
					// DllNotFoundException: speech-dispatcher is not installed.
					Trace.WriteLine("Speech Dispatcher could not be loaded: " + e.Message);
				}
				if (connection == IntPtr.Zero) {
					failed = true;
					Trace.WriteLine("Could not connect to Speech Dispatcher; using spd-say instead.");
					return false;
				}
				return true;
			}

			/// <summary>
			/// Says text with "message" priority: it waits for the previous message instead of cutting it off,
			/// unless the caller asks to interrupt.
			/// </summary>
			public static bool Say(string text, bool interrupt)
			{
				lock (sync) {
					if (!openLocked())
						return false;
					if (interrupt)
						spd_cancel(connection);
					if (spd_say(connection, SPD_MESSAGE, text) >= 0)
						return true;
					// The service may have restarted; reconnect on the next call.
					spd_close(connection);
					connection = IntPtr.Zero;
					return false;
				}
			}

			public static void Cancel()
			{
				lock (sync) {
					if (connection != IntPtr.Zero)
						spd_cancel(connection);
				}
			}
		}
	}
}
