/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Changes (2026, co-op strike): online, this game's own weapons can hit the co-op strike's targets, which only exist here.
* Changes (Dec 2026, forum reports): shots pass by a strike mission's carrier and refueler (isOwnSideInStrike); missiles
* can have a wider height window (verticalReach).
* Changes (Dec 2026, forum report): spectators hear missiles fired, flying and hitting (playHit, shareLaunch, playFlightSound).
* Changes (Dec 29 2026, forum request): shots between the player and allied fighters pass by, unless the mission says they hit (StrikeMission.shotsPassBy).
* Changes (Dec 30 2026, co-op allies): which game decides a hit in a co-op strike with allies.
*/
using System;
using System.Collections.Generic;
using System.IO;
using BPCSharedComponent.VectorCalculation;
// .NET also has a System.Range type; this file means the game's own Range.
using Range = BPCSharedComponent.VectorCalculation.Range;
using BPCSharedComponent.ExtendedAudio;
using BPCSharedComponent.ExtendedAudio;
namespace TDV
{
	public abstract class WeaponBase : Projector, Explosive
	{
		public event readyToDisposeHandler readyToDispose;

		public event hitHandler eventHit;

		private bool m_finished;
		private List<Projector> vArray; //all the objects we are close to; null if there are none
		private readonly List<Projector> nearby = new List<Projector>(); //the list vArray points at when it is not null
		private Projector m_target;
		private Range reachRange;
		private int m_ticks;
		private bool m_performing;
		private Weapons m_weapon;
		private Projector m_origTarget;
		private bool m_followTarget;
		protected ExtendedAudioBuffer expl;
		protected WeaponTypes type;

		//Will determine if during mission mode,
		//if this weapon should raise itself to the
		//target object's altitude if
		//the target's altitude changes.
		protected bool followTarget
		{
			get { return m_followTarget; }
			set { m_followTarget = value; }
		}

		public Projector origTarget
		{
			get { return m_origTarget; }
			set { m_origTarget = value; }
		}

		public bool finished
		{
			get { return (m_finished); }
			set { m_finished = value; }
		}
		public Projector target
		{
			get { return (m_target); }
			set { m_target = value; }
		}

		public int ticks
		{
			get { return (m_ticks); }
			set { m_ticks = value; }
		}

		public bool performing
		{
			get { return (m_performing); }
			set { m_performing = value; }
		}

		public Weapons weapon
		{
			get { return (m_weapon); }
			set { m_weapon = value; }
		}

		/// <summary>
		/// Creates a new weapon.
		/// </summary>
		/// <param name="weapon">The Weapons class of the creator of this weapon.</param>
		/// <param name="n">The name of this weapon.</param>
		public WeaponBase(Weapons weapon, String n) : base(n)
		{
			//Assign the name of this instance of weapon to its id so that it can be matched and deleted later
			this.weapon = weapon;
			x = weapon.creator.x;
			y = weapon.creator.y;
			z = weapon.creator.z;
			isAI = weapon.creator.isAI; //So loadSound and playSound work properly.
										// A watched pilot's weapons are heard from the cockpit, like their guns. They used to play as if from outside,
										// where a few feet of height between the jet and the listener is enough to make a sound all but silent.
			hearLike(weapon.creator);
			followTarget = true;
			expl = null;
			setDamagePoints(1);
		}
		/// <summary>
		/// The speed a missile or bullet really travels at: its own speed plus the forward speed of the jet that
		/// fired it, as in real life. (It used to ignore the launcher's speed, so a jet at full afterburner could
		/// outrun its own missiles.)
		/// </summary>
		/// <param name="ownSpeed">The weapon's speed relative to the launcher, in mph.</param>
		protected float launchSpeed(float ownSpeed)
		{
			if (weapon == null || weapon.creator == null)
				return ownSpeed;
			return ownSpeed + Math.Max(0f, weapon.creator.getHorizontalSpeed());
		}

		/// <summary>True if this was fired by one ground unit or ship at another (MissionObjectBase.isGroundDuel).</summary>
		protected bool isGroundDuel
		{
			get { return MissionObjectBase.isGroundDuel(weapon.creator, origTarget); }
		}

		/// <summary>The speed of a shell from one ground unit at another, in mph.</summary>
		public const float DuelShellSpeed = 2000f;
		/// <summary>The furthest such a shell flies, in miles.</summary>
		public const float DuelShellMiles = 12f;

		/// <summary>Keeps a shell in a ground duel pointed at its target. Headings are whole degrees, so without this it would often pass by.</summary>
		protected void aimInDuel()
		{
			if (isGroundDuel && Weapons.isValidLock(origTarget))
				direction = Degrees.GetDegreesBetween(x, y, origTarget.x, origTarget.y);
		}

		/// <summary>True when a shell's flight is over: with its sound, or in a ground duel, once it's too far or its target is gone.</summary>
		protected bool shellSpent(ExtendedAudioBuffer flight)
		{
			if (!isGroundDuel)
				return !DSound.isPlaying(flight);
			if (totalDistance <= DuelShellMiles && Weapons.isValidLock(origTarget))
				return false;
			flight.stop();
			return true;
		}

		public bool isPerforming()
		{
			return (performing);
		}

		public bool isFinished()
		{
			return finished && !performing || Weapons.requestedClear;
		}

		public Projector getLockedTarget()
		{
			return (target);
		}

		public virtual void onTick()
		{
			findNearbyObjects();
			updateTotalDistance();
			move();
			if (Options.groundAttackRules
				&& followTarget
				&& origTarget != null)
			{
				// A missile from the ground climbs toward a jet at a limited rate; jumping straight to the jet's
				// height made ground fire impossible to dodge (see GroundMissiles). Weapons dropped on ground targets
				// still go straight to their height, as in the original.
				if (GroundMissiles.firedFromGroundAt(weapon.creator, origTarget))
					z = GroundMissiles.climbToward(z, origTarget.z, Common.interval);
				else
					z = origTarget.z;
			}
			if (damage < 1)
			{
				expl = DSound.LoadSound(DSound.SoundPath + "/m4-1.wav");
				DSound.PlaySound(expl, true, false);
				finished = true;
			}
		}

		/// <summary>
		/// Notes which objects are within reach of this projectile, every tick. It looks through the list that
		/// all projectiles share (Interaction.getTargetObjects) instead of locking and copying the object table
		/// itself, which every projectile in flight used to do each tick until something came within reach.
		/// It also used to keep its first list for good, so an object that came near later could not be hit.
		/// </summary>
		private void findNearbyObjects()
		{
			nearby.Clear();
			foreach (Projector p in Interaction.getTargetObjects())
			{
				if (p.unlisted || p.isRequestedTerminated || !p.showInList
					|| ReferenceEquals(p, this)
					|| !Weapons.inRange(this, p, reachRange))
					continue;
				nearby.Add(p);
			}
			vArray = nearby.Count > 0 ? nearby : null;
		}

		//Determines if this weapon is close enough to consider itself a hit
		//If it is, this method returns the projector that should be hit.
		//If no projectors are in range, this method
		//returns null.
		//NOTE: This method does NOT modify the target variable.
		//Therefore, target can still be used as normal.
		public bool inFiringRange()
		{
			if (vArray != null)
			{
				foreach (Projector p in vArray)
				{
					if (p.Equals(weapon.creator)
						|| !p.showInList
						|| ((Mission.refueler != null && p.Equals(Mission.refueler)
						|| Mission.carrier != null && p.Equals(Mission.carrier))
						&& !weapon.creator.Equals(Mission.player))
						)
						continue; //don't let weapon hit the launcher.
								  //Also don't let it hit the refuelr or carrier if it's not the player firing
					if (isGroundDuel && p is Aircraft)
						continue; // it's down on the ground, where a jet may be waiting on the runway
					if (isOwnSideInStrike(p) || StrikeMission.shotsPassBy(weapon.creator, p))
						continue;
					// Realistic choppers fight in a group beside a missile site, and their missiles hit hard, so they pass by their own side.
					if (weapon.creator is Chopper chopper && chopper.isRealistic && StrikeMission.isMissionEnemy(p) && !StrikeMission.isOurs(p))
						continue;
					if (Weapons.isValidLock(p) && strikes(p) && decidesHit(p))
					{
						target = p;
						return true;
					}
				} //foreach
			} //if vArray != null
			else
			{
				//vArray is null,
				//meaning there is a defined target to hit,
				//Or a targetless weapon just didn't find any projectors in range
				if (origTarget != null
					&& strikes(origTarget) && Weapons.isValidLock(origTarget)
					&& (!StrikeMission.isShared || origTarget is WeaponBase || decidesHit(origTarget)))
				{
					target = origTarget;
					return true;
				}
				return false;
			} //vArray == null
			return false;
		}

		/// <summary>
		/// Online, true if this game says whether this weapon hit p, as the game that flies a jet does. A co-op strike's targets
		/// have rules of their own (StrikeMission.decidesHit).
		/// </summary>
		private bool decidesHit(Projector p)
		{
			return !Options.isPlayingOnline || (Options.mode == Options.Modes.onlineStrike ? StrikeMission.decidesHit(weapon.creator, p) : p.isSender());
		}

		/// <summary>
		/// In a strike mission the carrier and the refueler are on the pilots' side: shots pass by them. A battleship next
		/// to the carrier used to be shielded by it, since the player's shots hit the carrier instead (forum report, Dec
		/// 2026). Attackers wear the carrier down on their own (StrikeMission.attackCarrier).
		/// </summary>
		public static bool isOwnSideInStrike(Projector p)
		{
			return Options.isStrikeMission && (p is AircraftCarrier || p is MidAirRefueler);
		}

		/// <summary>
		/// How far, in miles, a weapon may pass from a jet's center and still hit it. Jets used to count their
		/// whole half-mile radius, so a weapon hit anywhere within 0.6 miles (about 8.5 degrees either side at
		/// 4 miles). This narrows it to 0.4 miles (about 5.7 degrees), still wide enough to aim by ear.
		/// The same for every mode and every player, online included.
		/// </summary>
		public const float AircraftHitRadius = 0.3f;

		/// <summary>
		/// True if this weapon is touching p. Same as collidesWith, except that jets are a smaller target.
		/// </summary>
		private bool strikes(Projector p)
		{
			if (!(p is Aircraft))
				return collidesWith(p);
			float dx = x - p.x;
			float dy = y - p.y;
			return (float)Math.Sqrt(dx * dx + dy * dy) < radius + AircraftHitRadius
				&& Math.Abs(z - p.z) < verticalReach(p);
		}

		/// <summary>How far above or below this weapon a jet can be and still be hit, in feet.</summary>
		protected virtual float verticalReach(Projector p)
		{
			return height + p.height;
		}

		//Determines if the current projectile is vertically aligned with tz.
		public bool inVerticalRange(float tz)
		{
			if (origTarget == null)
				throw new ArgumentException("Orig Target was null "
			+ "during vertical range alignment.");
			return (Math.Abs(z - origTarget.z) <= tz);
		}

		public override bool Equals(object o)
		{
			return (object.ReferenceEquals((object)this, o));
		}

		public override int GetHashCode()
		{
			return base.GetHashCode();
		}

		//based on the neutralized speed of this projectile,
		//this emthod returns what horizontal distance is achievable closest to the target.
		protected Range getIdealFireRange()
		{
			return new Range((speed / 60f / 60f / 1000f * Common.intervalMS) + 0.2f, 3f);
		}

		public override void save(BinaryWriter w)
		{
			w.Write(name); //used so load knows what weapon to create
			if (origTarget != null)
				w.Write(origTarget.id);
			else
				w.Write("-");
			//OrigTarget could be null if no specific target was specified.
			w.Write(reachRange.horizontalDistance);
			w.Write(reachRange.verticalDistance);
			base.save(w, false); //Don't save name,
								 //since we already saved it above.
			w.Write(finished);
		}

		public override bool load()
		{
			if (!base.load())
				return false;
			BinaryReader r = Common.inFile;
			finished = r.ReadBoolean();
			System.Diagnostics.Trace.WriteLine("W2Create " + id);
			return true;
		}

		public virtual void initRange(Range reachRange)
		{
			this.reachRange = reachRange;
		}

		/// <summary>
		/// Plays a sound in 3D desipte setting of isAI.
		/// </summary>
		/// <param name="s">The ExtendedAudioBuffer to play.</param>
		/// <param name="stopFlag">True if this sound should be stopped before it is played or replayed.</param>
		/// <param name="loopFlag">True if this sound should loop.</param>
		protected void playSound3d(ExtendedAudioBuffer s, bool stopFlag, bool loopFlag)
		{
			DSound.PlaySound3d(s, stopFlag, loopFlag, x, z, y, fades: true);
		}

		private static int lastFlightNumber;
		private volatile String m_flightFile;

		/// <summary>The recording heard as this weapon flies, or null if it isn't heard flying now.</summary>
		public String flightFile
		{
			get { return performing && !finished ? m_flightFile : null; }
		}
		/// <summary>True if the flight sound loops.</summary>
		public bool flightLoops { get; private set; }
		/// <summary>Tells this weapon's flight sound from the others for those watching.</summary>
		public int flightNumber { get; } = System.Threading.Interlocked.Increment(ref lastFlightNumber);

		/// <summary>Each tick in flight: plays the weapon's sound where it is now, and notes it for spectators (Aircraft.shareFlyingSounds).</summary>
		protected void playFlightSound(ExtendedAudioBuffer s, String file, bool loop)
		{
			playSound3d(s, false, loop);
			flightLoops = loop;
			m_flightFile = file;
		}

		/// <summary>
		/// Plays the sound of this weapon hitting something, and passes it on to anyone watching the pilot it concerns
		/// when their own game can't know of the hit.
		/// </summary>
		/// <param name="file">The recording, without the a_ of the ones heard from outside.</param>
		protected ExtendedAudioBuffer playHit(Projector target, String file)
		{
			ExtendedAudioBuffer sound = target.loadSound(target.soundPath + file);
			// Whoever fired it hears it hit from any distance; that is how they know.
			bool isOwnShot = !isAI || autoPlayTarget;
			target.playSound(sound, true, false, !isOwnShot);
			shareHit(target, file);
			return sound;
		}

		/// <summary>The part of playHit for those watching.</summary>
		protected void shareHit(Projector target, String file)
		{
			// Every pilot's game has its own copies of a co-op strike's targets, and only that pilot's game sees their
			// shots land, or the pilot hit by them. Hits between players reach everyone through the server already.
			if (!StrikeMission.isOnline)
				return;
			if (weapon.creator.role == OnlineRole.none)
				(target as Aircraft)?.shareSound(file);
			else if (target.role == OnlineRole.none)
				(weapon.creator as Aircraft)?.shareSoundAt(file, target);
		}

		/// <summary>
		/// Passes the sound of a co-op strike's enemy firing at a pilot on to anyone watching that pilot. Call it
		/// where the sound is played, before the weapon moves on.
		/// </summary>
		protected void shareLaunch(String file)
		{
			if (StrikeMission.isOnline && weapon.creator.role == OnlineRole.none)
				(origTarget as Aircraft)?.shareSoundAt(file, this);
		}

		protected void fireHitEvent(Projector target, int damageAmount)
		{
			if (eventHit != null)
				eventHit(this, target, damageAmount, type);
		}
		protected void fireDisposeEvent()
		{
			if (readyToDispose != null)
				readyToDispose(this);
		}
		abstract public void lockOn(Projector target);

		abstract public void use();

		abstract public void serverSideHit(Projector target, int remainingDamage);

		public virtual void free()
		{
			DSound.unloadSound(ref expl);
		}

		protected void explode()
		{
			expl = DSound.LoadSound(DSound.SoundPath + "/m4-1.wav");
			playSound3d(expl, true, false);
			List<Projector> hits = Interaction.getObjectsInRange(this, new Range(2f, 1000f), Interaction.RangeFlag.existing);
			if (hits == null)
				return;
			foreach (Projector hit in hits)
			{
				if (isOwnSideInStrike(hit) || StrikeMission.shotsPassBy(weapon.creator, hit))
					continue;
				if (StrikeMission.isShared && !decidesHit(hit))
					continue;
				fireHitEvent(hit, 10);
			}
		}

	}
}
