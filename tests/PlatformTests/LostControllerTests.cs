using System;
using BPCSharedComponent.Platform;

internal static partial class Program
{
	/// <summary>An unplugged flight stick reads as let go and is tried again twice a second, instead of crashing.</summary>
	private static void lostController()
	{
		Console.WriteLine("Unplugged controller:");
		JoystickReading held = new JoystickReading
		{
			X = 7,
			Y = -4,
			Z = 6,
			RotationZ = 3,
			Sliders = new[] { 9, 2 },
			Buttons = new bool[128],
			PointOfViewControllers = new[] { 9000, -1, -1, -1 }
		};
		held.Buttons[0] = true;
		JoystickReading r = LostController.Resting(held);
		check("stick centred", r.X == 0 && r.Y == 0 && r.RotationZ == 0);
		check("throttle lever kept", r.Z == 6 && r.Sliders[0] == 9 && r.Sliders[1] == 2);
		check("buttons let go, same count", r.Buttons.Length == 128 && !r.Buttons[0]);
		check("hats centred", r.PointOfViewControllers.Length == 4 && Array.TrueForAll(r.PointOfViewControllers, h => h == -1));
		JoystickReading none = LostController.Resting(null);
		check("never read: still a usable reading", none.Buttons.Length > 0 && none.PointOfViewControllers[0] == -1);
		LostController l = new LostController();
		check("not lost: no retry", !l.ShouldRetry(0));
		l.Failed(10);
		check("first failure retries at once", l.ShouldRetry(10));
		check("then waits", !l.ShouldRetry(10.2));
		check("retries after half a second", l.ShouldRetry(10 + LostController.RetryEverySeconds));
		l.Recovered();
		check("recovered", !l.IsLost && !l.ShouldRetry(100));
	}
}
