// Heavy bombers, supply trucks and enemy carriers in the real game (Jan 2 2027, player request).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using TDV;
using BPCSharedComponent.Platform;

static partial class Program
{
	/// <summary>Puts the mission's clock at this many minutes and has it look round.</summary>
	static void LookAtMinute(double minutes)
	{
		SetStatic(typeof(StrikeMission), "startedAtMs", Environment.TickCount64 - (long)(minutes * 60000));
		SetStatic(typeof(StrikeMission), "lastTickMs", 0L);
		SetStatic(typeof(StrikeMission), "lastCheckMs", 0L);
		WithSounds(() => StrikeMission.tick());
	}

	static List<Aircraft> EnemyJets(bool bombers)
	{
		return HolderObjects().OfType<Aircraft>().Where(a => !a.isAllied && !ReferenceEquals(a, Mission.player) && a.isBomber == bombers && a.damage > 0).ToList();
	}

	static void DestroyNow(Projector o, Projector by)
	{
		o.indicateDestroyedBy(by);
		o.damage = 0;
		StrikeMission.onKilled(o);
	}

	static void NewUnits(bool realistic)
	{
		Console.WriteLine("Bombers, trucks and enemy carriers" + (realistic ? " (realistic flight)" : " (classic flight)"));
		bool oldRealistic = Options.realisticFlight;
		ISpeechBackend oldSpeech = PlatformServices.Speech;
		SapiSpeech.SpeechSource oldSource = SapiSpeech.source;
		TimedSpeech speech = new TimedSpeech { MillisecondsPerLine = 1 };
		Func<string> all = () => { lock (speech.Said) return String.Join(" | ", speech.Said.Select(s => s.text)); };
		Func<string, bool> heard = text => SpinWait.SpinUntil(() => all().Contains(text), 2000);
		Options.realisticFlight = realistic;
		Options.strikeMission = true;
		Action<string> start = text =>
		{
			StartStrike(text);
			SetStatic(typeof(StrikeMission), "endClaimed", 1); // ends the mission's rules, not the whole game
		};
		const string far = "sam: course 90, 250 miles\n";
		try
		{
			PlatformServices.Speech = speech;
			SapiSpeech.setSource(SapiSpeech.SpeechSource.screenReader);

			System.IO.Directory.CreateDirectory("s");
			foreach (string s in new[] { "a_cr1", "cr2", "a_cr2", "a_m3-1", "a_m3-2", "m3-1", "m3-2" }) // the mission fires these, out of reach of WithSounds
				if (!System.IO.File.Exists("s/" + s + ".wav"))
					System.IO.File.WriteAllBytes("s/" + s + ".wav", new byte[0]);

			// ---- Bombers ----
			start(far + "carrier: course 0, 30 miles\nbomber: course 0, 55 miles, attacks\nbomber: course 90, 60 miles, patrol 10\n");
			List<Aircraft> bombers = EnemyJets(true);
			Check("Bombers are named and numbered", String.Join(",", bombers.Select(Common.spokenNameOf)) == "Heavy Bomber 1,Heavy Bomber 2", String.Join(",", bombers.Select(Common.spokenNameOf)));
			Aircraft b = bombers[0], patrols = bombers[1];
			AircraftCarrier ours = StrikeMission.missionCarrier;
			bool locked = false;
			int full = ours.damage;
			float fastest = 0f;
			bool flew = Fly("A bomber reaches the carrier", 400, t =>
			{
				Mission.player.x = b.x; // a pilot right beside it
				Mission.player.y = b.y + 1f;
				Mission.player.z = b.z;
				locked |= b.weapon.isValidLock();
				fastest = Math.Max(fastest, b.speed);
				if (t % 5 == 0)
					SetStatic(typeof(StrikeMission), "lastCheckMs", 0L);
			}, () => b.weapon.cruiseMissileInFlight());
			Check("A bomber flies to the carrier and fires from 10 miles", flew && b.weapon.cruiseMissileInFlight() && MilesBetween(b, ours) <= 10.5f, MilesBetween(b, ours) + " miles");
			Check("and says so", heard("Heavy Bomber one launched a cruise missile at the carrier!"), all());
			Check("It takes no notice of a pilot beside it", !locked);
			Check("It is slow", fastest > 200f && fastest < 560f, fastest + " mph");
			Thread.Sleep(2100); // a cruise missile's launch takes 2 seconds
			SetStatic(typeof(StrikeMission), "lastCheckMs", Environment.TickCount64 + 100000);
			Fly("Its missile flies", 90, null, () => ours.damage < full);
			Check("Its missile damages the carrier", full - ours.damage == StrikeRules.BomberMissileDamage, (full - ours.damage).ToString());
			float closest = 1000f, farthest = 0f;
			Fly("It circles", 120, t => { if (t > 400) { closest = Math.Min(closest, MilesBetween(b, ours)); farthest = Math.Max(farthest, MilesBetween(b, ours)); } });
			Check("It circles the carrier in reach of it", closest > 3f && farthest < 10f, closest + " to " + farthest);
			Check("One that patrols stays in its square", Math.Abs(patrols.x - 65f) < 9f && Math.Abs(patrols.y - 5f) < 9f, patrols.x + ", " + patrols.y);
			Check("A bomber takes more than any fighter", b.maxDamagePoints > 4000, b.maxDamagePoints.ToString());

			start(far + "game over area: sector b2, bombers\nbomber: course 0, 40 miles, to sector b2\nfighter: course 180, 50 miles, patrol 5\n");
			b = EnemyJets(true)[0];
			Aircraft fighter = EnemyJets(false)[0];
			LookAt(0f, 0f);
			fighter.x = fighter.y = 15f;
			LookAt(0f, 0f);
			Check("A fighter doesn't set off a game over area for bombers", MissionOutcome() == StrikeRules.Outcome.none);
			fighter.x = -50f;
			Fly("A bomber reaches its town", 500, t => { if (t % 5 == 0) SetStatic(typeof(StrikeMission), "lastCheckMs", 0L); }, () => MissionOutcome() != StrikeRules.Outcome.none);
			Check("A bomber does", MissionOutcome() == StrikeRules.Outcome.gameOverArea && (string)GetStatic(typeof(StrikeMission), "failReason") == "an enemy heavy bomber entered the game over area", (string)GetStatic(typeof(StrikeMission), "failReason"));

			// ---- Enemy trucks ----
			start(far + "truck: course 0, 20 miles, count 3, spread 0.5, to sector b3\ntruck: course 90, 20 miles, patrol 2\ntruck: course 90, 30 miles\n");
			List<Truck> trucks = HolderObjects().OfType<Truck>().ToList();
			Check("Trucks are named and numbered", Common.spokenNameOf(trucks[4]) == "Supply Truck 5", Common.spokenNameOf(trucks[4]));
			float fromY = trucks[3].y, fromX = trucks[3].x;
			Fly("Trucks drive", 60, null);
			Check("A truck does a mile a minute", Math.Abs(MilesBetween(trucks[0], 0f, 20.5f) - 1f) < 0.1f, MilesBetween(trucks[0], 0f, 20.5f) + " miles");
			Check("One that patrols drives", trucks[3].speed == Truck.DrivingSpeed && (trucks[3].x != fromX || trucks[3].y != fromY));
			Check("A parked one stays", trucks[4].speed == 0f && MilesBetween(trucks[4], 30f, 0f) < 0.01f);
			Check("They never lock on to anyone", trucks.TrueForAll(t => !t.weapon.isValidLock()));
			Fly("Trucks arrive", 1100, t => { if (t % 5 == 0) SetStatic(typeof(StrikeMission), "lastCheckMs", 0L); }, () => trucks.Take(3).All(t => t.hasArrived));
			SetStatic(typeof(StrikeMission), "lastCheckMs", 0L);
			StrikeMission.tick();
			Check("They stop where they were sent, beside each other", trucks.Take(3).All(t => t.hasArrived && MilesBetween(t, 15f, 25f) < 0.8f) && MilesBetween(trucks[0], trucks[1]) > 0.3f);
			Check("and the game says so", heard("Enemy supply trucks have reached sector B three."), all());

			// ---- Escort ----
			start("goal: escort\nsam: course 90, 250 miles\nally truck: course 0, 20 miles, count 2, spread 0.5, to sector a3\n");
			List<Truck> convoy = HolderObjects().OfType<Truck>().ToList();
			Check("Allied trucks are on our side", convoy.Count == 2 && convoy.TrueForAll(t => t.isAlliedGround && StrikeMission.isOurs(t)) && Common.spokenNameOf(convoy[1]) == "Allied Truck 2", Common.spokenNameOf(convoy[1]));
			LookAt(0f, 0f);
			Check("The status says how far they have to go", StrikeMission.statusText(null).Contains("Convoy: 2 trucks on the way, "), StrikeMission.statusText(null));
			Fly("The convoy drives", 700, t => { if (t % 5 == 0) SetStatic(typeof(StrikeMission), "lastCheckMs", 0L); }, () => MissionOutcome() != StrikeRules.Outcome.none);
			Check("The convoy getting there wins it, with enemies left", MissionOutcome() == StrikeRules.Outcome.won && convoy.TrueForAll(t => t.hasArrived), MissionOutcome().ToString());
			Check("and it's said as they arrive", heard("of the convoy have arrived.") || heard("of the convoy has arrived."), all());

			start("goal: escort\ntank: course 0, 32 miles, must kill\nfighter: course 0, 21 miles, attacks\nally truck: course 0, 20 miles, count 2, spread 0.5, to sector a5\n");
			convoy = HolderObjects().OfType<Truck>().ToList();
			fighter = EnemyJets(false)[0];
			Mission.player.x = -60f;
			int whole = convoy.Sum(t => t.damage);
			for (int i = 0; i < 4; i++)
			{
				fighter.x = convoy[0].x;
				fighter.y = convoy[0].y;
				SetStatic(typeof(StrikeMission), "lastCheckMs", Environment.TickCount64 - 1000);
				WithSounds(() => StrikeMission.tick());
			}
			Check("Attackers wear down the trucks", whole - convoy.Sum(t => t.damage) is >= 30 and <= 50 && heard("The convoy is under attack!"), (whole - convoy.Sum(t => t.damage)).ToString());
			DestroyNow(convoy[0], fighter);
			LookAt(-60f, 0f);
			Check("One truck lost isn't the end", MissionOutcome() == StrikeRules.Outcome.none);
			convoy[1].advance(100f);
			LookAt(-60f, 0f);
			Check("The other one there isn't enough while a must kill target is left", MissionOutcome() == StrikeRules.Outcome.none, MissionOutcome().ToString());
			DestroyNow(HolderObjects().OfType<Tank>().Single(), Mission.player);
			Check("It is once that is destroyed", MissionOutcome() == StrikeRules.Outcome.won, MissionOutcome().ToString());

			start("goal: escort\nsam: course 90, 250 miles\nally truck: course 0, 20 miles, count 2, spread 0.5, to sector a5\n");
			foreach (Truck t in HolderObjects().OfType<Truck>().ToList())
				DestroyNow(t, null);
			LookAt(0f, 0f);
			Check("Losing every truck loses it", MissionOutcome() == StrikeRules.Outcome.convoyLost, MissionOutcome().ToString());

			// ---- Enemy carrier ----
			start("enemy carrier: course 0, 200 miles, launches 2, every 3, planes 5, jet su27, must kill\nsam: course 90, 250 miles\n");
			EnemyCarrier ship = HolderObjects().OfType<EnemyCarrier>().Single();
			Check("An enemy carrier isn't ours", !(ship is Projector p && p is AircraftCarrier) && StrikeMission.missionCarrier == null && Common.spokenNameOf(ship) == "Enemy Carrier, must kill", Common.spokenNameOf(ship));
			LookAtMinute(0.5);
			Check("It doesn't launch right away", EnemyJets(false).Count == 0);
			Check("The status says what it has aboard", StrikeMission.statusText(null).Contains("It has 5 more to launch."), StrikeMission.statusText(null));
			ship.x = 7f;
			LookAtMinute(1.1);
			List<Aircraft> up = EnemyJets(false);
			Check("It launches from where it is", up.Count == 2 && up.TrueForAll(a => MilesBetween(a, ship) <= 1.5f && a.z <= 3000f), String.Join("; ", up.Select(a => a.x + "," + a.y + "," + a.z)));
			Check("and the game says so", heard("The enemy carrier launched two Su-27 fighters."), all());
			LookAtMinute(4.1);
			Check("and again", EnemyJets(false).Count == 4);
			Check("The status counts them apart", StrikeMission.statusText(null).Contains("4 fighters from the enemy carrier in the air. It has 1 more to launch."), StrikeMission.statusText(null));
			int points = ship.damage;
			Check("A hit that destroys anything else takes a third", EnemyCarrier.limited(ship, 100000) * 3 == points && EnemyCarrier.limited(Mission.player, 100000) == 100000);
			DestroyNow(ship, Mission.player);
			Check("Sinking it wins, with its fighters still up", MissionOutcome() == StrikeRules.Outcome.won, MissionOutcome().ToString());

			start("enemy carrier: course 0, 200 miles, launches 2, every 3, planes 6\nsam: course 90, 250 miles\n");
			ship = HolderObjects().OfType<EnemyCarrier>().Single();
			LookAtMinute(1.1);
			DestroyNow(ship, Mission.player);
			Interaction.holderAt(0).remove(ship);
			LookAtMinute(4.5);
			LookAtMinute(7.5);
			Check("Once sunk it launches nothing more", EnemyJets(false).Count == 2 && MissionOutcome() == StrikeRules.Outcome.none, EnemyJets(false).Count.ToString());
			Check("nor does the status wait for them", !StrikeMission.statusText(null).Contains("more to launch"), StrikeMission.statusText(null));
			DestroyNow(EnemyJets(false)[0], Mission.player);
			Check("Its fighters needn't be destroyed", (int)typeof(StrikeMission).GetMethod("leftToDestroy", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null) == 1);
		}
		finally
		{
			PlatformServices.Speech = oldSpeech;
			SapiSpeech.setSource(oldSource);
			Options.realisticFlight = oldRealistic;
			Options.strikeMission = false;
			StrikeMission.current = null;
		}
	}

	static float MilesBetween(Projector a, float x, float y)
	{
		return (float)Math.Sqrt((a.x - x) * (a.x - x) + (a.y - y) * (a.y - y));
	}

	/// <summary>In a co-op strike: who launches the carrier's fighters, what the server hears, and a pilot who joins late.</summary>
	static void CoopNewUnits(Func<byte[]> nextCommand)
	{
		Func<string> sent = () =>
		{
			byte[] b = nextCommand();
			return b == null ? "nothing sent" : BitConverter.ToString(b);
		};
		Action<string> begin = text =>
		{
			StrikeMission.setOnlineMission(text);
			WithSounds(() => { NewGame(); AddPlayer(); BeginOnline(); });
		};
		// Without allies every pilot's game has its own.
		begin("name: Units\nenemy carrier: course 0, 200 miles, launches 2, every 3, planes 4\n");
		EnemyCarrier ship = HolderObjects().OfType<EnemyCarrier>().Single();
		ship.hit(200, Interaction.Cause.destroyedByWeapon);
		string told = sent();
		Check("co-op units: a hit on the enemy carrier is told", told == "01-4F-03-00-00-C8-00", told);
		StrikeMission.remoteCarrierHit(0, 300);
		LookAt(0f, 0f);
		Check("co-op units: another pilot's hit counts here", ship.damage == EnemyCarrier.Points - 500, ship.damage.ToString());
		StrikeMission.remoteCarrierHit(0, 32000);
		LookAt(0f, 0f);
		Check("co-op units: but never sinks it here", ship.damage == 1, ship.damage.ToString());
		LookAtMinute(1.1);
		Check("co-op units: it launches fighters here", EnemyJets(false).Count == 2);

		// With allies one game flies the aircraft, and the others hear of them.
		begin("name: Units\nenemy carrier: course 0, 200 miles, launches 2, every 3, planes 4\nally: course 180, 100 miles\n");
		LookAtMinute(1.1);
		Check("co-op units: with allies only the game that flies them launches them", EnemyJets(false).Count == 0);
		StrikeMission.updateForMissing("B-E1");
		WithSounds(() => StrikeMission.tick());
		Check("co-op units: the others put them in when they hear of them", EnemyJets(false).Count == 1 && EnemyJets(false)[0].id == "B-E1", EnemyJets(false).Count.ToString());
		WithSounds(() => StrikeMission.tick());
		Check("co-op units: once", EnemyJets(false).Count == 1);

		// Joining partway.
		StrikeMission.setOnlineMission("name: Units\ngoal: escort\ntruck: course 90, 20 miles, to sector f1\nenemy carrier: course 0, 200 miles, launches 2, every 3, planes 4\nally truck: course 0, 20 miles, to sector a5\n");
		StrikeMission.serverStanding(5 * 60000, false, new List<int> { 1, 3, 4, 5 }, new List<int>());
		WithSounds(() => { NewGame(); AddPlayer(); BeginOnline(); });
		List<Truck> trucks = HolderObjects().OfType<Truck>().ToList();
		Check("co-op units: trucks are where they have got to by now", trucks.Count == 2 && trucks.TrueForAll(t => MilesBetween(t, t.isAlliedGround ? 0f : 20f, t.isAlliedGround ? 20f : 0f) is > 4.8f and < 5.3f),
			String.Join("; ", trucks.Select(t => t.x + "," + t.y)));
		Check("co-op units: fighters never launched aren't counted as destroyed", (int)GetStatic(typeof(StrikeMission), "goneAtJoining") == 1);
		LookAtMinute(8);
		Check("co-op units: a carrier sunk before we came launches nothing", EnemyJets(false).Count == 0);
	}
}
