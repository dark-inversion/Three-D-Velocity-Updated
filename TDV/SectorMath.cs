/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*/
using System;
using System.Text;

namespace TDV
{
	/// <summary>
	/// The map's sector grid: each sector is 10 by 10 miles. The letters (rows) count along x from 0, as a, b ... z,
	/// then za, zb ... zz, zza and so on; the number (column) counts along y from 0, starting at 1.
	/// Kept apart from the game state so the tests can check it.
	/// </summary>
	public static class SectorMath
	{
		public const int SectorMiles = 10;
		public const int Columns = 260;

		/// <summary>The letters for a row number (x / 10), exactly as the game has always named them.</summary>
		public static String rowName(int r)
		{
			StringBuilder row = new StringBuilder();
			if (r >= 26)
			{
				for (int i = 1; i <= r / 26; i++)
					row.Append('z');
				if (r % 26 != 0)
					row.Append((char)('a' + (r % 26) - 1));
			}
			else
				row.Append((char)('a' + r));
			return row.ToString();
		}

		/// <summary>The row number for a row's letters, or -1 if they aren't a row the game names.</summary>
		public static int rowNumber(String letters)
		{
			letters = letters.ToLowerInvariant();
			int zs = 0;
			while (zs < letters.Length && letters[zs] == 'z')
				zs++;
			String rest = letters.Substring(zs);
			if (rest.Length > 1 || (rest.Length == 1 && (rest[0] < 'a' || rest[0] > 'y')))
				return -1;
			int r;
			if (rest.Length == 0)
				r = zs == 1 ? 25 : 26 * zs; // "z" alone is row 25; "zz" is row 52, "zzz" 78.
			else if (zs == 0)
				r = rest[0] - 'a';
			else
				r = 26 * zs + (rest[0] - 'a' + 1);
			return rowName(r) == letters ? r : -1;
		}

		/// <summary>
		/// Reads a sector typed by the player, such as "c12" or "ZA9", and gives the middle of it in miles.
		/// Returns false if it isn't a sector on the map.
		/// </summary>
		public static bool tryParseCenter(String sector, out float x, out float y)
		{
			x = y = 0f;
			if (sector == null)
				return false;
			sector = sector.Trim();
			int split = 0;
			while (split < sector.Length && Char.IsLetter(sector[split]))
				split++;
			if (split == 0 || split == sector.Length)
				return false;
			int r = rowNumber(sector.Substring(0, split));
			int column;
			if (r < 0 || !Int32.TryParse(sector.Substring(split), out column) || column < 1 || column > Columns)
				return false;
			for (int i = split; i < sector.Length; i++)
				if (!Char.IsDigit(sector[i]))
					return false;
			x = r * SectorMiles + SectorMiles / 2f;
			y = (column - 1) * SectorMiles + SectorMiles / 2f;
			return true;
		}

		/// <summary>
		/// A sector as screen reader speech says it: "a,1" (the game's own form) becomes "Sector A1", the way a race
		/// says "Lap 2". An empty name (off the grid) stays empty.
		/// </summary>
		public static String spoken(String sector)
		{
			if (String.IsNullOrEmpty(sector))
				return "";
			return "Sector " + sector.Replace(",", "").Replace(" ", "").ToUpperInvariant();
		}
	}
}
