// Allied SAM batteries, guard towers, tanks and battleships in strike missions (Dec 30 2026, forum request). They fight on
// their own, and enemy ground units fight them. Runs the real game's objects, as AlliedFighterTests does.
using System;
using System.Collections.Generic;
using System.Linq;
using TDV;

static partial class Program
{
	static void AlliedGround(bool realistic)
	{
		String how = realistic ? " (realistic flight)" : " (classic flight)";
		Console.WriteLine("Allied ground units and ships" + how);
		bool oldRealistic = Options.realisticFlight;
		Options.realisticFlight = realistic;
		Options.strikeMission = true;
		const string far = "sam: course 90, 200 miles\n";
		Func<int> alive = () => StrikeMission.livingGroundAllies().Count;
		Func<List<MissionObjectBase>> foesLeft = () => HolderObjects().OfType<MissionObjectBase>()
			.Where(o => o != Mission.player && !(o is AircraftCarrier) && !o.isAllied && StrikeMission.isMissionEnemy(o) && o.damage > 0 && o.x < 150f).ToList();
		try
		{
			// Names, sides, toughness and ammunition.
			StartStrike(far + "tank: course 0, 100 miles\nally sam: course 90, 1 mile\nally tower: course 90, 2 miles\nally tank: course 0, 5 miles, count 2, spread 1\nally battleship: course 45, 5 miles\n");
			List<MissionObjectBase> units = StrikeMission.livingGroundAllies();
			String names = String.Join("; ", units.Select(Common.spokenNameOf));
			Check("They are named and numbered" + how, names == "Allied SAM Battery 1; Allied Guard Tower 1; Allied Tank 1; Allied Tank 2; Allied Battleship 1", names);
			Check("The recorded voice can say them too" + how, RecordingWords.of(Common.recordedNameOf(units[3])) == "Allied Tank 2", RecordingWords.of(Common.recordedNameOf(units[3])));
			Check("They are on our side" + how, units.All(u => StrikeMission.isOurs(u) && !StrikeMission.isMissionEnemy(u)) && StrikeMission.isMissionEnemy(HolderObjects().OfType<Tank>().First(t => !t.isAllied)));
			Check("They never run out" + how, units.All(u => u.weapon.hasInfiniteAmmunition(u.weapon.weaponIndex)));
			Check("They take more than enemy ones, and a battleship most" + how, units.Take(4).All(u => u.damage == 300) && units[4].damage == 1000 && HolderObjects().OfType<Tank>().First(t => !t.isAllied).damage == 100);
			Check("Our shots pass by them, and enemies' don't" + how, units.All(u => StrikeMission.shotsPassBy(Mission.player, u) && StrikeMission.shotsPassBy(u, Mission.player) && !StrikeMission.shotsPassBy(HolderObjects().OfType<SAM>().First(s => !s.isAllied), u)));
			Check("They aren't in the squad" + how, !StrikeMission.hasAllies && StrikeMission.hasAlliedUnits && StrikeMission.livingAllies().Count == 0);
			String status = StrikeMission.statusText(null);
			Check("The status tells them apart from enemies" + how, status.Contains("1 SAM battery and 1 tank left") && status.Contains("1 allied SAM battery, 1 allied guard tower, 2 allied tanks and 1 allied battleship are fighting on."), status);
			float[] at = units.Select(u => u.x + u.y).ToArray();
			Fly("Waiting" + how, 30, null);
			Check("With nothing near they stay put" + how, units.Select(u => u.x + u.y).SequenceEqual(at));

			// Every kind against every kind of ground enemy in reach. Both sides fire; ours are tougher.
			foreach (string ours in new[] { "sam", "tower", "tank", "battleship" })
				foreach (string theirs in new[] { "sam", "tower", "radar", "tank", "battleship" })
				{
					bool won = false, hit = false;
					for (int round = 0; round < 3 && !(won && hit); round++)
					{
						StartStrike(far + theirs + ": course 30, 24 miles\nally " + ours + ": course 30, 20 miles, count 3, spread 0.2\n", true);
						List<MissionObjectBase> mine = StrikeMission.livingGroundAllies();
						won |= Fly("Ground fight" + how, 240, t => hit |= mine.Any(m => m.damage < m.maxDamagePoints), () => foesLeft().Count == 0);
					}
					Check("Allied " + ours + "s destroy a " + theirs + how, won);
				}
			// And the other way: many enemies on one of ours.
			foreach (string theirs in new[] { "sam", "tower", "radar", "tank", "battleship" })
			{
				StartStrike(far + theirs + ": course 30, 24 miles, count 8, spread 0.2\nally sam: course 30, 20 miles\n", true);
				bool lost = Fly("Outnumbered" + how, 240, null, () => alive() == 0);
				Check("Enemy " + theirs + "s destroy an allied SAM battery" + how, lost, alive() + " left");
				Check("without hitting each other" + how, (int)GetStatic(typeof(StrikeMission), "destroyed") == 0 && foesLeft().All(f => f.damage == 100), foesLeft().Count + " left");
			}

			// Kills are the allies', and losing one doesn't end the mission.
			StartStrike(far + "tank: course 30, 24 miles\nally battleship: course 30, 20 miles, count 2, spread 0.2\n", true);
			Fly("Credit" + how, 200, null, () => foesLeft().Count == 0);
			Fly("A moment later" + how, 1, null);
			Check("What they destroy is counted for the allies" + how, (int)GetStatic(typeof(StrikeMission), "destroyedByAllies") == 1 && (int)GetStatic(typeof(StrikeMission), "destroyed") == 0);
			StrikeMission.livingGroundAllies()[0].hit(100000, Interaction.Cause.destroyedByWeapon);
			Fly("Losing one" + how, 2, null);
			Check("One that is destroyed is gone, and the mission goes on" + how, alive() == 1 && !StrikeMission.isOver(false, false), StrikeMission.statusText(null));

			// Moving: patrol, going after targets, and guarding.
			StartStrike(far + "ally battleship: course 0, 20 miles, patrol 2\n", true);
			MissionObjectBase ship = StrikeMission.livingGroundAllies()[0];
			HashSet<int> corners = new HashSet<int>();
			Fly("Patrol" + how, 700, t =>
			{
				if (Math.Abs(ship.x - Math.Round(ship.x)) < 0.3 && Math.Abs(ship.y - Math.Round(ship.y)) < 0.3)
					corners.Add((int)Math.Round(ship.x) * 100 + (int)Math.Round(ship.y));
			});
			Check("A battleship patrols its square" + how, new[] { 220, 222, 22, 20 }.All(corners.Contains), String.Join(" ", corners));
			StartStrike(far + "sam: course 0, 30 miles\nbattleship: course 0, 29 miles\nally battleship: course 0, 20 miles, seeks ground\nally tank: course 0, 19 miles, seeks surface\n", true);
			bool cleared = Fly("Seeking" + how, 900, null, () => foesLeft().Count == 0);
			Check("They drive to targets out of reach and destroy them" + how, cleared, foesLeft().Count + " left, " + alive() + " allies");
			StartStrike(far + "carrier: course 45, 30 miles\nbattleship: course 45, 45 miles, count 2, spread 0.3, attacks\nally battleship: course 45, 30 miles, count 3, spread 0.5, guards\n", true);
			Projector carrier = StrikeMission.missionCarrier;
			List<MissionObjectBase> guards = StrikeMission.livingGroundAllies();
			float strayed = 0f;
			bool saved = Fly("Guarding" + how, 1500, t => strayed = Math.Max(strayed, guards.Max(g => MilesBetween(g, carrier))), () => foesLeft().Count == 0);
			Show(guards.Count(g => g.damage > 0) + " guards left");
			Check("Battleships guard the carrier from others" + how, saved && !StrikeMission.isCarrierSunk && carrier.damage == carrier.maxDamagePoints, foesLeft().Count + " left, " + alive() + " guards, carrier " + carrier.damage);
			Check("and stay near it" + how, strayed < 11f, strayed + " miles");
			Fly("Back on guard" + how, 600, null);
			Check("Afterwards they go back to circling it" + how, guards.Where(g => g.damage > 0).All(g => MilesBetween(g, carrier) < 2f && g.speed > 0f));

			// Aircraft. The tank leaves them alone; the others fire.
			foreach (string ours in new[] { "sam", "tower", "battleship", "tank" })
			{
				StartStrike(far + "chopper: course 0, 13 miles, patrol 5\nally " + ours + ": course 0, 15 miles, count 4, spread 2\n", true);
				Aircraft chopper = HolderObjects().OfType<Chopper>().First();
				bool locked = false, fired = false, chopperLocked = false;
				Stand.SoundsKeepPlaying = true;
				try
				{
					Fly("At aircraft" + how, 60, t =>
					{
						foreach (MissionObjectBase u in StrikeMission.livingGroundAllies())
						{
							locked |= u.weapon.isValidLock() && u.weapon.getLockedTarget() == chopper;
							fired |= u.weapon.isUsing();
						}
						chopperLocked |= chopper.weapon.isValidLock() && StrikeMission.livingGroundAllies().Contains(chopper.weapon.getLockedTarget());
					}, () => chopper.damage < 2500);
				}
				finally
				{
					Stand.SoundsKeepPlaying = false;
				}
				bool hurt = chopper.damage < 2500;
				if (ours == "tank")
					Check("Allied tanks leave aircraft alone" + how, !locked && !fired);
				else
					Check("Allied " + ours + "s fire at aircraft that come close, and hit" + how, hurt, chopper.damage + "");
				Check("Enemy aircraft don't go for them" + how, !chopperLocked);
			}

			// Enemies out of reach of ground units still go for the player, and keep going for them on the runway.
			StartStrike(far + "sam: course 0, 20 miles\nally tank: course 0, 28 miles\n");
			SAM site = HolderObjects().OfType<SAM>().First(s => !s.isAllied && s.y > 10f);
			Mission.player.y = 22f;
			Fly("The player flies over" + how, 1, null);
			Check("An enemy site still goes for the player" + how, site.weapon.isValidLock() && site.weapon.getLockedTarget() == Mission.player);

			// With "friendly fire", shots hit them.
			StartStrike("friendly fire: yes\n" + far + "ally tank: course 0, 5 miles\n");
			Check("With friendly fire our shots hit them" + how, !StrikeMission.shotsPassBy(Mission.player, StrikeMission.livingGroundAllies()[0]));
			// Fighters and ground units together, each lost.
			StartStrike(far + "ally: course 0, 5 miles\nally tower: course 0, 5 miles\n");
			status = StrikeMission.statusText(null);
			Check("The status has both sorts" + how, status.Contains("1 ally is flying.") && status.Contains("1 allied guard tower is fighting on."), status);
		}
		finally
		{
			Options.strikeMission = false;
			StrikeMission.current = null;
			Options.realisticFlight = oldRealistic;
		}
	}
}
