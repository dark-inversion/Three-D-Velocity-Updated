/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Changes (2026, co-op strike): a co-op strike's own carrier sends nothing to the server.
* Changes (Dec 2026): strike missions can let pilots land on the carrier. Online the landing is live (landPlayerLive
* and launchLive): nothing pauses, and the radio calls play over the game.
* Changes (Dec 2026, forum report): a strike mission plays only the landing itself, not the story's conversation after it.
* Changes (Dec 2026, forum report): a strike mission's clock keeps running during a landing.
*/
using System;
using System.IO;
using System.Threading;
using BPCSharedComponent.ExtendedAudio;
using BPCSharedComponent.VectorCalculation;
// .NET also has a System.Range type; this file means the game's own Range.
using Range = BPCSharedComponent.VectorCalculation.Range;
using BPCSharedComponent.ExtendedAudio;
using BPCSharedComponent.Input;

namespace TDV
{
	public class AircraftCarrier : MissionObjectBase
	{
		/// <summary>Up to this far away the carrier is heard in full, in miles.</summary>
		public const float ClearMiles = 2f;

		/// <summary>
		/// The volume of its engine, this many miles from whoever is listening, on top of the fading all battle sounds get
		/// from 5 miles (DSound.DistanceFade). It went on being clearly heard while flying away from it (Cory, Dec 2026).
		/// Close by it is as loud as ever, to land by.
		/// </summary>
		public static float engineVolume(float miles)
		{
			return ClearMiles / Math.Clamp(miles, ClearMiles, DSound.ClearMiles);
		}

		private OggBuffer message;
		private ExtendedAudioBuffer moveSound;
		private bool landedBefore;
		private bool playerLanding;
		private bool playerLanded;
		private bool announced34Mark;
		private bool announced12Mark;
		private bool announced14Mark;
		private bool firstLoad;
		private Range r34;
		private Range r12;
		private Range r14;
		public AircraftCarrier(float x, float y)
			: base("ac", null)
		{
			showInList = false;
			firstLoad = true;
			this.x = x;
			this.y = y;
			setSpan(300f, 2f);
			neutralizeSpeed(50f);
			weapon.weaponIndex = WeaponTypes.battleShipGuns;
			moveSound = loadSound(soundPath + "e7.wav");
			setDamagePoints(5000);
			explodeString = soundPath + "d3.wav";
			r34 = new Range(4.75f, Weapons.maxVRange);
			r12 = new Range(3.5f, Weapons.maxVRange);
			r14 = new Range(2.25f, Weapons.maxVRange);
		}

		public AircraftCarrier()
			: this(0f, 0f)
		{ }

		public override void move()
		{
			if (firstLoad)
			{
				playSound(moveSound, true, true);
				firstLoad = false;
			}
			performDeaths();
			if (readyToTerminate())
			{
				moveSound?.stop(); // may already be let go if this object ended the game
				isProjectorStopped = true;
				return;
			}
			if (!isRequestedTerminated)
			{
				base.move();
				moveSound?.setVolume(engineVolume(DSound.MilesFromListener(x, z, y)));
				playSound(moveSound, false, true);
				base.updateTotalDistance();
				if (playerLanding && Weapons.isValidLock(Mission.player))
				{
					announceMarkers();
					showInList = true;
				}
				// Online the jet on the deck is kept in place by Aircraft.holdOnDeck, above the deck; putting it at the
				// carrier's own height (sea level) made it look like it had come down in the sea.
				if (playerLanded && !Options.isPlayingOnline)
				{
					Mission.player.x = x;
					Mission.player.y = y;
					Mission.player.z = z;
				} //if player landed
				sendObjectUpdate();
			} //if !requested terminated
		}

		public void playerRequestLand()
		{
			playerLanding = true;
			showInList = true;
			playMessage(DSound.SoundPath + "/ac1.ogg");
		}


		/// <summary>True while a radio call from the carrier is playing.</summary>
		public bool isTalking
		{
			get { return message != null && message.isPlaying(); }
		}

		/// <summary>
		/// Online: the player has caught the wire. Says so without stopping the game; the player's jet waits on the
		/// deck (Aircraft.holdOnDeck) and calls <see cref="launchLive"/> when it is ready to go.
		/// </summary>
		public void landPlayerLive()
		{
			playerLanded = true;
			playMessage(DSound.SoundPath + "/ac" + ((landedBefore) ? "6" : "5") + ".ogg");
			landedBefore = true;
		}

		/// <summary>Online: the launch call, played as the player's jet is rearmed and sent off the catapult.</summary>
		public void launchCallLive()
		{
			playMessage(DSound.SoundPath + "/ac7.ogg");
		}

		/// <summary>
		/// In both of the story's landing recordings (ac5, ac6) the landing takes this long, then there are three seconds
		/// of silence and a long conversation that belongs to the story.
		/// </summary>
		public const int LandingSoundMs = 14800;

		/// <summary>True once enough of the landing recording has played: in a strike mission, just the landing.</summary>
		public static bool landingHeard(long playedMs, bool strikeMission)
		{
			return strikeMission && playedMs >= LandingSoundMs;
		}

		public void landPlayer()
		{
			playerLanded = true;
			Interaction.stopAndMute(true, true);
			moveSound?.stop(); // may already be let go if this object ended the game
			Common.fadeMusic();
			playMessage(DSound.SoundPath + "/ac" + ((landedBefore) ? "6" : "5") + ".ogg");
			landedBefore = true;
			long mark = Environment.TickCount;
			((Aircraft)Mission.player).rearm();
			((Aircraft)Mission.player).restoreDamage(0);
			while (message.isPlaying())
			{
				if (landingHeard(Environment.TickCount - mark, Options.isStrikeMission))
					break;
				if ((Environment.TickCount - mark) / 1000 >= 3 && (DXInput.isKeyHeldDown() || DXInput.isJSButtonHeldDown()))
					break;
				Thread.Sleep(50);
			}
			message.stopOgg();
			playMessage(DSound.SoundPath + "/ac7.ogg");
			while (message.isPlaying())
				Thread.Sleep(500);
			((Aircraft)Mission.player).catapult();
			Common.startMusic();
			((Aircraft)Mission.player).requestRefuel();
			playSound(moveSound, true, true);
			if (Options.isStrikeMission)
				StrikeMission.countStop(); // the time on deck counts on the mission clock
			Interaction.resumeAndUnmute();
		}

		private void announceMarkers()
		{
			if (!announced34Mark)
			{
				if (Weapons.inRange(this, Mission.player, r34))
				{
					playMessage(DSound.SoundPath + "/ac2.ogg");
					announced34Mark = true;
				}
			}
			if (!announced12Mark)
			{
				if (Weapons.inRange(this, Mission.player, r12))
				{
					playMessage(DSound.SoundPath + "/ac3.ogg");
					announced12Mark = true;
				}
			}
			if (!announced14Mark)
			{
				if (Weapons.inRange(this, Mission.player, r14))
				{
					playMessage(DSound.SoundPath + "/ac4.ogg", !Options.isPlayingOnline); // online the game can't stop for it
					announced14Mark = true;
				}
			}

		}

		protected override void performDeaths()
		{
			if (hit())
			{
				// A co-op strike's carrier exists only in this game, so the server isn't told about it.
				if (!(Options.mode == Options.Modes.onlineStrike && role == OnlineRole.none))
					sendFinalObjectUpdate();
				moveSound?.stop(); // may already be let go if this object ended the game
				base.performDeaths();
			}
		}

		private void playMessage(String o, bool wait)
		{
			if (message != null)
				message.stopOgg();
			message = DSound.loadOgg(o);
			message.play();
			if (wait)
			{
				Interaction.stopAndMute(true);
				while (message.isPlaying())
					Thread.Sleep(100);
				message.stopOgg();
				Interaction.resumeAndUnmute();
			} //if wait
		}

		private void playMessage(String o)
		{
			playMessage(o, false);
		}

		public override void save(BinaryWriter w)
		{
			base.save(w);
			w.Write(playerLanded);
			w.Write(playerLanding);
			w.Write(announced34Mark);
			w.Write(announced14Mark);
			w.Write(announced12Mark);
		}

		public override bool load()
		{
			if (!base.load())
				return false;
			BinaryReader r = Common.inFile;
			playerLanded = r.ReadBoolean();
			playerLanding = r.ReadBoolean();
			announced34Mark = r.ReadBoolean();
			announced14Mark = r.ReadBoolean();
			announced12Mark = r.ReadBoolean();
			return true;
		}

		private void reset()
		{
			playerLanding = false;
			playerLanded = false;
			announced34Mark = false;
			announced12Mark = false;
			announced14Mark = false;
			showInList = Options.isStrikeMission; // a strike mission's carrier stays on the lock list
		}

		public void abort()
		{
			reset();
			if (message != null && message.isPlaying())
				message.stopOgg();
		}

		public override void silenceLoops()
		{
			if (moveSound != null)
				moveSound?.stop(); // may already be let go if this object ended the game
			base.silenceLoops();
		}

		public override void freeResources()
		{
			base.freeResources();
			DSound.unloadSound(ref moveSound);
		}
	}
}
