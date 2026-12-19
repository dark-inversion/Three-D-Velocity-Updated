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
using SharpDX;
using SharpDX.DirectInput;
using BPCSharedComponent.Platform.Sdl;
using Key = BPCSharedComponent.Input.Key;
using DIKey = SharpDX.DirectInput.Key;

namespace BPCSharedComponent.Platform.Windows
{
	/// <summary>
	/// Keyboard and game controllers through DirectInput (SharpDX). This is the code the game always used,
	/// moved here from DXInput.
	/// </summary>
	public sealed class DirectInputBackend : IInputBackend
	{
		private DirectInput input;
		private Keyboard keyboard;
		private KeyboardState state;
		private Key[] pressedKeys = new Key[0];

		private DirectInput Input
		{
			get
			{
				if (input == null)
					input = new DirectInput();
				return input;
			}
		}

		public void InitializeKeyboard(IntPtr windowHandle)
		{
			keyboard = new Keyboard(Input);
			keyboard.SetCooperativeLevel(windowHandle, CooperativeLevel.Foreground | CooperativeLevel.NonExclusive);
			// Windows refuses (access denied) while the game window isn't in front, for example when the updater
			// restarts the game. The keyboard is acquired again every time it's read, so it starts working as soon
			// as the window comes to the front.
			TryAcquireKeyboard();
		}

		public bool TryAcquireKeyboard()
		{
			if (keyboard == null)
				return false;
			// Another program is in front: let go of the keyboard so keys typed there never reach the game.
			if (!GameFocus.GameIsInFront) {
				forgetKeys();
				return false;
			}
			// Acquiring occasionally throws, for instance while the window doesn't have the focus.
			try {
				keyboard.Acquire();
			}
			catch (SharpDXException) {
				return false;
			}
			catch (NullReferenceException) {
				return false;
			}
			return true;
		}

		public void ReleaseKeyboard()
		{
			keyboard.Unacquire();
		}

		/// <summary>
		/// Stops reading the keyboard and drops the last reading, so no key counts as held while the game isn't in front.
		/// </summary>
		private void forgetKeys()
		{
			try {
				keyboard.Unacquire();
			}
			catch (SharpDXException) {
			}
			state = null;
			pressedKeys = new Key[0];
		}

		public bool TryPollKeyboard()
		{
			if (!GameFocus.GameIsInFront) {
				forgetKeys();
				return false;
			}
			try {
				state = keyboard.GetCurrentState();
			}
			catch {
				return false;
			}
			List<DIKey> pressed = state.PressedKeys;
			Key[] keys = new Key[pressed.Count];
			for (int i = 0; i < keys.Length; i++)
				keys[i] = (Key)(int)pressed[i];
			pressedKeys = keys;
			return true;
		}

		public bool IsPressed(Key key)
		{
			return state != null && state.IsPressed((DIKey)(int)key);
		}

		public IReadOnlyList<Key> PressedKeys
		{
			get { return pressedKeys; }
		}

		/// <summary>
		/// Gamepads (Xbox, PlayStation and the like) come from SDL3, which knows their layout, reads both triggers
		/// and can rumble them; DirectInput sees an Xbox pad's triggers as one shared axis and can't rumble it.
		/// Everything else (flight sticks, throttles, wheels) still comes from DirectInput. A gamepad SDL lists is
		/// left out of DirectInput's list, matched by its USB vendor and product ids.
		/// </summary>
		public IReadOnlyList<GameControllerInfo> GetGameControllers()
		{
			List<GameControllerInfo> list = new List<GameControllerInfo>();
			List<SdlGamepads.Pad> pads = SdlGamepads.List();
			foreach (SdlGamepads.Pad p in pads)
				list.Add(p.Info);
			foreach (DeviceInstance d in Input.GetDevices(DeviceClass.GameControl, DeviceEnumerationFlags.AttachedOnly)) {
				if (isListedGamepad(d.ProductGuid, pads))
					continue;
				list.Add(new GameControllerInfo(d.InstanceGuid, d.InstanceName));
			}
			return list;
		}

		/// <summary>
		/// For USB and Bluetooth devices DirectInput's product GUID is {PPPPVVVV-0000-0000-0000-504944564944}:
		/// product id, vendor id, then "PIDVID" in ASCII.
		/// </summary>
		internal static bool TryGetVendorAndProduct(Guid productGuid, out ushort vendor, out ushort product)
		{
			byte[] b = productGuid.ToByteArray();
			vendor = product = 0;
			if (b[10] != (byte)'P' || b[11] != (byte)'I' || b[12] != (byte)'D' || b[13] != (byte)'V' || b[14] != (byte)'I' || b[15] != (byte)'D')
				return false;
			uint data1 = BitConverter.ToUInt32(b, 0);
			vendor = (ushort)(data1 & 0xFFFF);
			product = (ushort)(data1 >> 16);
			return true;
		}

		private static bool isListedGamepad(Guid productGuid, List<SdlGamepads.Pad> pads)
		{
			if (pads.Count == 0 || !TryGetVendorAndProduct(productGuid, out ushort vendor, out ushort product))
				return false;
			foreach (SdlGamepads.Pad p in pads)
				if (p.VendorId == vendor && p.ProductId == product)
					return true;
			return false;
		}

		public IJoystickDevice OpenJoystick(IntPtr windowHandle, Guid id)
		{
			// Controllers are read even while another program is in front (force feedback needs that), so their
			// buttons and hat are hidden from the game until it's in front again.
			if (SdlGamepads.IsGamepad(id))
				return new FocusGatedJoystick(SdlGamepads.Open(id));
			return new FocusGatedJoystick(new DirectInputJoystick(Input, windowHandle, id));
		}

		public void Dispose()
		{
			if (keyboard != null)
				keyboard.Dispose();
			if (input != null)
				input.Dispose();
		}
	}

	/// <summary>
	/// A DirectInput joystick, with the axis ranges and force feedback effects the game has always used.
	/// </summary>
	internal sealed class DirectInputJoystick : IJoystickDevice
	{
		private Joystick device;
		private DeviceObjectId sliderId;
		private DeviceObjectId zId;
		private int xAxisOffset, yAxisOffset;
		private Effect[] effects;

		public bool IsGamepad
		{
			get { return false; }
		}

		public string GetButtonName(int button)
		{
			return "Button " + (button + 1);
		}

		public bool HasSlider { get; private set; }
		public bool HasZAxis { get; private set; }
		public int ForceFeedbackAxes { get; private set; }

		public DirectInputJoystick(DirectInput input, IntPtr handle, Guid g)
		{
			device = new Joystick(input, g);
			int nextOffset = 0;
			foreach (DeviceObjectInstance d in device.GetObjects()) {
				if ((d.ObjectId.Flags & DeviceObjectTypeFlags.ForceFeedbackActuator) == DeviceObjectTypeFlags.ForceFeedbackActuator) {
					if (nextOffset == 0)
						xAxisOffset = d.Offset;
					else
						yAxisOffset = d.Offset;
					nextOffset++;
				}
				if (d.ObjectType == ObjectGuid.XAxis) {
					device.GetObjectPropertiesById(d.ObjectId).Range = new InputRange(-JoystickReading.XRange, JoystickReading.XRange);
					device.GetObjectPropertiesById(d.ObjectId).DeadZone = 1000;
				}
				if (d.ObjectType == ObjectGuid.YAxis) {
					device.GetObjectPropertiesById(d.ObjectId).Range = new InputRange(-9, 9);
					device.GetObjectPropertiesById(d.ObjectId).DeadZone = 1000;
				}
				if (d.ObjectType == ObjectGuid.Slider) {
					device.GetObjectPropertiesById(d.ObjectId).Range = new InputRange(0, 11);
					sliderId = d.ObjectId;
					HasSlider = true;
				}
				if (d.ObjectType == ObjectGuid.ZAxis) {
					device.GetObjectPropertiesById(d.ObjectId).Range = new InputRange(0, 11);
					zId = d.ObjectId;
					HasZAxis = true;
				}
				if (d.ObjectType == ObjectGuid.RzAxis) {
					device.GetObjectPropertiesById(d.ObjectId).Range = new InputRange(-5, 5);
					// A twist that rests slightly off centre used to turn the jet slowly by itself.
					device.GetObjectPropertiesById(d.ObjectId).DeadZone = 1000;
				}
			}
			ForceFeedbackAxes = nextOffset;
			device.SetCooperativeLevel(handle, CooperativeLevel.Background | CooperativeLevel.Exclusive);
			device.Acquire();
		}

		public void Poll()
		{
			device.Poll();
		}

		public JoystickReading Read()
		{
			JoystickState s = device.GetCurrentState();
			return new JoystickReading
			{
				X = s.X,
				Y = s.Y,
				Z = s.Z,
				RotationZ = s.RotationZ,
				Sliders = s.Sliders,
				Buttons = s.Buttons,
				PointOfViewControllers = s.PointOfViewControllers
			};
		}

		public void GetSliderRange(out int minimum, out int maximum)
		{
			InputRange r = device.GetObjectPropertiesById(sliderId).Range;
			minimum = r.Minimum;
			maximum = r.Maximum;
		}

		public void SetSliderRange(int minimum, int maximum)
		{
			device.Unacquire();
			device.GetObjectPropertiesById(sliderId).Range = new InputRange(minimum, maximum);
			device.Acquire();
		}

		public void GetZRange(out int minimum, out int maximum)
		{
			InputRange r = device.GetObjectPropertiesById(zId).Range;
			minimum = r.Minimum;
			maximum = r.Maximum;
		}

		public void SetZRange(int minimum, int maximum)
		{
			device.GetObjectPropertiesById(zId).Range = new InputRange(minimum, maximum);
		}

		public bool InitializeForceFeedback()
		{
			try {
				int[] offsets = null;
				int[] coords = null;

				if (ForceFeedbackAxes == 1) {
					offsets = new int[1];
					offsets[0] = xAxisOffset;
					coords = new int[1];
				} else {
					offsets = new int[2];
					offsets[0] = xAxisOffset;
					offsets[1] = yAxisOffset;
					coords = new int[2];
				}
				for (int i = 0; i < coords.Length; i++)
					coords[i] = 0;
				Effect[] created = new Effect[6];

				EffectParameters info = new EffectParameters();
				info.Flags = EffectFlags.Polar | EffectFlags.ObjectIds;
				ConstantForce typeSpec = new ConstantForce();
				typeSpec.Magnitude = 5000;
				info.Duration = -1;
				info.SamplePeriod = 0;
				info.Parameters = typeSpec;
				info.TriggerButton = -1;
				info.TriggerRepeatInterval = 0;
				info.Gain = 5000;
				info.SetAxes(offsets, coords);
				info.StartDelay = 0;
				Envelope env = new Envelope();
				env.AttackLevel = 10000;
				env.AttackTime = 0;
				env.FadeLevel = 10000;
				env.FadeTime = 0;
				info.Envelope = null;
				created[(int)ForceFeedbackEffect.afterburner] = new Effect(device, EffectGuid.ConstantForce, info);

				ConstantForce gFTypeSpec = new ConstantForce();
				gFTypeSpec.Magnitude = 3000;
				info = new EffectParameters();
				info.SamplePeriod = 0;
				info.Parameters = gFTypeSpec;
				info.TriggerButton = -1;
				info.TriggerRepeatInterval = -1;
				info.Gain = 3000;
				info.Flags = EffectFlags.Polar | EffectFlags.ObjectIds;
				info.SetAxes(offsets, coords);
				info.StartDelay = 0;
				info.Envelope = null;
				info.Duration = -1;
				created[(int)ForceFeedbackEffect.gForce] = new Effect(device, EffectGuid.ConstantForce, info);

				env.AttackLevel = 0; //this is +parameter.magnitude
				env.AttackTime = 0;
				env.FadeLevel = 10000;
				env.FadeTime = 2000000; //How long it will take effect to reach fadeLevel
				info.Envelope = env;
				ConstantForce cmType = new ConstantForce();
				cmType.Magnitude = 3000;
				info.Parameters = cmType;
				info.Duration = 1000000; //at sustained level
				info.Gain = 3000;
				created[(int)ForceFeedbackEffect.cruiseMissile] = new Effect(device, EffectGuid.ConstantForce, info);

				ConstantForce fType = new ConstantForce();
				fType.Magnitude = 3000;
				info.Duration = 50000;
				info.Gain = 3000;
				info.Parameters = fType;
				info.Envelope = null;
				created[(int)ForceFeedbackEffect.fire] = new Effect(device, EffectGuid.ConstantForce, info);

				ConstantForce eType = new ConstantForce();
				eType.Magnitude = 10000;
				info.Parameters = eType;
				info.Gain = 10000;
				info.Duration = 0;
				env.AttackTime = 0;
				env.AttackLevel = 0;
				env.FadeTime = 7000000;
				env.FadeLevel = 3000;
				info.Envelope = env;
				created[(int)ForceFeedbackEffect.explode] = new Effect(device, EffectGuid.ConstantForce, info);

				ConstantForce hType = new ConstantForce();
				hType.Magnitude = 3200;
				info.Parameters = hType;
				info.Gain = 3200;
				info.Duration = 100000;
				info.Envelope = null;
				created[(int)ForceFeedbackEffect.hit] = new Effect(device, EffectGuid.ConstantForce, info);
				effects = created;
				return true;
			}
			catch {
				return false;
			}
		}

		public void StartEffect(ForceFeedbackEffect which)
		{
			Effect effect = effects[(int)which];
			try { //Effect may not be downloaded
				if (effect.Status == EffectStatus.Playing)
					return;
			}
			catch (SharpDXException) {
				effect.Start();
				return;
			}
			effect.Start();
		}

		public void StopEffect(ForceFeedbackEffect which)
		{
			effects[(int)which].Stop();
		}

		public void StopEffectQuietly(ForceFeedbackEffect which, bool unload)
		{
			Effect e = effects[(int)which];
			try {
				e.Stop();
			}
			catch (SharpDXException err) {
				if (err.Message.Contains("DIERR_NOTDOWNLOADED"))
					return;
				else
					throw;
			}
			if (unload)
				e.Unload();
		}

		public void Unacquire()
		{
			device.Unacquire();
		}

		public void Dispose()
		{
			if (effects != null) {
				foreach (Effect e in effects)
					e.Dispose();
			}
			device.Dispose();
		}
	}
}
