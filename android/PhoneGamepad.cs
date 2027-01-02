/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Android version added in 2026.
*/
using System;
using Android.App;
using Android.Content;
using Android.Hardware.Input;
using Android.OS;
using Android.Views;
using BPCSharedComponent.Platform;
using TDV.Touch;

namespace TDV
{
	/// <summary>
	/// The gamepad connected to the phone by Bluetooth or USB, if there is one. Android names the buttons the same on
	/// every kind; here they get the numbers the game's gamepad key map uses.
	/// </summary>
	public sealed class PhoneGamepad : Java.Lang.Object, InputManager.IInputDeviceListener
	{
		public static readonly PhoneGamepad Instance = new PhoneGamepad();

		public readonly PadState State = new PadState();
		private volatile int device = -1;
		private int vendor;
		private Vibrator motors;

		private PhoneGamepad()
		{
		}

		public bool Connected
		{
			get { return device >= 0; }
		}

		/// <summary>Finds one that is already connected and listens for others. Call once, on the main thread.</summary>
		public void Start()
		{
			InputManager manager = (InputManager)Application.Context.GetSystemService(Context.InputService);
			manager.RegisterInputDeviceListener(this, new Handler(Looper.MainLooper));
			foreach (int id in manager.GetInputDeviceIds())
				take(id);
		}

		private bool take(int id)
		{
			InputDevice d = InputDevice.GetDevice(id);
			// Some phones list odd built-in parts as gamepads; a real one has a stick and an A button.
			if (d == null || d.IsVirtual || (d.Sources & InputSourceType.Gamepad) != InputSourceType.Gamepad
				|| (d.Sources & InputSourceType.Joystick) != InputSourceType.Joystick || !d.HasKeys((int)Keycode.ButtonA)[0])
				return false;
			State.Clear();
			vendor = d.VendorId;
#pragma warning disable CA1422, CS0618 // the newer way needs Android 12
			motors = d.Vibrator;
#pragma warning restore CA1422, CS0618
			device = id;
			return true;
		}

		public void OnInputDeviceAdded(int deviceId)
		{
			if (!Connected && take(deviceId))
				PhoneSpeech.Instance.SpeakThroughScreenReader("Gamepad connected. Press a button on it to use it.", false);
		}

		public void OnInputDeviceChanged(int deviceId)
		{
		}

		public void OnInputDeviceRemoved(int deviceId)
		{
			if (deviceId != device)
				return;
			device = -1;
			motors = null;
			State.Clear();
			PhoneInput.Instance.GamepadGone();
		}

		/// <summary>Takes a button of a gamepad. Returns false if the key isn't one.</summary>
		public bool Key(KeyEvent e, bool down)
		{
			if (e.DeviceId != device)
			{
				if (!KeyEvent.IsGamepadButton(e.KeyCode) || !take(e.DeviceId))
					return false;
			}
			int button = numberOf(e.KeyCode);
			if (Interruptions.Waiting)
			{
				if (down && button >= 0)
					Interruptions.GoOn();
				return true;
			}
			if (button >= 0)
				State.SetButton(button, down);
			else
			{
				switch (e.KeyCode)
				{
					case Keycode.DpadUp: State.SetArrow(0, down); break;
					case Keycode.DpadRight: State.SetArrow(1, down); break;
					case Keycode.DpadDown: State.SetArrow(2, down); break;
					case Keycode.DpadLeft: State.SetArrow(3, down); break;
					default: return false;
				}
			}
			return true;
		}

		private static int numberOf(Keycode k)
		{
			switch (k)
			{
				case Keycode.ButtonA: return 0;
				case Keycode.ButtonB: return 1;
				case Keycode.ButtonX: return 2;
				case Keycode.ButtonY: return 3;
				case Keycode.ButtonSelect: return 4;
				case Keycode.ButtonMode: return 5;
				case Keycode.ButtonStart: return 6;
				case Keycode.ButtonThumbl: return 7;
				case Keycode.ButtonThumbr: return 8;
				case Keycode.ButtonL1: return 9;
				case Keycode.ButtonR1: return 10;
				case Keycode.MediaRecord: return 15; // Share
				default: return -1; // the triggers are axes too
			}
		}

		/// <summary>Takes a movement of a gamepad's sticks, triggers or D-pad.</summary>
		public bool Motion(MotionEvent e)
		{
			if ((e.Source & InputSourceType.Joystick) != InputSourceType.Joystick || e.ActionMasked != MotionEventActions.Move)
				return false;
			if (e.DeviceId != device && !take(e.DeviceId))
				return false;
			State.SetAxes(e.GetAxisValue(Axis.X), e.GetAxisValue(Axis.Y), e.GetAxisValue(Axis.Z),
				Math.Max(e.GetAxisValue(Axis.Ltrigger), e.GetAxisValue(Axis.Brake)), Math.Max(e.GetAxisValue(Axis.Rtrigger), e.GetAxisValue(Axis.Gas)),
				e.GetAxisValue(Axis.HatX), e.GetAxisValue(Axis.HatY));
			return true;
		}

		public Vibrator Motors
		{
			get
			{
				Vibrator v = motors;
				return v != null && v.HasVibrator ? v : null;
			}
		}

		public string ButtonName(int button)
		{
			bool sony = vendor == 0x054c, nintendo = vendor == 0x057e;
			string pick(string xbox, string playStation, string other) => sony ? playStation : nintendo ? other : xbox;
			switch (button)
			{
				case 0: return pick("A", "Cross", "B");
				case 1: return pick("B", "Circle", "A");
				case 2: return pick("X", "Square", "Y");
				case 3: return pick("Y", "Triangle", "X");
				case 4: return pick("View", "Create", "Minus");
				case 5: return pick("Xbox button", "PS button", "Home");
				case 6: return pick("Menu", "Options", "Plus");
				case 7: return pick("Left stick click", "L3", "Left stick click");
				case 8: return pick("Right stick click", "R3", "Right stick click");
				case 9: return pick("Left bumper", "L1", "L");
				case 10: return pick("Right bumper", "R1", "R");
				case 15: return pick("Share", "Mute button", "Capture");
				default: return "Button " + (button + 1);
			}
		}
	}
}
