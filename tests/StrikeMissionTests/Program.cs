using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Reflection;
using TDV;
using Kind = TDV.StrikeMissionSpec.Kind;
using Outcome = TDV.StrikeRules.Outcome;

static partial class Program
{
	static int failures;

	static void check(String name, bool ok)
	{
		Console.WriteLine((ok ? "PASS " : "FAIL ") + name);
		if (!ok)
			failures++;
	}

	static void checkError(String name, String text, String expectedPart)
	{
		try
		{
			StrikeMissionSpec.parse(text);
			check(name + " (no error was given)", false);
		}
		catch (FormatException e)
		{
			check(name + (e.Message.Contains(expectedPart) ? "" : " (got \"" + e.Message + "\")"), e.Message.Contains(expectedPart));
		}
	}

	/// <summary>The server's side of a co-op strike (TDV/TDVServer/StrikeReferee.cs).</summary>
	static String timedText()
	{
		return StrikeMissionSpec.parse("name: T\nsam: course 0, 5 miles\n").toText();
	}

	static void CoopReferee()
	{
		DateTime t0 = new DateTime(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc);
		StrikeMissionSpec m = StrikeMissionSpec.parse("name: T\nsuccess: Well flown\nsam: course 0, 5 miles, count 2\ncarrier: course 0, 2 miles\ntank: course 90, 6 miles, after 1\n");
		TDVServer.StrikeReferee r = new TDVServer.StrikeReferee(m);
		check("Co-op: enemies are counted, the carrier isn't", r.total == 3);
		check("Co-op: nothing counts before the start", !r.destroy(0, "Ann"));
		r.begin(t0);
		check("Co-op: the first report of an enemy counts", r.destroy(0, "Ann"));
		check("Co-op: a repeat doesn't", !r.destroy(0, "Bob"));
		check("Co-op: made-up numbers don't", !r.destroy(3, "Bob") && !r.destroy(-1, "Bob"));
		check("Co-op: going on while pilots fly", r.check(t0.AddMinutes(5), 2) == TDVServer.StrikeReferee.Outcome.none);
		check("Co-op: no pilots left fails it", r.check(t0.AddMinutes(5), 0) == TDVServer.StrikeReferee.Outcome.allDown);
		r.destroy(2, "Bob");
		r.destroy(1, "Ann");
		TDVServer.StrikeReferee.Outcome o = r.check(t0.AddSeconds(150), 2);
		check("Co-op: every enemy destroyed wins", o == TDVServer.StrikeReferee.Outcome.won);
		String text = r.result(o, t0.AddSeconds(150));
		check("Co-op: the result says who did what (" + text + ")", text.StartsWith("Mission complete! Well flown. ")
			&& text.Contains("3 of 3 enemies in 2 minutes 30 seconds") && text.EndsWith("Ann 2, Bob 1."));
		check("Co-op: valor is 2 an enemy and 10 for a win", r.valorFor("Ann", o) == 14 && r.valorFor("Cy", o) == 10);

		check("Co-op: the server lists the destroyed enemies for spectators", String.Join(",", r.destroyedIndices()) == "0,1,2");

		// Watching a co-op strike: what a spectator hears from the mission file and the server's reports.
		check("Watch: enemy numbers follow the file, skipping the carrier",
			StrikeRules.enemyAt(m, 0).kind == Kind.sam && StrikeRules.enemyAt(m, 1).kind == Kind.sam
			&& StrikeRules.enemyAt(m, 2).kind == Kind.tank && StrikeRules.enemyAt(m, 3) == null && StrikeRules.enemyAt(m, -1) == null);
		String w = StrikeRules.watchStatus(m, new List<int> { 0 }, 0.5);
		check("Watch: status before the wave (" + w + ")", w.StartsWith("1 SAM") && w.Contains("1 more enemy is on the way") && w.Contains("flown"));
		w = StrikeRules.watchStatus(m, new List<int> { 0 }, 2);
		check("Watch: status after the wave (" + w + ")", w.Contains("1 tank") && !w.Contains("on the way"));
		w = StrikeRules.watchStatus(m, new List<int> { 0, 1, 2 }, 2);
		check("Watch: nothing left (" + w + ")", w.StartsWith("No enemies left"));

		// Respawns (Dec 2026).
		m = StrikeMissionSpec.parse("name: R\nrespawns: 1\nsam: course 0, 5 miles\n");
		check("Respawns: written and read back", m.respawns == 1 && StrikeMissionSpec.parse(m.toText()).respawns == 1);
		check("Respawns: left out for older games", !m.toText(false).Contains("respawns") && StrikeMissionSpec.parse(m.toText(false)).respawns == 0);
		check("Respawns: a mission without them doesn't mention them", !timedText().Contains("respawns"));
		check("Respawns: every choice in the editor reads back", Array.TrueForAll(StrikeEditorPresets.Respawns, n =>
		{
			m.respawns = n;
			return StrikeMissionSpec.parse(m.toText()).respawns == n;
		}));
		m.respawns = 1;
		checkError("Respawns: too many is reported", "name: X\nrespawns: 11\nsam: course 0, 5 miles\n", "0 to 10, or unlimited");
		r = new TDVServer.StrikeReferee(m);
		r.begin(t0);
		r.pilotDown("a", t0, true);
		check("Respawns: a strike waits for a pilot who can come back", r.check(t0.AddMinutes(1), 0) == TDVServer.StrikeReferee.Outcome.none);
		check("Respawns: not before 3 minutes", r.secondsToRespawn("a", t0.AddSeconds(60)) == 120 && !r.respawn("a", t0.AddSeconds(179)));
		check("Respawns: after 3 minutes, once", r.respawn("a", t0.AddSeconds(180)) && !r.respawn("a", t0.AddSeconds(181)) && r.respawnsLeft("a") == 0);
		r.pilotDown("a", t0.AddMinutes(4), true);
		check("Respawns: none left, so the strike fails", r.secondsToRespawn("a", t0.AddMinutes(9)) == -1 && !r.respawn("a", t0.AddMinutes(9))
			&& r.check(t0.AddMinutes(4), 0) == TDVServer.StrikeReferee.Outcome.allDown);
		check("Respawns: each pilot has their own", r.respawnsLeft("b") == 1);
		r.pilotDown("b", t0.AddMinutes(4), true);
		check("Respawns: the strike waits for the one who has some", r.check(t0.AddMinutes(5), 0) == TDVServer.StrikeReferee.Outcome.none);
		r.leave("b");
		check("Respawns: but not once they leave", r.check(t0.AddMinutes(5), 0) == TDVServer.StrikeReferee.Outcome.allDown);
		r.lostConnection("c", t0.AddMinutes(5));
		check("Holding: the strike waits 2 minutes for a pilot whose connection dropped", r.check(t0.AddSeconds(419), 0) == TDVServer.StrikeReferee.Outcome.none
			&& r.check(t0.AddSeconds(420), 0) == TDVServer.StrikeReferee.Outcome.allDown);
		r.lostConnection("a", t0.AddMinutes(8));
		check("Holding: not for one who is out of respawns", !r.holding(t0.AddMinutes(8)));
		r.lostConnection("b", t0.AddMinutes(5));
		check("Holding: 2 minutes after the wait to respawn", r.holding(t0.AddSeconds(539)) && !r.holding(t0.AddSeconds(540)));
		r.lostConnection("c", t0.AddMinutes(8));
		r.rejoin("c");
		check("Holding: it's over once they are back", !r.holding(t0.AddMinutes(9)));
		check("Joining partway: a new pilot can, and so can one who left while flying", r.secondsToRejoin("new", t0.AddMinutes(5)) == 0);
		check("Joining partway: one who was shot down waits as if they had stayed", r.secondsToRejoin("b", t0.AddMinutes(5)) == 120 && r.secondsToRejoin("b", t0.AddMinutes(7)) == 0);
		check("Joining partway: not without a respawn left", r.secondsToRejoin("a", t0.AddMinutes(30)) == -1);
		r.rejoin("b");
		check("Joining partway: it uses up the respawn", r.respawnsLeft("b") == 0 && r.secondsToRejoin("b", t0.AddMinutes(7)) == 0);
		r.pilotDown("b", t0.AddMinutes(8), true);
		check("Joining partway: and the next time they're down it's for good", r.secondsToRejoin("b", t0.AddMinutes(30)) == -1);
		r.tookOff("a");
		check("Joining partway: a closed strike knows who was in it at the start", r.hasFlown("a") && !r.hasFlown("new"));
		r.rejoin("new");
		check("Joining partway: a new pilot keeps their respawns", r.respawnsLeft("new") == 1);
		check("Joining partway: what the list of games says", r.progress(t0.AddMinutes(12.6)) == "12 minutes in, 0 of " + r.total + (r.total == 1 ? " enemy" : " enemies") + " destroyed");
		StrikeMissionSpec late = StrikeMissionSpec.parse("name: L\ntime limit: 20\nsam: course 0, 5 miles, count 5\n");
		check("Joining partway: what the pilot hears", StrikeRules.partwayBriefing(late, 12.5, 1, 2)
			== "You're joining this mission partway. It started 12 minutes ago, and 1 of 5 enemies is destroyed. You have lost 2 allies. Time left: 7 minutes 30 seconds. ");
		r.pilotDown("c", t0.AddMinutes(4), false);
		check("Respawns: nor for a pilot on an older game", r.check(t0.AddMinutes(5), 0) == TDVServer.StrikeReferee.Outcome.allDown);
		m.respawns = StrikeMissionSpec.UnlimitedRespawns;
		r = new TDVServer.StrikeReferee(m);
		r.begin(t0);
		bool always = true;
		for (int i = 0; i < 20; i++)
		{
			r.pilotDown("a", t0, true);
			always &= r.respawn("a", t0.AddMinutes(3));
		}
		check("Respawns: unlimited never runs out", always && r.respawnsLeft("a") == -1);
		check("Respawns: what the pilot hears", StrikeRules.respawnText(180, 2) == "You can respawn in 3 minutes. You have 2 respawns left."
			&& StrikeRules.respawnText(0, -1) == "Press Enter to respawn." && StrikeRules.respawnText(0, 0) == "You have no respawns left.");

		// Respawn time (Dec 29 2026).
		m = StrikeMissionSpec.parse("name: R\nrespawns: 1\nsam: course 0, 5 miles\n");
		check("Respawn time: 3 minutes when the mission doesn't say, and not written", m.respawnSeconds == 180 && !m.toText().Contains("respawn time")
			&& StrikeRules.respawnBriefing(m) == " If you're shot down, you can respawn after 3 minutes, up to 1 time.");
		check("Respawn time: every choice in the editor reads back", Array.TrueForAll(StrikeEditorPresets.RespawnTimes, n =>
		{
			m.respawnSeconds = n;
			return StrikeMissionSpec.parse(m.toText()).respawnSeconds == n;
		}));
		m = StrikeMissionSpec.parse("name: R\nrespawn time: 30 seconds\nrespawns: 1\nsam: course 0, 5 miles\n");
		check("Respawn time: read with or without the word seconds", m.respawnSeconds == 30
			&& StrikeMissionSpec.parse("name: R\nrespawn time: 90\nsam: course 0, 5 miles\n").respawnSeconds == 90);
		check("Respawn time: left out for games that only know respawns", m.toText(true, false).Contains("respawns: 1") && !m.toText(true, false).Contains("respawn time"));
		check("Respawn time: left out for games that know neither", !m.toText(false).Contains("respawn"));
		check("Respawn time: said in the briefing and the summary", StrikeRules.respawnBriefing(m).Contains("after 30 seconds")
			&& StrikeEditorPresets.summary(m).Contains("Respawns in co-op: 1 for each pilot, after 30 seconds."));
		check("Respawn time: as said aloud", StrikeEditorPresets.respawnTime(60) == "1 minute" && StrikeEditorPresets.respawnTime(90) == "1 minute 30 seconds"
			&& StrikeEditorPresets.respawnTime(600) == "10 minutes");
		r = new TDVServer.StrikeReferee(m);
		r.begin(t0);
		r.pilotDown("a", t0, true);
		check("Respawn time: the server waits that long", r.secondsToRespawn("a", t0) == 30 && !r.respawn("a", t0.AddSeconds(29)) && r.respawn("a", t0.AddSeconds(30)));
		m.respawns = 0;
		check("Respawn time: not written without respawns, so older games can still open the mission", !m.toText().Contains("respawn"));
		checkError("Respawn time: too short is reported", "name: X\nrespawn time: 3\nsam: course 0, 5 miles\n", "10 to 600 seconds");
		checkError("Respawn time: too long is reported", "name: X\nrespawn time: 601\nsam: course 0, 5 miles\n", "10 to 600 seconds");

		StrikeMissionSpec timed = StrikeMissionSpec.parse("name: T\ntime limit: 5\nsam: course 0, 5 miles\n");
		r = new TDVServer.StrikeReferee(timed);
		r.begin(t0);
		check("Co-op: time running out fails a destroy mission", r.check(t0.AddMinutes(5), 1) == TDVServer.StrikeReferee.Outcome.outOfTime);
		StrikeMissionSpec defend = StrikeMissionSpec.parse("name: D\ngoal: defend\ntime limit: 5\ncarrier: course 0, 3 miles\ntank: course 0, 9 miles, attacks\n");
		r = new TDVServer.StrikeReferee(defend);
		r.begin(t0);
		check("Co-op: holding out wins a defend mission", r.check(t0.AddMinutes(5), 1) == TDVServer.StrikeReferee.Outcome.won);
		check("Co-op: the first report of the carrier sinking counts", r.carrierSunk() && !r.carrierSunk());
		check("Co-op: a sunk carrier fails a defend mission", r.check(t0.AddMinutes(1), 1) == TDVServer.StrikeReferee.Outcome.carrierReached);
		check("Co-op: the result says the carrier was sunk", r.result(TDVServer.StrikeReferee.Outcome.carrierReached, t0).StartsWith("Mission failed: the carrier was sunk."));
		StrikeMissionSpec destroyWithCarrier = StrikeMissionSpec.parse("name: C\ncarrier: course 0, 3 miles\ntank: course 0, 9 miles, attacks\n");
		r = new TDVServer.StrikeReferee(destroyWithCarrier);
		r.begin(t0);
		check("Co-op: a sunk carrier is passed on in a destroy mission", r.carrierSunk() && r.isCarrierSunk);
		check("Co-op: but it doesn't end a destroy mission", r.check(t0.AddMinutes(1), 1) == TDVServer.StrikeReferee.Outcome.none);
		r = new TDVServer.StrikeReferee(timed);
		r.begin(t0);
		check("Co-op: a mission with no carrier ignores a carrier report", !r.carrierSunk());
	}

	const String Basic = "name: Test\nsam: course 0, 20 miles\n";

	static int Main()
	{
		Allies();
		EnemySkillLevels();
		RealisticChoppers();
		AlliedGroundUnits();
		SharedSquad();
		Marks();
		Areas();
		// Reading a mission.
		StrikeMissionSpec m = StrikeMissionSpec.parse(
			"# a note\r\nname: Coastal sweep\ndifficulty: 2\ngoal: defend\ntime limit: 5\nnight: yes\nbriefing: Go get them.\n\n"
			+ "carrier: course 45, 12 miles\nsam: course 10, 18 miles, count 4, spread 1.5\n"
			+ "battleship: course 65, 22 miles, count 2, attacks\ntank: course 40, 15 miles, patrol 1\n"
			+ "fighter: course 20, 25 miles, count 2, after 3\n");
		check("Name, difficulty, goal, time limit and night are read", m.name == "Coastal sweep" && m.difficulty == 2
			&& m.goal == StrikeMissionSpec.Goal.defend && m.timeLimit == 5f && m.night && m.briefing == "Go get them.");
		check("Five object lines are read", m.placements.Count == 5);
		check("A group's count and spread are read", m.placements[1].count == 4 && m.placements[1].spread == 1.5f);
		check("Attackers, patrols and waves are read", m.placements[2].attacks && m.placements[3].patrol == 1f && m.placements[4].after == 3f);
		check("Enemies are counted, the carrier isn't", m.enemyCount == 9 && m.objectCount == 10);
		check("Settings are case-insensitive", StrikeMissionSpec.parse("Name: X\nSAM: Course 0, 2 Miles\n").placements[0].kind == Kind.sam);
		check("A byte order mark at the start is ignored", StrikeMissionSpec.parse("﻿" + Basic).name == "Test");

		// Writing it back gives the same mission.
		StrikeMissionSpec again = StrikeMissionSpec.parse(m.toText());
		check("A written mission reads back the same", again.toText() == m.toText() && again.placements.Count == 5
			&& again.night && again.goal == m.goal && again.timeLimit == m.timeLimit);
		StrikeMissionSpec multi = StrikeMissionSpec.parse(Basic);
		multi.briefing = "Line one\nline two";
		check("A briefing with a line break is written on one line", StrikeMissionSpec.parse(multi.toText()).briefing == "Line one line two");

		check("Ordinary moves don't stop the mission clock", StrikeRules.stoppedFor(5000, 5100) == 0 && StrikeRules.stoppedFor(0, 900000) == 0);
		check("A pause stops the mission clock", StrikeRules.stoppedFor(5000, 65000) == 60000);

		// Mistakes give a message naming the line.
		checkError("A missing name is reported", "sam: course 0, 20 miles\n", "needs a name");
		checkError("No enemies is reported", "name: X\ncarrier: course 0, 5 miles\n", "no enemies");
		checkError("An unknown object names its line", "name: X\nsam: course 0, 2 miles\nufo: course 1, 2 miles\n", "Line 3");
		checkError("A missing course is reported", "name: X\nsam: 20 miles\n", "course and a distance");
		checkError("A course over 359 is reported", "name: X\nsam: course 400, 2 miles\n", "0 to 359");
		checkError("A distance too far is reported", "name: X\nsam: course 0, 9000 miles\n", "distance must be");
		checkError("A count too large is reported", "name: X\nsam: course 0, 2 miles, count 50\n", "count must be");
		checkError("Too many objects is reported", "name: X\n" + String.Concat(System.Linq.Enumerable.Repeat("sam: course 0, 2 miles, count 12\n", 9)), "the most is");
		checkError("A patrolling SAM is reported", "name: X\nsam: course 0, 2 miles, patrol 1\n", "can patrol");
		checkError("An attacking SAM is reported", "name: X\ncarrier: course 0, 1 miles\nsam: course 0, 2 miles, attacks\n", "attack the carrier");
		checkError("A patrolling carrier attacker is reported", "name: X\ncarrier: course 0, 1 miles\nchopper: course 0, 2 miles, attacks, patrol 3\n", "only one of them");
		checkError("A fleeing tank is reported", "name: X\ntank: course 0, 2 miles, flees\n", "only choppers and fighters can flee");
		checkError("Patrol and flee together is reported", "name: X\nfighter: course 0, 2 miles, patrol 5, flees\n", "not both");

		// Aircraft orders (2026): patrol or flee for choppers and fighters, pursue when the file says nothing.
		StrikeMissionSpec orders = StrikeMissionSpec.parse("name: Orders\nchopper: course 10, 20 miles\nchopper: course 20, 20 miles, patrol 5\nfighter: course 30, 30 miles, flees\n");
		check("A chopper with no orders pursues", orders.placements[0].order == StrikeOrders.AircraftOrder.pursue);
		check("A chopper with a patrol patrols", orders.placements[1].order == StrikeOrders.AircraftOrder.patrol && orders.placements[1].patrol == 5f);
		check("A fighter that flees flees", orders.placements[2].order == StrikeOrders.AircraftOrder.flee);
		StrikeMissionSpec ordersAgain = StrikeMissionSpec.parse(orders.toText());
		// Pilot ranks (Dec 2026, balancing).
		StrikeMissionSpec ranks = StrikeMissionSpec.parse("name: Ranks\nfighter: course 0, 30 miles, count 2, ace\nchopper: course 10, 20 miles, Veteran, patrol 5\nfighter: course 20, 30 miles, rookie\nfighter: course 30, 30 miles\nchopper: course 40, 30 miles, regular\n");
		check("Ranks are read, each line its own", ranks.placements[0].rank == PilotRank.ace && ranks.placements[1].rank == PilotRank.veteran
			&& ranks.placements[2].rank == PilotRank.rookie && ranks.placements[3].rank == PilotRank.regular && ranks.placements[4].rank == PilotRank.regular);
		StrikeMissionSpec ranksAgain = StrikeMissionSpec.parse(ranks.toText());
		check("Ranks are written and read back", ranksAgain.toText() == ranks.toText() && ranksAgain.placements[0].rank == PilotRank.ace
			&& ranksAgain.placements[1].rank == PilotRank.veteran && ranksAgain.placements[2].rank == PilotRank.rookie);
		check("Regular pilots aren't written, so older games can open the mission", !ranks.toText().Contains("regular") && !orders.toText().Contains("regular"));
		checkError("A tank with a rank is reported", "name: X\ntank: course 0, 2 miles, ace\n", "only choppers, fighters and enemy carriers have a pilot rank");
		check("A rank is said with the aircraft", StrikeEditorPresets.describe(ranks.placements[0]) == "2 ace fighters, course 0, 30 miles"
			&& StrikeEditorPresets.describe(ranks.placements[3]) == "1 fighter, course 30, 30 miles"
			&& StrikeRules.waveText(ranks.placements[1]).StartsWith("Radar contact: 1 veteran chopper inbound"));
		PilotSkill rookie = PilotSkill.of(PilotRank.rookie), regular = PilotSkill.of(PilotRank.regular), veteran = PilotSkill.of(PilotRank.veteran), ace = PilotSkill.of(PilotRank.ace);
		check("Regular pilots fly as they always have", regular.reactPercent == 80 && regular.splitSPercent == 10 && regular.fireChance(5) == 5
			&& regular.fireChance(30) == 30 && regular.gunWaitSeconds(10) == 10 && regular.chopperMissileSeconds == 5 && regular.evadePercent == 0 && regular.turnBank == 60);
		check("Each rank turns tighter than the one below", rookie.turnBank < regular.turnBank && regular.turnBank < veteran.turnBank && veteran.turnBank < ace.turnBank && ace.turnBank <= 75);
		check("A veteran fighter fires twice as often as a regular, an ace three times", veteran.fireChance(5) == 10 && ace.fireChance(5) == 15 && ace.fireChance(30) == 90);
		check("Each rank reacts faster than the one below", rookie.reactPercent < regular.reactPercent && regular.reactPercent < veteran.reactPercent && veteran.reactPercent < ace.reactPercent);
		check("Each rank fires more often than the one below", rookie.fireChance(30) < regular.fireChance(30) && regular.fireChance(30) < veteran.fireChance(30) && veteran.fireChance(30) < ace.fireChance(30)
			&& rookie.fireChance(5) < regular.fireChance(5) && regular.fireChance(5) < veteran.fireChance(5) && veteran.fireChance(5) < ace.fireChance(5));
		check("Each rank waits less between bursts", rookie.gunWaitSeconds(10) > regular.gunWaitSeconds(10) && regular.gunWaitSeconds(10) > veteran.gunWaitSeconds(10) && veteran.gunWaitSeconds(10) > ace.gunWaitSeconds(10));
		check("Only veterans and aces break away from a lock", rookie.evadePercent == 0 && veteran.evadePercent > 0 && ace.evadePercent > veteran.evadePercent);
		string twelve = "fighter: course 0, 30 miles, count 12\n", twelveSams = "sam: course 10, 30 miles, count 12\n";
		StrikeMissionSpec Objects(int sams) { string t = "name: Big\n"; for (; sams > 12; sams -= 12) t += twelveSams; return StrikeMissionSpec.parse(t + "sam: course 5, 9 miles, count " + sams + "\n"); }
		check("A mission can hold 100 objects", Objects(100).objectCount == 100 && StrikeMissionSpec.parse(Objects(100).toText()).enemyCount == 100);
		string over = null;
		try { Objects(101); } catch (FormatException tooMany) { over = tooMany.Message; }
		check("but not 101", over == "The mission has 101 objects; the most is 100.");
		check("Only one with more than 60 needs a newer game", !Objects(60).isBig && Objects(61).isBig);
		check("The host of an older server is told why it can't be flown", StrikeRules.tooBigOnline(Objects(61), false).Contains("up to 60 objects, and this one has 61")
			&& StrikeRules.tooBigOnline(Objects(60), false) == null && StrikeRules.tooBigOnline(Objects(100), true) == null);
		check("24 fighters together are fine", StrikeEditorPresets.crowdWarning(StrikeMissionSpec.parse("name: X\n" + twelve + twelve + twelveSams + "chopper: course 0, 30 miles, count 12\n")) == null);
		StrikeMissionSpec crowd = StrikeMissionSpec.parse("name: X\n" + twelve + twelve + "fighter: course 0, 30 miles, after 1\nally: course 0, 3 miles, count 4\n");
		check("The editor warns about 25, allies not counted", StrikeEditorPresets.crowdWarning(crowd).StartsWith("Warning: 25 enemy fighters arrive at about the same time."));
		check("but not when they come 2 minutes apart", StrikeEditorPresets.crowdWarning(StrikeMissionSpec.parse("name: X\n" + twelve + twelve + twelve.Trim() + ", after 2\n" + twelve.Trim() + ", after 4\n")) == null);
		check("and it finds a crowded wave later on", StrikeMissionSpec.parse("name: X\n" + twelve + twelve.Trim() + ", after 9\n" + twelve.Trim() + ", after 10\n" + twelve.Trim() + ", after 10\n").mostFightersTogether == 36);
		check("Arrival times are said", StrikeEditorPresets.arrival(0) == "There from the start" && StrikeEditorPresets.arrival(5) == "After 5 minutes");
		float[] odd = StrikeEditorPresets.arrivalsWith(7);
		check("An arrival time typed in a file stays among the choices, in order", Array.IndexOf(odd, 7f) == Array.IndexOf(odd, 5f) + 1 && odd.Length == StrikeEditorPresets.Arrivals.Length + 1
			&& StrikeEditorPresets.arrivalsWith(5) == StrikeEditorPresets.Arrivals);
		check("Adding something else doesn't repeat the warning", StrikeEditorPresets.addedNote(crowd, crowd.placements[3]) == null && StrikeEditorPresets.addedNote(crowd, crowd.placements[2]) != null);
		StrikeMissionSpec sixtyOne = Objects(61);
		check("Going past 60 objects says older games can't open it, once", StrikeEditorPresets.addedNote(sixtyOne, sixtyOne.placements[5]).Contains("older games can't open it")
			&& StrikeEditorPresets.addedNote(Objects(73), Objects(73).placements[6]) == null);
		string noRanks = StrikeMissionSpec.parse("name: X\ngroup 2: neutral\nfighter: course 0, 30 miles, count 2, ace, group 2\n").toText(true, true, true, false, true, true, false);
		check("Older games get a mission without ranks and groups", !noRanks.Contains("ace") && !noRanks.Contains("group") && StrikeMissionSpec.parse(noRanks).enemyCount == 2);
		check("The host of an older server is told about ranks and groups",
			StrikeRules.onlineChanges(StrikeMissionSpec.parse("name: X\nfighter: course 0, 30 miles, ace\n"), true, true, true, false).EndsWith("all the enemy pilots will be regular.")
			&& StrikeRules.onlineChanges(StrikeMissionSpec.parse("name: X\nsam: course 0, 30 miles, group 1\n"), true, true, true, false).EndsWith("the enemies won't act as groups.")
			&& StrikeRules.onlineChanges(StrikeMissionSpec.parse("name: X\nfighter: course 0, 30 miles, ace, group 1\n"), true, true, true, true) == null);

		// Groups (Dec 2026).
		StrikeMissionSpec grouped = StrikeMissionSpec.parse("name: Groups\nfighter: course 0, 30 miles, count 2, ace, group 2\ntank: course 10, 20 miles, count 4, group 2\nsam: course 20, 10 miles, group 5\nchopper: course 30, 20 miles\n");
		check("Groups are read on any kind of object", grouped.placements[0].group == 2 && grouped.placements[1].group == 2 && grouped.placements[2].group == 5 && grouped.placements[3].group == 0);
		check("The groups in use are listed, and the next free one found", grouped.groups.Count == 2 && grouped.groups[0] == 2 && grouped.groups[1] == 5 && grouped.nextFreeGroup() == 1);
		check("A group's members are its lines", grouped.groupMembers(2).Count == 2 && grouped.groupMembers(5).Count == 1 && grouped.groupMembers(0).Count == 0);
		StrikeMissionSpec groupedAgain = StrikeMissionSpec.parse(grouped.toText());
		check("Groups are written and read back", groupedAgain.toText() == grouped.toText() && groupedAgain.placements[1].group == 2 && groupedAgain.placements[0].rank == PilotRank.ace);
		check("Objects in no group are written without one, so older games can open the mission", !orders.toText().Contains("group"));
		check("An object says its group", StrikeEditorPresets.describe(grouped.placements[1]) == "4 tanks, course 10, 20 miles, group 2");
		check("A group is described with what is in it", StrikeEditorPresets.describeGroup(grouped, 2) == "Group 2: 6 objects. 2 ace fighters, course 0, 30 miles; 4 tanks, course 10, 20 miles");
		checkError("A group over the most is reported", "name: X\nsam: course 0, 2 miles, group 21\n", "from 1 to 20");
		checkError("A carrier in a group is reported", "name: X\nsam: course 0, 2 miles\ncarrier: course 0, 5 miles, group 1\n", "can't be in a group");

		// Group settings and tactics (Dec 2026).
		StrikeMissionSpec plans = StrikeMissionSpec.parse("name: Plans\ngroup 1: offensive, target carrier\ngroup 2: Defensive, protects group 1\ngroup 3: neutral\ngroup 4: defensive, protects sector C 12\ngroup 5: offensive\n"
			+ "carrier: course 45, 12 miles\nbattleship: course 60, 40 miles, count 2, group 1\nfighter: course 60, 41 miles, count 2, group 2\nsam: course 10, 30 miles, group 3\nchopper: course 20, 30 miles, group 4\nfighter: course 30, 30 miles, patrol 5, group 5\ntank: course 5, 9 miles\n");
		check("Group settings are read", plans.planFor(1).stance == GroupStance.offensive && plans.planFor(1).objective == GroupObjective.carrier
			&& plans.planFor(2).stance == GroupStance.defensive && plans.planFor(2).objective == GroupObjective.group && plans.planFor(2).otherGroup == 1
			&& plans.planFor(3).stance == GroupStance.neutral && plans.planFor(4).objective == GroupObjective.sector && plans.planFor(4).sector == "c12"
			&& plans.planFor(5).stance == GroupStance.offensive && plans.planFor(5).objective == GroupObjective.none && plans.planFor(6) == null && plans.planFor(0) == null);
		check("An offensive group that targets the carrier makes its members attackers", plans.attacksCarrier(plans.placements[1]) && !plans.attacksCarrier(plans.placements[2]) && !plans.attacksCarrier(plans.placements[6]));
		StrikeMissionSpec plansAgain = StrikeMissionSpec.parse(plans.toText());
		check("Group settings are written and read back", plansAgain.toText() == plans.toText() && plansAgain.planFor(2).otherGroup == 1 && plansAgain.planFor(4).sector == "c12");
		check("Group settings are said", plans.planFor(1).spoken() == "offensive, going for the carrier" && plans.planFor(2).spoken() == "defensive, protecting group 1"
			&& plans.planFor(4).spoken() == "defensive, protecting sector C 12" && plans.planFor(5).spoken() == "offensive, going for the pilots"
			&& StrikeEditorPresets.describeGroup(plans, 3) == "Group 3, neutral: 1 object. 1 SAM battery, course 10, 30 miles");
		check("A mission without group settings is written without any", !grouped.toText().Contains("group 2:") && !orders.toText().Contains("offensive"));
		checkError("Settings for a group with nothing in it are reported", "name: X\ngroup 3: neutral\nsam: course 0, 2 miles\n", "nothing is in it");
		checkError("Protecting a group with nothing in it is reported", "name: X\ngroup 1: defensive, protects group 2\nsam: course 0, 2 miles, group 1\n", "nothing is in group 2");
		checkError("A group that targets a missing carrier is reported", "name: X\ngroup 1: offensive, target carrier\ntank: course 0, 2 miles, group 1\n", "need a carrier");
		checkError("An offensive group can't target a group", "name: X\ngroup 1: offensive, target group 2\nsam: course 0, 2 miles, group 1\nsam: course 0, 3 miles, group 2\n", "not another group");
		checkError("A defensive group can't protect the pilots", "name: X\ngroup 1: defensive, protects pilots\nsam: course 0, 2 miles, group 1\n", "protects a sector or another group");
		checkError("A group without a stance is reported", "name: X\ngroup 1: target pilots\nsam: course 0, 2 miles, group 1\n", "offensive, defensive or neutral");
		StrikeMissionSpec tidy = StrikeMissionSpec.parse(plans.toText());
		tidy.placements.RemoveAll(p => p.group == 1 || p.kind == Kind.carrier);
		check("Removing a group and the carrier tidies the settings that pointed at them", tidy.tidyGroupPlans() && tidy.planFor(1) == null
			&& tidy.planFor(2).objective == GroupObjective.none && StrikeEditorPresets.problem(tidy) == null && !tidy.tidyGroupPlans());

		GroupTactics.Station guard = new GroupTactics.Station { stance = GroupStance.defensive, tethered = true, x = 0f, y = 40f };
		GroupTactics.Step circling = GroupTactics.aircraftStep(guard, 0f, 43f, 0f, 0f, false, false, 1);
		check("A defensive group's aircraft circles what it protects while the pilot is far away", !circling.pursue && !circling.engaged
			&& Math.Abs(GroupTactics.distance(0f, 40f, circling.toX, circling.toY) - GroupTactics.ringMiles(1)) < 0.01f);
		check("Aircraft circle on different rings, in different directions", GroupTactics.ringMiles(0) != GroupTactics.ringMiles(1) && GroupTactics.ringMiles(1) != GroupTactics.ringMiles(2)
			&& GroupTactics.circlePoint(0f, 0f, 0f, 3f, 0)[0] > 0f && GroupTactics.circlePoint(0f, 0f, 0f, 3f, 1)[0] < 0f);
		check("It leaves a pilot nearby alone until the group knows of them", !GroupTactics.aircraftStep(guard, 0f, 43f, 0f, 32f, false, false, 1).pursue);
		guard.alerted = true;
		check("Once the group knows, it fights a pilot who comes near", GroupTactics.aircraftStep(guard, 0f, 43f, 0f, 32f, false, false, 1).pursue);
		check("It leaves a pilot further off alone", !GroupTactics.aircraftStep(guard, 0f, 43f, 0f, 20f, false, false, 1).pursue);
		GroupTactics.Step leashed = GroupTactics.aircraftStep(guard, 0f, 30f, 0f, 29f, true, false, 1);
		check("Drawn past its leash, it turns back to the group though the pilot is right there", !leashed.pursue && leashed.returning && leashed.toX == 0f && leashed.toY == 40f);
		check("It keeps heading back until it is close to the group", GroupTactics.aircraftStep(guard, 0f, 34f, 0f, 33f, false, true, 1).returning
			&& !GroupTactics.aircraftStep(guard, 0f, 34f, 0f, 33f, false, true, 1).pursue);
		check("Back with the group, it takes up the fight again", GroupTactics.aircraftStep(guard, 0f, 37f, 0f, 33f, false, true, 1).pursue);
		check("It gives up when the pilot leaves", !GroupTactics.aircraftStep(guard, 0f, 38f, 0f, 20f, true, false, 1).pursue);
		GroupTactics.Station quiet = new GroupTactics.Station { stance = GroupStance.neutral, tethered = true, x = 0f, y = 40f, alerted = true };
		check("A neutral group leaves a pilot 8 miles off alone, though it has seen them", !GroupTactics.aircraftStep(quiet, 0f, 42f, 0f, 32f, false, false, 0).pursue);
		check("A neutral group fights a pilot who comes very close", GroupTactics.aircraftStep(quiet, 0f, 42f, 0f, 36f, false, false, 0).pursue);
		quiet.provoked = true;
		check("A neutral group that has been hit fights like a defensive one", GroupTactics.aircraftStep(quiet, 0f, 42f, 0f, 32f, false, false, 0).pursue);
		GroupTactics.Station raid = new GroupTactics.Station { stance = GroupStance.offensive, tethered = false, x = 50f, y = 50f };
		GroupTactics.Step onWay = GroupTactics.aircraftStep(raid, 0f, 0f, 20f, 0f, false, false, 0);
		check("An offensive group's aircraft with nothing to escort flies for its target", !onWay.pursue && onWay.toX > 40f && onWay.toY > 40f);
		check("On the way it turns on a pilot who comes close, and goes on once they are gone", GroupTactics.aircraftStep(raid, 0f, 0f, 4f, 0f, false, false, 0).pursue
			&& GroupTactics.aircraftStep(raid, 0f, 0f, 9f, 0f, true, false, 0).pursue && !GroupTactics.aircraftStep(raid, 0f, 0f, 11f, 0f, true, false, 0).pursue);
		check("An offensive group after the pilots just chases", GroupTactics.aircraftStep(new GroupTactics.Station { stance = GroupStance.offensive, chasesPilots = true }, 0f, 0f, 90f, 90f, false, false, 0).pursue);

		// Calls for help (Dec 2026, balancing): who an aircraft knows of, and which pilot it goes for.
		GroupTactics.Contact unseen = new GroupTactics.Contact { x = 0f, y = 30f, calledSecondsAgo = -1f };
		check("An aircraft doesn't know of a pilot 30 miles off that nobody has called out", !GroupTactics.knows(0f, 0f, unseen, 2));
		unseen.calledSecondsAgo = 4f;
		check("An ace answers a call after 2 seconds, a veteran after 5, a regular after 10, a rookie after 15",
			PilotSkill.of(PilotRank.ace).callResponseSeconds == 2 && PilotSkill.of(PilotRank.veteran).callResponseSeconds == 5
			&& PilotSkill.of(PilotRank.regular).callResponseSeconds == 10 && PilotSkill.of(PilotRank.rookie).callResponseSeconds == 15);
		check("4 seconds after the call the ace knows, the veteran doesn't yet", GroupTactics.knows(0f, 0f, unseen, PilotSkill.of(PilotRank.ace).callResponseSeconds)
			&& !GroupTactics.knows(0f, 0f, unseen, PilotSkill.of(PilotRank.veteran).callResponseSeconds));
		check("An aircraft knows at once of a pilot it sees itself", GroupTactics.knows(0f, 0f, new GroupTactics.Contact { x = 0f, y = 9f, calledSecondsAgo = -1f }, 15));
		GroupTactics.Contact[] two = {
			new GroupTactics.Contact { x = 0f, y = 30f, calledSecondsAgo = 20f },
			new GroupTactics.Contact { x = 0f, y = -20f, calledSecondsAgo = 20f }
		};
		check("With two pilots called out, it goes for the nearer", GroupTactics.pickPilot(0f, 0f, two, 10, false, -1) == 1);
		two[1].calledSecondsAgo = -1f;
		check("But not for one its group doesn't know of", GroupTactics.pickPilot(0f, 0f, two, 10, false, -1) == 0);
		check("A group that hunts the pilots needs no sighting", GroupTactics.pickPilot(0f, 0f, two, 10, true, -1) == 1);
		two[0].calledSecondsAgo = -1f;
		check("With nobody called out or in sight it goes for no one", GroupTactics.pickPilot(0f, 0f, two, 10, false, -1) == -1 && GroupTactics.nearest(0f, 0f, two) == 1);
		GroupTactics.Contact[] close = {
			new GroupTactics.Contact { x = 0f, y = 6f, calledSecondsAgo = 0f },
			new GroupTactics.Contact { x = 0f, y = -5f, calledSecondsAgo = 0f }
		};
		check("It stays on the pilot it was after when another is only a little nearer", GroupTactics.pickPilot(0f, 0f, close, 10, false, 0) == 0);
		close[1].y = -3f;
		check("It turns to one who is much nearer", GroupTactics.pickPilot(0f, 0f, close, 10, false, 0) == 1);
		check("With no pilots it goes for no one", GroupTactics.pickPilot(0f, 0f, new GroupTactics.Contact[0], 10, true, -1) == -1 && GroupTactics.pickPilot(0f, 0f, null, 10, true, 0) == -1);

		// The combat log (Dec 2026).
		CombatLog.begin("Co-op strike: Sweep.");
		check("Combat log: a new one is empty", CombatLog.isEmpty && CombatLog.header == "Co-op strike: Sweep." && CombatLog.killers().Count == 0);
		CombatLog.kill("You", "tank", 5); CombatLog.kill("Dana", "tank", 9); CombatLog.kill("Dana", "fighter", 70); CombatLog.kill("Dana", "tank", 130); CombatLog.kill("Cory", "SAM battery", 3700);
		List<KeyValuePair<String, int>> who = CombatLog.killers();
		check("Combat log: pilots are sorted by kills, most first, then by name", who.Count == 3 && who[0].Key == "Dana" && who[0].Value == 3 && who[1].Key == "Cory" && who[2].Key == "You");
		check("Combat log: a pilot's kills by kind, most first", String.Join("|", CombatLog.killLines("Dana")) == "Tank: 2|Fighter: 1" && CombatLog.killLines("Nobody").Count == 0);
		check("Combat log: and one by one, latest first", String.Join("|", CombatLog.killTimes("Dana")) == "2m 10s: tank|1m 10s: fighter|9s: tank");
		check("Combat log: times are short", CombatLog.stamp(0) == "0s" && CombatLog.stamp(59.9) == "59s" && CombatLog.stamp(2400) == "40m 0s" && CombatLog.stamp(3725) == "1h 2m 5s");
		CombatLog.damage(true, "Tank 2", "guns", 40, false, 10.0);
		CombatLog.damage(false, "SAM Battery", "a SAM missile", 150, false, 10.5);
		CombatLog.damage(true, "Tank 2", "guns", 40, false, 11.0);
		CombatLog.damage(true, "Tank 2", "guns", 36, true, 12.5);
		CombatLog.damage(true, "Tank 3", "a missile", 200, false, 20.0);
		CombatLog.damage(true, "Tank 3", "a missile", 0, false, 21.0);
		List<String> dealtLines = CombatLog.damageLines(CombatLog.DamageView.dealt), takenLines = CombatLog.damageLines(CombatLog.DamageView.taken), allLines = CombatLog.damageLines(CombatLog.DamageView.both);
		check("Combat log: damage dealt, latest first, a burst added up", dealtLines.Count == 2 && dealtLines[0] == "20s: You hit Tank 3 with a missile for 200."
			&& dealtLines[1] == "12s: You hit Tank 2 with guns for 116 in 3 hits, destroyed.");
		check("Combat log: damage taken", takenLines.Count == 1 && takenLines[0] == "10s: SAM Battery hit you with a SAM missile for 150.");
		check("Combat log: both, latest first", allLines.Count == 3 && allLines[0].StartsWith("20s") && allLines[1].StartsWith("12s") && allLines[2].StartsWith("10s"));
		check("Combat log: totals", CombatLog.totalDamage(true) == 316 && CombatLog.totalDamage(false) == 150);
		CombatLog.damage(true, "Tank 2", "guns", 40, false, 13.0);
		check("Combat log: a hit after the target was destroyed starts a new line", CombatLog.damageLines(CombatLog.DamageView.dealt).Count == 3);
		CombatLog.damage(false, "Fighter 1", "guns", 500, true, 30.0);
		check("Combat log: being shot down is said", CombatLog.damageLines(CombatLog.DamageView.taken)[0] == "30s: Fighter 1 hit you with guns for 500, and shot you down.");
		CombatLog.describe("Something else");
		check("Combat log: the first line stays once it is set", CombatLog.header == "Co-op strike: Sweep.");
		// The carrier's list (Dec 2026, balancing).
		check("Combat log: no carrier list without a carrier", !CombatLog.hasCarrier && CombatLog.carrierLines().Count == 0);
		CombatLog.carrierPresent();
		check("Combat log: a mission with a carrier has the list, empty at first", CombatLog.hasCarrier && CombatLog.carrierLines().Count == 0 && CombatLog.totalCarrierDamage == 0);
		for (int tenth = 0; tenth <= 100; tenth++)
		{ // a battleship and a tank fire for ten seconds
			CombatLog.carrierDamage("Battleship 1", "", 2.5, 40 + tenth / 10.0);
			CombatLog.carrierDamage("tank 3", "", 1.0, 40 + tenth / 10.0);
		}
		CombatLog.carrierDamage("Battleship 1", "", 25, 90);
		CombatLog.carrierNote("The carrier was sunk in this game.", 91);
		List<String> carrierLines = CombatLog.carrierLines();
		check("Combat log: fire on the carrier is one line for each attacker while it lasts", carrierLines.Count == 4
			&& carrierLines[0] == "1m 31s: The carrier was sunk in this game." && carrierLines[1] == "1m 30s: Battleship 1 hit the carrier for 25."
			&& carrierLines.Contains("50s: Battleship 1 hit the carrier for 252, firing since 40s.") && carrierLines.Contains("50s: Tank 3 hit the carrier for 101, firing since 40s."));
		check("Combat log: the carrier's attackers, most first, and the total", String.Join("|", CombatLog.carrierAttackers()) == "Battleship 1: 278|Tank 3: 101" && CombatLog.totalCarrierDamage == 378);
		CombatLog.begin("");
		check("Combat log: a new mission clears the carrier's list", !CombatLog.hasCarrier && CombatLog.carrierLines().Count == 0);
		CombatLog.describe("Death match, classic flight.");
		check("Combat log: a new mission clears it", CombatLog.isEmpty && CombatLog.header == "Death match, classic flight." && CombatLog.damageLines(CombatLog.DamageView.both).Count == 0);

		// Aircraft heading for a pilot come in side by side.
		float[] aimLead = GroupTactics.spreadAim(0f, 0f, 0f, 20f, 0, 1.5f), aimRight = GroupTactics.spreadAim(0f, 0f, 0f, 20f, 1, 1.5f), aimLeft = GroupTactics.spreadAim(0f, 0f, 0f, 20f, 2, 1.5f), aimWide = GroupTactics.spreadAim(0f, 0f, 0f, 20f, 3, 1.5f);
		check("The first aircraft aims straight at the pilot", aimLead[0] == 0f && aimLead[1] == 20f);
		check("The next two aim a mile and a half to either side", Math.Abs(aimRight[0] - 1.5f) < 0.01f && Math.Abs(aimLeft[0] + 1.5f) < 0.01f && Math.Abs(aimRight[1] - 20f) < 0.01f);
		check("The fourth aims three miles out", Math.Abs(aimWide[0] - 3f) < 0.01f);
		check("They close in as they near the pilot, and aim straight at them within 3 miles", Math.Abs(GroupTactics.spreadAim(0f, 14.5f, 0f, 20f, 1, 1.5f)[0] - 0.75f) < 0.01f
			&& GroupTactics.spreadAim(0f, 17.5f, 0f, 20f, 1, 1.5f)[0] == 0f);
		check("Rookies and regulars come straight in, as computer pilots always have", PilotSkill.of(PilotRank.rookie).spreadMiles == 0f && PilotSkill.of(PilotRank.regular).spreadMiles == 0f
			&& GroupTactics.spreadAim(0f, 0f, 0f, 20f, 3, PilotSkill.of(PilotRank.regular).spreadMiles)[0] == 0f);
		check("Veterans fly three quarters of a mile apart and aces a mile", Math.Abs(GroupTactics.spreadAim(0f, 0f, 0f, 20f, 1, PilotSkill.of(PilotRank.veteran).spreadMiles)[0] - 0.75f) < 0.01f
			&& Math.Abs(GroupTactics.spreadAim(0f, 0f, 0f, 20f, 2, PilotSkill.of(PilotRank.ace).spreadMiles)[0] + 1f) < 0.01f);
		List<float[]> pair = StrikeMissionSpec.positions(new StrikeMissionSpec.Placement { kind = Kind.fighter, course = 0, miles = 20, count = 2 });
		check("Aircraft put in one spot start a mile out from it, not on top of each other", GroupTactics.distance(pair[0][0], pair[0][1], pair[1][0], pair[1][1]) > 1.9f);

		check("Orders are written and read back", ordersAgain.toText() == orders.toText() && ordersAgain.placements[2].flees && ordersAgain.placements[1].patrol == 5f);
		// Placing objects by sector (forum request, Dec 2026). Sector c12 is rows along x (c = 20 to 30 miles east)
		// and columns along y (12 = 110 to 120 miles north), so its middle is 25 east, 115 north.
		StrikeMissionSpec bySector = StrikeMissionSpec.parse("name: S\nsam: sector c12, count 1\nchopper: sector B 3\n");
		List<float[]> sp = StrikeMissionSpec.positions(bySector.placements[0]);
		check("A sector puts the object in its middle", Math.Abs(sp[0][0] - 25f) < 0.01f && Math.Abs(sp[0][1] - 115f) < 0.01f);
		check("A sector gives a course and distance for speech", bySector.placements[0].course == 12 && Math.Abs(bySector.placements[0].miles - 117.7f) < 0.05f);
		check("A sector with a space reads", bySector.placements[1].sector == "b3");
		check("A sector is said as letter and number", bySector.placements[0].whereText == "in sector C 12");
		StrikeMissionSpec sectorAgain = StrikeMissionSpec.parse(bySector.toText());
		check("Sectors are written and read back", sectorAgain.toText() == bySector.toText() && sectorAgain.placements[0].sector == "c12");
		checkError("A sector off the map is reported", "name: X\nsam: sector 12\n", "isn't a sector");
		StrikeMissionSpec far = StrikeMissionSpec.parse("name: X\nsam: sector p20\ntank: course 45, 400 miles, after 60\nsam: sector zzz260\n");
		check("Objects can be more than 150 miles from the runway, an hour in", far.placements[0].miles > 200f && far.placements[1].miles == 400f
			&& far.placements[1].after == 60f && StrikeMissionSpec.parse(far.toText()).toText() == far.toText());
		checkError("A distance off the map is reported", "name: X\nsam: course 0, 2601 miles\n", "0 to 2600 miles");
		checkError("A sector off the east of the map is reported", "name: X\nsam: sector zzzzzzzzzzzz1\n", "isn't a sector");
		checkError("Arriving after more than an hour is reported", "name: X\nsam: course 0, 2 miles, after 61\n", "from 0 to 60 minutes");
		bool everyFive = true;
		for (int minute = 5; minute <= 60; minute += 5)
			everyFive &= Array.IndexOf(StrikeEditorPresets.Arrivals, (float)minute) >= 0;
		check("The editor offers arrivals every 5 minutes up to an hour", everyFive);
		checkError("A sector and a course together are reported", "name: X\nsam: sector c12, course 10\n", "not both");
		check("A spread group goes round the sector's middle", StrikeMissionSpec.positions(StrikeMissionSpec.parse("name: S\nsam: sector a1, count 4, spread 2\n").placements[0])[0][1] == 7f);

		// Refueler and carrier landing settings (forum request, Dec 2026).
		StrikeMissionSpec served = StrikeMissionSpec.parse("name: R\nrefuels: 3\ncarrier landing: yes\ncarrier: course 0, 5 miles\nsam: course 10, 20 miles\n");
		check("Refuels are read", served.refuels == 3);
		check("Carrier landing is read", served.carrierLanding && served.canBeServiced);
		StrikeMissionSpec servedAgain = StrikeMissionSpec.parse(served.toText());
		check("Refuels and carrier landing are written and read back", servedAgain.refuels == 3 && servedAgain.carrierLanding && servedAgain.toText() == served.toText());
		StrikeMissionSpec plain = StrikeMissionSpec.parse("name: P\nsam: course 10, 20 miles\n");
		check("Missions without the settings have neither", plain.refuels == 0 && !plain.carrierLanding && !plain.canBeServiced);
		check("Missions without the settings don't write them", !plain.toText().Contains("refuels") && !plain.toText().Contains("carrier landing"));
		checkError("Carrier landing without a carrier is reported", "name: X\ncarrier landing: yes\nsam: course 0, 2 miles\n", "needs a carrier");
		checkError("Too many refuels are reported", "name: X\nrefuels: 8\nsam: course 0, 2 miles\n", "refuels must be from 0 to 7");

		StrikeOrders.OrderStep st = StrikeOrders.orderStep(StrikeOrders.AircraftOrder.patrol, 0f, 0f, 0f, 0f, 5f, 0, false, 0f, 30f);
		check("A patrol with the player far away heads for its first corner", !st.pursue && st.toX == 5f && st.toY == 0f);
		st = StrikeOrders.orderStep(StrikeOrders.AircraftOrder.patrol, 5f, 0.5f, 0f, 0f, 5f, 0, false, 0f, 30f);
		check("Reaching a corner turns it to the next", st.leg == 1 && st.toX == 5f && st.toY == 5f);
		st = StrikeOrders.orderStep(StrikeOrders.AircraftOrder.patrol, 0f, 0f, 0f, 0f, 5f, 0, false, 0f, 8f);
		check("A patrol attacks a player within 10 miles", st.pursue && st.engaged);
		st = StrikeOrders.orderStep(StrikeOrders.AircraftOrder.patrol, 0f, 0f, 0f, 0f, 5f, 0, true, 0f, 13f);
		check("It keeps attacking out to 15 miles", st.pursue && st.engaged);
		st = StrikeOrders.orderStep(StrikeOrders.AircraftOrder.patrol, 0f, 0f, 0f, 0f, 5f, 0, true, 0f, 16f);
		check("Then goes back to its patrol", !st.pursue && !st.engaged);
		st = StrikeOrders.orderStep(StrikeOrders.AircraftOrder.flee, 0f, 0f, 0f, 0f, 0f, 0, false, 0f, 5f);
		check("A fleeing aircraft runs straight away from a close player", st.fleeing && !st.pursue && st.toY < 0f && Math.Abs(st.toX) < 0.01f);
		st = StrikeOrders.orderStep(StrikeOrders.AircraftOrder.flee, 0f, 0f, 0f, 0f, 0f, 0, false, 0f, 30f);
		check("With the player far away it circles near home", !st.fleeing && !st.pursue && st.toX == StrikeOrders.FleeHomeSquareMiles);
		st = StrikeOrders.orderStep(StrikeOrders.AircraftOrder.pursue, 0f, 0f, 0f, 0f, 0f, 0, false, 0f, 30f);
		check("Pursue always chases", st.pursue);
		checkError("Defend without a carrier is reported", "name: X\ngoal: defend\nsam: course 0, 2 miles\n", "needs a carrier");
		checkError("Attackers without a carrier are reported", "name: X\ntank: course 0, 2 miles, attacks\n", "need a carrier");
		checkError("Two carriers are reported", "name: X\ncarrier: course 0, 2 miles\ncarrier: course 5, 2 miles\nsam: course 0, 3 miles\n", "one carrier");
		checkError("A bad goal is reported", "name: X\ngoal: race\nsam: course 0, 2 miles\n", "destroy, defend or escort");
		checkError("A word that isn't a number is reported", "name: X\nsam: course north, 2 miles\n", "whole number");
		checkError("A line with no colon is reported", "name: X\nsam course 0\n", "Line 2");
		checkError("Bad night setting is reported", "name: X\nnight: maybe\nsam: course 0, 2 miles\n", "yes or no");

		// Where things are placed: course 0 is north (+y), 90 east (+x).
		StrikeMissionSpec.Placement north = new StrikeMissionSpec.Placement { course = 0, miles = 20 };
		float[] n = StrikeMissionSpec.positions(north)[0];
		check("Course 0, 20 miles is 20 miles north", Math.Abs(n[0]) < 0.001f && Math.Abs(n[1] - 20f) < 0.001f);
		float[] e = StrikeMissionSpec.positions(new StrikeMissionSpec.Placement { course = 90, miles = 10 })[0];
		check("Course 90, 10 miles is 10 miles east", Math.Abs(e[0] - 10f) < 0.001f && Math.Abs(e[1]) < 0.001f);
		List<float[]> ring = StrikeMissionSpec.positions(new StrikeMissionSpec.Placement { course = 0, miles = 20, count = 4, spread = 2 });
		bool onRing = ring.Count == 4;
		foreach (float[] p in ring)
			onRing &= Math.Abs(Math.Sqrt(p[0] * p[0] + (p[1] - 20) * (p[1] - 20)) - 2) < 0.001;
		check("A group of 4 spread 2 miles sits on a 2 mile circle", onRing);
		check("Group members don't sit on top of each other", Math.Abs(ring[0][1] - ring[2][1]) > 3.9f);
		check("A group with no spread shares one point", StrikeMissionSpec.positions(new StrikeMissionSpec.Placement { course = 0, miles = 5, count = 3 }).Count == 3);

		// File names for the editor.
		check("A file name is made from the mission's name", StrikeMissionSpec.fileNameFor("Night Strike #2!") == "night-strike-2.tdvm");
		check("An empty name still gets a file name", StrikeMissionSpec.fileNameFor("  ") == "mission.tdvm");

		// When a mission ends.
		StrikeMissionSpec destroy = StrikeMissionSpec.parse("name: D\ntime limit: 10\nsam: course 0, 2 miles\n");
		StrikeMissionSpec defend = StrikeMissionSpec.parse("name: F\ngoal: defend\ntime limit: 10\ncarrier: course 0, 5 miles\nbattleship: course 10, 10 miles, attacks\n");
		StrikeMissionSpec noLimit = StrikeMissionSpec.parse(Basic);
		check("Destroy: going on", StrikeRules.decide(destroy, false, false, 3, false, 2) == Outcome.none);
		check("Destroy: every enemy down is a win", StrikeRules.decide(destroy, false, false, 0, false, 2) == Outcome.won);
		check("Destroy: time running out is a loss", StrikeRules.decide(destroy, false, false, 1, false, 10) == Outcome.outOfTime);
		check("Destroy: no time limit never runs out", StrikeRules.decide(noLimit, false, false, 1, false, 500) == Outcome.none);
		check("The player going down is a loss", StrikeRules.decide(destroy, true, false, 0, false, 1) == Outcome.playerDown);
		check("Landing before finishing ends it", StrikeRules.decide(destroy, false, true, 2, false, 1) == Outcome.landedEarly);
		check("Defend: the carrier sunk is a loss", StrikeRules.decide(defend, false, false, 1, true, 1) == Outcome.carrierReached);
		check("Defend: the carrier afloat is fine", StrikeRules.decide(defend, false, false, 1, false, 1) == Outcome.none);
		check("Defend: holding out until the time limit is a win", StrikeRules.decide(defend, false, false, 1, false, 10) == Outcome.won);
		check("Defend: destroying every enemy is a win", StrikeRules.decide(defend, false, false, 0, false, 1) == Outcome.won);
		check("A sunk carrier doesn't lose a destroy mission", StrikeRules.decide(destroy, false, false, 1, true, 1) == Outcome.none);
		check("A battleship sinks the carrier in a few minutes", 5000f / StrikeRules.carrierDamagePerSecond(Kind.battleship) > 120f && 5000f / StrikeRules.carrierDamagePerSecond(Kind.battleship) < 300f);
		check("Only attackers that can fire do damage", StrikeRules.carrierDamagePerSecond(Kind.sam) == 0f);

		// What the game says.
		String brief = StrikeRules.briefing(m, "Tab then O", "H");
		check("The briefing names the mission and the status key", brief.StartsWith("Strike mission: Coastal sweep.") && brief.Contains("Tab then O") && brief.Contains("Press H"));
		check("A night briefing says the radar is short", brief.Contains("8 miles"));
		check("Destroy goal text", StrikeRules.goalText(noLimit) == "Destroy all 1 enemy." || StrikeRules.goalText(noLimit) == "Destroy all 1 enemy");
		check("Timed destroy goal text", StrikeRules.goalText(destroy) == "Destroy all 1 enemy within 10 minutes.");
		check("Defend goal text names the distance", StrikeRules.goalText(defend).Contains("within 3 miles") && StrikeRules.goalText(defend).Contains("sink") && StrikeRules.goalText(defend).Contains("Hold out for 10 minutes"));
		check("Defend status gives the carrier's health", StrikeRules.status(defend, new Dictionary<Kind, int> { { Kind.tank, 1 } }, 0, 1, 4.25f, 62).Contains("Carrier health 62 percent"));
		Dictionary<Kind, int> left = new Dictionary<Kind, int> { { Kind.sam, 3 }, { Kind.tank, 1 } };
		String status = StrikeRules.status(destroy, left, 2, 4.5, 999);
		check("Status lists what's left, waves and time" + " (" + status + ")", status.StartsWith("3 SAM batteries and 1 tank left.")
			&& status.Contains("2 more enemies are on the way") && status.EndsWith("5 minutes 30 seconds left."));
		check("Status with nothing left", StrikeRules.status(noLimit, new Dictionary<Kind, int>(), 0, 1, 999).StartsWith("No enemies left"));
		check("Defend status says how close the nearest attacker is", StrikeRules.status(defend, left, 0, 1, 4.25f).Contains("4.3 miles from the carrier")
			|| StrikeRules.status(defend, left, 0, 1, 4.25f).Contains("4.2 miles from the carrier"));
		check("Destroyed text", StrikeRules.destroyedText(Kind.sam, 3) == "SAM battery destroyed. 3 enemies left.");
		check("Destroyed text for the last one", StrikeRules.destroyedText(Kind.tank, 0) == "Tank destroyed.");
		check("Win summary", StrikeRules.summary(destroy, Outcome.won, 4, TimeSpan.FromSeconds(125)).StartsWith("Mission complete! You destroyed 4 enemies in 2 minutes 5 seconds."));
		StrikeMissionSpec withText = StrikeMissionSpec.parse("name: T\nsuccess: Well done\nfailure: Too bad.\nsam: course 0, 2 miles\n");
		check("Success text is said", StrikeRules.summary(withText, Outcome.won, 1, TimeSpan.FromSeconds(5)).StartsWith("Mission complete! Well done. You destroyed 1 enemy"));
		check("Failure text is said", StrikeRules.summary(withText, Outcome.outOfTime, 0, TimeSpan.FromSeconds(5)).StartsWith("Mission failed: time ran out. Too bad. You destroyed 0 enemies"));
		check("Carrier loss summary", StrikeRules.summary(defend, Outcome.carrierReached, 1, TimeSpan.Zero).StartsWith("Mission failed: the carrier was sunk."));
		check("Wave text", StrikeRules.waveText(m.placements[4]) == "Radar contact: 2 fighters inbound, course 20 from the runway, 25 miles.");

		// The editor's descriptions and checks.
		StrikeMissionSpec.Placement g = new StrikeMissionSpec.Placement { kind = Kind.sam, count = 4, course = 10, miles = 18, spread = 1.5f };
		check("A group is described", StrikeEditorPresets.describe(g) == "4 SAM batteries, course 10, 18 miles, spread 1.5 miles");
		check("Patrol, attack and arrival are described", StrikeEditorPresets.describe(new StrikeMissionSpec.Placement { kind = Kind.tank, count = 1, course = 0, miles = 1, patrol = 2, after = 1 })
			== "1 tank, course 0, 1 mile, patrolling 2 miles, arriving after 1 minute");
		StrikeMissionSpec ed = new StrikeMissionSpec { name = "Mine" };
		check("An empty mission can't be saved, and says why", StrikeEditorPresets.problem(ed) != null && StrikeEditorPresets.problem(ed).Contains("no enemies"));
		ed.placements.Add(g);
		check("With enemies it can", StrikeEditorPresets.problem(ed) == null);
		ed.goal = StrikeMissionSpec.Goal.defend;
		check("Defend without a carrier can't", StrikeEditorPresets.problem(ed) != null);
		ed.placements.Add(new StrikeMissionSpec.Placement { kind = Kind.carrier, course = 45, miles = 12 });
		ed.placements.Add(new StrikeMissionSpec.Placement { kind = Kind.battleship, count = 2, course = 60, miles = 20, attacks = true, after = 2 });
		check("Defend with a carrier can", StrikeEditorPresets.problem(ed) == null);
		String auto = StrikeEditorPresets.autoBriefing(ed);
		check("The game writes a briefing from the objects (" + auto + ")", auto.Contains("4 SAM batteries 18 miles out on course 10")
			&& auto.Contains("Expect more: 2 battleships 20 miles out on course 60 after 2 minutes") && auto.Contains("carrier is at anchor 12 miles out on course 45"));
		check("A mission with no briefing uses it", StrikeRules.briefing(ed, null, null).Contains("Enemy forces"));
		String sum = StrikeEditorPresets.summary(ed);
		check("The whole mission is read out", sum.StartsWith("Mine, easy. Goal: defend the carrier. Time limit: none.") && sum.Contains("7 objects:"));
		bool allPresetsSave = true;
		foreach (StrikeMissionSpec.Kind k in StrikeEditorPresets.HostileKinds.Concat(StrikeEditorPresets.AlliedKinds))
			foreach (int c in StrikeEditorPresets.Counts)
				foreach (KeyValuePair<String, int> d in StrikeEditorPresets.Directions)
					foreach (float dist in StrikeEditorPresets.Distances)
					{
						if (((k == Kind.carrier || k == Kind.enemycarrier) && c > 1) || ((k == Kind.ally || k == Kind.allychopper) && c > StrikeMissionSpec.MaxAllies))
							continue;
						StrikeMissionSpec t = new StrikeMissionSpec { name = "T" };
						t.placements.Add(new StrikeMissionSpec.Placement { kind = Kind.sam, course = 0, miles = 5 });
						StrikeMissionSpec.Placement added = new StrikeMissionSpec.Placement { kind = k, count = c, course = d.Value, miles = dist, spread = 5 };
						if (k == Kind.allytruck) // the editor asks for these
							added.setDestination("h12");
						else if (k == Kind.bomber)
							added.patrol = 5;
						t.placements.Add(added);
						allPresetsSave &= StrikeEditorPresets.problem(t) == null;
					}
		check("Every choice the editor offers makes a mission that saves and loads", allPresetsSave);

		// Every mission that comes with the game reads, and is sensible.
		Assembly a = typeof(Program).Assembly;
		int count = 0;
		foreach (String res in a.GetManifestResourceNames())
		{
			if (!res.StartsWith("missions/"))
				continue;
			count++;
			String text;
			using (StreamReader r = new StreamReader(a.GetManifestResourceStream(res)))
				text = r.ReadToEnd();
			try
			{
				StrikeMissionSpec b = StrikeMissionSpec.parse(text);
				bool sensible = b.briefing.Length > 0;
				foreach (StrikeMissionSpec.Placement p in b.placements)
					foreach (float[] pos in StrikeMissionSpec.positions(p))
						sensible &= pos[0] >= 0f && pos[1] >= 0f && Math.Sqrt(pos[0] * pos[0] + pos[1] * pos[1]) <= 60; // on the map, in fuel range
				foreach (StrikeArea area in new[] { b.goalArea, b.gameOverArea })
					sensible &= area == null || Math.Sqrt(area.x * area.x + area.y * area.y) <= 60;
				check("Built-in mission " + res + " reads and is on the map", sensible);
				// Co-op flies without allies, so there the briefing may not promise any, and pilots need another chance.
				if (b.hasAllies)
					check("Built-in mission " + res + " can be flown in co-op", !b.briefing.Contains("allies") && !b.briefing.Contains("allied") && b.respawns != 0
						&& StrikeMissionSpec.parse(b.toText(withAllies: false)).enemyCount == b.enemyCount);
			}
			catch (FormatException ex)
			{
				check("Built-in mission " + res + " reads (" + ex.Message + ")", false);
			}
		}
		check("20 missions come with the game", count == 20);

		CoopReferee();

		Console.WriteLine(failures == 0 ? "All strike mission tests passed." : failures + " failed.");
		return failures == 0 ? 0 : 1;
	}
}
