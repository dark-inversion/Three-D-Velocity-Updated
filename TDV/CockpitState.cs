/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Added Dec 2026 (forum request): what a pilot's game tells the games of those watching them, so a spectator hears the
* same cockpit. Kept free of game state so the tests can check it. AircraftCockpit.cs fills it in and plays it.
*/
using System;
using System.Collections.Generic;
using System.IO;

namespace TDV
{
	/// <summary>
	/// One reading of a pilot's cockpit, sent ten times a second while somebody watches. Travels inside cmd_cockpit,
	/// after a byte <see cref="KindState"/>. New values go at the end: an older game ignores what follows the ones it knows.
	/// </summary>
	public sealed class CockpitState
	{
		/// <summary>The first byte of what cmd_cockpit carries. A kind a game doesn't know is ignored.</summary>
		public const byte KindState = 0, KindSound = 1, KindRadio = 2, KindSpeech = 3, KindPlacedSound = 4, KindFlying = 5;

		/// <summary>The most bytes one cockpit message may carry; the server drops longer ones.</summary>
		public const int MaxBytes = 1024;

		/// <summary>The longest text passed on for speech or as the target's description.</summary>
		public const int MaxText = 300;

		/// <summary>No lock tone is known (a bot has none): the watching game works it out for itself.</summary>
		public const byte ToneUnknown = 0, ToneNone = 1, ToneBeep = 2, ToneSolid = 3;

		[Flags]
		private enum Flags : ushort
		{
			none = 0,
			gearUp = 1,
			falling = 2,
			lowSpeed = 4,
			lockedOnto = 8,
			quietHardDeck = 16,
			afterburners = 32,
			onRunway = 64
		}

		public bool gearUp, falling, lowSpeed, lockedOnto, afterburners, onRunway;
		/// <summary>True while the hard deck alarm has no spoken warning (first climb, landing, auto-elevation).</summary>
		public bool quietHardDeck;
		public short nose, bank;
		public byte facing, roll, view;
		public int rpm;
		public short throttle;
		public float speed, altitude, fuel;
		/// <summary>Feet per minute.</summary>
		public float climbRate;
		/// <summary>Degrees per second.</summary>
		public float turnRate;
		public float distanceFlown;
		public byte enginePercent, refuels;
		public byte weapon;
		/// <summary>Rounds left for the selected weapon.</summary>
		public int ammunition;
		public byte tone;
		/// <summary>For a beeping tone: the course to the target, and how many degrees off the nose it is.</summary>
		public short toneCourse, toneDegrees;
		/// <summary>The locked target's id ("-" for none), or its number in a co-op strike (see StrikeMission.sharedId).</summary>
		public String target = "-";
		/// <summary>The target as the pilot's game says it, for a watcher whose own game doesn't have it.</summary>
		public String targetText = "";
		public byte targetPercent;

		public byte[] toBytes()
		{
			MemoryStream m = new MemoryStream();
			BinaryWriter w = new BinaryWriter(m);
			w.Write(KindState);
			Flags f = (gearUp ? Flags.gearUp : 0) | (falling ? Flags.falling : 0) | (lowSpeed ? Flags.lowSpeed : 0)
				| (lockedOnto ? Flags.lockedOnto : 0) | (quietHardDeck ? Flags.quietHardDeck : 0)
				| (afterburners ? Flags.afterburners : 0) | (onRunway ? Flags.onRunway : 0);
			w.Write((ushort)f);
			w.Write(nose);
			w.Write(bank);
			w.Write(facing);
			w.Write(roll);
			w.Write(view);
			w.Write(rpm);
			w.Write(throttle);
			// Kept to what parse accepts. A jet on its side in a 90 degree bank, for one, has an all but endless turn rate.
			w.Write(limit(speed, 0f, MaxSpeed));
			w.Write(limit(altitude, 0f, MaxAmount));
			w.Write(limit(fuel, 0f, MaxAmount));
			w.Write(limit(climbRate, -MaxClimb, MaxClimb));
			w.Write(limit(turnRate, -MaxTurn, MaxTurn));
			w.Write(limit(distanceFlown, 0f, MaxAmount));
			w.Write(enginePercent);
			w.Write(refuels);
			w.Write(weapon);
			w.Write(ammunition);
			w.Write(tone);
			w.Write(toneCourse);
			w.Write(toneDegrees);
			w.Write(tidy(target));
			w.Write(tidy(targetText));
			w.Write(targetPercent);
			w.Flush();
			return m.ToArray();
		}

		/// <summary>Reads what toBytes wrote. Null if it is something else, cut short, or has numbers no jet could have.</summary>
		public static CockpitState parse(byte[] data)
		{
			if (data == null || data.Length == 0 || data.Length > MaxBytes || data[0] != KindState)
				return null;
			try
			{
				using (BinaryReader r = new BinaryReader(new MemoryStream(data)))
				{
					r.ReadByte();
					CockpitState s = new CockpitState();
					Flags f = (Flags)r.ReadUInt16();
					s.gearUp = (f & Flags.gearUp) != 0;
					s.falling = (f & Flags.falling) != 0;
					s.lowSpeed = (f & Flags.lowSpeed) != 0;
					s.lockedOnto = (f & Flags.lockedOnto) != 0;
					s.quietHardDeck = (f & Flags.quietHardDeck) != 0;
					s.afterburners = (f & Flags.afterburners) != 0;
					s.onRunway = (f & Flags.onRunway) != 0;
					s.nose = r.ReadInt16();
					s.bank = r.ReadInt16();
					s.facing = r.ReadByte();
					s.roll = r.ReadByte();
					s.view = r.ReadByte();
					s.rpm = r.ReadInt32();
					s.throttle = r.ReadInt16();
					s.speed = r.ReadSingle();
					s.altitude = r.ReadSingle();
					s.fuel = r.ReadSingle();
					s.climbRate = r.ReadSingle();
					s.turnRate = r.ReadSingle();
					s.distanceFlown = r.ReadSingle();
					s.enginePercent = r.ReadByte();
					s.refuels = r.ReadByte();
					s.weapon = r.ReadByte();
					s.ammunition = r.ReadInt32();
					s.tone = r.ReadByte();
					s.toneCourse = r.ReadInt16();
					s.toneDegrees = r.ReadInt16();
					s.target = tidy(r.ReadString());
					s.targetText = tidy(r.ReadString());
					s.targetPercent = r.ReadByte();
					return s.believable() ? s : null;
				}
			}
			catch (Exception e) when (e is IOException || e is ArgumentException || e is FormatException)
			{
				return null;
			}
		}

		// It comes from another player's game, so it mustn't be able to put this one in an impossible state.
		private bool believable()
		{
			return Math.Abs((int)nose) <= 90 && Math.Abs((int)bank) <= 90 && facing <= 1 && roll <= 3 && view <= 1
				&& rpm >= 0 && rpm <= 1000000 && throttle >= 0 && throttle <= 1000
				&& within(speed, 0f, MaxSpeed) && within(altitude, 0f, MaxAmount) && within(fuel, 0f, MaxAmount)
				&& within(climbRate, -MaxClimb, MaxClimb) && within(turnRate, -MaxTurn, MaxTurn)
				&& within(distanceFlown, 0f, MaxAmount) && toneDegrees >= 0 && toneDegrees <= 180
				&& toneCourse >= 0 && toneCourse <= 360;
		}

		private const float MaxSpeed = 20000f, MaxAmount = 1000000f, MaxClimb = 10000000f, MaxTurn = 10000f;

		private static float limit(float v, float low, float high)
		{
			return Single.IsNaN(v) ? Math.Max(low, 0f) : Math.Clamp(v, low, high);
		}

		private static bool within(float v, float low, float high)
		{
			return v >= low && v <= high; // false for "not a number" too
		}

		/// <summary>A sound, radio call (RIO) or line of speech in the pilot's cockpit.</summary>
		public static byte[] eventBytes(byte kind, String text, bool force)
		{
			MemoryStream m = new MemoryStream();
			BinaryWriter w = new BinaryWriter(m);
			w.Write(kind);
			w.Write(force);
			w.Write(tidy(text));
			w.Flush();
			return m.ToArray();
		}

		/// <summary>Reads what eventBytes wrote. False if it can't be used; a sound must be a plain file name.</summary>
		public static bool tryParseEvent(byte[] data, out byte kind, out String text, out bool force)
		{
			kind = 0;
			text = null;
			force = false;
			if (data == null || data.Length < 3 || data.Length > MaxBytes)
				return false;
			try
			{
				using (BinaryReader r = new BinaryReader(new MemoryStream(data)))
				{
					kind = r.ReadByte();
					if (kind != KindSound && kind != KindRadio && kind != KindSpeech)
						return false;
					force = r.ReadBoolean();
					text = tidy(r.ReadString());
				}
			}
			catch (Exception e) when (e is IOException || e is ArgumentException || e is FormatException)
			{
				return false;
			}
			return kind == KindSpeech ? text.Trim().Length > 0 : isSoundName(text);
		}

		/// <summary>A sound from outside the pilot's jet, at a place on the map (miles, miles, feet).</summary>
		public static byte[] placedSoundBytes(String file, float x, float y, float z)
		{
			MemoryStream m = new MemoryStream();
			BinaryWriter w = new BinaryWriter(m);
			w.Write(KindPlacedSound);
			w.Write(tidy(file));
			w.Write(x);
			w.Write(y);
			w.Write(z);
			w.Flush();
			return m.ToArray();
		}

		/// <summary>Reads what placedSoundBytes wrote. False if it can't be used.</summary>
		public static bool tryParsePlacedSound(byte[] data, out String file, out float x, out float y, out float z)
		{
			file = null;
			x = y = z = 0f;
			if (data == null || data.Length == 0 || data.Length > MaxBytes || data[0] != KindPlacedSound)
				return false;
			try
			{
				using (BinaryReader r = new BinaryReader(new MemoryStream(data)))
				{
					r.ReadByte();
					file = r.ReadString();
					x = r.ReadSingle();
					y = r.ReadSingle();
					z = r.ReadSingle();
				}
			}
			catch (Exception e) when (e is IOException || e is ArgumentException || e is FormatException)
			{
				return false;
			}
			return isSoundName(file) && within(x, -MaxAmount, MaxAmount) && within(y, -MaxAmount, MaxAmount) && within(z, -MaxAmount, MaxAmount);
		}

		/// <summary>A missile or shell heard flying at the pilot: its number, recording and place (miles, miles, feet).</summary>
		public struct Flying
		{
			public int number;
			public String file;
			public bool loops;
			public float x, y, z;
		}

		/// <summary>The most missiles passed on at once.</summary>
		public const int MaxFlying = 16;

		/// <summary>Everything heard flying at the pilot now. Whatever isn't in the list any more has stopped.</summary>
		public static byte[] flyingBytes(IList<Flying> all)
		{
			MemoryStream m = new MemoryStream();
			BinaryWriter w = new BinaryWriter(m);
			int count = Math.Min(all.Count, MaxFlying);
			w.Write(KindFlying);
			w.Write((byte)count);
			for (int i = 0; i < count; i++)
			{
				w.Write(all[i].number);
				w.Write(tidy(all[i].file));
				w.Write(all[i].loops);
				w.Write(all[i].x);
				w.Write(all[i].y);
				w.Write(all[i].z);
			}
			w.Flush();
			return m.ToArray();
		}

		/// <summary>Reads what flyingBytes wrote. Null if it can't be used.</summary>
		public static List<Flying> parseFlying(byte[] data)
		{
			if (data == null || data.Length == 0 || data.Length > MaxBytes || data[0] != KindFlying)
				return null;
			try
			{
				using (BinaryReader r = new BinaryReader(new MemoryStream(data)))
				{
					r.ReadByte();
					int count = r.ReadByte();
					if (count > MaxFlying)
						return null;
					List<Flying> all = new List<Flying>();
					for (int i = 0; i < count; i++)
					{
						Flying f = new Flying
						{
							number = r.ReadInt32(),
							file = r.ReadString(),
							loops = r.ReadBoolean(),
							x = r.ReadSingle(),
							y = r.ReadSingle(),
							z = r.ReadSingle()
						};
						if (!isSoundName(f.file) || !within(f.x, -MaxAmount, MaxAmount) || !within(f.y, -MaxAmount, MaxAmount) || !within(f.z, -MaxAmount, MaxAmount))
							return null;
						all.Add(f);
					}
					return all;
				}
			}
			catch (Exception e) when (e is IOException || e is ArgumentException || e is FormatException)
			{
				return null;
			}
		}

		/// <summary>True for a name such as "he11.wav": letters, digits and dashes only, so it can't point outside the sound folder.</summary>
		public static bool isSoundName(String name)
		{
			if (name == null || name.Length < 5 || name.Length > 32 || !name.EndsWith(".wav", StringComparison.Ordinal))
				return false;
			for (int i = 0; i < name.Length - 4; i++)
			{
				char c = name[i];
				if (!(c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c >= '0' && c <= '9' || c == '-'))
					return false;
			}
			return true;
		}

		private static String tidy(String text)
		{
			if (text == null)
				return "";
			if (text.Length > MaxText)
				text = text.Substring(0, MaxText);
			char[] c = text.ToCharArray();
			for (int i = 0; i < c.Length; i++)
				if (Char.IsControl(c[i]))
					c[i] = ' ';
			return new String(c);
		}
	}
}
