using System;
using System.Collections.Generic;
using TDV;

/// <summary>Target climb and dive announcements: one callout for each real change, without chattering.</summary>
static class TargetClimbCalloutTests
{
	/// <summary>Plays altitudes, one a tick, and returns "tick:words" for each callout.</summary>
	static string fly(IEnumerable<float> altitudes, Func<int, bool> speaking = null, Func<int, object> target = null, Func<int, bool> recording = null)
	{
		TargetClimbCallout c = new TargetClimbCallout();
		List<string> said = new List<string>();
		object only = new object();
		int t = 0;
		foreach (float z in altitudes)
		{
			if (c.tick(target == null ? only : target(t), z, speaking != null && speaking(t), recording != null && recording(t), out TargetClimbCallout.Trend trend))
				said.Add(t + ":" + TargetClimbCallout.describe(trend));
			t++;
		}
		return string.Join(" ", said);
	}

	/// <summary>Altitudes from 20,000 feet, from pairs of ticks and feet a tick.</summary>
	static List<float> path(params float[] legs)
	{
		List<float> all = new List<float>();
		float z = 20000f;
		for (int i = 0; i < legs.Length; i += 2)
			for (int t = 0; t < legs[i]; t++)
				all.Add(z += legs[i + 1]);
		return all;
	}

	public static void run(Action<string, bool, bool> check)
	{
		check("Target climb: nothing is said about a level target", true, fly(path(300, 0)) == "");
		check("Target climb: a long climb is said once, after 300 feet", true, fly(path(300, 30)) == "10:Climbing");
		check("Target climb: a long dive is said once, after 300 feet", true, fly(path(300, -30)) == "10:Diving");
		check("Target climb: leveling off is said once", true, fly(path(50, 30, 200, 0)) == "10:Climbing 76:Leveled off");
		check("Target climb: a climb that turns into a dive is said without leveled off", true, fly(path(50, 30, 100, -30)) == "10:Climbing 59:Diving");
		check("Target climb: a second climb is said again", true, fly(path(50, 30, 60, 0, 50, 30)) == "10:Climbing 76:Leveled off 119:Climbing");
		check("Target climb: a small change isn't said", true, fly(path(25, 10, 300, 0)) == "");
		check("Target climb: a slow drift isn't said", true, fly(path(600, 3)) == "");
		List<float> bobbing = new List<float>();
		for (int i = 0; i < 600; i++)
			bobbing.Add(20000f + 120f * (float)Math.Sin(i / 8.0));
		check("Target climb: bobbing up and down isn't said", true, fly(bobbing) == "");
		List<float> wild = new List<float>();
		for (int i = 0; i < 600; i++)
			wild.Add(20000f + 600f * (float)Math.Sin(i / 3.0));
		check("Target climb: a wild target is said at most every 3 seconds", true, fly(wild).Split(' ').Length <= 20 * 2); // two words max each
		check("Target climb: waits for speech, then says what the target does by then", true, fly(path(50, 30, 100, -30), t => t < 80) == "80:Diving");
		check("Target climb: waits only a second for recordings", true, fly(path(300, 30), null, null, t => true) == "20:Climbing");
		object one = new object(), two = new object();
		check("Target climb: a new target at another altitude isn't a climb", true,
			fly(path(50, 0, 1, 5000, 100, 0), null, t => t < 50 ? one : two) == "");
		check("Target climb: a new target that climbs is said, though the last one was too", true,
			fly(path(200, 30), null, t => t < 50 ? one : two) == "10:Climbing 60:Climbing");
		check("Target climb: a jet that is put somewhere else isn't climbing", true, fly(path(50, 0, 1, 5000, 100, 0)) == "");
		TargetClimbCallout c = new TargetClimbCallout();
		for (int i = 0; i < 9; i++)
			c.tick(one, 30 * i, false, false, out _);
		c.reset();
		check("Target climb: a lock that was lost starts afresh", true, !c.tick(one, 300, false, false, out _));
	}
}
