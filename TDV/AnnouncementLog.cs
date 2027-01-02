/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*/
using System;
using System.Collections.Generic;

namespace TDV
{
	/// <summary>
	/// Remembers the last few things the game said during a flight, so the "what just happened" key (Backspace by
	/// default) can say them again. Spoken text and self-voiced number readouts are kept; menus are not.
	/// Kept free of game state so the tests can check it.
	/// </summary>
	public static class AnnouncementLog
	{
		/// <summary>How many announcements are kept.</summary>
		public const int Capacity = 15;

		/// <summary>Presses closer together than this step further back; a later press starts again from the newest.</summary>
		public const int StepBackWindowMs = 6000;

		/// <summary>One announcement: either text spoken by speech, or a list of recorded clips (joined with '&amp;').</summary>
		public sealed class Entry
		{
			public readonly String Text;
			public readonly String Files;
			public Entry(String text, String files)
			{
				Text = text;
				Files = files;
			}
		}

		private static readonly object gate = new object();
		private static readonly List<Entry> entries = new List<Entry>(); // newest last
		private static bool recording;
		private static int cursor = -1; // how far back the last repeat went, 0 = newest
		private static long lastStepMs = long.MinValue;
		private static String replayingFiles;

		[ThreadStatic]
		private static int quietDepth;

		/// <summary>True while a flight is going on and announcements are being kept.</summary>
		public static bool isRecording
		{
			get { return recording; }
		}

		/// <summary>True if this thread is showing a menu or repeating something, so what it says is not kept.</summary>
		public static bool isQuietOnThisThread
		{
			get { return quietDepth > 0; }
		}

		public static int count
		{
			get { lock (gate) return entries.Count; }
		}

		/// <summary>Starts a new flight: forgets the last one's announcements and starts keeping new ones.</summary>
		public static void begin()
		{
			lock (gate)
			{
				entries.Clear();
				cursor = -1;
				lastStepMs = long.MinValue;
				replayingFiles = null;
				recording = true;
			}
		}

		/// <summary>Stops keeping announcements (the flight is over). What was kept stays until the next flight.</summary>
		public static void end()
		{
			recording = false;
		}

		/// <summary>
		/// While the returned object is not disposed, what this thread says is not kept. Used by menus, and when
		/// the game repeats something (this key, or F8 and F9 for chat messages).
		/// </summary>
		public static IDisposable quiet()
		{
			quietDepth++;
			return new QuietScope();
		}

		private sealed class QuietScope : IDisposable
		{
			private bool disposed;
			public void Dispose()
			{
				if (disposed)
					return;
				disposed = true;
				quietDepth--;
			}
		}

		/// <summary>Keeps text the game just spoke.</summary>
		public static void addText(String text)
		{
			if (!recording || quietDepth > 0 || String.IsNullOrWhiteSpace(text))
				return;
			add(new Entry(text.Trim(), null));
		}

		/// <summary>Keeps a self-voiced announcement, given as the clips it played, joined with '&amp;'.</summary>
		public static void addFiles(String files)
		{
			if (String.IsNullOrEmpty(files))
				return;
			lock (gate)
			{
				// The repeat key playing a kept announcement again doesn't make it a new one.
				if (replayingFiles != null && replayingFiles == files)
				{
					replayingFiles = null;
					return;
				}
			}
			if (!recording || quietDepth > 0)
				return;
			add(new Entry(null, files));
		}

		private static void add(Entry e)
		{
			lock (gate)
			{
				entries.Add(e);
				if (entries.Count > Capacity)
					entries.RemoveAt(0);
				cursor = -1; // something new happened, so the next press starts from it
			}
		}

		/// <summary>
		/// Picks what the repeat key should say. The first press says the newest announcement; each press within
		/// <see cref="StepBackWindowMs"/> of the last goes one further back. Returns null when there is nothing
		/// (empty), or when the oldest has already been said (reachedOldest is then true, and the next press starts
		/// again from the newest).
		/// </summary>
		/// <param name="nowMs">The time now in milliseconds, such as Environment.TickCount64.</param>
		/// <param name="position">1 for the newest, 2 for the one before it, and so on.</param>
		public static Entry stepBack(long nowMs, out int position, out bool reachedOldest)
		{
			lock (gate)
			{
				reachedOldest = false;
				position = 0;
				if (entries.Count == 0)
					return null;
				bool continuing = cursor >= 0 && lastStepMs != long.MinValue && nowMs - lastStepMs <= StepBackWindowMs;
				lastStepMs = nowMs;
				cursor = continuing ? cursor + 1 : 0;
				if (cursor >= entries.Count)
				{
					cursor = -1;
					reachedOldest = true;
					return null;
				}
				position = cursor + 1;
				return entries[entries.Count - 1 - cursor];
			}
		}

		/// <summary>Call just before playing a kept self-voiced entry again, so it isn't kept a second time.</summary>
		public static void markReplaying(String files)
		{
			lock (gate)
				replayingFiles = files;
		}
	}
}
