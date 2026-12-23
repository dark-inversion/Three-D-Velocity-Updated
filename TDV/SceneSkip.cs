/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Added Dec 2026 (forum report): Enter or Q skips the refueler's radio calls.
*/
using System;
using BPCSharedComponent.Input;

namespace TDV
{
	/// <summary>
	/// Watches for the player skipping a scene, from when it is made. Enter or Q skips at once; one already held as the
	/// scene starts has to be let go first, so it doesn't skip by accident. Any other key or a controller button skips
	/// after 3 seconds, as the game's scenes always have.
	/// </summary>
	public class SceneSkip
	{
		/// <summary>How long before any key or button skips.</summary>
		public const int AnyKeyAfterMs = 3000;

		private readonly bool anyKey;
		private readonly long startedMs;
		private bool wasHeld;

		/// <param name="anyKey">False if only Enter and Q skip, for calls that play while the player is flying.</param>
		public SceneSkip(bool anyKey = true) : this(anyKey, skipKeyHeld(), Environment.TickCount64) { }

		public SceneSkip(bool anyKey, bool skipKeyHeld, long nowMs)
		{
			this.anyKey = anyKey;
			wasHeld = skipKeyHeld;
			startedMs = nowMs;
		}

		private static bool skipKeyHeld()
		{
			return DXInput.isKeyHeldDown(Key.Return) || DXInput.isKeyHeldDown(Key.Q);
		}

		/// <summary>True if the player is skipping the scene now. Call it often, so a quick tap isn't missed.</summary>
		public bool pressed()
		{
			return pressed(skipKeyHeld(), anyKey && (DXInput.isKeyHeldDown() || DXInput.isJSButtonHeldDown()), Environment.TickCount64);
		}

		/// <summary>The same, given what is held down now (for tests).</summary>
		public bool pressed(bool skipKeyHeld, bool anythingHeld, long nowMs)
		{
			bool fresh = skipKeyHeld && !wasHeld;
			wasHeld = skipKeyHeld;
			return fresh || (anyKey && anythingHeld && nowMs - startedMs >= AnyKeyAfterMs);
		}
	}
}
