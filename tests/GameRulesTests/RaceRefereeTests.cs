using System;
using System.Collections.Generic;
using System.Linq;
using TDV;
using TDVServer;

/// <summary>
/// Checks the online race referee (TDV/TDVServer/RaceReferee.cs): turns caught between updates, hairpins, laps,
/// the speed budget against "teleporting", and when a race is over.
/// </summary>
static class RaceRefereeTests
{
	public static void run(Action<String, bool, bool> check)
	{
		DateTime t0 = new DateTime(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc);
		// A hairpin: 1 mile north, right 90, right 90 (no straight between), 1 mile south. Two laps.
		TrackFile hairpin = TrackFile.parse("name H\nlaps 2\nstraight 1\nright 90\nright 90\nstraight 1\n");
		RaceReferee r = new RaceReferee(hairpin.toSegments(), 2);
		r.addRacer("a", "Ann", true, Jets.A10);
		r.addRacer("b", "Bot 1", false);
		r.begin(t0);
		List<RaceReferee.RaceEvent> events = new List<RaceReferee.RaceEvent>();
		DateTime now = t0;
		void fly(float x2, float y2, int heading, double seconds)
		{
			now = now.AddSeconds(seconds);
			events.AddRange(r.update("a", x2, y2, heading, false, now));
		}
		fly(0, 0, 0, 0.1);
		fly(0, 0.5f, 0, 2);
		fly(0, 1.0f, 0, 2);
		// Turned from 70 to 110 between updates: passes 90, so the first turn counts, but not the second (to 180).
		fly(0.03f, 1.0f, 70, 0.5);
		fly(0.05f, 1.0f, 110, 0.5);
		RaceReferee.Racer ann = null;
		foreach (RaceReferee.Racer x in r.all)
			if (x.id == "a")
				ann = x;
		check("A turn passed between two updates counts", true, ann.segment == 1 && ann.inTurn);
		fly(0.1f, 1.0f, 178, 1);
		check("The second turn of a hairpin needs its own heading", true, ann.segment == 2 && !ann.inTurn);
		fly(0.1f, 0.5f, 180, 2);
		fly(0.1f, 0.0f, 180, 2);
		check("End of the first lap", true, events.Count == 1 && events[0].kind == RaceReferee.EventKind.lap && events[0].number == 2);
		check("Not finished after one of two laps", false, ann.finished);

		// Second lap, but the game "teleports" 50 miles at once: only what a jet could fly counts.
		fly(0.1f, 50f, 0, 0.5);
		check("A jump only counts as far as a jet could fly since the start", true,
			ann.counted <= RaceReferee.MaxRaceMph * (now - t0).TotalHours + 0.001 && ann.miles < 5f);
		check("The race isn't over while a human is still racing", false, r.over(now));
		r.leave("a");
		check("Over once every human has finished or left", true, r.over(now));
		List<string> results = r.results();
		check("Results say who didn't finish", true, results.Count == 2 && results[0].StartsWith("Ann in the A-10 did not finish (left")
			&& results[1].StartsWith("Bot 1 did not finish"));

		// Grace after the first human finishes.
		RaceReferee g = new RaceReferee(TrackFile.parse("name G\nstraight 1\n").toSegments(), 1);
		g.addRacer("a", "Ann", true, Jets.Gripen);
		g.addRacer("c", "Cal", true, Jets.F15);
		g.begin(t0);
		g.update("a", 0, 0, 0, false, t0.AddSeconds(1));
		List<RaceReferee.RaceEvent> fin = g.update("a", 0, 1f, 0, false, t0.AddSeconds(4));
		check("A one-straight track finishes after its mile", true, fin.Count == 1 && fin[0].kind == RaceReferee.EventKind.finished && fin[0].number == 1);
		check("The time is the server's own", true, fin[0].time == TimeSpan.FromSeconds(4));
		check("Results say each racer's jet (" + g.results()[0] + ")", true, g.results()[0].StartsWith("First, Ann, Gripen, 4"));
		check("Short jet names", true, String.Join(" ", Jets.All.Select(j => j.ShortName)) == "F-16 F-15 Su-27 A-10 F-22 Gripen X-29");
		check("A name with no known jet stays as it is", true, Jets.withJet("Ann", null) == "Ann" && Jets.inJet("Ann", null) == "Ann");
		check("The others get at least the minimum grace", false, g.over(t0.AddSeconds(4 + 60)));
		check("After the grace the race is over", true, g.over(t0.AddSeconds(4 + 91)));
		check("Places and valor", true, RaceReferee.placeName(1) == "First" && RaceReferee.timeText(TimeSpan.FromSeconds(75.2)) == "1 minute 15.2 seconds");
	}
}
