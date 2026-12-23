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
		// Words for text to speech when a recording is missing (Dec 23).
		says(check, "2 Guard Tower 12 o'clock 21.5 miles closure and 5000.5 feet below",
			"#2&gt.wav&12o.wav&#21.5&mc.wav&and.wav&#5000.5&feet.wav&s/n/below.wav");
		says(check, "Fighter 3", "f3.wav");
		says(check, "Racer 2 first place", "s/n/or2.wav&s/n/pfirst.wav");
		says(check, "Sector C12", "sec.wav&s/n/s_c.wav&#12");
		says(check, "Sector ZA9", "sec.wav&s/n/s_z.wav&s/n/s_a.wav&#9");
		says(check, "minus 20 point 5", "s/n/ns/n-.wav&s/n/ns/n20.wav&s/n/ns/npoint.wav&s/n/ns/n5.wav");
		says(check, "key 7", "keymap7.wav");
		says(check, null, "gt.wav&nosuch.wav");
	}

	static void says(Action<String, bool, bool> check, String words, String line)
	{
		String got = RecordingWords.of(line, n => "key " + n);
		check("Text to speech for " + line + ": " + (got ?? "words not known"), true, got == words);
	}
}
