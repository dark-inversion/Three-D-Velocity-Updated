// Must kill and don't kill targets in the real game: how a mission ends, what their names say, and that allies leave
// don't kill ones alone (Jan 2 2027, forum request).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using TDV;

static partial class Program
{
	static void MarkedTargets(bool realistic)
	{
		string how = realistic ? " (realistic flight)" : " (classic flight)";
		Console.WriteLine("Must kill and don't kill targets" + how);
		bool oldRealistic = Options.realisticFlight;
		Options.realisticFlight = realistic;
		Options.strikeMission = true;
		const string targets = "sam: course 90, 200 miles\nradar: course 0, 100 miles, must kill\ntower: course 10, 100 miles, don't kill\n";
		Func<StrikeRules.Outcome> outcome = () => (StrikeRules.Outcome)GetStatic(typeof(StrikeMission), "outcome");
		// What Interaction.kill does, without ending the game.
		Action<Projector, Projector> destroy = (target, by) =>
		{
			if (by != null)
				target.indicateDestroyedBy(by);
			target.damage = 0;
			StrikeMission.onKilled(target);
		};
		try
		{
			StartStrike(targets);
			Projector radar = HolderObjects().OfType<RadarTower>().Single(), tower = HolderObjects().OfType<GuardTower>().Single(), sam = HolderObjects().OfType<SAM>().Single();
			Check("Names say the mark", Common.spokenNameOf(radar).EndsWith(", must kill") && Common.spokenNameOf(tower).EndsWith(", don't kill") && !Common.spokenNameOf(sam).Contains("kill"),
				Common.spokenNameOf(radar) + "; " + Common.spokenNameOf(tower));
			Check("with the recorded voice too", RecordingWords.of(Common.recordedNameOf(tower)) == "Guard Tower don't kill,", RecordingWords.of(Common.recordedNameOf(tower)));
			Check("The status tells them apart", StrikeMission.statusText(null).StartsWith("Must kill: 1 radar station left. Optional: 1 SAM battery. Don't kill: 1 guard tower. "), StrikeMission.statusText(null));
			Check("Allies aren't sent after don't kill targets", !StrikeMission.enemiesNearestFirst(0f, 0f).Contains(tower) && StrikeMission.enemiesNearestFirst(0f, 0f).Count == 2
				&& StrikeMission.enemyContacts(Mission.player).Count == 2 && StrikeMission.groundTargetsLeft() == 2);
			destroy(sam, Mission.player);
			Check("An optional target doesn't win it", outcome() == StrikeRules.Outcome.none);
			destroy(radar, Mission.player);
			Check("The last must kill target does", outcome() == StrikeRules.Outcome.won);

			// Who loses it, for each choice: the player, an ally, an enemy, nobody.
			foreach ((string rule, bool[] loses) in new[] {
				("", new[] { true, true, false, false }), ("don't kill applies to: pilots\n", new[] { true, false, false, false }),
				("don't kill applies to: anyone\n", new[] { true, true, true, true }) })
			{
				string got = "";
				for (int who = 0; who < 4; who++)
				{
					StartStrike(rule + targets + "fighter: course 0, 120 miles, don't kill\nally: course 180, 90 miles\n");
					Projector plane = HolderObjects().OfType<Aircraft>().Single(a => a != Mission.player && !a.isAllied);
					destroy(plane, who == 0 ? Mission.player : who == 1 ? StrikeMission.livingAllies()[0] : who == 2 ? HolderObjects().OfType<SAM>().Single() : null);
					got += outcome() == StrikeRules.Outcome.dontKillDestroyed ? "1" : "0";
				}
				Check("Who loses it" + (rule.Length > 0 ? ", " + rule.Trim() : ""), got == String.Concat(loses.Select(l => l ? "1" : "0")), got);
			}

			// Allies told to look for ground targets fly over the don't kill ones to the others.
			StartStrike("sam: course 90, 200 miles\ntank: course 0, 12 miles, count 2, spread 0.5, don't kill\ntank: course 0, 30 miles\nally: course 0, 3 miles, count 2, seeks ground\n", true);
			List<MissionObjectBase> spared = HolderObjects().OfType<Tank>().Where(t => t.strikeMark == StrikeMissionSpec.Mark.dontKill).ToList<MissionObjectBase>();
			MissionObjectBase wanted = HolderObjects().OfType<Tank>().Single(t => t.strikeMark == StrikeMissionSpec.Mark.normal);
			bool aimed = false;
			bool done = Fly("Allies over don't kill targets" + how, 400, t => aimed |= StrikeMission.livingAllies().Any(a => spared.Any(s => a.weapon.lockIndex == s.id)), () => wanted.damage <= 0);
			Check("Allies fly past don't kill targets to destroy another" + how, done && !aimed && spared.Count == 2, done + ", aimed at one: " + aimed);
		}
		finally
		{
			Options.realisticFlight = oldRealistic;
			Options.strikeMission = false;
			StrikeMission.current = null;
		}
	}

	/// <summary>In a co-op strike with marks, the game tells the server whether a pilot destroyed it.</summary>
	static void CoopMarks(Func<byte[]> nextCommand)
	{
		StrikeMission.setOnlineMission("name: Marked\nradar: course 0, 30 miles, must kill\nfighter: course 90, 60 miles, count 2, don't kill\nsam: course 0, 40 miles\n");
		WithSounds(() => { NewGame(); AddPlayer(); BeginOnline(); });
		Func<int, Projector> enemy = index => (Projector)GetField(((IDictionary)GetStatic(typeof(StrikeMission), "enemies")).Values.Cast<object>().Single(l => (int)GetField(l, "index") == index), "obj");
		Func<int, Projector, string> report = (index, by) =>
		{
			Projector o = enemy(index);
			if (by != null)
				o.indicateDestroyedBy(by);
			o.damage = 0;
			StrikeMission.onKilled(o);
			byte[] sent = nextCommand();
			return sent == null ? "nothing sent" : BitConverter.ToString(sent);
		};
		string first = report(1, null), second = report(2, Mission.player);
		Check("co-op marks: one that crashed is reported as nobody's", first == "01-42-01-00-01", first);
		Check("co-op marks: one we shot down is ours", second == "01-42-02-00-00", second);
		StrikeMission.remoteDestroyed(3, "");
		StrikeMission.tick();
		Check("co-op marks: the game leaves the end to the server", (StrikeRules.Outcome)GetStatic(typeof(StrikeMission), "outcome") == StrikeRules.Outcome.none
			&& StrikeMission.statusText(null).StartsWith("Must kill: 1 radar station left."), StrikeMission.statusText(null));
	}
}
