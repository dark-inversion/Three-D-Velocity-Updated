/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Changes (2026, forum report): a chopper never starts below 1,000 feet (they crashed at the start of strike missions).
* Changes (2026, forum request): a strike-mission chopper that patrols or flees isn't moved nearer the player.
* Changes (2026, forum report): nor is any strike-mission chopper; it stays where the mission placed it (it used to appear on top of the player).
* Changes (Dec 29 2026, forum request): a strike mission's chopper goes for the nearest of the player and the allied fighters.
* Changes (Dec 30 2026, forum request): allied choppers, which fly the squad's orders (AircraftAlly.cs).
* Changes (Dec 30 2026): realistic enemy choppers in strike missions (ChopperCombat.cs).
* Changes (Dec 30 2026): every chopper's engine is quieter, and a strike mission's enemy ones aren't heard from far away.
* Changes (Dec 30 2026, co-op allies): choppers of a co-op strike that another pilot's game flies.
*/
using BPCSharedComponent.ExtendedAudio;
using BPCSharedComponent.VectorCalculation;
using System;
namespace TDV
{
	public partial class Chopper : Aircraft
	{
		/// <param name="name">"c", or for an ally in a strike mission "alc1" to "alc8".</param>
		public Chopper(float x, float y, String name = "c")
			: base(0, 1000, name, true, new Track(Options.currentTrack))
		{
			showInList = true;
			this.x = x;
			this.y = y;
			maxProbability = 30;
			// An enemy chopper's explosive missile destroys whatever it hits. An ally's missiles are the ones jets carry, or
			// a few choppers would clear any mission.
			weapon = new Weapons(this,
						 WeaponTypes.guns, isAllied ? WeaponTypes.missile : WeaponTypes.explosiveMissile);
			weapon.setAmmunitionFor(WeaponTypes.explosiveMissile, 50);
			startAtHeight(15000f);
			if (!Options.isLoading)
				Mission.chopperCount++;
			setDamagePoints(2500);
			liftSpeed = 50;
		}

		public Chopper()
			: this(0f, 0f)
		{ }


		protected override void loadSounds()
		{
			base.loadSounds();
			engine = loadSound(soundPath + "e6.wav");
			engine.setVolume(ChopperTactics.EngineLevel);
			explodeSound = loadSound(soundPath + "d1.wav");
		}

		protected override void muteEngines()
		{
			// The base class stops the engine (and copes with it already being let go).
			base.muteEngines();
		}

		public override void move()
		{
			if (readyToTerminate())
			{
				isProjectorStopped = true;
				return;
			}
			// The story's choppers and allied ones are heard from as far as any aircraft (DSound.DistanceFade).
			if (Options.isStrikeMission && !isAllied)
				engine?.setVolume(ChopperTactics.engineVolume(DSound.MilesFromListener(x, z, y)));
			// It flies its orders at its own height; an ally may stand on the ground, and another pilot's game may fly it.
			if (isAllied || isRealistic || isReceiver())
			{
				base.move();
				return;
			}
			// A chopper starts 1,000 feet below the player, but never below 1,000 feet: a strike mission starts with
			// the player on the runway, which put its choppers underground, so they crashed as the mission began.
			if (firstMove)
				z = Math.Max(Mission.player.z - 1000f, 1000f);
			base.move();
			Projector foe = StrikeMission.choosesOpponent(this) ? StrikeMission.opponentOf(this) : Mission.player; // an allied fighter, perhaps
			if (foe.z > minAltitude
					&& foe.z < maxAltitude - 5000f)
			{
				if (Math.Abs(z - foe.z) <= 550f)
					z = foe.z;
			} //if player z > 1000
			if (z <= 1f)
				z = 1000f;
			// A chopper that patrols or flees stays on its own ground rather than being brought nearer the player.
			// Nor is one in a strike mission: the mission maker placed it (50 miles out, say), and a chasing strike
			// chopper flies to the player on its own (Aircraft.seeksTarget). Being moved to a random spot between it
			// and the player put it right on top of the player at the start (forum report, Dec 2026).
			if (order == StrikeOrders.AircraftOrder.pursue && !Options.isStrikeMission
				&& Degrees.getDistanceBetween(x, y, Mission.player.x, Mission.player.y) >= 20f)
			{
				x = Common.getRandom((int)Math.Min(x, Mission.player.x),
					(int)Math.Max(x, Mission.player.x));
				y = Common.getRandom((int)Math.Min(y, Mission.player.y),
					(int)Math.Max(y, Mission.player.y));
				if (x == Mission.player.x)
				{
					if (Math.Max(x, Mission.player.x) == x)
						x += 3f;
					else
						x -= 3f;
				} //if we fell on player
				if (y == Mission.player.y)
				{
					if (Math.Max(y, Mission.player.y) == y)
						y += 3f;
					else
						y -= 3f;
				} //if we fell on player
			} //if chopper running away
		}



		public override void revive()
		{
			base.revive();
			z = Mission.player.z - 1000f;
			if (z < 1000f)
				z = 1000f;
		}
	}
}
