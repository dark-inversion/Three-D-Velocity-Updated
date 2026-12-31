/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Changes (Dec 2026): strike missions can have a refueler. Online nothing pauses for it: the radio calls play over
* the game and the refuel happens as soon as the jet connects (connectLive).
* Changes (Dec 2026, forum report): Enter or Q skips the call as it starts to connect.
*/
using System;
using System.Threading;
using System.IO;
using BPCSharedComponent.ExtendedAudio;
using BPCSharedComponent.VectorCalculation;
// .NET also has a System.Range type; this file means the game's own Range.
using Range = BPCSharedComponent.VectorCalculation.Range;
using BPCSharedComponent.ExtendedAudio;
namespace TDV
{
	public class MidAirRefueler : MissionObjectBase
	{
		protected override bool fadesWithDistance
		{
			get { return false; }
		}

		private long time;
		private ExtendedAudioBuffer moveSound;
		public ExtendedAudioBuffer message;
		private bool firstLoad;
		private float sx;
		private float sy;
		private bool isCalling;
		public bool isConnecting;
		public Range startConnectManeuverRange;
		public Range connectRange;

		public MidAirRefueler(float x, float y)
			: base("r", null)
		{
			isObject = false;
			firstLoad = true;
			showInList = false;
			setSpan(0.3f, 0.6f);
			if (!Options.isLoading)
				initPosition(x, y);
			neutralizeSpeed(1500f);
			weapon.weaponIndex = WeaponTypes.battleShipGuns;
			moveSound = loadSound(soundPath + "e4.wav");
			setDamagePoints(500);
			explodeString = soundPath + "d3.wav";
			startConnectManeuverRange = new Range(5f, 50f);
			connectRange = new Range(2f, 50f);
		}

		public MidAirRefueler()
			: this(0f, 0f)
		{ }

		public void initPosition(float x, float y)
		{
			this.x = x;
			this.y = y;
			sx = x;
			sy = y;
		}

		public override void move()
		{
			if (firstLoad)
			{
				playSound(moveSound, true, true);
				firstLoad = false;
			}
			performDeaths();
			if (readyToTerminate())
			{
				if (moveSound != null)
					moveSound?.stop(); // may already be let go if this object ended the game
				isProjectorStopped = true;
				return;
			}
			if (!isRequestedTerminated)
			{
				base.move();
				playSound(moveSound, false, true);
				base.updateTotalDistance();

				if (isCalling)
				{
					z = Mission.player.z;
					if (!isConnecting)
						direction = Degrees.GetDegreesBetween(x, y, Mission.player.x, Mission.player.y);
					if (isConnecting)
						useFuel();
				} //if calling
				else //not calling
					direction = Degrees.GetDegreesBetween(x, y, sx, sy);

			}
		}

		protected override void performDeaths()
		{
			if (hit())
			{
				moveSound?.stop(); // may already be let go if this object ended the game
				base.performDeaths();
			}
		}

		public void call()
		{
			showInList = true;
			isCalling = true;
			z = Mission.player.z;
			direction = Degrees.GetDegreesBetween(x, y, Mission.player.x, Mission.player.y);
			int minutes = (int)(Degrees.getDistanceBetween(x, y, Mission.player.x, Mission.player.y) / speed * 60); // We need the minutes instead of hours here.
			if (minutes <= 1)
				playMessage(DSound.SoundPath + "/rf0.wav");
			else if (minutes >= 2 && minutes <= 9)
				playMessage($"{DSound.SoundPath}/rf{minutes}.wav");
			else
				SelfVoice.NLS("#" + minutes + "&mius.wav", true, true); //playMessage(DSound.SoundPath + "/rf10.wav");
		}

		public void uncall()
		{
			showInList = false;
			direction = Degrees.GetDegreesBetween(x, y, sx, sy);
			isCalling = false;
			isConnecting = false;
			time = 0;
			neutralizeSpeed(1500f);
			if (message != null && DSound.isPlaying(message))
				message.stop();
		}

		public void connectManeuver()
		{
			playMessage(DSound.SoundPath + "/rf14.wav", !Options.isPlayingOnline); // online the game can't stop for it
			isConnecting = true;
			direction = Degrees.getDegreeValue((short)(Mission.player.direction + 180));
			neutralizeSpeed(500f);
			time = Environment.TickCount;
		}

		public void turnAround()
		{
			direction = Degrees.getDegreeValue((short)(direction + 180));
		}

		protected override void useFuel()
		{
			if ((Environment.TickCount - time) / 1000 / 60 >= 5)
			{
				((Aircraft)Mission.player).requestRefuel(true);
			}
		}

		private void playMessage(String o, bool wait)
		{
			if (message != null)
				message.stop();
			message = DSound.LoadSoundAlwaysLoud(o);
			DSound.PlaySound(message, true, false);
			if (wait)
			{
				Interaction.stopAndMute(true);
				SceneSkip skip = new SceneSkip();
				while (DSound.isPlaying(message) && !skip.pressed())
					Thread.Sleep(20);
				message.stop();
				Interaction.resumeAndUnmute();
			} //if wait
		}

		/// <summary>True while a radio call from the refueler is playing.</summary>
		public bool isTalking
		{
			get { return message != null && DSound.isPlaying(message); }
		}

		/// <summary>Cuts off the refueler's radio call.</summary>
		public void stopTalking()
		{
			if (isTalking)
				message.stop();
		}

		private void playMessage(String o)
		{
			playMessage(o, false);
		}

		/// <summary>
		/// Online: the refuel happens at once, without stopping the game. Refuels, rearms and repairs 30 percent, like
		/// <see cref="connect"/>, and counts against the mission's calls. Nothing is saved (strike missions have no save).
		/// </summary>
		public void connectLive()
		{
			playMessage(DSound.SoundPath + "/rf12.wav");
			Aircraft player = (Aircraft)Mission.player;
			player.rearm();
			player.restoreDamage((int)(Mission.player.maxDamagePoints * 0.30));
			player.restartEngine(false);
			// What uncall does, without stopping the radio call.
			isCalling = false;
			showInList = false;
			direction = Degrees.GetDegreesBetween(x, y, sx, sy);
			isConnecting = false;
			time = 0;
			neutralizeSpeed(1500f);
			Mission.refuelCount++;
			player.refuelCallEnded(); // breaks the lock and says so, keeping the radio call playing
		}

		public void connect()
		{
			Interaction.stopAndMute(true);
			playMessage(DSound.SoundPath + "/rf12.wav");
			((Aircraft)Mission.player).rearm();
			((Aircraft)Mission.player).restoreDamage(
				(int)(Mission.player.maxDamagePoints * 0.30));
			((Aircraft)Mission.player).restartEngine(false);
			while (DSound.isPlaying(message))
				Thread.Sleep(500);
			uncall();
			((Aircraft)Mission.player).requestRefuel();
			Mission.refuelCount++;
			if (Options.mode == Options.Modes.mission)
				Mission.writeToFile(); // the story's save; a strike mission has none
			Interaction.resumeAndUnmute();
		}

		public override void save(BinaryWriter w)
		{
			base.save(w);
			w.Write(isConnecting);
			w.Write(isCalling);
			w.Write(time);
			w.Write(sx);
			w.Write(sy);
		}

		public override bool load()
		{
			if (!base.load())
				return false;
			BinaryReader r = Common.inFile;
			isConnecting = r.ReadBoolean();
			isCalling = r.ReadBoolean();
			time = r.ReadInt64();
			sx = r.ReadSingle();
			sy = r.ReadSingle();
			return true;
		}

		public void setHoverPosition(float sx, float sy)
		{
			this.sx = sx;
			this.sy = sy;
			x = sx - 10f;
			y = sy - 10f;
		}

		public void setJuliusHoverPosition()
		{
			setHoverPosition(
								Mission.player.x - 10f, Mission.player.y - 10f);
		}

		public override void silenceLoops()
		{
			if (moveSound != null)
				moveSound?.stop(); // may already be let go if this object ended the game
			base.silenceLoops();
		}

		public override void freeResources()
		{
			base.freeResources();
			DSound.unloadSound(ref moveSound);
		}

	}
}
