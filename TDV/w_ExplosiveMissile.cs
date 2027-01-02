/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Changes (Dec 2026, forum request): its flight can be heard by spectators in a co-op strike (playFlightSound).
* Changes (Dec 30 2026, co-op allies): hits another pilot's game reports.
* Changes (Jan 2 2027, player request): an enemy carrier takes several.
*/
using System;
using System.IO;
using System.Collections.Generic;
using BPCSharedComponent.ExtendedAudio;
using BPCSharedComponent.VectorCalculation;
using BPCSharedComponent.ExtendedAudio;
namespace TDV
{
	public class ExplosiveMissile : WeaponBase
	{
		private ExtendedAudioBuffer missileLaunchSound;
		private ExtendedAudioBuffer missileSound;
		private ExtendedAudioBuffer missileHitSound;
		private ExtendedAudioBuffer missileExplodeSound;

		public ExplosiveMissile(Weapons w)
			: base(w, "p" + (int)WeaponTypes.explosiveMissile)
		{
			weapon.decreaseAmmunitionFor(WeaponTypes.explosiveMissile);
			missileLaunchSound = loadSound(soundPath + "m1.wav");
			missileSound = DSound.LoadSound(DSound.SoundPath + "/m2.wav");
			neutralizeSpeed(launchSpeed(1500f));
			setSpan(0.1f, 0.1f);
			followTarget = false;
		}

		public override void lockOn(Projector target)
		{
			origTarget = target;
			z = origTarget.z;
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
				//Do not free this weapon until the sound is done playing or sound will get cut.
				performing = (missileHitSound != null && DSound.isPlaying(missileHitSound)) || (expl != null && DSound.isPlaying(expl));
				return;
			}

			performing = true;
			playFlightSound(missileSound, "m2.wav", true);
			base.onTick();
			if (inFiringRange())
			{
				missileSound.stop();
				missileHitSound = playHit(target, "m3-" + Common.getRandom(1, 3) + ".wav");
				// The explosive missile destroys whatever it hits, as it always has. (The code used to take 101 to 200
				// points off here and then have the hit event take off whatever was left; the hit event now does it once.)
				fireHitEvent(target, EnemyCarrier.limited(target, Math.Max(1, target.damage)));
				finished = true;
				return;
			}
			if (totalDistance > 15.0)
			{
				missileSound.stop();
				explode();
				finished = true;
				performing = (missileHitSound != null && DSound.isPlaying(missileHitSound)) || (expl != null && DSound.isPlaying(expl));
			}
		}

		public override void use()
		{
			direction = weapon.creator.direction;
			z = origTarget.z;
		}

		public override void free()
		{
			DSound.unloadSound(ref missileLaunchSound);
			DSound.unloadSound(ref missileSound);
			DSound.unloadSound(ref missileHitSound);
			DSound.unloadSound(ref missileExplodeSound);
		}



		public override void serverSideHit(Projector target, int remainingDamage)
		{
			missileSound.stop();
			missileHitSound = playHit(target, "m3-" + Common.getRandom(1, 3) + ".wav");
			fireHitEvent(target, remainingDamage);
			finished = true;
		}

	}
}
