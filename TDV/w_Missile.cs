/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Changes (Dec 30 2026): a hit always does at least 1 point of damage.
* Changes (Dec 30 2026): a realistic chopper's missiles always steer, fly a shorter way, hit harder, and pass by its own side (isFromChopper).
* Changes (Dec 2026, balancing): a hit does 50 to 250 (MinDamage, MaxDamage), not 0 to 300.
* Changes (2026, forum report): a radar station aims its missile where the player will be (RadarTower.aimAt).
* Changes (2026, forum request): with classic flight, "Missile guidance: heat-seeking" steers locked missiles (steer).
* Changes (2026, forum report): a missile chasing an aircraft loses it when the aircraft gets outside its seeker cone (seekerHolds).
* Changes (2026, forum report): the seeker cone is 15 degrees, and a missile at an aircraft stays at the height the
* aircraft was at when it was fired, so climbing or diving away makes it miss (staysAtLaunchHeight).
* Changes (Dec 21 2026, forum request): the same rule for missiles from radar stations and guard towers, which still
* hit a jet within GroundHeightWindowFeet of that height (verticalReach).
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
		public const float MotorBurnSeconds = FlightModel.MissileMotorBurnSeconds;
		/// <summary>Realistic flight: the most g the missile can pull to turn toward its target.</summary>
		public const float MaxMissileG = 30f;
		/// <summary>How far off the missile's nose (either side) its seeker can still see an aircraft, in degrees.</summary>
		public const float SeekerConeDegrees = 15f;
		private bool seekerAcquired; // the aircraft has been inside the seeker cone
		private bool seekerLost; // the aircraft got out of the cone; the missile now flies straight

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

		/// <summary>True for the short-range missiles a strike mission's realistic choppers fire.</summary>
		private bool isFromChopper
		{
			get { return weapon.creator is Chopper c && c.isRealistic; }
		}

		public override void lockOn(Projector target)
		{
			origTarget = target;
			if (!Options.isLoading)
				tz = origTarget.z;
			// In story and strike missions every weapon used to follow its target's height each tick, so a missile at a
			// jet could not be dodged by climbing or diving (forum report, Dec 2026). A missile at an aircraft now keeps
			// the height its target was at when it was fired; ground targets don't move up or down, so nothing changes there.
			// Every heat-seeker works the same, whoever fires it (Dec 21 2026): missiles from radar stations and guard towers
			// used to climb after a jet (GroundMissiles), so they couldn't be dodged by changing height.
			followTarget = !staysAtLaunchHeight(weapon.creator, target);
		}

		/// <summary>True if a missile fired by this launcher at this target keeps the height it was fired at instead of following the target up or down.</summary>
		public static bool staysAtLaunchHeight(Projector launcher, Projector target)
		{
			// A realistic chopper is slow and low, so it can no more climb away from a missile than something on the ground can.
			return target is Aircraft && !(target is Chopper c && c.isRealistic);
		}

		/// <summary>
		/// How far above or below a missile from a radar station or guard tower a jet can be and still be hit, in feet.
		/// A jet-fired missile needs the jet within about 10 feet of its height; with that, ground missiles would almost
		/// never hit a jet that was climbing or diving at all, so they get a wider window (Cory's choice, Dec 2026).
		/// </summary>
		public const float GroundHeightWindowFeet = 300f;

		/// <summary>
		/// What a missile that hits does, from the least to the most. It was anything from 0 to 300; now 50 to 250
		/// (Dec 2026, balancing), so a hit always counts.
		/// </summary>
		public const int MinDamage = 50, MaxDamage = 250;

		protected override float verticalReach(Projector p)
		{
			float own = base.verticalReach(p);
			if (isFromChopper)
				return Math.Max(own, ChopperTactics.MissileHeightWindowFeet);
			return GroundMissiles.firedFromGroundAt(weapon.creator, p) ? Math.Max(own, GroundHeightWindowFeet) : own;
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
			playFlightSound(missileSound, "m2.wav", true);
			if (Options.useRealisticFlight)
				guide();
			else if (Options.missilesSeekHeat || isFromChopper)
				steer(); // classic flight with "Missile guidance: heat-seeking"
			base.onTick();
			if (inFiringRange())
			{
				missileSound.stop();
				missileHitSound = playHit(target, "m3-" + Common.getRandom(1, 3) + ".wav");
				// Never 0: to Projector.hit, 0 means the object is leaving the game, so one hit in 301 used to remove a
				// jet however healthy it was, and a strike mission never counted that enemy.
				fireHitEvent(target, isFromChopper ? ChopperTactics.missileDamage(target.maxDamagePoints, Common.getRandom(0, 100) / 100.0) : Common.getRandom(MinDamage, MaxDamage));
				finished = true;
				return;
			}
			if (totalDistance > (isFromChopper ? ChopperTactics.MissileFlightMiles : 15.0) || finished || Options.useRealisticFlight && FlightModel.missileSpent(speed, flightSeconds))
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
			if (flightSeconds > MotorBurnSeconds)
			{
				// Coasting: drag slows it by about 8 percent a second.
				speed = FlightModel.missileSpeed(speed, flightSeconds, Common.interval);
				maxSpeed = speed;
			}
			steer();
		}

		/// <summary>Turns toward the locked target, no faster than the missile's g limit allows.</summary>
		private void steer()
		{
			if (origTarget == null || !Weapons.isValidLock(origTarget))
				return;
			int want = Degrees.GetDegreesBetween(x, y, origTarget.x, origTarget.y);
			float off = want - curDir;
			while (off > 180f) off -= 360f;
			while (off < -180f) off += 360f;
			if (origTarget is Aircraft)
			{
				// A seeker only sees ahead: once an aircraft turns hard enough to get outside the cone, the missile
				// loses it for good and flies on straight. Ground targets can't turn away, so they are unchanged.
				if (seekerLost)
					return;
				if (seekerHolds(off))
					seekerAcquired = true;
				else if (seekerAcquired)
				{
					seekerLost = true;
					return;
				}
			}
			float v = Math.Max(speed, 100f) * FlightModel.MphToFps;
			float maxRate = (float)(FlightModel.Gravity * MaxMissileG / v * 180.0 / Math.PI); // degrees per second
			float rate = off / Common.interval; // the rate that would point straight at the target this tick
			if (Math.Abs(rate) > maxRate)
				rate = Math.Sign(rate) * maxRate;
			turn(rate);
		}

		/// <summary>True when a target this many degrees off the missile's nose is inside its seeker cone.</summary>
		public static bool seekerHolds(float offDegrees)
		{
			return Math.Abs(offDegrees) <= SeekerConeDegrees;
		}

		/// <summary>True once the missile has lost the aircraft it was chasing.</summary>
		public bool lostTarget { get { return seekerLost; } }

		public override void serverSideHit(Projector target, int damageAmount)
		{
			missileSound.stop();
			missileHitSound = playHit(target, "m3-" + Common.getRandom(1, 3) + ".wav");
			fireHitEvent(target, damageAmount);
			finished = true;
		}

		public override void use()
		{
			changeDirectionTo(weapon.creator.direction);
			int ammunitionNumber = weapon.ammunitionFor(WeaponTypes.missile) + 1;
			if (!isAI || autoPlayTarget) // the pilot, or a spectator in the cockpit with them
			{
				if (ammunitionNumber % 2 != 0) //odd number means fire from right
					DSound.setPan(missileLaunchSound, (ammunitionNumber + 1) / 2 * 0.25f); //give 1 to ammunition number so we can divide properly; adding 1 will make it evenly divisible by 2.
				else
					DSound.setPan(missileLaunchSound, ammunitionNumber / 2 * -0.25f);
			}
			if (!isAI)
			{
				fox = loadSound(soundPath + "fox2.wav");
				playSound(fox, true, false);
				(weapon.creator as Aircraft)?.shareSound("fox2.wav"); // for spectators
				DXInput.startFireEffect();
			} //if !AI
			playSound(missileLaunchSound, true, false);
			shareLaunch("m1.wav");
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
