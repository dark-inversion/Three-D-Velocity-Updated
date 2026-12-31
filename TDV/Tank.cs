/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Changes (2026, forum report): armForStrikeMission gives a strike mission's tank endless shells, fired less often.
*/
using System;
using System.Threading;
using BPCSharedComponent.ExtendedAudio;
using BPCSharedComponent.ExtendedAudio;
namespace TDV
{
	public class Tank : MissionObjectBase
	{
		private ExtendedAudioBuffer moveSound;
		private bool firstLoad;
		/// <summary>
		/// How much louder than its recording a tank's engine plays. The recording is the quietest of the ground units':
		/// even beside a tank it was drowned out by the player's own cockpit (Cory's choice, Dec 2026). At this level the
		/// two are about even within a mile.
		/// </summary>
		public const float EngineLevel = 2.5f;
		public Tank(float x, float y, Instructions i)
			: base("t", i)
		{
			firstLoad = true;
			this.x = x;
			this.y = y;
			setSpan(0.01f, 0.01f);
			neutralizeSpeed(20f);
			weapon.weaponIndex = WeaponTypes.tankMissile;
			moveSound = loadSound(soundPath + "e8.wav");
			moveSound.setVolume(EngineLevel);
			explodeString = soundPath + "d4.wav";
		}

		public Tank()
			: this(0f, 0f, new Instructions())
		{ }

		/// <summary>How often, in percent per tick, a strike mission's tank fires: about one shell every 5 seconds.</summary>
		public const int StrikeFireChance = 2;

		/// <summary>
		/// A strike mission's tank never runs out of shells and fires a little less often. With the original 10 shells
		/// at 5 percent a tick, a tank used them all up in about 20 seconds once the player came within 10 miles, and
		/// never fired again (forum report: patrolling tanks didn't fire when attacked).
		/// </summary>
		public void armForStrikeMission()
		{
			weapon.setInfiniteAmmunition(WeaponTypes.tankMissile);
			maxProbability = StrikeFireChance;
		}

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
				playSound(moveSound, false, true);
				base.updateTotalDistance();
				registerLock();
				fireWeapon();
				processRoute();
			}
		}

		protected override void performDeaths()
		{
			if (hit())
			{
				moveSound?.stop(); // may already be let go if this object ended the game
				base.performDeaths();
			}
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
