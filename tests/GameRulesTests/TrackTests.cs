using System;
using System.Collections.Generic;
using System.IO;
using TDV;

/// <summary>
/// Checks plain text race tracks (TDV/TrackFile.cs), the built-in tracks in TDV/Tracks, and the track library's
/// folders (TDV/TrackLibrary.cs), using a temporary folder.
/// </summary>
static class TrackTests
{
	public static void run(Action<String, bool, bool> check, String tracksSourceFolder)
	{
		// Reading a hand-written track, in the forgiving forms people may type.
		TrackFile t = TrackFile.parse("# a note\nName: Test Loop\nlaps 2\ndifficulty Medium\nabout Just a test.\n\nstraight 3 miles\nturn right 90\nr 90 degrees\ns 1.5\nleft 45\nfly 2\n");
		check("Name read", true, t.name == "Test Loop");
		check("Laps read", true, t.laps == 2);
		check("Difficulty read in lower case", true, t.difficulty == "medium");
		check("About read", true, t.about == "Just a test.");
		check("Six pieces read", true, t.pieces.Count == 6);
		check("Total miles", true, t.totalMiles() == 6.5f);
		check("Three turns", true, t.turnCount() == 3);

		// Segments: miles flown before each turn, and the heading to turn to.
		TrackFile.Segment[] g = t.toSegments();
		check("Four segments (two turns in a row make a zero-mile segment, the last straight its own)", true, g.Length == 4);
		check("First segment: 3 miles then face east", true, g[0].miles == 3f && g[0].heading == 90);
		check("Second segment: straight into the next turn, face south", true, g[1].miles == 0f && g[1].heading == 180);
		check("Third segment: 1.5 miles then left to south east", true, g[2].miles == 1.5f && g[2].heading == 135);
		check("Last straight keeps the heading", true, g[3].miles == 2f && g[3].heading == 135);
		check("Final heading", true, t.finalHeading() == 135);

		// Left turns past north wrap round.
		TrackFile w = TrackFile.parse("name W\nstraight 2\nleft 90\n");
		check("Left from north faces west (270)", true, w.toSegments()[0].heading == 270);

		// Saving and reading back gives the same track.
		TrackFile back = TrackFile.parse(t.toText());
		check("Text round trip keeps everything", true, back.toText() == t.toText() && back.pieces.Count == 6 && back.laps == 2);

		// Rules and errors that say which line.
		check("No name is refused", true, throws(() => TrackFile.parse("straight 2\n")));
		check("Starting with a turn is refused", true, throws(() => TrackFile.parse("name X\nleft 45\nstraight 2\n")));
		check("A short first straight is refused", true, throws(() => TrackFile.parse("name X\nstraight 0.5\n")));
		check("A 180 degree turn is refused", true, throws(() => TrackFile.parse("name X\nstraight 2\nleft 180\n")));
		check("A 5 degree turn is refused", true, throws(() => TrackFile.parse("name X\nstraight 2\nright 5\n")));
		check("Half degrees are refused", true, throws(() => TrackFile.parse("name X\nstraight 2\nright 45.5\n")));
		check("A 60 mile straight is refused", true, throws(() => TrackFile.parse("name X\nstraight 60\n")));
		check("Eleven laps are refused", true, throws(() => TrackFile.parse("name X\nlaps 11\nstraight 2\n")));
		check("An unknown word is refused", true, throws(() => TrackFile.parse("name X\nstraight 2\njump 3\n")));
		String message = "";
		try { TrackFile.parse("name X\nstraight 2\nleft 300\n"); } catch (FormatException e) { message = e.Message; }
		check("The error names the line", true, message.StartsWith("Line 3:"));

		// Typing several pieces at once in the editor.
		TrackFile typed = new TrackFile("Typed");
		check("Typed pieces are added", true, typed.addTyped("straight 2, left 45; s 1.5 ,right 90") == null && typed.pieces.Count == 4);
		check("Decimals in typed pieces", true, typed.pieces[2].amount == 1.5f);
		check("A comma decimal in a single box is read as a decimal", true, TrackFile.tryParseNumber("1,5", out float half) && half == 1.5f);
		check("A bad typed piece adds nothing", true, typed.addTyped("straight 2, sideways 4") != null && typed.pieces.Count == 4);
		check("Typing nothing adds nothing", true, typed.addTyped(" , ") != null);

		// Spoken text.
		check("Summary", true, t.summary() == "Test Loop, medium, 6.5 miles, 3 turns, 2 laps");
		check("Read back names each piece and heading", true, t.readBack().Contains("2: Right turn, 90 degrees, to face east, heading 90.")
			&& t.readBack().Contains("starts back at the start line"));
		check("A closed loop ends facing north", true, TrackFile.parse("name Sq\nstraight 1\nright 90\nstraight 1\nright 90\nstraight 1\nright 90\nstraight 1\nright 90\n").endNote().StartsWith("The track ends facing north"));
		check("Compass names", true, TrackFile.compass(315) == "north west, heading 315" && TrackFile.compass(-90) == "west, heading 270" && TrackFile.compass(100) == "heading 100");
		check("File names drop odd characters", true, TrackFile.fileNameFor("  My/Track:1?  ") == "MyTrack1" && TrackFile.fileNameFor("???") == null);

		// The original binary tracks still read the same.
		MemoryStream ms = new MemoryStream();
		using (BinaryWriter bw = new BinaryWriter(ms, System.Text.Encoding.UTF8, true))
		{
			bw.Write("long run");
			bw.Write((byte)3);
			bw.Write((short)45); bw.Write(5.0); bw.Write((byte)0);
			bw.Write((short)100); bw.Write(7.0); bw.Write((byte)0);
			bw.Write((short)180); bw.Write(10.0); bw.Write((byte)0);
		}
		ms.Position = 0;
		String binName;
		TrackFile.Segment[] old = TrackFile.readBinary(ms, out binName);
		check("Binary track name", true, binName == "long run");
		check("Binary track segments", true, old.Length == 3 && old[1].heading == 100 && old[1].miles == 7f && old[2].heading == 180);
		TrackFile copy = TrackFile.fromSegments(binName, old);
		TrackFile.Segment[] again = copy.toSegments();
		bool same = again.Length == old.Length;
		for (int i = 0; same && i < old.Length; i++)
			same = again[i].heading == old[i].heading && again[i].miles == old[i].miles;
		check("A copied classic track races the same as the original", true, same && copy.problem() == null);

		// Every built-in track is valid, closes its loop and has a difficulty.
		String[] files = Directory.GetFiles(tracksSourceFolder, "*" + TrackFile.Extension);
		Array.Sort(files, StringComparer.Ordinal);
		check("There are built-in tracks", true, files.Length >= 10);
		List<KeyValuePair<String, String>> builtIns = new List<KeyValuePair<String, String>>();
		foreach (String f in files)
		{
			String text = File.ReadAllText(f);
			builtIns.Add(new KeyValuePair<String, String>(Path.GetFileName(f), text));
			TrackFile b = null;
			try { b = TrackFile.parse(text); } catch (FormatException e) { check(Path.GetFileName(f) + ": " + e.Message, true, false); continue; }
			check(Path.GetFileName(f) + " ends facing north and has a difficulty and about line", true,
				b.finalHeading() == 0 && b.difficulty.Length > 0 && b.about.Length > 0);
		}

		// The library: built in, classic, the player's own; saving, renaming and deleting.
		String root = Path.Combine(Path.GetTempPath(), "tdv-track-tests-" + Guid.NewGuid().ToString("N"));
		try
		{
			TrackLibrary.classicFolder = Path.Combine(root, "tracks");
			TrackLibrary.userFolder = Path.Combine(root, "data", "tracks");
			TrackLibrary.serverFolder = Path.Combine(root, "data", "servertracks");
			TrackLibrary.builtInSource = () => builtIns;
			Directory.CreateDirectory(TrackLibrary.classicFolder);
			File.WriteAllBytes(Path.Combine(TrackLibrary.classicFolder, "track2.trk"), ms.ToArray());
			File.WriteAllText(Path.Combine(TrackLibrary.classicFolder, "readme.txt"), "not a track");

			List<String> problems = new List<String>();
			List<TrackLibrary.Entry> all = TrackLibrary.all(problems);
			check("Library lists built-ins then the classic track", true, all.Count == files.Length + 1
				&& all[0].source == TrackLibrary.Source.builtIn && all[all.Count - 1].name == "long run");
			check("Classic tracks are listed by path, as the campaign uses them", true,
				all[all.Count - 1].reference.EndsWith("tracks/track2.trk") && TrackLibrary.classicTracks().Length == 1);
			check("Built-ins load by reference", true, TrackLibrary.load(all[0].reference).name == all[0].name);
			check("No problems with good files", true, problems.Count == 0);

			TrackFile mine = TrackFile.parse("name My Track\nstraight 2\nright 90\nstraight 2\n");
			String r1 = TrackLibrary.saveUser(mine, null);
			check("Saved user track reference", true, r1 == "user:My Track.track");
			check("Saved track loads back", true, TrackLibrary.load(r1).file.pieces.Count == 3);
			check("Saving the same track again doesn't count as replacing another", true, !TrackLibrary.wouldReplace(mine, r1));
			TrackFile other = mine.clone();
			check("Clone has its own pieces", true, other.pieces != mine.pieces);
			check("A new track with the same name would replace it", true, TrackLibrary.wouldReplace(other, null));
			mine.name = "Renamed";
			String r2 = TrackLibrary.saveUser(mine, r1);
			check("Renaming moves the file", true, r2 == "user:Renamed.track" && !File.Exists(TrackLibrary.pathFor(r1)) && File.Exists(TrackLibrary.pathFor(r2)));
			File.WriteAllText(Path.Combine(TrackLibrary.userFolder, "Broken.track"), "name Broken\nleft 45\n");
			problems.Clear();
			List<TrackLibrary.Entry> users = TrackLibrary.from(TrackLibrary.Source.user, problems);
			check("A broken hand-written track is left out and reported", true, users.Count == 1 && problems.Count == 1 && problems[0].StartsWith("Broken.track"));
			check("References can't leave their folder", true, TrackLibrary.pathFor("user:../../etc/passwd") == Path.Combine(TrackLibrary.userFolder, "passwd"));
			TrackLibrary.deleteUser(r2);
			check("Deleting removes the file", true, !File.Exists(TrackLibrary.pathFor(r2)));
		}
		finally
		{
			try { Directory.Delete(root, true); } catch (IOException) { }
		}
	}

	private static bool throws(Action a)
	{
		try
		{
			a();
			return false;
		}
		catch (FormatException)
		{
			return true;
		}
	}
}
