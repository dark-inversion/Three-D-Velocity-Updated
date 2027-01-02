/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Added Jan 2 2027 (player request): the enemy's aircraft carrier in a strike mission.
*/
using System;
using BPCSharedComponent.ExtendedAudio;

namespace TDV
{
	/// <summary>
	/// The enemy's carrier in a strike mission. It is a battleship that takes far more to sink, and StrikeMission launches its
	/// fighters. It sounds like the player's own carrier, but lower. Not an AircraftCarrier, which the player's shots pass by.
	/// </summary>
	public class EnemyCarrier : BattleShip
	{
		/// <summary>How many semitones lower than the player's carrier it sounds (Cory's choice from samples, Jan 2027).</summary>
		public const float EngineSemitones = -8f;
		/// <summary>About 20 missiles, or 3 cruise missiles.</summary>
		public const int Points = 3000;
		/// <summary>The most a cruise missile or an allied chopper's missile takes off it. They destroy anything else.</summary>
		public const int MostFromOneHit = 1000;
		/// <summary>Its fighters are this high as they come off the deck, in feet.</summary>
		public const float LaunchFeet = 2000f;

		/// <summary>In a co-op strike: told how much one of this pilot's hits took off it, because every pilot's game has its own copy.</summary>
		public Action<int> tellHit;

		public EnemyCarrier(float x, float y, Instructions i)
			: base(x, y, i, "ec")
		{
			neutralizeSpeed(30f);
			setDamagePoints(Points);
			moveSound.setFrequency(EngineSemitones);
		}

		/// <summary>What a hit that would destroy anything else does to this target.</summary>
		public static int limited(Projector target, int damage)
		{
			return target is EnemyCarrier ? Math.Min(damage, MostFromOneHit) : damage;
		}

		public override void hit(int decrementValue, Interaction.Cause cause)
		{
			bool was = damage > 0;
			base.hit(decrementValue, cause);
			if (was && damage > 0 && decrementValue > 0)
				tellHit?.Invoke(decrementValue);
		}

		/// <summary>Another pilot's hit on their copy. It never sinks this one: the game that sinks it says so itself.</summary>
		public void hitElsewhere(int amount)
		{
			if (damage > 1)
				base.hit(Math.Min(amount, damage - 1), Interaction.Cause.destroyedByWeapon);
		}

		public override void move()
		{
			moveSound?.setVolume(AircraftCarrier.engineVolume(DSound.MilesFromListener(x, z, y)));
			base.move();
		}
	}
}
