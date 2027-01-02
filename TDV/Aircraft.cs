/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Changes (2026, race tracks): a track may set its laps; in an online race the jet flies on after the last lap and the server decides the finish.
* Changes (2026, co-op strike): mission-fighter rules apply online only to the mission's own enemy jets, not other players' jets.
* Changes (2026): a co-op strike's enemy jets and choppers are flown by each pilot's own game (flownHere).
* Changes (2026, forum report): strike-mission enemies chase at any height (chasesAnywhere); refueler can be called 7 times (MaxRefuelCalls).
* Changes (2026, forum report): the story's F menu says the refueler calls left; Enter skips Captain Chase's cooling-system message.
* Changes (2026, forum report): another player's shots are replayed at the pace they were fired (FireReplay); the lock list has no "Lock on" title; Shift+P says the ping.
* Changes (2026, training flight): training can fly with realistic flight; its stages and spoken notes allow for it.
* Changes (2026, checkpoints): a crash in training records its section, and training can start again from it.
* Changes (2026, forum report): computer jets wait for a safe speed before lifting off with realistic flight (racers
* stalled and crashed); a crash on landing says why; the landing speed is said in knots, as the speed key says it.
* Changes (Dec 22 2026, spectator sounds): copies of other players' jets take their engine and afterburner from the pilot's
* updates instead of working them out from fuel and bank here, so they don't go silent while the real jet flies on.
* Changes (Dec 2026, forum report): a split-S breaks a sector lock, as turning and rolling do; a split-S, a barrel roll or
* leveling out by hand ends auto-elevation; no flight controls or gun sound while on the carrier's deck online.
* Changes (Dec 2026, forum request): "level out" is heard when a barrel roll that interrupted a climb or descent ends, since the
* roll levels the nose. A roll from level flight says nothing.
* Changes (Dec 2026, forum request): Shift+Home levels the wings only (levelBank), so a climb or descent goes on;
* End levels the nose only (levelNose), so a turn goes on.
* Changes (Dec 2026, forum request): Enter or Q skips your explosion and the message after it; Alt+S and Alt+L save and load the story.
* Changes (Dec 2026, balancing): the Equals key says where the nearest ally is (Status.nearestAlly).
* Changes (Dec 2026, balancing): a strike mission's choppers and fighters have a pilot rank (pilotRank, PilotSkill): how fast
* they react, how often they fire and split-S, and whether they break away from a player's lock (breaksAway).
* Changes (Dec 2026): the cruise missile's solid tone, and firing it, need the tagged target to be the locked one; the lock tone stops
* while the tower calls the player in to land.
* Changes (Jan 2027): a setting says when the locked target climbs, dives or levels off (announceTargetVertical, TargetClimbCallout).
* Changes (Dec 29 2026, forum request): allied fighters in strike missions: their orders come first (AircraftAlly.cs), and S opens the squad menu.
* Changes (Dec 30 2026, forum request): allied fighters wait on the ground and land (AircraftAllyLanding.cs), and carry only their jet's weapons; D opens the dispatch menu.
* Changes (Dec 30 2026, co-op allies): allies in co-op strikes: enemy and allied aircraft one pilot's game flies for everyone; see AircraftShared.cs.
* Changes (Jan 2 2027, player request): the heavy bomber.
*/
using BPCSharedComponent.ExtendedAudio;
using BPCSharedComponent.Input;
using BPCSharedComponent.VectorCalculation;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;

namespace TDV
{
	/// <summary>
	/// Represents the different positions of the throttle.
	/// </summary>
	public enum OpenPositions
	{
		closed,
		oneQuarter,
		oneHalf,
		threeQuarters,
		full
	}
	public enum Notifications
	{
		strafe,
		missileLaunch,
		goingUp,
		goingDown
	}

	/// <summary>
	/// Represents a generic Aircraft implementation. The IComparable interface is used to rank the aircraft in a race,
	/// and MissionObjectBase inherits projector so this class has movement capabilities.
	/// </summary>
	public partial class Aircraft : MissionObjectBase, IComparable
	{
		private enum TrainingStages : byte
		{
			turnedOnAfterburners,
			turnedOffAfterburners,
			hudSpeed,
			takeoff,
			levelOut,
			throttleUp,
			stopAccelerating,
			putInGear,
			increaseAOA,
			aboveHardDeck,
			levelOutAboveHardDeck,
			throttleTo0,
			throttleBackUp,
			checkSpeed,
			backOffAfterburners,
			courseTo30,
			bankRightTo30,
			checkTurnRate,
			brake,
			checkTurnRate2,
			levelOut2,
			barrelRoll,
			comeOutOfBarrelRoll,
			splitS,
			loop, //only done by joystick users
			hudCourse,
			lockOnFighter1,
			autoElevateToFighter1,
			matchFighter1Altitude,
			solidToneOnFighter1,
			killFighter1,
			lockOnFighter2,
			distanceBetweenFighter2,
			splitS2,
			killFighter2,
			killFighter3,
			descendTo5000,
			levelOut3,
			threeMilesAway,
			slowToStallWarning,
			descendTo1000,
			takeOutGear,
			land,
			goodLanding,
			badLanding
		}
		private enum RollState
		{
			none,
			barrelRoll,
			aileronRoll,
			loop
		}
		private enum FacingState
		{
			upright,
			inverted
		}
		/// <summary>
		/// Actions that can be done by an aircraft.
		/// </summary>
		public enum Action : byte
		{
			throttleUp = 1,
			throttleDown,
			ascend,
			descend,
			level,
			turnLeft,
			turnRight,
			bankLeft,
			bankRight,
			leftBarrelRoll,
			rightBarrelRoll,
			splitS,
			brake,
			retractLandingGear,
			registerLock,
			fireWeapon,
			switchWeapon,
			autoelevation,
			sectorNav,
			activateAfterburners,
			requestRefuel,
			weaponsRadar,
			togglePointOfView,
			pauseGame,
			stopSAPI,
			increaseMusicVolume,
			decreaseMusicVolume,
			optionsMenu,
			whoIs,
			chat,
			prevMessage,
			nextMessage,
			copyMessage,
			exitGame,
			switchToWeapon1,
			switchToWeapon2,
			switchToWeapon3,
			switchToWeapon4,
			switchToWeapon5,
			admin,
			addBot,
			removeBot,
			endStrafe,
			cloak,
			deCloak,
			// Added in 2026. New actions go at the end so saved key maps keep their meaning.
			increaseSoundVolume,
			decreaseSoundVolume,
			increaseVoiceVolume,
			decreaseVoiceVolume,
			keyHelp,
			repeatAnnouncement,
			replyPrivateMessage,
			// Readouts for game controller buttons (Dec 2026). Once a readout button is set, these buttons are pressed
			// while holding it, so the stick's buttons keep their usual jobs the rest of the time.
			readoutButton,
			readSpeed,
			readAltitude,
			readHeading,
			readFuel,
			readTarget,
			readDamage,
			readAmmunition,
			readSector,
			readClimbRate,
			readNoseAngle,
			readBankAngle,
			readTurnRate,
			readDistance,
			readObjective,
			readEngine,
			readPlace,
			readLap,
			// Online: say the ping to the server (Dec 2026).
			speakPing,
			// Lock list filters and stepping (Dec 2026, forum request).
			nextTarget,
			previousTarget,
			nextSideFilter,
			previousSideFilter,
			nextKindFilter,
			previousKindFilter,
			// Level the wings and leave the nose alone, and the other way round (Dec 2026, forum request).
			levelBank,
			levelNose,
			// Save and load the story (Dec 2026, forum request).
			saveGame,
			loadGame,
			// Orders for the allied fighters of a strike mission (Dec 2026, forum request).
			squadMenu,
			// The same orders for one ally or a few (Dec 2026, forum request).
			dispatchMenu
		}


		public enum PointOfView : byte
		{
			interior,
			exterior
		}

		private enum Status
		{
			none,
			missionObjective,
			target,
			course,
			speedometer,
			altimeter,
			angleOfAttack,
			rank,
			ammunition,
			lap,
			integrity,
			targetIntegrity,
			engineIntegrity,
			fuel,
			refuelerCount,
			distance,
			sector,
			altitudeRate,
			bankAngle,
			turnRate,
			turnRadius,
			facing,
			nearestAlly,
			loadPercentage
		}

		//sounds
		private ExtendedAudioBuffer throttleClickSound;
		private ExtendedAudioBuffer courseClickSound;
		private ExtendedAudioBuffer selfDestAlarm;
		private ExtendedAudioBuffer ltsHit;
		private ExtendedAudioBuffer catapultSound;
		private ExtendedAudioBuffer lowFuelAlarm;
		private ExtendedAudioBuffer windSound;
		private ExtendedAudioBuffer aileronRollSound, barrelRollSound;
		private ExtendedAudioBuffer brakeSound; // the same wind as a hard bank, in both ears
		private ExtendedAudioBuffer radarSound;
		private ExtendedAudioBuffer lockBrokenSound;
		private ExtendedAudioBuffer enginesLaunch;
		private ExtendedAudioBuffer enginesLand;
		private ExtendedAudioBuffer lockAlertSound;
		private ExtendedAudioBuffer afStart;
		private ExtendedAudioBuffer afFlame;
		private ExtendedAudioBuffer afEnd;
		private ExtendedAudioBuffer fallAlarm;
		private readonly object lockAlertGuard = new object();
		private OggBuffer ATCMessage;
		private ExtendedAudioBuffer RIOMessage;
		private ExtendedAudioBuffer pilotMessage;
		private ExtendedAudioBuffer lowSpeedAlarm;
		protected ExtendedAudioBuffer engine;
		private ExtendedAudioBuffer jetRumble;
		private ExtendedAudioBuffer altitudeWarningAlarm;
		private ExtendedAudioBuffer landingGear;
		private ExtendedAudioBuffer landingGearOut;
		private ExtendedAudioBuffer turnSignal;
		private ExtendedAudioBuffer destroyed;
		private ExtendedAudioBuffer targetSolutionSound;
		private ExtendedAudioBuffer targetSolutionSound3;

		// The volume at which fade-in will no longer occur.
		private const float engineFadeInThreshold = 0.6f;
		// The amount by which to increase the volume of the jet rumble sound.
		// Since the jet sound starts at engineFadeInThreshold, we should only account for the upper part of the interval.
		private const float rumbleVolumeIncrement = (1f - engineFadeInThreshold) / 1500f;
		private const float windThreshold = 0.2f; // Wind will never drop below this value
		private const float windVolumeIncrement = (1f - windThreshold) / 1500f;
		private const float windFreqIncrement = 0.0005f;
		// Since the front of the aircraft is considered to be from -80 to 80, we'll have the target solution lower in pitch by semitones according to this range.
		private const float targetSolutionFreqCoefficient = -5 / 80f;
		// Above this height with the gear down, the RIO reminds the player to raise it.
		private const float gearWarningAltitude = 2000f;
		protected const float minAltitude = 10000f; // Expressed in feet.
		protected const float maxAltitude = 90000f; // Expressed in feet.
		private float sectorX, sectorY; // middle of the sector being navigated to, or -1
		private int lastDirection;
		private OpenPositions openPosition, lastOpenPosition;
		private float origThrottleClickFreq;
		private int rollTime; //Time before roll can be executed
		private int gunFireCount, gunWaitTime;
		private int maxGunFireCount, maxGunWaitTime;
		private int fireTimeStamp;
		private int cruiseFire;
		private const int barrelRate = 10; //degrees per second
		private String prevSector;
		private String lockTag; //used to specify the tag that this object
								//should lock on to if we've received
								//a lock command from the server.
		/// <summary>Another player's shots to fire this tick ("weapon,projectile id"), in order; see FireReplay.</summary>
		private readonly Queue<String> receivedShots = new Queue<String>();
		private readonly FireReplay shotPace = new FireReplay();
		/// <summary>True when shots have come in from the server since the pace was last set.</summary>
		private bool shotsArrived;
		private string fireTag; //Used to specify ID information about a fire command,
								//sent from the server.
		private int throttlePosition;
		private int m_maxThrottlePosition;
		private int m_minThrottlePosition;
		private const int throttleSpan = 200;
		private List<Action> actionsArray;
		private volatile bool readingInput;
		private List<Action> acHistory;
		private String[] trainingNames = null;
		private bool completedTrainingStage, kf, incorrectCommand;
		private bool playAlarms = true;
		private bool saidInstructions;
		private bool trainer1, trainer2, trainer3 = false;
		private TrainingStages currentStage;
		private Status lastStatusCommand;
		private bool inSplitS;
		private bool inBarrelRoll;
		private bool rollInterruptedPitch; // the nose was up or down when the barrel roll began
		private volatile bool barrelRollEnded; // set by the input thread; the jet says it's level on its next move
		private RollState rollState;
		private FacingState facingState;
		private bool hasNotifiedRecharge;
		private int rechargeNotifyTime;
		private bool isBraking;
		private byte brakeTick;
		private bool brakeHeld; // the pilot is holding the speed brake this tick
		private bool RIOHealthWarned;
		private bool RIOEngineWarned;
		private bool sayRelative;
		//two vars below used to stop messages from replaying
		//once aircraft unmutes and alarms start playing
		// These and readingInput and iteratingActions are how the input thread and the game thread take turns.
		// Volatile, so a thread waiting on one always sees what the other thread wrote.
		private volatile bool actionsThreadRunning;
		private volatile bool stopInput;
		private volatile bool inputPause;
		private Thread inputThread;
		private bool playedSonicBoom;
		private bool enginesOff;
		private bool callingRefueler;
		private bool announcedRefueler;
		private bool landingOnCarrier;
		private bool played0; //since missions are played in new thread,
		private bool played1; //these vars block this projector from calling playXMissionObjectiveX twice.
		private bool played2;
		private bool played3;
		private bool played6;
		private bool firstLaunch;
		private volatile bool iteratingActions;
		protected bool firstMove;
		private bool afterburnersActive;
		//Time for which this craft has been racing. At the beginning of the race, it holds the tickCount
		private long missionCounter;
		private int missileWarnTime;
		private bool hasMissileWarned;
		private long m_totalTime;
		private int m_speakVDTime;
		private PointOfView m_POV;
		//total time elapsed before self destruct will initiate.
		private long m_selfDestructTime;
		//when the race first starts. When the craft is done racing this value will be minused from the time stamp when the craft finishes racing
		private float origEngineFreq;
		private Weapons m_weapon;
		private bool isFalling;
		private float fallRate = 0.0f; //vertical speed while falling in a stall, in feet per second (negative is down)
		private float afterburnerSeconds; // realistic flight: how long the afterburners have been lit
		private float pitchUpBudget, pitchDownBudget; // realistic flight: degrees the nose may move now
		private float lastRealisticZ = float.NaN; // realistic flight: altitude on the last tick, for computer jets
		private int speedBrakeTicks; // realistic flight: ticks left with the speed brake open
		private bool m_isLeveling;

		/// <summary>
		/// The range of the degree value the aircraft needs to be in to clear a turn.
		/// </summary>
		private const byte minClearDeg = 5;
		private bool m_isLandingGearRetracted;
		private int gearWarningTime, maxGearWarningTime;
		private bool m_isOnRunway;
		private byte m_lap;
		private bool m_isTurning;
		private float m_currentDistance;
		private bool m_isElevating;
		private float elevationAltitude;
		private bool checkForAltitude;

		//The speed at which the nose angle will change viz. value of 5 represents 5 degrees every tick
		private int m_liftSpeed = 1;


		//-----
		//Variables for Straightaway and Track information
		private Track m_currentTrack;
		private Straightaway m_currentStraightaway;

		/// <summary>
		///  Denotes whether auto elevating.
		/// </summary>
		private bool isElevating
		{
			get { return (m_isElevating); }
			set { m_isElevating = value; }
		}

		private int maxThrottlePosition
		{
			get { return (m_maxThrottlePosition); }
			set { m_maxThrottlePosition = value; }
		}

		private int minThrottlePosition
		{
			get { return (m_minThrottlePosition); }
			set { m_minThrottlePosition = value; }
		}

		private int speakVDTime
		{
			get { return m_speakVDTime; }
			set { m_speakVDTime = value; }
		}

		private PointOfView pov
		{
			get { return (m_POV); }
			set { m_POV = value; }
		}

		private long selfDestructTime
		{
			get { return (m_selfDestructTime); }
			set { m_selfDestructTime = value; }
		}

		public long totalTime
		{
			get { return (m_totalTime); }
			set { m_totalTime = value; }
		}

		private bool isLeveling
		{
			get { return (m_isLeveling); }
			set { m_isLeveling = value; }
		}
		public override Weapons weapon
		{
			get { return (m_weapon); }
			set
			{
				m_weapon = value;
			}
		}

		private bool isLandingGearRetracted
		{
			get { return (m_isLandingGearRetracted); }
			set { m_isLandingGearRetracted = value; }
		}

		// If aircraft is on a runway, returns true; otherwise, false
		public bool isOnRunway
		{
			get { return (m_isOnRunway); }
			set { m_isOnRunway = value; }
		}

		private bool isInTurn
		{
			get { return (m_isTurning); }
			set { m_isTurning = value; }
		}

		//Distance traveled on current Straightaway.
		private float currentDistance
		{
			get { return (m_currentDistance); }
			set { m_currentDistance = value; }
		}
		private Track currentTrack
		{
			get { return (m_currentTrack); }
			set { m_currentTrack = value; }
		}
		/// <summary>In an online race: this jet has flown every lap, and waits for the server's result.</summary>
		public bool raceComplete { get; set; }

		private Straightaway currentStraightaway
		{
			get { return (m_currentStraightaway); }
			set { m_currentStraightaway = value; }
		}

		private byte lap
		{
			get { return (m_lap); }
			set { m_lap = value; }
		}

		public override byte accelerationSpeed
		{
			get
			{
				if (afterburnersActive)
					return ((byte)(base.accelerationSpeed * 6));

				if (isOnRunway)
					return (100);
				else
					return (base.accelerationSpeed);
			}
			set { base.accelerationSpeed = value; }
		}

		public override byte decelerationSpeed
		{
			get
			{
				if (isOnRunway)
					return (100);
				return (base.decelerationSpeed);
			}
			set { base.decelerationSpeed = value; }
		}

		/// <summary>
		/// maximum achievable rpm for aircraft
		/// </summary>
		public override float maxSpeed
		{
			get
			{
				if (isOnRunway)
					return 200f;
				else if (m_jet.isOriginal)
					return ((!isLandingGearRetracted) ? (isRealisticFlight ? GearSpeedLimit : 530f) : base.maxSpeed) - getMaxSpeedPercentage();
				else // another jet type: its own top speed, and never faster than that with the gear down either
					return ((!isLandingGearRetracted) ? Math.Min(isRealisticFlight ? GearSpeedLimit : 530f, m_jet.TopSpeed) : m_jet.TopSpeed) - getMaxSpeedPercentage();
			}
			set { base.maxSpeed = value; }
		}


		protected int liftSpeed
		{
			get { return (m_liftSpeed); }
			set { m_liftSpeed = value; }
		}


		//--------
		/// <summary>
		/// Creates a new aircraft.
		/// </summary>
		/// <param name="direction">The initial course</param>
		/// <param name="maxSpeed">The speed this Aircraft can reach</param>
		/// <param name="name">The name of the craft. Fighter 1 to fighter 6 should be f1 through f1; racers should be r1 to r6. Other names are also defined.</param>
		/// <param name="isAI">True if controlled by AI, false otherwise.</param>
		/// <param name="currentTrack">If Racing Mode, should define the racing track. Otherwise null</param>
		/// <param name="respawning">True for the new jet of a pilot coming back into a co-op strike: no start-up scene or waiting for clearance.</param>
		public Aircraft(Int16 direction, Int16 maxSpeed, string name, bool isAI, Track currentTrack, bool respawning = false)
			: base(direction, maxSpeed, name, isAI, null) //initialize the underlying projector. 
		{ //This will also give this object its ID
			if (!isAI && Options.mode == Options.Modes.training)
			{
				playAlarms = false;
				trainingNames = new String[] {"toa1-", "toa2-", "hs", "to", "lo1-", "tu", "sa", "pig", "iaoa", "ahd",
					"loahd", "tt0", "tbu", "cs", "boa",
					"ct30", "brt30", "ctr1-", "b",
					"ctr2-", "lo2-", "br", "coobr", "ss1", "l1",
					"hc", "lof1-", "aetf1-", "mf1a",
					"stof1-", "kf1", "stof2-", "dbf2",
					"ss2", "kf2", "kf3", "dt5000", "lo3-",
					"", "stsw", "dt1000", "tog", "land",
					"gland", "bland"};
			}
			lastStatusCommand = Status.none;
			facingState = FacingState.upright;
			//let maxthrottleposition be rpm at which 800 mph is achieved
			maxThrottlePosition = (int)(800.0 / Degrees.getCircumference(engineRadius));
			maxThrottlePosition /= throttleSpan;
			//next, let min throttle position be rpm/throttleSpan at which 30 mph is achieved
			//this way, jet will idle at this rpm and can slowly crawl forward if the player doesn't
			//press the brakes
			minThrottlePosition = (int)(30.0 / Degrees.getCircumference(engineRadius));
			minThrottlePosition /= throttleSpan;
			if (Options.autoPlay && name.Equals("o"))
				autoPlayTarget = true;
			if (!isAI)
			{
				setEngineDamagePoints(3000);
				if (DXInput.isJSEnabled())
				{
					DXInput.setJSSliderRange(minThrottlePosition, maxThrottlePosition);
					DXInput.setJSZRange(minThrottlePosition, maxThrottlePosition);
				}
			}

			throttleDown();
			firstMove = true;
			liftSpeed = 200;
			isObject = false;
			actionsArray = new List<Action>();
			isOnRunway = true;
			firstLaunch = true;
			setDamagePoints(
				(isMissionFighter()) ? 2500 : 2000);
			if (Common.ACBMode)
			{
				if (autoPlayTarget)
					setDamagePoints(15000);
				else
					setDamagePoints(Common.getRandom(3000, 5000));
			}
			setSpan(10f, 0.5f);
			accelerationSpeed = 30;
			decelerationSpeed = 20;
			setWeight(71250, 27000, 37000);
			// The player's chosen jet (computer jets, and every jet in training, fly the original jet).
			if (!isAI && Options.mode != Options.Modes.training && !Common.ACBMode)
				applyJet(Jets.forPlayer());
			sectorX = -1;
			sectorY = -1;
			prevSector = "";
			missionCounter = -1;
			this.currentTrack = currentTrack;
			this.currentStraightaway = this.currentTrack.getStraightaway(0);
			lap = 1;
			createWeaponInstance();
			if (isAI)
			{
				x = Interaction.getAndUpdateX();
				// Online, other pilots wait on the runway spread out to both sides of us rather than all to the right.
				if (Options.isPlayingOnline)
					x = waitingSlotX(x);
				waitingX = x;
				setStrafeTime(10, 10);
			}
			loadSounds();
			engine.setFrequency(freqInterval());
			if (!isAI && !Options.loadedFromMainMenu && !respawning)
			{
				Common.playUntilKeyPress(DSound.SoundPath + "/su.ogg");
			}
			if (!isMissionFighter() && !isInherited() && !Options.initializingLoad) //don't start chopper motor
				playSound(engine, false, true);
			if (!isAI)
			{
				if (Options.mode == Options.Modes.training)
					acHistory = new List<Action>();
				if (!Options.loadedFromMainMenu && Options.mode != Options.Modes.training)
				{
					if (!Options.isPlayingOnline)
					{
						Common.playUntilKeyPress(DSound.SoundPath + "/cc"
							+ ((Mission.isMission) ? Common.getRandom(3, 4) : Common.getRandom(1, 2)) + ".ogg", 1);
					} //if !online
					else if (Options.mode != Options.Modes.freeForAll && !Client.gameHost && !respawning)
						DSound.playAndWait(DSound.SoundPath + "/cc5.wav");
				} //if not initializing load
				inputThread = new Thread(processInput);
				startInput();
			} //if !AI
			totalTime = Environment.TickCount;
			if (Mission.isMission && Options.isDemo)
				totalTime = 0;

			if (isMissionFighter())
			{
				startAtHeight(15000f);
				if (!isAllied) // allies carry what their jet does, and can rearm on the carrier
					weapon.setInfiniteAmmunition();
			} //if missionFighter
		}

		public Aircraft(String name)
			: this(0, 1500, name, true, new Track(Options.currentTrack)) { }
		public Aircraft(bool isAI)
			: this(0, 1500, (!isAI) ? "o" : "f1", isAI, new Track(Options.currentTrack)) { }

		/// <summary>
		/// Instantiates an Aircraft for training mode.
		/// </summary>
		/// <param name="t1">If this is a stage 1 craft</param>
		/// <param name="t2">If this is a stage 2 craft</param>
		/// <param name="t3">If this is a stage 3 craft</param>
		public Aircraft(Int16 direction, Int16 maxSpeed, string name, bool t1, bool t2, bool t3)
			: this(direction, maxSpeed, name, true, new Track(Options.currentTrack))
		{
			trainer1 = t1;
			trainer2 = t2;
			trainer3 = t3;
			if (t1)
			{
				if (Mission.player.z + 10000.0 >= 50000.0)
					startAtHeight(Mission.player.z - 10000f);
				else
					startAtHeight(Mission.player.z + 10000f);
				liftSpeed = 0; //don't let them follow player.
			}
			if (t2)
			{
				// The second practice jet holds still while you turn round and shoot it, and the lesson keeps it
				// at your height. It used to take off and follow your height only while you were above the hard
				// deck, so after a split-S that dropped you below 10,000 feet it stayed high, out of firing range,
				// and the lock-on beeps never came.
				startAtHeight(Mission.player.z);
				liftSpeed = 0;
			}
			if (t3)
				startAtHeight(Mission.player.z);
			setDamagePoints(500);
		}

		/// <summary>
		///  This method is a callback to Weapons.strike. It will be called whenever this object's weapon hits another object.
		/// </summary>
		/// <param name="isLCS">If true, the weapon that hit was an LTS</param>
		private void strike(bool isLCS)
		{
			if (!isLCS)
				playRIO(soundPath + "he5" + Common.getRandom(1, 4) + ".wav", false);
			else
				playRIO(soundPath + "he6" + Common.getRandom(1, 2)
					+ ".wav", false);
		}

		//event method for Weapons.destroy event
		private void destroy(Projector target)
		{
			if (Options.mode == Options.Modes.training && (currentStage == TrainingStages.killFighter1 || currentStage == TrainingStages.killFighter2 || currentStage == TrainingStages.killFighter3))
				kf = true;
			if (Options.mode != Options.Modes.mission || Options.mode == Options.Modes.training)
				return;
			if (target is MidAirRefueler || target is AircraftCarrier)
			{
				// We need to set the self-destruct time here since this is a cross thread operation.
				// Once we set the selfdest time, the aircraft loop will pick up that this object is ready to be self-destructed and the pilot will go rogue.
				// The previous implementation was to call selfDestruct() directly but this was resulting in a race condition since the player's damage was dropping to 0, so all objects were terminating. This meant that sometimes the self destruct message would not play.
				selfDestructTime = 2 * 60 * 1000;
			}
			else
				playRIO(soundPath + "he7"
				+ Common.getRandom(1, 5)
					+ ".wav", false);
		}

		public override void move()
		{
			System.Diagnostics.Trace.WriteLine("Before hit check for " + name);
			if (!hit())
				performDeaths(); //Hit may become true here
			if (hit() && !isRequestedTerminated)
			{
				die(cause); //isRequestedTerminated is set here
				return;
			}
			System.Diagnostics.Trace.WriteLine("Before readyToTerminate check for " + name);
			if (readyToTerminate())
			{
				freeResources();
				if (!isAI)
					terminateInput();
				isProjectorStopped = true;
				return;
			}
			if (isRequestedTerminated)
				return;
			updateEngineSound();
			System.Diagnostics.Trace.WriteLine("Before first move check for " + name);
			if (firstMove && !allyOnGround)
			{ // an ally waiting on the ground has its engines off
				if (Options.mode == Options.Modes.mission)
				{
					System.Diagnostics.Trace.WriteLine("First move, and mission for " + name);
					playSound(engine, true, true);
					firstMove = false;
				}
				else
				{
					System.Diagnostics.Trace.WriteLine("First move, and !mission for " + name);
					playSound(engine, true, true);
					firstMove = false;
				}
			} //if firstmove
			System.Diagnostics.Trace.WriteLine("Passed first move check, now checking spectator, with requestingSpectator set to " + requestingSpectator + " for " + name);
			if (requestingSpectator)
				enterSpectatorMode();
			else if (requestingCancelSpectator)
				exitSpectatorMode();

			System.Diagnostics.Trace.WriteLine("Before interact in " + name);
			interact();
			System.Diagnostics.Trace.WriteLine("After interact in " + name);

			if (waitingForHost())
				return; //This way, only clean up code gets called, in case we pressed escape.
			if (holdOnDeck())
				return; // online, waiting on the carrier's deck to be rearmed and launched
			if (holdAllyOnGround())
				return; // an ally on the runway or the carrier, until it is told to take off
			if (!enginesOff)
			{
				fadeEngines();
				playSound(engine, false, true);
				if (DSound.isPlaying(enginesLaunch))
					playSound(enginesLaunch, false, false);
				if (!isInherited())
				{
					if (DSound.isPlaying(jetRumble))
						playSound(jetRumble, false, true);
					if (!isOnRunway && !DSound.isPlaying(jetRumble)) //if it was stopped restart it
						playSound(jetRumble, true, true);
				} //if !chopper
			} //if !enginesOff

			//Update Aircraft position
			if (!isInTurn)
			{
				if (!isOnRunway)
					currentDistance += Common.convertToTickDistance(speed);
				updateTotalDistance();
			}
			if (!(trainer1 || trainer2 || !isAI && (currentStage == TrainingStages.killFighter1 || currentStage == TrainingStages.solidToneOnFighter1 || currentStage == TrainingStages.killFighter2)))
				base.move();
			if (z < 0.0)
				z = 0f; //stop from going to negative altitude
			if (followsCockpit && z < 1f && !isOnRunway && cockpit.altitude > 0f)
				z = 1f; // our guess between two readings mustn't crash a watched jet in a dive; its pilot's game decides that
			if (!isFalling && isStallCondition())
				isFalling = true;

			if (Options.isRacing && !requestedLand && !raceComplete)
			{
				if ((currentDistance >= currentStraightaway.length)
					&& (!isInTurn))
					isInTurn = true;
			}
			engine.setFrequency(freqInterval());

			throttle();
			if (!isStallCondition() && !followsCockpit)
			{ // a watched pilot's bank and roll come from their cockpit
				if (!isBankStallConditions())
					bank();
				roll();
			}
			afterBurners();
			useFuel();
			if (inSplitS)
				splitS();

			//code below used to implement delay from speed brake recovery
			if (isBraking)
			{
				brakeTick++;
				if (brakeTick == 3)
					isBraking = false;
			}
			if (!weapon.lockIndex.Equals("-"))
				notifyLock();
			levelStep();
			if (isFalling)
			{
				if (!isStallCondition())
				{ //if pulled out of stall
					isFalling = false;
					// Only the player's own plane loads the stall alarm; other planes can stall too.
					stopSound(fallAlarm);
					fallRate = 0.0f;
				}
				else //still stalling
					fall();
			}
			updateOpenPosition();
			if (!isAI || autoPlayTarget)
			{
				updateListener();
				playThrottleClick();
				playCourseClick();
				if (playAlarms)
				{
					soundLowFuelAlarm();
					soundLowSpeedAlarm();
					altitudeWarning();
				}
				playPilotsWarnings();
				targetSolution();
				sayLevelAfterRoll();
				autoelevate();
				playWindSound();
				changeRumbleVolume();
				startSelfDestruct();
				missileWarn();
				playRollSound();
				playBrakeSound();
				if (Mission.isJuliusFight)
					rechargeNotification();
				speakVDistanceToTarget();
				speakNoseAngle();
				announceTargetVertical();
				updateTurnSignal();
				announceNewSector();
				if (!isReceiver())
					repairEngine();
				warnLandingGear();
				if (Options.mode == Options.Modes.training)
					doTraining();
				if (Options.mode == Options.Modes.training && !isAI)
					acHistory.Clear();

				if (!isAI && Options.isStrikeMission)
				{
					StrikeMission.tick(this);
					strikeServiceTick();
				}
				if (Options.mode == Options.Modes.mission)
				{
					startFighterSwarm();
					if (Mission.missionNumber > Mission.Stage.chopperFight
						&& !Mission.isJuliusFight)
						Mission.attackCounter += Common.intervalMS;
					randomAttack();
					landOnCarrier();
					if (callingRefueler)
					{
						announceRefueler();
						refuelCommands();
					} //if calling ref

					if ((!played0)
						&& (Mission.missionNumber == Mission.Stage.takingOff)
						&& (z >= minAltitude))
						playMissionObjective0();

					if ((!played1)
						&& (Mission.missionNumber == Mission.Stage.aboveIsland)
						&& (x >= 110.0)
					&& (y >= 110.0)
					&& (x <= 310.0)
					&& (y <= 310.0))
						playMissionObjective1();
					if (!played2
						&& Mission.missionNumber == Mission.Stage.missileHit
						&& x >= 100.0
					&& y >= 100.0
					&& x < 310.0
					&& y < 310.0)
						playMissionObjective2();
					if (!played3 && Mission.missionNumber == Mission.Stage.discovery)
						playMissionObjective3();
					if (!played6)
						tickMissionCounter();
				} //if mission mode
				if (firstLaunch && z > minAltitude)
					firstLaunch = false;
			} //if not AI
			else
			{ //if AI
			  // Another player's afterburner is theirs to put out (followPilotsAfterburner).
				if (afterburnersActive && !isReceiver() && !conditionForAfterburners())
					deactivateAfterburners();
				tickGunWaitTimer();
			}

			if (isMissionFighter())
			{
				if (cruiseFire != -1) //if -1,
					cruiseFire += Common.intervalMS; //we've already fired.
				if (!isBomber) // StrikeMission fires theirs
					fireCruiseMissile();
			} //if mission fighter
		}

		private void interact()
		{
			lastOpenPosition = openPosition;
			lastDirection = direction;
			if (!isAI)
			{
				DXInput.updateJSState();
				if (!Options.isPaused)
					executeStatusCommand();
				/*
				if (DXInput.isFirstPress(Key.D))
				{
					Mission.missionNumber = Mission.Stage.gameEnd;
					Thread t = new Thread(Interaction.endGame);
					t.Start();
					Common.fadeMusic();
					return;
				}
				*/

				/*
				if (DXInput.isFirstPress(Key.D)) {
					Mission.missionNumber = Mission.Stage.powerPlant;
					Mission.setUpPowerPlant();
					x = 308;
					y = 180;
				}
				 */

				/*
				if (DXInput.isFirstPress(Key.D)) {
					Mission.missionNumber = Mission.Stage.juliusBattle;
					Mission.isDestroyingRadar = true;
					Mission.setUpRadarStations();
					played6 = true;
					x = 210;
					y = 200;
				}
				*/
				/*
				if (DXInput.isFirstPress(Key.D)) {
					Mission.missionNumber = Mission.Stage.discovery;
				}
				*/


				/*
				if (DXInput.isFirstPress(Key.D)) {
					byte[] blah = null; ;
					using (BinaryWriter bw = new BinaryWriter(new MemoryStream())) {
						bw.Write((sbyte)1);
						SapiSpeech.speak("" + bw.BaseStream.Position, SapiSpeech.SpeakFlag.interruptable);
						SapiSpeech.speak("Length: " + bw.BaseStream.Length, SapiSpeech.SpeakFlag.interruptable);
						bw.Write("Hi there!");
						SapiSpeech.speak("Length: " + bw.BaseStream.Length, SapiSpeech.SpeakFlag.interruptable);
						blah = ((MemoryStream)bw.BaseStream).ToArray();
						foreach (byte bb in blah)
							SapiSpeech.speak("" + bb, SapiSpeech.SpeakFlag.interruptable);
					}
				} //key.d
				*/
				/*
				if (DXInput.isFirstPress(Key.D)) {
					Mission.missionNumber = Mission.Stage.discovery;
					Interaction.advanceToNextMission(this);
					return;
				}
				*/
				/*
				if (DXInput.isFirstPress(Key.D)) {
					List<Projector> a = Interaction.getAliveObjects();
					if (a == null)
						return;
					int mynum = Common.getRandom(0, a.Count - 1);
					if (!a[mynum].name.Equals(name))
						a[mynum].hit(a[mynum].damage, Interaction.Cause.destroyedByWeapon);
				}
				*/
			}

			System.Diagnostics.Trace.WriteLine("Before online check for " + name);
			if (Options.isPlayingOnline)
				receiveData();
			if (isReceiver())
				followPilotsCockpit();
			System.Diagnostics.Trace.WriteLine("Got all buffered online data for " + name);
			//If not AI, actions will be handled by processInput. This method will run on separate thread.
			if (isAI)
			{
				//if this is an AI craft meant to be controlled by a player across the internet, dont' use local getActions.
				if (Options.isPlayingOnline && !isBot() && !flownHere())
				{
					if (lockTag != null)
						actionsArray.Add(Action.registerLock);
					//Firetag contains types of weapons to fire.
					// Shots arrive in batches; fire enough of them each tick that a batch plays out in about the time the
					// shooting took (FireReplay), rather than one a tick, which drew the gun sound out far too long.
					receivedShots.Clear(); // any left from a tick that stopped early are out of date
					if (fireTag != null)
					{
						int now = shotPace.shotsThisTick(fireTag.Split(new char[] { '.' }, StringSplitOptions.RemoveEmptyEntries).Length, shotsArrived);
						shotsArrived = false;
						for (int shot = 0; shot < now && fireTag != null; shot++)
						{
							receivedShots.Enqueue(getNextParameterToken(ref fireTag));
							actionsArray.Add(Action.fireWeapon);
						}
					} //if fireTag != NULL
				}
				else
				{ //if not playing online, or is bot
					getActions();
					if (isAllied)
						keepAllyClearOfGround();
				}
				iterateActions();
			}
			else
			{ //if not AI
				iterateActions(); // clears the actions it played before the input thread may add new ones
			} //if !AI
		}

		private void getActions()
		{
			resetActions();
			//Exiting is handled by the spectator loop itself,
			//but spectated objects are autotargeted so we get stareo sounds.
			if (autoPlayTarget && Options.entryMode != 1 && DXInput.isFirstPress(Key.Escape))
			{
				exitGame();
				if (cause == Interaction.Cause.quitGame)
					return;
			} //if autoplay and pressed escape
			if (Options.isPracticeRange && !autoPlayTarget)
			{
				getPracticeTargetActions();
				return;
			}
			if (this is Chopper chopper && chopper.isRealistic)
			{ // ChopperCombat.cs
				if (maxThrottlePosition - throttlePosition > 1)
					actionsArray.Add(Action.throttleUp); // for the engine's sound; the speed is wantedSpeed
				if (chopper.flyAndAim())
					actionsArray.Add(Action.fireWeapon);
				return;
			}
			if (isAllied)
			{ // an allied fighter in a strike mission (AircraftAlly.cs)
				if (followSquadOrders())
					return;
			}
			else if (followStrikeOrder()) // a strike mission's patrol or fleeing aircraft (2026)
				return;
			if (usesRealisticPilot())
			{
				getRealisticActions();
				return;
			}
			PilotSkill pilot = this.pilot;
			bool breaking = breaksAway(pilot);
			if (breaking)
				bankAngle = evadeBank;
			if (maxThrottlePosition - throttlePosition > 1)
				actionsArray.Add(Action.throttleUp);
			if (conditionForAfterburners())
				actionsArray.Add(Action.activateAfterburners);
			if (isInTurn && !inSplitS)
			{
				if (Degrees.getShortestRotation(direction, currentStraightaway.direction)
					== Degrees.Rotation.clockwise)
					actionsArray.Add(Action.turnRight);
				else if (Degrees.getShortestRotation(direction, currentStraightaway.direction)
== Degrees.Rotation.counterClockwise)
					actionsArray.Add(Action.turnLeft);
			} //if in turn

			if (!inSplitS)
			{
				if (!isOnRunway)
				{
					if (!breaking && !Options.isRacing && weapon.isValidLock())
					{
						int d = targetDegrees();
						Degrees.Rotation r = Degrees.getShortestRotation(direction, d);
						RelativePosition w = getPosition(weapon.getLockedTarget());

						// In a strike mission the enemy chases at any height and turns round when the player is behind it;
						// the original rules (no fighting below the 10,000 ft hard deck, no turning toward a target behind)
						// left its choppers flying straight away from the player (forum report).
						bool strikeChase = chasesAnywhere();
						if (z > minAltitude || strikeChase)
						{
							if (!w.isBehind || strikeChase)
							{
								if (Degrees.getDifference(direction, d) > 45
									&& Common.getRandom(100) <= reactionChance)
								{
									if (speed >= 600.0)
										actionsArray.Add(Action.brake); //tighter turn
									if (Degrees.getShortestRotation(direction, d) == Degrees.Rotation.counterClockwise)
										bankAngle = -pilot.turnBank;
									else if (Degrees.getShortestRotation(direction, d) == Degrees.Rotation.clockwise)
										bankAngle = pilot.turnBank;
								} //if bank condition
								else if (Degrees.getDifference(direction, d) < 45
													&& Common.getRandom(1, 100) <= reactionChance)
								{
									if (r == Degrees.Rotation.clockwise)
										actionsArray.Add(Action.turnRight);
									else if (r == Degrees.Rotation.counterClockwise)
										actionsArray.Add(Action.turnLeft);
								}
							} //if target not behind

							if (w.isBehind && !inSplitS && z > minAltitude && !isAlliedChopper && Common.getRandom(100) <= (this is JuliusAircraft ? 30 : pilot.splitSPercent))
								actionsArray.Add(Action.splitS);
						} //if validlock
						else if (Options.isRacing
							&& weapon.isValidLock()
												&& Degrees.getDifference(direction, targetDegrees()) <= 5)
						{
							if (Degrees.getShortestRotation(direction, targetDegrees()) == Degrees.Rotation.clockwise)
								actionsArray.Add(Action.turnRight);
							else if (Degrees.getShortestRotation(direction, targetDegrees()) == Degrees.Rotation.counterClockwise)
								actionsArray.Add(Action.turnLeft);
						} //if racing
					} //if z > minAltitude

					if (wantsToFire())
						actionsArray.Add(Action.fireWeapon);
				} //if !onRunway

				//insplits
				//During the simulators,
				//all aircraft will follow general combat rules
				//IE: no fighting below the hard deck.
				//In mission mode, this restriction is lifted,
				//mainly to prevent the player from flying low and avoiding fighters.
				if (!Options.groundAttackRules)
				{
					if (z <= minAltitude + 2000.0
						|| z > minAltitude && weapon.isValidLock()
						&& weapon.getLockedTarget().z > minAltitude
						&& weapon.getLockedTarget().z <= 50000.0
						&& z < weapon.getLockedTarget().z)
						actionsArray.Add(facingState == FacingState.inverted ? Action.descend : Action.ascend);
				}
				else
				{ //mission mode
					if (weapon.isValidLock()
						&& (weapon.getLockedTarget().z <= 50000.0 || this is JuliusAircraft)
						//julius will follow player no matter at what height
						&& z < weapon.getLockedTarget().z)
						actionsArray.Add(facingState == FacingState.inverted ? Action.descend : Action.ascend);
				} //if mission mode

				//During the simulators,
				//all aircraft will follow general combat rules
				//IE: no fighting below the hard deck.
				//In mission mode, this restriction is lifted,
				//mainly to prevent the player from flying low and avoiding fighters.
				if (weapon.isValidLock()
					&& (!Options.groundAttackRules
					&& weapon.getLockedTarget().z > minAltitude
					&& z > weapon.getLockedTarget().z
					|| Options.groundAttackRules
					&& z > weapon.getLockedTarget().z))
					actionsArray.Add(facingState == FacingState.inverted ? Action.ascend : Action.descend);
				if (z > minAltitude + 2000.0 && noseAngle > 0 && !isLeveling)
					actionsArray.Add(Action.level);
			} //if !inSplitS


			if (!isLandingGearRetracted)
				actionsArray.Add(Action.retractLandingGear);
			if (!weapon.isTargetInRange())
				actionsArray.Add(Action.registerLock);

			//See iterateActions and switchWeapon method for complete implementation of condition below.
			if (gunFireCount == 0 && Common.getRandom(100) <= 5)
				actionsArray.Add(Action.switchWeapon);
		}

		/// <summary>
		/// How good this computer pilot is (Dec 2026, balancing). A strike mission sets it for its choppers and
		/// fighters; everywhere else pilots are regulars, who fly as they always have.
		/// </summary>
		public PilotRank pilotRank = PilotRank.regular;
		private int lockedTicks; // above 0 while a jet has this computer pilot locked, ahead of it and in firing range
		private int evadeMs, evadeRestMs, evadeBank;

		/// <summary>
		/// True on a tick where this computer pilot is breaking away from a jet that has it lined up: it holds a hard
		/// bank to one side instead of turning after its own target. Only veterans and aces do it. A break lasts a
		/// second or two, and the pilot then fights on for a few seconds before it may break again.
		/// The break itself stays at 60 degrees whatever the rank.
		/// </summary>
		private bool breaksAway(PilotSkill pilot)
		{
			bool locked = lockedTicks > 0;
			if (locked)
				lockedTicks--;
			if (evadeMs > 0)
			{
				evadeMs -= Common.intervalMS;
				if (evadeMs > 0 && !isOnRunway && !inSplitS)
					return true;
				evadeMs = 0;
				evadeRestMs = pilot.evadeRestMs;
				bankAngle = 0;
				return false;
			}
			if (evadeRestMs > 0)
			{
				evadeRestMs -= Common.intervalMS;
				return false;
			}
			if (!locked || pilot.evadePercent <= 0 || isOnRunway || inSplitS || this is JuliusAircraft)
				return false;
			if (Common.getRandom(1, 100) > pilot.evadePercent)
				return false;
			evadeMs = pilot.evadeMs;
			evadeBank = Common.getRandom(1, 100) <= 50 ? -PilotSkill.EvadeBank : PilotSkill.EvadeBank;
			return true;
		}

		/// <summary>
		/// True if this computer jet is flown by this game's own computer pilot. Offline that is every computer jet; online
		/// it is a bot this game runs, or an enemy of a co-op strike, which every pilot's game runs for itself. Before, a
		/// co-op strike's choppers and jets were treated like other players' jets, so they waited for moves from the
		/// server that never came: they never turned, climbed or locked on (Dec 2026 report: choppers stayed far below).
		/// </summary>
		public bool flownHere()
		{
			if (!isAI)
				return false;
			if (!Options.isPlayingOnline || isBot())
				return true;
			return Options.mode == Options.Modes.onlineStrike && role == OnlineRole.none && StrikeMission.isMissionEnemy(this);
		}

		/// <summary>
		/// True for a strike mission's own enemy jets and choppers: they chase the player at any height.
		/// Everywhere else (story mission, death match, races, training) the original rules stay.
		/// </summary>
		private bool chasesAnywhere()
		{
			return isAI && !isReceiver() && Options.isStrikeMission && (isAllied || StrikeMission.isMissionEnemy(this));
		}

		/// <summary>
		/// True if the computer pilot fires this tick: it is in the middle of a burst of gunfire, or it has a target
		/// it may shoot at and the dice say so. In a death match nobody fights below the hard deck.
		/// </summary>
		private bool wantsToFire()
		{
			return gunFireCount != 0
				|| Common.getRandom(1, 100) <= fireChance
				&& (!isAllied || allyShotCounts())
				&& ((!Options.groundAttackRules
				&& z > minAltitude
				&& weapon.isValidLock()
				&& weapon.getLockedTarget().z > minAltitude)
				||
				(Options.groundAttackRules
				&& weapon.isValidLock()));
		}

		/// <summary>
		/// True if ComputerPilot flies this computer jet: "Realistic flight" is on and this is a fight, not a race.
		/// Choppers and other players' jets don't use the realistic flight model, so they keep the original rules.
		/// </summary>
		private bool usesRealisticPilot()
		{
			return Options.useRealisticFlight && !Options.isRacing && !(this is Chopper) && !isReceiver();
		}

		/// <summary>The realistic flight pilot's choice about the afterburner, made in getRealisticActions.</summary>
		private bool pilotWantsAfterburner;

		/// <summary>
		/// What a computer pilot does in combat with realistic flight. Whom it locks onto, when it fires and which
		/// weapon it picks are as they always were; how it turns, climbs and uses its speed comes from ComputerPilot.
		/// </summary>
		private void getRealisticActions()
		{
			PilotSkill pilot = this.pilot;
			bool breaking = breaksAway(pilot);
			if (maxThrottlePosition - throttlePosition > 1)
				actionsArray.Add(Action.throttleUp);
			if (inSplitS)
				pilotWantsAfterburner = false; // it is diving; the jet does the rest of the manoeuvre itself
			else
			{
				bool hasTarget = !isOnRunway && weapon.isValidLock();
				ComputerPilot.Situation s = new ComputerPilot.Situation();
				s.speed = speed;
				s.stallSpeed = realisticStallSpeed();
				s.availableG = FlightModel.availableG(speed, z, currentWeight(), !isLandingGearRetracted, airframe);
				s.altitude = z;
				s.hardDeck = chasesAnywhere() ? 0f : minAltitude; // a strike mission's jets fight at any height, on both sides
				s.onRunway = isOnRunway;
				s.groundAttackRules = Options.groundAttackRules;
				s.followsAnyHeight = this is JuliusAircraft;
				s.hasAfterburner = m_jet.HasAfterburner && !enginesOff;
				s.afterburnerOn = afterburnersActive;
				s.fuelFraction = getMaxFuelWeight() > 0f ? getFuelWeight() / getMaxFuelWeight() : 1f;
				s.bank = bankAngle;
				s.hasTarget = hasTarget;
				if (hasTarget)
				{
					Projector target = weapon.getLockedTarget();
					RelativePosition p = getPosition(target);
					Degrees.Rotation r = Degrees.getShortestRotation(direction, p.degrees);
					s.targetAltitude = target.z;
					s.targetDistance = p.distance;
					s.angleOff = p.degreesDifference;
					if (spreadsOut(target))
					{
						// Coming in from its own side: steer for the point beside the pilot, not the pilot.
						int aim = targetDegrees();
						r = Degrees.getShortestRotation(direction, aim);
						s.angleOff = Degrees.getDifference(direction, aim);
					}
					s.turnDirection = r == Degrees.Rotation.clockwise ? 1 : r == Degrees.Rotation.counterClockwise ? -1 : 0;
					s.targetBehind = p.isBehind;
				}
				// Julius is slower on the stick and keener on the split-S than the other pilots, as before.
				s.reacts = Common.getRandom(1, 100) <= reactionChance;
				s.considersSplitS = Common.getRandom(100) <= (this is JuliusAircraft ? 30 : pilot.splitSPercent);

				ComputerPilot.Decision d = ComputerPilot.decide(s);
				// A better pilot banks steeper in a turn after its target (a rookie shallower), within what its speed
				// allows. Regulars bank as ComputerPilot says.
				if (s.reacts && d.bank != 0 && !d.splitS && pilot.turnBank != 60 && s.stallSpeed > 0f)
				{
					int steeper = Math.Abs(d.bank) + (pilot.turnBank - 60);
					int most = Math.Max(Math.Abs(d.bank), ComputerPilot.steepestBank(speed / s.stallSpeed));
					d.bank = Math.Sign(d.bank) * Math.Clamp(steeper, Math.Min(30, Math.Abs(d.bank)), most);
				}
				// Breaking away from a player's lock: a hard turn one way, as steep as its speed allows. A pilot that is
				// getting its speed back, or has chosen a split-S, carries on with that.
				if (breaking && !d.splitS && s.stallSpeed > 0f && speed / s.stallSpeed >= ComputerPilot.RecoverMargin)
				{
					int side = Math.Sign(evadeBank);
					d.bank = side * Math.Min(PilotSkill.EvadeBank, ComputerPilot.steepestBank(speed / s.stallSpeed));
					d.rudder = side;
					d.brake = false;
				}
				pilotWantsAfterburner = d.afterburner;
				if (!isOnRunway)
				{
					if (d.splitS)
						actionsArray.Add(Action.splitS);
					else
					{
						bankAngle = d.bank;
						if (d.brake)
							actionsArray.Add(Action.brake);
						if (d.rudder > 0)
							actionsArray.Add(Action.turnRight);
						else if (d.rudder < 0)
							actionsArray.Add(Action.turnLeft);
					}
					if (wantsToFire())
						actionsArray.Add(Action.fireWeapon);
				}
				if (!d.splitS)
				{
					if (d.climb > 0)
						actionsArray.Add(facingState == FacingState.inverted ? Action.descend : Action.ascend);
					else if (d.climb < 0)
						actionsArray.Add(facingState == FacingState.inverted ? Action.ascend : Action.descend);
				}
				if (z > minAltitude + 2000.0 && noseAngle > 0 && !isLeveling)
					actionsArray.Add(Action.level);
			}
			if (pilotWantsAfterburner)
				actionsArray.Add(Action.activateAfterburners);

			if (!isLandingGearRetracted)
				actionsArray.Add(Action.retractLandingGear);
			if (!weapon.isTargetInRange())
				actionsArray.Add(Action.registerLock);
			if (gunFireCount == 0 && Common.getRandom(100) <= 5)
				actionsArray.Add(Action.switchWeapon);
		}

		/// <summary>
		/// What a practice range target does: holds a slow cruise, follows the circuit, climbs to just above the
		/// hard deck and stays there. It never locks on, fires, uses afterburners or rolls, so it is easy to chase.
		/// </summary>
		private int practiceThrottleWait;
		private float practiceEngineTarget = PracticeRange.CruiseSpeed;

		private void getPracticeTargetActions()
		{
			// Classic flight goes to the speed the throttle asks for, so steer that. With realistic flight the speed
			// follows the throttle slowly, so the throttle setting aimed for is nudged once a second by how far the
			// speed is from the cruise speed, or it would swing from idle to full and back. Near a stall, full power.
			int t = 0;
			if (isOnRunway)
				t = 1;
			else if (!isRealisticFlight)
				t = PracticeRange.throttleChange(engineSpeed);
			else if (speed < realisticStallSpeed() * 1.5f)
			{
				t = 1;
				practiceEngineTarget = Math.Max(practiceEngineTarget, engineSpeed);
			}
			else
			{
				if (++practiceThrottleWait >= 10)
				{
					practiceThrottleWait = 0;
					practiceEngineTarget = Math.Clamp(practiceEngineTarget + 40f * PracticeRange.throttleChange(speed), 100f, 800f);
				}
				if (engineSpeed < practiceEngineTarget - 10f)
					t = 1;
				else if (engineSpeed > practiceEngineTarget + 10f)
					t = -1;
			}
			if (t > 0)
				actionsArray.Add(Action.throttleUp);
			else if (t < 0)
				actionsArray.Add(Action.throttleDown);
			if (isInTurn && !inSplitS)
			{
				Degrees.Rotation r = Degrees.getShortestRotation(direction, currentStraightaway.direction);
				if (r == Degrees.Rotation.clockwise)
					actionsArray.Add(Action.turnRight);
				else if (r == Degrees.Rotation.counterClockwise)
					actionsArray.Add(Action.turnLeft);
			}
			// With realistic flight, wait for a safe speed before lifting off or climbing, as a pilot would.
			bool climb = PracticeRange.shouldClimb(z, minAltitude)
				&& !(Options.useRealisticFlight && speed < realisticStallSpeed() * 1.3f);
			if (climb)
				actionsArray.Add(facingState == FacingState.inverted ? Action.descend : Action.ascend);
			if (!isLandingGearRetracted)
				actionsArray.Add(Action.retractLandingGear);
		}

		/// <summary>
		/// Checks to see if the action passed can be performed.
		/// This method assumes the state of the primary input device has been updated outside this method.
		/// </summary>
		/// <param name="theAction">The action to perform.</param>
		/// <param name="keyOnce">True if the key should be pressed only once, false if it can be rapidly fired (I.E. held down.)</param>
		/// <returns>True if the action passed, false otherwise.</returns>
		private bool checkCommand(Action theAction, bool keyOnce)
		{
			lastCheckWasAxis = false;
			if (DXInput.isJSEnabled())
			{
				long[] jsAssignment = KeyMap.getKey(theAction, true);
				if (jsAssignment != null)
				{
					if (jsAssignment[1] == -1)
					{
						if (JSCheck(theAction))
						{
							lastCheckWasAxis = true;
							return true;
						}
						// These keys work with a stick too. The throttle lever, if there is one, is read in throttle(), so
						// without this nothing at all lowered the throttle on a stick that has none.
						if (theAction != Action.throttleDown && theAction != Action.decreaseMusicVolume && theAction != Action.increaseMusicVolume)
						{
							lastCheckWasAxis = true;
							return false;
						}
					}

					// The readout button is only held, never an action of its own. While it is held, the buttons give
					// readouts instead of doing their usual jobs; readouts only answer while it is held.
					if (jsAssignment[1] == -1 || !KeyMap.buttonActiveNow(theAction))
					{
						// fall through to the keyboard
					}
					else if (keyOnce && DXInput.isFirstPressJSB((int)jsAssignment[1]))
						return true;
					//a joystick action has been registered,
					//so don't process keyboard.
					else if (!keyOnce && DXInput.isJSButtonHeldDown((int)jsAssignment[1]))
						return true; //a joystick action has been registered, so don't process keyboard.
				} //if jsAssignment != null
			} //if JS

			long[] assignment = KeyMap.getKey(theAction);
			if (assignment == null)
				return false;
			if (keyOnce)
			{
				if ((assignment[0] == -1
					? !KeyMap.isOtherModifierHeld(assignment[1], theAction)
					: KeyMap.isModifierDown((Key)assignment[0])
					) && DXInput.isFirstPress((Key)(assignment[1]), false))
					return true; //key once
			}
			else
			{ //if not keyOnce
				if (assignment[0] == -1)
				{
					// Don't fire if another action uses this key with a modifier that is held,
					// since that other action is the one being asked for (Shift+F6 rather than F6).
					if (DXInput.isKeyHeldDown((Key)assignment[1], false)
						&& !KeyMap.isOtherModifierHeld(assignment[1], theAction))
						return true;
				}
				else
				{ //if modifier defined
					if (KeyMap.isModifierDown((Key)assignment[0])
						&& DXInput.isKeyHeldDown((Key)assignment[1], false))
						return true; //if both key and modifier held
				} //if modifier defined
			} //if not keyOnce
			return false;
		}

		private bool check(Action theAction, bool keyOnce)
		{
			if (checkCommand(theAction, keyOnce))
			{
				actionsArray.Add(theAction);
				// Stick, trigger and hat movements aren't key presses, so key help leaves them out.
				if (!lastCheckWasAxis && theAction != Action.keyHelp && theAction != Action.repeatAnnouncement)
					KeyHelp.record(theAction.ToString(), () => describeKeyForHelp(theAction));
				return true;
			}
			return false;
		}

		/// <summary>True if the last checkCommand was answered by a stick, trigger or hat rather than a key or button.</summary>
		private bool lastCheckWasAxis;

		/// <summary>
		/// What key help says for an action, such as "Space: fire the selected weapon", with the controller button
		/// too when a game controller is in use.
		/// </summary>
		private static String describeKeyForHelp(Action a)
		{
			long[] k = KeyMap.getKey(a);
			String keys = k == null ? null : KeyHelp.assignmentName(k[0], k[1]);
			if (DXInput.isJSEnabled())
			{
				long[] js = KeyMap.getKey(a, true);
				if (js != null && js[1] >= 0)
				{
					String button = DXInput.getJSButtonName((int)js[1]);
					keys = keys == null ? button : keys + " or " + button;
				}
			}
			return (keys ?? "Your controller") + ": " + KeyHelp.meaningOf(a.ToString());
		}

		/// <summary>Says what the last few keys pressed do (the key help key, H by default).</summary>
		private static void speakKeyHelp()
		{
			using (AnnouncementLog.quiet())
			{
				SapiSpeech.purge();
				SapiSpeech.speak(KeyHelp.describe());
			}
		}

		/// <summary>
		/// Says the newest announcement again (Backspace by default); pressing again soon after goes further back.
		/// </summary>
		private static void repeatAnnouncement()
		{
			int position;
			bool reachedOldest;
			AnnouncementLog.Entry e = AnnouncementLog.stepBack(Environment.TickCount64, out position, out reachedOldest);
			using (AnnouncementLog.quiet())
			{
				if (e == null)
				{
					SapiSpeech.purge();
					SapiSpeech.speak(reachedOldest ? "No older announcements. Press again to start from the newest." : "Nothing has been announced yet this flight.");
					return;
				}
				if (e.Text != null)
				{
					SapiSpeech.purge();
					SapiSpeech.speak(e.Text);
				}
				else
				{
					AnnouncementLog.markReplaying(e.Files);
					SelfVoice.NLS(e.Files, true, true, true);
				}
			}
		}

		private bool check(Action theAction)
		{
			return check(theAction, false);
		}



		//returns true if a joystick action was done,
		//false otherwise
		private bool JSCheck(Action theAction)
		{
			// A split-S or barrel roll started from a button or key flies itself; the stick would otherwise put the bank and
			// nose straight back to wherever it sits (usually the centre) and the manoeuvre would never finish.
			if ((inSplitS || inBarrelRoll) && (theAction == Action.bankRight || theAction == Action.level
				|| theAction == Action.ascend || theAction == Action.descend))
				return false;
			switch (theAction)
			{
				case Action.bankRight: //No need to do bank left, will perform same function
					bankAngle = StickBank.bankAngle(DXInput.JSXAxis()); // 8 degree steps to 80, full stick rolls
					break;
				case Action.decreaseMusicVolume:
					return DXInput.JSDirectionalPad() == DXInput.DirectionalPadPositions.down;
				case Action.increaseMusicVolume:
					return DXInput.JSDirectionalPad() == DXInput.DirectionalPadPositions.up;
				case Action.turnLeft:
					return DXInput.JSRZAxis() < 0;
				case Action.turnRight:
					return DXInput.JSRZAxis() > 0;
				case Action.level:
					return DXInput.JSYAxisIsCenter();
				case Action.ascend:
					return DXInput.JSYAxis() > 0;
				case Action.descend:
					return DXInput.JSYAxis() < 0;
				case Action.togglePointOfView:
					return DXInput.isFirstPressJSDP(DXInput.DirectionalPadPositions.left) || DXInput.isFirstPressJSDP(DXInput.DirectionalPadPositions.right);
			}
			return false;
		}

		/// <summary>
		/// Determines if the specified action was performed during this tick.
		/// </summary>
		/// <param name="a">The Action to check</param>
		/// <returns>True if the Action was performed; false otherwise.</returns>
		private bool didAction(Action a)
		{
			return acHistory.Contains(a);
		}

		/*
		private void actionsArray.Add(ExtendedAudioBuffer[] theArray, ExtendedAudioBuffer ac)
		{
			if ((theArray.GetUpperBound(0) == 0)) {
				if ((theArray[0] == null)) {
					theArray[0] = ac;
					return;
				}
			}

			if (theArray[theArray.Length - 1] != null) //if the whole thing is filled
				Array.Resize(ref theArray, theArray.Length + 1);
			int newPos = theArray.Length - 1;
			while (newPos >= 0 && theArray[newPos] == null) //look for the next available slot
				newPos--;
			newPos++; //move forward one slot so we don't override
			theArray[newPos] = ac;
		}
		*/



		////--------
		////The following methods are invoked when an action is performed.
		private void ascend(bool transferred)
		{
			if (!transferred && facingState == FacingState.inverted)
			{
				descend(true);
				return;
			}
			takeOff();
			if (isReceiver())
				return; //z is updated through Client.completeBuild()
			if (isOnRunway)
				return;
			if (isAI)
			{
				float step = aiAscendStep();
				z += step;
				if (weapon.isValidLock()
					&& weapon.getLockedTarget().z > minAltitude
					&& Math.Abs(z - weapon.getLockedTarget().z) <= step + 50.0)
					z = weapon.getLockedTarget().z;

				if (z >= maxAltitude)
					z = maxAltitude - 1000f;
				if (virtualNoseAngle == 0)
					levelOut();
				return;
			}
			if (!DXInput.isJSEnabled())
			{
				increaseNoseAngle();
				if (virtualNoseAngle == 0)
					levelOut();
			}
			else
				setNoseFromJoystick();
		}

		/// <summary>
		/// How many feet a computer-controlled jet may climb or descend in one tick. It used to be a flat 200 feet
		/// (120,000 feet per minute, whatever its speed); now it is what its airspeed gives at a 60 degree climb,
		/// still never more than liftSpeed.
		/// </summary>
		private float aiClimbStep()
		{
			float perTick = Common.convertToFeet(Common.convertToTickDistance(speed)) * 0.866f; // sin 60 degrees
			if (isAlliedChopper)
				perTick = Math.Max(perTick, 5f); // it also climbs standing still, at 3,000 feet a minute
			return Math.Min(liftSpeed, perTick);
		}

		/// <summary>
		/// The climb for a computer jet this tick. With realistic flight, it climbs gently when its speed is getting
		/// low and not at all when close to a stall, the way a pilot would, since climbing now costs speed.
		/// </summary>
		private float aiAscendStep()
		{
			float step = aiClimbStep();
			if (!isRealisticFlight)
				return step;
			float margin = speed / realisticStallSpeed();
			if (margin < 1.4f)
				return 0f;
			if (margin < 2f)
				return step * 0.3f; // about a 15 degree climb
			return step;
		}

		private void descend(bool transferred)
		{
			if (!transferred && facingState == FacingState.inverted)
			{
				ascend(true);
				return;
			}
			if (isOnRunway)
				return;
			if (isAI)
			{
				float step = aiClimbStep();
				z -= step;
				if (weapon.isValidLock()
					&& Math.Abs(z - weapon.getLockedTarget().z)
					<= step + 50f)
					z = weapon.getLockedTarget().z;
				if (z < 1000f)
					z = 1000f;
				if (virtualNoseAngle == 0)
					levelOut();
				return;
			}
			if (!DXInput.isJSEnabled())
			{
				decreaseNoseAngle();
				if (virtualNoseAngle == 0)
					levelOut();
			}
			else
				setNoseFromJoystick();
		}


		protected virtual void loadSounds()
		{
			if (engine == null)
				engine = loadEngineSound();
			System.Diagnostics.Trace.WriteLine("Engine is " + ((engine == null) ? "nulll" : "not null") + " for " + name);
			if (jetRumble == null)
				jetRumble = loadSound(soundPath + "e2.wav");
			if (afStart == null)
				afStart = loadSound(soundPath + "a1.wav", true, false); // Load with notifications.
			if (afFlame == null)
				afFlame = loadSound(soundPath + "a2.wav");
			afStart.setOnEnd(() =>
			{
				if (this.afFlame != null && !loopsSilenced)
					playSound(this.afFlame, true, true);
			});
			if (afEnd == null)
				afEnd = loadSound(soundPath + "a3.wav");
			if (enginesLaunch == null)
				enginesLaunch = loadSound(soundPath + "e31.wav");
			if (enginesLand == null)
				enginesLand = loadSound(soundPath + "e3.wav");
			//if AI, engines will be stopped but not faded because 3d sound modifies volume and it could cause conflicts.
			System.Diagnostics.Trace.WriteLine("IsAI is " + isAI + " for " + name);
			if (!isAI)
				jetRumble.setVolume(0.5f);
			if (m_jet.RumbleSemitones != 0f)
				jetRumble.setFrequency(m_jet.RumbleSemitones);
			System.Diagnostics.Trace.WriteLine("Passed set jetRumble volume for " + name);
			origEngineFreq = engine.getFrequency();
			System.Diagnostics.Trace.WriteLine("Passed set engine frequency for " + name);
			if (landingGear == null)
				landingGear = loadSound(soundPath + "l.wav");
			if (landingGearOut == null)
				landingGearOut = loadSound(soundPath + "l2.wav");


			if (!isAI || autoPlayTarget)
			{
				throttleClickSound = loadSound(soundPath + "thrpos.wav");
				origThrottleClickFreq = throttleClickSound.getFrequency();
				courseClickSound = DSound.LoadSound(soundPath + "coupos.wav");
				if (ltsHit == null)
					ltsHit = loadSound(soundPath + "ca1-1.wav");
				if (aileronRollSound == null)
					aileronRollSound = loadSound(soundPath + "wind1.wav");
				if (brakeSound == null)
					brakeSound = loadSound(soundPath + "wind1.wav");
				if (barrelRollSound == null)
					barrelRollSound = loadSound(soundPath + "wind2.wav");
				if (catapultSound == null)
					catapultSound = loadSound(soundPath + "m1.wav");
				if (lowFuelAlarm == null)
					lowFuelAlarm = loadSound(soundPath + "alarm10.wav");
				if (windSound == null)
					windSound = loadSound(soundPath + "e6.wav");
				if (radarSound == null)
					radarSound = loadSound(soundPath + "rad.wav");
				if (lockBrokenSound == null)
					lockBrokenSound = loadSound(soundPath + "rad2.wav");
				if (lockAlertSound == null)
					lockAlertSound = loadSound(soundPath + "alarm8.wav");
				if (fallAlarm == null)
					fallAlarm = loadSound(soundPath + "alarm6.wav");
				if (lowSpeedAlarm == null)
					lowSpeedAlarm = loadSound(soundPath + "alarm4.wav");
				if (targetSolutionSound == null)
					targetSolutionSound = DSound.LoadSound(DSound.SoundPath + "/alarm5.wav");
				if (targetSolutionSound3 == null)
					targetSolutionSound3 = loadSound(soundPath + "alarm7.wav");
				if (altitudeWarningAlarm == null)
					altitudeWarningAlarm = loadSound(soundPath + "alarm1.wav");
				if (turnSignal == null)
				{
					turnSignal = DSound.LoadSound(soundPath + "alarm3.wav");
					turnSignal.setVolume(TurnSignalVolume);
				}
				if (selfDestAlarm == null)
					selfDestAlarm = DSound.LoadSound(soundPath + "alarm9.wav");
			}
		}


		/// <summary>
		/// Will move the Aircraft up one straightaway,
		/// or wrap around to the beginning,
		/// or end race for this Aircraft
		/// </summary>
		private void moveToNextStraightaway()
		{
			if (currentTrack.isEnd(currentStraightaway))
			{
				if (Options.mode == Options.Modes.onlineRace)
				{
					// Online, the server decides who finished and in what order (see Client, cmd_raceFinished).
					// The jet flies on, and laps don't move it back to the start, so the server can follow it.
					if (lap >= currentTrack.lapsToRace)
					{
						raceComplete = true;
						if (!isAI)
							speak("Finish line! Waiting for the server to confirm your place.", SapiSpeech.SpeakFlag.interruptable);
					}
					else
					{
						lap += 1;
						currentDistance = 0f;
						currentStraightaway = currentTrack.getStraightaway(0);
					}
				}
				else if ((lap >= currentTrack.lapsToRace))
				{
					hit(0, Interaction.Cause.finishedRace);
				}
				else
				{
					////if laps < options.laps
					resetAircraft();
					lap += 1;
				}
			}
			else
			{
				////if hasn't reached end of track
				currentDistance = 0f;
				////reset distance on straightaway
				currentStraightaway = currentTrack.getStraightaway(currentStraightaway.id + 1);
			}
		}
		private void resetAircraft()
		{
			x = 0f;
			y = 0f;
			direction = 0;
			currentDistance = 0f;
			currentStraightaway = currentTrack.getStraightaway(0);
		}

		private void takeOff()
		{
			/*If we send the ascend command,
			 * it means the player has launched, so launch the receiver unconditionally.
			 * */
			// With realistic flight a computer jet waits for a safe speed before it lifts off. Racing jets used to
			// rotate at 150 mph, below their stall speed, and crashed beside the runway straight after takeoff.
			if (isAI && isOnRunway && !isReceiver() && Options.useRealisticFlight && !(this is Chopper)
				&& speed < realisticStallSpeed() * 1.4f)
				return;
			if ((isOnRunway && speed >= 150.0)
	|| isReceiver())
			{
				isOnRunway = false;
				if (!isAI)
					virtualNoseAngle = 5;
				z += 2f;
				playSound(enginesLaunch, true, false);
				playSound(jetRumble, true, true);
				//Only send ascend command if we're about to take off.
				//Else this is redundant since we send height anyway.
				if (isSender())
					Client.addData(Action.ascend, id);
			}
		}

		private void retractLandingGear()
		{
			if (followsCockpit)
				return; // the pilot's gear is part of their cockpit (showCockpit)
						// The original game only let the gear move below 1,000 feet (down) or above it (up).
						// Real jets have no height rule, only a speed limit for lowering the gear, so the gear
						// now works at any height once off the runway. Realistic flight keeps the speed limit.
			if (!isOnRunway)
			{
				if (!isLandingGearRetracted)
				{
					if (!isAI)
						landingGearOut.stop();
					playSound(landingGear, true, false);
					isLandingGearRetracted = true;
				}
				else
				{
					if (isRealisticFlight && speed > GearSpeedLimit)
					{
						if (!isAI)
							speakInCockpit($"Too fast to lower the gear. Slow below {LandingRules.knots(GearSpeedLimit)} knots.", SapiSpeech.SpeakFlag.interruptable);
					}
					else
					{
						landingGear.stop();
						playSound(landingGearOut, true, false);
						isLandingGearRetracted = false;
					}
				}
			}
		}

		private void altitudeWarning()
		{

			if (!isOnRunway)
			{
				if (z <= minAltitude || z > 50000.0)
				{
					if (z <= minAltitude)
					{
						if (!DSound.isPlaying(altitudeWarningAlarm))
						{
							if (!Options.groundAttackRules
										&& !firstLaunch
								&& !requestedLand && !landingOnCarrier && !isElevating)
							{
								if (ATCMessage != null)
									ATCMessage.stopOgg();
								ATCMessage = DSound.loadOgg(soundPath + "alarm1m.ogg");
								ATCMessage.play();
							}
						} //if alarm not looping
					}

					DSound.PlaySound(altitudeWarningAlarm, false, true);
				}
				else
				{
					////if z>minAltitude
					if (DSound.isPlaying(altitudeWarningAlarm))
					{
						stopSound(altitudeWarningAlarm);
					}
					////if alarm.status.looping
				}
				////if z<minAltitude
			}
			////if not isOnRunway
		}


		/// <summary>The turning tone in a race plays this much louder than its recording: 3 dB (forum request, Dec 2026). 10^(3/20) = 1.413.</summary>
		public const float TurnSignalVolume = 1.413f;

		private void updateTurnSignal()
		{
			if (!isInTurn)
			{
				if (DSound.isPlaying(turnSignal))
					stopSound(turnSignal);
				return;
			}
			float x = 0;
			float y = 0;
			float z = 0;
			x = this.x;
			y = this.y;
			// At the listener's height (updateListener), which is the ground in the outside view, so the tone is as loud there.
			z = (pov == PointOfView.interior) ? this.z : 0f;
			Degrees.moveObject(ref x, ref y, currentStraightaway.direction, 1f, 3f);
			DSound.PlaySound3d(turnSignal, false, true, x, z, y);
		}
		private void updateListener()
		{
			DSound.setOrientation(velocity.X, 0f, velocity.Y, 0f, (facingState == FacingState.upright) ? 1f : -1f, 0f);
			if (pov == PointOfView.interior)
				DSound.SetCoordinates(this.x, this.z, this.y);
			else
				DSound.SetCoordinates(this.x, 0, this.y);
			DSound.setVelocity(velocity.X, 0, velocity.Y);
		}


		private void speak(string theString, SapiSpeech.SpeakFlag flags)
		{
			SapiSpeech.speak(theString, flags);
		}

		private void speak(string theString)
		{
			speak(theString, SapiSpeech.SpeakFlag.interruptable);
		}

		////to sort this vehicle based on rank,
		////the IComparable.compareTo method must be implemented.
		////When an array of this type is sorted,
		////the lowest rank will be at index 0, and the vehicle in the lead will be at the highest index.
		/*This method will alternate under two conditions:
		1. if the game is still in progress, the compareTo method
		 * will return a value based on the aircraft's distance relative to obj.
		 * This is because the aircraft that is further ahead is in a higher rank.
		 2. If Interaction.isGameFinished()==true, then
		 * this method will return a value based on the total time it took
		 * the aircrafts to complete the match. This is because the
		 * aircraft with the smallest time value is in first place.
		 * 
		 * In other words, when isgamefinished()==false, the object at the end of the sorted array is in first place,
		 * whereas the opposite is true when isgamefinished()==true.
		 */
		public int CompareTo(object obj)
		{
			Aircraft otherVehicle = (Aircraft)obj;
			if (!Interaction.isGameFinished())
			{
				if (totalDistance < otherVehicle.totalDistance)
					return (-1);
				else if (totalDistance > otherVehicle.totalDistance)
					return (1);
				else
					return (0);
			}
			if (totalTime < otherVehicle.totalTime)
				return (-1);
			if (totalTime > otherVehicle.totalTime)
				return (1);
			return (0);
		}

		public short getRank()
		{
			lock (Interaction.theArray)
			{
				Aircraft[] theArray = new
					Aircraft[Interaction.length - Interaction.numberOfNonlisted];
				int i = 0;
				foreach (String s in Interaction.getAllIDs())
				{
					if (Interaction.objectAt(s).unlisted || !(Interaction.objectAt(s) is Aircraft))
						continue;
					theArray[i++] = (Aircraft)Interaction.objectAt(s);
				}
				Array.Sort(theArray);
				short rank = 0;
				int index = i - 1;
				while (index >= 0)
				{
					rank++;
					if (theArray[index].Equals(this))
						return (rank);
					index--;
				}
				return (-1);
			}
		}

		/// <summary>
		/// Gets the total time (in minutes:seconds) that this Aircraft has been racing on the track.
		/// </summary>
		/// <returns>String in x minutes y seconds format</returns>
		public string getTimeElapsed()
		{
			int seconds = (int)totalTime / 1000;
			int minutes = (int)Math.Floor((float)seconds / 60);
			seconds -= minutes * 60;
			string msgstr = "";
			if ((minutes != 0))
			{
				if ((minutes == 1))
				{
					msgstr = minutes + " minute";
				}
				else
				{
					msgstr = minutes + " minutes";
				}
			}

			////tack on seconds
			if ((seconds != 0))
			{
				if ((!msgstr.Equals("")))
				{
					////if we have minutes,
					////add "and"
					msgstr += " and ";
				}
				if ((seconds == 1))
				{
					msgstr += seconds + " second";
				}
				else
				{
					msgstr += seconds + " seconds";
				}
			}
			return (msgstr);
		}

		//Returns true if obtained a lock, false otherwise
		//Used to tell server code to send off the weaponIndex, or disregard the lock command.
		protected override bool registerLock()
		{
			//If lockTag is not null, we've received a lock command from the server,
			//so just lock the object in question and return since we know what object to lock already.
			if (lockTag != null)
			{
				String told = getNextParameterToken(ref lockTag);
				if (isStrikeCraft)
					lockAsTold(told);
				else
					weapon.lockIndex = told;
				return true;
			}

			if (!isAI)
				playCockpitSound(radarSound, "rad.wav");
			if (isOnRunway)
				return false;
			if (isAllied)
				return true; // its orders pick its target (followSquadOrders)
			if (isInherited() || isMissionFighter())
			{
				base.registerLock();
				return true;
			}
			if (lockOnPlayer())
				return true;

			int index = 0;
			// The player's list follows the lock filters (apostrophe and semicolon), nearest first.
			List<Projector> vArray = isAI
				? Interaction.getObjectsInRange(this,
				weapon.radarRange,
				Interaction.RangeFlag.existing, true) //order the objects so that the first one is nearest to this aircraft
				: filteredLockList();

			//if there's nothing in range, or the thing in range is not supposed to be locked onto then just return.
			if (vArray == null || vArray.Count == 0
			|| (vArray.Count == 1 && !vArray[0].showInList))
			{
				if (!isAI && LockFilters.filterWords(lockSide, lockKind, lockByPilots) != null)
					speakInCockpit(nothingToLock(), SapiSpeech.SpeakFlag.interruptableButStop);
				return false;
			}

			String id = null;
			if (!isAI)
			{
				// Every entry must be built for the voice that reads the menu. The island entry used
				// the menu voice setting while the list is read with the status voice, so a player
				// with screen reader menus and recorded status speech crashed scanning for the island.
				Options.VoiceModes lockVoiceMode = (Options.isPlayingOnline) ? Options.VoiceModes.screenReader : Options.statusVoiceMode; // If we're playing online, we'll be using SAPI for output in the lock menu, always.
				string[] strArray = new string[(Options.mode == Options.Modes.mission && !isAI) ? (vArray.Count + 1) : (vArray.Count)];
				int i = 0;
				for (i = 0; i < strArray.Length; i++)
				{
					if (!isAI && Options.mode == Options.Modes.mission && i == strArray.Length - 1)
					{
						if (isAboveIsland())
							strArray[i] = Common.returnSvOrSr(() => "above.wav&i.wav", () => "Above Island", lockVoiceMode);
						else
						{
							Projector proj = Mission.island;
							RelativePosition ispos = getPosition(proj);
							strArray[i] = Common.returnSvOrSr(() => proj.name + ".wav&at.wav&" + ispos.clockMark + "o.wav&#" + Common.cultureNeutralRound(ispos.distance, 1) + "&mc.wav", () => $"Island at {ispos.clockMark} o'clock, {Common.cultureNeutralRound(ispos.distance, 1)} miles closure", lockVoiceMode);
						} //if we're not above the island
						continue;
					}
					// Each entry starts with its number, nearest first, as K and Shift+K say it.
					strArray[i] = Common.returnSvOrSr(() =>
					{
						return "#" + (i + 1) + "&" + ((vArray[i].showInList) ? Common.recordedNameOf(vArray[i]) : "") + "&"
						+ getPosition(vArray[i]);
					}, () =>
					{
						RelativePosition pos = getPosition(vArray[i]);
						pos.sapiMode = true;
						return LockFilters.numbered(i, ((vArray[i].showInList) ? Common.spokenNameOf(vArray[i])
						: "") + " "
						+ pos);
					}, lockVoiceMode);
				}
				System.Diagnostics.Trace.WriteLine("Got beforepause input");
				pauseInput();
				System.Diagnostics.Trace.WriteLine("got after input");
				Interaction.stopAndMute(false);
				index = Common.returnSvOrSr(() => Common.sVGenerateMenu(null, strArray, 0, "n"), () => Common.GenerateMenu(null, strArray) /* no "Lock on" title (forum request): the targets start at once, as with recorded speech */, lockVoiceMode);
				Interaction.resumeAndUnmute();
				resumeInput();

				if (index == -1 || (Options.mode == Options.Modes.mission && index == strArray.Length - 1))
					return false;
				id = vArray[index].id;
			}
			else
			{ //if AI
				int selectedID = 0;
				do
				{
					id = vArray[selectedID = Common.getRandom(vArray.Count - 1)].id;
				} while (!vArray[selectedID].showInList);
			} //if  AI
			weapon.lockIndex = id;
			if (isAI)
				return true; //don't play lock announcement
			if (isWatched && weapon.isValidLock()) // the pilot chose it from a menu, which a spectator doesn't hear
				share(CockpitState.KindSpeech, describeTarget(weapon.getLockedTarget()), false);
			playRIO(soundPath + "lk" + Common.getRandom(0, 1)
+ ".wav", true);
			return true;
		}

		public override void hit(int decrementValue, Interaction.Cause cause)
		{
			//don't let the object die if this is racing mode.
			if (Options.isRacing && cause == Interaction.Cause.destroyedByWeapon)
			{
				decelerate(decrementValue);
				return;
			}
			//Next, we need to capture the state just before the player dies,
			//otherwise we'll get a read of 0 object since other objects will start ending themselves
			//after player's health drops
			//Also after the first spectatorPending run the method may check again, so block it from reevaluating the condition
			// In a death match where shot-down pilots come back, they come back instead of watching.
			// In a co-op strike, a shot-down pilot stays in it to watch the rest of their flight (on servers that allow it).
			if (Options.isPlayingOnline && !isAI && damage - decrementValue <= 0 && !Client.spectatorPending
				&& !(Options.mode == Options.Modes.oneOnOne && OnlineRules.respawns))
			{
				if (StrikeMission.canWatchAfterDown)
					StrikeMission.beginWatchingAfterDown();
				else if (!StrikeMission.isWatchingAfterDown)
					askForSpectatorMode();
			}
			if (Options.mode == Options.Modes.training && !isAI && cause == Interaction.Cause.destroyedByWeapon)
				return; //make player invincible
			base.hit(decrementValue, cause);
			System.Diagnostics.Trace.WriteLineIf(!isAI, "After base.hit, cause is " + this.cause + " and damage is " + damage);
			// A crash in training or the tutorial: remember the section, so the main menu can offer to try it again.
			if (Options.mode == Options.Modes.training && !isAI && damage <= 0
				&& cause != Interaction.Cause.quitGame && cause != Interaction.Cause.successfulLanding)
				TDV.Tutorial.TrainingCheckpoint.recordCrash(crashLesson(), TDV.Tutorial.TutorialSession.active);
			//Even though RIOPlay checks for flags below, we put them here to decrease processing overhead. Otherwise, every object that inherits this class will
			//go through the conditions below, and we don't want AI to check for these conditions since they don't play RIO anyway.
			if (!isAI || autoPlayTarget)
			{
				if (cause == Interaction.Cause.destroyedByWeapon)
				{
					if (!RIOHealthWarned && getHealthPercent() <= 50)
					{
						//If fighting Julius, he will taunt player.
						//Otherwise the RIO will tell player of health.
						if (!Mission.isJuliusFight)
							playRIO(soundPath + "hb.wav");
						else
							Mission.darkBlaze.warnPlayer();
						RIOHealthWarned = true;
					}
					else if (getHealthPercent() > 50)//probably rose above 50% again
						RIOHealthWarned = false;

					//line below will only play if we're not warning for health,
					//since it's force play flag is set to false.
					playRIO(soundPath + "h" + Common.getRandom(1, 2) + ".wav", false);
				} //if hit by weapon
				DXInput.startHitEffect();
			} //if not AI or this is autoplay target
		}

		private void die(Interaction.Cause cause)
		{
			System.Diagnostics.Trace.WriteLine(name + " called die...");
			if (cause == Interaction.Cause.none)
				cause = Interaction.Cause.destroyedByClient;
			//don't reaccount time of projector if landing
			if (!requestedLand && !Options.isDemo)
				totalTime = Environment.TickCount - totalTime;
			if (!isAI)
				stopSAPI();
			stopMessages();
			weapon.setStrafe(false);
			isFalling = false;
			if (!isAI)
				DXInput.unacquireJoystick(false);
			muteAlarms();
			// A crashed, shot-down or self-destructed plane goes silent at once, before the crash sound and the
			// death message, instead of its engine running on until the game is over.
			if (isDeathCause(cause))
				silenceLoops();
			base.hit(0,
	(isReceiver()) ? Interaction.Cause.destroyedByClient : cause);
			//register the cause through the hit() method
			notifyLock();
			String sMessage = "";
			if (Mission.isMission && cause == Interaction.Cause.quitGame)
				Mission.pointsWorth = 0; //otherwise player will earn match's total points by escaping out of landing.
			if (cause == Interaction.Cause.quitGame)
				Options.abortGame = true;
			else if (cause == Interaction.Cause.demoExpired)
			{
				Options.demoExpired = true;
				playFinalOgg(DSound.SoundPath + "/demo.ogg");
			}
			else if (cause == Interaction.Cause.finishedRace)
			{
				if (!isAI)
				{
					speak("You have completed the race with a time of " + getTimeElapsed(), SapiSpeech.SpeakFlag.interruptable);
					if (Mission.isMission && Interaction.getRanks() == null)
						Mission.racingScore += Mission.pointsWorth;
				}
			}
			else if (cause == Interaction.Cause.destroyedByClient
				 || cause == Interaction.Cause.engineDestroyed
				 || cause == Interaction.Cause.destroyedByWeapon)
			{
				if (isSender() && !isStrikeCraft)
				{
					if (cause == Interaction.Cause.engineDestroyed)
					{
						speak("Your engine exploded.");
						sMessage = name + "'s engine exploded.";
					}
				} //if sender
				  // So that this sound doesn't get muted by playFinalOgg, we'll load it on the alwaysLoud device.
				explodeSound = loadSound(soundPath + "d1.wav", false, true);
				playSound(explodeSound, true, false);
				watchForDeathSkip();
				if (!isAI && crashReason != null)
				{ // a crash on the carrier deck
					SapiSpeech.speak(crashReason, SapiSpeech.SpeakFlag.none);
					crashReason = null;
				}
				if (!isAI)
				{
					DXInput.startExplodeEffect();
					terminateInput();
					if (Options.mode == Options.Modes.mission)
					{
						Common.fadeMusic();
						playFinalOgg(DSound.SoundPath + "/gm.ogg");
					}
				} //if !AI
			}
			else if (cause == Interaction.Cause.destroyedByImpact
				|| cause == Interaction.Cause.stalled)
			{
				if (!isAI)
					terminateInput();
				if (isSender() && !isStrikeCraft)
				{
					speak("You made a pilot error");
					sMessage = name + " made a pilot error";
				}
				if (!isAI
					&& Options.mode == Options.Modes.mission && isAboveOcean())
				{
					Common.fadeMusic();
					playFinalOgg(DSound.SoundPath + "/d5.ogg");
				}
				else
				{ //If not above ocean
					destroyed = loadSound(soundPath + "d2.wav");
					playSound(destroyed, true, false);
					watchForDeathSkip();
					// Wait only for the player's own crash (the death message follows it). Every plane moves on the same
					// thread, so waiting here for a computer plane froze the whole game for the length of the sound;
					// readyToTerminate() already keeps the plane around until the sound ends.
					if (!isAI)
						while (DSound.isPlaying(destroyed) && !skippingDeath())
							Thread.Sleep(10);
					if (!isAI && crashReason != null)
					{
						SapiSpeech.speak(crashReason, SapiSpeech.SpeakFlag.none);
						crashReason = null;
					}
					playDeathMessage();
				}

				//Water crash has own scene.
				if (!isAI
					&& Options.mode == Options.Modes.mission && !isAboveOcean())
				{
					Common.fadeMusic();
					playFinalOgg(DSound.SoundPath + "/gm.ogg");
				}
				if (Options.mode == Options.Modes.training && !isAI)
					doTraining();
			}
			else if (cause == Interaction.Cause.successfulLanding)
			{
				isOnRunway = true;
				playSound(enginesLand, true, false);
				if (Mission.isMission)
				{
					if (Options.mode == Options.Modes.racing)
						Mission.racingScore += 3;
					else if (Options.mode == Options.Modes.deathMatch)
						Mission.deathMatchScore += 3;
				}
				while (DSound.isPlaying(enginesLand))
					Thread.Sleep(5);
				if (Options.mode == Options.Modes.training && !isAI)
					doTraining();
			}
			else if (cause == Interaction.Cause.selfDestructed)
			{
				if (ATCMessage != null)
					ATCMessage.stopOgg();
				playFinalOgg(DSound.SoundPath + "/sd2.ogg");
			} //else if
			if (isSender())
			{
				sendFinalObjectUpdate();
				if (!sMessage.Equals(""))
				{
					Client.sendCommand(CSCommon.cmd_serverMessage, sMessage);
					//destroyed is already sent by projector through weapons.eventHit
				}
			}
			if (!blockKill())
			{
				// Also for a plane that landed (after its landing sound), finished or lost a race, or quit: it stays
				// where it stopped until the game is over, and its engine used to loop there the whole time.
				silenceLoops();
				requestedLand = false;
				isRequestedTerminated = true;
				Interaction.kill(this);
			}
		}

		/// <summary>True for the ways a plane can be destroyed, as opposed to landing, finishing a race or quitting.</summary>
		public static bool isDeathCause(Interaction.Cause cause)
		{
			return cause == Interaction.Cause.destroyedByClient
				|| cause == Interaction.Cause.engineDestroyed
				|| cause == Interaction.Cause.destroyedByWeapon
				|| cause == Interaction.Cause.destroyedByImpact
				|| cause == Interaction.Cause.stalled
				|| cause == Interaction.Cause.selfDestructed;
		}

		protected override String fireWeapon()
		{
			String weaponID = null;
			/* We must put this condition here since when
			 * gunWaitTime is first set below, we could register another fire
			 * before switchWeapon properly sets in.
			 * For details, see getActions() to see how
			 * strafing works.
			 * This is a similar case.
			 * */
			if (isStrikeCraft && isReceiver())
			{
				fireAsTold();
				return null;
			}
			if (weapon.weaponIndex == WeaponTypes.guns && gunWaitTime > 0)
				return null;
			/*
			 * Julius and the choppers will only fire if
			 * they are in perfect alignment with the player.
			 * */
			if (weapon.weaponIndex == WeaponTypes.laserCannonSystem || (isInherited() && !isAllied))
			{
				System.Diagnostics.Trace.WriteLineIf(this is JuliusAircraft, String.Format("Firing range: {0}, validLock {1}", weapon.inFiringRange(), weapon.isValidLock()));
				if (!weapon.inFiringRange())
					return null;
				if (!weapon.isValidLock())
					return null;
				//target could be destroyed,
				//so don't let fire at nonexistent target

				RelativePosition p = getPosition(weapon.getLockedTarget());
				if (p.degreesDifference <= 5)
				{
					if (p.isAhead)
					{
						if (this is Chopper
							&& (fireTimeStamp += Common.intervalMS) / 1000 < pilot.chopperMissileSeconds
							&& weapon.weaponIndex == WeaponTypes.explosiveMissile)
							return null;
						weaponID = weapon.use(weapon.weaponIndex, weapon.getLockedTarget(),
							weapon.firingRange);
						fireTimeStamp = 0;
					}
				} //if in degree range
				return weaponID;
			} //if lts or inherited

			if (weapon.weaponIndex != WeaponTypes.cruiseMissile)
			{
				//only vertically align the weapon if
				//we're in vertical range,
				//else make it a free floating projectile
				//If the AI is strafing, fire the guns, otherwise wait
				//for the strafe to register below. This way they don't do single shot fires.
				if (!isAI || (isAI && weapon.weaponIndex != WeaponTypes.guns) || (isAI && gunFireCount != 0) || isReceiver())
					weaponID = weapon.use(weapon.weaponIndex,
(weapon.isValidLock()
&& Math.Abs(z - weapon.getLockedTarget().z) <= weapon.firingRange.verticalDistance ?
weapon.getLockedTarget() : null),
weapon.firingRange);
				//Since the player could be aiming at a target, take that into account.
				//But still make the weapon targetless.
				//So, if they have a projector tracked, assume they want to target it.
				//But still allow the weapon to hit anything that blocks it.

				//Next, make sure the AI strafe!
				if (!isReceiver())
				{
					if (isAI && weapon.weaponIndex == WeaponTypes.guns && gunFireCount == 0)
						gunFireCount = 1;
					else if (gunFireCount > 0 && ++gunFireCount >= maxGunFireCount)
					{
						gunFireCount = 0;
						gunWaitTime = 1;
					} //If gun fire time is over && strafing
				} //if !online
				return weaponID;
			}
			else
			{ //if cruise selected,
				if (weapon.cruiseMissileReady())
					return weapon.use(weapon.weaponIndex, weapon.lCSTarget, weapon.firingRange);
			} //if cruise selected
			return null;
		}

		public override String ToString()
		{
			return (name);
		}
		/// <summary>How many times a story mission lets the player call the refueler (the original game allowed 5).</summary>
		public const int MaxRefuelCalls = 7;

		private float freqInterval()
		{
			// Original: the throttle alone sets the pitch, up to 5 semitones at full afterburner (players asked to keep it).
			float coef = 5 / base.maxSpeed; // one semitone per speed change, clamped at 5 semitones.
											// A jet with an engine sound of its own plays it as it was made. The others pitch the shared sound up or down.
			return coef * engineSpeed + (hasOwnEngineSound ? 0f : m_jet.EngineSemitones);
		}

		private Jet engineSoundJet; // the jet type the loaded engine sound was picked for
		private volatile bool hasOwnEngineSound; // true if that sound is the jet's own file, not the shared e1.wav

		/// <summary>The file the engine sound was loaded from.</summary>
		public String engineSoundFile { get; private set; }

		/// <summary>
		/// Loads this jet type's own engine sound, such as s/e1-f15.wav (or s/a_e1-f15.wav, for a jet heard from outside).
		/// A jet with no file of its own, or one that can't be read, uses the shared e1.wav.
		/// </summary>
		private ExtendedAudioBuffer loadEngineSound()
		{
			Jet j = m_jet;
			engineSoundJet = j;
			String own = soundPath + "e1-" + j.SoundName + ".wav";
			if (System.IO.File.Exists(BPCSharedComponent.GameFiles.Find(own)))
			{
				try
				{
					ExtendedAudioBuffer s = loadSound(own);
					hasOwnEngineSound = true;
					engineSoundFile = own;
					return s;
				}
				catch (Exception e)
				{
					// Players can put their own files here, so a bad one must not end the game.
					System.Diagnostics.Trace.WriteLine("Couldn't load " + own + ": " + e.Message);
				}
			}
			hasOwnEngineSound = false;
			engineSoundFile = soundPath + "e1.wav";
			return loadSound(engineSoundFile);
		}

		/// <summary>
		/// Swaps the engine sound after the jet type changed. Online, the server says what each pilot flies after their jet
		/// (and its sounds) was made. Called from move(), so the sound is never swapped while the jet is using it.
		/// </summary>
		private void updateEngineSound()
		{
			if (engine == null || engineSoundJet == m_jet || isInherited())
				return;
			String oldFile = engineSoundFile;
			ExtendedAudioBuffer old = engine;
			ExtendedAudioBuffer replacement = loadEngineSound();
			replacement.setFrequency(freqInterval());
			if (engineSoundFile == oldFile)
			{ // both types share e1.wav: only the pitch differs
				DSound.unloadSound(ref replacement);
				old.setFrequency(freqInterval());
				return;
			}
			bool playing = DSound.isPlaying(old);
			engine = replacement;
			old.stop();
			DSound.unloadSound(ref old);
			if (playing && !loopsSilenced)
				playSound(engine, true, true);
		}

		private void level()
		{
			if (!isAI)
			{
				if (DXInput.isJSEnabled())
				{
					if ((virtualNoseAngle != 0)
						&& (!isElevating) //don't level if autoelevating
						&& !inSplitS && !inBarrelRoll) // one that began in this same tick flies itself
						levelOut(); //is the plane coming to a level position?
					return; //do something different if using joystick since there is instant level
				}
				endAutoElevation();
			}
			isLeveling = true;
			levelingNoseOnly = false;
			playRIO(soundPath + "lv1.wav");
			inSplitS = false;
			inBarrelRoll = false;
			rollState = RollState.none;
		}

		/// <summary>
		/// Levels the wings, as quickly as Home does, and leaves the nose where it is, so a turn ends but a climb or
		/// descent (or auto-elevation) goes on. A split-S or barrel roll flies its own bank, so it's left alone.
		/// </summary>
		private void levelBank()
		{
			if (inSplitS || inBarrelRoll)
				return;
			bankAngle = 0;
			// Speech that doesn't wait, so the game goes on while it's said.
			speakInCockpit(facingState == FacingState.inverted ? "Wings level, inverted" : "Wings level", SapiSpeech.SpeakFlag.none);
		}

		/// <summary>True while the leveling under way (isLeveling) is for the nose alone, so the bank stays.</summary>
		private bool levelingNoseOnly;

		/// <summary>
		/// Brings the nose back to level as gradually as Home does and keeps the bank, so a climb or descent ends but a
		/// turn goes on. Ends auto-elevation, since that is a climb or descent too. Left alone in a split-S or barrel roll.
		/// </summary>
		private void levelNose()
		{
			if (inSplitS || inBarrelRoll)
				return;
			endAutoElevation();
			isLeveling = true;
			levelingNoseOnly = true;
			playRIO(soundPath + "lv1.wav");
		}

		/// <summary>
		/// Called as a barrel roll begins, before it moves the nose: remembers whether the jet was climbing or descending.
		/// </summary>
		private void noteNoseBeforeRoll()
		{
			if (!inBarrelRoll)
				rollInterruptedPitch = virtualNoseAngle != 0;
		}

		/// <summary>
		/// Letting go of a barrel roll levels the nose, so if the roll interrupted a climb or descent, says the jet is
		/// level now. A roll from level flight changes nothing and stays quiet. Waits if a
		/// roll that was already on its way starts again, so it's said once.
		/// </summary>
		private void sayLevelAfterRoll()
		{
			if (!barrelRollEnded || inBarrelRoll)
				return;
			barrelRollEnded = false;
			playRIO(soundPath + "lv2.wav"); // the same as leveling out with Home
		}

		/// <summary>One tick of leveling: Home drops the bank at once, then the nose comes back a degree a tick.</summary>
		private void levelStep()
		{
			if (isLeveling)
			{
				if (bankAngle != 0 && !levelingNoseOnly)
					bankAngle = 0;
				if (virtualNoseAngle < 0)
					virtualNoseAngle++;
				else if (virtualNoseAngle > 0)
					virtualNoseAngle--;
				else
					levelOut();
			}
		}

		private void levelOut()
		{
			virtualNoseAngle = 0;
			// A stick or tilted phone comes through here at once whenever it's centered. With the nose angle announcements on,
			// "Nose level" is said once it stays there, in place of the RIO. Otherwise the RIO says it, and once is enough.
			bool calloutSaysLevel = Options.announceNoseAngle && !isAI && DXInput.isJSEnabled();
			if (Options.playRIO && !calloutSaysLevel)
				noseCallout.skip(0);
			isLeveling = false;
			inSplitS = false;
			inBarrelRoll = false;
			rollState = RollState.none;
			if (calloutSaysLevel)
				shareRadio(soundPath + "lv2.wav", true); // anyone watching this jet still hears the RIO
			else if (!isAI) //stop repeated level out messages
				playRIO(soundPath + "lv2.wav"); //if this is autoplay target
		}

		private void playDeathMessage()
		{
			String deathMessage = null;
			if (isAI || Options.mode == Options.Modes.training || Mission.isMission)
				return;

			stopMessages();
			int n = Common.getRandom(1, 6);
			//dl5 is for stalled
			if (n >= 5)
				n = 6;
			if (cause == Interaction.Cause.destroyedByImpact ||
				cause == Interaction.Cause.stalled)
				deathMessage = DSound.SoundPath + "/dl5.ogg";
			if (cause == Interaction.Cause.destroyedByWeapon)
				deathMessage = DSound.SoundPath + "/dl" + (n) + ".ogg";

			if (deathMessage == null)
				return;

			playFinalOgg(deathMessage);
		}


		private void switchWeapon()
		{
			if (!requestedLand)
				switchWeapon(weapon.increaseWeaponIndex());

			//Next, if this is a general fighter during
			//Mission Mode, we'll fire the
			//lts every 30 s, so abort here since
			//firing of lts will be handled by
			//fireCruise() method.
			if (isMissionFighter()
				&& weapon.weaponIndex == WeaponTypes.laserCannonSystem)
				switchWeapon(weapon.increaseWeaponIndex());
		}

		private void switchWeapon(WeaponTypes i)
		{
			if (requestedLand)
				return;
			//If gunWaitTime > 0,
			//we just came out of a strafe and we're waiting for the timer to expire.
			if (isAI && i == WeaponTypes.guns && gunWaitTime > 0)
				i = weapon.increaseWeaponIndex();
			weapon.weaponIndex = i;
			if (isAI)
				return;
			DSound.unloadSound(ref pilotMessage);
			pilotMessage = loadSound(soundPath + "w" + (int)weapon.weaponIndex + ".wav");
			playSound(pilotMessage, true, false);
		}

		private bool statusMode(Status s, SapiSpeech.SpeakFlag flag = SapiSpeech.SpeakFlag.interruptableButStop)
		{
			if (Options.mode == Options.Modes.training)
				lastStatusCommand = s;
			SelfVoice.setPathTo("n");
			SapiSpeech.purge();
			if (readForSpectator(s, flag))
				return true;
			switch (s)
			{
				case Status.missionObjective:
					if (Options.isStrikeMission)
					{
						SapiSpeech.speak(StrikeMission.statusText(this), flag);
						return true;
					}
					if (Options.isPlayingOnline && Options.mode == Options.Modes.oneOnOne && Client.serverHasScoring)
					{
						SapiSpeech.speak(OnlineRules.statusText(), flag);
						return true;
					}
					if (Options.mode == Options.Modes.mission && (int)Mission.missionNumber > 0)
					{
						Common.playUntilKeyPress(DSound.SoundPath + "/o" + ((int)Mission.missionNumber - 1) + ".ogg");
						return true;
					}
					return false;
				case Status.facing:
					Common.executeSvOrSr(() => SelfVoice.NLS("i" + (int)facingState + ".wav", true, true), () => SapiSpeech.speak(facingState.ToString(), flag), Options.statusVoiceMode);
					return true;
				case Status.turnRadius:
					if (bankAngle != 0 && !isBankStallConditions())
						Common.executeSvOrSr(() => SelfVoice.NLS("#" + (int)getTurnRadius() + "&feet.wav", true, true), () => SapiSpeech.speak($"{getTurnRadius()} feet", flag), Options.statusVoiceMode);
					else
						Common.executeSvOrSr(() => SelfVoice.NLS("unknown.wav", true, true), () => SapiSpeech.speak("Unknown", flag), Options.statusVoiceMode);
					return true;
				case Status.turnRate:
					int rt = (int)Math.Floor(getRateOfTurn());
					Common.executeSvOrSr(() => SelfVoice.NLS("#" + rt + "&" + (rt == 1 ? "dps.wav" : "dsps.wav"), true, true), () => SapiSpeech.speak($"{rt} degree{(rt == 1 ? "" : "s")} per second", flag), Options.statusVoiceMode);
					return true;
				case Status.bankAngle:
					Common.executeSvOrSr(() => SelfVoice.VoiceNumber(bankAngle, true), () => SapiSpeech.speak("" + bankAngle, flag), Options.statusVoiceMode);
					return true;
				case Status.altitudeRate:
					int tr = (int)climbRate();
					Common.executeSvOrSr(() => SelfVoice.NLS("#" + tr + "&fpm.wav", true, true), () => SapiSpeech.speak($"{tr} feet per minute", flag), Options.statusVoiceMode);
					return true;
				case Status.ammunition:
					Common.executeSvOrSr(() => SelfVoice.VoiceNumber(ammunitionLeft(), true), () => SapiSpeech.speak("" + ammunitionLeft(), flag), Options.statusVoiceMode);
					return true;
				case Status.fuel:
					Common.executeSvOrSr(() => SelfVoice.NLS("#" + (int)m_fuelWeight + "&pof.wav", true, true), () => SapiSpeech.speak($"{(int)m_fuelWeight} pounds of fuel", flag), Options.statusVoiceMode);
					return true;
				case Status.targetIntegrity:
					if (weapon.isValidLock() && !(weapon.getLockedTarget() is LandingBeacon))
					{
						Common.executeSvOrSr(() => SelfVoice.NLS("#" + weapon.getLockedTarget().getHealthPercent() + "&p.wav", true, true), () => SapiSpeech.speak($"{weapon.getLockedTarget().getHealthPercent()} percent", flag), Options.statusVoiceMode);
						return true;
					}
					else
						return false;
				case Status.integrity:
					Common.executeSvOrSr(() => SelfVoice.NLS("#" + getHealthPercent() + "&p.wav", true, true), () => SapiSpeech.speak($"{getHealthPercent()} percent", flag), Options.statusVoiceMode);
					return true;
				case Status.engineIntegrity:
					Common.executeSvOrSr(() => SelfVoice.NLS("#" + engineHealthPercent() + "&p.wav", true, true), () => SapiSpeech.speak($"{engineHealthPercent()} percent", flag), Options.statusVoiceMode);
					return true;
				case Status.sector:
					// Off the edge of the sector grid there's no sector to read, which used to say nothing at all.
					String sectorName = Interaction.getSector(this, false);
					Common.executeSvOrSr(() => SelfVoice.NLS(Interaction.getSector(this), true, true),
						() => SapiSpeech.speak(sectorName.Length > 0 ? SectorMath.spoken(sectorName) : "Outside the map, " + Interaction.describeWayToMap(this), flag), Options.statusVoiceMode);
					return true;
				case Status.refuelerCount:
					Common.executeSvOrSr(() => SelfVoice.VoiceNumber(refuelerCallsLeft(), true), () => SapiSpeech.speak(StoryCalls.refuelerCallsLeftText(refuelerCallsLeft()), flag), Options.statusVoiceMode);
					return true;
				case Status.lap:
					if (Options.isRacing)
						Common.executeSvOrSr(() => SelfVoice.VoiceNumber(lap, true), () => SapiSpeech.speak("Lap " + lap, flag), Options.statusVoiceMode);
					return true;
				case Status.distance:
					string msgstr = "";
					int ds = (int)Math.Floor(currentDistance);
					Common.executeSvOrSr(() =>
					{
						msgstr += "#" + ds + "&";
						if (ds == 1)
							msgstr += "mi.wav";
						else
							msgstr += "mis.wav";
						SelfVoice.NLS(msgstr, true, true);
					}, () => SapiSpeech.speak($"{ds} mile{((ds == 1) ? "" : "s")}", flag), Options.statusVoiceMode);
					return true;
				case Status.altimeter:
					String alt = Common.cultureNeutralRound(z, 1);
					Common.executeSvOrSr(() => SelfVoice.NLS("#" + alt + "&" + "feet.wav", true, true), () => SapiSpeech.speak($"{alt} feet", flag), Options.statusVoiceMode);
					sayRelative = false;
					return true;
				case Status.course:
					Common.executeSvOrSr(() => SelfVoice.VoiceNumber(direction, true), () => SapiSpeech.speak("" + direction, flag), Options.statusVoiceMode);
					sayRelative = false;
					return true;
				case Status.rank:
					if (Options.mode == Options.Modes.racing && cause != Interaction.Cause.sentForLanding)
					{
						Common.executeSvOrSr(() => SelfVoice.NLS("yai.wav" + "&" + Common.convertToWordNumber(getRank()) + ".wav" + "&" + "pl.wav", true, true), () => SapiSpeech.speak($"{(isReceiver() ? "In" : "You are in")} {Common.convertToWordNumber(getRank())} place", flag), Options.statusVoiceMode);
						return true;
					}
					else
						return false;
				case Status.speedometer:
					// The jet's true airspeed along its flight path, as a real airspeed indicator shows. This used to read only the
					// level part of the speed, so in a steep climb a jet doing 350 knots read about 80, and the reading "rose" again
					// as the nose came level, which looked like the jet speeding up with the throttle at idle.
					String airspeed = Common.cultureNeutralRound(Common.convertToKNOTS(speed), 1);
					Common.executeSvOrSr(() =>
					{
						SelfVoice.NLS("as.wav&#" + airspeed
						+ "&knots.wav"
						+ "&es.wav&#"
						+ rpm + "&rpm.wav",
						true, true);
					}, () => SapiSpeech.speak($"Airspeed: {airspeed} knots; throttle {throttlePercent()} percent" + (afterburnersActive ? ", afterburners on" : "") + $"; Engine speed: {rpm} rpm", flag), Options.statusVoiceMode);
					return true;
				case Status.angleOfAttack:
					Common.executeSvOrSr(() => SelfVoice.VoiceNumber(virtualNoseAngle, true), () => SapiSpeech.speak("" + virtualNoseAngle, flag), Options.statusVoiceMode);
					return true;
				case Status.nearestAlly:
					{
						// As F1 says a locked target, without having to lock on to them (Dec 2026).
						Projector ally = nearestAlly();
						SapiSpeech.speak(ally == null ? "No allies in the air." : "Nearest ally: " + describeTarget(ally), flag);
						return true;
					}
				case Status.target:
					if (weapon.isValidLock())
					{
						Projector lockedOn = weapon.getLockedTarget();
						RelativePosition position = getPosition(lockedOn);
						Common.executeSvOrSr(() =>
						{
							string n = (Options.isPlayingOnline) ? "ta.wav&" : (Common.recordedNameOf(weapon.getLockedTarget()) + "&");
							SelfVoice.NLS(n + ((Options.isPlayingOnline) ? "" : "at.wav&") + position.ToString()
							+ "&" + Interaction.getSector(weapon.getLockedTarget()),
							true, true);
						}, () =>
						{
							SapiSpeech.speak(describeTarget(lockedOn), flag);
						}, Options.statusVoiceMode);
						if (Options.RPAutoTrigger)
							sayRelative = true;
						return true;
					} //if validLock
					return false;
			} //switch
			return false;
		}

		private void targetSolution()
		{
			if (playPilotsTone())
				return;
			// An interceptor needs no lock and no aiming, so its tone is for the cruise missile alone. This check used to come
			// after the lock check, so the tone stopped when the jet that fired the missile was shot down (forum report, Dec 2026).
			if (weapon.weaponIndex == WeaponTypes.missileInterceptor)
			{
				stopSound(targetSolutionSound);
				if (!isOnRunway && weapon.getInterceptorLock() != null)
					playSound(targetSolutionSound3, false, true);
				else
					stopSound(targetSolutionSound3);
				return;
			}

			if (!weapon.isValidLock() || isOnRunway)
			{
				if (DSound.isPlaying(targetSolutionSound))
					stopSound(targetSolutionSound);
				if (DSound.isPlaying(targetSolutionSound3))
					stopSound(targetSolutionSound3);
				return;
			}

			if (weapon.weaponIndex == WeaponTypes.cruiseMissile)
			{
				stopSound(targetSolutionSound);
				if (weapon.cruiseMissileReady())
				{
					playSound(targetSolutionSound3, false, true);
					if (Options.mode == Options.Modes.training && currentStage == TrainingStages.solidToneOnFighter1)
						completedTrainingStage = true;
				}
				else //if toggled to cruise missile but the locked target isn't tagged or in range
					stopSound(targetSolutionSound3);
				return;
			} //if cruise missile

			if (weapon.isValidLock())
			{
				if (!weapon.inFiringRange())
				{
					stopSound(targetSolutionSound);
					stopSound(targetSolutionSound3);
					return;
				}

				Projector t = weapon.getLockedTarget();
				RelativePosition p = getPosition(t);
				if (p.isAhead)
				{
					if (p.degreesDifference > 5)
					{
						stopSound(targetSolutionSound3);
						beepToward(p.degrees, p.degreesDifference);
					}
					else
					{ //if degree difference==0
						stopSound(targetSolutionSound);
						playSound(targetSolutionSound3, false, true);
						if (Options.mode == Options.Modes.training && currentStage == TrainingStages.solidToneOnFighter1)
							completedTrainingStage = true;
					} //if degrees difference=0
				}
				else
				{ //if ! ahead
					stopSound(targetSolutionSound);
					stopSound(targetSolutionSound3);
				} //if ahead
			} //if valid lock
		}

		/// <summary>Stops the lock tone. It starts again on the next move if there is still a target to aim at.</summary>
		private void stopLockTone()
		{
			stopSound(targetSolutionSound);
			stopSound(targetSolutionSound3);
		}

		private void soundLowSpeedAlarm()
		{
			if (isPartialStallCondition() && !isFalling)
			{
				if (!firstLaunch && !DSound.isPlaying(lowSpeedAlarm))
				{
					playRIO(soundPath + "alarm4m"
						+ Common.getRandom(1, 2) + ".wav", false);
				} //if lowspeed alarm not playing
				if (!DSound.isPlaying(lowSpeedAlarm))
					playSound(lowSpeedAlarm, false, true);
			}
			else
			{ // if not dangerously low
				stopSound(lowSpeedAlarm);
			} //if gear retracted and below harddeck
		}

		private void fall()
		{
			// Real gravity: 32.2 feet per second per second. This used to subtract 9.8 every tick and add the
			// result straight to the altitude in feet, which made stalled jets fall at about three times real gravity.
			fallRate -= FlightModel.Gravity * Common.interval;
			z += fallRate * Common.interval;
			if (!isAI)
			{
				muteAlarms(false); //don't stop stall alarm!
				if (!DSound.isPlaying(fallAlarm))
				{
					playRIO(soundPath + "hc.wav");
					playSound(fallAlarm, false, true);
				} //if not looping
			} //if not AI
		}

		/// <summary>The pitch the engine is playing at now, or 0 when it has no engine sound.</summary>
		public float engineFrequency()
		{
			ExtendedAudioBuffer e = engine;
			return e == null ? 0f : e.getFrequency();
		}

		protected virtual void muteEngines()
		{
			if (engine != null)
				engine.stop();
			if (jetRumble != null)
				jetRumble.stop();
		}

		// Set once this plane is out of the game, so the afterburner's start sound can't bring the flame back.
		private volatile bool loopsSilenced;

		/// <summary>
		/// Stops every sound this plane keeps looping: engine, rumble, afterburner flame, wind, roll and the cockpit
		/// alarms. A plane that crashed, was shot down, landed or finished a race stops moving, and nothing else stopped
		/// these, so they went on looping (your own engine after a crash, enemy engines after the last kill in a strike
		/// mission, a finished racer's engine) until the whole game was over.
		/// </summary>
		public override void silenceLoops()
		{
			loopsSilenced = true;
			// The guns too: an enemy firing as the game ended kept its gun loop going until the player's explosion had
			// played out, because its sounds are only let go after that (forum report, Dec 2026).
			weapon?.setStrafe(false);
			stopFlyingSounds(); // missiles heard while watching
			muteEngines();
			stopSound(afStart);
			stopSound(afFlame);
			stopSound(windSound);
			stopSound(aileronRollSound);
			stopSound(barrelRollSound);
			stopSound(brakeSound);
			stopSound(fallAlarm);
			muteAlarms(true);
		}
		private void muteAlarms(bool stopStallAlarm)
		{
			if (isAI && !autoPlayTarget)
			{
				return;
			}
			if (!isFalling) stopSound(altitudeWarningAlarm);
			stopSound(lowSpeedAlarm);
			stopSound(targetSolutionSound);
			stopSound(targetSolutionSound3);
			if (stopStallAlarm)
				stopSound(fallAlarm);
			stopSound(turnSignal);
			lockedOnto = false;
			stopSound(lockAlertSound);
			stopSound(lowFuelAlarm);
			stopSound(selfDestAlarm);
		}

		private void muteAlarms()
		{
			muteAlarms(true);
		}

		//Defines the target degrees for a lock
		//Calling method MUST check to see if we have valid lock first.
		private int targetDegrees()
		{
			Projector t = weapon.getLockedTarget();
			// A strike mission's aircraft comes at a pilot from its own side until it is close (GroupTactics.spreadAim).
			if (spreadsOut(t))
			{
				float[] aim = GroupTactics.spreadAim(x, y, t.x, t.y, strikeSlot, pilot.spreadMiles);
				if (aim[0] != t.x || aim[1] != t.y)
					return Degrees.GetDegreesBetween(x, y, aim[0], aim[1]);
			}
			RelativePosition p = getPosition(t);
			return (p.degrees);
		}

		private bool successfulLanding(bool aircraftCarrier)
		{
			if (facingState == FacingState.inverted)
				return false;
			// The rules for runway and carrier, classic and realistic flight, are in LandingRules.
			return LandingRules.jetReady(touchdown(aircraftCarrier));
		}

		/// <summary>The jet as it meets the ground, for LandingRules.</summary>
		private LandingRules.Touchdown touchdown(bool aircraftCarrier = false)
		{
			LandingRules.Touchdown t = new LandingRules.Touchdown();
			t.carrier = aircraftCarrier;
			t.realistic = !isAI && Options.useRealisticFlight;
			t.inverted = facingState == FacingState.inverted;
			t.gearDown = !isLandingGearRetracted;
			t.speed = speed;
			t.noseAngle = virtualNoseAngle;
			t.clearedToLand = requestedLand;
			t.milesFromBeacon = Mission.landingBeacon == null ? Single.MaxValue
				: Degrees.getDistanceBetween(x, y, Mission.landingBeacon.x, Mission.landingBeacon.y);
			return t;
		}

		/// <summary>The player's own crash into the ground: why it happened, said after the crash sound.</summary>
		private String crashReason;

		/// <summary>Remembers why the player's jet hit the ground, so the crash can say so.</summary>
		private void explainCrash(bool stalled, bool aircraftCarrier = false)
		{
			if (isAI)
				return;
			crashReason = stalled ? LandingRules.stallReason(speed) : LandingRules.crashReason(touchdown(aircraftCarrier));
			// On the way in to the carrier, coming down anywhere but its deck is a ditching, not an uncleared runway landing.
			AircraftCarrier c = landingCarrier;
			if (!stalled && !aircraftCarrier && landingOnCarrier && c != null && crashReason != null)
				crashReason = LandingRules.missedCarrierReason(Degrees.getDistanceBetween(x, y, c.x, c.y));
		}

		protected override void performDeaths()
		{
			if (!isAI)
			{
				if (selfDestructTime / 1000 / 60 >= 2)
				{
					selfDestruct();
					return;
				}
				if (tickDemoTimer())
					return;
				if (damageEngine())
				{
					hit(damage, Interaction.Cause.engineDestroyed);
					return;
				}
			} //if! AI

			if (isStrikeCraft && isReceiver())
				return; // the game that flies it says when it's down

			//If abortGame is true, don't die() since player has already hooked kill method and is waiting for end game.
			if (isAI && !Options.abortGame && Interaction.playerFinishedRace())
			{
				hit(0, Interaction.Cause.lostRace);
				System.Diagnostics.Trace.WriteLine("Race finished by player, " + name + " terminating.");
				return;
			}

			if (z >= maxAltitude)
			{
				hit(damage, Interaction.Cause.engineDestroyed);
				return;
			}

			// Online, a jet waiting on the carrier's deck sits at the carrier's own height (sea level), so the runway rules
			// below took it for a landing in the sea that nobody had cleared: "you weren't cleared to land", and it
			// blew up as it was launched (forum report, Dec 2026). holdOnDeck looks after it until the catapult.
			if (onDeck)
				return;

			if (landingOnCarrier && !onDeck
					&& !successfulLanding(true) && collidesWith(landingCarrier))
			{
				explainCrash(false, true);
				hit(damage, Interaction.Cause.destroyedByWeapon); //fireball explosion
			}

			if (z <= 0.0 && !isOnRunway)
			{
				if (isFalling)
				{
					isFalling = false;
					explainCrash(true);
					hit(damage, Interaction.Cause.stalled);
					return;
				}

				if (successfulLanding(false))
				{
					if (!requestedLand)
					{
						explainCrash(false);
						hit(damage, Interaction.Cause.destroyedByImpact);
						return;
					}

					if (Degrees.getDistanceBetween(x, y,
						Mission.landingBeacon.x, Mission.landingBeacon.y) <= LandingRules.BeaconMiles)
					{
						isOnRunway = true;
						hit(0, Interaction.Cause.successfulLanding);
					}
					else
					{ //if more than 5 miles from beacon
						explainCrash(false);
						hit(damage, Interaction.Cause.destroyedByImpact);
					}
				} //successful landing
				else
				{ //if doesn't even appear to be landing...
					explainCrash(false);
					hit(damage, Interaction.Cause.destroyedByImpact);
				}
			} //if on ground.

			if (isInTurn)
			{
				if (Degrees.getDifference(currentStraightaway.direction,
					direction) <= minClearDeg)
				{
					isInTurn = false;
					moveToNextStraightaway();
				} //if cleared turn
			}//if in turn

			if (isReceiver())
			{
				followPilotsEngine();
				return;
			}
			if (outOfFuel())
				turnOffEngine();
			if (enginesOff && !outOfFuel() && bankAngle != 90)
				turnOnEngine();
		}

		/// <summary>
		/// Our copy of another player's jet: its engine runs when theirs does. The copy used to decide for itself, from
		/// fuel it burned here (never topped up when the pilot refueled) and a bank angle that misses the pilot leveling
		/// out, so in a long flight or a slow turn it could go silent while the real jet flew on (forum report, Dec 2026).
		/// An engine that stops sets the throttle below idle, and the throttle is part of every full update.
		/// </summary>
		private void followPilotsEngine()
		{
			bool off = throttlePosition < minThrottlePosition;
			if (off && !enginesOff)
			{
				muteEngines();
				rpm = 0;
			}
			enginesOff = off;
		}

		private void fadeEngines()
		{
			if (!isOnRunway)
			{
				float v = jetRumble.getVolume();
				if (v < engineFadeInThreshold)
				{
					jetRumble.setVolume(v + 0.01f);
				}
			}
		}



		/// <summary>
		/// The following method overrides accelerate()
		///in the Projector class.
		///This is necessary to implement jet engine starting sounds.
		/// </summary>
		/// <param name="accelerationSpeed">The value to accelerate by</param>
		/// <returns></returns>
		public override bool accelerate(int accelerationSpeed)
		{
			if (isBraking)
				return false;
			return base.accelerate(accelerationSpeed);
		}

		/// <summary>
		/// Overloaded. Uses default acceleration value.
		/// </summary>
		/// <returns></returns>
		public override bool accelerate()
		{
			return accelerate(accelerationSpeed);
		}

		/// <summary>
		///  Lets the player know that an enemy has a full or partial lock on them.
		/// </summary>
		public void lockAlert()
		{
			if (isAI)
			{
				lockedTicks = 3; // a veteran or an ace may break away (breaksAway)
				return;
			}
			if (isTerminated)
				return;
			if (lockAlertSound == null)
				return;
			lock (lockAlertGuard)
			{
				if (!DSound.isPlaying(lockAlertSound))
				{
					if (Common.getRandom(1, 100) < 5)
					{
						playRIO(soundPath + "danger1.wav", false);
					}
					lockedOnto = true;
					playSound(lockAlertSound, true, true);
				}
			}
		}

		/// <summary>
		///  Stops the lock alert.
		/// </summary>
		public void stopLockAlert()
		{
			if (followsCockpit)
				return; // the pilot's game says when their alert stops (playPilotsWarnings)
			lockedOnto = false;
			if (isTerminated)
			{
				return;
			}
			lock (lockAlertGuard)
			{
				stopSound(lockAlertSound);
			}
		}

		/// <summary>
		///  Notifies the player object that a lock has been obtained.
		/// </summary>
		private void notifyLock()
		{
			if (Options.mode == Options.Modes.training)
				return;
			if (weapon.isValidLock())
			{
				if (!(weapon.getLockedTarget() is Aircraft))
				{
					return;
				}
				//no need to set lock alerts if the target
				//isn't an aircraft the player
				//can fly.

				if (damage <= 0 || isTerminated)
				{
					((Aircraft)weapon.getLockedTarget()).stopLockAlert();
					//fixes bug where if this craft was destroyed,
					//lock alert alarm would not stop. This was because it's up to the locking craft to issue the alarm and to quiet it.
					return;
				}
				if (getPosition(weapon.getLockedTarget()).isAhead && weapon.inFiringRange())
				{
					((Aircraft)weapon.getLockedTarget()).lockAlert();
				}
				else
				{
					((Aircraft)weapon.getLockedTarget()).stopLockAlert();
				}
			}
		}

		// Our copy of another player's jet: whether its afterburner is being heard now.
		private bool afterburnerHeard;

		/// <summary>
		/// Our copy of another player's jet: its afterburner sounds follow what the pilot's updates say. They used to wait
		/// for the pilot's key press, so one that was already lit when we started watching stayed silent, and one that went
		/// out while we watched roared on (forum report, Dec 2026).
		/// </summary>
		private void followPilotsAfterburner()
		{
			bool lit = afterburnersActive && !enginesOff;
			if (lit && !afterburnerHeard)
			{
				stopSound(afEnd);
				playSound(afStart, true, false); // the flame follows when it ends
			}
			else if (!lit && afterburnerHeard)
			{
				stopSound(afStart);
				stopSound(afFlame);
				playSound(afEnd, true, false);
			}
			else if (lit)
			{ // keep it where the jet is
				if (DSound.isPlaying(afStart))
					playSound(afStart, false, false);
				else if (DSound.isPlaying(afFlame))
					playSound(afFlame, false, true);
			}
			afterburnerHeard = lit;
		}

		private void afterBurners()
		{
			if (isReceiver())
			{
				followPilotsAfterburner();
				return;
			}
			if (!afterburnersActive)
				return;
			if (!isAI)
				DXInput.startAfterburnerEffect();
			if (!enginesOff)
			{
				if (DSound.isPlaying(afStart))
				{
					// Shift it in 3d space.
					playSound(afStart, false, false);
				} //if afflame!looping
				else
				{
					if (DSound.isPlaying(afFlame))
					{
						playSound(afFlame, false, true); //shift it
					}
				}
				if (isAI)
					return;
				//AI will deactivate afterburners through the
				//deactivateAfterburners method.
				if ((throttlePosition == maxThrottlePosition)
					|| (DXInput.isJSButtonHeldDown((int)(KeyMap.getKey(Action.activateAfterburners, true)?[1] ?? -1))
					|| (DXInput.isKeyHeldDown((Key)KeyMap.getKey(Action.activateAfterburners)[1]))
					))
					return; //keep the afterburners going.
			} //if !enginesOff

			afStart.stop();
			afFlame.stop();
			playSound(afEnd, true, false);
			afterburnersActive = false;
			if (!isAI)
				DXInput.stopAfterburnerEffect();
		}

		private void activateAfterburners()
		{
			if (afterburnersActive)
				return;
			if (enginesOff)
				return;
			if (!m_jet.HasAfterburner)
			{
				if (!isAI)
					speakInCockpit("The " + m_jet.Name + " has no afterburner.", SapiSpeech.SpeakFlag.interruptable);
				return;
			}
			if (isReceiver())
			{
				afterburnersActive = true; // followPilotsAfterburner plays it
				return;
			}
			if (DSound.isPlaying(afEnd))
				afEnd.stop();
			playSound(afStart, true, false);
			afterburnersActive = true;
			if (!isAI)
				DXInput.startAfterburnerEffect();
		}

		private void deactivateAfterburners()
		{
			afterburnersActive = false;
			afStart.stop();
			afFlame.stop();
			playSound(afEnd, true, false);
		}

		private void turnLeft(bool transfer)
		{
			if (!transfer && facingState == FacingState.inverted)
			{
				turnRight(true);
				return;
			}
			if (navigatingToSector())
				stopSectorNav();
			if (isAI)
				turnLeft();
			if (!isAI)
			{
				int pDir = direction;
				if (!DXInput.isJSEnabled())
					turnLeft();
				else
					turn((facingState == FacingState.inverted) ? -DXInput.JSRZAxis() : DXInput.JSRZAxis());
				if (pDir != direction)
					speakCourseChange();
			}
			if (isInTurn && Degrees.getShortestRotation(this.direction, currentStraightaway.direction) != Degrees.Rotation.counterClockwise)
				brake();
		}
		private void turnRight(bool transfer)
		{
			if (!transfer && facingState == FacingState.inverted)
			{
				turnLeft(true);
				return;
			}
			if (navigatingToSector())
				stopSectorNav();
			if (isAI)
				turnRight();
			if (!isAI)
			{
				int pDir = direction;
				if (!DXInput.isJSEnabled())
					turnRight();
				else
					turn(facingState == FacingState.inverted ? -DXInput.JSRZAxis() : DXInput.JSRZAxis());
				if (pDir != direction)
					speakCourseChange();
			}
			if (isInTurn && Degrees.getShortestRotation(this.direction, currentStraightaway.direction) != Degrees.Rotation.clockwise)
				brake();
		}

		public override void bankLeft()
		{
			if (navigatingToSector())
				stopSectorNav();
			base.bankLeft();
			if (Options.mode == Options.Modes.training && currentStage != TrainingStages.splitS && currentStage != TrainingStages.splitS2 && currentStage != TrainingStages.barrelRoll && currentStage != TrainingStages.loop && currentStage != TrainingStages.killFighter3 && bankAngle < -50)
				bankAngle = -50;
		}

		public override void bankRight()
		{
			if (navigatingToSector())
				stopSectorNav();
			base.bankRight();
			if (Options.mode == Options.Modes.training && currentStage != TrainingStages.splitS && currentStage != TrainingStages.splitS2 && currentStage != TrainingStages.barrelRoll && currentStage != TrainingStages.loop && currentStage != TrainingStages.killFighter3 && bankAngle > 50)
				bankAngle = 50;
		}

		/// <summary>How fast the engines wind down, in rpm a tick: full afterburner to idle in about 8 seconds, full power to idle in about 4.</summary>
		private const int SpoolDownPerTick = 500;

		/// <summary>The stick's throttle lever when it last set the throttle, or int.MinValue before its first reading.</summary>
		private int lastThrottleLever = int.MinValue;

		/// <summary>The throttle setting as a percentage: 0 at idle, 100 at full power (the afterburners then light).</summary>
		private int throttlePercent()
		{
			int span = maxThrottlePosition - minThrottlePosition;
			return span <= 0 ? 0 : (int)Math.Round(100.0 * (throttlePosition - minThrottlePosition) / span);
		}

		//Will accelerate or decelerate the craft
		//based on the position of the throttle
		private void throttle()
		{
			if (!enginesOff)
			{
				// A stick with no throttle lever (neither a slider nor a Z axis) leaves the throttle to the keys.
				if (!isAI && DXInput.isJSEnabled() && (DXInput.useSlider || DXInput.useZ))
				{
					int lever = DXInput.useSlider ? DXInput.JSSlider() : DXInput.JSZAxis();
					// The lever sets the throttle when it moves. Until then the throttle keys work too: this used to copy the
					// lever over the throttle every tick, so with a stick plugged in the keys did nothing at all, and pulling
					// the throttle back to idle on the keyboard left the jet speeding up to wherever the lever sat.
					if (lastThrottleLever == int.MinValue || Math.Abs(lever - lastThrottleLever) >= 2)
					{
						lastThrottleLever = lever;
						throttlePosition = lever;
					}
					if (throttlePosition < minThrottlePosition)
						throttlePosition = minThrottlePosition;
					else if (throttlePosition > maxThrottlePosition)
						throttlePosition = maxThrottlePosition;
				} //if !AI and joystick enabled

				//if the burners are active, increase engine
				//rpm to maximum rpm
				if (afterburnersActive)
				{
					if (rpm < Projector.maxRPM)
						rpm += 100; //increase engine sspeed
									//which will increase airspeed
				}
				else
				{
					// Winding down: a real fighter's engines go from full power to idle in a few seconds. This used to drop
					// 100 rpm a tick, so after the afterburners the engines took about 40 seconds to reach idle and gave full
					// power for the first 20, and the jet kept speeding up for half a minute with the throttle at 0 percent.
					if (rpm > throttlePosition * throttleSpan)
						rpm = Math.Max(throttlePosition * throttleSpan, rpm - SpoolDownPerTick);
					else
						rpm = throttlePosition * throttleSpan;
				}
			} //if enginesOff            
			matchSpeed = engineSpeed * m_jet.ClassicPower;
			if (matchSpeed > maxSpeed)
			{
				matchSpeed = maxSpeed;
			}
			if (isAlliedChopper) // in a fight too, where the combat pilot opens the throttle all the way
				matchSpeed = Math.Min(matchSpeed, ChopperTopSpeed);
			if (this is Chopper chopper && chopper.isRealistic)
				matchSpeed = chopper.wantedSpeed;
			if (matchSpeed < 0)
			{
				matchSpeed = 0;
			}
			if (isRealisticFlight)
			{
				realisticSpeedStep();
				return;
			}
			afterburnerSeconds = 0f;
			speedBrakeTicks = 0;

			if (speed < matchSpeed)
			{
				accelerate();
				if (speed > matchSpeed)
					speed = matchSpeed;
			}
			if (speed > matchSpeed)
			{
				decelerate();
				if (speed < matchSpeed)
					speed = matchSpeed;
			}
		}

		private void resetActions()
		{
			actionsArray.Clear();
		}

		private void startSelfDestruct()
		{
			if (Options.mode == Options.Modes.mission)
			{
				bool uncharted = Interaction.getSector(this).Equals("sec.wav");
				if ((uncharted && !weapon.isValidLock())
					|| (uncharted && weapon.isValidLock()
					&& getPosition(weapon.getLockedTarget()).distance >= 10.0))
				{
					if (selfDestructTime == 0)
					{ //if first time
						if (ATCMessage != null)
							ATCMessage.stopOgg();
						ATCMessage = DSound.loadOgg(DSound.SoundPath + "/sd1.ogg");
						ATCMessage.play();
						selfDestructTime = 1; //start it
					}
					else //already started, so just tick the timer
						selfDestructTime += Common.intervalMS;
				}
				else //if not in uncharted
					selfDestructTime = 0; //stop and reset timer

				if (selfDestructTime >= 1
					&& !DSound.isPlaying(selfDestAlarm))
					playSound(selfDestAlarm, false, true);
				else if (selfDestructTime == 0
					&& DSound.isPlaying(selfDestAlarm))
					stopSound(selfDestAlarm);
			} //if mission mode
		}

		private void selfDestruct()
		{
			hit(damage, Interaction.Cause.selfDestructed);
		}

		public void startAtHeight(float z)
		{
			this.z = z;
			isOnRunway = false;
			isLandingGearRetracted = true;
			speed = isAlliedChopper ? ChopperTopSpeed : 450;
		}

		private void togglePointOfView()
		{
			if (pov == PointOfView.interior)
			{
				pov = PointOfView.exterior;
			}
			else
			{
				pov = PointOfView.interior;
			}
			DSound.unloadSound(ref pilotMessage);
			pilotMessage = loadSound(soundPath + "p" + (int)pov + ".wav");
			playSound(pilotMessage, true, false);
		}
		private void playMissionObjective0()
		{
			played0 = true;
			Interaction.advanceToNextMission(this);
		}

		private void playMissionObjective1()
		{
			played1 = true;
			Interaction.advanceToNextMission(this);
		}

		private void playMissionObjective2()
		{
			played2 = true;
			Interaction.advanceToNextMission(this);
		}

		private void playMissionObjective3()
		{
			missileWarnTime += Common.intervalMS;
			if (missileWarnTime / 1000 >= 10)
			{
				played3 = true;
				missileWarnTime = 0; //In case another objective wants to use it.
				Interaction.advanceToNextMission(this);
			}
		}


		private void playMissionObjective6()
		{
			played6 = true;
			Interaction.advanceToNextMission(this);
		}

		private void tickMissionCounter()
		{
			if (Options.mode == Options.Modes.mission && Mission.missionNumber == Mission.Stage.juliusRadioIntercept)
			{
				if (missionCounter == -1)
					missionCounter = Environment.TickCount;

				if (Environment.TickCount - missionCounter >= 30000)
					playMissionObjective6();
			}
		}

		public override bool readyToTerminate()
		{
			if (requestedLand)
				return false; //don't terminate if landing.
			skippingDeath(); // the game's end waits here for the explosion
			if (destroyed != null && DSound.isPlaying(destroyed))
				return false;
			System.Diagnostics.Trace.WriteLine($"ready to terminate for {name} is {base.readyToTerminate()}");
			return base.readyToTerminate();
		}

		/// <summary>
		/// Pauses the game.
		/// </summary>
		private void pauseGame()
		{
			if (Options.isPlayingOnline)
				return;
			Options.isPaused = true;
			Common.music.stopOgg();
			Common.startMusic(DSound.SoundPath + "/ms5.ogg");
			Interaction.stopAndMute(true, true);
			while (!checkCommand(Action.pauseGame, true))
			{
				DXInput.updateKeyboardState();
				Thread.Sleep(100);
			}
			Common.music.stopOgg();
			Common.startMusic();
			Options.isPaused = false;
			Interaction.resumeAndUnmute();
		}

		private bool lockOnPlayer()
		{
			if (!isAI)
				return false;
			if (weapon.isValidLock())
				return true;
			if (Mission.isMission)
			{
				if (Options.mode == Options.Modes.racing && Mission.racingScore >= Mission.passingRacingScore - 10 && Weapons.isValidLock(Mission.player))
				{
					weapon.lockIndex = Mission.player.id;
					return true;
				}

				if (Options.mode == Options.Modes.deathMatch && Mission.deathMatchScore >= Mission.passingDeathMatchScore - 10 && Weapons.isValidLock(Mission.player))
				{
					weapon.lockIndex = Mission.player.id;
					return true;
				}
			} //if Mission
			return false;
		}

		private void stopSAPI()
		{
			stopSpeech();
		}

		private void speakVDistanceToTarget()
		{
			if (Options.verticalRangeAnnounceTime == 0 || virtualNoseAngle == 0)
				return;
			if (Environment.TickCount - speakVDTime
				>= Options.verticalRangeAnnounceTime)
			{
				if (sayRelative && weapon.isValidLock())
				{
					RelativePosition r = getPosition(weapon.getLockedTarget());
					String name = weapon.getLockedTarget().name;
					float hd = r.vDistance;
					string w = null;
					if (hd < 0.0)
						w = (Options.isPlayingOnline) ? "abt" : "above";
					else if (hd > 0.0)
						w = (Options.isPlayingOnline) ? "bt" : "below";
					else
						return;
					if (!SelfVoice.setPathTo("n", false))
						return;
					w += ".wav";
					SelfVoice.NLS("#"
					 + Math.Abs((int)hd)
					 + "&feet.wav&"
										  + w + ((Options.isPlayingOnline) ? "" : ("&" + name + ".wav")),
					 true, true);
				} //if validlock and saypos
				else
				{
					if (!SelfVoice.setPathTo("n", false))
						return;
					Common.executeSvOrSr(() =>
					{
						SelfVoice.NLS("#" + (int)z
						+ "&"
						+ "feet.wav",
						true, true);
					}, () =>
					{
						SapiSpeech.speak($"{(int)z} feet");
					}, Options.statusVoiceMode);
				}
				speakVDTime = Environment.TickCount;
			} //if time to say something
		}

		private readonly NoseAngleCallout noseCallout = new NoseAngleCallout();
		/// <summary>True if the stick asked for more nose this tick than the jet has reached yet.</summary>
		private bool noseFollowsStick;

		/// <summary>
		/// The "Nose angle announcements" setting: says the nose angle as the player moves the nose. Quiet on the runway and
		/// in rolls and split-S, where the game moves the nose itself. There is no recording for this, so it's always spoken text.
		/// </summary>
		private void speakNoseAngle()
		{
			bool stick = DXInput.isJSEnabled();
			bool moving = stick ? noseFollowsStick : ticksSinceNoseKey < AutoLevel.TicksBeforeEasing;
			noseFollowsStick = false;
			if (!Options.announceNoseAngle || isAI || isReceiver() || isOnRunway || inSplitS || inBarrelRoll || rollState != RollState.none)
			{
				noseCallout.skip(virtualNoseAngle);
				return;
			}
			if (!noseCallout.tick(virtualNoseAngle, moving, stick ? NoseAngleCallout.StickLeastChange : NoseAngleCallout.KeysLeastChange,
				SapiSpeech.isSpeaking(), SelfVoice.isThreadRunning()))
				return;
			using (AnnouncementLog.quiet()) // or it would crowd everything else out of the "what just happened" key
				SapiSpeech.speak(NoseAngleCallout.describe(virtualNoseAngle));
		}

		/// <summary>
		/// Stops a sound if it is loaded. Many alarms are loaded only for the player's own plane (or the plane a
		/// spectator is following), but computer and remote planes now fly through the same code with realistic flight.
		/// </summary>
		private static void stopSound(ExtendedAudioBuffer sound)
		{
			if (sound != null)
				sound.stop();
		}

		private void unloadSounds()
		{
			System.Diagnostics.Trace.WriteLine("Unloading engine for " + name);
			unloadSharedSounds();
			playFlying(null);
			DSound.unloadSound(ref engine);
			DSound.unloadSound(ref windSound);
			DSound.unloadSound(ref destroyed);
			DSound.unloadSound(ref pilotMessage);
			DSound.unloadSound(ref RIOMessage);
			DSound.unloadSound(ref jetRumble);
			DSound.unloadSound(ref afStart);
			DSound.unloadSound(ref afFlame);
			DSound.unloadSound(ref afEnd);
			DSound.unloadSound(ref enginesLaunch);
			DSound.unloadSound(ref enginesLand);
			DSound.unloadSound(ref landingGear);
			DSound.unloadSound(ref landingGearOut);
			DSound.unloadSound(ref ltsHit);
			DSound.unloadSound(ref aileronRollSound);
			DSound.unloadSound(ref barrelRollSound);
			DSound.unloadSound(ref brakeSound);
			DSound.unloadSound(ref catapultSound);
			DSound.unloadSound(ref lowFuelAlarm);
			DSound.unloadSound(ref radarSound);
			DSound.unloadSound(ref lockBrokenSound);
			DSound.unloadSound(ref lockAlertSound);
			DSound.unloadSound(ref fallAlarm);
			DSound.unloadSound(ref lowSpeedAlarm);
			DSound.unloadSound(ref targetSolutionSound);
			DSound.unloadSound(ref targetSolutionSound3);
			DSound.unloadSound(ref altitudeWarningAlarm);
			DSound.unloadSound(ref turnSignal);
			DSound.unloadSound(ref selfDestAlarm);
			DSound.unloadSound(ref throttleClickSound);
			DSound.unloadSound(ref courseClickSound);
		}

		public override void freeResources()
		{
			//If requestingSpectator is true, this means that this craft is requested by someone else to be watched,
			// so in this case we shouldn't wait for termination.
			if (!requestingSpectator)
			{
				while (!readyToTerminate())
					Thread.Sleep(10);
			}

			base.freeResources();
			unloadSounds();
			weapon.freeResources();
			if (!isAI && !Options.initializingLoad)
				terminateInput();
			if (!requestingSpectator)
				isProjectorStopped = true;
		}

		//if force is false, the course will only be spoken
		//if it is divisible by ten
		//else, it will be spoken no matter what.
		//for instance, when turning the course ia nnounced
		//even ten degrees.
		//however when banking it will be announced after every bank
		private void speakCourseChange(bool force)
		{
			if (!Options.announceCourseChange)
				return;

			if ((direction % 10 == 0)
				|| (force))
			{
				if (sayRelative && weapon.isValidLock())
				{
					if (!SelfVoice.setPathTo("n", false))
						return;
					SelfVoice.NLS(
						getPosition(
						weapon.getLockedTarget()
						).clockMark
						+ "o.wav",
						true, true);
				}
				else
				{
					if (!SelfVoice.setPathTo("n", false))
						return;
					SelfVoice.VoiceNumber(direction, true);
				} //if don't speak relative
			} //if not force
		}

		private void speakCourseChange()
		{
			speakCourseChange(false);
		}

		private void optionsMenu()
		{
			pauseInput();
			Interaction.stopAndMute(false);
			bool exitCode = false;
			string[] options = Common.returnSvOrSr(() => new string[]{ "o_1.wav",
				"o_2.wav",
				"o_3.wav",
				"o_7.wav",
				"@Realistic flight",
				"@Auto-level when you let go",
				"@Nose angle announcements",
				"@Target climb and dive announcements",
				"@Missile guidance",
				(Options.mode != Options.Modes.mission || Options.isDemo) ?
				"" : "o_4.wav",
				(Options.mode != Options.Modes.mission || Options.isDemo) ?
				"" : "o_5.wav",
				"o_6.wav"
			}, () => new string[]{"Vertical range announcements",
				"Course change announcements",
				"Relative position auto trigger",
				"RIO announcements",
				"Realistic flight",
				"Auto-level when you let go",
				"Nose angle announcements",
				"Target climb and dive announcements",
				"Missile guidance",
				(Options.mode != Options.Modes.mission || Options.isDemo) ?
				"" : "Save game",
				(Options.mode != Options.Modes.mission || Options.isDemo) ?
				"" : "Load game",
				"Exit"
			}, Options.menuVoiceMode);
			int mIndex = 0;
			while (!exitCode)
			{
				mIndex = Common.returnSvOrSr(() => Common.sVGenerateMenu("o_i.wav", options, mIndex), () => Common.GenerateMenu("Ok Orion, here are your options.", options, mIndex), Options.menuVoiceMode);
				switch (mIndex)
				{
					case -1:
						exitCode = true;
						break;
					case 0: //interval for vertical announce
						string[] iOptions = Common.returnSvOrSr(() => new string[]{ "off.wav",
							"o_1_5.wav",
							"o_1_10.wav",
							"o_1_15.wav",
							"o_1_20.wav",
							"o_1_25.wav",
							"o_1_30.wav"
						}, () => new String[]{"Off",
							"5 seconds",
							"10 seconds",
							"15 seconds",
							"20 seconds",
							"25 seconds",
							"30 seconds"
						}, Options.menuVoiceMode);
						int nIndex = Common.returnSvOrSr(() => Common.sVGenerateMenu("", iOptions, Options.verticalRangeAnnounceTime / 5 / 1000), () => Common.GenerateMenu(null, iOptions, Options.verticalRangeAnnounceTime / 5 / 1000), Options.menuVoiceMode);
						if (nIndex == -1)
							break;
						Options.verticalRangeAnnounceTime = nIndex * 5 * 1000;
						break;

					case 1: //set courseChange announcement
						Common.executeSvOrSr(() =>
						{
							SelfVoice.NLS(DSound.NSoundPath + "/"
							+ Common.getOnOffStatus(Options.announceCourseChange = !Options.announceCourseChange)
							+ ".wav", true);
						}, () =>
						{
							SapiSpeech.speak(Common.getOnOffStatus(Options.announceCourseChange = !Options.announceCourseChange));
						}, Options.menuVoiceMode);
						break;

					case 2:
						Common.executeSvOrSr(() =>
						{
							SelfVoice.NLS(DSound.NSoundPath + "/"
							+ Common.getOnOffStatus(Options.RPAutoTrigger = !Options.RPAutoTrigger)
							+ ".wav", true);
						}, () =>
						{
							SapiSpeech.speak(Common.getOnOffStatus(Options.RPAutoTrigger = !Options.RPAutoTrigger), SapiSpeech.SpeakFlag.interruptable);
						}, Options.menuVoiceMode);
						break;
					case 3: // Toggle RIO announcements
						Common.executeSvOrSr(() =>
						{
							SelfVoice.NLS(DSound.NSoundPath + "/"
							+ Common.getOnOffStatus(Options.playRIO = !Options.playRIO)
							+ ".wav", true);
						}, () =>
						{
							SapiSpeech.speak(Common.getOnOffStatus(Options.playRIO = !Options.playRIO), SapiSpeech.SpeakFlag.interruptable);
						}, Options.menuVoiceMode);
						break;

					case 4: // Toggle realistic flight
						string realisticStatus;
						if (Options.mode == Options.Modes.training && !Options.isPlayingOnline)
						{
							// In training this switches only this training flight; the saved setting is left alone.
							Options.trainingRealisticFlight = !Options.trainingRealisticFlight;
							realisticStatus = (Options.trainingRealisticFlight ? "Realistic" : "Classic") + " flight for this training.";
						}
						else
						{
							Options.realisticFlight = !Options.realisticFlight;
							realisticStatus = "Realistic flight " + (Options.realisticFlight ? "on" : "off")
								+ (Options.isPlayingOnline ? ". In online games the host's setting applies, so this takes effect in your offline games and the games you host." : "");
						}
						SapiSpeech.speak(realisticStatus, SapiSpeech.SpeakFlag.interruptable);
						break;

					case 5: // Toggle auto-level
						SapiSpeech.speak(Options.toggleAutoLevel()
							+ (Options.mode == Options.Modes.training ? " Training and the tutorial don't use it." : ""),
							SapiSpeech.SpeakFlag.interruptable);
						break;

					case 6: // Toggle nose angle announcements
						SapiSpeech.speak(Options.toggleNoseAngle(), SapiSpeech.SpeakFlag.interruptable);
						break;

					case 7: // Toggle target climb and dive announcements
						SapiSpeech.speak(Options.toggleTargetClimb(), SapiSpeech.SpeakFlag.interruptable);
						break;

					case 8: // Missile guidance (classic flight)
						SapiSpeech.speak(Options.toggleMissileGuidance()
							+ (Options.isPlayingOnline ? " In online games the host's setting applies, so this takes effect in your offline games and the games you host."
								: Options.mode == Options.Modes.training ? " Training and the tutorial keep straight missiles."
								: Options.useRealisticFlight ? " Realistic flight is on, and its missiles always steer." : ""),
							SapiSpeech.SpeakFlag.interruptable);
						break;

					case 9: //save
						saveStoryMenu();
						break;

					case 10: //load game
						if (loadStoryMenu())
							exitCode = true;
						break;

					default: //exit
						exitCode = true;
						break;
				} //switch
			} //while
			Options.writeToFile();
			SapiSpeech.playOrSpeakMenu(DSound.NSoundPath + "/o_c.wav", "Settings updated");
			Interaction.resumeAndUnmute();
			resumeInput();
		}

		private void updateOpenPosition()
		{
			int cPercent = (int)((throttlePosition / (double)maxThrottlePosition) * 100);
			if (cPercent >= 25 && cPercent < 100)
			{
				if (cPercent <= 50)
					openPosition = OpenPositions.oneQuarter;
				else if (cPercent <= 75)
					openPosition = OpenPositions.oneHalf;
				else if (cPercent < 100)
					openPosition = OpenPositions.threeQuarters;
			}
			else
			{
				if (cPercent == 100)
					openPosition = OpenPositions.full;
				else
					openPosition = OpenPositions.closed;
			}
		}

		private void playThrottleClick()
		{
			if (lastOpenPosition != openPosition)
			{
				float freq = (float)openPosition;
				throttleClickSound.setFrequency(freq);
				playSound(throttleClickSound, true, false);
			}
		}

		private void throttleUp()
		{
			if (throttlePosition == maxThrottlePosition)
				return;
			throttlePosition++;
			if (throttlePosition > maxThrottlePosition)
				throttlePosition = maxThrottlePosition;
		}

		private void throttleDown()
		{
			if (throttlePosition == minThrottlePosition)
				return;
			throttlePosition--;
			if (throttlePosition < minThrottlePosition)
				throttlePosition = minThrottlePosition;
		}

		//Will be called by player-initiated autoelevate action.
		private void autoelevation()
		{
			if (isElevating)
			{
				isElevating = false;
				levelOut();
				checkForAltitude = false;
				return;
			}
			if (!weapon.isValidLock())
				return;
			elevationAltitude = getPosition(weapon.getLockedTarget()).vDistance;
			if (elevationAltitude == 0.0)
				return;

			if (elevationAltitude < 0.0)
				virtualNoseAngle = -45;
			else
				virtualNoseAngle = 45;

			isElevating = true;
			checkForAltitude = true;
			playRIO(soundPath + "ae.wav");
		}

		/// <summary>
		/// The pilot took the nose somewhere else, so auto-elevation is over. It used to stay on through a split-S or a
		/// barrel roll, and leveled the jet out later as it passed the target's height (forum report, Dec 2026).
		/// </summary>
		private void endAutoElevation()
		{
			isElevating = false;
			checkForAltitude = false;
		}

		//This method will be called on every tick to align the altitude.
		private void autoelevate()
		{
			if (!isElevating)
				return;
			if (!weapon.isValidLock())
			{
				isElevating = false;
				checkForAltitude = false;
				levelOut();
				return;
			}
			Projector t = weapon.getLockedTarget();
			//this method has been run before.
			//and the craft has ticked and moved.
			//so check if it is close enough to align it.
			if (checkForAltitude)
			{
				checkForAltitude = false;
				if (elevationAltitude < 0.0
					&& z < t.z) //craft just passed target.
					z = t.z;
				if (elevationAltitude > 0.0
					&& z > t.z) //craft just passed target.
					z = t.z;
				if (z == t.z)
				{
					isElevating = false;
					levelOut();
					return;
				} //if aligned to target
			} //if checkfor
			elevationAltitude = getPosition(weapon.getLockedTarget()).vDistance;
			if (!checkForAltitude)
				checkForAltitude = true;
		}

		private void playWindSound()
		{
			if (speed >= 150.0)
			{
				if (!DSound.isPlaying(windSound))
				{
					playSound(windSound, false, true);
				} //if !looping
				windSound.setFrequency(windFreqInterval());
				float v = windThreshold + (float)speed * windVolumeIncrement;
				if (v > 1.0f)
					v = 1.0f;
				windSound.setVolume(v);
			} //if speed>=150
			else
			{ //if speed <150
				stopSound(windSound);
			}
		}

		private float windFreqInterval()
		{
			return (float)speed * windFreqIncrement;
		}

		private bool isStallCondition()
		{
			// A plane on the runway can't stall, and another player's plane moves (and falls) by their updates, not here.
			if (isOnRunway || (Options.isPlayingOnline && isReceiver()))
				return false;
			if (isRealisticFlight)
				return speed < realisticStallSpeed();
			if (isAI || isOnRunway)
				return false;
			if (Math.Abs(virtualNoseAngle) >= 85 && speed < 500.0)
				return true;
			if (Math.Abs(virtualNoseAngle) > 50 && speed <= 400.0)
				return true;
			if (speed <= 120.0)
				return true;
			return false;
		}
		private bool isBankStallConditions()
		{
			// The turn rate is limited by the g the wing can pull instead.
			if (isRealisticFlight || (followsCockpit && Options.useRealisticFlight && !Options.isRacing))
				return getHorizontalSpeed() <= 50.0;
			return ((Math.Abs(bankAngle) > 80 && speed < 400.0) || getHorizontalSpeed() <= 50.0);
		}

		private bool isPartialStallCondition()
		{
			CockpitState watched = cockpit;
			if (watched != null)
				return watched.lowSpeed;
			if (isStallCondition())
				return false;
			if (isAI || isOnRunway)
				return false;
			if (isRealisticFlight)
			{
				// Warn when close to the stall speed, or when the wing can't make enough lift to hold this bank level.
				float lift = FlightModel.liftLimitG(speed, z, currentWeight(), !isLandingGearRetracted, airframe);
				return speed < realisticStallSpeed() * 1.25f
					|| (bankAngle != 0 && lift < Math.Min(FlightModel.gForBank(bankAngle), airframe.MaxG));
			}
			//if climbing too steeply and too slowly which won't produce enough lift,
			//or diving too steeply and too slowly which won't produce enough lift,
			if (Math.Abs(virtualNoseAngle) > 35 && speed <= 400.0)
				return true;
			if (Math.Abs(bankAngle) > 60 && speed < 400.0)
				return true;
			if (speed <= 300.0)
				return true;
			return false;
		}

		private void stopMessages()
		{
			if (ATCMessage != null)
				ATCMessage.stopOgg();
			if (RIOMessage != null)
				RIOMessage.stop();
			if (pilotMessage != null)
				pilotMessage.stop();
		}

		private void changeRumbleVolume()
		{
			float vol = jetRumble.getVolume();
			if (vol < engineFadeInThreshold)
				return; //still fading in.
			vol = engineFadeInThreshold + (float)speed * rumbleVolumeIncrement;
			jetRumble.setVolume(vol);
		}

		private void moveToSector()
		{
			pauseInput();
			SelfVoice.setPathTo("n");
			Interaction.stopAndMute(false);
			while (DXInput.isKeyHeldDown())
				Thread.Sleep(5);
			SelfVoice.NLS("ens.wav", false);
			String s = Common.mainGUI.receiveInput();
			if (s.Equals(""))
			{
				Interaction.resumeAndUnmute();
				resumeInput();
				return;
			}
			// Head for the middle of the sector. This used to aim at the far corner of the next sector along,
			// and refused sectors whose number started with 9 (such as c9) or 0.
			float targetX, targetY;
			if (!SectorMath.tryParseCenter(s, out targetX, out targetY))
			{
				SelfVoice.NLS("is.wav", false);
				Interaction.resumeAndUnmute();
				resumeInput();
				return;
			}
			int split = 0;
			while (Char.IsLetter(s.Trim()[split]))
				split++;
			String sec = Common.sectorToString(s.Trim().Substring(0, split).ToLowerInvariant() + "," + Int32.Parse(s.Trim().Substring(split)));
			sectorX = targetX;
			sectorY = targetY;
			direction = Degrees.GetDegreesBetween(x, y, sectorX, sectorY);
			SelfVoice.NLS("vs.wav&"
			 + sec, true, true);
			Interaction.resumeAndUnmute();
			resumeInput();
		}

		private bool navigatingToSector()
		{
			return (sectorX != -1);
		}

		/// <summary>
		/// Plays a RIO message.
		/// </summary>
		/// <param name="file">The file to play.</param>
		/// <param name="forcePlay">If true, the current RIO message will be stopped. If false, the current RIO message will continue playing and the new RIO message will be ignored.</param>
		private void playRIO(String file, bool forcePlay)
		{
			shareRadio(file, forcePlay);
			if (followsCockpit)
				return; // the pilot's game says what their RIO says
			playRIOHere(file, forcePlay);
		}

		private void playRIOHere(String file, bool forcePlay)
		{
			if (!Options.playRIO)
				return;
			if (isAI && !autoPlayTarget)
				return;
			if (!forcePlay && RIOMessage != null && DSound.isPlaying(RIOMessage))
				return; //it's already playing, don't stop it
			DSound.unloadSound(ref RIOMessage);
			RIOMessage = loadSound(file);
			playSound(RIOMessage, true, false);
		}

		private void playRIO(String file)
		{
			playRIO(file, true);
		}

		public override void save(BinaryWriter w)
		{
			base.save(w);
			w.Write(currentDistance);
			w.Write(isOnRunway);
			w.Write(speed);
			w.Write(throttlePosition);
			w.Write(missileWarnTime);
			w.Write(hasMissileWarned);
			w.Write(isLandingGearRetracted);
			w.Write(firstLaunch);
			w.Write(isLeveling);
			w.Write(played0);
			w.Write(played1);
			w.Write(played2);
			w.Write(played3);
			w.Write(played6);
			w.Write(enginesOff);
			w.Write((byte)pov);
			w.Write(m_fuelWeight);
			w.Write(playedSonicBoom);
			w.Write(callingRefueler);
			w.Write(announcedRefueler);
			w.Write(landingOnCarrier);
			w.Write(engineDamagePoints);
			w.Write(maxEngineDamagePoints);
			w.Write(gunFireCount);
			w.Write(maxGunFireCount);
			w.Write(gunWaitTime);
			w.Write(maxGunWaitTime);
			w.Write(hasNotifiedRecharge);
		}

		public override bool load()
		{
			//Player is not re-instantiated, so create a new weapon instance manually
			//since the last one was destroyed (see Common, loadGame function)
			if (!isAI)
			{
				loadSounds();
				createWeaponInstance();
			}
			if (!base.load())
				return false;
			BinaryReader r = Common.inFile;
			currentDistance = r.ReadSingle();
			isOnRunway = r.ReadBoolean();
			speed = r.ReadSingle();
			throttlePosition = r.ReadInt32();
			missileWarnTime = r.ReadInt32();
			hasMissileWarned = r.ReadBoolean();
			isLandingGearRetracted = r.ReadBoolean();
			firstLaunch = r.ReadBoolean();
			isLeveling = r.ReadBoolean();
			played0 = r.ReadBoolean();
			played1 = r.ReadBoolean();
			played2 = r.ReadBoolean();
			played3 = r.ReadBoolean();
			played6 = r.ReadBoolean();
			enginesOff = r.ReadBoolean();
			pov = (PointOfView)r.ReadByte();
			m_fuelWeight = r.ReadSingle();
			playedSonicBoom = r.ReadBoolean();
			callingRefueler = r.ReadBoolean();
			announcedRefueler = r.ReadBoolean();
			landingOnCarrier = r.ReadBoolean();
			engineDamagePoints = r.ReadInt32();
			maxEngineDamagePoints = r.ReadInt32();
			gunFireCount = r.ReadInt32();
			maxGunFireCount = r.ReadInt32();
			gunWaitTime = r.ReadInt32();
			maxGunWaitTime = r.ReadInt32();
			hasNotifiedRecharge = r.ReadBoolean();
			return true;
		}

		private void missileWarn()
		{
			if (!Mission.isSwarm || hasMissileWarned)
				return;
			missileWarnTime += Common.intervalMS;
			if (missileWarnTime / 1000 >= 60)
			{
				if (ATCMessage != null)
					ATCMessage.stopOgg();
				ATCMessage = DSound.loadOgg(soundPath + "m1-1.ogg");
				Interaction.stopAndMute(true);
				ATCMessage.play();
				while (ATCMessage.isPlaying())
					Thread.Sleep(100);
				Interaction.resumeAndUnmute();
				hasMissileWarned = true;
			}

		}

		private void rechargeNotification()
		{
			if (hasNotifiedRecharge)
				return;
			rechargeNotifyTime += Common.intervalMS;
			if (rechargeNotifyTime / 1000 >= 5)
			{
				if (ATCMessage != null)
					ATCMessage.stopOgg();
				ATCMessage = DSound.loadOgg(soundPath + "hf.ogg");
				Interaction.stopAndMute(false);
				ATCMessage.play();
				// Captain Chase's word on Julius's cooling system can be skipped with Enter, like the story's other
				// scenes (2026 forum report). A held Enter key has to be let go first, so it doesn't skip by accident.
				bool enterWasHeld = DXInput.isKeyHeldDown(Key.Return);
				while (ATCMessage.isPlaying())
				{
					bool enterHeld = DXInput.isKeyHeldDown(Key.Return);
					if (enterHeld && !enterWasHeld)
						break;
					enterWasHeld = enterHeld;
					Thread.Sleep(20);
				}
				ATCMessage.stopOgg();
				Interaction.resumeAndUnmute();
				hasNotifiedRecharge = true;
			}
		}


		private void announceNewSector()
		{
			String currentSector = Interaction.getSector(this, false);
			if (!prevSector.Equals(currentSector))
			{
				prevSector = currentSector;
				if (!SelfVoice.setPathTo("n", false))
					return;
				SelfVoice.NLS(
				 Common.sectorToString(currentSector),
				 true, true);
			} //if changed sectors
		}

		private void stopSectorNav()
		{
			sectorX = -1;
			sectorY = -1;
			playCockpitSound(lockBrokenSound, "rad2.wav");
		}

		private void turnOffEngine()
		{
			enginesOff = true;
			muteEngines();
			throttlePosition = 0;
			rpm = 0;
			throttle();
			afterBurners();
		}

		//This method will also be called by the
		//midair refueler and aircraft carrier
		//after the land scenes are done to break the lock.
		public void requestRefuel(bool refuelerRanOutOfFuel)
		{
			bool strike = strikeCanBeServiced;
			System.Diagnostics.Trace.WriteLine($"Refueler key: mode {Options.mode}, strike {strike}, on deck {onDeck}, calling {callingRefueler}, landing {landingOnCarrier}");
			if (Options.mode != Options.Modes.mission && !strike)
				return;
			if (onDeck)
				return; // being rearmed on the carrier; the launch ends the landing
			if (refuelerRanOutOfFuel)
			{
				ExtendedAudioBuffer msg = DSound.LoadSoundAlwaysLoud(DSound.SoundPath + "/rf13.wav");
				DSound.PlaySound(msg, true, false);
			}
			if (callingRefueler)
			{
				Mission.refueler.uncall();
				callingRefueler = false;
				announcedRefueler = false;
				playCockpitSound(lockBrokenSound, "rad2.wav");
				if (weapon.isValidLock()
					&& weapon.getLockedTarget().Equals(Mission.refueler))
					weapon.clearLock();
				return;
			}
			if (landingOnCarrier)
			{
				playCockpitSound(lockBrokenSound, "rad2.wav");
				weapon.clearLock();
				landingOnCarrier = false;
				landingCarrier?.abort();
				return;
			}
			if (strike)
			{
				askStrikeService();
				return;
			}
			Interaction.stopAndMute(false);
			pauseInput();
			String[] oArray = { (Mission.refuelCount < MaxRefuelCalls) ? "r.wav" : "", "ac.wav" };
			// Says how many calls are left, as the strike missions' menu does (2026 forum report).
			String[] oNames = { StoryCalls.refuelerItem(Mission.refuelCount, MaxRefuelCalls), "Land on the aircraft carrier" };
			int index = Common.returnSvOrSr(() => Common.sVGenerateMenu(null, oArray), () => Common.GenerateMenu(null, oNames), Options.menuVoiceMode);
			if (index == 0)
			{
				callingRefueler = true;
				Mission.refueler.call();
			}
			if (index == 1)
			{
				landingOnCarrier = true;
				weapon.lockIndex = Mission.carrier.id;
				Mission.carrier.playerRequestLand();
			}
			resumeInput();
			Interaction.resumeAndUnmute();
		}

		public void requestRefuel()
		{
			requestRefuel(false);
		}

		private void announceRefueler()
		{
			if (!announcedRefueler
				&& Weapons.inRange(this, Mission.refueler, weapon.radarRange))
			{
				announcedRefueler = true;
				if (Mission.refueler.message != null && DSound.isPlaying(Mission.refueler.message))
					return; //don't play anything
				if (Options.isPlayingOnline)
				{
					playLiveRadio(soundPath + "/rf11.ogg"); // online the game can't stop for it
					return;
				}
				waitTillOggDone(soundPath + "/rf11.ogg");
			}
		}

		/// <summary>Stops the game while a recording plays. Enter or Q skips it at once, any other key after 3 seconds.</summary>
		private void waitTillOggDone(String ogg)
		{
			Interaction.stopAndMute(false);
			OggBuffer o = DSound.loadOgg(ogg);
			o.play();
			SceneSkip skip = new SceneSkip();
			while (o.isPlaying() && !skip.pressed())
				Thread.Sleep(20);
			o.stopOgg();
			Interaction.resumeAndUnmute();
		}

		/*
		private void playSonicBoom()
		{
			if (!playedSonicBoom && speed <= 760.0) {
				int num = Common.getRandom(0, sonicBoom.Length - 1);
				bool playing = false;
				for (int i = 0; i < sonicBoom.Length; i++) {
					if (DSound.isPlaying(sonicBoom[i])) {
						playing = true;
						break;
					} //if playing
				} //loop

				if (!playing)
					playSound(sonicBoom[num], true, false);
				playedSonicBoom = true;
			} else if (speed > 760.0)
				playedSonicBoom = false;
		}
		*/
		private bool isInherited()
		{
			return (this is Chopper || this is JuliusAircraft);
		}

		private bool isMissionFighter()
		{
			if (isInherited())
				return false;
			// Online, only the co-op strike's own enemy jets; other players' jets are computer-flown copies here too.
			// Allied fighters are made the same way (tough, in the air).
			if (isAI && Options.groundAttackRules && (isAllied || StrikeMission.isMissionEnemy(this)))
				return true;
			return false;
		}

		public void rearm()
		{
			m_fuelWeight = m_maxFuelWeight;
			weapon.arm();
		}

		private void landOnCarrier()
		{
			if (landingOnCarrier && !onDeck
				&& successfulLanding(true) && collidesWith(landingCarrier))
			{
				z = 100f;
				if (isSender())
				{
					cloak(); //queues cloak command to send to server
					sendObjectUpdate();
				}
				if (Options.isPlayingOnline)
				{
					beginDeckStop(); // online nothing pauses: the jet waits on the deck while the game goes on
					return;
				}
				landingCarrier.landPlayer(); //method will take care of muting player, and unmuting before catapult
				if (isSender())
				{
					deCloak(); //Queues decloak command to send to server
					sendObjectUpdate();
				}
			}
		}

		private static int pilotsAtControls;

		/// <summary>
		/// True while the player is flying, also with a readout or menu open. Touch gestures mean different things in flight.
		/// </summary>
		public static bool playerIsFlying
		{
			get { return Volatile.Read(ref pilotsAtControls) > 0; }
		}

		/// <summary>
		/// Android: call after changing between tilt (which has no throttle lever) and a gamepad in flight. Gives a lever
		/// this jet's range again and lets it take over from where the throttle is now.
		/// </summary>
		/// <returns>The player's throttle, from 0 (idle) to 1 (full).</returns>
		public static double controllerChanged()
		{
			Aircraft a = playerIsFlying ? Mission.player as Aircraft : null;
			if (a == null)
				return 0;
			DXInput.setJSSliderRange(a.minThrottlePosition, a.maxThrottlePosition);
			a.lastThrottleLever = int.MinValue;
			return Math.Clamp((a.throttlePosition - a.minThrottlePosition) / (double)Math.Max(1, a.maxThrottlePosition - a.minThrottlePosition), 0, 1);
		}

		private void processInput()
		{
			Interlocked.Increment(ref pilotsAtControls);
			try
			{
				readControls();
			}
			finally
			{
				Interlocked.Decrement(ref pilotsAtControls);
			}
		}

		private void readControls()
		{
			actionsThreadRunning = true;
			KeyHelp.clear();
			AnnouncementLog.begin();
			while (!stopInput)
			{
				//Can't use isTerminate dhere since this projector will only terminate
				//after this thread stops receiving input.
				while (inputPause || Interaction.holderAt(0).haulted)
				{
					//System.Diagnostics.Trace.WriteLine("Requested pause");
					resetActions(); //clear what actions were already registered
									//System.Diagnostics.Trace.WriteLine("Reset actions for " + name);
					weapon.setStrafe(false); //stop strafe sound so it doesn't play over lock menus, etc.
											 //System.Diagnostics.Trace.WriteLine("Strafe now false");
											 //in case we have a split second case of the player pressing a key
											 //but we're supposed to stop receiving input.
					actionsThreadRunning = false;
					Thread.Sleep(10);
					if (stopInput)
						break;
				} //if want to pause input
				actionsThreadRunning = true;
				// SpinWait looks a few times, then gives the processor away, and sleeps now and then. The waits here
				// and below used Thread.Sleep(0), which keeps a whole core busy for as long as the wait lasts.
				SpinWait turn = new SpinWait();
				while (iteratingActions)
				{
					System.Diagnostics.Trace.WriteLine("Insite iterating actions condition");
					if (stopInput || inputPause)
						break; //prevent deadlock here.
							   //since pauseInput() will wait for this thread to hault, but if it gets stuck here because iteratingActions is true, there will be a deadlock.
					turn.SpinOnce();
				}
				readingInput = true;
				DXInput.updateKeyboardState();
				if (!Options.isPaused)
				{
					check(Action.exitGame, true);
					check(Action.decreaseMusicVolume);
					check(Action.increaseMusicVolume);
					check(Action.decreaseSoundVolume, true);
					check(Action.increaseSoundVolume, true);
					check(Action.decreaseVoiceVolume, true);
					check(Action.increaseVoiceVolume, true);
					if (Options.isPlayingOnline)
					{
						check(Action.chat, true);
						check(Action.whoIs, true);
						check(Action.replyPrivateMessage, true);
						check(Action.speakPing, true);
						check(Action.addBot, true);
						check(Action.removeBot, true);
						check(Action.prevMessage, true);
						check(Action.nextMessage, true);
						check(Action.copyMessage, true);
						if (waitingForHost())
						{
							startGame();
						}
					}

					if (!waitingForHost())
					{ //Only let escape process if waiting for host, so objects can clean up.
						if (throttlePosition == maxThrottlePosition)
							actionsArray.Add(Action.activateAfterburners);
						check(Action.throttleUp);
						check(Action.switchToWeapon1, true);
						check(Action.switchToWeapon2, true);
						check(Action.switchToWeapon3, true);
						check(Action.switchToWeapon4, true);
						check(Action.switchToWeapon5, true);
						check(Action.weaponsRadar, true);
						if (!isOnRunway)
						{
							check(Action.weaponsRadar, true);
							check(Action.turnLeft);
							check(Action.turnRight);
							check(Action.bankLeft);
							check(Action.bankRight);
							check(Action.levelBank, true);
							check(Action.levelNose, true);
							if (!(check(Action.leftBarrelRoll) || check(Action.rightBarrelRoll)) && inBarrelRoll)
							{
								inBarrelRoll = false;
								virtualNoseAngle = 0;
								bankAngle = 0;
								if (rollInterruptedPitch)
									barrelRollEnded = true;
							}
							check(Action.splitS, true);
							weapon.setStrafe(check(Action.fireWeapon, weapon.weaponIndex != WeaponTypes.guns) && weapon.weaponIndex == WeaponTypes.guns && !onDeck);
							check(Action.autoelevation, true);
							check(Action.sectorNav, true);
							check(Action.requestRefuel, true);
						} //If not on runway
						check(Action.brake);
						check(Action.throttleDown);
						check(Action.level, true);
						check(Action.ascend);
						check(Action.descend);
						check(Action.retractLandingGear, true);
						check(Action.registerLock, true);
						check(Action.nextTarget, true);
						check(Action.previousTarget, true);
						check(Action.nextSideFilter, true);
						check(Action.previousSideFilter, true);
						check(Action.nextKindFilter, true);
						check(Action.previousKindFilter, true);
						check(Action.switchWeapon, true);
						check(Action.activateAfterburners, true);
						check(Action.togglePointOfView, true);
					} //If !waiting for host
					  // The options menu also works on the runway while waiting for the host to start (forum request, Dec 2026).
					check(Action.optionsMenu, true);
					check(Action.squadMenu, true);
					check(Action.dispatchMenu, true);
					if (!Options.isPlayingOnline)
					{
						check(Action.saveGame, true);
						check(Action.loadGame, true);
					}
				} //if !paused
				check(Action.pauseGame, true);
				check(Action.stopSAPI, true);
				check(Action.keyHelp, true);
				check(Action.repeatAnnouncement, true);
				if (DXInput.isJSEnabled())
					foreach (Action r in KeyMap.Readouts)
						check(r, true);
				readingInput = false;
				Thread.Sleep(50);
			} //while
			readingInput = false;
			actionsThreadRunning = false;
			AnnouncementLog.end();
		}

		private void iterateActions()
		{
			SpinWait.SpinUntil(() => !readingInput);
			iteratingActions = true;
			bool continueStrafe = false;
			if (isSender() && !weapon.stoppedStrafe)
			{
				weapon.stoppedStrafe = true;
				Client.addData(Action.endStrafe, id);
			}
			int count = actionsArray.Count;
			foreach (Action action in actionsArray)
			{
				if (Options.mode == Options.Modes.training && !isAI)
					acHistory.Add(action);
				if (onDeck && isFlightControl(action))
					continue; // being rearmed on the carrier: the jet isn't flying, and its engines are quiet
				switch (action)
				{
					case Action.addBot:
						Client.addBot();
						break;

					case Action.removeBot:
						Client.removeBot();
						break;

					case Action.leftBarrelRoll:
						leftBarrelRoll();
						break;

					case Action.rightBarrelRoll:
						rightBarrelRoll();
						break;

					case Action.splitS:
						System.Diagnostics.Debug.WriteLine("Entered split s");
						splitS();
						break;

					case Action.chat:
						Client.sendChatMessage();
						break;

					case Action.copyMessage:
						Client.copyMessage();
						break;

					case Action.prevMessage:
						Client.prevMessage();
						break;

					case Action.nextMessage:
						Client.nextMessage();
						break;

					case Action.whoIs:
						Client.whoIs();
						break;

					case Action.replyPrivateMessage:
						Client.replyPrivateMessage();
						break;

					case Action.speakPing:
						Client.speakPing();
						break;

					case Action.requestRefuel:
						requestRefuel();
						while (DXInput.isKeyHeldDown(Key.Escape) || DXInput.isJSButtonHeldDown())
							Thread.Sleep(10);
						break;
					case Action.throttleUp:
						throttleUp(); //will only activate with keyboard.
						break;
					case Action.throttleDown:
						throttleDown(); //will only activate with keyboard.
						break;
					//For turn left and turn right, we send heading anyway, no need
					//to implement these on receiver end.
					case Action.turnLeft:
						turnLeft(false);
						break;
					case Action.turnRight:
						turnRight(false);
						break;
					//We send bank left and right so other players will get audible feedback.
					//IE: sound of this player's afterburners activating.
					case Action.bankLeft:
						if (followsCockpit)
							break; // the bank itself is part of the watched cockpit
						bankLeft();
						if (isSender())
							Client.addData(action, id);
						break;
					case Action.bankRight:
						if (followsCockpit)
							break;
						bankRight();
						if (isSender())
							Client.addData(action, id);
						break;
					case Action.brake:
						brake();
						brakeHeld = true;
						break;
					case Action.ascend:
						//Ascend command will be sent by takeoff()
						ascend(false);
						break;
					case Action.descend:
						descend(false);
						break;
					case Action.retractLandingGear:
						retractLandingGear();
						if (isSender())
							Client.addData(action, id);
						break;
					case Action.registerLock:
						//don't break lock if AI, otherwise we'll get a break lock break lock break lock cycle
						if (!isAI)
						{
							//Landing beacon could be null if we're playing online.
							if (weapon.isValidLock())
							{
								// Don't allow to break a lock with the landing beacon or aircraft carrier, since these locks can't be re-obtained.
								// (A strike mission's carrier is on the list all the time, so only a landing holds its lock.)
								if ((Mission.landingBeacon != null && weapon.getLockedTarget().Equals(Mission.landingBeacon)) || (landingOnCarrier && weapon.getLockedTarget().Equals(landingCarrier)))
									break;
								weapon.clearLock();
								playCockpitSound(lockBrokenSound, "rad2.wav");
							}
							else
							{
								bool gotLock = registerLock();
								while (DXInput.isKeyHeldDown(Key.Escape) || DXInput.isJSButtonHeldDown())
									Thread.Sleep(5);
								if (gotLock && isSender())
									Client.addData(Action.registerLock, id, weapon.lockIndex);
							} //if doesn't have lock
							break;
						} //if !AI
						registerLock();

						break;
					case Action.nextTarget:
					case Action.previousTarget:
						if (!isAI && stepLock(action == Action.nextTarget) && isSender())
							Client.addData(Action.registerLock, id, weapon.lockIndex);
						break;
					case Action.nextSideFilter:
					case Action.previousSideFilter:
						if (!isAI)
							cycleLockSide(action == Action.nextSideFilter);
						break;
					case Action.nextKindFilter:
					case Action.previousKindFilter:
						if (!isAI)
							cycleLockKind(action == Action.nextKindFilter);
						break;
					case Action.fireWeapon:
						if (trainer1 || trainer2 || onDeck)
							break;
						if (receivedShots.Count > 0)
						{
							// Another player's shot: fire the weapon they fired, with the projectile id their game gave it.
							String[] fireArgs = receivedShots.Dequeue().Split(',');
							weapon.nextID = id + fireArgs[1]; //weapons class should assign the given ID to the next created projectile
							switchWeapon((WeaponTypes)Convert.ToByte(fireArgs[0]));
						}
						if (weapon.weaponIndex == WeaponTypes.guns)
							continueStrafe = true;
						String weaponID = fireWeapon();
						// The computer pilots of a co-op strike can shoot at any pilot, whose own game decides whether they hit. So
						// their shots go out at once, not with the next full update up to a second later.
						if (isSender() && weaponID != null && isStrikeCraft)
							Client.addData(action, id, (byte)weapon.weaponIndex, weaponID);
						else if (isSender() && weaponID != null)
						{
							Client.addDeferred(action, id,
							 (byte)weapon.weaponIndex, weaponID);
						}
						break;
					case Action.level:
						level();
						break;
					case Action.levelBank:
						levelBank();
						break;
					case Action.levelNose:
						levelNose();
						break;
					case Action.switchWeapon:
						/* See getActions method for first implementation of this condition.
						 * We need to put the gunFire condition here since
						 * all actions are filled in one method, and then iterated in another.
						 * So, getActions may not know that we're strafing before fireWeapon()
						 * is executed for the first time with the guns.
						 * After fireWeapon is executed for the first time, getActions will take care of making sure weapons
						 * don't switch.
						 * */
						if (gunFireCount == 0)
						{
							switchWeapon();
							if (isSender())
								Client.addData(Action.switchWeapon, id);
						}
						break;
					case Action.switchToWeapon1:
						switchWeapon(weapon.getWeaponAt(0));
						break;
					case Action.switchToWeapon2:
						switchWeapon(weapon.getWeaponAt(1));
						break;
					case Action.switchToWeapon3:
						switchWeapon(weapon.getWeaponAt(2));
						break;
					case Action.switchToWeapon4:
						switchWeapon(weapon.getWeaponAt(3));
						break;
					case Action.switchToWeapon5:
						switchWeapon(weapon.getWeaponAt(4));
						break;
					case Action.activateAfterburners:
						activateAfterburners();
						if (isSender())
							Client.addData(action, id);
						break;
					case Action.autoelevation:
						autoelevation();
						break;
					case Action.sectorNav:
						if (!navigatingToSector())
							moveToSector();
						else
							stopSectorNav();
						break;
					case Action.weaponsRadar:
						weaponsRadar();
						break;
					case Action.togglePointOfView:
						togglePointOfView();
						break;
					case Action.pauseGame:
						pauseGame();
						break;
					case Action.stopSAPI:
						stopSAPI();
						break;
					case Action.keyHelp:
						speakKeyHelp();
						break;
					case Action.readSpeed: statusMode(Status.speedometer); break;
					case Action.readAltitude: statusMode(Status.altimeter); break;
					case Action.readHeading: statusMode(Status.course); break;
					case Action.readFuel: statusMode(Status.fuel); break;
					case Action.readTarget: statusMode(Status.target); break;
					case Action.readDamage: statusMode(Status.integrity); break;
					case Action.readAmmunition: statusMode(Status.ammunition); break;
					case Action.readSector: statusMode(Status.sector); break;
					case Action.readClimbRate: statusMode(Status.altitudeRate); break;
					case Action.readNoseAngle: statusMode(Status.angleOfAttack); break;
					case Action.readBankAngle: statusMode(Status.bankAngle); break;
					case Action.readTurnRate: statusMode(Status.turnRate); break;
					case Action.readDistance: statusMode(Status.distance); break;
					case Action.readObjective: statusMode(Status.missionObjective); break;
					case Action.readEngine: statusMode(Status.engineIntegrity); break;
					case Action.readPlace: statusMode(Status.rank); break;
					case Action.readLap: statusMode(Status.lap); break;
					case Action.repeatAnnouncement:
						// In the tutorial the first press repeats the instruction (AircraftTutorial.cs).
						if (!(TDV.Tutorial.TutorialSession.active && Options.mode == Options.Modes.training && !isAI && tutorialRepeatKey()))
							repeatAnnouncement();
						break;
					case Action.decreaseMusicVolume:
						Common.decreaseMusicVolume();
						break;
					case Action.increaseMusicVolume:
						Common.increaseMusicVolume();
						break;
					case Action.increaseSoundVolume:
						Common.increaseSoundVolume();
						break;
					case Action.decreaseSoundVolume:
						Common.decreaseSoundVolume();
						break;
					case Action.increaseVoiceVolume:
						Common.increaseVoiceVolume();
						break;
					case Action.decreaseVoiceVolume:
						Common.decreaseVoiceVolume();
						break;
					case Action.optionsMenu:
						if (TDV.Tutorial.TutorialSession.active && Options.mode == Options.Modes.training)
							tutorialMenu();
						else
							optionsMenu();
						while (DXInput.isKeyHeldDown(Key.Escape) || DXInput.isJSButtonHeldDown())
							Thread.Sleep(10);
						break;
					case Action.squadMenu:
						commandMenu(false);
						break;
					case Action.dispatchMenu:
						commandMenu(true);
						break;
					case Action.saveGame:
						saveKey();
						break;
					case Action.loadGame:
						loadKey();
						break;
					case Action.exitGame:
						exitGame();
						break;
					case Action.endStrafe: //Action only exists in online play
						weapon.setStrafe(false);
						break;
				} //switch
				if (count != actionsArray.Count)
					break; //We've issued a terminate input command
			} //for

			//continueStrafe will be honored if this is an AI craft in offline play, or if this
			//is a bot in online play and this is the actual copy of the bot.
			// A co-op strike's choppers and fighters are flown by this game too (flownHere); their gun loop never
			// stopped once they had fired, so it played until the player died (forum report, Dec 2026).
			if (!continueStrafe && ((!Options.isPlayingOnline && isAI) || isBot() || flownHere()))
				weapon.setStrafe(false);
			if (!isAI)
				autoLevelTick();
			if (isStrikeCraft && isSender())
				shareLock();
			sendObjectUpdate();
			sendCockpit();
			// The player's actions are cleared here, while the input thread still waits, rather than after this returns.
			// When an action held the game thread (speech that waits for a key, such as the lock filter names), the input
			// thread was spinning, read the key that cut the speech off the moment this flag dropped, and the clear that
			// followed threw that key away: the speech stopped but the filter didn't move (forum report, Dec 2026).
			if (!isAI)
				resetActions();
			iteratingActions = false;
		}

		/// <summary>Game ticks since the bank keys (or a barrel roll) were last held, and since the nose keys were.</summary>
		private int ticksSinceBankKey, ticksSinceNoseKey;

		/// <summary>
		/// The Auto-level setting: once the player has let go of the bank keys, eases the wings back to level, and once
		/// they've let go of the nose keys, eases the nose back to level (see <see cref="AutoLevel"/>). Runs once a game
		/// tick for the player's own jet. Left out in training and the tutorial (their lessons teach holding a bank
		/// and levelling with the level key), with a stick or gamepad (those centre already), and while the game itself
		/// is flying a manoeuvre: levelling, split-S, barrel roll, auto-elevation, or still on the runway.
		/// </summary>
		private void autoLevelTick()
		{
			bool bankHeld = actionsArray.Contains(Action.bankLeft) || actionsArray.Contains(Action.bankRight)
				|| actionsArray.Contains(Action.leftBarrelRoll) || actionsArray.Contains(Action.rightBarrelRoll);
			bool noseHeld = actionsArray.Contains(Action.ascend) || actionsArray.Contains(Action.descend)
				|| actionsArray.Contains(Action.leftBarrelRoll) || actionsArray.Contains(Action.rightBarrelRoll)
				|| actionsArray.Contains(Action.splitS);
			ticksSinceBankKey = bankHeld ? 0 : Math.Min(ticksSinceBankKey + 1, 1000);
			ticksSinceNoseKey = noseHeld ? 0 : Math.Min(ticksSinceNoseKey + 1, 1000);

			if (!Options.autoLevel || autoPlayTarget || Options.mode == Options.Modes.training || DXInput.isJSEnabled())
				return;
			if (isOnRunway || isLeveling || inSplitS || inBarrelRoll || isElevating)
				return;
			if (ticksSinceBankKey >= AutoLevel.TicksBeforeEasing && bankAngle != 0)
				bankAngle = AutoLevel.easeBank(bankAngle);
			if (ticksSinceNoseKey >= AutoLevel.TicksBeforeEasing && virtualNoseAngle != 0)
			{
				bool inverted = facingState == FacingState.inverted;
				// A rising nose angle is a pull when upright and a push when inverted, as with the keys and the stick.
				virtualNoseAngle = AutoLevel.easeNose(virtualNoseAngle, up => canPitch(up ? !inverted : inverted));
			}
		}

		private void soundLowFuelAlarm()
		{
			if (m_fuelWeight > 1000.0)
			{
				if (DSound.isPlaying(lowFuelAlarm))
					stopSound(lowFuelAlarm);
				return;
			}
			if (!DSound.isPlaying(lowFuelAlarm))
				playSound(lowFuelAlarm, false, true);
		}

		protected override void useFuel()
		{
			// We aren't told another player's fuel, or when they refuel, so our copy of their jet doesn't burn any. It used
			// to run dry on long flights, with a false low fuel alarm for anyone watching.
			if (isReceiver())
				return;
			if (isAllied && m_fuelWeight <= m_maxFuelWeight * 0.3f)
				return; // allies get lighter as they fly, but never run dry
						// Two fighter engines in full afterburner burn about 90,000 pounds an hour (25 a second).
						// This used to be 10 pounds every tick, four times that.
			if (afterburnersActive)
				m_fuelWeight -= 25f * Common.interval;

			base.useFuel();
		}

		private void startInput()
		{
			stopInput = false;
			inputThread.Start();
		}

		private void resumeInput()
		{
			inputPause = false;
		}

		private void terminateInput()
		{
			stopInput = true;
			SpinWait.SpinUntil(() => !actionsThreadRunning);
			resetActions();
			weapon.setStrafe(false);
		}

		private void pauseInput()
		{
			inputPause = true;
			SpinWait.SpinUntil(() => !actionsThreadRunning);
		}

		private bool isAboveIsland()
		{
			return (x >= 110.0
				&& x <= 310.0
				&& y >= 110.0
				&& y <= 310.0);
		}

		private bool isAboveOcean()
		{
			return !isAboveIsland();
		}

		public void restartEngine(bool initSpeed)
		{
			if (!enginesOff)
				return;
			if (initSpeed)
				speed = 450f;
			enginesOff = false;
			throttleDown();
		}

		public void catapult()
		{
			playCockpitSound(catapultSound, "m1.wav");
			z = 1000f;
			restartEngine(true);
			throttlePosition = 1;
			throttleDown();
			virtualNoseAngle = 10;
		}

		private void playFinalOgg(String file)
		{
			Interaction.muteAllObjects(true); //Weapons will mute and clear themselves, so we just need to mute regular objects.
											  // One press skips the message and the explosion under it.
			if (Common.playUntilSkipped(file))
				stopDeathSounds();
		}

		/// <summary>Set while the player's own explosion or crash plays offline, for Enter or Q to skip it.</summary>
		private SceneSkip deathSkip;

		private void watchForDeathSkip()
		{
			if (!isAI && !Options.isPlayingOnline)
				deathSkip = new SceneSkip(false);
		}

		/// <summary>Stops the player's explosion if they are pressing Enter or Q. Returns true if it was skipped.</summary>
		private bool skippingDeath()
		{
			if (deathSkip == null || !deathSkip.pressed())
				return false;
			stopDeathSounds();
			return true;
		}

		private void stopDeathSounds()
		{
			explodeSound?.stop();
			destroyed?.stop();
			Interaction.stopReadingDestroyed();
		}

		public void restoreDamage(int restorationAmount)
		{
			if (restorationAmount == 0
				|| damage + restorationAmount > maxDamagePoints)
			{
				damage = maxDamagePoints;
				return;
			}
			damage += restorationAmount;
		}

		private bool tickDemoTimer()
		{
			if (Mission.isMission && Options.isDemo)
			{
				totalTime += Common.intervalMS;
				if (totalTime / 60000 >= 15 || Mission.missionNumber == Mission.Stage.aboveIsland)
				{
					endDemo();
					return true;
				}
			}
			return false;
		}

		private void exitGame()
		{
			System.Diagnostics.Trace.WriteLine("entered exit game");
			pauseInput();
			Interaction.stopAndMute(false);
			int conf = Common.returnSvOrSr(() => Common.sVGenerateMenu("q.wav", new String[] { "kd3.wav", "kd4.wav" }), () => Common.GenerateMenu("Do you really want to quit the game?", new string[] { "No", "Yes" }), Options.menuVoiceMode);
			if (conf == 1)
			{
				hit(0, Interaction.Cause.quitGame);
				Interaction.resumeWeapons();
				return;
			}
			Interaction.resumeAndUnmute();
			resumeInput();
		}

		public void endDemo()
		{
			hit(0, Interaction.Cause.demoExpired);
		}

		private void refuelCommands()
		{
			if (Mission.refueler.isConnecting
				&& Weapons.inRange(this,
				Mission.refueler,
				Mission.refueler.connectRange))
			{
				connectToRefueler(); // online it happens live, without the story's pause
				return; //don't fall through
			}
			if (!Mission.refueler.isConnecting
				&& Weapons.inRange(this,
				Mission.refueler,
				Mission.refueler.startConnectManeuverRange))
				Mission.refueler.connectManeuver();
		}

		public override void revive()
		{
			base.revive();
			firstMove = true;
			showInList = true;
		}

		public void revive(float x, float y)
		{
			revive();
			this.x = x;
			this.y = y;
			z = Mission.player.z -
				((Common.getRandom(1, 2) == 1) ? -3000 : 1000);
			//Either 3000 feet above player or 1000 feet below.
			if (z < 1000f)
				z = 1000f;
			if (z > 50000f)
				z = 45000f;
		}

		private void startFighterSwarm()
		{
			if (!Mission.hasSentAircraft
				&& Mission.missionNumber == Mission.Stage.powerPlant
				&& x >= 210.0)
			{
				if (ATCMessage != null)
					ATCMessage.stopOgg();
				ATCMessage = DSound.loadOgg(DSound.SoundPath + "/co1.ogg");
				Interaction.stopAndMute(false);
				ATCMessage.play();
				long mark = Environment.TickCount;
				while (ATCMessage.isPlaying())
				{
					if ((Environment.TickCount - mark) / 1000 >= 3 && (DXInput.isKeyHeldDown() || DXInput.isJSButtonHeldDown()))
						break;
					Thread.Sleep(10);
				}
				ATCMessage.stopOgg();
				Interaction.resumeAndUnmute();
				for (int i = 3; i <= 6; i++)
					Mission.createNewFighter(i, 15);
				Mission.hasSentAircraft = true;
			} //if hasn't sent swarm aircraft
		}

		private void randomAttack()
		{
			if (!Mission.hasAnnouncedFighters && Mission.attackCounter / 1000 >= 270)
			{
				Mission.hasAnnouncedFighters = true;
				if (ATCMessage != null)
					ATCMessage.stopOgg();
				ATCMessage = DSound.loadOgg(DSound.SoundPath + "/co2.ogg");
				ATCMessage.play();
				return;
			}
			if (Mission.attackCounter / 1000 >= 300)
			{
				Mission.attackCounter = 0;
				Mission.hasAnnouncedFighters = false;
				int numFighters = Common.getRandom(1, 2);
				for (int i = 1; i <= numFighters; i++)
					Mission.createNewFighter(Common.getRandom(1, 6), 15);
			} //if time to attack
		}

		private void fireCruiseMissile()
		{
			if (cruiseFire / 1000 >= 30)
			{
				int fire = Common.getRandom(1, 3);
				if (fire == 1)
				{
					cruiseFire = 0;
					return;
				}
				cruiseFire = -1;
				if (isReceiver())
					return; // the game that flies it fires, and says so
				switchWeapon(WeaponTypes.laserCannonSystem);
				String shot = fireWeapon();
				if (isStrikeCraft && isSender() && shot != null)
					Client.addData(Action.fireWeapon, id, (byte)weapon.weaponIndex, shot);
			}
		}

		//Checks whether AI should turn on its afterburners
		private bool conditionForAfterburners()
		{
			if (usesRealisticPilot() && !(Options.isPracticeRange && !autoPlayTarget))
				return pilotWantsAfterburner;
			if (this is Chopper) //Choppers dont' have afterburners
				return false;
			if (allySteers) // an ally flying its orders, not fighting
				return pilotWantsAfterburner;
			// With realistic flight a computer racer that has been slowed right down (a hit in a race takes speed away)
			// lights the afterburner to get flying speed back, as the combat pilots in ComputerPilot do.
			if (isAI && isRealisticFlight && m_jet.HasAfterburner && speed < realisticStallSpeed() * 1.5f)
				return true;
			if (!weapon.isValidLock())
				return false;
			float distance = getPosition(weapon.getLockedTarget()).distance;
			if (distance >= 8f)
				return true;
			else
				return false;
		}

		private void setEngineDamagePoints(int v)
		{
			engineDamagePoints = v;
			maxEngineDamagePoints = v;
		}

		private bool damageEngine()
		{
			if (z > 50000.0)
				engineDamagePoints -= 2;

			if (!RIOEngineWarned && getEngineDamagePercent() <= 50)
			{
				playRIO(soundPath + "hd.wav");
				RIOEngineWarned = true;
			}
			if (engineDamagePoints < 0)
				engineDamagePoints = 0;
			if (engineDamagePoints == 0)
				return true;
			else
				return false;
		}

		private void repairEngine()
		{
			if (engineDamagePoints < maxEngineDamagePoints && z < 50000.0)
			{
				engineDamagePoints++;
				if (engineDamagePoints > maxEngineDamagePoints)
					engineDamagePoints = maxEngineDamagePoints;
				if (!RIOEngineWarned && getEngineDamagePercent() > 50)
					RIOEngineWarned = false;
			} //if repairing engine
		}

		public override void brake()
		{
			if (isRealisticFlight)
				speedBrakeTicks = 5; // Open the speed brake for half a second; its drag slows the jet.
			else
				base.brake();
			isBraking = true;
			brakeTick = 1;
		}

		/// <summary>
		/// True if this jet is in the air and flying by the realistic flight model ("Realistic flight" is on, or was
		/// picked for this training). The player's jet and computer jets both use it, but not choppers. Online, each
		/// player's own game flies their jet, so a copy of someone else's jet here (a receiver) is never simulated.
		/// The first two training jets are moved into place by the lesson rather than flown, so they don't use it.
		/// </summary>
		private bool isRealisticFlight
		{
			get { return !isOnRunway && Options.useRealisticFlight && !(this is Chopper) && !isReceiver() && !trainer1 && !trainer2; }
		}

		private Jet m_jet = Jets.Original;

		/// <summary>This jet's type. Computer jets are always the original jet; the player's comes from the jet menu,
		/// and another player's online copy from what the server says they fly.</summary>
		public Jet jet
		{
			get { return m_jet; }
		}

		/// <summary>
		/// Online: true once the server has said which jet this pilot flies (cmd_jetType). Stays false for bots, the
		/// game's own jets and on servers that don't pass jets on, so those names are said without a jet.
		/// </summary>
		public volatile bool jetAnnounced;

		/// <summary>The jet to say with this pilot's name, or null to say the name alone.</summary>
		public Jet announcedJet
		{
			get { return jetAnnounced ? m_jet : null; }
		}

		/// <summary>The realistic flight numbers for this jet type.</summary>
		private Airframe airframe
		{
			get { return m_jet.Airframe; }
		}

		/// <summary>
		/// Makes this jet a given type: toughness, acceleration and engine pitch at once, and weapons from the next rearm
		/// (createWeaponInstance or landing). Damage taken so far is kept in proportion.
		/// </summary>
		public void applyJet(Jet j)
		{
			if (j == null)
				j = Jets.Original;
			Jet old = m_jet;
			m_jet = j;
			if (old == j)
			{
				if (j.isOriginal)
					return;
			}
			else
			{
				int max = (int)Math.Round(maxDamagePoints / old.Toughness * j.Toughness);
				if (max < 1)
					max = 1;
				if (damage >= maxDamagePoints)
					setDamagePoints(max);
				else
				{
					damage = (int)Math.Round((double)damage * max / Math.Max(1, maxDamagePoints));
					maxDamagePoints = max;
				}
			}
			accelerationSpeed = j.ClassicAcceleration;
			if (!j.HasAfterburner && afterburnersActive)
				deactivateAfterburners();
			if (engine != null)
				engine.setFrequency(freqInterval());
			if (old.RumbleSemitones != j.RumbleSemitones)
				jetRumble?.setFrequency(j.RumbleSemitones);
		}

		/// <summary>True for a strike mission's heavy bomber.</summary>
		public bool isBomber
		{
			get { return m_jet == Jets.HeavyBomber; }
		}

		/// <summary>The fastest the landing gear may be lowered or flown with realistic flight, in mph (about 300 knots).</summary>
		public const float GearSpeedLimit = 345f;

		/// <summary>The jet's weight right now: empty jet, fuel and weapons, in pounds.</summary>
		private float currentWeight()
		{
			return airframe.weight(getFuelWeight() + getWeight());
		}

		private float realisticStallSpeed()
		{
			return FlightModel.stallSpeed(z, currentWeight(), !isLandingGearRetracted, airframe);
		}

		/// <summary>
		/// Realistic flight: works out the new airspeed from thrust, drag, gravity along the flight path and the g being pulled.
		/// </summary>
		private void realisticSpeedStep()
		{
			bool gearDown = !isLandingGearRetracted;
			float weight = currentWeight();
			afterburnerSeconds = afterburnersActive ? afterburnerSeconds + Common.interval : 0f;
			float available = FlightModel.availableG(speed, z, weight, gearDown, airframe);
			float g = 1f;
			if (bankAngle != 0)
				g = Math.Min(FlightModel.gForBank(bankAngle), available);
			if (rollState == RollState.loop)
				g = available;
			float thrust = FlightModel.thrust(engineSpeed, afterburnerSeconds, enginesOff || outOfFuel(), speed, z, airframe);
			float pitch = virtualNoseAngle;
			if (isAI)
			{
				// Computer jets change altitude directly, so work out their climb angle from how far they rose this tick.
				float forward = Common.convertToFeet(Common.convertToTickDistance(speed));
				float dz = float.IsNaN(lastRealisticZ) ? 0f : z - lastRealisticZ;
				pitch = forward > 1f ? (float)(Math.Atan2(dz, forward) * 180.0 / Math.PI) : 0f;
			}
			lastRealisticZ = z;
			speed = FlightModel.step(speed, z, pitch, weight, Math.Max(g, 0f), thrust, gearDown, speedBrakeTicks > 0, Common.interval, airframe);
			if (speed > maxSpeed)
				speed = maxSpeed;
			if (speedBrakeTicks > 0)
				speedBrakeTicks--;
			// The nose can only move as fast as the g the wing can pull allows: quick at fighting speed,
			// sluggish when slow. Pulling up works against gravity; pushing over is limited to -3 g.
			float v = Math.Max(speed, 50f) * FlightModel.MphToFps;
			float upRate = FlightModel.Gravity * Math.Max(available - 1f, 0.1f) / v;
			float downRate = FlightModel.Gravity * (Math.Min(available, 3f) + 1f) / v;
			pitchUpBudget = Math.Min(pitchUpBudget + (float)(upRate * 180.0 / Math.PI) * Common.interval, 4f);
			pitchDownBudget = Math.Min(pitchDownBudget + (float)(downRate * 180.0 / Math.PI) * Common.interval, 4f);
		}

		/// <summary>
		/// Realistic flight: true if the nose may move 2 more degrees up (or down) right now, and uses up that much of the
		/// pitch rate built up since the last move. Always true with classic handling.
		/// </summary>
		private bool canPitch(bool up)
		{
			if (!isRealisticFlight)
				return true;
			if (up)
			{
				if (pitchUpBudget < 2f)
					return false;
				pitchUpBudget -= 2f;
			}
			else
			{
				if (pitchDownBudget < 2f)
					return false;
				pitchDownBudget -= 2f;
			}
			return true;
		}

		/// <summary>
		/// Sets the nose angle from the joystick. With realistic flight the nose moves toward the stick
		/// position only as fast as the jet can pitch.
		/// </summary>
		private void setNoseFromJoystick()
		{
			int target = DXInput.JSYAxis() * (facingState == FacingState.inverted ? -10 : 10);
			// Pulling back in a bank tightens the turn (see getRateOfTurn), so only part of the pull raises the nose.
			if (target > 0 && stickPullsIntoTurn())
				target = (int)Math.Round(target * StickBank.pullClimbShare(bankAngle));
			if (!isRealisticFlight)
			{
				virtualNoseAngle = target;
				return;
			}
			bool inverted = facingState == FacingState.inverted;
			while (target > virtualNoseAngle && canPitch(!inverted))
				virtualNoseAngle = Math.Min(target, virtualNoseAngle + 2);
			while (target < virtualNoseAngle && canPitch(inverted))
				virtualNoseAngle = Math.Max(target, virtualNoseAngle - 2);
			noseFollowsStick = virtualNoseAngle != target;
		}

		public override void increaseNoseAngle()
		{
			// Raising the nose while upside down means pushing on the stick, so it is limited like pushing over.
			if (canPitch(facingState != FacingState.inverted))
				base.increaseNoseAngle();
		}

		public override void decreaseNoseAngle()
		{
			if (canPitch(facingState == FacingState.inverted))
				base.decreaseNoseAngle();
		}

		/// <summary>
		/// How long a roll or loop takes before the jet flips. Classic handling: one second for everything.
		/// Realistic flight: rolls stay at one second (close to a real fighter's roll rate), but pulling out of
		/// a vertical dive takes as long as the g the jet can pull allows.
		/// </summary>
		private int rollMilliseconds()
		{
			if (!isRealisticFlight || rollState != RollState.loop)
				return 1000;
			float g = FlightModel.availableG(speed, z, currentWeight(), !isLandingGearRetracted, airframe) - 1f; // gravity works against the pull-out
			return (int)(FlightModel.quarterLoopSeconds(speed, g) * 1000f);
		}

		public override void hit(bool lts)
		{
			if (!isAI || autoPlayTarget)
			{
				playCockpitSound(ltsHit, "ca1-1.wav");
				playRIO(soundPath + "he41.wav", false);
			}
		}

		public void announceRecharging()
		{
			int x = Common.getRandom(1, 2);
			if (x == 1)
			{
				if (ATCMessage != null)
					ATCMessage.stopOgg();
				ATCMessage = DSound.loadOgg(DSound.SoundPath + "/hg1.ogg");
				ATCMessage.play();
			}
			else  //if RIO
				playRIO(soundPath + "hg2.wav", true);
		}

		public void announceDoneCharging()
		{
			int x = Common.getRandom(1, 2);
			if (x == 1)
			{
				if (ATCMessage != null)
					ATCMessage.stopOgg();
				ATCMessage = DSound.loadOgg(DSound.SoundPath + "/hh1.ogg");
				ATCMessage.play();
			}
			else
				playRIO(soundPath + "hh" + Common.getRandom(2, 3) + ".wav", true);
		}

		//sets number of rounds aircraft should fire when strafing gun
		protected void setStrafeTime(int strafeRounds, int waitSeconds)
		{
			maxGunFireCount = strafeRounds;
			maxGunWaitTime = waitSeconds;
		}

		private void tickGunWaitTimer()
		{
			if (gunWaitTime > 0)
			{
				gunWaitTime += Common.intervalMS;
				if (gunWaitTime / 1000 >= pilot.gunWaitSeconds(maxGunWaitTime))
					gunWaitTime = 0;
			}
		}

		public void notifyOf(Notifications n, bool inRange)
		{
			if (inRange)
			{
				if (n == Notifications.strafe)
					playRIO(soundPath + "he1" + Common.getRandom(1, 2) + ".wav", false);
				else if (n == Notifications.missileLaunch)
					playRIO(soundPath + "he2" + Common.getRandom(1, 2) + ".wav", false);
			}
		}

		/// <summary>
		/// Receives data from the server. This method will then parse the data and
		/// change this object's state accordingly.
		/// </summary>
		private void receiveData()
		{
			if (isAI)
				resetActions();
			lock (dataLocker)
			{
				if (queue.BaseStream.Length == 0) //we have no commands from the server
					return;
				Client.Fields uC; //current field, such as 2 for damage.
				System.Diagnostics.Trace.WriteLine(name + " received data");
				try
				{
					while (queue.BaseStream.Length > queue.BaseStream.Position)
					{
						System.Diagnostics.Trace.WriteLine("Positions: " + queue.BaseStream.Position + ", " + queue.BaseStream.Length);

						//See plans/objects.txt for information on each field.
						int maxArgs = queue.ReadInt16();
						System.Diagnostics.Trace.WriteLine(maxArgs);
						for (int numArgs = 1; numArgs <= maxArgs; numArgs++)
						{
							uC = (Client.Fields)queue.ReadByte();
							System.Diagnostics.Trace.WriteLine(uC);
							switch (uC)
							{
								case Client.Fields.damage:
									damage = queue.ReadInt32();
									break;
								case Client.Fields.direction:
									direction = queue.ReadInt32();
									break;
								case Client.Fields.x:
									{
										float sentX = queue.ReadSingle();
										// Every pilot's own jet waits at the same spot, so before the host starts, copies of the other
										// jets keep their own place beside us and their engines are heard spread across the runway in
										// stereo (forum request, Dec 2026). They move to where they really are once the game starts.
										if (!holdsWaitingSpot())
											x = sentX;
										break;
									}
								case Client.Fields.y:
									{
										float sentY = queue.ReadSingle();
										if (!holdsWaitingSpot())
											y = sentY;
										break;
									}
								case Client.Fields.z:
									z = queue.ReadSingle();
									break;
								case Client.Fields.speed:
									speed = queue.ReadSingle();
									break;
								case Client.Fields.throttlePosition:
									throttlePosition = queue.ReadInt32();
									break;
								case Client.Fields.isOnRunway:
									isOnRunway = queue.ReadBoolean();
									break;
								case Client.Fields.afterburnersActive:
									afterburnersActive = queue.ReadBoolean();
									break;
								case Client.Fields.cloakStatus:
									setCloakStatus(queue.ReadBoolean());
									break;
							} //switch
						} //each attribute

						//Next, we have custom attributes.
						//This is array of attributes in form c:co, args[arg1, arg2,  etc.]
						if ((maxArgs = queue.ReadInt16()) == 0)
							continue; //didn't pass any custom attributes.
						System.Diagnostics.Trace.WriteLine("Custom arg size " + maxArgs);
						Action a;
						for (int numArgs = 1; numArgs <= maxArgs; numArgs++)
						{
							a = (Action)queue.ReadByte();
							System.Diagnostics.Trace.WriteLine(a);
							if (a != Action.registerLock && a != Action.fireWeapon)
								actionsArray.Add(a);
							else
							{
								if (a == Action.registerLock)
								{
									//If multiple locks occurred in one chunk, execute them in order
									if (lockTag == null)
										lockTag = "";
									lockTag += queue.ReadString() + ".";
								}
								if (a == Action.fireWeapon)
								{
									/* If we got multiple fire actions in one data chunk,
									 * make sure they're only executed every tick.
									 * This way, the duplicate stays in sync with the player.
									 * */
									if (fireTag == null)
										fireTag = "";
									fireTag += queue.ReadByte() + "," + queue.ReadString() + ".";
									shotsArrived = true;
								} //if fire tag
							} //if we have parameters
						} //every command
					} //for index = 0
				}
				catch (Exception e) when (e is EndOfStreamException || e is IOException || e is ArgumentException || e is FormatException)
				{
					// A cut-short or made-up update from another player is dropped; it must not end this player's game.
					Common.logError(e, "Ignored a malformed update for " + name + ".");
				}
				stream.Position = 0;
				stream.SetLength(0);
			} //lock
		}

		/* Gets the next token in a parameter list.
		 * For instance, if multiple lock commands occur in one instance, the tags of
		 * theobjects which should be locked will be separated by a '.'.
		 * This method will return the next tag, so each tag can be crawled through.
		 * */
		private string getNextParameterToken(ref String args)
		{
			if (args == null)
				return null;
			String[] argList = args.Split(new char[] { '.' }, StringSplitOptions.RemoveEmptyEntries);
			args = "";
			String result = argList[0];
			for (int i = 1; i < argList.Length; i++)
				args += argList[i] + ".";
			if (argList.Length == 1)
				args = null; //There are no more tokens.
			return result;
		}

		public void createWeaponInstance()
		{
			if (!isInherited())
			{ //chopper will consruct own weapon
				weapon = new Weapons(this,
				 WeaponTypes.guns, WeaponTypes.missile,
				 WeaponTypes.laserCannonSystem, WeaponTypes.cruiseMissile);
				if ((!isAI) || autoPlayTarget)
				{
					weapon.strike += strike;
					weapon.destroy += destroy;
					weapon.addValidIndex(WeaponTypes.missileInterceptor);
				}
			} //if !inherited
		}


		private void weaponsRadar()
		{
			List<Projector> w = null;
			string[] menuStr = null;
			String name = "";
			if ((w = Interaction.getProjectiles(this)) != null)
			{
				menuStr = new String[w.Count];
				for (int i = 0; i < w.Count; i++)
				{
					if (w[i] is CruiseMissile)
						name = Common.returnSvOrSr(() => "wcm.wav", () => "Cruise Missile", Options.menuVoiceMode);
					else
						name = Common.returnSvOrSr(() => "wm.wav", () => "Missile", Options.menuVoiceMode);
					menuStr[i] = name + Common.returnSvOrSr(() => "&" + getPosition(w[i]).ToString(), () =>
					{
						RelativePosition p = getPosition(w[i]);
						p.sapiMode = true;
						return p.ToString();
					}, Options.menuVoiceMode);
				} //for
				pauseInput();
				Interaction.stopAndMute(false);
				Common.executeSvOrSr(() => Common.sVGenerateMenu(null, menuStr, 0, "n"), () => Common.GenerateMenu(null, menuStr, 0), Options.menuVoiceMode);
				Interaction.resumeAndUnmute();
				resumeInput();
			} //if have projectiles
		}

		/// <summary>Runs a status key (F1 to F5, with or without Shift or Alt) and notes it for key help.</summary>
		private bool statusKey(String keyName, String what, Status s)
		{
			KeyHelp.record("status " + keyName, () => keyName + ": say the " + what);
			return statusMode(s, SapiSpeech.SpeakFlag.none);
		}

		private void executeStatusCommand()
		{
			if (waitingForHost())
				return; //No status commands when game hasn't started.
			bool e = false, t = false;
			// For the f1..fn keys, we set flags to none so that the SAPISpeech API won't wait for the screen-reader to finish speaking.
			// This is necessary for us to enter the code to mute the game, where we end up waiting ourselves until the screen-reader finishes.
			if (DXInput.IsShift())
			{
				if (DXInput.isFirstPress(Key.F1, false))
					e = statusKey("Shift+F1", "sector", Status.sector);
				else if (DXInput.isFirstPress(Key.F2, false))
					e = statusKey("Shift+F2", "race lap", Status.lap);
				else if (DXInput.isFirstPress(Key.F3, false))
					e = statusKey("Shift+F3", "distance flown", Status.distance);
				else if (DXInput.isFirstPress(Key.F4, false))
					e = statusKey("Shift+F4", "heading", Status.course);
				else if (DXInput.isFirstPress(Key.F5, false))
					e = statusKey("Shift+F5", "locked target's health", Status.targetIntegrity);
			}
			else if (DXInput.IsAlt())
			{
				if (DXInput.isFirstPress(Key.F1, false))
					e = statusKey("Alt+F1", "fuel", Status.fuel);
				else if (DXInput.isFirstPress(Key.F2, false))
					e = statusKey("Alt+F2", "ammunition", Status.ammunition);
				else if (DXInput.isFirstPress(Key.F3, false))
					e = statusKey("Alt+F3", "race position", Status.rank);
				else if (DXInput.isFirstPress(Key.F5, false))
					e = statusKey("Alt+F5", "engine health", Status.engineIntegrity);
			}
			else
			{
				if (DXInput.isFirstPress(Key.F1, false))
					e = statusKey("F1", "locked target's position and distance", Status.target);
				else if (DXInput.isFirstPress(Key.F2, false))
					e = statusKey("F2", "speed", Status.speedometer);
				else if (DXInput.isFirstPress(Key.F3, false))
					e = statusKey("F3", "altitude", Status.altimeter);
				else if (DXInput.isFirstPress(Key.F4, false))
					e = statusKey("F4", "angle of attack", Status.angleOfAttack);
				else if (DXInput.isFirstPress(Key.F5, false))
					e = statusKey("F5", "health of your jet", Status.integrity);
				else if (DXInput.isFirstPress(Key.Equals, false))
					e = statusKey("Equals", "position and distance of your nearest ally", Status.nearestAlly);
				else if (DXInput.isKeyHeldDown(Key.Tab, false))
				{
					t = executeTABStatusCommand();
					if (!t)
					{
						// A letter with nothing to say (O before the story's first objective) would otherwise reach the game
						// while it's still held, and O opened the in-flight options.
						while (DXInput.isKeyHeldDown() && !readoutOver())
							Thread.Sleep(5);
						Interaction.resumeAndUnmute();
						resumeInput();
						return;
					}

				}
			} //if not alt or shift

			if (e)
			{
				pauseInput();
				Interaction.stopAndMute(false);
			}
			if (e || t)
			{
				while (DXInput.isKeyHeldDown() && !readoutOver())
					Thread.Sleep(0);
				while (Common.returnSvOrSr(() => SelfVoice.isThreadRunning(), () => SapiSpeech.isSpeaking(), Options.statusVoiceMode))
				{
					if (DXInput.isKeyHeldDown() || DXInput.isJSButtonHeldDown() || readoutOver())
						break;
					Thread.Sleep(5);
				}
				SelfVoice.purge(true);
				Interaction.resumeAndUnmute();
				resumeInput();
			} //if status command
		}

		private bool executeTABStatusCommand()
		{
			if (DXInput.isKeyHeldDown(Key.Tab))
			{
				Key k = Key.Unknown;
				bool target = false; //true if wants opponent's info
				pauseInput();
				Interaction.stopAndMute(false);
				while (DXInput.isKeyHeldDown() && !readoutOver())
					Thread.Sleep(5);
				Common.executeSvOrSr(() =>
				{
					SelfVoice.setPathTo("n");
					SelfVoice.NLS("st.wav", true, true);
				}, () =>
				{
					SapiSpeech.purge();
					SapiSpeech.speak("Status");
				}, Options.statusVoiceMode);
				while (DXInput.isKeyHeldDown(Key.Tab))
					Thread.Sleep(5);
				while ((k = DXInput.getKeyPressed()) == Key.Unknown && !readoutOver())
					Thread.Sleep(0);
				if (DXInput.isKeyHeldDown(Key.Tab))
				{
					if (!weapon.isValidLock())
					{
						//Make sure we don't fall through to another status mode issueance.
						while (DXInput.isKeyHeldDown(Key.Tab))
							Thread.Sleep(5);
						return false;
					}
					Common.executeSvOrSr(() =>
					{
						SelfVoice.NLS(Common.recordedNameOf(weapon.getLockedTarget()), true, true);
					}, () =>
					{
						SapiSpeech.speak(Common.spokenNameOf(weapon.getLockedTarget()));
					}, (Options.isPlayingOnline) ? Options.VoiceModes.screenReader : Options.statusVoiceMode);
					target = true;
					while (DXInput.isKeyHeldDown(Key.Tab))
						Thread.Sleep(5);
					while (DXInput.isKeyHeldDown() && !readoutOver())
						Thread.Sleep(5);
					while ((k = DXInput.getKeyPressed()) == Key.Unknown && !readoutOver())
						Thread.Sleep(0);
				} //if TAB second time

				// Q (stop speech) or Escape closes the panel at once: speech stops, and the key waits to be let go here so it
				// doesn't reach the game afterwards (Escape would open the leave-game question). Forum report, Dec 2026:
				// Q in the panel seemed to leave the player in it rather than backing out.
				if (k == Key.Q || k == Key.Escape)
				{
					SapiSpeech.purge();
					SelfVoice.purge(true);
					while (DXInput.isKeyHeldDown(k))
						Thread.Sleep(5);
					return false;
				}
				switch (k)
				{
					case Key.LeftShift:
					case Key.RightShift:
						Key theKey = Key.Unknown;
						while (theKey == Key.Unknown)
						{
							if (DXInput.isKeyHeldDown(Key.F))
								theKey = Key.F;
							if (!DXInput.IsShift())
								break;
							Thread.Sleep(5);
						}
						if (theKey == Key.F)
							return statusMode(Status.refuelerCount);
						return false;
					case Key.O:
						return statusMode(Status.missionObjective);
					case Key.T:
						return statusMode(Status.target);
					case Key.W:
						return statusMode(Status.loadPercentage);
					case Key.S:
						return statusMode(Status.speedometer);
					case Key.A:
						return statusMode(Status.altimeter);
					case Key.N:
						return statusMode(Status.angleOfAttack);
					case Key.H:
						return statusMode((target) ? Status.targetIntegrity : Status.integrity);
					case Key.F:
						return statusMode(Status.fuel);
					case Key.M:
						return statusMode(Status.ammunition);
					case Key.P:
						return statusMode(Status.rank);
					case Key.I:
						return statusMode(Status.engineIntegrity);
					case Key.X:
						return statusMode(Status.sector);
					case Key.L:
						return statusMode(Status.lap);
					case Key.C:
						return statusMode(Status.course);
					case Key.D:
						return statusMode(Status.distance);
					case Key.R:
						return statusMode(Status.altitudeRate);
					case Key.B:
						return statusMode(Status.bankAngle);
					case Key.U:
						return statusMode(Status.turnRadius);
					case Key.E:
						return statusMode(Status.turnRate);
					case Key.Z:
						return statusMode(Status.facing);
				} //switch
			} //if tab
			return false;
		}

		public override void setAddOns(AddOnArgs[] addOns)
		{
			base.setAddOns(addOns);
			m_maxFuelWeight += extraFuelTanks * 5000.0f;
			m_fuelWeight = m_maxFuelWeight;
			weapon.arm();
			if (interceptors > 0)
				weapon.addValidIndex(WeaponTypes.missileInterceptor);
		}

		public int getThrottle()
		{
			return throttlePosition;
		}
		public byte getRunwayStatus()
		{
			return Convert.ToByte(isOnRunway);
		}
		public bool getAfterburnerStatus()
		{
			return afterburnersActive;
		}

		private void askForSpectatorMode()
		{
			System.Diagnostics.Trace.WriteLine("Asked for spectinator in Aircraft");
			//If we're in a Team Death or OOO, if there is one object remaining,
			//no spectator since game has ended.
			//But if this is FFA, then that one object is player, so if we're in FFA,
			//2 or more objects need to be alive
			Client.spectatorPending = (Options.mode != Options.Modes.freeForAll && !Interaction.areAtMost(1)) ||
				(Options.mode == Options.Modes.freeForAll && !Interaction.areAtMost(1));
			System.Diagnostics.Trace.WriteLine(Options.mode == Options.Modes.freeForAll && !Interaction.areAtMost(0));
			System.Diagnostics.Trace.WriteLine(Options.mode != Options.Modes.freeForAll && !Interaction.areAtMost(1));
		}

		private void enterSpectatorMode()
		{
			System.Diagnostics.Trace.WriteLine("In enterSpectator, swapping sounds for " + name);
			// Only the sounds change: this plane keeps flying. freeResources() is for planes that are leaving the game.
			unloadSounds();
			forgetCockpit();
			isAI = true;
			autoPlayTarget = true;
			System.Diagnostics.Trace.WriteLine("In enterSpectator, Now loading sounds for " + name);
			loadSounds();
			resumeAfterburnerSound();
			requestingSpectator = false;
			System.Diagnostics.Trace.WriteLine("Initialized for spectator");
		}

		private void exitSpectatorMode()
		{
			requestingCancelSpectator = false;
			// This used to call freeResources(), which waits for the plane to be destroyed first. The plane is still
			// flying, so the wait never ended and the whole game froze when a spectator switched to another plane with L.
			forgetCockpit();
			unloadSounds();
			autoPlayTarget = false;
			loadSounds();
			resumeAfterburnerSound();
		}

		/// <summary>The sounds were just loaded again, from inside or outside the jet: an afterburner that is lit goes on.</summary>
		private void resumeAfterburnerSound()
		{
			if (afterburnersActive && !enginesOff && !loopsSilenced)
				playSound(afFlame, true, true);
			afterburnerHeard = afterburnersActive && !enginesOff;
		}

		/// <summary>An online player whose last jet is still going down here is back: the jet is heard again.</summary>
		public override void stopRequestingTerminate()
		{
			loopsSilenced = false;
			afterburnerHeard = false;
			base.stopRequestingTerminate();
		}

		/// <summary>
		/// Holders will tick even if host has not started game yet. So that if the host exits the game, waitForProjectors will not hang and objects will clean up.
		/// </summary>
		/// <returns>True if the host has not started the game yet, false otherwise.</returns>
		private bool waitingForHost()
		{
			if (!Options.isPlayingOnline)
				return false;
			if (Options.mode == Options.Modes.freeForAll)
				return false;
			//This is a game with a host.
			return !Client.hostStartedGame;
		}

		/// <summary>
		/// If this person is the host, will start the game if the proper conditions exist.
		/// </summary>
		private void startGame()
		{
			BinaryReader resp = null;
			if (Client.gameHost && DXInput.isFirstPress(Key.Return))
			{
				if (!Client.tryGetResponse(CSCommon.buildCMDString(CSCommon.cmd_requestStartGame), out resp))
					return; // The server didn't answer; the online session has ended.
				if (resp.ReadByte() == 1)
					Client.hostStartedGame = true;
				else
					SelfVoice.playOrSay(DSound.NSoundPath + "/cn.wav");
			} //if pressed ENTER
		}

		/// <summary>Where this jet waits on the runway before an online game starts (see holdsWaitingSpot).</summary>
		private float waitingX;

		/// <summary>
		/// Turns the next place in the line of jets (0.2, 0.4, 0.6 miles and so on) into alternate sides of the runway:
		/// 0.2 miles right, 0.2 left, 0.4 right, 0.4 left. The first copy in the line is 0.2 miles right.
		/// </summary>
		public static float waitingSlotX(float lineX)
		{
			int n = Math.Max(1, (int)Math.Round(lineX / Interaction.nextXIncrement));
			int row = (n + 1) / 2;
			return (n % 2 == 1 ? 1f : -1f) * row * Interaction.nextXIncrement;
		}

		/// <summary>True for our copy of another pilot's jet while the game waits for its host to start.</summary>
		private bool holdsWaitingSpot()
		{
			if (!isReceiver() || !waitingForHost())
				return false;
			x = waitingX;
			y = 0f;
			return true;
		}

		private void warnLandingGear()
		{
			// Spectating someone online: our copy of their jet only learns of gear changes from a toggle that can arrive
			// before the copy has left the runway (and is then ignored) or before we started watching, so its gear can
			// read down when theirs is up. The reminder is for the pilot flying it, so a watcher never hears it.
			if (isReceiver())
				return;
			if (!isLandingGearRetracted && z > gearWarningAltitude && isNextRoundtime(ref gearWarningTime, maxGearWarningTime))
			{
				playRIO(soundPath + "he3" + Common.getRandom(1, 2) + ".wav");
				maxGearWarningTime = Common.getRandom(15000, 60000);
			}
		}

		private readonly TargetClimbCallout targetClimbCallout = new TargetClimbCallout();

		/// <summary>
		/// The "Target climb and dive announcements" setting: says when the locked target climbs, dives or levels off. Quiet
		/// on the runway. The original game had a start of this, with RIO messages missing from its sounds and nothing that
		/// called it, so it's always spoken text.
		/// </summary>
		private void announceTargetVertical()
		{
			// A lock can be lost between checking it and using it, as other threads remove what was destroyed.
			Projector target = Options.announceTargetClimb && !isAI && !isReceiver() && !isOnRunway && weapon.isValidLock()
				? weapon.getLockedTarget() : null;
			if (target == null)
			{
				targetClimbCallout.reset();
				return;
			}
			if (!targetClimbCallout.tick(target, target.z, SapiSpeech.isSpeaking(), SelfVoice.isThreadRunning(), out TargetClimbCallout.Trend trend))
				return;
			using (AnnouncementLog.quiet()) // or it would crowd everything else out of the "what just happened" key
				SapiSpeech.speak(TargetClimbCallout.describe(trend));
		}

		private void bank()
		{
			try
			{
				if (bankAngle == 0)
					return;
				if (Math.Abs(bankAngle) == 90)
				{
					if (speed <= 400.0 && !isReceiver()) // another player's engine is theirs (followPilotsEngine)
						turnOffEngine();
					return;
				} //90 completely vertical
				int pDir = direction;
				float turnRate = getRateOfTurn();
				if (turnRate >= 0.0f && turnRate <= 1.0f)
					turnRate = 1.0f;
				turn(turnRate);
				if (!isAI && pDir != direction)
					speakCourseChange();
			}
			catch (Exception e)
			{
				Common.handleError(e, "" + getRateOfTurn() + ", " + bankAngle + ", " + getHorizontalSpeed());
			}
		}

		private void turnOnEngine()
		{
			enginesOff = false;
		}


		/// <summary>
		/// Determines if the aircraft can roll, based on the angles. If the aircraft is rolling both
		/// vertically and horizontally, this method returns false.
		/// </summary>
		/// <returns>True if it can roll, false otherwise.</returns>
		private bool isRollConditions()
		{
			return virtualNoseAngle == -90 ^ Math.Abs(bankAngle) == 90;
		}
		private void roll()
		{
			if (!isRollConditions())
			{
				rollTime = 0;
				if (barrelRoll())
					rollState = RollState.barrelRoll;
				else
					rollState = RollState.none;
				return;
			}
			if (Math.Abs(virtualNoseAngle) == 90)
				rollState = RollState.loop;
			else
				rollState = RollState.aileronRoll;
			if ((rollTime += Common.intervalMS) > rollMilliseconds())
			{
				if (rollState == RollState.loop)
				{
					changeDirectionTo(Degrees.getDegreeValue(direction + 180));
					if (!inSplitS) //split-S needs angle to be -90 so it knows the loop is done; will adjust to 0 on its own
						virtualNoseAngle = 0;
				}
				if (facingState == FacingState.upright)
				{
					facingState = FacingState.inverted;
					if (Options.mode == Options.Modes.training && rollState == RollState.aileronRoll && currentStage == TrainingStages.splitS)
						completedTrainingStage = true; //move to TrainingStages.loop
				}
				else
				{
					facingState = FacingState.upright;
					if (Options.mode == Options.Modes.training && rollState == RollState.loop && (currentStage == TrainingStages.loop || currentStage == TrainingStages.splitS2))
						completedTrainingStage = true; //move to TrainingStages.HudCourse or killFighter2
				}
				rollTime = 0;
				if (!isAI)
					SelfVoice.NLS("i" + (int)facingState + ".wav", true, true);
			}
		}

		/// <summary>
		/// Whether pulling a stick back and part of the way to one side rolls the player's jet. Not on a phone, where that is
		/// the hard turn and barrel rolls have a movement of their own.
		/// </summary>
		public static bool stickRolls = true;

		private bool conditionForBarrelRoll()
		{
			if (!stickRolls && !isAI && !isReceiver() && !inBarrelRoll)
				return false;
			if (inSplitS || isLeveling)
				return false;
			int v = Math.Abs(virtualNoseAngle);
			int b = Math.Abs(bankAngle);
			return v >= 30 && v < 80 && b >= 42 && b < 90;
		}

		private bool barrelRoll()
		{
			if (!conditionForBarrelRoll())
				return false;
			rollState = RollState.barrelRoll;
			int pDir = direction;
			try
			{
				turn(getRateOfTurn());
			}
			catch (OverflowException e)
			{
				throw new OverflowException(e.Message + " Bank angle: " + bankAngle + " AOA: " + virtualNoseAngle + " rate of turn: " + getRateOfTurn());
			}
			if (!isAI && pDir != direction)
				speakCourseChange(true);
			return true;
		}

		/// <summary>
		/// True when the player is flying a bank with a stick or gamepad, upright and not in a split-S or a barrel roll
		/// from a button, so back stick goes partly into the turn. The keyboard keeps its own bank and nose keys.
		/// </summary>
		private bool stickPullsIntoTurn()
		{
			int b = Math.Abs(bankAngle);
			return !isAI && !isReceiver() && DXInput.isJSEnabled() && facingState == FacingState.upright
				&& b > 0 && b < 90 && !inSplitS && !inBarrelRoll && !isLeveling;
		}

		protected override float getRateOfTurn()
		{
			CockpitState watched = cockpit;
			if (watched != null)
				return watched.turnRate;
			float turnRate = base.getRateOfTurn();
			if (stickPullsIntoTurn() && DXInput.JSYAxis() > 0 && !conditionForBarrelRoll())
			{
				// Back stick in a bank tightens the turn, up to the g the wing can pull at this speed (classic flight too).
				float maxG = FlightModel.availableG(speed, z, currentWeight(), !isLandingGearRetracted, airframe);
				turnRate = StickBank.pullTurnRate(turnRate, bankAngle, DXInput.JSYAxis() / 9f, maxG);
			}
			if (isRealisticFlight)
			{
				// The bank angle sets the turn rate as before, but the jet can't pull more g than the wing
				// can make at this speed, or more than the 9 g limit.
				float hSpeed = getHorizontalSpeed();
				float limit = FlightModel.maxTurnRate(hSpeed, FlightModel.availableG(speed, z, currentWeight(), !isLandingGearRetracted, airframe));
				if (Math.Abs(turnRate) > limit)
					turnRate = Math.Sign(turnRate) * limit;
			}
			if (turnRate < 0.0f)
				return turnRate + (conditionForBarrelRoll() && facingState != FacingState.inverted ? -barrelRate : 0.0f);
			else
				return turnRate + (conditionForBarrelRoll() && facingState != FacingState.inverted ? barrelRate : 0.0f);
		}

		private void splitS()
		{
			if (inBarrelRoll || isLeveling)
				return;
			if (!inSplitS)
			{
				if (navigatingToSector())
					stopSectorNav();
				endAutoElevation();
				bankAngle = 90;
				System.Diagnostics.Debug.WriteLine("bank angle: " + bankAngle);
				inSplitS = true;
			}
			if (rollTime % 1000 == 0)
				System.Diagnostics.Debug.WriteLine("Roll time " + rollTime);
			if (facingState == FacingState.inverted)
			{
				bankAngle = 0;
				virtualNoseAngle = -90;
			}
			if (virtualNoseAngle == -90 && facingState == FacingState.upright)
			{
				virtualNoseAngle = 0;
				inSplitS = false;
				System.Diagnostics.Debug.WriteLine("Came out of split s.");
			}
		}

		private void playRollSound()
		{
			if (rollState == RollState.none)
			{
				if (DSound.isPlaying(barrelRollSound))
					stopSound(barrelRollSound);
				if (DSound.isPlaying(aileronRollSound))
					stopSound(aileronRollSound);
				return;
			}
			ExtendedAudioBuffer rollSound = (rollState == RollState.barrelRoll ? barrelRollSound : aileronRollSound);
			if (DSound.isPlaying(barrelRollSound) && rollState != RollState.barrelRoll)
				stopSound(barrelRollSound);
			if (DSound.isPlaying(aileronRollSound) && (rollState != RollState.aileronRoll || rollState == RollState.loop))
				stopSound(aileronRollSound);
			if (rollState == RollState.aileronRoll || rollState == RollState.barrelRoll)
			{ //banking
				if (bankAngle > 0)
					DSound.setPan(rollSound, facingState == FacingState.upright ? 1.0f : -1.0f);
				else
					DSound.setPan(rollSound, facingState == FacingState.upright ? -1.0f : 1.0f);
			}
			else //loop
				DSound.setPan(rollSound, 0.0f);
			playSound(rollSound, false, true);
		}

		/// <summary>
		/// The wind over the speed brake, only while the pilot holds it and the jet is moving. It has its own copy of the
		/// sound, so braking in a hard turn leaves the turn's wind on its own side.
		/// </summary>
		private void playBrakeSound()
		{
			if (brakeHeld && speed >= 1f)
				playSound(brakeSound, false, true);
			else
				stopSound(brakeSound);
			brakeHeld = false;
		}

		public override void sendWeaponUpdate(byte[] data)
		{
			weapon.sendUpdate(data);
		}

		protected override int getWeight()
		{
			return base.getWeight() + weapon.getWeight();
		}

		private void leftBarrelRoll()
		{
			if (navigatingToSector())
				stopSectorNav();
			if (conditionForBarrelRoll() || inSplitS)
				return;
			noteNoseBeforeRoll();
			endAutoElevation();
			virtualNoseAngle = 30;
			bankAngle = -50;
			inBarrelRoll = true;
		}

		private void rightBarrelRoll()
		{
			if (navigatingToSector())
				stopSectorNav();
			if (conditionForBarrelRoll() || inSplitS)
				return;
			noteNoseBeforeRoll();
			endAutoElevation();
			virtualNoseAngle = 30;
			bankAngle = 50;
			inBarrelRoll = true;
		}

		/// <summary>Training: the airspeed on the last training tick, to tell when the jet has stopped speeding up.</summary>
		private float trainingLastSpeed;
		/// <summary>Training: how much the airspeed changed since the last training tick, in mph.</summary>
		private float trainingSpeedChange;

		/// <summary>Training: the stage being timed, and how many seconds the player has been on it.</summary>
		private TrainingStages trainingTimedStage;
		private float trainingStageSeconds;

		/// <summary>
		/// Training with realistic flight: true once the jet has nearly stopped speeding up, or after the given wait.
		/// Thrust and drag never settle on one exact number the way classic flight's target speed does, and a real
		/// jet takes a minute or more to reach the last few miles an hour, so "steady" is under 5 mph a second.
		/// </summary>
		private bool realisticSpeedSettled(float maxSeconds)
		{
			return Math.Abs(trainingSpeedChange) < 5f * Common.interval || trainingStageSeconds >= maxSeconds;
		}

		/// <summary>The speed to slow to before landing: realistic flight lands much slower (see successfulLanding).</summary>
		private float trainingApproachSpeed
		{
			get { return isRealisticFlight ? 250f : 300f; }
		}

		/// <summary>
		/// The recorded training was made for classic flight. With realistic flight, a few stages get a spoken note
		/// after the recording, where the numbers or the danger are different.
		/// </summary>
		private void speakRealisticTrainingNote()
		{
			if (TDV.Tutorial.TutorialSession.active || !isRealisticFlight)
				return;
			string note = null;
			switch (currentStage)
			{
				case TrainingStages.splitS:
				case TrainingStages.splitS2:
					note = "With realistic flight, a split-S costs thousands of feet, more the faster you go. Below 15,000 feet, slow to about 350 knots first.";
					break;
				case TrainingStages.slowToStallWarning:
					note = "With realistic flight, slow to " + LandingRules.maxKnots(true) + " knots or less.";
					break;
				case TrainingStages.land:
					note = "With realistic flight, touch down at " + LandingRules.maxKnots(true) + " knots or less, with the nose no more than " + LandingRules.RealisticMaxNoseDown + " degrees down.";
					break;
			}
			if (note != null)
				SapiSpeech.speak(note, SapiSpeech.SpeakFlag.none); // the recording has finished playing by now
		}

		/// <summary>Training: true once the first training tick has checked for a checkpoint to start at.</summary>
		private bool trainingCheckpointChecked;

		private void doTraining()
		{
			if (!trainingCheckpointChecked && !isAI)
			{
				trainingCheckpointChecked = true;
				if (!TDV.Tutorial.TutorialSession.active)
					startTrainingAtCheckpoint(TDV.Tutorial.TrainingCheckpoint.takeTrainingStartLesson());
			}
			trainingSpeedChange = speed - trainingLastSpeed;
			trainingLastSpeed = speed;
			if (trainingTimedStage != currentStage)
			{
				trainingTimedStage = currentStage;
				trainingStageSeconds = 0f;
			}
			else
				trainingStageSeconds += Common.interval;
			// The spoken tutorial runs these same stages, with its own steps and hints (AircraftTutorial.cs).
			if (TDV.Tutorial.TutorialSession.active && !isAI && tutorialTick())
				return;
			checkPracticeJetDown(); // shot down before the step that asks for it, so move on instead of waiting
			checkLandedEarly(); // touched down before the landing step, so count it as the landing
			if (currentStage == TrainingStages.turnedOnAfterburners)
			{
				completedTrainingStage = DSound.isPlaying(afFlame);
			}

			if (currentStage == TrainingStages.turnedOffAfterburners)
			{
				completedTrainingStage = !afterburnersActive;
			}

			if (currentStage == TrainingStages.hudSpeed)
			{
				completedTrainingStage = lastStatusCommand == Status.speedometer;
				if (!completedTrainingStage && lastStatusCommand != Status.none)
					playIncorrectTrainingCommand();
				incorrectCommand = false;
				lastStatusCommand = Status.none;
			}

			if (currentStage == TrainingStages.takeoff)
			{
				completedTrainingStage = !isOnRunway;
			}

			if (currentStage == TrainingStages.levelOut)
			{
				completedTrainingStage = virtualNoseAngle == 0;
			}

			if (currentStage == TrainingStages.throttleUp)
			{
				completedTrainingStage = throttlePosition >= 7;
			}

			if (currentStage == TrainingStages.stopAccelerating)
			{
				completedTrainingStage = speed == matchSpeed || isRealisticFlight && realisticSpeedSettled(20f);
			}

			if (currentStage == TrainingStages.putInGear)
			{
				if (z < 2000f)
					z = 2000f;
				completedTrainingStage = isLandingGearRetracted;
			}

			if (currentStage == TrainingStages.increaseAOA)
			{
				playAlarms = true;
				completedTrainingStage = z > minAltitude + 500f;
			}

			if (currentStage == TrainingStages.aboveHardDeck)
			{
				completedTrainingStage = z > minAltitude + 500f;
			}

			if (currentStage == TrainingStages.levelOutAboveHardDeck)
			{
				completedTrainingStage = virtualNoseAngle == 0;
			}

			if (currentStage == TrainingStages.throttleTo0)
			{
				completedTrainingStage = throttlePosition == minThrottlePosition;
			}

			if (currentStage == TrainingStages.throttleBackUp)
			{
				completedTrainingStage = DSound.isPlaying(afFlame)
					&& (speed == maxSpeed || isRealisticFlight && trainingSpeedChange >= 0f && realisticSpeedSettled(30f));
			}

			if (currentStage == TrainingStages.checkSpeed)
			{
				completedTrainingStage = lastStatusCommand == Status.speedometer;
				if (completedTrainingStage)
					lastStatusCommand = Status.none;
			}

			if (currentStage == TrainingStages.backOffAfterburners)
			{
				completedTrainingStage = !afterburnersActive;
			}

			if (currentStage == TrainingStages.courseTo30)
			{
				if (!saidInstructions)
					direction = 0;
				completedTrainingStage = direction == 30;
			}

			if (currentStage == TrainingStages.bankRightTo30)
			{
				completedTrainingStage = bankAngle >= 30;
				if (!completedTrainingStage && (didAction(Action.bankLeft) || didAction(Action.leftBarrelRoll) || didAction(Action.rightBarrelRoll)))
					playIncorrectTrainingCommand();
				else
					incorrectCommand = false;
			}

			if (currentStage == TrainingStages.checkTurnRate)
			{
				completedTrainingStage = lastStatusCommand == Status.turnRate;
				if (!completedTrainingStage && lastStatusCommand != Status.none)
					playIncorrectTrainingCommand();
				incorrectCommand = false;
				lastStatusCommand = Status.none;
			}

			if (currentStage == TrainingStages.brake)
			{
				completedTrainingStage = didAction(Action.brake);
			}

			if (currentStage == TrainingStages.checkTurnRate2)
			{
				completedTrainingStage = lastStatusCommand == Status.turnRate;
				if (!completedTrainingStage && lastStatusCommand != Status.none)
					playIncorrectTrainingCommand();
				incorrectCommand = false;
				lastStatusCommand = Status.none;
			}

			if (currentStage == TrainingStages.levelOut2)
			{
				completedTrainingStage = virtualNoseAngle == 0 && bankAngle == 0;
			}

			if (currentStage == TrainingStages.barrelRoll)
			{
				completedTrainingStage = DSound.isPlaying(barrelRollSound) && bankAngle > 0;
				if (!completedTrainingStage && (bankAngle < 0 || rollState == RollState.aileronRoll || rollState == RollState.loop))
					playIncorrectTrainingCommand();
				else
					incorrectCommand = false;
			}

			if (currentStage == TrainingStages.comeOutOfBarrelRoll)
			{
				completedTrainingStage = !DSound.isPlaying(barrelRollSound);
			}

			if (currentStage == TrainingStages.splitS)
			{
				//Stages are handled by roll()
			}

			if (currentStage == TrainingStages.loop)
			{
				if (DXInput.isJSEnabled())
					playTrainingMessage();
				//...
			}

			if (currentStage == TrainingStages.hudCourse)
			{
				completedTrainingStage = lastStatusCommand == Status.course;
				if (!completedTrainingStage && lastStatusCommand != Status.none)
					playIncorrectTrainingCommand();
				incorrectCommand = false;
				lastStatusCommand = Status.none;
			}

			if (currentStage == TrainingStages.lockOnFighter1)
			{
				if (saidInstructions)
				{
					int dir = Degrees.getDegreeValue(direction + 10);
					float px = x;
					float py = y;
					Degrees.moveObject(ref px, ref py, dir, 1f, 3f);
					Mission.trainer.x = px;
					Mission.trainer.y = py;
				}
				completedTrainingStage = weapon.isValidLock() && weapon.getLockedTarget().name.Equals("f1");
			}

			if (currentStage == TrainingStages.autoElevateToFighter1)
			{
				completedTrainingStage = isElevating;
			}

			if (currentStage == TrainingStages.matchFighter1Altitude)
			{
				int dir = Degrees.getDegreeValue(direction + 10);
				float px = x;
				float py = y;
				Degrees.moveObject(ref px, ref py, dir, 1f, 3f);
				Mission.trainer.x = px;
				Mission.trainer.y = py;
				completedTrainingStage = weapon.isValidLock() && z == weapon.getLockedTarget().z && DSound.isPlaying(targetSolutionSound); //otherwise trainer talks before solution kicks in.
			}

			if (currentStage == TrainingStages.solidToneOnFighter1)
			{
				if (!saidInstructions)
				{
					int dir = Degrees.getDegreeValue(direction + 10);
					float px = x;
					float py = y;
					Degrees.moveObject(ref px, ref py, dir, 1f, 3f);
					Mission.trainer.x = px;
					Mission.trainer.y = py;
					Mission.trainer.z = z;
				}
				//...
			}

			if (currentStage == TrainingStages.killFighter1)
			{
				completedTrainingStage = kf;
				if (completedTrainingStage)
					kf = false;
			}

			if (currentStage == TrainingStages.lockOnFighter2)
			{
				if (saidInstructions)
				{
					float px = x, py = y;
					int dir = Degrees.getDegreeValue(direction + 180);
					Degrees.moveObject(ref px, ref py, dir, 1f, 2f);
					Mission.trainer.x = px;
					Mission.trainer.y = py;
					Mission.trainer.z = z;
					Mission.trainer.direction = direction;
				}
				completedTrainingStage = weapon.isValidLock() && weapon.getLockedTarget().name.Equals("f2");
			}

			if (currentStage == TrainingStages.distanceBetweenFighter2)
			{
				completedTrainingStage = weapon.isValidLock() && getPosition(weapon.getLockedTarget()).distance >= 6.0;
			}

			if (currentStage == TrainingStages.splitS2)
			{
				completedTrainingStage = weapon.isValidLock() && getPosition(weapon.getLockedTarget()).isAhead;
				if (completedTrainingStage)
				{
					float px = x, py = y;
					int dir = Degrees.getDegreeValue(direction);
					Degrees.moveObject(ref px, ref py, dir, 1f, 2f);
					Mission.trainer.x = px;
					Mission.trainer.y = py;
					Mission.trainer.z = z;
				}
			}

			if (currentStage == TrainingStages.killFighter2)
			{
				// Both jets hold still in this stage, so keep the target at your height: the beeps only play
				// when it's within firing range, and that includes being within 300 feet above or below you.
				if (Mission.trainer != null && !kf)
					Mission.trainer.z = z;
				completedTrainingStage = kf;
				if (completedTrainingStage)
					kf = false;
			}

			if (currentStage == TrainingStages.killFighter3)
			{
				completedTrainingStage = kf;
				if (completedTrainingStage)
					kf = false;
			}

			if (currentStage == TrainingStages.descendTo5000)
			{
				if (!saidInstructions)
				{
					requestLand();
					x = 0f;
					y = 10f;
					direction = getPosition(Mission.landingBeacon).degrees;
				}
				completedTrainingStage = z <= 5000.0;
			}

			if (currentStage == TrainingStages.levelOut3)
			{
				completedTrainingStage = virtualNoseAngle == 0;
			}

			if (currentStage == TrainingStages.threeMilesAway)
			{
				completedTrainingStage = getPosition(Mission.landingBeacon).distance <= 5f;
			}

			if (currentStage == TrainingStages.slowToStallWarning)
			{
				completedTrainingStage = speed <= trainingApproachSpeed;
			}

			if (currentStage == TrainingStages.descendTo1000)
			{
				completedTrainingStage = z <= 1000f;
			}

			if (currentStage == TrainingStages.takeOutGear)
			{
				completedTrainingStage = !isLandingGearRetracted;
			}

			if (currentStage == TrainingStages.land)
			{
				completedTrainingStage = cause == Interaction.Cause.successfulLanding;
				if (completedTrainingStage)
				{
					currentStage = TrainingStages.goodLanding;
					Mission.trainingFinished = true;
					saidInstructions = false;
					playTrainingMessage();
				}
				if (cause == Interaction.Cause.destroyedByImpact)
				{
					saidInstructions = false;
					completedTrainingStage = true;
					currentStage = TrainingStages.badLanding;
					Mission.trainingFinished = true;
					playTrainingMessage();
				}
			}

			if (!completedTrainingStage)
			{
				if (currentStage != TrainingStages.loop)
				{ //loop only plays if js active
					bool firstTime = !saidInstructions;
					playTrainingMessage();
					if (firstTime)
						speakRealisticTrainingNote();
				}
				if (!saidInstructions && currentStage == TrainingStages.lockOnFighter1)
					Mission.createNewTrainer(Mission.trainer = new Aircraft(0, 1000, "f1", true, false, false));
				if (!saidInstructions && currentStage == TrainingStages.lockOnFighter2)
					Mission.createNewTrainer(Mission.trainer = new Aircraft(0, 1000, "f2", false, true, false));
				if (!saidInstructions && currentStage == TrainingStages.killFighter3)
				{
					Mission.createNewTrainer(Mission.trainer = new Aircraft(0, 1500, "f3", false, false, true));
					float px = x;
					float py = y;
					Degrees.moveObject(ref px, ref py, Degrees.getDegreeValue(direction - 30), 1f, 7f);
					Mission.trainer.x = px;
					Mission.trainer.y = py;
				}

				saidInstructions = true;
			}
			else
			{
				if (currentStage == TrainingStages.hudCourse || currentStage == TrainingStages.killFighter2)
					stopSound(aileronRollSound);
				currentStage++;
				saidInstructions = false;
				completedTrainingStage = false;
			}
		}

		/// <summary>
		/// Plays the training message.
		/// </summary>
		/// <param name="file">The file name to play. It should be an Ogg file.</param>
		private void playTrainingMessage(String file)
		{
			Common.playUntilKeyPress(file);
		}

		private void playTrainingMessage()
		{
			if (saidInstructions)
				return;
			if (TDV.Tutorial.TutorialSession.active)
			{
				speakStage();
				return;
			}
			if (String.IsNullOrEmpty(trainingNames[(int)currentStage]))
				return;
			String mask = trainingNames[(int)currentStage] + "*.ogg";
			Regex regEx = new Regex(trainingNames[(int)currentStage] + "[0-9]+", RegexOptions.Compiled | RegexOptions.IgnoreCase);
			String[] files = Directory.GetFiles(DSound.SoundPath, mask, new EnumerationOptions { MatchCasing = MatchCasing.CaseInsensitive });
			Array.Sort(files);
			List<String> filtered = new List<string>();
			for (int i = 0; i < files.Length; i++)
			{
				if (regEx.IsMatch(files[i]))
					filtered.Add(files[i]);
			}
			foreach (String file in filtered)
			{
				if (!file.Contains("_") || (file.Contains("_k") && !DXInput.isJSEnabled()) || (file.Contains("_j") && DXInput.isJSEnabled()))
					playTrainingMessage(file);
			}
		}

		private void playIncorrectTrainingCommand()
		{
			if (incorrectCommand)
				return;
			if (TDV.Tutorial.TutorialSession.active)
			{
				speakIncorrect();
				incorrectCommand = true;
				return;
			}
			Common.playUntilKeyPress(DSound.SoundPath + "/tir.ogg");
			playTrainingMessage(DSound.SoundPath + String.Format("/i_{0}_{1}.ogg", trainingNames[(int)currentStage], (DXInput.isJSEnabled()) ? "j" : "k"));
			incorrectCommand = true;
		}

		private bool blockKill()
		{
			if (requestedLand)
				return false;
			if (Options.mode == Options.Modes.racing)
			{
				if (cause == Interaction.Cause.successfulLanding || cause == Interaction.Cause.quitGame || damage <= 0 || Options.autoPlay || Common.ACBMode || !(Common.getRandom(1, 3) == 1))
					return false;
				if (!isAI && Interaction.getRanks() == null)
				{
					OggBuffer l = DSound.loadOgg(DSound.NSoundPath + "/ld1.ogg");
					l.play();
					while (l.isPlaying())
						Thread.Sleep(100);
					l.stopOgg();
					((Aircraft)Mission.player).requestLand();
					return true;
				}
				else
					return false;
			} //if racing mode
			else if (Options.mode == Options.Modes.deathMatch && !Options.isStrikeMission)
			{ //Death match land will not block kill on this craft.
				if (isAI && !Options.autoPlay && !Common.ACBMode && Interaction.length == 3 && Common.getRandom(1, 3) == 1)
				{
					// Every plane waits here until the tower has finished, the player's too, so the tone for the jet that was
					// just shot down would go on through the whole call.
					((Aircraft)Mission.player).stopLockTone();
					while (Interaction.isReadingDestroyed)
						Thread.Sleep(5);
					OggBuffer l = DSound.loadOgg(DSound.NSoundPath + "/ld1.ogg");
					l.play();
					while (l.isPlaying())
						Thread.Sleep(100);
					l.stopOgg();
					((Aircraft)Mission.player).requestLand();
				}
			}
			return false;
		}

		public void requestLand()
		{
			switchWeapon(WeaponTypes.landingBeaconLock);
			weapon.lockIndex = Mission.landingBeacon.id;
			requestedLand = true;
			cause = Interaction.Cause.none;
		}

		private void playCourseClick()
		{
			if (direction != lastDirection)
			{
				float x = 0;
				float y = 0;
				float z = 0;
				x = this.x;
				y = this.y;
				z = this.z;
				Degrees.moveObject(ref x, ref y, 0, 1f, 3f);
				DSound.PlaySound3d(courseClickSound, true, false, x, z, y);
			}
		}


	} //class
} //namespace
