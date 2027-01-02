using System;
using System.IO;
using System.Linq;
using System.Threading;
using BPCSharedComponent.ExtendedAudio;
using BPCSharedComponent.Platform;
using BPCSharedComponent.VectorCalculation;
using TDV;

// Saving and loading the story, and the simulations' scores, when something goes wrong. The problems were found by
// MG Bledig in the original game.
static partial class Program
{
	/// <summary>The story's real mission with the player's jet, every kind of enemy, and one of every weapon in flight.</summary>
	static void BusyStory()
	{
		StopListening();
		NewGame();
		Options.mode = Options.Modes.mission;
		Mission.racingScore = Mission.deathMatchScore = 250;
		Mission.racesComplete = Mission.deathMatchesComplete = 20;
		Mission.writeToFile();
		WithSounds(() =>
		{
			StopListening();
			NewGame();
			Mission.player = new Aircraft(0, 1500, "o", false, new Track(Options.currentTrack));
			Interaction.holderAt(0).add(Mission.player);
			Mission.enterMissionMode();
		});
		foreach (string name in new[] { "c", "db", "f1" })
			WithSounds(() => Interaction.holderAt(0).add(Mission.createNewObject(name)));
		Projector enemy = Mission.darkBlaze;
		foreach (WeaponTypes type in Enum.GetValues(typeof(WeaponTypes)))
		{
			if (type == WeaponTypes.landingBeaconLock)
				continue;
			Weapons fires = type == WeaponTypes.cruiseMissile ? Mission.darkBlaze.weapon : Mission.player.weapon;
			fires.setAmmunitionFor(type, 5);
			WithSounds(() => Call(fires, "createNewWeapon", type, type == WeaponTypes.cruiseMissile ? Mission.player : enemy, new BPCSharedComponent.VectorCalculation.Range(1f, 1000f)));
		}
		Mission.player.x = 12.5f;
	}

	static int Shots(MissionObjectBase owner)
	{
		return ((System.Collections.ICollection)GetField(owner.weapon, "validWeaponsArray")).Count;
	}

	/// <summary>
	/// Ends the threads that read the keys for the player's jet (and for half made ones), which would keep the tests running.
	/// </summary>
	static void StopListening()
	{
		if (Interaction.theArray != null)
			foreach (Aircraft jet in Interaction.theArray.Values.Append(Mission.player).OfType<Aircraft>())
				SetField(jet, "stopInput", true);
	}

	static void StorySaves()
	{
		Console.WriteLine("Saving and loading the story");
		if (!CopyGameFiles())
		{
			Check("The game's own files are there (run: git submodule update --init)", false);
			return;
		}
		IGameWindow window = Common.mainGUI;
		Options.Modes wasMode = Options.mode;
		OggBuffer music = Common.music;
		bool wasFromMenu = Options.loadedFromMainMenu, wasDemo = Options.isDemo;
		int wasWait = Holder.HaultWaitMs;
		string slot = Path.Combine(TDV.Addendums.File.appPath, "mission_save1.tdv");
		string error;
		try
		{
			KeyMap.initialize(KeyMap.Device.keyboard); // the jet listens for keys
			Common.mainGUI = Stand.In<IGameWindow>();
			Options.isDemo = Options.loadedFromMainMenu = false;
			// Twice, since an object or a shot that found its sound missing the first time is left half made.
			bool built = Finishes(() => { BusyStory(); BusyStory(); }, 20000, out error);
			Check("The story is set up", built, error);
			if (!built)
				return;
			int ours = Shots(Mission.player), theirs = Shots(Mission.darkBlaze);
			Check("with every weapon in flight", ours == 8 && theirs == 1, ours + " and " + theirs);
			Holder weapons = Interaction.holderAt(1);
			weapons.haulted = true;
			Check("It saves", Finishes(() => Common.saveGame(1), 5000, out error), error);
			byte[] whole = File.ReadAllBytes(slot);
			Check("The save is whole", StorySave.isWhole(whole), whole.Length + " bytes");
			// Cutting off the very last byte only shows if the check reads exactly what the game saved.
			int[] cuts = Enumerable.Range(0, 400).Select(i => (int)((long)i * whole.Length / 400)).Append(whole.Length - 1).ToArray();
			Check("Cut off anywhere, it isn't", cuts.All(n => !StorySave.isWhole(whole[..n])), String.Join(", ", cuts.Where(n => StorySave.isWhole(whole[..n]))));
			byte[] old = (byte[])whole.Clone();
			BitConverter.GetBytes(2.3f).CopyTo(old, 0);
			Check("A save from before 2.4 isn't loaded", !StorySave.isWhole(old));
			Random random = new Random(1);
			byte[] noise = new byte[5000];
			bool calm = Finishes(() =>
			{
				for (int i = 0; i < 2000; i++)
				{
					byte[] spoiled = (byte[])whole.Clone();
					random.NextBytes(noise);
					Array.Copy(noise, 0, spoiled, random.Next(4, spoiled.Length - 50), 50);
					StorySave.isWhole(spoiled);
				}
			}, 20000, out error);
			Check("Spoiled saves never crash the check", calm, error);

			// A save that can't be finished.
			bool threw = false;
			try { StorySave.replace(slot, w => { w.Write(1); throw new IOException("disk full"); }); }
			catch (IOException) { threw = true; }
			Check("A save that fails keeps the old one", threw && File.ReadAllBytes(slot).SequenceEqual(whole) && !File.Exists(slot + ".tmp"));
			weapons.haulted = false;
			weapons.changeHaultStatus(true);
			Holder.HaultWaitMs = 200;
			bool ended = Finishes(() => Common.saveGame(1), 3000, out error);
			Check("Saving gives up if the weapons don't stop", !ended && error.StartsWith("IOException"), error);
			Check("and keeps the old save", File.ReadAllBytes(slot).SequenceEqual(whole));
			Check("Stopping the weapons for a scene gives up too", Finishes(() => Interaction.stopAndMute(true), 3000, out error), error);

			// A damaged save, loaded in flight.
			int objects = Interaction.length;
			Projector player = Mission.player;
			File.WriteAllBytes(slot, whole[..(whole.Length / 2)]);
			bool loaded = true;
			Check("A damaged save is refused without a crash", Finishes(() => loaded = Common.loadGame(1), 3000, out error) && !loaded, error);
			Check("and the flight goes on", Interaction.length == objects && Mission.player == player && !Options.isLoading && !Options.initializingLoad
				&& HolderObjects().Count > 48);
			Check("An empty slot is refused", !Common.loadGame(3));

			// The good one, loaded from the main menu as after starting the game again.
			File.WriteAllBytes(slot, whole);
			Options.loadedFromMainMenu = true;
			WithSounds(() => Common.music = DSound.loadMusicFile(DSound.SoundPath + "/ms1.ogg")); // the menu's, which loading fades out
			bool done = Finishes(() => WithSounds(() => { StopListening(); NewGame(); loaded = Common.loadGame(1); }), 20000, out error);
			Check("The good save loads", done && loaded, error);
			Check("with everything in it", Interaction.length == objects && Mission.player != player && Mission.player.x == 12.5f
				&& Shots(Mission.player) == ours && Shots(Mission.darkBlaze) == theirs, Interaction.length + " of " + objects);
			Check("and loading is over", !Options.isLoading && !Options.initializingLoad && Common.inFile == null);

			// A holder that really runs.
			Options.loadedFromMainMenu = false;
			NewGame();
			Holder.HaultWaitMs = wasWait;
			WeaponsHolder running = (WeaponsHolder)Interaction.holderAt(1);
			Options.isLoading = true; // an empty game counts as finished, which would end it
			running.changeHaultStatus(true);
			running.startThread();
			Check("A holder asked to stop is waited for", running.waitForHault());
			running.haulted = false;
			SetField(running, "requestedHault", false);
			Options.isLoading = false;
			Options.abortGame = true;
			Check("One that isn't asked to isn't", Finishes(() => running.waitForHault(), 1000, out error), error);
			Thread ticking = running.getAssociatedThread();
			Check("It ends", ticking.Join(3000));
			Options.abortGame = false;

			// The simulations' scores.
			Mission.racingScore = 20; Mission.racesComplete = 4; Mission.deathMatchScore = 6; Mission.deathMatchesComplete = 2;
			byte[] half = { 20, 4 };
			File.WriteAllBytes(Mission.missionFile, half);
			Check("Damaged scores aren't read", !Mission.readFromFile() && Mission.racingScore == 20 && Mission.deathMatchScore == 6);
			Mission.writeToFile();
			Check("or written over", File.ReadAllBytes(Mission.missionFile).SequenceEqual(half));
			Check("The story doesn't start with them", Finishes(() => loaded = Mission.enterMissionMode(), 3000, out error) && !loaded, error);
			Options.loadedFromMainMenu = true;
			Check("but a loaded one does", Finishes(() => WithSounds(() => loaded = Mission.enterMissionMode()), 3000, out error) && loaded, error);
			Mission.resetStory();
			Mission.writeToFile();
			Check("and a reset puts them right", Mission.readFromFile() && File.ReadAllBytes(Mission.missionFile).Length == 4);
		}
		finally
		{
			StopListening();
			ShortOgg = null;
			Common.music = music;
			Common.mainGUI = window;
			Options.mode = wasMode;
			Options.loadedFromMainMenu = wasFromMenu;
			Options.isDemo = wasDemo;
			Options.isLoading = Options.initializingLoad = Options.abortGame = false;
			Holder.HaultWaitMs = wasWait;
			foreach (string f in new[] { slot, slot.Replace(".tdv", ".jet"), Mission.missionFile })
				File.Delete(f);
			Mission.reset(Options.Modes.racing);
			Mission.reset(Options.Modes.deathMatch);
			NewGame();
		}
	}

	static void RaceTurnBrake()
	{
		Console.WriteLine("The speed brake in a race turn");
		NewGame();
		AddPlayer();
		Aircraft jet = NewComputerJet("f1");
		SetField(jet, "m_currentStraightaway", new Straightaway(90, 5f, 0, 1));
		jet.GetType().GetProperty("isInTurn", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(jet, true);
		// From each heading, one tick of turning: toward the next stretch, exactly onto it, and away from it.
		bool Brakes(int from, string turn, out int to)
		{
			jet.direction = from;
			SetField(jet, "isBraking", false);
			WithSounds(() => Call(jet, turn, false));
			to = jet.direction;
			return (bool)GetField(jet, "isBraking");
		}
		int to;
		const int step = 2; // degrees in a tick
		SetField(jet, "m_rudderTurnRate", step * 1000 / Common.intervalMS);
		Check("Turning toward it doesn't brake", !Brakes(60, "turnRight", out to) && !Brakes(120, "turnLeft", out to));
		Check("Arriving from the left doesn't brake", !Brakes(90 - step, "turnRight", out to) && to == 90, "to " + to);
		Check("Arriving from the right doesn't brake", !Brakes(90 + step, "turnLeft", out to) && to == 90, "to " + to);
		Check("Turning away still brakes", Brakes(120, "turnRight", out to) && Brakes(60, "turnLeft", out to));
	}
}
