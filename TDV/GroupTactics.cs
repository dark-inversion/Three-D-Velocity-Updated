/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Changes (Dec 2026, balancing): new file. How the members of a strike mission's group work together.
*/
using System;

namespace TDV
{
	/// <summary>
	/// The rules a strike mission's groups fly by (Dec 2026). A group has a stance (offensive, defensive or neutral)
	/// and something it goes after or protects. Its choppers and fighters stay with the group's ground objects
	/// instead of chasing a pilot across the map, so a pilot who follows them comes within reach of the group's
	/// SAMs, towers, tanks and ships; what one member sees, all know; and aircraft heading for a pilot come in
	/// spread out. Kept free of game state so the tests can fly it.
	/// </summary>
	public static class GroupTactics
	{
		/// <summary>A group notices a pilot this close to any of its members.</summary>
		public const float SpotMiles = 10f;
		/// <summary>With a radar station alive in the group, it notices a pilot this close.</summary>
		public const float RadarSpotMiles = 25f;
		/// <summary>Once it has noticed a pilot, or been hit, a group stays alert this long after the last sign of one.</summary>
		public const int AlertSeconds = 45;

		/// <summary>An alert group's aircraft go for a pilot within this many miles of what they stay with.</summary>
		public const float EngageMiles = 12f;
		/// <summary>They give up once the pilot is this far from it.</summary>
		public const float DisengageMiles = 16f;
		/// <summary>A neutral group that hasn't been hit only goes for a pilot this close to it.</summary>
		public const float NeutralEngageMiles = 5f;
		/// <summary>
		/// The leash: an aircraft fighting a pilot turns back once it is this far from what it stays with, whether or
		/// not the pilot follows. A pilot who does follow is led back over the group's ground defenses.
		/// </summary>
		public const float LeashMiles = 8f;
		/// <summary>Having turned back, it takes up the fight again once it is this close.</summary>
		public const float RejoinMiles = 4f;

		/// <summary>An aircraft on its way to a target with nothing to stay with turns on a pilot this close to itself.</summary>
		public const float TransitEngageMiles = 5f;
		/// <summary>The same, when the group already knows the pilot is about.</summary>
		public const float TransitAlertEngageMiles = 8f;
		/// <summary>It goes back to its way once the pilot is this far off.</summary>
		public const float TransitDisengageMiles = 10f;

		/// <summary>Where a group's aircraft should be this tick.</summary>
		public struct Station
		{
			public GroupStance stance;
			/// <summary>True for an offensive group that is after the pilots: its aircraft simply chase.</summary>
			public bool chasesPilots;
			/// <summary>
			/// True when the aircraft stay with a point (what a defensive group protects, a neutral group's own
			/// ground, or an offensive group's tanks and ships on the move). False when they are flying to a target
			/// with nothing to stay with.
			/// </summary>
			public bool tethered;
			/// <summary>The point they stay with, or the target they fly to.</summary>
			public float x, y;
			/// <summary>The group knows a pilot is about.</summary>
			public bool alerted;
			/// <summary>A member of the group has been hit.</summary>
			public bool provoked;
		}

		/// <summary>What one aircraft does this tick.</summary>
		public struct Step
		{
			/// <summary>True: fight the pilot. False: fly to (toX, toY).</summary>
			public bool pursue;
			public float toX, toY;
			/// <summary>Whether it is fighting, to pass in next tick.</summary>
			public bool engaged;
			/// <summary>True while it is heading back to what it stays with because it strayed too far.</summary>
			public bool returning;
		}

		/// <summary>
		/// What a group's chopper or fighter does this tick.
		/// </summary>
		/// <param name="engaged">Whether it was fighting last tick.</param>
		/// <param name="returning">Whether it was heading back last tick.</param>
		/// <param name="slot">Its number among the mission's aircraft, so that each circles on its own ring.</param>
		public static Step aircraftStep(Station g, float x, float y, float pilotX, float pilotY, bool engaged, bool returning, int slot)
		{
			Step s = new Step();
			if (g.chasesPilots) {
				s.pursue = true;
				s.engaged = true;
				return s;
			}
			float pilotFromSelf = distance(x, y, pilotX, pilotY);
			if (!g.tethered) {
				float within = g.alerted ? TransitAlertEngageMiles : TransitEngageMiles;
				s.engaged = engaged ? pilotFromSelf <= TransitDisengageMiles : pilotFromSelf <= within;
				s.pursue = s.engaged;
				if (!s.pursue)
					flyOrCircle(ref s, g, x, y, slot);
				return s;
			}
			float pilotFromStation = distance(g.x, g.y, pilotX, pilotY);
			float selfFromStation = distance(g.x, g.y, x, y);
			bool wants;
			if (engaged || returning)
				wants = pilotFromStation <= DisengageMiles;
			else if (g.stance == GroupStance.neutral && !g.provoked)
				wants = pilotFromStation <= NeutralEngageMiles;
			else
				wants = g.alerted && pilotFromStation <= EngageMiles;
			if (!wants) {
				flyOrCircle(ref s, g, x, y, slot);
				return s;
			}
			// It wants the fight, but not away from the group: out past the leash it comes back first.
			s.returning = returning ? selfFromStation > RejoinMiles : selfFromStation > LeashMiles;
			if (s.returning) {
				s.toX = g.x;
				s.toY = g.y;
				return s;
			}
			s.pursue = true;
			s.engaged = true;
			return s;
		}

		private static void flyOrCircle(ref Step s, Station g, float x, float y, int slot)
		{
			float[] p = circlePoint(g.x, g.y, x, y, slot);
			s.toX = p[0];
			s.toY = p[1];
		}

		/// <summary>The ring an aircraft circles on, in miles from the point it stays with: 2, 3 or 4, by its number.</summary>
		public static float ringMiles(int slot)
		{
			return 2f + Math.Abs(slot) % 3;
		}

		/// <summary>
		/// Where an aircraft circling (cx, cy) flies next: a point an eighth of the way further round its ring. Odd
		/// numbers circle one way and even the other, on rings of different sizes, so a group's aircraft don't fly
		/// in each other's wake. One that is far away is simply sent to its ring.
		/// </summary>
		public static float[] circlePoint(float cx, float cy, float x, float y, int slot)
		{
			float r = ringMiles(slot);
			double bearing = distance(cx, cy, x, y) < 0.05f ? Math.Abs(slot) * 60.0 * Math.PI / 180.0 : Math.Atan2(x - cx, y - cy);
			double next = bearing + (slot % 2 == 0 ? 1 : -1) * Math.PI / 4.0;
			return new float[] { cx + (float)(r * Math.Sin(next)), cy + (float)(r * Math.Cos(next)) };
		}

		/// <summary>Aircraft heading for a pilot are this many miles apart, side to side.</summary>
		public const float SpreadMiles = 1.5f;
		/// <summary>From this far out they fly their full distance apart.</summary>
		public const float SpreadFullMiles = 8f;
		/// <summary>This close they all turn in on the pilot.</summary>
		public const float SpreadNoneMiles = 3f;

		/// <summary>
		/// How far to the side of the pilot an aircraft with this number aims on its way in, in places:
		/// 0, 1, -1, 2, -2, 3, -3, then round again.
		/// </summary>
		public static int spreadPlace(int slot)
		{
			int k = Math.Abs(slot) % 7;
			return k == 0 ? 0 : (k % 2 == 1 ? 1 : -1) * ((k + 1) / 2);
		}

		/// <summary>
		/// Where an aircraft heading for a pilot aims: to one side of the pilot, each aircraft a different distance
		/// across the line of its approach, so that a group arrives side by side from slightly different ways rather
		/// than as one (forum report: choppers and fighters bunched up). The offset shrinks as it closes, and within
		/// SpreadNoneMiles it aims straight at the pilot.
		/// </summary>
		public static float[] spreadAim(float x, float y, float pilotX, float pilotY, int slot)
		{
			float d = distance(x, y, pilotX, pilotY);
			int place = spreadPlace(slot);
			if (place == 0 || d <= SpreadNoneMiles)
				return new float[] { pilotX, pilotY };
			float share = Math.Clamp((d - SpreadNoneMiles) / (SpreadFullMiles - SpreadNoneMiles), 0f, 1f);
			float side = place * SpreadMiles * share;
			// Across the line from the aircraft to the pilot: (dx, dy) turned a quarter to the right.
			float dx = (pilotX - x) / d, dy = (pilotY - y) / d;
			return new float[] { pilotX + dy * side, pilotY - dx * side };
		}

		public static float distance(float x1, float y1, float x2, float y2)
		{
			float dx = x2 - x1, dy = y2 - y1;
			return (float)Math.Sqrt(dx * dx + dy * dy);
		}
	}
}
