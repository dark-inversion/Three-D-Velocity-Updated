// A mission's goal area and game over area in the real game: what ends the mission, what is said, and what the server is told
// (Jan 2 2027, forum request).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using TDV;
using BPCSharedComponent.Platform;

static partial class Program
{
	/// <summary>Moves the mission on with the player here, past the wait between two looks at it.</summary>
	static void LookAt(float x, float y)
	{
		Mission.player.x = x;
		Mission.player.y = y;
		SetStatic(typeof(StrikeMission), "lastCheckMs", 0L);
		WithSounds(() => StrikeMission.tick());
	}

	static StrikeRules.Outcome MissionOutcome()
	{
		return (StrikeRules.Outcome)GetStatic(typeof(StrikeMission), "outcome");
	}

	static void MissionAreas(bool realistic)
	{
		string how = realistic ? " (realistic flight)" : " (classic flight)";
		Console.WriteLine("Goal area and game over area" + how);
		bool oldRealistic = Options.realisticFlight;
		ISpeechBackend oldSpeech = PlatformServices.Speech;
		SapiSpeech.SpeechSource oldSource = SapiSpeech.source;
		TimedSpeech speech = new TimedSpeech { MillisecondsPerLine = 1 };
		Func<string> all = () => { lock (speech.Said) return String.Join(" | ", speech.Said.Select(s => s.text)); };
		// It's said off the game's thread, so give it a moment.
		Func<string, bool> heard = text => SpinWait.SpinUntil(() => all().Contains(text), 2000);
		Options.realisticFlight = realistic;
		Options.strikeMission = true;
		// Ends the mission's rules, not the whole game, which would clean up the next part's objects.
		Action<string> start = text =>
		{
			StartStrike(text);
			SetStatic(typeof(StrikeMission), "endClaimed", 1);
		};
		try
		{
			PlatformServices.Speech = speech;
			SapiSpeech.setSource(SapiSpeech.SpeechSource.screenReader);
			// Sector c4 is 20 to 30 miles east and 30 to 40 miles north.
			start("goal area: sector c4\nsam: course 90, 200 miles\n");
			LookAt(25f, 35f);
			Check("The goal area alone doesn't win it", MissionOutcome() == StrikeRules.Outcome.none && heard("isn't done yet"), all());
			LookAt(25f, 0f);
			Projector sam = HolderObjects().OfType<SAM>().Single();
			sam.indicateDestroyedBy(Mission.player);
			sam.damage = 0;
			StrikeMission.onKilled(sam);
			Check("Nor does the last target alone", MissionOutcome() == StrikeRules.Outcome.none);
			LookAt(25f, 0f);
			Check("The game says where to go", heard("Objectives complete. Now go to the goal area, sector C four: course zero, thirty miles."), all());
			LookAt(25f, 10f);
			Check("and how far it still is on the way", heard("Goal area: course zero, twenty miles."), all());
			Aircraft me = NewComputerJet("Me");
			me.x = 25f;
			me.y = 10f;
			Check("and with the status", StrikeMission.statusText(me).Contains("go to the goal area: sector C 4, course 0, 20 miles."), StrikeMission.statusText(me));
			LookAt(25f, 31f);
			Check("Getting there wins it", MissionOutcome() == StrikeRules.Outcome.won);

			// Sector a3 is 20 to 30 miles north.
			start("game over area: sector a3, pilots\nsam: course 90, 200 miles\n");
			LookAt(5f, 25f);
			Check("Starting inside the game over area doesn't count", MissionOutcome() == StrikeRules.Outcome.none);
			LookAt(5f, 16f);
			Check("The pilot is warned near it", heard("Warning: the game over area is close, course zero, four miles. Turn away!"), all());
			LookAt(5f, 21f);
			Check("Entering it loses the mission", MissionOutcome() == StrikeRules.Outcome.gameOverArea && (string)GetStatic(typeof(StrikeMission), "failReason") == "you entered the game over area");

			start("game over area: sector a3, enemies\ntank: course 0, 45 miles\nsam: course 11, 25 miles\nally: course 180, 90 miles\n");
			Projector tank = HolderObjects().OfType<Tank>().Single();
			LookAt(5f, 25f);
			Check("A pilot doesn't set off one for enemies, nor an enemy that was there from the start", MissionOutcome() == StrikeRules.Outcome.none);
			tank.x = 5f;
			tank.y = 33f;
			LookAt(0f, 0f);
			Check("An enemy near it is warned about", heard("Warning: an enemy tank is three miles from the game over area!"), all());
			tank.y = 29f;
			LookAt(0f, 0f);
			Check("An enemy entering it loses the mission", MissionOutcome() == StrikeRules.Outcome.gameOverArea && (string)GetStatic(typeof(StrikeMission), "failReason") == "an enemy tank entered the game over area");

			start("game over area: sector a3, allies\nsam: course 90, 200 miles\nally: course 180, 90 miles\n");
			LookAt(5f, 25f);
			Aircraft ally = StrikeMission.livingAllies()[0];
			ally.x = 5f;
			ally.y = 25f;
			LookAt(0f, 0f);
			Check("An ally entering it does too", MissionOutcome() == StrikeRules.Outcome.gameOverArea, (string)GetStatic(typeof(StrikeMission), "failReason"));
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

	/// <summary>In a co-op strike the game tells the server who is where, and leaves the end to it.</summary>
	static void CoopAreas(Func<byte[]> nextCommand)
	{
		StrikeMission.setOnlineMission("name: Areas\ngoal area: sector c4, everyone\ngame over area: sector a3, pilots, enemies\ntank: course 90, 60 miles\n");
		WithSounds(() => { NewGame(); AddPlayer(); BeginOnline(); });
		Func<string> sent = () =>
		{
			byte[] b = nextCommand();
			return b == null ? "nothing sent" : BitConverter.ToString(b);
		};
		LookAt(0f, 0f);
		LookAt(25f, 35f);
		string first = sent();
		LookAt(26f, 35f);
		LookAt(0f, 0f);
		string second = sent();
		Check("co-op areas: entering and leaving the goal area is reported once each", first == "01-4F-00-01" && second == "01-4F-00-00", first + ", " + second);
		Projector tank = HolderObjects().OfType<Tank>().Single();
		tank.x = 5f;
		tank.y = 25f;
		LookAt(0f, 0f);
		string third = sent();
		Check("co-op areas: an enemy in the game over area is reported", third == "01-4F-01-02-00-00", third);
		Check("co-op areas: the game leaves the end to the server", MissionOutcome() == StrikeRules.Outcome.none);

		StrikeMission.setOnlineMission("name: Areas\ngame over area: sector a3, pilots\ntank: course 90, 60 miles\n");
		WithSounds(() => { NewGame(); AddPlayer(); BeginOnline(); });
		LookAt(0f, 0f);
		LookAt(5f, 25f);
		string fourth = sent();
		Check("co-op areas: so is the pilot", fourth == "01-4F-01-00-FF-FF", fourth);
	}
}
