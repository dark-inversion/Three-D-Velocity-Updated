/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Added for the cross-platform port (2026).
*/
namespace BPCSharedComponent.Platform
{
	/// <summary>
	/// What the game sees from a controller that was unplugged (or that Windows took away) while the game runs,
	/// and how often it tries to get it back. Reading such a device used to throw (DIERR_INPUTLOST) and crash the game.
	/// </summary>
	public sealed class LostController
	{
		/// <summary>How long to wait between attempts to get the controller back, so a missing stick costs almost nothing.</summary>
		public const double RetryEverySeconds = 0.5;

		private double nextRetry = double.NegativeInfinity;

		/// <summary>True while the controller can't be read.</summary>
		public bool IsLost { get; private set; }

		/// <summary>Notes that reading failed. The first failure allows a retry straight away.</summary>
		public void Failed(double now)
		{
			if (!IsLost)
				nextRetry = now;
			IsLost = true;
		}

		/// <summary>Notes that the controller was read again.</summary>
		public void Recovered()
		{
			IsLost = false;
			nextRetry = double.NegativeInfinity;
		}

		/// <summary>True when it's time to try getting the controller back. Each true pushes the next try back.</summary>
		public bool ShouldRetry(double now)
		{
			if (!IsLost || now < nextRetry)
				return false;
			nextRetry = now + RetryEverySeconds;
			return true;
		}

		/// <summary>
		/// The stick at rest: centered (so the jet doesn't keep banking or pitching where it was when the cable came
		/// out), every button let go and every hat centered. The throttle lever stays where it was, so the engine
		/// doesn't jump to idle or full power.
		/// </summary>
		public static JoystickReading Resting(JoystickReading last)
		{
			if (last == null)
				return new JoystickReading { Buttons = new bool[128], PointOfViewControllers = new int[] { -1, -1, -1, -1 } };
			int[] hats = new int[last.PointOfViewControllers.Length];
			for (int i = 0; i < hats.Length; i++)
				hats[i] = -1;
			return new JoystickReading
			{
				X = 0,
				Y = 0,
				Z = last.Z,
				RotationZ = 0,
				Sliders = (int[])last.Sliders.Clone(),
				Buttons = new bool[last.Buttons.Length],
				PointOfViewControllers = hats,
				Hidden = last.Hidden
			};
		}
	}
}
