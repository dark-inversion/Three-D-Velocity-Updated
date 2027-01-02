// On-foot fights, and parts of the story, landing call, menus and key maps that no other check ran through (Jan 2027).
// They were written before unused code was removed from these places, and passed both before and after.
using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Reflection;
using System.Threading;
using BPCSharedComponent.ExtendedAudio;
using BPCSharedComponent.Input;
using TDV;

static partial class Program
{
	static void OnFootAndStory(string only = null)
	{
		if (!CopyGameFiles())
		{
			Check("The game's own files are there (run: git submodule update --init)", false);
			return;
		}
		try
		{
			foreach (Action part in new Action[] { OnFootFights, WholeFights, StoryMissionStarts, RecordingsPlayToTheEnd, TowerAsksYouToLand, NearestObject, StrikeMissionMenu, MappedKeysAreKept })
				if (only == null || only == "all" || only == part.Method.Name)
					part();
		}
		finally
		{
			ShortOgg = null;
		}
	}

	/// <summary>The fights' path files (maps/map1.tdv to map4.tdv) and a short recording, from the binaries submodule.</summary>
	static bool CopyGameFiles()
	{
		for (DirectoryInfo d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
		{
			string maps = Path.Combine(d.FullName, "TDV", "Three-D-Velocity-Binaries", "maps");
			if (!File.Exists(Path.Combine(maps, "map1.tdv")))
				continue;
			Directory.CreateDirectory("maps");
			for (int i = 1; i <= 4; i++)
				File.Copy(Path.Combine(maps, "map" + i + ".tdv"), "maps/map" + i + ".tdv", true);
			FileInfo[] recordings = new DirectoryInfo(Path.Combine(maps, "..", "s")).GetFiles("*.ogg");
			Array.Sort(recordings, (a, b) => a.Length.CompareTo(b.Length));
			ShortOgg = File.ReadAllBytes(recordings[0].FullName);
			return true;
		}
		return false;
	}

	static List<Furniture> room;

	/// <summary>The room of the first fight (Interaction.runFight), with the player and the opponent where asked.</summary>
	static Person SetUpFight(int px, int py, int ox, int oy)
	{
		Mission.fightType = Interaction.FightType.betrayal;
		Person me = NewFighter(px, py, 1000, false), them = NewFighter(ox, oy, 3000, true);
		Interaction.player = me;
		room = new List<Furniture> { new Wall(10, 10, 1000, 10, 0), new Wall(1, 10, 1000, 10, 0), new Wall(10, 1, 1000, 0, 10),
			new Wall(10, 20, 1000, 0, 10), new Shelf(3, 19, 1000, 0, 1), new Shelf(7, 19, 1000, 0, 1), new Desk(5, 5, 500, 1, 1) };
		MapNode.buildMap(room, 10, 20);
		MapNode.loadAStarFromFile("maps/map1.tdv");
		foreach (Person p in new[] { me, them })
		{
			p.things.Add(me);
			p.things.Add(them);
			p.things.AddRange(room);
		}
		return them;
	}

	static Person NewFighter(int x, int y, int damage, bool isAI)
	{
		Person p = null;
		WithSounds(() =>
		{
			p = new Person(x, y, damage, isAI);
			p.initializePunchedSound("fp", 4, "fp1", 4);
			p.initializeSwingSound("fsw", 3, "fsw1", 3);
			p.initializeStepSound("fo", 2);
			p.initializeThrowSounds("ft", 3, "ft1", 2);
		});
		return p;
	}

	/// <summary>Moves everyone as the fight does, until the condition holds. False if it doesn't in time.</summary>
	static bool Fight(Person them, double seconds, Func<bool> until)
	{
		DateTime end = DateTime.Now.AddSeconds(seconds);
		while (DateTime.Now < end)
		{
			WithSounds(() => Interaction.player.move());
			WithSounds(() => them.move());
			if (until())
				return true;
			Thread.Sleep(5);
		}
		return false;
	}

	static void OnFootFights()
	{
		Console.WriteLine("On-foot fights");
		try
		{
			// You grab them, drag them along, and throw them by letting go of the key.
			Person them = SetUpFight(3, 10, 4, 10), me = Interaction.player;
			int health = them.damage;
			Stand.HeldKey = Key.LeftControl;
			me.move();
			Check("Holding Control grabs someone next to you", them.inactive() && GetField(me, "grabTarget") == them);
			Check("Someone you hold doesn't block your way", !them.isBlocked(4, 10));
			int wasX = me.x, wasY = me.y;
			me.move(Person.MovementDirection.north, true);
			Check("They are dragged along", me.y == wasY + 1 && them.x == wasX && them.y == wasY, "you " + me + ", them " + them);
			them.move();
			Check("They can't move while held", them.x == wasX && them.y == wasY && them.inactive());
			Stand.HeldKey = Key.Unknown;
			WithSounds(() => me.move());
			Check("Letting go of Control throws them", !them.inactive() && GetField(me, "grabTarget") == null && them.damage < health, "health " + health + " to " + them.damage);
			Check("They are stunned for a while and block the way again", them.isStunned() && them.isBlocked(them.x, them.y));

			// A punch lands on whoever is next to you.
			them = SetUpFight(3, 10, 4, 10);
			me = Interaction.player;
			Stand.HeldKey = Key.Space;
			me.move();
			Stand.HeldKey = Key.Unknown;
			Thread.Sleep(250);
			me.move();
			Check("Space punches them", them.damage < 3000 && them.damage >= 2900, "health " + them.damage);

			// They come after you from across the room, and grab you.
			them = SetUpFight(3, 3, 3, 15);
			me = Interaction.player;
			bool came = Fight(them, 15, () => them.isInRange(me));
			Check("They come after you from across the room", came, "you " + me + ", them " + them);
			// Each time they pick at random whether to throw you (about 7 in 10) or just let go, and only a throw hurts.
			// So four tries, then more until they have thrown you: 20 without a throw isn't bad luck.
			int tries = 0, grabs = 0, freed = 0, thrown = 0, hurt = 0, dragged = 0;
			while (tries < 4 || (thrown == 0 && tries < 20))
			{
				tries++;
				them = SetUpFight(3, 10, 4, 10);
				me = Interaction.player;
				if (!Fight(them, 15, () => me.inactive()))
					continue;
				grabs++;
				int fromX = me.x, fromY = me.y;
				if (Fight(them, 25, () => !me.inactive()))
					freed++;
				if (me.x != fromX || me.y != fromY)
					dragged++;
				if (me.isStunned())
					thrown++;
				if (me.damage < 1000)
					hurt++;
			}
			Check("They grab you", grabs == tries, grabs + " of " + tries);
			Check("And always let go of you or throw you", freed == tries, freed + " of " + tries);
			Check("Having dragged you to the furniture", dragged > 0, dragged + " of " + tries);
			Check("Being thrown hurts, and only that", thrown > 0 && hurt == thrown, "thrown " + thrown + ", hurt " + hurt + " of " + tries);

			// Hurt badly, they run about the room (startSeeking with a place instead of a person).
			them = SetUpFight(3, 3, 3, 15);
			Call2(them, "startSeeking", 8, 4);
			Check("They can make for a place in the room", Fight2(them, 15, () => !(bool)GetField(them, "seeking")) && Math.Abs(them.x - 8) + Math.Abs(them.y - 4) <= 3, "got to " + them);

			// After getting there, they come after you again.
			Check("And come after you again after that", Fight(them, 15, () => them.isInRange(Interaction.player)), "them " + them);
		}
		finally
		{
			Stand.HeldKey = Key.Unknown;
		}
	}

	/// <summary>startSeeking has two forms; this is the one with coordinates.</summary>
	static void Call2(Person p, string method, int x, int y)
	{
		typeof(Person).GetMethod(method, new[] { typeof(int), typeof(int) }).Invoke(p, new object[] { x, y });
	}

	/// <summary>Only walks, without the rest of what an opponent does.</summary>
	static bool Fight2(Person p, double seconds, Func<bool> until)
	{
		MethodInfo seek = typeof(Person).GetMethod("seek", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly, Type.EmptyTypes);
		DateTime end = DateTime.Now.AddSeconds(seconds);
		while (DateTime.Now < end)
		{
			WithSounds(() => seek.Invoke(p, null));
			if (until())
				return true;
			Thread.Sleep(5);
		}
		return false;
	}

	/// <summary>The real fights from start to end, scenes included: the betrayal, and the three against Julius in a row.</summary>
	static void WholeFights()
	{
		MethodInfo start = typeof(Interaction).GetMethod("startFight", BindingFlags.Static | BindingFlags.NonPublic);
		foreach (bool win in new[] { true, false })
			foreach (Interaction.FightType type in new[] { Interaction.FightType.betrayal, Interaction.FightType.lastFight1 })
			{
				bool over = false;
				bool? won = null;
				HashSet<Interaction.FightType> fought = new HashSet<Interaction.FightType>();
				Interaction.player = null;
				Thread boxer = new Thread(() =>
				{
					while (!over)
					{
						Person me = Interaction.player;
						if (Interaction.isBrawling && me != null)
						{
							try
							{
								// The next punch decides it. An opponent who is weakened earlier runs away instead of coming.
								// One who was weakened and ran is followed.
								foreach (FightObject f in me.things.ToArray())
									if (f is Person && f != me)
									{
										if (f.isInRange(me))
										{
											(win ? f : me).damage = 1;
											fought.Add(Mission.fightType);
											if (win && !me.inactive())
											{
												// Dazed, so the punch comes before they grab and throw the player again, which can go on for minutes.
												SetField(me, "stunTime", 0);
												SetField(f, "stunTime", 1);
												SetField(f, "lastStunTime", DateTime.Now);
											}
										}
										else if (f.damage == 1)
											foreach (int x in new[] { f.x - 1, f.x + 1 })
												if (!me.isBlocked(x, f.y))
												{
													me.x = x;
													me.y = f.y;
													break;
												}
									}
							}
							catch (Exception) { } // the fight is filling the list right now; the next round finds it
						}
						Stand.HeldKey = win && Stand.HeldKey == Key.Unknown ? Key.Space : Key.Unknown;
						Thread.Sleep(20);
					}
				})
				{ IsBackground = true };
				boxer.Start();
				string error;
				// A sound that is missing is made and the fight begins again, as WithSounds does everywhere.
				bool done = Finishes(() => WithSounds(() => won = (bool)start.Invoke(null, new object[] { type })), 60000, out error);
				over = true;
				boxer.Join();
				Stand.HeldKey = Key.Unknown;
				string name = type == Interaction.FightType.betrayal ? "The betrayal fight" : win ? "The three last fights" : "The first last fight";
				Check(name + (win ? " can be won" : " can be lost"), done && won == win, error ?? "won: " + won);
				if (win && type == Interaction.FightType.lastFight1)
					Check("One after another", fought.Count == 3, String.Join(", ", fought));
				Check("The fight is over afterwards", !Interaction.isBrawling);
			}
	}

	static void StoryMissionStarts()
	{
		Console.WriteLine("Starting the story's mission");
		Options.Modes wasMode = Options.mode;
		IGameWindow window = Common.mainGUI;
		byte races = Mission.racesComplete, matches = Mission.deathMatchesComplete, raceScore = Mission.racingScore, matchScore = Mission.deathMatchScore;
		bool wasFromMenu = Options.loadedFromMainMenu, wasDemo = Options.isDemo;
		try
		{
			Common.mainGUI = Stand.In<IGameWindow>();
			Options.isDemo = false;
			Options.loadedFromMainMenu = false;
			foreach (bool ready in new[] { false, true })
			{
				Mission.racesComplete = Mission.deathMatchesComplete = (byte)(ready ? 20 : 0);
				Mission.racingScore = Mission.deathMatchScore = (byte)(ready ? 250 : 0);
				Mission.writeToFile();
				string error;
				bool done = Finishes(() => WithSounds(() => { NewGame(); AddPlayer(); Mission.enterMissionMode(); }), 20000, out error);
				Check(ready ? "With the scores it begins the real mission" : "A new story begins with the races",
					done && Options.mode == (ready ? Options.Modes.mission : Options.Modes.racing), error ?? Options.mode.ToString());
				Check(ready ? "With everything in its place" : "And no targets yet", HolderObjects().Count == (ready ? 48 : 0), HolderObjects().Count + " objects");
			}
		}
		finally
		{
			Common.mainGUI = window;
			Options.mode = wasMode;
			Options.loadedFromMainMenu = wasFromMenu;
			Options.isDemo = wasDemo;
			Mission.racesComplete = races; Mission.deathMatchesComplete = matches;
			Mission.racingScore = raceScore; Mission.deathMatchScore = matchScore;
			File.Delete(Mission.missionFile);
			NewGame();
		}
	}

	/// <summary>Recordings that hold the game up go on until they end, or a training one until Enter.</summary>
	static void RecordingsPlayToTheEnd()
	{
		Console.WriteLine("Recordings that hold the game up");
		bool wasFocused = Common.gameHasFocus;
		Common.gameHasFocus = true;
		NewGame();
		AddPlayer();
		Aircraft jet = NewComputerJet("f1");
		try
		{
			foreach (string what in new[] { "a training message", "the refueler's scene", "a sound" })
			{
				Action play = () => WithSounds(() =>
				{
					if (what == "a training message")
						typeof(Aircraft).GetMethod("playTrainingMessage", BindingFlags.Instance | BindingFlags.NonPublic, new[] { typeof(string) }).Invoke(jet, new object[] { "s/t1.ogg" });
					else if (what == "the refueler's scene")
						Call(jet, "waitTillOggDone", "s/rf11.ogg");
					else
						DSound.playAndWait("s/fdie1.wav");
				});
				string error;
				Stand.SoundsKeepPlaying = true;
				bool early = Finishes(play, 600, out error);
				bool waits = !early && error.StartsWith("still running");
				Stand.SoundsKeepPlaying = false;
				bool ends = Finishes(play, 3000, out error);
				// A single sound can't be kept going by the stand-in sound system, so only its end is checked.
				Check("The game waits for " + what + " and goes on after it", ends && (waits || what == "a sound"), error);
			}
			Stand.SoundsKeepPlaying = true;
			new Thread(() => { Thread.Sleep(400); Stand.HeldKey = Key.Return; }) { IsBackground = true }.Start();
			string skipError;
			bool skipped = Finishes(() => typeof(Aircraft).GetMethod("playTrainingMessage", BindingFlags.Instance | BindingFlags.NonPublic, new[] { typeof(string) })
				.Invoke(jet, new object[] { "s/t1.ogg" }), 3000, out skipError);
			Check("Enter skips a training message", skipped, skipError);
		}
		finally
		{
			Common.gameHasFocus = wasFocused;
			Stand.SoundsKeepPlaying = false;
			Stand.HeldKey = Key.Unknown;
		}
	}

	/// <summary>In a death match the tower sometimes calls you in to land when a computer jet goes down.</summary>
	static void TowerAsksYouToLand()
	{
		Console.WriteLine("The tower asks you to land");
		Options.Modes wasMode = Options.mode;
		MissionObjectBase wasPlayer = Mission.player;
		try
		{
			NewGame();
			Options.mode = Options.Modes.deathMatch;
			// Made once beforehand, so making their missing sounds doesn't leave half-made objects counted in the game.
			NewComputerJet("o");
			NewComputerJet("f1");
			WithSounds(() => Mission.landingBeacon = new LandingBeacon());
			NewGame();
			Aircraft me = NewComputerJet("o"), foe = NewComputerJet("f1");
			Mission.player = me;
			WithSounds(() => Mission.landingBeacon = new LandingBeacon());
			foreach (Projector p in new Projector[] { me, foe, Mission.landingBeacon })
				Interaction.holderAt(0).add(p);
			bool asked = false;
			string error = null;
			for (int i = 0; i < 200 && !asked && error == null; i++)
			{
				Finishes(() => WithSounds(() => Call(foe, "blockKill")), 3000, out error);
				asked = (bool)GetField(me, "requestedLand");
			}
			Check("Sometimes, once one computer jet is left", asked && Interaction.length == 3, error ?? Interaction.length + " objects");
			Check("And you are locked on to the runway", me.weapon.isValidLock() && me.weapon.getLockedTarget() == Mission.landingBeacon);
		}
		finally
		{
			Options.mode = wasMode;
			Mission.player = wasPlayer;
			Mission.landingBeacon = null;
			NewGame();
		}
	}

	static void NearestObject()
	{
		NewGame();
		AddPlayer();
		Aircraft me = NewComputerJet("f1"), far = NewComputerJet("f2"), near = NewComputerJet("f3");
		me.x = me.y = 0f;
		far.x = 30f; far.y = 0f;
		near.x = 0f; near.y = 12f;
		Check("The nearest object is found", Interaction.getNearestObject(me, far, near) == near && Interaction.getNearestObject(me, near, far) == near
			&& Interaction.getNearestObject(me, null) == null);
	}

	/// <summary>Presses keys one after another for a menu that is open on another thread.</summary>
	static void PressKeys(params Key[] keys)
	{
		new Thread(() =>
		{
			foreach (Key k in keys)
			{
				Stand.MenuListens = false;
				while (!Stand.MenuListens)
					Thread.Sleep(10);
				Stand.KeySeen = false;
				Stand.HeldKey = k;
				while (!Stand.KeySeen) // a slow computer may take a while to look
					Thread.Sleep(5);
				Stand.HeldKey = Key.RightShift; // a keyboard that can be read, with nothing that means anything in a menu
			}
		})
		{ IsBackground = true }.Start();
	}

	static void StrikeMissionMenu()
	{
		Console.WriteLine("The strike mission menu");
		MethodInfo choose = typeof(GameFlow).GetMethod("chooseStrikeMission", BindingFlags.Static | BindingFlags.NonPublic);
		List<StrikeMissionSpec> missions = StrikeMission.builtIn();
		try
		{
			foreach (var t in new[] {
				(what: "Enter chooses the first mission", keys: new[] { Key.Return }, mission: missions[0].name),
				(what: "Down and Enter chooses the second", keys: new[] { Key.Down, Key.Return }, mission: missions[1].name),
				(what: "The last item says where mission files go, and Escape goes back", keys: new[] { Key.End, Key.Return, Key.Escape }, mission: (string)null) })
			{
				StrikeMissionSpec got = null;
				string error;
				Stand.HeldKey = Key.RightShift;
				PressKeys(t.keys);
				bool done = Finishes(() => WithSounds(() => got = (StrikeMissionSpec)choose.Invoke(null, null)), 10000, out error);
				Check(t.what, done && got?.name == t.mission, error ?? got?.name);
			}
			Check("The folder for mission files is made", Directory.Exists(StrikeMission.userFolder));
		}
		finally
		{
			Stand.HeldKey = Key.Unknown;
		}
	}

	/// <summary>A key changed in Map keys is still changed after the game is started again.</summary>
	static void MappedKeysAreKept()
	{
		Console.WriteLine("Changed keys are kept");
		KeyMap.initialize(KeyMap.Device.both);
		KeyMap.addKey(Aircraft.Action.retractLandingGear, Key.J);
		KeyMap.saveToFile();
		KeyMap.initialize(KeyMap.Device.both);
		Check("They start as they were", KeyMap.alreadyAssignedTo(Key.J) != (int)Aircraft.Action.retractLandingGear);
		KeyMap.readFromFile();
		Check("And are changed once read back", KeyMap.alreadyAssignedTo(Key.J) == (int)Aircraft.Action.retractLandingGear
			&& KeyMap.alreadyAssignedTo(Key.LeftAlt, Key.S) == (int)Aircraft.Action.saveGame);
		File.Delete(KeyMap.keyMapFile);
		File.Delete(KeyMap.joystickKeymapFile);
		KeyMap.initialize(KeyMap.Device.both);
	}
}
