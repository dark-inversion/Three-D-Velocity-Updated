using System;
using System.Collections.Generic;
using TDV;

/// <summary>Nose angle announcements: said as the nose moves and where it stops, without chattering.</summary>
static class NoseAngleCalloutTests
{
	/// <summary>Flies through nose angles, one a tick, and returns "tick:angle" for each one said.</summary>
	static string fly(IEnumerable<int> angles, int leastChange, Func<int, bool> moving = null, Func<int, bool> speaking = null, Func<int, bool> recording = null)
	{
		NoseAngleCallout c = new NoseAngleCallout();
		List<string> said = new List<string>();
		int t = 0;
		foreach (int a in angles)
		{
			if (c.tick(a, moving != null && moving(t), leastChange, speaking != null && speaking(t), recording != null && recording(t)))
				said.Add(t + ":" + a);
			t++;
		}
		return string.Join(" ", said);
	}

	static IEnumerable<int> climb(int step, int to, int ticks)
	{
		for (int i = 0; i < ticks; i++)
			yield return Math.Min(to, step * (i + 1));
	}

	public static void run(Action<string, bool, bool> check)
	{
		int keys = NoseAngleCallout.KeysLeastChange, stick = NoseAngleCallout.StickLeastChange;
		check("Nose: nothing is said in level flight", true, fly(climb(0, 0, 100), keys) == "");
		check("Nose: a tap of the key is said once it stops", true, fly(climb(2, 2, 100), keys) == "3:2");
		check("Nose: a long pull is said on the way and where it stops", true, fly(climb(4, 60, 100), keys) == "2:12 12:52 22:60");
		check("Nose: a slow jet isn't called out at every small step while the key is held", true,
			fly(climb(1, 9, 60), keys, t => t < 40) == "42:9");
		check("Nose: a small shift from banking with a stick isn't said", true, fly(climb(3, 3, 100), stick) == "");
		check("Nose: one step of a stick is said at once, once", true, fly(climb(10, 10, 100), stick) == "0:10");

		int[] flicker = new int[100];
		for (int i = 0; i < flicker.Length; i++)
			flicker[i] = i % 2 == 0 ? 10 : 20;
		check("Nose: an unsteady hand is said at most once a second", true, fly(flicker, stick).Split(' ').Length <= 10);

		check("Nose: waits for speech, then says where the nose is by then", true, fly(climb(10, 40, 100), keys, null, t => t < 30) == "30:40");
		check("Nose: waits only a second for recorded numbers", true, fly(climb(10, 40, 100), keys, null, null, t => true) == "10:40");

		NoseAngleCallout c = new NoseAngleCallout();
		c.skip(20);
		check("Nose: an angle that was skipped isn't said", true, !c.tick(20, false, keys, false, false));
		bool level = false;
		for (int i = 0; i < 5; i++)
			level |= c.tick(0, false, keys, false, false);
		check("Nose: back to level is said", true, level);
		int[] back = new int[60], through = new int[60];
		for (int i = 0; i < 60; i++)
		{
			back[i] = i < 6 ? 10 : 0;
			through[i] = Math.Max(-20, 20 - 4 * Math.Max(0, i - 10));
		}
		check("Nose: back at level is said as soon as the nose stops there", true, fly(back, stick) == "0:10 9:0");
		check("Nose: passing through level isn't called level", true, !fly(through, stick).Contains(":0"));
		check("Nose: words", true, NoseAngleCallout.describe(20) == "Nose up 20" && NoseAngleCallout.describe(-10) == "Nose down 10"
			&& NoseAngleCallout.describe(0) == "Nose level");
	}
}
