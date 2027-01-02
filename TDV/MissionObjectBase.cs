/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Changes (Dec 2026, forum request): ground defenses can keep firing in the fight with Julius (Options.groundFireInFinalFight).
* Changes (Dec 30 2026, forum request): allied ground units (AllyGround.cs), which enemy ground units also fire at.
* Changes (Dec 29 2026, forum request): a strike mission's enemies lock on to the nearest of the player and the allied fighters (lockNearestOpponent).
* Changes (Dec 30 2026, co-op allies): co-op strikes with allies: enemies go for every pilot.
*/
using System;
using System.IO;
using System.Threading;
using BPCSharedComponent.VectorCalculation;
using BPCSharedComponent.ExtendedAudio;
using BPCSharedComponent.ExtendedAudio;
namespace TDV
{
	public partial class MissionObjectBase : Projector
	{
		private int serverSendTicks;
		private Instructions m_inst;
		private Weapons m_weapon;
		private bool m_mustKill;
		private bool m_noKill;
		protected ExtendedAudioBuffer explodeSound;
		private String m_explodeString;
		private String m_serverTag;
		private int m_maxProbability;

		public String serverTag
		{
			get { return m_serverTag; }
			set { m_serverTag = value; }
		}

		//The higher this number, the greater chance an object has of
		//firing at the player
		//100 means that the object will fire at the player
		//every tick.
		protected int maxProbability
		{
			get { return (m_maxProbability); }
			set { m_maxProbability = value; }
		}

		/// <summary>The enemy skill this object fights with: the mission's for a strike mission's enemy ground targets and ships, normal for everything else. Aircraft go by their pilot's rank.</summary>
		protected StrikeMissionSpec.Skill skill
		{
			get
			{
				StrikeMissionSpec.Skill s = StrikeMission.enemySkill;
				return s == StrikeMissionSpec.Skill.normal || this is Aircraft || !isAI || isAllied || !StrikeMission.isMissionEnemy(this) ? StrikeMissionSpec.Skill.normal : s;
			}
		}

		/// <summary>The chance, in percent, that this object fires on a tick when it may.</summary>
		public virtual int fireChance
		{
			get { return EnemySkills.fireChance(maxProbability, skill); }
		}

		/// <summary>Gives a strike mission's enemy its skill's ammunition and bursts. Called once, as it's placed.</summary>
		public void armForSkill()
		{
			if (skill == StrikeMissionSpec.Skill.normal)
				return;
			WeaponTypes w = weapon.weaponIndex;
			weapon.setAmmunitionFor(w, EnemySkills.ammunition(weapon.ammunitionFor(w), skill));
		}

		//allows to specify
		//what sound will be played when object is destroyed
		//this class's performDeaths method will load the sound
		//when the object is destroyed.
		protected String explodeString
		{
			get { return (m_explodeString); }
			set { m_explodeString = value; }
		}


		public InstructionNode currentNode()
		{
			return (instructions.current());
		}
		public Projector player
		{
			get { return (Mission.player); }
		}
		public bool mustKill
		{
			get { return (m_mustKill); }
			set { m_mustKill = value; }
		}
		public bool noKill
		{
			get { return (m_noKill); }
			set { m_noKill = value; }
		}
		public Instructions instructions
		{
			get { return (m_inst); }
			set { m_inst = value; }
		}
		public virtual Weapons weapon
		{
			get { return (m_weapon); }
			set { m_weapon = value; }
		}
		public MissionObjectBase(string n, Instructions inst)
			: base(0, 0, StrikeMission.isCreatingAlly ? "al" + n : n, true) // "alt", an allied tank
		{
			m_inst = inst;
			m_weapon = new Weapons(this);
			maxProbability = 5;
			isObject = true;
			showInList = true;
		}
		public MissionObjectBase(Int16 d, Int16 maxspeed, string name, Instructions inst)
			: base(d, maxspeed, name, true)
		{
			m_inst = inst;
			m_weapon = new Weapons(this);
			maxProbability = 5;
			isObject = true;
		}

		public MissionObjectBase(Int16 d, Int16 maxspeed, string name, bool isAI, Instructions inst)
			: base(d, maxspeed, name, isAI)
		{
			m_inst = inst;
			m_weapon = new Weapons(this);
			maxProbability = 5;
			isObject = true;
		}

		public MissionObjectBase(Int16 d, Int16 maxspeed, string name, bool isAI)
			: base(d, maxspeed, name, isAI)
		{
			m_weapon = new Weapons(this);
			maxProbability = 5;
			isObject = true;
		}

		//sets attributes for this object
		public void setAttributes(bool mustKill, bool noKill)
		{
			this.mustKill = mustKill;
			this.noKill = noKill;
			if (mustKill)
			{
				Instructions.incrementMaxMustKill();
			}
		}
		protected virtual bool registerLock()
		{
			if (Interaction.isGameFinished())
				return false;
			if (isAlliedGround)
				return lockAsAlly();
			// Enemy aircraft leave allied ground units alone.
			if (StrikeMission.choosesOpponent(this))
				return lockNearestOpponent();
			if (Weapons.inRange(this, Mission.player, weapon.lockingRange)
				&& !weapon.isValidLock())
			{
				weapon.lockIndex = Mission.player.id;
				Interlocked.Increment(ref Mission.locks);
				return true;
			}
			else if (!Weapons.inRange(this, Mission.player, weapon.lockingRange)
						  && weapon.isValidLock())
			{
				weapon.lockIndex = "-";
				Interlocked.Decrement(ref Mission.locks);
				return false;
			}
			return false; //code won't get here anyway
		}

		/// <summary>
		/// With allies in the mission, this enemy locks on to the nearest of them and the player, and keeps that
		/// target until it is out of range, down or on the ground.
		/// </summary>
		private bool lockNearestOpponent()
		{
			if (weapon.isValidLock())
			{
				Projector held = weapon.getLockedTarget();
				if (held == null || StrikeMission.keepsTarget(this, held) && Weapons.inRange(this, held, weapon.lockingRange))
					return false;
				weapon.lockIndex = "-";
				Interlocked.Decrement(ref Mission.locks);
				(held as Aircraft)?.stopLockAlert(); // nobody else would tell the player this one has let go
				return false;
			}
			Projector foe = StrikeMission.opponentOf(this);
			if (foe == null || !Weapons.inRange(this, foe, weapon.lockingRange))
				return false;
			weapon.lockIndex = foe.id;
			Interlocked.Increment(ref Mission.locks);
			return true;
		}

		public void processRoute()
		{
			if (isAlliedGround)
			{
				driveAsAlly();
				return;
			}
			if (currentNode().target)
			{
				direction = Degrees.GetDegreesBetween(x, y, currentNode().x, currentNode().y);
			}
		}

		public void moveNext()
		{
			if (instructions.current().target)
			{
				if (Degrees.getDistanceBetween(x, y, currentNode().x, currentNode().y) <= 1.0)
				{
					instructions.moveNext();
				}
			}
		}

		protected virtual String fireWeapon()
		{
			// The original game silenced every ground defense for the fight with Julius; the setting can keep them firing.
			if (Mission.isJuliusFight && !Options.groundFireInFinalFight)
				return null;
			if (weapon.inFiringRange())
			{
				if (Common.getRandom(1, 100) <= fireChance)
					weapon.use(weapon.weaponIndex, weapon.getLockedTarget(), weapon.firingRange);
			}
			return null;
		}

		protected virtual void performDeaths()
		{
			if (isRequestedTerminated
				|| cause == Interaction.Cause.sentForTermination)
				return;
			if (hit())
			{
				explodeSound = loadSound(explodeString);
				playSound(explodeSound, true, false);
				isRequestedTerminated = true;
				Interaction.kill(this);
			}
		}

		/// <summary>
		/// Checks to see if this object can be disposed.
		///</summary>
		///<returns>True if the object can be disposed, false otherwise.</returns>
		public override bool readyToTerminate()
		{
			if (isProjectorStopped || dirty)
				return true;

			if (explodeSound == null || (explodeSound != null && !DSound.isPlaying(explodeSound)))
			{ //game hasn't ended, or explode sound is playing
				if (Interaction.isGameFinished(true))
					System.Diagnostics.Trace.WriteLine(String.Format("shutdown {0}, demo expired {1}, abort {2}, player damage is {3}", Options.requestedShutdown, Options.demoExpired, Options.abortGame, (Mission.player == null) ? 0 : Mission.player.damage));
				return isRequestedTerminated || Interaction.isGameFinished(true);
			}
			return false;
		}

		public override void cleanUp()
		{
			weapon.use(); //will stop any weapons if it's end of match
		}

		public override void save(BinaryWriter w)
		{
			base.save(w);
			weapon.save(w);
			if (instructions != null)
				instructions.save(w);
		}

		public override bool load()
		{
			if (!base.load())
				return false;
			weapon.load();
			if (this is BattleShip
				|| this is Tank)
				instructions.load();
			return true;
		}

		// Lock clears asked for by the network thread, done by this object's own game thread before its next move.
		private readonly System.Collections.Concurrent.ConcurrentQueue<String> pendingLockClears = new System.Collections.Concurrent.ConcurrentQueue<String>();

		/// <summary>
		/// Drops this object's lock if it is on the given object. Called from the network thread when a player or bot
		/// leaves, so the lock is only cleared later by <see cref="applyPendingLockClears"/>: clearing it in the middle of
		/// this object's move (between "is the lock valid?" and "where is the target?") made the target null and crashed the game.
		/// </summary>
		public void removeLockIf(String id)
		{
			if (id != null)
				pendingLockClears.Enqueue(id);
		}

		/// <summary>
		/// Clears the locks that <see cref="removeLockIf"/> asked for. Holder calls this on the game thread before each move.
		/// </summary>
		public void applyPendingLockClears()
		{
			String id;
			while (pendingLockClears.TryDequeue(out id))
			{
				Weapons w = weapon;
				if (w != null && id.Equals(w.lockIndex))
					w.clearLock();
			}
		}

		public override void freeResources()
		{
			base.freeResources();
			DSound.unloadSound(ref explodeSound);
		}
		protected void sendObjectUpdate()
		{
			if (isSender())
			{
				//Only send x and y and z and ... values on every tenth tick, or every 1 second.
				//Will minimize server load.
				Client.sendObjectUpdate(Client.completeBuild(this, (++serverSendTicks) == 10), id);
				if (serverSendTicks == 10)
					serverSendTicks = 1;
			} //if isSender
		}

		/// <summary>Which tick of the 9 between two full updates this object starts on.</summary>
		protected void startUpdatesAt(int tick)
		{
			serverSendTicks = tick;
		}

		protected void sendFinalObjectUpdate()
		{
			Client.sendObjectUpdate(Client.completeBuild(this, true),
					id, true); //send last object state.
		}

	}
}
