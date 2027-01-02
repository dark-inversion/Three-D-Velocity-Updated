/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Changes (2026): New file. The server decides who finishes an online race, and in what order.
*/
using System;
using System.Collections.Generic;
using System.Linq;
using TDV;

namespace TDVServer
{
	/// <summary>
	/// Referees an online race. Players' games say they finished, but a game can be changed to say anything, so the
	/// server follows each racer itself from the positions and headings in their flight updates, by the same rule
	/// the game uses: fly each segment's miles, then turn to its heading. The server's clock times the race, and the
	/// order in which racers finish here is the result.
	///
	/// To stop a changed game from racing faster than a jet can fly, the distance counted for a racer can never be
	/// more than <see cref="MaxRaceMph"/> times the time since the start; jumps beyond that are simply not counted.
	/// Used on one game's thread only. Has no other server state, so the tests can drive it directly.
	/// </summary>
	public sealed class RaceReferee
	{
		/// <summary>Faster than the jets can fly (Mach 2 is about 1,535 mph at height), with room to spare.</summary>
		public const float MaxRaceMph = 1800f;
		/// <summary>A segment counts as flown at this share of its miles: the server sees straight lines between updates.</summary>
		public const float DistanceTolerance = 0.95f;
		/// <summary>How close to the new heading (degrees) the jet must face for a turn to count.</summary>
		public const int HeadingTolerance = 12;
		/// <summary>How long the others get to finish after the first player crosses the line, at least.</summary>
		public static readonly TimeSpan MinFinishGrace = TimeSpan.FromSeconds(90);
		/// <summary>... and at most.</summary>
		public static readonly TimeSpan MaxFinishGrace = TimeSpan.FromMinutes(5);
		/// <summary>A race never lasts longer than this.</summary>
		public static readonly TimeSpan MaxRaceLength = TimeSpan.FromMinutes(60);

		public enum EventKind { lap, finished }

		public struct RaceEvent
		{
			public EventKind kind;
			public string id, name;
			/// <summary>For a lap: the lap now being flown. For a finish: the place (1 is first).</summary>
			public int number;
			public TimeSpan time;
		}

		public sealed class Racer
		{
			public string id, name;
			public bool human;
			public bool left;
			public int segment, lap = 1;
			public float miles;
			public bool inTurn;
			public TDV.Jet jet;
			public bool finished;
			public int place;
			public TimeSpan time;
			public double counted;
			internal bool hasPosition;
			internal float x, y;
			internal int? heading, previousHeading;
			internal bool onRunway = true;
		}

		private readonly TrackFile.Segment[] segments;
		private readonly Dictionary<string, Racer> racers = new Dictionary<string, Racer>();
		private DateTime? start;
		private DateTime? firstFinish;
		private int finishedCount;

		public int laps { get; private set; }
		public bool started { get { return start.HasValue; } }

		public RaceReferee(TrackFile.Segment[] segments, int laps)
		{
			if (segments == null || segments.Length == 0)
				throw new ArgumentException("A race needs a track.");
			this.segments = segments;
			this.laps = Math.Max(1, laps);
		}

		public IEnumerable<Racer> all { get { return racers.Values; } }

		/// <param name="jet">The jet they fly, said with their name in the results; null for bots.</param>
		public void addRacer(string id, string name, bool human, TDV.Jet jet = null)
		{
			if (!racers.ContainsKey(id))
				racers[id] = new Racer { id = id, name = name, human = human, jet = jet };
		}

		/// <summary>The racer left (or was shot down for good) without finishing.</summary>
		public void leave(string id)
		{
			Racer r;
			if (racers.TryGetValue(id, out r))
				r.left = true;
		}

		public void begin(DateTime now)
		{
			if (start.HasValue)
				return;
			start = now;
			foreach (Racer r in racers.Values)
				r.hasPosition = false; // Count from where each jet is when the race starts.
		}

		/// <summary>
		/// Follows one flight update. Fields that weren't in the update are null. Returns what happened, if anything.
		/// </summary>
		public List<RaceEvent> update(string id, float? x, float? y, int? heading, bool? onRunway, DateTime now)
		{
			List<RaceEvent> events = new List<RaceEvent>();
			Racer r;
			if (!racers.TryGetValue(id, out r) || r.left)
				return events;
			if (onRunway.HasValue)
				r.onRunway = onRunway.Value;
			if (heading.HasValue)
			{
				r.previousHeading = r.heading;
				r.heading = TrackFile.wrap(heading.Value);
			}
			float moved = 0;
			if (x.HasValue && y.HasValue && !float.IsNaN(x.Value) && !float.IsNaN(y.Value) && !float.IsInfinity(x.Value) && !float.IsInfinity(y.Value))
			{
				if (r.hasPosition && start.HasValue && !r.onRunway)
				{
					double d = Math.Sqrt(Math.Pow(x.Value - r.x, 2) + Math.Pow(y.Value - r.y, 2));
					double budget = MaxRaceMph * (now - start.Value).TotalHours - r.counted;
					moved = (float)Math.Max(0, Math.Min(d, budget));
					r.counted += moved;
				}
				r.x = x.Value;
				r.y = y.Value;
				r.hasPosition = true;
			}
			if (!start.HasValue || r.finished)
				return events;

			// Distance is only counted between turns, as in the game.
			if (!r.inTurn)
				r.miles += moved;
			for (int guard = 0; guard < segments.Length + 2; guard++)
			{
				TrackFile.Segment s = segments[r.segment];
				if (!r.inTurn)
				{
					if (r.miles >= s.miles * DistanceTolerance)
						r.inTurn = true;
					else
						break;
				}
				if (!turnCleared(r, s.heading))
					break;
				// The turn is done: on to the next segment, lap, or the finish.
				r.inTurn = false;
				r.miles = 0;
				r.previousHeading = r.heading; // A heading only clears one turn.
				r.segment++;
				if (r.segment < segments.Length)
					continue;
				r.segment = 0;
				if (r.lap >= laps)
				{
					r.finished = true;
					r.place = ++finishedCount;
					r.time = now - start.Value;
					if (r.human && !firstFinish.HasValue)
						firstFinish = now;
					events.Add(new RaceEvent { kind = EventKind.finished, id = r.id, name = r.name, number = r.place, time = r.time });
					break;
				}
				r.lap++;
				events.Add(new RaceEvent { kind = EventKind.lap, id = r.id, name = r.name, number = r.lap, time = now - start.Value });
			}
			return events;
		}

		/// <summary>True if the jet faces the heading, or turned through it since the last update.</summary>
		private static bool turnCleared(Racer r, int target)
		{
			if (!r.heading.HasValue)
				return false;
			if (difference(r.heading.Value, target) <= HeadingTolerance)
				return true;
			if (!r.previousHeading.HasValue)
				return false;
			// Turned through the target between two updates: the target lies on the short arc between them.
			int from = r.previousHeading.Value, to = r.heading.Value;
			int arc = signedDifference(from, to);
			if (Math.Abs(arc) > 90)
				return false;
			int toTarget = signedDifference(from, target);
			return Math.Sign(toTarget) == Math.Sign(arc) && Math.Abs(toTarget) <= Math.Abs(arc);
		}

		private static int difference(int a, int b)
		{
			return Math.Abs(signedDifference(a, b));
		}

		/// <summary>From a to b the short way: positive is clockwise (right), from -179 to 180.</summary>
		private static int signedDifference(int a, int b)
		{
			int d = TrackFile.wrap(b - a);
			return d > 180 ? d - 360 : d;
		}

		/// <summary>
		/// True when the race is over: every human racer has finished or left, the time the others had after the first
		/// human finish has run out, or the race has gone on far too long.
		/// </summary>
		public bool over(DateTime now)
		{
			if (!start.HasValue)
				return false;
			if (now - start.Value > MaxRaceLength)
				return true;
			if (racers.Values.Where(r => r.human).All(r => r.finished || r.left))
				return true;
			return firstFinish.HasValue && now - firstFinish.Value > finishGrace();
		}

		/// <summary>Half the winner's time, between the minimum and maximum grace.</summary>
		public TimeSpan finishGrace()
		{
			if (!firstFinish.HasValue || !start.HasValue)
				return MaxFinishGrace;
			TimeSpan half = TimeSpan.FromTicks((firstFinish.Value - start.Value).Ticks / 2);
			return half < MinFinishGrace ? MinFinishGrace : half > MaxFinishGrace ? MaxFinishGrace : half;
		}

		/// <summary>Finishers in order, then everyone else, furthest along first.</summary>
		public List<Racer> standings()
		{
			return racers.Values
				.OrderBy(r => r.finished ? 0 : 1)
				.ThenBy(r => r.finished ? r.place : 0)
				.ThenByDescending(r => r.lap)
				.ThenByDescending(r => r.segment)
				.ThenByDescending(r => r.miles)
				.ToList();
		}

		/// <summary>The results, one spoken line per racer.</summary>
		public List<string> results()
		{
			List<string> lines = new List<string>();
			foreach (Racer r in standings())
			{
				if (r.finished)
					lines.Add(placeName(r.place) + ", " + TDV.Jets.withJet(r.name, r.jet) + ", " + timeText(r.time) + ".");
				else
					lines.Add(TDV.Jets.inJet(r.name, r.jet) + " did not finish" + (r.left ? " (left the race)." : ", on lap " + r.lap + "."));
			}
			return lines;
		}

		public static string placeName(int place)
		{
			string[] names = { "First", "Second", "Third", "Fourth", "Fifth", "Sixth", "Seventh", "Eighth", "Ninth", "Tenth" };
			return place >= 1 && place <= names.Length ? names[place - 1] : place + "th";
		}

		public static string timeText(TimeSpan t)
		{
			int minutes = (int)t.TotalMinutes;
			double seconds = t.TotalSeconds - minutes * 60;
			string s = seconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " seconds";
			return minutes == 0 ? s : minutes + (minutes == 1 ? " minute " : " minutes ") + s;
		}

		/// <summary>Valor points for a place: 10, 6, 4, then 2 for finishing.</summary>
		public static int valorFor(Racer r)
		{
			if (!r.finished)
				return 0;
			return r.place == 1 ? 10 : r.place == 2 ? 6 : r.place == 3 ? 4 : 2;
		}
	}
}
