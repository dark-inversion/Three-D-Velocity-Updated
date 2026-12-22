/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Changes (Dec 2026, forum report): an interceptor only ever hits the cruise missile it was fired at, never a jet, and
* follows it up and down.
*/
using System;
using System.IO;
using BPCSharedComponent.ExtendedAudio;
using BPCSharedComponent.VectorCalculation;
using BPCSharedComponent.ExtendedAudio;
using BPCSharedComponent.Input;
namespace TDV
{
	public class MissileInterceptor : WeaponBase
	{
		private ExtendedAudioBuffer launchSound;
		private ExtendedAudioBuffer missileSound;

		public MissileInterceptor(Weapons w)
			: base(w, "p" + (int)WeaponTypes.missileInterceptor) // the name tells a loaded game what to create
		{
			type = WeaponTypes.missileInterceptor;
			weapon.decreaseAmmunitionFor(WeaponTypes.missileInterceptor);
			neutralizeSpeed(900f);
			setSpan(0.10f, 0.25f);
			launchSound = loadSound(soundPath + "ci1.wav");
			missileSound = DSound.LoadSound(DSound.SoundPath + "/ci2.wav");
		}

		public override void free()
		{
			base.free();
			DSound.unloadSound(ref launchSound);
			DSound.unloadSound(ref missileSound);
		}

		public override void lockOn(Projector target)
		{
			origTarget = target;
		}

		/// <summary>True while the cruise missile this was fired at is still flying.</summary>
		private bool targetFlying
		{
			get
			{
				return origTarget != null && origTarget.damage > 0 && Weapons.isValidLock(origTarget)
					&& !(origTarget is WeaponBase && ((WeaponBase)origTarget).finished);
			}
		}

		/// <summary>
		/// Chases the cruise missile and destroys it on contact. This used to look for something to hit with inFiringRange,
		/// which only knows about jets and other listed objects, never projectiles: the interceptor flew through the
		/// missile and, offline, destroyed the jet that had fired it. Online nothing was hit at all.
		/// </summary>
		public override void onTick()
		{
			if (isFinished())
			{
				fireDisposeEvent();
				return;
			}
			if (!targetFlying) // it hit something, ran out, or another interceptor got it
			{
				end();
				return;
			}

			performing = true;
			playSound3d(missileSound, false, true);
			z = origTarget.z;
			direction = Degrees.GetDegreesBetween(x, y, origTarget.x, origTarget.y);
			base.onTick();
			if (Degrees.getDistanceBetween(x, y, origTarget.x, origTarget.y) < radius + origTarget.radius)
			{
				fireHitEvent(origTarget, origTarget.damage); // the cruise missile blows itself up on its next move
				end();
				return;
			}
			if (totalDistance > 30.0 || finished)
				end();
		}

		private void end()
		{
			missileSound.stop();
			finished = true;
			performing = false;
		}

		public override void serverSideHit(Projector target, int remainingDamage)
		{
			// Interceptors only hit missiles, and every player's game works those hits out for itself.
			end();
		}

		public override void use()
		{
			if (origTarget != null)
			{
				direction = Degrees.GetDegreesBetween(x, y, origTarget.x, origTarget.y);
				z = origTarget.z;
			}
			playSound(launchSound, true, false);
			if (!isAI)
				DXInput.startFireEffect();
		}

	}
}
