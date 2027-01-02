/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Gamepad support added for the cross-platform port (2026).
* Changes (2026, forum report): every read takes in new data from SDL, so Windows menus no longer freeze after A.
*/
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

namespace BPCSharedComponent.Platform.Sdl
{
	/// <summary>
	/// Finds and opens gamepads (Xbox, PlayStation, Switch and similar controllers) through SDL3's gamepad API,
	/// which knows the layout of each model. Used by every platform: on the Mac and Linux SDL is already running;
	/// on Windows, where DirectInput still reads the keyboard and flight sticks, SDL is started for gamepads only.
	/// </summary>
	public static unsafe class SdlGamepads
	{
		private static readonly object initLock = new object();
		private static bool tried;
		private static bool available;

		/// <summary>
		/// Starts SDL's gamepad support if it isn't running yet.
		/// </summary>
		/// <returns>False if SDL3 can't be loaded or started; gamepads are then left to the platform's own input.</returns>
		public static bool EnsureStarted()
		{
			lock (initLock)
			{
				if (tried)
					return available;
				tried = true;
				try
				{
					if (SDL.SDL_WasInit(SDL.INIT_GAMEPAD) != 0)
					{
						available = true;
						return true;
					}
					// The game has no SDL window on Windows: read controllers on SDL's own thread, and
					// whether or not an SDL window has the focus.
					SDL.SetHint("SDL_JOYSTICK_THREAD", "1");
					SDL.SetHint("SDL_JOYSTICK_ALLOW_BACKGROUND_EVENTS", "1");
					available = SDL.SDL_Init(SDL.INIT_JOYSTICK | SDL.INIT_GAMEPAD) != 0;
				}
				catch (DllNotFoundException)
				{
					available = false;
				}
				catch (EntryPointNotFoundException)
				{
					available = false;
				}
				catch (BadImageFormatException)
				{
					available = false;
				}
				return available;
			}
		}

		internal static Guid GuidOf(uint id)
		{
			SDL.Guid16 g = SDL.SDL_GetJoystickGUIDForID(id);
			byte[] b = new byte[16];
			for (int i = 0; i < 16; i++)
				b[i] = g.data[i];
			return new Guid(b);
		}

		/// <summary>
		/// One plugged-in gamepad.
		/// </summary>
		public struct Pad
		{
			public GameControllerInfo Info;
			public ushort VendorId;
			public ushort ProductId;
		}

		/// <summary>
		/// Lists the gamepads that are plugged in. Empty if SDL isn't available.
		/// </summary>
		public static List<Pad> List()
		{
			List<Pad> list = new List<Pad>();
			if (!EnsureStarted())
				return list;
			SDL.SDL_UpdateJoysticks(); // picks up controllers plugged in since the last look
			int count;
			uint* ids = SDL.SDL_GetJoysticks(&count);
			if (ids == null)
				return list;
			try
			{
				for (int i = 0; i < count; i++)
				{
					if (SDL.SDL_IsGamepad(ids[i]) == 0)
						continue;
					string name = SDL.FromUtf8(SDL.SDL_GetGamepadNameForID(ids[i])) ?? "Gamepad";
					list.Add(new Pad
					{
						Info = new GameControllerInfo(GuidOf(ids[i]), name, true),
						VendorId = SDL.SDL_GetJoystickVendorForID(ids[i]),
						ProductId = SDL.SDL_GetJoystickProductForID(ids[i])
					});
				}
			}
			finally
			{
				SDL.SDL_free((IntPtr)ids);
			}
			return list;
		}

		/// <summary>
		/// The SDL instance id of the plugged-in gamepad with this id, or 0 if there is none.
		/// </summary>
		internal static uint Find(Guid id)
		{
			if (!EnsureStarted())
				return 0;
			int count;
			uint* ids = SDL.SDL_GetJoysticks(&count);
			if (ids == null)
				return 0;
			try
			{
				for (int i = 0; i < count; i++)
					if (SDL.SDL_IsGamepad(ids[i]) != 0 && GuidOf(ids[i]) == id)
						return ids[i];
			}
			finally
			{
				SDL.SDL_free((IntPtr)ids);
			}
			return 0;
		}

		/// <summary>
		/// Whether a gamepad with this id is plugged in.
		/// </summary>
		public static bool IsGamepad(Guid id)
		{
			return Find(id) != 0;
		}

		/// <summary>
		/// Opens the gamepad with this id.
		/// </summary>
		public static IJoystickDevice Open(Guid id)
		{
			uint instance = Find(id);
			if (instance == 0)
				throw new InvalidOperationException("The gamepad is no longer connected.");
			IntPtr g = SDL.SDL_OpenGamepad(instance);
			if (g == IntPtr.Zero)
				throw new InvalidOperationException("The gamepad could not be opened: " + SDL.GetError());
			return new SdlGamepad(g, id);
		}
	}

	/// <summary>
	/// A gamepad, presented like the joystick the game was written for, with this layout:
	/// left stick left and right banks (X, -5 to 5) and up and down pitches (Y, -9 to 9, pull back to climb);
	/// right stick left and right is the rudder (rotation Z, -5 to 5); the right trigger pushes the throttle up and
	/// the left trigger pulls it back, and it stays where it was left like a real throttle lever (the slider);
	/// the D-pad is the point-of-view hat. Which button does what is the game's key map (KeyMap).
	/// Rumble uses the two motors (and the trigger motors on Xbox One and Series pads).
	/// </summary>
	internal sealed unsafe class SdlGamepad : IJoystickDevice
	{
		public const int ButtonCount = 26;
		private const int dpadUp = 11, dpadDown = 12, dpadLeft = 13, dpadRight = 14;
		private const int leftX = 0, leftY = 1, rightX = 2, leftTrigger = 4, rightTrigger = 5;

		/// <summary>
		/// Stick travel ignored around the center, as a fraction of full travel. Gamepad sticks rarely rest exactly centered.
		/// </summary>
		private const double stickDeadZone = 0.15;
		private const double triggerDeadZone = 0.05;
		/// <summary>
		/// Seconds to move the throttle from idle to full with a trigger fully pressed.
		/// </summary>
		private const double throttleSeconds = 2.5;

		private readonly Guid id;
		private readonly object padLock = new object();
		private IntPtr gamepad;
		private long nextReopen;
		private int sliderMin = 0, sliderMax = 11, zMin = 0, zMax = 11;
		private double throttle; // 0 idle to 1 full
		private readonly Stopwatch clock = Stopwatch.StartNew();
		private double lastRead;
		private double lastUpdate = -1;
		/// <summary>How often a read takes in new data from SDL, in seconds.</summary>
		internal const double UpdateEverySeconds = 0.004;

		private readonly object rumbleLock = new object();
		private readonly Dictionary<ForceFeedbackEffect, long> playingUntil = new Dictionary<ForceFeedbackEffect, long>();
		private Timer rumbleTimer;
		private bool forceFeedback;

		public SdlGamepad(IntPtr gamepad, Guid id)
		{
			this.gamepad = gamepad;
			this.id = id;
		}

		public bool IsGamepad
		{
			get { return true; }
		}

		public bool HasSlider
		{
			get { return true; }
		}

		public bool HasZAxis
		{
			get { return false; }
		}

		private int type
		{
			get
			{
				lock (padLock)
					return gamepad == IntPtr.Zero ? 0 : SDL.SDL_GetGamepadType(gamepad);
			}
		}

		private bool capability(string name)
		{
			lock (padLock)
				return gamepad != IntPtr.Zero && SDL.GetBooleanProperty(SDL.SDL_GetGamepadProperties(gamepad), name, false);
		}

		public int ForceFeedbackAxes
		{
			get { return capability("SDL.joystick.cap.rumble") ? 2 : 0; }
		}

		/// <summary>
		/// Reads new data and, if the gamepad was unplugged, opens it again once it is back.
		/// </summary>
		public void Poll()
		{
			SDL.SDL_UpdateJoysticks();
			lock (padLock)
			{
				if (gamepad != IntPtr.Zero && SDL.SDL_GamepadConnected(gamepad) == 0)
				{
					SDL.SDL_CloseGamepad(gamepad);
					gamepad = IntPtr.Zero;
				}
				if (gamepad == IntPtr.Zero && Environment.TickCount64 >= nextReopen)
				{
					nextReopen = Environment.TickCount64 + 1000;
					uint instance = SdlGamepads.Find(id);
					if (instance != 0)
						gamepad = SDL.SDL_OpenGamepad(instance);
				}
			}
		}

		/// <summary>
		/// A stick axis from -1 to 1 with the dead zone taken out, so that just past the dead zone reads near 0.
		/// </summary>
		private double stick(int axis)
		{
			double v = SDL.SDL_GetGamepadAxis(gamepad, axis) / 32767.0;
			v = Math.Clamp(v, -1.0, 1.0);
			double a = Math.Abs(v);
			if (a < stickDeadZone)
				return 0;
			return Math.Sign(v) * (a - stickDeadZone) / (1 - stickDeadZone);
		}

		private double trigger(int axis)
		{
			double v = Math.Clamp(SDL.SDL_GetGamepadAxis(gamepad, axis) / 32767.0, 0.0, 1.0);
			return v < triggerDeadZone ? 0 : (v - triggerDeadZone) / (1 - triggerDeadZone);
		}

		private static int scale(double v, int min, int max)
		{
			// v from -1 to 1
			return (int)Math.Round(min + (v + 1) / 2 * (max - min));
		}

		public JoystickReading Read()
		{
			// SDL only takes in new button and stick data when it is asked to. On the Mac and Linux the game's window
			// does that many times a second, but on Windows there is no SDL window, so nothing did unless the game
			// called Poll first. Many "wait until the button is let go" loops (a menu waits for A to be let go before
			// it starts) never call Poll, so on Windows they saw A held for ever and the game froze. Taking in new
			// data here, at most every few milliseconds, means every read is up to date.
			double fresh = clock.Elapsed.TotalSeconds;
			if (fresh - lastUpdate >= UpdateEverySeconds)
			{
				lastUpdate = fresh;
				SDL.SDL_UpdateJoysticks();
			}
			JoystickReading r = new JoystickReading();
			r.Buttons = new bool[128];
			r.PointOfViewControllers = new int[] { -1, -1, -1, -1 };
			double now = clock.Elapsed.TotalSeconds;
			double dt = Math.Min(0.1, now - lastRead);
			lastRead = now;
			lock (padLock)
			{
				if (gamepad != IntPtr.Zero)
				{
					r.X = scale(stick(leftX), -JoystickReading.XRange, JoystickReading.XRange);
					r.Y = scale(stick(leftY), -9, 9);
					r.RotationZ = scale(stick(rightX), -5, 5);
					throttle = Math.Clamp(throttle + (trigger(rightTrigger) - trigger(leftTrigger)) * dt / throttleSeconds, 0.0, 1.0);
					for (int b = 0; b < ButtonCount; b++)
					{
						if (b >= dpadUp && b <= dpadRight)
							continue; // the D-pad is the hat, below
						r.Buttons[b] = SDL.SDL_GetGamepadButton(gamepad, b) != 0;
					}
					r.PointOfViewControllers[0] = dpad(SDL.SDL_GetGamepadButton(gamepad, dpadUp) != 0, SDL.SDL_GetGamepadButton(gamepad, dpadRight) != 0,
						SDL.SDL_GetGamepadButton(gamepad, dpadDown) != 0, SDL.SDL_GetGamepadButton(gamepad, dpadLeft) != 0);
				}
			}
			// The game reverses the slider (DirectInput sliders read their minimum when pushed forward).
			r.Sliders = new int[] { sliderMax - (int)Math.Round(throttle * (sliderMax - sliderMin)), 0 };
			r.Z = 0;
			return r;
		}

		private static int dpad(bool up, bool right, bool down, bool left)
		{
			if (up && right) return 4500;
			if (right && down) return 13500;
			if (down && left) return 22500;
			if (left && up) return 31500;
			if (up) return 0;
			if (right) return 9000;
			if (down) return 18000;
			if (left) return 27000;
			return -1;
		}

		/// <summary>
		/// Where the throttle is, from 0 (idle) to 1 (full).
		/// </summary>
		internal double Throttle
		{
			get { return throttle; }
		}

		public string GetButtonName(int button)
		{
			int t = type;
			lock (padLock)
				return ButtonName(t, gamepad == IntPtr.Zero ? 0 : SDL.SDL_GetGamepadButtonLabel(gamepad, button), button);
		}

		/// <summary>
		/// The name printed on (or commonly used for) a button on this kind of gamepad.
		/// </summary>
		/// <param name="type">SDL_GamepadType.</param>
		/// <param name="label">SDL_GamepadButtonLabel of the button, for the four face buttons.</param>
		/// <param name="button">SDL_GamepadButton.</param>
		internal static string ButtonName(int type, int label, int button)
		{
			bool playStation = type >= 4 && type <= 6;
			bool nintendo = type >= 7 && type <= 11;
			bool xboxOne = type == 3;
			switch (label)
			{
				case 1: return "A";
				case 2: return "B";
				case 3: return "X";
				case 4: return "Y";
				case 5: return "Cross";
				case 6: return "Circle";
				case 7: return "Square";
				case 8: return "Triangle";
			}
			switch (button)
			{
				case 0: return "Bottom face button";
				case 1: return "Right face button";
				case 2: return "Left face button";
				case 3: return "Top face button";
				case 4:
					if (playStation)
						return type == 6 ? "Create" : type == 5 ? "Share" : "Select";
					if (nintendo)
						return "Minus";
					return xboxOne ? "View" : "Back";
				case 5:
					if (playStation)
						return "PS button";
					if (nintendo)
						return "Home";
					return type == 2 || xboxOne ? "Xbox button" : "Guide";
				case 6:
					if (playStation)
						return type == 4 ? "Start" : "Options";
					if (nintendo)
						return "Plus";
					return xboxOne ? "Menu" : "Start";
				case 7: return playStation ? "L3" : "Left stick click";
				case 8: return playStation ? "R3" : "Right stick click";
				case 9: return playStation ? "L1" : nintendo ? "L" : "Left bumper";
				case 10: return playStation ? "R1" : nintendo ? "R" : "Right bumper";
				case 11: return "D-pad up";
				case 12: return "D-pad down";
				case 13: return "D-pad left";
				case 14: return "D-pad right";
				case 15:
					if (type == 6)
						return "Mute button";
					if (nintendo)
						return "Capture";
					return xboxOne ? "Share" : "Extra button";
				case 16: return "Upper right paddle";
				case 17: return "Upper left paddle";
				case 18: return "Lower right paddle";
				case 19: return "Lower left paddle";
				case 20: return "Touchpad";
				default: return "Button " + (button + 1);
			}
		}

		public void GetSliderRange(out int minimum, out int maximum)
		{
			minimum = sliderMin;
			maximum = sliderMax;
		}

		/// <summary>
		/// The game sets the throttle range when a new aircraft starts; the throttle goes back to idle.
		/// </summary>
		public void SetSliderRange(int minimum, int maximum)
		{
			sliderMin = minimum;
			sliderMax = maximum;
			throttle = 0;
		}

		public void GetZRange(out int minimum, out int maximum)
		{
			minimum = zMin;
			maximum = zMax;
		}

		public void SetZRange(int minimum, int maximum)
		{
			zMin = minimum;
			zMax = maximum;
		}

		public bool InitializeForceFeedback()
		{
			forceFeedback = true;
			rumbleTimer?.Dispose();
			rumbleTimer = new Timer(_ => updateRumble(), null, 0, 50);
			return true;
		}

		/// <summary>
		/// Strength (0 to 1) of an effect on the low-frequency (heavy) motor, the high-frequency (light) motor and the right trigger motor.
		/// </summary>
		internal static void Strength(ForceFeedbackEffect e, out float low, out float high, out float rightTrigger)
		{
			rightTrigger = 0;
			switch (e)
			{
				case ForceFeedbackEffect.afterburner: low = 0.35f; high = 0.15f; rightTrigger = 0.3f; break;
				case ForceFeedbackEffect.gForce: low = 0.3f; high = 0f; break;
				case ForceFeedbackEffect.cruiseMissile: low = 0.1f; high = 0.4f; break;
				case ForceFeedbackEffect.fire: low = 0f; high = 0.5f; rightTrigger = 0.6f; break;
				case ForceFeedbackEffect.explode: low = 1.0f; high = 0.6f; break;
				case ForceFeedbackEffect.hit: low = 0.6f; high = 0.4f; break;
				default: low = 0.3f; high = 0.3f; break;
			}
		}

		/// <summary>
		/// Length in milliseconds; continuous effects run until stopped.
		/// </summary>
		private static long length(ForceFeedbackEffect e)
		{
			switch (e)
			{
				case ForceFeedbackEffect.cruiseMissile: return 1000;
				case ForceFeedbackEffect.fire: return 80; // shorter than this isn't felt on most gamepad motors
				case ForceFeedbackEffect.explode: return 1500;
				case ForceFeedbackEffect.hit: return 150;
				default: return long.MaxValue / 2;
			}
		}

		public void StartEffect(ForceFeedbackEffect effect)
		{
			lock (rumbleLock)
			{
				long now = Environment.TickCount64;
				if (playingUntil.TryGetValue(effect, out long until) && until > now)
					return;
				playingUntil[effect] = now + length(effect);
			}
			updateRumble();
		}

		public void StopEffect(ForceFeedbackEffect effect)
		{
			lock (rumbleLock)
				playingUntil.Remove(effect);
			updateRumble();
		}

		public void StopEffectQuietly(ForceFeedbackEffect effect, bool unload)
		{
			StopEffect(effect);
		}

		private void updateRumble()
		{
			if (!forceFeedback)
				return;
			float low = 0f, high = 0f, trig = 0f;
			lock (rumbleLock)
			{
				long now = Environment.TickCount64;
				foreach (var kv in playingUntil)
				{
					if (kv.Value <= now)
						continue;
					Strength(kv.Key, out float l, out float h, out float t);
					low = Math.Max(low, l);
					high = Math.Max(high, h);
					trig = Math.Max(trig, t);
				}
			}
			lock (padLock)
			{
				if (gamepad == IntPtr.Zero)
					return;
				SDL.SDL_RumbleGamepad(gamepad, (ushort)(low * 65535), (ushort)(high * 65535), low > 0 || high > 0 ? 200u : 0u);
				if (SDL.GetBooleanProperty(SDL.SDL_GetGamepadProperties(gamepad), "SDL.joystick.cap.trigger_rumble", false))
					SDL.SDL_RumbleGamepadTriggers(gamepad, 0, (ushort)(trig * 65535), trig > 0 ? 200u : 0u);
			}
		}

		public void Unacquire()
		{
			forceFeedback = false;
			rumbleTimer?.Dispose();
			rumbleTimer = null;
			lock (padLock)
			{
				if (gamepad != IntPtr.Zero)
				{
					SDL.SDL_RumbleGamepad(gamepad, 0, 0, 0);
					SDL.SDL_RumbleGamepadTriggers(gamepad, 0, 0, 0);
				}
			}
		}

		public void Dispose()
		{
			Unacquire();
			lock (padLock)
			{
				if (gamepad != IntPtr.Zero)
					SDL.SDL_CloseGamepad(gamepad);
				gamepad = IntPtr.Zero;
			}
		}
	}
}
