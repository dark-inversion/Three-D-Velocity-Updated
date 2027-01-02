/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Changes (Dec 2026, balancing): new file. The combat log: who destroyed what, and the damage the player dealt and took.
* Changes (Dec 2026, balancing): what hit the carrier and what sank it (carrierDamage, carrierNote, carrierLines).
*/
using System;
using System.Collections.Generic;

namespace TDV
{
	/// <summary>
	/// What happened in the mission being flown, or the last one flown (Dec 2026): every kill by a pilot, and every hit
	/// the player dealt or took, each with the time into the mission. A new mission starts it afresh. Kept free of
	/// game state so the tests can read it; CombatRecorder fills it and shows it.
	/// </summary>
	public static class CombatLog
	{
		/// <summary>Which hits the damage list shows.</summary>
		public enum DamageView
		{
			dealt,
			taken,
			both
		}

		private sealed class Kill
		{
			public String by, what;
			public double at;
		}

		private sealed class Hit
		{
			public bool dealt, destroyed;
			public String other, weapon;
			public int amount, hits;
			public double at;
		}

		/// <summary>Hits by the same weapon on the same target within this many seconds are one line (a burst of gunfire).</summary>
		public const double MergeSeconds = 2.0;
		/// <summary>The most lines of damage kept; the oldest go first.</summary>
		public const int MaxHits = 2000;

		private static readonly object sync = new object();
		private static readonly List<Kill> kills = new List<Kill>();
		private static readonly List<Hit> hits = new List<Hit>();
		private static String info = "";

		/// <summary>Something that happened to the carrier: fire from one attacker, added up while it lasts, or a note.</summary>
		private sealed class CarrierEvent
		{
			public String by, weapon, note;
			public double amount, from, at;
		}

		/// <summary>An attacker's fire on the carrier is one line until it stops for this many seconds.</summary>
		public const double CarrierMergeSeconds = 5.0;

		private static readonly List<CarrierEvent> carrierEvents = new List<CarrierEvent>();
		private static bool carrierHere;

		/// <summary>Starts the log afresh. <paramref name="missionInfo"/> is its first line, such as "Co-op strike: Coastal sweep".</summary>
		public static void begin(String missionInfo)
		{
			lock (sync)
			{
				kills.Clear();
				hits.Clear();
				carrierEvents.Clear();
				carrierHere = false;
				info = missionInfo ?? "";
			}
		}

		/// <summary>Sets the line about the mission, if it hasn't one yet: it is only known once the mission is under way.</summary>
		public static void describe(String missionInfo)
		{
			lock (sync)
				if (info.Length == 0)
					info = missionInfo ?? "";
		}

		/// <summary>The line about the mission that every list starts with.</summary>
		public static String header
		{
			get { lock (sync) return info; }
		}

		/// <summary>True if nothing has been destroyed or hit yet.</summary>
		public static bool isEmpty
		{
			get { lock (sync) return kills.Count == 0 && hits.Count == 0 && carrierEvents.Count == 0; }
		}

		/// <summary>A pilot destroyed something, <paramref name="seconds"/> into the mission.</summary>
		public static void kill(String by, String what, double seconds)
		{
			if (String.IsNullOrEmpty(by) || String.IsNullOrEmpty(what))
				return;
			lock (sync)
				kills.Add(new Kill { by = by, what = what, at = seconds });
		}

		/// <summary>
		/// The player hit something (<paramref name="dealt"/>) or was hit by it. Hits by the same weapon within
		/// MergeSeconds of each other are added up into one line.
		/// </summary>
		public static void damage(bool dealt, String other, String weapon, int amount, bool destroyed, double seconds)
		{
			if (String.IsNullOrEmpty(other) || (amount <= 0 && !destroyed))
				return;
			lock (sync)
			{
				for (int i = hits.Count - 1; i >= 0 && seconds - hits[i].at <= MergeSeconds; i--)
				{
					Hit h = hits[i];
					if (h.dealt != dealt || h.destroyed || h.other != other || h.weapon != weapon)
						continue;
					h.amount += Math.Max(0, amount);
					h.hits++;
					h.destroyed = destroyed;
					h.at = seconds;
					// Latest last, so the list stays in the order things happened.
					hits.RemoveAt(i);
					hits.Add(h);
					return;
				}
				hits.Add(new Hit { dealt = dealt, other = other, weapon = weapon ?? "", amount = Math.Max(0, amount), hits = 1, destroyed = destroyed, at = seconds });
				if (hits.Count > MaxHits)
					hits.RemoveAt(0);
			}
		}

		/// <summary>The mission has a carrier, so the log has a list for it.</summary>
		public static void carrierPresent()
		{
			lock (sync)
				carrierHere = true;
		}

		/// <summary>True if the mission has a carrier, or anything was written about one.</summary>
		public static bool hasCarrier
		{
			get { lock (sync) return carrierHere || carrierEvents.Count > 0; }
		}

		/// <summary>
		/// Something took <paramref name="amount"/> off the carrier. Fire from the same attacker with the same weapon is
		/// added up into one line, which says when it began, until it stops for CarrierMergeSeconds.
		/// </summary>
		public static void carrierDamage(String by, String weapon, double amount, double seconds)
		{
			if (String.IsNullOrEmpty(by) || amount <= 0)
				return;
			weapon = weapon ?? "";
			lock (sync)
			{
				for (int i = carrierEvents.Count - 1; i >= 0 && seconds - carrierEvents[i].at <= CarrierMergeSeconds; i--)
				{
					CarrierEvent e = carrierEvents[i];
					if (e.note != null || e.by != by || e.weapon != weapon)
						continue;
					e.amount += amount;
					e.at = seconds;
					carrierEvents.RemoveAt(i);
					carrierEvents.Add(e);
					return;
				}
				carrierEvents.Add(new CarrierEvent { by = by, weapon = weapon, amount = amount, from = seconds, at = seconds });
				if (carrierEvents.Count > MaxHits)
					carrierEvents.RemoveAt(0);
			}
		}

		/// <summary>Something else about the carrier, such as how it was sunk.</summary>
		public static void carrierNote(String note, double seconds)
		{
			if (String.IsNullOrEmpty(note))
				return;
			lock (sync)
				carrierEvents.Add(new CarrierEvent { note = note, from = seconds, at = seconds });
		}

		/// <summary>
		/// What happened to the carrier, latest first: "3m 10s: Battleship 1 hit the carrier for 4200, firing since 22s."
		/// </summary>
		public static List<String> carrierLines()
		{
			List<String> lines = new List<String>();
			lock (sync)
				for (int i = carrierEvents.Count - 1; i >= 0; i--)
				{
					CarrierEvent e = carrierEvents[i];
					if (e.note != null)
					{
						lines.Add(stamp(e.at) + ": " + e.note);
						continue;
					}
					lines.Add(stamp(e.at) + ": " + capital(e.by) + " hit the carrier" + (e.weapon.Length > 0 ? " with " + e.weapon : "")
						+ " for " + (long)Math.Round(e.amount) + (Math.Floor(e.at) > Math.Floor(e.from) ? ", firing since " + stamp(e.from) : "") + ".");
				}
			return lines;
		}

		/// <summary>How much each attacker took off the carrier, most first: "Battleship 1: 4200".</summary>
		public static List<String> carrierAttackers()
		{
			Dictionary<String, double> total = new Dictionary<String, double>();
			lock (sync)
				foreach (CarrierEvent e in carrierEvents)
					if (e.note == null)
						total[e.by] = (total.TryGetValue(e.by, out double n) ? n : 0) + e.amount;
			Dictionary<String, int> rounded = new Dictionary<String, int>();
			foreach (KeyValuePair<String, double> e in total)
				rounded[e.Key] = (int)Math.Round(e.Value);
			List<String> lines = new List<String>();
			foreach (KeyValuePair<String, int> e in sorted(rounded))
				lines.Add(capital(e.Key) + ": " + e.Value);
			return lines;
		}

		/// <summary>Everything taken off the carrier, added up.</summary>
		public static int totalCarrierDamage
		{
			get
			{
				double total = 0;
				lock (sync)
					foreach (CarrierEvent e in carrierEvents)
						if (e.note == null)
							total += e.amount;
				return (int)Math.Round(total);
			}
		}

		/// <summary>Every pilot with a kill and how many, most first; pilots with the same number by name.</summary>
		public static List<KeyValuePair<String, int>> killers()
		{
			Dictionary<String, int> count = new Dictionary<String, int>();
			lock (sync)
				foreach (Kill k in kills)
					count[k.by] = (count.TryGetValue(k.by, out int n) ? n : 0) + 1;
			return sorted(count);
		}

		/// <summary>What one pilot destroyed and how many of each, most first: "Tank: 3".</summary>
		public static List<String> killLines(String by)
		{
			Dictionary<String, int> count = new Dictionary<String, int>();
			lock (sync)
				foreach (Kill k in kills)
					if (k.by == by)
						count[k.what] = (count.TryGetValue(k.what, out int n) ? n : 0) + 1;
			List<String> lines = new List<String>();
			foreach (KeyValuePair<String, int> e in sorted(count))
				lines.Add(capital(e.Key) + ": " + e.Value);
			return lines;
		}

		/// <summary>The pilot's kills one by one, latest first: "2m 5s: tank".</summary>
		public static List<String> killTimes(String by)
		{
			List<String> lines = new List<String>();
			lock (sync)
				for (int i = kills.Count - 1; i >= 0; i--)
					if (kills[i].by == by)
						lines.Add(stamp(kills[i].at) + ": " + kills[i].what);
			return lines;
		}

		/// <summary>
		/// The hits, latest first: "2m 5s: You hit Tank 2 with guns for 120 in 3 hits, destroyed." or
		/// "1m 2s: SAM battery hit you with a SAM missile for 150."
		/// </summary>
		public static List<String> damageLines(DamageView view)
		{
			List<String> lines = new List<String>();
			lock (sync)
				for (int i = hits.Count - 1; i >= 0; i--)
				{
					Hit h = hits[i];
					if ((view == DamageView.dealt && !h.dealt) || (view == DamageView.taken && h.dealt))
						continue;
					String with = h.weapon.Length > 0 ? " with " + h.weapon : "";
					String s = stamp(h.at) + ": " + (h.dealt ? "You hit " + h.other : capital(h.other) + " hit you") + with + " for " + h.amount
						+ (h.hits > 1 ? " in " + h.hits + " hits" : "");
					if (h.destroyed)
						s += h.dealt ? ", destroyed" : ", and shot you down";
					lines.Add(s + ".");
				}
			return lines;
		}

		/// <summary>All the damage of one kind added up.</summary>
		public static int totalDamage(bool dealt)
		{
			int total = 0;
			lock (sync)
				foreach (Hit h in hits)
					if (h.dealt == dealt)
						total += h.amount;
			return total;
		}

		/// <summary>A time into the mission, the short way: "5s", "2m 5s", "1h 2m 5s".</summary>
		public static String stamp(double seconds)
		{
			long s = (long)Math.Max(0, Math.Floor(seconds));
			long h = s / 3600, m = s % 3600 / 60;
			s %= 60;
			if (h > 0)
				return h + "h " + m + "m " + s + "s";
			return m > 0 ? m + "m " + s + "s" : s + "s";
		}

		private static List<KeyValuePair<String, int>> sorted(Dictionary<String, int> count)
		{
			List<KeyValuePair<String, int>> list = new List<KeyValuePair<String, int>>(count);
			list.Sort((a, b) =>
			{
				int c = b.Value.CompareTo(a.Value);
				return c != 0 ? c : String.Compare(a.Key, b.Key, StringComparison.OrdinalIgnoreCase);
			});
			return list;
		}

		private static String capital(String s)
		{
			return String.IsNullOrEmpty(s) ? s : Char.ToUpperInvariant(s[0]) + s.Substring(1);
		}
	}
}
