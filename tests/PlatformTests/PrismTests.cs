/* Tests for the "Prism" speech choice's safety net (PrismScreenReader). See PlatformTests.csproj. */
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using BPCSharedComponent.Platform;

internal static partial class Program
{
	/// <summary>A stand-in for the Prism library, which can find nothing, fail or hang.</summary>
	private sealed class FakePrism : IPrismSession
	{
		public volatile bool Running = true, Fails, CanTell = true;
		public int Looks, Stops;
		public readonly ManualResetEventSlim Answers = new ManualResetEventSlim(true);
		public readonly List<string> Said = new List<string>();
		public readonly HashSet<int> Threads = new HashSet<int>();

		public bool FindReader()
		{
			Threads.Add(Environment.CurrentManagedThreadId);
			Looks++;
			return Running;
		}

		public void Speak(string text, bool interrupt)
		{
			Threads.Add(Environment.CurrentManagedThreadId);
			Answers.Wait();
			if (Fails || !Running)
				throw new InvalidOperationException("the screen reader has gone");
			Said.Add(text);
		}

		public void Stop() { Stops++; }
		public bool? IsSpeaking { get { return CanTell ? true : (bool?)null; } }
	}

	private static void prismScreenReader()
	{
		string marker = Path.Combine(Path.GetTempPath(), "tdv-prism-" + Guid.NewGuid().ToString("N"));
		FakePrism fake = new FakePrism();
		bool markedWhileLoading = false;
		PrismScreenReader prism = new PrismScreenReader(() => { markedWhileLoading = File.Exists(marker); return fake; }, marker);
		check("Prism: nothing to stop or ask before it is used", !prism.Stop() && prism.IsSpeaking == null && fake.Looks == 0);
		check("Prism: speaks through the screen reader it found", prism.Speak("one", false) && fake.Said.Count == 1);
		check("Prism: the starting file is there only while it starts", markedWhileLoading && !File.Exists(marker));
		check("Prism: says whether it is speaking, and stops", prism.IsSpeaking == true && prism.Stop() && fake.Stops == 1);
		fake.CanTell = false;
		check("Prism: a screen reader that can't tell is estimated", prism.IsSpeaking == null);
		Thread[] callers = new Thread[8];
		for (int i = 0; i < callers.Length; i++)
		{
			callers[i] = new Thread(() => prism.Speak("many", false));
			callers[i].Start();
		}
		foreach (Thread t in callers)
			t.Join();
		check("Prism: is only ever called from one thread", fake.Said.Count == 9 && fake.Threads.Count == 1);

		fake.Running = false;
		int looks = fake.Looks;
		check("Prism: the screen reader closed, so something else must speak", !prism.Speak("two", false) && fake.Looks == looks + 1);
		check("Prism: it doesn't look again for every line", !prism.Speak("three", false) && fake.Looks == looks + 1 && prism.IsSpeaking == null);
		fake.Running = true;
		Thread.Sleep(5100);
		check("Prism: a screen reader started later is found", prism.Speak("four", false));

		fake.Answers.Reset();
		Stopwatch w = Stopwatch.StartNew();
		check("Prism: a call that hangs is given up on", !prism.Speak("five", false) && w.ElapsedMilliseconds < 2500);
		w.Restart();
		bool quick = !prism.Speak("six", false) && !prism.Stop() && prism.IsSpeaking == null;
		check("Prism: while it hangs, nothing waits for it", quick && w.ElapsedMilliseconds < 200);
		fake.Answers.Set();
		Thread.Sleep(200);
		check("Prism: it is used again once it answers", prism.Speak("seven", false));
		fake.Fails = true;
		check("Prism: a failing screen reader is not used", !prism.Speak("eight", false));

		PrismScreenReader missing = new PrismScreenReader(() => throw new DllNotFoundException("prism"), marker);
		check("Prism: a missing library is not used", !missing.Speak("nine", false) && !missing.Speak("ten", false) && !File.Exists(marker));

		File.WriteAllText(marker, ""); // as a crash while Prism was starting would leave it
		FakePrism unused = new FakePrism();
		PrismScreenReader afterCrash = new PrismScreenReader(() => unused, marker);
		check("Prism: left alone after a crash while starting", !afterCrash.Speak("eleven", false) && unused.Looks == 0 && !File.Exists(marker));
		check("Prism: tried again at the start after that", new PrismScreenReader(() => unused, marker).Speak("twelve", false));
	}
}
