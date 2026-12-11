/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Platform layer added for the cross-platform port (2026).
*/
using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace BPCSharedComponent.Platform.Sdl
{
	/// <summary>
	/// Speech on macOS. The screen reader is VoiceOver: text goes to it as an accessibility announcement,
	/// the way native Mac apps talk to VoiceOver. The text-to-speech voice is the system voice, through the
	/// built-in "say" command, so it uses the voice and rate set in System Settings > Accessibility > Spoken Content.
	/// When VoiceOver is off, screen reader speech falls back to the system voice so the game is never silent.
	/// Linux uses LinuxSpeech instead; on other systems only the voice part of this class works, through spd-say.
	/// </summary>
	public sealed class MacSpeech : ISpeechBackend
	{
		private readonly object voiceLock = new object();
		private Process sayProcess;
		private readonly bool isMac = OperatingSystem.IsMacOS();

		public void InitializeScreenReaders()
		{
			if (isMac)
				VoiceOver.Load();
		}

		public bool SpeakThroughScreenReader(string text, bool interrupt)
		{
			if (isMac && VoiceOver.IsRunning()) {
				VoiceOver.Announce(text, interrupt);
				return true;
			}
			if (interrupt)
				StopVoice();
			SpeakWithVoice(text);
			return true;
		}

		public void StopScreenReader()
		{
			// VoiceOver has no "stop" for announcements; a new high-priority announcement replaces the old one.
			// The fallback voice is stopped here.
			StopVoice();
		}

		public void SpeakWithVoice(string text)
		{
			lock (voiceLock) {
				stopVoiceLocked();
				try {
					ProcessStartInfo info = new ProcessStartInfo(isMac ? "/usr/bin/say" : "spd-say");
					if (!isMac)
						info.ArgumentList.Add("--wait");
					// "--" so text starting with a dash is not read as an option.
					info.ArgumentList.Add("--");
					info.ArgumentList.Add(text);
					info.UseShellExecute = false;
					info.CreateNoWindow = true;
					info.RedirectStandardOutput = true;
					info.RedirectStandardError = true;
					sayProcess = Process.Start(info);
				} catch (Exception e) {
					Trace.WriteLine("Could not start the system voice: " + e.Message);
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
					sayProcess.Kill();
					sayProcess.WaitForExit(500);
				}
			} catch (Exception) {
				// It finished on its own.
			}
			sayProcess.Dispose();
			sayProcess = null;
		}

		// VoiceOver does not take over the keyboard the way JAWS does, so there is nothing to switch.
		public void EnableScreenReaderKeys()
		{
		}

		public void DisableScreenReaderKeys()
		{
		}

		/// <summary>
		/// Talks to VoiceOver through the Objective-C runtime: [[NSWorkspace sharedWorkspace] isVoiceOverEnabled]
		/// to see if it is on, and NSAccessibilityPostNotificationWithUserInfo with
		/// NSAccessibilityAnnouncementRequestedNotification to have it say something.
		/// AppKit calls are made on the main thread, where SDL runs its event loop.
		/// </summary>
		private static unsafe class VoiceOver
		{
			private const string objc = "/usr/lib/libobjc.A.dylib";
			private const string appKitPath = "/System/Library/Frameworks/AppKit.framework/AppKit";
			private const long NSAccessibilityPriorityMedium = 50;
			private const long NSAccessibilityPriorityHigh = 90;

			[DllImport(objc)] private static extern IntPtr objc_getClass(string name);
			[DllImport(objc)] private static extern IntPtr sel_registerName(string name);
			[DllImport(objc)] private static extern IntPtr objc_autoreleasePoolPush();
			[DllImport(objc)] private static extern void objc_autoreleasePoolPop(IntPtr pool);
			[DllImport(objc, EntryPoint = "objc_msgSend")] private static extern IntPtr send(IntPtr receiver, IntPtr selector);
			[DllImport(objc, EntryPoint = "objc_msgSend")] private static extern byte sendBool(IntPtr receiver, IntPtr selector);
			[DllImport(objc, EntryPoint = "objc_msgSend")] private static extern IntPtr sendPtr(IntPtr receiver, IntPtr selector, IntPtr arg);
			[DllImport(objc, EntryPoint = "objc_msgSend")] private static extern IntPtr sendLong(IntPtr receiver, IntPtr selector, long arg);
			[DllImport(objc, EntryPoint = "objc_msgSend")] private static extern IntPtr sendPtrPtr(IntPtr receiver, IntPtr selector, IntPtr a, IntPtr b);
			[DllImport(objc, EntryPoint = "objc_msgSend")] private static extern IntPtr sendPtrPtrLong(IntPtr receiver, IntPtr selector, IntPtr a, IntPtr b, long count);

			private static bool loaded;
			private static bool failed;
			private static delegate* unmanaged<IntPtr, IntPtr, IntPtr, void> postNotification;
			private static IntPtr announcementNotification, announcementKey, priorityKey;
			private static readonly ConcurrentQueue<(string text, bool interrupt)> pending = new ConcurrentQueue<(string, bool)>();
			private static volatile bool running;
			private static long lastCheck;

			public static void Load()
			{
				if (loaded || failed)
					return;
				try {
					IntPtr appKit = NativeLibrary.Load(appKitPath);
					postNotification = (delegate* unmanaged<IntPtr, IntPtr, IntPtr, void>)NativeLibrary.GetExport(appKit, "NSAccessibilityPostNotificationWithUserInfo");
					announcementNotification = *(IntPtr*)NativeLibrary.GetExport(appKit, "NSAccessibilityAnnouncementRequestedNotification");
					announcementKey = *(IntPtr*)NativeLibrary.GetExport(appKit, "NSAccessibilityAnnouncementKey");
					priorityKey = *(IntPtr*)NativeLibrary.GetExport(appKit, "NSAccessibilityPriorityKey");
					loaded = true;
					running = checkRunning();
					lastCheck = Environment.TickCount64;
				} catch (Exception e) {
					failed = true;
					Trace.WriteLine("VoiceOver support could not be loaded: " + e.Message);
				}
			}

			/// <summary>
			/// Whether VoiceOver is on. Checked at most once a second, since it can be switched with Command-F5 while playing.
			/// </summary>
			public static bool IsRunning()
			{
				Load();
				if (!loaded)
					return false;
				long now = Environment.TickCount64;
				if (now - lastCheck > 1000) {
					lastCheck = now;
					running = checkRunning();
				}
				return running;
			}

			private static bool checkRunning()
			{
				IntPtr pool = objc_autoreleasePoolPush();
				try {
					IntPtr workspace = send(objc_getClass("NSWorkspace"), sel_registerName("sharedWorkspace"));
					return workspace != IntPtr.Zero && sendBool(workspace, sel_registerName("isVoiceOverEnabled")) != 0;
				} finally {
					objc_autoreleasePoolPop(pool);
				}
			}

			public static void Announce(string text, bool interrupt)
			{
				pending.Enqueue((text, interrupt));
				if (SDL.SDL_IsMainThread() != 0)
					drainQueue();
				else
					SDL.SDL_RunOnMainThread(&drain, IntPtr.Zero, 0);
			}

			[UnmanagedCallersOnly]
			private static void drain(IntPtr unused)
			{
				drainQueue();
			}

			private static void drainQueue()
			{
				while (pending.TryDequeue(out var item)) {
					try {
						post(item.text, item.interrupt);
					} catch (Exception e) {
						Trace.WriteLine("VoiceOver announcement failed: " + e.Message);
					}
				}
			}

			private static void post(string text, bool interrupt)
			{
				IntPtr pool = objc_autoreleasePoolPush();
				try {
					IntPtr nsText = nsString(text);
					IntPtr priority = sendLong(objc_getClass("NSNumber"), sel_registerName("numberWithLong:"),
						interrupt ? NSAccessibilityPriorityHigh : NSAccessibilityPriorityMedium);
					IntPtr* keys = stackalloc IntPtr[2] { announcementKey, priorityKey };
					IntPtr* values = stackalloc IntPtr[2] { nsText, priority };
					IntPtr info = sendPtrPtrLong(objc_getClass("NSDictionary"), sel_registerName("dictionaryWithObjects:forKeys:count:"),
						(IntPtr)values, (IntPtr)keys, 2);
					IntPtr app = send(objc_getClass("NSApplication"), sel_registerName("sharedApplication"));
					IntPtr element = send(app, sel_registerName("mainWindow"));
					if (element == IntPtr.Zero)
						element = app;
					postNotification(element, announcementNotification, info);
				} finally {
					objc_autoreleasePoolPop(pool);
				}
			}

			private static IntPtr nsString(string s)
			{
				byte[] utf8 = SDL.Utf8(s);
				fixed (byte* p = utf8)
					return sendPtr(objc_getClass("NSString"), sel_registerName("stringWithUTF8String:"), (IntPtr)p);
			}
		}
	}
}
