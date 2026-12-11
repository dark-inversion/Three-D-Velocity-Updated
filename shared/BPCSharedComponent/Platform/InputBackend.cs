/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Platform layer added for the cross-platform port (2026).
*/
using System;
using System.Collections.Generic;
using BPCSharedComponent.Input;

namespace BPCSharedComponent.Platform
{
	/// <summary>
	/// A game controller that is plugged in, as listed by <see cref="IInputBackend.GetGameControllers"/>.
	/// </summary>
	public sealed class GameControllerInfo
	{
		public GameControllerInfo(Guid id, string name)
		{
			Id = id;
			Name = name;
		}

		/// <summary>
		/// Identifies the controller. The game names its saved calibration file after it, so it must stay the same between runs.
		/// </summary>
		public Guid Id { get; }

		public string Name { get; }
	}

	/// <summary>
	/// The force feedback effects the game plays on a joystick.
	/// </summary>
	public enum ForceFeedbackEffect
	{
		afterburner,
		gForce,
		cruiseMissile,
		fire,
		explode,
		hit
	}

	/// <summary>
	/// One reading of a joystick. Axes are in the ranges the backend was asked to use (see <see cref="IJoystickDevice"/>).
	/// </summary>
	public sealed class JoystickReading
	{
		public int X;
		public int Y;
		public int Z;
		public int RotationZ;
		public int[] Sliders = new int[0];
		public bool[] Buttons = new bool[0];
		/// <summary>
		/// Point-of-view hats in hundredths of a degree clockwise from up, or -1 when centered.
		/// </summary>
		public int[] PointOfViewControllers = new int[0];
	}

	/// <summary>
	/// Reads the keyboard and opens game controllers. One implementation per platform.
	/// </summary>
	public interface IInputBackend : IDisposable
	{
		/// <summary>
		/// Starts reading the keyboard for the given window.
		/// </summary>
		void InitializeKeyboard(IntPtr windowHandle);

		/// <summary>
		/// Makes sure the keyboard can be read, for example after the window got the focus back.
		/// </summary>
		/// <returns>False if the keyboard can't be read right now, for example because the window doesn't have the focus.</returns>
		bool TryAcquireKeyboard();

		/// <summary>
		/// Stops reading the keyboard until <see cref="TryAcquireKeyboard"/> is called, so that a text box can have the keys.
		/// </summary>
		void ReleaseKeyboard();

		/// <summary>
		/// Takes a fresh reading of the keyboard. <see cref="IsPressed"/> and <see cref="PressedKeys"/> report this reading.
		/// </summary>
		/// <returns>False if the keyboard could not be read.</returns>
		bool TryPollKeyboard();

		/// <summary>
		/// Whether the key was down in the last reading.
		/// </summary>
		bool IsPressed(Key key);

		/// <summary>
		/// The keys that were down in the last reading.
		/// </summary>
		IReadOnlyList<Key> PressedKeys { get; }

		/// <summary>
		/// Lists the game controllers that are plugged in.
		/// </summary>
		IReadOnlyList<GameControllerInfo> GetGameControllers();

		/// <summary>
		/// Opens a game controller and starts reading it.
		/// </summary>
		/// <param name="windowHandle">The game window.</param>
		/// <param name="id">The controller's <see cref="GameControllerInfo.Id"/>.</param>
		IJoystickDevice OpenJoystick(IntPtr windowHandle, Guid id);
	}

	/// <summary>
	/// A game controller opened by <see cref="IInputBackend.OpenJoystick"/>.
	/// When opened, X reads -5 to 5, Y -9 to 9, Z and the slider 0 to 11, and rotation Z -5 to 5.
	/// </summary>
	public interface IJoystickDevice : IDisposable
	{
		bool HasSlider { get; }
		bool HasZAxis { get; }

		/// <summary>
		/// How many force feedback motors (axes) the controller has; 0 if it has none.
		/// </summary>
		int ForceFeedbackAxes { get; }

		/// <summary>
		/// Asks the controller for new data. Call before reading if the controller needs polling.
		/// </summary>
		void Poll();

		/// <summary>
		/// Reads the controller's current state.
		/// </summary>
		JoystickReading Read();

		void GetSliderRange(out int minimum, out int maximum);
		void SetSliderRange(int minimum, int maximum);
		void GetZRange(out int minimum, out int maximum);
		void SetZRange(int minimum, int maximum);

		/// <summary>
		/// Creates the force feedback effects listed in <see cref="ForceFeedbackEffect"/>.
		/// </summary>
		/// <returns>True if they were created.</returns>
		bool InitializeForceFeedback();

		/// <summary>
		/// Starts an effect unless it is already playing.
		/// </summary>
		void StartEffect(ForceFeedbackEffect effect);

		/// <summary>
		/// Stops an effect. Errors are passed on to the caller.
		/// </summary>
		void StopEffect(ForceFeedbackEffect effect);

		/// <summary>
		/// Stops an effect and frees it on the device, ignoring an effect that was never sent to the device.
		/// </summary>
		void StopEffectQuietly(ForceFeedbackEffect effect, bool unload);

		/// <summary>
		/// Gives the controller back to the system.
		/// </summary>
		void Unacquire();
	}
}
