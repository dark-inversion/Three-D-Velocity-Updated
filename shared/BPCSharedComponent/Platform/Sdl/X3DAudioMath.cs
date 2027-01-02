/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Platform layer added for the cross-platform port (2026).
* The 3D calculation below is ported from F3DAudio.c in FAudio (https://github.com/FNA-XNA/FAudio),
* Copyright (c) 2011-2024 Ethan Lee, Luigi Auriemma, and the MonoGame Team, used under the zlib license:
* This software is provided 'as-is', without any express or implied warranty. In no event will the authors be
* held liable for any damages arising from the use of this software. Permission is granted to anyone to use
* this software for any purpose, including commercial applications, and to alter it and redistribute it freely,
* subject to the following restrictions: 1. The origin of this software must not be misrepresented; you must not
* claim that you wrote the original software. If you use this software in a product, an acknowledgment in the
* product documentation would be appreciated but is not required. 2. Altered source versions must be plainly
* marked as such, and must not be misrepresented as being the original software. 3. This notice may not be
* removed or altered from any source distribution.
* Altered: reduced to what the game uses (one emitter channel, stereo or mono output, no cones or curves).
*/
using System;
using System.Numerics;

namespace BPCSharedComponent.Platform.Sdl
{
	/// <summary>
	/// Works out the same speaker levels X3DAudio gives the Windows version, so that positioned sounds
	/// pan and fade identically. FAudio's F3DAudio was reverse-engineered to match X3DAudio's results.
	/// The game's emitter is always one channel, with a CurveDistanceScaler of 1, no curves, no cone,
	/// an InnerRadius of 0 and a DopplerScaler of 0 (so X3DAudio never applies Doppler for the game).
	/// Positions are in X3DAudio's left-handed space: x right, y up, z forward.
	/// </summary>
	public static class X3DAudioMath
	{
		private const float pi = 3.141592654f;
		private const float twoPi = 6.283185307f;
		private const float sideRight = pi * 1.0f / 2.0f;
		private const float sideLeft = pi * 3.0f / 2.0f;
		private const float lerpMidpoint = 0.707107f;
		private const float minimumInnerRadius = 4e-7f;
		private const float equalEnergyDistance = 1e-7f;

		/// <summary>
		/// The speakers of X3DAudio's stereo layout in increasing azimuth: right (matrix row 1) then left (row 0).
		/// </summary>
		private static readonly float[] stereoAzimuths = { sideRight, sideLeft };
		private static readonly int[] stereoRows = { 1, 0 };

		/// <summary>
		/// Calculates the matrix X3DAudio returns for a one-channel emitter.
		/// </summary>
		/// <param name="listenerPosition">The listener's position.</param>
		/// <param name="listenerFront">The listener's front vector.</param>
		/// <param name="listenerTop">The listener's top vector.</param>
		/// <param name="emitterPosition">The sound's position.</param>
		/// <param name="sourceChannels">The sound's channel count. The matrix has sourceChannels * 2 entries;
		/// like X3DAudio with a one-channel emitter, only the first two are filled (entry d is for output channel d).</param>
		/// <returns>Coefficients laid out as XAudio2's SetOutputMatrix expects: [destination * sourceChannels + source].</returns>
		public static float[] CalculateStereoMatrix(Vector3 listenerPosition, Vector3 listenerFront, Vector3 listenerTop, Vector3 emitterPosition, int sourceChannels)
		{
			float[] m = new float[sourceChannels * 2];
			Vector3 emitterToListener = listenerPosition - emitterPosition;
			float distance = emitterToListener.Length();
			float attenuation = distance >= 1.0f ? 1.0f / distance : 1.0f;

			Vector3 listenerToEmitter = emitterToListener * -1.0f;
			Vector3 front = listenerFront;
			Vector3 top = listenerTop;
			Vector3 right = cross(top, front);

			float elevation = Vector3.Dot(top, listenerToEmitter);
			Vector3 projPlane = listenerToEmitter - top * elevation;
			float radialDistance = projPlane.Length();

			float all, matching, opposite;
			float normalizedRadialDist = radialDistance / minimumInnerRadius;
			if (radialDistance <= equalEnergyDistance)
			{
				all = 1.0f;
				matching = 0.0f;
				opposite = 0.0f;
			}
			else if (normalizedRadialDist <= 0.5f)
			{
				all = 1.0f - 2.0f * normalizedRadialDist;
				matching = lerp(2.0f * normalizedRadialDist, 0.0f, lerpMidpoint);
				opposite = 1.0f - all - matching;
			}
			else if (normalizedRadialDist <= 1.0f)
			{
				all = 0.0f;
				matching = lerp(2.0f * (normalizedRadialDist - 0.5f), lerpMidpoint, 1.0f);
				opposite = 1.0f - all - matching;
			}
			else
			{
				all = 0.0f;
				matching = 1.0f;
				opposite = 0.0f;
			}

			if (all > 0.0f)
			{
				float perChannel = all * attenuation / 2;
				m[0] += perChannel;
				m[1] += perChannel;
			}
			if (matching > 0.0f)
			{
				float azimuth = MathF.Atan2(Vector3.Dot(right, projPlane), Vector3.Dot(front, projPlane));
				if (azimuth < 0.0f)
					azimuth += twoPi;
				spread(azimuth, matching * attenuation, m);
			}
			if (opposite > 0.0f)
			{
				float azimuth = MathF.Atan2(Vector3.Dot(right, projPlane), Vector3.Dot(front, projPlane)) + pi;
				if (azimuth < 0.0f)
					azimuth += twoPi;
				else if (azimuth > twoPi)
					azimuth -= twoPi;
				spread(azimuth, opposite * attenuation, m);
			}
			return m;
		}

		/// <summary>
		/// The distance level X3DAudio applies to a sound: 1 up to distance 1, then 1/distance.
		/// </summary>
		public static float Attenuation(Vector3 listenerPosition, Vector3 emitterPosition)
		{
			float distance = (listenerPosition - emitterPosition).Length();
			return distance >= 1.0f ? 1.0f / distance : 1.0f;
		}

		/// <summary>
		/// Where a sound is relative to the listener, as a unit vector in OpenAL's listener-relative space
		/// (x right, y up, -z forward), for positioning it with HRTF. Zero if the sound is at the listener.
		/// </summary>
		public static Vector3 ToOpenAlDirection(Vector3 listenerPosition, Vector3 listenerFront, Vector3 listenerTop, Vector3 emitterPosition)
		{
			Vector3 toEmitter = emitterPosition - listenerPosition;
			if (toEmitter.LengthSquared() < 1e-12f)
				return Vector3.Zero;
			Vector3 front = Vector3.Normalize(listenerFront);
			Vector3 top = Vector3.Normalize(listenerTop);
			Vector3 right = cross(top, front);
			Vector3 d = new Vector3(Vector3.Dot(right, toEmitter), Vector3.Dot(top, toEmitter), -Vector3.Dot(front, toEmitter));
			return Vector3.Normalize(d);
		}

		/// <summary>
		/// Shares energy between the two speakers either side of the azimuth, linearly by angle.
		/// </summary>
		private static void spread(float emitterAzimuth, float energy, float[] m)
		{
			int i, next = 0;
			float a0 = 0.0f, a1 = 0.0f;
			int n = stereoAzimuths.Length;
			for (i = 0; i < n; i++)
			{
				a0 = stereoAzimuths[i];
				next = (i + 1) % n;
				a1 = stereoAzimuths[next];
				if (a0 < a1)
				{
					if (emitterAzimuth >= a0 && emitterAzimuth < a1)
						break;
				}
				else
				{
					if (emitterAzimuth >= a0 || emitterAzimuth < a1)
						break;
				}
			}
			if (i == n)
				i = n - 1; // Not reachable with valid input; mirrors the last pair checked.
			if (a0 > a1)
			{
				if (emitterAzimuth >= a0)
					emitterAzimuth -= twoPi;
				a0 -= twoPi;
			}
			float val = (emitterAzimuth - a0) / (a1 - a0);
			m[stereoRows[i]] += (1.0f - val) * energy;
			m[stereoRows[next]] += val * energy;
		}

		private static float lerp(float a, float x, float y)
		{
			return (1.0f - a) * x + a * y;
		}

		private static Vector3 cross(Vector3 u, Vector3 v)
		{
			return new Vector3(u.Y * v.Z - u.Z * v.Y, u.Z * v.X - u.X * v.Z, u.X * v.Y - u.Y * v.X);
		}

		/// <summary>
		/// The matrix XAudio2 gives a voice by default when it is sent to a stereo output, as measured by FAudio:
		/// a mono sound plays at full level on both sides, a stereo sound left to left and right to right.
		/// </summary>
		public static float[] DefaultStereoMatrix(int sourceChannels)
		{
			if (sourceChannels == 1)
				return new float[] { 1.0f, 1.0f };
			float[] m = new float[sourceChannels * 2];
			m[0 * sourceChannels + 0] = 1.0f;
			m[1 * sourceChannels + 1] = 1.0f;
			return m;
		}
	}
}
