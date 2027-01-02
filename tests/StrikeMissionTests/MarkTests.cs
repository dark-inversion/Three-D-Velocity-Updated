// Must kill and don't kill targets: the mission file, who wins and loses, and what is said (Jan 2 2027).
using System;
using System.Collections.Generic;
using TDV;
using Kind = TDV.StrikeMissionSpec.Kind;
using Mark = TDV.StrikeMissionSpec.Mark;
using By = TDV.StrikeMissionSpec.Destroyer;
using For = TDV.StrikeMissionSpec.DontKillFor;
using Ref = TDVServer.StrikeReferee;

static partial class Program
{
	const string Marked = "name: M\nsam: course 0, 20 miles, count 2\nradar: course 10, 30 miles, must kill\ntank: course 20, 30 miles, count 2, after 5, Must Kill\ntower: course 30, 30 miles, don't kill\n";
	const string Spared = "name: S\nsam: course 0, 20 miles, count 2\ntower: course 30, 30 miles, count 2, don't kill\n";

	static void Marks()
	{
		// The file.
		StrikeMissionSpec m = StrikeMissionSpec.parse(Marked), s = StrikeMissionSpec.parse(Spared), plain = StrikeMissionSpec.parse("name: P\nsam: course 0, 20 miles, count 2\n");
		check("Marks: read", m.placements[0].mark == Mark.normal && m.placements[1].mark == Mark.mustKill && m.placements[2].mark == Mark.mustKill && m.placements[3].mark == Mark.dontKill);
		check("Marks: written and read back", StrikeMissionSpec.parse(m.toText()).toText() == m.toText() && m.toText().Contains(", must kill\n") && m.toText().Contains(", don't kill\n"));
		check("Marks: without an apostrophe, or with a curly one", StrikeMissionSpec.parse(Spared.Replace("'", "")).toText() == s.toText() && StrikeMissionSpec.parse(Spared.Replace("'", "\u2019")).toText() == s.toText());
		check("Marks: a mission without them is written as before", !plain.toText().Contains("kill") && !plain.hasMarks && plain.requiredCount == 2);
		check("Marks: who it applies to is only written when it isn't the usual", !s.toText().Contains("applies"));
		foreach (For w in Enum.GetValues(typeof(For)))
		{
			s.dontKillFor = w;
			check("Marks: applies to " + w + " reads back", StrikeMissionSpec.parse(s.toText()).dontKillFor == w);
		}
		check("Marks: with a curly apostrophe too", StrikeMissionSpec.parse(s.toText().Replace("'", "\u2019")).dontKillFor == For.anyone);
		s.dontKillFor = For.pilotsAndAllies;
		AllyFails("Marks: not on the carrier", "carrier: course 0, 5 miles, must kill\n", "only enemies");
		AllyFails("Marks: not on allies", "ally tank: course 0, 5 miles, don't kill\n", "only enemies");
		AllyFails("Marks: not both", "tank: course 0, 5 miles, must kill, don't kill\n", "not both");
		AllyFails("Marks: nothing else with kill", "tank: course 0, 5 miles, can kill\n", "must kill or don't kill");
		AllyFails("Marks: a wrong applies to", "don't kill applies to: the cook\n", "pilots and allies, pilots, or anyone");
		checkError("Marks: not every enemy can be don't kill", "name: X\nsam: course 0, 5 miles, don't kill\n", "nothing to destroy");

		// What has to be destroyed, and who loses it.
		check("Marks: only the must kill ones are needed", m.requiredCount == 3 && m.requiredAmong(new[] { 0, 1, 2, 4, 5 }) == 2);
		check("Marks: without any, all but the don't kill ones", s.requiredCount == 2 && s.requiredAmong(new[] { 0, 2, 3 }) == 1);
		check("Marks: pilots and allies lose it", s.losesMission(Mark.dontKill, By.pilot) && s.losesMission(Mark.dontKill, By.ally) && !s.losesMission(Mark.dontKill, By.nobody));
		check("Marks: others never do", !s.losesMission(Mark.normal, By.pilot) && !s.losesMission(Mark.mustKill, By.pilot));
		s.dontKillFor = For.pilots;
		check("Marks: only pilots lose it", s.losesMission(Mark.dontKill, By.pilot) && !s.losesMission(Mark.dontKill, By.ally) && !s.losesMission(Mark.dontKill, By.nobody));
		s.dontKillFor = For.anyone;
		check("Marks: anyone loses it", s.losesMission(Mark.dontKill, By.pilot) && s.losesMission(Mark.dontKill, By.ally) && s.losesMission(Mark.dontKill, By.nobody));
		s.dontKillFor = For.pilotsAndAllies;

		// What the game says.
		said("goal", StrikeRules.goalText(m), "Destroy the 3 must kill targets. Must kill: 1 radar station and 2 tanks. The other enemies are optional. Don't kill: 1 guard tower. The mission fails if a pilot or an ally destroys one.");
		said("goal without must kill", StrikeRules.goalText(s), "Destroy all 2 enemies not marked don't kill. Don't kill: 2 guard towers. The mission fails if a pilot or an ally destroys one.");
		said("destroyed, normal", StrikeRules.destroyedText(m, Mark.normal, Kind.sam, 3), "Optional SAM battery destroyed. 3 must kill targets left.");
		said("destroyed, must kill", StrikeRules.destroyedText(m, Mark.mustKill, Kind.tank, 1), "Must kill tank destroyed. 1 must kill target left.");
		said("destroyed, the last", StrikeRules.destroyedText(m, Mark.mustKill, Kind.tank, 0), "Must kill tank destroyed.");
		said("destroyed, don't kill", StrikeRules.destroyedText(s, Mark.dontKill, Kind.tower, 2), "Don't kill guard tower destroyed! 2 enemies left to destroy.");
		said("destroyed, normal without must kill", StrikeRules.destroyedText(s, Mark.normal, Kind.sam, 1), "SAM battery destroyed. 1 enemy left to destroy.");
		said("destroyed, without marks", StrikeRules.destroyedText(plain, Mark.normal, Kind.sam, 1), "SAM battery destroyed. 1 enemy left.");
		said("status", StrikeRules.watchStatus(m, new List<int> { 0 }, 1), "Must kill: 1 radar station left. Optional: 1 SAM battery. Don't kill: 1 guard tower. 2 more enemies are on the way, 2 must kill. 1 minute flown.");
		said("status, must kill all on the way", StrikeRules.watchStatus(m, new List<int> { 0, 1, 2 }, 1), "No must kill targets left in the area. Don't kill: 1 guard tower. 2 more enemies are on the way, 2 must kill. 1 minute flown.");
		said("status without must kill", StrikeRules.watchStatus(s, new List<int> { 0 }, 1), "1 SAM battery left. Don't kill: 2 guard towers. 1 minute flown.");
		said("a wave", StrikeRules.waveText(m.placements[2]), "Radar contact: 2 tanks, must kill, inbound, course 20 from the runway, 30 miles.");
		said("the end", StrikeRules.summary(s, StrikeRules.Outcome.dontKillDestroyed, 1, TimeSpan.FromMinutes(2), 0, 0, StrikeMissionSpec.dontKillDestroyed(Kind.tower, "you")),
			"Mission failed: you destroyed a guard tower marked don't kill. You destroyed 1 enemy in 2 minutes.");
		check("Marks: the briefing says how to tell them", StrikeRules.briefing(m, null, null).Contains("which targets are must kill or don't kill when you choose one") && !StrikeRules.briefing(plain, null, null).Contains("kill"));
		check("Marks: and lists them", StrikeEditorPresets.autoBriefing(m).Contains("course 10, must kill"));
		check("Marks: joining partway", StrikeRules.partwayBriefing(m, 3, 2, 0, 1).Contains("2 of 6 enemies are destroyed, with 1 of the 3 must kill targets. "));
		check("Marks: older servers don't take them", StrikeRules.marksOnline(m, false) != null && StrikeRules.marksOnline(m, true) == null && StrikeRules.marksOnline(plain, false) == null);
		said("the editor", StrikeEditorPresets.describe(m.placements[1]), "1 radar station, course 10, 30 miles, must kill");
		m.placements[1].group = 2;
		said("the editor's group", StrikeEditorPresets.describeGroup(m, 2), "Group 2: 1 object. 1 radar station, course 10, 30 miles, must kill");
		check("Marks: the editor has a choice for each", StrikeEditorPresets.MarkChoices.Length == 3 && StrikeEditorPresets.DontKillChoices.Length == 3);
		check("Marks: the editor's goal", StrikeEditorPresets.goal(m) == "destroy the 3 must kill targets" && StrikeEditorPresets.goal(s) == "destroy every enemy not marked don't kill" && StrikeEditorPresets.goal(plain) == "destroy every enemy");

		// The server.
		DateTime t0 = new DateTime(2027, 1, 2, 12, 0, 0, DateTimeKind.Utc);
		Ref r = started(Marked, t0);
		r.destroy(2, "Ann");
		r.destroy(3, "Ann");
		r.destroy(0, "Bob");
		check("Marks: co-op goes on until the must kill ones are gone", r.check(t0, 1) == Ref.Outcome.none && r.progress(t0).EndsWith("3 of 6 enemies destroyed, including 2 of 3 must kill targets"));
		r.destroy(4, "Ann");
		check("Marks: co-op is won with optional ones left", r.check(t0, 1) == Ref.Outcome.won);
		r.destroy(5, "Ann");
		check("Marks: and stays won", r.check(t0, 1) == Ref.Outcome.won);
		r = started(Spared, t0);
		r.destroyUncredited(2, false);
		check("Marks: co-op, one crashing is all right", r.check(t0, 1) == Ref.Outcome.none);
		r.destroyUncredited(3, true);
		check("Marks: co-op, an ally loses it", r.check(t0, 1) == Ref.Outcome.dontKillDestroyed && r.result(Ref.Outcome.dontKillDestroyed, t0).StartsWith("Mission failed: an ally destroyed a guard tower marked don't kill. "));
		r = started(Spared.Replace("name: S", "name: S\ndon't kill applies to: anyone"), t0);
		r.destroyUncredited(2, false);
		check("Marks: co-op, for anyone a crash loses it", r.check(t0, 1) == Ref.Outcome.dontKillDestroyed && r.result(Ref.Outcome.dontKillDestroyed, t0).StartsWith("Mission failed: a guard tower marked don't kill was destroyed. "));
	}

	static Ref started(string text, DateTime at)
	{
		Ref r = new Ref(StrikeMissionSpec.parse(text));
		r.begin(at);
		return r;
	}

	static void said(string what, string text, string expected)
	{
		check("Marks: " + what + (text == expected ? "" : ": \"" + text + "\""), text == expected);
	}
}
