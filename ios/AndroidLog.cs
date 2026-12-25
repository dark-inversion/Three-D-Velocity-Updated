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

namespace Android.Util
{
	/// <summary>
	/// Stands in for Android's log, so that the touch files in android/ (TouchControls.cs, TiltSettings.cs) compile here
	/// unchanged. Goes to the test log while testing in the simulator, and nowhere otherwise.
	/// </summary>
	internal enum LogPriority { Debug }

	internal static class Log
	{
		public static bool IsLoggable(string tag, LogPriority priority)
		{
			return TDV.SimulatorTest.On;
		}

		public static int Debug(string tag, string text)
		{
			TDV.SimulatorTest.Log(tag, text);
			return 0;
		}

		public static int Warn(string tag, string text)
		{
			Console.WriteLine(tag + ": " + text);
			return Debug(tag, text);
		}
	}
}
