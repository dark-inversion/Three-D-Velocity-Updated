/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Added in 2026.
*/
using System;
using System.Collections.Generic;

namespace TDV
{
	/// <summary>
	/// What the track and mission editors do another way on a phone: files are sent and opened through Android, because players
	/// can't get at the game's own folder, and numbers and sectors come from menus, because typing means switching TalkBack
	/// back on. On a computer both methods are null, and the editors are as they always were.
	/// </summary>
	public static class PhoneEditing
	{
		/// <summary>Offers a file, by name and contents, to the phone's other apps.</summary>
		public static Action<String, String> share;
		/// <summary>
		/// Has the player choose a file and gives back its text, or null if they chose none. Throws an IOException if it
		/// can't be read.
		/// </summary>
		public static Func<String> open;

		public static bool on
		{
			get { return share != null && open != null; }
		}

		/// <summary>No track or mission comes near this size.</summary>
		public const int MaxFileBytes = 200000;

		private static readonly float[] miles = { 0.5f, 1, 1.5f, 2, 2.5f, 3, 4, 5, 6, 7, 8, 10, 12, 15, 20, 25, 30, 40, 50 };
		private static readonly float[] degrees = { 10, 15, 20, 30, 40, 45, 50, 60, 70, 80, 90, 100, 110, 120, 130, 135, 140, 150, 160, 170 };

		/// <summary>
		/// Lets the player pick the size of a track piece. Returns false if they backed out. Otherwise <paramref name="amount"/>
		/// is what they picked, or null if they would rather type it.
		/// </summary>
		public static bool pickAmount(bool straight, float current, out float? amount)
		{
			amount = null;
			List<float> values = new List<float>(straight ? miles : degrees);
			if (!values.Contains(current))
			{
				values.Add(current);
				values.Sort();
			}
			List<String> items = values.ConvertAll(v => straight ? TrackFile.milesText(v) : TrackFile.formatNumber(v) + " degrees");
			items.Add("Type another number");
			int c = GameFlow.spokenMenu(straight ? "How long?" : "How far to turn?", items.ToArray(), values.IndexOf(current));
			if (c < 0)
				return false;
			if (c < values.Count)
				amount = values[c];
			return true;
		}

		/// <summary>
		/// Lets the player pick a sector: first its letter, then its number. Returns false if they backed out. Otherwise
		/// <paramref name="sector"/> is what they picked, such as "c12", or null if they would rather type it.
		/// </summary>
		public static bool pickSector(out String sector)
		{
			sector = null;
			const int shown = 26;
			String[] rows = new String[shown + 1], columns = new String[shown];
			for (int i = 0; i < shown; i++)
			{
				String far = i * SectorMath.SectorMiles + " to " + (i + 1) * SectorMath.SectorMiles + " miles ";
				rows[i] = SectorMath.rowName(i).ToUpperInvariant() + ", " + far + "east";
				columns[i] = (i + 1) + ", " + far + "north";
			}
			rows[shown] = "Type a sector, for one further away";
			int row = 0;
			while (true)
			{
				row = GameFlow.spokenMenu("Which letter? It says how far east of the runway the sector is.", rows, row);
				if (row < 0)
					return false;
				if (row == shown)
					return true;
				int column = GameFlow.spokenMenu("Sector " + SectorMath.rowName(row).ToUpperInvariant() + ". Which number? It says how far north of the runway.", columns, 0);
				if (column < 0)
					continue; // back to the letters
				sector = SectorMath.rowName(row) + (column + 1);
				return true;
			}
		}

		/// <summary>What to do with an opened file when the player already has one of that name.</summary>
		public enum SameName { cancel, keepBoth, replace }

		public static SameName askSameName(String what, String name)
		{
			int c = GameFlow.spokenMenu("You already have a " + what + " called " + name + ".", new[] { "Keep both", "Replace it with the one you opened" }, 0);
			return c == 0 ? SameName.keepBoth : c == 1 ? SameName.replace : SameName.cancel;
		}
	}
}
