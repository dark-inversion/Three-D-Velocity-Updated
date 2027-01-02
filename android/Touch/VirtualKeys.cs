/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Android version added in 2026.
*/
using System.Collections.Generic;
using BPCSharedComponent.Input;

namespace TDV.Touch
{
	/// <summary>
	/// Keys pressed by gestures. The game looks at which keys are down now and then, so a tap has to stay down long
	/// enough to be seen, and the next one has to wait until the game has seen the key come up.
	/// Safe to use from any thread.
	/// </summary>
	public sealed class VirtualKeys
	{
		public const int GapMs = 70;

		private sealed class Press
		{
			public Key[] keys;
			public long from, to;
		}

		private readonly object sync = new object();
		private readonly List<Press> presses = new List<Press>();
		private Key[] held;
		private long heldFrom, heldUntilAtLeast;
		private bool letGo;

		/// <summary>Presses keys together for a moment, after any presses still waiting.</summary>
		public void Tap(long now, int ms, params Key[] keys)
		{
			lock (sync)
			{
				long from = afterPresses(now);
				presses.Add(new Press { keys = keys, from = from, to = from + ms });
			}
		}

		private long afterPresses(long now)
		{
			long from = now;
			foreach (Press p in presses)
				if (p.to + GapMs > from)
					from = p.to + GapMs;
			return from;
		}

		/// <summary>
		/// Holds keys down until <see cref="Release"/>, and at least for the given time. Like a tap it waits for presses
		/// before it: after a readout the game does nothing until it has seen every key up, so a throttle swipe
		/// straight after one would do nothing until the finger was lifted, with the game standing still.
		/// </summary>
		public void Hold(long now, int atLeastMs, params Key[] keys)
		{
			lock (sync)
			{
				held = keys;
				heldFrom = afterPresses(now);
				heldUntilAtLeast = heldFrom + atLeastMs;
				letGo = false;
			}
		}

		public void Release()
		{
			lock (sync)
				letGo = true;
		}

		/// <summary>Lets go of everything and forgets waiting presses.</summary>
		public void Clear()
		{
			lock (sync)
			{
				presses.Clear();
				held = null;
			}
		}

		/// <summary>Adds the keys that are down now to the list.</summary>
		public void Collect(long now, ICollection<Key> down)
		{
			lock (sync)
			{
				if (held != null && letGo && now >= heldUntilAtLeast)
					held = null;
				if (held != null && now >= heldFrom)
					foreach (Key k in held)
						down.Add(k);
				presses.RemoveAll(p => p.to + GapMs < now);
				foreach (Press p in presses)
					if (now >= p.from && now < p.to)
						foreach (Key k in p.keys)
							down.Add(k);
			}
		}
	}
}
