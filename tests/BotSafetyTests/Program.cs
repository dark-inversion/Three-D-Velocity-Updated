using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using BPCSharedComponent.ExtendedAudio;
using BPCSharedComponent.Platform;
using TDV;

// Each check runs the real game code. Anything that used to hang is run on its own thread with a time limit,
// so a regression shows up as a FAIL instead of a test run that never ends.
static class Program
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
		if (!t.Join(milliseconds)) {
			error = "still running after " + milliseconds + " ms";
			return false;
		}
		if (thrown == null) {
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
				if (candidate.Name == method && candidate.GetParameters().Length == args.Length) {
					m = candidate;
					break;
				}
		if (m == null)
			throw new MissingMethodException(target.GetType().Name, method);
		return m.Invoke(target, args);
	}

	static void SetField(object target, string field, object value)
	{
		for (Type t = target.GetType(); t != null; t = t.BaseType) {
			FieldInfo f = t.GetField(field, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
			if (f != null) {
				f.SetValue(target, value);
				return;
			}
		}
		throw new MissingFieldException(target.GetType().Name, field);
	}

	static object GetField(object target, string field)
	{
		for (Type t = target.GetType(); t != null; t = t.BaseType) {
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
		for (int attempt = 0; attempt < 300; attempt++) {
			try {
				action();
				return;
			} catch (Exception e) when (MissingSound(e) != null) {
				string file = MissingSound(e);
				Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file)));
				File.WriteAllBytes(file, new byte[0]);
			}
		}
		throw new InvalidOperationException("Too many sounds missing.");
	}

	static string MissingSound(Exception e)
	{
		if (e is TargetInvocationException && e.InnerException != null)
			e = e.InnerException;
		const string start = "The sound ", end = " could not be found.";
		if (!(e is ArgumentException) || !e.Message.StartsWith(start) || !e.Message.EndsWith(end))
			return null;
		return e.Message.Substring(start.Length, e.Message.Length - start.Length - end.Length);
	}

	static int Main()
	{
		soundRoot = Path.Combine(Path.GetTempPath(), "tdv-bot-tests-" + Environment.ProcessId);
		Directory.CreateDirectory(soundRoot);
		Directory.SetCurrentDirectory(soundRoot);
		PlatformServices.Audio = Stand.In<IAudioBackend>();
		PlatformServices.Speech = Stand.In<ISpeechBackend>();
		PlatformServices.Input = Stand.In<IInputBackend>();
		PlatformServices.Desktop = Stand.In<IDesktop>();
		DSound.SoundPath = "s";
		DSound.NSoundPath = "s/n";
		DSound.NumPath = "s/n/ns";
		Options.mode = Options.Modes.deathMatch;
		try {
			SoundsThatWereNeverLoaded();
			LocksDroppedByTheNetwork();
			ComputerJetCrashSound();
			SpectatorSwitchingPlanes();
			ComputerJetStallAndRecovery();
		} finally {
			Directory.SetCurrentDirectory(Path.GetTempPath());
			try { Directory.Delete(soundRoot, true); } catch (IOException) { }
		}
		Console.WriteLine(failures == 0 ? "All bot safety checks passed." : failures + " check(s) failed.");
		return failures == 0 ? 0 : 1;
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
		try {
			for (int tick = 0; tick < 200000; tick++) {
				hunter.applyPendingLockClears(); // what Holder does before each move
				if (!hunter.weapon.isValidLock())
					hunter.weapon.lockIndex = prey.id;
				if (hunter.weapon.isValidLock()) {
					float distance = Math.Abs(hunter.z - hunter.weapon.getLockedTarget().z);
					if (distance < 0f)
						failure = "impossible distance";
				}
			}
		} catch (Exception e) {
			failure = e.GetType().Name + ": " + e.Message;
		} finally {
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
		try {
			Aircraft bot = NewComputerJet("f1");
			string error;
			bool done = Finishes(() => WithSounds(() => Call(bot, "die", Interaction.Cause.stalled)), 3000, out error);
			Check("A computer jet that stalls into the ground doesn't hold up the game while its crash sound plays", done, error);
		} finally {
			Stand.SoundsKeepPlaying = false;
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

	static void ComputerJetStallAndRecovery()
	{
		Console.WriteLine("A computer jet stalling and recovering");
		NewGame();
		AddPlayer();
		bool realistic = Options.realisticFlight;
		Options.realisticFlight = true;
		try {
			Aircraft bot = NewComputerJet("f2");
			bot.isOnRunway = false;
			SetField(bot, "firstMove", false);
			bot.z = 20000f;
			bot.speed = 50f; // far below the stall speed
			string error;
			bool ok = Finishes(() => {
				for (int i = 0; i < 5; i++)
					WithSounds(bot.move);
			}, 5000, out error);
			Check("A slow computer jet flies a few ticks", ok, error);
			Check("It is stalling", (bool)GetField(bot, "isFalling"));
			bot.speed = 600f; // back above the stall speed
			ok = Finishes(() => {
				for (int i = 0; i < 5; i++)
					WithSounds(bot.move);
			}, 5000, out error);
			Check("It recovers from the stall without touching the player's stall alarm", ok, error);
			Check("It is no longer stalling", !(bool)GetField(bot, "isFalling"));
		} finally {
			Options.realisticFlight = realistic;
		}
	}
}

/// <summary>Silent stand-ins for the sound, speech and input systems: every call does nothing and returns a default.</summary>
class Stand : DispatchProxy
{
	public static volatile bool SoundsKeepPlaying;

	public static T In<T>() where T : class
	{
		return Create<T, Stand>();
	}

	protected override object Invoke(MethodInfo method, object[] args)
	{
		Type r = method.ReturnType;
		if (r == typeof(void))
			return null;
		if (r == typeof(ISoundVoice))
			return In<ISoundVoice>();
		if (r == typeof(IStreamVoice))
			return In<IStreamVoice>();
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
