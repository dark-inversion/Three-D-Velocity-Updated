/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Added Dec 2026 (forum request): lock list filters (apostrophe for side, semicolon for air or surface, with Shift
* to go back) and stepping through the list with K and Shift+K, nearest first, without pausing the game.
* Changes (Dec 30 2026, co-op allies): the aircraft of a co-op strike aren't taken for bots.
*/
using System;
using System.Collections.Generic;
using BPCSharedComponent.VectorCalculation;

namespace TDV
{
	public partial class Aircraft
	{
		// Filters belong to the player's jet, so every new game starts with them off.
		private LockSide lockSide = LockSide.all;
		private LockKind lockKind = LockKind.all;

		/// <summary>
		/// Free for all and online death match have no teams, so the side filter picks pilots or computer jets there.
		/// </summary>
		private static bool lockByPilots
		{
			get { return Options.mode == Options.Modes.freeForAll || Options.mode == Options.Modes.oneOnOne; }
		}

		/// <summary>True for things on our side: team mates, the other pilots in a co-op strike, and our carrier, refueler and the like.</summary>
		private bool isAllyOf(Projector p)
		{
			if (Options.mode == Options.Modes.teamDeath)
				return p is Aircraft && p.team == team;
			if (Options.mode == Options.Modes.onlineStrike)
				return !StrikeMission.isMissionEnemy(p);
			if (Options.isPlayingOnline)
				return false; // free for all and death match: everyone is fair game
			return p is AircraftCarrier || p is MidAirRefueler || p is LandingBeacon || p is Island
				|| (p is MissionObjectBase m && m.isAllied);
		}

		private LockCandidate lockCandidate(Projector p)
		{
			bool air = p is Aircraft || p is MidAirRefueler;
			return new LockCandidate
			{
				isAir = air,
				isAlly = isAllyOf(p),
				isPlayer = p is Aircraft && Options.isPlayingOnline && !p.isBot() && !p.isAI,
				isBot = p is Aircraft && !p.isStrikeCraft && (p.isBot() || (p.isAI && !Options.isPlayingOnline))
			};
		}

		/// <summary>The objects in radar range that pass the filters, nearest first; never null.</summary>
		private List<Projector> filteredLockList()
		{
			List<Projector> all = Interaction.getObjectsInRange(this, weapon.radarRange, Interaction.RangeFlag.existing, true);
			List<Projector> keep = new List<Projector>();
			if (all == null)
				return keep;
			bool pilots = lockByPilots;
			foreach (Projector p in all)
			{
				if (p.showInList && !hidesFromRadar(p) && LockFilters.matches(lockCandidate(p), lockSide, lockKind, pilots))
					keep.Add(p);
			}
			return keep;
		}

		/// <summary>True for a realistic chopper lying in wait, too low for radar until the player is close.</summary>
		private bool hidesFromRadar(Projector p)
		{
			return p is Chopper c && c.isHiding && Degrees.getDistanceBetween(x, y, c.x, c.y) > ChopperTactics.HiddenRadarMiles;
		}

		/// <summary>What "No air enemies in range" and the like say, for the current filters.</summary>
		private String nothingToLock()
		{
			return LockFilters.nothingInRange(lockSide, lockKind, lockByPilots);
		}

		/// <summary>The radar beep L makes, so K, Shift+K and the filter keys sound the same (Cory's request).</summary>
		private void lockKeyBeep()
		{
			playCockpitSound(radarSound, "rad.wav");
		}

		private void cycleLockSide(bool forward)
		{
			lockKeyBeep();
			lockSide = LockFilters.nextSide(LockFilters.effectiveSide(lockSide, lockByPilots), lockByPilots, forward);
			speakInCockpit(LockFilters.describeSide(lockSide), SapiSpeech.SpeakFlag.interruptableButStop);
		}

		private void cycleLockKind(bool forward)
		{
			lockKeyBeep();
			lockKind = LockFilters.nextKind(lockKind, forward);
			speakInCockpit(LockFilters.describeKind(lockKind), SapiSpeech.SpeakFlag.interruptableButStop);
		}

		/// <summary>
		/// Locks on to the next target in the filtered list (K) or the one before (Shift+K), and says which it is,
		/// such as "2. Fighter 1 at 3 o'clock, 4 miles". Returns true if the lock changed, so it can go to the server.
		/// </summary>
		private bool stepLock(bool forward)
		{
			lockKeyBeep();
			if (isOnRunway)
				return false;
			// The landing beacon, a carrier landing and a refueler call hold their own lock, as with the L key.
			if (weapon.isValidLock())
			{
				Projector held = weapon.getLockedTarget();
				if ((Mission.landingBeacon != null && held.Equals(Mission.landingBeacon)) || landingOnCarrier || callingRefueler)
					return false;
			}
			List<Projector> list = filteredLockList();
			if (list.Count == 0)
			{
				speakInCockpit(nothingToLock(), SapiSpeech.SpeakFlag.interruptableButStop);
				return false;
			}
			int current = -1;
			if (weapon.isValidLock())
			{
				Projector held = weapon.getLockedTarget();
				current = list.FindIndex(p => p.Equals(held));
			}
			int next = LockFilters.step(current, list.Count, forward);
			Projector target = list[next];
			weapon.lockIndex = target.id;
			speakLockEntry(next, target);
			return true;
		}

		private void speakLockEntry(int position, Projector target)
		{
			RelativePosition pos = getPosition(target);
			Common.executeSvOrSr(() =>
			{
				// The radar's number recordings, as in the L list. The others have no "point", which a distance such as
				// 21.5 miles needs, and looking for it crashed the game (forum report). This also stops earlier speech.
				SelfVoice.setPathTo("n");
				SelfVoice.NLS("#" + (position + 1) + "&" + Common.recordedNameOf(target) + "&" + pos, true, true);
			}, () =>
			{
				pos.sapiMode = true;
				speakInCockpit(LockFilters.numbered(position, Common.spokenNameOf(target) + " " + pos),
					SapiSpeech.SpeakFlag.interruptableButStop);
			}, Options.isPlayingOnline ? Options.VoiceModes.screenReader : Options.statusVoiceMode);
		}
	}
}
