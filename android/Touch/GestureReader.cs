/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Android version added in 2026.
*/
using System;
using System.Collections.Generic;

namespace TDV.Touch
{
	public enum GestureKind
	{
		/// <summary>Quick touch, reported as the fingers lift.</summary>
		tap,
		/// <summary>A second one-finger tap soon after the first, near it. Comes instead of a second <see cref="tap"/>.</summary>
		doubleTap,
		/// <summary>A one-finger tap that no second tap followed.</summary>
		singleTap,
		/// <summary>Fingers resting without moving. <see cref="released"/> follows when they lift.</summary>
		hold,
		/// <summary>Reported once the fingers have moved far enough. <see cref="released"/> follows when they lift.</summary>
		swipe,
		/// <summary>The end of a hold or swipe.</summary>
		released
	}

	public enum SwipeDirection
	{
		none,
		left,
		right,
		up,
		down
	}

	public struct Gesture
	{
		public GestureKind kind;
		public int fingers;
		public SwipeDirection direction;
		/// <summary>Where the first finger touched, in the units given to the reader.</summary>
		public float x, y;
	}

	/// <summary>
	/// Turns finger positions into taps, holds and swipes. It knows nothing about Android or the game, so the tests can
	/// feed it made-up touches. Positions are in density-independent pixels (160 to an inch), times in milliseconds.
	/// A swipe is reported while the fingers are still down, so holding on after it can mean "keep going".
	/// Not thread-safe: use it from the thread that gets the touches.
	/// </summary>
	public sealed class GestureReader
	{
		public const float SwipeDistance = 45f, DoubleTapDistance = 90f;
		public const int DoubleTapMs = 300, LongestTapMs = 450, OneFingerHoldMs = 500, TwoFingerHoldMs = 250;
		/// <summary>Fingers of one gesture don't land together, so a swipe waits this long for the others.</summary>
		public const int SettleMs = 80;

		private sealed class Finger
		{
			public float startX, startY, x, y;
			public bool down;
		}

		private readonly Action<Gesture> report;
		private readonly Dictionary<int, Finger> fingers = new Dictionary<int, Finger>();
		private long started, lastDown;
		private float firstX, firstY;
		private int count;
		private bool decided, needsRelease;
		private Gesture current;
		private bool tapWaiting;
		private Gesture waitingTap;
		private long waitingSince;

		public GestureReader(Action<Gesture> report)
		{
			this.report = report;
		}

		public void Down(int id, float x, float y, long now)
		{
			if (fingers.Count == 0)
			{
				started = now;
				firstX = x;
				firstY = y;
				count = 0;
				decided = needsRelease = false;
			}
			fingers[id] = new Finger { startX = x, startY = y, x = x, y = y, down = true };
			lastDown = now;
			if (!decided)
				count = fingers.Count;
		}

		public void Move(int id, float x, float y, long now)
		{
			Finger f;
			if (!fingers.TryGetValue(id, out f) || !f.down)
				return;
			f.x = x;
			f.y = y;
			if (!decided && now - lastDown >= SettleMs)
				checkSwipe();
		}

		public void Up(int id, float x, float y, long now)
		{
			Finger f;
			if (!fingers.TryGetValue(id, out f))
				return;
			f.x = x;
			f.y = y;
			f.down = false;
			if (decided)
			{
				release(); // the first finger to lift ends a hold or swipe
			}
			foreach (Finger other in fingers.Values)
				if (other.down)
					return;
			if (!decided)
			{
				checkSwipe();
				if (decided)
					release();
				else if (now - started <= LongestTapMs)
					tapped(now);
			}
			fingers.Clear();
		}

		/// <summary>The system took the touch away (a notification, or a system gesture).</summary>
		public void Cancel()
		{
			release();
			fingers.Clear();
			tapWaiting = false;
		}

		/// <summary>Call often, also while nothing moves: holds and single taps depend on time passing.</summary>
		public void Tick(long now)
		{
			if (tapWaiting && fingers.Count == 0 && now - waitingSince > DoubleTapMs)
			{
				tapWaiting = false;
				waitingTap.kind = GestureKind.singleTap;
				report(waitingTap);
			}
			if (fingers.Count == 0 || decided)
				return;
			foreach (Finger f in fingers.Values)
				if (!f.down)
					return; // lifting already
			if (now - lastDown >= SettleMs)
				checkSwipe();
			if (decided || count > 2)
				return;
			if (now - lastDown >= (count == 1 ? OneFingerHoldMs : TwoFingerHoldMs))
				decide(GestureKind.hold, SwipeDirection.none);
		}

		private void checkSwipe()
		{
			float dx = 0, dy = 0;
			foreach (Finger f in fingers.Values)
			{
				dx += f.x - f.startX;
				dy += f.y - f.startY;
			}
			dx /= fingers.Count;
			dy /= fingers.Count;
			if (Math.Max(Math.Abs(dx), Math.Abs(dy)) < SwipeDistance)
				return;
			decide(GestureKind.swipe, Math.Abs(dx) > Math.Abs(dy)
				? (dx < 0 ? SwipeDirection.left : SwipeDirection.right)
				: (dy < 0 ? SwipeDirection.up : SwipeDirection.down));
		}

		private void decide(GestureKind kind, SwipeDirection direction)
		{
			decided = needsRelease = true;
			tapWaiting = false;
			current = new Gesture { kind = kind, fingers = count, direction = direction, x = firstX, y = firstY };
			report(current);
		}

		private void release()
		{
			if (!needsRelease)
				return;
			needsRelease = false;
			Gesture g = current;
			g.kind = GestureKind.released;
			report(g);
		}

		private void tapped(long now)
		{
			Gesture g = new Gesture { kind = GestureKind.tap, fingers = count, x = firstX, y = firstY };
			if (count == 1 && tapWaiting && started - waitingSince <= DoubleTapMs
				&& Math.Abs(g.x - waitingTap.x) <= DoubleTapDistance && Math.Abs(g.y - waitingTap.y) <= DoubleTapDistance)
			{
				tapWaiting = false;
				g.kind = GestureKind.doubleTap;
				report(g);
				return;
			}
			tapWaiting = count == 1;
			waitingTap = g;
			waitingSince = now;
			report(g);
		}
	}
}
