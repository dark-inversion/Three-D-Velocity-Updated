/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Android version added in 2026.
*/
using System;
using System;
using System.Collections.Generic;
using Android.App;
using Android.Content;
using Android.Hardware;
using Android.OS;
using Android.Runtime;
using Android.Views;
using BPCSharedComponent.Input;
using BPCSharedComponent.Platform;
using TDV.Touch;
using Key = BPCSharedComponent.Input.Key;

namespace TDV
{
	/// <summary>
	/// What the game sees as its keyboard and flight stick on a phone: gestures press keys (see TouchControls), and
	/// the phone's tilt is a stick with bank and nose but no throttle lever. A connected keyboard works too.
	/// </summary>
	public sealed class PhoneInput : Java.Lang.Object, IInputBackend, ISensorEventListener
	{
		/// <summary>The id the game knows the tilt "stick" by.</summary>
		public static readonly Guid TiltId = new Guid("7d1f0c5e-8a52-4b0c-9a37-0a3d5f6e1b20");
		public static readonly PhoneInput Instance = new PhoneInput();

		public readonly VirtualKeys Keys = new VirtualKeys();
		private readonly object sync = new object();
		private readonly HashSet<Key> hardware = new HashSet<Key>();
		private readonly TiltMath tilt = new TiltMath();
		private volatile bool released;
		private bool[] state = new bool[256];
		private Key[] pressed = new Key[0];
		private bool wasFlying;
		private int stickButton = -1;
		private long stickButtonUntil;
		private SensorManager sensors;

		/// <summary>True while tilt should fly the jet; otherwise the stick reads level.</summary>
		public Func<bool> TiltActive = () => false;

		private PhoneInput()
		{
		}

		public static long Now
		{
			get { return SystemClock.ElapsedRealtime(); }
		}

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
			lock (sync)
				down.UnionWith(hardware);
			foreach (Key k in down)
				now[(int)k] = true;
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

		public IReadOnlyList<Key> PressedKeys
		{
			get { return pressed; }
		}

		/// <summary>A key on a connected keyboard went down or up. Returns false for keys the game doesn't use.</summary>
		public bool HardwareKey(KeyEvent e, bool isDown)
		{
			Key k = fromEvent(e);
			if (k == Key.Unknown)
				return false;
			lock (sync) {
				if (isDown)
					hardware.Add(k);
				else
					hardware.Remove(k);
			}
			return true;
		}

		public void ReleaseEverything()
		{
			lock (sync)
				hardware.Clear();
			Keys.Clear();
		}

		private static Key fromEvent(KeyEvent e)
		{
			switch (e.KeyCode) {
				case Keycode.VolumeUp:
				case Keycode.VolumeDown:
				case Keycode.VolumeMute:
				case Keycode.Power:
				case Keycode.Home:
					return Key.Unknown;
				case Keycode.DpadUp: return Key.Up;
				case Keycode.DpadDown: return Key.Down;
				case Keycode.DpadLeft: return Key.Left;
				case Keycode.DpadRight: return Key.Right;
				case Keycode.Enter: return Key.Return;
				case Keycode.Escape: return Key.Escape;
				case Keycode.Space: return Key.Space;
				case Keycode.MoveHome: return Key.Home;
				case Keycode.MoveEnd: return Key.End;
				case Keycode.PageUp: return Key.PageUp;
				case Keycode.PageDown: return Key.PageDown;
			}
			if (e.KeyCode >= Keycode.A && e.KeyCode <= Keycode.Z)
				return Enum.Parse<Key>(e.KeyCode.ToString());
			// Android passes on Linux key numbers. Up to F12 they are the same scan codes the game uses.
			int code = e.ScanCode;
			if (code >= 1 && code <= 88 && Enum.IsDefined(typeof(Key), code))
				return (Key)code;
			switch (code) {
				case 96: return Key.NumberPadEnter;
				case 97: return Key.RightControl;
				case 98: return Key.Divide;
				case 100: return Key.RightAlt;
				case 110: return Key.Insert;
				case 111: return Key.Delete;
			}
			return Key.Unknown;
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

		public void StartSensors()
		{
			sensors ??= (SensorManager)Application.Context.GetSystemService(Context.SensorService);
			Sensor s = sensors.GetDefaultSensor(SensorType.Gravity) ?? sensors.GetDefaultSensor(SensorType.Accelerometer);
			if (s != null)
				sensors.RegisterListener(this, s, SensorDelay.Game);
		}

		public void StopSensors()
		{
			sensors?.UnregisterListener(this);
		}

		public void OnAccuracyChanged(Sensor sensor, [GeneratedEnum] SensorStatus accuracy)
		{
		}

		public void OnSensorChanged(SensorEvent e)
		{
			float x = e.Values[0], y = e.Values[1], z = e.Values[2];
			double right = x, up = y;
			// The sensor's axes belong to the phone held upright; turn them to match the way the screen is turned.
			switch (MainActivity.Rotation) {
				case SurfaceOrientation.Rotation90:
					right = -y;
					up = x;
					break;
				case SurfaceOrientation.Rotation180:
					right = -x;
					up = -y;
					break;
				case SurfaceOrientation.Rotation270:
					right = y;
					up = -x;
					break;
			}
			lock (tilt) {
				tilt.Update(right, up, z);
				// The way the phone is held as a flight begins is level.
				bool flying = Aircraft.playerIsFlying;
				if (flying && !wasFlying)
					tilt.SetLevel();
				wasFlying = flying;
			}
		}

		public void SetLevel()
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

		/// <summary>The tilt, as a joystick with only bank and nose.</summary>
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
			/// <summary>The phone's vibration.</summary>
			public int ForceFeedbackAxes { get { return PhoneVibration.Available ? 1 : 0; } }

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
				if (input.TiltActive())
					lock (input.tilt) {
						r.X = input.tilt.X;
						r.Y = input.tilt.Y;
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

			public void SetSliderRange(int minimum, int maximum)
			{
			}

			public void GetZRange(out int minimum, out int maximum)
			{
				minimum = 0;
				maximum = 11;
			}

			public void SetZRange(int minimum, int maximum)
			{
			}

			public bool InitializeForceFeedback()
			{
				return true;
			}

			public void StartEffect(ForceFeedbackEffect effect)
			{
				PhoneVibration.Play(effect);
			}

			public void StopEffect(ForceFeedbackEffect effect)
			{
			}

			public void StopEffectQuietly(ForceFeedbackEffect effect, bool unload)
			{
			}

			public void Unacquire()
			{
			}

			public void Dispose()
			{
			}
		}

		void IDisposable.Dispose()
		{
			// The game disposes its input on the way out; the listener object itself lives as long as the process.
			StopSensors();
		}
	}

	/// <summary>Short vibrations for hits, explosions and firing. Lasting effects are left out: they would shake the tilt.</summary>
	internal static class PhoneVibration
	{
		private static readonly Vibrator vibrator = (Vibrator)Application.Context.GetSystemService(Context.VibratorService);
		private static readonly Dictionary<ForceFeedbackEffect, long> playingUntil = new Dictionary<ForceFeedbackEffect, long>();

		public static bool Available
		{
			get { return vibrator != null && vibrator.HasVibrator; }
		}

		public static void Play(ForceFeedbackEffect effect)
		{
			int ms, strength;
			switch (effect) {
				case ForceFeedbackEffect.explode: ms = 900; strength = 255; break;
				case ForceFeedbackEffect.hit: ms = 100; strength = 180; break;
				case ForceFeedbackEffect.fire: ms = 25; strength = 90; break;
				case ForceFeedbackEffect.cruiseMissile: ms = 300; strength = 150; break;
				case ForceFeedbackEffect.afterburner: ms = 200; strength = 120; break;
				default: return;
			}
			long now = PhoneInput.Now;
			lock (playingUntil) {
				if (playingUntil.TryGetValue(effect, out long until) && until > now)
					return;
				playingUntil[effect] = now + ms;
			}
			try {
				vibrator.Vibrate(VibrationEffect.CreateOneShot(ms, strength));
			} catch (Exception e) {
				Android.Util.Log.Warn("TDV", "Could not vibrate: " + e.Message);
			}
		}
	}
}
