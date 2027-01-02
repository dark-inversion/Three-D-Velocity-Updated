/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Added Jan 2027: keeps saved games safe. Carried over from Michael (MG) Bledig's fixes to the original game
* (https://github.com/mg-bledig/Three-D-Velocity) and fitted to this version.
*/
using System;
using System.Collections.Generic;
using System.IO;

namespace TDV
{
	/// <summary>Replaces saved files without risking the old one, and checks a saved story before anything is cleared for it.</summary>
	public static class StorySave
	{
		/// <summary>
		/// Writes a file next to the old one and only puts it in the old one's place once all of it is on the disk, so a
		/// save that fails partway leaves the old file as it was.
		/// </summary>
		public static void replace(String path, System.Action<BinaryWriter> write)
		{
			String temp = path + ".tmp";
			try
			{
				using (FileStream stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
				using (BinaryWriter w = new BinaryWriter(stream))
				{
					write(w);
					w.Flush();
					stream.Flush(true);
				}
				File.Move(temp, path, true);
			}
			catch (Exception)
			{
				try
				{
					File.Delete(temp);
				}
				catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
				{
					System.Diagnostics.Trace.WriteLine("Couldn't delete " + temp + ": " + e.Message); // the first error matters more
				}
				throw;
			}
		}

		/// <summary>
		/// Walks through a saved story the way Common.loadGame reads it, without creating anything, and says whether all of
		/// it is there. Any change to what the game's objects save must be made here too.
		/// </summary>
		public static bool isWhole(byte[] data)
		{
			try
			{
				using (BinaryReader r = new BinaryReader(new MemoryStream(data, false)))
					return readsThrough(r);
			}
			catch (Exception e) when (e is IOException || e is FormatException || e is ArgumentException)
			{
				System.Diagnostics.Trace.WriteLine("The saved game is damaged: " + e.Message);
				return false;
			}
		}

		private static bool readsThrough(BinaryReader r)
		{
			if (!(r.ReadSingle() >= 2.4)) // older saves are laid out differently
				return false;
			// Mission.save
			if (!Enum.IsDefined(typeof(Mission.Stage), r.ReadInt32()))
				return false;
			skip(r, 3 * (sizeof(bool) + sizeof(int))); // swarm, missile attack and radars, each with its count
			skip(r, sizeof(bool) + sizeof(byte)); // the Julius fight
			skip(r, 2 * (sizeof(bool) + sizeof(int))); // fighters sent and refuels, fighters announced and attacks

			int objects = r.ReadInt32();
			int players = 0;
			HashSet<String> ids = new HashSet<String>();
			for (int i = 0; i < objects; i++)
			{
				String name = r.ReadString();
				if (!readObject(r, ids))
					return false;
				switch (name)
				{
					case "ab":
					case "b":
					case "gt":
					case "i":
					case "lb":
					case "pp":
					case "sb":
					case "tg":
						break;
					case "ac": // AircraftCarrier.save
						skip(r, 5 * sizeof(bool));
						break;
					case "rs": // RadarTower.save
						skip(r, sizeof(bool));
						break;
					case "r": // MidAirRefueler.save
						skip(r, 2 * sizeof(bool) + sizeof(long) + 2 * sizeof(float));
						break;
					case "bs":
					case "t": // Instructions.save
						skip(r, sizeof(int));
						int nodes = r.ReadInt32();
						if (nodes < 0)
							return false;
						skip(r, (long)nodes * (3 * sizeof(bool) + 2 * sizeof(short) + 2 * sizeof(float)));
						break;
					default:
						if (name == "o")
							players++;
						else if (name != "c" && name != "db" && !(name.Length == 2 && name[0] == 'f'))
							return false;
						// Aircraft.save
						skip(r, 16 * sizeof(bool) + sizeof(byte) + 3 * sizeof(float) + 8 * sizeof(int));
						if (name == "db") // JuliusAircraft.save
							skip(r, 3 * sizeof(bool) + 5 * sizeof(int));
						break;
				}
			}
			return players == 1;
		}

		/// <summary>What every object saves after its name (Projector.save), and its weapons (Weapons.save).</summary>
		private static bool readObject(BinaryReader r, HashSet<String> ids)
		{
			if (!readProjector(r, ids))
				return false;
			skip(r, sizeof(int)); // chosen weapon
			r.ReadString(); // lock
			skip(r, Enum.GetValues(typeof(WeaponTypes)).Length * sizeof(int)); // ammunition
			int last = r.ReadInt32();
			if (last < -1)
				return false;
			for (int i = 0; i <= last; i++)
			{
				String name = r.ReadString();
				if (name.Length != 2 || name[0] != 'p' || name[1] < '0' || name[1] > '9')
					return false;
				WeaponTypes type = (WeaponTypes)(name[1] - '0');
				if (type == WeaponTypes.landingBeaconLock) // never fired, so never saved
					return false;
				r.ReadString(); // target
				skip(r, 2 * sizeof(float)); // range
				if (!readProjector(r, ids))
					return false;
				skip(r, sizeof(bool)); // finished
				if (type == WeaponTypes.missile)
					skip(r, sizeof(float));
				if (type == WeaponTypes.cruiseMissile)
					skip(r, sizeof(long));
			}
			skip(r, sizeof(int)); // next projectile number
			return true;
		}

		private static bool readProjector(BinaryReader r, HashSet<String> ids)
		{
			if (!ids.Add(r.ReadString())) // two objects with one id can't be loaded
				return false;
			skip(r, 3 * sizeof(bool) + 4 * sizeof(float) + 4 * sizeof(int));
			return true;
		}

		private static void skip(BinaryReader r, long bytes)
		{
			if (r.BaseStream.Length - r.BaseStream.Position < bytes)
				throw new EndOfStreamException();
			r.BaseStream.Position += bytes;
		}
	}
}
