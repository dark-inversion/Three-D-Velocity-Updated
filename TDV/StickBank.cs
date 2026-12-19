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

		/// <summary>
		/// Back stick in a bank: how much of the pull still raises the nose. A real jet turns by banking and pulling, and
		/// the steeper the bank, the more of the pull goes into the turn rather than the climb. Before, pulling back in
		/// a bank only climbed. This is the cosine of the bank: all of it wings level, half at 60 degrees, little at 80.
		/// </summary>
		public static float pullClimbShare(int bank)
		{
			return (float)Math.Cos(Math.Min(Math.Abs(bank), 90) * Math.PI / 180.0);
		}

		/// <summary>
		/// The turn rate with the stick pulled back in a bank. levelRate is the turn rate the bank alone gives (as if the
		/// pilot pulled just enough to hold the turn level, which needs 1 / cos(bank) g); pull is how far back the stick is,
		/// 0 to 1, and maxG the most g the wing can pull now. Full back stick pulls maxG, and the turn rate follows the real
		/// formula for that g, so the tightest turn is what the jet can really do at its speed.
		/// </summary>
		public static float pullTurnRate(float levelRate, int bank, float pull, float maxG)
		{
			int b = Math.Abs(bank);
			if (pull <= 0f || b <= 0 || b >= 90 || levelRate == 0f)
				return levelRate;
			double levelG = 1.0 / Math.Cos(b * Math.PI / 180.0);
			if (maxG <= levelG)
				return levelRate;
			double g = levelG + Math.Min(pull, 1f) * (maxG - levelG);
			double ratio = Math.Sqrt(g * g - 1.0) / Math.Tan(b * Math.PI / 180.0);
			return (float)(levelRate * ratio);
		}

		/// <summary>The bank angle for a stick position from -Range (full left) to Range (full right).</summary>
		public static int bankAngle(int stickX)
		{
			int a = Math.Min(Math.Abs(stickX), Range);
			int bank = a >= Range ? 90 : a * DegreesPerStep;
			return stickX < 0 ? -bank : bank;
		}
	}
}
