// Allies in co-op strikes: what the games tell each other about the squad, and whose game flies it (Dec 2026).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using TDV;
using TDVServer;
using Command = TDV.SquadLink.Command;
using Flag = TDV.SquadLink.State.Flag;
using News = TDV.SquadLink.News;

static partial class Program
{
	static readonly DateTime CrewStart = new DateTime(2026, 12, 30, 12, 0, 0, DateTimeKind.Utc);

	static StrikeCrew Crew(params string[] tags)
	{
		StrikeCrew c = new StrikeCrew();
		foreach (string t in tags)
			c.add(t.TrimEnd('*'), t.EndsWith("*")); // a star is a phone
		return c;
	}

	// Asks everyone for answers every 2 seconds and lets each answer after its own time. A negative time is no answer.
	static DateTime Answers(StrikeCrew c, DateTime from, int rounds, params (string tag, double ms)[] games)
	{
		for (int i = 0; i < rounds; i++)
		{
			from = from.AddSeconds(StrikeCrew.PingSeconds);
			c.pingDue(from, out int n);
			foreach (var g in games)
				if (g.ms >= 0)
					c.answered(g.tag, n, from.AddMilliseconds(g.ms));
		}
		return from.AddSeconds(1);
	}

	static void SharedSquad()
	{
		// Messages
		SquadLink.Order o = new SquadLink.Order { command = Command.patrol, allies = { 1, 3, 8 }, x = 12.5f, y = -3.25f, radius = 10f };
		CultureInfo before = Thread.CurrentThread.CurrentCulture;
		Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE"); // where a comma is the decimal point
		SquadLink.Order read = SquadLink.Order.parse(o.ToString());
		check("An order is read as it was sent", read != null && read.command == Command.patrol && String.Join(" ", read.allies) == "1 3 8"
			&& read.x == 12.5f && read.y == -3.25f && read.radius == 10f && read.victim == -1 && read.on == 0);
		SquadLink.State s = new SquadLink.State
		{
			ally = 2,
			flags = Flag.onGround | Flag.onCarrier | Flag.servicing,
			errand = 1,
			order = SquadOrders.Order.kill,
			orderBeforeKill = SquadOrders.Order.formUp,
			follows = 1,
			victim = 4,
			attacking = 7,
			x = 1.5f,
			y = 2.5f,
			radius = 15f,
			missiles = 6,
			guns = 120
		};
		List<SquadLink.State> all = SquadLink.parseStates(SquadLink.statesText(new List<SquadLink.State> { s, new SquadLink.State { ally = 3 } }));
		Thread.CurrentThread.CurrentCulture = before;
		check("The squad's states are read as they were sent", all.Count == 2 && all[0].ToString() == s.ToString() && all[0].has(Flag.onCarrier) && !all[0].has(Flag.idle) && all[1].ally == 3 && all[1].victim == -1);
		bool refused = true;
		foreach (string bad in new[] { null, "", "1", "99;1;0;0;0;0;0", "0;;0;0;0;0;0", "0;0;0;0;0;0;0", "0;1,1;0;0;0;0;0", "0;1;0;0;NaN;0;0", "0;1;0;0;0;0;0;0", "x;1;0;0;0;0;0" })
			refused &= SquadLink.Order.parse(bad) == null;
		check("Orders that make no sense are refused", refused);
		check("and so are states", SquadLink.parseStates("1,2,3;;0,0,0,0,0,0,0,0,0,0,0,0,0;" + s + ";1,0,9,0,0,0,0,0,0,0,0,0,0").Count == 1 && SquadLink.parseStates(null).Count == 0);
		SquadLink.State less = SquadLink.State.parse(s.ToString());
		less.missiles--;
		check("Firing a missile isn't a change to tell at once", less.gist == s.gist);
		check("Each pilot hears whom an ally stays with", SquadLink.newsText(News.outOfAmmunition, "Allied Fighter 1", null, true).Contains("stays with you and out of fights until you send it to rearm.")
			&& SquadLink.newsText(News.outOfAmmunition, "Allied Fighter 1", "Ann", true).Contains("stays with Ann and out of fights until it's sent to rearm.")
			&& SquadLink.newsText(News.cantLandFollows, "Allied Fighter 1", "Ann", false).EndsWith("It's following Ann."));

		// Who leads
		StrikeCrew c = Crew("host", "b", "c");
		check("The host starts with both jobs", c.flyer == "host" && c.leader == "host" && c.second == null);
		check("Only the leader chooses who is second", !c.chooseSecond("b", "c") && c.second == null && c.chooseSecond("host", "c") && c.second == "c" && !c.chooseSecond("host", "host") && !c.chooseSecond("host", "nobody"));
		c.remove("host", CrewStart);
		check("The second in command takes over", c.leader == "c" && c.second == null);
		c.add("host", false);
		check("A returning host doesn't take the job back", c.leader == "c" && c.flyer != "host");
		c = Crew("host");
		c.setCanCommand("host", false);
		c.add("late", false);
		check("A pilot who joins partway leads if everyone else is down for good", c.leader == "late" && c.flyer == "host");
		c = Crew("host", "b", "c");
		c.remove("host", CrewStart);
		check("Without a second, whoever joined first after the host leads", c.leader == "b" && c.flyer == "b");
		c = Crew("host", "b", "c");
		c.chooseSecond("host", "b");
		c.setCanCommand("b", false);
		c.remove("host", CrewStart);
		check("A second who is down for good is passed over", c.leader == "c");
		c = Crew("host", "b");
		c.setCanCommand("host", false);
		check("A leader who is down for good hands over the orders, not the flying", c.leader == "b" && c.flyer == "host");
		c.setCanCommand("b", false);
		check("With nobody able to lead it stays as it is", c.leader == "b");
		c.remove("b", CrewStart);
		c.remove("host", CrewStart);
		check("Nobody left, nobody chosen", c.flyer == null && c.leader == null);

		// Whose game flies them
		c = Crew("host", "slow", "phone*", "steady", "alike");
		DateTime now = Answers(c, CrewStart, 5, ("host", 40), ("slow", 400), ("phone", 20), ("steady", 60), ("alike", 45));
		c.remove("host", now);
		check("The steadiest takes over; a phone isn't chosen, and close together the first to join is", c.flyer == "steady");
		check("while the orders go to whoever joined first", c.leader == "slow");
		c = Crew("host", "phone*");
		c.remove("host", CrewStart);
		check("A phone flies them if there is nobody else", c.flyer == "phone");
		c = Crew("host", "b", "c");
		now = Answers(c, CrewStart, 3, ("host", 40), ("b", 40), ("c", 40));
		check("A game that keeps up isn't replaced or warned", !c.handOverIfStuck(now) && !c.warnFlyer(now));
		now = Answers(c, now, 2, ("host", -1), ("b", 40), ("c", 40));
		check("One that stops answering is warned, once", !c.warnFlyer(now) && c.warnFlyer(now.AddSeconds(1)) && !c.warnFlyer(now.AddSeconds(3)) && !c.handOverIfStuck(now));
		now = Answers(c, now, 3, ("host", -1), ("b", 40), ("c", 40));
		check("and then somebody else flies them, but the host still leads", c.handOverIfStuck(now) && c.flyer == "b" && c.leader == "host" && !c.handOverIfStuck(now));
		c = Crew("host", "b");
		now = Answers(c, CrewStart, 6, ("host", -1), ("b", -1));
		check("If nobody answers it stays with the flyer", !c.handOverIfStuck(now) && c.flyer == "host");
		c = Crew("host", "b");
		now = Answers(c, CrewStart, 5, ("host", 1800), ("b", 40));
		check("A slow upload is warned about", c.warnFlyer(now) && c.flyer == "host");
		c = Crew("host");
		now = Answers(c, CrewStart, 5, ("host", 1800));
		check("but not to a pilot flying alone", !c.warnFlyer(now) && !c.handOverIfStuck(now));

		// The score
		StrikeReferee r = new StrikeReferee(StrikeMissionSpec.parse("name: T\nsam: course 0, 5 miles, count 3\n"));
		bool early = r.destroyUncredited(0, true);
		r.begin(CrewStart);
		check("Allies' kills count for the mission, once", !early && r.destroyUncredited(0, true) && !r.destroyUncredited(0, true) && !r.destroyUncredited(9, true)
			&& r.destroyUncredited(1, false) && r.destroyedByAllies == 1 && r.destroyedIndices().Count == 2);
	}
}
