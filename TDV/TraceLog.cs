/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*
* Added in 2026: an optional detailed trace log for tracking down problems, such as multiplayer hangs.
*/
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace TDV
{
	/// <summary>
	/// Saves the game's detailed trace messages (System.Diagnostics.Trace) to trace.log in the data folder.
	/// It is off by default because it writes a lot. Turn it on by setting the environment variable
	/// TDV_TRACE to 1 before starting the game, for example from a command prompt:
	///   set TDV_TRACE=1
	///   tdv.exe
	/// Each run replaces the previous trace.log.
	/// </summary>
	public static class TraceLog
	{
		public static bool enabled { get; private set; }

		public static void startIfRequested()
		{
			String value = Environment.GetEnvironmentVariable("TDV_TRACE");
			if (String.IsNullOrEmpty(value) || value.Trim() == "0" || value.Trim().Equals("false", StringComparison.OrdinalIgnoreCase))
				return;
			try
			{
				Directory.CreateDirectory(Addendums.File.appPath);
				StreamWriter writer = new StreamWriter(Path.Combine(Addendums.File.appPath, "trace.log"), false);
				writer.AutoFlush = true; // So the log is complete even if the game hangs or is closed from Task Manager.
				Trace.Listeners.Add(new TimestampedListener(writer));
				Trace.AutoFlush = true;
				enabled = true;
				Trace.WriteLine(String.Format("Trace log started. Version {0}, {1}, .NET {2}", Addendums.File.FileVersion, Environment.OSVersion, Environment.Version));
			}
			catch (Exception)
			{
				// A trace log we can't create must never stop the game from starting.
			}
		}

		/// <summary>
		/// Writes each trace line with the time and the thread it came from, which is what makes a hang traceable.
		/// </summary>
		private class TimestampedListener : TraceListener
		{
			private readonly TextWriter writer;
			private readonly object locker = new object();
			private bool atLineStart = true;

			public TimestampedListener(TextWriter writer)
			{
				this.writer = writer;
			}

			public override void Write(string message)
			{
				lock (locker)
				{
					if (atLineStart)
						writer.Write(prefix());
					writer.Write(message);
					atLineStart = false;
				}
			}

			public override void WriteLine(string message)
			{
				lock (locker)
				{
					if (atLineStart)
						writer.Write(prefix());
					writer.WriteLine(message);
					atLineStart = true;
				}
			}

			private static String prefix()
			{
				Thread t = Thread.CurrentThread;
				return String.Format("{0:HH:mm:ss.fff} [{1}{2}] ", DateTime.Now, t.ManagedThreadId, (t.Name != null) ? " " + t.Name : "");
			}

			public override void Flush()
			{
				lock (locker)
					writer.Flush();
			}
		}
	}
}
