/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Changes (2026, forum report): radar stations fire at any height and aim where the player will be (aimAt).
* Changes (2026, instant hits): no firing at a jet nearly overhead, since ground missiles now climb at a limited rate (GroundMissiles).
*/
using System;
using System.IO;
using System.Threading;
using BPCSharedComponent.VectorCalculation;

namespace TDV
{
	public class RadarTower : MissionObjectBase
	{
		private bool missileAttacker;
		public RadarTower(float x, float y, bool missileAttacker)
			: base("rs", null)
		{
			this.missileAttacker = missileAttacker;
			this.x = x;
			this.y = y;
			setSpan(0.05f, 0.05f);
			weapon.weaponIndex = WeaponTypes.missile;
			if (!Options.isLoading)
				incrementRadarCount();
			explodeString = soundPath + "d7.wav";
		}

		public RadarTower()
			: this(0f, 0f, false)
		{ }

		/// <summary>Speed of an ordinary missile fired from the ground, in mph.</summary>
		public const float MissileSpeed = 1500f;

		/// <summary>
		/// The original radar never turned, so its missiles always flew north and it almost never hit. Now it turns
		/// to where the locked player will be when the missile gets there, then fires as before.
		/// </summary>
		protected override String fireWeapon()
		{
			if (weapon.isValidLock() && weapon.inFiringRange())
			{
				Projector t = weapon.getLockedTarget();
				// A jet almost straight overhead is out of reach: the missile can't climb to it in time.
				if (!GroundMissiles.canReach(Degrees.getDistanceBetween(x, y, t.x, t.y), t.z - z, MissileSpeed))
					return null;
				direction = aimAt(x, y, t.x, t.y, t.direction, t.speed, MissileSpeed);
			}
			return base.fireWeapon();
		}

		/// <summary>
		/// The heading (0 north, 90 east) a straight missile from (x, y) must fly to meet a target at (tx, ty)
		/// heading targetDirection at targetSpeed. Speeds in mph, positions in miles. If it can't catch the target,
		/// it aims straight at it.
		/// </summary>
		public static int aimAt(float x, float y, float tx, float ty, int targetDirection, float targetSpeed, float missileSpeed)
		{
			double dx = tx - x, dy = ty - y;
			double rad = targetDirection * Math.PI / 180.0;
			double vx = targetSpeed * Math.Sin(rad), vy = targetSpeed * Math.Cos(rad);
			// |d + v t| = s t, so (v.v - s^2) t^2 + 2 (d.v) t + d.d = 0
			double a = vx * vx + vy * vy - missileSpeed * missileSpeed;
			double b = 2 * (dx * vx + dy * vy);
			double c = dx * dx + dy * dy;
			double t = -1;
			if (Math.Abs(a) < 1e-9)
			{
				if (Math.Abs(b) > 1e-9)
					t = -c / b;
			}
			else
			{
				double disc = b * b - 4 * a * c;
				if (disc >= 0)
				{
					double r = Math.Sqrt(disc);
					double t1 = (-b - r) / (2 * a), t2 = (-b + r) / (2 * a);
					t = Math.Min(t1, t2) > 0 ? Math.Min(t1, t2) : Math.Max(t1, t2);
				}
			}
			if (t <= 0)
				return Degrees.GetDegreesBetween(x, y, tx, ty);
			return Degrees.GetDegreesBetween(x, y, (float)(tx + vx * t), (float)(ty + vy * t));
		}

		private void incrementRadarCount()
		{
			if (!missileAttacker)
				Mission.radarCount++;
			else
				Mission.missileCount++;
		}

		public override void save(BinaryWriter w)
		{
			base.save(w);
			w.Write(missileAttacker);
		}

		public override bool load()
		{
			if (!base.load())
				return false;
			BinaryReader r = Common.inFile;
			missileAttacker = r.ReadBoolean();
			return true;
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
				//if ((Mission.isDestroyingRadar && !missileAttacker)
				//|| (Mission.isMissileAttack && missileAttacker)){
				registerLock();
				fireWeapon();
			}
		}

		protected override void performDeaths()
		{
			if (isRequestedTerminated) //don't perform deaths if already performed
				return;
			if (hit())
			{
				if (!missileAttacker)
					Mission.radarCount--;
				else
					Mission.missileCount--;
			}
			base.performDeaths();
		}

	}
}
