/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* iPhone trial added in 2026.
*/
using System;
using System;
using System.Globalization;
using System.IO;
using System.Threading;
using TDV.Touch;

namespace TDV
{
	/// <summary>
	/// Lets ios/try-in-simulator.py play the game in Apple's simulator, which has no tilt and no way to send touches from
	/// a script: it reads touches and gravity from one file, and writes what the game says and does to another.
	/// On only when the game was started with TDV_SIMULATOR_TEST set, which can't happen from the Home Screen.
	/// </summary>
	internal static class SimulatorTest
	{
		public static readonly bool On = Environment.GetEnvironmentVariable("TDV_SIMULATOR_TEST") == "1";
		private static readonly object sync = new object();
		private static StreamWriter log;
		private static double[] gravity;

		public static void Start(string folder)
		{
			if (!On)
				return;
			lock (sync)
				log = new StreamWriter(new FileStream(Path.Combine(folder, "test-log.txt"), FileMode.Create, FileAccess.Write, FileShare.ReadWrite)) { AutoFlush = true };
			string input = Path.Combine(folder, "test-input.txt");
			File.WriteAllText(input, "");
			new Thread(() => read(input)) { Name = "Test input", IsBackground = true }.Start();
			// Again and again, as a real sensor does.
			new Thread(() => {
				while (true) {
					double[] g;
					lock (sync)
						g = gravity;
					if (g != null)
						PhoneInput.Instance.Gravity(g[0], g[1], g[2]);
					Thread.Sleep(20);
				}
			}) { Name = "Test tilt", IsBackground = true }.Start();
			Log("TDVTEST", "ready");
		}

		public static void Log(string tag, string text)
		{
			if (!On)
				return;
			lock (sync)
				log?.WriteLine(PhoneInput.Now + " " + tag + " " + text.Replace('\r', ' ').Replace('\n', ' '));
		}

		/// <summary>Lines such as "down 0 0.5 0.5" (finger, then parts of the screen's width and height), "gravity x y z" and "sleep ms".</summary>
		private static void read(string path)
		{
			using StreamReader r = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
			string rest = "";
			while (true) {
				rest += r.ReadToEnd();
				int end;
				while ((end = rest.IndexOf('\n')) >= 0) {
					string line = rest.Substring(0, end);
					rest = rest.Substring(end + 1);
					try {
						run(line.Split(' '));
					} catch (Exception e) {
						Log("TDVTEST", "bad line: " + line + ": " + e);
					}
				}
				Thread.Sleep(5);
			}
		}

		private static void run(string[] p)
		{
			float n(int i) => float.Parse(p[i], CultureInfo.InvariantCulture);
			switch (p[0]) {
				case "sleep":
					Thread.Sleep((int)n(1));
					break;
				case "gravity":
					lock (sync)
						gravity = new double[] { n(1), n(2), n(3) };
					break;
				case "back":
					MainActivity.OnMainThread(TouchControls.Instance.Back);
					break;
				case "down":
				case "move":
				case "up":
					MainActivity.OnMainThread(() => {
						GestureReader g = TouchControls.Instance.Reader;
						float x = n(2) * MainActivity.Width, y = n(3) * MainActivity.Height;
						if (p[0] == "down")
							g.Down((int)n(1), x, y, PhoneInput.Now);
						else if (p[0] == "move")
							g.Move((int)n(1), x, y, PhoneInput.Now);
						else
							g.Up((int)n(1), x, y, PhoneInput.Now);
					});
					break;
			}
		}
	}
}
