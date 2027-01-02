/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Android version added in 2026.
*/
namespace TDV.Touch
{
	/// <summary>
	/// "Try your controls": what a gesture, or a way of tilting the phone, does in a flight, in words. Keep in step with
	/// TouchControls.
	/// </summary>
	public sealed class GestureHelp
	{
		public const string Intro = "Try your controls. Make any gesture, or tilt the phone, and I'll say what it does in a flight. Nothing will actually happen. "
			+ "The way you hold the phone now is level. To leave, use the phone's back gesture twice in a row.";
		public const string Back = "Back gesture: leaves the game, after a question. In menus, it goes back. Use it again to leave the explorer.";
		public const string Shake = "Shake, then hold still: makes the way you hold the phone level, from then on.";

		// How far the stick must go to be told: about 20 degrees of tilt. Again only after the phone was level.
		private const int farBank = 3, farNose = 3;
		private int bankSaid, noseSaid;

		/// <summary>Where on the screen a gesture is.</summary>
		public static bool Corner(float x, float y, float width, float height, out bool left, out bool top)
		{
			left = x < width * 0.3f;
			top = y < height * 0.4f;
			return (left || x > width * 0.7f) && (top || y > height * 0.6f);
		}

		/// <summary>What a gesture does, or null while it isn't clear yet which one it is.</summary>
		public static string Describe(Gesture g, float width, float height)
		{
			switch (g.kind)
			{
				case GestureKind.tap:
				case GestureKind.singleTap:
				case GestureKind.doubleTap:
					return tap(g, width, height);
				case GestureKind.hold:
					return g.fingers == 1 ? "One finger held still: changes to your next weapon."
						: g.fingers == 2 ? "Two fingers held down: keep firing until you let go."
						: "Three fingers held down: nothing in a flight.";
				case GestureKind.swipe:
					return swipe(g);
				default:
					return null;
			}
		}

		private static string tap(Gesture g, float width, float height)
		{
			if (g.fingers == 3)
				return "Three finger tap: opens the menu of all other commands, anywhere in the game.";
			if (g.fingers == 2)
				return "Two finger tap: fires your weapon once.";
			if (Corner(g.x, g.y, width, height, out bool left, out bool top))
			{
				if (g.kind == GestureKind.singleTap)
					return null; // said at once, as the game does
				return "Tap in the " + (top ? "top" : "bottom") + " " + (left ? "left" : "right") + " corner: says your "
					+ (top ? left ? "altitude" : "speed" : left ? "heading" : "sector") + ".";
			}
			if (g.kind == GestureKind.doubleTap)
				return "Double tap: skips a scene, or goes on with a paused flight. In menus, it chooses.";
			return g.kind == GestureKind.singleTap ? "Tap away from the corners: says your target." : null;
		}

		private static string swipe(Gesture g)
		{
			string name = (g.fingers == 1 ? "Swipe " : g.fingers == 2 ? "Two finger swipe " : "Three finger swipe ") + g.direction + ": ";
			bool sideways = g.direction == SwipeDirection.left || g.direction == SwipeDirection.right;
			if (g.fingers == 1)
				switch (g.direction)
				{
					case SwipeDirection.up: return name + "more throttle. Keep your finger down at the end to keep going.";
					case SwipeDirection.down: return name + "less throttle. Keep your finger down at the end to keep going.";
					case SwipeDirection.right: return name + "next target. In menus, it moves forward.";
					default: return name + "previous target. In menus, it moves back.";
				}
			if (g.fingers == 2)
				return name + (sideways ? "switches your voice chat microphone " + (g.direction == SwipeDirection.right ? "on" : "off") + ", online."
					: g.direction == SwipeDirection.up ? "afterburners for as long as you keep your fingers down. At full throttle they stay on until you throttle down. In menus, it goes to the first item."
					: "brakes for as long as you keep your fingers down. In menus, it goes to the last item.");
			return name + (sideways ? "landing gear up or down."
				: g.direction == SwipeDirection.up ? "makes the way you hold the phone level, and goes back to steering by tilt after a keyboard or gamepad."
				: "pauses the flight, or goes on. Online games can't be paused.");
		}

		/// <summary>What a way of tilting does when it has just been reached, from the stick's position, or null.</summary>
		public string Tilt(int bank, int nose)
		{
			string said = null;
			int side = bank >= farBank ? 1 : bank <= -farBank ? -1 : 0;
			if (side != 0 && side != bankSaid)
				said = side > 0 ? "Tilted right: banks and turns right. Further over turns tighter." : "Tilted left: banks and turns left. Further over turns tighter.";
			int end = nose >= farNose ? 1 : nose <= -farNose ? -1 : 0;
			if (end != 0 && end != noseSaid)
				said = (said == null ? "" : said + " ") + (end > 0 ? "Far edge up: raises the nose, to climb." : "Far edge down: lowers the nose, to dive.");
			if (side != 0 || bank == 0)
				bankSaid = side;
			if (end != 0 || nose == 0)
				noseSaid = end;
			return said;
		}

		public static string Describe(TiltMove move)
		{
			switch (move)
			{
				case TiltMove.hardTurn: return "Tilted back and well over to one side: the tightest turn.";
				case TiltMove.rollLeft: return "Turned over to the left: barrel roll left, until you turn it back.";
				case TiltMove.rollRight: return "Turned over to the right: barrel roll right, until you turn it back.";
				case TiltMove.splitS: return "Far edge flipped up quickly: split S, a half loop down that turns you around and costs a lot of height.";
				default: return null;
			}
		}
	}
}
