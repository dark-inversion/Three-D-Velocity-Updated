/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* The Prism speech choice added (2026), from johanntan's Prism work (pull request 119).
*/
using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace BPCSharedComponent.Platform
{
	/// <summary>
	/// The calls <see cref="PrismScreenReader"/> makes on the Prism library. All of them come from one thread, and any may throw.
	/// </summary>
	public interface IPrismSession
	{
		/// <summary>Looks for a running screen reader to speak through. False if there is none.</summary>
		bool FindReader();
		void Speak(string text, bool interrupt);
		void Stop();
		/// <summary>Whether the reader is talking, or null if it can't say.</summary>
		bool? IsSpeaking { get; }
	}

	/// <summary>
	/// Speaks through whichever screen reader the Prism library finds, for the "Prism" speech choice.
	///
	/// Prism is outside code that talks to other programs, so it is kept at arm's length: nothing is loaded until the
	/// player picks it, it runs on a thread of its own, and when it fails, finds no screen reader or stops answering,
	/// <see cref="Speak"/> returns false and the game speaks the way it does without Prism.
	/// </summary>
	public sealed class PrismScreenReader
	{
		/// <summary>How long to wait for Prism to load and find a screen reader, and for any later call, in milliseconds.</summary>
		private const int StartWait = 3000, CallWait = 1000;
		/// <summary>How long to leave it before looking for a screen reader again after finding none, in milliseconds.</summary>
		private const int LookAgainAfter = 5000;

		private readonly Func<IPrismSession> load;
		private readonly string startingFile;
		private readonly BlockingCollection<Action> work = new BlockingCollection<Action>();
		private readonly object sync = new object();
		private Thread thread;
		// A call Prism hasn't come back from; nothing more is asked of it until it does.
		private volatile Task overdue;
		private volatile bool started;

		// Used only on the Prism thread.
		private IPrismSession session;
		private bool unavailable;
		private Stopwatch lastLook;
		// Also read by callers, to skip the thread when there's nothing to ask.
		private volatile bool found;

		/// <param name="load">Loads Prism. Called at most once, when it is first needed.</param>
		/// <param name="startingFile">
		/// A file that exists only while Prism is starting. A fault in Prism could end the game, and with the choice saved it
		/// would happen at every start, so if the file is still there Prism is left alone until the start after. Null for none.
		/// </param>
		public PrismScreenReader(Func<IPrismSession> load, string startingFile)
		{
			this.load = load;
			this.startingFile = startingFile;
		}

		/// <summary>Loads Prism in the background, so that the first line doesn't wait for it.</summary>
		public void Start()
		{
			post(() => findReader());
		}

		/// <summary>Speaks the text. False if Prism couldn't, so something else should.</summary>
		public bool Speak(string text, bool interrupt)
		{
			return ask(() =>
			{
				if (!findReader())
					return false;
				try
				{
					session.Speak(text, interrupt);
				}
				catch (Exception e)
				{
					// Most likely the screen reader was closed or restarted, so look once more.
					Trace.WriteLine("Prism could not speak: " + e.Message);
					found = false;
					lastLook = null;
					if (!findReader())
						return false;
					session.Speak(text, interrupt);
				}
				return true;
			}, false);
		}

		/// <summary>Stops the screen reader. False if Prism isn't speaking through one.</summary>
		public bool Stop()
		{
			if (!found)
				return false;
			return ask(() =>
			{
				session.Stop();
				return true;
			}, false);
		}

		/// <summary>Whether the screen reader is talking, or null if it can't say.</summary>
		public bool? IsSpeaking
		{
			get { return found ? ask(() => session.IsSpeaking, null) : null; }
		}

		private bool findReader()
		{
			if (found)
				return true;
			if (unavailable || (lastLook != null && lastLook.ElapsedMilliseconds < LookAgainAfter))
				return false;
			lastLook = Stopwatch.StartNew();
			if (session == null)
			{
				if (startingFile != null && File.Exists(startingFile))
				{
					unavailable = true;
					Trace.WriteLine("Prism did not finish starting last time, so it is not used this time.");
					markStarting(false);
					return false;
				}
				markStarting(true);
				try
				{
					session = load();
					found = session.FindReader();
				}
				catch (Exception e)
				{
					// Such as DllNotFoundException, if the library is missing.
					unavailable = true;
					Trace.WriteLine("Prism could not start: " + e);
				}
				markStarting(false);
			}
			else
				found = session.FindReader();
			started = true;
			return found;
		}

		private void markStarting(bool starting)
		{
			if (startingFile == null)
				return;
			try
			{
				if (starting)
					File.WriteAllText(startingFile, "");
				else
					File.Delete(startingFile);
			}
			catch (Exception e)
			{
				Trace.WriteLine("Could not write or delete " + startingFile + ": " + e.Message);
			}
		}

		private T ask<T>(Func<T> call, T otherwise)
		{
			Task late = overdue;
			if (late != null && !late.IsCompleted)
				return otherwise;
			TaskCompletionSource<T> done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
			post(() =>
			{
				T result = otherwise;
				try
				{
					result = call();
				}
				catch (Exception e)
				{
					Trace.WriteLine("Prism failed: " + e.Message);
					found = false;
					lastLook = null; // look for a screen reader again at the next line
				}
				finally
				{
					done.SetResult(result);
				}
			});
			if (done.Task.Wait(started ? CallWait : StartWait))
				return done.Task.Result;
			overdue = done.Task;
			Trace.WriteLine("Prism is not answering.");
			return otherwise;
		}

		private void post(Action action)
		{
			lock (sync)
			{
				if (thread == null)
				{
					thread = new Thread(() =>
					{
						foreach (Action a in work.GetConsumingEnumerable())
						{
							try
							{
								a();
							}
							catch (Exception e)
							{
								Trace.WriteLine("Prism failed: " + e.Message);
							}
						}
					});
					thread.IsBackground = true;
					thread.Name = "Prism speech";
					thread.Start();
				}
			}
			work.Add(action);
		}
	}
}
