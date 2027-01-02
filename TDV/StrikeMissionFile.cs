/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Changes (2026, forum request): choppers and fighters can patrol or flee (StrikeOrders).
* Changes (Dec 2026, forum request): objects can be anywhere on the map, not just within 150 miles of the runway.
* Changes (Dec 2026, balancing): choppers and fighters can have a pilot rank (rookie, regular, veteran, ace); a mission
* can hold 60 objects. Objects can be put in numbered groups ("group 2"), and a group can be offensive, defensive
* or neutral with a target or something to protect ("group 2: defensive, protects group 1"); see GroupTactics.
* Changes (Dec 29 2026, forum request): a mission can set how long a shot-down pilot waits to respawn (respawnSeconds).
* Changes (Dec 29 2026, forum request): allied fighters ("ally" lines), whether shots hit them ("friendly fire"), and the
* jet a group of fighters flies ("jet su27").
* Changes (Dec 30 2026, forum request): allies can start on the ground ("landed runway" or "landed carrier"); allied
* choppers ("ally chopper" lines); allied ground units and ships ("ally sam", "ally tower", "ally tank", "ally battleship").
* Changes (Dec 30 2026, player request): how good the enemies are ("enemy skill").
* Changes (Dec 30 2026): choppers that fly like real ones ("realistic").
* Changes (Dec 30 2026, co-op allies): missions keep their allies for games that know them in co-op.
* Changes (Dec 31 2026, forum request): a mission can hold 100 objects (was 60), and says when many fighters arrive together.
* Changes (Jan 2 2027, forum request): enemies can be marked "must kill" or "don't kill", and a mission says who destroying
* a don't kill target counts for ("don't kill applies to").
* Changes (Jan 2 2027, forum request): a goal area, where pilots go once the rest is done, and a game over area, which loses the
* mission when somebody it applies to enters it (StrikeArea).
* Changes (Jan 2 2027, player request): heavy bombers, supply trucks on both sides, escort missions, and enemy carriers that launch
* fighters (launchedWaves).
*/
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace TDV
{
	/// <summary>
	/// A strike mission: a short offline mission built from a plain text file, made only of objects the game
	/// already has sounds for (SAM batteries, guard towers, radar stations, tanks, battleships, choppers,
	/// fighters and the aircraft carrier). Kept free of game state so the tests can read and write missions.
	///
	/// The file is one setting or object per line; lines starting with # are notes:
	/// <code>
	/// name: Coastal SAM sweep
	/// difficulty: 1
	/// goal: destroy
	/// time limit: 0
	/// night: no
	/// enemy skill: hard   (or easy; leave it out for normal)
	/// goal area: sector c12            (when the rest is done, a pilot has to go there to win; "sector c12, everyone" for all)
	/// game over area: sector d5, enemies, pilots   (the mission is lost when one of them enters it: enemies, pilots, allies)
	/// briefing: Four SAM batteries guard the coast 20 miles north of the runway...
	/// success: (optional) what is said when the mission is won
	/// failure: (optional) what is said when it is lost
	///
	/// sam: course 0, 20 miles, count 4, spread 2
	/// tank: course 30, 25 miles, patrol 2
	/// carrier: course 45, 15 miles
	/// battleship: course 45, 40 miles, attacks
	/// fighter: course 0, 30 miles, count 2, after 3
	/// chopper: course 60, 20 miles, patrol 5   (flies a 5 mile square, attacks when you come within 10 miles)
	/// chopper: course 80, 25 miles, flees      (runs while you are within 12 miles)
	/// chopper: course 60, 20 miles, count 4, realistic   (slow, waits low by a missile site or tower; without it, classic)
	/// fighter: course 20, 40 miles, attacks    (heads for the carrier, and turns on a pilot within 5 miles)
	/// sam: sector c12, count 3, spread 1        (in the middle of sector C 12)
	/// radar: course 10, 30 miles, must kill      (once anything is must kill, only those have to be destroyed)
	/// tower: course 12, 30 miles, don't kill     (the mission is lost if you or an ally destroys it; "don't kill applies to:
	///                                             pilots" or "anyone" changes who)
	/// fighter: course 0, 50 miles, count 2, jet su27      (enemy Su-27s; without a jet they fly the F-16)
	/// ally: course 0, 3 miles, count 2, jet f15, patrol 5 (your side: fly a 5 mile patrol, offline only)
	/// ally: course 10, 5 miles, seeks ground              (or "seeks surface", for ships, or "seeks all")
	/// ally: landed runway, count 2                        (or "landed carrier": they wait to be told to take off)
	/// ally chopper: course 5, 4 miles, seeks ground       (choppers on your side; they take all that "ally" does but a jet)
	/// ally battleship: course 45, 15 miles, guards        (stays by the carrier; or "patrol 2", or "seeks all"; tanks too)
	/// ally sam: course 90, 1 mile, count 2, spread 1      (stays put, like "ally tower"; none of these take squad orders)
	/// bomber: course 20, 80 miles, count 2                (slow and tough; fires cruise missiles at the carrier; or "patrol 10", or "to sector c12")
	/// truck: course 40, 60 miles, count 4, to sector d5   (drives there and stops; "game over area: sector d5, trucks" makes that lose the mission)
	/// enemy carrier: sector f10, launches 2, every 3, planes 6, jet su27   (launches 2 fighters every 3 minutes until it is sunk or has none left)
	/// ally truck: course 0, 2 miles, count 4, to sector c12   (your convoy; with "goal: escort", at least one has to get there)
	/// </code>
	/// Positions are a course and a distance from the runway, where the player takes off. Course 0 is north
	/// and 90 is east; the sector map covers courses 0 to 90. Instead, "sector c12" puts the object in the middle of
	/// a sector, as the sector key names them (Dec 2026).
	/// </summary>
	public class StrikeMissionSpec
	{
		/// <summary>What the player must do.</summary>
		public enum Goal
		{
			/// <summary>Destroy every enemy, including any that arrive later in waves.</summary>
			destroy,
			/// <summary>Keep the carrier afloat: attackers within <see cref="StrikeRules.CarrierAttackMiles"/> fire on it.</summary>
			defend,
			/// <summary>Get the allied trucks where they are going: at least one, once all that are left have arrived (Jan 2027).</summary>
			escort
		}

		/// <summary>How often enemy ground targets and ships fire (EnemySkills). Normal is how they always have.</summary>
		public enum Skill
		{
			easy,
			normal,
			hard
		}

		/// <summary>The kinds of object a mission can hold.</summary>
		public enum Kind
		{
			sam,
			tower,
			radar,
			tank,
			battleship,
			chopper,
			fighter,
			carrier,
			/// <summary>A fighter on the player's side ("ally" in the file). Offline missions only.</summary>
			ally,
			/// <summary>A chopper on the player's side ("ally chopper" in the file). Offline missions only.</summary>
			allychopper,
			// Ground units and ships on the player's side: "ally sam" and so on in the file. Offline missions only.
			allysam,
			allytower,
			allytank,
			allybattleship,
			// Jan 2027. Games and servers from before them refuse a mission that has any (hasNewUnits).
			/// <summary>A heavy bomber: slow, tough, and after the carrier.</summary>
			bomber,
			/// <summary>A supply truck: unarmed, and on its way somewhere.</summary>
			truck,
			/// <summary>"enemy carrier" in the file: launches fighters until it is sunk.</summary>
			enemycarrier,
			/// <summary>A supply truck on the player's side, "ally truck" in the file.</summary>
			allytruck
		}

		/// <summary>What allies are after at the start of a mission, besides the enemies that come near them.</summary>
		public enum AllyGoal
		{
			/// <summary>Fly round their patrol area.</summary>
			patrol,
			/// <summary>Look for SAM batteries, guard towers, radar stations and tanks.</summary>
			ground,
			/// <summary>Look for battleships.</summary>
			surface,
			/// <summary>Look for every enemy, aircraft too.</summary>
			all
		}

		/// <summary>Where allies are when the mission starts.</summary>
		public enum AllyStart
		{
			air,
			/// <summary>On the runway the player takes off from, until they are told to take off.</summary>
			runway,
			/// <summary>On the mission's carrier, until they are told to take off.</summary>
			carrier
		}

		/// <summary>What destroying an enemy means for the mission.</summary>
		public enum Mark
		{
			/// <summary>Has to be destroyed, unless other enemies are must kill.</summary>
			normal,
			/// <summary>Has to be destroyed, and makes the normal ones optional ("must kill" in the file).</summary>
			mustKill,
			/// <summary>Never has to be destroyed, and the mission can be lost if it is ("don't kill" in the file).</summary>
			dontKill
		}

		/// <summary>Who loses the mission by destroying a don't kill target.</summary>
		public enum DontKillFor
		{
			/// <summary>The pilots and the allies.</summary>
			pilotsAndAllies,
			/// <summary>Only the pilots: allies or crashes don't matter.</summary>
			pilots,
			/// <summary>Anyone at all: the enemy's own shots and crashes too.</summary>
			anyone
		}

		/// <summary>Who destroyed an enemy, for <see cref="DontKillFor"/>.</summary>
		public enum Destroyer
		{
			pilot,
			ally,
			/// <summary>Another enemy, or nobody: it crashed.</summary>
			nobody
		}

		/// <summary>The most allies a mission may hold.</summary>
		public const int MaxAllies = 8;
		/// <summary>How far round its starting point an ally patrols when the mission doesn't say, in miles.</summary>
		public const float DefaultAllyPatrolMiles = 5f;

		/// <summary>One line of objects: one object, or a group spread around a point.</summary>
		public class Placement
		{
			public Kind kind;
			/// <summary>Course from the runway, in degrees (0 north, 90 east).</summary>
			public int course;
			/// <summary>Distance from the runway, in miles.</summary>
			public float miles;
			/// <summary>
			/// The sector the object sits in the middle of, such as "c12", or null if it is placed by course and distance.
			/// When set, course and miles are worked out from it (rounded), for what the game says about the object.
			/// </summary>
			public String sector;

			/// <summary>Where the object is, as said aloud: "in sector C 12" or "course 10, 18 miles".</summary>
			public String whereText
			{
				get
				{
					if (sector != null)
						return "in sector " + sectorSpoken(sector);
					return "course " + course.ToString(CultureInfo.InvariantCulture) + ", "
						+ miles.ToString("0.#", CultureInfo.InvariantCulture) + (miles == 1f ? " mile" : " miles");
				}
			}

			/// <summary>Places the object in the middle of a sector. False if the sector isn't on the map.</summary>
			public bool setSector(String typed)
			{
				String name = normalSector(typed);
				float x, y;
				// The letters could go on for ever, so the map ends as far east as it does north.
				if (name == null || !SectorMath.tryParseCenter(name, out x, out y) || x > MaxMiles)
					return false;
				sector = name;
				miles = (float)Math.Round(Math.Sqrt(x * x + y * y), 1);
				int deg = (int)Math.Round(Math.Atan2(x, y) * 180.0 / Math.PI);
				course = (deg % 360 + 360) % 360;
				return true;
			}
			/// <summary>How many objects; more than one are spread in a circle around the point.</summary>
			public int count = 1;
			/// <summary>The radius of the circle a group is spread around, in miles.</summary>
			public float spread;
			/// <summary>Tanks and battleships drive a square this many miles from their start; 0 stays put. Choppers and
			/// fighters fly the square and attack only when the player comes close; 0 chases the player.</summary>
			public float patrol;
			/// <summary>Tanks and battleships head for the carrier (defend missions). Choppers and fighters do too, and
			/// turn on a pilot who comes close (StrikeOrders.CarrierAttackerEngageMiles), Dec 2026.</summary>
			public bool attacks;
			/// <summary>Choppers and fighters run from the player instead of chasing (2026).</summary>
			public bool flees;
			/// <summary>How good the pilots of choppers and fighters are (Dec 2026). Regular is how they have always flown.</summary>
			public PilotRank rank = PilotRank.regular;
			/// <summary>
			/// The group these objects belong to, 1 to <see cref="MaxGroups"/>, or 0 for none (Dec 2026). Lines with the
			/// same number are one group, whatever kinds they are. The game gives every object its group's number
			/// (Projector.strikeGroup) for group tactics to use; a group by itself changes nothing about how they act.
			/// </summary>
			public int group;

			/// <summary>Whether these have to be destroyed, or must not be. Enemies only.</summary>
			public Mark mark;

			/// <summary>The sector trucks and bombers are sent to, such as "c12" ("to sector c12" in the file), or null.</summary>
			public String destination { get; private set; }
			/// <summary>The middle of it, in miles from the runway.</summary>
			public float toX { get; private set; }
			public float toY { get; private set; }

			/// <summary>Sends trucks or bombers to the middle of a sector, or nowhere for null. False if the sector isn't on the map.</summary>
			public bool setDestination(String typed)
			{
				if (typed == null)
				{
					destination = null;
					return true;
				}
				StrikeArea there = StrikeArea.at(typed);
				if (there == null)
					return false;
				destination = there.sector;
				toX = there.x;
				toY = there.y;
				return true;
			}

			/// <summary>An enemy carrier: how many fighters it launches at a time, how many minutes apart, and how many it has.</summary>
			public int launches = 2;
			public float every = 3f;
			public int planes = 6;
			/// <summary>An enemy carrier's first launch, in minutes after the start.</summary>
			public const float FirstLaunchMinutes = 1f;

			/// <summary>The enemy carrier these fighters come from, or null. Such a line is never in the file (launchedWaves).</summary>
			public Placement launchedBy { get; private set; }

			private String wavesMadeFor;
			private List<Placement> waves;

			/// <summary>
			/// The fighters an enemy carrier launches, as lines of their own: one for each launch. The same objects each time, until the
			/// carrier's line is changed.
			/// </summary>
			public List<Placement> launchedWaves
			{
				get
				{
					lock (this)
					{
						String now = String.Join("|", launches, every.ToString(CultureInfo.InvariantCulture), planes, jet.Id, rank, group, course, miles.ToString(CultureInfo.InvariantCulture), sector);
						if (waves != null && now == wavesMadeFor)
							return waves;
						List<Placement> made = new List<Placement>();
						for (int left = planes, n = 0; kind == Kind.enemycarrier && left > 0 && launches > 0; left -= launches, n++)
							made.Add(new Placement
							{
								kind = Kind.fighter,
								launchedBy = this,
								count = Math.Min(left, launches),
								after = FirstLaunchMinutes + n * every,
								jet = jet,
								rank = rank,
								group = group,
								course = course,
								miles = miles,
								sector = sector
							});
						wavesMadeFor = now;
						return waves = made;
					}
				}
			}

			/// <summary>How many objects the line puts in the mission in all, with a carrier's fighters.</summary>
			public int objects
			{
				get { return count + (kind == Kind.enemycarrier ? planes : 0); }
			}

			/// <summary>Enemy choppers that fly and fight like real ones (ChopperTactics) instead of the original game's.</summary>
			public bool realistic;

			/// <summary>What a chopper or fighter does: patrol if it has a patrol size, flee, or chase the player.</summary>
			public StrikeOrders.AircraftOrder order
			{
				get
				{
					return flees ? StrikeOrders.AircraftOrder.flee : patrol > 0f ? StrikeOrders.AircraftOrder.patrol
					: attacks ? StrikeOrders.AircraftOrder.attackCarrier : StrikeOrders.AircraftOrder.pursue;
				}
			}

			/// <summary>The jet these fighters fly; the F-16, the original jet, unless the mission says otherwise.</summary>
			public Jet jet = Jets.Original;
			/// <summary>Allied tanks and battleships stay by the carrier (Dec 2026).</summary>
			public bool guards;
			/// <summary>What allies go after at the start.</summary>
			public AllyGoal seeks = AllyGoal.patrol;
			/// <summary>Where allies start. On the ground they have no position, spread or goal of their own.</summary>
			public AllyStart landed = AllyStart.air;
			/// <summary>True for fighters, on either side: they have a jet type.</summary>
			public bool hasJet
			{
				get { return kind == Kind.fighter || kind == Kind.ally || kind == Kind.enemycarrier; }
			}

			/// <summary>True for enemy choppers, fighters and bombers.</summary>
			public bool isAircraft
			{
				get { return hunts || kind == Kind.bomber; }
			}

			/// <summary>True for enemy choppers and fighters, which fight pilots and take the pursue, patrol, flee and attack orders.</summary>
			public bool hunts
			{
				get { return kind == Kind.chopper || kind == Kind.fighter; }
			}

			/// <summary>True for lines whose pilots have a rank: choppers, fighters, and the fighters of an enemy carrier.</summary>
			public bool hasRank
			{
				get { return hunts || kind == Kind.enemycarrier; }
			}

			/// <summary>True for supply trucks, on either side.</summary>
			public bool isTruck
			{
				get { return kind == Kind.truck || kind == Kind.allytruck; }
			}
			/// <summary>Minutes after take-off when this group arrives; 0 means it is there from the start.</summary>
			public float after;

			public bool isFriendly
			{
				get { return kind == Kind.carrier || isAlly || isAlliedGround; }
			}

			/// <summary>True for allied fighters and choppers, which the squad and dispatch menus command.</summary>
			public bool isAlly
			{
				get { return kind == Kind.ally || kind == Kind.allychopper; }
			}

			/// <summary>True for allied SAM batteries, guard towers, tanks, battleships and trucks. They act on their own.</summary>
			public bool isAlliedGround
			{
				get { return kind == Kind.allysam || kind == Kind.allytower || kind == Kind.allytruck || movesAsAlly; }
			}

			/// <summary>True for allied tanks and battleships, which can patrol, guard the carrier or seek targets.</summary>
			public bool movesAsAlly
			{
				get { return kind == Kind.allytank || kind == Kind.allybattleship; }
			}

			public bool isWave
			{
				get { return after > 0f; }
			}
		}

		public String name = "";
		public int difficulty = 1;
		public Goal goal = Goal.destroy;
		/// <summary>Minutes allowed, or 0 for no limit. Destroy: time runs out = lost. Defend: hold out this long = won.</summary>
		public float timeLimit;
		/// <summary>At night the player's radar only picks up objects within <see cref="StrikeRules.NightRadarMiles"/>.</summary>
		public bool night;
		/// <summary>How many times the player may call the mid-air refueler (F); 0 means there is none (Dec 2026).</summary>
		public int refuels;
		/// <summary>The player may land on the carrier (F) to rearm and repair (Dec 2026). Needs a carrier.</summary>
		public bool carrierLanding;
		/// <summary>True if the player can be rearmed or repaired during the mission, by the refueler or the carrier.</summary>
		public bool canBeServiced
		{
			get { return refuels > 0 || (carrierLanding && hasCarrier); }
		}
		/// <summary>
		/// Co-op strikes only: how many times each pilot may come back after being shot down (Dec 2026). 0 means they
		/// can't, <see cref="UnlimitedRespawns"/> means as often as they like. Alone and offline it changes nothing.
		/// </summary>
		public int respawns;
		/// <summary>The value of <see cref="respawns"/> for no limit; "unlimited" in the file.</summary>
		public const int UnlimitedRespawns = -1;
		/// <summary>The most respawns a pilot can be given, other than unlimited.</summary>
		public const int MaxRespawns = 10;
		/// <summary>
		/// Co-op strikes only: how many seconds a shot-down pilot waits before they can come back. "respawn time" in the
		/// file, which is only written when it isn't the usual 3 minutes and the mission has respawns, because games and
		/// servers from before it refuse a mission that has it.
		/// </summary>
		public int respawnSeconds = DefaultRespawnSeconds;
		public const int DefaultRespawnSeconds = 180;
		public const int MinRespawnSeconds = 10;
		public const int MaxRespawnSeconds = 600;
		/// <summary>True if the mission has respawns and pilots wait something other than the usual 3 minutes for them.</summary>
		public bool hasOwnRespawnTime
		{
			get { return respawns != 0 && respawnSeconds != DefaultRespawnSeconds; }
		}
		/// <summary>
		/// True if the player's shots hit allied fighters, and theirs hit the player and each other ("friendly fire" in the
		/// file). Usually shots pass by them.
		/// </summary>
		public bool friendlyFire;
		/// <summary>
		/// How good enemy ground targets and ships are; "enemy skill" in the file, which is only written when it isn't normal, because games
		/// and servers from before it refuse a mission that has it.
		/// </summary>
		public Skill enemySkill = Skill.normal;
		/// <summary>
		/// Who loses the mission by destroying a don't kill target; "don't kill applies to" in the file, which is only written
		/// when it isn't the usual and the mission has such a target.
		/// </summary>
		public DontKillFor dontKillFor;
		/// <summary>Where the pilots have to go to win once everything else is done, or null for nowhere.</summary>
		public StrikeArea goalArea;
		/// <summary>Where the mission is lost when somebody it applies to enters, or null for nowhere.</summary>
		public StrikeArea gameOverArea;
		/// <summary>True if the mission has a goal area or a game over area, which games and servers from before Jan 2027 can't read.</summary>
		public bool hasAreas
		{
			get { return goalArea != null || gameOverArea != null; }
		}
		public String briefing = "";
		public String success = "";
		public String failure = "";
		public List<Placement> placements = new List<Placement>();

		/// <summary>Where the file came from, such as "built in" or the file's path. Not saved.</summary>
		public String source = "";

		/// <summary>The most objects a mission may hold, counting every member of every group.</summary>
		public const int MaxObjects = 100;
		/// <summary>The most objects games and servers from before Dec 31 2026 take. They refuse a mission with more.</summary>
		public const int OldMaxObjects = 60;
		/// <summary>With more enemy fighters than this close by, their sounds together are loud enough to distort.</summary>
		public const int CrowdedFighters = 24;
		/// <summary>Enemy fighters that arrive less than this many minutes apart count as arriving together.</summary>
		public const float TogetherMinutes = 2f;
		/// <summary>Groups are numbered 1 to this.</summary>
		public const int MaxGroups = 20;
		/// <summary>The most objects in one group.</summary>
		public const int MaxCount = 12;
		/// <summary>
		/// The furthest an object may be from the runway, in miles: the length of the sector map (150 before Dec 2026).
		/// </summary>
		public const float MaxMiles = SectorMath.Columns * SectorMath.SectorMiles;
		/// <summary>The longest time limit, and the latest a group can arrive, in minutes.</summary>
		public const float MaxMinutes = 60f;
		/// <summary>The most refueler calls a mission may allow, as many as the story mission.</summary>
		public const int MaxRefuels = 7;

		/// <summary>Every object a mission holds, counting group members.</summary>
		public int objectCount
		{
			get
			{
				int n = 0;
				foreach (Placement p in placements)
					n += p.objects;
				return n;
			}
		}

		/// <summary>
		/// Every line of the mission: the ones in the file, then the fighters each enemy carrier launches. What counts or numbers enemies
		/// goes by this, so that they have the same numbers in every pilot's game and on the server.
		/// </summary>
		public List<Placement> lines
		{
			get
			{
				if (!placements.Exists(p => p.kind == Kind.enemycarrier))
					return placements;
				List<Placement> all = new List<Placement>(placements);
				foreach (Placement p in placements)
					if (p.kind == Kind.enemycarrier)
						all.AddRange(p.launchedWaves);
				return all;
			}
		}

		/// <summary>The number of the first enemy of this line.</summary>
		public int firstIndexOf(Placement p)
		{
			int n = 0;
			foreach (Placement q in lines)
			{
				if (q == p)
					return n;
				if (!q.isFriendly)
					n += q.count;
			}
			return n;
		}

		/// <summary>True if the mission has anything games and servers from before these units can't read.</summary>
		public bool hasNewUnits
		{
			get
			{
				return goal == Goal.escort || (gameOverArea != null && (gameOverArea.trucks || gameOverArea.bombers))
					|| placements.Exists(p => p.isTruck || p.kind == Kind.bomber || p.kind == Kind.enemycarrier);
			}
		}

		/// <summary>True if the enemy has a carrier, which launches fighters.</summary>
		public bool hasEnemyCarrier
		{
			get { return placements.Exists(p => p.kind == Kind.enemycarrier); }
		}

		/// <summary>How many allied trucks the mission has.</summary>
		public int convoyCount
		{
			get
			{
				int n = 0;
				foreach (Placement p in placements)
					if (p.kind == Kind.allytruck)
						n += p.count;
				return n;
			}
		}

		/// <summary>True if games and servers from before Dec 31 2026 refuse this mission because of how many objects it has.</summary>
		public bool isBig
		{
			get { return objectCount > OldMaxObjects; }
		}

		/// <summary>
		/// The most enemy fighters that arrive together: within <see cref="TogetherMinutes"/> of each other. Where they
		/// arrive isn't looked at, because most of them come to the pilot.
		/// </summary>
		public int mostFightersTogether
		{
			get
			{
				int most = 0;
				List<Placement> all = lines;
				foreach (Placement first in all)
				{
					if (first.kind != Kind.fighter)
						continue;
					int n = 0;
					foreach (Placement p in all)
						if (p.kind == Kind.fighter && p.after >= first.after && p.after - first.after < TogetherMinutes)
							n += p.count;
					most = Math.Max(most, n);
				}
				return most;
			}
		}

		/// <summary>How many enemy objects the mission holds, counting group members, waves and the fighters enemy carriers launch.</summary>
		public int enemyCount
		{
			get { return enemiesAmong(lines); }
		}

		/// <summary>How many enemies the mission's own lines hold, without the fighters enemy carriers launch.</summary>
		public int placedEnemyCount
		{
			get { return enemiesAmong(placements); }
		}

		private static int enemiesAmong(List<Placement> among)
		{
			int n = 0;
			foreach (Placement p in among)
				if (!p.isFriendly)
					n += p.count;
			return n;
		}

		/// <summary>True if any enemy is marked must kill: then only those have to be destroyed.</summary>
		public bool hasMustKill
		{
			get { return placements.Exists(p => p.mark == Mark.mustKill); }
		}

		/// <summary>True if any enemy is marked don't kill.</summary>
		public bool hasDontKill
		{
			get { return placements.Exists(p => p.mark == Mark.dontKill); }
		}

		/// <summary>True if any enemy has a mark, which games and servers from before Jan 2027 can't read.</summary>
		public bool hasMarks
		{
			get { return hasMustKill || hasDontKill; }
		}

		/// <summary>
		/// True if the enemies of this line have to be destroyed: the must kill ones, or every one not marked don't kill if the
		/// mission has no must kill ones. The fighters an enemy carrier launches never have to be: sinking it is what counts. In an
		/// escort mission only must kill ones do.
		/// </summary>
		public bool isRequired(Placement p)
		{
			return p != null && !p.isFriendly && p.launchedBy == null && (hasMustKill ? p.mark == Mark.mustKill : goal != Goal.escort && p.mark != Mark.dontKill);
		}

		/// <summary>How many enemies have to be destroyed, counting group members and waves.</summary>
		public int requiredCount
		{
			get
			{
				int n = 0;
				foreach (Placement p in placements)
					if (isRequired(p))
						n += p.count;
				return n;
			}
		}

		/// <summary>How many of the enemies with these numbers had to be destroyed.</summary>
		public int requiredAmong(IEnumerable<int> indices)
		{
			int n = 0;
			foreach (int i in indices)
				if (isRequired(enemyAt(i)))
					n++;
			return n;
		}

		/// <summary>True if the mission is lost when <paramref name="by"/> destroys an enemy with this mark.</summary>
		public bool losesMission(Mark mark, Destroyer by)
		{
			return mark == Mark.dontKill
				&& (dontKillFor == DontKillFor.anyone || by == Destroyer.pilot || (by == Destroyer.ally && dontKillFor == DontKillFor.pilotsAndAllies));
		}

		/// <summary>The words for a mark in the file and aloud, or "" for a normal enemy.</summary>
		public static String markName(Mark m)
		{
			return m == Mark.mustKill ? "must kill" : m == Mark.dontKill ? "don't kill" : "";
		}

		/// <summary>The words for who a don't kill target applies to, in the file and aloud.</summary>
		public static String dontKillForName(DontKillFor w)
		{
			return w == DontKillFor.pilots ? "pilots" : w == DontKillFor.anyone ? "anyone" : "pilots and allies";
		}

		/// <summary>The enemies with this mark by kind, as said aloud: "2 SAM batteries and 1 tank".</summary>
		public String markedSpoken(Mark mark)
		{
			SortedDictionary<Kind, int> n = new SortedDictionary<Kind, int>();
			foreach (Placement p in placements)
				if (!p.isFriendly && p.mark == mark)
					n[p.kind] = (n.TryGetValue(p.kind, out int before) ? before : 0) + p.count;
			List<String> parts = new List<String>();
			foreach (KeyValuePair<Kind, int> k in n)
				parts.Add(k.Value + " " + kindName(k.Key, k.Value != 1));
			return joined(parts);
		}

		/// <summary>
		/// Why a mission was lost through a don't kill target: "Bob destroyed a tank marked don't kill", or
		/// "a tank marked don't kill was destroyed" when <paramref name="who"/> is null or empty.
		/// </summary>
		public static String dontKillDestroyed(Kind kind, String who)
		{
			String what = withArticle(kind) + " marked don't kill";
			return String.IsNullOrEmpty(who) ? what + " was destroyed" : who + " destroyed " + what;
		}

		/// <summary>How many allied ground units and ships the mission holds. They don't count toward MaxAllies, which is for the squad.</summary>
		public int alliedGroundCount
		{
			get
			{
				int n = 0;
				foreach (Placement p in placements)
					if (p.isAlliedGround)
						n += p.count;
				return n;
			}
		}

		/// <summary>True if anyone fights on the player's side.</summary>
		public bool hasAllies
		{
			get { return allyCount + alliedGroundCount > 0; }
		}

		/// <summary>How many allies the mission holds, fighters and choppers.</summary>
		public int allyCount
		{
			get
			{
				int n = 0;
				foreach (Placement p in placements)
					if (p.isAlly)
						n += p.count;
				return n;
			}
		}

		/// <summary>The mission's allies as said aloud: "4 allied fighters", or "2 allied fighters and 1 allied chopper".</summary>
		public String alliesSpoken()
		{
			SortedDictionary<Kind, int> n = new SortedDictionary<Kind, int>();
			foreach (Placement p in placements)
				if (p.isAlly || p.isAlliedGround)
					n[p.kind] = (n.TryGetValue(p.kind, out int before) ? before : 0) + p.count;
			List<String> parts = new List<String>();
			foreach (KeyValuePair<Kind, int> k in n)
				parts.Add(k.Value + " " + kindName(k.Key, k.Value != 1));
			return joined(parts);
		}

		/// <summary>"a", "a and b", or "a, b and c".</summary>
		public static String joined(List<String> parts)
		{
			if (parts.Count < 2)
				return parts.Count == 0 ? "" : parts[0];
			return String.Join(", ", parts.GetRange(0, parts.Count - 1)) + " and " + parts[parts.Count - 1];
		}

		/// <summary>How many allies start here.</summary>
		public int alliesStarting(AllyStart where)
		{
			int n = 0;
			foreach (Placement p in placements)
				if (p.isAlly && p.landed == where)
					n += p.count;
			return n;
		}

		/// <summary>True if any enemy fighters fly something other than the F-16, which older games and servers can't read.</summary>
		public bool hasEnemyJets
		{
			get
			{
				foreach (Placement p in placements)
					if (p.kind == Kind.fighter && !p.jet.isOriginal)
						return true;
				return false;
			}
		}

		/// <summary>True if the enemy has ground targets or ships, which are what the enemy skill is for.</summary>
		public bool hasEnemySurface
		{
			get { return placements.Exists(p => !p.isFriendly && !p.isAircraft && !p.isTruck); }
		}

		/// <summary>True if any pilots have a rank other than regular, which older games and servers can't read.</summary>
		public bool hasRanks
		{
			get { return placements.Exists(p => p.hasRank && p.rank != PilotRank.regular); }
		}

		/// <summary>True if any enemy choppers are realistic, which older games and servers can't read.</summary>
		public bool hasRealisticChoppers
		{
			get
			{
				foreach (Placement p in placements)
					if (p.realistic)
						return true;
				return false;
			}
		}

		public bool hasCarrier
		{
			get
			{
				foreach (Placement p in placements)
					if (p.kind == Kind.carrier)
						return true;
				return false;
			}
		}

		/// <summary>"a tank", "an enemy carrier".</summary>
		public static String withArticle(Kind k)
		{
			String name = kindName(k, false);
			return (name.StartsWith("SAM") || "aeiou".IndexOf(name[0]) < 0 ? "a " : "an ") + name;
		}

		/// <summary>The spoken name of an object kind, such as "SAM battery".</summary>
		public static String kindName(Kind k, bool plural)
		{
			switch (k)
			{
				case Kind.sam: return plural ? "SAM batteries" : "SAM battery";
				case Kind.tower: return plural ? "guard towers" : "guard tower";
				case Kind.radar: return plural ? "radar stations" : "radar station";
				case Kind.tank: return plural ? "tanks" : "tank";
				case Kind.battleship: return plural ? "battleships" : "battleship";
				case Kind.chopper: return plural ? "choppers" : "chopper";
				case Kind.fighter: return plural ? "fighters" : "fighter";
				case Kind.carrier: return plural ? "aircraft carriers" : "aircraft carrier";
				case Kind.ally: return plural ? "allied fighters" : "allied fighter";
				case Kind.allysam: return plural ? "allied SAM batteries" : "allied SAM battery";
				case Kind.allytower: return plural ? "allied guard towers" : "allied guard tower";
				case Kind.allytank: return plural ? "allied tanks" : "allied tank";
				case Kind.allybattleship: return plural ? "allied battleships" : "allied battleship";
				case Kind.allychopper: return plural ? "allied choppers" : "allied chopper";
				case Kind.bomber: return plural ? "heavy bombers" : "heavy bomber";
				case Kind.truck: return plural ? "supply trucks" : "supply truck";
				case Kind.enemycarrier: return plural ? "enemy carriers" : "enemy carrier";
				case Kind.allytruck: return plural ? "allied trucks" : "allied truck";
			}
			return k.ToString();
		}

		/// <summary>The objects of one line as said aloud, with the jet if it isn't the F-16: "2 Su-27 fighters", "1 allied F-15 fighter".</summary>
		public static String groupName(Placement p)
		{
			String what = kindName(p.kind, p.count != 1);
			if (p.hasJet && !p.jet.isOriginal)
				what = what.Replace("fighter", p.jet.ShortName + " fighter");
			// A rank other than regular is said too: "2 veteran fighters" (Dec 2026, balancing).
			return p.count.ToString(CultureInfo.InvariantCulture) + " " + (p.hunts && p.rank != PilotRank.regular ? p.rank.ToString() + " " : "") + what;
		}

		/// <summary>
		/// Where each member of a group starts, in game miles (x east, y north). One object sits on the point;
		/// a group is spread evenly around a circle of radius <see cref="Placement.spread"/>, starting due north.
		/// </summary>
		/// <summary>The closest, in miles, a wave of choppers or fighters appears to the player.</summary>
		public const float WaveClearMiles = 10f;

		/// <summary>
		/// The spot (x, y) moved straight out from (px, py) until it is at least minMiles away; unchanged if it already
		/// is. A spot right on (px, py) goes north of it.
		/// </summary>
		public static float[] clearOf(float x, float y, float px, float py, float minMiles)
		{
			float dx = x - px, dy = y - py;
			float d = (float)Math.Sqrt(dx * dx + dy * dy);
			if (d >= minMiles)
				return new float[] { x, y };
			if (d < 0.01f)
				return new float[] { px, py + minMiles };
			return new float[] { px + dx / d * minMiles, py + dy / d * minMiles };
		}

		/// <summary>Several choppers or fighters on one line are never closer than a circle this many miles out.</summary>
		public const float AircraftMinSpreadMiles = 1f;
		/// <summary>The same for trucks, which one sound can't stand for either.</summary>
		public const float TruckMinSpreadMiles = 0.25f;

		public static List<float[]> positions(Placement p)
		{
			List<float[]> list = new List<float[]>();
			middleOf(p, out float cx, out float cy);
			// Choppers and fighters put "all in one spot" start a mile apart instead: on one point they flew as one, on
			// top of each other, all the way to the pilot (forum report, Dec 2026).
			float spread = p.isAircraft && p.count > 1 && p.spread <= 0f ? AircraftMinSpreadMiles : p.isTruck && p.spread <= 0f ? TruckMinSpreadMiles : p.spread;
			if (p.count <= 1 || spread <= 0f)
			{
				for (int i = 0; i < Math.Max(1, p.count); i++)
					list.Add(new float[] { cx, cy });
				return list;
			}
			for (int i = 0; i < p.count; i++)
			{
				double a = 2.0 * Math.PI * i / p.count;
				list.Add(new float[] { cx + (float)(spread * Math.Sin(a)), cy + (float)(spread * Math.Cos(a)) });
			}
			return list;
		}

		/// <summary>
		/// Reads a mission. Throws <see cref="FormatException"/> naming the line if anything is wrong, so a
		/// mission someone wrote by hand gets a useful message.
		/// </summary>
		public static StrikeMissionSpec parse(String text)
		{
			StrikeMissionSpec m = new StrikeMissionSpec();
			if (text == null)
				throw new FormatException("The mission file is empty.");
			String[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
			for (int n = 0; n < lines.Length; n++)
			{
				String line = lines[n].Trim();
				if (n == 0 && line.Length > 0 && line[0] == '﻿')
					line = line.Substring(1).Trim();
				if (line.Length == 0 || line.StartsWith("#"))
					continue;
				int colon = line.IndexOf(':');
				if (colon <= 0)
					throw new FormatException($"Line {n + 1}: expected a setting or an object, such as \"name: My mission\" or \"sam: course 0, 20 miles\".");
				String key = line.Substring(0, colon).Trim().ToLowerInvariant();
				String value = line.Substring(colon + 1).Trim();
				try
				{
					m.readLine(key, value);
				}
				catch (FormatException e)
				{
					throw new FormatException($"Line {n + 1}: {e.Message}");
				}
			}
			m.validate();
			return m;
		}

		/// <summary>Text with the curly apostrophes a word processor or phone keyboard types made plain, so "don't" is one word.</summary>
		private static String plainApostrophes(String s)
		{
			return s.Replace('\u2019', '\'').Replace('\u2018', '\'');
		}

		private void readLine(String key, String value)
		{
			switch (plainApostrophes(key))
			{
				case "don't kill applies to":
				case "dont kill applies to":
					foreach (DontKillFor w in Enum.GetValues(typeof(DontKillFor)))
						if (value.Trim().Equals(dontKillForName(w), StringComparison.OrdinalIgnoreCase))
						{
							dontKillFor = w;
							return;
						}
					throw new FormatException("don't kill applies to must be pilots and allies, pilots, or anyone.");
				case "goal area":
					goalArea = StrikeArea.parse(value, true);
					return;
				case "game over area":
					gameOverArea = StrikeArea.parse(value, false);
					return;
				case "name":
					name = value;
					return;
				case "difficulty":
					difficulty = Math.Clamp(readInt(value, "difficulty"), 1, 5);
					return;
				case "goal":
					if (!Enum.TryParse(value.Trim().ToLowerInvariant(), out goal) || !Enum.IsDefined(typeof(Goal), goal))
						throw new FormatException("the goal must be destroy, defend or escort.");
					return;
				case "time limit":
					timeLimit = readFloat(value, "time limit");
					if (timeLimit < 0f || timeLimit > MaxMinutes)
						throw new FormatException($"the time limit must be from 0 to {MaxMinutes} minutes.");
					return;
				case "night":
					night = readYesNo(value, "night");
					return;
				case "refuels":
				case "refueler":
					refuels = readInt(value, "refuels");
					if (refuels < 0 || refuels > MaxRefuels)
						throw new FormatException($"refuels must be from 0 to {MaxRefuels}.");
					return;
				case "carrier landing":
					carrierLanding = readYesNo(value, "carrier landing");
					return;
				case "friendly fire":
					friendlyFire = readYesNo(value, "friendly fire");
					return;
				case "enemy skill":
					if (!Enum.TryParse(value.Trim().ToLowerInvariant(), out enemySkill) || !Enum.IsDefined(typeof(Skill), enemySkill))
						throw new FormatException("enemy skill must be easy, normal or hard.");
					return;
				case "respawns":
					if (value.Trim().Equals("unlimited", StringComparison.OrdinalIgnoreCase))
					{
						respawns = UnlimitedRespawns;
						return;
					}
					respawns = readInt(value, "respawns");
					if (respawns < 0 || respawns > MaxRespawns)
						throw new FormatException($"respawns must be from 0 to {MaxRespawns}, or unlimited.");
					return;
				case "respawn time":
					{
						String seconds = value.Trim();
						if (seconds.EndsWith("seconds", StringComparison.OrdinalIgnoreCase))
							seconds = seconds.Substring(0, seconds.Length - "seconds".Length).Trim();
						respawnSeconds = readInt(seconds, "respawn time");
						if (respawnSeconds < MinRespawnSeconds || respawnSeconds > MaxRespawnSeconds)
							throw new FormatException($"respawn time must be from {MinRespawnSeconds} to {MaxRespawnSeconds} seconds.");
						return;
					}
				case "briefing":
					briefing = value;
					return;
				case "success":
					success = value;
					return;
				case "failure":
					failure = value;
					return;
			}
			if (key.StartsWith("group ", StringComparison.Ordinal))
			{
				readGroupPlan(readInt(key.Substring(6), "group"), value);
				return;
			}
			Kind kind;
			if (!Enum.TryParse(key.Replace(" ", ""), out kind) || !Enum.IsDefined(typeof(Kind), kind))
				throw new FormatException($"\"{key}\" isn't a setting or an object this game knows. Objects are sam, tower, radar, tank, battleship, chopper, fighter, bomber, truck, enemy carrier, ally, ally chopper, ally sam, ally tower, ally tank, ally battleship, ally truck and carrier.");
			placements.Add(readPlacement(kind, value));
		}

		private static Placement readPlacement(Kind kind, String value)
		{
			Placement p = new Placement();
			p.kind = kind;
			bool hasCourse = false, hasMiles = false, hasSector = false, hasRank = false;
			foreach (String raw in value.Split(','))
			{
				String part = raw.Trim().ToLowerInvariant();
				if (part.Length == 0)
					continue;
				String[] words = part.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
				if (words.Length == 1 && words[0] == "attacks")
				{
					p.attacks = true;
					continue;
				}
				if (words.Length == 1 && words[0] == "guards")
				{
					p.guards = true;
					continue;
				}
				if (words.Length == 1 && words[0] == "realistic")
				{
					if (kind != Kind.chopper)
						throw new FormatException("only enemy choppers can be realistic.");
					p.realistic = true;
					continue;
				}
				if (words.Length == 1 && (words[0] == "flees" || words[0] == "flee"))
				{
					p.flees = true;
					continue;
				}
				PilotRank rank;
				if (words.Length == 1 && PilotSkill.tryParse(words[0], out rank))
				{
					p.rank = rank;
					hasRank = true;
					continue;
				}
				if (words[0] == "to" && words.Length >= 3 && words[1] == "sector")
				{
					String typed = String.Join("", words, 2, words.Length - 2);
					if (!p.isTruck && kind != Kind.bomber)
						throw new FormatException("only trucks and bombers can be sent to a sector with \"to\".");
					if (!p.setDestination(typed))
						throw new FormatException($"\"{typed}\" isn't a sector on the map. Write it as the sector key says it, such as \"to sector c12\".");
					continue;
				}
				if (words[0] == "sector" && words.Length >= 2)
				{
					String typed = String.Join("", words, 1, words.Length - 1);
					if (!p.setSector(typed))
						throw new FormatException($"\"{typed}\" isn't a sector on the map. Write it as the sector key says it, such as \"sector c12\".");
					hasSector = true;
					continue;
				}
				if (words.Length == 2 && words[1] == "kill")
				{
					words[0] = plainApostrophes(words[0]);
					if (words[0] != "must" && words[0] != "don't" && words[0] != "dont")
						throw new FormatException($"\"{raw.Trim()}\" isn't understood. Use must kill or don't kill.");
					if (p.isFriendly)
						throw new FormatException("only enemies can be must kill or don't kill.");
					if (p.mark != Mark.normal)
						throw new FormatException("give must kill or don't kill once, not both.");
					p.mark = words[0] == "must" ? Mark.mustKill : Mark.dontKill;
					continue;
				}
				if (words.Length != 2)
					throw new FormatException($"\"{raw.Trim()}\" should be two words, such as \"course 30\" or \"20 miles\".");
				if (words[1] == "miles" || words[1] == "mile")
				{
					p.miles = readFloat(words[0], "distance");
					hasMiles = true;
					continue;
				}
				switch (words[0])
				{
					case "course":
						p.course = readInt(words[1], "course");
						if (p.course < 0 || p.course > 359)
							throw new FormatException("a course must be from 0 to 359.");
						hasCourse = true;
						break;
					case "count":
						p.count = readInt(words[1], "count");
						if (p.count < 1 || p.count > MaxCount)
							throw new FormatException($"a count must be from 1 to {MaxCount}.");
						break;
					case "spread":
						p.spread = readFloat(words[1], "spread");
						if (p.spread < 0f || p.spread > 20f)
							throw new FormatException("spread must be from 0 to 20 miles.");
						break;
					case "patrol":
						p.patrol = readFloat(words[1], "patrol");
						if (p.patrol < 0f || p.patrol > 20f)
							throw new FormatException("patrol must be from 0 to 20 miles.");
						break;
					case "group":
						p.group = readInt(words[1], "group");
						if (p.group < 1 || p.group > MaxGroups)
							throw new FormatException($"a group must be a number from 1 to {MaxGroups}.");
						break;
					case "jet":
						p.jet = Jets.byWord(words[1]);
						if (p.jet == null)
							throw new FormatException($"\"{words[1]}\" isn't a jet this game knows. Jets are {Jets.words()}.");
						if (!p.hasJet)
							throw new FormatException("only fighters, allied fighters and enemy carriers have a jet.");
						break;
					case "seeks":
						if (!p.isAlly && !p.movesAsAlly)
							throw new FormatException("only allied aircraft, tanks and battleships can seek ground targets, surface targets or all targets.");
						if (!Enum.TryParse(words[1], out p.seeks) || !Enum.IsDefined(typeof(AllyGoal), p.seeks) || p.seeks == AllyGoal.patrol)
							throw new FormatException("allies can seek ground, surface or all.");
						break;
					case "landed":
						if (!p.isAlly)
							throw new FormatException("only allied fighters and choppers can start landed.");
						if (words[1] != "runway" && words[1] != "carrier")
							throw new FormatException("allies can start landed on the runway or the carrier: \"landed runway\" or \"landed carrier\".");
						p.landed = words[1] == "runway" ? AllyStart.runway : AllyStart.carrier;
						break;
					case "launches":
					case "every":
					case "planes":
						if (kind != Kind.enemycarrier)
							throw new FormatException($"only an enemy carrier can have \"{words[0]}\".");
						if (words[0] == "every")
						{
							p.every = readFloat(words[1], "every");
							if (p.every < 1f || p.every > MaxMinutes)
								throw new FormatException($"every must be from 1 to {MaxMinutes} minutes.");
							break;
						}
						int planes = readInt(words[1], words[0]), most = words[0] == "planes" ? MaxPlanes : MaxLaunch;
						if (planes < 1 || planes > most)
							throw new FormatException($"{words[0]} must be from 1 to {most}.");
						if (words[0] == "planes")
							p.planes = planes;
						else
							p.launches = planes;
						break;
					case "after":
						p.after = readFloat(words[1], "after");
						if (p.after < 0f || p.after > MaxMinutes)
							throw new FormatException($"after must be from 0 to {MaxMinutes} minutes.");
						break;
					default:
						throw new FormatException($"\"{raw.Trim()}\" isn't understood. Use course, miles, sector, count, spread, patrol, after, group, jet, seeks, landed, to sector, launches, every, planes, guards, attacks, flees, realistic, must kill, don't kill, or a pilot rank (rookie, regular, veteran or ace).");
				}
			}
			if (p.landed != AllyStart.air)
			{
				if (hasSector || hasCourse || hasMiles || p.spread > 0f)
					throw new FormatException("allies that start landed are on the runway or the carrier, so they can't have a course, distance, sector or spread.");
				if (p.patrol > 0f || p.seeks != AllyGoal.patrol)
					throw new FormatException("allies that start landed wait to be told to take off, so they can't have patrol or seeks.");
				if (p.isWave)
					throw new FormatException("allies are there from the start, so they can't have \"after\".");
				return p;
			}
			if (hasSector && (hasCourse || hasMiles))
				throw new FormatException("give either a sector or a course and distance, not both.");
			if (!hasSector && (!hasCourse || !hasMiles))
				throw new FormatException("every object needs a course and a distance, such as \"course 30, 20 miles\", or a sector, such as \"sector c12\".");
			if (!hasSector && (p.miles < 0f || p.miles > MaxMiles))
				throw new FormatException($"a distance must be from 0 to {MaxMiles} miles, the size of the map.");
			bool ground = kind == Kind.tank || kind == Kind.battleship;
			if (p.attacks && !ground && !p.isAircraft)
				throw new FormatException("only tanks, battleships, choppers, fighters and bombers can attack the carrier.");
			if (p.attacks && p.isAircraft && (p.flees || p.patrol > 0f || p.destination != null))
				throw new FormatException("an aircraft can attack the carrier, patrol or flee, only one of them.");
			if (p.destination != null && p.patrol > 0f)
				throw new FormatException("trucks and bombers can be sent to a sector or patrol, not both.");
			if (kind == Kind.bomber && p.patrol <= 0f && p.destination == null)
				p.attacks = true; // what bombers are for
			if (kind == Kind.allytruck && p.destination == null)
				throw new FormatException("allied trucks need somewhere to go, such as \"to sector c12\".");
			if (p.isTruck && p.destination != null && milesToGo(p) < MinTripMiles)
				throw new FormatException($"trucks have to start at least {MinTripMiles} miles from where they are going.");
			if (p.guards && !p.movesAsAlly)
				throw new FormatException("only allied tanks and battleships can guard the carrier.");
			if (p.isAlly || p.isAlliedGround)
			{
				if (p.flees)
					throw new FormatException("allies can't flee.");
				if (p.patrol > 0f && p.isAlliedGround && !p.movesAsAlly)
					throw new FormatException("allied SAM batteries, guard towers and trucks can't patrol.");
				if (p.guards && (p.patrol > 0f || p.seeks != AllyGoal.patrol))
					throw new FormatException("allies can guard the carrier, patrol or seek targets, only one of them.");
				if (p.isWave)
					throw new FormatException("allies are there from the start, so they can't have \"after\".");
				if (p.patrol > 0f && p.seeks != AllyGoal.patrol)
					throw new FormatException("allies can patrol or seek targets, not both.");
				return p;
			}
			if (p.patrol > 0f && !ground && !p.isAircraft && kind != Kind.truck && kind != Kind.enemycarrier)
				throw new FormatException("only tanks, trucks, ships, choppers, fighters and bombers can patrol.");
			if (p.flees && !p.hunts)
				throw new FormatException("only choppers and fighters can flee.");
			if (hasRank && !p.hasRank)
				throw new FormatException("only choppers, fighters and enemy carriers have a pilot rank (rookie, regular, veteran or ace).");
			if (kind == Kind.enemycarrier && (p.isWave || p.count > 1))
				throw new FormatException("an enemy carrier is there from the start, one to a line.");
			if (p.flees && p.patrol > 0f)
				throw new FormatException("an aircraft can patrol or flee, not both.");
			if (kind == Kind.carrier && p.group != 0)
				throw new FormatException("the carrier is yours, so it can't be in a group of enemies.");
			if (p.isFriendly && p.group != 0)
				throw new FormatException("allies are on your side, so they can't be in a group of enemies.");
			if (kind == Kind.carrier && (p.isWave || p.count > 1))
				throw new FormatException("there can only be one carrier, there from the start.");
			return p;
		}

		/// <summary>The most fighters an enemy carrier launches at a time, and the most it has.</summary>
		public const int MaxLaunch = 6, MaxPlanes = 30;
		/// <summary>Trucks start at least this far from where they are going, in miles.</summary>
		public const float MinTripMiles = 3f;

		/// <summary>How far a line of trucks or bombers is from where it is sent, in miles; 0 for nowhere.</summary>
		public static float milesToGo(Placement p)
		{
			if (p.destination == null)
				return 0f;
			float cx, cy;
			middleOf(p, out cx, out cy);
			return (float)Math.Sqrt((p.toX - cx) * (p.toX - cx) + (p.toY - cy) * (p.toY - cy));
		}

		/// <summary>The middle of a line, in miles from the runway.</summary>
		public static void middleOf(Placement p, out float cx, out float cy)
		{
			cx = (float)(p.miles * Math.Sin(p.course * Math.PI / 180.0));
			cy = (float)(p.miles * Math.Cos(p.course * Math.PI / 180.0));
			if (p.sector != null)
				SectorMath.tryParseCenter(p.sector, out cx, out cy); // exactly the middle, not the rounded course and distance
		}

		private void validate()
		{
			if (name.Trim().Length == 0)
				throw new FormatException("The mission needs a name, such as \"name: Coastal SAM sweep\".");
			if (enemyCount == 0)
				throw new FormatException("The mission has no enemies to fight.");
			if (goal == Goal.escort && convoyCount == 0)
				throw new FormatException("An escort mission needs allied trucks to escort.");
			if (gameOverArea != null && gameOverArea.trucks && !placements.Exists(p => p.kind == Kind.truck))
				throw new FormatException("The game over area is for enemy trucks, and the mission has none.");
			if (gameOverArea != null && gameOverArea.bombers && !placements.Exists(p => p.kind == Kind.bomber))
				throw new FormatException("The game over area is for enemy bombers, and the mission has none.");
			if (requiredCount == 0 && goal != Goal.escort)
				throw new FormatException("Every enemy is marked don't kill, so there is nothing to destroy.");
			if (goalArea != null && gameOverArea != null && goalArea.sector == gameOverArea.sector)
				throw new FormatException("The goal area and the game over area can't be the same sector.");
			if (objectCount > MaxObjects)
				throw new FormatException($"The mission has {objectCount} objects; the most is {MaxObjects}.");
			if (allyCount > MaxAllies)
				throw new FormatException($"The mission has {allyCount} allies; the most is {MaxAllies}.");
			int carriers = 0;
			bool attackers = false, guards = false;
			foreach (Placement p in placements)
			{
				if (p.kind == Kind.carrier)
					carriers++;
				if (p.attacks)
					attackers = true;
				guards |= p.guards;
			}
			List<int> inUse = groups;
			foreach (GroupPlan g in groupPlans.Values)
			{
				if (!inUse.Contains(g.number))
					throw new FormatException($"Group {g.number} has settings but nothing is in it.");
				if (g.objective == GroupObjective.group && !inUse.Contains(g.otherGroup))
					throw new FormatException($"Group {g.number} protects group {g.otherGroup}, but nothing is in group {g.otherGroup}.");
				if (g.attacksCarrier)
					attackers = true;
			}
			if (carriers > 1)
				throw new FormatException("There can only be one carrier.");
			if (goal == Goal.defend && carriers == 0)
				throw new FormatException("A defend mission needs a carrier to defend.");
			if (attackers && carriers == 0 && goal != Goal.escort) // there they go for the convoy
				throw new FormatException("Attackers need a carrier to attack.");
			if (guards && carriers == 0)
				throw new FormatException("Allies that guard the carrier need a carrier.");
			if (carriers == 0 && alliesStarting(AllyStart.carrier) > 0)
				throw new FormatException("Allies that start on the carrier need a carrier.");
			if (carrierLanding && carriers == 0)
				throw new FormatException("Carrier landing needs a carrier to land on.");
		}

		/// <summary>The settings of the groups that have any (Dec 2026), by group number.</summary>
		public SortedDictionary<int, GroupPlan> groupPlans = new SortedDictionary<int, GroupPlan>();

		/// <summary>A group's settings, or null if it has none (or is group 0, no group).</summary>
		public GroupPlan planFor(int group)
		{
			GroupPlan p;
			return group > 0 && groupPlans.TryGetValue(group, out p) && p.stance != GroupStance.none ? p : null;
		}

		/// <summary>True if these objects head for the carrier: their own line says so, or their group's settings do.</summary>
		public bool attacksCarrier(Placement p)
		{
			GroupPlan g = planFor(p.group);
			if (g != null)
				return p.kind == Kind.bomber ? p.attacks : g.attacksCarrier && !p.isTruck && p.kind != Kind.carrier && p.kind != Kind.enemycarrier;
			return p.attacks;
		}

		private void readGroupPlan(int number, String value)
		{
			if (number < 1 || number > MaxGroups)
				throw new FormatException($"a group must be a number from 1 to {MaxGroups}.");
			GroupPlan g = new GroupPlan { number = number };
			bool hasObjective = false;
			foreach (String raw in value.Split(','))
			{
				String part = raw.Trim().ToLowerInvariant();
				if (part.Length == 0)
					continue;
				String[] words = part.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
				GroupStance stance;
				if (words.Length == 1 && Enum.TryParse(words[0], out stance) && Enum.IsDefined(typeof(GroupStance), stance) && stance != GroupStance.none
					&& !Char.IsDigit(words[0][0]))
				{
					g.stance = stance;
					continue;
				}
				if ((words[0] == "target" || words[0] == "protects") && words.Length >= 2)
				{
					if (hasObjective)
						throw new FormatException("a group has one target or one thing it protects.");
					hasObjective = true;
					if (words.Length == 2 && words[1] == "carrier")
						g.objective = GroupObjective.carrier;
					else if (words.Length == 2 && (words[1] == "pilots" || words[1] == "pilot"))
						g.objective = GroupObjective.pilots;
					else if (words[1] == "sector" && words.Length >= 3)
					{
						String typed = String.Join("", words, 2, words.Length - 2);
						Placement probe = new Placement();
						if (!probe.setSector(typed))
							throw new FormatException($"\"{typed}\" isn't a sector on the map.");
						g.objective = GroupObjective.sector;
						g.sector = probe.sector;
					}
					else if (words[1] == "group" && words.Length == 3)
					{
						g.objective = GroupObjective.group;
						g.otherGroup = readInt(words[2], "group");
					}
					else
						throw new FormatException($"\"{raw.Trim()}\" isn't understood. A group's target is carrier, pilots or a sector; it protects a sector or another group.");
					continue;
				}
				throw new FormatException($"\"{raw.Trim()}\" isn't understood. Write a group's settings as, say, \"offensive, target carrier\" or \"defensive, protects group 1\".");
			}
			if (g.stance == GroupStance.none)
				throw new FormatException("a group's settings start with offensive, defensive or neutral.");
			if (g.stance == GroupStance.neutral && g.objective != GroupObjective.none)
				throw new FormatException("a neutral group stays where it is: it has no target and protects nothing but itself.");
			if (g.stance == GroupStance.offensive && g.objective == GroupObjective.group)
				throw new FormatException("an offensive group's target is the carrier, the pilots or a sector, not another group.");
			if (g.stance == GroupStance.defensive && (g.objective == GroupObjective.carrier || g.objective == GroupObjective.pilots))
				throw new FormatException("a defensive group protects a sector or another group (or, with nothing named, its own ground objects).");
			if (g.objective == GroupObjective.group && (g.otherGroup < 1 || g.otherGroup > MaxGroups || g.otherGroup == number))
				throw new FormatException($"a group protects another group, numbered 1 to {MaxGroups}.");
			if (groupPlans.ContainsKey(number))
				throw new FormatException($"group {number} already has its settings on an earlier line.");
			groupPlans[number] = g;
		}

		/// <summary>
		/// Puts group settings right after objects were added, moved or removed: settings of a group with nothing in
		/// it go, a group that protected one goes back to protecting its own ground objects, and with no carrier
		/// left a group that went for it goes for the pilots. Returns true if anything changed.
		/// </summary>
		public bool tidyGroupPlans()
		{
			bool changed = false;
			List<int> filled = groups;
			foreach (int n in new List<int>(groupPlans.Keys))
				if (!filled.Contains(n))
				{
					groupPlans.Remove(n);
					changed = true;
				}
			foreach (GroupPlan g in groupPlans.Values)
			{
				if (g.objective == GroupObjective.group && !filled.Contains(g.otherGroup))
				{
					g.objective = GroupObjective.none;
					g.otherGroup = 0;
					changed = true;
				}
				if (g.objective == GroupObjective.carrier && !hasCarrier)
				{
					g.objective = GroupObjective.pilots;
					changed = true;
				}
			}
			return changed;
		}

		/// <summary>
		/// The line enemy number <paramref name="index"/> comes from (enemies are numbered in file order), or null for a number
		/// the mission doesn't have.
		/// </summary>
		public Placement enemyAt(int index)
		{
			if (index < 0)
				return null;
			int n = 0;
			foreach (Placement p in lines)
			{
				if (p.isFriendly)
					continue;
				if (index < n + p.count)
					return p;
				n += p.count;
			}
			return null;
		}

		/// <summary>
		/// The numbers of the fighters a sunk enemy carrier hadn't launched yet, which now never come. Empty for another enemy.
		/// </summary>
		public List<int> neverLaunched(int destroyedIndex, double elapsedMinutes)
		{
			List<int> list = new List<int>();
			Placement ship = enemyAt(destroyedIndex);
			if (ship == null || ship.kind != Kind.enemycarrier)
				return list;
			foreach (Placement p in ship.launchedWaves)
				if (p.after > elapsedMinutes)
				{
					int first = firstIndexOf(p);
					for (int i = 0; i < p.count; i++)
						list.Add(first + i);
				}
			return list;
		}

		/// <summary>The numbers of the groups that have objects, lowest first.</summary>
		public List<int> groups
		{
			get
			{
				List<int> list = new List<int>();
				foreach (Placement p in placements)
					if (p.group > 0 && !list.Contains(p.group))
						list.Add(p.group);
				list.Sort();
				return list;
			}
		}

		/// <summary>The lines of objects in a group, in file order.</summary>
		public List<Placement> groupMembers(int group)
		{
			return placements.FindAll(p => p.group == group && group > 0);
		}

		/// <summary>The lowest group number not in use, or 0 if all <see cref="MaxGroups"/> are.</summary>
		public int nextFreeGroup()
		{
			List<int> used = groups;
			for (int g = 1; g <= MaxGroups; g++)
				if (!used.Contains(g))
					return g;
			return 0;
		}

		/// <summary>Writes the mission in the same form <see cref="parse"/> reads.</summary>
		/// <param name="withRespawns">False leaves the respawns setting out, for games and servers from before it, which
		/// refuse a mission with a setting they don't know.</param>
		/// <param name="withRespawnTime">False leaves only the respawn time out, for games and servers that know respawns
		/// but not that; they use 3 minutes.</param>
		/// <param name="withJets">False leaves out which jets enemy fighters fly, for games and servers from before that; they
		/// all fly the F-16.</param>
		/// <param name="withAllies">False leaves the allies out, for servers and games from before allies in co-op.</param>
		/// <param name="withSkill">False leaves the enemy skill out, for games and servers from before it; their enemies are normal.</param>
		/// <param name="withRealistic">False leaves out which choppers are realistic, for games and servers from before that; they are all classic.</param>
		/// <param name="withRanks">False leaves out pilot ranks and enemy groups with their settings, for games and servers from
		/// before those; all pilots are regulars then, and every enemy acts on its own.</param>
		public String toText(bool withRespawns = true, bool withRespawnTime = true, bool withJets = true, bool withAllies = true, bool withSkill = true, bool withRealistic = true, bool withRanks = true)
		{
			CultureInfo c = CultureInfo.InvariantCulture;
			StringBuilder s = new StringBuilder();
			s.Append("# Three-D Velocity strike mission. Lines starting with # are notes.\n");
			s.Append("name: ").Append(oneLine(name)).Append('\n');
			s.Append("difficulty: ").Append(difficulty.ToString(c)).Append('\n');
			s.Append("goal: ").Append(goal.ToString()).Append('\n');
			s.Append("time limit: ").Append(timeLimit.ToString(c)).Append('\n');
			s.Append("night: ").Append(night ? "yes" : "no").Append('\n');
			if (withSkill && enemySkill != Skill.normal)
				s.Append("enemy skill: ").Append(enemySkill.ToString()).Append('\n');
			if (refuels > 0)
				s.Append("refuels: ").Append(refuels.ToString(c)).Append('\n');
			if (carrierLanding)
				s.Append("carrier landing: yes\n");
			if (withRespawns && respawns != 0)
			{
				s.Append("respawns: ").Append(respawns == UnlimitedRespawns ? "unlimited" : respawns.ToString(c)).Append('\n');
			}
			if (withRespawns && withRespawnTime && hasOwnRespawnTime)
				s.Append("respawn time: ").Append(respawnSeconds.ToString(c)).Append(" seconds\n");
			if (withAllies && friendlyFire && hasAllies)
				s.Append("friendly fire: yes\n");
			if (dontKillFor != DontKillFor.pilotsAndAllies && hasDontKill)
				s.Append("don't kill applies to: ").Append(dontKillForName(dontKillFor)).Append('\n');
			if (goalArea != null)
				s.Append("goal area: ").Append(goalArea.toText(true)).Append('\n');
			if (gameOverArea != null)
				s.Append("game over area: ").Append(gameOverArea.toText(false)).Append('\n');
			if (briefing.Length > 0)
				s.Append("briefing: ").Append(oneLine(briefing)).Append('\n');
			if (success.Length > 0)
				s.Append("success: ").Append(oneLine(success)).Append('\n');
			if (failure.Length > 0)
				s.Append("failure: ").Append(oneLine(failure)).Append('\n');
			// A group's settings are written only while something is in it.
			List<int> filled = groups;
			foreach (GroupPlan g in groupPlans.Values)
				if (withRanks && g.stance != GroupStance.none && filled.Contains(g.number))
					s.Append("group ").Append(g.number.ToString(c)).Append(": ").Append(g.toText()).Append('\n');
			s.Append('\n');
			foreach (Placement p in placements)
			{
				if ((p.isAlly || p.isAlliedGround) && !withAllies)
					continue;
				String word = p.kind.ToString();
				if (word.Length > "ally".Length && word.StartsWith("ally"))
					word = "ally " + word.Substring("ally".Length); // "ally chopper"
				if (p.kind == Kind.enemycarrier)
					word = "enemy carrier";
				if (p.landed != AllyStart.air)
					s.Append(word).Append(": landed ").Append(p.landed.ToString());
				else if (p.sector != null)
					s.Append(word).Append(": sector ").Append(p.sector);
				else
					s.Append(word).Append(": course ").Append(p.course.ToString(c))
						.Append(", ").Append(p.miles.ToString(c)).Append(" miles");
				if (p.count > 1)
					s.Append(", count ").Append(p.count.ToString(c));
				if (p.spread > 0f)
					s.Append(", spread ").Append(p.spread.ToString(c));
				if (p.hasJet && !p.jet.isOriginal && (withJets || p.kind == Kind.ally))
					s.Append(", jet ").Append(p.jet.SoundName);
				if (p.seeks != AllyGoal.patrol)
					s.Append(", seeks ").Append(p.seeks.ToString());
				if (p.patrol > 0f)
					s.Append(", patrol ").Append(p.patrol.ToString(c));
				if (p.destination != null)
					s.Append(", to sector ").Append(p.destination);
				if (p.kind == Kind.enemycarrier)
					s.Append(", launches ").Append(p.launches.ToString(c)).Append(", every ").Append(p.every.ToString(c)).Append(", planes ").Append(p.planes.ToString(c));
				if (p.after > 0f)
					s.Append(", after ").Append(p.after.ToString(c));
				if (p.attacks)
					s.Append(", attacks");
				if (p.flees)
					s.Append(", flees");
				if (withRanks && p.group > 0)
					s.Append(", group ").Append(p.group.ToString(c));
				// Regular pilots aren't written, so a mission without ranks still opens in games from before them.
				if (withRanks && p.hasRank && p.rank != PilotRank.regular)
					s.Append(", ").Append(p.rank.ToString());
				if (p.guards)
					s.Append(", guards");
				if (p.realistic && withRealistic)
					s.Append(", realistic");
				if (p.mark != Mark.normal)
					s.Append(", ").Append(markName(p.mark));
				s.Append('\n');
			}
			return s.ToString();
		}

		/// <summary>A typed sector such as "C 12", "c,12" or "C12" as the file writes it ("c12"), or null if it can't be one.</summary>
		public static String normalSector(String typed)
		{
			if (typed == null)
				return null;
			StringBuilder b = new StringBuilder();
			foreach (char ch in typed.Trim().ToLowerInvariant())
				if (ch != ' ' && ch != ',' && ch != '-' && ch != '\t')
					b.Append(ch);
			return b.Length == 0 ? null : b.ToString();
		}

		/// <summary>"c12" as said aloud: "C 12".</summary>
		public static String sectorSpoken(String sector)
		{
			int split = 0;
			while (split < sector.Length && Char.IsLetter(sector[split]))
				split++;
			return sector.Substring(0, split).ToUpperInvariant() + " " + sector.Substring(split);
		}

		private static String oneLine(String s)
		{
			return (s ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
		}

		private static int readInt(String s, String what)
		{
			int v;
			if (!Int32.TryParse(s.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out v))
				throw new FormatException($"{what} must be a whole number, not \"{s.Trim()}\".");
			return v;
		}

		private static float readFloat(String s, String what)
		{
			float v;
			if (!Single.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v) || Single.IsNaN(v) || Single.IsInfinity(v))
				throw new FormatException($"{what} must be a number, not \"{s.Trim()}\".");
			return v;
		}

		private static bool readYesNo(String s, String what)
		{
			switch (s.Trim().ToLowerInvariant())
			{
				case "yes": case "true": case "on": return true;
				case "no": case "false": case "off": case "": return false;
			}
			throw new FormatException($"{what} must be yes or no.");
		}

		/// <summary>
		/// A file name for a mission, made from its name: letters, digits and dashes, ending in .tdvm.
		/// </summary>
		public static String fileNameFor(String name)
		{
			StringBuilder s = new StringBuilder();
			foreach (char ch in (name ?? "").Trim().ToLowerInvariant())
			{
				if ((ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9'))
					s.Append(ch);
				else if (s.Length > 0 && s[s.Length - 1] != '-')
					s.Append('-');
			}
			String f = s.ToString().Trim('-');
			if (f.Length == 0)
				f = "mission";
			if (f.Length > 40)
				f = f.Substring(0, 40).Trim('-');
			return f + ".tdvm";
		}

		/// <summary>The file extension of mission files.</summary>
		public const String Extension = ".tdvm";
	}

	/// <summary>A mission's goal area or game over area: one sector of the map.</summary>
	public sealed class StrikeArea
	{
		/// <summary>The sector, such as "c12".</summary>
		public String sector { get; private set; }
		/// <summary>The middle of it, in miles from the runway.</summary>
		public float x { get; private set; }
		public float y { get; private set; }

		/// <summary>Goal area, in co-op: every pilot still flying has to be there at once, instead of any one of them.</summary>
		public bool everyone;
		/// <summary>Game over area: whose entering it loses the mission.</summary>
		public bool enemies, pilots, allies;
		/// <summary>Game over area: of the enemies, supply trucks count, so fighters can chase a pilot over it (Jan 2027).</summary>
		public bool trucks;
		/// <summary>The same for heavy bombers.</summary>
		public bool bombers;

		/// <summary>The area in this sector, or null if it isn't on the map.</summary>
		public static StrikeArea at(String typed)
		{
			StrikeMissionSpec.Placement probe = new StrikeMissionSpec.Placement();
			if (!probe.setSector(typed) || !SectorMath.tryParseCenter(probe.sector, out float cx, out float cy))
				return null;
			return new StrikeArea { sector = probe.sector, x = cx, y = cy };
		}

		/// <summary>Reads what comes after "goal area:" or "game over area:" in the file.</summary>
		public static StrikeArea parse(String value, bool isGoal)
		{
			String[] parts = value.Split(',');
			String first = parts[0].Trim().ToLowerInvariant();
			StrikeArea a = first.StartsWith("sector ", StringComparison.Ordinal) ? at(first.Substring("sector ".Length)) : null;
			if (a == null)
				throw new FormatException("an area starts with a sector on the map, such as \"sector c12\".");
			for (int i = 1; i < parts.Length; i++)
			{
				String word = parts[i].Trim().ToLowerInvariant();
				if (isGoal && word == "everyone")
					a.everyone = true;
				else if (!isGoal && word == "enemies")
					a.enemies = true;
				else if (!isGoal && word == "trucks")
					a.trucks = true;
				else if (!isGoal && word == "bombers")
					a.bombers = true;
				else if (!isGoal && word == "pilots")
					a.pilots = true;
				else if (!isGoal && word == "allies")
					a.allies = true;
				else if (!(isGoal && word == "one pilot"))
					throw new FormatException(isGoal ? "a goal area needs one pilot or everyone, such as \"sector c12, everyone\"."
						: "a game over area is set off by enemies, trucks, bombers, pilots or allies, such as \"sector c12, enemies, pilots\".");
			}
			if (!isGoal && !a.enemies && !a.trucks && !a.bombers && !a.pilots && !a.allies)
				a.enemies = true;
			if (a.enemies)
				a.trucks = a.bombers = false; // they are enemies too
			return a;
		}

		/// <summary>The area as <see cref="parse"/> reads it.</summary>
		public String toText(bool isGoal)
		{
			return "sector " + sector + (isGoal ? (everyone ? ", everyone" : "")
				: (enemies ? ", enemies" : "") + (trucks ? ", trucks" : "") + (bombers ? ", bombers" : "") + (pilots ? ", pilots" : "") + (allies ? ", allies" : ""));
		}

		/// <summary>"sector C 12".</summary>
		public String spoken
		{
			get { return "sector " + StrikeMissionSpec.sectorSpoken(sector); }
		}

		/// <summary>Where it is from the runway: "sector C 12, 30 miles out on course 45".</summary>
		public String placeSpoken
		{
			get { return spoken + ", " + StrikeEditorPresets.miles((float)Math.Round(Math.Sqrt(x * x + y * y))) + " out on course " + courseFrom(0f, 0f); }
		}

		/// <summary>Who sets off a game over area: "enemies, pilots or allies", with "you" for the pilots when flying alone.</summary>
		public String setOffBy(bool alone = false)
		{
			List<String> who = new List<String>();
			if (pilots)
				who.Add(alone ? "you" : "pilots");
			if (enemies)
				who.Add("enemies");
			if (trucks)
				who.Add("enemy trucks");
			if (bombers)
				who.Add("enemy bombers");
			if (allies)
				who.Add("allies");
			return StrikeMissionSpec.joined(who).Replace(" and ", " or ");
		}

		/// <summary>Why a mission was lost through its game over area.</summary>
		public static String entered(String who)
		{
			return who + " entered the game over area";
		}

		/// <summary>An enemy of this kind, for the game over area: "an enemy tank".</summary>
		public static String anEnemy(StrikeMissionSpec.Kind kind)
		{
			return kind == StrikeMissionSpec.Kind.enemycarrier ? "an enemy carrier" : "an enemy " + StrikeMissionSpec.kindName(kind, false);
		}

		/// <summary>True if an enemy of this kind sets off this game over area.</summary>
		public bool isFor(StrikeMissionSpec.Kind kind)
		{
			return enemies || (trucks && kind == StrikeMissionSpec.Kind.truck) || (bombers && kind == StrikeMissionSpec.Kind.bomber);
		}

		/// <summary>Miles from this point to the nearest edge; 0 inside.</summary>
		public float milesFrom(float fromX, float fromY)
		{
			float dx = Math.Max(0f, Math.Abs(fromX - x) - SectorMath.SectorMiles / 2f), dy = Math.Max(0f, Math.Abs(fromY - y) - SectorMath.SectorMiles / 2f);
			return (float)Math.Sqrt(dx * dx + dy * dy);
		}

		public bool contains(float px, float py)
		{
			return milesFrom(px, py) <= 0f;
		}

		/// <summary>The course from this point to the middle, 0 to 359.</summary>
		public int courseFrom(float fromX, float fromY)
		{
			int deg = (int)Math.Round(Math.Atan2(x - fromX, y - fromY) * 180.0 / Math.PI);
			return (deg % 360 + 360) % 360;
		}

		/// <summary>"course 45, 12.5 miles" from this point.</summary>
		public String from(float fromX, float fromY)
		{
			return "course " + courseFrom(fromX, fromY) + ", " + StrikeEditorPresets.miles((float)Math.Max(0.1, Math.Round(milesFrom(fromX, fromY), 1)));
		}
	}

	/// <summary>How a group acts (Dec 2026). "none" is a group with no settings: its members act on their own lines.</summary>
	public enum GroupStance
	{
		none,
		/// <summary>Goes to its target and attacks it.</summary>
		offensive,
		/// <summary>Stays with what it protects and fights pilots who come near it.</summary>
		defensive,
		/// <summary>Stays where it is and fights only when hit or when a pilot comes very close.</summary>
		neutral
	}

	/// <summary>What a group goes after (offensive) or protects (defensive).</summary>
	public enum GroupObjective
	{
		/// <summary>Offensive: the pilots. Defensive: the group's own ground objects.</summary>
		none,
		/// <summary>Offensive only: the pilots' aircraft carrier.</summary>
		carrier,
		/// <summary>Offensive only: the pilots.</summary>
		pilots,
		/// <summary>A sector of the map.</summary>
		sector,
		/// <summary>Defensive only: another group.</summary>
		group
	}

	/// <summary>A group's settings: "group 2: defensive, protects group 1" in the file.</summary>
	public class GroupPlan
	{
		public int number;
		public GroupStance stance = GroupStance.none;
		public GroupObjective objective = GroupObjective.none;
		/// <summary>The sector, such as "c12", when the objective is a sector.</summary>
		public String sector;
		/// <summary>The other group's number, when the objective is a group.</summary>
		public int otherGroup;

		/// <summary>True for an offensive group that heads for the carrier.</summary>
		public bool attacksCarrier
		{
			get { return stance == GroupStance.offensive && objective == GroupObjective.carrier; }
		}

		/// <summary>The settings as the file writes them after "group N: ", such as "defensive, protects group 1".</summary>
		public String toText()
		{
			String word = stance == GroupStance.defensive ? "protects" : "target";
			switch (objective)
			{
				case GroupObjective.carrier: return stance + ", " + word + " carrier";
				case GroupObjective.pilots: return stance + ", " + word + " pilots";
				case GroupObjective.sector: return stance + ", " + word + " sector " + sector;
				case GroupObjective.group: return stance + ", " + word + " group " + otherGroup.ToString(CultureInfo.InvariantCulture);
			}
			return stance.ToString();
		}

		/// <summary>The settings as said aloud, such as "defensive, protecting group 1".</summary>
		public String spoken()
		{
			bool def = stance == GroupStance.defensive;
			switch (objective)
			{
				case GroupObjective.carrier: return stance + ", going for the carrier";
				case GroupObjective.pilots: return stance + ", going for the pilots";
				case GroupObjective.sector: return stance + (def ? ", protecting sector " : ", going for sector ") + StrikeMissionSpec.sectorSpoken(sector);
				case GroupObjective.group: return stance + ", protecting group " + otherGroup;
			}
			if (stance == GroupStance.offensive)
				return "offensive, going for the pilots";
			if (stance == GroupStance.defensive)
				return "defensive, protecting its own ground objects";
			return stance.ToString();
		}
	}

	/// <summary>
	/// Orders for a strike mission's choppers and fighters (2026, forum request): chase the player as computer
	/// pilots always have, patrol a square and attack only when the player comes close, or run from the player.
	/// Kept free of game state so the tests can check it.
	/// </summary>
	public static class StrikeOrders
	{
		/// <summary>What a strike mission's chopper or fighter does: chase the player (the default), patrol a square
		/// and attack only when the player comes close, or run from the player.</summary>
		public enum AircraftOrder
		{
			pursue,
			patrol,
			flee,
			/// <summary>Head for the carrier, and turn on a pilot who comes within CarrierAttackerEngageMiles (Dec 2026).</summary>
			attackCarrier
		}

		/// <summary>An aircraft attacking the carrier turns on a pilot this close to it.</summary>
		public const float CarrierAttackerEngageMiles = 5f;
		/// <summary>It goes back to the carrier once that pilot is this far away.</summary>
		public const float CarrierAttackerDisengageMiles = 8f;

		/// <summary>
		/// For an aircraft attacking the carrier: true while it should fight the pilot instead of flying for the carrier.
		/// engaged is what it decided last tick.
		/// </summary>
		public static bool carrierAttackerEngages(bool engaged, float pilotMiles)
		{
			return engaged ? pilotMiles <= CarrierAttackerDisengageMiles : pilotMiles <= CarrierAttackerEngageMiles;
		}

		/// <summary>A patrolling aircraft attacks once the player is this close.</summary>
		public const float PatrolEngageMiles = 10f;
		/// <summary>An attacking patrol goes back to its route once the player is this far away.</summary>
		public const float PatrolDisengageMiles = 15f;
		/// <summary>A fleeing aircraft runs while the player is this close.</summary>
		public const float FleeMiles = 12f;
		/// <summary>A fleeing aircraft circles a square this size near where it started while the player is away.</summary>
		public const float FleeHomeSquareMiles = 3f;
		/// <summary>How close counts as having reached a corner of a patrol square.</summary>
		public const float CornerReachedMiles = 1.5f;

		/// <summary>Where an aircraft under orders heads this tick.</summary>
		public struct OrderStep
		{
			/// <summary>True: chase the player as computer pilots always have. False: fly to (toX, toY).</summary>
			public bool pursue;
			public float toX, toY;
			/// <summary>The corner of the patrol square it is heading for (0 to 3).</summary>
			public int leg;
			/// <summary>A patrol that has spotted the player and is attacking.</summary>
			public bool engaged;
			/// <summary>Running from the player.</summary>
			public bool fleeing;
		}

		/// <summary>Corner number leg (0 to 3) of the square that starts at home and goes east then north.</summary>
		public static void patrolCorner(float homeX, float homeY, float size, int leg, out float cx, out float cy)
		{
			switch (leg & 3)
			{
				case 0: cx = homeX + size; cy = homeY; break;
				case 1: cx = homeX + size; cy = homeY + size; break;
				case 2: cx = homeX; cy = homeY + size; break;
				default: cx = homeX; cy = homeY; break;
			}
		}

		/// <summary>
		/// Decides where an aircraft under orders goes this tick. Positions in miles. leg and engaged are what it
		/// decided last tick.
		/// </summary>
		public static OrderStep orderStep(AircraftOrder order, float x, float y, float homeX, float homeY, float patrolMiles,
			int leg, bool engaged, float playerX, float playerY)
		{
			OrderStep r = new OrderStep { leg = leg & 3 };
			float playerMiles = distance(x, y, playerX, playerY);
			if (order == AircraftOrder.pursue || order == AircraftOrder.attackCarrier)
			{
				r.pursue = true; // an attacker's flight to the carrier is Aircraft.followCarrierAttack
				return r;
			}
			if (order == AircraftOrder.patrol)
			{
				r.engaged = engaged ? playerMiles <= PatrolDisengageMiles : playerMiles <= PatrolEngageMiles;
				if (r.engaged)
				{
					r.pursue = true;
					return r;
				}
			}
			else if (playerMiles <= FleeMiles)
			{
				r.fleeing = true;
				if (playerMiles < 0.01f)
				{
					r.toX = x;
					r.toY = y + 10f;
				}
				else
				{
					// Straight away from the player.
					r.toX = x + (x - playerX) / playerMiles * 10f;
					r.toY = y + (y - playerY) / playerMiles * 10f;
				}
				return r;
			}
			float size = order == AircraftOrder.patrol ? patrolMiles : FleeHomeSquareMiles;
			float cx, cy;
			patrolCorner(homeX, homeY, size, r.leg, out cx, out cy);
			if (distance(x, y, cx, cy) <= CornerReachedMiles)
			{
				r.leg = (r.leg + 1) & 3;
				patrolCorner(homeX, homeY, size, r.leg, out cx, out cy);
			}
			r.toX = cx;
			r.toY = cy;
			return r;
		}

		private static float distance(float x1, float y1, float x2, float y2)
		{
			float dx = x2 - x1, dy = y2 - y1;
			return (float)Math.Sqrt(dx * dx + dy * dy);
		}
	}
}
