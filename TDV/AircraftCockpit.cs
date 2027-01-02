/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Added Dec 2026 (forum request): a spectator hears the watched pilot's cockpit, sees through the pilot's view, and can
* read the jet's instruments. The pilot's game sends its cockpit (CockpitState) only while somebody watches; the
* watching game's copy of the jet follows it. Nothing here goes from the spectator to the pilot's jet.
* Changes (Dec 2026, balancing): finds the nearest ally for the Equals key (nearestAlly).
* Changes (Dec 30 2026, co-op allies): the aircraft of a co-op strike aren't taken for bots.
*/
using BPCSharedComponent.ExtendedAudio;
using BPCSharedComponent.Input;
using BPCSharedComponent.Platform;
using BPCSharedComponent.VectorCalculation;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace TDV
{
	public partial class Aircraft
	{
		// ---- The pilot's game ----

		/// <summary>True if this game flies this jet and a spectator is listening to it.</summary>
		private bool isWatched
		{
			get { return isSender() && Client.isCockpitWatched(id); }
		}

		private volatile bool lockedOnto; // the lock alert is sounding in this cockpit

		/// <summary>Each tick, for anyone watching: how this cockpit stands.</summary>
		private void sendCockpit()
		{
			if (!isWatched)
			{
				sharedFlying = false;
				return;
			}
			Client.sendCockpit(id, readCockpit().toBytes());
			shareFlyingSounds();
		}

		private bool sharedFlying; // those watching were last told of something in flight

		/// <summary>
		/// For anyone watching: what a co-op strike's enemies have in the air at this pilot, each tick, so it is heard coming
		/// as the pilot hears it. Only this game has it. Other pilots' missiles fly in the watching game too.
		/// </summary>
		private void shareFlyingSounds()
		{
			if (isAI || !StrikeMission.isOnline)
				return;
			List<CockpitState.Flying> all = new List<CockpitState.Flying>();
			foreach (Projector p in Interaction.getProjectiles(this) ?? new List<Projector>())
			{
				WeaponBase w = p as WeaponBase;
				String file = w?.flightFile;
				if (file != null && w.weapon.creator.role == OnlineRole.none && w.weapon.creator != this)
					all.Add(new CockpitState.Flying { number = w.flightNumber, file = file, loops = w.flightLoops, x = w.x, y = w.y, z = w.z });
			}
			if (all.Count == 0 && !sharedFlying)
				return;
			sharedFlying = all.Count > 0;
			if (all.Count > CockpitState.MaxFlying) // the nearest are the loudest
				all.Sort((a, b) => Degrees.getDistanceBetween(x, y, a.x, a.y).CompareTo(Degrees.getDistanceBetween(x, y, b.x, b.y)));
			Client.sendCockpit(id, CockpitState.flyingBytes(all));
		}

		private CockpitState readCockpit()
		{
			CockpitState s = new CockpitState
			{
				gearUp = isLandingGearRetracted,
				falling = isFalling,
				lowSpeed = !isFalling && isPartialStallCondition(),
				lockedOnto = lockedOnto,
				quietHardDeck = firstLaunch || requestedLand || landingOnCarrier || isElevating,
				afterburners = afterburnersActive,
				onRunway = isOnRunway,
				nose = (short)Math.Clamp(virtualNoseAngle, -90, 90),
				bank = (short)Math.Clamp(bankAngle, -90, 90),
				facing = (byte)facingState,
				roll = (byte)rollState,
				view = (byte)pov,
				rpm = Math.Max(0, rpm),
				throttle = (short)Math.Max(0, throttlePosition),
				speed = Math.Max(0f, speed),
				altitude = Math.Max(0f, z),
				fuel = Math.Max(0f, m_fuelWeight),
				climbRate = climbRate(),
				turnRate = getRateOfTurn(),
				distanceFlown = Math.Max(0f, currentDistance),
				// A bot's engine has no damage points: it can't wear out.
				enginePercent = (byte)(maxEngineDamagePoints == 0 ? 100 : Math.Clamp(getEngineDamagePercent(), 0, 100)),
				refuels = (byte)Math.Clamp(isAI ? 0 : Mission.refuelCount, 0, 255),
				weapon = (byte)weapon.weaponIndex,
				ammunition = weapon.ammunitionFor(weapon.weaponIndex)
			};
			Projector target = weapon.isValidLock() ? weapon.getLockedTarget() : null;
			RelativePosition to = target == null ? default : getPosition(target);
			if (target != null)
			{
				s.target = StrikeMission.sharedId(target);
				s.targetText = describeTarget(target);
				s.targetPercent = (byte)Math.Clamp(target.getHealthPercent(), 0, 100);
			}
			if (!isAI)
			{
				s.tone = CockpitState.ToneNone;
				if (DSound.isPlaying(targetSolutionSound3))
					s.tone = CockpitState.ToneSolid;
				else if (target != null && DSound.isPlaying(targetSolutionSound))
				{
					s.tone = CockpitState.ToneBeep;
					s.toneCourse = (short)Math.Clamp((int)to.degrees, 0, 360);
					s.toneDegrees = (short)Math.Clamp((int)to.degreesDifference, 0, 180);
				}
			}
			return s;
		}

		private void share(byte kind, String text, bool force)
		{
			if (!isAI && isWatched)
				Client.sendCockpit(id, CockpitState.eventBytes(kind, text, force));
		}

		/// <summary>Plays one of the cockpit's own sounds here, and for anyone watching. A copy waits for its pilot's game to say so.</summary>
		private void playCockpitSound(ExtendedAudioBuffer sound, String file)
		{
			if (followsCockpit)
				return;
			shareSound(file);
			playSound(sound, true, false);
		}

		/// <summary>For anyone watching this pilot: a sound something else played for the pilot, such as a missile's "Fox 2".</summary>
		public void shareSound(String file)
		{
			share(CockpitState.KindSound, file, true);
		}

		/// <summary>
		/// For anyone watching this pilot: a sound from outside the jet, where the given object is now, such as a missile
		/// hitting a target that only this game has.
		/// </summary>
		public void shareSoundAt(String file, Projector where)
		{
			if (!isAI && isWatched)
				Client.sendCockpit(id, CockpitState.placedSoundBytes(file, where.x, where.y, where.z));
		}

		/// <summary>For anyone watching this pilot: a radio call. Their own RIO setting decides whether they hear it.</summary>
		public void shareRadio(String path, bool force)
		{
			if (!isAI && isWatched)
				share(CockpitState.KindRadio, Path.GetFileName(path), force);
		}

		/// <summary>Says something about flying the jet to the pilot, and to anyone watching. Readouts the pilot asks for aren't shared.</summary>
		private void speakInCockpit(String text, SapiSpeech.SpeakFlag flag)
		{
			share(CockpitState.KindSpeech, text, false); // first, because speaking may wait
			SapiSpeech.speak(text, flag);
		}

		// ---- A spectator's game ----

		private readonly ConcurrentQueue<byte[]> cockpitQueue = new ConcurrentQueue<byte[]>();
		private volatile CockpitState cockpit;
		private int heardWeapon; // the weapon last named to the spectator
		private String lastShared; // the last of the pilot's lines spoken here
		private readonly Dictionary<String, ExtendedAudioBuffer> sharedSounds = new Dictionary<String, ExtendedAudioBuffer>();
		private const int MaxQueued = 100, MaxSharedSounds = 16;

		/// <summary>True for the jet a spectator watches once its pilot's game sends its cockpit.</summary>
		private bool followsCockpit
		{
			get { return cockpit != null; }
		}

		/// <summary>Called on the network thread with what the pilot's game sent; played on this jet's next move.</summary>
		public void queueCockpit(byte[] data)
		{
			if (isReceiver() && cockpitQueue.Count < MaxQueued)
				cockpitQueue.Enqueue(data);
		}

		/// <summary>Starting or ending watching: forgets the pilot's cockpit.</summary>
		private void forgetCockpit()
		{
			if (cockpit != null)
			{
				// Back to what an unwatched copy knows, or it would go on climbing and turning by the last reading.
				virtualNoseAngle = 0;
				bankAngle = 0;
				rollState = RollState.none;
				facingState = FacingState.upright;
				pov = PointOfView.interior;
				stopSound(fallAlarm);
				stopSound(lockAlertSound);
			}
			cockpit = null;
			cockpitQueue.Clear();
			playFlying(null);
		}

		private void unloadSharedSounds()
		{
			foreach (ExtendedAudioBuffer b in sharedSounds.Values)
			{
				ExtendedAudioBuffer sound = b;
				DSound.unloadSound(ref sound);
			}
			sharedSounds.Clear();
		}

		/// <summary>Each tick for a copy: takes in what the pilot's game sent since the last one.</summary>
		private void followPilotsCockpit()
		{
			while (cockpitQueue.TryDequeue(out byte[] data))
			{
				if (!autoPlayTarget)
					continue;
				CockpitState s = CockpitState.parse(data);
				if (s != null)
					showCockpit(s);
				else if (CockpitState.tryParseEvent(data, out byte kind, out String text, out bool force))
					playShared(kind, text, force);
				else if (CockpitState.tryParsePlacedSound(data, out text, out float atX, out float atY, out float atZ))
					playSharedAt("a_" + text, atX, atY, atZ);
				else
				{
					List<CockpitState.Flying> flying = CockpitState.parseFlying(data);
					if (flying != null)
						playFlying(flying);
				}
			}
			// The pilot's game says nothing while a menu holds it up, or once the pilot is down.
			if (Environment.TickCount64 - flyingHeardAt > FlyingTimeoutMs)
				playFlying(null);
		}

		private readonly Dictionary<int, ExtendedAudioBuffer> flyingSounds = new Dictionary<int, ExtendedAudioBuffer>();
		private long flyingHeardAt;
		private const long FlyingTimeoutMs = 1000;

		/// <summary>Moves the sounds of what is flying at the watched pilot, starts new ones, and ends those not in the list (null for all).</summary>
		private void playFlying(List<CockpitState.Flying> all)
		{
			lock (flyingSounds)
			{
				if (all != null)
					flyingHeardAt = Environment.TickCount64;
				foreach (int number in new List<int>(flyingSounds.Keys))
				{
					if (all != null && all.Exists(f => f.number == number))
						continue;
					ExtendedAudioBuffer ended = flyingSounds[number];
					flyingSounds.Remove(number);
					DSound.unloadSound(ref ended);
				}
				if (all == null || loopsSilenced)
					return;
				foreach (CockpitState.Flying f in all)
				{
					if (!flyingSounds.TryGetValue(f.number, out ExtendedAudioBuffer sound))
					{
						if (!File.Exists(DSound.SoundPath + "/" + f.file))
							continue; // a newer game's sound
						flyingSounds[f.number] = sound = DSound.LoadSound(DSound.SoundPath + "/" + f.file);
					}
					DSound.PlaySound3d(sound, false, f.loops, f.x, f.z, f.y, fades: true);
				}
			}
		}

		/// <summary>Stops them at once, from any thread; they are let go with the jet's other sounds.</summary>
		private void stopFlyingSounds()
		{
			lock (flyingSounds)
			{
				foreach (ExtendedAudioBuffer sound in flyingSounds.Values)
					stopSound(sound);
			}
		}

		private void showCockpit(CockpitState s)
		{
			CockpitState before = cockpit;
			cockpit = s;
			virtualNoseAngle = s.nose;
			bankAngle = s.bank;
			rollState = (RollState)s.roll;
			isLeveling = false;
			inSplitS = false;
			rpm = s.rpm;
			if (s.throttle <= maxThrottlePosition)
				throttlePosition = s.throttle;
			speed = s.speed;
			if (!waitingForHost())
				z = s.altitude;
			m_fuelWeight = s.fuel;
			afterburnersActive = s.afterburners;
			isOnRunway = s.onRunway;
			currentDistance = s.distanceFlown;
			firstLaunch = s.quietHardDeck;

			bool turnedOver = before != null && facingState != (FacingState)s.facing;
			facingState = (FacingState)s.facing;
			if (turnedOver)
				SelfVoice.NLS("i" + (int)facingState + ".wav", true, true); // as the pilot hears after a roll

			if (isLandingGearRetracted != s.gearUp)
			{
				isLandingGearRetracted = s.gearUp;
				if (before != null)
				{
					stopSound(s.gearUp ? landingGearOut : landingGear);
					playSound(s.gearUp ? landingGear : landingGearOut, true, false);
				}
			}

			// A shot being replayed here can set the weapon first, so what was said is kept apart from what is selected.
			if (s.weapon <= (byte)WeaponTypes.battleShipGuns)
			{
				weapon.weaponIndex = (WeaponTypes)s.weapon;
				if (before != null && heardWeapon != s.weapon)
					playPilotMessage("w" + s.weapon + ".wav");
				heardWeapon = s.weapon;
			}

			if (pov != (PointOfView)s.view)
			{
				pov = (PointOfView)s.view; // the listener follows it (updateListener)
				if (before != null)
					playPilotMessage("p" + s.view + ".wav");
			}

			String target = StrikeMission.localId(s.target);
			if (target == null || Interaction.objectAt(target) == null)
			{
				if (weapon.isValidLock() || !weapon.lockIndex.Equals("-"))
					weapon.clearLock();
			}
			else if (!target.Equals(weapon.lockIndex))
				weapon.lockIndex = target;
		}

		private void playPilotMessage(String file)
		{
			if (!File.Exists(soundPath + file))
				return;
			DSound.unloadSound(ref pilotMessage);
			pilotMessage = loadSound(soundPath + file);
			playSound(pilotMessage, true, false);
		}

		private void playShared(byte kind, String text, bool force)
		{
			if (kind == CockpitState.KindSpeech)
			{
				// Stepping through targets replaces the last one named, as it does for the pilot. Anything else being
				// said here, such as a readout the spectator asked for, is left to finish.
				bool replaces = lastShared != null && SapiSpeech.lastText == lastShared;
				lastShared = text;
				SapiSpeech.speak(text, SapiSpeech.SpeakFlag.none, replaces);
				return;
			}
			if (!File.Exists(soundPath + text))
				return; // a newer game's sound
			if (kind == CockpitState.KindRadio)
			{
				playRIOHere(soundPath + text, force);
				return;
			}
			playSound(sharedSound(text), true, false);
		}

		/// <summary>Plays a recording from a place outside the jet, as the pilot heard it.</summary>
		private void playSharedAt(String file, float atX, float atY, float atZ)
		{
			if (File.Exists(DSound.SoundPath + "/" + file))
				DSound.PlaySound3d(sharedSound(file), true, false, atX, atZ, atY);
		}

		private ExtendedAudioBuffer sharedSound(String file)
		{
			if (!sharedSounds.TryGetValue(file, out ExtendedAudioBuffer sound))
			{
				if (sharedSounds.Count >= MaxSharedSounds)
					unloadSharedSounds();
				sharedSounds[file] = sound = loadSound(DSound.SoundPath + "/" + file);
			}
			return sound;
		}

		/// <summary>The watched cockpit's warnings that depend on the pilot's own flying: stall and enemy lock.</summary>
		private void playPilotsWarnings()
		{
			CockpitState s = cockpit;
			if (s == null)
				return;
			loopWhile(s.falling, fallAlarm);
			loopWhile(s.lockedOnto, lockAlertSound);
			if (direction != lastDirection && rollState != RollState.loop)
				speakCourseChange(rollState == RollState.barrelRoll);
		}

		private void loopWhile(bool on, ExtendedAudioBuffer sound)
		{
			if (sound == null)
				return;
			if (!on)
				stopSound(sound);
			else if (!DSound.isPlaying(sound))
				playSound(sound, false, true);
		}

		/// <summary>The lock tone in the watched cockpit, as the pilot hears it. False if this game has to work it out.</summary>
		private bool playPilotsTone()
		{
			CockpitState s = cockpit;
			if (s == null || s.tone == CockpitState.ToneUnknown)
				return false;
			if (s.tone != CockpitState.ToneSolid)
				stopSound(targetSolutionSound3);
			if (s.tone != CockpitState.ToneBeep)
				stopSound(targetSolutionSound);
			if (s.tone == CockpitState.ToneSolid)
				playSound(targetSolutionSound3, false, true);
			else if (s.tone == CockpitState.ToneBeep)
				beepToward(s.toneCourse, s.toneDegrees);
			return true;
		}

		private void beepToward(float course, float degreesOff)
		{
			float tx = x;
			float ty = y;
			Degrees.moveObject(ref tx, ref ty, (int)course, 1f, 1f);
			targetSolutionSound.setFrequency(targetSolutionFreqCoefficient * degreesOff);
			DSound.PlaySound3d(targetSolutionSound, false, true, tx, (pov == PointOfView.interior) ? z : 0f, ty, flags: Sound3DFlags.volume);
		}

		// ---- Reading the instruments (the pilot's own, or the watched jet's) ----

		/// <summary>Feet per minute, up or down.</summary>
		private float climbRate()
		{
			CockpitState s = cockpit;
			if (s != null)
				return s.climbRate;
			return (fallRate == 0.0f) ? (getVerticalSpeed() / 60) : (fallRate * 60);
		}

		private int engineHealthPercent()
		{
			CockpitState s = cockpit;
			return s != null ? s.enginePercent : getEngineDamagePercent();
		}

		private int ammunitionLeft()
		{
			CockpitState s = cockpit;
			return s != null ? s.ammunition : weapon.ammunitionFor(weapon.weaponIndex);
		}

		/// <summary>
		/// The nearest jet on this pilot's side: an allied fighter or chopper, another pilot in a co-op strike, or a
		/// team mate in a team death match. With none in the air, a strike mission's carrier if it is afloat. Null if there is nobody.
		/// </summary>
		private Projector nearestAlly()
		{
			Projector best = null;
			float bestMiles = float.MaxValue;
			foreach (Projector p in Interaction.getTargetObjects())
			{
				if (ReferenceEquals(p, this) || !(p is Aircraft) || p.unlisted || p.isRequestedTerminated || p.damage <= 0 || !isAlly(p))
					continue;
				float miles = Degrees.getDistanceBetween(x, y, p.x, p.y);
				if (miles < bestMiles)
				{
					bestMiles = miles;
					best = p;
				}
			}
			if (best == null && Options.isStrikeMission)
			{
				AircraftCarrier c = StrikeMission.missionCarrier;
				if (c != null && c.damage > 0 && !c.isRequestedTerminated)
					best = c;
			}
			return best;
		}

		/// <summary>True for an allied aircraft in the air, or another pilot's jet, that fights on this pilot's side.</summary>
		private bool isAlly(Projector p)
		{
			if (p is MissionObjectBase m && m.isAllied)
				return !p.isLanded();
			if (!Options.isPlayingOnline || p.role == OnlineRole.none)
				return false; // only pilots: a mission's own aircraft are the enemy
			if (Options.mode == Options.Modes.onlineStrike)
				return !StrikeMission.isMissionEnemy(p);
			return Options.mode == Options.Modes.teamDeath && p.team == team;
		}

		/// <summary>
		/// How many more times the refueler can be called, for Shift+F. A cockpit being watched sends the calls used, so
		/// this works with older games too. 0 where there is no refueler, or it was lost with the carrier.
		/// </summary>
		public int refuelerCallsLeft()
		{
			CockpitState s = cockpit;
			int used = s != null ? s.refuels : Mission.refuelCount;
			if (Options.isStrikeMission)
				return StrikeMission.refuelerCallsLeft(used);
			return Options.mode == Options.Modes.mission ? StoryCalls.refuelerCallsLeft(used, MaxRefuelCalls) : 0;
		}

		private String describeTarget(Projector target)
		{
			RelativePosition position = getPosition(target);
			position.sapiMode = true;
			String sector = Interaction.getSector(target, false);
			return $"{Common.spokenNameOf(target)} {position}, {(sector.Length > 0 ? SectorMath.spoken(sector) : "outside the map")}";
		}

		/// <summary>
		/// A spectator reading an instrument this game can't: true (and says so) if the pilot's game, or the server, is
		/// too old to send the cockpit; and the target when it is something only the pilot's game has.
		/// </summary>
		private bool readForSpectator(Status s, SapiSpeech.SpeakFlag flag)
		{
			if (!isReceiver())
				return false;
			CockpitState c = cockpit;
			if (c == null)
			{
				switch (s)
				{
					case Status.fuel:
					case Status.ammunition:
					case Status.engineIntegrity:
					case Status.angleOfAttack:
					case Status.bankAngle:
					case Status.turnRadius:
					case Status.turnRate:
					case Status.altitudeRate:
					case Status.facing:
					case Status.refuelerCount:
					case Status.distance:
						SapiSpeech.speak("Not known. This pilot's game or the server is an older version that doesn't send it.", flag);
						return true;
				}
				return false;
			}
			if (weapon.isValidLock() || c.targetText.Length == 0)
				return false;
			if (s == Status.target)
				SapiSpeech.speak(c.targetText, flag);
			else if (s == Status.targetIntegrity)
				SapiSpeech.speak(c.targetPercent + " percent", flag);
			else
				return false;
			return true;
		}

		/// <summary>True when a readout should stop waiting for the player: the jet it reads is gone, or so is the game.</summary>
		private bool readoutOver()
		{
			return hit() || (autoPlayTarget && (isRequestedTerminated || Options.serverEndedGame));
		}

		/// <summary>
		/// Called in turn by the spectator loop for the jet being watched: F1 to F5 and the Tab status panel read its
		/// instruments. There are no flight, weapon or refueling keys here, and the pilot isn't told.
		/// </summary>
		public void spectatorStatusKeys()
		{
			if (hit() || isRequestedTerminated)
				return;
			DXInput.updateKeyboardState();
			bool panel = DXInput.isKeyHeldDown(Key.Tab, false);
			executeStatusCommand();
			// A key that answered the panel mustn't also work as a spectator key, such as L or Escape.
			while (panel && DXInput.isKeyHeldDown() && !Options.requestedShutdown)
				Thread.Sleep(5);
		}

		/// <summary>Q for a spectator: stops what is being said here. The pilot has their own Q, and neither stops the other's.</summary>
		public static void stopSpeech()
		{
			SelfVoice.purge(true);
			// Screen reader speech too: Q only stopped recorded speech, so a screen reader user's readouts went on.
			SapiSpeech.purge();
		}
	}
}
