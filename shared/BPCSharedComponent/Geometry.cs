/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Platform layer added for the cross-platform port (2026).
*/
using System;
using System.Numerics;

namespace BPCSharedComponent.VectorCalculation
{
	/// <summary>
	/// A ray: a starting point and a direction. Replaces SharpDX.Ray, with the same behavior.
	/// </summary>
	public struct Ray
	{
		public Vector3 Position;
		public Vector3 Direction;

		public Ray(Vector3 position, Vector3 direction)
		{
			Position = position;
			Direction = direction;
		}
	}

	/// <summary>
	/// An axis-aligned box. Replaces SharpDX.BoundingBox, with the same behavior for what the game uses.
	/// </summary>
	public struct BoundingBox
	{
		// The tolerance SharpDX's MathUtil.IsZero used.
		private const float zeroTolerance = 1e-6f;

		public Vector3 Minimum;
		public Vector3 Maximum;

		public BoundingBox(Vector3 minimum, Vector3 maximum)
		{
			Minimum = minimum;
			Maximum = maximum;
		}

		/// <summary>
		/// The eight corners, in the order SharpDX returned them.
		/// </summary>
		public Vector3[] GetCorners()
		{
			return new Vector3[] {
				new Vector3(Minimum.X, Maximum.Y, Maximum.Z),
				new Vector3(Maximum.X, Maximum.Y, Maximum.Z),
				new Vector3(Maximum.X, Minimum.Y, Maximum.Z),
				new Vector3(Minimum.X, Minimum.Y, Maximum.Z),
				new Vector3(Minimum.X, Maximum.Y, Minimum.Z),
				new Vector3(Maximum.X, Maximum.Y, Minimum.Z),
				new Vector3(Maximum.X, Minimum.Y, Minimum.Z),
				new Vector3(Minimum.X, Minimum.Y, Minimum.Z)
			};
		}

		/// <summary>
		/// Checks whether a ray hits this box (the slab method, as in SharpDX's Collision.RayIntersectsBox).
		/// </summary>
		/// <param name="ray">The ray.</param>
		/// <param name="distance">How far along the ray the box starts; 0 if the ray starts inside it or misses it.</param>
		/// <returns>True if the ray hits the box.</returns>
		public bool Intersects(ref Ray ray, out float distance)
		{
			distance = 0f;
			float tmax = float.MaxValue;
			if (!slab(ray.Position.X, ray.Direction.X, Minimum.X, Maximum.X, ref distance, ref tmax)
				|| !slab(ray.Position.Y, ray.Direction.Y, Minimum.Y, Maximum.Y, ref distance, ref tmax)
				|| !slab(ray.Position.Z, ray.Direction.Z, Minimum.Z, Maximum.Z, ref distance, ref tmax))
			{
				distance = 0f;
				return false;
			}
			return true;
		}

		private static bool slab(float position, float direction, float minimum, float maximum, ref float distance, ref float tmax)
		{
			if (Math.Abs(direction) < zeroTolerance)
				return !(position < minimum || position > maximum);
			float inverse = 1.0f / direction;
			float t1 = (minimum - position) * inverse;
			float t2 = (maximum - position) * inverse;
			if (t1 > t2)
			{
				float temp = t1;
				t1 = t2;
				t2 = temp;
			}
			distance = Math.Max(t1, distance);
			tmax = Math.Min(t2, tmax);
			return !(distance > tmax);
		}
	}
}
