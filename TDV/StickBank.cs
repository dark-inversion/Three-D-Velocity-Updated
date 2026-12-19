using System;

namespace TDV
{
	/// <summary>
	/// Turns the stick's left-right position into a bank angle. The stick used to give only five steps of 18 degrees,
	/// and full stick was 90 degrees, where the jet stops turning (and below 400 mph the engine cuts out), so a hard
	/// turn needed the stick held just short of the edge. Now the stick reads in 8 degree steps up to 80 degrees, and only
	/// the very end of its travel gives 90 degrees, which rolls the jet over as it always did (the stick's way into a
	/// split-S or an aileron roll).
	/// </summary>
	public static class StickBank
	{
		/// <summary>How far the stick reads to each side (see JoystickReading.XRange): 1 to 10 bank, 11 rolls.</summary>
		public const int Range = 11;

		/// <summary>Degrees of bank for each step of the stick before the roll at full stick.</summary>
		public const int DegreesPerStep = 8;

		/// <summary>The bank angle for a stick position from -Range (full left) to Range (full right).</summary>
		public static int bankAngle(int stickX)
		{
			int a = Math.Min(Math.Abs(stickX), Range);
			int bank = a >= Range ? 90 : a * DegreesPerStep;
			return stickX < 0 ? -bank : bank;
		}
	}
}
