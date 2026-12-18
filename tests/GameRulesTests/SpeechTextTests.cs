using System;
using TDV;

/// <summary>Screen reader text given to recorded speech by mistake (forum crash scanning for the island, Dec 2026).</summary>
static class SpeechTextTests
{
	public static void run(Action<String, bool, bool> check)
	{
		check("The island text from the crash report is plain text", true,
			SpeechText.isPlainText("Island at 4 o'clock, 21.5 miles closure"));
		check("A recorded island announcement is not plain text", false,
			SpeechText.isPlainText("i.wav&at.wav&4o.wav&#21.5&mc.wav"));
		check("Sound paths with folders are not plain text", false,
			SpeechText.isPlainText("s/n/race.wav&#3"));
		check("Ogg files and empty pieces are not plain text", false,
			SpeechText.isPlainText("#1&&kd3.ogg"));
		check("One text piece among sounds is plain text", true,
			SpeechText.isPlainText("as.wav&Airspeed"));
	}
}
