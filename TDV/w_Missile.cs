/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*/
using System;
using System.IO;
using BPCSharedComponent.ExtendedAudio;
using BPCSharedComponent.VectorCalculation;
using BPCSharedComponent.ExtendedAudio;
using BPCSharedComponent.Input;
namespace TDV
{
	public class Missile : WeaponBase
	{
		private ExtendedAudioBuffer missileLaunchSound;
		private ExtendedAudioBuffer missileSound;
		private ExtendedAudioBuffer missileHitSound;
		private ExtendedAudioBuffer fox;
		private float tz;
		private float flightSeconds; // realistic flight: time since launch

		/// <summary>Realistic flight: seconds the rocket motor burns, then the missile coasts and slows.</summary>
		public const float MotorBurnSeconds = 5f;
		/// <summary>Realistic flight: the most g the missile can pull to turn toward its target.</summary>
		public const float MaxMissileG = 30f;

		public Missile(Weapons w)
			: base(w, "p" + (int)WeaponTypes.missile)
		{
			type = WeaponTypes.missile;
			weapon.decreaseAmmunitionFor(WeaponTypes.missile);
			missileLaunchSound = loadSound(soundPath + "m1.wav");
			missileSound = DSound.LoadSound(DSound.SoundPath + "/m2.wav");
			neutralizeSpeed(launchSpeed(1500f));
			setSpan(0.1f, 0.1f);
		}

		public override void lockOn(Projector target)
		{
			origTarget = target;
			if (!Options.isLoading)
				tz = origTarget.z;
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
				performing = (missileHitSound != null && DSound.isPlaying(missileHitSound)) || (expl != null && DSound.isPlaying(expl));
				return;
			}

			performing = true;
			playSound3d(missileSound, false, true);
			if (Options.useRealisticFlight)
				guide();
			base.onTick();
			if (inFiringRange())
			{
				missileSound.stop();
				missileHitSound = target.loadSound(target.soundPath + "m3-" + Common.getRandom(1, 3) + ".wav");
				target.playSound(missileHitSound, true, false);
				fireHitEvent(target, Common.getRandom(300));
				finished = true;
				return;
			}
			if (totalDistance > 15.0 || finished)
			{
				missileSound.stop();
				finished = true;
				performing = (missileHitSound != null && DSound.isPlaying(missileHitSound)) || (expl != null && DSound.isPlaying(expl));
			}
		}

		/// <summary>
		/// Realistic flight: steers toward the locked target, no faster than the missile's g limit allows, and
		/// slows down once the motor burns out. A hard enough turn by the target can make it miss.
		/// </summary>
		private void guide()
		{
			flightSeconds += Common.interval;
			if (flightSeconds > MotorBurnSeconds) {
				// Coasting: drag slows it by about 8 percent a second.
				speed *= 1f - 0.08f * Common.interval;
				maxSpeed = speed;
			}
			if (origTarget == null || !Weapons.isValidLock(origTarget))
				return;
			int want = Degrees.GetDegreesBetween(x, y, origTarget.x, origTarget.y);
			float off = want - curDir;
			while (off > 180f) off -= 360f;
			while (off < -180f) off += 360f;
			float v = Math.Max(speed, 100f) * FlightModel.MphToFps;
			float maxRate = (float)(FlightModel.Gravity * MaxMissileG / v * 180.0 / Math.PI); // degrees per second
			float rate = off / Common.interval; // the rate that would point straight at the target this tick
			if (Math.Abs(rate) > maxRate)
				rate = Math.Sign(rate) * maxRate;
			turn(rate);
		}

		public override void serverSideHit(Projector target, int damageAmount)
		{
			missileSound.stop();
			missileHitSound = target.loadSound(target.soundPath + "m3-" + Common.getRandom(1, 3) + ".wav");
			target.playSound(missileHitSound, true, false);
			fireHitEvent(target, damageAmount);
			finished = true;
		}

		public override void use()
		{
			changeDirectionTo(weapon.creator.direction);
			int ammunitionNumber = weapon.ammunitionFor(WeaponTypes.missile) + 1;
			if (!isAI)
			{
				if (ammunitionNumber % 2 != 0) //odd number means fire from right
					DSound.setPan(missileLaunchSound, (ammunitionNumber + 1) / 2 * 0.25f); //give 1 to ammunition number so we can divide properly; adding 1 will make it evenly divisible by 2.
				else
					DSound.setPan(missileLaunchSound, ammunitionNumber / 2 * -0.25f);
				fox = loadSound(soundPath + "fox2.wav");
				playSound(fox, true, false);
				DXInput.startFireEffect();
			} //if !AI
			playSound(missileLaunchSound, true, false);
			if (origTarget != null)
			{
				z = origTarget.z;
				if (isAI && origTarget is Aircraft)
					((Aircraft)origTarget).notifyOf(Notifications.missileLaunch, Degrees.getDistanceBetween(x, y, origTarget.x, origTarget.y) <= 15);
			}
		}

		public override void free()
		{
			base.free();
			DSound.unloadSound(ref missileLaunchSound);
			DSound.unloadSound(ref missileSound);
			DSound.unloadSound(ref missileHitSound);
			DSound.unloadSound(ref fox);
		}

		public override void save(BinaryWriter w)
		{
			base.save(w);
			w.Write(tz);
		}

		public override bool load()
		{
			if (!base.load())
				return false;
			BinaryReader r = Common.inFile;
			tz = r.ReadSingle();
			return true;
		}

	}
}
