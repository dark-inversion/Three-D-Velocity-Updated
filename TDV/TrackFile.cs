/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Added in 2026: plain text race tracks, used by the track menu and the track editor.
*/
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace TDV
{
	/// <summary>
	/// A race track as a list of pieces: straights (in miles) and left or right turns (in degrees).
	/// This is what the track editor changes and what plain text .track files hold. It knows nothing about the game,
	/// so the tests can check it on their own.
	///
	/// The text format, one piece or setting per line, upper or lower case:
	/// <code>
	/// # Lines starting with # are notes.
	/// name Training Circuit
	/// laps 3
	/// difficulty easy
	/// about A square to learn the turns on.
	/// straight 3
	/// right 90
	/// straight 3
	/// left 45
	/// </code>
	/// "turn left 45", "left 45 degrees", "l 45", "straight 2 miles" and "s 2" all work too. Name is the only setting
	/// a track must have. Laps, difficulty and about are optional.
	///
	/// The game itself races on segments (see <see cref="Straightaway"/>): fly a segment's miles, then turn until the
	/// jet faces its heading. <see cref="toSegments"/> turns pieces into segments. The old binary .trk files are read
	/// with <see cref="readBinary"/>.
	/// </summary>
	public class TrackFile
	{
		public enum PieceKind { straight, left, right }

		public struct Piece
		{
			public PieceKind kind;
			/// <summary>Miles for a straight, degrees for a turn.</summary>
			public float amount;

			public Piece(PieceKind kind, float amount)
			{
				this.kind = kind;
				this.amount = amount;
			}

			public override String ToString()
			{
				return kind == PieceKind.straight ? "straight " + formatNumber(amount) : kind + " " + formatNumber(amount);
			}
		}

		/// <summary>One segment as the game races it: fly this many miles, then turn to face this heading.</summary>
		public struct Segment
		{
			public short heading;
			public float miles;

			public Segment(short heading, float miles)
			{
				this.heading = heading;
				this.miles = miles;
			}
		}

		public const float MinStraight = 0.5f, MaxStraight = 50f, MinFirstStraight = 1f;
		public const int MinTurn = 10, MaxTurn = 170;
		public const int MaxLaps = 10;
		public const int MaxNameLength = 40;
		/// <summary>The game keeps segment numbers in a byte.</summary>
		public const int MaxSegments = 250;
		public const String Extension = ".track";

		public String name = "";
		/// <summary>0 means the game's usual number of laps (3).</summary>
		public int laps;
		/// <summary>Easy, medium, hard or expert; empty if not given.</summary>
		public String difficulty = "";
		public String about = "";
		public List<Piece> pieces = new List<Piece>();

		public static readonly String[] Difficulties = { "easy", "medium", "hard", "expert" };

		public TrackFile() { }

		public TrackFile(String name)
		{
			this.name = name;
		}

		public TrackFile clone()
		{
			TrackFile t = (TrackFile)MemberwiseClone();
			t.pieces = new List<Piece>(pieces);
			return t;
		}

		// ---------- reading and writing text ----------

		/// <summary>
		/// Reads a track from text. Throws <see cref="FormatException"/> naming the line if something can't be read
		/// or the track breaks a rule (see <see cref="problem"/>).
		/// </summary>
		public static TrackFile parse(String text)
		{
			TrackFile t = new TrackFile();
			String[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
			for (int i = 0; i < lines.Length; i++)
			{
				String line = lines[i].Trim();
				if (line.Length == 0 || line.StartsWith("#") || line.StartsWith("//"))
					continue;
				String error = t.readLine(line);
				if (error != null)
					throw new FormatException("Line " + (i + 1) + ": " + error);
			}
			if (String.IsNullOrWhiteSpace(t.name))
				throw new FormatException("The track has no name line, such as: name My Track");
			String p = t.problem();
			if (p != null)
				throw new FormatException(p);
			return t;
		}

		/// <summary>
		/// Adds the pieces typed in one go, such as "straight 2, left 45, straight 3". Returns null if all of them
		/// could be read, or what is wrong; nothing is added then.
		/// </summary>
		public String addTyped(String typed)
		{
			List<Piece> found = new List<Piece>();
			foreach (String part in typed.Split(new[] { ',', ';', '\n' }, StringSplitOptions.RemoveEmptyEntries))
			{
				String s = part.Trim();
				if (s.Length == 0)
					continue;
				Piece piece;
				String error = readPiece(s, out piece);
				if (error != null)
					return "\"" + s + "\": " + error;
				found.Add(piece);
			}
			if (found.Count == 0)
				return "Nothing was typed.";
			pieces.AddRange(found);
			return null;
		}

		private String readLine(String line)
		{
			String word = firstWord(line, out String rest);
			switch (word)
			{
				case "name":
					rest = rest.Trim();
					if (rest.Length == 0)
						return "The name is empty.";
					name = rest.Length > MaxNameLength ? rest.Substring(0, MaxNameLength).Trim() : rest;
					return null;
				case "laps":
				case "lap":
					if (!int.TryParse(rest.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int l) || l < 1 || l > MaxLaps)
						return "Laps must be a whole number from 1 to " + MaxLaps + ".";
					laps = l;
					return null;
				case "difficulty":
					String d = rest.Trim().ToLowerInvariant();
					if (Array.IndexOf(Difficulties, d) < 0)
						return "Difficulty must be easy, medium, hard or expert.";
					difficulty = d;
					return null;
				case "about":
				case "description":
					about = rest.Trim();
					return null;
			}
			Piece piece;
			String error = readPiece(line, out piece);
			if (error != null)
				return error;
			pieces.Add(piece);
			return null;
		}

		/// <summary>Reads one piece such as "straight 2", "turn left 45" or "r 90 degrees".</summary>
		public static String readPiece(String text, out Piece piece)
		{
			piece = default;
			String word = firstWord(text, out String rest);
			if (word == "turn")
			{
				word = firstWord(rest, out rest);
				if (word != "left" && word != "right" && word != "l" && word != "r")
					return "Say turn left or turn right.";
			}
			PieceKind kind;
			switch (word)
			{
				case "straight":
				case "s":
				case "fly":
					kind = PieceKind.straight;
					break;
				case "left":
				case "l":
					kind = PieceKind.left;
					break;
				case "right":
				case "r":
					kind = PieceKind.right;
					break;
				default:
					return "Each piece starts with straight, left or right.";
			}
			String number = firstWord(rest, out String unit);
			unit = unit.Trim();
			if (!tryParseNumber(number, out float amount))
				return kind == PieceKind.straight ? "Give the miles, such as straight 2." : "Give the degrees, such as " + kind + " 45.";
			if (kind == PieceKind.straight)
			{
				if (unit.Length > 0 && unit != "mile" && unit != "miles" && unit != "mi")
					return "Straights are measured in miles.";
				if (amount < MinStraight || amount > MaxStraight)
					return "A straight is " + formatNumber(MinStraight) + " to " + formatNumber(MaxStraight) + " miles.";
				amount = (float)Math.Round(amount, 2);
			}
			else
			{
				if (unit.Length > 0 && unit != "degree" && unit != "degrees" && unit != "deg")
					return "Turns are measured in degrees.";
				if (amount != Math.Floor(amount))
					return "Turns are whole degrees.";
				if (amount < MinTurn || amount > MaxTurn)
					return "A turn is " + MinTurn + " to " + MaxTurn + " degrees. For a hairpin, use two turns one after the other.";
			}
			piece = new Piece(kind, amount);
			return null;
		}

		/// <summary>The track as text, ready to save as a .track file.</summary>
		public String toText()
		{
			StringBuilder s = new StringBuilder();
			s.Append("# 3D Velocity race track. One piece per line: straight <miles>, left <degrees> or right <degrees>.\n");
			s.Append("name ").Append(name).Append('\n');
			if (laps > 0)
				s.Append("laps ").Append(laps).Append('\n');
			if (difficulty.Length > 0)
				s.Append("difficulty ").Append(difficulty).Append('\n');
			if (about.Length > 0)
				s.Append("about ").Append(about.Replace('\n', ' ')).Append('\n');
			foreach (Piece p in pieces)
				s.Append(p.ToString()).Append('\n');
			return s.ToString();
		}

		// ---------- rules ----------

		/// <summary>Why the game can't race this track, or null if it can.</summary>
		public String problem()
		{
			if (pieces.Count == 0)
				return "The track has no pieces yet. Start with a straight.";
			if (pieces[0].kind != PieceKind.straight)
				return "A track must start with a straight, so there is room to take off.";
			if (pieces[0].amount < MinFirstStraight)
				return "The first straight must be at least " + formatNumber(MinFirstStraight) + " mile, for the take off.";
			if (toSegments().Length > MaxSegments)
				return "The track has too many turns. The most is " + MaxSegments + ".";
			return null;
		}

		// ---------- for the game ----------

		/// <summary>
		/// Segments for the game: straights add up until the next turn, and each turn ends a segment with the heading
		/// the jet must turn to. A straight at the very end becomes a last segment with no turn.
		/// The jet starts each lap facing north (heading 0).
		/// </summary>
		public Segment[] toSegments()
		{
			List<Segment> list = new List<Segment>();
			int heading = 0;
			float miles = 0;
			bool open = false;
			foreach (Piece p in pieces)
			{
				if (p.kind == PieceKind.straight)
				{
					miles += p.amount;
					open = true;
					continue;
				}
				heading = wrap(heading + (p.kind == PieceKind.right ? (int)p.amount : -(int)p.amount));
				list.Add(new Segment((short)heading, miles));
				miles = 0;
				open = false;
			}
			if (open)
				list.Add(new Segment((short)heading, miles));
			return list.ToArray();
		}

		/// <summary>The heading the jet faces at the end of the track (0 is north, 90 east).</summary>
		public int finalHeading()
		{
			int heading = 0;
			foreach (Piece p in pieces)
				if (p.kind != PieceKind.straight)
					heading = wrap(heading + (p.kind == PieceKind.right ? (int)p.amount : -(int)p.amount));
			return heading;
		}

		public float totalMiles()
		{
			float m = 0;
			foreach (Piece p in pieces)
				if (p.kind == PieceKind.straight)
					m += p.amount;
			return m;
		}

		public int turnCount()
		{
			int n = 0;
			foreach (Piece p in pieces)
				if (p.kind != PieceKind.straight)
					n++;
			return n;
		}

		// ---------- speech ----------

		/// <summary>A short line for the track menu, such as "Training Circuit, easy, 12 miles, 4 turns".</summary>
		public String summary()
		{
			return summary(true);
		}

		/// <param name="withLaps">False to leave out the track's own laps, for a race that sets its own.</param>
		public String summary(bool withLaps)
		{
			StringBuilder s = new StringBuilder(name);
			if (difficulty.Length > 0)
				s.Append(", ").Append(difficulty);
			s.Append(", ").Append(milesText(totalMiles()));
			int turns = turnCount();
			s.Append(", ").Append(turns).Append(turns == 1 ? " turn" : " turns");
			if (laps > 0 && withLaps)
				s.Append(", ").Append(laps).Append(laps == 1 ? " lap" : " laps");
			return s.ToString();
		}

		/// <summary>The piece as spoken, such as "Straight, 2 miles" or "Left turn, 45 degrees".</summary>
		public static String describe(Piece p)
		{
			if (p.kind == PieceKind.straight)
				return "Straight, " + milesText(p.amount);
			return (p.kind == PieceKind.left ? "Left" : "Right") + " turn, " + formatNumber(p.amount) + " degrees";
		}

		/// <summary>The whole track read back, piece by piece, with the heading after each turn.</summary>
		public String readBack()
		{
			if (pieces.Count == 0)
				return name + " has no pieces yet.";
			StringBuilder s = new StringBuilder();
			s.Append(summary()).Append(". ");
			int heading = 0;
			for (int i = 0; i < pieces.Count; i++)
			{
				Piece p = pieces[i];
				s.Append(i + 1).Append(": ").Append(describe(p));
				if (p.kind != PieceKind.straight)
				{
					heading = wrap(heading + (p.kind == PieceKind.right ? (int)p.amount : -(int)p.amount));
					s.Append(", to face ").Append(compass(heading));
				}
				s.Append(". ");
			}
			s.Append(endNote());
			return s.ToString();
		}

		/// <summary>What happens at the end of a lap.</summary>
		public String endNote()
		{
			int h = finalHeading();
			if (h == 0)
				return "The track ends facing north, ready for the next lap.";
			return "The track ends facing " + compass(h) + ". Each new lap starts back at the start line facing north.";
		}

		/// <summary>A heading in words, such as "north east, heading 45".</summary>
		public static String compass(int heading)
		{
			String[] names = { "north", "north east", "east", "south east", "south", "south west", "west", "north west" };
			heading = wrap(heading);
			if (heading % 45 == 0)
				return names[heading / 45] + ", heading " + heading;
			return "heading " + heading;
		}

		public static String milesText(float miles)
		{
			return formatNumber(miles) + (miles == 1f ? " mile" : " miles");
		}

		// ---------- old binary tracks ----------

		/// <summary>
		/// Reads an original .trk file: its name, then for each segment a 16-bit heading, a double length in miles and
		/// a terrain byte the game never used.
		/// </summary>
		public static Segment[] readBinary(Stream stream, out String name)
		{
			using (BinaryReader s = new BinaryReader(stream, Encoding.UTF8, true))
			{
				name = s.ReadString();
				int count = s.ReadByte();
				Segment[] segments = new Segment[count];
				for (int i = 0; i < count; i++)
				{
					short heading = s.ReadInt16();
					float miles = (float)s.ReadDouble();
					s.ReadByte();
					segments[i] = new Segment(heading, miles);
				}
				return segments;
			}
		}

		/// <summary>
		/// Turns an original track's segments into pieces, so it can be read back or copied into the editor.
		/// A turn bigger than <see cref="MaxTurn"/> becomes two turns.
		/// </summary>
		public static TrackFile fromSegments(String name, Segment[] segments)
		{
			TrackFile t = new TrackFile(name);
			int heading = 0;
			foreach (Segment g in segments)
			{
				if (g.miles > 0)
					t.pieces.Add(new Piece(PieceKind.straight, g.miles));
				int change = wrap(g.heading - heading);
				if (change > 180)
					change -= 360;
				while (change != 0)
				{
					int step = Math.Max(-MaxTurn, Math.Min(MaxTurn, change));
					if (Math.Abs(step) < MinTurn && Math.Abs(change) >= MinTurn)
						step = Math.Sign(change) * MinTurn;
					t.pieces.Add(new Piece(step > 0 ? PieceKind.right : PieceKind.left, Math.Abs(step)));
					change -= step;
				}
				heading = wrap(g.heading);
			}
			return t;
		}

		// ---------- helpers ----------

		public static int wrap(int degrees)
		{
			degrees %= 360;
			return degrees < 0 ? degrees + 360 : degrees;
		}

		public static String formatNumber(float n)
		{
			return n.ToString("0.##", CultureInfo.InvariantCulture);
		}

		/// <summary>Reads a number typed with a dot or a comma for the decimal point.</summary>
		public static bool tryParseNumber(String text, out float value)
		{
			text = (text ?? "").Trim().Replace(',', '.');
			return float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
				&& !float.IsNaN(value) && !float.IsInfinity(value);
		}

		/// <summary>
		/// Makes a track name safe as a file name: letters, digits, spaces, hyphens and underscores. Null if nothing is left.
		/// </summary>
		public static String fileNameFor(String name)
		{
			StringBuilder s = new StringBuilder();
			foreach (char c in name ?? "")
				if (char.IsLetterOrDigit(c) || c == ' ' || c == '-' || c == '_')
					s.Append(c);
			String result = s.ToString().Trim();
			if (result.Length > MaxNameLength)
				result = result.Substring(0, MaxNameLength).Trim();
			return result.Length == 0 ? null : result;
		}

		private static String firstWord(String text, out String rest)
		{
			text = text.Trim();
			int i = 0;
			while (i < text.Length && !char.IsWhiteSpace(text[i]) && text[i] != ':')
				i++;
			String word = text.Substring(0, i).ToLowerInvariant();
			rest = i < text.Length ? text.Substring(i + 1).TrimStart() : "";
			return word;
		}
	}
}
