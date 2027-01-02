/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Changes (2026): the weapons are gone through on a copy of the list, so a jet joining at that moment can't end the game.
*/
using System;
using System.Threading;
using System.Collections;
namespace TDV
{
	public class WeaponsHolder : Holder
	{
		public WeaponsHolder()
			: base()
		{

		}

		protected override void activate()
		{
			try
			{
				running = true;
				clock.restart();
				while (true)
				{
					modifiedProjectorList = false;
					hault(); //will block here if asked to do so,
							 //and then move on when released.
							 // Work on a copy: jets add their weapons from other threads (a mission starting, a wave arriving, a pilot
							 // joining online), and changing the list while it is being gone through ends the game. The lock isn't held
							 // while the weapons run, since they can wait for a thread that is itself waiting to add something.
					object[] weapons;
					lock (lockObject)
						weapons = projectors.ToArray();
					foreach (Object o in weapons)
					{
						((Weapons)o).use();
						if (modifiedProjectorList)
							break;
					}
					if (projectors.Count == 0 && Options.abortGame)
					{
						done = true;
						System.Diagnostics.Trace.WriteLine("Holder ended: " + (this is WeaponsHolder));
						return;
					}
					if (Interaction.isGameFinished())
					{
						//let weapons clean up
						lock (lockObject)
						{
							Weapons.requestedClear = true;
							foreach (Object o in projectors)
								((Weapons)o).use();
							Weapons.requestedClear = false;
						}
						done = true;
						System.Diagnostics.Trace.WriteLine("Holder ended: " + (this is WeaponsHolder));
						return;
					}
					clock.waitForNextTick();
				} //while
			}
			catch (Exception e)
			{
				Common.handleError(e);
			} //catch
		}

	}
}
