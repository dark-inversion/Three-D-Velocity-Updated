/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Changes (Dec 2026, balancing): new file. Fills the combat log from the game and shows it as menus.
* Changes (Dec 2026, balancing): the carrier's list: what hit it and what sank it, in missions that have one.
* Changes (Dec 30 2026, co-op allies): kills in a co-op strike with allies.
*/
using System;
using System.Collections.Generic;

namespace TDV
{
	/// <summary>
	/// The game's side of the combat log (Dec 2026): starts it when a mission does, writes the kills and hits into it
	/// as they happen, and shows it from the main menu and the hangar.
	/// </summary>
	public static class CombatRecorder
	{
		/// <summary>What the log calls this game's own pilot.</summary>
		public const String You = "You";

		private static long startedMs = Environment.TickCount64;

		/// <summary>
		/// A new mission or game: the log starts afresh. Its first line, which says what is being flown, is written
		/// with the first kill or hit, since online the mission isn't known yet when the game is joined.
		/// </summary>
		public static void begin()
		{
			startedMs = Environment.TickCount64;
			CombatLog.begin("");
		}

		/// <summary>What is being flown, for the log's first line.</summary>
		private static String describe()
		{
			String flight = Options.realisticFlight ? "realistic flight" : "classic flight";
			if (Options.isStrikeMission)
			{
				StrikeMissionSpec m = StrikeMission.current;
				String name = m != null && m.name.Length > 0 ? m.name : "unnamed mission";
				String goal = m == null ? "" : ", " + StrikeEditorPresets.goal(m);
				return (StrikeMission.isOnline ? "Co-op strike: " : "Strike mission: ") + name + goal + ", " + flight + ".";
			}
			switch (Options.mode)
			{
				case Options.Modes.mission: return "Story mission.";
				case Options.Modes.deathMatch: return "Death match, " + flight + ".";
				case Options.Modes.racing: return "Race.";
				case Options.Modes.training: return "Training.";
				case Options.Modes.freeForAll: return "Online free-for-all, " + flight + ".";
				case Options.Modes.oneOnOne: return "Online one on one, " + flight + ".";
				case Options.Modes.teamDeath: return "Online team death match, " + flight + ".";
				case Options.Modes.onlineRace: return "Online race.";
			}
			return "Flight.";
		}

		/// <summary>Seconds into the mission. A strike mission's own clock, which stops offline while the game does.</summary>
		private static double seconds
		{
			get
			{
				if (Options.isStrikeMission && StrikeMission.current != null)
					return StrikeMission.elapsedSeconds;
				return Math.Max(0, Environment.TickCount64 - startedMs) / 1000.0;
			}
		}

		/// <summary>
		/// A weapon hit something (Weapons.eventHit, before the damage comes off). Hits the player dealt or took go
		/// in the damage list. Outside strike missions, which count their own (strikeKill), a kill by a pilot goes
		/// in the kill list.
		/// </summary>
		/// <param name="amount">The damage the weapon does; no more than the target has left is written down.</param>
		public static void hit(Projector by, Projector target, int amount, WeaponTypes weapon, bool killed)
		{
			try
			{
				if (by == null || target == null || Options.isRacing || target.damage <= 0)
					return; // already destroyed: the rest of a burst landing on the wreck
				if (target is AircraftCarrier)
				{
					// Weapons shouldn't reach a strike mission's carrier at all, so this line is worth seeing if one does.
					CombatLog.describe(describe());
					CombatLog.carrierDamage(by.isAI ? Common.spokenNameOf(by) : by.isReceiver() ? by.name : You, weaponName(weapon),
						Math.Min(Math.Max(0, amount), target.damage), seconds);
				}
				bool dealt = !by.isAI, taken = !target.isAI;
				if (dealt || taken || killed)
					CombatLog.describe(describe());
				int real = Math.Min(Math.Max(0, amount), target.damage);
				if (dealt || taken)
					CombatLog.damage(dealt, Common.spokenNameOf(dealt ? target : by), weaponName(weapon), real, killed, seconds);
				if (killed && !Options.isStrikeMission && (dealt || by.isReceiver()))
					CombatLog.kill(dealt ? You : by.name, kindOf(target), seconds);
			}
			catch (Exception e)
			{
				// The log must never get in the way of the hit itself.
				System.Diagnostics.Trace.WriteLine("Combat log: " + e.Message);
			}
		}

		/// <summary>A strike mission's enemy was destroyed, here or (<paramref name="pilot"/>) in another pilot's game.</summary>
		public static void strikeKill(String pilot, StrikeMissionSpec.Kind kind)
		{
			CombatLog.describe(describe());
			CombatLog.kill(String.IsNullOrEmpty(pilot) ? You : pilot, StrikeMissionSpec.kindName(kind, false), seconds);
		}

		/// <summary>A strike mission put its carrier in, so the log has a list for it.</summary>
		public static void carrierPlaced()
		{
			CombatLog.carrierPresent();
		}

		/// <summary>An attacker near the carrier took this much off it (StrikeMission.attackCarrier).</summary>
		public static void carrierHit(Projector by, double amount)
		{
			try
			{
				CombatLog.describe(describe());
				CombatLog.carrierDamage(Common.spokenNameOf(by), "", amount, seconds);
			}
			catch (Exception e)
			{
				System.Diagnostics.Trace.WriteLine("Combat log: " + e.Message);
			}
		}

		/// <summary>Something else about the carrier, such as how it was sunk.</summary>
		public static void carrierNote(String note)
		{
			CombatLog.describe(describe());
			CombatLog.carrierNote(note, seconds);
		}

		/// <summary>What kind of thing an object is, without its number: "chopper", or a pilot's call sign.</summary>
		private static String kindOf(Projector p)
		{
			if (Options.isPlayingOnline && p.role != OnlineRole.none && !p.isStrikeCraft)
				return p.name;
			String name = Common.spokenNameOf(p);
			String number = " " + p.listNumber;
			if (p.listNumber > 0 && name.EndsWith(number, StringComparison.Ordinal))
				name = name.Substring(0, name.Length - number.Length);
			return name.ToLowerInvariant();
		}

		/// <summary>A weapon as the log says it, after "with".</summary>
		public static String weaponName(WeaponTypes w)
		{
			switch (w)
			{
				case WeaponTypes.guns: return "guns";
				case WeaponTypes.missile: return "a missile";
				case WeaponTypes.laserCannonSystem: return "the laser cannon";
				case WeaponTypes.cruiseMissile: return "a cruise missile";
				case WeaponTypes.samMissile: return "a SAM missile";
				case WeaponTypes.explosiveMissile: return "an explosive missile";
				case WeaponTypes.missileInterceptor: return "an interceptor";
				case WeaponTypes.tankMissile: return "a tank shell";
				case WeaponTypes.battleShipGuns: return "battleship guns";
			}
			return "";
		}

		// ---- The viewer. ----

		/// <summary>The combat log, from the main menu or the hangar.</summary>
		public static void show()
		{
			if (CombatLog.isEmpty)
			{
				SapiSpeech.speak("The combat log is empty. It fills up as you fly a mission, and starts afresh with the next one.", SapiSpeech.SpeakFlag.interruptable);
				return;
			}
			int pos = 0;
			while (true)
			{
				int kills = 0;
				foreach (KeyValuePair<String, int> k in CombatLog.killers())
					kills += k.Value;
				List<String> items = new List<String> {
					"Kills: " + kills,
					"Damage dealt: " + CombatLog.totalDamage(true),
					"Damage taken: " + CombatLog.totalDamage(false),
					"All damage, dealt and taken"
				};
				if (CombatLog.hasCarrier) // only in a mission with a carrier
					items.Add("Carrier: " + CombatLog.totalCarrierDamage + " damage taken");
				int c = Common.GenerateMenu("Combat log. " + CombatLog.header, items.ToArray(), pos);
				if (c < 0)
					return;
				pos = c;
				switch (c)
				{
					case 0: showKills(); break;
					case 1: showList("Damage dealt, latest first.", CombatLog.damageLines(CombatLog.DamageView.dealt), "You haven't hit anything."); break;
					case 2: showList("Damage taken, latest first.", CombatLog.damageLines(CombatLog.DamageView.taken), "Nothing has hit you."); break;
					case 3: showList("All damage, latest first.", CombatLog.damageLines(CombatLog.DamageView.both), "No damage dealt or taken."); break;
					case 4: showCarrier(); break;
				}
			}
		}

		private static void showKills()
		{
			List<KeyValuePair<String, int>> who = CombatLog.killers();
			if (who.Count == 0)
			{
				SapiSpeech.speak("No kills.", SapiSpeech.SpeakFlag.interruptable);
				return;
			}
			List<String> items = new List<String> { CombatLog.header };
			foreach (KeyValuePair<String, int> k in who)
				items.Add(k.Key + ": " + k.Value + (k.Value == 1 ? " kill" : " kills"));
			int pos = 1;
			while (true)
			{
				int c = Common.GenerateMenu("Kills, most first. Choose a pilot for what they destroyed.", items.ToArray(), pos);
				if (c < 0)
					return;
				pos = c;
				if (c == 0)
					continue; // the line about the mission
				String pilot = who[c - 1].Key;
				List<String> lines = new List<String> { CombatLog.header };
				lines.AddRange(CombatLog.killLines(pilot));
				lines.Add("In order, latest first:");
				lines.AddRange(CombatLog.killTimes(pilot));
				Common.GenerateMenu(pilot + ": " + who[c - 1].Value + (who[c - 1].Value == 1 ? " kill." : " kills."), lines.ToArray(), 1);
			}
		}

		private static void showCarrier()
		{
			List<String> events = CombatLog.carrierLines();
			if (events.Count == 0)
			{
				SapiSpeech.speak("Nothing has hit the carrier.", SapiSpeech.SpeakFlag.interruptable);
				return;
			}
			List<String> lines = new List<String> { CombatLog.header };
			List<String> attackers = CombatLog.carrierAttackers();
			if (attackers.Count > 0)
			{
				lines.Add("Damage by attacker, most first:");
				lines.AddRange(attackers);
			}
			lines.Add("In order, latest first:");
			lines.AddRange(events);
			Common.GenerateMenu("The carrier: " + CombatLog.totalCarrierDamage + " damage taken.", lines.ToArray(), 1);
		}

		private static void showList(String title, List<String> lines, String none)
		{
			if (lines.Count == 0)
			{
				SapiSpeech.speak(none, SapiSpeech.SpeakFlag.interruptable);
				return;
			}
			lines.Insert(0, CombatLog.header);
			Common.GenerateMenu(title, lines.ToArray(), 1);
		}
	}
}
