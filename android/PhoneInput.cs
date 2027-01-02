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
		private readonly TiltMath tilt = new TiltMath(TiltSettings.Feel);
		private volatile bool released;
		private bool[] state = new bool[256];
		private Key[] pressed = new Key[0];
		private bool wasFlying;
		private int stickButton = -1;
		private long stickButtonUntil;
		// Buttons of the pretend stick for what the larger movements do, unless the player gave these actions others.
		private const int splitSButton = 100, rollLeftButton = 101, rollRightButton = 102;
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
			chooseSteering();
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
			if (Interruptions.Waiting)
			{
				if (isDown && (k == Key.Return || k == Key.Space || k == Key.P))
					Interruptions.GoOn();
				return true;
			}
			lock (sync)
			{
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
			PhoneGamepad.Instance.State.Clear();
		}

		private static Key fromEvent(KeyEvent e)
		{
			switch (e.KeyCode)
			{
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
			switch (code)
			{
				case 96: return Key.NumberPadEnter;
				case 97: return Key.RightControl;
				case 98: return Key.Divide;
				case 100: return Key.RightAlt;
				case 110: return Key.Insert;
				case 111: return Key.Delete;
			}
			return Key.Unknown;
		}

		// ---- What flies the jet: tilt, a gamepad or the keyboard

		public enum Steering { tilt, gamepad, keyboard }

		private volatile Steering steering;
		private volatile bool tiltAgain;
		private readonly object choosing = new object();

		public Steering Steers
		{
			get { return steering; }
		}

		/// <summary>The gamepad was disconnected.</summary>
		public void GamepadGone()
		{
			if (steering != Steering.gamepad)
				return;
			tiltAgain = true;
			PhoneSpeech.Instance.SpeakThroughScreenReader("Gamepad disconnected. Tilting flies the jet again, and the way you hold the phone now is level.", true);
		}

		/// <summary>
		/// Whatever the player last steered with flies the jet, so they never fight over it: any use of a gamepad, or the
		/// steering keys of a keyboard in flight. Tilt comes back when the player sets level, or the gamepad goes away.
		/// Done as the game reads its input, so nothing changes halfway through a reading.
		/// </summary>
		private void chooseSteering()
		{
			lock (choosing)
			{
				Steering now = steering;
				if (tiltAgain)
				{
					tiltAgain = false;
					now = Steering.tilt;
					SetLevel();
				}
				else if (PhoneGamepad.Instance.Connected && PhoneGamepad.Instance.State.InUse)
					now = Steering.gamepad;
				else if (Aircraft.playerIsFlying && !Common.inMenu && steeringKeyDown())
					now = Steering.keyboard;
				if (now == steering)
					return;
				bool otherMap = (now == Steering.gamepad) != (steering == Steering.gamepad);
				steering = now;
				DXInput.stickRests = now == Steering.keyboard;
				DXInput.useSlider = now == Steering.gamepad;
				Aircraft.stickRolls = now != Steering.tilt;
				Tutorial.Controls.overrideScheme = now == Steering.tilt ? new TouchScheme() : null;
				if (KeyMap.keysData != null && otherMap)
					KeyMap.readFromFile(); // gamepads have a map of their own
				if (now == Steering.gamepad)
					PhoneGamepad.Instance.State.Throttle = Aircraft.controllerChanged();
				if (Aircraft.playerIsFlying && now != Steering.tilt)
					PhoneSpeech.Instance.SpeakThroughScreenReader("Flying with the " + now + ". Swipe up with three fingers to fly by tilting again.", true);
			}
		}

		private static readonly Aircraft.Action[] steeringActions = {
			Aircraft.Action.turnLeft, Aircraft.Action.turnRight, Aircraft.Action.bankLeft, Aircraft.Action.bankRight,
			Aircraft.Action.ascend, Aircraft.Action.descend, Aircraft.Action.level, Aircraft.Action.leftBarrelRoll, Aircraft.Action.rightBarrelRoll
		};

		/// <summary>Only keys on a real keyboard: gestures press keys too.</summary>
		private bool steeringKeyDown()
		{
			lock (sync)
			{
				if (hardware.Count == 0 || KeyMap.keysData == null)
					return false;
				foreach (Aircraft.Action a in steeringActions)
				{
					long[] k = KeyMap.getKey(a);
					if (k != null && k[1] > 0 && hardware.Contains((Key)k[1]))
						return true;
				}
				return false;
			}
		}

		/// <summary>The player set level by holding the phone: tilt flies again.</summary>
		public void SteerByTilt()
		{
			if (steering == Steering.tilt)
				SetLevel();
			else
				tiltAgain = true;
		}

		// ---- Tilt

		public IReadOnlyList<GameControllerInfo> GetGameControllers()
		{
			return new GameControllerInfo[] { new GameControllerInfo(TiltId, "tilting the phone, or a connected gamepad") };
		}

		public IJoystickDevice OpenJoystick(IntPtr windowHandle, Guid id)
		{
			return new TiltStick(this);
		}

		public void StartSensors()
		{
			sensors ??= (SensorManager)Application.Context.GetSystemService(Context.SensorService);
			Sensor s = sensors.GetDefaultSensor(SensorType.Gravity) ?? sensors.GetDefaultSensor(SensorType.Accelerometer);
			if (s == null)
				return;
			sensors.RegisterListener(this, s, SensorDelay.Game);
			// For shaking, which needs gravity known on its own.
			Sensor all = sensors.GetDefaultSensor(SensorType.Accelerometer);
			if (all != null && s.Type == SensorType.Gravity)
				sensors.RegisterListener(this, all, SensorDelay.Game);
			shakes = all != null && s.Type == SensorType.Gravity;
		}

		public void StopSensors()
		{
			sensors?.UnregisterListener(this);
		}

		public void OnAccuracyChanged(Sensor sensor, [GeneratedEnum] SensorStatus accuracy)
		{
		}

		private readonly ShakeDetector shake = new ShakeDetector();
		private readonly float[] gravity = new float[3];
		private bool shakes;

		/// <summary>A shake makes the way the phone is held right after it level.</summary>
		private void lookForShake(float x, float y, float z)
		{
			if (steering != Steering.tilt || !(explorer != null || (Aircraft.playerIsFlying && TiltActive())))
			{
				shake.Reset();
				return;
			}
			if (!shake.Update(x - gravity[0], y - gravity[1], z - gravity[2], Now))
				return;
			SetLevel();
			PhoneVibration.Tick();
			if (explorer != null)
				TouchControls.Instance.Explain(GestureHelp.Shake);
			else
				PhoneSpeech.Instance.SpeakThroughScreenReader("Level set", true);
		}

		public void OnSensorChanged(SensorEvent e)
		{
			float x = e.Values[0], y = e.Values[1], z = e.Values[2];
			if (shakes)
			{
				if (e.Sensor.Type == SensorType.Accelerometer)
				{
					lookForShake(x, y, z);
					return;
				}
				gravity[0] = x;
				gravity[1] = y;
				gravity[2] = z;
			}
			double right = x, up = y;
			// The sensor's axes belong to the phone held upright; turn them to match the way the screen is turned.
			switch (MainActivity.Rotation)
			{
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
			GestureHelp help = steering == Steering.tilt ? explorer : null;
			bool steers = steering == Steering.tilt && (help != null || (TiltActive() && levelAt == 0));
			lock (tilt)
			{
				TiltMove before = tilt.Move;
				tilt.Update(right, up, z, Now, steers && !shake.Shaking);
				if (tilt.Move != before && tilt.Move != TiltMove.none)
					moveStarted(tilt.Move, help != null);
				else if (help != null && tilt.Move == TiltMove.none)
					TouchControls.Instance.Explain(help.Tilt(tilt.X, tilt.Y));
				// The way the phone is held as a flight begins is level.
				bool flying = Aircraft.playerIsFlying;
				if (flying && !wasFlying)
					tilt.SetLevel();
				wasFlying = flying;
				if (levelAt != 0 && (!flying || (TiltActive() && !Options.isPaused && Now >= levelAt)))
				{
					if (flying)
						tilt.SetLevel();
					levelAt = 0;
				}
			}
		}

		/// <summary>A short buzz, so the hand knows the phone has gone far enough.</summary>
		private static void moveStarted(TiltMove move, bool explain)
		{
			PhoneVibration.Tick();
			if (explain)
				TouchControls.Instance.Explain(GestureHelp.Describe(move));
			else if (move == TiltMove.rollLeft || move == TiltMove.rollRight)
				PhoneSpeech.Instance.SpeakThroughScreenReader(move == TiltMove.rollLeft ? "Rolling left" : "Rolling right", true);
			// Only for testing, like the speech (PhoneSpeech.cs).
			if (Android.Util.Log.IsLoggable("TDVSPEECH", Android.Util.LogPriority.Debug))
				Android.Util.Log.Debug("TDVTOUCH", "phone " + move);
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
			switch (move)
			{
				case TiltMove.splitS: return buttonFor(Aircraft.Action.splitS, splitSButton);
				case TiltMove.rollLeft: return buttonFor(Aircraft.Action.leftBarrelRoll, rollLeftButton);
				case TiltMove.rollRight: return buttonFor(Aircraft.Action.rightBarrelRoll, rollRightButton);
				default: return -1;
			}
		}

		private volatile GestureHelp explorer; // while "Try your controls" is open

		public void Explore(bool on)
		{
			SetLevel();
			explorer = on ? new GestureHelp() : null;
			if (!on && Aircraft.playerIsFlying)
				LevelAgain(500); // the explorer can also be opened in the tutorial's flight
		}

		private long levelAt; // when the way the phone is held becomes level again, or 0

		/// <summary>
		/// The player was interrupted and may hold the phone in another way now: how they hold it once the flight goes on, and
		/// at least this much later, is level. The jet flies level until then.
		/// </summary>
		public void LevelAgain(int ms)
		{
			levelAt = Now + ms;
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

		/// <summary>The stick the game sees: the tilt, with only bank and nose, or the gamepad while that is used.</summary>
		private sealed class TiltStick : IJoystickDevice
		{
			private readonly PhoneInput input;

			public TiltStick(PhoneInput input)
			{
				this.input = input;
			}

			public bool IsGamepad { get { return input.steering == Steering.gamepad; } }
			public bool HasSlider { get { return IsGamepad; } }
			public bool HasZAxis { get { return false; } }
			/// <summary>The phone's vibration.</summary>
			public int ForceFeedbackAxes { get { return PhoneVibration.Available ? 1 : 0; } }

			public string GetButtonName(int button)
			{
				return IsGamepad ? PhoneGamepad.Instance.ButtonName(button) : "Button " + (button + 1);
			}

			public void Poll()
			{
			}

			public JoystickReading Read()
			{
				JoystickReading r = new JoystickReading
				{
					Buttons = new bool[128],
					Sliders = new int[] { 0, 0 },
					PointOfViewControllers = new int[] { -1, -1, -1, -1 }
				};
				if (IsGamepad)
					PhoneGamepad.Instance.State.Read(r, Now);
				else if (input.steering == Steering.tilt && input.TiltActive() && input.levelAt == 0 && input.explorer == null)
					lock (input.tilt)
					{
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
				minimum = PhoneGamepad.Instance.State.SliderMin;
				maximum = PhoneGamepad.Instance.State.SliderMax;
			}

			public void SetSliderRange(int minimum, int maximum)
			{
				PhoneGamepad.Instance.State.SetSliderRange(minimum, maximum);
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

		public static void Tick()
		{
			vibrate(40, 160);
		}

		private static void vibrate(int ms, int strength)
		{
			// A gamepad in use shakes instead of the phone, which may be lying on a table.
			Vibrator v = PhoneInput.Instance.Steers == PhoneInput.Steering.gamepad ? PhoneGamepad.Instance.Motors : vibrator;
			if (v == null || !v.HasVibrator)
				return;
			try
			{
				v.Vibrate(VibrationEffect.CreateOneShot(ms, strength));
			}
			catch (Exception e)
			{
				Android.Util.Log.Warn("TDV", "Could not vibrate: " + e.Message);
			}
		}

		public static void Play(ForceFeedbackEffect effect)
		{
			int ms, strength;
			switch (effect)
			{
				case ForceFeedbackEffect.explode: ms = 900; strength = 255; break;
				case ForceFeedbackEffect.hit: ms = 100; strength = 180; break;
				case ForceFeedbackEffect.fire: ms = 25; strength = 90; break;
				case ForceFeedbackEffect.cruiseMissile: ms = 300; strength = 150; break;
				case ForceFeedbackEffect.afterburner: ms = 200; strength = 120; break;
				default: return;
			}
			long now = PhoneInput.Now;
			lock (playingUntil)
			{
				if (playingUntil.TryGetValue(effect, out long until) && until > now)
					return;
				playingUntil[effect] = now + ms;
			}
			vibrate(ms, strength);
		}
	}
}
