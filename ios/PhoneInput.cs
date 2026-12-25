/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* iPhone trial added in 2026.
*/
using System;
using System;
using System.Collections.Generic;
using BPCSharedComponent.Input;
using BPCSharedComponent.Platform;
using CoreMotion;
using Foundation;
using TDV.Touch;

namespace TDV
{
	/// <summary>
	/// What the game sees as its keyboard and flight stick (see android/PhoneInput.cs, which can do more: keyboards,
	/// gamepads and vibration). The tilt mathematics are the Android version's own (android/Touch).
	/// </summary>
	public sealed class PhoneInput : IInputBackend
	{
		/// <summary>The id the game knows the tilt "stick" by.</summary>
		public static readonly Guid TiltId = new Guid("7d1f0c5e-8a52-4b0c-9a37-0a3d5f6e1b20");
		public static readonly PhoneInput Instance = new PhoneInput();

		public readonly VirtualKeys Keys = new VirtualKeys();
		private readonly TiltMath tilt = new TiltMath(TiltSettings.Feel);
		private readonly ShakeDetector shake = new ShakeDetector();
		private volatile bool released;
		private bool[] state = new bool[256];
		private Key[] pressed = new Key[0];
		private bool wasFlying;
		private int stickButton = -1;
		private long stickButtonUntil;
		private const int splitSButton = 100, rollLeftButton = 101, rollRightButton = 102;
		private volatile GestureHelp explorer; // while "Try your controls" is open
		private CMMotionManager motion;

		/// <summary>True while tilt should fly the jet; otherwise the stick reads level.</summary>
		public Func<bool> TiltActive = () => false;

		public enum Steering { tilt, gamepad, keyboard }
		public Steering Steers { get { return Steering.tilt; } }

		public static long Now { get { return Environment.TickCount64; } }

		// ---- Keyboard

		public void InitializeKeyboard(IntPtr windowHandle)
		{
		}

		public bool TryAcquireKeyboard()
		{
			released = false;
			return true;
		}

		public void ReleaseKeyboard()
		{
			released = true;
		}

		public bool TryPollKeyboard()
		{
			if (released)
				return false;
			bool[] now = new bool[256];
			HashSet<Key> down = new HashSet<Key>();
			Keys.Collect(Now, down);
			foreach (Key k in down)
				now[(int)k] = true;
			TouchControls.Instance.NoticeBrawl();
			Key[] list = new Key[down.Count];
			down.CopyTo(list);
			state = now;
			pressed = list;
			return true;
		}

		public bool IsPressed(Key key)
		{
			int i = (int)key;
			return i >= 0 && i < state.Length && state[i];
		}

		public IReadOnlyList<Key> PressedKeys { get { return pressed; } }

		public void ReleaseEverything()
		{
			Keys.Clear();
		}

		// ---- Tilt

		public IReadOnlyList<GameControllerInfo> GetGameControllers()
		{
			return new GameControllerInfo[] { new GameControllerInfo(TiltId, "tilting the phone") };
		}

		public IJoystickDevice OpenJoystick(IntPtr windowHandle, Guid id)
		{
			return new TiltStick(this);
		}

		/// <summary>Starts reading how the phone is held. A simulator has no such sensor.</summary>
		public void StartSensors()
		{
			motion ??= new CMMotionManager { DeviceMotionUpdateInterval = 0.02 };
			if (!motion.DeviceMotionAvailable)
				return;
			motion.StartDeviceMotionUpdates(new NSOperationQueue { MaxConcurrentOperationCount = 1 }, (m, error) => {
				if (m == null)
					return;
				// Apple's gravity points down and counts in g; the shared code's points up and counts in metres per second squared.
				const double g = -9.81;
				lookForShake((float)(m.UserAcceleration.X * g), (float)(m.UserAcceleration.Y * g), (float)(m.UserAcceleration.Z * g));
				Gravity(m.Gravity.X * g, m.Gravity.Y * g, m.Gravity.Z * g);
			});
		}

		public void StopSensors()
		{
			motion?.StopDeviceMotionUpdates();
		}

		private void lookForShake(float x, float y, float z)
		{
			if (!(explorer != null || (Aircraft.playerIsFlying && TiltActive()))) {
				shake.Reset();
				return;
			}
			if (!shake.Update(x, y, z, Now))
				return;
			SteerByTilt();
			if (explorer != null)
				TouchControls.Instance.Explain(GestureHelp.Shake);
			else
				PhoneSpeech.Instance.SpeakThroughScreenReader("Level set", true);
		}

		/// <summary>A gravity reading pointing up, in the axes of the phone held upright.</summary>
		public void Gravity(double x, double y, double z)
		{
			// Turned to match the screen, which is always sideways: the top of the phone is to the left, or to the right.
			double right = MainActivity.TopIsLeft ? -y : y, up = MainActivity.TopIsLeft ? x : -x;
			GestureHelp help = explorer;
			lock (tilt) {
				TiltMove before = tilt.Move;
				tilt.Update(right, up, z, Now, (help != null || TiltActive()) && !shake.Shaking);
				if (tilt.Move != before && tilt.Move != TiltMove.none) {
					if (help != null)
						TouchControls.Instance.Explain(GestureHelp.Describe(tilt.Move));
					else if (tilt.Move == TiltMove.rollLeft || tilt.Move == TiltMove.rollRight)
						PhoneSpeech.Instance.SpeakThroughScreenReader(tilt.Move == TiltMove.rollLeft ? "Rolling left" : "Rolling right", true);
					SimulatorTest.Log("TDVTOUCH", "phone " + tilt.Move);
				} else if (help != null && tilt.Move == TiltMove.none)
					TouchControls.Instance.Explain(help.Tilt(tilt.X, tilt.Y));
				// The way the phone is held as a flight begins is level.
				bool flying = Aircraft.playerIsFlying;
				if (flying && !wasFlying)
					tilt.SetLevel();
				wasFlying = flying;
			}
		}

		private static int buttonFor(Aircraft.Action a, int button)
		{
			long[] b = KeyMap.getKey(a, true);
			if (b != null && b[1] >= 0)
				return (int)b[1];
			KeyMap.addKey(a, button);
			return button;
		}

		private static int buttonFor(TiltMove move)
		{
			switch (move) {
				case TiltMove.splitS: return buttonFor(Aircraft.Action.splitS, splitSButton);
				case TiltMove.rollLeft: return buttonFor(Aircraft.Action.leftBarrelRoll, rollLeftButton);
				case TiltMove.rollRight: return buttonFor(Aircraft.Action.rightBarrelRoll, rollRightButton);
				default: return -1;
			}
		}

		public void Explore(bool on)
		{
			SteerByTilt();
			explorer = on ? new GestureHelp() : null;
		}

		/// <summary>The way the phone is held now is level.</summary>
		public void SteerByTilt()
		{
			lock (tilt)
				tilt.SetLevel();
		}

		/// <summary>Presses a button of the stick for a moment, for actions that have a button but no key.</summary>
		public void PressStickButton(int button)
		{
			stickButtonUntil = Now + 200;
			stickButton = button;
		}

		private sealed class TiltStick : IJoystickDevice
		{
			private readonly PhoneInput input;

			public TiltStick(PhoneInput input)
			{
				this.input = input;
			}

			public bool IsGamepad { get { return false; } }
			public bool HasSlider { get { return false; } }
			public bool HasZAxis { get { return false; } }
			public int ForceFeedbackAxes { get { return 0; } }

			public string GetButtonName(int button)
			{
				return "Button " + (button + 1);
			}

			public void Poll()
			{
			}

			public JoystickReading Read()
			{
				JoystickReading r = new JoystickReading {
					Buttons = new bool[128],
					Sliders = new int[] { 0, 0 },
					PointOfViewControllers = new int[] { -1, -1, -1, -1 }
				};
				if (input.TiltActive() && input.explorer == null)
					lock (input.tilt) {
						// The jet flies level while the phone is shaken.
						r.X = input.shake.Shaking ? 0 : input.tilt.X;
						r.Y = input.shake.Shaking ? 0 : input.tilt.Y;
						int move = buttonFor(input.tilt.Move);
						if (move >= 0)
							r.Buttons[move] = true;
					}
				int b = input.stickButton;
				if (b >= 0 && Now < input.stickButtonUntil)
					r.Buttons[b] = true;
				return r;
			}

			public void GetSliderRange(out int minimum, out int maximum)
			{
				minimum = 0;
				maximum = 11;
			}

			public void SetSliderRange(int minimum, int maximum) { }

			public void GetZRange(out int minimum, out int maximum)
			{
				minimum = 0;
				maximum = 11;
			}

			public void SetZRange(int minimum, int maximum) { }
			public bool InitializeForceFeedback() { return false; }
			public void StartEffect(ForceFeedbackEffect effect) { }
			public void StopEffect(ForceFeedbackEffect effect) { }
			public void StopEffectQuietly(ForceFeedbackEffect effect, bool unload) { }
			public void Unacquire() { }
			public void Dispose() { }
		}

		public void Dispose()
		{
			StopSensors();
		}
	}
}
