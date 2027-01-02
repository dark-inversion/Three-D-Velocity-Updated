/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Android version added in 2026.
*/
using System;
using TDV.Tutorial;
using Action = TDV.Aircraft.Action;

namespace TDV
{
	/// <summary>
	/// How the tutorial and help name the phone's controls. Keep in step with TouchControls.
	/// </summary>
	public sealed class TouchScheme : IControlScheme
	{
		private const string commands = ", in the three finger tap menu";

		public string deviceName
		{
			get { return "touch and tilt"; }
		}

		public string describe(Action a)
		{
			switch (a)
			{
				case Action.throttleUp: return "a swipe up, holding your finger down at the end to keep going";
				case Action.throttleDown: return "a swipe down, holding your finger down at the end to keep going";
				case Action.ascend: return "tilting the far edge of the phone up";
				case Action.descend: return "tilting the far edge of the phone down";
				case Action.bankLeft:
				case Action.turnLeft: return "tilting the phone to the left";
				case Action.bankRight:
				case Action.turnRight: return "tilting the phone to the right";
				case Action.level:
				case Action.levelBank:
				case Action.levelNose: return "holding the phone level again, or shaking it and then holding it the way you like";
				case Action.leftBarrelRoll: return "turning the phone over to the left";
				case Action.rightBarrelRoll: return "turning the phone over to the right";
				case Action.splitS: return "flipping the far edge of the phone quickly up until the screen faces you";
				case Action.fireWeapon: return "a two finger tap, or two fingers held down to keep firing";
				case Action.switchWeapon: return "one finger held still for half a second";
				case Action.activateAfterburners: return "a two finger swipe up";
				case Action.retractLandingGear: return "a three finger swipe left or right";
				case Action.brake: return "a two finger swipe down, keeping both fingers down at the end";
				case Action.nextTarget: return "a swipe right";
				case Action.previousTarget: return "a swipe left";
				case Action.pauseGame: return "a three finger swipe down";
				case Action.exitGame: return "the phone's back gesture";
			}
			string name = TouchControls.commandFor(a);
			return name == null ? null : name + commands;
		}

		public string describe(Readout r)
		{
			switch (r)
			{
				case Readout.altitude: return "a tap in the top left corner";
				case Readout.speed: return "a tap in the top right corner";
				case Readout.course: return "a tap in the bottom left corner";
				case Readout.sector: return "a tap in the bottom right corner";
				case Readout.target: return "a tap in the middle of the screen";
				case Readout.turnRate: return "Turn rate" + commands;
				case Readout.fuel: return "Fuel" + commands;
				case Readout.damage: return "Damage" + commands;
				case Readout.angleOfAttack: return "Nose angle" + commands;
				case Readout.distance: return "Distance flown" + commands;
				case Readout.bankAngle: return "Bank angle" + commands;
				case Readout.statusMenu: return "Readouts" + commands;
			}
			return null;
		}
	}
}
