/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Changes (2026, forum report): a burst that hits does BurstDamage (30), between the old 10 and the 110 it briefly did.
* Changes (Dec 2026, balancing): BurstDamage is 32, about 7% more. A human pilot's burst does 40 (PlayerBurstDamage) except
* in online games between players.
*/
using System;
using BPCSharedComponent.ExtendedAudio;
using BPCSharedComponent.VectorCalculation;
using BPCSharedComponent.ExtendedAudio;
using BPCSharedComponent.Input;
namespace TDV
{
	public class Guns : WeaponBase
	{

		private ExtendedAudioBuffer gunHitSound;
		/// <summary>True for bullets 2 to 11 of a burst: they fly with the first but can't hit (see Weapons.use).</summary>
		public bool followUpRound;
		/// <summary>
		/// Damage a hitting burst does. It was 10 (one bullet's worth), and for a day after the heading fix every bullet of
		/// the 11 could hit (110). Players found 10 too weak and 110 far too strong (forum report, Dec 2026), so it is 30:
		/// about 7 seconds of steady hits to bring down a 2,000 point jet, instead of 20 or 2.
		/// Raised to 32 (about 7% more) in Dec 2026, balancing.
		/// </summary>
		public const int BurstDamage = 32;
		/// <summary>
		/// Damage a hitting burst from a human pilot does against the computer: a quarter more than
		/// <see cref="BurstDamage"/>, so the guns' ammunition goes further (Dec 2026, balancing). Computer pilots'
		/// guns stay at BurstDamage, and so do everyone's in an online game between players, where one pilot's
		/// game must not hit harder than another's.
		/// </summary>
		public const int PlayerBurstDamage = 40;

		/// <summary>What a hitting burst does, by who fired it and in what kind of game.</summary>
		public static int burstDamage(bool firedByComputer, bool playersFightEachOther)
		{
			return firedByComputer || playersFightEachOther ? BurstDamage : PlayerBurstDamage;
		}
		public Guns(Weapons w)
			: base(w, "p" + (int)WeaponTypes.guns)
		{
			type = WeaponTypes.guns;
			weapon.decreaseAmmunitionFor(WeaponTypes.guns);
			setSpan(200f, 0.1f);
			neutralizeSpeed(launchSpeed(2000f));
			// Every bullet flies the way the jet points. This was only set in use(), which Weapons.use calls for the
			// first bullet of a burst alone, so the other ten had heading 0 and flew north whatever the jet's course.
			direction = weapon.creator.direction;
		}
		public override void lockOn(Projector target)
		{
			origTarget = target;
		}
		public override void use()
		{
			direction = weapon.creator.direction;
			if (!isAI)
				DXInput.startFireEffect();
		}
		public override void onTick()
		{
			if (isFinished())
			{
				fireDisposeEvent();
				return;
			}
			if (finished && performing)
			{
				//The weapon is done doing what it needs to do, but a sound is still playing.
				//Do not free this weapon until the sound is done playing or the program will act up.
				if (gunHitSound != null)
					performing = DSound.isPlaying(gunHitSound);
				return;
			}

			performing = true;
			base.onTick();
			if (!followUpRound && inFiringRange())
			{
				gunHitSound = playHit(target, "gun1-" + Common.getRandom(1, 5) + ".wav");
				fireHitEvent(target, burstDamage(isAI, Options.isPlayingOnline && !Options.isStrikeMission));
				finished = true;
				return;
			}

			if (totalDistance >= 4)
			{
				finished = true;
				performing = false;
			}
		}

		public override void serverSideHit(Projector target, int damageAmount)
		{
			gunHitSound = playHit(target, "gun1-" + Common.getRandom(1, 5) + ".wav");
			fireHitEvent(target, damageAmount);
			finished = true;
		}

		public override void free()
		{
			DSound.unloadSound(ref gunHitSound);
		}
	}
}
