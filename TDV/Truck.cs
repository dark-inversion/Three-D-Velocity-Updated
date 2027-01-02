/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Added Jan 2 2027 (player request): the supply trucks of a strike mission, on either side.
*/
using System;
using BPCSharedComponent.ExtendedAudio;
using BPCSharedComponent.VectorCalculation;

namespace TDV
{
	/// <summary>
	/// A supply truck in a strike mission: a lighter tank engine, and no weapons. It drives to where it was sent and stops there,
	/// patrols, or stays parked.
	/// </summary>
	public class Truck : MissionObjectBase
	{
		/// <summary>Miles an hour: three times a tank's speed.</summary>
		public const float DrivingSpeed = 60f;
		/// <summary>How many semitones higher than a tank's its engine sounds (Cory's choice from samples, Jan 2027).</summary>
		public const float EngineSemitones = 5f;

		private ExtendedAudioBuffer moveSound;
		private bool firstLoad = true;
		private bool sent;

		public Truck(float x, float y, Instructions i)
			: base("tr", i)
		{
			this.x = x;
			this.y = y;
			setSpan(0.01f, 0.01f);
			neutralizeSpeed(0f);
			moveSound = loadSound(soundPath + "e8.wav");
			moveSound.setVolume(Tank.EngineLevel);
			moveSound.setFrequency(EngineSemitones);
			explodeString = soundPath + "d4.wav";
		}

		/// <summary>Where it was sent, in miles from the runway.</summary>
		public float toX { get; private set; }
		public float toY { get; private set; }
		/// <summary>True once it is where it was sent.</summary>
		public bool hasArrived { get; private set; }
		/// <summary>True while it is on its way there.</summary>
		public bool isOnItsWay
		{
			get { return sent && !hasArrived; }
		}

		public float milesToGo
		{
			get { return isOnItsWay ? Degrees.getDistanceBetween(x, y, toX, toY) : 0f; }
		}

		public void sendTo(float toX, float toY)
		{
			this.toX = toX;
			this.toY = toY;
			sent = true;
		}

		/// <summary>The game has said that it arrived.</summary>
		public bool saidArrival;

		/// <summary>Puts it this many miles further along, for a pilot who joins after it set off.</summary>
		public void advance(float miles)
		{
			if (!isOnItsWay || miles <= 0f)
				return;
			float left = milesToGo, share = left <= miles ? 1f : miles / left;
			x += (toX - x) * share;
			y += (toY - y) * share;
			saidArrival = hasArrived = share >= 1f;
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
				moveSound?.stop(); // may already be let go if this object ended the game
				isProjectorStopped = true;
				return;
			}
			if (isRequestedTerminated)
				return;
			drive();
			base.move();
			playSound(moveSound, false, true);
			updateTotalDistance();
		}

		private void drive()
		{
			if (isOnItsWay && Degrees.getDistanceBetween(x, y, toX, toY) <= StrikeRules.TruckArrivedMiles)
				hasArrived = true;
			InstructionNode next = sent || instructions == null ? null : currentNode();
			bool drives = isOnItsWay || (next != null && next.target && Degrees.getDistanceBetween(x, y, next.x, next.y) > StrikeRules.TruckArrivedMiles);
			float want = drives ? DrivingSpeed : 0f;
			if (speed != want)
				neutralizeSpeed(want);
			if (drives)
				direction = sent ? Degrees.GetDegreesBetween(x, y, toX, toY) : Degrees.GetDegreesBetween(x, y, next.x, next.y);
		}

		protected override void performDeaths()
		{
			if (hit())
			{
				moveSound?.stop(); // may already be let go if this object ended the game
				base.performDeaths();
			}
		}

		public override void silenceLoops()
		{
			moveSound?.stop();
			base.silenceLoops();
		}

		public override void freeResources()
		{
			base.freeResources();
			DSound.unloadSound(ref moveSound);
		}
	}
}
