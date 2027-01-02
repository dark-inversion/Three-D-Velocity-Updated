// Allied fighters in strike missions, and the jets enemy fighters fly (Dec 2026, forum request). Flies the real game's
// objects with stand-in sound, as fast as the computer can, without anyone at the controls.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BPCSharedComponent.VectorCalculation;
using TDV;

static partial class Program
{
	static readonly bool showFlights = Environment.GetEnvironmentVariable("TDV_SHOW_FLIGHTS") == "1";

	/// <summary>Puts a mission in the game, with the player 12,000 feet above the runway unless they are on it.</summary>
	static List<Aircraft> StartStrike(string text, bool onRunway = false)
	{
		BindingFlags hidden = BindingFlags.Static | BindingFlags.NonPublic;
		StrikeMission.current = StrikeMissionSpec.parse("name: Allies\ngoal: destroy\n" + text);
		for (int attempt = 0; ; attempt++)
		{
			try
			{
				NewGame();
				AddPlayer();
				Interaction.holderAt(0).add(Mission.player);
				Mission.player.x = Mission.player.y = 0f;
				Mission.player.z = onRunway ? 0f : 12000f;
				Mission.player.damage = 1000000;
				typeof(StrikeMission).GetMethod("reset", hidden).Invoke(null, null);
				typeof(StrikeMission).GetMethod("placeAll", hidden).Invoke(null, new object[] { Interaction.holderAt(0) });
				break;
			}
			catch (Exception e) when (attempt < 300 && MissingSound(e) != null)
			{
				string file = MissingSound(e);
				System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(file)));
				System.IO.File.WriteAllBytes(file, new byte[0]);
			}
		}
		StrikeMission.startClock();
		Common.menuNotifier = new System.Threading.AutoResetEvent(false); // the end of the mission sets it
		return StrikeMission.livingAllies();
	}

	/// <summary>Flies the mission for this many seconds, or until done says so. each runs before every move.</summary>
	static bool Fly(string what, double seconds, Action<int> each, Func<bool> done = null)
	{
		string error;
		bool ok = Finishes(() =>
		{
			for (int t = 0; t < seconds * 10; t++)
			{
				each?.Invoke(t);
				foreach (Projector o in HolderObjects())
					if (!ReferenceEquals(o, Mission.player) && !o.isProjectorStopped)
						WithSounds(o.move);
				foreach (object w in ((System.Collections.IEnumerable)GetField(Interaction.holderAt(1), "projectors")).Cast<object>().ToArray())
					WithSounds(((Weapons)w).use);
				StrikeMission.tick();
				if (done != null && done())
					return;
			}
		}, 240000, out error);
		if (!ok)
			Check(what + " runs without an error", false, error);
		return ok && (done == null || done());
	}

	static void FlyPlayer(float mph, int course)
	{
		Mission.player.direction = course;
		Mission.player.neutralizeSpeed(mph);
		float miles = mph / 36000f;
		Mission.player.x += (float)(miles * Math.Sin(course * Math.PI / 180));
		Mission.player.y += (float)(miles * Math.Cos(course * Math.PI / 180));
	}

	static float MilesBetween(Projector a, Projector b)
	{
		return Degrees.getDistanceBetween(a.x, a.y, b.x, b.y);
	}

	static void Show(string line)
	{
		if (showFlights)
			Console.WriteLine("        " + line);
	}

	static void AlliedFighters(bool realistic)
	{
		String how = realistic ? " (realistic flight)" : " (classic flight)";
		Console.WriteLine("Allied fighters" + how);
		bool oldRealistic = Options.realisticFlight;
		Options.realisticFlight = realistic;
		Options.strikeMission = true;
		try
		{
			// Names, jets and sides.
			List<Aircraft> allies = StartStrike("sam: course 0, 200 miles\nfighter: course 90, 150 miles, count 3, jet su27, patrol 10\nfighter: course 90, 160 miles, patrol 10\n"
				+ "ally: course 0, 3 miles, jet f15\nally: course 90, 3 miles\n");
			List<Aircraft> foes = HolderObjects().OfType<Aircraft>().Where(a => !a.isAllied).ToList();
			Check("Two allies and four enemy fighters are in the air" + how, allies.Count == 2 && foes.Count == 4 && allies.All(a => a.z == 15000f), allies.Count + ", " + foes.Count);
			Check("Allies are named with their number, and their jet if it isn't the F-16" + how,
				Common.spokenNameOf(allies[0]) == "Allied Fighter 1, F-15" && Common.spokenNameOf(allies[1]) == "Allied Fighter 2", Common.spokenNameOf(allies[0]) + "; " + Common.spokenNameOf(allies[1]));
			Check("Enemy fighters are named with their jet" + how, Common.spokenNameOf(foes[2]) == "Fighter 3, Su-27" && Common.spokenNameOf(foes[3]) == "Fighter 4", Common.spokenNameOf(foes[2]));
			Check("They fly those jets" + how, foes[0].jet == Jets.Su27 && foes[3].jet.isOriginal && allies[0].jet == Jets.F15);
			Check("A tougher jet takes more hits, and the F-16 as many as before" + how, foes[0].damage == 3000 && foes[3].damage == 2500, foes[0].damage + ", " + foes[3].damage);
			Check("Enemies are enemies and allies aren't" + how, StrikeMission.isMissionEnemy(foes[0]) && !StrikeMission.isMissionEnemy(allies[0]));
			Check("The mission still counts only its enemies" + how, StrikeMission.statusText(null).Contains("4 fighters") && StrikeMission.statusText(null).Contains("2 allies are flying"), StrikeMission.statusText(null));
			Fly("The first moves" + how, 1, null);
			Check("An enemy Su-27 has the Su-27's engine sound" + how, foes[0].engineSoundFile.EndsWith("a_e1-su27.wav") || foes[0].engineSoundFile.EndsWith("e1.wav"), foes[0].engineSoundFile);

			// Form up, straight and through a turn.
			foreach (Aircraft a in allies)
				a.orderFormUp(Mission.player);
			float worst = 0f, worstHeight = 0f;
			Fly("Form up" + how, 240, t =>
			{
				FlyPlayer(600f, t < 1200 ? 45 : t < 1290 ? 45 + (t - 1200) : 135);
				if (t % 100 == 0)
					Show($"{t / 10}s " + String.Join("  ", allies.Select(a => $"{MilesBetween(a, Mission.player):0.0} mi {a.speed:0} mph {a.z:0} ft")));
				if (t > 900 && t < 1200 || t > 2000)
					foreach (Aircraft a in allies)
					{
						worst = Math.Max(worst, MilesBetween(a, Mission.player));
						worstHeight = Math.Max(worstHeight, Math.Abs(a.z - Mission.player.z));
					}
			});
			Check("Allies keep formation with the player" + how, worst < 3f, worst + " miles away at most");
			Check("and near the player's height" + how, worstHeight < 1500f, worstHeight + " feet off at most");

			// Patrol.
			foreach (Aircraft a in allies)
				a.orderPatrolAt(60f, 20f, 5f);
			float furthest = 0f;
			Fly("Patrol" + how, 500, t =>
			{
				if (t > 3000)
					foreach (Aircraft a in allies)
						furthest = Math.Max(furthest, Degrees.getDistanceBetween(a.x, a.y, 60f, 20f));
			});
			Check("Allies patrol where they're told" + how, furthest > 4f && furthest < 12f, "at most " + furthest + " miles from the middle");

			// The player lands: they circle.
			foreach (Aircraft a in allies)
				a.orderFormUp(Mission.player);
			Mission.player.x = 50f; Mission.player.y = 10f; Mission.player.z = 0f;
			furthest = 0f;
			Fly("Circling a player on the ground" + how, 300, t =>
			{
				if (t > 2000)
					foreach (Aircraft a in allies)
						furthest = Math.Max(furthest, MilesBetween(a, Mission.player));
			});
			Check("Allies circle while the player is on the ground" + how, furthest < 12f && allies.All(a => a.z > 1000f), furthest + " miles");

			// Shots at allies, on and off, and who destroyed what.
			foreach (bool hits in new[] { false, true })
			{
				allies = StartStrike((hits ? "friendly fire: yes\n" : "") + "sam: course 0, 200 miles, count 2\nfighter: course 90, 150 miles, patrol 10\nally: course 0, 5 miles, count 3\n");
				Aircraft friend = allies[0], foe = HolderObjects().OfType<Aircraft>().First(a => !a.isAllied);
				Check((hits ? "With \"friendly fire\" shots hit" : "Shots pass by") + " allies" + how, StrikeMission.shotsPassBy(Mission.player, friend) == !hits && StrikeMission.shotsPassBy(friend, Mission.player) == !hits
					&& StrikeMission.shotsPassBy(friend, allies[1]) == !hits);
				Check("Enemies' shots still hit both, and allies' hit enemies" + how, !StrikeMission.shotsPassBy(foe, friend) && !StrikeMission.shotsPassBy(foe, Mission.player) && !StrikeMission.shotsPassBy(friend, foe));
				foreach (Projector shooter in new Projector[] { Mission.player, foe })
				{
					// Side by side at the same height, the shooter just behind.
					friend.damage = 2500;
					shooter.x = friend.x; shooter.y = friend.y - 0.5f; shooter.z = friend.z; shooter.direction = 0;
					Weapons w = ((MissionObjectBase)shooter).weapon;
					w.clearLock(); // guns hit whatever is in front
					w.weaponIndex = WeaponTypes.guns;
					bool passes = shooter == Mission.player && !hits;
					WithSounds(() => w.use(WeaponTypes.guns, null, w.firingRange));
					for (int t = 0; t < 30; t++)
						WithSounds(w.use);
					Check((shooter == foe ? "An enemy's" : "The player's") + " guns " + (passes ? "do nothing to" : "hit") + " an ally" + (hits ? " (friendly fire)" : "") + how, (friend.damage == 2500) == passes, friend.damage + "");
					shooter.x = shooter.y = 300f; // out of the way of the next
				}
			}
			// An ally's kill, a kill order, and the one others follow going down.
			allies[0].orderSweep();
			allies[0].orderKill(HolderObjects().OfType<SAM>().First().id);
			allies[1].orderFormUp(allies[0]);
			allies[2].orderFormUp(Mission.player);
			Fly("A kill order" + how, 1, null);
			Projector site = HolderObjects().OfType<SAM>().First();
			Check("A kill order picks that target" + how, allies[0].squadTarget == site.id && allies[1].squadTarget == null, allies[0].squadTarget);
			site.damage = 0;
			site.indicateDestroyedBy(allies[0]);
			WithSounds(() => StrikeMission.onKilled(site));
			Check("Allies' kills are counted apart from the player's" + how, (int)GetStatic(typeof(StrikeMission), "destroyedByAllies") == 1 && (int)GetStatic(typeof(StrikeMission), "destroyed") == 0);
			Fly("After a kill order" + how, 1, null);
			Check("With it destroyed, the ally goes back to its order before" + how, allies[0].squadOrder == SquadOrders.Order.seekGround);
			allies[0].damage = 0;
			WithSounds(() => StrikeMission.onKilled(allies[0]));
			Check("When the ally others follow goes down they patrol there" + how, StrikeMission.livingAllies().Count == 2 && allies[1].squadOrder == SquadOrders.Order.patrol && allies[2].squadOrder == SquadOrders.Order.formUp);

			// Ground sweep.
			allies = StartStrike("sam: course 0, 40 miles, count 3, spread 3\nradar: course 20, 45 miles\nbattleship: course 90, 100 miles\n"
				+ "ally: course 0, 3 miles, count 3, spread 1, seeks ground\nally: course 90, 3 miles, jet a10, seeks ground\n", true);
			bool cleared = Fly("Ground sweep" + how, 900, t =>
			{
				if (t % 200 == 0)
					Show($"{t / 10}s " + String.Join("  ", StrikeMission.livingAllies().Select(a => $"({a.x:0.0},{a.y:0.0}) {a.speed:0} mph {a.z:0} ft {a.squadTarget != null}")) + " left " + StrikeMission.groundTargetsLeft());
			}, () => StrikeMission.groundTargetsLeft() == 0);
			Check("Allies find and destroy ground targets" + how, cleared, StrikeMission.groundTargetsLeft() + " left, " + StrikeMission.livingAllies().Count + " allies left");
			Check("and leave the battleship far away, since it isn't a ground target" + how, StrikeMission.statusText(null).Contains("1 battleship"), StrikeMission.statusText(null));

			// Dogfight: enemies go for allies and the other way round.
			bool enemyLockedAlly = false, allyHit = false, foeHit = false;
			int fights = 0, lively = 0;
			for (int round = 0; round < 3; round++)
			{
				// The far SAM keeps the mission from ending, whose own thread would clear the next round away.
				allies = StartStrike("sam: course 90, 200 miles\nfighter: course 0, 30 miles, count 3, spread 2\nchopper: course 5, 35 miles\nally: course 0, 5 miles, count 3, spread 2, seeks all\n", true);
				foes = HolderObjects().OfType<Aircraft>().Where(a => !a.isAllied).ToList();
				int seconds = 0;
				bool over = Fly("Dogfight" + how, 400, t =>
				{
					seconds = t / 10;
					foreach (Aircraft f in foes)
					{
						enemyLockedAlly |= f.weapon.isValidLock() && f.weapon.getLockedTarget() is Aircraft a && a.isAllied;
						foeHit |= f.damage < 2500;
					}
					allyHit |= allies.Any(a => a.damage < 2500);
					if (t % 300 == 0)
						Show($"{t / 10}s allies " + String.Join(" ", allies.Select(a => $"{a.damage}@{a.z:0}")) + " foes " + String.Join(" ", foes.Select(a => $"{a.damage}@{a.z:0}"))
							+ " | " + String.Join(" ", allies.Concat(foes).Where(a => a.damage > 0).Select(a => $"({a.x:0.0},{a.y:0.0} d{a.direction} {a.speed:0} {(a.weapon.isValidLock() ? MilesBetween(a, a.weapon.getLockedTarget()).ToString("0.0") : "-")})")));
				}, () => !StrikeMission.hasAllies || foes.All(f => f.damage <= 0));
				Show("over " + over + " after " + seconds + " s: " + StrikeMission.statusText(null));
				if (over)
					fights++;
				if (foes.Sum(f => 2500 - Math.Max(0, f.damage)) > 1000)
					lively++;
			}
			Check("Enemies lock on to allies" + how, enemyLockedAlly);
			Check("Allies hit enemies" + how, foeHit);
			Check("Enemies hit allies" + how, allyHit);
			Check("Every fight gets somewhere" + how, lively == 3, lively + " of 3; " + fights + " over within 400 seconds");
		}
		finally
		{
			Options.strikeMission = false;
			StrikeMission.current = null;
			Options.realisticFlight = oldRealistic;
		}
	}
}
