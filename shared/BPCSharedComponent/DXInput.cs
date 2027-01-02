/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Changes (2026, forum request): menuStickStep lets a gamepad's left stick move through menus.
*/
using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using BPCSharedComponent.Platform;


namespace BPCSharedComponent.Input
{
	/// <summary>
	/// Keyboard and joystick input for the game. The game logic (first presses, directional pad, axis centering)
	/// lives here; reading the devices is done by the platform's <see cref="IInputBackend"/>.
	/// (The name comes from DirectInput, which this class used directly before the platform layer.)
	/// </summary>
	public static class DXInput
	{
		/// <summary>
		/// The states of initializing force feedback.
		/// </summary>
		public enum ForceFeedbackStatus
		{
			/// <summary>
			/// No force feedback is available.
			/// </summary>
			noForceFeedback,
			/// <summary>
			/// Force feedback is available but could not be initialized.
			/// </summary>
			couldNotInitialize,
			/// <summary>
			/// Force feedback is initialized.
			/// </summary>
			initialized
		}
		/// <summary>
		///Represents position of directional or point-of-view pad
		/// </summary>
		public enum DirectionalPadPositions
		{
			neutral = -1,
			up = 0,
			right = 9000,
			down = 18000,
			left = 27000
		}
		private static DirectionalPadPositions
			lastDPPosition = DirectionalPadPositions.neutral;
		private static bool[] TheKeys = new bool[212];
		public static bool useSlider;
		public static bool useZ;
		private static bool[] TheJSButtons;
		private static bool keyboardAcquired;
		private static bool keyboardInitialized;

		private static IJoystickDevice JSDevice;
		/// <summary>
		/// Android: set while the player flies with a connected keyboard, so the game takes the keys for everything, as if
		/// there were no stick, although the phone's tilt is still there to go back to.
		/// </summary>
		public static volatile bool stickRests;
		/// <summary>
		/// Check this flag before initiating any force feedback calls.
		/// </summary>
		public static bool forceFeedbackEnabled;
		public static int JSXCenter;
		public static int JSYCenter;
		public static int JSZCenter;
		public static int JSRZCenter;

		private static IInputBackend backend
		{
			get { return PlatformServices.Input; }
		}

		/// <summary>
		/// Gets the state of the joystick device.
		/// </summary>
		public static JoystickReading JSState
		{
			get { return (JSDevice.Read()); }
		}

		/// <summary>
		/// Lists the game controllers that are plugged in.
		/// </summary>
		public static IReadOnlyList<GameControllerInfo> getGameControllers()
		{
			return backend.GetGameControllers();
		}

		/// <summary>
		/// Initializes input and acquires the default keyboard. The keyboard is only read while the window has the focus.
		/// </summary>
		/// <param name="Handle">The handle of the application form. When the specified window loses focus, the keyboard is no longer read.</param>
		public static void DInputInit(IntPtr Handle)
		{
			backend.InitializeKeyboard(Handle);
			keyboardInitialized = true;
		}

		/// <summary>
		/// Initializes a joystick device using the specified global unique identifier.
		/// </summary>
		/// <param name="handle">A pointer to the application's master form.</param>
		/// <param name="g">The GUID of the device to initialize.</param>
		public static ForceFeedbackStatus DInputInit(IntPtr handle, Guid g)
		{
			if (JSDevice != null)
			{
				releaseDevice();
				JSDevice = null;
			}

			JSDevice = backend.OpenJoystick(handle, g);
			useSlider = JSDevice.HasSlider;
			useZ = JSDevice.HasZAxis;
			if (useSlider && useZ)
				useSlider = false;
			updateJSState();
			TheJSButtons = JSState.Buttons;
			if (JSDevice.ForceFeedbackAxes > 0)
			{
				if (!JSDevice.InitializeForceFeedback())
				{
					forceFeedbackEnabled = false;
					return ForceFeedbackStatus.couldNotInitialize;
				}
				else
				{
					forceFeedbackEnabled = true;
					return ForceFeedbackStatus.initialized;
				}
			}
			return ForceFeedbackStatus.noForceFeedback;
		}

		/// <summary>
		/// Stops reading the keyboard.
		/// </summary>
		public static void Terminate()
		{
			backend.ReleaseKeyboard();
		}

		/// <summary>
		/// Stops reading the keyboard so that a text box can receive the keys. Call <see cref="acquireKeyboard"/> afterwards.
		/// </summary>
		public static void releaseKeyboard()
		{
			backend.ReleaseKeyboard();
		}

		/// <summary>
		/// Starts reading the keyboard again after <see cref="releaseKeyboard"/>.
		/// </summary>
		public static void acquireKeyboard()
		{
			backend.TryAcquireKeyboard();
		}

		/// <summary>
		/// Checks to see if the given key is held down.
		/// </summary>
		/// <param name="k">The key to check.</param>
		/// <param name="acquire">If true, the keyboard is polled for updated data; otherwise, the last update of the keyboard is used.</param>
		/// <returns>True if the key is held down, false otherwise.</returns>
		public static bool isKeyHeldDown(Key k, bool acquire)
		{
			if ((acquire && !updateKeyboardState()) || !keyboardAcquired)
				return (false);
			return (backend.IsPressed(k));
		}

		/// Checks to see if the given key is held down. Will poll the keyboard for fresh data before checking.
		/// </summary>
		/// <param name="k">The key to check.</param>
		/// <returns>True if the key is held down, false otherwise.</returns>
		public static bool isKeyHeldDown(Key k)
		{
			return (isKeyHeldDown(k, true));
		}

		/// <summary>
		/// Checks if one of the CTRL keys is held down.
		/// </summary>
		/// <returns>True if either the left or right CTRL keys are held down, false otherwise.</returns>
		public static bool IsControl()
		{
			if (isKeyHeldDown(Key.LeftControl) || isKeyHeldDown(Key.RightControl, false))
			{
				return (true);
			}
			return (false);
		}

		/// <summary>
		/// Checks if one of the SHIFT keys is held down.
		/// </summary>
		/// <returns>True if either the left or right SHIFT keys are held down, false otherwise.</returns>
		public static bool IsShift()
		{
			if (isKeyHeldDown(Key.LeftShift) || isKeyHeldDown(Key.RightShift, false))
			{
				return (true);
			}
			return (false);
		}

		/// <summary>
		/// Checks if one of the ALT keys is held down.
		/// </summary>
		/// <returns>True if either the left or right ALT keys are held down, false otherwise.</returns>
		public static bool IsAlt()
		{
			if (isKeyHeldDown(Key.LeftAlt) || isKeyHeldDown(Key.RightAlt, false))
			{
				return (true);
			}
			return (false);
		}

		/// <summary>
		/// Checks to see if the press of this key is the first press, and optionallly polls the keyboard for the most up-to-date data.
		/// </summary>
		/// <param name="k">The key to check.</param>
		/// <param name="acquire">True if the keyboard should be polled before the key is checked, false otherwise. If false, this will save processing time where there are multiple keys to check in sequence.</param>
		/// <returns>True if this is the first press, false otherwise.</returns>
		public static bool isFirstPress(Key k, bool acquire)
		{
			if (acquire)
				updateKeyboardState();
			if (!keyboardAcquired)
			{
				TheKeys[(int)k] = false;
				return false;
			}

			if (TheKeys[(int)k] && backend.IsPressed(k))
				return (false);
			else if (!backend.IsPressed(k))
			{
				TheKeys[(int)k] = false;
				return (false);
				//if the key is not held down, treat it as it is so the program doesn't intercept it.
			}
			else
			{ //assume that theKeys(k) is false, so allow the key press
				TheKeys[(int)k] = true;
				return (true);
			}
		}

		/// <summary>
		/// Checks to see if the press of this key is the first press, and polls the keyboard for the most up-to-date data.
		/// </summary>
		/// <param name="k">The key to check.</param>
		/// <returns>True if this is the first press; else false</returns>
		public static bool isFirstPress(Key k)
		{
			return isFirstPress(k, true);
		}

		//Overloaded. Checks to see if any keys are held down. If they are, this function returns true; otherwise, it returns false.
		public static bool isKeyHeldDown()
		{
			if (!updateKeyboardState())
				return (false);

			bool pressed = false;
			foreach (Key k in backend.PressedKeys)
			{
				pressed = true;
				break;
			}
			return (pressed);
		}

		/// <summary>
		/// Checks if only one key is held down.
		/// </summary>
		/// <returns>True if only one key is held down, false otherwise.</returns>
		public static bool isSingleKeyHeldDown()
		{
			if (!updateKeyboardState())
			{
				return (false);
			}

			int count = 0;
			foreach (Key k in backend.PressedKeys)
				count++;
			return (count == 1);
		}

		/// <summary>
		/// Checks to see if any of the provided keys are held down.
		/// </summary>
		/// <param name="KeyList">The keys to check.</param>
		/// <returns>If any one of the supplied keys are held down, this method returns true. It returns false otherwise.</returns>
		public static bool isKeyHeldDown(params Key[] KeyList)
		{
			if (!updateKeyboardState())
				return (false);
			short I = 0;
			for (I = 0; I < KeyList.Length; I++)
			{
				if (backend.IsPressed(KeyList[I]))
				{
					return (true);
				}
			}
			return (false);
		}

		/// <summary>
		/// Checks if any commonly used key is held down. These include Q through P, A through L, ENTER, Z through M, LEFT and RIGHT SHIFT, LEFT and RIGHT CONTROL, LEFT and RIGHT ALT, and SPACE.
		/// </summary>
		/// <returns>True if any of the common keys are held down, false otherwise.</returns>
		public static bool IsCommonKeyHeldDown()
		{
			return (isKeyHeldDown(Key.Q, Key.W, Key.E, Key.R, Key.T, Key.Y, Key.U, Key.I, Key.O, Key.P,
			Key.A, Key.S, Key.D, Key.F, Key.G, Key.H, Key.J, Key.K, Key.L, Key.Return,
			Key.LeftShift, Key.Z, Key.X, Key.C, Key.V, Key.B, Key.N, Key.M, Key.RightShift, Key.LeftControl,
			Key.LeftAlt, Key.Space, Key.RightControl, Key.RightAlt));
		}

		/// <summary>
		/// Gets an array of all pressed keys.
		/// </summary>
		/// <returns>An array containing a list of all keys that are currently pressed, or null if no keys are pressed.</returns>
		public static Key[] getKeys()
		{
			if (!updateKeyboardState())
				return null;
			int count = backend.PressedKeys.Count;
			if (count == 0)
				return null;
			Key[] theKeys = new Key[count];
			int i = 0;
			foreach (Key k in backend.PressedKeys)
			{
				theKeys[i] = k;
				i++;
			}
			return theKeys;
		}

		/// <summary>
		/// Gets the key that is the first in a list of pressed keys.
		/// </summary>
		/// <returns>The key being pressed, or Key.unknown if polling failed.</returns>
		public static Key getKeyPressed()
		{
			if (!updateKeyboardState() || backend.PressedKeys.Count == 0)
				return Key.Unknown;
			return backend.PressedKeys[0];
		}

		/// <summary>
		/// Presents the list of buttons on a joystick that are held down in an array.
		/// </summary>
		/// <returns>An array containing all the buttons that are held down, or null if no buttons are held down.</returns>
		public static int[] getJSKeys()
		{
			if (JSDevice == null)
				return (null);
			ArrayList theKeys = new ArrayList();
			int i = 0;
			bool[] pKeys = JSState.Buttons;
			for (i = 0; i < pKeys.Length; i++)
			{
				if (isJSButtonHeldDown(i))
					theKeys.Add(i);
			}
			if (theKeys.Count > 0)
			{
				int[] theArray = new int[theKeys.Count];
				for (i = 0; i < theArray.Length; i++)
					theArray[i] = (int)theKeys[i];
				return (theArray);
			}
			return (null);
		}

		/// <summary>
		/// Checks if a modifier is held down. This includes LEFT and RIGHT SHIFT, LEFT and RIGHT CONTROL, and LEFT and RIGHT ALT.
		/// </summary>
		/// <returns>True if any of the mentioned keys are held down, false otherwise.</returns>
		public static bool isModifierHeldDown()
		{
			return (isKeyHeldDown(Key.LeftAlt, Key.RightAlt, Key.LeftControl, Key.RightControl, Key.LeftShift, Key.RightShift));
		}

		/// <summary>
		/// Checks to see if a joystick button is being held down.
		/// </summary>
		/// <returns>True if a button is held; otherwise, false.</returns>
		public static bool isJSButtonHeldDown()
		{
			if (JSDevice == null)
			{
				return false;
			}
			foreach (bool b in JSState.Buttons)
			{
				if (b)
					return true;
			}
			return false;
		}

		/// <summary>
		/// Checks to see if a joystick button is held down.
		/// </summary>
		/// <param name="b">The button to check, zero-based.</param>
		/// <returns>True if the button is held down; otherwise, false.</returns>
		public static bool isJSButtonHeldDown(int b)
		{
			if (JSDevice == null || b < 0)
			{
				return false;
			}
			bool[] buttons = JSState.Buttons;
			return b < buttons.Length && buttons[b];
		}

		public static int JSXAxis()
		{
			return (getMaskedAxis(0, JSState.X));
		}
		public static int JSYAxis()
		{
			return (getMaskedAxis(0, JSState.Y));
		}

		public static int JSZAxis()
		{
			JSDevice.GetZRange(out int minimum, out int maximum);
			return (maximum - JSState.Z
				+ minimum); //scale the values if the min range
							//is not 0
		}
		public static int JSRZAxis()
		{
			return JSState.RotationZ;
		}
		public static bool JSXAxisIsCenter()
		{
			return (JSXAxis() == 0);
		}
		public static bool JSYAxisIsCenter()
		{
			return (JSYAxis() == 0);
		}

		/// <summary>
		/// Gets the position of the directional pad. This method only looks at the first dp on the device.
		/// </summary>
		/// <returns>The position of the directional pad.</returns>
		public static DirectionalPadPositions JSDirectionalPad()
		{
			if (JSDevice == null)
			{
				return (DirectionalPadPositions.neutral);
			}
			return ((DirectionalPadPositions)JSState.PointOfViewControllers[0]);
		}

		/// <summary>
		/// Checks to see if the directional pad is centered. This method only looks at the first available dp on the device.
		/// </summary>
		/// <returns></returns>
		public static bool JSDirectionalPadIsCenter()
		{
			return (JSDirectionalPad() == DirectionalPadPositions.neutral);
		}


		/// <summary>
		/// Checks to see if this is the first time the directional pad has been pressed. For instance, if the DP is
		/// pressed and then held down, on subsequent calls this method will return FALSE.
		/// </summary>
		/// <returns>True if this is the first time the dp has been pressed, false otherwise.</returns>
		public static bool isFirstPressJSDP()
		{
			if (JSDirectionalPad() != DirectionalPadPositions.neutral)
			{
				if (lastDPPosition == JSDirectionalPad())
					return (false);
				else
				{
					lastDPPosition = JSDirectionalPad();
					return (true);
				}
			} //if !neutral

			lastDPPosition = DirectionalPadPositions.neutral;
			return (false);
		}

		/// <summary>
		/// Checks to see if the given direction is pressed for the first time on the directional pad.
		/// </summary>
		/// <param name="d">The direction to check.</param>
		/// <returns>True if the direction is pressed for the first time, otherwise false.</returns>
		public static bool isFirstPressJSDP(DirectionalPadPositions d)
		{
			if (JSDirectionalPad() != DirectionalPadPositions.neutral)
			{
				if (JSDirectionalPad() == d)
				{
					if (lastDPPosition == d)
						return (false);
					lastDPPosition = d;
					return (true);
				} //if pressing the indicated direction
				else
					return false;
			} //if !neutral
			  //if neutral  next press will pass this function and return true.
			lastDPPosition = DirectionalPadPositions.neutral;
			return (false);
		}

		private static int getMaskedAxis(int center, int realAxis)
		{
			int final = Math.Abs(center - realAxis);
			if (realAxis < center)
			{
				return (-final);
			}
			return (final);
		}

		/// <summary>
		///Because values go up as the down slider is pressed, this method will reverse the slider output so that 0 means the slider is at
		///the lower extreme value.
		/// </summary>
		/// <returns>The reversed slider output.</returns>
		public static int JSSlider()
		{
			JSDevice.GetSliderRange(out int minimum, out int maximum);
			return (maximum - JSState.Sliders[0]
				+ minimum); //scale the values if the min range
							//is not 0
		}

		public static void updateJSState()
		{
			if (JSDevice != null)
				JSDevice.Poll();
		}

		/// <summary>
		/// Checks to see if the specified button is pressed for the first time. For instance, if the button is pressed and held
		/// the first call to this method will return true, and all subsequent calls will return false until the button is no longer pressed.
		/// </summary>
		/// <param name="k">The button to check, zero-based.</param>
		/// <returns>True if this is the first press, false otherwise.</returns>
		public static bool isFirstPressJSB(int k)
		{
			if (JSDevice == null || k < 0 || k >= TheJSButtons.Length)
				return false;
			if (TheJSButtons[k] && JSState.Buttons[k])
				return false;
			else if (!JSState.Buttons[k])
			{
				TheJSButtons[k] = false;
				return false; //if the key is not held down, treat it as it is so the program doesn't intercept it.
			}
			else
			{ //assume that theKeys(k) is false, so allow the key press
				TheJSButtons[k] = true;
				return true;
			}
		}

		private static bool isKeyboardAcquired()
		{
			if (!keyboardInitialized)
				return false;
			return backend.TryAcquireKeyboard();
		}

		/// <summary>
		///Resets variables so that the next press on the dp
		///will be the first press, even if it actually isn't.
		/// </summary>
		public static void resetJSDP()
		{
			lastDPPosition = DirectionalPadPositions.neutral;
		}

		////Will reset all keys
		////so that they're first presses,
		////even if they actually aren't.
		public static void resetKeys()
		{
			int i = 0;
			for (i = 0; i <= TheKeys.Length - 1; i++)
			{
				TheKeys[i] = false;
			}
		}

		/// <summary>
		///Will reset all jsButtons so that they're first presses,
		///even if they actually aren't.
		/// </summary>
		public static void resetJSB()
		{
			if (JSDevice == null)
			{
				return;
			}
			for (int i = 0; i < TheJSButtons.Length; i++)
				TheJSButtons[i] = false;
		}

		public static bool isMenuKeyPressed()
		{
			if (!updateKeyboardState())
				return (false);
			return (backend.IsPressed(Key.Left)
				|| backend.IsPressed(Key.Right)
				|| backend.IsPressed(Key.Up)
				|| backend.IsPressed(Key.Down)
				|| backend.IsPressed(Key.Return)
				|| backend.IsPressed(Key.Escape)
				|| backend.IsPressed(Key.Home)
				|| backend.IsPressed(Key.End)
				|| isJSButtonHeldDown(0)
				|| isJSButtonHeldDown(1)
				|| !JSDirectionalPadIsCenter());
		}

		/// <summary>
		/// In case the need should arise to scale values when the device has been acquired already,
		/// this method will allow to do that.
		/// </summary>
		/// <param name="lower">The new lower range.</param>
		/// <param name="upper">The new upper range.</param>
		public static void setJSSliderRange(int lower, int upper)
		{
			if (JSDevice == null || !useSlider)
				return;
			JSDevice.SetSliderRange(lower, upper);
			updateJSState();
		}


		/// <summary>
		/// In case the need should arise to scale values when the device has been acquired already,
		/// this method will allow to do that.
		/// </summary>
		/// <param name="lower">The new lower range.</param>
		/// <param name="upper">The new upper range.</param>
		public static void setJSZRange(int lower, int upper)
		{
			if (JSDevice == null || !useZ)
				return;
			JSDevice.SetZRange(lower, upper);
			updateJSState();
		}

		//updates the state of the keyboard,
		//returns true if successful, false otherwise eg.
		//keyboard not acquired.
		//Method also modifies keyboardAcquired, in case a call to this method
		//fails; other programs don't have to keep
		//processing this method to see if
		//keyboard is not acquired.
		public static bool updateKeyboardState()
		{
			bool was = keyboardAcquired;
			if (isKeyboardAcquired() && backend.TryPollKeyboard())
				keyboardAcquired = true;
			else
				keyboardAcquired = false;
			// Only the changes are logged, so a window that can't get the keyboard doesn't flood trace.log.
			if (was != keyboardAcquired)
				System.Diagnostics.Trace.WriteLine(keyboardAcquired ? "Keyboard: reading keys again." : "Keyboard: can't read keys (the game window isn't in front, or Windows refused).");
			return keyboardAcquired;
		}

		/// <summary>
		/// Starts the specified forcefeedback effect.
		/// </summary>
		/// <param name="effect">The effect to start.</param>
		private static void startEffect(ForceFeedbackEffect effect)
		{
			if (!forceFeedbackEnabled)
				return;
			JSDevice.StartEffect(effect);
		}

		public static void startAfterburnerEffect()
		{
			startEffect(ForceFeedbackEffect.afterburner);
		}

		public static void stopAfterburnerEffect()
		{
			if (!forceFeedbackEnabled)
				return;
			try
			{
				JSDevice.StopEffect(ForceFeedbackEffect.afterburner);
			}
			catch
			{
				//silently fail
			}
		}

		public static void startGForceEffect()
		{
			startEffect(ForceFeedbackEffect.gForce);
		}

		public static void stopGForceEffect()
		{
			if (!forceFeedbackEnabled)
				return;

			JSDevice.StopEffect(ForceFeedbackEffect.gForce);
		}

		public static void startCruiseMissileEffect()
		{
			startEffect(ForceFeedbackEffect.cruiseMissile);
		}

		public static void stopCruiseMissileEffect()
		{
			if (!forceFeedbackEnabled)
				return;

			JSDevice.StopEffect(ForceFeedbackEffect.cruiseMissile);
		}

		public static void startFireEffect()
		{
			startEffect(ForceFeedbackEffect.fire);
		}

		public static void startExplodeEffect()
		{
			startEffect(ForceFeedbackEffect.explode);
		}

		public static void startHitEffect()
		{
			startEffect(ForceFeedbackEffect.hit);
		}

		public static void unacquireJoystick(bool destroyOjbect)
		{
			if (JSDevice != null)
			{
				unloadEffect(ForceFeedbackEffect.afterburner, destroyOjbect);
				unloadEffect(ForceFeedbackEffect.cruiseMissile, destroyOjbect);
				unloadEffect(ForceFeedbackEffect.fire, destroyOjbect);
				unloadEffect(ForceFeedbackEffect.gForce, destroyOjbect);
				unloadEffect(ForceFeedbackEffect.hit, destroyOjbect);
				if (destroyOjbect)
				{
					unloadEffect2(true); //these effects were not stopped in game,
										 //but we've been requested to unacquire the joystick.
					releaseDevice();
					JSDevice = null;
					forceFeedbackEnabled = false;
				} //if destroyObject
			} //if jsdevice != null
		}

		private static void unloadEffect(ForceFeedbackEffect e, bool unload)
		{
			if (forceFeedbackEnabled)
				JSDevice.StopEffectQuietly(e, unload);
		}

		//Called by cleanup method after effects are done playing.
		//Method intended to clean up effects that should not be prematurely stopped,
		//for instance, an effect of player's mobile blowing up.
		public static void unloadEffect2(bool unload)
		{
			unloadEffect(ForceFeedbackEffect.explode, unload);
		}


		public static void waitTillNothingHeld()
		{
			while (isKeyHeldDown() || isJSButtonHeldDown())
				Thread.Sleep(100);
		}

		public static void cleanUp()
		{
			if (JSDevice != null)
				JSDevice.Dispose();
			backend.Dispose();
		}

		public static bool isJSEnabled()
		{
			return JSDevice != null && !stickRests;
		}

		private static readonly MenuStick menuStick = new MenuStick();

		/// <summary>
		/// A gamepad's left stick as a menu step: -1 for the item before (up or left), 1 for the item after (down or
		/// right), 0 for none. Always 0 for flight sticks, which rest off-center more often and fly the jet.
		/// </summary>
		public static int menuStickStep()
		{
			if (JSDevice == null || !JSDevice.IsGamepad)
				return 0;
			JoystickReading r = JSState;
			if (r == null || r.Hidden)
				return menuStick.Step(0, 0, Environment.TickCount64);
			// A gamepad reads its left stick as X from -5 to 5 and Y from -9 to 9 (down is positive).
			return menuStick.Step(r.X / (double)JoystickReading.XRange, r.Y / 9.0, Environment.TickCount64);
		}

		/// <summary>Called when a menu opens, so a stick already held over doesn't move it.</summary>
		public static void primeMenuStick()
		{
			if (JSDevice == null || !JSDevice.IsGamepad)
				return;
			JoystickReading r = JSState;
			if (r != null && !r.Hidden)
				menuStick.Prime(r.X / (double)JoystickReading.XRange, r.Y / 9.0);
		}

		/// <summary>
		/// True if the game controller in use is a gamepad (Xbox, PlayStation and the like) rather than a flight stick.
		/// </summary>
		public static bool isGamepad()
		{
			return JSDevice != null && JSDevice.IsGamepad;
		}

		/// <summary>
		/// The spoken name of a button on the game controller in use, such as "A", "Cross" or "Button 3".
		/// </summary>
		public static string getJSButtonName(int button)
		{
			if (JSDevice == null)
				return "Button " + (button + 1);
			return JSDevice.GetButtonName(button);
		}

		/// <summary>
		/// Gives the controller back. A flight stick is only unacquired, as the game always did; a gamepad is also closed,
		/// since it is opened again when chosen.
		/// </summary>
		private static void releaseDevice()
		{
			JSDevice.Unacquire();
			if (JSDevice.IsGamepad)
				JSDevice.Dispose();
		}
	}
}
