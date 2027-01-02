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
using System.Threading;
using BPCSharedComponent.Input;

namespace BPCSharedComponent.Platform.Sdl
{
	/// <summary>
	/// Keyboard and game controllers through SDL3. SDL is initialized and its events are pumped by the
	/// window's loop on the main thread (see SdlPlatform); this class only reads the state SDL keeps.
	/// Like DirectInput in foreground mode, the keyboard only reads while the game window has the focus.
	/// </summary>
	public sealed unsafe class SdlInputBackend : IInputBackend
	{
		private IntPtr window;
		private volatile bool released;
		private bool[] state = new bool[256];
		private Key[] pressed = new Key[0];

		/// <summary>
		/// Set by the window's event loop when the window gains or loses the keyboard focus.
		/// </summary>
		public static volatile bool WindowHasFocus = true;

		public void InitializeKeyboard(IntPtr windowHandle)
		{
			window = windowHandle;
		}

		public bool TryAcquireKeyboard()
		{
			if (window == IntPtr.Zero)
				return false;
			released = false;
			return WindowHasFocus;
		}

		public void ReleaseKeyboard()
		{
			released = true;
		}

		public bool TryPollKeyboard()
		{
			if (window == IntPtr.Zero || released || !WindowHasFocus)
				return false;
			int count;
			byte* keys = SDL.SDL_GetKeyboardState(&count);
			bool[] now = new bool[256];
			List<Key> down = new List<Key>();
			for (int sc = 0; sc < count; sc++)
			{
				if (keys[sc] == 0)
					continue;
				Key k = KeyMapping.FromSdlScancode(sc);
				if (k == Key.Unknown || now[(int)k])
					continue;
				now[(int)k] = true;
				down.Add(k);
			}
			state = now;
			pressed = down.ToArray();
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

		public IReadOnlyList<GameControllerInfo> GetGameControllers()
		{
			List<GameControllerInfo> list = new List<GameControllerInfo>();
			int count;
			uint* ids = SDL.SDL_GetJoysticks(&count);
			if (ids == null)
				return list;
			for (int i = 0; i < count; i++)
			{
				bool pad = SDL.SDL_IsGamepad(ids[i]) != 0;
				string name = SDL.FromUtf8(pad ? SDL.SDL_GetGamepadNameForID(ids[i]) : SDL.SDL_GetJoystickNameForID(ids[i]));
				list.Add(new GameControllerInfo(guidOf(ids[i]), name ?? (pad ? "Gamepad" : "Game controller"), pad));
			}
			SDL.SDL_free((IntPtr)ids);
			return list;
		}

		private static Guid guidOf(uint id)
		{
			return SdlGamepads.GuidOf(id);
		}

		public IJoystickDevice OpenJoystick(IntPtr windowHandle, Guid id)
		{
			int count;
			uint* ids = SDL.SDL_GetJoysticks(&count);
			try
			{
				for (int i = 0; i < count; i++)
				{
					if (guidOf(ids[i]) == id)
					{
						// Xbox, PlayStation and other pads SDL knows the layout of are read as gamepads.
						if (SDL.SDL_IsGamepad(ids[i]) != 0)
							return SdlGamepads.Open(id);
						IntPtr j = SDL.SDL_OpenJoystick(ids[i]);
						if (j == IntPtr.Zero)
							throw new InvalidOperationException("The game controller could not be opened: " + SDL.GetError());
						return new SdlJoystick(j);
					}
				}
			}
			finally
			{
				if (ids != null)
					SDL.SDL_free((IntPtr)ids);
			}
			throw new InvalidOperationException("The game controller is no longer connected.");
		}

		public void Dispose()
		{
		}
	}

	/// <summary>
	/// An SDL joystick, presented like the DirectInput joystick the game was written for.
	/// SDL reports axes from -32768 to 32767; they are scaled to the ranges DirectInput was given
	/// (X -5..5, Y -9..9, Z and slider 0..11, rotation Z -5..5), with DirectInput's 10% dead zone on X and Y.
	/// Axis order: 0 is X, 1 is Y, 2 is the twist (rotation Z) and 3 the throttle (slider), which is how most
	/// flight sticks report themselves.
	/// Force feedback becomes rumble, the closest thing SDL offers on every platform.
	/// </summary>
	internal sealed unsafe class SdlJoystick : IJoystickDevice
	{
		private const int xAxis = 0, yAxis = 1, rzAxis = 2, sliderAxis = 3;
		private IntPtr joystick;
		private readonly int axes, buttons, hats;
		private int sliderMin = 0, sliderMax = 11, zMin = 0, zMax = 11;
		private readonly object rumbleLock = new object();
		private readonly Dictionary<ForceFeedbackEffect, long> playingUntil = new Dictionary<ForceFeedbackEffect, long>();
		private Timer rumbleTimer;
		private bool forceFeedback;

		public SdlJoystick(IntPtr joystick)
		{
			this.joystick = joystick;
			axes = SDL.SDL_GetNumJoystickAxes(joystick);
			buttons = SDL.SDL_GetNumJoystickButtons(joystick);
			hats = SDL.SDL_GetNumJoystickHats(joystick);
		}

		public bool IsGamepad
		{
			get { return false; }
		}

		public string GetButtonName(int button)
		{
			return "Button " + (button + 1);
		}

		public bool HasSlider
		{
			get { return axes > sliderAxis; }
		}

		public bool HasZAxis
		{
			get { return false; }
		}

		public int ForceFeedbackAxes
		{
			get { return SDL.GetBooleanProperty(SDL.SDL_GetJoystickProperties(joystick), "SDL.joystick.cap.rumble", false) ? 1 : 0; }
		}

		public void Poll()
		{
			SDL.SDL_UpdateJoysticks();
		}

		private int axis(int index, int min, int max, bool deadZone)
		{
			if (index >= axes)
				return (min + max) / 2;
			int raw = SDL.SDL_GetJoystickAxis(joystick, index);
			double t = (raw + 32768) / 65535.0; // 0 to 1
			if (deadZone && Math.Abs(t - 0.5) * 2 < 0.1)
				t = 0.5;
			return min + (int)Math.Round(t * (max - min));
		}

		public JoystickReading Read()
		{
			JoystickReading r = new JoystickReading();
			r.X = axis(xAxis, -JoystickReading.XRange, JoystickReading.XRange, true);
			r.Y = axis(yAxis, -9, 9, true);
			r.RotationZ = axis(rzAxis, -5, 5, true); // dead zone, so a twist resting off centre doesn't turn the jet
			r.Z = 0;
			r.Sliders = new int[] { axis(sliderAxis, sliderMin, sliderMax, false), 0 };
			// DirectInput always reports 128 buttons and 4 hats; the game indexes into them freely.
			r.Buttons = new bool[Math.Max(128, buttons)];
			for (int i = 0; i < buttons; i++)
				r.Buttons[i] = SDL.SDL_GetJoystickButton(joystick, i) != 0;
			r.PointOfViewControllers = new int[] { -1, -1, -1, -1 };
			for (int i = 0; i < Math.Min(4, hats); i++)
				r.PointOfViewControllers[i] = hatToPov(SDL.SDL_GetJoystickHat(joystick, i));
			return r;
		}

		private static int hatToPov(byte hat)
		{
			bool up = (hat & SDL.HAT_UP) != 0, down = (hat & SDL.HAT_DOWN) != 0;
			bool left = (hat & SDL.HAT_LEFT) != 0, right = (hat & SDL.HAT_RIGHT) != 0;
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

		public void GetSliderRange(out int minimum, out int maximum)
		{
			minimum = sliderMin;
			maximum = sliderMax;
		}

		public void SetSliderRange(int minimum, int maximum)
		{
			sliderMin = minimum;
			sliderMax = maximum;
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
			rumbleTimer = new Timer(_ => updateRumble(), null, 0, 50);
			return true;
		}

		// Strength (0 to 1) and length in milliseconds of each effect, from the DirectInput effects' gain and duration.
		// Continuous effects run until stopped.
		private static float strength(ForceFeedbackEffect e)
		{
			switch (e)
			{
				case ForceFeedbackEffect.afterburner: return 0.5f;
				case ForceFeedbackEffect.explode: return 1.0f;
				case ForceFeedbackEffect.hit: return 0.32f;
				default: return 0.3f;
			}
		}

		private static long length(ForceFeedbackEffect e)
		{
			switch (e)
			{
				case ForceFeedbackEffect.cruiseMissile: return 1000;
				case ForceFeedbackEffect.fire: return 50;
				case ForceFeedbackEffect.explode: return 2000;
				case ForceFeedbackEffect.hit: return 100;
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
			if (!forceFeedback || joystick == IntPtr.Zero)
				return;
			float level = 0f;
			lock (rumbleLock)
			{
				long now = Environment.TickCount64;
				foreach (var kv in playingUntil)
					if (kv.Value > now)
						level = Math.Max(level, strength(kv.Key));
			}
			ushort v = (ushort)(level * 65535);
			SDL.SDL_RumbleJoystick(joystick, v, v, level > 0 ? 200u : 0u);
		}

		public void Unacquire()
		{
			forceFeedback = false;
			rumbleTimer?.Dispose();
			if (joystick != IntPtr.Zero)
				SDL.SDL_RumbleJoystick(joystick, 0, 0, 0);
		}

		public void Dispose()
		{
			Unacquire();
			if (joystick != IntPtr.Zero)
				SDL.SDL_CloseJoystick(joystick);
			joystick = IntPtr.Zero;
		}
	}
}
