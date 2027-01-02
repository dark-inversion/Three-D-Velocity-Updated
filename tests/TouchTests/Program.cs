using System;
using System.Collections.Generic;
using System.Linq;
using BPCSharedComponent.Input;
using BPCSharedComponent.Platform;
using TDV.Touch;

static class Program
{
	private static int failures;

	private static void check(string what, object expected, object actual)
	{
		if (Equals(expected, actual))
			return;
		failures++;
		Console.WriteLine("FAILED: " + what + ": expected " + expected + ", got " + actual);
	}

	private static string describe(Gesture g)
	{
		return g.kind + "/" + g.fingers + (g.direction == SwipeDirection.none ? "" : "/" + g.direction);
	}

	/// <summary>Plays touches, ticking every 10 ms as the phone does, and lists the gestures.</summary>
	private static string play(params (int time, Action<GestureReader, long> what)[] touches)
	{
		List<string> seen = new List<string>();
		GestureReader r = new GestureReader(g => seen.Add(describe(g)));
		int last = touches.Max(t => t.time) + 1000;
		for (int now = 0; now <= last; now += 10)
		{
			foreach (var t in touches.Where(t => t.time == now))
				t.what(r, now);
			r.Tick(now);
		}
		return string.Join(" ", seen);
	}

	private static (int, Action<GestureReader, long>) down(int t, int id, float x, float y) => (t, (r, n) => r.Down(id, x, y, n));
	private static (int, Action<GestureReader, long>) move(int t, int id, float x, float y) => (t, (r, n) => r.Move(id, x, y, n));
	private static (int, Action<GestureReader, long>) up(int t, int id, float x, float y) => (t, (r, n) => r.Up(id, x, y, n));

	private static void gestures()
	{
		check("tap", "tap/1 singleTap/1", play(down(0, 0, 50, 50), up(80, 0, 52, 51)));
		check("double tap", "tap/1 doubleTap/1", play(down(0, 0, 50, 50), up(80, 0, 50, 50), down(200, 0, 60, 55), up(260, 0, 60, 55)));
		check("two taps far apart", "tap/1 tap/1 singleTap/1", play(down(0, 0, 50, 50), up(80, 0, 50, 50), down(200, 0, 600, 55), up(260, 0, 600, 55)));
		check("two slow taps", "tap/1 singleTap/1 tap/1 singleTap/1", play(down(0, 0, 50, 50), up(80, 0, 50, 50), down(600, 0, 50, 50), up(680, 0, 50, 50)));
		check("triple tap", "tap/1 doubleTap/1 tap/1 singleTap/1", play(down(0, 0, 50, 50), up(50, 0, 50, 50), down(150, 0, 50, 50), up(200, 0, 50, 50), down(300, 0, 50, 50), up(350, 0, 50, 50)));
		check("two finger tap", "tap/2", play(down(0, 0, 50, 50), down(40, 1, 200, 50), up(120, 0, 50, 50), up(150, 1, 200, 50)));
		check("three finger tap", "tap/3", play(down(0, 0, 50, 50), down(30, 1, 150, 50), down(60, 2, 250, 50), up(160, 1, 150, 50), up(170, 0, 50, 50), up(190, 2, 250, 50)));
		check("slow three finger tap isn't a hold", "tap/3", play(down(0, 0, 50, 50), down(30, 1, 150, 50), down(60, 2, 250, 50), up(400, 1, 150, 50), up(410, 0, 50, 50), up(420, 2, 250, 50)));
		check("one finger hold", "hold/1 released/1", play(down(0, 0, 50, 50), move(300, 0, 55, 52), up(900, 0, 55, 52)));
		check("two finger hold", "hold/2 released/2", play(down(0, 0, 50, 50), down(30, 1, 200, 50), up(900, 0, 50, 50), up(950, 1, 200, 50)));
		foreach (var (dx, dy, name) in new[] { (100, 10, "right"), (-100, -20, "left"), (5, -100, "up"), (30, 100, "down") })
		{
			check("swipe " + name, "swipe/1/" + name + " released/1/" + name, play(down(0, 0, 300, 300), move(50, 0, 300 + dx / 2, 300 + dy / 2), move(100, 0, 300 + dx, 300 + dy), up(130, 0, 300 + dx, 300 + dy)));
			check("fast flick " + name, "swipe/1/" + name + " released/1/" + name, play(down(0, 0, 300, 300), move(20, 0, 300 + dx, 300 + dy), up(40, 0, 300 + dx, 300 + dy)));
			check("two finger swipe " + name, "swipe/2/" + name + " released/2/" + name, play(down(0, 0, 300, 300), down(30, 1, 450, 300), move(60, 0, 300 + dx, 300 + dy), move(60, 1, 450 + dx, 300 + dy), up(130, 0, 300 + dx, 300 + dy), up(140, 1, 450 + dx, 300 + dy)));
		}
		check("late second finger", "swipe/2/up released/2/up", play(down(0, 0, 300, 300), move(40, 0, 300, 230), down(60, 1, 450, 300), move(100, 0, 300, 180), move(100, 1, 450, 200), up(200, 0, 300, 180), up(210, 1, 450, 200)));
		check("a finger added during a swipe is ignored", "swipe/1/up released/1/up", play(down(0, 0, 300, 300), move(100, 0, 300, 200), down(300, 1, 500, 300), up(400, 1, 500, 300), up(500, 0, 300, 200)));
		check("cancel ends a hold", "hold/2 released/2", play(down(0, 0, 50, 50), down(10, 1, 200, 50), (600, (r, n) => r.Cancel())));
		check("long still touch between tap and hold does nothing", "", play(down(0, 0, 50, 50), up(480, 0, 50, 50)));
	}

	private static string keysAt(VirtualKeys v, long t)
	{
		List<Key> l = new List<Key>();
		v.Collect(t, l);
		return string.Join("+", l);
	}

	private static void keys()
	{
		VirtualKeys v = new VirtualKeys();
		v.Tap(0, 100, Key.Down);
		v.Tap(10, 100, Key.Down);
		check("first tap down", "Down", keysAt(v, 50));
		check("gap", "", keysAt(v, 120));
		check("second tap waits its turn", "Down", keysAt(v, 180));
		check("both over", "", keysAt(v, 300));
		v.Tap(400, 100, Key.LeftShift, Key.K);
		check("combination", "LeftShift+K", keysAt(v, 450));
		v.Hold(1000, 200, Key.Up);
		v.Release();
		check("a quick hold still lasts long enough", "Up", keysAt(v, 1150));
		check("then ends", "", keysAt(v, 1250));
		v.Hold(2000, 200, Key.Space);
		check("held", "Space", keysAt(v, 9000));
		v.Release();
		check("let go", "", keysAt(v, 9010));
		v.Tap(10000, 100, Key.F2);
		v.Hold(10050, 200, Key.Up);
		check("a hold waits for the tap before it", "F2", keysAt(v, 10060));
		check("the game sees every key up between them", "", keysAt(v, 10120));
		check("then the hold", "Up", keysAt(v, 10180));
		v.Release();
		check("which still lasts long enough", "Up", keysAt(v, 10360));
		check("and ends", "", keysAt(v, 10380));
	}

	private static long clock;

	/// <summary>One reading, 20 ms after the last, as the phone gives them.</summary>
	private static void hold(TiltMath t, double bank, double nose, bool flying = true)
	{
		double b = bank * Math.PI / 180, n = nose * Math.PI / 180;
		t.Update(-Math.Sin(b) * 9.8, Math.Cos(b) * Math.Sin(n) * 9.8, Math.Cos(b) * Math.Cos(n) * 9.8, clock += 20, flying);
	}

	private static void tilt()
	{
		foreach (double held in new double[] { 0, 35, 60, 90, 120 })
		{
			string at = " held at " + held;
			TiltMath t = new TiltMath();
			hold(t, 0, held);
			check("level" + at, (0, 0), (t.X, t.Y));
			hold(t, 7, held + 7);
			check("small wobble is level" + at, (0, 0), (t.X, t.Y));
			hold(t, 30, held);
			check("right side down banks right" + at, true, t.X > 3 && t.Y == 0);
			hold(t, -30, held);
			check("left side down banks left" + at, true, t.X < -3 && t.Y == 0);
			hold(t, 0, held + 17);
			check("far edge up raises the nose" + at, true, t.X == 0 && t.Y == 2);
			hold(t, 0, held - 17);
			check("far edge down lowers it" + at, true, t.X == 0 && t.Y == -2);
			hold(t, 30, held);
			hold(t, 60, held);
			check("well over to the side is still a bank" + at, (TiltMath.MaxBankSteps, 0, TiltMove.none), (t.X, t.Y, t.Move));
		}
		TiltMath s = new TiltMath();
		hold(s, 0, 40);
		int changes = 0, last = 0;
		for (int i = 0; i < 200; i++)
		{ // resting right at a border between two steps, with a slight tremble
			hold(s, 17 + (i % 2 == 0 ? 0.4 : -0.4), 40);
			if (s.X != last)
				changes++;
			last = s.X;
		}
		check("a tremble at a border doesn't flicker", true, changes <= 2);
		hold(s, 20, 70);
		s.SetLevel();
		hold(s, 20, 70);
		check("new level", (0, 0), (s.X, s.Y));
		int previous = -100;
		for (int d = -60; d <= 40; d++)
		{ // further is a roll
			hold(s, 20 + d, 70);
			check("steady order at " + d, true, s.X >= previous && s.X - Math.Max(previous, -TiltMath.MaxBankSteps) <= 1);
			previous = s.X;
		}
	}

	/// <summary>Moves the phone smoothly from one position to another and lists what starts on the way.</summary>
	private static string turn(TiltMath t, double bank, double nose, double toBank, double toNose, int ms, bool flying = true)
	{
		List<TiltMove> seen = new List<TiltMove>();
		TiltMove last = t.Move;
		for (int at = 0; at <= ms; at += 20)
		{
			hold(t, bank + (toBank - bank) * at / ms, nose + (toNose - nose) * at / ms, flying);
			if (t.Move != last && t.Move != TiltMove.none)
				seen.Add(t.Move);
			last = t.Move;
		}
		return string.Join(" ", seen);
	}

	private static TiltMath heldAt(double nose)
	{
		TiltMath t = new TiltMath();
		hold(t, 0, nose);
		return t;
	}

	private static void moves()
	{
		foreach (int held in new[] { 0, 30, 45, 60 })
		{
			string at = " held at " + held;
			foreach (int side in new[] { 1, -1 })
			{
				string roll = side > 0 ? "rollRight" : "rollLeft";
				foreach (int ms in new[] { 300, 2000 })
				{
					TiltMath t = heldAt(held);
					check("onto its edge rolls" + at, roll, turn(t, 0, held, side * 100, held, ms));
					check("and goes on past the edge" + at, "", turn(t, side * 100, held, side * 120, held, 1000));
					check("still rolling" + at, roll, t.Move.ToString());
					check("the stick rests during a roll" + at, (0, 0), (t.X, t.Y));
					check("nothing more on the way back" + at, "", turn(t, side * 120, held, side * 40, held, 500));
					check("the roll ended, and the jet flies level until the phone is" + at, (TiltMove.none, 0, 0), (t.Move, t.X, t.Y));
					check("not again without going back to level" + at, "", turn(t, side * 40, held, side * 90, held, 500));
					turn(t, side * 90, held, 0, held, 500);
					check("steers again" + at, "", turn(t, 0, held, side * 30, held, 500));
					check("steers again, X" + at, side, Math.Sign(t.X));
					turn(t, side * 30, held, 0, held, 500);
					check("and can roll again" + at, roll, turn(t, 0, held, side * 90, held, 500));
				}
				foreach (int over in new[] { 180, 360 })
				{
					TiltMath o = heldAt(held);
					check("turned over " + over + at, roll, turn(o, 0, held, side * over, held, over * 2));
					if (over == 180)
					{
						check("rolls on upside down" + at, "", turn(o, side * 180, held, side * 180, held, 2000));
						check("rolls on upside down, move" + at, roll, o.Move.ToString());
						check("back from upside down" + at, "", turn(o, side * 180, held, 0, held, 400));
					}
					turn(o, 0, held, 0, held, TiltMath.LeastRollMs);
					check("then level" + at, (TiltMove.none, 0, 0), (o.Move, o.X, o.Y));
					check("and steers" + at, "", turn(o, 0, held, side * 30, held, 300));
					check("and steers, X" + at, side, Math.Sign(o.X));
				}
				TiltMath q = heldAt(held);
				turn(q, 0, held, side * 80, held, 100);
				turn(q, side * 80, held, 0, held, 100);
				check("a quick roll there and back is a whole one" + at, roll, q.Move.ToString());
				turn(q, 0, held, 0, held, TiltMath.LeastRollMs);
				check("and ends" + at, TiltMove.none, q.Move);
				TiltMath sunk = heldAt(held);
				turn(sunk, 0, held, 0, held - 30, 2000);
				check("rolls from a dive too" + at, roll, turn(sunk, 0, held - 30, side * 90, held - 30, 400));
				TiltMath h = heldAt(held);
				check("back and to the side turns hard" + at, "hardTurn", turn(h, 0, held, side * 45, held + 20, 300));
				check("hard turn's stick" + at, (side * TiltMath.HardBankSteps, TiltMath.HardNoseSteps), (h.X, h.Y));
				check("easing off steers as before" + at, "", turn(h, side * 45, held + 20, side * 20, held + 20, 300));
				check("easing off steers as before, stick" + at, true, h.Move == TiltMove.none && Math.Abs(h.X) < 6 && h.Y == 3);
				check("a hard turn again needs no level" + at, "hardTurn", turn(h, side * 20, held + 20, side * 45, held + 20, 300));
				TiltMath d = heldAt(held);
				check("pushing over in a bank isn't a hard turn" + at, "", turn(d, 0, held, side * 50, held - 20, 300));
			}
			double up = Math.Max(90, held + 60);
			TiltMath s = heldAt(held);
			check("a quick flip is a split-S" + at, "splitS", turn(s, 0, held, 0, up, 400));
			check("only one" + at, "", turn(s, 0, up, 0, up, 2000));
			check("level afterwards" + at, (TiltMove.none, 0, 0), (s.Move, s.X, s.Y));
			turn(s, 0, up, 0, held, 500);
			check("another after level" + at, "splitS", turn(s, 0, held, 0, up, 400));
			TiltMath c = heldAt(held);
			check("a slow pull only climbs" + at, "", turn(c, 0, held, 0, up, 3000));
			check("a slow pull's nose" + at, TiltMath.MaxNoseSteps, c.Y);
			TiltMath f = heldAt(held);
			check("a quick pull to a full climb isn't a split-S" + at, "", turn(f, 0, held, 0, held + 40, 200));
			TiltMath m = heldAt(held);
			turn(m, 0, held, 90, held, 300, false);
			check("nothing in menus, nor on going on" + at, "", turn(m, 90, held, 90, held, 1000));
			turn(m, 90, held, 0, held, 300);
			check("until level" + at, "rollRight", turn(m, 0, held, 90, held, 300));
		}
	}

	private static string explain(GestureKind kind, int fingers, SwipeDirection direction = SwipeDirection.none, float x = 50, float y = 50)
	{
		return GestureHelp.Describe(new Gesture { kind = kind, fingers = fingers, direction = direction, x = x, y = y }, 100, 100);
	}

	private static void explaining()
	{
		foreach (GestureKind kind in new[] { GestureKind.tap, GestureKind.hold, GestureKind.swipe })
			for (int fingers = 1; fingers <= 3; fingers++)
				foreach (SwipeDirection d in kind == GestureKind.swipe ? new[] { SwipeDirection.left, SwipeDirection.right, SwipeDirection.up, SwipeDirection.down } : new[] { SwipeDirection.none })
					if (kind != GestureKind.tap || fingers > 1) // that waits for a second tap
						check("explained: " + kind + " " + fingers + " " + d, false, string.IsNullOrEmpty(explain(kind, fingers, d)));
		check("a tap isn't a single tap yet", null, explain(GestureKind.tap, 1));
		check("altitude", true, explain(GestureKind.tap, 1, SwipeDirection.none, 10, 10).Contains("top left corner: says your altitude"));
		check("speed", true, explain(GestureKind.tap, 1, SwipeDirection.none, 90, 10).Contains("top right corner: says your speed"));
		check("heading", true, explain(GestureKind.tap, 1, SwipeDirection.none, 10, 90).Contains("bottom left corner: says your heading"));
		check("sector", true, explain(GestureKind.tap, 1, SwipeDirection.none, 90, 90).Contains("bottom right corner: says your sector"));
		check("a corner isn't explained twice", null, explain(GestureKind.singleTap, 1, SwipeDirection.none, 10, 10));
		check("target", true, explain(GestureKind.singleTap, 1).Contains("target"));
		check("lifting a finger says nothing", null, explain(GestureKind.released, 1));
		GestureHelp h = new GestureHelp();
		check("level", null, h.Tilt(0, 0));
		check("a little", null, h.Tilt(2, -2));
		check("right", true, h.Tilt(3, 0).StartsWith("Tilted right"));
		check("right once", null, h.Tilt(6, 0));
		check("trembling", "", h.Tilt(2, 0) + h.Tilt(3, 0));
		check("back to level", null, h.Tilt(0, 0));
		check("right again", true, h.Tilt(4, 0).StartsWith("Tilted right"));
		check("straight to the left", true, h.Tilt(-4, 0).StartsWith("Tilted left"));
		check("nose as well", "Far edge up: raises the nose, to climb.", h.Tilt(-4, 3));
	}

	/// <summary>The stick after moving there from level.</summary>
	private static (int, int) stickAt(TiltFeel feel, double bank, double nose)
	{
		TiltMath t = new TiltMath(feel);
		hold(t, 0, 40);
		hold(t, bank, 40 + nose);
		return (t.X, t.Y);
	}

	private static string turnFromLevel(TiltFeel feel, double toBank, double toNose, int ms)
	{
		TiltMath t = new TiltMath(feel);
		hold(t, 0, 40);
		return turn(t, 0, 40, toBank, 40 + toNose, ms);
	}

	private static TiltFeel with(Func<TiltFeel, TiltFeel.Setting> which, int choice)
	{
		TiltFeel f = new TiltFeel();
		while (which(f).Choice != choice)
			which(f).Next();
		return f;
	}

	private static void feel()
	{
		check("normal", "4.5 5 8 65 800 50 80", string.Join(" ", new object[] { new TiltFeel().BankDegreesPerStep, new TiltFeel().NoseDegreesPerStep,
			new TiltFeel().DeadZone, new TiltFeel().RollDegrees, new TiltFeel().FlipMs, new TiltFeel().FlipDegrees, new TiltFeel().FlipUpright }));
		check("bank sensitivity", "4 5 7", string.Join(" ", Enumerable.Range(0, 3).Select(i => stickAt(with(f => f.Bank, i), 29, 0).Item1)));
		check("doesn't change the nose", (0, 3), stickAt(with(f => f.Bank, 2), 0, 22));
		check("nose sensitivity", "2 3 4", string.Join(" ", Enumerable.Range(0, 3).Select(i => stickAt(with(f => f.Nose, i), 0, 21.5).Item2)));
		check("doesn't change the bank", (5, 0), stickAt(with(f => f.Nose, 2), 29, 0));
		check("level zone, bank", "1 0 0", string.Join(" ", Enumerable.Range(0, 3).Select(i => stickAt(with(f => f.Level, i), 7, 0).Item1)));
		check("level zone, further", "2 1 0", string.Join(" ", Enumerable.Range(0, 3).Select(i => stickAt(with(f => f.Level, i), 11, 0).Item1)));
		foreach (int side in new[] { 1, -1 })
		{
			string roll = side > 0 ? "rollRight" : "rollLeft";
			check("roll at 60", roll + "||", string.Join("|", Enumerable.Range(0, 3).Select(i => turnFromLevel(with(f => f.Roll, i), side * 60, 0, 400))));
			check("roll at 70", roll + "|" + roll + "|", string.Join("|", Enumerable.Range(0, 3).Select(i => turnFromLevel(with(f => f.Roll, i), side * 70, 0, 400))));
			check("roll at 85", roll + "|" + roll + "|" + roll, string.Join("|", Enumerable.Range(0, 3).Select(i => turnFromLevel(with(f => f.Roll, i), side * 85, 0, 400))));
		}
		check("a slower flip", "splitS||", string.Join("|", Enumerable.Range(0, 3).Select(i => turnFromLevel(with(f => f.Flip, i), 0, 60, 2000))));
		check("a quick flip", "splitS|splitS|splitS", string.Join("|", Enumerable.Range(0, 3).Select(i => turnFromLevel(with(f => f.Flip, i), 0, 60, 400))));
		// Whatever is chosen, a hard turn, a roll and getting back to level must work.
		for (int n = 0; n < 243; n++)
		{
			TiltFeel f = new TiltFeel();
			int rest = n;
			string at = "";
			foreach (TiltFeel.Setting s in f.Settings)
			{
				for (int i = rest % 3; i > 0; i--)
					s.Next();
				rest /= 3;
				at += " " + s.Choice;
			}
			check("hard turn with" + at, "hardTurn", turnFromLevel(f, 45, 25, 400));
			TiltMath t = new TiltMath(f);
			hold(t, 0, 40);
			check("roll with" + at, "rollRight", turn(t, 0, 40, 100, 40, 400));
			turn(t, 100, 40, 0, 40, 400);
			turn(t, 0, 40, 0, 40, TiltMath.LeastRollMs);
			check("level with" + at, (TiltMove.none, 0, 0), (t.Move, t.X, t.Y));
			turn(t, 0, 40, 30, 40, 400);
			check("steers with" + at, true, t.X > 1 && t.Move == TiltMove.none);
		}
		string file = System.IO.Path.GetTempFileName();
		with(f => f.Roll, 2).Save(file);
		TiltFeel read = new TiltFeel();
		read.Load(file);
		check("saved and read", "1 1 1 2 1", string.Join(" ", read.Settings.Select(s => s.Choice)));
		read.Reset();
		System.IO.File.WriteAllText(file, "bank=9\nnose=-1\nlevel\nother=2\nsplits=0\nroll=x\n");
		read.Load(file);
		check("nonsense in the file is ignored", "1 1 1 1 0", string.Join(" ", read.Settings.Select(s => s.Choice)));
		System.IO.File.Delete(file);
	}

	private static JoystickReading read(PadState p, long now)
	{
		JoystickReading r = new JoystickReading { Buttons = new bool[128], Sliders = new int[2], PointOfViewControllers = new int[] { -1, -1, -1, -1 } };
		p.Read(r, now);
		return r;
	}

	private static void gamepad()
	{
		PadState p = new PadState();
		p.SetAxes(0.1, -0.1, 0.05, 0, 0, 0, 0);
		JoystickReading r = read(p, 0);
		check("a resting stick is centred and not in use", (0, 0, 0, false), (r.X, r.Y, r.RotationZ, p.InUse));
		p.SetAxes(1, 1, -1, 0, 0, 0, 0);
		r = read(p, 10);
		check("full right, back and left rudder", (JoystickReading.XRange, 9, -5, true), (r.X, r.Y, r.RotationZ, p.InUse));
		foreach (var (x, y, hat) in new[] { (0, -1, 0), (1, 0, 9000), (0, 1, 18000), (-1, 0, 27000), (1, -1, 4500), (-1, -1, 31500), (0, 0, -1) })
		{
			p.SetAxes(0, 0, 0, 0, 0, x, y);
			check("D-pad " + x + "," + y, hat, read(p, 20).PointOfViewControllers[0]);
		}
		p.SetArrow(2, true);
		check("D-pad that sends keys", 18000, read(p, 30).PointOfViewControllers[0]);
		p.SetArrow(2, false);
		p.SetSliderRange(2, 10);
		check("idle reads the slider's far end", 10, read(p, 40).Sliders[0]);
		p.SetAxes(0, 0, 0, 0, 1, 0, 0);
		for (int t = 40; t <= 1300; t += 20)
			r = read(p, t);
		check("half throttle after half the time", 6, r.Sliders[0]);
		p.SetAxes(0, 0, 0, 0, 0, 0, 0);
		check("and it stays there", 6, read(p, 9000).Sliders[0]);
		p.Throttle = 1;
		check("taking over a full throttle", 2, read(p, 9010).Sliders[0]);
		p.SetButton(10, true);
		check("button", (true, true), (read(p, 9020).Buttons[10], p.InUse));
	}

	/// <summary>Swings the phone back and forth, then keeps it still, and tells when the shake was over (-1: none seen).</summary>
	private static int shake(double strength, int swings, int swingMs)
	{
		ShakeDetector s = new ShakeDetector();
		int moving = swings * swingMs;
		for (int t = 0; t < moving + 2000; t += 20)
		{
			double a = t < moving ? strength * Math.Sin(Math.PI * t / swingMs) : 0.3;
			if (s.Update(a, a / 3, 0.5, t))
				return t;
		}
		return -1;
	}

	private static void shaking()
	{
		int over = shake(25, 8, 100);
		check("a shake is noticed, once it's over", true, over >= 1000 && over <= 1200);
		check("a slower one too", true, shake(20, 8, 200) > 1600);
		check("turning the phone over and back isn't a shake", -1, shake(25, 4, 200));
		check("weak wobbling isn't", -1, shake(8, 20, 100));
		check("swinging slowly from side to side isn't", -1, shake(20, 12, 500));
	}

	private static int Main()
	{
		gestures();
		keys();
		tilt();
		moves();
		feel();
		explaining();
		shaking();
		gamepad();
		Console.WriteLine(failures == 0 ? "All touch tests passed." : failures + " failed.");
		return failures == 0 ? 0 : 1;
	}
}
