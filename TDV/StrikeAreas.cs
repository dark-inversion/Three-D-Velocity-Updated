/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Changes (Jan 2 2027, forum request): new file: a mission's goal area and game over area.
* Changes (Jan 2 2027, player request): a game over area for trucks or bombers only.
*/
using System;
using System.Collections.Generic;

namespace TDV
{
	/// <summary>
	/// The part of StrikeMission for a mission's goal area and game over area (StrikeArea). Alone, this game decides. In a co-op
	/// strike each game tells the server when its own pilot enters or leaves the goal area, and when anyone it sees sets off the
	/// game over area; the server ends the mission.
	/// </summary>
	public static partial class StrikeMission
	{
		private static StrikeRules.AreaEntries entries = new StrikeRules.AreaEntries();
		private static StrikeRules.DistanceCalls goalCalls, pilotWarnings, enemyWarnings, allyWarnings;
		private static bool inGoalArea, toldServerInGoal, saidObjectivesDone, saidGoalTooEarly, reportedGameOver;

		private static void resetAreas()
		{
			entries = new StrikeRules.AreaEntries();
			goalCalls = new StrikeRules.DistanceCalls(StrikeRules.GoalAreaCalls, Single.MaxValue);
			pilotWarnings = new StrikeRules.DistanceCalls(StrikeRules.GameOverPilotWarnings, StrikeRules.GameOverRearmMiles);
			enemyWarnings = new StrikeRules.DistanceCalls(StrikeRules.GameOverOtherWarnings, StrikeRules.GameOverRearmMiles);
			allyWarnings = new StrikeRules.DistanceCalls(StrikeRules.GameOverOtherWarnings, StrikeRules.GameOverRearmMiles);
			inGoalArea = toldServerInGoal = saidObjectivesDone = saidGoalTooEarly = reportedGameOver = false;
		}

		/// <summary>The pilot is down: the server has taken them out of the goal area, and a new jet starts again outside it.</summary>
		private static void leftAreas()
		{
			inGoalArea = toldServerInGoal = false;
		}

		/// <summary>
		/// Looks at who is where, twice a second. <paramref name="pilot"/> is the player's jet. True if the mission was lost over the
		/// game over area; only offline, because online the server says so.
		/// </summary>
		private static bool updateAreas(Projector pilot, double minutes)
		{
			if (!current.hasAreas)
				return false;
			if (pilot != null && (downedWatching || pilot.damage <= 0 || pilot.isRequestedTerminated))
				pilot = null;
			if (current.gameOverArea != null && !reportedGameOver)
				watchGameOverArea(current.gameOverArea, pilot);
			if (outcome != StrikeRules.Outcome.none)
				return true;
			if (current.goalArea != null)
				watchGoalArea(current.goalArea, pilot, minutes);
			return false;
		}

		private static void watchGameOverArea(StrikeArea area, Projector pilot)
		{
			if (area.pilots && pilot != null && entries.counts(pilot, area, pilot.x, pilot.y))
			{
				float miles = area.milesFrom(pilot.x, pilot.y);
				if (miles <= 0f)
				{
					gameOver(StrikeMissionSpec.Destroyer.pilot, -1, "you");
					return;
				}
				if (pilotWarnings.due(miles))
					say("Warning: the game over area is close, " + area.from(pilot.x, pilot.y) + ". Turn away!");
			}
			if (area.enemies || area.trucks || area.bombers)
			{
				List<Live> here = new List<Live>();
				lock (sync)
					here.AddRange(enemies.Values);
				Live nearest = null;
				float best = Single.MaxValue;
				foreach (Live l in here)
				{
					if (!area.isFor(l.kind) || l.obj.damage <= 0 || l.obj.isRequestedTerminated || !entries.counts(l.obj, area, l.obj.x, l.obj.y))
						continue;
					float miles = area.milesFrom(l.obj.x, l.obj.y);
					if (miles <= 0f && decidesWhereItIs(l.obj))
					{
						gameOver(StrikeMissionSpec.Destroyer.nobody, l.index, StrikeArea.anEnemy(l.kind));
						return;
					}
					if (miles < best)
					{
						best = miles;
						nearest = l;
					}
				}
				if (nearest != null && enemyWarnings.due(best))
					say("Warning: " + StrikeArea.anEnemy(nearest.kind) + " is " + milesAway(best) + " from the game over area!");
			}
			if (area.allies)
			{
				List<MissionObjectBase> here = new List<MissionObjectBase>(livingAllies());
				here.AddRange(livingGroundAllies());
				MissionObjectBase nearest = null;
				float best = Single.MaxValue;
				foreach (MissionObjectBase a in here)
				{
					if (a.damage <= 0 || a.isRequestedTerminated || !entries.counts(a, area, a.x, a.y))
						continue;
					float miles = area.milesFrom(a.x, a.y);
					if (miles <= 0f && decidesWhereItIs(a))
					{
						gameOver(StrikeMissionSpec.Destroyer.ally, -1, Common.spokenNameOf(a));
						return;
					}
					if (miles < best)
					{
						best = miles;
						nearest = a;
					}
				}
				if (nearest != null && allyWarnings.due(best))
					say("Warning: " + Common.spokenNameOf(nearest) + " is " + milesAway(best) + " from the game over area!");
			}
		}

		/// <summary>In a co-op strike with allies only the game that flies an aircraft knows exactly where it is.</summary>
		private static bool decidesWhereItIs(Projector p)
		{
			return !isShared || flying || !(p is Aircraft);
		}

		private static String milesAway(float miles)
		{
			return StrikeEditorPresets.miles((float)Math.Max(0.1, Math.Round(miles, 1)));
		}

		private static void gameOver(StrikeMissionSpec.Destroyer who, int enemy, String name)
		{
			reportedGameOver = true;
			if (isOnline)
				Client.sendData(CSCommon.buildCMDString(CSCommon.cmd_strikeArea, CSCommon.area_gameOver, (byte)who, (short)enemy));
			else
			{
				failReason = StrikeArea.entered(name);
				outcome = StrikeRules.Outcome.gameOverArea;
			}
		}

		private static void watchGoalArea(StrikeArea area, Projector pilot, double minutes)
		{
			bool inside = pilot != null && area.contains(pilot.x, pilot.y);
			bool entered = inside && !inGoalArea, left = !inside && inGoalArea;
			inGoalArea = inside;
			if (isOnline && pilot != null && inside != toldServerInGoal)
			{
				toldServerInGoal = inside;
				Client.sendData(CSCommon.buildCMDString(CSCommon.cmd_strikeArea, CSCommon.area_goal, inside));
			}
			if (!StrikeRules.objectivesDone(current, leftToDo(), minutes))
			{
				if (entered && !saidGoalTooEarly)
				{
					saidGoalTooEarly = true;
					say("This is the goal area, but the rest of the mission isn't done yet. Come back when it is.");
				}
				return;
			}
			const String waiting = "You're in the goal area. Stay in it until every pilot still flying is here.";
			bool waits = isOnline && area.everyone;
			if (!saidObjectivesDone)
			{
				saidObjectivesDone = true;
				if (pilot == null)
					say("Objectives complete. Now the pilots have to reach the goal area.");
				else if (!inside)
				{
					goalCalls.due(area.milesFrom(pilot.x, pilot.y)); // said here, so not again right away
					say("Objectives complete. Now go to the goal area, " + area.spoken + ": " + area.from(pilot.x, pilot.y) + ".");
				}
				else if (waits)
					say("Objectives complete. " + waiting);
				return;
			}
			if (pilot == null)
				return;
			if (entered && waits)
				say(waiting);
			else if (left)
				say("You left the goal area. It's on " + area.from(pilot.x, pilot.y) + ".");
			else if (!inside && goalCalls.due(area.milesFrom(pilot.x, pilot.y)))
				say("Goal area: " + area.from(pilot.x, pilot.y) + ".");
		}

		/// <summary>Where the areas are, for the status.</summary>
		private static String areasText(Aircraft player)
		{
			bool there = player != null && !downedWatching;
			return StrikeRules.areasStatus(current, StrikeRules.objectivesDone(current, leftToDo(), elapsedMinutes),
				there ? player.x : (float?)null, there ? player.y : (float?)null);
		}
	}
}
