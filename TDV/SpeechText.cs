using System;

namespace TDV
{
	/// <summary>Checks on the strings given to recorded (self-voiced) speech.</summary>
	public static class SpeechText
	{
		/// <summary>
		/// True if any piece of a recorded speech string (pieces are split by "&amp;") is neither a number ("#")
		/// nor a sound file, which means screen reader text reached recorded speech by mistake.
		/// </summary>
		public static bool isPlainText(String sFilename)
		{
			if (sFilename == null)
				return false;
			foreach (String piece in sFilename.Split('&'))
			{
				if (piece.Length == 0 || piece.Contains("#"))
					continue;
				if (!piece.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) && !piece.EndsWith(".ogg", StringComparison.OrdinalIgnoreCase))
					return true;
			}
			return false;
		}
	}
}
