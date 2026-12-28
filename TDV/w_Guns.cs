/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Changes (2026, forum report): a burst that hits does BurstDamage (30), between the old 10 and the 110 it briefly did.
* Changes (Dec 2026, balancing): a burst is 10 bullets, not 11 (BulletsPerBurst).
* Changes (Dec 2026, balancing): BurstDamage is 32, about 7% more. Against the computer a human pilot's burst does 48 when
* it passes through the middle of the target, down to 24 at the edge of where it can hit (aimedDamage).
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
		/// <summary>How many bullets a burst fires, and so how many rounds it uses. It was 11 until Dec 2026.</summary>
		public const int BulletsPerBurst = 10;
		/// <summary>True for the bullets of a burst after the first: they fly with it but can't hit (see Weapons.use).</summary>
		public bool followUpRound;
		/// <summary>
		/// Damage a hitting burst does. It was 10 (one bullet's worth), and for a day after the heading fix every bullet of
		/// the 11 could hit (110). Players found 10 too weak and 110 far too strong (forum report, Dec 2026), so it is 30:
		/// about 7 seconds of steady hits to bring down a 2,000 point jet, instead of 20 or 2.
		/// Raised to 32 (about 7% more) in Dec 2026, balancing.
		/// </summary>
		public const int BurstDamage = 32;
		/// <summary>
		/// Damage a hitting burst from a human pilot does against the computer when it passes through the middle of
		/// the target (Dec 2026, balancing): half as much again as <see cref="BurstDamage"/>.
		/// </summary>
		public const int PlayerBurstDamage = 48;
		/// <summary>What the same burst does when it only just hits, at the edge of the target.</summary>
		public const int PlayerEdgeDamage = 24;

		/// <summary>
		/// What a human pilot's burst does against the computer, by aim: <see cref="PlayerBurstDamage"/> when the
		/// bullets pass through the target's middle, falling evenly to <see cref="PlayerEdgeDamage"/> when they pass
		/// at the very edge of where a hit counts. Aim is steered by the lock tone: the solid tone is the target
		/// within 5 degrees of the nose, and the nearer to dead ahead, the nearer to the middle the bullets pass.
		/// </summary>
		/// <param name="missMiles">How far to the side of the target's center the bullets' path passes.</param>
		/// <param name="reachMiles">The furthest to the side they can pass and still hit.</param>
		public static int aimedDamage(float missMiles, float reachMiles)
		{
			float off = reachMiles > 0f ? Math.Clamp(Math.Abs(missMiles) / reachMiles, 0f, 1f) : 0f;
			return (int)Math.Round(PlayerBurstDamage - (PlayerBurstDamage - PlayerEdgeDamage) * off, MidpointRounding.AwayFromZero);
		}

		/// <summary>
		/// What a hitting burst does. Computer pilots' guns do <see cref="BurstDamage"/> wherever they hit, and so do
		/// everyone's in an online game between players, where one pilot's game must not hit harder than another's.
		/// A human pilot's guns against the computer do more the better the aim (<see cref="aimedDamage"/>).
		/// </summary>
		public static int burstDamage(bool firedByComputer, bool playersFightEachOther, float missMiles, float reachMiles)
		{
			return firedByComputer || playersFightEachOther ? BurstDamage : aimedDamage(missMiles, reachMiles);
		}

		/// <summary>
		/// How far to the side of a point the line a bullet flies along passes, in miles. The bullet is at (x, y)
		/// flying on a course in degrees (0 north, 90 east); the point is at (px, py).
		/// </summary>
		public static float missDistance(float x, float y, float course, float px, float py)
		{
			double r = course * Math.PI / 180.0;
			return (float)Math.Abs((px - x) * Math.Cos(r) - (py - y) * Math.Sin(r));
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
				fireHitEvent(target, burstDamage(isAI, Options.isPlayingOnline && !Options.isStrikeMission,
					missDistance(x, y, direction, target.x, target.y),
					radius + (target is Aircraft ? AircraftHitRadius : target.radius)));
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
