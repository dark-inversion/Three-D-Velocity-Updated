// What a watched pilot's game sends its spectators (TDV/CockpitState.cs).
using System;
using TDV;

static class CockpitStateTests
{
	public static void run(Action<string, bool, bool> check)
	{
		CockpitState s = new CockpitState
		{
			gearUp = true,
			lockedOnto = true,
			onRunway = false,
			nose = -45,
			bank = 90,
			facing = 1,
			roll = 2,
			view = 1,
			rpm = 12000,
			throttle = 75,
			speed = 812.5f,
			altitude = 23000f,
			fuel = 9000f,
			climbRate = -4000f,
			turnRate = 12.5f,
			distanceFlown = 31f,
			enginePercent = 88,
			refuels = 2,
			weapon = 3,
			ammunition = 4,
			tone = CockpitState.ToneBeep,
			toneCourse = 270,
			toneDegrees = 40,
			target = "#7",
			targetText = "Dana, F-15 at 3 o'clock",
			targetPercent = 60
		};
		byte[] b = s.toBytes();
		CockpitState t = CockpitState.parse(b);
		check("Cockpit: comes through whole", true, t != null && t.gearUp && t.lockedOnto && !t.falling && !t.lowSpeed && !t.afterburners && !t.onRunway
			&& t.nose == -45 && t.bank == 90 && t.facing == 1 && t.roll == 2 && t.view == 1 && t.rpm == 12000 && t.throttle == 75
			&& t.speed == 812.5f && t.altitude == 23000f && t.fuel == 9000f && t.climbRate == -4000f && t.turnRate == 12.5f
			&& t.distanceFlown == 31f && t.enginePercent == 88 && t.refuels == 2 && t.weapon == 3 && t.ammunition == 4
			&& t.tone == CockpitState.ToneBeep && t.toneCourse == 270 && t.toneDegrees == 40 && t.target == "#7"
			&& t.targetText == "Dana, F-15 at 3 o'clock" && t.targetPercent == 60);
		s.targetText = new String('x', 5000);
		s.target = new String('y', 5000);
		check("Cockpit: never too long for the server", true, s.toBytes().Length <= CockpitState.MaxBytes);

		byte[] longer = new byte[b.Length + 9];
		b.CopyTo(longer, 0);
		check("Cockpit: a newer game's extra values are ignored", true, CockpitState.parse(longer) != null);
		bool cutOk = true;
		for (int i = 0; i < b.Length; i++)
		{
			byte[] cut = new byte[i];
			Array.Copy(b, cut, i);
			cutOk &= CockpitState.parse(cut) == null;
		}
		check("Cockpit: one cut short is refused", true, cutOk);
		s.target = "-";
		s.targetText = "";
		byte[] odd = s.toBytes();
		BitConverter.GetBytes(Single.NaN).CopyTo(odd, 16); // the speed
		check("Cockpit: a speed that isn't a number is refused", true, CockpitState.parse(odd) == null);
		s.turnRate = Single.PositiveInfinity; // a 90 degree bank
		check("Cockpit: an endless turn rate doesn't stop the rest", true, CockpitState.parse(s.toBytes()) != null);
		s.nose = 200;
		check("Cockpit: an impossible nose angle is refused", true, CockpitState.parse(s.toBytes()) == null);

		byte kind;
		string text;
		bool force;
		check("Cockpit: a radio call comes through", true, CockpitState.tryParseEvent(CockpitState.eventBytes(CockpitState.KindRadio, "he11.wav", true), out kind, out text, out force)
			&& kind == CockpitState.KindRadio && text == "he11.wav" && force);
		check("Cockpit: speech comes through on one line", true, CockpitState.tryParseEvent(CockpitState.eventBytes(CockpitState.KindSpeech, "Air\nonly", false), out kind, out text, out force)
			&& text == "Air only" && !force);
		foreach (string bad in new[] { "../a.wav", "n/a.wav", "C:a.wav", ".wav", "a.ogg", "" })
			check("Cockpit: \"" + bad + "\" isn't taken for a sound", false, CockpitState.tryParseEvent(CockpitState.eventBytes(CockpitState.KindSound, bad, false), out kind, out text, out force));
		byte[] hit = CockpitState.placedSoundBytes("m3-1.wav", 12.5f, -3f, 900f);
		check("Cockpit: a hit comes through with its place", true, CockpitState.tryParsePlacedSound(hit, out text, out float hx, out float hy, out float hz)
			&& text == "m3-1.wav" && hx == 12.5f && hy == -3f && hz == 900f);
		check("Cockpit: an older game ignores it", true, CockpitState.parse(hit) == null && !CockpitState.tryParseEvent(hit, out kind, out text, out force));
		var air = new System.Collections.Generic.List<CockpitState.Flying>();
		for (int i = 0; i < 30; i++)
			air.Add(new CockpitState.Flying { number = i + 7, file = "bsg2.wav", loops = i == 1, x = i, y = -2f, z = 9000f });
		byte[] flying = CockpitState.flyingBytes(air);
		var back = CockpitState.parseFlying(flying);
		check("Cockpit: missiles in flight come through, the first 16", true, flying.Length <= CockpitState.MaxBytes && back != null && back.Count == CockpitState.MaxFlying
			&& back[1].number == 8 && back[1].file == "bsg2.wav" && back[1].loops && !back[2].loops && back[1].x == 1f && back[1].y == -2f && back[1].z == 9000f);
		check("Cockpit: none in flight comes through too", true, CockpitState.parseFlying(CockpitState.flyingBytes(new CockpitState.Flying[0]))?.Count == 0);
		check("Cockpit: an older game ignores missiles in flight", true, CockpitState.parse(flying) == null
			&& !CockpitState.tryParseEvent(flying, out kind, out text, out force) && !CockpitState.tryParsePlacedSound(flying, out text, out hx, out hy, out hz));
		check("Cockpit: missiles in flight cut short are refused", true, CockpitState.parseFlying(flying[..40]) == null);
		air[0] = new CockpitState.Flying { file = "../a.wav" };
		check("Cockpit: a missile in flight can't name a file elsewhere", true, CockpitState.parseFlying(CockpitState.flyingBytes(air)) == null);
		check("Cockpit: a hit nowhere is refused", false, CockpitState.tryParsePlacedSound(CockpitState.placedSoundBytes("m3-1.wav", Single.NaN, 0f, 0f), out text, out hx, out hy, out hz));
		check("Cockpit: nor can it name a file elsewhere", false, CockpitState.tryParsePlacedSound(CockpitState.placedSoundBytes("../m3-1.wav", 0f, 0f, 0f), out text, out hx, out hy, out hz));
		Array.Resize(ref hit, hit.Length - 1);
		check("Cockpit: a hit cut short is refused", false, CockpitState.tryParsePlacedSound(hit, out text, out hx, out hy, out hz));
		check("Cockpit: a kind from a newer game is ignored", false, CockpitState.tryParseEvent(new byte[] { 9, 0, 0, 0 }, out kind, out text, out force));
	}
}
