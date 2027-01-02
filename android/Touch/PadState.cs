/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Android version added in 2026.
*/
using System;
using BPCSharedComponent.Platform;

namespace TDV.Touch
{
	/// <summary>
	/// A gamepad connected to the phone, read the same way as on computers (see SdlGamepad, whose button numbers,
	/// dead zones and throttle speed these are): the left stick banks and pitches, the right one is the rudder, and the
	/// triggers move a throttle that stays where it was left. Safe to use from any thread.
	/// </summary>
	public sealed class PadState
	{
		private const double stickDeadZone = 0.15, triggerDeadZone = 0.05, throttleSeconds = 2.5;
		private readonly object sync = new object();
		private readonly bool[] buttons = new bool[128];
		private readonly bool[] arrows = new bool[4]; // up, right, down, left
		private double x, y, rudder, down, up, hatX, hatY, throttle;
		private long lastRead = -1;
		private int sliderMin, sliderMax = 11;

		public void SetButton(int button, bool pressed)
		{
			lock (sync)
				buttons[button] = pressed;
		}

		/// <summary>D-pads that send keys instead of moving the hat: 0 up, 1 right, 2 down, 3 left.</summary>
		public void SetArrow(int which, bool pressed)
		{
			lock (sync)
				arrows[which] = pressed;
		}

		/// <summary>Sticks from -1 to 1, right and down positive, and triggers from 0 to 1.</summary>
		public void SetAxes(double leftX, double leftY, double rightX, double leftTrigger, double rightTrigger, double hatX, double hatY)
		{
			lock (sync)
			{
				x = stick(leftX);
				y = stick(leftY);
				rudder = stick(rightX);
				down = trigger(leftTrigger);
				up = trigger(rightTrigger);
				this.hatX = hatX;
				this.hatY = hatY;
			}
		}

		/// <summary>True while the player is clearly using it, not just while a stick rests a little off its centre.</summary>
		public bool InUse
		{
			get
			{
				lock (sync)
					return Array.IndexOf(buttons, true) >= 0 || hat() >= 0 || Math.Abs(x) > 0.4 || Math.Abs(y) > 0.4 || Math.Abs(rudder) > 0.4 || down > 0.3 || up > 0.3;
			}
		}

		public void Clear()
		{
			lock (sync)
			{
				Array.Clear(buttons, 0, buttons.Length);
				Array.Clear(arrows, 0, arrows.Length);
				x = y = rudder = down = up = hatX = hatY = 0;
			}
		}

		/// <summary>Where the throttle is, from 0 (idle) to 1 (full).</summary>
		public double Throttle
		{
			get { lock (sync) return throttle; }
			set { lock (sync) throttle = Math.Clamp(value, 0, 1); }
		}

		public int SliderMin { get { return sliderMin; } }
		public int SliderMax { get { return sliderMax; } }

		/// <summary>The game sets the range when a new aircraft starts; the throttle goes back to idle.</summary>
		public void SetSliderRange(int minimum, int maximum)
		{
			lock (sync)
			{
				sliderMin = minimum;
				sliderMax = maximum;
				throttle = 0;
			}
		}

		public void Read(JoystickReading r, long now)
		{
			lock (sync)
			{
				double seconds = lastRead < 0 ? 0 : Math.Min(100, now - lastRead) / 1000.0;
				lastRead = now;
				throttle = Math.Clamp(throttle + (up - down) * seconds / throttleSeconds, 0, 1);
				r.X = (int)Math.Round(x * JoystickReading.XRange);
				r.Y = (int)Math.Round(y * 9);
				r.RotationZ = (int)Math.Round(rudder * 5);
				Array.Copy(buttons, r.Buttons, buttons.Length);
				r.PointOfViewControllers[0] = hat();
				// The game reverses the slider (DirectInput sliders read their minimum when pushed forward).
				r.Sliders[0] = sliderMax - (int)Math.Round(throttle * (sliderMax - sliderMin));
			}
		}

		private int hat()
		{
			int right = (hatX > 0.5 || arrows[1] ? 1 : 0) - (hatX < -0.5 || arrows[3] ? 1 : 0);
			int below = (hatY > 0.5 || arrows[2] ? 1 : 0) - (hatY < -0.5 || arrows[0] ? 1 : 0);
			if (right == 0 && below == 0)
				return -1;
			// Hundredths of a degree clockwise from up.
			int degrees = (int)Math.Round(Math.Atan2(right, -below) * 180 / Math.PI);
			return (degrees + 360) % 360 * 100;
		}

		private static double stick(double v)
		{
			v = Math.Clamp(v, -1, 1);
			double a = Math.Abs(v);
			return a < stickDeadZone ? 0 : Math.Sign(v) * (a - stickDeadZone) / (1 - stickDeadZone);
		}

		private static double trigger(double v)
		{
			v = Math.Clamp(v, 0, 1);
			return v < triggerDeadZone ? 0 : (v - triggerDeadZone) / (1 - triggerDeadZone);
		}
	}
}
