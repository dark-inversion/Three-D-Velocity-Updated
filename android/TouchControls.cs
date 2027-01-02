/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Android version added in 2026.
*/
using System;
using System.Collections.Generic;
using BPCSharedComponent.Input;
using BPCSharedComponent.Platform.Sdl;
using TDV.Touch;
using Action = TDV.Aircraft.Action;

namespace TDV
{
	/// <summary>
	/// What each gesture does. Gestures press the player's own keys (from the key map), so the rest of the game doesn't
	/// know about touch. Commands without a gesture are in a spoken menu that opens with a three finger tap.
	/// Runs on the activity's main thread.
	/// </summary>
	public sealed class TouchControls
	{
		public static readonly TouchControls Instance = new TouchControls();

		public const string MenuHelp = "In menus, swipe left or right to move, double tap to choose, and use the phone's back gesture to go back. "
			+ "In the dispatch menu, tap with two fingers to select more than one ally." + MicrophoneHelp;
		public const string BrawlHelp = "On foot. Swipe and keep your finger down to walk that way. Tap with one finger to punch. Hold two fingers down to block. "
			+ "Swipe down with two fingers and keep them down to grab, and let go to throw. Tap the top left corner for your health, and the top right for your opponent's.";
		public const string MicrophoneHelp = " Online, swipe right with two fingers to switch your microphone on for voice chat, and left to switch it off.";
		public const string FlightHelp = "Flying. The way you hold the phone when the flight starts is level. Tilt it left or right to bank and turn. Raise the far edge to climb and lower it to dive. "
			+ "For the tightest turn, tilt the phone back towards you and well over to one side. "
			+ "Turn it over to the left or right, onto its edge or further, for a barrel roll, which lasts until you turn it back. "
			+ "Flip the far edge quickly up until the screen faces you for a split S, which costs a lot of height. "
			+ "The phone buzzes when each of these starts. After a roll or split S, hold it level again to go on steering. "
			+ "If the jet won't fly level, shake the phone a few times, then hold it the way you like: that is level from then on. A three finger swipe up does the same without shaking. "
			+ "Swipe up for more throttle and down for less, and keep your finger down at the end of the swipe to keep going. "
			+ "Swipe right for the next target and left for the one before. "
			+ "Tap with two fingers to fire, or hold two fingers down to keep firing. Hold one finger still to change weapon. "
			+ "Swipe up with two fingers, and keep them down, for afterburners. At full throttle they stay on when you let go, until you throttle down. Swipe down with two fingers, and keep them down, to brake. "
			+ "Swipe left or right with three fingers to raise or lower the landing gear, which holds you to 300 knots while it's down. "
			+ "Tap the top left corner for altitude, top right for speed, bottom left for heading, bottom right for your sector, and the middle for your target. "
			+ "Swipe down with three fingers to pause, except online. After a call, or when your headphones come off, the game waits for a double tap. "
			+ "Online it can't wait, so the jet flies level while you're away. To leave the game, use the phone's back gesture. If tilting feels too strong or too weak, change it under Touch and tilt in the three-finger menu. Double tap skips scenes. Tap with three fingers for all other commands." + MicrophoneHelp;

		private const int menuTapMs = 110, flightTapMs = 200, skipTapMs = 250;

		private sealed class Command
		{
			public string name;
			public Key[] keys;      // fixed keys, or
			public Action action;   // the player's key for an action, or
			public System.Action run;
			public Func<bool> available; // or null: always
			public Func<string> setting; // for a setting: its name and value. Choosing it changes it, and the menu stays open
		}

		private sealed class Group
		{
			public string name;
			public Func<bool> available;
			public Command[] commands;
		}

		private static Command key(string name, params Key[] keys)
		{
			return new Command { name = name, keys = keys };
		}

		private static Command act(string name, Action a)
		{
			return new Command { name = name, action = a };
		}

		private static bool flying()
		{
			return Aircraft.playerIsFlying;
		}

		private static readonly Group[] groups = {
			new Group { name = "Fight on foot", available = () => Interaction.isBrawling, commands = new[] {
				key("Your health", Key.H),
				key("Your opponent's health", Key.T),
				key("Beeps when you're lined up, on or off", Key.B),
			} },
			new Group { name = "Weapons and targets", available = flying, commands = new[] {
				act("Lock list", Action.registerLock),
				act("Weapons radar", Action.weaponsRadar),
				act("Weapon 1", Action.switchToWeapon1),
				act("Weapon 2", Action.switchToWeapon2),
				act("Weapon 3", Action.switchToWeapon3),
				act("Weapon 4", Action.switchToWeapon4),
				act("Weapon 5", Action.switchToWeapon5),
				act("Filter targets by side", Action.nextSideFilter),
				act("Filter targets by air or surface", Action.nextKindFilter),
				act("Squad menu, to command your allies in a strike mission", Action.squadMenu),
				act("Dispatch menu, to command one or some of your allies", Action.dispatchMenu),
			} },
			new Group { name = "Flying", available = flying, commands = new[] {
				act("Landing gear", Action.retractLandingGear),
				act("Split S", Action.splitS),
				act("Barrel roll left", Action.leftBarrelRoll),
				act("Barrel roll right", Action.rightBarrelRoll),
				act("Auto elevation, to your target's height", Action.autoelevation),
				act("Fly to a sector", Action.sectorNav),
				act("Call the refueler, or land on the carrier", Action.requestRefuel),
				act("Cockpit or outside view", Action.togglePointOfView),
			} },
			new Group { name = "Readouts", available = () => flying() || Options.isPlayingOnline, commands = new[] {
				key("Fuel", Key.LeftAlt, Key.F1),
				key("Ammunition", Key.LeftAlt, Key.F2),
				key("Damage", Key.F5),
				key("Engine damage", Key.LeftAlt, Key.F5),
				key("Target's damage", Key.LeftShift, Key.F5),
				key("Nose angle", Key.F4),
				key("Nearest ally", Key.Equals),
				key("Distance flown", Key.LeftShift, Key.F3),
				key("Race lap", Key.LeftShift, Key.F2),
				key("Race position", Key.LeftAlt, Key.F3),
				panel("Mission objective", Key.O),
				panel("Rank", Key.P),
				panel("Upright or upside down", Key.Z),
				panel("Climb rate", Key.R),
				panel("Bank angle", Key.B),
				panel("Turn rate", Key.E),
			} },
			new Group { name = "Online", available = () => Options.isPlayingOnline, commands = new[] {
				new Command { name = "Microphone on", run = () => MainActivity.Current?.SwitchMicrophone(true) },
				new Command { name = "Microphone off", run = () => MainActivity.Current?.SwitchMicrophone(false) },
				key("Choose who to watch, once you're out of the game", Key.L),
				act("Send a chat message", Action.chat),
				new Command { name = "Who's online", action = Action.whoIs, run = () => {
					// The chat room has no W, so it opens the list itself.
					if (Instance.Chat != null)
						Instance.Chat.ShowWhoIsOnline();
					else
						Instance.tap(Action.whoIs);
				} },
				act("Reply to the last private message", Action.replyPrivateMessage),
				act("Previous message", Action.prevMessage),
				act("Next message", Action.nextMessage),
				act("Copy this message", Action.copyMessage),
				act("Other players' voices louder", Action.increaseVoiceVolume),
				act("Other players' voices quieter", Action.decreaseVoiceVolume),
				act("Ping", Action.speakPing),
				act("Add a computer player", Action.addBot),
				act("Remove a computer player", Action.removeBot),
				act("Admin menu", Action.admin),
				key("Start the game, if you're the host", Key.Return),
			} },
			new Group { name = "Game", available = () => true, commands = new[] {
				new Command { name = "Pause or go on", action = Action.pauseGame, available = () => !Options.isPlayingOnline },
				new Command { name = "Leave this game", action = Action.exitGame, available = flying },
				act("Repeat the last announcement", Action.repeatAnnouncement),
				act("Stop speech", Action.stopSAPI),
				act("In-flight options", Action.optionsMenu),
				act("Save the story", Action.saveGame),
				act("Load the story", Action.loadGame),
				act("Music louder", Action.increaseMusicVolume),
				act("Music quieter", Action.decreaseMusicVolume),
				act("Game sounds louder", Action.increaseSoundVolume),
				act("Game sounds quieter", Action.decreaseSoundVolume),
			} },
			new Group { name = "Touch and tilt", available = () => true, commands = tiltSettings() },
			new Group { name = "Phone and help", available = () => true, commands = new[] {
				new Command { name = "Flying gestures", run = () => PhoneSpeech.Instance.SpeakWithVoice(FlightHelp) },
				new Command { name = "Gestures for fights on foot", run = () => PhoneSpeech.Instance.SpeakWithVoice(BrawlHelp) },
				new Command { name = "Menu gestures", run = () => PhoneSpeech.Instance.SpeakWithVoice(MenuHelp) },
				new Command { name = "Test the microphone", run = () => MainActivity.Current?.TestMicrophone() },
				new Command { name = "Share the game's log, to report a problem", run = () => MainActivity.Current?.ShareLog() },
			} },
		};

		/// <summary>The same settings as in the Settings menu, here to try them out in flight.</summary>
		private static Command[] tiltSettings()
		{
			List<Command> commands = new List<Command>();
			foreach (TiltFeel.Setting s in TiltSettings.Feel.Settings)
				commands.Add(new Command { name = s.Name, setting = s.Describe, run = () => TiltSettings.Next(s) });
			commands.Add(new Command
			{
				name = TiltSettings.ResetName,
				run = () =>
				{
					TiltSettings.Reset();
					say(TiltSettings.ResetDone);
				}
			});
			return commands.ToArray();
		}

		/// <summary>A readout from the Tab status panel: Tab, then a letter.</summary>
		private static Command panel(string name, Key letter)
		{
			return new Command
			{
				name = name,
				run = () =>
				{
					Instance.tap(flightTapMs, Key.Tab);
					Instance.tap(flightTapMs, letter);
				}
			};
		}

		/// <summary>The name of the menu command that does an action, or null.</summary>
		public static string commandFor(Action a)
		{
			foreach (Group g in groups)
				foreach (Command c in g.commands)
					if (c.action == a)
						return c.name;
			return null;
		}

		/// <summary>The chat room, while one is open: it takes the gestures.</summary>
		public PhoneGameWindow Chat;

		private readonly GestureReader reader;
		private float width = 1, height = 1;
		private List<Group> openGroups;
		private Group openGroup;
		private List<Command> openCommands; // the open group's
		private int index;
		private bool pausedByMenu;
		private long flightResumes; // when the flight has surely gone on after the menu's pause

		private TouchControls()
		{
			reader = new GestureReader(gesture);
		}

		public GestureReader Reader
		{
			get { return reader; }
		}

		public void SetSize(float w, float h)
		{
			width = Math.Max(1, w);
			height = Math.Max(1, h);
		}

		public bool MenuOpen
		{
			get { return openGroups != null; }
		}

		/// <summary>Whether tilt flies the jet now: not in menus, nor while choosing a command.</summary>
		public bool TiltFlies
		{
			get { return Aircraft.playerIsFlying && !Common.inMenu && openGroups == null && !Interruptions.Away && !Interruptions.Waiting; }
		}

		private void tap(int ms, params Key[] keys)
		{
			PhoneInput.Instance.Keys.Tap(Math.Max(PhoneInput.Now, flightResumes), ms, keys);
		}

		private static Key[] keysFor(Action a)
		{
			long[] k = KeyMap.getKey(a);
			if (k == null || k[1] <= 0)
				return null;
			return k[0] > 0 ? new Key[] { (Key)k[0], (Key)k[1] } : new Key[] { (Key)k[1] };
		}

		private void tap(Action a)
		{
			Key[] k = keysFor(a);
			if (k != null)
				tap(flightTapMs, k);
			else
				PhoneSpeech.Instance.SpeakWithVoice("That command has no key. You can give it one under Settings, Map keys.");
		}

		private void hold(Action a, int atLeastMs)
		{
			Key[] k = keysFor(a);
			if (k != null)
				PhoneInput.Instance.Keys.Hold(PhoneInput.Now, atLeastMs, k);
		}

		/// <summary>The game looks every 200 ms whether it's still paused (Holder.hault), and would miss a key before that.</summary>
		public void FlightResumes()
		{
			flightResumes = PhoneInput.Now + 300;
		}

		/// <summary>Levels the jet with the player's key for it. Only steering by keyboard needs that: a stick let go of is level.</summary>
		public void LevelByKey()
		{
			Key[] k = keysFor(Action.level);
			if (k != null && PhoneInput.Instance.Steers == PhoneInput.Steering.keyboard)
				tap(flightTapMs, k);
		}

		private volatile bool exploring;
		private bool leavesExplorer; // on the next back gesture

		/// <summary>"Try your controls" is open: gestures and tilting only say what they do.</summary>
		public bool Exploring
		{
			get { return exploring; }
		}

		public void Explore(bool on)
		{
			leavesExplorer = false;
			PhoneInput.Instance.Explore(on);
			exploring = on;
		}

		/// <summary>Says what a gesture or a movement does. Any of them means the player isn't leaving the explorer.</summary>
		public void Explain(string what)
		{
			if (what == null)
				return;
			leavesExplorer = false;
			say(what);
		}

		private void exploreBack()
		{
			if (leavesExplorer)
				TDV.Tutorial.ButtonExplorer.leave = true;
			else
			{
				say(GestureHelp.Back);
				leavesExplorer = true;
			}
		}

		/// <summary>The phone's back gesture or button.</summary>
		public void Back()
		{
			if (exploring)
			{
				exploreBack();
				return;
			}
			if (Interruptions.Waiting)
				Interruptions.SayWaiting();
			else if (openGroups != null)
				menuBack();
			else if (Chat != null)
				Chat.ChatBack();
			else
				tap(menuTapMs, Key.Escape);
		}

		private void gesture(Gesture g)
		{
			// Only for testing, like the speech (PhoneSpeech.cs).
			if (Android.Util.Log.IsLoggable("TDVSPEECH", Android.Util.LogPriority.Debug))
				Android.Util.Log.Debug("TDVTOUCH", g.fingers + " " + g.kind + " " + g.direction + " " + (int)g.x + "," + (int)g.y);
			if (g.kind == GestureKind.released)
			{
				PhoneInput.Instance.Keys.Release();
				return;
			}
			if (Interruptions.Waiting)
			{
				if (g.kind == GestureKind.doubleTap || (g.kind == GestureKind.swipe && g.fingers == 3 && g.direction == SwipeDirection.down))
					Interruptions.GoOn();
				else if (g.kind != GestureKind.tap) // which also comes before a double tap
					Interruptions.SayWaiting();
				return;
			}
			if (exploring)
			{
				Explain(GestureHelp.Describe(g, width, height));
				return;
			}
			if (g.kind == GestureKind.tap && g.fingers == 3)
			{
				if (openGroups != null)
					closeMenu(true);
				else
					openMenu();
				return;
			}
			if (openGroups == null && g.kind == GestureKind.swipe && g.fingers == 2 && (g.direction == SwipeDirection.left || g.direction == SwipeDirection.right))
			{
				MainActivity.Current?.SwitchMicrophone(g.direction == SwipeDirection.right); // everywhere: in flight, menus and chat rooms
				return;
			}
			if (openGroups != null)
				menuGesture(g);
			else if (Chat != null)
				chatGesture(g);
			else if (Interaction.isBrawling && !Common.inMenu)
				brawlGesture(g);
			else if (Aircraft.playerIsFlying && !Common.inMenu)
				flightGesture(g);
			else
				plainGesture(g);
		}

		/// <summary>Menus and everything else outside the cockpit: arrows, Enter and Space.</summary>
		private void plainGesture(Gesture g)
		{
			if (g.kind == GestureKind.doubleTap)
				tap(Common.inMenu ? menuTapMs : skipTapMs, Key.Return); // speech and scenes look at the keys less often than menus
			else if (g.kind == GestureKind.tap && g.fingers == 2)
				tap(menuTapMs, Key.Space);
			else if (g.kind == GestureKind.hold && g.fingers == 2)
				PhoneInput.Instance.Keys.Hold(PhoneInput.Now, menuTapMs, Key.Space);
			else if (g.kind == GestureKind.swipe && g.fingers == 1)
			{
				if (Common.inMenu)
					tap(menuTapMs, arrow(g.direction)); // quick swipes line up, so none is lost
				else
					PhoneInput.Instance.Keys.Hold(PhoneInput.Now, menuTapMs, arrow(g.direction));
			}
			else if (g.kind == GestureKind.swipe && g.fingers == 2 && (g.direction == SwipeDirection.up || g.direction == SwipeDirection.down))
				tap(menuTapMs, g.direction == SwipeDirection.up ? Key.Home : Key.End);
		}

		/// <summary>The story's fights on foot (Person.cs): Space punches, Shift blocks, Control grabs and throws when let go.</summary>
		private void brawlGesture(Gesture g)
		{
			bool top = g.y < height * 0.4f;
			if (g.fingers == 1 && (g.kind == GestureKind.tap || g.kind == GestureKind.doubleTap))
			{
				if (top && g.x < width * 0.3f)
					tap(menuTapMs, Key.H);
				else if (top && g.x > width * 0.7f)
					tap(menuTapMs, Key.T);
				else
					tap(60, Key.Space); // short, so quick punches don't line up and go on after the taps
			}
			else if (g.fingers == 1 && g.kind == GestureKind.swipe)
				PhoneInput.Instance.Keys.Hold(PhoneInput.Now, menuTapMs, arrow(g.direction));
			else if (g.fingers == 2 && g.kind == GestureKind.hold)
				PhoneInput.Instance.Keys.Hold(PhoneInput.Now, menuTapMs, Key.LeftShift);
			else if (g.fingers == 2 && g.kind == GestureKind.swipe && g.direction == SwipeDirection.down)
				PhoneInput.Instance.Keys.Hold(PhoneInput.Now, 300, Key.LeftControl);
			else if (g.fingers == 3 && g.kind == GestureKind.swipe && g.direction == SwipeDirection.down)
				tap(Action.pauseGame);
		}

		private bool explainedBrawl;

		/// <summary>Explains the gestures when the first fight on foot starts. Called as the game reads its input.</summary>
		public void NoticeBrawl()
		{
			if (!Interaction.isBrawling || explainedBrawl || PhoneInput.Instance.Steers != PhoneInput.Steering.tilt)
				return;
			explainedBrawl = true;
			PhoneSpeech.Instance.SpeakWithVoice(BrawlHelp);
		}

		private static Key arrow(SwipeDirection d)
		{
			switch (d)
			{
				case SwipeDirection.left: return Key.Left;
				case SwipeDirection.right: return Key.Right;
				case SwipeDirection.up: return Key.Up;
				default: return Key.Down;
			}
		}

		private void flightGesture(Gesture g)
		{
			bool corner = GestureHelp.Corner(g.x, g.y, width, height, out bool left, out bool top);
			switch (g.kind)
			{
				case GestureKind.tap:
				case GestureKind.doubleTap:
					if (g.fingers == 2)
						tap(Action.fireWeapon);
					else if (corner)
					{
						if (left && top)
							tap(flightTapMs, Key.F3);
						else if (top)
							tap(flightTapMs, Key.F2);
						else if (left)
							tap(flightTapMs, Key.LeftShift, Key.F4);
						else
							tap(flightTapMs, Key.LeftShift, Key.F1);
					}
					else if (g.kind == GestureKind.doubleTap)
						tap(skipTapMs, Key.Return);
					break;
				case GestureKind.singleTap:
					if (!corner)
						tap(flightTapMs, Key.F1);
					break;
				case GestureKind.hold:
					if (g.fingers == 2)
						hold(Action.fireWeapon, flightTapMs);
					else if (g.fingers == 1)
					{
						// Keyboards pick weapons by number, so "next weapon" is only on the stick.
						long[] b = KeyMap.getKey(Action.switchWeapon, true);
						if (DXInput.isJSEnabled() && b != null && b[1] >= 0)
							PhoneInput.Instance.PressStickButton((int)b[1]);
					}
					break;
				case GestureKind.swipe:
					flightSwipe(g);
					break;
			}
		}

		private void flightSwipe(Gesture g)
		{
			if (g.fingers == 1)
			{
				switch (g.direction)
				{
					case SwipeDirection.up: hold(Action.throttleUp, 300); break;
					case SwipeDirection.down: hold(Action.throttleDown, 300); break;
					case SwipeDirection.right: tap(Action.nextTarget); break;
					case SwipeDirection.left: tap(Action.previousTarget); break;
				}
			}
			else if (g.fingers == 2)
			{
				if (g.direction == SwipeDirection.up)
					hold(Action.activateAfterburners, flightTapMs); // below full throttle they only burn while the key is down
				else if (g.direction == SwipeDirection.down)
					hold(Action.brake, 300);
			}
			else
			{
				if (g.direction == SwipeDirection.up)
				{
					PhoneInput.Instance.SteerByTilt();
					PhoneSpeech.Instance.SpeakThroughScreenReader("Level set", true);
				}
				else if (g.direction == SwipeDirection.down)
				{
					if (Options.isPlayingOnline)
						say("Online games can't be paused. The phone's back gesture leaves the game.");
					else
						tap(Action.pauseGame);
				}
				else
					tap(Action.retractLandingGear);
			}
		}

		// ---- The command menu. It belongs to the phone, not the game, so it also works where the game has a menu open.

		private void openMenu()
		{
			if (KeyMap.keysData == null)
				return; // still starting up
			openGroups = new List<Group>();
			foreach (Group g in groups)
				if (g.available())
					openGroups.Add(g);
			openGroup = null;
			index = 0;
			PhoneInput.Instance.Keys.Clear();
			// The jet would fly on without the player; online, it has to.
			if (Aircraft.playerIsFlying && !Options.isPlayingOnline && !Options.isPaused)
			{
				Options.isPaused = true;
				pausedByMenu = true;
			}
			say("Commands. " + current());
		}

		private int length
		{
			get { return openGroup == null ? openGroups.Count : openCommands.Count; }
		}

		private string current()
		{
			return openGroup == null ? openGroups[index].name : openCommands[index].setting?.Invoke() ?? openCommands[index].name;
		}

		private static void say(string text)
		{
			PhoneSpeech.Instance.SpeakThroughScreenReader(text, true);
		}

		private void menuGesture(Gesture g)
		{
			if (g.kind == GestureKind.doubleTap)
			{
				if (openGroup == null)
				{
					openGroup = openGroups[index];
					openCommands = new List<Command>();
					foreach (Command o in openGroup.commands)
						if (o.available == null || o.available())
							openCommands.Add(o);
					index = 0;
					say(openGroup.name + ". " + current());
				}
				else
				{
					Command c = openCommands[index];
					if (c.setting != null)
					{
						c.run();
						say(current());
						return;
					}
					closeMenu(false);
					choose(c);
				}
			}
			else if (g.kind == GestureKind.swipe && g.fingers == 1)
			{
				bool forward = g.direction == SwipeDirection.right || g.direction == SwipeDirection.down;
				index = (index + (forward ? 1 : length - 1)) % length;
				say(current());
			}
		}

		private void menuBack()
		{
			if (openGroup == null)
			{
				closeMenu(true);
				return;
			}
			index = openGroups.IndexOf(openGroup);
			openGroup = null;
			say(current());
		}

		private void closeMenu(bool announce)
		{
			openGroups = null;
			openGroup = null;
			if (pausedByMenu)
			{
				pausedByMenu = false;
				Options.isPaused = false;
				FlightResumes();
			}
			if (announce)
				say("Commands closed");
		}

		private void choose(Command c)
		{
			PhoneSpeech.Instance.StopVoice();
			if (c.run != null)
				c.run();
			else if (c.keys != null)
				tap(flightTapMs, c.keys);
			else
				tap(c.action);
		}

		// ---- The chat room

		private void chatGesture(Gesture g)
		{
			if (g.kind == GestureKind.doubleTap)
				Chat.ChatChoose();
			else if (g.kind == GestureKind.swipe && g.fingers == 1)
			{
				switch (g.direction)
				{
					case SwipeDirection.right: Chat.ChatKey(ChatPanel.KeyTab, false); break;
					case SwipeDirection.left: Chat.ChatKey(ChatPanel.KeyTab, true); break;
					case SwipeDirection.up: Chat.ChatKey(ChatPanel.KeyUp, false); break;
					case SwipeDirection.down: Chat.ChatKey(ChatPanel.KeyDown, false); break;
				}
			}
		}
	}
}
