/* Gamepad checks: SDL3 virtual Xbox and PlayStation pads read through the game's gamepad code (SdlGamepad). */
using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Linq;
using System.Threading;
using BPCSharedComponent.Platform;
using BPCSharedComponent.Platform.Sdl;

internal static unsafe partial class Program
{
	[StructLayout(LayoutKind.Explicit, Size = 136)]
	private struct VirtualJoystickDesc
	{
		[FieldOffset(0)] public uint version;
		[FieldOffset(4)] public ushort type;
		[FieldOffset(8)] public ushort vendor;
		[FieldOffset(10)] public ushort product;
		[FieldOffset(12)] public ushort naxes;
		[FieldOffset(14)] public ushort nbuttons;
		[FieldOffset(18)] public ushort nhats;
		[FieldOffset(40)] public IntPtr name;
		[FieldOffset(88)] public IntPtr rumble;
	}

	[DllImport("SDL3")] private static extern uint SDL_AttachVirtualJoystick(VirtualJoystickDesc* desc);
	[DllImport("SDL3")] private static extern byte SDL_DetachVirtualJoystick(uint id);
	[DllImport("SDL3")] private static extern IntPtr SDL_OpenJoystick(uint id);
	[DllImport("SDL3")] private static extern void SDL_CloseJoystick(IntPtr joystick);
	[DllImport("SDL3")] private static extern byte SDL_SetJoystickVirtualAxis(IntPtr joystick, int axis, short value);
	[DllImport("SDL3")] private static extern byte SDL_SetJoystickVirtualButton(IntPtr joystick, int button, byte down);
	[DllImport("SDL3")] private static extern IntPtr SDL_GetError();

	private static volatile int rumbleLow = -1, rumbleHigh = -1;

	[UnmanagedCallersOnly]
	private static byte onRumble(IntPtr userdata, ushort low, ushort high)
	{
		rumbleLow = low;
		rumbleHigh = high;
		return 1;
	}

	private static uint attachPad(string name, ushort vendor, ushort product)
	{
		VirtualJoystickDesc d = default;
		d.version = (uint)sizeof(VirtualJoystickDesc);
		d.type = 1; // SDL_JOYSTICK_TYPE_GAMEPAD: SDL gives it the standard gamepad layout
		d.vendor = vendor;
		d.product = product;
		d.naxes = 6;
		d.nbuttons = 21;
		d.name = Marshal.StringToCoTaskMemUTF8(name);
		d.rumble = (IntPtr)(delegate* unmanaged<IntPtr, ushort, ushort, byte>)&onRumble;
		return SDL_AttachVirtualJoystick(&d);
	}

	private static void gamepads()
	{
		Console.WriteLine("Gamepads (SDL virtual pads):");
		if (!SdlGamepads.EnsureStarted())
		{
			check("SDL gamepad support starts", false);
			return;
		}
		uint xboxId = attachPad("Test Xbox pad", 0x045E, 0x0B13);
		uint psId = attachPad("Test PlayStation pad", 0x054C, 0x0CE6);
		check("virtual pads attached", xboxId != 0 && psId != 0);
		if (xboxId == 0 || psId == 0)
		{
			Console.WriteLine(Marshal.PtrToStringUTF8(SDL_GetError()));
			return;
		}
		var pads = SdlGamepads.List();
		check("both pads are listed as gamepads", pads.Count == 2 && pads[0].Info.IsGamepad && pads[1].Info.IsGamepad);
		check("vendor and product ids are read", pads.Exists(p => p.VendorId == 0x045E && p.ProductId == 0x0B13));
		var backendList = new SdlInputBackend().GetGameControllers();
		check("the Mac/Linux controller list marks them as gamepads", backendList.Count == 2 && backendList[0].IsGamepad);

		Guid xboxGuid = pads.Find(p => p.VendorId == 0x045E).Info.Id;
		Guid psGuid = pads.Find(p => p.VendorId == 0x054C).Info.Id;
		IJoystickDevice pad = new SdlInputBackend().OpenJoystick(IntPtr.Zero, xboxGuid);
		IntPtr raw = SDL_OpenJoystick(xboxId);
		check("opened as a gamepad", pad.IsGamepad && pad.HasSlider && !pad.HasZAxis);

		JoystickReading read()
		{
			pad.Poll();
			return pad.Read();
		}

		// A virtual pad's triggers use the whole axis range, so -32768 is released.
		SDL_SetJoystickVirtualAxis(raw, 4, -32768);
		SDL_SetJoystickVirtualAxis(raw, 5, -32768);
		JoystickReading r = read();
		check("sticks at rest read centered", r.X == 0 && r.Y == 0 && r.RotationZ == 0);
		SDL_SetJoystickVirtualAxis(raw, 0, 3000); // inside the dead zone
		r = read();
		check("small stick drift is ignored", r.X == 0);
		SDL_SetJoystickVirtualAxis(raw, 0, 32767);
		SDL_SetJoystickVirtualAxis(raw, 1, 32767); // pulled back
		SDL_SetJoystickVirtualAxis(raw, 2, -32768);
		r = read();
		check("left stick right banks fully right (X 11)", r.X == 11);
		check("left stick pulled back climbs (Y 9)", r.Y == 9);
		check("right stick left is full left rudder (rotation Z -5)", r.RotationZ == -5);
		SDL_SetJoystickVirtualAxis(raw, 0, 0);
		SDL_SetJoystickVirtualAxis(raw, 1, 0);
		SDL_SetJoystickVirtualAxis(raw, 2, 0);

		SDL_SetJoystickVirtualButton(raw, 0, 1);
		SDL_SetJoystickVirtualButton(raw, 11, 1); // D-pad up
		r = read();
		check("A reads as button 0", r.Buttons[0]);
		check("D-pad up is the hat, not a button", r.PointOfViewControllers[0] == 0 && !r.Buttons[11]);
		SDL_SetJoystickVirtualButton(raw, 0, 0);
		SDL_SetJoystickVirtualButton(raw, 11, 0);
		SDL_SetJoystickVirtualButton(raw, 14, 1); // D-pad right
		r = read();
		check("D-pad right reads 90 degrees", r.PointOfViewControllers[0] == 9000);
		SDL_SetJoystickVirtualButton(raw, 14, 0);

		// Many of the game's "wait until the button is let go" loops only read, never Poll. On Windows nothing else
		// takes in SDL's new data, so a read alone has to: otherwise A looked held for ever after a menu choice.
		read();
		SDL_SetJoystickVirtualButton(raw, 0, 1);
		Thread.Sleep(20);
		check("a read without Poll sees A pressed", pad.Read().Buttons[0]);
		SDL_SetJoystickVirtualButton(raw, 0, 0);
		Thread.Sleep(20);
		check("a read without Poll sees A let go (Windows menus froze after A)", !pad.Read().Buttons[0]);

		check("Xbox button names", pad.GetButtonName(0) == "A" && pad.GetButtonName(3) == "Y" && pad.GetButtonName(9) == "Left bumper"
			&& pad.GetButtonName(4) == "View" && pad.GetButtonName(6) == "Menu" && pad.GetButtonName(7) == "Left stick click");
		Console.WriteLine("     Xbox: " + string.Join(", ", new[] { 0, 1, 2, 3, 4, 6, 7, 8, 9, 10, 15 }.Select(pad.GetButtonName)));

		// Throttle: the game sets a range, then reads the reversed slider (max - value + min).
		pad.SetSliderRange(2, 20);
		int throttleOf(JoystickReading x) => 20 - x.Sliders[0] + 2;
		check("throttle starts at idle", throttleOf(read()) == 2);
		SDL_SetJoystickVirtualAxis(raw, 5, 32767); // right trigger fully pressed
		read();
		for (int i = 0; i < 25; i++)
		{
			Thread.Sleep(50);
			read();
		}
		SDL_SetJoystickVirtualAxis(raw, 5, -32768);
		int half = throttleOf(read());
		check($"right trigger for about 1.25 s moves the throttle about halfway (got {half} of 2 to 20)", half >= 8 && half <= 14);
		Thread.Sleep(300);
		check("released throttle stays where it was", throttleOf(read()) == half);
		SDL_SetJoystickVirtualAxis(raw, 4, 32767); // left trigger
		read();
		for (int i = 0; i < 40; i++)
		{
			Thread.Sleep(50);
			read();
		}
		SDL_SetJoystickVirtualAxis(raw, 4, -32768);
		check("left trigger brings the throttle back to idle", throttleOf(read()) == 2);

		check("rumble is available", pad.ForceFeedbackAxes > 0);
		pad.InitializeForceFeedback();
		pad.StartEffect(ForceFeedbackEffect.explode);
		pad.Poll();
		Thread.Sleep(120);
		pad.Poll();
		check($"an explosion rumbles both motors (low {rumbleLow}, high {rumbleHigh})", rumbleLow == 65535 && rumbleHigh > 30000);
		pad.StopEffect(ForceFeedbackEffect.explode);
		pad.Poll();
		Thread.Sleep(120);
		pad.Poll();
		check("stopping it stops the rumble", rumbleLow == 0 && rumbleHigh == 0);
		pad.Dispose();
		SDL_CloseJoystick(raw);

		IJoystickDevice ps = SdlGamepads.Open(psGuid);
		check("PlayStation button names", ps.GetButtonName(0) == "Cross" && ps.GetButtonName(1) == "Circle" && ps.GetButtonName(2) == "Square"
			&& ps.GetButtonName(3) == "Triangle" && ps.GetButtonName(9) == "L1" && ps.GetButtonName(4) == "Create" && ps.GetButtonName(6) == "Options");
		Console.WriteLine("     PlayStation: " + string.Join(", ", new[] { 0, 1, 2, 3, 4, 6, 7, 8, 9, 10, 15, 20 }.Select(ps.GetButtonName)));
		ps.Dispose();

		SDL_DetachVirtualJoystick(xboxId);
		SDL_DetachVirtualJoystick(psId);
	}
}
