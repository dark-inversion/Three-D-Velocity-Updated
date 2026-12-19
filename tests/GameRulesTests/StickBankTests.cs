using System;
using TDV;

/// <summary>Flight stick bank: finer steps, 80 degrees before the roll, full stick still rolls (forum report).</summary>
static class StickBankTests
{
	public static void run(Action<String, bool, bool> check)
	{
		check("Centred stick is wings level", true, StickBank.bankAngle(0) == 0);
		check("A small push banks a little", true, StickBank.bankAngle(1) == 8);
		check("Left is negative bank", true, StickBank.bankAngle(-3) == -24);
		check("Just short of full stick is 80 degrees, still turning", true, StickBank.bankAngle(10) == 80 && StickBank.bankAngle(-10) == -80);
		check("Full stick still rolls (90 degrees)", true, StickBank.bankAngle(11) == 90 && StickBank.bankAngle(-11) == -90);
		check("Out-of-range readings are clamped", true, StickBank.bankAngle(40) == 90);
		bool increasing = true;
		for (int x = 1; x <= StickBank.Range; x++)
			if (StickBank.bankAngle(x) <= StickBank.bankAngle(x - 1))
				increasing = false;
		check("More stick always banks more", true, increasing);
	}
}
