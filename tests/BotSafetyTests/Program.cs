using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Threading;
using BPCSharedComponent.ExtendedAudio;
using BPCSharedComponent.Platform;
using TDV;
using BPCSharedComponent.VectorCalculation;

// Each check runs the real game code. Anything that used to hang is run on its own thread with a time limit,
// so a regression shows up as a FAIL instead of a test run that never ends.
static partial class Program
{
	static int failures;
	static string soundRoot;

	static void Check(string what, bool ok, string detail = null)
	{
		if (!ok)
			failures++;
		Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}{(detail == null ? "" : " (" + detail + ")")}");
	}

	/// <summary>Runs the action on its own thread; false if it threw or didn't finish in time.</summary>
	static bool Finishes(Action action, int milliseconds, out string error)
	{
		Exception thrown = null;
		Thread t = new Thread(() =>
		{
			try { action(); }
			catch (Exception e) { thrown = e is TargetInvocationException && e.InnerException != null ? e.InnerException : e; }
		});
		t.IsBackground = true; // A hung check must not keep the test run alive.
		t.Start();
		if (!t.Join(milliseconds))
		{
			error = "still running after " + milliseconds + " ms";
			return false;
		}
		if (thrown == null)
		{
			error = null;
			return true;
		}
		string where = thrown.StackTrace == null ? "" : thrown.StackTrace.Split('\n')[0].Trim();
		error = thrown.GetType().Name + ": " + thrown.Message + " " + where;
		return false;
	}

	static object Call(object target, string method, params object[] args)
	{
		MethodInfo m = null;
		for (Type t = target.GetType(); t != null && m == null; t = t.BaseType)
			foreach (MethodInfo candidate in t.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
				if (candidate.Name == method && candidate.GetParameters().Length == args.Length)
				{
					m = candidate;
					break;
				}
		if (m == null)
			throw new MissingMethodException(target.GetType().Name, method);
		return m.Invoke(target, args);
	}

	static void SetField(object target, string field, object value)
	{
		for (Type t = target.GetType(); t != null; t = t.BaseType)
		{
			FieldInfo f = t.GetField(field, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
			if (f != null)
			{
				f.SetValue(target, value);
				return;
			}
		}
		throw new MissingFieldException(target.GetType().Name, field);
	}

	static object GetField(object target, string field)
	{
		for (Type t = target.GetType(); t != null; t = t.BaseType)
		{
			FieldInfo f = t.GetField(field, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
			if (f != null)
				return f.GetValue(target);
		}
		throw new MissingFieldException(target.GetType().Name, field);
	}

	static void SetStatic(Type type, string field, object value)
	{
		type.GetField(field, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).SetValue(null, value);
	}

	/// <summary>A fresh, empty game: the object table and the two holders, without starting any threads.</summary>
	static void NewGame()
	{
		SetStatic(typeof(Interaction), "theArray", new Dictionary<String, Projector>());
		SetStatic(typeof(Interaction), "holderArray", new ArrayList { new Holder(), new WeaponsHolder() });
		SetStatic(typeof(Interaction), "deadArray", new List<Projector>());
		SetStatic(typeof(Interaction), "terminatedArray", new List<Projector>());
		Interaction.resetObjectCount();
	}

	/// <summary>
	/// Makes a computer jet. The stand-in sound system doesn't read the files, but the game checks they exist,
	/// so any sound it asks for is created empty and the jet is made again.
	/// </summary>
	/// <summary>
	/// Stands in for the player's own jet, which every offline game has. A real one would start reading the keyboard,
	/// and these checks are about the computer jets.
	/// </summary>
	static void AddPlayer()
	{
		Mission.player = new MissionObjectBase(0, 0, "o", false);
	}

	static Aircraft NewComputerJet(string name)
	{
		Aircraft jet = null;
		WithSounds(() => jet = new Aircraft(0, 1500, name, true, new Track(Options.currentTrack)));
		return jet;
	}

	/// <summary>
	/// Runs the action, and if the game asks for a sound file that isn't there, creates it empty and runs it again.
	/// </summary>
	static void WithSounds(Action action)
	{
		for (int attempt = 0; attempt < 300; attempt++)
		{
			try
			{
				action();
				return;
			}
			catch (Exception e) when (MissingSound(e) != null)
			{
				string file = MissingSound(e);
				Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file)));
				File.WriteAllBytes(file, file.EndsWith(".ogg") && ShortOgg != null ? ShortOgg : new byte[0]);
			}
		}
		throw new InvalidOperationException("Too many sounds missing.");
	}

	/// <summary>Stands in for recordings, which the game really opens (unlike other sounds). Null leaves them empty.</summary>
	static byte[] ShortOgg;

	static string MissingSound(Exception e)
	{
		if (e is TargetInvocationException && e.InnerException != null)
			e = e.InnerException;
		const string start = "The sound ", end = " could not be found.";
		if (!(e is ArgumentException) || !e.Message.StartsWith(start) || !e.Message.EndsWith(end))
			return null;
		return e.Message.Substring(start.Length, e.Message.Length - start.Length - end.Length);
	}

	/// <summary>
	/// Incoming chat: who a private message is from (for the reply key), and dropping muted players' chat and
	/// private messages, which stays muted after the game restarts (saved by call sign).
	/// </summary>
	static void PrivateMessagesAndMutes()
	{
		Messaging.reset();
		Check("messages: nobody to reply to at first", Messaging.lastSender == null);
		Check("messages: a private message is shown", Messaging.accept(MessageType.privateMessage, "Bob (private): hi there"));
		Check("messages: the reply key answers its sender", Messaging.lastSender == "Bob");
		Check("messages: a server notice isn't taken for a sender", Messaging.accept(MessageType.critical, "Zed isn't on the server any more, so your message wasn't sent.") && Messaging.lastSender == "Bob");
		Messaging.toggleMute("bob");
		Check("messages: muting is by call sign, any case", Messaging.isMuted("Bob"));
		Check("messages: a muted player's private message is dropped", !Messaging.accept(MessageType.privateMessage, "BOB (private): again"));
		Check("messages: a muted player's chat is dropped", !Messaging.accept(MessageType.normal, "Bob: hello room"));
		Check("messages: other players' chat still comes through", Messaging.accept(MessageType.normal, "Ann: hello room"));
		Check("messages: server notices about a muted player still come through", Messaging.accept(MessageType.enterRoom, "Bob has joined the room!"));
		Check("messages: the mute is saved", File.Exists(Path.Combine(TDV.Addendums.File.appPath, "muted.txt"))
			&& File.ReadAllText(Path.Combine(TDV.Addendums.File.appPath, "muted.txt")).Trim() == "bob");
		Messaging.toggleMute("Bob");
		Check("messages: unmuting", !Messaging.isMuted("bob") && Messaging.accept(MessageType.normal, "Bob: back"));

		// Mutes follow the account (what the server says with cmd_playerIds).
		String mutedFile = Path.Combine(TDV.Addendums.File.appPath, "muted.txt");
		Messaging.toggleMute("Bob");
		Messaging.accountIs("id1", "Bob");
		Check("mutes: a mute by call sign takes on the account", File.ReadAllText(mutedFile).Trim() == "Bob\tid1", File.ReadAllText(mutedFile));
		Messaging.accountIs("id1", "Ace");
		Check("mutes: changing call sign doesn't get round one", Messaging.isMuted("ace")
			&& !Messaging.accept(MessageType.normal, "Ace: hello") && !Messaging.accept(MessageType.privateMessage, "Ace (private): hello"));
		Messaging.accountIs("id2", "Bob");
		Check("mutes: someone else who takes the old call sign isn't muted", !Messaging.isMuted("Bob") && Messaging.isMuted("Ace"));
		Messaging.toggleMute("Bob");
		Check("mutes: and can be muted too", Messaging.isMuted("Bob") && Messaging.isMuted("Ace"));
		Messaging.toggleMute("Bob");
		Check("mutes: unmuting them leaves the first mute", !Messaging.isMuted("Bob") && Messaging.isMuted("Ace"));
		typeof(Messaging).GetField("muted", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, null); // As after a restart.
		Messaging.reset();
		Check("mutes: before the server says, or on an older one, the call sign counts", Messaging.isMuted("Bob") && !Messaging.isMuted("Ace"));
		Messaging.accountIs("id1", "");
		Messaging.accountIs("id2", "Bob");
		Messaging.accountIs("id1", "Zoe");
		Check("mutes: kept by account after a restart", Messaging.isMuted("Zoe") && !Messaging.isMuted("Bob"));
		Messaging.accountIs("", "Zoe");
		Check("mutes: a guest with an account's old call sign isn't that account", !Messaging.isMuted("Zoe"));
		Messaging.accountIs("id1", "Zoe");
		Messaging.reset();
		Messaging.accountIs("other1", "Bob");
		Messaging.accountIs("other1", "Kim");
		Check("mutes: another server's account for the same call sign is added", Messaging.isMuted("Kim")
			&& File.ReadAllText(mutedFile).Trim() == "Bob\tid1\tother1", File.ReadAllText(mutedFile));
		Messaging.accountIs("bad\tid\nX", "Bob");
		Check("mutes: a badly formed id is ignored", File.ReadAllText(mutedFile).Trim() == "Bob\tid1\tother1");
		Messaging.toggleMute("Kim");
		Check("mutes: unmuting by the new call sign removes it", !Messaging.isMuted("Kim") && !Messaging.isMuted("Bob")
			&& File.ReadAllText(mutedFile).Trim() == "");
		Messaging.toggleMute("Eve: x");
		Check("mutes: a separator in a call sign doesn't get round one", !Messaging.accept(MessageType.normal, "Eve: x: hello")
			&& Messaging.accept(MessageType.normal, "Eve: hello"));
		Messaging.toggleMute("Eve: x");
		Messaging.reset();
		Check("messages: a call sign with a colon in a chat line", Messaging.senderOfChat("Ace: the: best") == "Ace");
	}

	/// <summary>
	/// Forum report: in the tutorial's throttle step, a player at idle heard the speed keep rising. The flight itself
	/// slows at idle in both realistic and classic flight (the speed came from the stick's lever overriding the keys).
	/// </summary>
	static void TrainingIdleSlowsDown()
	{
		Console.WriteLine("Training at idle slows down");
		Options.Modes oldMode = Options.mode;
		bool oldRealistic = Options.trainingRealisticFlight;
		try
		{
			NewGame();
			AddPlayer();
			Options.mode = Options.Modes.training;
			var bf = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
			foreach (bool realistic in new[] { true, false })
			{
				Options.trainingRealisticFlight = realistic;
				Aircraft j = NewComputerJet("x1");
				j.isOnRunway = false; j.z = 2000f; j.speed = 300f;
				typeof(Aircraft).GetField("throttlePosition", bf).SetValue(j, typeof(Aircraft).GetProperty("minThrottlePosition", bf).GetValue(j));
				MethodInfo thr = typeof(Aircraft).GetMethod("throttle", bf);
				float last = j.speed;
				bool rose = false;
				for (int t = 0; t < 600; t++)
				{
					thr.Invoke(j, null);
					if (j.speed > last + 0.01f)
						rose = true;
					last = j.speed;
				}
				Check((realistic ? "realistic" : "classic") + " training: at idle in level flight the speed only falls", !rose && j.speed < 150f, "speed after a minute " + j.speed);
			}
		}
		finally
		{
			Options.mode = oldMode;
			Options.trainingRealisticFlight = oldRealistic;
		}
	}

	/// <summary>
	/// Cory, keyboard only: level flight after the afterburners, throttle to 0 percent, and the jet kept speeding up for
	/// about a minute. The engine wound down 100 rpm a tick, so from full afterburner it took about 40 seconds to reach
	/// idle, at full power for the first 20 of them. A real fighter's engines spool down in a few seconds.
	/// </summary>
	static void IdleAfterAfterburner()
	{
		Console.WriteLine("Throttle to idle straight after the afterburners");
		Options.Modes oldMode = Options.mode;
		bool oldRealistic = Options.realisticFlight;
		try
		{
			NewGame();
			AddPlayer();
			Options.mode = Options.Modes.deathMatch;
			var bf = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
			foreach (bool realistic in new[] { true, false })
			{
				Options.realisticFlight = realistic;
				Aircraft j = NewComputerJet("x2");
				j.isOnRunway = false; j.z = 15000f; j.speed = 500f;
				typeof(Aircraft).GetField("m_isLandingGearRetracted", bf).SetValue(j, true);
				j.rpm = Projector.maxRPM; // afterburners just switched off
				typeof(Aircraft).GetField("throttlePosition", bf).SetValue(j, typeof(Aircraft).GetProperty("minThrottlePosition", bf).GetValue(j));
				MethodInfo thr = typeof(Aircraft).GetMethod("throttle", bf);
				float start = j.speed, top = j.speed, risingSeconds = 0f;
				for (int t = 0; t < 600; t++)
				{
					float before = j.speed;
					thr.Invoke(j, null);
					if (j.speed > before + 0.01f)
						risingSeconds = (t + 1) * Common.interval;
					top = Math.Max(top, j.speed);
				}
				string mode = realistic ? "realistic" : "classic";
				Check(mode + ": at idle the engines wind down within 10 seconds of the afterburners", risingSeconds <= 10f, "speed still rising after " + risingSeconds + " s, top " + top + " mph from " + start);
				// Classic flight goes straight to the engine's speed at a fixed rate, so it still gains a little more while they wind down.
				Check(mode + ": idle after the afterburners gains only a little speed", top - start < (realistic ? 40f : 160f), "top " + top + " mph from " + start);
			}
		}
		finally
		{
			Options.mode = oldMode;
			Options.realisticFlight = oldRealistic;
		}
	}

	/// <summary>
	/// A jet's weapons join the weapons loop from whatever thread makes the jet: a mission starting, a wave arriving or a
	/// pilot joining an online game. At the wrong moment that used to end the game with "Collection was modified" (seen
	/// in the Dec 30 2026 co-op lag test). The loop runs without its usual rest here, so the wrong moment comes up quickly.
	/// </summary>
	static void JetsAddedWhileWeaponsMove()
	{
		Console.WriteLine("Jets added while weapons are moving");
		bool wasAborted = Options.abortGame;
		NewGame();
		AddPlayer();
		Weapons idle = NewComputerJet("w1").weapon;
		WeaponsHolder loop = new WeaponsHolder();
		SetField(loop, "clock", new TickClock(0));
		loop.add(idle);
		try
		{
			Options.abortGame = false;
			loop.startThread();
			string error;
			bool ok = Finishes(() =>
			{
				System.Diagnostics.Stopwatch time = System.Diagnostics.Stopwatch.StartNew();
				for (int n = 0; time.ElapsedMilliseconds < 3000; n++)
				{
					if (n % 50 == 49)
						loop.clear(); // as at the end of a game; also keeps the list short
					loop.add(idle);
					Thread.SpinWait(200 + n % 400);
				}
			}, 10000, out error);
			Check("Thousands of jets can join without stopping the weapons", ok && loop.getAssociatedThread().IsAlive && !loop.stopped, error);
		}
		finally
		{
			loop.clear();
			Options.abortGame = true;
			bool ended = loop.getAssociatedThread().Join(5000);
			Options.abortGame = wasAborted;
			Check("and the weapons loop still ends with the game", ended);
		}
	}

	/// <summary>With "allies classic", "allies realistic", "landing classic" or "landing realistic" only those (long) checks run.</summary>
	/// <summary>
	/// Heights are in feet and the map is in miles. The feet used to go to the sound code as miles, so a chopper 200 feet
	/// below the player was silent (Dec 30 2026 report).
	/// </summary>
	static void HeightFadesLikeDistance()
	{
		Console.WriteLine("Sounds at another height");
		ExtendedAudioBuffer s = new ExtendedAudioBuffer(Stand.In<ISoundVoice>());
		float Level(float x, float feet, float y)
		{
			DSound.PlaySound3d(s, false, true, x, feet, y);
			return BPCSharedComponent.Platform.Sdl.X3DAudioMath.Attenuation(Stand.ListenerAt, Stand.SoundAt);
		}
		DSound.SetCoordinates(10f, 12000f, 10f);
		float level = Level(10.5f, 12000f, 10f), below = Level(10.5f, 11000f, 10f), ground = Level(13f, 0f, 10f), far = Level(20f, 12000f, 10f);
		Check("A jet half a mile away is as loud 1,000 feet lower", level == 1f && below == 1f, level + ", " + below);
		Check("The ground 3 miles away can be heard from 12,000 feet", ground > 0.25f && ground < 0.27f, ground + "");
		Check("Sounds still fade with distance", Math.Abs(far - 0.1f) < 0.001f, far + "");

		Console.WriteLine("Battle sounds fading out");
		// The same sound as a jet's, a weapon's or a carrier's own code plays it.
		float Heard(Action play)
		{
			play();
			return BPCSharedComponent.Platform.Sdl.X3DAudioMath.Attenuation(Stand.ListenerAt, Stand.SoundAt) * Stand.SoundLevel;
		}
		NewGame();
		AddPlayer();
		Aircraft jet = NewComputerJet("fade");
		DSound.SetCoordinates(0f, 10000f, 0f);
		float JetAt(float miles, bool fades = true)
		{
			jet.x = miles;
			jet.y = 0f;
			jet.z = 10000f;
			return Heard(() => jet.playSound(s, false, true, fades));
		}
		Check("A jet up to 5 miles away is as loud as before", Math.Abs(JetAt(1f) - 1f) < 0.001f && Math.Abs(JetAt(5f) - 0.2f) < 0.001f, JetAt(5f) + "");
		Check("At 10 miles it is half as loud as before", Math.Abs(JetAt(10f) - 0.05f) < 0.001f, JetAt(10f) + "");
		Check("At 25 miles it is a tenth as loud as before", Math.Abs(JetAt(25f) - 0.004f) < 0.0005f, JetAt(25f) + "");
		Check("From 30 miles it is silent", JetAt(30f) == 0f && JetAt(60f) == 0f);
		Check("The player's own hits are heard from any distance", Math.Abs(JetAt(25f, false) - 0.04f) < 0.001f, JetAt(25f, false) + "");
		float before = 2f;
		bool falls = true;
		for (float miles = 1.5f; miles < 32f; miles += 0.5f)
		{
			float now = JetAt(miles);
			falls &= now < before || now == 0f;
			before = now;
		}
		Check("It never gets louder on its way out", falls);

		// The same, with the volume the carrier gives its engine as it moves.
		float CarrierAt(float miles)
		{
			return AircraftCarrier.engineVolume(DSound.MilesFromListener(miles, 10000f, 0f)) * JetAt(miles);
		}
		Check("The carrier is as loud as before up to 2 miles, to land by", Math.Abs(CarrierAt(1f) - 1f) < 0.001f && Math.Abs(CarrierAt(2f) - 0.5f) < 0.001f, CarrierAt(2f) + "");
		Check("At 5 miles it is under half as loud as before", Math.Abs(CarrierAt(5f) - 0.08f) < 0.001f, CarrierAt(5f) + "");
		Check("At 10 miles it is a fifth as loud as before", Math.Abs(CarrierAt(10f) - 0.02f) < 0.001f, CarrierAt(10f) + "");
	}

	static int Main(string[] args)
	{
		// An error on a game thread shows the game's error message and ends the process with code 0. That isn't a pass.
		bool finished = false;
		AppDomain.CurrentDomain.ProcessExit += (s, e) =>
		{
			if (!finished)
			{
				Console.WriteLine("FAIL  The tests ended early.");
				Environment.ExitCode = 1;
			}
		};
		soundRoot = Path.Combine(Path.GetTempPath(), "tdv-bot-tests-" + Environment.ProcessId);
		Directory.CreateDirectory(soundRoot);
		Directory.SetCurrentDirectory(soundRoot);
		// Settings the game saves (such as muted players) go here, not into the real game's data folder.
		Environment.SetEnvironmentVariable("TDV_DATA_DIR", Path.Combine(soundRoot, "data"));
		Directory.CreateDirectory(Path.Combine(soundRoot, "data"));
		PlatformServices.Audio = Stand.In<IAudioBackend>();
		PlatformServices.Speech = Stand.In<ISpeechBackend>();
		PlatformServices.Input = Stand.In<IInputBackend>();
		SetStatic(typeof(BPCSharedComponent.Input.DXInput), "keyboardInitialized", true); // it still reads nothing until a check sets Stand.HeldKey
		PlatformServices.Desktop = Stand.In<IDesktop>();
		DSound.SoundPath = "s";
		DSound.NSoundPath = "s/n";
		DSound.NumPath = "s/n/ns";
		Options.mode = Options.Modes.deathMatch;
		try
		{
			if (args.Length >= 4 && args[0] == "mission")
			{
				FlyWholeMission(args[1], args[2] == "realistic", args[3], args[4..]);
				finished = true;
				return failures == 0 ? 0 : 1;
			}
			if (args.Length == 2)
			{
				if (args[0] == "allies")
					AlliedFighters(args[1] == "realistic");
				else if (args[0] == "landing")
					AlliesOnTheGround(args[1] == "realistic");
				else if (args[0] == "choppers")
					AlliedChoppers(args[1] == "realistic");
				else if (args[0] == "realchoppers")
					RealisticChoppers(args[1] == "realistic");
				else if (args[0] == "skill")
					EnemySkillLevels(args[1] == "realistic");
				else if (args[0] == "pilots")
				{
					PilotsAndGroups(args[1] == "realistic");
					StoryWeapons();
				}
				else if (args[0] == "ranks")
					MeasureRanks(args[1] == "realistic", 8);
				else if (args[0] == "ground")
					AlliedGround(args[1] == "realistic");
				else if (args[0] == "marks")
					MarkedTargets(args[1] == "realistic");
				else if (args[0] == "areas")
					MissionAreas(args[1] == "realistic");
				else if (args[0] == "units")
					NewUnits(args[1] == "realistic");
				else if (args[0] == "onfoot")
					OnFootAndStory(args[1]);
				else if (args[0] == "coop")
				{
					StartStrike("sam: course 0, 20 miles\n"); // what the other checks leave behind
					SetStatic(typeof(Common), "onlineMenuNotifier", new System.Threading.AutoResetEvent(false));
					CoopStrike();
				}
				else if (args[0] == "joining")
					JetsAddedWhileWeaponsMove();
				else if (args[0] == "height")
					HeightFadesLikeDistance();
				else
					Check("Known checks: allies, landing, choppers, realchoppers, ground, skill, pilots, ranks, height, marks, areas, units, onfoot, coop, joining", false);
				finished = true;
				return failures == 0 ? 0 : 1;
			}
			// First, before the flight checks leave game threads running that speak too.
			SpeechWaitsForTheScreenReader();
			MissingRecordingsAreSaid();
			SoundsThatWereNeverLoaded();
			HeightFadesLikeDistance();
			JetsAddedWhileWeaponsMove();
			LocksDroppedByTheNetwork();
			SpectatorSounds(); // before checks whose end-of-game threads would see this one's online setting
			ComputerJetCrashSound();
			PlayerSkipsTheirCrash();
			StoryResetAndKeys();
			TargetClimbSetting();
			OnFootAndStory();
			EngineSoundsStop();
			LastGroundTargetKilled();
			SpectatorSwitchingPlanes();
			ComputerJetStallAndRecovery();
			PracticeRangeTargets(false);
			PracticeRangeTargets(true);
			RacingComputerJets(false);
			RacingComputerJets(true);
			ChoppersWithThePlayerOnTheRunway();
			FarChopperStaysWherePlaced();
			LtsTags();
			LockTone();
			PrivateMessagesAndMutes();
			StrikeMissions();
			MarkedTargets(false);
			MissionAreas(false);
			NewUnits(false);
			NewUnits(true);
			CoopStrike();
			ForumReportFixes();
			GunBurstStrength();
			ForumCombatFixes();
			RecordedLockSteps();
			ForumCoopAndCarrierFixes();
			StrikeAircraftOrders(false);
			StrikeAircraftOrders(true);
			StrikeGroupTactics(false);
			StrikeGroupTactics(true);
			StrikeGroupCalls();
			StrikeSeekersAndCarrier(false);
			StrikeSeekersAndCarrier(true);
			AlliedFighters(false);
			AlliedFighters(true);
			AlliesOnTheGround(false);
			AlliesOnTheGround(true);
			AlliedChoppers(false);
			AlliedChoppers(true);
			RealisticChoppers(false);
			RealisticChoppers(true);
			PilotsAndGroups(false);
			PilotsAndGroups(true);
			StoryWeapons();
			AlliedGround(false);
			AlliedGround(true);
			EnemySkillLevels(false);
			EnemySkillLevels(true);
			TrainingIdleSlowsDown();
			IdleAfterAfterburner();
			LobbyAndSoundFixes();
			JetEngineSounds();
			ReadoutButtonTests.run((what, expected, actual) => Check(what, expected == actual));
		}
		finally
		{
			Directory.SetCurrentDirectory(Path.GetTempPath());
			try { Directory.Delete(soundRoot, true); } catch (IOException) { }
		}
		Console.WriteLine(failures == 0 ? "All bot safety checks passed." : failures + " check(s) failed.");
		finished = true;
		return failures == 0 ? 0 : 1;
	}

	// Each jet type's own engine sound (s/e1-f15.wav, or s/a_e1-f15.wav from outside), or the shared one without it.
	static void JetEngineSounds()
	{
		Console.WriteLine("Jet engine sounds");
		Options.Modes oldMode = Options.mode;
		try
		{
			NewGame();
			AddPlayer();
			Options.mode = Options.Modes.deathMatch;
			Aircraft j = NewComputerJet("e1");
			float idle = (float)Call(j, "freqInterval");
			Check("The F-16 uses the shared sound", j.engineSoundFile == "s/a_e1.wav", j.engineSoundFile);

			object before = GetField(j, "engine");
			j.applyJet(Jets.F15);
			Call(j, "updateEngineSound");
			Check("Without a file of its own the F-15 keeps the shared sound", j.engineSoundFile == "s/a_e1.wav" && GetField(j, "engine") == before);
			Check("and pitches it", Math.Abs((float)Call(j, "freqInterval") - idle - Jets.F15.EngineSemitones) < 0.001f);

			File.WriteAllBytes("s/a_e1-su27.wav", new byte[0]);
			j.applyJet(Jets.Su27);
			Call(j, "updateEngineSound");
			Check("The Su-27's own sound is swapped in when the server says who flies it", j.engineSoundFile == "s/a_e1-su27.wav" && GetField(j, "engine") != before, j.engineSoundFile);
			Check("at its own pitch, without the shared sound's shift", Math.Abs((float)Call(j, "freqInterval") - idle) < 0.001f);

			object own = GetField(j, "engine");
			Call(j, "updateEngineSound");
			Check("and isn't loaded again every tick", GetField(j, "engine") == own);

			j.applyJet(Jets.Original);
			Call(j, "updateEngineSound");
			Check("Back in the F-16, the shared sound returns", j.engineSoundFile == "s/a_e1.wav");
			Check("Every jet has its own file name", new HashSet<string>(System.Linq.Enumerable.Select(Jets.All, x => x.SoundName)).Count == System.Linq.Enumerable.Count(Jets.All));
		}
		finally
		{
			Options.mode = oldMode;
		}
	}

	// Dec 19 2026 forum reports: waiting room stereo, keys lost after speech, spectator gear reminder, brawl silence.
	static void LobbyAndSoundFixes()
	{
		Console.WriteLine("Lobby and sound fixes");
		Check("First jet waits 0.2 miles right", Math.Abs(Aircraft.waitingSlotX(0.2f) - 0.2f) < 0.001f);
		Check("Second jet waits 0.2 miles left", Math.Abs(Aircraft.waitingSlotX(0.4f) + 0.2f) < 0.001f);
		Check("Third jet waits 0.4 miles right", Math.Abs(Aircraft.waitingSlotX(0.6f) - 0.4f) < 0.001f);
		Check("Fourth jet waits 0.4 miles left", Math.Abs(Aircraft.waitingSlotX(0.8f) + 0.4f) < 0.001f);

		bool wasOnline = Options.isPlayingOnline;
		Options.Modes oldMode = Options.mode;
		bool oldStarted = Client.hostStartedGame;
		try
		{
			NewGame();
			AddPlayer();
			Options.isPlayingOnline = true;
			Options.mode = Options.Modes.deathMatch;
			Client.hostStartedGame = false;
			Aircraft other = NewComputerJet("f1");
			other.role = OnlineRole.receiver;
			SetField(other, "waitingX", -0.2f);
			other.x = 0f; other.y = 0f;
			Check("Another pilot's jet keeps its spot beside us while the host hasn't started", (bool)Call(other, "holdsWaitingSpot") && Math.Abs(other.x + 0.2f) < 0.001f);
			Client.hostStartedGame = true;
			Check("Once the game starts it goes where its pilot really is", !(bool)Call(other, "holdsWaitingSpot"));

			// Spectating: the copy's gear may read down; no reminder for the watcher.
			SetField(other, "m_isLandingGearRetracted", false);
			other.z = 20000f;
			SetField(other, "gearWarningTime", 0);
			SetField(other, "maxGearWarningTime", 0);
			WithSounds(() => Call(other, "warnLandingGear"));
			Check("A watched pilot's gear reminder isn't played to the spectator", (int)GetField(other, "gearWarningTime") == 0);
		}
		finally
		{
			Options.isPlayingOnline = wasOnline;
			Options.mode = oldMode;
			Client.hostStartedGame = oldStarted;
		}

		// Actions are cleared before the input thread may add new ones, so a key that cut speech off isn't lost.
		NewGame();
		AddPlayer();
		Aircraft jet = NewComputerJet("f2");
		List<Aircraft.Action> actions = (List<Aircraft.Action>)GetField(jet, "actionsArray");
		SetField(jet, "m_isAI", false);
		actions.Clear();
		actions.Add(Aircraft.Action.level);
		WithSounds(() => Call(jet, "iterateActions"));
		Check("The player's actions are cleared inside the turn that played them", actions.Count == 0);

		float before = DSound.getVolumeOfSounds();
		DSound.setVolumeOfSounds(0.2f);
		Check("The game's own sound level can be read back", Math.Abs(DSound.getVolumeOfSounds() - 0.2f) < 0.001f);
		DSound.setVolumeOfSounds(before);
	}

	// Mac: a long line (a jet description, the message of the day) was cut off by the next one, because the game
	// guessed how long VoiceOver would take. Where the platform can say when speech ends, the game now waits for it.
	static void SpeechWaitsForTheScreenReader()
	{
		Console.WriteLine("Speech waits for the screen reader");
		ISpeechBackend old = PlatformServices.Speech;
		float oldRate = SapiSpeech.screenReaderRate;
		SapiSpeech.SpeechSource oldSource = SapiSpeech.source;
		TimedSpeech fake = new TimedSpeech();
		PlatformServices.Speech = fake;
		try
		{
			SapiSpeech.screenReaderRate = 1f; // a far too short guess: 1 ms a word
			SapiSpeech.setSource(SapiSpeech.SpeechSource.screenReader);
			Check("the VoiceOver choice asks the platform for its screen reader voice", fake.ScreenReaderOutput == ScreenReaderOutput.ScreenReader);
			System.Diagnostics.Stopwatch w = System.Diagnostics.Stopwatch.StartNew();
			string error;
			bool done = Finishes(() => SapiSpeech.speak("A big twin-engine dogfighter built to rule the sky.", SapiSpeech.SpeakFlag.noInterrupt), 5000, out error);
			Check("a waiting line waits until the screen reader has finished", done && w.ElapsedMilliseconds >= 350, done ? w.ElapsedMilliseconds + " ms" : error);
			SapiSpeech.speak("Select this jet");
			Check("the next line is queued, not interrupting", fake.Said.Count == 2 && !fake.Said[1].interrupt);
			Check("still speaking right after", SapiSpeech.isSpeaking());
			done = Finishes(() => SapiSpeech.purge(), 2000, out error);
			Check("purge stops it at once", done && !SapiSpeech.isSpeaking(), error);

			fake.CanTell = false; // Windows screen readers: the old reading-speed estimate is kept
			SapiSpeech.setSource(SapiSpeech.SpeechSource.auto);
			Check("auto detect asks for auto detect", fake.ScreenReaderOutput == ScreenReaderOutput.AutoDetect);
			w.Restart();
			done = Finishes(() => SapiSpeech.speak("one two three", SapiSpeech.SpeakFlag.noInterrupt), 2000, out error);
			Check("without an answer the estimate is still used", done && w.ElapsedMilliseconds < 300, done ? w.ElapsedMilliseconds + " ms" : error);
			SapiSpeech.purge();

			SpeechChoices.Choice[] mac = SpeechChoices.forPlatform(SpeechChoices.Platform.mac);
			Check("Mac choices don't mention Microsoft SAPI", Array.TrueForAll(mac, c => !c.name.Contains("SAPI")));
			Check("Apple speech is the Mac's first choice", mac[0].name.StartsWith("Apple speech") && mac[0].source == SapiSpeech.SpeechSource.screenReader);
			Check("Mac keeps the system voice and VoiceOver announcements as backups", mac.Length == 3
				&& Array.Exists(mac, c => c.name.StartsWith("System voice") && c.source == SapiSpeech.SpeechSource.SAPI)
				&& Array.Exists(mac, c => c.name.StartsWith("VoiceOver announcements") && c.source == SapiSpeech.SpeechSource.announcements));
			Check("on the Mac, auto detect (the first-start default) is listed as Apple speech",
				SpeechChoices.nameOf(SapiSpeech.SpeechSource.auto, SpeechChoices.Platform.mac) == mac[0].name);
			SpeechChoices.Choice[] windows = SpeechChoices.forPlatform(SpeechChoices.Platform.windows);
			Check("Windows keeps its two choices and adds Prism", windows.Length == 3 && windows[0].name == "Microsoft SAPI" && windows[1].source == SapiSpeech.SpeechSource.auto
				&& windows[2].source == SapiSpeech.SpeechSource.prism);
			Check("Prism, a Windows-only choice, reads as auto detect elsewhere",
				SpeechChoices.asListed(SapiSpeech.SpeechSource.prism, SpeechChoices.Platform.linux) == SapiSpeech.SpeechSource.auto
				&& SpeechChoices.nameOf(SapiSpeech.SpeechSource.prism, SpeechChoices.Platform.mac) == mac[0].name);

			// No screen reader running, on Windows: auto detect and Prism go on to the system voice. Auto detect used to say nothing.
			SapiSpeech.purge();
			fake.Running = false;
			SapiSpeech.setSource(SapiSpeech.SpeechSource.auto);
			w.Restart();
			done = Finishes(() => SapiSpeech.speak("Auto detect found no screen reader", SapiSpeech.SpeakFlag.noInterrupt), 5000, out error);
			Check("auto detect falls back to the system voice, and waits for it", done && fake.VoiceSaid.Count == 1 && w.ElapsedMilliseconds >= 350, done ? w.ElapsedMilliseconds + " ms" : error);
			SapiSpeech.setSource(SapiSpeech.SpeechSource.prism);
			w.Restart();
			done = Finishes(() => SapiSpeech.speak("Prism found no screen reader", SapiSpeech.SpeakFlag.noInterrupt), 5000, out error);
			Check("Prism falls back to the system voice, and waits for it", done && fake.VoiceSaid.Count == 2 && w.ElapsedMilliseconds >= 350, done ? w.ElapsedMilliseconds + " ms" : error);
			fake.Running = true;
			SapiSpeech.speak("Now there is one");
			Check("once a screen reader takes the line, the voice stays quiet", fake.VoiceSaid.Count == 2 && fake.Said[fake.Said.Count - 1].text.Trim() == "Now there is one");
			SapiSpeech.purge();
			Check("a Mac-only choice reads as auto detect on Windows", SpeechChoices.nameOf(SapiSpeech.SpeechSource.announcements, SpeechChoices.Platform.windows) == "Auto detect");
			SpeechChoices.Choice[] linux = SpeechChoices.forPlatform(SpeechChoices.Platform.linux);
			Check("Linux keeps Speech Dispatcher and adds Orca and Linda", linux.Length == 4
				&& linux[1].source == SapiSpeech.SpeechSource.auto && linux[1].name.Contains("Speech Dispatcher")
				&& Array.Exists(linux, c => c.name.StartsWith("Orca") && c.source == SapiSpeech.SpeechSource.orca)
				&& Array.Exists(linux, c => c.name.StartsWith("Linda") && c.source == SapiSpeech.SpeechSource.linda));
			Check("Orca and Linda speak through the screen reader", SapiSpeech.usesScreenReader(SapiSpeech.SpeechSource.orca) && SapiSpeech.usesScreenReader(SapiSpeech.SpeechSource.linda));
			Check("a Linux-only choice reads as auto detect on Windows and the Mac",
				SpeechChoices.nameOf(SapiSpeech.SpeechSource.orca, SpeechChoices.Platform.windows) == windows[1].name
				&& SpeechChoices.nameOf(SapiSpeech.SpeechSource.linda, SpeechChoices.Platform.mac) == mac[0].name);
			Check("every non-SAPI choice speaks through the screen reader", SapiSpeech.usesScreenReader(SapiSpeech.SpeechSource.announcements) && !SapiSpeech.usesScreenReader(SapiSpeech.SpeechSource.SAPI));
			Check("speed names", SpeechChoices.rateName(0) == "normal speed" && SpeechChoices.rateName(3) == "3 faster" && SpeechChoices.rateName(-2) == "2 slower");
			Check("screen reader speeds: one name per pace, slowest first",
				SpeechChoices.ScreenReaderPaceNames.Length == SpeechChoices.ScreenReaderPaceMs.Length
				&& SpeechChoices.ScreenReaderPaceMs[0] > SpeechChoices.ScreenReaderPaceMs[SpeechChoices.ScreenReaderPaceMs.Length - 1]);
			Check("screen reader speed preset reads by name", SpeechChoices.screenReaderPaceName(SpeechChoices.ScreenReaderPaceMs[2]) == "Fast");
			Check("a measured screen reader speed reads in words a minute", SpeechChoices.screenReaderPaceName(300f) == "measured, 200 words a minute");
			Check("a measured speed picks the nearest preset in the menu", SpeechChoices.nearestScreenReaderPace(120f) == 3 && SpeechChoices.nearestScreenReaderPace(500f) == 0);
		}
		finally
		{
			PlatformServices.Speech = old;
			SapiSpeech.screenReaderRate = oldRate;
			SapiSpeech.setSource(oldSource);
		}
	}

	static void SoundsThatWereNeverLoaded()
	{
		Console.WriteLine("Sounds that were never loaded");
		string error;
		bool playing = true;
		Check("Asking if a missing sound is playing says no", Finishes(() => playing = DSound.isPlaying(null), 1000, out error) && !playing, error);
		Check("Playing a missing sound does nothing", Finishes(() => DSound.PlaySound(null, true, false), 1000, out error), error);
		Check("Playing a missing sound in 3D does nothing", Finishes(() => DSound.PlaySound3d(null, true, false, 1f, 2f, 3f), 1000, out error), error);
	}

	static void LocksDroppedByTheNetwork()
	{
		Console.WriteLine("Locks dropped by the network thread");
		NewGame();
		MissionObjectBase hunter = new MissionObjectBase(0, 0, "hunter", true);
		MissionObjectBase prey = new MissionObjectBase(0, 0, "prey", true);
		hunter.weapon.lockIndex = prey.id;
		Interaction.clearLocks(prey.id);
		Check("The lock stays until the hunter's own thread clears it", hunter.weapon.isValidLock());
		hunter.applyPendingLockClears();
		Check("The hunter's thread then drops the lock", !hunter.weapon.isValidLock());

		// The game used to crash with a null target when a player left between "is the lock valid?" and
		// "where is the target?". Hammer that with the network thread dropping the lock the whole time.
		bool stop = false;
		Thread network = new Thread(() => { while (!Volatile.Read(ref stop)) Interaction.clearLocks(prey.id); });
		network.Start();
		string failure = null;
		try
		{
			for (int tick = 0; tick < 200000; tick++)
			{
				hunter.applyPendingLockClears(); // what Holder does before each move
				if (!hunter.weapon.isValidLock())
					hunter.weapon.lockIndex = prey.id;
				if (hunter.weapon.isValidLock())
				{
					float distance = Math.Abs(hunter.z - hunter.weapon.getLockedTarget().z);
					if (distance < 0f)
						failure = "impossible distance";
				}
			}
		}
		catch (Exception e)
		{
			failure = e.GetType().Name + ": " + e.Message;
		}
		finally
		{
			Volatile.Write(ref stop, true);
			network.Join();
		}
		Check("A move never sees its target vanish while another player leaves", failure == null, failure);
	}

	static void ComputerJetCrashSound()
	{
		Console.WriteLine("A computer jet crashing");
		NewGame();
		AddPlayer();
		Stand.SoundsKeepPlaying = true; // like a real crash sound that lasts a few seconds
		try
		{
			Aircraft bot = NewComputerJet("f1");
			string error;
			bool done = Finishes(() => WithSounds(() => Call(bot, "die", Interaction.Cause.stalled)), 3000, out error);
			Check("A computer jet that stalls into the ground doesn't hold up the game while its crash sound plays", done, error);
		}
		finally
		{
			Stand.SoundsKeepPlaying = false;
		}
	}

	/// <summary>Enter or Q skips the player's own crash offline (forum request, Dec 2026); other keys don't.</summary>
	static void PlayerSkipsTheirCrash()
	{
		Console.WriteLine("Skipping your own crash");
		bool wasMission = Mission.isMission;
		Mission.isMission = true; // a simulation: its commentary is played at the end of the game instead
		try
		{
			foreach (BPCSharedComponent.Input.Key key in new[] { BPCSharedComponent.Input.Key.Return, BPCSharedComponent.Input.Key.Q, BPCSharedComponent.Input.Key.A })
			{
				NewGame();
				AddPlayer();
				Stand.SoundsKeepPlaying = true;
				Aircraft me = NewComputerJet("f1");
				SetField(me, "m_isAI", false);
				new Thread(() => { Thread.Sleep(700); Stand.HeldKey = key; }) { IsBackground = true }.Start();
				string error;
				bool skips = key != BPCSharedComponent.Input.Key.A;
				bool done = Finishes(() => WithSounds(() => Call(me, "die", Interaction.Cause.stalled)), 2000, out error);
				Check(key + (skips ? " skips it" : " doesn't"), done == skips && (skips || error.StartsWith("still running")), error);
				Stand.SoundsKeepPlaying = false;
				Thread.Sleep(100); // lets a crash that wasn't skipped end
				Stand.HeldKey = BPCSharedComponent.Input.Key.Unknown;
			}
		}
		finally
		{
			Stand.SoundsKeepPlaying = false;
			Stand.HeldKey = BPCSharedComponent.Input.Key.Unknown;
			Mission.isMission = wasMission;
			Options.abortGame = false;
		}
	}

	/// <summary>The target climb and dive setting starts off, is saved, and is left off by settings from an older version.</summary>
	static void TargetClimbSetting()
	{
		String file = Path.Combine(soundRoot, "data", "settings.tdv");
		Check("Target climb calls start off", !Options.announceTargetClimb);
		Options.toggleTargetClimb();
		Options.writeToFile();
		Options.announceTargetClimb = false;
		Options.readFromFile();
		Check("Target climb calls are saved", Options.announceTargetClimb);
		Options.announceTargetClimb = false;
		byte[] saved = File.ReadAllBytes(file);
		File.WriteAllBytes(file, saved[..^1]); // as an older version leaves it
		Options.readFromFile();
		Check("Older settings leave target climb calls off", !Options.announceTargetClimb);
		File.Delete(file);
	}

	static void StoryResetAndKeys()
	{
		Console.WriteLine("Story reset, and the save and load keys");
		Mission.racingScore = 20; Mission.racesComplete = 4; Mission.deathMatchScore = 6; Mission.deathMatchesComplete = 2;
		Mission.writeToFile();
		string save = Path.Combine(TDV.Addendums.File.appPath, "mission_save2.tdv");
		File.WriteAllBytes(save, new byte[0]);
		Mission.racesComplete = 0;
		Mission.readFromFile();
		Check("The story's scores are read back", Mission.racingScore == 20 && Mission.racesComplete == 4);
		Mission.resetStory();
		Mission.readFromFile();
		Check("Resetting the story clears the scores, saved and in memory", !File.Exists(Mission.missionFile)
			&& Mission.racingScore == 0 && Mission.racesComplete == 0 && Mission.deathMatchScore == 0 && Mission.deathMatchesComplete == 0);
		Check("and keeps saved games", File.Exists(save) && Common.savedAt(2) != null && Common.savedAt(1) == null);
		File.Delete(save);

		KeyMap.initialize(KeyMap.Device.keyboard);
		Check("Alt+S saves", KeyMap.alreadyAssignedTo(BPCSharedComponent.Input.Key.LeftAlt, BPCSharedComponent.Input.Key.S) == (int)Aircraft.Action.saveGame);
		Check("Alt+L loads", KeyMap.alreadyAssignedTo(BPCSharedComponent.Input.Key.LeftAlt, BPCSharedComponent.Input.Key.L) == (int)Aircraft.Action.loadGame);
		Check("L on its own still locks", KeyMap.alreadyAssignedTo(BPCSharedComponent.Input.Key.L) == (int)Aircraft.Action.registerLock);
		bool wasOnline = Options.isPlayingOnline;
		Stand.HeldKey = BPCSharedComponent.Input.Key.LeftAlt;
		try
		{
			BPCSharedComponent.Input.DXInput.updateKeyboardState();
			Options.isPlayingOnline = false;
			Check("Alt+L doesn't lock as well", KeyMap.isOtherModifierHeld((long)BPCSharedComponent.Input.Key.L, Aircraft.Action.registerLock));
			Options.isPlayingOnline = true;
			Check("Online, where there is no loading, it still locks", !KeyMap.isOtherModifierHeld((long)BPCSharedComponent.Input.Key.L, Aircraft.Action.registerLock));
		}
		finally
		{
			Options.isPlayingOnline = wasOnline;
			Stand.HeldKey = BPCSharedComponent.Input.Key.Unknown;
			BPCSharedComponent.Input.DXInput.updateKeyboardState();
		}
	}

	static bool Playing(object owner, string sound)
	{
		return DSound.isPlaying((ExtendedAudioBuffer)GetField(owner, sound));
	}

	/// <summary>
	/// A player reported their own engine running on after a crash, and enemy engines running on after the last
	/// kill in a strike mission. A plane that is destroyed, lands or finishes a race now stops its looping sounds at
	/// once, and when a game ends every object is silenced before any of them is let go.
	/// </summary>
	static void EngineSoundsStop()
	{
		// Without this, a death match with three planes sometimes has a dying computer jet ask you to land (a recording).
		Common.ACBMode = true;
		try
		{
			EngineSoundsStopChecks();
		}
		finally
		{
			Common.ACBMode = false;
		}
	}

	static void EngineSoundsStopChecks()
	{
		Console.WriteLine("Engine sounds stopping");
		// A jet shot down offline has its name and "destroyed" read out on a thread of its own.
		Directory.CreateDirectory("s/n");
		foreach (string f in new[] { "s/n/of1.wav", "s/n/d1.wav", "s/n/d2.wav", "s/n/d3.wav", "s/n/d4.wav" })
			File.WriteAllBytes(f, new byte[0]);
		Interaction.Cause[] ways = { Interaction.Cause.stalled, Interaction.Cause.destroyedByImpact, Interaction.Cause.destroyedByWeapon,
			Interaction.Cause.engineDestroyed, Interaction.Cause.lostRace };
		foreach (Interaction.Cause way in ways)
		{
			NewGame();
			AddPlayer();
			Aircraft bot = NewComputerJet("f1");
			Check("A computer jet's engine runs while it flies (" + way + ")", Playing(bot, "engine"));
			string error;
			bool done = Finishes(() => WithSounds(() => Call(bot, "die", way)), 5000, out error);
			Check("It finishes dying (" + way + ")", done, error);
			Check("Its engine stops when it goes (" + way + ")", !Playing(bot, "engine"));
		}

		// Shot down in the middle of a turn with the afterburner on.
		string error2;
		NewGame();
		AddPlayer();
		Aircraft burner = NewComputerJet("f1");
		WithSounds(() =>
		{
			burner.playSound((ExtendedAudioBuffer)GetField(burner, "afFlame"), true, true);
			burner.playSound((ExtendedAudioBuffer)GetField(burner, "windSound"), true, true);
		});
		Check("The afterburner flame is running", Playing(burner, "afFlame"));
		burner.silenceLoops();
		Check("The afterburner flame stops with the engine", !Playing(burner, "afFlame") && !Playing(burner, "engine") && !Playing(burner, "windSound"));
		// Dec 2026 forum report: shot down upside down, the wind of the roll went on in one ear while watching.
		foreach (string wind in new[] { "aileronRollSound", "barrelRollSound" })
		{
			foreach (bool watched in new[] { false, true })
			{
				NewGame();
				AddPlayer();
				Aircraft roller = NewComputerJet("f1");
				if (watched)
					SetField(roller, "autoPlayTarget", true);
				else
					SetField(roller, "m_isAI", false);
				WithSounds(() => Call(roller, "loadSounds"));
				SetField(roller, "facingState", Enum.Parse(GetField(roller, "facingState").GetType(), "inverted"));
				SetField(roller, "rollState", Enum.Parse(GetField(roller, "rollState").GetType(), wind == "barrelRollSound" ? "barrelRoll" : "aileronRoll"));
				Call(roller, "playRollSound");
				bool heard = Playing(roller, wind);
				bool died = Finishes(() => WithSounds(() => Call(roller, "die", Interaction.Cause.destroyedByWeapon)), 5000, out error2);
				WithSounds(roller.move);
				Check("The wind of a roll ends with the jet (" + (watched ? "watched, " : "own, ") + wind + ")", heard && died && (GetField(roller, wind) == null || !Playing(roller, wind)), "heard " + heard + ", died " + died + " " + error2);
			}
		}
		// The speed brake: wind only while it's held and the jet is moving, and it ends with the jet.
		NewGame();
		AddPlayer();
		Aircraft braker = NewComputerJet("f1");
		SetField(braker, "m_isAI", false);
		WithSounds(() => Call(braker, "loadSounds"));
		Func<bool, float, bool> brakeWind = (held, mph) =>
		{
			SetField(braker, "brakeHeld", held);
			braker.speed = mph;
			WithSounds(() => Call(braker, "playBrakeSound"));
			return Playing(braker, "brakeSound");
		};
		Check("No brake wind without the speed brake", !brakeWind(false, 500f));
		Check("No brake wind when parked", !brakeWind(true, 0f));
		Check("The speed brake's wind plays while it's held", brakeWind(true, 500f) && brakeWind(true, 400f));
		Check("and stops when it's let go", !brakeWind(false, 400f));
		Check("It plays again the next time", brakeWind(true, 400f));
		braker.silenceLoops();
		Check("It stops when the jet goes", !Playing(braker, "brakeSound"));
		// A forum report (Dec 2026): an enemy's gun loop went on after the player was shot down, until the explosion ended.
		NewGame();
		AddPlayer();
		Aircraft gunner = NewComputerJet("f1");
		WithSounds(() => gunner.weapon.setStrafe(true));
		Check("A jet's guns run", Playing(gunner.weapon, "gunSound"));
		gunner.requestingTerminate();
		gunner.silenceLoops();
		Check("They stop with its engine when the game ends", GetField(gunner.weapon, "gunSound") == null);
		WithSounds(() => gunner.weapon.setStrafe(true));
		Check("and can't start again", GetField(gunner.weapon, "gunSound") == null);

		Check("Silencing it again is safe", Finishes(() => burner.silenceLoops(), 1000, out string again), again);

		// The game ends while one jet's crash sound is still playing: the other jet must go quiet straight away,
		// not after that sound ends.
		NewGame();
		AddPlayer();
		Aircraft crashing = NewComputerJet("f1");
		Aircraft flying = NewComputerJet("f2");
		Stand.SoundsKeepPlaying = true;
		Thread clearing = null;
		try
		{
			WithSounds(() => Call(crashing, "die", Interaction.Cause.stalled));
			// Put the jets in the holder after the crash, so the crash itself can't end this pretend game.
			Interaction.holderAt(0).add(crashing);
			Interaction.holderAt(0).add(flying);
			Check("The other jet's engine is running", Playing(flying, "engine"));
			clearing = new Thread(() => { try { Interaction.holderAt(0).clear(); } catch (Exception) { } });
			clearing.IsBackground = true;
			clearing.Start();
			Thread.Sleep(500);
			Check("Ending the game still waits for the crash sound", clearing.IsAlive);
			Check("But the other jet's engine stops at once", flying.isTerminating() && GetField(flying, "engine") != null && !Playing(flying, "engine")
				|| GetField(flying, "engine") == null);
		}
		finally
		{
			Stand.SoundsKeepPlaying = false;
			if (clearing != null)
				clearing.Join(5000);
		}

		// A ground target's motor.
		NewGame();
		AddPlayer();
		Tank tank = null;
		WithSounds(() => tank = new Tank());
		WithSounds(() => tank.playSound((ExtendedAudioBuffer)GetField(tank, "moveSound"), true, true));
		Check("A tank's motor runs", Playing(tank, "moveSound"));
		tank.silenceLoops();
		Check("A tank's motor stops when the game ends", !Playing(tank, "moveSound"));
	}

	/// <summary>
	/// v1.1.26 crash report: destroying the last tank or battleship (every kind of target is checked) in a strike mission ended the game from inside
	/// that object's own move, which let go of its sounds, and the rest of the move then used the motor sound that
	/// was gone (NullReferenceException in Tank.move and BattleShip.move).
	/// </summary>
	static void LastGroundTargetKilled()
	{
		Console.WriteLine("The last ground target in a strike mission");
		MethodInfo place = typeof(StrikeMission).GetMethod("place", BindingFlags.Static | BindingFlags.NonPublic);
		MethodInfo reset = typeof(StrikeMission).GetMethod("reset", BindingFlags.Static | BindingFlags.NonPublic);
		// Ending the game wakes the main menu.
		Common.menuNotifier = new AutoResetEvent(false);
		Options.strikeMission = true;
		try
		{
			foreach (string kind in new[] { "tank", "battleship", "sam", "radar", "tower", "chopper", "fighter" })
			{
				StrikeMission.current = StrikeMissionSpec.parse("name: Last one\ngoal: destroy\n" + kind + ": course 90, 5 miles\n");
				NewGame();
				AddPlayer();
				WithSounds(() => { reset.Invoke(null, null); place.Invoke(null, new object[] { Interaction.holderAt(0), StrikeMission.current.placements[0] }); });
				NewGame();
				AddPlayer();
				reset.Invoke(null, null);
				place.Invoke(null, new object[] { Interaction.holderAt(0), StrikeMission.current.placements[0] });
				StrikeMission.startClock();
				Projector target = HolderObjects()[0];
				string error;
				Check("A " + kind + " moves before it is hit", Finishes(() => WithSounds(target.move), 3000, out error), error);
				target.damage = 0;
				// The holder runs moves while holding its lock, as the game does.
				Holder h = Interaction.holderAt(0);
				object holderLock = GetField(h, "lockObject");
				bool ok = Finishes(() => { lock (holderLock) WithSounds(target.move); }, 10000, out error);
				Check("Destroying the last " + kind + " ends the mission without an error", ok, error);
				Check("Its move afterwards is safe too", Finishes(() => WithSounds(target.move), 3000, out error), error);
				Options.abortGame = false;
			}
		}
		finally
		{
			Options.strikeMission = false;
			StrikeMission.current = null;
		}
	}

	static void SpectatorSwitchingPlanes()
	{
		Console.WriteLine("A spectator switching planes");
		NewGame();
		Aircraft watched = NewComputerJet("f1");
		string error;
		watched.setSpectator();
		Check("Starting to follow a plane", Finishes(() => WithSounds(() => Call(watched, "enterSpectatorMode")), 3000, out error), error);
		Check("The followed plane has the cockpit alarms loaded", GetField(watched, "fallAlarm") != null);
		watched.removeSpectator();
		Check("Switching away from a plane that is still flying (L key) doesn't freeze the game",
			Finishes(() => WithSounds(() => Call(watched, "exitSpectatorMode")), 3000, out error), error);
		Check("The plane is still in the game afterwards", !watched.isTerminated);
		Check("Its cockpit alarms were let go", GetField(watched, "fallAlarm") == null);
		Check("Stopping alarms on it afterwards is safe", Finishes(() => Call(watched, "muteAlarms", true), 1000, out error), error);
		Check("A lock warning on it afterwards is safe", Finishes(() => { watched.lockAlert(); watched.stopLockAlert(); }, 1000, out error), error);
	}

	/// <summary>Why a spectator sometimes heard no engine, or nothing at all (forum report, Dec 22 2026).</summary>
	static void SpectatorSounds()
	{
		Console.WriteLine("What a spectator hears");
		bool wasOnline = Options.isPlayingOnline, wasStarted = Client.hostStartedGame;
		Options.Modes oldMode = Options.mode;
		MissionObjectBase oldPlayer = (MissionObjectBase)Mission.player;
		object[] pick = { false, true, null };
		MethodInfo choose = typeof(Interaction).GetMethod("chooseTracked", BindingFlags.Static | BindingFlags.NonPublic);
		MethodInfo gone = typeof(Interaction).GetMethod("trackedJetGone", BindingFlags.Static | BindingFlags.NonPublic);
		try
		{
			NewGame();
			Mission.player = null;
			Options.isPlayingOnline = true;
			Client.hostStartedGame = true;
			SetStatic(typeof(Client), "live", true); // connected
			Options.mode = Options.Modes.teamDeath;
			Options.entryMode = 1; // watching
			SetStatic(typeof(Interaction), "currentTrack", null);
			AircraftCarrier carrier = null;
			WithSounds(() => carrier = new AircraftCarrier(5f, 5f));
			carrier.setID("carrier", true);
			Check("A carrier alone isn't given to a spectator", !(bool)choose.Invoke(null, pick));

			Aircraft jet = NewComputerJet("Dana");
			jet.role = OnlineRole.receiver;
			jet.setID("dana", true);
			bool alwaysTheJet = true;
			for (int i = 0; i < 20; i++)
			{
				SetStatic(typeof(Interaction), "currentTrack", null);
				alwaysTheJet &= (bool)choose.Invoke(null, pick) && (string)GetStatic(typeof(Interaction), "currentTrack") == "dana";
			}
			Check("A spectator of team death gets a pilot's jet, never a carrier", alwaysTheJet);
			Check("The watched jet counts as there while it flies", !(bool)gone.Invoke(null, null));

			// The pilot is shot down and comes back at once, with a new jet under the same id.
			Interaction.removeFromObjectTable("dana");
			Aircraft again = NewComputerJet("Dana");
			again.role = OnlineRole.receiver;
			again.setID("dana", true);
			Check("A pilot who came back in a new jet is noticed", (bool)gone.Invoke(null, null));
			Check("and is picked up again, even as the only one left", (bool)choose.Invoke(null, pick) && (bool)GetField(again, "requestingSpectator"));

			// The jet is watched from inside from its next move. (A free-for-all here, which one pilot doesn't end.)
			Options.mode = Options.Modes.freeForAll;
			SetField(again, "throttlePosition", 10);
			again.isOnRunway = false;
			again.z = 20000f;
			again.speed = 300f;
			SetField(again, "prevSector", Interaction.getSector(again, false)); // a new one is read out, on a thread of its own
			WithSounds(again.move);
			Check("The new jet is heard from its cockpit", (bool)GetField(again, "autoPlayTarget"));

			again.setWeight(0, -again.getFuelWeight(), 0f); // what the copy burned here, though the pilot has refueled
			WithSounds(again.move);
			Check("A copy with no fuel of its own keeps its engine", !(bool)GetField(again, "enginesOff"));
			SetField(again, "m_bankAngle", 90);
			WithSounds(again.move);
			WithSounds(again.move);
			Check("nor does a slow, steep bank stop it", !(bool)GetField(again, "enginesOff") && (int)GetField(again, "throttlePosition") == 10);
			SetField(again, "m_bankAngle", 0);

			SetField(again, "afterburnersActive", true); // from a full update
			WithSounds(again.move);
			Check("An afterburner the update says is lit is heard", (bool)GetField(again, "afterburnerHeard"));
			WithSounds(again.move);
			Check("and stays lit", (bool)GetField(again, "afterburnersActive"));
			SetField(again, "afterburnersActive", false);
			WithSounds(again.move);
			Check("and goes out when the pilot's does", !(bool)GetField(again, "afterburnerHeard"));

			SetField(again, "throttlePosition", 0);
			WithSounds(again.move);
			Check("When the pilot's engine stops, the copy's does", (bool)GetField(again, "enginesOff"), "idle is " + GetField(again, "m_minThrottlePosition"));
			SetField(again, "throttlePosition", 10);
			WithSounds(again.move);
			Check("and starts again with it", !(bool)GetField(again, "enginesOff"));

			WatchedCockpit(again);

			// L, then L back to the same jet before it moved.
			again.removeSpectator();
			again.setSpectator();
			WithSounds(again.move);
			WithSounds(again.move);
			Check("Leaving a jet and coming straight back keeps us in its cockpit", (bool)GetField(again, "autoPlayTarget"));
		}
		finally
		{
			Options.isPlayingOnline = wasOnline;
			Options.entryMode = 0;
			Client.hostStartedGame = wasStarted;
			SetStatic(typeof(Client), "live", false);
			Options.mode = oldMode;
			Mission.player = oldPlayer;
			SetStatic(typeof(Interaction), "currentTrack", null);
			SetStatic(typeof(Interaction), "trackedObject", null);
			NewGame();
		}
	}

	// Dec 2026 forum request: the watched pilot's cockpit, sent by their game and followed by the spectator's copy.
	static void WatchedCockpit(Aircraft copy)
	{
		// The pilot's end, over a real connection, so what is checked is what would be sent.
		System.Net.Sockets.TcpListener listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
		listener.Start();
		System.Net.Sockets.TcpClient near = new System.Net.Sockets.TcpClient();
		near.Connect((System.Net.IPEndPoint)listener.LocalEndpoint);
		System.Net.Sockets.TcpClient far = listener.AcceptTcpClient();
		listener.Stop();
		object oldClient = GetStatic(typeof(Client), "client"), oldFlags = GetStatic(typeof(Client), "m_messages"), oldLock = GetStatic(typeof(Client), "dataLocker");
		ISpeechBackend oldSpeech = PlatformServices.Speech;
		SapiSpeech.SpeechSource oldSource = SapiSpeech.source;
		bool oldRio = Options.playRIO, oldRealistic = Options.realisticFlight;
		TimedSpeech speech = new TimedSpeech();
		var watched = (System.Collections.Concurrent.ConcurrentDictionary<string, bool>)GetStatic(typeof(Client), "watchedJets");
		try
		{
			SetStatic(typeof(Client), "client", near);
			SetStatic(typeof(Client), "dataLocker", new object());
			SetStatic(typeof(Client), "m_messages", Client.LoginMessages.cockpit);
			PlatformServices.Speech = speech;
			SapiSpeech.setSource(SapiSpeech.SpeechSource.screenReader);

			// The pilot's own jet, in the pilot's own game.
			Aircraft pilot = NewComputerJet("Pilot");
			pilot.role = OnlineRole.sender;
			pilot.setID("pilot", true);
			SetField(pilot, "m_isAI", false);
			pilot.isOnRunway = false;
			pilot.z = 12000f;
			pilot.speed = 450f;
			pilot.virtualNoseAngle = 20;
			SetField(pilot, "m_bankAngle", -30);
			SetField(pilot, "throttlePosition", 60);
			SetField(pilot, "m_isLandingGearRetracted", true);
			SetField(pilot, "firstLaunch", false);
			pilot.rpm = 9000;
			pilot.weapon.weaponIndex = WeaponTypes.missile;
			WithSounds(() => Call(pilot, "loadSounds"));

			Call(pilot, "sendCockpit");
			Check("Nothing is sent while nobody watches", SentCockpits(far).Count == 0);
			watched["pilot"] = true;
			Call(pilot, "sendCockpit");
			List<byte[]> sent = SentCockpits(far);
			Check("A watched pilot's cockpit is sent", sent.Count == 1);
			CockpitState first = CockpitState.parse(sent[0]);
			Check("with what the pilot's jet is doing", first != null && first.nose == 20 && first.bank == -30 && first.weapon == (byte)WeaponTypes.missile && first.gearUp && first.altitude == 12000f && first.target == "-");

			// The spectator's copy follows it.
			int damage = copy.damage;
			copy.queueCockpit(sent[0]);
			WithSounds(copy.move);
			Check("The copy takes the pilot's nose, bank, throttle and weapon", copy.virtualNoseAngle == 20 && (int)GetField(copy, "m_bankAngle") == -30
				&& (int)GetField(copy, "throttlePosition") == 60 && copy.weapon.weaponIndex == WeaponTypes.missile);
			Check("and reads the pilot's fuel and rounds", Math.Abs(copy.getFuelWeight() - pilot.getFuelWeight()) < 1f
				&& (int)Call(copy, "ammunitionLeft") == pilot.weapon.ammunitionFor(WeaponTypes.missile));
			for (int i = 0; i < 20; i++)
				WithSounds(copy.move);
			Check("It doesn't bank or turn by itself between readings", (int)GetField(copy, "m_bankAngle") == -30 && copy.virtualNoseAngle == 20);

			// View, roll and gear.
			SetField(pilot, "m_POV", Aircraft.PointOfView.exterior);
			SetField(pilot, "m_isLandingGearRetracted", false);
			SetField(pilot, "m_bankAngle", 90);
			Call(pilot, "sendCockpit");
			WithSounds(() => Call(pilot, "roll"));
			SentCockpits(far);
			Call(pilot, "sendCockpit");
			copy.queueCockpit(SentCockpits(far)[0]);
			WithSounds(copy.move);
			Check("The spectator's view follows the pilot's", (Aircraft.PointOfView)GetField(copy, "m_POV") == Aircraft.PointOfView.exterior);
			Check("and the roll and the gear", GetField(copy, "rollState").ToString() == "aileronRoll" && !(bool)GetField(copy, "m_isLandingGearRetracted"));

			// Alarms that only the pilot's flying decides.
			CockpitState s = CockpitState.parse(sent[0]);
			s.lowSpeed = true;
			copy.queueCockpit(s.toBytes());
			WithSounds(copy.move);
			Check("The low speed alarm is the pilot's", (bool)Call(copy, "isPartialStallCondition"));

			// A dive close to the ground, guessed at between two readings.
			s.lowSpeed = false;
			s.nose = -80;
			s.quietHardDeck = true; // its spoken warning needs a real recording
			s.altitude = 30f;
			copy.queueCockpit(s.toBytes());
			for (int i = 0; i < 10; i++)
				WithSounds(copy.move);
			Check("A low dive doesn't crash the copy before the pilot", copy.damage == damage && copy.z >= 1f, copy.damage + " at " + copy.z);

			// The radio is shared whatever the pilot's own setting, and the spectator's setting decides.
			Options.playRIO = false;
			WithSounds(() => Call(pilot, "strike", false));
			sent = SentCockpits(far);
			byte kind = 0; string text = null; bool force = false;
			Check("A radio call is sent even with the pilot's own RIO off", sent.Count == 1 && CockpitState.tryParseEvent(sent[0], out kind, out text, out force) && kind == CockpitState.KindRadio && text.StartsWith("he5"), text);
			File.WriteAllBytes("s/" + text, new byte[0]);
			SetField(copy, "RIOMessage", null);
			copy.queueCockpit(sent[0]);
			WithSounds(copy.move);
			Check("A spectator with RIO off doesn't hear it", GetField(copy, "RIOMessage") == null);
			Options.playRIO = true;
			copy.queueCockpit(sent[0]);
			WithSounds(copy.move);
			Check("and one with RIO on does", GetField(copy, "RIOMessage") != null);

			// Speech for locking and its filters; readouts the pilot asks for aren't shared.
			SapiSpeech.setSource(SapiSpeech.SpeechSource.screenReader);
			speech.MillisecondsPerLine = 0;
			Call(pilot, "cycleLockKind", true);
			sent = SentCockpits(far);
			bool beep = false, said = false;
			foreach (byte[] d in sent)
				if (CockpitState.tryParseEvent(d, out kind, out text, out force))
				{
					beep |= kind == CockpitState.KindSound && text == "rad.wav";
					said |= kind == CockpitState.KindSpeech;
				}
			Check("Changing a lock filter sends its beep and its words", beep && said && sent.Count == 2, sent.Count + " sent");
			lock (speech.Said) speech.Said.Clear();
			foreach (byte[] d in sent)
				copy.queueCockpit(d);
			WithSounds(copy.move);
			Check("and the spectator hears the words", speech.Said.Count == 1 && !speech.Said[0].interrupt);
			Options.VoiceModes oldStatus = Options.statusVoiceMode;
			Options.statusVoiceMode = Options.VoiceModes.screenReader;
			try
			{
				Type status = typeof(Aircraft).GetNestedType("Status", BindingFlags.NonPublic);
				Call(pilot, "statusMode", Enum.Parse(status, "altimeter"), SapiSpeech.SpeakFlag.none);
				Check("The pilot reading an instrument isn't sent", SentCockpits(far).Count == 0);

				// The spectator's own readouts.
				lock (speech.Said) speech.Said.Clear();
				Call(copy, "statusMode", Enum.Parse(status, "fuel"), SapiSpeech.SpeakFlag.none);
				Check("The spectator can read the pilot's fuel", SapiSpeech.lastText == (int)pilot.getFuelWeight() + " pounds of fuel", SapiSpeech.lastText);
				s.target = "#99";
				s.targetText = "SAM site at 3 o'clock, 4 miles";
				copy.queueCockpit(s.toBytes());
				WithSounds(copy.move);
				Call(copy, "statusMode", Enum.Parse(status, "target"), SapiSpeech.SpeakFlag.none);
				Check("and a target only the pilot's game has", SapiSpeech.lastText == s.targetText, SapiSpeech.lastText);
				Check("Reading them sends nothing to the pilot", SentCockpits(far).Count == 0);

				copy.removeSpectator();
				WithSounds(copy.move);
				copy.setSpectator();
				WithSounds(copy.move);
				Check("Leaving forgets the cockpit", !(bool)GetProperty(copy, "followsCockpit") && copy.virtualNoseAngle == 0);
				Call(copy, "statusMode", Enum.Parse(status, "fuel"), SapiSpeech.SpeakFlag.none);
				Check("With an older game or server, fuel is said to be unknown", SapiSpeech.lastText.StartsWith("Not known"), SapiSpeech.lastText);
			}
			finally
			{
				Options.statusVoiceMode = oldStatus;
			}

			WatchedWeapons(pilot, copy, far);

			copy.queueCockpit(new byte[] { 0, 1, 2 });
			copy.queueCockpit(CockpitState.eventBytes(CockpitState.KindSound, "../secret.wav", true));
			copy.queueCockpit(CockpitState.eventBytes(CockpitState.KindSound, "nosuchsound.wav", true));
			WithSounds(copy.move);
			Check("Nonsense from another game is ignored", copy.damage == damage && !(bool)GetProperty(copy, "followsCockpit"));
			Interaction.removeFromObjectTable("pilot");
		}
		finally
		{
			watched.Clear();
			SetStatic(typeof(Client), "client", oldClient);
			SetStatic(typeof(Client), "m_messages", oldFlags);
			SetStatic(typeof(Client), "dataLocker", oldLock);
			PlatformServices.Speech = oldSpeech;
			SapiSpeech.setSource(oldSource);
			Options.playRIO = oldRio;
			Options.realisticFlight = oldRealistic;
			near.Close();
			far.Close();
		}
	}

	// Dec 2026 forum report: while watching, guns were heard but not missiles being fired or hitting.
	static void WatchedWeapons(Aircraft pilot, Aircraft copy, System.Net.Sockets.TcpClient far)
	{
		Options.Modes oldMode = Options.mode;
		Func<Aircraft, WeaponTypes, WeaponBase> fire = (jet, type) =>
		{
			WeaponBase w = null;
			jet.weapon.weaponIndex = type;
			WithSounds(() =>
			{
				jet.weapon.use(type, null, jet.weapon.firingRange);
				var all = (List<WeaponBase>)GetField(jet.weapon, "validWeaponsArray");
				w = all[all.Count - 1];
			});
			return w;
		};
		Func<List<byte[]>, bool, string> only = (list, placed) =>
		{
			string found = null;
			foreach (byte[] d in list)
				if (placed ? CockpitState.tryParsePlacedSound(d, out string file, out _, out _, out _)
					: CockpitState.tryParseEvent(d, out byte k, out file, out _) && k == CockpitState.KindSound)
					found = file;
			return found;
		};
		try
		{
			WeaponBase shot = fire(copy, WeaponTypes.missile);
			Check("A watched pilot's missile is heard from the cockpit", shot is Missile && shot.soundPath == "s/", shot.soundPath);
			copy.weapon.setAmmunitionFor(WeaponTypes.missile, 0);
			int before = ((List<WeaponBase>)GetField(copy.weapon, "validWeaponsArray")).Count;
			fire(copy, WeaponTypes.missile);
			Check("also after the pilot has rearmed", ((List<WeaponBase>)GetField(copy.weapon, "validWeaponsArray")).Count == before + 1
				&& copy.weapon.ammunitionFor(WeaponTypes.missile) == 0);
			copy.removeSpectator();
			WithSounds(copy.move);
			Check("and from outside once nobody watches", fire(copy, WeaponTypes.missile).soundPath == "s/a_");
			copy.setSpectator();
			WithSounds(copy.move);

			Options.mode = Options.Modes.onlineStrike;
			GuardTower tower = null;
			WithSounds(() => tower = new GuardTower(3f, 4f));
			tower.setID("tower", true);
			WeaponBase mine = fire(pilot, WeaponTypes.missile);
			SentCockpits(far);
			WithSounds(() => Call(mine, "playHit", tower, "m3-1.wav"));
			List<byte[]> sent = SentCockpits(far);
			Check("A hit on a strike target goes to those watching, with its place", sent.Count == 1
				&& CockpitState.tryParsePlacedSound(sent[0], out string file, out float x, out float y, out _) && file == "m3-1.wav" && x == 3f && y == 4f);
			File.WriteAllBytes("s/a_m3-1.wav", new byte[0]);
			copy.queueCockpit(sent[0]);
			WithSounds(copy.move);
			Check("and is played there", ((System.Collections.IDictionary)GetField(copy, "sharedSounds")).Contains("a_m3-1.wav"));

			WeaponBase theirs = null;
			WithSounds(() => { theirs = new Missile(tower.weapon); theirs.lockOn(pilot); theirs.use(); });
			Check("The tower firing at the pilot goes to them", only(SentCockpits(far), true) == "m1.wav");
			// Dec 2026 forum request: a missile coming at the pilot is heard on its way by those watching.
			Func<List<CockpitState.Flying>> inTheAir = () =>
			{
				Call(pilot, "shareFlyingSounds");
				List<CockpitState.Flying> last = null;
				foreach (byte[] d in SentCockpits(far))
					last = CockpitState.parseFlying(d) ?? last;
				return last;
			};
			theirs.setID("theirs", true);
			Check("A missile that isn't flying yet isn't passed on", inTheAir() == null);
			tower.x = 40f; tower.y = 40f; // nothing for it to hit
			theirs.x = 30f; theirs.y = 30f;
			WithSounds(theirs.onTick);
			var coming = inTheAir();
			Check("One on its way is, where it is now", coming != null && coming.Count == 1 && coming[0].file == "m2.wav" && coming[0].loops
				&& coming[0].x == theirs.x && coming[0].y == theirs.y && coming[0].z == theirs.z);
			var heard = (Dictionary<int, ExtendedAudioBuffer>)GetField(copy, "flyingSounds");
			byte[] update = CockpitState.flyingBytes(coming ?? new List<CockpitState.Flying>());
			copy.queueCockpit(update);
			WithSounds(copy.move);
			Check("The spectator hears it", heard.Count == 1 && DSound.isPlaying(heard[theirs.flightNumber]));
			SetField(copy, "flyingHeardAt", Environment.TickCount64 - 5000);
			WithSounds(copy.move);
			Check("until the pilot's game goes quiet", heard.Count == 0);
			copy.queueCockpit(update);
			WithSounds(copy.move);
			theirs.finished = true;
			var none = inTheAir();
			Check("or it is gone", heard.Count == 1 && none != null && none.Count == 0);
			copy.queueCockpit(CockpitState.flyingBytes(none ?? new List<CockpitState.Flying>()));
			WithSounds(copy.move);
			Check("and then stops", heard.Count == 0);
			Check("and nothing more is sent", inTheAir() == null);
			theirs.finished = false;
			Interaction.removeFromObjectTable("theirs");
			WithSounds(() => Call(theirs, "playHit", pilot, "m3-2.wav"));
			Check("and its hit", only(SentCockpits(far), false) == "m3-2.wav");
			WithSounds(() => Call(fire(copy, WeaponTypes.missile), "playHit", pilot, "m3-1.wav"));
			Check("but not another player's hit, which the server passes on", SentCockpits(far).Count == 0);
			WithSounds(() => { CruiseMissile c = new CruiseMissile(pilot.weapon); c.lockOn(tower); c.use(); });
			Check("A cruise missile at a strike target is heard too", only(SentCockpits(far), false) == "cr1.wav");
			Interaction.removeFromObjectTable("tower");
		}
		finally
		{
			Options.mode = oldMode;
		}
	}

	static object GetProperty(object o, string name)
	{
		return o.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(o);
	}

	/// <summary>The cockpit messages waiting at the other end, as the server would pass them on.</summary>
	static List<byte[]> SentCockpits(System.Net.Sockets.TcpClient far)
	{
		List<byte[]> found = new List<byte[]>();
		Thread.Sleep(50);
		BinaryReader r = new BinaryReader(far.GetStream());
		while (far.Available > 0)
		{
			byte[] packet = r.ReadBytes(r.ReadInt32());
			BinaryReader p = new BinaryReader(new MemoryStream(packet));
			if (p.ReadSByte() != 1 || p.ReadByte() != CSCommon.cmd_cockpit || p.ReadByte() != CSCommon.cockpit_data)
				continue;
			p.ReadString();
			found.Add(p.ReadBytes(p.ReadUInt16()));
		}
		return found;
	}

	/// <summary>
	/// A practice range target takes off from the runway by itself, climbs to just above the hard deck, cruises
	/// slowly, and never locks on or fires, with classic and with realistic flight.
	/// </summary>
	static void PracticeRangeTargets(bool realisticFlight)
	{
		Console.WriteLine("Practice range targets (" + (realisticFlight ? "realistic" : "classic") + " flight)");
		NewGame();
		AddPlayer();
		bool realistic = Options.realisticFlight;
		Options.realisticFlight = realisticFlight;
		Options.practiceRange = true;
		try
		{
			Aircraft target = NewComputerJet("f1");
			Check("The game counts this as the practice range", Options.isPracticeRange);
			float lowest = float.MaxValue, highest = 0f, fastest = 0f, slowest = float.MaxValue;
			bool lockedOn = false, everAirborne = false;
			int ticks = 0;
			string error;
			// About ten minutes of flight at the game's tick rate.
			int totalTicks = (int)(600000 / Common.intervalMS);
			bool ok = Finishes(() =>
			{
				for (ticks = 0; ticks < totalTicks; ticks++)
				{
					WithSounds(target.move);
					if (!target.isOnRunway)
						everAirborne = true;
					if (target.weapon.isValidLock())
						lockedOn = true;
					// Once it has had two minutes to get up there, it should stay up and slow.
					if (ticks * Common.intervalMS > 120000)
					{
						lowest = Math.Min(lowest, target.z);
						highest = Math.Max(highest, target.z);
						fastest = Math.Max(fastest, target.speed);
						slowest = Math.Min(slowest, target.speed);
					}
				}
			}, 120000, out error);
			Check("Ten minutes of flight run", ok, error + " after " + ticks + " ticks");
			Check("It takes off by itself", everAirborne);
			Check("It stays above the hard deck", lowest > 10000f, "lowest " + lowest);
			Check("It doesn't climb far above it", highest < 10000f + PracticeRange.HeightAboveDeck + 3000f, "highest " + highest);
			Check("It stays slow", fastest < PracticeRange.CruiseSpeed + 150f, "fastest " + fastest);
			Check("But never close to stalling", slowest > 250f, "slowest " + slowest);
			Check("It never locks on to anything", !lockedOn);
			Check("Its jet is still whole", target.damage > 0);
		}
		finally
		{
			Options.realisticFlight = realistic;
			Options.practiceRange = false;
		}
	}

	/// <summary>
	/// Computer jets in an offline race take off by themselves and fly the track without crashing, with classic and
	/// realistic flight. With realistic flight they used to lift off at 150 mph, stall and crash beside the runway.
	/// </summary>
	static void RacingComputerJets(bool realisticFlight)
	{
		Console.WriteLine("Racing computer jets (" + (realisticFlight ? "realistic" : "classic") + " flight)");
		NewGame();
		AddPlayer();
		bool realistic = Options.realisticFlight;
		Options.Modes mode = Options.mode;
		string track = Options.currentTrack;
		Options.realisticFlight = realisticFlight;
		Options.mode = Options.Modes.racing;
		Options.currentTrack = "builtin:01 Training Circuit.track";
		try
		{
			Aircraft racer = null;
			WithSounds(() => racer = new Aircraft(0, 1500, "r1", true, new Track(Options.currentTrack)));
			bool everAirborne = false;
			int turns = 0;
			float lowestAfterTakeoff = float.MaxValue;
			int ticks = 0;
			string error;
			// Four minutes of the race.
			int totalTicks = (int)(240000 / Common.intervalMS);
			bool ok = Finishes(() =>
			{
				for (ticks = 0; ticks < totalTicks && racer.damage > 0 && racer.cause == Interaction.Cause.none; ticks++)
				{
					object before = GetField(racer, "m_currentStraightaway");
					WithSounds(racer.move);
					if (!ReferenceEquals(before, GetField(racer, "m_currentStraightaway")))
						turns++;
					if (!racer.isOnRunway)
						everAirborne = true;
					if (ticks * Common.intervalMS > 60000)
						lowestAfterTakeoff = Math.Min(lowestAfterTakeoff, racer.z);
				}
			}, 120000, out error);
			Check("Four minutes of racing run", ok, error + " after " + ticks + " ticks");
			Check("The racer takes off", everAirborne);
			Check("It doesn't crash", racer.damage > 0, "cause " + racer.cause + " after " + (ticks * Common.intervalMS / 1000) + " s, height " + racer.z + ", speed " + racer.speed);
			Check("It climbs away from the ground", lowestAfterTakeoff > 1000f, "lowest " + lowestAfterTakeoff);
			Check("It races round the track", turns >= 3 || (byte)GetField(racer, "m_lap") > 1 || racer.cause == Interaction.Cause.finishedRace,
				turns + " straights done, lap " + GetField(racer, "m_lap"));
		}
		finally
		{
			Options.realisticFlight = realistic;
			Options.mode = mode;
			Options.currentTrack = track;
		}
	}

	/// <summary>
	/// A strike mission starts with the player's jet on the runway. Choppers start 1,000 feet below the player,
	/// which put them underground, so they crashed the moment the mission began.
	/// </summary>
	static void ChoppersWithThePlayerOnTheRunway()
	{
		Console.WriteLine("Choppers when the player is still on the runway");
		StrikeMissionSpec mission = StrikeMission.builtIn().Find(m => m.placements.Exists(p => p.kind == StrikeMissionSpec.Kind.chopper && !p.isWave));
		Check("A built-in mission has choppers", mission != null);
		if (mission == null)
			return;
		// The classic ones: RealisticChopperTests checks the others, which start low on purpose.
		mission = StrikeMissionSpec.parse(mission.toText(withRealistic: false));
		MethodInfo place = typeof(StrikeMission).GetMethod("place", BindingFlags.Static | BindingFlags.NonPublic);
		MethodInfo reset = typeof(StrikeMission).GetMethod("reset", BindingFlags.Static | BindingFlags.NonPublic);
		Options.strikeMission = true;
		StrikeMission.current = mission;
		try
		{
			// First pass makes any sound files the objects ask for.
			NewGame();
			AddPlayer();
			WithSounds(() => { reset.Invoke(null, null); foreach (StrikeMissionSpec.Placement p in mission.placements) place.Invoke(null, new object[] { Interaction.holderAt(0), p }); });
			NewGame();
			AddPlayer();
			Mission.player.z = 0f; // on the runway, as every strike mission starts
			Mission.player.damage = 1000;
			reset.Invoke(null, null);
			foreach (StrikeMissionSpec.Placement p in mission.placements)
				if (!p.isWave)
					place.Invoke(null, new object[] { Interaction.holderAt(0), p });
			List<Chopper> choppers = new List<Chopper>();
			foreach (Projector o in HolderObjects())
				if (o is Chopper)
					choppers.Add((Chopper)o);
			string error;
			bool ok = Finishes(() =>
			{
				for (int i = 0; i < 50; i++)
					foreach (Chopper c in choppers)
						WithSounds(c.move);
			}, 20000, out error);
			Check("Choppers fly their first moves", ok, error);
			int whole = 0;
			float lowest = float.MaxValue;
			foreach (Chopper c in choppers)
			{
				if (c.damage > 0 && c.cause == Interaction.Cause.none && !c.isProjectorStopped)
					whole++;
				lowest = Math.Min(lowest, c.z);
			}
			Check("None of them is destroyed", choppers.Count > 0 && whole == choppers.Count, whole + " of " + choppers.Count);
			Check("They are in the air", lowest >= 1000f, "lowest " + lowest);
		}
		finally
		{
			Options.strikeMission = false;
			StrikeMission.current = null;
		}
	}

	/// <summary>
	/// Forum report, Dec 2026: online, after the first LTS tag no target could be tagged again, even once the tagged
	/// jet was shot down.
	/// </summary>
	static void LtsTags()
	{
		Console.WriteLine("LTS tags");
		NewGame();
		AddPlayer();
		Aircraft shooter = NewComputerJet("f1"), first = NewComputerJet("f2"), second = NewComputerJet("f3");
		foreach (Aircraft j in new[] { shooter, first, second }) { j.z = 5000f; j.damage = 1000; }
		first.x = 0.001f; first.y = 0.001f; second.x = 0.002f; second.y = 0.002f;
		shooter.weapon.addValidIndex(WeaponTypes.laserCannonSystem);
		shooter.weapon.setAmmunitionFor(WeaponTypes.laserCannonSystem, 10);
		shooter.weapon.lCSTarget = first;
		Check("A tag on a jet in the game stands", shooter.weapon.lCSTarget == first);
		// use() only returns an id online, so count the beams in flight instead.
		FieldInfo beams = typeof(Weapons).GetField("m_LTSCount", BindingFlags.Instance | BindingFlags.NonPublic);
		WithSounds(() => shooter.weapon.use(WeaponTypes.laserCannonSystem, first, shooter.weapon.firingRange));
		Check("The tagged jet can't be tagged a second time", (byte)beams.GetValue(shooter.weapon) == 0);
		WithSounds(() => shooter.weapon.use(WeaponTypes.laserCannonSystem, second, shooter.weapon.firingRange));
		Check("A different jet can be tagged", (byte)beams.GetValue(shooter.weapon) == 1);
		shooter.weapon.lCSTarget = first;
		first.damage = 0;
		Check("A tag ends when the tagged jet is shot down", shooter.weapon.lCSTarget == null);
		first.damage = 1000;
		Check("and stays ended if that jet comes back", shooter.weapon.lCSTarget == null);
		Check("A tag on a jet that isn't in the game doesn't stand", !Weapons.tagStillCounts(first, null));
	}

	/// <summary>
	/// Reported Dec 2026: with the cruise missile chosen, the solid tone went on after switching to a target that wasn't
	/// tagged, and the missile flew to the one that was. It also went on while the tower called the player in to land.
	/// </summary>
	static void LockTone()
	{
		Console.WriteLine("The lock tone");
		string ld1 = Path.Combine("s", "n", "ld1.ogg");
		bool wasACB = Common.ACBMode;
		try
		{
			NewGame();
			AddPlayer();
			string stand = Mission.player.id;
			Aircraft me = NewComputerJet("me"), first = NewComputerJet("f1"), second = NewComputerJet("f2");
			SetField(me, "m_isAI", false);
			Mission.player = me;
			Interaction.removeFromObjectTable(stand);
			WithSounds(() => Call(me, "loadSounds"));
			foreach (Aircraft j in new[] { me, first, second }) { j.z = 15000f; j.damage = 1000; j.isOnRunway = false; }
			me.x = 0f; me.y = 0f; me.direction = 0;
			first.x = 0f; first.y = 6f;
			second.x = 0f; second.y = 8f;
			Func<bool> solid = () => { Call(me, "targetSolution"); return Playing(me, "targetSolutionSound3"); };
			me.weapon.weaponIndex = WeaponTypes.cruiseMissile;
			me.weapon.lockIndex = first.id;
			Check("No cruise missile tone without a tag", !solid());
			me.weapon.lCSTarget = first;
			Check("A solid tone for the tagged target", solid());
			me.weapon.lockIndex = second.id;
			Check("It stops when switching to a target that isn't tagged", !solid());
			WithSounds(() => Call(me, "fireWeapon"));
			Check("and the cruise missile doesn't fire", !me.weapon.cruiseMissileInFlight());
			Check("The tag is remembered", me.weapon.lCSTarget == first);
			me.weapon.lockIndex = first.id;
			Check("Switching back brings the tone back", solid());
			first.y = 31f;
			Check("but not out of range", !solid());
			first.y = 6f;
			WithSounds(() => Call(me, "fireWeapon"));
			WithSounds(() => Call(me, "fireWeapon")); // again, in case the first try stopped to make a sound file
			Check("and the cruise missile fires", me.weapon.cruiseMissileInFlight());

			// The tower's call to land, one time in three when the last jet of a death match goes down.
			Common.ACBMode = false;
			Interaction.removeFromObjectTable(second.id);
			WithSounds(() => Mission.landingBeacon = new LandingBeacon());
			Directory.CreateDirectory(Path.GetDirectoryName(ld1));
			File.WriteAllBytes(ld1, new byte[0]); // no recording here, so the call ends in an error once it is reached
			bool called = false, quiet = false;
			for (int i = 0; i < 200 && !called; i++)
			{
				solid();
				try
				{
					Call(first, "blockKill");
				}
				catch (TargetInvocationException)
				{
					called = true;
					quiet = !Playing(me, "targetSolutionSound3");
				}
			}
			Check("The tone is silent while the tower calls you in to land", called && quiet, "called " + called + ", " + Interaction.length + " objects");
		}
		finally
		{
			Common.ACBMode = wasACB;
			Mission.landingBeacon = null;
			File.Delete(ld1);
		}
	}

	/// <summary>
	/// Forum report, Dec 2026: a custom mission's choppers, placed 50 miles out, appeared right on top of the players.
	/// A chasing chopper 20 or more miles away used to be moved to a random spot between it and the player.
	/// </summary>
	static void FarChopperStaysWherePlaced()
	{
		Console.WriteLine("A far chopper in a strike mission");
		MethodInfo place = typeof(StrikeMission).GetMethod("place", BindingFlags.Static | BindingFlags.NonPublic);
		MethodInfo reset = typeof(StrikeMission).GetMethod("reset", BindingFlags.Static | BindingFlags.NonPublic);
		Options.strikeMission = true;
		try
		{
			StrikeMissionSpec m = StrikeMissionSpec.parse("name: Far\ngoal: destroy\nchopper: course 0, 50 miles, count 2, spread 1\n");
			StrikeMission.current = m;
			NewGame();
			AddPlayer();
			WithSounds(() => { reset.Invoke(null, null); foreach (StrikeMissionSpec.Placement p in m.placements) place.Invoke(null, new object[] { Interaction.holderAt(0), p }); });
			NewGame();
			AddPlayer();
			Mission.player.z = 0f; // on the runway
			Mission.player.damage = 1000000;
			reset.Invoke(null, null);
			foreach (StrikeMissionSpec.Placement p in m.placements)
				WithSounds(() => place.Invoke(null, new object[] { Interaction.holderAt(0), p }));
			List<Chopper> choppers = new List<Chopper>();
			foreach (Projector o in HolderObjects())
				if (o is Chopper)
					choppers.Add((Chopper)o);
			Check("The test mission has two choppers", choppers.Count == 2, choppers.Count + " choppers");
			string error;
			bool ok = Finishes(() =>
			{
				for (int i = 0; i < 50; i++) // 5 seconds
					foreach (Chopper c in choppers)
						WithSounds(c.move);
			}, 20000, out error);
			Check("They fly their first moves", ok, error);
			double nearest = double.MaxValue;
			foreach (Chopper c in choppers)
				nearest = Math.Min(nearest, Degrees.getDistanceBetween(c.x, c.y, Mission.player.x, Mission.player.y));
			Check("After 5 seconds they are still about 50 miles away", nearest > 45, "nearest " + nearest.ToString("0.0") + " miles");
		}
		finally
		{
			Options.strikeMission = false;
			StrikeMission.current = null;
		}
	}

	/// <summary>
	/// Forum reports, Dec 2026: the engine sounded the same on the runway as at top speed; strike-mission choppers
	/// flew away from the player below 10,000 ft; strike-mission tanks used up their 10 shells in about 20 seconds;
	/// classic-flight missiles had to be aimed within half a degree at a SAM 15 miles away.
	/// </summary>
	static void ForumReportFixes()
	{
		Console.WriteLine("Forum report fixes");
		// The engine pitch is the original one again (players preferred it), and so are classic missiles at ground targets.
		Check("The refueler can be called 7 times", Aircraft.MaxRefuelCalls == 7);

		bool oldRealistic = Options.realisticFlight;
		Options.realisticFlight = false;
		MethodInfo place = typeof(StrikeMission).GetMethod("place", BindingFlags.Static | BindingFlags.NonPublic);
		MethodInfo reset = typeof(StrikeMission).GetMethod("reset", BindingFlags.Static | BindingFlags.NonPublic);
		Options.strikeMission = true;
		try
		{
			// A patrolling tank and a chopper, with the player 3 miles off, low, and behind the chopper.
			StrikeMissionSpec m = StrikeMissionSpec.parse("name: Forum\ngoal: destroy\ntank: course 0, 3 miles, count 1, spread 0, patrol 2\nchopper: course 0, 4 miles, count 1, spread 0\n");
			StrikeMission.current = m;
			NewGame();
			AddPlayer();
			WithSounds(() => { reset.Invoke(null, null); foreach (StrikeMissionSpec.Placement p in m.placements) place.Invoke(null, new object[] { Interaction.holderAt(0), p }); });
			NewGame();
			AddPlayer();
			Mission.player.x = 0f; Mission.player.y = 0f; Mission.player.z = 3000f;
			Mission.player.damage = 1000000;
			reset.Invoke(null, null);
			foreach (StrikeMissionSpec.Placement p in m.placements)
				WithSounds(() => place.Invoke(null, new object[] { Interaction.holderAt(0), p }));
			StrikeMission.startClock();
			Tank tank = null;
			Chopper chopper = null;
			foreach (Projector o in HolderObjects())
			{
				if (o is Tank) tank = (Tank)o;
				if (o is Chopper) chopper = (Chopper)o;
			}
			Check("The test mission has a tank and a chopper", tank != null && chopper != null);
			if (tank == null || chopper == null)
				return;
			Check("A strike mission's tank has endless shells", tank.weapon.hasInfiniteAmmunition(WeaponTypes.tankMissile) && tank.fireChance == Tank.StrikeFireChance);
			bool chased = false;
			string error;
			bool ok = Finishes(() =>
			{
				int ticks = (int)(60000 / Common.intervalMS);
				for (int t = 0; t < ticks; t++)
				{
					foreach (Projector o in HolderObjects())
						WithSounds(o.move);
					StrikeMission.tick();
					if (!chased && chopper.weapon.isValidLock()
						&& Degrees.getDifference(chopper.direction, Degrees.GetDegreesBetween(chopper.x, chopper.y, Mission.player.x, Mission.player.y)) <= 60)
						chased = true;
				}
			}, 120000, out error);
			Check("A minute of the mission runs without an error", ok, error);
			Check("The tank still has shells after a minute in range", tank.weapon.hasInfiniteAmmunition(WeaponTypes.tankMissile));
			Check("The chopper turns round to chase the player below the hard deck", chased, "direction " + chopper.direction + ", height " + chopper.z);
		}
		finally
		{
			Options.strikeMission = false;
			StrikeMission.current = null;
		}

		// Outside strike missions a tank keeps the original 10 shells.
		Tank story = null;
		WithSounds(() => story = new Tank());
		Check("Outside strike missions a tank still has 10 shells", story.weapon.ammunitionFor(WeaponTypes.tankMissile) == 10 && story.fireChance == 5);

		// Classic-flight missiles: one at a SAM 30 degrees off the jet's nose steers to it; one at a jet flies straight.
		NewGame();
		AddPlayer();
		Aircraft jet = NewComputerJet("f1");
		jet.x = 0f; jet.y = 0f; jet.z = 5000f; jet.direction = 0;
		SAM sam = null;
		WithSounds(() => sam = new SAM(5f, 8.66f)); // 10 miles off, 30 degrees right
		Missile atSam = null;
		WithSounds(() => { atSam = new Missile(jet.weapon); atSam.lockOn(sam); atSam.use(); atSam.onTick(); });
		Check("A classic missile at a SAM flies where it was aimed, as in the original", atSam.direction == 0, "heading " + atSam.direction);
		Aircraft other = NewComputerJet("f2");
		other.x = 5f; other.y = 8.66f; other.z = 5000f;
		Missile atJet = null;
		WithSounds(() => { atJet = new Missile(jet.weapon); atJet.lockOn(other); atJet.use(); atJet.onTick(); });
		Check("A missile at a jet still flies where it was aimed", atJet.direction == 0, "heading " + atJet.direction);

		// "Missile guidance: heat-seeking" (classic flight): a locked missile turns toward its target, a little each
		// tick, jets and ground targets alike. Training keeps straight missiles; online the game's setting applies.
		bool oldSeek = Options.heatSeekingMissiles;
		Options.heatSeekingMissiles = true;
		Missile seeker = null;
		WithSounds(() => { seeker = new Missile(jet.weapon); seeker.lockOn(other); seeker.use(); });
		int startHeading = seeker.direction;
		for (int i = 0; i < 20; i++)
			WithSounds(seeker.onTick);
		Check("A heat-seeking missile turns toward a jet 30 degrees off the nose", Degrees.getDifference(seeker.direction, 30) < Degrees.getDifference(startHeading, 30) && seeker.direction != 0, "heading " + startHeading + " then " + seeker.direction);
		// Seeker cone (forum report: missiles chased jets too well): a jet that turns hard enough to get more than
		// 15 degrees off the missile's nose shakes it off for good; a ground target never does (it was 45 until the
		// forum found missiles still too hard to dodge).
		Check("A target 15 degrees off the nose is inside the seeker cone", Missile.seekerHolds(15f) && Missile.seekerHolds(-15f));
		Check("A target 20 degrees off the nose is outside it", !Missile.seekerHolds(20f) && !Missile.seekerHolds(-20f));
		Missile chaser = null;
		other.x = 1f; other.y = 10f; // about 6 degrees off the nose
		WithSounds(() => { chaser = new Missile(jet.weapon); chaser.lockOn(other); chaser.use(); });
		for (int i = 0; i < 3; i++)
			WithSounds(chaser.onTick);
		Check("The missile still has the jet while it is ahead", !chaser.lostTarget);
		// The jet breaks hard: now it is square off the missile's left side.
		int nose = chaser.direction;
		other.x = chaser.x - 3f; other.y = chaser.y;
		WithSounds(chaser.onTick);
		int afterBreak = chaser.direction;
		for (int i = 0; i < 10; i++)
			WithSounds(chaser.onTick);
		Check("A hard break shakes the missile off", chaser.lostTarget);
		Check("The missile then flies on straight", chaser.direction == afterBreak && afterBreak == nose, "heading " + nose + ", " + afterBreak + ", " + chaser.direction);
		other.x = chaser.x + 1f; other.y = chaser.y + 5f; // back in front: the lock stays lost
		WithSounds(chaser.onTick);
		Check("It doesn't pick the jet up again", chaser.lostTarget && chaser.direction == afterBreak);
		Mission.player.x = 50f; Mission.player.y = 50f; // out of the way: the missile flies at ground level here
		SAM site = null;
		WithSounds(() => site = new SAM(5f, 8.66f));
		Missile atSite = null;
		WithSounds(() => { atSite = new Missile(jet.weapon); atSite.lockOn(site); atSite.use(); });
		for (int i = 0; i < 3; i++)
			WithSounds(atSite.onTick);
		int siteNose = atSite.direction;
		site.x = atSite.x - 3f; site.y = atSite.y;
		for (int i = 0; i < 5; i++)
			WithSounds(atSite.onTick);
		Check("A missile at a ground target keeps steering however far off it is", !atSite.lostTarget && atSite.direction != siteNose, "heading " + siteNose + " then " + atSite.direction);
		Options.Modes oldMode = Options.mode;
		Options.mode = Options.Modes.training;
		Check("Training keeps straight missiles", !Options.missilesSeekHeat);
		Options.mode = oldMode;
		Options.heatSeekingMissiles = false;
		Check("Missile guidance is straight by default (the original)", !Options.missilesSeekHeat);
		Options.heatSeekingMissiles = oldSeek;

		// Radar stations: they fire at any height and aim where the jet will be.
		Check("A radar aims straight at a jet that isn't moving", RadarTower.aimAt(0f, 0f, 5f, 8.66f, 0, 0f, 1500f) == 30);
		int lead = RadarTower.aimAt(0f, 0f, 0f, 10f, 90, 500f, 1500f);
		Check("A radar leads a jet crossing in front of it", lead > 10 && lead < 30, "heading " + lead);
		Check("A radar aims straight at a jet it can't catch", RadarTower.aimAt(0f, 0f, 0f, 10f, 0, 3000f, 1500f) == 0);
		// Ground missiles climb toward a jet at a limited rate instead of jumping to its height (instant hits).
		Check("A ground missile climbs only part of the way in one tick", GroundMissiles.climbToward(0f, 20000f, Common.interval) == GroundMissiles.ClimbFeetPerSecond * Common.interval);
		Check("A ground missile stops at the jet's height", GroundMissiles.climbToward(19900f, 20000f, Common.interval) == 20000f);
		Check("A ground missile dives toward a lower jet", GroundMissiles.climbToward(5000f, 0f, Common.interval) < 5000f);
		Check("A ground site can't reach a jet nearly overhead", !GroundMissiles.canReach(0.5f, 20000f, RadarTower.MissileSpeed));
		Check("A ground site can reach a jet a few miles away", GroundMissiles.canReach(5f, 20000f, RadarTower.MissileSpeed));
		Check("A ground site reaches a jet at its own height anywhere", GroundMissiles.canReach(0.1f, 0f, RadarTower.MissileSpeed));
		RadarTower radar = null;
		WithSounds(() => radar = new RadarTower(0f, 0f, false));
		Check("A radar's missiles reach a jet far above it", radar.weapon.firingRange.verticalDistance >= 40000f);
		NewGame();
		AddPlayer();
		Mission.player.x = 3f; Mission.player.y = 4f; Mission.player.z = 20000f;
		Mission.player.damage = 1000000;
		WithSounds(() => radar = new RadarTower(0f, 0f, false));
		int before = radar.weapon.ammunitionFor(WeaponTypes.missile);
		for (int i = 0; i < 400 && radar.weapon.ammunitionFor(WeaponTypes.missile) == before; i++)
			WithSounds(radar.move);
		Check("A radar fires at a jet 20,000 feet up", radar.weapon.ammunitionFor(WeaponTypes.missile) < before, "missiles " + before + " then " + radar.weapon.ammunitionFor(WeaponTypes.missile));
		Check("It turned toward the jet to fire", Degrees.getDifference(radar.direction, Degrees.GetDegreesBetween(0f, 0f, 3f, 4f)) <= 2, "heading " + radar.direction);

		// The combat log (Dec 2026): hits the player deals and takes are written down as the weapons report them.
		NewGame();
		AddPlayer();
		Mission.player.damage = 1000;
		RadarTower logged = null;
		WithSounds(() => logged = new RadarTower(0f, 0f, false));
		logged.damage = 300;
		CombatRecorder.begin();
		Check("The combat log starts empty", CombatLog.isEmpty);
		WithSounds(() => Mission.player.weapon.eventHit(null, logged, 120, WeaponTypes.missile));
		WithSounds(() => logged.weapon.eventHit(null, Mission.player, 50, WeaponTypes.missile));
		WithSounds(() => Mission.player.weapon.eventHit(null, logged, 100000, WeaponTypes.cruiseMissile));
		List<string> logDealt = CombatLog.damageLines(CombatLog.DamageView.dealt), logTaken = CombatLog.damageLines(CombatLog.DamageView.taken);
		Check("A hit by the player is in the damage dealt list", logDealt.Count == 2 && logDealt[1].Contains("You hit") && logDealt[1].Contains("with a missile for 120."), String.Join(" | ", logDealt));
		Check("A kill is written with the damage the target had left", logDealt.Count == 2 && logDealt[0].Contains("with a cruise missile for 180, destroyed."), String.Join(" | ", logDealt));
		Check("A hit on the player is in the damage taken list", logTaken.Count == 1 && logTaken[0].Contains("hit you with a missile for 50."), String.Join(" | ", logTaken));
		Check("The player's kill is counted", CombatLog.killers().Count == 1 && CombatLog.killers()[0].Key == "You" && CombatLog.killers()[0].Value == 1 && CombatLog.killLines("You").Count == 1,
			String.Join(" | ", CombatLog.killLines("You")));
		Check("The log's first line says what was flown", CombatLog.header.Length > 0, CombatLog.header);

		// Cruise missiles: the player can have one in flight at a time (as the manual says), and so can a computer jet.
		NewGame();
		Aircraft me = NewComputerJet("me");
		Mission.player = me; // the rule follows whichever jet is the player's
		me.x = 0f; me.y = 0f; me.z = 10000f; me.direction = 0;
		Aircraft foe = NewComputerJet("f1");
		foe.x = 0f; foe.y = 10f; foe.z = 10000f;
		BPCSharedComponent.VectorCalculation.Range cruiseRange = new BPCSharedComponent.VectorCalculation.Range(30f, 1000f);
		Aircraft warm = NewComputerJet("warm"); // first launch makes any sound files the missile asks for
		warm.weapon.weaponIndex = WeaponTypes.cruiseMissile;
		WithSounds(() => warm.weapon.use(WeaponTypes.cruiseMissile, foe, cruiseRange));
		me.weapon.weaponIndex = WeaponTypes.cruiseMissile;
		foe.weapon.weaponIndex = WeaponTypes.cruiseMissile;
		int cruiseBefore = me.weapon.ammunitionFor(WeaponTypes.cruiseMissile);
		WithSounds(() => { me.weapon.use(WeaponTypes.cruiseMissile, foe, cruiseRange); me.weapon.use(WeaponTypes.cruiseMissile, foe, cruiseRange); });
		Check("The player can't fire a second cruise missile while one is flying", me.weapon.ammunitionFor(WeaponTypes.cruiseMissile) == cruiseBefore - 1, cruiseBefore + " then " + me.weapon.ammunitionFor(WeaponTypes.cruiseMissile));
		Check("The player's cruise missile counts as in flight", me.weapon.cruiseMissileInFlight());
		int foeBefore = foe.weapon.ammunitionFor(WeaponTypes.cruiseMissile);
		WithSounds(() => { foe.weapon.use(WeaponTypes.cruiseMissile, me, cruiseRange); foe.weapon.use(WeaponTypes.cruiseMissile, me, cruiseRange); });
		Check("A computer jet has one cruise missile in flight at a time too", foe.weapon.cruiseMissileInFlight() && countCruise(foe.weapon) == 1, "in flight " + countCruise(foe.weapon) + ", rounds " + foeBefore + " then " + foe.weapon.ammunitionFor(WeaponTypes.cruiseMissile));
		JuliusAircraft julius = null;
		WithSounds(() => julius = new JuliusAircraft(0f, 20f));
		julius.z = 10000f;
		julius.weapon.weaponIndex = WeaponTypes.cruiseMissile;
		WithSounds(() => { julius.weapon.use(WeaponTypes.cruiseMissile, me, cruiseRange); julius.weapon.use(WeaponTypes.cruiseMissile, me, cruiseRange); });
		Check("Julius has one cruise missile in flight at a time too", julius.weapon.cruiseMissileInFlight() && countCruise(julius.weapon) == 1, "in flight " + countCruise(julius.weapon));
		Options.realisticFlight = oldRealistic;
	}

	/// <summary>
	/// Calls for help (Dec 2026, balancing): a patrol in a group sees the pilot, and the group's other patrols, far
	/// out of sight, leave their squares for the pilot once their rank's response time is up: the ace first, the
	/// rookie last. A patrol that isn't in the group stays where it is.
	/// </summary>
	static void StrikeGroupCalls()
	{
		Console.WriteLine("Strike group calls for help");
		bool oldRealistic = Options.realisticFlight;
		Options.realisticFlight = false;
		MethodInfo place = typeof(StrikeMission).GetMethod("place", BindingFlags.Static | BindingFlags.NonPublic);
		MethodInfo reset = typeof(StrikeMission).GetMethod("reset", BindingFlags.Static | BindingFlags.NonPublic);
		MethodInfo look = typeof(StrikeMission).GetMethod("updateGroups", BindingFlags.Static | BindingFlags.NonPublic);
		Options.strikeMission = true;
		try
		{
			StrikeMissionSpec m = StrikeMissionSpec.parse("name: Calls\ngoal: destroy\n"
				+ "fighter: course 0, 40 miles, patrol 2, group 3\n"
				+ "fighter: course 0, 65 miles, patrol 2, ace, group 3\n"
				+ "fighter: course 0, 66 miles, patrol 2, rookie, group 3\n"
				+ "fighter: course 0, 67 miles, patrol 2, ace\n");
			StrikeMission.current = m;
			NewGame();
			AddPlayer();
			WithSounds(() => { reset.Invoke(null, null); foreach (StrikeMissionSpec.Placement p in m.placements) place.Invoke(null, new object[] { Interaction.holderAt(0), p }); });
			NewGame();
			AddPlayer();
			Mission.player.damage = 1000000;
			reset.Invoke(null, null);
			foreach (StrikeMissionSpec.Placement p in m.placements)
				WithSounds(() => place.Invoke(null, new object[] { Interaction.holderAt(0), p }));
			StrikeMission.startClock();
			Aircraft seer = null, ace = null, rookie = null, loner = null;
			foreach (Projector o in HolderObjects())
			{
				Aircraft a = o as Aircraft;
				if (a == null || !a.isAI)
					continue;
				if (a.strikeGroup == 0) loner = a;
				else if (a.pilotRank == PilotRank.ace) ace = a;
				else if (a.pilotRank == PilotRank.rookie) rookie = a;
				else seer = a;
			}
			Check("The patrols are there", seer != null && ace != null && rookie != null && loner != null);
			if (seer == null || ace == null || rookie == null || loner == null)
				return;
			long clock = 1000000;
			float px = 0f, py = 0f;
			Action<int> fly = seconds =>
			{
				int ticks = (int)(seconds * 1000 / Common.intervalMS);
				for (int t = 0; t < ticks; t++)
				{
					Mission.player.x = px; Mission.player.y = py; Mission.player.z = 12000f;
					if (t % 5 == 0)
						look.Invoke(null, new object[] { Mission.player, clock += 500 });
					foreach (Projector o in HolderObjects())
						WithSounds(o.move);
					StrikeMission.tick();
				}
			};
			string error;
			bool quiet = false;
			bool ok = Finishes(() =>
			{
				fly(20);
				quiet = seer.groupTarget == null && ace.groupTarget == null && rookie.groupTarget == null && !seer.isEngaged && !ace.isEngaged;
			}, 120000, out error);
			Check("Patrols in a group fly without an error", ok, error);
			Check("With the pilot far away, nobody is called", quiet);

			// The pilot comes within sight of the first patrol, 25 miles and more from the others.
			px = 1f; py = 34f;
			bool seerSaw = false, aceAt1 = true, aceAt4 = false, rookieAt4 = true, rookieAt12 = true, rookieAt18 = false, lonerWent = false;
			float aceStart = 0f, aceEnd = 0f;
			ok = Finishes(() =>
			{
				fly(1);
				seerSaw = ReferenceEquals(seer.groupTarget, Mission.player);
				aceAt1 = ace.groupTarget != null;
				aceStart = Degrees.getDistanceBetween(ace.x, ace.y, px, py);
				fly(3);
				aceAt4 = ReferenceEquals(ace.groupTarget, Mission.player);
				rookieAt4 = rookie.groupTarget != null;
				fly(8);
				rookieAt12 = rookie.groupTarget != null;
				fly(6);
				rookieAt18 = ReferenceEquals(rookie.groupTarget, Mission.player);
				fly(30);
				aceEnd = Degrees.getDistanceBetween(ace.x, ace.y, px, py);
				lonerWent = loner.isEngaged || loner.groupTarget != null;
			}, 120000, out error);
			Check("Answering a call runs without an error", ok, error);
			Check("The patrol that sees the pilot goes for them at once", seerSaw);
			Check("The ace, out of sight, hasn't answered after 1 second but has after 4", !aceAt1 && aceAt4);
			Check("The rookie hasn't answered after 4 or 12 seconds but has after 18", !rookieAt4 && !rookieAt12 && rookieAt18);
			Check("The ace has left its square and closed on the pilot", aceEnd < aceStart - 4f, "from " + aceStart + " to " + aceEnd + " miles");
			Check("A patrol that isn't in the group stays on its square", !lonerWent);
		}
		finally
		{
			Options.realisticFlight = oldRealistic;
			Options.strikeMission = false;
			StrikeMission.current = null;
		}
	}

	/// <summary>
	/// Group tactics (Dec 2026): a defensive group's fighters circle its SAM batteries, fight a pilot who comes near
	/// and go back when the pilot leaves; an offensive group's fighter stays over its tanks on the way to the carrier.
	/// </summary>
	static void StrikeGroupTactics(bool realistic)
	{
		String how = realistic ? " (realistic flight)" : " (classic flight)";
		Console.WriteLine("Strike group tactics" + how);
		bool oldRealistic = Options.realisticFlight;
		Options.realisticFlight = realistic;
		MethodInfo place = typeof(StrikeMission).GetMethod("place", BindingFlags.Static | BindingFlags.NonPublic);
		MethodInfo reset = typeof(StrikeMission).GetMethod("reset", BindingFlags.Static | BindingFlags.NonPublic);
		MethodInfo look = typeof(StrikeMission).GetMethod("updateGroups", BindingFlags.Static | BindingFlags.NonPublic);
		Options.strikeMission = true;
		try
		{
			// Group 1 guards two SAM batteries 40 miles north. Group 2's tank and fighter start 30 miles east and go for the carrier.
			StrikeMissionSpec m = StrikeMissionSpec.parse("name: Groups\ngoal: destroy\ngroup 1: defensive\ngroup 2: offensive, target carrier\n"
				+ "carrier: course 45, 60 miles\n"
				+ "sam: course 0, 40 miles, count 2, spread 1, group 1\nfighter: course 0, 42 miles, count 2, group 1\n"
				+ "tank: course 90, 30 miles, group 2\nfighter: course 90, 31 miles, group 2\n");
			StrikeMission.current = m;
			NewGame();
			AddPlayer();
			WithSounds(() => { reset.Invoke(null, null); foreach (StrikeMissionSpec.Placement p in m.placements) place.Invoke(null, new object[] { Interaction.holderAt(0), p }); });
			NewGame();
			AddPlayer();
			Mission.player.x = 0f; Mission.player.y = 0f; Mission.player.z = 12000f;
			Mission.player.damage = 1000000;
			reset.Invoke(null, null);
			foreach (StrikeMissionSpec.Placement p in m.placements)
				WithSounds(() => place.Invoke(null, new object[] { Interaction.holderAt(0), p }));
			StrikeMission.startClock();
			List<Aircraft> guards = new List<Aircraft>();
			Aircraft escort = null;
			Projector tank = null;
			foreach (Projector o in HolderObjects())
			{
				if (o is Aircraft a && a.isAI && a.strikeGroup == 1) guards.Add(a);
				if (o is Aircraft b && b.isAI && b.strikeGroup == 2) escort = b;
				if (o is Tank) tank = o;
			}
			Check("Every object got its group" + how, guards.Count == 2 && escort != null && tank != null && tank.strikeGroup == 2, guards.Count + " guards");
			if (guards.Count != 2 || escort == null || tank == null)
				return;
			Check("Aircraft got different numbers" + how, guards[0].strikeSlot != guards[1].strikeSlot && escort.strikeSlot != guards[0].strikeSlot);
			float tankStart = Degrees.getDistanceBetween(tank.x, tank.y, StrikeMission.missionCarrier.x, StrikeMission.missionCarrier.y);
			long clock = 1000000;
			// The game looks at its groups twice a second; the test's ticks run faster than the clock, so it does it by hand.
			Action<int> fly = seconds =>
			{
				int ticks = (int)(seconds * 1000 / Common.intervalMS);
				for (int t = 0; t < ticks; t++)
				{
					if (t % 5 == 0)
						look.Invoke(null, new object[] { Mission.player, clock += 500 });
					foreach (Projector o in HolderObjects())
						WithSounds(o.move);
					StrikeMission.tick();
				}
			};
			float furthestGuard = 0f, furthestEscort = 0f;
			bool foughtEarly = false;
			string error;
			bool ok = Finishes(() =>
			{
				for (int s = 0; s < 90; s++)
				{
					fly(1);
					foreach (Aircraft a in guards)
					{
						furthestGuard = Math.Max(furthestGuard, Degrees.getDistanceBetween(a.x, a.y, 0f, 40f));
						foughtEarly |= a.isGroupEngaged;
					}
					furthestEscort = Math.Max(furthestEscort, Degrees.getDistanceBetween(escort.x, escort.y, tank.x, tank.y));
				}
			}, 240000, out error);
			Check("A minute and a half with groups runs without an error" + how, ok, error);
			Check("The defensive group's fighters stay by their SAM batteries while the pilot is far away" + how, furthestGuard <= 8f && !foughtEarly, "furthest " + furthestGuard + " miles");
			Check("The defensive group's fighters keep flying" + how, guards.TrueForAll(a => a.speed > 100f && a.damage > 0), guards[0].speed + " and " + guards[1].speed + " mph");
			Check("The offensive group's fighter stays over its tank" + how, furthestEscort <= 9f, "furthest " + furthestEscort + " miles");
			Check("The offensive group's tank heads for the carrier" + how,
				Degrees.getDistanceBetween(tank.x, tank.y, StrikeMission.missionCarrier.x, StrikeMission.missionCarrier.y) < tankStart - 0.2f);

			// The pilot comes within 6 miles of the SAM batteries: the group sees them, and its fighters fight.
			Mission.player.x = 0f; Mission.player.y = 34f; Mission.player.z = guards[0].z;
			bool fought = false;
			ok = Finishes(() =>
			{
				for (int s = 0; s < 20 && !fought; s++)
				{
					fly(1);
					fought = guards.Exists(a => a.isGroupEngaged);
				}
			}, 120000, out error);
			Check("Flying with a pilot near the group runs without an error" + how, ok, error);
			Check("The defensive group's fighters fight a pilot who comes near" + how, fought);

			// The pilot leaves: they give up and go back to their SAM batteries.
			Mission.player.x = 0f; Mission.player.y = 0f;
			float end = float.MaxValue;
			ok = Finishes(() =>
			{
				fly(90);
				end = 0f;
				foreach (Aircraft a in guards)
					end = Math.Max(end, Degrees.getDistanceBetween(a.x, a.y, 0f, 40f));
			}, 240000, out error);
			Check("Flying back to the group runs without an error" + how, ok, error);
			Check("They give up when the pilot leaves, and go back to their SAM batteries" + how, guards.TrueForAll(a => !a.isGroupEngaged) && end <= 8f, "furthest " + end + " miles");
		}
		finally
		{
			Options.realisticFlight = oldRealistic;
			Options.strikeMission = false;
			StrikeMission.current = null;
		}
	}

	/// <summary>
	/// Mission editor orders for choppers and fighters (2026, forum request): a patrol keeps to its square while the
	/// player is far away and attacks when the player comes close; a fleeing aircraft runs from a close player.
	/// </summary>
	static void StrikeAircraftOrders(bool realistic)
	{
		String how = realistic ? " (realistic flight)" : " (classic flight)";
		Console.WriteLine("Strike aircraft orders" + how);
		bool oldRealistic = Options.realisticFlight;
		Options.realisticFlight = realistic;
		MethodInfo place = typeof(StrikeMission).GetMethod("place", BindingFlags.Static | BindingFlags.NonPublic);
		MethodInfo reset = typeof(StrikeMission).GetMethod("reset", BindingFlags.Static | BindingFlags.NonPublic);
		Options.strikeMission = true;
		try
		{
			// Patrols 40 miles north, a fleeing chopper and fighter 10 miles east of the player.
			StrikeMissionSpec m = StrikeMissionSpec.parse("name: Orders\ngoal: destroy\n"
				+ "chopper: course 0, 40 miles, patrol 5\nfighter: course 0, 45 miles, patrol 10\n"
				+ "chopper: course 90, 10 miles, flees\nfighter: course 90, 11 miles, flees\n");
			StrikeMission.current = m;
			NewGame();
			AddPlayer();
			WithSounds(() => { reset.Invoke(null, null); foreach (StrikeMissionSpec.Placement p in m.placements) place.Invoke(null, new object[] { Interaction.holderAt(0), p }); });
			NewGame();
			AddPlayer();
			Mission.player.x = 0f; Mission.player.y = 0f; Mission.player.z = 12000f;
			Mission.player.damage = 1000000;
			reset.Invoke(null, null);
			foreach (StrikeMissionSpec.Placement p in m.placements)
				WithSounds(() => place.Invoke(null, new object[] { Interaction.holderAt(0), p }));
			StrikeMission.startClock();
			List<Aircraft> patrols = new List<Aircraft>(), fleers = new List<Aircraft>();
			foreach (Projector o in HolderObjects())
				if (o is Aircraft a)
				{
					if (a.order == StrikeOrders.AircraftOrder.patrol) patrols.Add(a);
					if (a.order == StrikeOrders.AircraftOrder.flee) fleers.Add(a);
				}
			Check("The mission's aircraft got their orders" + how, patrols.Count == 2 && fleers.Count == 2, patrols.Count + " patrol, " + fleers.Count + " flee");
			if (patrols.Count != 2 || fleers.Count != 2)
				return;
			float[] patrolStartX = { patrols[0].x, patrols[1].x };
			float[] fleeStart = new float[2];
			for (int i = 0; i < 2; i++)
				fleeStart[i] = Degrees.getDistanceBetween(fleers[i].x, fleers[i].y, 0f, 0f);
			float closestPatrol = float.MaxValue;
			bool fled = false;
			string error;
			bool ok = Finishes(() =>
			{
				int ticks = (int)(90000 / Common.intervalMS);
				for (int t = 0; t < ticks; t++)
				{
					foreach (Projector o in HolderObjects())
						WithSounds(o.move);
					StrikeMission.tick();
					foreach (Aircraft a in patrols)
						closestPatrol = Math.Min(closestPatrol, Degrees.getDistanceBetween(a.x, a.y, 0f, 0f));
					foreach (Aircraft a in fleers)
						fled |= a.isFleeing;
				}
			}, 240000, out error);
			Check("A minute and a half runs without an error" + how, ok, error);
			Check("Patrols keep to their squares while the player is far away" + how, closestPatrol >= 25f, "closest " + closestPatrol + " miles");
			Check("Patrols fly their squares" + how, Math.Abs(patrols[0].x - patrolStartX[0]) > 1f || Math.Abs(patrols[1].x - patrolStartX[1]) > 1f
				|| patrols[0].y > 41f || patrols[1].y > 46f, patrols[0].x + "," + patrols[0].y + " and " + patrols[1].x + "," + patrols[1].y);
			Check("Fleeing aircraft run from the close player" + how, fled);
			for (int i = 0; i < 2; i++)
			{
				float now = Degrees.getDistanceBetween(fleers[i].x, fleers[i].y, 0f, 0f);
				Check("The fleeing " + (fleers[i] is Chopper ? "chopper" : "fighter") + " got further away" + how, now > fleeStart[i] + 1f, fleeStart[i] + " then " + now + " miles");
			}

			// Bring the player to a patrol: it attacks.
			Aircraft patrol = patrols[0];
			Mission.player.x = patrol.x + 3f; Mission.player.y = patrol.y;
			Mission.player.z = patrol.z;
			ok = Finishes(() =>
			{
				for (int t = 0; t < 20; t++)
				{
					WithSounds(patrol.move);
					StrikeMission.tick();
				}
			}, 60000, out error);
			Check("A patrol attacks when the player comes close" + how, ok && patrol.isEngaged, error);
		}
		finally
		{
			Options.strikeMission = false;
			StrikeMission.current = null;
			Options.realisticFlight = oldRealistic;
		}
	}

	/// <summary>
	/// Forum report: in "Defend the carrier" the fighters flew away from the fight, since they only spot the player
	/// within 10 miles and flew straight on until then. Now they head for the carrier (defend) or the player. The
	/// carrier is on the lock list, and the player's weapons won't fire at it.
	/// </summary>
	static void StrikeSeekersAndCarrier(bool realistic)
	{
		String how = realistic ? " (realistic flight)" : " (classic flight)";
		Console.WriteLine("Strike fighters find the fight" + how);
		bool oldRealistic = Options.realisticFlight;
		Options.realisticFlight = realistic;
		MethodInfo place = typeof(StrikeMission).GetMethod("place", BindingFlags.Static | BindingFlags.NonPublic);
		MethodInfo reset = typeof(StrikeMission).GetMethod("reset", BindingFlags.Static | BindingFlags.NonPublic);
		Options.strikeMission = true;
		try
		{
			foreach (bool defend in new[] { true, false })
			{
				StrikeMissionSpec m = StrikeMissionSpec.parse("name: Seek\ngoal: " + (defend ? "defend" : "destroy") + "\n"
					+ "carrier: course 45, 12 miles\nfighter: course 30, 25 miles\nchopper: course 10, 18 miles\n");
				StrikeMission.current = m;
				NewGame();
				AddPlayer();
				WithSounds(() => { reset.Invoke(null, null); foreach (StrikeMissionSpec.Placement p in m.placements) place.Invoke(null, new object[] { Interaction.holderAt(0), p }); });
				NewGame();
				AddPlayer();
				// The player is 20 miles south-east of the fighters' start, too far for them to lock on.
				Mission.player.x = 30f; Mission.player.y = 0f; Mission.player.z = 12000f;
				Mission.player.damage = 1000000;
				reset.Invoke(null, null);
				foreach (StrikeMissionSpec.Placement p in m.placements)
					WithSounds(() => place.Invoke(null, new object[] { Interaction.holderAt(0), p }));
				StrikeMission.startClock();
				Aircraft fighter = null;
				AircraftCarrier carrier = null;
				foreach (Projector o in HolderObjects())
				{
					if (o is Aircraft a && !(o is Chopper)) fighter = a;
					if (o is AircraftCarrier c) carrier = c;
				}
				String what = (defend ? " in a defend mission" : " in a destroy mission") + how;
				Check("The mission has its fighter and carrier" + what, fighter != null && carrier != null);
				if (fighter == null || carrier == null)
					continue;
				Check("The carrier is on the lock list" + what, carrier.showInList);
				float tx = defend ? carrier.x : Mission.player.x, ty = defend ? carrier.y : Mission.player.y;
				float before = Degrees.getDistanceBetween(fighter.x, fighter.y, tx, ty);
				float closest = before;
				string error;
				bool ok = Finishes(() =>
				{
					int ticks = (int)(90000 / Common.intervalMS);
					for (int t = 0; t < ticks; t++)
					{
						foreach (Projector o in HolderObjects())
							if (!(o is AircraftCarrier))
								WithSounds(o.move);
						StrikeMission.tick();
						closest = Math.Min(closest, Degrees.getDistanceBetween(fighter.x, fighter.y, tx, ty));
					}
				}, 240000, out error);
				Check("A minute and a half runs without an error" + what, ok, error);
				Check("The fighter heads for " + (defend ? "the carrier" : "the player") + what, closest < before - 5f, before + " then closest " + closest + " miles");
			}

			// A mission with a refueler and carrier landing (Dec 2026): the refueler waits out of sight, comes when called.
			{
				StrikeMissionSpec m = StrikeMissionSpec.parse("name: Served\ngoal: destroy\nrefuels: 2\ncarrier landing: yes\n"
					+ "carrier: course 45, 12 miles\nsam: course 30, 25 miles\n");
				StrikeMission.current = m;
				MethodInfo addServices = typeof(StrikeMission).GetMethod("addServices", BindingFlags.Static | BindingFlags.NonPublic);
				NewGame();
				AddPlayer();
				Mission.player.x = 30f; Mission.player.y = 10f; Mission.player.z = 12000f;
				Mission.player.damage = 1000000;
				reset.Invoke(null, null);
				foreach (StrikeMissionSpec.Placement p in m.placements)
					WithSounds(() => place.Invoke(null, new object[] { Interaction.holderAt(0), p }));
				WithSounds(() => addServices.Invoke(null, new object[] { Interaction.holderAt(0) }));
				MidAirRefueler r = Mission.refueler;
				Check("The mission has a refueler" + how, r != null);
				if (r != null)
				{
					Check("The refueler is off the lock list until called" + how, !r.showInList);
					Check("Refueler calls are open" + how, StrikeMission.canCallRefueler);
					Check("Shift+F says 2 calls are left at the start" + how, StrikeMission.refuelerCallsLeft(0) == 2);
					Check("The carrier can be landed on" + how, StrikeMission.canLandOnCarrier);
					WithSounds(r.call);
					Check("A called refueler is on the lock list" + how, r.showInList);
					float before = Degrees.getDistanceBetween(r.x, r.y, Mission.player.x, Mission.player.y);
					string error;
					bool ok = Finishes(() =>
					{
						int ticks = (int)(30000 / Common.intervalMS);
						for (int t = 0; t < ticks; t++)
							WithSounds(r.move);
					}, 120000, out error);
					Check("A called refueler flies without an error" + how, ok, error);
					Check("A called refueler heads for the player" + how,
						Degrees.getDistanceBetween(r.x, r.y, Mission.player.x, Mission.player.y) < before - 3f);
					Mission.refuelCount = 2;
					Check("No calls are left after the mission's refuels" + how, !StrikeMission.canCallRefueler);
					Check("Shift+F says 0 calls are left after them" + how, StrikeMission.refuelerCallsLeft(Mission.refuelCount) == 0);
				}
				Mission.refueler = null;
				Mission.refuelCount = 0;
			}

			// The player's weapons don't fire at their own carrier.
			NewGame();
			Aircraft me = NewComputerJet("me");
			Mission.player = me;
			AircraftCarrier own = null;
			WithSounds(() => own = new AircraftCarrier(1f, 1f));
			me.weapon.weaponIndex = WeaponTypes.missile;
			int missiles = me.weapon.ammunitionFor(WeaponTypes.missile);
			string fired = "x";
			WithSounds(() => fired = me.weapon.use(WeaponTypes.missile, own, new BPCSharedComponent.VectorCalculation.Range(15f, 300f)));
			Check("The player's missile won't fire at their own carrier" + how, fired == null && me.weapon.ammunitionFor(WeaponTypes.missile) == missiles, missiles + " then " + me.weapon.ammunitionFor(WeaponTypes.missile));
		}
		finally
		{
			Options.strikeMission = false;
			StrikeMission.current = null;
			Options.realisticFlight = oldRealistic;
		}
	}

	/// <summary>
	/// A gun burst is 10 bullets (11 until Dec 2026) that all fly the jet's way, but only the first can hit, so a
	/// burst does one bullet's damage as it always has. (Before 2026 the others flew north.)
	/// </summary>
	static void GunBurstStrength()
	{
		NewGame();
		Aircraft me = NewComputerJet("me");
		Mission.player = me;
		me.direction = 90;
		me.weapon.weaponIndex = WeaponTypes.guns;
		int rounds = me.weapon.ammunitionFor(WeaponTypes.guns);
		WithSounds(() => me.weapon.use(WeaponTypes.guns, null, new BPCSharedComponent.VectorCalculation.Range(4f, 300f)));
		List<WeaponBase> list = (List<WeaponBase>)GetField(me.weapon, "validWeaponsArray");
		List<Guns> burst = new List<Guns>();
		foreach (WeaponBase b in list)
			if (b is Guns g)
				burst.Add(g);
		Check("A gun burst is 10 bullets", burst.Count == 10 && Guns.BulletsPerBurst == 10, "bullets " + burst.Count);
		Check("Every bullet of a burst flies the jet's way", burst.TrueForAll(g => g.direction == 90));
		Check("Only the first bullet of a burst can hit", burst.Count == 10 && !burst[0].followUpRound
			&& burst.GetRange(1, 9).TrueForAll(g => g.followUpRound));
		Check("A burst uses 10 rounds", rounds - me.weapon.ammunitionFor(WeaponTypes.guns) == 10, "rounds " + (rounds - me.weapon.ammunitionFor(WeaponTypes.guns)));
	}


	/// <summary>
	/// Dec 19 2026 forum reports: missiles at jets keep their launch height, a jet on the carrier's deck isn't taken
	/// for a crash at sea, carrier attackers fly for the carrier, the refueler flies off the carrier, waves keep clear of
	/// the player, choppers are numbered, and the lock list says names, not codes.
	/// </summary>
	static void ForumCoopAndCarrierFixes()
	{
		Console.WriteLine("Forum fixes (Dec 22): interceptors, split-S, carrier deck, mission clock, joining");
		int WaitingFor(Weapons w) { return ((ICollection)GetField(w, "validWeaponsArray")).Count; }

		// An interceptor destroys the cruise missile, not the jet that fired it.
		NewGame();
		AddPlayer();
		Mission.player.x = 60f; Mission.player.y = 60f;
		Aircraft shooter = NewComputerJet("f1"), defender = NewComputerJet("f2");
		shooter.setID("shooter", true); defender.setID("defender", true);
		shooter.x = 0f; shooter.y = 6f; shooter.z = 12000f;
		defender.x = 0f; defender.y = 0f; defender.z = 12000f;
		shooter.isOnRunway = defender.isOnRunway = false;
		var reach = new BPCSharedComponent.VectorCalculation.Range(30f, 1000f);
		shooter.weapon.weaponIndex = WeaponTypes.cruiseMissile;
		defender.weapon.weaponIndex = WeaponTypes.missileInterceptor;
		int shooterDamage = shooter.damage, defenderDamage = defender.damage;
		WithSounds(() =>
		{
			shooter.weapon.setAmmunitionFor(WeaponTypes.cruiseMissile, 4);
			if (WaitingFor(shooter.weapon) == 0)
				shooter.weapon.use(WeaponTypes.cruiseMissile, defender, reach);
		});
		CruiseMissile cruise = defender.weapon.getInterceptorLock() as CruiseMissile;
		Check("The defender sees the cruise missile coming", cruise != null);
		SetField(cruise, "m_time", (long)Environment.TickCount - 5000);
		// Its tone needs no lock on anything, any heading, or the jet that fired the missile: only a missile near enough.
		SetField(defender, "autoPlayTarget", true); // heard from the cockpit
		WithSounds(() => Call(defender, "loadSounds"));
		Func<bool> tone = () => { WithSounds(() => Call(defender, "targetSolution")); return Playing(defender, "targetSolutionSound3"); };
		defender.weapon.clearLock();
		defender.direction = 180; // facing away
		Check("The interceptor's tone sounds with nothing locked, facing away", tone());
		float missileY = cruise.y;
		cruise.y = Weapons.InterceptorMiles + 1f;
		Check("There is no tone, or interceptor, while the missile is too far away", !tone() && defender.weapon.getInterceptorLock() == null);
		WithSounds(() => defender.weapon.use(WeaponTypes.missileInterceptor, null, reach));
		Check("and firing uses none up", WaitingFor(defender.weapon) == 0 && defender.weapon.ammunitionFor(WeaponTypes.missileInterceptor) == 2,
			defender.weapon.ammunitionFor(WeaponTypes.missileInterceptor) + " left");
		cruise.y = missileY;
		Interaction.removeFromObjectTable("shooter"); // shot down
		Check("The tone sounds with the jet that fired it shot down", tone());
		shooter.setID("shooter", true);
		cruise.z = 12450f; // climbing or diving: well off the interceptor's height
		WithSounds(() =>
		{ // a try that finds a sound missing still uses one up, so fill up each time
			defender.weapon.setAmmunitionFor(WeaponTypes.missileInterceptor, 2);
			if (WaitingFor(defender.weapon) == 0)
				defender.weapon.use(WeaponTypes.missileInterceptor, null, reach);
		});
		Check("The interceptor is on its way", WaitingFor(defender.weapon) == 1);
		Check("The tone stops: the next interceptor isn't wasted on the same missile", !tone());
		int ticks = 0;
		while (cruise.damage > 0 && ticks++ < 400)
		{
			cruise.z += 30f;
			WithSounds(() => defender.weapon.use());
		}
		Check("The interceptor destroys a climbing cruise missile beside the jet that fired it", cruise.damage < 1, ticks + " ticks");
		Check("The jet that fired it isn't hurt", shooter.damage == shooterDamage, shooterDamage + " then " + shooter.damage);
		cruise.x = defender.x; cruise.y = defender.y; cruise.z = defender.z; // even right on top of its target
		WithSounds(cruise.onTick);
		WithSounds(cruise.onTick);
		Check("An intercepted cruise missile can't hit any more", cruise.finished && defender.damage == defenderDamage);
		Check("An intercepted cruise missile isn't offered to the next interceptor", defender.weapon.getInterceptorLock() == null);
		WithSounds(() => defender.weapon.use());
		Check("The spent interceptor goes away", WaitingFor(defender.weapon) == 0, WaitingFor(defender.weapon) + " left");

		// A split-S and a barrel roll end auto-elevation; a split-S breaks a sector lock.
		Aircraft jet = NewComputerJet("f3");
		SetField(jet, "sectorX", 3); SetField(jet, "sectorY", 4);
		SetField(jet, "m_isElevating", true); SetField(jet, "checkForAltitude", true);
		WithSounds(() => Call(jet, "splitS"));
		Check("A split-S breaks the sector lock", !(bool)Call(jet, "navigatingToSector"));
		Check("A split-S ends auto-elevation", !(bool)GetField(jet, "m_isElevating") && (bool)GetField(jet, "inSplitS"));
		foreach (String roll in new[] { "leftBarrelRoll", "rightBarrelRoll" })
		{
			Aircraft roller = NewComputerJet("f4");
			SetField(roller, "m_isElevating", true); SetField(roller, "checkForAltitude", true);
			WithSounds(() => Call(roller, roll));
			Check(roll + " ends auto-elevation", !(bool)GetField(roller, "m_isElevating") && (bool)GetField(roller, "inBarrelRoll"));
		}

		// Shift+Home levels the wings and nothing else; Home still levels both.
		foreach (int nose in new[] { 20, -20 })
		{
			Aircraft banked = NewComputerJet("f4");
			banked.virtualNoseAngle = nose;
			SetField(banked, "m_bankAngle", 45);
			SetField(banked, "m_isElevating", true);
			WithSounds(() => Call(banked, "levelBank"));
			Check("Level wings only takes the bank off with the nose at " + nose, (int)GetField(banked, "m_bankAngle") == 0);
			Check("Level wings only leaves the nose at " + nose, banked.virtualNoseAngle == nose && !(bool)GetField(banked, "m_isLeveling"));
			Check("Level wings only leaves auto-elevation on", (bool)GetField(banked, "m_isElevating"));
		}
		// End levels the nose and keeps the bank; pressing Home after it levels the bank as well.
		Aircraft climber = NewComputerJet("f4");
		climber.z = 20000f;
		climber.virtualNoseAngle = 5;
		SetField(climber, "m_bankAngle", 30);
		WithSounds(() => Call(climber, "levelNose"));
		for (int i = 0; i < 10; i++)
			WithSounds(() => Call(climber, "levelStep"));
		Check("Level nose only brings the nose level", climber.virtualNoseAngle == 0 && !(bool)GetField(climber, "m_isLeveling"));
		Check("Level nose only keeps the bank", (int)GetField(climber, "m_bankAngle") == 30);
		climber.virtualNoseAngle = 5;
		WithSounds(() => { Call(climber, "levelNose"); Call(climber, "level"); Call(climber, "levelStep"); });
		Check("Home after End levels the bank too", (int)GetField(climber, "m_bankAngle") == 0);

		Aircraft splitting = NewComputerJet("f4");
		SetField(splitting, "inSplitS", true); SetField(splitting, "m_bankAngle", 90);
		WithSounds(() => Call(splitting, "levelBank"));
		Check("Level wings only doesn't disturb a split-S", (int)GetField(splitting, "m_bankAngle") == 90);
		KeyMap.initialize(KeyMap.Device.keyboard);
		Check("Shift+Home levels the wings only", KeyMap.alreadyAssignedTo(BPCSharedComponent.Input.Key.LeftShift, BPCSharedComponent.Input.Key.Home) == (int)Aircraft.Action.levelBank);
		Check("End levels the nose only", KeyMap.alreadyAssignedTo(BPCSharedComponent.Input.Key.End) == (int)Aircraft.Action.levelNose);
		Check("Home on its own still levels everything", KeyMap.alreadyAssignedTo(BPCSharedComponent.Input.Key.Home) == (int)Aircraft.Action.level);

		// A split-S that starts just as the stick comes back to the centre, with the nose still up, used to be called off by
		// the centred stick's own levelling in the same tick.
		System.Reflection.FieldInfo stick = typeof(BPCSharedComponent.Input.DXInput).GetField("JSDevice",
			System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
		Aircraft pulling = NewComputerJet("f4");
		pulling.virtualNoseAngle = 40;
		pulling.isAI = false;
		object usualStick = stick.GetValue(null);
		try
		{
			stick.SetValue(null, System.Reflection.DispatchProxy.Create<BPCSharedComponent.Platform.IJoystickDevice, CentredStick>());
			WithSounds(() => Call(pulling, "splitS"));
			WithSounds(() => Call(pulling, "level")); // on its own: a retry of both would start with the nose already level
			Check("A centred stick doesn't call off a split-S", (bool)GetField(pulling, "inSplitS") && (int)GetField(pulling, "m_bankAngle") == 90);
			SetField(pulling, "inSplitS", false);
			WithSounds(() => Call(pulling, "level"));
			Check("A centred stick still levels the nose otherwise", pulling.virtualNoseAngle == 0);
		}
		finally
		{
			stick.SetValue(null, usualStick);
			pulling.isAI = true;
		}

		// Letting go of a barrel roll says the jet is level, once, and not while it's still rolling.
		Aircraft level = NewComputerJet("f4");
		SetField(level, "barrelRollEnded", true); SetField(level, "inBarrelRoll", true);
		WithSounds(() => Call(level, "sayLevelAfterRoll"));
		Check("Still rolling: level out waits", (bool)GetField(level, "barrelRollEnded"));
		SetField(level, "inBarrelRoll", false);
		WithSounds(() => Call(level, "sayLevelAfterRoll"));
		Check("The roll is over: level out is said once", !(bool)GetField(level, "barrelRollEnded"));

		// It's only for a roll that interrupted a climb or descent.
		foreach (int nose in new[] { 0, 10, -10 })
		{
			Aircraft flyer = NewComputerJet("f4");
			flyer.virtualNoseAngle = nose;
			WithSounds(() => { Call(flyer, "leftBarrelRoll"); SetField(flyer, "m_bankAngle", 0); Call(flyer, "leftBarrelRoll"); });
			Check("A roll with the nose at " + nose + (nose == 0 ? " ends quietly" : " ends with level out"),
				(bool)GetField(flyer, "rollInterruptedPitch") == (nose != 0));
		}

		// Online, on the carrier's deck: the jet's own loops stop and can start again after the launch.
		Aircraft landed = NewComputerJet("f5");
		SetField(landed, "afterburnersActive", true);
		SetField(landed, "isFalling", true);
		WithSounds(() => Call(landed, "quietOnDeck"));
		Check("On the deck the afterburners are out", !(bool)GetField(landed, "afterburnersActive"));
		Check("The sounds may play again after the launch", !(bool)GetField(landed, "loopsSilenced"));
		MethodInfo flying = typeof(Aircraft).GetMethod("isFlightControl", BindingFlags.Static | BindingFlags.NonPublic);
		Check("Afterburners do nothing on the deck", (bool)flying.Invoke(null, new object[] { Aircraft.Action.activateAfterburners }));
		Check("The mission status and chat still work on the deck", !(bool)flying.Invoke(null, new object[] { Aircraft.Action.chat }));

		// Landing in a strike mission plays the landing only; the story still plays it all.
		Check("A strike landing stops before the conversation", AircraftCarrier.landingHeard(15000, true) && !AircraftCarrier.landingHeard(10000, true));
		Check("The story's landing scene isn't cut", !AircraftCarrier.landingHeard(60000, false));

		// Pausing a strike mission stops its clock, and a sunk carrier has no course.
		Options.strikeMission = true;
		try
		{
			StrikeMission.current = StrikeMissionSpec.parse("name: Wait\ngoal: destroy\ntime limit: 5\ncarrier: course 45, 12 miles\nsam: course 0, 40 miles\ntank: course 90, 40 miles, after 2\n");
			MethodInfo placeAll = typeof(StrikeMission).GetMethod("placeAll", BindingFlags.Static | BindingFlags.NonPublic);
			MethodInfo reset = typeof(StrikeMission).GetMethod("reset", BindingFlags.Static | BindingFlags.NonPublic);
			WithSounds(() => { NewGame(); AddPlayer(); reset.Invoke(null, null); placeAll.Invoke(null, new object[] { Interaction.holderAt(0) }); });
			StrikeMission.startClock();
			WithSounds(() => StrikeMission.tick());
			int before = HolderObjects().Count;
			// Paused for ten minutes, one minute into the mission.
			long now = Environment.TickCount64;
			SetStatic(typeof(StrikeMission), "startedAtMs", now - 11 * 60000L);
			SetStatic(typeof(StrikeMission), "lastTickMs", now - 10 * 60000L);
			SetStatic(typeof(StrikeMission), "lastCheckMs", 0L);
			WithSounds(() => StrikeMission.tick());
			Check("A wave due during a pause doesn't arrive at once", HolderObjects().Count == before, (HolderObjects().Count - before) + " arrived");
			Check("A pause doesn't use up the time limit", (StrikeRules.Outcome)GetStatic(typeof(StrikeMission), "outcome") == StrikeRules.Outcome.none);
			long elapsed = Environment.TickCount64 - (long)GetStatic(typeof(StrikeMission), "startedAtMs");
			Check("The clock goes on from where it was", Math.Abs(elapsed - 60000L) < 1000, elapsed + " ms");

			// Landing on the carrier stops the game too, but its time counts.
			now = Environment.TickCount64;
			SetStatic(typeof(StrikeMission), "startedAtMs", now - 80000L);
			SetStatic(typeof(StrikeMission), "lastTickMs", now - 20000L);
			SetStatic(typeof(StrikeMission), "lastCheckMs", 0L);
			StrikeMission.countStop();
			WithSounds(() => StrikeMission.tick());
			elapsed = Environment.TickCount64 - (long)GetStatic(typeof(StrikeMission), "startedAtMs");
			Check("The clock keeps running during a carrier landing", Math.Abs(elapsed - 80000L) < 1000, elapsed + " ms");

			Aircraft pilot = NewComputerJet("f6");
			Check("The status gives the carrier's course while it's afloat", StrikeMission.statusText(pilot).Contains("on course"), StrikeMission.statusText(pilot));
			AircraftCarrier ship = StrikeMission.missionCarrier;
			ship.damage = 0;
			StrikeMission.onKilled(ship);
			String said = StrikeMission.statusText(pilot);
			Check("The status gives no course for a sunk carrier", !said.Contains("on course") && said.Contains("has been sunk"), said);
		}
		finally
		{
			Options.strikeMission = false;
			StrikeMission.current = null;
		}

		// Enter or Q skips the refueler's calls at once, unless it was held as the call began; other keys take 3 seconds.
		SceneSkip skip = new SceneSkip(true, false, 1000);
		Check("Nothing pressed doesn't skip", !skip.pressed(false, false, 9000));
		Check("Enter or Q skips at once", skip.pressed(true, true, 1100));
		skip = new SceneSkip(true, true, 1000);
		Check("An Enter held from before doesn't skip at once", !skip.pressed(true, true, 1100));
		Check("Pressing it again does", !skip.pressed(false, false, 1200) && skip.pressed(true, true, 1300));
		skip = new SceneSkip(true, false, 1000);
		Check("Another key skips only after 3 seconds", !skip.pressed(false, true, 3900) && skip.pressed(false, true, 4000));
		Check("In flight, flying keys never skip", !new SceneSkip(false, false, 1000).pressed(false, true, 9000));

		// Something left over from the last online game can't throw the player out of the next one.
		AutoResetEvent wasNotifier = Common.onlineMenuNotifier;
		Common.onlineMenuNotifier = new AutoResetEvent(false);
		bool wasOnline = Options.isPlayingOnline;
		try
		{
			NewGame();
			AddPlayer();
			Options.isPlayingOnline = true;
			Interaction.inOnlineGame = true;
			Interaction.serverEndedOnlineGame(); // the last game's end, still counting down...
			Common.onlineMenuNotifier.Set();
			Options.serverEndedGame = true;
			Interaction.enteringOnlineGame(); // ...as the player joins the next
			Check("Joining forgets that the last game ended", !Common.onlineMenuNotifier.WaitOne(0) && !Options.serverEndedGame);
			Check("The last game's end doesn't end the new one", !Common.onlineMenuNotifier.WaitOne(2500) && (int)GetStatic(typeof(Interaction), "endGameStarted") == 0);
			Interaction.serverEndedOnlineGame();
			Check("The new game's own end still does", Common.onlineMenuNotifier.WaitOne(8000));

			// The server refuses the game this player tried to create: they have no jet, and go back to the hangar.
			Options.Modes wasMode = Options.mode;
			foreach (Options.Modes kind in new[] { Options.Modes.onlineStrike, Options.Modes.onlineRace, Options.Modes.oneOnOne })
			{
				NewGame();
				Mission.player = null;
				Options.mode = kind;
				Interaction.enteringOnlineGame();
				Interaction.inOnlineGame = true;
				Check("Refused " + kind + " game: nothing else takes them back", !Common.onlineMenuNotifier.WaitOne(200));
				Options.serverEndedGame = true;
				Interaction.serverEndedOnlineGame();
				Check("Refused " + kind + " game: back in the hangar", Common.onlineMenuNotifier.WaitOne(8000));
			}
			Options.mode = wasMode;
			Options.serverEndedGame = false;
		}
		finally
		{
			Options.isPlayingOnline = wasOnline;
			Interaction.inOnlineGame = false;
			Common.onlineMenuNotifier = wasNotifier;
			SetStatic(typeof(Interaction), "endGameStarted", 0);
		}
	}

	/// <summary>
	/// When a recording is missing and its words are known, text to speech says the line instead (Cory's request).
	/// No recordings exist yet at this point in the run.
	/// </summary>
	static void MissingRecordingsAreSaid()
	{
		Console.WriteLine("Text to speech for missing recordings");
		ISpeechBackend oldSpeech = PlatformServices.Speech;
		SapiSpeech.SpeechSource oldSource = SapiSpeech.source;
		TimedSpeech fake = new TimedSpeech();
		PlatformServices.Speech = fake;
		try
		{
			SapiSpeech.setSource(SapiSpeech.SpeechSource.screenReader);
			System.Diagnostics.Stopwatch w = System.Diagnostics.Stopwatch.StartNew();
			SelfVoice.NLS("#3&knots.wav");
			Check("A missing recording is said by text to speech", fake.Said.Count == 1 && SapiSpeech.lastText == "3 knots", SapiSpeech.lastText);
			Check("The game waits for it as for a recording", w.ElapsedMilliseconds >= 350, w.ElapsedMilliseconds + " ms");
			fake.MillisecondsPerLine = 5000;
			w.Restart();
			SelfVoice.NLS("#4&knots.wav", true, true);
			SpinWait.SpinUntil(() => fake.Said.Count == 2, 2000);
			SelfVoice.setPathTo("n"); // what every newer readout does first
			Check("A newer announcement cuts it off", w.ElapsedMilliseconds < 2500 && !SapiSpeech.isSpeaking(), w.ElapsedMilliseconds + " ms");
			SelfVoice.purge();
		}
		finally
		{
			PlatformServices.Speech = oldSpeech;
			SapiSpeech.setSource(oldSource);
		}
	}

	/// <summary>
	/// K with recorded status speech: the target's distance has a decimal, and only the radar's number recordings
	/// (names starting with "n") have "point" and "minus". Looking for them in the others ended the game (Dec 23).
	/// The number files made here are the ones the game ships.
	/// </summary>
	static void RecordedLockSteps()
	{
		Console.WriteLine("Lock stepping with recorded speech (Dec 23)");
		Options.VoiceModes oldStatus = Options.statusVoiceMode;
		string numbers = Path.Combine("s", "n", "ns");
		Directory.CreateDirectory(numbers);
		foreach (string voice in new[] { "", "n" })
		{
			for (int i = 0; i <= 20; i++)
				File.WriteAllBytes(Path.Combine(numbers, voice + i + ".wav"), new byte[0]);
			foreach (string n in new[] { "30", "40", "50", "60", "70", "80", "90", "100", "1000", "1000000" })
				File.WriteAllBytes(Path.Combine(numbers, voice + n + ".wav"), new byte[0]);
		}
		File.WriteAllBytes(Path.Combine(numbers, "npoint.wav"), new byte[0]);
		File.WriteAllBytes(Path.Combine(numbers, "n-.wav"), new byte[0]);
		foreach (string f in new[] { "gt", "mc", "and", "feet", "above", "below", "nov", "tov", "wov",
			"1o", "2o", "3o", "4o", "5o", "6o", "7o", "8o", "9o", "10o", "11o", "12o" })
			File.WriteAllBytes(Path.Combine("s", "n", f + ".wav"), new byte[0]);
		try
		{
			Options.statusVoiceMode = Options.VoiceModes.selfVoice;
			NewGame();
			AddPlayer();
			Aircraft jet = NewComputerJet("f1");
			jet.x = 0f; jet.y = 0f; jet.z = 5000.5f;
			GuardTower tower = null;
			WithSounds(() => tower = new GuardTower(0f, 21.5f));
			AnnouncementLog.begin();
			Call(jet, "speakLockEntry", 1, tower);
			bool done = SpinWait.SpinUntil(() => !SelfVoice.isThreadRunning(), 5000);
			string said = AnnouncementLog.stepBack(Environment.TickCount64, out _, out _)?.Files ?? "";
			Check("K reads a target's distance in the radar's voice", done && said.StartsWith("s/n/ns/n2.wav&s/n/gt.wav&") && said.Contains("s/n/ns/npoint.wav"), said);
			AnnouncementLog.begin();
			SelfVoice.NLS("#-2.5");
			said = AnnouncementLog.stepBack(Environment.TickCount64, out _, out _)?.Files ?? "";
			Check("The other number voice borrows minus and point", said == "s/n/ns/n-.wav&s/n/ns/2.wav&s/n/ns/npoint.wav&s/n/ns/5.wav", said);
			AnnouncementLog.begin();
			SelfVoice.NLS("#3&nosuch.wav&feet.wav");
			said = AnnouncementLog.stepBack(Environment.TickCount64, out _, out _)?.Files ?? "";
			Check("A missing recording is left out instead of ending the game", said == "s/n/ns/3.wav&s/n/feet.wav", said);
			SelfVoice.NLS("nosuch.wav", true, true);
			Check("Nothing at all to play is fine too", SpinWait.SpinUntil(() => !SelfVoice.isThreadRunning(), 5000));
			SelfVoice.purge();
		}
		finally
		{
			AnnouncementLog.end();
			Options.statusVoiceMode = oldStatus;
		}
	}

	static void ForumCombatFixes()
	{
		Console.WriteLine("Forum combat fixes (Dec 19)");
		MethodInfo place = typeof(StrikeMission).GetMethod("place", BindingFlags.Static | BindingFlags.NonPublic);
		MethodInfo reset = typeof(StrikeMission).GetMethod("reset", BindingFlags.Static | BindingFlags.NonPublic);
		Options.strikeMission = true;
		try
		{
			// A missile at a jet stays at the height the jet was at when it was fired, even in a strike mission.
			NewGame();
			AddPlayer();
			Mission.player.x = 50f; Mission.player.y = 50f;
			Aircraft shooter = NewComputerJet("f1");
			shooter.x = 0f; shooter.y = 0f; shooter.z = 5000f; shooter.direction = 0;
			Aircraft prey = NewComputerJet("f2");
			prey.x = 0f; prey.y = 5f; prey.z = 8000f;
			Missile m = null;
			WithSounds(() => { m = new Missile(shooter.weapon); m.lockOn(prey); m.use(); });
			Check("A missile at a jet starts at the jet's height", m.z == 8000f, "z " + m.z);
			prey.z = 9500f; // climbs away
			WithSounds(m.onTick);
			Check("A jet that climbs leaves the missile at its launch height", m.z == 8000f, "z " + m.z);
			SAM sam = null;
			WithSounds(() => sam = new SAM(0f, 5f));
			Missile atSam = null;
			WithSounds(() => { atSam = new Missile(shooter.weapon); atSam.lockOn(sam); atSam.use(); atSam.onTick(); });
			Check("A missile at a SAM still goes down to it", atSam.z == sam.z, "z " + atSam.z);
			RadarTower radar = null;
			WithSounds(() => radar = new RadarTower(0f, 2f, false));
			Check("Ground missiles keep their launch height too (Dec 21)", Missile.staysAtLaunchHeight(radar, prey) && Missile.staysAtLaunchHeight(shooter, prey));

			// Online, a jet waiting on the carrier's deck sits at sea level; that isn't a landing nobody cleared.
			NewGame();
			AddPlayer();
			Aircraft deck = NewComputerJet("f3");
			deck.z = 0f;
			SetField(deck, "onDeck", true);
			WithSounds(() => Call(deck, "performDeaths"));
			Check("A jet on the carrier's deck isn't crashed by the runway rules", !deck.hit(), "cause " + deck.cause);
			Check("Coming down short of the carrier says so", LandingRules.missedCarrierReason(3.24f).Contains("3.2 miles from the carrier"));

			// Carrier attackers: the file and the order.
			StrikeMissionSpec spec = StrikeMissionSpec.parse("name: Raid\ngoal: destroy\nrefuels: 1\n"
				+ "carrier: course 45, 12 miles\nfighter: course 30, 40 miles, attacks\nchopper: course 10, 30 miles\nchopper: course 20, 30 miles\n");
			Check("A fighter can attack the carrier", spec.placements[1].attacks && spec.placements[1].order == StrikeOrders.AircraftOrder.attackCarrier);
			Check("The mission writes it back the same way", StrikeMissionSpec.parse(spec.toText()).placements[1].attacks);
			bool refused = false;
			try { StrikeMissionSpec.parse("name: X\ncarrier: course 45, 12 miles\nchopper: course 10, 20 miles, attacks, flees\n"); } catch (FormatException) { refused = true; }
			Check("An aircraft can't both attack the carrier and flee", refused);
			Check("A carrier attacker turns on a pilot within 5 miles", StrikeOrders.carrierAttackerEngages(false, 4.5f) && !StrikeOrders.carrierAttackerEngages(false, 6f));
			Check("It keeps fighting until the pilot is 8 miles off", StrikeOrders.carrierAttackerEngages(true, 7.5f) && !StrikeOrders.carrierAttackerEngages(true, 8.5f));

			StrikeMission.current = spec;
			MethodInfo addServices = typeof(StrikeMission).GetMethod("addServices", BindingFlags.Static | BindingFlags.NonPublic);
			for (int pass = 0; pass < 2; pass++)
			{
				NewGame();
				AddPlayer();
				Mission.player.x = -30f; Mission.player.y = -30f; Mission.player.z = 12000f;
				Mission.player.damage = 1000000;
				reset.Invoke(null, null);
				List<StrikeMissionSpec.Placement> order = new List<StrikeMissionSpec.Placement>(spec.placements);
				order.Sort((a, b) => (b.kind == StrikeMissionSpec.Kind.carrier).CompareTo(a.kind == StrikeMissionSpec.Kind.carrier));
				foreach (StrikeMissionSpec.Placement p in order)
					WithSounds(() => place.Invoke(null, new object[] { Interaction.holderAt(0), p }));
				WithSounds(() => addServices.Invoke(null, new object[] { Interaction.holderAt(0) }));
			}
			StrikeMission.startClock();
			AircraftCarrier carrier = StrikeMission.missionCarrier;
			Aircraft raider = null;
			List<Chopper> choppers = new List<Chopper>();
			foreach (Projector o in HolderObjects())
			{
				if (o is Chopper c) choppers.Add(c);
				else if (o is Aircraft a) raider = a;
			}
			Check("The refueler waits on the carrier", Mission.refueler != null && carrier != null
				&& Mission.refueler.x == carrier.x && Mission.refueler.y == carrier.y);
			Check("Choppers are numbered", choppers.Count == 2 && choppers[0].listNumber == 1 && choppers[1].listNumber == 2);
			Check("A numbered chopper is read as Chopper 2", choppers.Count == 2 && Common.spokenNameOf(choppers[1]) == "Chopper 2", choppers.Count == 2 ? Common.spokenNameOf(choppers[1]) : "");
			Check("A guard tower is read by name", Common.spokenNameOf(new GuardTowerName()) == "Guard Tower");
			if (raider != null && carrier != null)
			{
				float before = Degrees.getDistanceBetween(raider.x, raider.y, carrier.x, carrier.y);
				float closest = before;
				string error;
				bool ok = Finishes(() =>
				{
					int ticks = (int)(60000 / Common.intervalMS);
					for (int t = 0; t < ticks; t++)
					{
						WithSounds(raider.move);
						closest = Math.Min(closest, Degrees.getDistanceBetween(raider.x, raider.y, carrier.x, carrier.y));
					}
				}, 240000, out error);
				Check("A carrier attacker flies a minute without an error", ok, error);
				Check("A carrier attacker heads for the carrier, not the far-off player", closest < before - 5f && !raider.isFightingPilot, before + " then closest " + closest + " miles");
			}
			else
				Check("The mission has its raider and carrier", false);
			// Offline, the carrier sinking takes the refueler with it; landing and attacking it are over.
			if (carrier != null)
			{
				MidAirRefueler tanker = Mission.refueler;
				carrier.damage = 0;
				WithSounds(() => StrikeMission.onKilled(carrier));
				Check("A sunk carrier is gone from the mission", StrikeMission.isCarrierSunk && StrikeMission.missionCarrier == null);
				// Attackers after it has sunk: one already flying and a wave that arrives now both come for the player.
				Mission.player.x = 60f; Mission.player.y = -20f;
				StrikeMissionSpec late = StrikeMissionSpec.parse("name: Late\ngoal: destroy\ncarrier: course 45, 12 miles\n"
					+ "chopper: course 0, 60 miles, attacks, after 15\ntank: course 0, 20 miles, attacks, after 15\n");
				StrikeMission.current = late;
				HashSet<Projector> old = new HashSet<Projector>(HolderObjects());
				WithSounds(() => place.Invoke(null, new object[] { Interaction.holderAt(0), late.placements[1] }));
				WithSounds(() => place.Invoke(null, new object[] { Interaction.holderAt(0), late.placements[2] }));
				Chopper lateChopper = null;
				Tank lateTank = null;
				foreach (Projector o in HolderObjects())
				{
					if (!old.Contains(o) && o is Chopper lc) lateChopper = lc;
					if (!old.Contains(o) && o is Tank lt) lateTank = lt;
				}
				Check("The late wave arrives", lateChopper != null && lateTank != null);
				foreach (Aircraft hunter in new Aircraft[] { raider, lateChopper })
				{
					if (hunter == null)
						continue;
					String who = hunter == raider ? "An attacker in the air when the carrier sank" : "A chopper sent to a carrier already sunk";
					float from = Degrees.getDistanceBetween(hunter.x, hunter.y, Mission.player.x, Mission.player.y), nearest = from;
					bool flew = Finishes(() =>
					{
						for (int t = 0; t < (int)(120000 / Common.intervalMS); t++)
						{
							WithSounds(hunter.move);
							nearest = Math.Min(nearest, Degrees.getDistanceBetween(hunter.x, hunter.y, Mission.player.x, Mission.player.y));
						}
					}, 60000, out string failed);
					Check(who + " comes for the player", flew && nearest < from - 4f, from + " then nearest " + nearest + " miles " + failed);
				}
				if (lateTank != null)
					Check("A tank sent to a carrier already sunk patrols where it went down", !lateTank.instructions.isEnd());
				StrikeMission.current = spec;
				Check("The refueler goes down with the carrier", tanker != null && tanker.damage <= 0 && !StrikeMission.canCallRefueler);
			}
			Mission.refueler = null;
			Mission.refuelCount = 0;

			// A wave that would appear on top of the player comes in 10 miles out.
			float[] spot = StrikeMissionSpec.clearOf(3f, 4f, 0f, 0f, 10f);
			Check("A wave next to the player moves 10 miles out the same way", Math.Abs(spot[0] - 6f) < 0.01f && Math.Abs(spot[1] - 8f) < 0.01f);
			spot = StrikeMissionSpec.clearOf(30f, 40f, 0f, 0f, 10f);
			Check("A far wave stays where it was placed", spot[0] == 30f && spot[1] == 40f);
			Check("Guns do 32 a hitting burst", Guns.BurstDamage == 32);
			Check("A human pilot's burst at a computer target dead ahead does 40, at 10 degrees off or more 36, at 5 degrees 38",
				Guns.burstDamage(false, false, 0f) == 40 && Guns.burstDamage(false, false, 10f) == 36 && Guns.burstDamage(false, false, 5f) == 38
				&& Guns.burstDamage(false, false, 25f) == 36 && Guns.burstDamage(false, false, -10f) == 36);
			Check("A computer pilot's burst does 32 wherever it hits, and so does everyone's between players online",
				Guns.burstDamage(true, false, 0f) == 32 && Guns.burstDamage(true, false, 10f) == 32 && Guns.burstDamage(false, true, 0f) == 32 && Guns.burstDamage(true, true, 7f) == 32);
			Check("How far off the nose a target is, is measured in degrees from the firing jet's course",
				Guns.offDegrees(0f, 0f, 0f, 0f, 3f) < 0.001f && Math.Abs(Guns.offDegrees(0f, 0f, 90f, 3f, 3f) - 45f) < 0.001f
				&& Math.Abs(Guns.offDegrees(0f, 0f, 350f, 1f, 1f) - 55f) < 0.001f && Math.Abs(Guns.offDegrees(1f, 1f, 0f, 1f, -2f) - 180f) < 0.001f);

			// Dec 21: a guard tower's missile keeps the jet's launch height, and hits within 300 feet of it.
			NewGame();
			AddPlayer();
			Mission.player.x = 50f; Mission.player.y = 50f;
			GuardTower tower = null;
			WithSounds(() => tower = new GuardTower(0f, 0f));
			Aircraft target = NewComputerJet("f4");
			target.x = 0f; target.y = 0.05f; target.z = 6000f;
			Missile fromTower = null;
			WithSounds(() => { fromTower = new Missile(tower.weapon); fromTower.lockOn(target); fromTower.use(); });
			target.z = 6200f; // 200 feet up: still inside the window
			bool hits200 = (bool)Call(fromTower, "strikes", target);
			target.z = 6400f; // 400 feet up: dodged
			WithSounds(fromTower.onTick);
			bool hits400 = (bool)Call(fromTower, "strikes", target);
			Check("A guard tower missile stays at the jet's launch height", fromTower.z == 6000f, "z " + fromTower.z);
			Check("A jet within 300 feet of it is hit", hits200);
			Check("A jet 400 feet away has dodged it", !hits400);
			Missile fromJet = null;
			WithSounds(() => { fromJet = new Missile(shooter.weapon); fromJet.lockOn(target); fromJet.use(); });
			target.z = fromJet.z + 200f;
			Check("A jet's missile still needs the jet right at its height", !(bool)Call(fromJet, "strikes", target));

			// Shots pass by your own carrier in a strike mission, so a ship next to it can't hide behind it.
			Check("The carrier and refueler are on your side in a strike", WeaponBase.isOwnSideInStrike(carrier ?? new AircraftCarrier(0f, 0f)));

			// The Julius fight: ground defenses stay quiet unless the setting keeps them firing.
			Check("Ground defenses in the final fight are off by default", !Options.groundFireInFinalFight);
			Options.toggleGroundFireInFinalFight();
			Check("The setting switches on", Options.groundFireInFinalFight);
			Options.toggleGroundFireInFinalFight();

		}
		finally
		{
			Options.strikeMission = false;
			StrikeMission.current = null;
		}
	}

	/// <summary>Stands in for a guard tower's name without loading one.</summary>
	class GuardTowerName : MissionObjectBase
	{
		public GuardTowerName() : base(0, 0, "gt", true) { }
	}

	static int countCruise(Weapons w)
	{
		List<WeaponBase> list = (List<WeaponBase>)GetField(w, "validWeaponsArray");
		int n = 0;
		foreach (WeaponBase b in list)
			if (b is CruiseMissile && !b.finished)
				n++;
		return n;
	}

	static List<Projector> HolderObjects()
	{
		ArrayList list = (ArrayList)GetField(Interaction.holderAt(0), "projectors");
		List<Projector> r = new List<Projector>();
		foreach (object o in list)
			r.Add((Projector)o);
		return r;
	}

	/// <summary>
	/// Every strike mission that comes with the game: its objects go in and fly for a few minutes without an error,
	/// attackers head for the carrier, patrols move, enemy jets only go after the player, waves arrive on time, and
	/// destroying everything wins.
	/// </summary>
	static void StrikeMissions()
	{
		Console.WriteLine("Strike missions");
		List<StrikeMissionSpec> missions = StrikeMission.builtIn();
		Check("The game's own missions load", missions.Count >= 6, missions.Count + " loaded");
		bool easiestFirst = true;
		for (int i = 1; i < missions.Count; i++)
			easiestFirst &= missions[i - 1].difficulty <= missions[i].difficulty;
		Check("They're listed easiest first", easiestFirst);
		MethodInfo place = typeof(StrikeMission).GetMethod("place", BindingFlags.Static | BindingFlags.NonPublic);
		MethodInfo reset = typeof(StrikeMission).GetMethod("reset", BindingFlags.Static | BindingFlags.NonPublic);
		Options.strikeMission = true;
		try
		{
			foreach (StrikeMissionSpec m in missions)
			{
				StrikeMission.current = m;
				// First pass makes any sound files the objects ask for, so the real pass below adds each object once.
				NewGame();
				AddPlayer();
				WithSounds(() => { reset.Invoke(null, null); foreach (StrikeMissionSpec.Placement p in m.placements) place.Invoke(null, new object[] { Interaction.holderAt(0), p }); });
				NewGame();
				AddPlayer();
				Mission.player.x = 2f; Mission.player.y = 2f; Mission.player.z = 12000f;
				reset.Invoke(null, null);
				// The carrier first, as populate does.
				List<StrikeMissionSpec.Placement> order = new List<StrikeMissionSpec.Placement>(m.placements);
				order.Sort((a, b) => (b.kind == StrikeMissionSpec.Kind.carrier).CompareTo(a.kind == StrikeMissionSpec.Kind.carrier));
				int waveEnemies = 0;
				foreach (StrikeMissionSpec.Placement p in order)
				{
					if (p.isWave)
					{
						((IList)GetStatic(typeof(StrikeMission), "waves")).Add(Activator.CreateInstance(typeof(StrikeMission).GetNestedType("Wave", BindingFlags.NonPublic)));
						object w = ((IList)GetStatic(typeof(StrikeMission), "waves"))[((IList)GetStatic(typeof(StrikeMission), "waves")).Count - 1];
						SetField(w, "placement", p);
						waveEnemies += p.count;
					}
					else
						place.Invoke(null, new object[] { Interaction.holderAt(0), p });
				}
				StrikeMission.startClock();
				List<Projector> objs = HolderObjects();
				int expected = 0;
				foreach (StrikeMissionSpec.Placement p in m.placements)
					if (!p.isWave)
						expected += p.count;
				Check(m.name + ": every object is in the game", objs.Count == expected, objs.Count + " of " + expected);
				Check(m.name + ": the game counts it as a strike mission", Options.isStrikeMission && Options.groundAttackRules);
				Dictionary<Projector, float[]> start = new Dictionary<Projector, float[]>();
				foreach (Projector o in objs)
					start[o] = new float[] { o.x, o.y };
				AircraftCarrier carrier = null;
				foreach (Projector o in objs)
					if (o is AircraftCarrier)
						carrier = (AircraftCarrier)o;
				bool lockedOnOthers = false;
				string error;
				// Two minutes of the mission.
				int ticks = (int)(120000 / Common.intervalMS);
				bool ok = Finishes(() =>
				{
					for (int t = 0; t < ticks; t++)
					{
						foreach (Projector o in HolderObjects())
						{
							WithSounds(o.move);
							MissionObjectBase mob = o as MissionObjectBase;
							if (mob != null && mob.weapon != null && mob.weapon.isValidLock())
							{
								if (!mob.isAllied && !StrikeMission.isOurs(mob.weapon.getLockedTarget()))
									lockedOnOthers = true;
							}
						}
						StrikeMission.tick();
					}
				}, 120000, out error);
				Check(m.name + ": two minutes run without an error", ok, error);
				Check(m.name + ": enemies only lock on to the player's side", !lockedOnOthers);
				if (carrier != null)
				{
					Check(m.name + ": the carrier stays at anchor", Math.Abs(carrier.x - start[carrier][0]) < 0.01f && Math.Abs(carrier.y - start[carrier][1]) < 0.01f);
					bool closer = true;
					foreach (Projector o in objs)
						if (o is BattleShip b && !b.isAllied && HolderObjects().Contains(o))
							closer &= Degrees.getDistanceBetween(o.x, o.y, carrier.x, carrier.y)
								< Degrees.getDistanceBetween(start[o][0], start[o][1], carrier.x, carrier.y) - 1f;
					Check(m.name + ": attackers head for the carrier", closer);
				}
				foreach (Projector o in objs)
					if (o is Tank)
					{
						Check(m.name + ": tanks drive about", Degrees.getDistanceBetween(o.x, o.y, start[o][0], start[o][1]) > 0.05f
							|| o.direction != 0);
						break;
					}
				// Bring the waves in by moving the clock on.
				if (waveEnemies > 0)
				{
					// Just after the last wave is due, and before any time limit runs out.
					float last = 0f;
					foreach (StrikeMissionSpec.Placement p in m.placements)
						last = Math.Max(last, p.after);
					SetStatic(typeof(StrikeMission), "startedAtMs", Environment.TickCount64 - (long)((last + 0.1f) * 60000f));
					SetStatic(typeof(StrikeMission), "lastCheckMs", 0L);
					int before = HolderObjects().Count;
					WithSounds(() => StrikeMission.tick());
					Check(m.name + ": waves arrive when due", HolderObjects().Count == before + waveEnemies, (HolderObjects().Count - before) + " of " + waveEnemies);
				}
				// Destroy everything that's left, but don't kill targets, and go to the goal area if there is one.
				StrikeRules.Outcome result = StrikeRules.Outcome.none;
				foreach (Projector o in HolderObjects())
				{
					if (o is AircraftCarrier || o.strikeMark == StrikeMissionSpec.Mark.dontKill)
						continue;
					o.damage = 0;
					StrikeMission.onKilled(o);
				}
				if (m.goalArea != null)
				{
					Check(m.name + ": it isn't won before the goal area", MissionOutcome() == StrikeRules.Outcome.none, MissionOutcome().ToString());
					SetStatic(typeof(StrikeMission), "endClaimed", 1); // ends the mission's rules, not the whole game, which would clean up the next mission
					LookAt(m.goalArea.x, m.goalArea.y);
				}
				result = (StrikeRules.Outcome)GetStatic(typeof(StrikeMission), "outcome");
				Check(m.name + ": destroying every enemy wins", StrikeMission.isOver(false, false) && result == StrikeRules.Outcome.won, result.ToString());
				Check(m.name + ": the status key still answers", StrikeMission.statusText(null).Length > 0);
			}
		}
		finally
		{
			Options.strikeMission = false;
			StrikeMission.current = null;
		}
	}

	/// <summary>
	/// A co-op strike as one pilot's game sees it: the mission's targets go in when the host starts it, an enemy we
	/// destroy is reported to the server by its number, one another pilot destroyed goes from our game too (even a
	/// wave that hasn't arrived yet), the game never decides the end itself, a sunk carrier is reported,
	/// and other players' jets don't get the mission-enemy rules.
	/// </summary>
	static void BeginOnline()
	{
		typeof(StrikeMission).GetMethod("beginOnline", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { Interaction.holderAt(0) });
	}

	static void CoopStrike()
	{
		Console.WriteLine("Co-op strike (online)");
		TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		TcpClient mine = new TcpClient();
		mine.Connect(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port);
		TcpClient server = listener.AcceptTcpClient();
		server.ReceiveTimeout = 3000;
		SetStatic(typeof(Client), "client", mine);
		if (GetStatic(typeof(Client), "dataLocker") == null)
			SetStatic(typeof(Client), "dataLocker", new object()); // made when the game connects
		Options.mode = Options.Modes.onlineStrike;
		Options.isPlayingOnline = true;
		BinaryReader fromGame = new BinaryReader(server.GetStream());
		Func<byte[]> nextCommand = () =>
		{
			try
			{
				uint size = fromGame.ReadUInt32();
				return fromGame.ReadBytes((int)size);
			}
			catch (IOException)
			{
				return null;
			}
		};
		try
		{
			const string text = "name: Test Strike\ngoal: destroy\nsam: course 0, 5 miles, count 2, spread 1\ntank: course 90, 6 miles, count 1, after 1\n";
			Check("co-op: the server's mission is read", StrikeMission.setOnlineMission(text) && StrikeMission.current.name == "Test Strike");
			Check("co-op: a game in a co-op strike counts as a strike mission", Options.isStrikeMission && Options.groundAttackRules);
			NewGame();
			AddPlayer();
			WithSounds(() => { NewGame(); AddPlayer(); BeginOnline(); });
			List<Projector> objs = HolderObjects();
			Check("co-op: the targets go in when the host starts", objs.Count == 2, objs.Count + " objects");
			Check("co-op: they are the mission's enemies", objs.TrueForAll(o => StrikeMission.isMissionEnemy(o)));
			Aircraft otherPilot = NewComputerJet("Bob");
			otherPilot.role = OnlineRole.receiver;
			Check("co-op: another player's jet isn't a mission enemy", !StrikeMission.isMissionEnemy(otherPilot));
			Check("co-op: another player's jet doesn't start in the air like an enemy fighter", otherPilot.z < 15000f, "altitude " + otherPilot.z);

			// Pilots are named with their jets once the server has said what they fly; bots and mission enemies aren't.
			Check("jet names: just the call sign until the server says the jet", Common.spokenNameOf(otherPilot) == "Bob", Common.spokenNameOf(otherPilot));
			otherPilot.applyJet(Jets.F15);
			otherPilot.jetAnnounced = true;
			Interaction.addToObjectTable("bob", otherPilot);
			Check("jet names: a pilot in the lock list", Common.spokenNameOf(otherPilot) == "Bob, F-15", Common.spokenNameOf(otherPilot));
			Check("jet names: a pilot known by call sign, as in \"Bob, F-15: Tank destroyed\"", Common.pilotWithJet("Bob") == "Bob, F-15", Common.pilotWithJet("Bob"));
			Check("jet names: a pilot who has left", Common.pilotWithJet("Carol") == "Carol");
			Check("jet names: mission enemies have none", !Common.spokenNameOf(objs[0]).Contains("F-"), Common.spokenNameOf(objs[0]));
			Aircraft victim = NewComputerJet("Cory");
			victim.role = OnlineRole.sender;
			victim.setID("cory", true);
			victim.jetAnnounced = true;
			victim.indicateDestroyedBy(otherPilot);
			byte[] killLine = nextCommand();
			String killText = killLine == null || killLine.Length < 3 ? "nothing sent" : new BinaryReader(new MemoryStream(killLine, 2, killLine.Length - 2)).ReadString();
			Check("jet names: the shoot-down message", killText == "Cory in the F-16 was poned by Bob in the F-15", killText);
			nextCommand(); // the points for the kill
			Interaction.removeFromObjectTable("bob");

			// Bob's game destroyed enemy 0.
			Projector first = null, second = null;
			foreach (Projector o in objs)
			{
				int index = (int)GetField(((IDictionary)GetStatic(typeof(StrikeMission), "enemies"))[o.id], "index");
				if (index == 0) first = o; else second = o;
			}
			StrikeMission.remoteDestroyed(0, "Bob");
			StrikeMission.tick();
			Check("co-op: an enemy another pilot destroyed goes from our game", first != null && first.damage <= 0);
			StrikeMission.onKilled(first); // as Interaction.kill does once it's gone
										   // We destroy enemy 1: the server hears its number, and nothing about Bob's.
			second.damage = 0;
			StrikeMission.onKilled(second);
			byte[] sent = nextCommand();
			Check("co-op: an enemy we destroy is reported by its number",
				sent != null && sent.Length >= 4 && sent[0] == 1 && sent[1] == CSCommon.cmd_strikeDestroyed && BitConverter.ToInt16(sent, 2) == 1,
				sent == null ? "nothing sent" : BitConverter.ToString(sent));
			server.ReceiveTimeout = 300;
			Check("co-op: one another pilot destroyed isn't reported again", nextCommand() == null);
			server.ReceiveTimeout = 3000;

			// Carol destroys the tank before its wave arrives here; when the wave is due, it doesn't come.
			StrikeMission.remoteDestroyed(2, "Carol");
			StrikeMission.tick();
			SetStatic(typeof(StrikeMission), "startedAtMs", Environment.TickCount64 - 70000L);
			SetStatic(typeof(StrikeMission), "lastCheckMs", 0L);
			int before = HolderObjects().Count;
			WithSounds(() => StrikeMission.tick());
			Check("co-op: a wave another pilot already destroyed doesn't arrive", HolderObjects().Count == before, (HolderObjects().Count - before) + " arrived");
			Check("co-op: the game leaves the end to the server", (StrikeRules.Outcome)GetStatic(typeof(StrikeMission), "outcome") == StrikeRules.Outcome.none);

			// A defend mission: an attacker near the carrier wears it down, and the sinking is reported (Dec 2026).
			const string defend = "name: Hold\ngoal: defend\ncarrier: course 0, 3 miles\ntank: course 0, 4 miles, count 1, attacks\n";
			StrikeMission.setOnlineMission(defend);
			WithSounds(() => { NewGame(); AddPlayer(); BeginOnline(); });
			AircraftCarrier held = StrikeMission.missionCarrier;
			int full = held == null ? 0 : held.damage;
			SetStatic(typeof(StrikeMission), "lastCheckMs", 0L);
			WithSounds(() => StrikeMission.tick());
			Check("co-op: an attacker near the carrier damages it", held != null && held.damage < full, held == null ? "no carrier" : full + " then " + held.damage);
			server.ReceiveTimeout = 300;
			Check("co-op: a damaged carrier isn't reported", nextCommand() == null);
			server.ReceiveTimeout = 3000;
			held.damage = 1;
			SetStatic(typeof(StrikeMission), "lastCheckMs", 0L);
			WithSounds(() => StrikeMission.tick());
			WithSounds(held.move);
			sent = nextCommand();
			Check("co-op: a sunk carrier is reported", sent != null && sent.Length >= 2 && sent[1] == CSCommon.cmd_strikeCarrierReached,
				sent == null ? "nothing sent" : BitConverter.ToString(sent));
			Check("co-op: a sunk carrier can't be landed on or targeted", StrikeMission.isCarrierSunk && StrikeMission.missionCarrier == null && !StrikeMission.canLandOnCarrier);

			// Another pilot's game sank it: ours goes down too, and we don't report it again.
			StrikeMission.setOnlineMission(defend);
			WithSounds(() => { NewGame(); AddPlayer(); BeginOnline(); });
			AircraftCarrier sunkHere = StrikeMission.missionCarrier;
			StrikeMission.remoteCarrierSunk("Dave");
			WithSounds(() => StrikeMission.tick());
			Check("co-op: a carrier another pilot's game sank goes down here", StrikeMission.isCarrierSunk && sunkHere != null && sunkHere.damage <= 0);
			if (sunkHere != null)
				WithSounds(sunkHere.move);
			server.ReceiveTimeout = 300;
			Check("co-op: another pilot's sinking isn't reported again", nextCommand() == null);
			server.ReceiveTimeout = 3000;

			// Enemy choppers and jets: each pilot's game flies them itself. They used to wait for moves from the server
			// like other players' jets, so they never turned, climbed or locked on (choppers stayed far below).
			StrikeMission.setOnlineMission("name: Choppers\ngoal: destroy\nchopper: course 0, 4 miles, count 1\nfighter: course 90, 6 miles, count 1\nchopper: course 45, 3 miles, realistic\n");
			WithSounds(() => { NewGame(); AddPlayer(); BeginOnline(); });
			List<Projector> flyers = HolderObjects();
			Check("co-op: the enemy choppers and jet are in", flyers.Count == 3 && flyers.TrueForAll(o => o is Aircraft), flyers.Count + " objects");
			Check("co-op: this game flies the enemy chopper and jet itself", flyers.TrueForAll(o => ((Aircraft)o).flownHere()));
			// Their computer pilots run online without trying to send anything to the server, and the chopper climbs
			// to the player (it starts 1,000 feet below).
			Mission.player.z = 20000f;
			Mission.player.damage = 1000000;
			Mission.player.setID("me", true); // online the server names the player
			Client.hostStartedGame = true;
			SetStatic(typeof(Client), "live", true); // connected
			Aircraft ch = (Aircraft)flyers.Find(o => o is Chopper c && !c.isRealistic);
			Chopper real = (Chopper)flyers.Find(o => o is Chopper c && c.isRealistic);
			string pilotError;
			bool piloted = Finishes(() =>
			{
				for (int t = 0; t < 100; t++)
					foreach (Projector o in flyers)
						WithSounds(o.move);
			}, 30000, out pilotError);
			Check("co-op: the enemy pilots fly for 10 seconds without an error", piloted, pilotError);
			Check("co-op: the enemy chopper locks on to the player", ch.weapon.lockIndex == Mission.player.id, "lock " + ch.weapon.lockIndex);
			Check("co-op: the enemy chopper climbs to the player", Math.Abs(ch.z - Mission.player.z) < 1f, "chopper at " + ch.z);
			Check("co-op: a realistic chopper goes for the player too", real != null && real.isAttacking && real.weapon.lockIndex == Mission.player.id
				&& Degrees.getDifference(real.direction, Degrees.GetDegreesBetween(real.x, real.y, Mission.player.x, Mission.player.y)) <= 5);
			Check("co-op: nothing about them is sent to the server", server.Available == 0, server.Available + " bytes");
			Client.hostStartedGame = false;
			SetStatic(typeof(Client), "live", false);
			Aircraft someoneElse = NewComputerJet("Ann");
			someoneElse.role = OnlineRole.receiver;
			Check("co-op: another player's jet is still flown by their own game", !someoneElse.flownHere());
			CoopMarks(nextCommand);
			CoopAreas(nextCommand);
			CoopNewUnits(nextCommand);
			CoopRespawn();
			CoopPartway();
		}
		finally
		{
			SetStatic(typeof(Client), "client", null);
			mine.Close();
			server.Close();
			listener.Stop();
			Options.isPlayingOnline = false;
			Options.entryMode = 0;
			Options.mode = Options.Modes.deathMatch;
			StrikeMission.current = null;
		}
	}

	/// <summary>Joining a co-op strike under way (Dec 31 2026): what's gone stays gone, waves that came are there, and the clock is the server's.</summary>
	static void CoopPartway()
	{
		Func<List<int>> here = () =>
		{
			List<int> list = new List<int>();
			foreach (object l in ((IDictionary)GetStatic(typeof(StrikeMission), "enemies")).Values)
				list.Add((int)GetField(l, "index"));
			list.Sort();
			return list;
		};
		StrikeMission.setOnlineMission("name: Late\ngoal: destroy\ntime limit: 20\ncarrier: course 180, 6 miles\nsam: course 0, 30 miles, count 3\ntank: course 90, 30 miles, count 2, after 5\ntank: course 90, 40 miles, count 1, after 15\n");
		StrikeMission.serverStanding(10 * 60000, true, new List<int> { 1, 3 }, new List<int>());
		StrikeMission.remoteDestroyed(0, "Bob"); // while our game was getting ready
		WithSounds(() => { NewGame(); AddPlayer(); StrikeMission.tick(); });
		Check("partway: nothing happens before the mission is in", here().Count == 0 && !StrikeMission.isCarrierSunk);
		WithSounds(BeginOnline);
		Check("partway: what's destroyed isn't there, and a wave that came is", String.Join(",", here()) == "0,2,4", String.Join(",", here()));
		Check("partway: the clock is the server's", Math.Abs(StrikeMission.elapsedSeconds - 600) < 5, StrikeMission.elapsedSeconds + " s");
		SetStatic(typeof(StrikeMission), "lastCheckMs", 0L);
		WithSounds(() => StrikeMission.tick());
		Check("partway: one destroyed as we came in goes too", ((IDictionary)GetStatic(typeof(StrikeMission), "enemies")).Values.Cast<object>().Count(l => ((Projector)GetField(l, "obj")).damage > 0) == 2);
		Check("partway: the carrier is sunk here too", StrikeMission.isCarrierSunk && StrikeMission.missionCarrier == null);
		Check("partway: the wave that came doesn't come again, and the next one is still to come", here().Count == 3 && StrikeMission.statusText(null).Contains("1 more enemy"), StrikeMission.statusText(null));

		StrikeMission.setOnlineMission("name: Late squad\ngoal: destroy\nally: course 0, 3 miles, count 3\nally tank: course 0, 2 miles, count 2\nfighter: course 90, 60 miles, count 3\n");
		StrikeMission.serverStanding(60000, false, new List<int> { 0 }, new List<int> { 2, SquadLink.FirstGroundUnit });
		WithSounds(() => { NewGame(); AddPlayer(); BeginOnline(); });
		Check("partway: lost allies aren't there, and the others keep their numbers",
			String.Join(",", StrikeMission.livingAllies().Select(a => a.squadNumber)) == "1,3"
			&& String.Join(",", StrikeMission.livingGroundAllies().Select(a => a.groundNumber)) == (SquadLink.FirstGroundUnit + 1).ToString());
		Check("partway: nor are destroyed enemy aircraft", String.Join(",", here()) == "1,2", String.Join(",", here()));

		StrikeMission.setOnlineMission("name: Next\ngoal: destroy\nsam: course 0, 30 miles, count 3\n");
		WithSounds(() => { NewGame(); AddPlayer(); BeginOnline(); });
		Check("partway: the next mission starts from the beginning", here().Count == 3 && StrikeMission.elapsedSeconds < 5);
	}

	/// <summary>Shot down in a co-op strike with respawns: watching, the wait, Enter, and the new jet (Dec 2026).</summary>
	static void CoopRespawn()
	{
		StrikeMission.setOnlineMission("name: Back\ngoal: destroy\nrespawns: 2\nsam: course 0, 5 miles\n");
		WithSounds(() => { NewGame(); AddPlayer(); BeginOnline(); });
		Aircraft old = NewComputerJet("Cory");
		Mission.player = old;
		old.setID("me-again", true);
		old.applyJet(Jets.F15); // the server had us fly this one
		object senders = GetStatic(typeof(Client), "senders");
		SetStatic(typeof(Client), "senders", Activator.CreateInstance(typeof(Client).GetField("senders", BindingFlags.Static | BindingFlags.NonPublic).FieldType));
		SetStatic(typeof(Client), "m_serverTag", "me-again");
		try
		{
			StrikeMission.beginWatchingAfterDown();
			SetStatic(typeof(Client), "live", true); // connected
			DSound.setVolumeOfSounds(0f); // as the message after a crash does
			StrikeMission.watchAfterDown();
			Check("watching: the game is heard again after a crash muted it", DSound.getVolumeOfSounds() == 1f, "level " + DSound.getVolumeOfSounds());
			SetStatic(typeof(Interaction), "gameNumber", (int)GetStatic(typeof(Interaction), "gameNumber") + 1); // ends its spectator thread
			((System.Threading.Thread)GetStatic(typeof(Interaction), "spectatorThread")).Join(5000);
			old.damage = 0;
			Interaction.removeFromObjectTable(old.id);
			Interaction.holderAt(0).remove(old);
			Check("respawn: nothing happens until the server says", !StrikeMission.respawnTick(false, false) && !StrikeMission.respawnTick(true, false));
			StrikeMission.serverRespawn(0, 180, 2);
			Check("respawn: the status says how long is left", StrikeMission.statusText(null).Contains("You can respawn in 3 minutes. You have 2 respawns left."), StrikeMission.statusText(null));
			StrikeMission.respawnTick(false, false);
			StrikeMission.respawnTick(true, false);
			Check("respawn: Enter too soon doesn't ask the server", (long)GetStatic(typeof(StrikeMission), "respawnAskedMs") == 0);
			SetStatic(typeof(StrikeMission), "respawnAtMs", 0L);
			StrikeMission.respawnTick(true, false);
			Check("respawn: Enter still held doesn't ask", (long)GetStatic(typeof(StrikeMission), "respawnAskedMs") == 0);
			StrikeMission.respawnTick(false, false);
			StrikeMission.respawnTick(true, true);
			Check("respawn: the Enter that closed a menu doesn't ask", (long)GetStatic(typeof(StrikeMission), "respawnAskedMs") == 0);
			StrikeMission.respawnTick(false, false);
			StrikeMission.respawnTick(true, false);
			Check("respawn: Enter after the wait asks the server", (long)GetStatic(typeof(StrikeMission), "respawnAskedMs") != 0);
			StrikeMission.serverRespawn(1, 0, 1);
			Check("respawn: granted", StrikeMission.respawnTick(false, false));
			int targets = HolderObjects().Count;
			KeyMap.initialize(); // the new jet reads the keyboard on a thread of its own
			WithSounds(() => typeof(Interaction).GetMethod("respawnInStrike", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null));
			Interaction.holderAt(0).stopNow();
			SetStatic(typeof(Client), "live", true); // connected
			Aircraft mine = (Aircraft)Mission.player;
			typeof(Aircraft).GetMethod("terminateInput", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(mine, null);
			((System.Threading.Thread)GetField(mine, "inputThread")).Join(5000);
			Check("respawn: a new jet for the player, whole and on the runway", mine != old && mine.damage > 0 && mine.z == 0f && mine.x == 0f && mine.y == 0f, mine.damage + " at " + mine.z);
			Check("respawn: the same kind of jet, under the same id", mine.jet == Jets.F15 && mine.id == "me-again" && mine.role == OnlineRole.sender);
			Check("respawn: a pilot again, and the game goes on", Options.entryMode == 0 && !StrikeMission.isWatchingAfterDown && !Interaction.isGameFinished());
			Check("respawn: the strike's targets are as they were", targets >= 1 && StrikeMission.statusText(null).StartsWith("1 SAM"), StrikeMission.statusText(null));
		}
		finally
		{
			SetStatic(typeof(Client), "senders", senders);
			SetStatic(typeof(Client), "live", false);
		}
	}

	static object GetStatic(Type type, string field)
	{
		return type.GetField(field, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).GetValue(null);
	}

	static void ComputerJetStallAndRecovery()
	{
		Console.WriteLine("A computer jet stalling and recovering");
		NewGame();
		AddPlayer();
		bool realistic = Options.realisticFlight;
		Options.realisticFlight = true;
		try
		{
			Aircraft bot = NewComputerJet("f2");
			bot.isOnRunway = false;
			SetField(bot, "firstMove", false);
			bot.z = 20000f;
			bot.speed = 50f; // far below the stall speed
			string error;
			bool ok = Finishes(() =>
			{
				for (int i = 0; i < 5; i++)
					WithSounds(bot.move);
			}, 5000, out error);
			Check("A slow computer jet flies a few ticks", ok, error);
			Check("It is stalling", (bool)GetField(bot, "isFalling"));
			bot.speed = 600f; // back above the stall speed
			ok = Finishes(() =>
			{
				for (int i = 0; i < 5; i++)
					WithSounds(bot.move);
			}, 5000, out error);
			Check("It recovers from the stall without touching the player's stall alarm", ok, error);
			Check("It is no longer stalling", !(bool)GetField(bot, "isFalling"));
		}
		finally
		{
			Options.realisticFlight = realistic;
		}
	}
}

/// <summary>Silent stand-ins for the sound, speech and input systems: every call does nothing and returns a default.</summary>
// A screen reader that says when it has finished, as the Mac's speech synthesizer does.
class TimedSpeech : ISpeechBackend
{
	public readonly List<(string text, bool interrupt)> Said = new List<(string, bool)>();
	public int MillisecondsPerLine = 400;
	public bool CanTell = true;
	public bool Running = true;
	public readonly List<string> VoiceSaid = new List<string>();
	DateTime doneAt = DateTime.MinValue, voiceDoneAt = DateTime.MinValue;

	public void InitializeScreenReaders() { }
	public bool SpeakThroughScreenReader(string text, bool interrupt)
	{
		if (!Running)
			return false;
		lock (Said)
		{
			Said.Add((text, interrupt));
			DateTime start = interrupt || DateTime.UtcNow > doneAt ? DateTime.UtcNow : doneAt; // queued after what's playing
			doneAt = start.AddMilliseconds(MillisecondsPerLine);
		}
		return true;
	}
	public bool? IsScreenReaderSpeaking { get { if (!CanTell) return null; lock (Said) return DateTime.UtcNow < doneAt; } }
	public ScreenReaderOutput ScreenReaderOutput { get; set; }
	public void StopScreenReader() { lock (Said) doneAt = DateTime.MinValue; }
	public void SpeakWithVoice(string text) { VoiceSaid.Add(text); voiceDoneAt = DateTime.UtcNow.AddMilliseconds(MillisecondsPerLine); }
	public bool IsVoiceSpeaking { get { return DateTime.UtcNow < voiceDoneAt; } }
	public void StopVoice() { voiceDoneAt = DateTime.MinValue; }
	public string[] ListVoices() { return new string[0]; }
	public void SetVoiceOptions(string voice, int rate) { }
	public bool UsesEngineVoice { get { return false; } }
	public EngineVoice[] ListEngineVoices() { return new EngineVoice[0]; }
	public void SetEngineVoice(string id, int rate) { }
	public void EnableScreenReaderKeys() { }
	public void DisableScreenReaderKeys() { }
}

class Stand : DispatchProxy
{
	public static volatile bool SoundsKeepPlaying;

	/// <summary>Where the game last told the sound code the listener is, and the last 3D sound.</summary>
	public static System.Numerics.Vector3 ListenerAt, SoundAt;
	public static float SoundLevel;

	/// <summary>Which key the stand-in keyboard has held down; Unknown is a keyboard that can't be read, as before.</summary>
	/// <summary>Set when a menu looks at the End key, which it only does once it waits for a choice.</summary>
	public static volatile bool MenuListens;
	/// <summary>Set when the game has noticed the held key.</summary>
	public static volatile bool KeySeen;
	public static volatile BPCSharedComponent.Input.Key HeldKey = BPCSharedComponent.Input.Key.Unknown;

	private float volume; // of a stand-in sound

	public static T In<T>() where T : class
	{
		return Create<T, Stand>();
	}

	protected override object Invoke(MethodInfo method, object[] args)
	{
		Type r = method.ReturnType;
		if (method.Name == "SetListenerPosition")
			ListenerAt = new System.Numerics.Vector3((float)args[0], (float)args[1], (float)args[2]);
		else if (method.Name == "Apply3D")
		{
			SoundAt = new System.Numerics.Vector3((float)args[1], (float)args[2], (float)args[3]);
			SoundLevel = (float)args[8];
		}
		else if (method.Name == "set_Volume")
			volume = (float)args[0];
		if (r == typeof(void))
			return null;
		if (method.Name == "get_Volume")
			return volume;
		if (r == typeof(ISoundVoice))
			return In<ISoundVoice>();
		if (r == typeof(IStreamVoice))
			return In<IStreamVoice>();
		if (method.Name == "TryAcquireKeyboard" || method.Name == "TryPollKeyboard" || method.Name == "get_IsKeyboardAcquired")
			return HeldKey != BPCSharedComponent.Input.Key.Unknown;
		if (method.Name == "IsPressed" && (BPCSharedComponent.Input.Key)args[0] == BPCSharedComponent.Input.Key.End)
			MenuListens = true;
		if (method.Name == "IsPressed")
		{
			if (HeldKey == BPCSharedComponent.Input.Key.Unknown || (BPCSharedComponent.Input.Key)args[0] != HeldKey)
				return false;
			KeySeen = true;
			return true;
		}
		if (method.Name == "get_PressedKeys")
			return HeldKey == BPCSharedComponent.Input.Key.Unknown ? new BPCSharedComponent.Input.Key[0] : new[] { HeldKey };
		if (method.Name == "get_BuffersQueued")
			return SoundsKeepPlaying ? 1 : 0;
		if (r == typeof(float) && method.Name == "get_FrequencyRatio")
			return 1f;
		if (r == typeof(string))
			return "";
		if (r.IsValueType)
			return Activator.CreateInstance(r);
		if (r.IsArray)
			return Array.CreateInstance(r.GetElementType(), 0);
		return null;
	}
}

/// <summary>A stand-in for a stick nobody touches: every call does nothing.</summary>
public class CentredStick : System.Reflection.DispatchProxy
{
	protected override object Invoke(System.Reflection.MethodInfo method, object[] args)
	{
		System.Type t = method.ReturnType;
		return t.IsValueType && t != typeof(void) ? System.Activator.CreateInstance(t) : null;
	}
}
