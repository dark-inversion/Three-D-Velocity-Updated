/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*
* Added Dec 2026 (forum request): the squad menu (S), which commands every ally of a strike mission, and
* the dispatch menu (D), which commands one or some of them. Moved out of AircraftAlly.cs on Dec 30 2026.
* Changes (Dec 30 2026, forum request): in a co-op strike one pilot gives the orders, and can choose who takes over from them.
*/
using System;
using System.Collections.Generic;
using System.Threading;
using BPCSharedComponent.Input;
using BPCSharedComponent.VectorCalculation;

namespace TDV
{
	public partial class Aircraft
	{
		/// <summary>
		/// The squad menu (S), or with dispatch the dispatch menu (D), which asks first which allies the orders are for. The
		/// game waits while it's open.
		/// </summary>
		private void commandMenu(bool dispatch)
		{
			if (!Options.isStrikeMission)
				return; // the key does nothing in other games
			if (StrikeMission.isOnline && !StrikeMission.isShared)
			{
				speakInCockpit("This mission has no allies to command.", SapiSpeech.SpeakFlag.interruptable);
				return;
			}
			if (!StrikeMission.hasAllies)
			{
				if (StrikeMission.current != null && StrikeMission.current.allyCount == 0 && StrikeMission.current.alliedGroundCount > 0)
				{
					speakInCockpit("Your ground units and ships fight on their own. This mission has no allied fighters or choppers to command.", SapiSpeech.SpeakFlag.interruptable);
					return;
				}
				speakInCockpit(StrikeMission.current != null && StrikeMission.current.allyCount > 0 ? "You have no allies left to command." : "This mission has no allies to command.",
					SapiSpeech.SpeakFlag.interruptable);
				return;
			}
			pauseInput();
			Interaction.stopAndMute(false);
			String said = null;
			try
			{
				List<Aircraft> squad = StrikeMission.livingAllies();
				if (!StrikeMission.leadsSquad)
					hearAboutSquad(squad);
				else
					said = dispatch ? dispatchOrders(squad) : squadOrders($"Squad menu. {(squad.Count == 1 ? "1 ally" : squad.Count + " allies")}.", squad, StrikeMission.isShared);
			}
			finally
			{
				while (DXInput.isKeyHeldDown(Key.Escape) || DXInput.isKeyHeldDown(Key.Return) || DXInput.isJSButtonHeldDown())
					Thread.Sleep(10);
				Interaction.resumeAndUnmute();
				resumeInput();
				if (said != null)
					speakInCockpit(said, SapiSpeech.SpeakFlag.interruptable);
			}
		}

		/// <summary>For a pilot who doesn't lead the squad: who does, and how the allies are doing.</summary>
		private void hearAboutSquad(List<Aircraft> squad)
		{
			String second = StrikeMission.secondInCommand;
			Common.GenerateMenu(StrikeMission.otherLeader + " leads the squad and gives your allies their orders."
				+ (second == null ? "" : " " + (second == name ? "You're" : second + " is") + " second in command."), squad.ConvertAll(allyLine).ToArray());
		}

		/// <summary>Chooses which pilot leads the squad if this one leaves or can't come back. Returns what to say, or null.</summary>
		private String chooseSecond()
		{
			List<KeyValuePair<String, String>> pilots = StrikeMission.otherPilotNames();
			List<String> items = new List<String> { "Whoever joined first after you" };
			items.AddRange(pilots.ConvertAll(p => p.Value));
			int c = Common.GenerateMenu("Who leads the squad if you leave, or are shot down for good?", items.ToArray(),
				Math.Max(0, items.IndexOf(StrikeMission.secondInCommand ?? "")));
			if (c < 0)
				return null;
			StrikeMission.chooseSecond(c == 0 ? "" : pilots[c - 1].Key);
			return c == 0 ? "Whoever joined first after you leads the squad next." : pilots[c - 1].Value + " is second in command.";
		}

		/// <summary>Asks which allies to command, then what they do. Returns what to say, or null if the player backed out.</summary>
		private String dispatchOrders(List<Aircraft> squad)
		{
			bool[] picked = new bool[squad.Count];
			String how = squad.Count == 1 ? "" : PhoneEditing.on ? " Double tap to command one, or tap with two fingers to select several first."
				: " Press Enter to command one, or Space to select several first.";
			int at = 0;
			while (true)
			{
				at = Common.GeneratePickMenu("Dispatch menu." + how, squad.ConvertAll(allyLine).ToArray(), at, picked);
				if (at < 0)
					return null;
				List<Aircraft> chosen = squad.FindAll(a => picked[squad.IndexOf(a)]);
				if (chosen.Count == 0)
					chosen.Add(squad[at]);
				String said = squadOrders("Orders for " + (chosen.Count == 1 ? Common.spokenNameOf(chosen[0]) : chosen.Count + " allies") + ".", chosen);
				if (said != null)
					return said;
			}
		}

		/// <summary>An ally in the dispatch menu: its name, what it's doing, where it is and how it's holding up.</summary>
		private String allyLine(Aircraft a)
		{
			String s = Common.spokenNameOf(a) + ", " + a.squadDoing();
			if (!a.isAllyOnGround)
				s += ", course " + Degrees.GetDegreesBetween(x, y, a.x, a.y) + ", " + StrikeEditorPresets.miles((float)Math.Round(Degrees.getDistanceBetween(x, y, a.x, a.y), 1));
			int missiles = a.weapon.ammunitionFor(WeaponTypes.missile);
			return s + ", health " + a.getHealthPercent() + " percent"
				+ (a.allyUnarmed ? ", out of ammunition" : missiles == 0 ? ", guns only" : ", " + missiles + (missiles == 1 ? " missile" : " missiles"));
		}

		/// <summary>What this ally is doing, in a few words.</summary>
		public String squadDoing()
		{
			if (allyOnGround)
			{
				String where = allyOnCarrier ? "on the carrier" : "on the runway";
				return allyServiceTicks > 0 ? "being rearmed on the carrier" : allyAwaitsOrder ? where : "about to take off";
			}
			if (isOnRunway)
				return "taking off";
			if (allyErrand != AllyErrand.none)
				return allyErrand == AllyErrand.rearm ? "on its way to rearm" : "on its way to land";
			if (allyWithdrawn)
				return "following " + (StrikeMission.otherLeader ?? "you");
			Projector target = allyAttacking == null ? null : Interaction.objectAt(allyAttacking);
			if (target != null)
				return "attacking " + Common.spokenNameOf(target);
			switch (allyOrder)
			{
				case SquadOrders.Order.formUp: return "following " + (allyLeader == null ? StrikeMission.otherLeader ?? "you" : Common.spokenNameOf(allyLeader));
				case SquadOrders.Order.seekGround: return "looking for ground targets";
				case SquadOrders.Order.seekSurface: return "looking for battleships";
				case SquadOrders.Order.seekAll: return "looking for targets";
				default: return "patrolling";
			}
		}

		/// <summary>The menu of orders for these allies. Allies waiting on the ground only take off, and the others do the rest.</summary>
		private String squadOrders(String title, List<Aircraft> squad, bool withSecond = false)
		{
			List<Aircraft> waiting = squad.FindAll(a => a.awaitsTakeoff), ready = squad.FindAll(a => !a.awaitsTakeoff);
			List<String> items = new List<String>();
			List<Func<String>> orders = new List<Func<String>>();
			void add(String item, Func<String> order)
			{
				items.Add(item);
				orders.Add(order);
			}
			if (waiting.Count > 0)
				add("Take off: patrol " + StrikeEditorPresets.miles(SquadOrders.DefaultPatrolMiles) + " around where they take off" + (ready.Count > 0 ? ". For the " + waiting.Count + " on the ground" : ""),
					() => squadTakeOff(waiting));
			if (ready.Count > 0)
			{
				add("Form up: follow you or another ally, and only fight back", () => squadFormUp(ready));
				add("Kill order: attack one target", () => squadKill(ready));
				add("Patrol a sector", () => squadPatrol(ready));
				add("Ground sweep: find and destroy SAM batteries, guard towers, radar stations and tanks", () => squadSweep(ready));
				if (StrikeMission.missionCarrier != null)
				{
					add("Repair and rearm: land on the carrier, then go back to what they were doing", () => squadRearm(ready));
					add("Retreat and land: leave any fight, land on the carrier and wait there", () => squadLand(ready));
				}
			}
			if (withSecond)
				add("Second in command: " + (StrikeMission.secondInCommand ?? "whoever joined first after you"), chooseSecond);
			int at = 0;
			while (true)
			{
				at = Common.GenerateMenu(title, items.ToArray(), at);
				if (at < 0)
					return null;
				String said = orders[at]();
				if (said != null)
					return said;
			}
		}

		private static String alliesAre(List<Aircraft> squad)
		{
			return SquadOrders.alliesAre(squad.Count, Common.spokenNameOf(squad[0]), StrikeMission.livingAllies().Count);
		}

		private static void sendOrder(SquadLink.Command c, List<Aircraft> squad, System.Action<SquadLink.Order> more = null)
		{
			SquadLink.Order o = new SquadLink.Order { command = c, allies = squad.ConvertAll(a => a.squadNumber) };
			more?.Invoke(o);
			StrikeMission.giveOrder(o);
		}

		// Each asks for the rest of an order and gives it. They return what to say, or null to go back to the menu.

		private String squadTakeOff(List<Aircraft> squad)
		{
			sendOrder(SquadLink.Command.takeOff, squad);
			return alliesAre(squad) + " taking off.";
		}

		private String squadFormUp(List<Aircraft> squad)
		{
			// Anyone in the air can be followed, except by itself.
			List<Aircraft> leaders = StrikeMission.livingAllies().FindAll(a => !a.isAllyOnGround && !(squad.Count == 1 && ReferenceEquals(a, squad[0])));
			Aircraft on = null;
			if (leaders.Count > 0)
			{
				List<String> items = new List<String> { "You, the squad leader" };
				foreach (Aircraft a in leaders)
					items.Add(Common.spokenNameOf(a));
				int who = Common.GenerateMenu("Form up on whom?", items.ToArray());
				if (who < 0)
					return null;
				on = who == 0 ? null : leaders[who - 1];
			}
			List<Aircraft> followers = squad.FindAll(a => !ReferenceEquals(a, on));
			sendOrder(SquadLink.Command.formUp, followers, o => o.on = on == null ? 0 : on.squadNumber);
			return alliesAre(followers) + " forming up on " + (on == null ? "you" : Common.spokenNameOf(on))
				+ (on == null && isLanded() ? ". They'll circle here until you take off." : ".");
		}

		/// <summary>What to say if none of these allies has anything to fire, or null. Leaves only the armed ones in the list.</summary>
		private static String keepArmed(List<Aircraft> squad, out String rest)
		{
			int before = squad.Count;
			squad.RemoveAll(a => a.isUnarmed);
			int out_ = before - squad.Count;
			rest = out_ == 0 ? "" : out_ == 1 ? " One more is out of ammunition and stays out of it." : " " + out_ + " more are out of ammunition and stay out of it.";
			return squad.Count > 0 ? null : (before == 1 ? "It's" : "They're all") + " out of ammunition, and can't attack"
				+ (StrikeMission.missionCarrier != null ? " until rearmed on the carrier." : ".");
		}

		private String squadKill(List<Aircraft> ready)
		{
			List<Aircraft> squad = new List<Aircraft>(ready);
			String none = keepArmed(squad, out String rest);
			if (none != null)
				return none;
			List<Projector> targets = StrikeMission.enemiesNearestFirst(x, y);
			if (targets.Count == 0)
				return "There are no enemies in the area now.";
			int at = 0;
			String[] items = new String[targets.Count];
			for (int i = 0; i < items.Length; i++)
			{
				if (weapon.isValidLock() && ReferenceEquals(weapon.getLockedTarget(), targets[i]))
					at = i; // the one the player has locked on to
				items[i] = LockFilters.numbered(i, Common.spokenNameOf(targets[i]) + ", course " + Degrees.GetDegreesBetween(x, y, targets[i].x, targets[i].y)
					+ ", " + StrikeEditorPresets.miles((float)Math.Round(Degrees.getDistanceBetween(x, y, targets[i].x, targets[i].y), 1)));
			}
			int c = Common.GenerateMenu("Attack which target?", items, at);
			if (c < 0)
				return null;
			int victim = StrikeMission.enemyNumber(targets[c].id);
			if (victim < 0)
				return "It's already destroyed.";
			sendOrder(SquadLink.Command.kill, squad, o => o.victim = victim);
			return alliesAre(squad) + " attacking " + Common.spokenNameOf(targets[c]) + "." + rest;
		}

		private String squadPatrol(List<Aircraft> squad)
		{
			String typed = null;
			if (PhoneEditing.on && !PhoneEditing.pickSector(out typed))
				return null;
			if (typed == null)
			{
				SapiSpeech.speak("Type the sector to patrol, such as C12.", SapiSpeech.SpeakFlag.interruptable);
				typed = Common.mainGUI.receiveInput("", false, "Sector to patrol, such as C12");
				if (typed == null || Common.mainGUI.inputCanceled || typed.Trim().Length == 0)
					return null;
			}
			StrikeMissionSpec.Placement where = new StrikeMissionSpec.Placement();
			float cx, cy;
			if (!where.setSector(typed) || !SectorMath.tryParseCenter(where.sector, out cx, out cy))
			{
				SapiSpeech.speak(typed.Trim() + " isn't a sector on the map.", SapiSpeech.SpeakFlag.interruptable);
				return null;
			}
			int r = Common.GenerateMenu("How far around it?", Array.ConvertAll(StrikeEditorPresets.AllyPatrols, StrikeEditorPresets.miles));
			if (r < 0)
				return null;
			sendOrder(SquadLink.Command.patrol, squad, o =>
			{
				o.x = cx;
				o.y = cy;
				o.radius = StrikeEditorPresets.AllyPatrols[r];
			});
			return alliesAre(squad) + " patrolling " + StrikeEditorPresets.miles(StrikeEditorPresets.AllyPatrols[r])
				+ " around sector " + StrikeMissionSpec.sectorSpoken(where.sector) + ".";
		}

		private String squadSweep(List<Aircraft> ready)
		{
			int n = StrikeMission.groundTargetsLeft();
			if (n == 0)
				return "There are no ground targets in the area now.";
			List<Aircraft> squad = new List<Aircraft>(ready);
			String none = keepArmed(squad, out String rest);
			if (none != null)
				return none;
			sendOrder(SquadLink.Command.sweep, squad);
			return alliesAre(squad) + " sweeping for ground targets. There " + (n == 1 ? "is 1." : "are " + n + ".") + rest;
		}

		private String squadRearm(List<Aircraft> squad)
		{
			sendOrder(SquadLink.Command.rearm, squad);
			return alliesAre(squad) + " going to the carrier to repair and rearm.";
		}

		private String squadLand(List<Aircraft> squad)
		{
			sendOrder(SquadLink.Command.land, squad);
			return alliesAre(squad) + " retreating to the carrier, to land and wait there.";
		}
	}
}
