/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Changes (Jan 2027, from MG Bledig's fixes): waiting for a holder to stop has a time limit (waitForHault).
* Changes (Dec 30 2026, co-op allies): in a co-op strike with allies, a menu the player has open doesn't hold up the aircraft this game flies for everyone.
*/
using System;
using System.Collections;
using System.Threading;


namespace TDV
{
	public class Holder
	{
		protected Object lockObject;
		private bool added;
		// Paces the loop in activate at one pass per tick.
		protected readonly TickClock clock = new TickClock(Common.intervalMS);
		private Thread thread;
		protected ArrayList projectors;
		protected bool done;
		protected int count;
		protected bool requestedHault;
		private bool haultBecausePaused;
		private volatile bool m_haulted; // set by this holder's thread, waited for by others
		protected bool modifiedProjectorList;
		protected bool running; //Used for Interaction.clearData and terminateProjectors.

		public bool haulted
		{
			get
			{
				return (m_haulted);
			}
			set
			{
				m_haulted = value;
			}
		}

		public Holder()
		{
			lockObject = new object();
			projectors = new ArrayList();
		}

		public virtual void add(Object p)
		{
			lock (lockObject)
			{
				modifiedProjectorList = true;
				projectors.Add(p);
				System.Diagnostics.Trace.WriteIf(p as Projector != null, "Added " + p.ToString() + ", running " + running);
				added = true;
			}
		}

		public void remove(Object p)
		{
			lock (projectors)
				projectors.Remove(p);
			Interaction.removeFromObjectTable(((Projector)p).id);                //if object was prematurely terminated, .kill will not be called.
			modifiedProjectorList = true;
			/*This condition is here mainly for FFA games where
			 * if the last aircraft gets shot down and there is one remaining, the AI thread pool would have 0 projectors.
			 * This would cause this thread to terminate prematurely and when a new player enters the game, the last aircraft standing in the alst match would not
			 * see the object update.
			 * */
			if (Options.mode == Options.Modes.freeForAll && projectors.Count == 0)
				added = false; //Stop game from exiting if 0 opponents exist
		}

		/// <summary>
		/// Starts the running thread on this Holder if it isn't already running.
		/// </summary>
		public void startThread()
		{
			System.Diagnostics.Trace.WriteLine("Starting holder, running state is already " + running);
			if (running)
				return;
			done = false;
			thread = new Thread(activate);
			thread.Start();
		}

		protected virtual void activate()
		{
			try
			{
				running = true;
				clock.restart();
				while (true)
				{
					modifiedProjectorList = false;
					count = 0;
					hault(); //will block here if asked to do so,
							 //and then move on when released.
					Projector apart = movePlayerApart();
					lock (lockObject)
					{
						foreach (Object o in projectors)
						{
							Projector p = (Projector)o;
							if (ReferenceEquals(p, apart))
								continue;
							if (!p.isTerminated)
							{
								// Locks dropped by the network thread are cleared here, between moves, never during one.
								MissionObjectBase m = p as MissionObjectBase;
								if (m != null)
									m.applyPendingLockClears();
								p.move();
							}
							else
							{
								p.freeResources();
								remove(p);
							}
							if (modifiedProjectorList) //IE: if object requested another object to be added to this holder
								break;
						} //foreach
					} //lock
					clock.waitForNextTick();

					/* BUG FIX:
					 * We need to have the added check below since
					 * in an online game, holder[1] will have 0 projectors until a player connects to the FFA.
					 * This would cause the holder to terminate, so when the player connected and
					 * moved, the move would not register.
					 * */
					if (projectors.Count == 0 && (added
						|| Interaction.isFFAFinished()
					|| Options.abortGame
					|| Options.serverEndedGame
					|| Options.requestedShutdown))
					{
						running = false;
						done = true;
						endPlayerThread();
						System.Diagnostics.Trace.WriteLine("Holder ended: " + (this is WeaponsHolder));
						return;
					}
				} //while
			}
			catch (Exception e)
			{
				Common.handleError(e);
			} //catch
		}

		// ---- The player's jet in a co-op strike with allies ----

		/// <summary>How long the other aircraft wait for the player's jet to move, in milliseconds.</summary>
		private const int PlayerMoveMs = 70;
		private Thread playerThread;
		private AutoResetEvent playerGo;
		private readonly ManualResetEventSlim playerMoved = new ManualResetEventSlim(true);
		private volatile Projector playerMoving;

		/// <summary>
		/// In a co-op strike with allies one pilot's game flies the allies and enemy aircraft for everyone. A menu or a held
		/// readout key keeps the player's move from ending, and everything here used to wait for it, so there the player's jet
		/// moves on a thread of its own, and the others go on without it when it takes too long.
		/// </summary>
		/// <returns>The player's jet, which has had its move or is still in it, or null if it moves with the others.</returns>
		private Projector movePlayerApart()
		{
			Projector p = Mission.player;
			bool shared = StrikeMission.isShared && Client.hostStartedGame;
			if (playerMoved.IsSet && (!shared || p == null || p.isTerminated || !holds(p)))
			{
				if (shared)
					StrikeMission.keepGoing();
				return null;
			}
			if (playerMoved.IsSet)
			{
				if (playerThread == null)
				{
					playerGo = new AutoResetEvent(false);
					playerThread = new Thread(movePlayer) { IsBackground = true, Name = "Player's jet" };
					playerThread.Start();
				}
				playerMoving = p;
				playerMoved.Reset();
				playerGo.Set();
			}
			playerMoved.Wait(PlayerMoveMs);
			if (shared)
				StrikeMission.keepGoing();
			return playerMoving;
		}

		private bool holds(Projector p)
		{
			lock (lockObject)
				return projectors.Contains(p);
		}

		private void movePlayer()
		{
			try
			{
				while (true)
				{
					playerGo.WaitOne();
					Projector p = playerMoving;
					if (p == null)
						return; // the game is over
					(p as MissionObjectBase)?.applyPendingLockClears();
					p.move();
					playerMoved.Set();
				}
			}
			catch (Exception e)
			{
				Common.handleError(e);
			}
		}

		private void endPlayerThread()
		{
			if (playerThread == null || !playerMoved.IsSet)
				return;
			playerMoving = null;
			playerGo.Set();
			playerThread = null;
		}

		public bool stopped
		{
			get { return (done); }
		}

		public Thread getAssociatedThread()
		{
			return (thread);
		}

		public bool isEmpty()
		{
			return (projectors == null || projectors.Count == 0);
		}

		public bool changeHaultStatus()
		{
			lock (lockObject)
				return (requestedHault = !requestedHault);
		}
		public bool changeHaultStatus(bool status)
		{
			lock (lockObject)
			{
				requestedHault = status;
				return requestedHault;
			} //lock
		}

		/// <summary>How long to wait for this holder to stop, in milliseconds. It normally takes a tick or two.</summary>
		public static int HaultWaitMs = 5000;

		/// <summary>
		/// Waits until this holder has done what it was asked to do and stopped. Returns false if it won't: it has ended,
		/// nobody is asking it to stop any more, the game is closing, or it took too long.
		/// </summary>
		public bool waitForHault()
		{
			// Spins briefly, then gives the processor away between looks, instead of keeping a core busy.
			SpinWait.SpinUntil(() => haulted || stopped || Options.requestedShutdown || !(requestedHault || Options.isPaused), HaultWaitMs);
			if (!haulted)
				System.Diagnostics.Trace.WriteLine("The holder didn't stop: " + (this is WeaponsHolder));
			return haulted;
		}

		//stops this holder from moving its projectors until this method
		//is called again
		//This method will also cause a hault if
		//the game is paused.
		//requestedHault and haultBecausePaused flags work independently of each other.
		//Therefore, a game could be unpaused but still frozen because requestedHault is set, and vice versa.
		protected void hault()
		{
			if (Options.isPaused)
				haultBecausePaused = true;
			if (requestedHault || haultBecausePaused)
			{
				while (requestedHault || haultBecausePaused)
				{
					System.Diagnostics.Trace.WriteLine("In pause state");
					if (Interaction.isGameFinished() && !Options.isLoading)
					{ //during load, gameFinished may be true because objects are cleared
						requestedHault = false; //don't hault again,
												//since objects need to clean up.
						haultBecausePaused = false;
						break;
					}
					if (haultBecausePaused)
					{
						if (!Options.isPaused)
							haultBecausePaused = false;
					} //if haulted because the game paused
					  //Now we've done everything,
					  //like mute if we have to, so signal a hault success.
					if (!haulted)
						haulted = true;
					Thread.Sleep(200);
				} //while requestedHault || haultBecausePaused
				haulted = false;
			} //if requested hault
		}

		/// <summary>
		/// Clears this holder, but does not stop it.
		/// </summary>
		public void clear()
		{
			lock (lockObject)
			{
				Projector p = null;
				Weapons w = null;
				// Silence everything first. Letting each object go below can wait for an explosion to finish, and the
				// engines of the objects still waiting their turn used to keep running all that time.
				foreach (Object o in projectors)
				{
					if ((p = o as Projector) != null)
					{
						p.requestingTerminate();
						p.silenceLoops();
					}
				}
				foreach (Object o in projectors)
				{
					if ((p = o as Projector) != null)
					{
						p.requestingTerminate();
						p.freeResources();
						Interaction.removeFromObjectTable(p.id);
					}
					else if ((w = o as Weapons) != null)
					{
						Weapons.requestedClear = true;
						w.use();
						Weapons.requestedClear = false;
					}
				}
				projectors.Clear();
				modifiedProjectorList = true;
			}
			added = false;
		}

		/// <summary>
		/// Determines if this holder is ticking. Note that holders can be running and empty at the same time
		/// such as in an online game where a spectator is waiting for aircraft to join.
		/// </summary>
		/// <returns>True if the holder is ticking, false otherwise.</returns>
		public bool isRunning()
		{
			return running;
		}

		/// <summary>
		/// Clears the holder and stops the holder thread.
		/// </summary>
		public void stopNow()
		{
			bool added2 = added;
			clear();
			added = added2; //clear sets added to false, but we may not want that here.
			done = true;
		}

	}
}
