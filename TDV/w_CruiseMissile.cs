/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Changes (Dec 2026, forum report): a cruise missile an interceptor destroyed blows up where it is and can't hit anything.
* Changes (Dec 2026, balancing): a cruise missile runs out of fuel after 22.5 miles (ReachMiles), not 30; in the story still 30.
* Changes (Jan 2 2027, player request): heavy bombers fire it at the carrier or a convoy; an enemy carrier takes several.
*/
using System;
using System.IO;
using BPCSharedComponent.ExtendedAudio;
using BPCSharedComponent.VectorCalculation;
using BPCSharedComponent.ExtendedAudio;
using BPCSharedComponent.Input;
namespace TDV
{
	public class CruiseMissile : WeaponBase
	{
		private ExtendedAudioBuffer launchSound;
		private ExtendedAudioBuffer fox;
		private ExtendedAudioBuffer missileSound;
		private ExtendedAudioBuffer hitSound;
		private long m_time;

		/// <summary>
		/// How far a cruise missile flies before its fuel is gone, in miles, and so how far away its target can be when
		/// it is fired (Weapons.firingRange). It was 30; now a quarter less (Dec 2026, balancing), except in the story.
		/// </summary>
		public const float ReachMiles = 22.5f, StoryReachMiles = 30f;

		/// <summary>The one that applies now.</summary>
		public static float reachMiles
		{
			get { return Options.isStory ? StoryReachMiles : ReachMiles; }
		}

		/// <summary>How close to what it was fired at a heavy bomber's cruise missile goes off, in miles.</summary>
		public const float BomberHitMiles = 0.3f;

		public CruiseMissile(Weapons w)
			: base(w, "p" + (int)WeaponTypes.cruiseMissile)
		{
			type = WeaponTypes.cruiseMissile;
			weapon.decreaseAmmunitionFor(WeaponTypes.cruiseMissile);
			neutralizeSpeed((weapon.creator.flyingCruiseMissile) ? 1800f : 900f);
			setSpan(0.10f, 0.25f);
			launchSound = loadSound(soundPath + "cr1.wav");
			missileSound = DSound.LoadSound(DSound.SoundPath + "/cr2.wav");
		}

		public override void free()
		{
			base.free();
			DSound.unloadSound(ref launchSound);
			DSound.unloadSound(ref missileSound);
			DSound.unloadSound(ref hitSound);
			DSound.unloadSound(ref fox);
		}

		public override void lockOn(Projector target)
		{
			origTarget = target;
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
				performing = (hitSound != null && DSound.isPlaying(hitSound)) || (expl != null && DSound.isPlaying(expl));
				return;
			}

			performing = true;
			if (damage < 1)
			{
				intercepted();
				return;
			}
			if ((Math.Abs(Environment.TickCount - time)) / 1000 < 2)
				return;
			playFlightSound(missileSound, "cr2.wav", true);
			if (!inVerticalRange(10))
			{
				if (z > origTarget.z)
					z -= 10;
				if (z < origTarget.z)
					z += 10;
				if (Math.Abs(z - origTarget.z) <= 10)
					z = origTarget.z;
			}
			direction = Degrees.GetDegreesBetween(x, y, origTarget.x, origTarget.y);
			base.onTick();
			if (finished)
			{
				missileSound.stop();
				return; // destroyed as it moved
			}
			if (weapon.creator is Aircraft { isBomber: true })
			{
				// It goes for the carrier or a convoy, which shots pass by, and passes by everything else.
				if (Degrees.getDistanceBetween(x, y, origTarget.x, origTarget.y) <= BomberHitMiles && Weapons.isValidLock(origTarget))
				{
					missileSound.stop();
					hitSound = playHit(origTarget, "m3-" + Common.getRandom(1, 2) + ".wav");
					finished = true;
					StrikeMission.bomberMissileHit(weapon.creator, origTarget);
					return;
				}
			}
			else if (inFiringRange())
			{
				missileSound.stop();
				hitSound = playHit(target, "m3-" + Common.getRandom(1, 2) + ".wav");
				// Since the boss aircraft has 10,000 damage, let's not let the player kill them with one cruise missile.
				// However, the missile should wipe out everything else it contacts.
				fireHitEvent(target, EnemyCarrier.limited(target, (target is JuliusAircraft) ? 1500 : 100000));
				finished = true;
				return;
			}
			if (totalDistance > reachMiles || !Weapons.isValidLock(origTarget) || finished)
			{
				missileSound.stop();
				finished = true;
				performing = (hitSound != null && DSound.isPlaying(hitSound)) || (expl != null && DSound.isPlaying(expl));
			}
		}

		/// <summary>An interceptor destroyed this missile: it explodes where it is.</summary>
		private void intercepted()
		{
			missileSound.stop();
			if (expl == null)
				expl = DSound.LoadSound(DSound.SoundPath + "/m4-1.wav");
			playSound3d(expl, true, false);
			finished = true;
		}

		public override void serverSideHit(Projector target, int damageAmount)
		{
			missileSound.stop();
			hitSound = playHit(target, "m3-" + Common.getRandom(1, 2) + ".wav");
			fireHitEvent(target, damageAmount);
			finished = true;
		}

		public override void use()
		{
			direction = Degrees.GetDegreesBetween(x, y, origTarget.x, origTarget.y);
			z = origTarget.z;
			time = Environment.TickCount;
			playSound(launchSound, true, false);
			shareLaunch("cr1.wav");
			if (isAI)
			{
				if (origTarget is Aircraft)
					((Aircraft)origTarget).notifyOf(Notifications.missileLaunch, true);
				return;
			}
			DXInput.startCruiseMissileEffect();
			fox = loadSound(soundPath + "fox3.wav");
			playSound(fox, true, false);
			(weapon.creator as Aircraft)?.shareSound("fox3.wav"); // for spectators
																  // In a co-op strike a spectator's game doesn't know what the pilot has tagged, so it can't fire this one itself.
			if (StrikeMission.isOnline && origTarget.role == OnlineRole.none)
				(weapon.creator as Aircraft)?.shareSound("cr1.wav");
		}

		private long time
		{
			get { return (m_time); }
			set { m_time = value; }
		}

		public override void save(BinaryWriter w)
		{
			base.save(w);
			w.Write(time);
		}
		public override bool load()
		{
			if (!base.load())
				return false;
			BinaryReader r = Common.inFile;
			time = r.ReadInt64();
			return true;
		}
	}
}
