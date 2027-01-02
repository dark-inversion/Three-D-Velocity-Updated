/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Changes (Dec 30 2026): an allied tower, and one firing at an allied ground unit, aims before it fires.
* Changes (2026, instant hits): no firing at a jet nearly overhead (GroundMissiles).
*/
using System;
using System.Threading;
using BPCSharedComponent.VectorCalculation;

namespace TDV
{
	public class GuardTower : MissionObjectBase
	{
		public GuardTower(float x, float y)
			: base("gt", null)
		{
			this.x = x;
			this.y = y;
			setSpan(0.1f, 0.1f);
			weapon.weaponIndex = WeaponTypes.missile;
			weapon.setAmmunitionFor(WeaponTypes.missile, 30);
			explodeString = soundPath + "d7.wav";
		}

		public GuardTower()
			: this(0f, 0f)
		{ }

		/// <summary>
		/// Doesn't fire at a jet nearly overhead: ground missiles climb at a limited rate (GroundMissiles), so the
		/// missile would pass underneath.
		/// </summary>
		protected override String fireWeapon()
		{
			if (weapon.isValidLock())
			{
				Projector t = weapon.getLockedTarget();
				if (t != null && !GroundMissiles.canReach(Degrees.getDistanceBetween(x, y, t.x, t.y), t.z - z, RadarTower.MissileSpeed))
					return null;
				// The original tower never turns, so in classic flight its missiles fly north whatever it fires at. That's left
				// alone for enemy towers firing at jets.
				if (t != null && (isAllied || !(t is Aircraft)) && weapon.inFiringRange())
					direction = RadarTower.aimAt(x, y, t.x, t.y, t.direction, t.speed, RadarTower.MissileSpeed);
			}
			return base.fireWeapon();
		}

		public override void move()
		{
			performDeaths();
			if (readyToTerminate())
			{
				isProjectorStopped = true;
				return;
			}

			if (!isRequestedTerminated)
			{
				registerLock();
				fireWeapon();
			}
		}

	}
}
