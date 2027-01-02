/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Changes (Dec 29 2026, forum request): separate menus for hostile and allied forces, allied fighters, and a jet for each group of fighters.
* Changes (Dec 30 2026, forum request): allies can start landed on the runway or the carrier; allied choppers.
* Changes (Dec 30 2026, player request): enemy skill.
* Changes (Dec 30 2026): classic or realistic enemy choppers.
* Changes (Jan 2 2027, forum request): must kill and don't kill targets.
* Changes (Jan 2 2027, forum request): a goal area and a game over area.
* Changes (Jan 2 2027, player request): heavy bombers, supply trucks, enemy carriers and the escort goal.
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
			while (true)
			{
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
				else if (c == 1)
				{
					StrikeMissionSpec m = pick("Which mission do you want to change?", true, out String path);
					if (m != null)
						fly = edit(m, path);
				}
				else if (c == 2)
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
			try
			{
				String text = PhoneEditing.open();
				if (text == null)
					return;
				StrikeMissionSpec m = StrikeMissionSpec.parse(text);
				Directory.CreateDirectory(StrikeMission.userFolder);
				String path = fileFor(m);
				if (File.Exists(path))
				{
					PhoneEditing.SameName same = PhoneEditing.askSameName("mission", m.name);
					if (same == PhoneEditing.SameName.cancel)
						return;
					String name = m.name;
					for (int n = 2; same == PhoneEditing.SameName.keepBoth && File.Exists(path) && n < 1000; n++)
					{
						m.name = name + " " + n;
						path = fileFor(m);
					}
				}
				File.WriteAllText(path, m.toText());
				say("Added " + m.name + ". It's in the list of strike missions.");
			}
			catch (FormatException)
			{
				say("That file isn't a strike mission, or something in it is wrong. Mission files end in " + StrikeMissionSpec.Extension + ".");
			}
			catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
			{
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
			if (problem != null)
			{
				say("Can't share it yet. " + problem);
				return;
			}
			try
			{
				PhoneEditing.share(StrikeMissionSpec.fileNameFor(m.name), m.toText());
			}
			catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
			{
				say("The mission couldn't be shared: " + e.Message);
			}
		}

		private static StrikeMissionSpec pick(String intro, bool includeBuiltIn, out String path)
		{
			path = null;
			List<StrikeMissionSpec> list = includeBuiltIn ? StrikeMission.builtIn() : new List<StrikeMissionSpec>();
			int ownStart = list.Count;
			list.AddRange(StrikeMission.userMissions(null));
			if (list.Count == 0)
			{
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
			try
			{
				File.Delete(path);
				say(m.name + " deleted.");
			}
			catch (Exception e)
			{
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
			if (m.name.Length == 0)
			{
				String n = ask("Name the mission.", "");
				if (n == null)
					return null;
				m.name = n;
				changed = true;
			}
			while (true)
			{
				changed |= m.tidyGroupPlans();
				List<String> items = new List<String> {
					"Hear the whole mission",
					"Add hostile forces",
					"Add allied forces: fighters, choppers, ground units and ships on your side, or the aircraft carrier",
					"Objects: " + m.objectCount + ". Change or remove one",
					"Groups: " + (m.groups.Count == 0 ? "none" : m.groups.Count.ToString()) + ". Make or change one",
					"Goal: " + P.goal(m),
					"Time limit: " + P.minutes(m.timeLimit),
					"Night: " + (m.night ? "yes, short radar" : "no"),
					"Difficulty: " + P.difficultyName(m.difficulty),
					"Enemy skill: " + m.enemySkill,
					"Name: " + m.name,
					"Briefing: " + (m.briefing.Length > 0 ? m.briefing : "written by the game from the objects"),
					"Success message: " + (m.success.Length > 0 ? m.success : "none"),
					"Failure message: " + (m.failure.Length > 0 ? m.failure : "none"),
					"Shots pass through allies: " + P.friendlyFire(m.friendlyFire) + (!m.hasAllies ? ", not used without allies" : ""),
					"Mid-air refueler: " + (m.refuels > 0 ? m.refuels + (m.refuels == 1 ? " call" : " calls") : "none"),
					"Carrier landing to rearm and repair: " + (m.carrierLanding ? "yes" : "no"),
					"Respawns in co-op: " + P.respawns(m.respawns),
					"Respawn time in co-op: " + P.respawnTime(m.respawnSeconds) + (m.respawns == 0 ? ", not used without respawns" : ""),
					"Don't kill targets apply to: " + StrikeMissionSpec.dontKillForName(m.dontKillFor) + (!m.hasDontKill ? ", not used without don't kill targets" : ""),
					"Goal area, where pilots go at the end: " + P.goalArea(m.goalArea),
					"Game over area, which loses the mission when entered: " + P.gameOverArea(m.gameOverArea),
					"Save",
					"Save and fly it now"
				};
				if (PhoneEditing.on)
					items.Add("Share this mission");
				int c = Common.GenerateMenu("Editing " + m.name + ".", items.ToArray(), pos);
				if (c < 0)
				{
					if (!changed || Common.GenerateMenu("Leave without saving your changes?", new[] { "No, keep editing", "Yes, leave" }) == 1)
						return null;
					continue;
				}
				pos = c;
				switch (c)
				{
					case 0:
						say(P.summary(m) + (P.crowdWarning(m) is String crowd ? " " + crowd : ""));
						break;
					case 1:
						changed |= addGroup(m, P.HostileKinds);
						break;
					case 2:
						changed |= addGroup(m, P.AlliedKinds);
						break;
					case 3:
						changed |= changeObjects(m);
						break;
					case 4:
						changed |= groups(m);
						break;
					case 5:
						changed |= askGoal(m);
						break;
					case 6:
						{
							int t = choose("Time limit. In a destroy mission, running out of time loses. In a defend mission, holding out until then wins.",
								P.TimeLimits, P.minutes, m.timeLimit);
							if (t >= 0)
							{
								m.timeLimit = P.TimeLimits[t];
								changed = true;
							}
							break;
						}
					case 7:
						m.night = !m.night;
						changed = true;
						break;
					case 8:
						{
							int d = Common.GenerateMenu("Difficulty. The mission list is sorted by it. It doesn't change the enemies; Enemy skill and how good the pilots are do.",
								new[] { P.difficultyName(1), P.difficultyName(2), P.difficultyName(3), P.difficultyName(4), P.difficultyName(5) }, m.difficulty - 1);
							if (d >= 0)
							{
								m.difficulty = d + 1;
								changed = true;
							}
							break;
						}
					case 9:
						{
							int k = Common.GenerateMenu("Enemy skill: how often enemy ground targets and ships fire. Choppers and fighters go by how good their pilots are, which you choose for each group. Anything but normal needs a game and server that know this setting: older games can't open the saved mission.",
								P.SkillChoices, (int)m.enemySkill);
							if (k >= 0)
							{
								m.enemySkill = (StrikeMissionSpec.Skill)k;
								changed = true;
								if (Options.enemySkill != null && Options.enemySkill != m.enemySkill)
									say("When you fly it offline, Enemy skill in the strike missions list is used instead, and you have that set to " + Options.enemySkill + ".");
							}
							break;
						}
					case 10:
						{
							String n = ask("Name", m.name);
							if (n != null)
							{
								m.name = n;
								changed = true;
							}
							break;
						}
					case 11:
						changed |= askText("Briefing, said at the start. Leave it empty for the game to write one.", ref m.briefing);
						break;
					case 12:
						changed |= askText("Said when the mission is won. Can be empty.", ref m.success);
						break;
					case 13:
						changed |= askText("Said when the mission is lost. Can be empty.", ref m.failure);
						break;
					case 14:
						if (!m.hasAllies)
						{
							say("This is only used with allies. Add some under Add allied forces.");
							break;
						}
						m.friendlyFire = !m.friendlyFire;
						changed = true;
						say(m.friendlyFire ? "Your shots hit allies now, and theirs hit you and each other." : "Your shots pass through allies, and theirs pass through you and each other.");
						break;
					case 15:
						{
							int[] calls = { 0, 1, 2, 3, 5, 7 };
							int r = choose("How many times can pilots call the mid-air refueler" + (PhoneEditing.on ? "" : " with F") + "? It refuels, rearms and repairs some damage.",
								calls, x => x == 0 ? "No refueler" : x + (x == 1 ? " call" : " calls"), m.refuels);
							if (r >= 0)
							{
								m.refuels = calls[r];
								changed = true;
							}
							break;
						}
					case 16:
						if (!m.carrierLanding && !m.hasCarrier)
						{
							say("Carrier landing needs a carrier. Add one under Add allied forces.");
							break;
						}
						m.carrierLanding = !m.carrierLanding;
						changed = true;
						if (m.carrierLanding)
							say("Pilots can " + (PhoneEditing.on ? "land on the carrier with the refueler command" : "press F to land on the carrier") + ", then rearm, repair and be launched again.");
						break;
					case 17:
						{
							int r = choose("How many times can each pilot respawn in a co-op strike? A pilot who is shot down watches, and can " + (PhoneEditing.on ? "double tap" : "press Enter") + " to respawn after " + P.respawnTime(m.respawnSeconds) + ".",
								P.Respawns, P.respawns, m.respawns);
							if (r >= 0)
							{
								m.respawns = P.Respawns[r];
								changed = true;
							}
							break;
						}
					case 18:
						{
							if (m.respawns == 0)
							{
								say("The respawn time is only used when pilots can respawn. Set Respawns in co-op first.");
								break;
							}
							int r = choose("How long does a pilot who is shot down in a co-op strike wait before they can respawn? Anything but 3 minutes needs a game and server that know this setting: older games can't open the saved mission.",
								P.RespawnTimes, P.respawnTime, m.respawnSeconds);
							if (r >= 0)
							{
								m.respawnSeconds = P.RespawnTimes[r];
								changed = true;
							}
							break;
						}
					case 19:
						if (!m.hasDontKill)
						{
							say("This is only used with don't kill targets. Choose some enemies under Objects to mark them.");
							break;
						}
						changed |= askDontKillFor(m);
						break;
					case 20:
						changed |= askArea(m, true);
						break;
					case 21:
						changed |= askArea(m, false);
						break;
					case 22:
					case 23:
						{
							String saved = save(m, ref path);
							if (saved == null)
								break;
							changed = false;
							if (c == 23)
								return StrikeMissionSpec.parse(File.ReadAllText(saved));
							break;
						}
					case 24:
						share(m);
						break;
				}
			}
		}

		/// <summary>Asks what the mission is won by. True if it changed.</summary>
		private static bool askGoal(StrikeMissionSpec m)
		{
			int g = Common.GenerateMenu("What is the goal?", new[] {
				"Destroy: get every enemy, or every must kill one if you mark any",
				"Defend: keep the enemy from sinking your carrier",
				"Escort: get at least one allied supply truck to where it's going. It needs a game and server that know it: older games can't open the saved mission"
			}, (int)m.goal);
			if (g < 0 || (StrikeMissionSpec.Goal)g == m.goal)
				return false;
			m.goal = (StrikeMissionSpec.Goal)g;
			if (m.goal == StrikeMissionSpec.Goal.defend && !m.hasCarrier)
				say("A defend mission needs a carrier. Add one under Add allied forces.");
			else if (m.goal == StrikeMissionSpec.Goal.escort && m.convoyCount == 0)
				say("An escort mission needs allied trucks. Add some under Add allied forces.");
			else
				say("Goal: " + P.goal(m) + ".");
			return true;
		}

		/// <summary>Asks which sector trucks or bombers go to. False if the player backs out.</summary>
		private static bool askDestination(StrikeMissionSpec.Placement p)
		{
			while (true)
			{
				StrikeMissionSpec.Placement probe = new StrikeMissionSpec.Placement();
				say("Which sector do they go to?");
				if (!askSector(probe))
					return false;
				p.setDestination(probe.sector);
				if (StrikeMissionSpec.milesToGo(p) >= StrikeMissionSpec.MinTripMiles)
					return true;
				p.setDestination(null);
				if (Common.GenerateMenu("They start less than " + P.miles(StrikeMissionSpec.MinTripMiles) + " from there. Choose a sector further away?", new[] { "Yes", "No, go back" }) != 0)
					return false;
			}
		}

		/// <summary>After trucks or bombers were sent to a sector: offers to make that the game over area. False if the player backs out.</summary>
		private static bool offerGameOver(StrikeMissionSpec m, StrikeMissionSpec.Placement p)
		{
			if (m.gameOverArea != null || (m.goalArea != null && m.goalArea.sector == p.destination))
				return true;
			String who = p.kind == StrikeMissionSpec.Kind.bomber ? "bombers" : "trucks";
			int c = Common.GenerateMenu("Is the mission lost if they get there?", new[] {
				"Yes: make it the mission's game over area for enemy " + who,
				"No"
			});
			if (c < 0)
				return false;
			if (c == 0)
				m.gameOverArea = StrikeArea.parse("sector " + p.destination + ", " + who, false);
			return true;
		}

		/// <summary>What bombers or enemy trucks do. False if the player backs out.</summary>
		private static bool askTrip(StrikeMissionSpec m, StrikeMissionSpec.Placement p)
		{
			bool bomber = p.kind == StrikeMissionSpec.Kind.bomber, victim = bomber && hasVictim(m);
			float[] squares = bomber ? P.AircraftPatrols : P.Patrols;
			List<String> moves = new List<String> { bomber ? "Fly to a sector and circle there" : "Drive to a sector and stop there" };
			foreach (float pr in squares)
				moves.Add("Patrol a square " + P.miles(pr) + " across");
			if (!bomber)
				moves.Add("Stay parked");
			if (victim)
				moves.Insert(0, m.goal == StrikeMissionSpec.Goal.escort ? "Attack the allied trucks with cruise missiles" : "Attack the carrier with cruise missiles");
			int c = Common.GenerateMenu("What do they do?" + (bomber && !victim ? " To have them attack a carrier, add the carrier first." : ""), moves.ToArray());
			if (c < 0)
				return false;
			if (victim && c-- == 0)
			{
				p.attacks = true;
				return true;
			}
			if (c == 0)
				return askDestination(p) && offerGameOver(m, p);
			if (c <= squares.Length)
				p.patrol = squares[c - 1];
			return true;
		}

		/// <summary>True if the mission has something for attackers to go for.</summary>
		private static bool hasVictim(StrikeMissionSpec m)
		{
			return m.hasCarrier || m.goal == StrikeMissionSpec.Goal.escort;
		}

		/// <summary>What an enemy carrier launches, and whether it moves. False if the player backs out.</summary>
		private static bool askLaunches(StrikeMissionSpec.Placement p)
		{
			int planes = choose("How many fighters does it have in all?", P.Planes, x => x + " fighters", p.planes);
			if (planes < 0)
				return false;
			int[] sizes = Array.FindAll(P.Launches, n => n <= P.Planes[planes]);
			int at = choose("How many does it launch at a time?", sizes, x => x + (x == 1 ? " fighter" : " fighters"), p.launches);
			if (at < 0)
				return false;
			int every = choose("How long between launches? The first is " + P.minutes(StrikeMissionSpec.Placement.FirstLaunchMinutes) + " after the start.", P.LaunchEvery, P.minutes, p.every);
			if (every < 0)
				return false;
			p.planes = P.Planes[planes];
			p.launches = sizes[at];
			p.every = P.LaunchEvery[every];
			return true;
		}

		/// <summary>
		/// Adds one line of objects, step by step. Returns true if something was added.
		/// <paramref name="group"/> puts them in that group; 0 is no group.
		/// </summary>
		private static bool addGroup(StrikeMissionSpec m, StrikeMissionSpec.Kind[] offered, int group = 0)
		{
			List<StrikeMissionSpec.Kind> kinds = new List<StrikeMissionSpec.Kind>(offered);
			if (m.hasCarrier || group != 0)
				kinds.Remove(StrikeMissionSpec.Kind.carrier); // only one, and it's yours: not in a group of enemies
			String[] kindItems = kinds.ConvertAll(P.kindDescription).ToArray();
			int k = Common.GenerateMenu("What do you want to add?", kindItems);
			if (k < 0)
				return false;
			StrikeMissionSpec.Placement p = new StrikeMissionSpec.Placement { kind = kinds[k], group = group };
			if (p.isAlly)
			{
				int room = StrikeMissionSpec.MaxAllies - m.allyCount;
				if (room <= 0)
				{
					say("A mission can have " + StrikeMissionSpec.MaxAllies + " allies, and this one has them all.");
					return false;
				}
				int n = Common.GenerateMenu("How many? They all " + (p.hasJet ? "fly the same jet and " : "") + "start with the same goal; add more lines for others.",
					countItems(room));
				if (n < 0)
					return false;
				p.count = n + 1;
			}
			else if (p.kind != StrikeMissionSpec.Kind.carrier && p.kind != StrikeMissionSpec.Kind.enemycarrier)
			{
				int n = choose("How many?", P.Counts, x => x.ToString(), 1);
				if (n < 0)
					return false;
				p.count = P.Counts[n];
			}
			if (p.hasJet)
			{
				String[] jets = new String[Jets.All.Count];
				for (int i = 0; i < jets.Length; i++)
					jets[i] = Jets.All[i].Name + ", " + Jets.All[i].Summary;
				int j = Common.GenerateMenu(p.kind == StrikeMissionSpec.Kind.enemycarrier ? "Which jet do its fighters fly?" : "Which jet do they fly?", jets);
				if (j < 0)
					return false;
				p.jet = Jets.All[j];
			}
			if (p.kind == StrikeMissionSpec.Kind.chopper)
			{
				int r = Common.GenerateMenu("How do they fly? Realistic choppers need a game and server that know them: older games can't open the saved mission.", P.ChopperChoices);
				if (r < 0)
					return false;
				p.realistic = r == 1;
			}
			if (p.isAlly)
			{
				List<StrikeMissionSpec.AllyStart> starts = new List<StrikeMissionSpec.AllyStart> { StrikeMissionSpec.AllyStart.air, StrikeMissionSpec.AllyStart.runway };
				if (m.hasCarrier)
					starts.Add(StrikeMissionSpec.AllyStart.carrier);
				int st = Common.GenerateMenu("Where do they start?" + (m.hasCarrier ? "" : " To start them on a carrier, add the carrier first."),
					starts.ConvertAll(P.allyStart).ToArray());
				if (st < 0)
					return false;
				p.landed = starts[st];
				if (p.landed != StrikeMissionSpec.AllyStart.air)
					return addTo(m, p); // nothing else to choose: they wait there for an order
			}
			List<String> places = new List<String> { "A direction and distance from the runway", PhoneEditing.on ? "In a sector, such as C 12" : "In a sector you type, such as C 12" };
			if (p.isAlliedGround)
			{ // the likely things for them to look after
				places.Add("Beside the runway");
				if (m.hasCarrier)
					places.Add("Beside the aircraft carrier");
			}
			int how = Common.GenerateMenu((p.kind == StrikeMissionSpec.Kind.enemycarrier ? "Where is it?" : p.isTruck || p.kind == StrikeMissionSpec.Kind.bomber ? "Where do they start?" : "Where do they go?") + (p.isAlliedGround && !m.hasCarrier ? " To put them beside a carrier, add the carrier first." : ""), places.ToArray());
			if (how < 0)
				return false;
			if (how == 2)
			{
				p.course = 90;
				p.miles = 1f;
			}
			else if (how == 3)
			{
				StrikeMissionSpec.Placement ship = m.placements.Find(q => q.kind == StrikeMissionSpec.Kind.carrier);
				p.course = ship.course;
				p.miles = ship.miles;
				p.sector = ship.sector;
			}
			else if (how == 1)
			{
				if (!askSector(p))
					return false;
			}
			else
			{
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
			if (p.count > 1)
			{
				String[] spreadItems = new String[P.Spreads.Length + 1];
				spreadItems[0] = "All in one spot";
				for (int i = 0; i < P.Spreads.Length; i++)
					spreadItems[i + 1] = "In a circle " + P.miles(P.Spreads[i]) + " out";
				int s = Common.GenerateMenu("How spread out?", spreadItems, 3);
				if (s < 0)
					return false;
				p.spread = s == 0 ? 0f : P.Spreads[s - 1];
			}
			if (p.kind == StrikeMissionSpec.Kind.tank || p.kind == StrikeMissionSpec.Kind.battleship || p.kind == StrikeMissionSpec.Kind.enemycarrier)
			{
				bool one = p.kind == StrikeMissionSpec.Kind.enemycarrier; // it can't attack, and there's only one to a line
				List<String> moves = new List<String> { one ? "Stay where it is" : "Stay where they are" };
				foreach (float pr in P.Patrols)
					moves.Add("Patrol a square " + P.miles(pr) + " across");
				if (!one && hasVictim(m))
					moves.Add(m.goal == StrikeMissionSpec.Goal.escort ? "Head for the allied trucks and attack them" : "Head for the carrier and attack it");
				int mv = Common.GenerateMenu(one ? "What does it do?" : "What do they do?", moves.ToArray());
				if (mv < 0)
					return false;
				if (mv >= 1 && mv <= P.Patrols.Length)
					p.patrol = P.Patrols[mv - 1];
				else if (mv > P.Patrols.Length)
					p.attacks = true;
			}
			if ((p.kind == StrikeMissionSpec.Kind.truck || p.kind == StrikeMissionSpec.Kind.bomber) && !askTrip(m, p))
				return false;
			if (p.kind == StrikeMissionSpec.Kind.allytruck && !askDestination(p))
				return false;
			if (p.kind == StrikeMissionSpec.Kind.enemycarrier && (!askLaunches(p) || !askRank(p)))
				return false;
			if (p.movesAsAlly)
			{
				List<String> moves = new List<String> { "Stay where they are, and fire at what comes within range" };
				foreach (float pr in P.Patrols)
					moves.Add("Patrol a square " + P.miles(pr) + " across");
				moves.Add("Go after ground targets: SAM batteries, guard towers, radar stations, tanks and supply trucks");
				moves.Add("Go after battleships and enemy carriers");
				moves.Add("Go after all of those, nearest first");
				if (m.hasCarrier)
					moves.Add("Guard the aircraft carrier: circle it, and go after ground targets and battleships within " + P.miles(GroundOrders.GuardMiles) + " of it");
				int mv = Common.GenerateMenu("What do they do?" + (m.hasCarrier ? "" : " To have them guard a carrier, add the carrier first."), moves.ToArray());
				if (mv < 0)
					return false;
				int past = mv - P.Patrols.Length;
				if (past == 4)
					p.guards = true;
				else if (past >= 1)
					p.seeks = new[] { StrikeMissionSpec.AllyGoal.ground, StrikeMissionSpec.AllyGoal.surface, StrikeMissionSpec.AllyGoal.all }[past - 1];
				else if (mv >= 1)
					p.patrol = P.Patrols[mv - 1];
			}
			if (p.isAlly)
			{
				StrikeMissionSpec.AllyGoal[] goals = { StrikeMissionSpec.AllyGoal.patrol, StrikeMissionSpec.AllyGoal.ground,
					StrikeMissionSpec.AllyGoal.surface, StrikeMissionSpec.AllyGoal.all };
				int g = Common.GenerateMenu("What do they do first? Whatever they're doing, they attack enemies within "
					+ P.miles(SquadOrders.EngageMiles) + ", and you can give them new orders with the squad menu.", Array.ConvertAll(goals, P.allyGoal));
				if (g < 0)
					return false;
				p.seeks = goals[g];
				if (p.seeks == StrikeMissionSpec.AllyGoal.patrol)
				{
					int r = choose("How far around that point do they patrol?", P.AllyPatrols, P.miles, StrikeMissionSpec.DefaultAllyPatrolMiles);
					if (r < 0)
						return false;
					p.patrol = P.AllyPatrols[r];
				}
			}
			if (p.hunts)
			{
				List<String> moves = new List<String> { P.chasing(p) };
				foreach (float pr in P.AircraftPatrols)
					moves.Add("Patrol a square " + P.miles(pr) + " across, and attack when you come within " + P.miles(StrikeOrders.PatrolEngageMiles));
				moves.Add("Run away when you come within " + P.miles(StrikeOrders.FleeMiles));
				if (hasVictim(m))
					moves.Add((m.goal == StrikeMissionSpec.Goal.escort ? "Chase you and the allied trucks: head for the trucks" : "Chase you and the carrier: head for the carrier") + ", and attack you when you come within " + P.miles(StrikeOrders.CarrierAttackerEngageMiles));
				int mv = Common.GenerateMenu("What do they do?", moves.ToArray());
				if (mv < 0)
					return false;
				if (mv >= 1 && mv <= P.AircraftPatrols.Length)
					p.patrol = P.AircraftPatrols[mv - 1];
				else if (mv == P.AircraftPatrols.Length + 1)
					p.flees = true;
				else if (mv > P.AircraftPatrols.Length + 1)
					p.attacks = true;
				if (!askRank(p))
					return false;
			}
			if (!p.isFriendly)
			{
				if (p.kind != StrikeMissionSpec.Kind.enemycarrier)
				{ // that is there from the start
					int a = choose("When do they arrive?", P.Arrivals, P.arrival, 0);
					if (a < 0)
						return false;
					p.after = P.Arrivals[a];
				}
				if (!askMark(m, new List<StrikeMissionSpec.Placement> { p }))
					return false;
			}
			return addTo(m, p);
		}

		/// <summary>
		/// Asks whether these enemies have to be destroyed or must not be, and for the mission's first don't kill targets, who
		/// they apply to. False if the player backs out, and then nothing changed.
		/// </summary>
		private static bool askMark(StrikeMissionSpec m, List<StrikeMissionSpec.Placement> enemies)
		{
			int c = Common.GenerateMenu("Do they have to be destroyed? Must kill and don't kill need a game and server that know them: older games can't open the saved mission.",
				P.MarkChoices, (int)enemies[0].mark);
			if (c < 0)
				return false;
			StrikeMissionSpec.Mark mark = (StrikeMissionSpec.Mark)c;
			if (mark == StrikeMissionSpec.Mark.dontKill && !m.hasDontKill && !askDontKillFor(m))
				return false;
			foreach (StrikeMissionSpec.Placement p in enemies)
				p.mark = mark;
			return true;
		}

		/// <summary>Asks who loses the mission by destroying a don't kill target. False if the player backs out.</summary>
		private static bool askDontKillFor(StrikeMissionSpec m)
		{
			int c = Common.GenerateMenu("When does the mission fail over a don't kill target? This is for every don't kill target in the mission. Allies never go after them, but a stray shot can hit one.", P.DontKillChoices, (int)m.dontKillFor);
			if (c < 0)
				return false;
			m.dontKillFor = (StrikeMissionSpec.DontKillFor)c;
			return true;
		}

		/// <summary>
		/// Sets, changes or takes away the goal area or the game over area: which sector, then who has to reach it or who sets it off.
		/// True if the mission changed.
		/// </summary>
		private static bool askArea(StrikeMissionSpec m, bool isGoal)
		{
			StrikeArea now = isGoal ? m.goalArea : m.gameOverArea;
			String who = isGoal ? "Who has to reach it in co-op?" : "Who sets it off?";
			String what = isGoal ? "Goal area: a sector the pilots have to go to once everything else is done. They win when they get there."
				: "Game over area: a sector that loses the mission as soon as somebody it applies to enters it. Pilots are warned as anyone gets close. Anything that starts inside it counts only once it has left and come back.";
			List<String> items = new List<String> { "None", now == null ? "Choose a sector" : "Another sector" };
			if (now != null)
				items.Add(who + " Change it");
			int c = Common.GenerateMenu(what + " It needs a game and server that know it: older games can't open the saved mission.", items.ToArray(), now == null ? 0 : 1);
			if (c < 0 || (c == 0 && now == null))
				return false;
			if (c == 0)
			{
				if (isGoal)
					m.goalArea = null;
				else
					m.gameOverArea = null;
				say(isGoal ? "No goal area now." : "No game over area now.");
				return true;
			}
			String sector = now?.sector;
			if (c == 1)
			{
				StrikeMissionSpec.Placement probe = new StrikeMissionSpec.Placement();
				if (!askSector(probe))
					return false;
				StrikeArea other = isGoal ? m.gameOverArea : m.goalArea;
				if (other != null && other.sector == probe.sector)
				{
					say("That is the mission's " + (isGoal ? "game over area" : "goal area") + " already. They can't be the same sector.");
					return false;
				}
				sector = probe.sector;
			}
			StrikeArea made = StrikeArea.at(sector);
			if (now != null)
			{
				made.everyone = now.everyone;
				made.enemies = now.enemies;
				made.pilots = now.pilots;
				made.allies = now.allies;
				made.trucks = now.trucks;
				made.bombers = now.bombers;
			}
			if (now == null || c == 2)
			{
				if (isGoal)
				{
					int w = Common.GenerateMenu(who, P.GoalAreaChoices, now != null && now.everyone ? 1 : 0);
					if (w < 0)
						return false;
					made.everyone = w == 1;
				}
				else
				{
					int w = Common.GenerateMenu(who, Array.ConvertAll(P.GameOverChoices, k => k.Key),
						now == null ? 0 : Math.Max(0, Array.FindIndex(P.GameOverChoices, k => now.toText(false) == "sector " + now.sector + ", " + k.Value)));
					if (w < 0)
						return false;
					made = StrikeArea.parse("sector " + sector + ", " + P.GameOverChoices[w].Value, false);
				}
			}
			if (isGoal)
				m.goalArea = made;
			else
				m.gameOverArea = made;
			say((isGoal ? "Goal area: " + P.goalArea(made) : "Game over area: " + P.gameOverArea(made)) + "."
				+ (!isGoal && made.allies && !m.hasAllies ? " The mission has no allies yet. Add some under Add allied forces." : ""));
			return true;
		}

		/// <summary>Puts a finished line of objects in the mission and says so. False if the mission has no room for it.</summary>
		private static bool addTo(StrikeMissionSpec m, StrikeMissionSpec.Placement p)
		{
			m.placements.Add(p);
			String problem = P.problem(m);
			if (problem != null && (problem.Contains("objects; the most") || problem.Contains("Line")))
			{
				m.placements.Remove(p);
				say("Not added: " + problem);
				return false;
			}
			sayAdded(m, p);
			return true;
		}

		private static void sayAdded(StrikeMissionSpec m, StrikeMissionSpec.Placement p)
		{
			String note = P.addedNote(m, p);
			say("Added " + P.describe(p) + "." + (note == null ? "" : " " + note));
		}

		/// <summary>
		/// Asks for a sector until one on the map is typed. False if the player gives up
		/// (Escape or nothing typed).
		/// </summary>
		private static bool askSector(StrikeMissionSpec.Placement p)
		{
			if (PhoneEditing.on)
			{
				String picked;
				if (!PhoneEditing.pickSector(out picked))
					return false;
				if (picked != null && p.setSector(picked))
					return true;
			}
			while (true)
			{
				String t = ask("Sector, as the sector key says it, such as C 12", "");
				if (t == null)
					return false;
				if (!p.setSector(t))
				{
					say($"{t} isn't a sector on the map.");
					continue;
				}
				return true;
			}
		}

		/// <summary>Lists the objects; picking one offers to remove it or add another like it.</summary>
		private static bool changeObjects(StrikeMissionSpec m)
		{
			if (m.placements.Count == 0)
			{
				say("There are no objects yet.");
				return false;
			}
			String[] items = m.placements.ConvertAll(P.describe).ToArray();
			int c = Common.GenerateMenu("Objects. Choose one to remove, copy or change it.", items);
			if (c < 0)
				return false;
			StrikeMissionSpec.Placement p = m.placements[c];
			String copyItem = p.landed == StrikeMissionSpec.AllyStart.air ? "Copy it, then change the copy's direction" : "Copy it";
			List<String> what = new List<String> { "Remove", copyItem };
			int flying = -1, pilots = -1, grouping = -1, arriving = -1, marking = -1, launching = -1, going = -1;
			if (p.kind == StrikeMissionSpec.Kind.chopper)
			{
				flying = what.Count;
				what.Add(p.realistic ? "Make them classic choppers" : "Make them realistic choppers");
			}
			if (p.hasRank)
			{
				pilots = what.Count;
				what.Add("Pilots: " + p.rank + ". Change them");
			}
			if (!p.isFriendly)
			{ // the carrier and allies are on your side, so they aren't in a group of enemies
				grouping = what.Count;
				what.Add("Group: " + (p.group > 0 ? p.group.ToString() : "none") + ". Change it");
				if (p.kind != StrikeMissionSpec.Kind.enemycarrier)
				{
					arriving = what.Count;
					what.Add("Arrival: " + P.arrival(p.after) + ". Change it");
				}
				if (p.kind == StrikeMissionSpec.Kind.enemycarrier)
				{
					launching = what.Count;
					what.Add("Launches " + p.launches + " every " + P.minutes(p.every) + ", " + p.planes + " in all. Change it");
				}
				marking = what.Count;
				what.Add("Mark: " + (p.mark == StrikeMissionSpec.Mark.normal ? "normal" : StrikeMissionSpec.markName(p.mark)) + ". Make it normal, must kill or don't kill");
			}
			if (p.destination != null)
			{
				going = what.Count;
				what.Add("Going to sector " + StrikeMissionSpec.sectorSpoken(p.destination) + ". Change it");
			}
			what.Add("Back");
			int a = Common.GenerateMenu(P.describe(p) + ".", what.ToArray());
			if (a < 0)
				return false;
			if (a == flying)
			{
				p.realistic = !p.realistic;
				say("Now " + P.describe(p) + ".");
				return true;
			}
			if (a == pilots)
			{
				if (!askRank(p))
					return false;
				say("Now " + P.describe(p) + ".");
				return true;
			}
			if (a == launching)
			{
				if (!askLaunches(p))
					return false;
				say("Now " + P.describe(p) + ".");
				return true;
			}
			if (a == going)
			{
				String before = p.destination;
				if (!askDestination(p))
				{
					p.setDestination(before);
					return false;
				}
				say("Now " + P.describe(p) + "." + (m.gameOverArea != null && m.gameOverArea.sector == before && p.destination != before ? " The game over area is still sector " + StrikeMissionSpec.sectorSpoken(before) + "." : ""));
				return true;
			}
			if (a == grouping)
				return assignGroup(m, p);
			if (a == marking)
			{
				if (!askMark(m, new List<StrikeMissionSpec.Placement> { p }))
					return false;
				say("Now " + P.describe(p) + ".");
				return true;
			}
			if (a == arriving)
			{
				float[] times = P.arrivalsWith(p.after);
				int t = choose("When do they arrive?", times, P.arrival, p.after);
				if (t < 0 || times[t] == p.after)
					return false;
				p.after = times[t];
				String crowd = p.kind == StrikeMissionSpec.Kind.fighter ? P.crowdWarning(m) : null;
				say("Now " + P.describe(p) + "." + (crowd == null ? "" : " " + crowd));
				return true;
			}
			if (a == 0)
			{
				m.placements.RemoveAt(c);
				if (p.kind == StrikeMissionSpec.Kind.carrier)
					foreach (StrikeMissionSpec.Placement q in m.placements)
					{
						q.guards = false; // nothing left to guard, or to attack unless there's a convoy
						if (!hasVictim(m))
						{
							if (q.kind == StrikeMissionSpec.Kind.bomber && q.attacks)
								q.patrol = P.AircraftPatrols[0];
							q.attacks = false;
						}
					}
				if (p.kind == StrikeMissionSpec.Kind.carrier)
					m.carrierLanding = false; // nothing left to land on
				bool moved = false;
				if (p.kind == StrikeMissionSpec.Kind.carrier)
					foreach (StrikeMissionSpec.Placement q in m.placements)
						if (q.landed == StrikeMissionSpec.AllyStart.carrier)
						{
							q.landed = StrikeMissionSpec.AllyStart.runway;
							moved = true;
						}
				say(moved ? "Removed. The allies that were on it start on the runway instead." : "Removed.");
				return true;
			}
			if (a == 1)
			{
				if (p.kind == StrikeMissionSpec.Kind.carrier)
				{
					say("There can only be one carrier.");
					return false;
				}
				if (p.isAlly && m.allyCount + p.count > StrikeMissionSpec.MaxAllies)
				{
					say("Not copied: a mission can have " + StrikeMissionSpec.MaxAllies + " allies, and this would make " + (m.allyCount + p.count) + ".");
					return false;
				}
				if (p.landed != StrikeMissionSpec.AllyStart.air)
					return addTo(m, new StrikeMissionSpec.Placement { kind = p.kind, count = p.count, jet = p.jet, landed = p.landed });
				String[] dirs = Array.ConvertAll(P.Directions, d => d.Key);
				int dir = Common.GenerateMenu("Which way from the runway for the copy?", dirs);
				if (dir < 0)
					return false;
				StrikeMissionSpec.Placement copy = new StrikeMissionSpec.Placement
				{
					kind = p.kind,
					count = p.count,
					miles = p.miles,
					spread = p.spread,
					patrol = p.patrol,
					attacks = p.attacks,
					flees = p.flees,
					guards = p.guards,
					rank = p.rank,
					group = p.group,
					after = p.after,
					jet = p.jet,
					seeks = p.seeks,
					realistic = p.realistic,
					mark = p.mark,
					course = P.Directions[dir].Value
				};
				copy.setDestination(p.destination);
				copy.launches = p.launches;
				copy.every = p.every;
				copy.planes = p.planes;
				if (copy.destination != null && StrikeMissionSpec.milesToGo(copy) < StrikeMissionSpec.MinTripMiles)
				{
					say("Not copied: the copy would start less than " + P.miles(StrikeMissionSpec.MinTripMiles) + " from where it's going.");
					return false;
				}
				m.placements.Add(copy);
				if (P.problem(m) != null && P.problem(m).Contains("objects; the most"))
				{
					m.placements.Remove(copy);
					say("Not added: " + P.problem(m));
					return false;
				}
				sayAdded(m, copy);
				return true;
			}
			return false;
		}

		/// <summary>Asks how good a line's pilots are. False if the player backs out.</summary>
		private static bool askRank(StrikeMissionSpec.Placement p)
		{
			int rk = Common.GenerateMenu("How good are the pilots? Enemy skill doesn't change them. Anything but regular needs a game and server that know this setting: older games can't open the saved mission.",
				Array.ConvertAll(P.Ranks, PilotSkill.description), Array.IndexOf(P.Ranks, p.rank));
			if (rk < 0)
				return false;
			p.rank = P.Ranks[rk];
			return true;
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
			while (true)
			{
				List<int> have = m.groups;
				int fresh = m.nextFreeGroup();
				List<String> items = new List<String>();
				foreach (int g in have)
					items.Add(P.describeGroup(m, g));
				if (fresh > 0)
					items.Add("Make a new group");
				if (items.Count == 0)
				{
					say("There are already " + StrikeMissionSpec.MaxGroups + " groups, the most a mission can have.");
					return changed;
				}
				int c = Common.GenerateMenu(have.Count == 0 ? "Groups. There are none yet. A group is any enemies you want to act together. Older games can't open a mission with groups."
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
			if (stances[st] == GroupStance.none)
			{
				bool had = m.groupPlans.Remove(group);
				if (had)
					say("Group " + group + " has no group tactics now.");
				return had;
			}
			GroupPlan g = new GroupPlan { number = group, stance = stances[st] };
			if (g.stance == GroupStance.offensive)
			{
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
			}
			else if (g.stance == GroupStance.defensive)
			{
				List<int> others = m.groups;
				others.Remove(group);
				List<String> items = new List<String> { "Its own ground objects", "A sector" };
				foreach (int o in others)
					items.Add(P.describeGroup(m, o));
				int t = Common.GenerateMenu("What does group " + group + " protect?", items.ToArray());
				if (t < 0)
					return false;
				if (t == 1)
				{
					if (!askGroupSector(g))
						return false;
				}
				else if (t >= 2)
				{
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
			while (true)
			{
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
					"Mark the whole group: normal, must kill or don't kill",
					"Break up the group. Its objects stay in the mission",
					"Remove the group and its objects from the mission"
				};
				int c = Common.GenerateMenu(empty ? "Group " + group + ". Nothing is in it yet." : P.describeGroup(m, group) + ".", items, pos);
				if (c < 0)
					return changed;
				pos = c;
				if (empty && c != 2 && c != 3)
				{
					say("Nothing is in the group yet.");
					continue;
				}
				switch (c)
				{
					case 0:
						say(P.describeGroup(m, group) + ".");
						break;
					case 1:
						changed |= groupTactics(m, group);
						break;
					case 2:
						changed |= addGroup(m, P.HostileKinds, group);
						break;
					case 3:
						{
							List<StrikeMissionSpec.Placement> others = m.placements.FindAll(p => p.group != group && !p.isFriendly);
							if (others.Count == 0)
							{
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
					case 4:
						{
							int o = Common.GenerateMenu("Which objects come out of group " + group + "? They stay in the mission.",
								members.ConvertAll(P.describe).ToArray());
							if (o < 0)
								break;
							members[o].group = 0;
							changed = true;
							say("Taken out.");
							break;
						}
					case 5:
						{
							int a = choose("When does group " + group + " arrive?", P.Arrivals, P.arrival, members[0].after);
							if (a < 0)
								break;
							foreach (StrikeMissionSpec.Placement p in members)
								if (p.kind != StrikeMissionSpec.Kind.enemycarrier) // that is always there from the start
									p.after = P.Arrivals[a];
							changed = true;
							String crowd = members.Exists(p => p.kind == StrikeMissionSpec.Kind.fighter) ? P.crowdWarning(m) : null;
							say((P.Arrivals[a] == 0 ? "The whole group is there from the start." : "The whole group arrives after " + P.minutes(P.Arrivals[a]) + ".") + (crowd == null ? "" : " " + crowd));
							break;
						}
					case 6:
						if (askMark(m, members))
						{
							changed = true;
							say("The whole group is " + (members[0].mark == StrikeMissionSpec.Mark.normal ? "normal" : StrikeMissionSpec.markName(members[0].mark)) + " now.");
						}
						break;
					case 7:
						foreach (StrikeMissionSpec.Placement p in members)
							p.group = 0;
						say("Group " + group + " broken up. Its objects are still in the mission.");
						return true;
					case 8:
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
			if (problem != null)
			{
				say("Can't save yet. " + problem);
				return null;
			}
			try
			{
				Directory.CreateDirectory(StrikeMission.userFolder);
				String target = path;
				if (target == null)
				{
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
			}
			catch (Exception e)
			{
				say("Couldn't save: " + e.Message);
				return null;
			}
		}

		private static String[] countItems(int n)
		{
			String[] items = new String[n];
			for (int i = 0; i < n; i++)
				items[i] = (i + 1).ToString();
			return items;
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
