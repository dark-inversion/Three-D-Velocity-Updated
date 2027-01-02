/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Added for the cross-platform port (2026).
*/

namespace BPCSharedComponent.Platform.Windows
{
	/// <summary>
	/// Wraps a game controller so that, while another program is in front, its buttons read as released and its hat
	/// as centered. Axes are passed through unchanged (the game is paused then anyway), so centering and calibration
	/// aren't disturbed. Rumble and force feedback still go to the real device.
	/// </summary>
	internal sealed class FocusGatedJoystick : IJoystickDevice
	{
		private readonly IJoystickDevice inner;

		public FocusGatedJoystick(IJoystickDevice inner)
		{
			this.inner = inner;
		}

		public bool IsGamepad { get { return inner.IsGamepad; } }
		public string GetButtonName(int button) { return inner.GetButtonName(button); }
		public bool HasSlider { get { return inner.HasSlider; } }
		public bool HasZAxis { get { return inner.HasZAxis; } }
		public int ForceFeedbackAxes { get { return inner.ForceFeedbackAxes; } }
		public void Poll() { inner.Poll(); }

		public JoystickReading Read()
		{
			JoystickReading r = inner.Read();
			if (r == null || GameFocus.GameIsInFront)
				return r;
			return HideButtons(r);
		}

		/// <summary>
		/// A copy of the reading with every button released and every hat centered.
		/// </summary>
		internal static JoystickReading HideButtons(JoystickReading r)
		{
			int[] hats = new int[r.PointOfViewControllers.Length];
			for (int i = 0; i < hats.Length; i++)
				hats[i] = -1;
			return new JoystickReading
			{
				X = r.X,
				Y = r.Y,
				Z = r.Z,
				RotationZ = r.RotationZ,
				Sliders = r.Sliders,
				Buttons = new bool[r.Buttons.Length],
				PointOfViewControllers = hats,
				Hidden = true
			};
		}

		public void GetSliderRange(out int minimum, out int maximum) { inner.GetSliderRange(out minimum, out maximum); }
		public void SetSliderRange(int minimum, int maximum) { inner.SetSliderRange(minimum, maximum); }
		public void GetZRange(out int minimum, out int maximum) { inner.GetZRange(out minimum, out maximum); }
		public void SetZRange(int minimum, int maximum) { inner.SetZRange(minimum, maximum); }
		public bool InitializeForceFeedback() { return inner.InitializeForceFeedback(); }
		public void StartEffect(ForceFeedbackEffect effect) { inner.StartEffect(effect); }
		public void StopEffect(ForceFeedbackEffect effect) { inner.StopEffect(effect); }
		public void StopEffectQuietly(ForceFeedbackEffect effect, bool unload) { inner.StopEffectQuietly(effect, unload); }
		public void Unacquire() { inner.Unacquire(); }
		public void Dispose() { inner.Dispose(); }
	}
}
