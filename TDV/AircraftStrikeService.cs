/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Added Dec 2026 (forum request): strike missions can let pilots call a mid-air refueler and land on the carrier
* to rearm and repair (F, as in the story). Offline it is the story's own refuel and landing, which pause the game.
* Online (co-op strike) nothing can pause, so it is a live version: the radio calls play over the game, the refuel
* happens as the jet connects, and a landed jet waits on the deck, hidden from enemies, until it is launched. A pilot
* on the deck goes down with the carrier if it is sunk (Cory's choice).
* Changes (Dec 2026, forum report): the jet's alarms, engine and wind are quiet while it is on the deck online.
* Changes (Dec 2026, forum report): online, Enter or Q cuts off the refueler's radio calls.
*/
using System;
using BPCSharedComponent.ExtendedAudio;
using BPCSharedComponent.Input;

namespace TDV
{
	public partial class Aircraft
	{
		/// <summary>Online: the jet is on the carrier's deck, being rearmed.</summary>
		private bool onDeck;
		private int deckPhase;
		private long deckMark;
		private OggBuffer liveRadio;
		private SceneSkip refuelerSkip;

		/// <summary>Online, the longest the first deck call may hold the jet, and the shortest it is held.</summary>
		private const int DeckLongestMs = 15000, DeckShortestMs = 5000;
		/// <summary>Online, the longest the launch call may hold the jet before the catapult.</summary>
		private const int LaunchLongestMs = 8000, LaunchShortestMs = 2000;

		/// <summary>True if this strike mission lets the player call the refueler or land on the carrier.</summary>
		private static bool strikeCanBeServiced
		{
			get
			{
				return Options.isStrikeMission && StrikeMission.current != null && StrikeMission.current.canBeServiced
					&& !StrikeMission.isWatchingAfterDown;
			}
		}

		/// <summary>The carrier the player lands on: the story's, or the strike mission's.</summary>
		private static AircraftCarrier landingCarrier
		{
			get { return Options.isStrikeMission ? StrikeMission.missionCarrier : Mission.carrier; }
		}

		/// <summary>
		/// F in a strike mission that allows it: a menu of what is available, the refueler (while calls are left)
		/// and the carrier (while it is afloat). Cancelling a call or a landing is done by requestRefuel before this.
		/// </summary>
		private void askStrikeService()
		{
			bool refuel = StrikeMission.canCallRefueler, land = StrikeMission.canLandOnCarrier;
			if (!refuel && !land)
			{
				String why = StrikeMission.current.refuels > 0 && Mission.refuelCount >= StrikeMission.current.refuels
					? "No refueler calls left." : "There's nothing to call.";
				if (StrikeMission.current.carrierLanding)
					why += " The carrier is gone.";
				SapiSpeech.speak(why, SapiSpeech.SpeakFlag.interruptableButStop);
				return;
			}
			bool online = Options.isPlayingOnline;
			if (!online)
				Interaction.stopAndMute(false);
			pauseInput();
			int left = StrikeMission.current.refuels - Mission.refuelCount;
			int choice = Common.returnSvOrSr(() =>
			{
				String[] oArray = { refuel ? "r.wav" : "", land ? "ac.wav" : "" };
				return Common.sVGenerateMenu(null, oArray);
			}, () =>
			{
				String refuelText = "Call the refueler, " + left + (left == 1 ? " call left" : " calls left");
				String[] items = refuel && land ? new[] { refuelText, "Land on the carrier" }
					: refuel ? new[] { refuelText } : new[] { "Land on the carrier" };
				int i = Common.GenerateMenu("Call for", items);
				if (i < 0)
					return -1;
				return refuel ? i : 1; // 0 refueler, 1 carrier, as the recorded menu numbers them
			}, online ? Options.VoiceModes.screenReader : Options.statusVoiceMode);
			if (choice == 0 && refuel)
			{
				callingRefueler = true;
				Mission.refueler.call();
			}
			else if (choice == 1 && land)
			{
				landingOnCarrier = true;
				weapon.lockIndex = landingCarrier.id;
				landingCarrier.playerRequestLand();
			}
			resumeInput();
			if (!online)
				Interaction.resumeAndUnmute();
		}

		/// <summary>Each tick of a strike mission: carrier landings and refueler calls in progress.</summary>
		private void strikeServiceTick()
		{
			if (landingOnCarrier)
			{
				if (!onDeck && !StrikeMission.canLandOnCarrier)
				{
					// Sunk on the way in.
					landingOnCarrier = false;
					weapon.clearLock();
					playCockpitSound(lockBrokenSound, "rad2.wav");
					speakInCockpit("The carrier is gone. Landing called off.", SapiSpeech.SpeakFlag.interruptable);
				}
				else
					landOnCarrier();
			}
			skipRefuelerRadio();
			if (callingRefueler)
			{
				if (Mission.refueler == null || Mission.refueler.isRequestedTerminated)
				{
					callingRefueler = false;
					announcedRefueler = false;
					weapon.clearLock();
					return;
				}
				announceRefueler();
				refuelCommands();
			}
		}

		/// <summary>The refueler's connection: the story's pause offline, the live refuel online.</summary>
		private void connectToRefueler()
		{
			if (Options.isPlayingOnline)
				Mission.refueler.connectLive();
			else
				Mission.refueler.connect();
		}

		/// <summary>Called by the refueler after a live refuel: the call is over.</summary>
		public void refuelCallEnded()
		{
			callingRefueler = false;
			announcedRefueler = false;
			playCockpitSound(lockBrokenSound, "rad2.wav");
			if (weapon.isValidLock() && weapon.getLockedTarget().Equals(Mission.refueler))
				weapon.clearLock();
		}

		/// <summary>
		/// Online the refueler's radio calls play over the flight; Enter or Q cuts them off. (Offline the game stops for
		/// them, and the same keys skip the wait.)
		/// </summary>
		private void skipRefuelerRadio()
		{
			if (!Options.isPlayingOnline)
				return;
			bool calling = liveRadio != null && liveRadio.isPlaying();
			if (!calling && !(Mission.refueler != null && Mission.refueler.isTalking))
			{
				refuelerSkip = null;
				return;
			}
			if (refuelerSkip == null)
				refuelerSkip = new SceneSkip(false);
			if (!refuelerSkip.pressed())
				return;
			if (calling)
				liveRadio.stopOgg();
			Mission.refueler?.stopTalking();
		}

		/// <summary>Plays a radio call without stopping the game (online).</summary>
		private void playLiveRadio(String ogg)
		{
			liveRadio?.stopOgg();
			liveRadio = DSound.loadOgg(ogg);
			liveRadio.play();
		}

		/// <summary>Online: the jet has caught the wire. It stays on the deck until holdOnDeck launches it.</summary>
		private void beginDeckStop()
		{
			onDeck = true;
			deckPhase = 0;
			deckMark = Environment.TickCount64;
			speed = 0f;
			throttlePosition = 0;
			quietOnDeck();
			landingCarrier.landPlayerLive();
		}

		/// <summary>
		/// Stops everything the jet keeps playing in flight. While it is on the deck, move() returns before the code
		/// that would update or stop these, so the hard deck alarm, the engine and the wind used to play on until the
		/// launch. The engine and wind start again by themselves once the jet is flying.
		/// </summary>
		private void quietOnDeck()
		{
			weapon.setStrafe(false);
			afterburnersActive = false;
			isFalling = false;
			silenceLoops();
			loopsSilenced = false; // the sounds may play again after the launch
			ATCMessage?.stopOgg();
			if (!isAI)
				DXInput.stopAfterburnerEffect();
		}

		/// <summary>True for the actions that fly the jet, which do nothing while it is on the carrier's deck.</summary>
		private static bool isFlightControl(Action a)
		{
			switch (a)
			{
				case Action.throttleUp:
				case Action.throttleDown:
				case Action.turnLeft:
				case Action.turnRight:
				case Action.bankLeft:
				case Action.bankRight:
				case Action.leftBarrelRoll:
				case Action.rightBarrelRoll:
				case Action.splitS:
				case Action.brake:
				case Action.ascend:
				case Action.descend:
				case Action.level:
				case Action.levelBank:
				case Action.levelNose:
				case Action.autoelevation:
				case Action.sectorNav:
				case Action.activateAfterburners:
					return true;
			}
			return false;
		}

		/// <summary>
		/// Online, each tick while on the deck: keeps the jet on the carrier, rearms and repairs it once the carrier's
		/// call is done, then launches it after the launch call. Returns true while the jet is on the deck. If the
		/// carrier is sunk meanwhile, the pilot goes down with it.
		/// </summary>
		private bool holdOnDeck()
		{
			if (!onDeck)
				return false;
			AircraftCarrier c = landingCarrier;
			if (c == null || c.isRequestedTerminated || c.damage <= 0)
			{
				onDeck = false;
				landingOnCarrier = false;
				if (isSender())
					deCloak();
				speakInCockpit("The carrier went down, and you with it.", SapiSpeech.SpeakFlag.interruptable);
				hit(damage, Interaction.Cause.destroyedByWeapon);
				return true;
			}
			x = c.x;
			y = c.y;
			z = 100f;
			speed = 0f;
			updateListener();
			StrikeMission.tick(this);
			long held = Environment.TickCount64 - deckMark;
			if (deckPhase == 0)
			{
				if (held >= DeckLongestMs || (held >= DeckShortestMs && !c.isTalking))
				{
					rearm();
					restoreDamage(0);
					c.launchCallLive();
					deckPhase = 1;
					deckMark = Environment.TickCount64;
				}
				return true;
			}
			if (held >= LaunchLongestMs || (held >= LaunchShortestMs && !c.isTalking))
			{
				onDeck = false;
				catapult();
				if (isSender())
				{
					deCloak();
					sendObjectUpdate();
				}
				requestRefuel(); // ends the landing: breaks the carrier lock and says so
			}
			return true;
		}
	}
}
