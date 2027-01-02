/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*
* Added in 2026: selectable jet types. Each jet is a preset (flight numbers, top speed, toughness, weapons, engine
* pitch and a spoken description) applied to the player's jet; computer jets always fly the original jet.
* No game state here, so the tests and the server can use this file on its own.
* Changes (2026): withJet and inJet put a pilot's jet after their name.
* Changes (2026, forum report): top speeds are also said in knots, as the speed key says them.
* Changes (Dec 29 2026, forum request): byWord, for the jets fighters fly in strike mission files.
* Changes (Dec 2026, forum request): the A-10 carries 16 missiles and no cruise missiles (it had 4 and 8).
* Changes (Jan 2 2027, player request): the heavy bomber.
*/
using System;
using System.Collections.Generic;

namespace TDV
{
	/// <summary>One selectable jet type.</summary>
	public sealed class Jet
	{
		/// <summary>Saved in settings and sent online. Never reuse or renumber.</summary>
		public byte Id;
		/// <summary>Full spoken name, such as "F-15 Eagle".</summary>
		public String Name;
		/// <summary>A few words for the jet list, such as "heavy air superiority fighter".</summary>
		public String Summary;
		/// <summary>Spoken when the jet is picked: what it's good and bad at.</summary>
		public String Description;
		public Airframe Airframe = Airframe.Standard;
		/// <summary>Top speed in mph with the gear up and afterburner lit (classic and realistic flight).</summary>
		public float TopSpeed = 1500f;
		/// <summary>Classic flight: engine speed is multiplied by this, so a stronger jet cruises and peaks faster.</summary>
		public float ClassicPower = 1f;
		/// <summary>Classic flight: how quickly speed builds (the original jet's 30).</summary>
		public byte ClassicAcceleration = 30;
		/// <summary>Damage points are multiplied by this: 2 takes twice as many hits.</summary>
		public float Toughness = 1f;
		/// <summary>
		/// The jet's part of its engine sound's file name: with "f15", its engine is s/e1-f15.wav when you fly it and
		/// s/a_e1-f15.wav when you hear someone else fly it. Without a file the shared e1.wav or a_e1.wav is used.
		/// </summary>
		public String SoundName = "f16";
		/// <summary>The shared engine sound is pitched up (positive) or down by this many semitones. Not used for a jet's own engine sound.</summary>
		public float EngineSemitones = 0f;
		/// <summary>The same for the rumble heard with it from outside, which is the louder of the two.</summary>
		public float RumbleSemitones = 0f;
		public bool HasAfterburner = true;
		/// <summary>True if this jet has to be unlocked before it can be flown; UnlockHint says how.</summary>
		public bool NeedsUnlock;
		public String UnlockHint = "";
		// Weapons carried at takeoff and after rearming. Add-ons from online servers still add to cruise missiles and interceptors.
		public int Guns = 7000, Missiles = 8, LaserCannon = 20, CruiseMissiles = 4, Interceptors = 2;

		public bool isOriginal
		{
			get { return Id == Jets.OriginalId; }
		}

		/// <summary>The short name said after a pilot's name, such as "F-15": the first word of the full name.</summary>
		public String ShortName
		{
			get { return Name.Split(' ')[0]; }
		}

		/// <summary>The figures players care about, in words, for the jet menu.</summary>
		public String statsText()
		{
			String toughness = Toughness >= 1.9f ? "very tough" : Toughness >= 1.15f ? "tough" : Toughness <= 0.75f ? "fragile" : Toughness < 0.95f ? "light armor" : "standard armor";
			// The speed key says knots, so the top speed is said in both.
			return String.Format("Top speed {0} miles per hour, {6} knots{1}. {2}. {3} missiles, {4} cruise missiles, {5} rounds for the guns.",
				(int)TopSpeed, HasAfterburner ? "" : ", no afterburner", toughness, Missiles, CruiseMissiles, Guns, (int)Math.Round(TopSpeed * 0.868976242f));
		}

		public override String ToString()
		{
			return Name;
		}
	}

	/// <summary>The jet catalogue.</summary>
	public static partial class Jets
	{
		public const byte OriginalId = 0;

		public static readonly Jet Original = new Jet
		{
			Id = OriginalId,
			Name = "F-16 Fighting Falcon",
			Summary = "the original 3D Velocity jet, good at everything",
			Description = "The jet 3D Velocity has always had. A balanced all-rounder: nothing changes from how the game has always played.",
		};

		public static readonly Jet F15 = new Jet
		{
			Id = 1,
			Name = "F-15 Eagle",
			SoundName = "f15",
			Summary = "heavy air superiority fighter",
			Description = "A big twin-engine dogfighter built to rule the sky. Fast, tough and carries extra air-to-air missiles, but only two cruise missiles for ground targets.",
			Airframe = new Airframe
			{
				EmptyWeight = 28000f,
				LoadScale = 0.9f,
				WingArea = 608f,
				MaxLiftClean = 1.6f,
				MaxLiftGearDown = 2.0f,
				MaxG = 9f,
				MilitaryThrust = 29200f,
				AfterburnerThrust = 47500f
			},
			TopSpeed = 1650f,
			ClassicPower = 1.1f,
			ClassicAcceleration = 32,
			Toughness = 1.2f,
			EngineSemitones = -1.5f,
			Missiles = 10,
			CruiseMissiles = 2,
		};

		public static readonly Jet Su27 = new Jet
		{
			Id = 2,
			Name = "Su-27 Flanker",
			SoundName = "su27",
			Summary = "agile long-range Russian fighter",
			Description = "A large Russian twin-engine fighter. Its big wing turns tighter and keeps lift at slower speeds than the F-15, and it carries extra missiles and gun rounds. Heavier to accelerate than the F-15.",
			Airframe = new Airframe
			{
				EmptyWeight = 36100f,
				LoadScale = 1f,
				WingArea = 667f,
				MaxLiftClean = 1.9f,
				MaxLiftGearDown = 2.2f,
				MaxG = 9f,
				MilitaryThrust = 33500f,
				AfterburnerThrust = 55100f
			},
			TopSpeed = 1550f,
			ClassicPower = 1.03f,
			ClassicAcceleration = 30,
			Toughness = 1.2f,
			EngineSemitones = -2.5f,
			Guns = 7500,
			Missiles = 10,
			CruiseMissiles = 2,
		};

		public static readonly Jet A10 = new Jet
		{
			Id = 3,
			Name = "A-10 Thunderbolt 2",
			SoundName = "a10",
			Summary = "slow, very tough ground attack jet",
			Description = "The Warthog: a slow, straight-winged ground attack jet with no afterburner and a top speed of 450 miles per hour (390 knots). It takes twice the damage of the original jet, carries a huge gun, and has sixteen missiles, twice the original jet's, for clearing ground targets, but no cruise missiles. Fighters will outrun it, but it turns tightly at low speed.",
			Airframe = new Airframe
			{
				EmptyWeight = 24959f,
				LoadScale = 0.6f,
				WingArea = 506f,
				MaxLiftClean = 1.9f,
				MaxLiftGearDown = 2.3f,
				MaxG = 7.33f,
				MilitaryThrust = 18130f,
				AfterburnerThrust = 18130f
			},
			TopSpeed = 450f,
			ClassicPower = 1f,
			ClassicAcceleration = 18,
			Toughness = 2f,
			EngineSemitones = 3f,
			HasAfterburner = false,
			Guns = 12000,
			Missiles = 16,
			CruiseMissiles = 0,
		};

		public static readonly Jet F22 = new Jet
		{
			Id = 4,
			Name = "F-22 Raptor",
			SoundName = "f22",
			Summary = "powerful modern stealth fighter",
			Description = "A modern fighter with the strongest engines in the game. It accelerates hardest, climbs best and can fly faster than sound without the afterburner when realistic flight is on. It carries fewer gun rounds and only two cruise missiles.",
			Airframe = new Airframe
			{
				EmptyWeight = 43340f,
				LoadScale = 0.8f,
				WingArea = 840f,
				MaxLiftClean = 1.8f,
				MaxLiftGearDown = 2.1f,
				MaxG = 9f,
				MilitaryThrust = 52000f,
				AfterburnerThrust = 70000f
			},
			TopSpeed = 1500f,
			ClassicPower = 1f,
			ClassicAcceleration = 38,
			Toughness = 1.1f,
			EngineSemitones = -3f,
			Guns = 6000,
			Missiles = 8,
			CruiseMissiles = 2,
		};

		public static readonly Jet Gripen = new Jet
		{
			Id = 5,
			Name = "Gripen",
			SoundName = "gripen",
			Summary = "small, nimble Swedish fighter",
			Description = "A small, light single-engine fighter from Sweden. Quick to turn and to speed up, but it takes less damage, carries six missiles, and its top speed is a little lower than the bigger jets.",
			Airframe = new Airframe
			{
				EmptyWeight = 15000f,
				LoadScale = 0.3f,
				WingArea = 323f,
				MaxLiftClean = 1.7f,
				MaxLiftGearDown = 2.1f,
				MaxG = 9f,
				MilitaryThrust = 12100f,
				AfterburnerThrust = 18100f
			},
			TopSpeed = 1370f,
			ClassicPower = 0.92f,
			ClassicAcceleration = 34,
			Toughness = 0.85f,
			EngineSemitones = 1.5f,
			Guns = 6000,
			Missiles = 6,
			CruiseMissiles = 4,
		};

		/// <summary>Kills in a server's saved stats that unlock the X-29 on that server.</summary>
		public const int X29OnlineKills = 25;

		public static readonly Jet X29 = new Jet
		{
			Id = 6,
			Name = "X-29",
			SoundName = "x29",
			Summary = "experimental forward-swept wing jet",
			Description = "A one-off research jet with its wings swept forward. It turns tighter and stays flying at lower speeds than anything else, but it's fragile, tops out at 1100 miles per hour (955 knots), carries only four missiles and no cruise missiles.",
			NeedsUnlock = true,
			UnlockHint = "Finish the story mission in Mission mode to unlock it for flying offline, or shoot down " + X29OnlineKills + " pilots on a server, counted in your stats there, to unlock it on that server.",
			Airframe = new Airframe
			{
				EmptyWeight = 13800f,
				LoadScale = 0.15f,
				WingArea = 188.8f,
				MaxLiftClean = 2.5f,
				MaxLiftGearDown = 2.8f,
				MaxG = 9f,
				MilitaryThrust = 10500f,
				AfterburnerThrust = 16000f
			},
			TopSpeed = 1100f,
			ClassicPower = 0.73f,
			ClassicAcceleration = 34,
			Toughness = 0.7f,
			EngineSemitones = 2.5f,
			Guns = 5000,
			Missiles = 4,
			CruiseMissiles = 0,
		};

		/// <summary>
		/// The enemy's heavy bomber in a strike mission. Not for players, so it isn't in the list. Its engine and rumble are both 5 semitones
		/// lower than a fighter's (Cory's choice from samples, Jan 2027). It flies like the A-10.
		/// </summary>
		public static readonly Jet HeavyBomber = new Jet
		{
			Id = 200,
			Name = "Heavy Bomber",
			SoundName = "bomber",
			Airframe = A10.Airframe,
			TopSpeed = 400f,
			ClassicAcceleration = 15,
			Toughness = 2.1f,
			EngineSemitones = -5f,
			RumbleSemitones = -5f,
			HasAfterburner = false,
			Missiles = 0,
			CruiseMissiles = 16,
			Interceptors = 0,
		};

		private static readonly Jet[] all = { Original, F15, Su27, A10, F22, Gripen, X29 };

		/// <summary>Every jet, in menu order.</summary>
		public static IList<Jet> All
		{
			get { return Array.AsReadOnly(all); }
		}

		/// <summary>The jet with this id, or null if there is none (an id from a newer game, or a bad packet).</summary>
		public static Jet find(byte id)
		{
			foreach (Jet j in all)
				if (j.Id == id)
					return j;
			return null;
		}

		/// <summary>
		/// The jet a strike mission file names, such as "su27" or "Su-27", or null if there is none. toText writes the
		/// SoundName, so that must never change either.
		/// </summary>
		public static Jet byWord(String word)
		{
			String w = (word ?? "").Replace("-", "").Trim();
			foreach (Jet j in all)
				if (w.Equals(j.SoundName, StringComparison.OrdinalIgnoreCase))
					return j;
			return null;
		}

		/// <summary>The words byWord knows, for messages: "f16, f15, su27 ...".</summary>
		public static String words()
		{
			return String.Join(", ", Array.ConvertAll(all, j => j.SoundName));
		}

		/// <summary>
		/// True if a player with these server stats may fly the jet on that server. The server decides this from its own
		/// saved stats, so it can't be faked from the game. Guests' stats aren't kept, so they only get the open jets.
		/// </summary>
		public static bool unlockedOnline(Jet jet, int kills, bool guest)
		{
			if (jet == null)
				return false;
			if (!jet.NeedsUnlock)
				return true;
			return !guest && jet == X29 && kills >= X29OnlineKills;
		}

		/// <summary>A pilot's name with their jet, for lists: "Dana, F-15". Just the name if the jet isn't known (null).</summary>
		public static String withJet(String name, Jet jet)
		{
			return jet == null ? name : name + ", " + jet.ShortName;
		}

		/// <summary>A pilot's name with their jet, inside a sentence: "Dana in the F-15". Just the name if the jet isn't known (null).</summary>
		public static String inJet(String name, Jet jet)
		{
			return jet == null ? name : name + " in the " + jet.ShortName;
		}

		/// <summary>The jet with this id, or the original jet if there is none.</summary>
		public static Jet byId(byte id)
		{
			return find(id) ?? Original;
		}
	}
}
