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
* Changes (Dec 2026, balancing): that range was too wide. A human pilot's burst now does 40 dead ahead, down to 36 at
* 10 degrees or more off the nose.
* Changes (Dec 30 2026): the story keeps the guns it had: 11 bullets and 30 damage a burst, whoever fires.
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
		/// <summary>The bullets in a burst and the damage it does in the story missions, whoever fires.</summary>
		public const int StoryBulletsPerBurst = 11, StoryBurstDamage = 30;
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
		/// Damage a hitting burst from a human pilot does against the computer when the target is dead ahead
		/// (Dec 2026, balancing): a quarter more than <see cref="BurstDamage"/>. It was 48 for a few days.
		/// </summary>
		public const int PlayerBurstDamage = 40;
		/// <summary>What the same burst does when the target is <see cref="FalloffDegrees"/> or more off the nose.</summary>
		public const int PlayerEdgeDamage = 36;
		/// <summary>How far off the nose a target is, in degrees, when a human pilot's burst is down to <see cref="PlayerEdgeDamage"/>.</summary>
		public const float FalloffDegrees = 10f;

		/// <summary>
		/// What a human pilot's burst does against the computer, by aim: <see cref="PlayerBurstDamage"/> with the
		/// target dead ahead, falling evenly to <see cref="PlayerEdgeDamage"/> at <see cref="FalloffDegrees"/> off the
		/// nose and staying there beyond it. It used to fall from 48 to 24 across the width of the target, which
		/// players found far too wide a range.
		/// </summary>
		/// <param name="offDegrees">How far off the firing jet's nose the target was hit, in degrees.</param>
		public static int aimedDamage(float offDegrees)
		{
			float off = Math.Clamp(Math.Abs(offDegrees) / FalloffDegrees, 0f, 1f);
			return (int)Math.Round(PlayerBurstDamage - (PlayerBurstDamage - PlayerEdgeDamage) * off, MidpointRounding.AwayFromZero);
		}

		/// <summary>
		/// What a hitting burst does. Computer pilots' guns do <see cref="BurstDamage"/> wherever they hit, and so do
		/// everyone's in an online game between players, where one pilot's game must not hit harder than another's.
		/// A human pilot's guns against the computer do a little more the better the aim (<see cref="aimedDamage"/>).
		/// </summary>
		public static int burstDamage(bool firedByComputer, bool playersFightEachOther, float offDegrees)
		{
			return firedByComputer || playersFightEachOther ? BurstDamage : aimedDamage(offDegrees);
		}

		/// <summary>
		/// How far off a course a point is, in degrees from 0 (dead ahead) to 180. The course is flown from (x, y)
		/// in degrees (0 north, 90 east); the point is at (px, py).
		/// </summary>
		public static float offDegrees(float x, float y, float course, float px, float py)
		{
			float dx = px - x, dy = py - y;
			if (dx == 0f && dy == 0f)
				return 0f;
			double off = Math.Abs(Math.Atan2(dx, dy) * 180.0 / Math.PI - course) % 360.0;
			return (float)(off > 180.0 ? 360.0 - off : off);
		}

		// Where the jet was when it fired, to tell how far off its nose the target is when hit.
		private readonly float firedX, firedY;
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
			firedX = weapon.creator.x;
			firedY = weapon.creator.y;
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
				fireHitEvent(target, Options.isStory ? StoryBurstDamage : burstDamage(isAI, Options.isPlayingOnline && !Options.isStrikeMission,
					offDegrees(firedX, firedY, direction, target.x, target.y)));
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
