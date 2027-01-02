/* Tests for the "Prism" speech choice on Windows, with the real library. See PrismTests.csproj. */
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using BPCSharedComponent.Platform;
using BPCSharedComponent.Platform.Windows;

internal static class Program
{
	private static int failures;

	private static void check(string name, bool ok, string detail = "")
	{
		if (!ok)
			failures++;
		Console.WriteLine((ok ? "ok   " : "FAIL ") + name + (detail == "" ? "" : " (" + detail + ")"));
	}

	private static bool prismLoaded()
	{
		foreach (ProcessModule m in Process.GetCurrentProcess().Modules)
		{
			if (string.Equals(m.ModuleName, "prism.dll", StringComparison.OrdinalIgnoreCase))
				return true;
		}
		return false;
	}

	/// <summary>Waits for NVDA to write a line it was asked to speak to its log.</summary>
	private static bool logged(string log, string text)
	{
		for (int i = 0; i < 50; i++)
		{
			using (StreamReader r = new StreamReader(new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)))
			{
				if (r.ReadToEnd().Contains(text))
					return true;
			}
			Thread.Sleep(100);
		}
		return false;
	}

	// The game speaks from its main thread, which is a single-threaded apartment, and from others.
	[STAThread]
	private static int Main(string[] args)
	{
		Trace.Listeners.Add(new ConsoleTraceListener());
		string data = Directory.CreateTempSubdirectory("tdv-prism").FullName;
		WindowsSpeech speech = new WindowsSpeech(data);

		speech.InitializeScreenReaders();
		speech.StopScreenReader();
		check("without choosing it, Prism isn't loaded", !prismLoaded() && speech.IsScreenReaderSpeaking == null);

		if (args.Length > 0)
		{
			check("without Prism, NVDA is still spoken to directly", speech.SpeakThroughScreenReader("Direct test line", false) && logged(args[0], "Direct test line") && !prismLoaded());
			check("and its speech is still estimated", speech.IsScreenReaderSpeaking == null);
		}
		else
			check("without Prism, and with no screen reader running, the line is left for the system voice", !speech.SpeakThroughScreenReader("Direct test line", false));

		speech.ScreenReaderOutput = ScreenReaderOutput.Prism;
		speech.InitializeScreenReaders();
		Stopwatch w = Stopwatch.StartNew();
		bool spoke = speech.SpeakThroughScreenReader("Prism test line one", true);
		check("Prism loads", prismLoaded(), w.ElapsedMilliseconds + " ms");
		check("it finished starting", Directory.GetFiles(data).Length == 0);
		if (args.Length == 0)
		{
			check("with no screen reader running, the line is left for the system voice", !spoke);
			w.Restart();
			for (int i = 0; i < 100; i++)
				spoke |= speech.SpeakThroughScreenReader("Nobody there", false);
			check("and later lines aren't held up", !spoke && w.ElapsedMilliseconds < 1000, w.ElapsedMilliseconds + " ms for 100");
		}
		else
			withNvda(speech, args[0], spoke);

		Directory.Delete(data, true);
		Console.WriteLine(failures == 0 ? "All checks passed." : failures + " check(s) failed.");
		return failures == 0 ? 0 : 1;
	}

	private static void withNvda(WindowsSpeech speech, string log, bool spoke)
	{
		PrismSession session = new PrismSession();
		check("Prism finds NVDA", session.FindReader() && session.ReaderName == "NVDA", session.ReaderName);
		check("a line is taken", spoke);
		check("NVDA speaks it", logged(log, "Prism test line one"));
		bool other = false;
		Thread t = new Thread(() => other = speech.SpeakThroughScreenReader("Prism test line two, café", false));
		t.Start();
		t.Join();
		check("from another thread too, with an accent", other && logged(log, "Prism test line two, café"));
		Console.WriteLine("Can say when it has finished: " + (speech.IsScreenReaderSpeaking.HasValue ? "yes" : "no"));
		Stopwatch w = Stopwatch.StartNew();
		for (int i = 0; i < 100; i++)
		{
			speech.StopScreenReader();
			speech.SpeakThroughScreenReader("Quick line", true);
		}
		check("100 lines and stops are quick", w.ElapsedMilliseconds < 3000, w.ElapsedMilliseconds + " ms");

		foreach (Process p in Process.GetProcessesByName("nvda"))
		{
			p.Kill();
			p.WaitForExit();
		}
		w.Restart();
		check("when NVDA closes, lines are left for the system voice", !speech.SpeakThroughScreenReader("Prism test line three", false), w.ElapsedMilliseconds + " ms");
	}
}
