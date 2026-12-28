/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Changes (Dec 2026, balancing): the respawn wait and whether it grows can be set.
*/
using System;
using System.Collections.Generic;
using System.IO;
using P = TDV.StrikeEditorPresets;

namespace TDV
{
	/// <summary>
	/// The spoken mission editor, under Strike missions: build a mission from menus of preset choices (what, how
	/// many, which way, how far, how spread out, when it arrives), hear it back, and save it as a mission file in
	/// data/missions, where it can be flown or sent to someone else.
	/// </summary>
	public static class StrikeMissionEditor
	{
		/// <summary>
		/// The editor's first menu: make a new mission, change one, or delete one of your own.
		/// Returns a mission to fly now, or null.
		/// </summary>
		public static StrikeMissionSpec run()
		{
			while (true) {
				List<String> items = new List<String> { "Make a new mission", "Change a mission (the game's own are saved as your copy)", "Delete one of your missions" };
				if (PhoneEditing.on)
					items.Add("Open a mission from a file");
				int c = Common.GenerateMenu(PhoneEditing.on ? "Mission editor." : "Mission editor. Missions you make are saved as files in " + StrikeMission.userFolder + ".",
					items.ToArray());
				if (c < 0)
					return null;
				StrikeMissionSpec fly = null;
				if (c == 0)
					fly = edit(new StrikeMissionSpec { name = "" }, null);
				else if (c == 1) {
					StrikeMissionSpec m = pick("Which mission do you want to change?", true, out String path);
					if (m != null)
						fly = edit(m, path);
				} else if (c == 2)
					deleteOne();
				else
					openMission();
				if (fly != null)
					return fly;
			}
		}

		/// <summary>Adds a mission from a file the player chooses, for example one that someone sent them.</summary>
		private static void openMission()
		{
			try {
				String text = PhoneEditing.open();
				if (text == null)
					return;
				StrikeMissionSpec m = StrikeMissionSpec.parse(text);
				Directory.CreateDirectory(StrikeMission.userFolder);
				String path = fileFor(m);
				if (File.Exists(path)) {
					PhoneEditing.SameName same = PhoneEditing.askSameName("mission", m.name);
					if (same == PhoneEditing.SameName.cancel)
						return;
					String name = m.name;
					for (int n = 2; same == PhoneEditing.SameName.keepBoth && File.Exists(path) && n < 1000; n++) {
						m.name = name + " " + n;
						path = fileFor(m);
					}
				}
				File.WriteAllText(path, m.toText());
				say("Added " + m.name + ". It's in the list of strike missions.");
			} catch (FormatException) {
				say("That file isn't a strike mission, or something in it is wrong. Mission files end in " + StrikeMissionSpec.Extension + ".");
			} catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) {
				say("The file couldn't be opened: " + e.Message);
			}
		}

		private static String fileFor(StrikeMissionSpec m)
		{
			return Path.Combine(StrikeMission.userFolder, StrikeMissionSpec.fileNameFor(m.name));
		}

		private static void share(StrikeMissionSpec m)
		{
			String problem = P.problem(m);
			if (problem != null) {
				say("Can't share it yet. " + problem);
				return;
			}
			try {
				PhoneEditing.share(StrikeMissionSpec.fileNameFor(m.name), m.toText());
			} catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) {
				say("The mission couldn't be shared: " + e.Message);
			}
		}

		private static StrikeMissionSpec pick(String intro, bool includeBuiltIn, out String path)
		{
			path = null;
			List<StrikeMissionSpec> list = includeBuiltIn ? StrikeMission.builtIn() : new List<StrikeMissionSpec>();
			int ownStart = list.Count;
			list.AddRange(StrikeMission.userMissions(null));
			if (list.Count == 0) {
				say("You haven't made any missions yet.");
				return null;
			}
			String[] items = new String[list.Count];
			for (int i = 0; i < list.Count; i++)
				items[i] = list[i].name + (i >= ownStart ? ", your mission" : ", comes with the game");
			int c = Common.GenerateMenu(intro, items);
			if (c < 0)
				return null;
			if (c >= ownStart)
				path = list[c].source;
			return list[c];
		}

		private static void deleteOne()
		{
			StrikeMissionSpec m = pick("Which of your missions do you want to delete?", false, out String path);
			if (m == null || path == null)
				return;
			if (Common.GenerateMenu("Delete " + m.name + "? This can't be undone.", new[] { "No", "Yes, delete it" }) != 1)
				return;
			try {
				File.Delete(path);
				say(m.name + " deleted.");
			} catch (Exception e) {
				say("Couldn't delete it: " + e.Message);
			}
		}

		/// <summary>
		/// The menu for one mission. <paramref name="path"/> is the file it was read from, or null for a new mission
		/// or a copy of one of the game's own. Returns the mission if the player chose to save and fly it.
		/// </summary>
		private static StrikeMissionSpec edit(StrikeMissionSpec m, String path)
		{
			bool changed = false;
			int pos = 0;
			if (m.name.Length == 0) {
				String n = ask("Name the mission.", "");
				if (n == null)
					return null;
				m.name = n;
				changed = true;
			}
			while (true) {
				changed |= m.tidyGroupPlans();
				List<String> items = new List<String> {
					"Hear the whole mission",
					"Add enemies or the carrier",
					"Objects: " + m.objectCount + ". Change or remove one",
					"Groups: " + (m.groups.Count == 0 ? "none" : m.groups.Count.ToString()) + ". Make or change one",
					"Goal: " + (m.goal == StrikeMissionSpec.Goal.defend ? "defend the carrier" : "destroy every enemy"),
					"Time limit: " + P.minutes(m.timeLimit),
					"Night: " + (m.night ? "yes, short radar" : "no"),
					"Difficulty: " + P.difficultyName(m.difficulty),
					"Name: " + m.name,
					"Briefing: " + (m.briefing.Length > 0 ? m.briefing : "written by the game from the objects"),
					"Success message: " + (m.success.Length > 0 ? m.success : "none"),
					"Failure message: " + (m.failure.Length > 0 ? m.failure : "none"),
					"Mid-air refueler: " + (m.refuels > 0 ? m.refuels + (m.refuels == 1 ? " call" : " calls") : "none"),
					"Carrier landing to rearm and repair: " + (m.carrierLanding ? "yes" : "no"),
					"Respawns in co-op: " + P.respawns(m.respawns),
					"Respawn wait: " + P.seconds(m.respawnWait),
					"Respawn wait grows by " + P.seconds(StrikeMissionSpec.RespawnWaitStep) + " each time: " + (m.respawnWaitGrows ? "yes" : "no"),
					"Save",
					"Save and fly it now"
				};
				if (PhoneEditing.on)
					items.Add("Share this mission");
				int c = Common.GenerateMenu("Editing " + m.name + ".", items.ToArray(), pos);
				if (c < 0) {
					if (!changed || Common.GenerateMenu("Leave without saving your changes?", new[] { "No, keep editing", "Yes, leave" }) == 1)
						return null;
					continue;
				}
				pos = c;
				switch (c) {
					case 0:
						say(P.summary(m));
						break;
					case 1:
						changed |= addObjects(m);
						break;
					case 2:
						changed |= changeObjects(m);
						break;
					case 3:
						changed |= groups(m);
						break;
					case 4:
						m.goal = m.goal == StrikeMissionSpec.Goal.destroy ? StrikeMissionSpec.Goal.defend : StrikeMissionSpec.Goal.destroy;
						changed = true;
						if (m.goal == StrikeMissionSpec.Goal.defend && !m.hasCarrier)
							say("A defend mission needs a carrier. Add one under Add enemies or the carrier.");
						break;
					case 5: {
							int t = choose("Time limit. In a destroy mission, running out of time loses. In a defend mission, holding out until then wins.",
								P.TimeLimits, P.minutes, m.timeLimit);
							if (t >= 0) {
								m.timeLimit = P.TimeLimits[t];
								changed = true;
							}
							break;
						}
					case 6:
						m.night = !m.night;
						changed = true;
						break;
					case 7: {
							int d = Common.GenerateMenu("Difficulty. The mission list is sorted by it.",
								new[] { P.difficultyName(1), P.difficultyName(2), P.difficultyName(3), P.difficultyName(4), P.difficultyName(5) }, m.difficulty - 1);
							if (d >= 0) {
								m.difficulty = d + 1;
								changed = true;
							}
							break;
						}
					case 8: {
							String n = ask("Name", m.name);
							if (n != null) {
								m.name = n;
								changed = true;
							}
							break;
						}
					case 9:
						changed |= askText("Briefing, said at the start. Leave it empty for the game to write one.", ref m.briefing);
						break;
					case 10:
						changed |= askText("Said when the mission is won. Can be empty.", ref m.success);
						break;
					case 11:
						changed |= askText("Said when the mission is lost. Can be empty.", ref m.failure);
						break;
					case 12: {
							int[] calls = { 0, 1, 2, 3, 5, 7 };
							int r = choose("How many times can pilots call the mid-air refueler" + (PhoneEditing.on ? "" : " with F") + "? It refuels, rearms and repairs some damage.",
								calls, x => x == 0 ? "No refueler" : x + (x == 1 ? " call" : " calls"), m.refuels);
							if (r >= 0) {
								m.refuels = calls[r];
								changed = true;
							}
							break;
						}
					case 13:
						if (!m.carrierLanding && !m.hasCarrier) {
							say("Carrier landing needs a carrier. Add one under Add enemies or the carrier.");
							break;
						}
						m.carrierLanding = !m.carrierLanding;
						changed = true;
						if (m.carrierLanding)
							say("Pilots can " + (PhoneEditing.on ? "land on the carrier with the refueler command" : "press F to land on the carrier") + ", then rearm, repair and be launched again.");
						break;
					case 14: {
							int r = choose("How many times can each pilot respawn in a co-op strike? A pilot who is shot down watches, and can " + (PhoneEditing.on ? "double tap" : "press Enter") + " to respawn after " + P.respawnWait(m) + ".",
								P.Respawns, P.respawns, m.respawns);
							if (r >= 0) {
								m.respawns = P.Respawns[r];
								changed = true;
							}
							break;
						}
					case 15: {
							int r = choose("How long does a shot-down pilot wait before they can respawn in a co-op strike?",
								P.RespawnWaits, P.seconds, m.respawnWait);
							if (r >= 0) {
								m.respawnWait = P.RespawnWaits[r];
								changed = true;
								if (m.respawns == 0)
									say("This mission has no respawns yet. Set how many under Respawns in co-op.");
							}
							break;
						}
					case 16:
						m.respawnWaitGrows = !m.respawnWaitGrows;
						changed = true;
						say(m.respawnWaitGrows
							? "Each time a pilot respawns, their next wait is " + P.seconds(StrikeMissionSpec.RespawnWaitStep) + " longer."
							: "The wait is the same every time.");
						break;
					case 17:
					case 18: {
							String saved = save(m, ref path);
							if (saved == null)
								break;
							changed = false;
							if (c == 18)
								return StrikeMissionSpec.parse(File.ReadAllText(saved));
							break;
						}
					case 19:
						share(m);
						break;
				}
			}
		}

		/// <summary>
		/// Adds one line of objects, step by step. Returns true if something was added.
		/// <paramref name="group"/> puts them in that group; 0 is no group.
		/// </summary>
		private static bool addObjects(StrikeMissionSpec m, int group = 0)
		{
			List<StrikeMissionSpec.Kind> kinds = new List<StrikeMissionSpec.Kind>(P.Kinds);
			if (m.hasCarrier || group != 0)
				kinds.Remove(StrikeMissionSpec.Kind.carrier); // only one, and it's yours: not in a group of enemies
			String[] kindItems = kinds.ConvertAll(P.kindDescription).ToArray();
			int k = Common.GenerateMenu("What do you want to add?", kindItems);
			if (k < 0)
				return false;
			StrikeMissionSpec.Placement p = new StrikeMissionSpec.Placement { kind = kinds[k], group = group };
			if (p.kind != StrikeMissionSpec.Kind.carrier) {
				int n = choose("How many?", P.Counts, x => x.ToString(), 1);
				if (n < 0)
					return false;
				p.count = P.Counts[n];
			}
			int how = Common.GenerateMenu("Where do they go?", new[] { "A direction and distance from the runway", PhoneEditing.on ? "In a sector, such as C 12" : "In a sector you type, such as C 12" });
			if (how < 0)
				return false;
			if (how == 1) {
				if (!askSector(p))
					return false;
			} else {
				String[] dirs = Array.ConvertAll(P.Directions, d => d.Key);
				int dir = Common.GenerateMenu("Which way from the runway?", dirs);
				if (dir < 0)
					return false;
				p.course = P.Directions[dir].Value;
				int dist = choose("How far from the runway?", P.Distances, P.miles, 20);
				if (dist < 0)
					return false;
				p.miles = P.Distances[dist];
			}
			if (p.count > 1) {
				String[] spreadItems = new String[P.Spreads.Length + 1];
				spreadItems[0] = "All in one spot";
				for (int i = 0; i < P.Spreads.Length; i++)
					spreadItems[i + 1] = "In a circle " + P.miles(P.Spreads[i]) + " out";
				int s = Common.GenerateMenu("How spread out?", spreadItems, 3);
				if (s < 0)
					return false;
				p.spread = s == 0 ? 0f : P.Spreads[s - 1];
			}
			if (p.kind == StrikeMissionSpec.Kind.tank || p.kind == StrikeMissionSpec.Kind.battleship) {
				List<String> moves = new List<String> { "Stay where they are" };
				foreach (float pr in P.Patrols)
					moves.Add("Patrol a square " + P.miles(pr) + " across");
				if (m.hasCarrier)
					moves.Add("Head for the carrier and attack it");
				int mv = Common.GenerateMenu("What do they do?", moves.ToArray());
				if (mv < 0)
					return false;
				if (mv >= 1 && mv <= P.Patrols.Length)
					p.patrol = P.Patrols[mv - 1];
				else if (mv > P.Patrols.Length)
					p.attacks = true;
			}
			if (p.isAircraft) {
				List<String> moves = new List<String> { "Chase you wherever you go" };
				foreach (float pr in P.AircraftPatrols)
					moves.Add("Patrol a square " + P.miles(pr) + " across, and attack when you come within " + P.miles(StrikeOrders.PatrolEngageMiles));
				moves.Add("Run away when you come within " + P.miles(StrikeOrders.FleeMiles));
				if (m.hasCarrier)
					moves.Add("Chase you and the carrier: head for the carrier, and attack you when you come within " + P.miles(StrikeOrders.CarrierAttackerEngageMiles));
				int mv = Common.GenerateMenu("What do they do?", moves.ToArray());
				if (mv < 0)
					return false;
				if (mv >= 1 && mv <= P.AircraftPatrols.Length)
					p.patrol = P.AircraftPatrols[mv - 1];
				else if (mv == P.AircraftPatrols.Length + 1)
					p.flees = true;
				else if (mv > P.AircraftPatrols.Length + 1)
					p.attacks = true;
				int rk = Common.GenerateMenu("How good are the pilots?", Array.ConvertAll(P.Ranks, PilotSkill.description),
					Array.IndexOf(P.Ranks, PilotRank.regular));
				if (rk < 0)
					return false;
				p.rank = P.Ranks[rk];
			}
			if (p.kind != StrikeMissionSpec.Kind.carrier) {
				int a = choose("When do they arrive?", P.Arrivals, x => x == 0 ? "There from the start" : "After " + P.minutes(x), 0);
				if (a < 0)
					return false;
				p.after = P.Arrivals[a];
			}
			m.placements.Add(p);
			String problem = P.problem(m);
			if (problem != null && (problem.Contains("objects; the most") || problem.Contains("Line"))) {
				m.placements.Remove(p);
				say("Not added: " + problem);
				return false;
			}
			say("Added " + P.describe(p) + ".");
			return true;
		}

		/// <summary>
		/// Asks for a sector until one on the map is typed. False if the player gives up
		/// (Escape or nothing typed).
		/// </summary>
		private static bool askSector(StrikeMissionSpec.Placement p)
		{
			if (PhoneEditing.on) {
				String picked;
				if (!PhoneEditing.pickSector(out picked))
					return false;
				if (picked != null && p.setSector(picked))
					return true;
			}
			while (true) {
				String t = ask("Sector, as the sector key says it, such as C 12", "");
				if (t == null)
					return false;
				if (!p.setSector(t)) {
					say($"{t} isn't a sector on the map.");
					continue;
				}
				return true;
			}
		}

		/// <summary>Lists the objects; picking one offers to remove it or add another like it.</summary>
		private static bool changeObjects(StrikeMissionSpec m)
		{
			if (m.placements.Count == 0) {
				say("There are no objects yet.");
				return false;
			}
			String[] items = m.placements.ConvertAll(P.describe).ToArray();
			int c = Common.GenerateMenu("Objects. Choose one to remove or copy it.", items);
			if (c < 0)
				return false;
			StrikeMissionSpec.Placement p = m.placements[c];
			bool carrier = p.kind == StrikeMissionSpec.Kind.carrier;
			int a = Common.GenerateMenu(P.describe(p) + ".", carrier ? new[] { "Remove", "Copy it, then change the copy's direction", "Back" }
				: new[] { "Remove", "Copy it, then change the copy's direction", "Group: " + (p.group > 0 ? p.group.ToString() : "none") + ". Change it", "Back" });
			if (a == 0) {
				m.placements.RemoveAt(c);
				if (p.kind == StrikeMissionSpec.Kind.carrier)
					foreach (StrikeMissionSpec.Placement q in m.placements)
						q.attacks = false; // nothing left to attack
				if (p.kind == StrikeMissionSpec.Kind.carrier)
					m.carrierLanding = false; // nothing left to land on
				say("Removed.");
				return true;
			}
			if (a == 1) {
				if (p.kind == StrikeMissionSpec.Kind.carrier) {
					say("There can only be one carrier.");
					return false;
				}
				String[] dirs = Array.ConvertAll(P.Directions, d => d.Key);
				int dir = Common.GenerateMenu("Which way from the runway for the copy?", dirs);
				if (dir < 0)
					return false;
				StrikeMissionSpec.Placement copy = new StrikeMissionSpec.Placement {
					kind = p.kind, count = p.count, miles = p.miles, spread = p.spread, patrol = p.patrol,
					attacks = p.attacks, flees = p.flees, rank = p.rank, group = p.group, after = p.after, course = P.Directions[dir].Value
				};
				m.placements.Add(copy);
				if (P.problem(m) != null && P.problem(m).Contains("objects; the most")) {
					m.placements.Remove(copy);
					say("Not added: " + P.problem(m));
					return false;
				}
				say("Added " + P.describe(copy) + ".");
				return true;
			}
			if (a == 2 && !carrier)
				return assignGroup(m, p);
			return false;
		}

		/// <summary>Asks which group a line of objects goes in: none, one there is, or a new one. True if it changed.</summary>
		private static bool assignGroup(StrikeMissionSpec m, StrikeMissionSpec.Placement p)
		{
			List<int> have = m.groups;
			int fresh = m.nextFreeGroup();
			List<String> items = new List<String> { "No group" };
			foreach (int g in have)
				items.Add(P.describeGroup(m, g));
			if (fresh > 0)
				items.Add("A new group, group " + fresh);
			int at = p.group > 0 ? have.IndexOf(p.group) + 1 : 0;
			int c = Common.GenerateMenu("Which group for " + P.describe(p) + "?", items.ToArray(), at);
			if (c < 0)
				return false;
			int chosen = c == 0 ? 0 : c <= have.Count ? have[c - 1] : fresh;
			if (chosen == p.group)
				return false;
			p.group = chosen;
			say(chosen == 0 ? "In no group now." : "In group " + chosen + " now.");
			return true;
		}

		/// <summary>
		/// The groups menu. A group is a set of lines of objects, of any kinds, that share a number; the game gives
		/// each object its group's number for group tactics. A group lasts as long as something is in it.
		/// </summary>
		private static bool groups(StrikeMissionSpec m)
		{
			bool changed = false;
			while (true) {
				List<int> have = m.groups;
				int fresh = m.nextFreeGroup();
				List<String> items = new List<String>();
				foreach (int g in have)
					items.Add(P.describeGroup(m, g));
				if (fresh > 0)
					items.Add("Make a new group");
				if (items.Count == 0) {
					say("There are already " + StrikeMissionSpec.MaxGroups + " groups, the most a mission can have.");
					return changed;
				}
				int c = Common.GenerateMenu(have.Count == 0 ? "Groups. There are none yet. A group is any objects you want to act together."
					: "Groups. Choose one to change it.", items.ToArray());
				if (c < 0)
					return changed;
				changed |= editGroup(m, c < have.Count ? have[c] : fresh);
			}
		}

		/// <summary>
		/// Asks how a group acts (offensive, defensive, neutral, or no group tactics) and, for the first two, what it
		/// goes for or protects. True if the mission changed.
		/// </summary>
		private static bool groupTactics(StrikeMissionSpec m, int group)
		{
			GroupStance[] stances = { GroupStance.none, GroupStance.offensive, GroupStance.defensive, GroupStance.neutral };
			GroupPlan now = m.planFor(group);
			int st = Common.GenerateMenu("How does group " + group + " act? With group tactics, the group's settings replace its objects' own orders.",
				Array.ConvertAll(stances, P.stanceDescription), now == null ? 0 : Array.IndexOf(stances, now.stance));
			if (st < 0)
				return false;
			if (stances[st] == GroupStance.none) {
				bool had = m.groupPlans.Remove(group);
				if (had)
					say("Group " + group + " has no group tactics now.");
				return had;
			}
			GroupPlan g = new GroupPlan { number = group, stance = stances[st] };
			if (g.stance == GroupStance.offensive) {
				List<String> items = new List<String> { "The pilots" };
				if (m.hasCarrier)
					items.Add("The carrier");
				items.Add("A sector");
				int t = Common.GenerateMenu("What does group " + group + " go for?", items.ToArray());
				if (t < 0)
					return false;
				if (t == 0)
					g.objective = GroupObjective.pilots;
				else if (m.hasCarrier && t == 1)
					g.objective = GroupObjective.carrier;
				else if (!askGroupSector(g))
					return false;
			} else if (g.stance == GroupStance.defensive) {
				List<int> others = m.groups;
				others.Remove(group);
				List<String> items = new List<String> { "Its own ground objects", "A sector" };
				foreach (int o in others)
					items.Add(P.describeGroup(m, o));
				int t = Common.GenerateMenu("What does group " + group + " protect?", items.ToArray());
				if (t < 0)
					return false;
				if (t == 1) {
					if (!askGroupSector(g))
						return false;
				} else if (t >= 2) {
					g.objective = GroupObjective.group;
					g.otherGroup = others[t - 2];
				}
			}
			m.groupPlans[group] = g;
			say("Group " + group + " is " + g.spoken() + ".");
			return true;
		}

		/// <summary>Asks for the sector a group goes for or protects. False if the player gives up.</summary>
		private static bool askGroupSector(GroupPlan g)
		{
			StrikeMissionSpec.Placement probe = new StrikeMissionSpec.Placement();
			if (!askSector(probe))
				return false;
			g.objective = GroupObjective.sector;
			g.sector = probe.sector;
			return true;
		}

		/// <summary>The menu for one group, new or not. True if the mission changed.</summary>
		private static bool editGroup(StrikeMissionSpec m, int group)
		{
			bool changed = false;
			int pos = 0;
			while (true) {
				changed |= m.tidyGroupPlans();
				List<StrikeMissionSpec.Placement> members = m.groupMembers(group);
				bool empty = members.Count == 0;
				GroupPlan plan = m.planFor(group);
				String[] items = {
					"Hear the group",
					"How it acts: " + (plan != null ? plan.spoken() : "each object follows its own orders"),
					"Add new enemies to it",
					"Add objects already in the mission",
					"Take objects out of it",
					"Set when the whole group arrives",
					"Break up the group. Its objects stay in the mission",
					"Remove the group and its objects from the mission"
				};
				int c = Common.GenerateMenu(empty ? "Group " + group + ". Nothing is in it yet." : P.describeGroup(m, group) + ".", items, pos);
				if (c < 0)
					return changed;
				pos = c;
				if (empty && c != 2 && c != 3) {
					say("Nothing is in the group yet.");
					continue;
				}
				switch (c) {
					case 0:
						say(P.describeGroup(m, group) + ".");
						break;
					case 1:
						changed |= groupTactics(m, group);
						break;
					case 2:
						changed |= addObjects(m, group);
						break;
					case 3: {
							List<StrikeMissionSpec.Placement> others = m.placements.FindAll(p => p.group != group && p.kind != StrikeMissionSpec.Kind.carrier);
							if (others.Count == 0) {
								say("There are no other objects to add.");
								break;
							}
							int o = Common.GenerateMenu("Which objects go in group " + group + "? Objects in another group move to this one.",
								others.ConvertAll(P.describe).ToArray());
							if (o < 0)
								break;
							others[o].group = group;
							changed = true;
							say("Added to group " + group + ".");
							break;
						}
					case 4: {
							int o = Common.GenerateMenu("Which objects come out of group " + group + "? They stay in the mission.",
								members.ConvertAll(P.describe).ToArray());
							if (o < 0)
								break;
							members[o].group = 0;
							changed = true;
							say("Taken out.");
							break;
						}
					case 5: {
							int a = choose("When does group " + group + " arrive?", P.Arrivals, x => x == 0 ? "There from the start" : "After " + P.minutes(x), members[0].after);
							if (a < 0)
								break;
							foreach (StrikeMissionSpec.Placement p in members)
								p.after = P.Arrivals[a];
							changed = true;
							say(P.Arrivals[a] == 0 ? "The whole group is there from the start." : "The whole group arrives after " + P.minutes(P.Arrivals[a]) + ".");
							break;
						}
					case 6:
						foreach (StrikeMissionSpec.Placement p in members)
							p.group = 0;
						say("Group " + group + " broken up. Its objects are still in the mission.");
						return true;
					case 7:
						if (Common.GenerateMenu("Remove group " + group + " and everything in it from the mission?", new[] { "No", "Yes, remove them" }) != 1)
							break;
						foreach (StrikeMissionSpec.Placement p in members)
							m.placements.Remove(p);
						say("Group " + group + " and its objects removed.");
						return true;
				}
			}
		}

		/// <summary>Saves the mission in data/missions. Returns the file it was saved to, or null if it wasn't saved.</summary>
		private static String save(StrikeMissionSpec m, ref String path)
		{
			String problem = P.problem(m);
			if (problem != null) {
				say("Can't save yet. " + problem);
				return null;
			}
			try {
				Directory.CreateDirectory(StrikeMission.userFolder);
				String target = path;
				if (target == null) {
					target = Path.Combine(StrikeMission.userFolder, StrikeMissionSpec.fileNameFor(m.name));
					if (File.Exists(target)
						&& Common.GenerateMenu("You already have a mission saved as " + Path.GetFileName(target) + ". Replace it?", new[] { "No", "Yes, replace it" }) != 1)
						return null;
				}
				File.WriteAllText(target, m.toText());
				path = target;
				m.source = target;
				say("Saved as " + Path.GetFileName(target) + ". " + (PhoneEditing.on ? "To send it to someone, choose Share this mission." : "To share it, send that file from " + StrikeMission.userFolder + "."));
				return target;
			} catch (Exception e) {
				say("Couldn't save: " + e.Message);
				return null;
			}
		}

		private static int choose(String intro, float[] values, Func<float, String> name, float current)
		{
			String[] items = Array.ConvertAll(values, v => name(v));
			int at = Math.Max(0, Array.IndexOf(values, current));
			return Common.GenerateMenu(intro, items, at);
		}

		private static int choose(String intro, int[] values, Func<int, String> name, int current)
		{
			String[] items = Array.ConvertAll(values, v => name(v));
			int at = Math.Max(0, Array.IndexOf(values, current));
			return Common.GenerateMenu(intro, items, at);
		}

		/// <summary>Asks for a line of text. Null if the player pressed Escape or typed nothing.</summary>
		private static String ask(String label, String current)
		{
			SapiSpeech.speak(label + (current.Length > 0 ? ". Now: " + current : ""), SapiSpeech.SpeakFlag.interruptable);
			String t = Common.mainGUI.receiveInput(current, false, label);
			if (t == null || Common.mainGUI.inputCanceled || t.Trim().Length == 0)
				return null;
			return t.Trim().Replace('\n', ' ').Replace('\r', ' ');
		}

		/// <summary>Asks for text that may be left empty. Escape keeps what was there.</summary>
		private static bool askText(String label, ref String value)
		{
			SapiSpeech.speak(label + (value.Length > 0 ? " Now: " + value : ""), SapiSpeech.SpeakFlag.interruptable);
			String t = Common.mainGUI.receiveInput(value, false, label);
			if (t == null || Common.mainGUI.inputCanceled)
				return false;
			value = t.Trim().Replace('\n', ' ').Replace('\r', ' ');
			return true;
		}

		private static void say(String text)
		{
			SapiSpeech.speak(text, SapiSpeech.SpeakFlag.interruptable);
		}
	}
}
