// Flies a whole strike mission with a stand-in pilot, to see how hard it is. Not part of the usual checks, because a
// mission takes a while; run it by hand:
//   dotnet run -c Release -- mission 8-scramble realistic good
// The mission is one of the game's own (or a file's full path), then classic or realistic, then what the pilot does:
//   circles   weaves over the place where they took off and never fires
//   new, good fly like an allied fighter in the F-16, go for every enemy, and rearm when the mission allows it. The
//             computer's own pilot is far worse than a person, so what they hit and how many shots they avoid is set by
//             the numbers in Pilots, which are guesses at a person: check them against missions people know.
// They go for must kill targets first, leave don't kill ones alone, fly round a game over area that's for pilots, and head for
// the goal area at the end.
// A last word "easy" or "hard" sets the enemy skill, and "alone" leaves the allies out, as a co-op strike does.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using TDV;

static partial class Program
{
	/// <summary>The most minutes a test flight may take.</summary>
	const int LongestFlight = 40;

	/// <summary>Seconds within 6 miles of an enemy fighter to bring it down, the share of the damage they
	/// avoid, and the share of cruise missiles, which are slow and announced, so a person can shoot them down or outrun them.</summary>
	static readonly Dictionary<string, (float secondsToKill, float avoids, float avoidsCruise)> Pilots = new Dictionary<string, (float, float, float)> {
		{ "new", (100f, 0.4f, 0.6f) }, { "good", (45f, 0.75f, 0.9f) }
	};
	/// <summary>The damage a pilot does with everything the F-16 carries: about 8 fighters' worth.</summary>
	const float FullLoad = 20000f;

	/// <summary>
	/// The stand-in's jet can't be shot down itself: what hits it is counted here, less what a person would have avoided.
	/// </summary>
	const int Untouched = 10000000;
	/// <summary>A hit worth more than this is a cruise missile, which brings down any jet: it's avoided or it isn't.</summary>
	const int OneHitKill = 50000;
	/// <summary>
	/// A hit worth at least this is a realistic chopper's missile. The game announces it, it flies for 5 seconds or more, and 300 feet
	/// up or down is enough to dodge it, so a person avoids more of them: the share between the two others.
	/// </summary>
	const int BigHit = 700;

	static void FlyWholeMission(string which, bool realistic, string pilotKind, string[] rest)
	{
		StrikeMissionSpec m = File.Exists(which) ? StrikeMissionSpec.parse(File.ReadAllText(which)) : StrikeMission.builtIn().Single(b => b.source.StartsWith(which));
		if (rest.Contains("alone"))
			m.placements.RemoveAll(p => p.isAlly || p.isAlliedGround);
		Options.enemySkill = rest.Contains("easy") ? StrikeMissionSpec.Skill.easy : rest.Contains("hard") ? StrikeMissionSpec.Skill.hard : null;
		Options.realisticFlight = realistic;
		Options.strikeMission = true;
		StartStrike("sam: course 0, 100 miles\n"); // makes the missing sounds, and a game to start from
		StrikeMission.current = m;
		NewGame();
		AddPlayer();
		BindingFlags hidden = BindingFlags.Static | BindingFlags.NonPublic;
		void hiddenCall(string name, params object[] a) => WithSounds(() => typeof(StrikeMission).GetMethod(name, hidden).Invoke(null, a));
		Holder h = Interaction.holderAt(0);
		// The first two times make the sounds that are missing, so that no object is put in twice.
		for (int i = 0; i < 3; i++)
		{
			NewGame();
			AddPlayer();
			h = Interaction.holderAt(0);
			h.add(Mission.player);
			hiddenCall("reset");
			if (i == 0)
				foreach (StrikeMissionSpec.Placement p in m.placements.OrderByDescending(p => p.kind == StrikeMissionSpec.Kind.carrier))
					hiddenCall("place", h, p);
			else
				hiddenCall("placeAll", h);
		}
		bool fights = Pilots.TryGetValue(pilotKind, out var person);
		Random dice = new Random();
		float load = FullLoad, owed = 0f, hurt = 0f;
		bool holds = m.allyCount > 0 && m.placements.TrueForAll(p => !p.isAlly || p.seeks == StrikeMissionSpec.AllyGoal.patrol);
		int refuels = m.refuels, calls = 0;
		Aircraft pilot = null;
		int health = 2000;
		if (fights)
		{
			// An ally as the pilot: it takes off, fights and lands the way the squad does, but with the player's health.
			h.remove(Mission.player);
			WithSounds(() => pilot = (Aircraft)typeof(StrikeMission).GetMethod("createAlly", hidden).Invoke(null, new object[] { new StrikeMissionSpec.Placement { kind = StrikeMissionSpec.Kind.ally, landed = StrikeMissionSpec.AllyStart.runway }, 0f, 0f }));
			h.add(pilot);
			pilot.maxDamagePoints = health; // realistic choppers' missiles take off a share of it
			pilot.damage = Untouched;
			Mission.player = pilot;
		}
		else
		{
			Mission.player.damage = health;
			Mission.player.z = 12000f;
		}
		int squad = StrikeMission.livingAllies().Count, worst = 0, crowded = 0, course = 0, ticks = 0, rearms = 0;
		double downAt = -1;
		StrikeRules.Outcome Outcome() => (StrikeRules.Outcome)GetStatic(typeof(StrikeMission), "outcome");
		string error;
		Dictionary<string, int> killers = new Dictionary<string, int>();
		HashSet<Projector> gone = new HashSet<Projector>(ReferenceEqualityComparer.Instance);
		HashSet<Projector> known = new HashSet<Projector>(ReferenceEqualityComparer.Instance);
		bool ran = Finishes(() =>
		{
			for (int t = 0; t < LongestFlight * 600 && Outcome() == StrikeRules.Outcome.none; t++)
			{
				ticks = t;
				// The mission's clock, at the speed of this flight.
				SetStatic(typeof(StrikeMission), "startedAtMs", Environment.TickCount64 - t * 100L);
				SetStatic(typeof(StrikeMission), "lastTickMs", 0L);
				SetStatic(typeof(StrikeMission), "lastCheckMs", t % 5 == 0 ? 0L : Environment.TickCount64);
				bool canRearm = StrikeMission.missionCarrier != null;
				if (t == 200)
				{ // 20 seconds in, the pilot takes off and tells the squad to
					pilot?.orderTakeOff(0);
					int place = 0;
					foreach (Aircraft a in StrikeMission.livingAllies().Where(a => a.awaitsTakeoff))
						a.orderTakeOff(++place);
				}
				if (t % 50 == 0 && canRearm)
					foreach (Aircraft a in StrikeMission.livingAllies())
						if (!a.isAllyOnGround && a.squadErrand == Aircraft.AllyErrand.none && a.weapon.ammunitionFor(WeaponTypes.missile) == 0)
						{
							a.orderRearm();
							rearms++;
						}
				if (pilot != null && pilot.damage > 0)
				{
					// One whose squad patrols or starts on the runway stays with it, and only fights what comes near.
					if (t == 401 && holds && StrikeMission.missionCarrier != null)
						pilot.orderPatrolAt(StrikeMission.missionCarrier.x, StrikeMission.missionCarrier.y, 5f);
					bool steered = t > 400 && t % 5 == 0 && !pilot.isAllyOnGround && pilot.squadErrand == Aircraft.AllyErrand.none && GoForObjectives(m, pilot, holds);
					if (!steered && !m.hasMarks && !m.hasAreas && !holds && !pilot.isAllyOnGround && pilot.squadOrder == SquadOrders.Order.patrol && t > 400)
						SetField(pilot, "allyOrder", SquadOrders.Order.seekAll);
					// Shots a person would have dodged.
					int hits = Untouched - pilot.damage;
					if (hits > OneHitKill)
						health -= dice.NextDouble() < person.avoidsCruise ? 0 : health;
					else if (hits > 0)
					{
						hurt += hits * (1f - (hits >= BigHit ? (person.avoids + person.avoidsCruise) / 2f : person.avoids));
						int whole = (int)hurt;
						hurt -= whole;
						health -= whole;
					}
					pilot.damage = Untouched;
					if (hits > 200)
						Show($"{t / 10} s: hit for {hits}, now {health}, at {pilot.z:0} ft, {pilot.speed:0} mph, cause {pilot.cause}");
					if (health <= 0)
					{
						downAt = t / 600.0;
						break;
					}
					bool wantsService = load <= 0f || health < 1000;
					if (pilot.isAllyOnCarrier)
					{
						load = FullLoad;
						health = 2000;
					}
					else if (wantsService && canRearm && m.carrierLanding)
					{
						if (pilot.squadErrand == Aircraft.AllyErrand.none)
						{
							pilot.orderRearm();
							rearms++;
						}
					}
					else if (wantsService && refuels > 0)
					{
						refuels--;
						calls++;
						load = FullLoad;
						health = 2000;
					}
					// What a person would have hit.
					MissionObjectBase near = pilot.isAllyOnGround || load <= 0f || pilot.squadErrand != Aircraft.AllyErrand.none ? null : HolderObjects().OfType<MissionObjectBase>()
						.Where(o => o.isAI && o.damage > 0 && !StrikeMission.isOurs(o) && !o.isAlliedGround && !(o is AircraftCarrier) && !(o is MidAirRefueler) && o.strikeMark != StrikeMissionSpec.Mark.dontKill && MilesBetween(o, pilot) <= 6f)
						.OrderBy(o => o.strikeMark == StrikeMissionSpec.Mark.mustKill ? 0 : 1).ThenBy(o => MilesBetween(o, pilot)).FirstOrDefault();
					if (near != null)
					{
						owed += 2500f / person.secondsToKill / 10f;
						int hit = (int)owed;
						owed -= hit;
						load -= hit;
						if (near.damage <= hit)
							near.indicateDestroyedBy(pilot);
						WithSounds(() => near.hit(hit, Interaction.Cause.destroyedByWeapon));
					}
				}
				else if (pilot == null && Mission.player.damage > 0)
				{
					if (t / 100 % 2 == 1)
						course = (course + 2) % 360;
					FlyPlayer(600f, course);
				}
				if (Mission.player.damage <= 0 && downAt < 0)
					downAt = t / 600.0;
				if (downAt >= 0)
					break;
				foreach (Projector o in HolderObjects())
					if ((pilot != null || !ReferenceEquals(o, Mission.player)) && !o.isProjectorStopped)
						try { WithSounds(o.move); } catch (NullReferenceException) when (Outcome() != StrikeRules.Outcome.none) { return; }
				foreach (object w in ((System.Collections.IEnumerable)GetField(Interaction.holderAt(1), "projectors")).Cast<object>().ToArray())
					WithSounds(((Weapons)w).use);
				StrikeMission.tick();
				foreach (Projector o in HolderObjects())
					known.Add(o);
				foreach (Projector o in known)
					if (o.damage <= 0 && !StrikeMission.isOurs(o) && gone.Add(o))
					{
						Projector by = o.destroyedBy;
						string who = by == null ? "nobody " + o.cause : ReferenceEquals(by, pilot) ? "pilot" : StrikeMission.isOurs(by) ? "squad" : ReferenceEquals(by, o) ? "itself" : "an enemy " + by.GetType().Name;
						killers[who] = killers.GetValueOrDefault(who) + 1;
					}
				int air = HolderObjects().OfType<Aircraft>().Count(a => !a.isAllied && a.damage > 0);
				worst = Math.Max(worst, air);
				if (air > 24)
					crowded++;
				if (t % 600 == 0 && t > 12000 && air > 0)
					foreach (Aircraft a in HolderObjects().OfType<Aircraft>().Where(a => !a.isAllied && a.damage > 0).Take(3))
						Show($"left: {Common.spokenNameOf(a)} at {a.x:0}, {a.y:0}, {a.z:0} ft, {a.speed:0} mph, health {a.damage}; the pilot at {Mission.player.x:0}, {Mission.player.y:0}");
				if (t % 600 == 0)
					Show($"{t / 600} min: pilot {(pilot == null ? Mission.player.damage : health)} at {Mission.player.x:0}, {Mission.player.y:0}{(pilot == null ? "" : ", " + pilot.squadOrder)} | {StrikeMission.statusText(null)} | {String.Join(" ", StrikeMission.livingAllies().Select(a => $"{a.damage}{(a.isAllyOnGround ? "g" : "")}/{a.weapon.ammunitionFor(WeaponTypes.missile)}"))}");
			}
		}, 900000, out error);
		if (!ran)
			Console.WriteLine("  stopped: " + error);
		string how = downAt >= 0 ? "pilot down" : Outcome() == StrikeRules.Outcome.none ? "not over" : Outcome().ToString();
		if (GetStatic(typeof(StrikeMission), "failReason") is string why)
			how += " (" + why + ")";
		int by(string who) => killers.Where(k => k.Key.StartsWith(who)).Sum(k => k.Value);
		int others = killers.Values.Sum() - by("pilot") - by("squad") - by("an enemy");
		Console.WriteLine($"{m.name}, {(realistic ? "realistic" : "classic")}, {pilotKind}{String.Concat(rest.Select(r => " " + r))}: {how} after {ticks / 600.0:0.0} min; of {m.enemyCount} enemies"
			+ $" pilot {by("pilot")}, squad {by("squad")}, each other {by("an enemy")}, otherwise {others};"
			+ $" allies left {StrikeMission.livingAllies().Count(a => !ReferenceEquals(a, pilot))} of {squad}; pilot health {(pilot == null ? Mission.player.damage : health)}; landed to rearm {rearms}, refueled {calls}; most enemy aircraft at once {worst}, over 24 for {crowded / 10} s"
			+ (StrikeMission.isCarrierSunk ? "; carrier sunk" : StrikeMission.missionCarrier != null ? $"; carrier {StrikeMission.missionCarrier.getHealthPercent()}%" : ""));
		Console.Out.Flush();
	}

	/// <summary>
	/// Sends the stand-in where a mission with marks or areas needs them: round a game over area for pilots, to the next target that has
	/// to be destroyed, or to the goal area. False if the mission has neither.
	/// </summary>
	static bool GoForObjectives(StrikeMissionSpec m, Aircraft pilot, bool holds)
	{
		if (!m.hasMarks && !m.hasAreas)
			return false;
		const float clear = 12f, near = 7f; // from the middle of the game over area, whose edge is 5 miles away
		bool done = (int)typeof(StrikeMission).GetMethod("leftToDestroy", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null) <= 0;
		MissionObjectBase target = done ? null : HolderObjects().OfType<MissionObjectBase>()
			.Where(o => o.isAI && o.damage > 0 && !StrikeMission.isOurs(o) && !o.isAlliedGround && !(o is AircraftCarrier) && !(o is MidAirRefueler)
				&& o.strikeMark == (m.hasMustKill ? StrikeMissionSpec.Mark.mustKill : StrikeMissionSpec.Mark.normal))
			.OrderBy(o => MilesBetween(o, pilot)).FirstOrDefault();
		if (target == null && !(done && m.goalArea != null))
		{
			if (!holds && pilot.squadOrder != SquadOrders.Order.seekAll && pilot.squadOrder != SquadOrders.Order.kill)
				SetField(pilot, "allyOrder", SquadOrders.Order.seekAll);
			return true;
		}
		float toX = target?.x ?? m.goalArea.x, toY = target?.y ?? m.goalArea.y;
		if (m.gameOverArea != null && m.gameOverArea.pilots && Crosses(m.gameOverArea, pilot.x, pilot.y, toX, toY, near))
		{
			StrikeArea a = m.gameOverArea;
			(float x, float y) best = new[] { (a.x - clear, a.y - clear), (a.x - clear, a.y + clear), (a.x + clear, a.y - clear), (a.x + clear, a.y + clear) }
				.Where(c => !Crosses(a, pilot.x, pilot.y, c.Item1, c.Item2, near) && Math.Sqrt(Math.Pow(c.Item1 - pilot.x, 2) + Math.Pow(c.Item2 - pilot.y, 2)) > 2)
				.OrderBy(c => Math.Sqrt(Math.Pow(c.Item1 - pilot.x, 2) + Math.Pow(c.Item2 - pilot.y, 2)) + Math.Sqrt(Math.Pow(c.Item1 - toX, 2) + Math.Pow(c.Item2 - toY, 2))
					+ (Crosses(a, c.Item1, c.Item2, toX, toY, near) ? 1000 : 0)) // the far corner only when the near one leads no further
				.FirstOrDefault((pilot.x < a.x ? a.x - clear : a.x + clear, pilot.y < a.y ? a.y - clear : a.y + clear)); // too close already: straight out
			pilot.orderPatrolAt(best.x, best.y, 0.5f);
		}
		else if (target == null)
			pilot.orderPatrolAt(toX, toY, 1f);
		else if (pilot.squadOrder != SquadOrders.Order.kill || (string)GetField(pilot, "allyVictim") != target.id)
			pilot.orderKill(target.id);
		return true;
	}

	/// <summary>True if the straight way from one place to another comes within this many miles, east-west and north-south, of the middle of an area.</summary>
	static bool Crosses(StrikeArea a, float x1, float y1, float x2, float y2, float within)
	{
		for (float part = 0f; part <= 1f; part += 0.02f)
			if (Math.Abs(x1 + (x2 - x1) * part - a.x) < within && Math.Abs(y1 + (y2 - y1) * part - a.y) < within)
				return true;
		return false;
	}
}
