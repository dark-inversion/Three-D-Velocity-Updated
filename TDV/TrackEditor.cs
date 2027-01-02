/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Added in 2026: the race track menu and the spoken race track editor.
*/
using System;
using System.Collections.Generic;
using System.IO;

namespace TDV
{
	/// <summary>
	/// The track menu for Racing mode, and the race track editor on the main menu: build a track from straights and
	/// turns, hear it read back, test fly it, and save it with the player's own tracks (see TrackLibrary).
	/// A test flight is an ordinary offline race; when it ends, the main menu opens the editor again on the same track.
	/// </summary>
	public static class TrackEditor
	{
		private static int lastTrackChoice;

		// Test flight state, put back when the main menu returns.
		private static bool testFlightActive;
		private static String testFlightTrack;
		private static Options.Modes savedMode;
		private static bool savedIsMission, savedAutoPlay, savedOnline;

		/// <summary>True while a test flight races alone, without computer jets.</summary>
		public static bool testFlightAlone { get; private set; }

		private static void say(String text)
		{
			SapiSpeech.speak(text, SapiSpeech.SpeakFlag.interruptable);
		}

		private static int menu(String intro, String[] items, int start)
		{
			return GameFlow.spokenMenu(intro, items, Math.Max(0, Math.Min(start, items.Length - 1)));
		}

		private static bool yes(String question)
		{
			return menu(question, new[] { "No", "Yes" }, 0) == 1;
		}

		// ---------- choosing a track for Racing mode ----------

		/// <summary>
		/// Lets the player pick the track for an offline race. Returns false if they backed out.
		/// </summary>
		public static bool chooseRaceTrack()
		{
			List<String> problems = new List<String>();
			List<TrackLibrary.Entry> tracks = TrackLibrary.all(problems);
			if (tracks.Count == 0)
			{
				say("No race tracks were found.");
				return false;
			}
			List<String> items = new List<String> { "Random track" };
			foreach (TrackLibrary.Entry e in tracks)
			{
				String item = e.summary();
				if (e.source != TrackLibrary.Source.builtIn)
					item += ", " + e.sourceName();
				if (e.file != null && e.file.about.Length > 0)
					item += ". " + e.file.about;
				items.Add(item);
			}
			String intro = "Choose a race track.";
			if (problems.Count > 0)
				intro += " " + problemText(problems);
			int choice = menu(intro, items.ToArray(), lastTrackChoice);
			if (choice == -1)
				return false;
			lastTrackChoice = choice;
			TrackLibrary.Entry chosen = choice == 0 ? tracks[Common.getRandom(tracks.Count - 1)] : tracks[choice - 1];
			Options.currentTrack = chosen.reference;
			if (choice == 0)
				say(chosen.name + ".");
			return true;
		}

		private static String problemText(List<String> problems)
		{
			return (problems.Count == 1 ? "One track file couldn't be read and was left out: " : problems.Count + " track files couldn't be read and were left out: ")
				+ String.Join(". ", problems) + ".";
		}

		// ---------- test flights ----------

		private static void beginTestFlight(String reference, bool alone)
		{
			savedMode = Options.mode;
			savedIsMission = Mission.isMission;
			savedAutoPlay = Options.autoPlay;
			savedOnline = Options.isPlayingOnline;
			Options.mode = Options.Modes.racing;
			Mission.isMission = false;
			Options.autoPlay = false;
			Options.isPlayingOnline = false;
			Options.practiceRange = false;
			Options.currentTrack = reference;
			testFlightAlone = alone;
			testFlightTrack = reference;
			testFlightActive = true;
		}

		/// <summary>
		/// Called when the main menu comes back. After a test flight, puts the player's own mode back and opens the
		/// editor on the track again. Returns true if the player started another test flight from there.
		/// </summary>
		public static bool afterGame()
		{
			if (!testFlightActive)
				return false;
			testFlightActive = false;
			testFlightAlone = false;
			Options.mode = savedMode;
			Mission.isMission = savedIsMission;
			Options.autoPlay = savedAutoPlay;
			Options.isPlayingOnline = savedOnline;
			String reference = testFlightTrack;
			testFlightTrack = null;
			TrackFile t;
			try
			{
				t = TrackLibrary.load(reference).file;
			}
			catch (Exception e) when (e is IOException || e is FormatException || e is UnauthorizedAccessException)
			{
				say("The track couldn't be opened again: " + e.Message);
				return false;
			}
			if (t == null)
				return false;
			say("Back in the track editor, on " + t.name + ".");
			return editTrack(t, reference, false);
		}

		// ---------- the editor ----------

		/// <summary>
		/// The race track editor. Returns true if the player chose a test flight, so the main menu should start the game.
		/// </summary>
		public static bool editorMenu()
		{
			int index = 0;
			String intro = "Race track editor. Make a track from straights and turns, hear it read back, and test fly it. Your tracks show up in the track list for Racing mode.";
			while (true)
			{
				List<String> problems = new List<String>();
				List<TrackLibrary.Entry> mine = TrackLibrary.from(TrackLibrary.Source.user, problems);
				List<String> items = new List<String> { "Make a new track", "Copy a track to change it", PhoneEditing.on ? "Open a track from a file" : "Where your tracks are saved" };
				foreach (TrackLibrary.Entry e in mine)
					items.Add(e.summary());
				if (mine.Count == 0)
					intro = (intro ?? "") + " You have no tracks of your own yet.";
				if (problems.Count > 0)
					intro = (intro ?? "") + " " + problemText(problems);
				index = menu(intro, items.ToArray(), index);
				intro = null;
				switch (index)
				{
					case -1:
						return false;
					case 0:
						{
							TrackFile t = new TrackFile(newName("My Track"));
							say("New track, " + t.name + ". Start with a straight of at least " + TrackFile.milesText(TrackFile.MinFirstStraight) + ", for the take off.");
							if (editTrack(t, null, true))
								return true;
							break;
						}
					case 1:
						if (copyTrack())
							return true;
						break;
					case 2:
						if (PhoneEditing.on)
						{
							openTrack();
							break;
						}
						say("Your tracks are saved in " + TrackLibrary.userFolder + ". Each one is a plain text file ending in " + TrackFile.Extension
							+ ", so you can also write or share tracks with a text editor. Put one line per piece: straight, then miles; left or right, then degrees. "
							+ "Start the file with a name line, such as name My Track. Laps, difficulty and about lines are optional.");
						break;
					default:
						TrackLibrary.Entry chosen = mine[index - 3];
						if (editTrack(chosen.file.clone(), chosen.reference, false))
							return true;
						break;
				}
			}
		}

		/// <summary>Adds a track from a file the player chooses, for example one that someone sent them.</summary>
		private static void openTrack()
		{
			try
			{
				String text = PhoneEditing.open();
				if (text == null)
					return;
				TrackFile t = TrackFile.parse(text);
				t.name = TrackFile.fileNameFor(t.name) ?? newName("My Track");
				if (TrackLibrary.wouldReplace(t, null))
				{
					PhoneEditing.SameName same = PhoneEditing.askSameName("track", t.name);
					if (same == PhoneEditing.SameName.cancel)
						return;
					if (same == PhoneEditing.SameName.keepBoth)
						t.name = newName(t.name);
				}
				TrackLibrary.saveUser(t, null);
				say("Added " + t.summary() + ". It's in the list of your tracks.");
			}
			catch (FormatException)
			{
				say("That file isn't a race track, or something in it is wrong. Track files end in " + TrackFile.Extension + ".");
			}
			catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
			{
				say("The file couldn't be opened: " + e.Message);
			}
		}

		private static void share(TrackFile t)
		{
			String p = t.problem();
			if (p != null)
			{
				say("This track can't be shared yet. " + p);
				return;
			}
			try
			{
				PhoneEditing.share((TrackFile.fileNameFor(t.name) ?? "Track") + TrackFile.Extension, t.toText());
			}
			catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
			{
				say("The track couldn't be shared: " + e.Message);
			}
		}

		/// <summary>A name not used by another of the player's tracks, such as "My Track 2".</summary>
		private static String newName(String baseName)
		{
			String name = baseName;
			for (int n = 2; TrackLibrary.wouldReplace(new TrackFile(name), null) && n < 1000; n++)
				name = baseName + " " + n;
			return name;
		}

		private static bool copyTrack()
		{
			List<TrackLibrary.Entry> all = TrackLibrary.all();
			if (all.Count == 0)
			{
				say("No tracks were found.");
				return false;
			}
			List<String> items = new List<String>();
			foreach (TrackLibrary.Entry e in all)
				items.Add(e.summary() + ", " + e.sourceName());
			int choice = menu("Choose a track to copy. The copy is yours to change; the original stays as it is.", items.ToArray(), 0);
			if (choice == -1)
				return false;
			TrackLibrary.Entry from = all[choice];
			TrackFile t = from.file != null ? from.file.clone() : TrackFile.fromSegments(from.name, from.segments);
			if (from.file == null)
				t.difficulty = "";
			t.name = newName(TrackFile.fileNameFor(from.name + " copy") ?? "My Track");
			say("Copied as " + t.name + ". It isn't saved until you choose Save.");
			return editTrack(t, null, true);
		}

		/// <summary>
		/// Edits one track. <paramref name="reference"/> is where it was saved, or null if it hasn't been.
		/// Returns true if a test flight was started.
		/// </summary>
		private static bool editTrack(TrackFile t, String reference, bool dirty)
		{
			int index = 0;
			while (true)
			{
				int count = t.pieces.Count;
				List<String> items = new List<String> {
					"Add a straight",
					"Add a left turn",
					"Add a right turn",
					"Type several pieces, such as straight 2, left 45, straight 3",
					"Read the whole track",
					count == 0 ? "Pieces: none yet" : "Pieces: " + count + ". Choose one to change, delete, move, or insert before it",
					count == 0 ? "Remove the last piece: there are none" : "Remove the last piece: " + TrackFile.describe(t.pieces[count - 1]),
					"Name: " + t.name,
					"Laps: " + (t.laps > 0 ? t.laps.ToString() : "the usual " + Options.laps),
					"Difficulty: " + (t.difficulty.Length > 0 ? t.difficulty : "not set"),
					"About: " + (t.about.Length > 0 ? t.about : "not set"),
					"Test fly alone",
					"Race it against computer jets",
					dirty ? "Save" : "Save: no changes since the last save",
					"Delete this track"
				};
				if (PhoneEditing.on)
					items.Add("Share this track");
				index = menu(t.name + ", track editor.", items.ToArray(), index);
				switch (index)
				{
					case -1:
						if (!dirty)
							return false;
						int c = menu("Save your changes to " + t.name + "?", new[] { "Save", "Don't save", "Keep editing" }, 0);
						if (c == 0)
						{
							if (save(t, ref reference))
								return false;
						}
						else if (c == 1)
							return false;
						index = 0;
						break;
					case 0:
					case 1:
					case 2:
						{
							TrackFile.PieceKind kind = (TrackFile.PieceKind)index;
							TrackFile.Piece? p = askPiece(kind, kind == TrackFile.PieceKind.straight ? 2 : 90);
							if (p != null)
							{
								t.pieces.Add(p.Value);
								dirty = true;
								say("Added " + TrackFile.describe(p.Value).ToLowerInvariant() + ", as piece " + t.pieces.Count + "." + headingNote(t, t.pieces.Count - 1));
							}
							break;
						}
					case 3:
						{
							String typed = Common.mainGUI.receiveInput("", false, "Pieces, separated by commas");
							if (Common.mainGUI.inputCanceled || String.IsNullOrWhiteSpace(typed))
								break;
							int before = t.pieces.Count;
							String error = t.addTyped(typed);
							if (error != null)
								say("Nothing was added. " + error);
							else
							{
								dirty = true;
								int added = t.pieces.Count - before;
								say("Added " + added + (added == 1 ? " piece." : " pieces.") + headingNote(t, t.pieces.Count - 1));
							}
							break;
						}
					case 4:
						say(t.readBack() + (t.problem() == null ? "" : " " + t.problem()));
						break;
					case 5:
						if (count == 0)
							say("There are no pieces yet.");
						else if (piecesMenu(t))
							dirty = true;
						break;
					case 6:
						if (count == 0)
							say("There are no pieces to remove.");
						else
						{
							TrackFile.Piece removed = t.pieces[count - 1];
							t.pieces.RemoveAt(count - 1);
							dirty = true;
							say("Removed " + TrackFile.describe(removed).ToLowerInvariant() + ". " + (t.pieces.Count == 0 ? "The track is empty." : t.pieces.Count + " pieces left."));
						}
						break;
					case 7:
						{
							String typed = Common.mainGUI.receiveInput(t.name, false, "Track name");
							if (Common.mainGUI.inputCanceled || String.IsNullOrWhiteSpace(typed))
								break;
							String clean = TrackFile.fileNameFor(typed);
							if (clean == null)
							{
								say("That name can't be used. Use letters, numbers and spaces.");
								break;
							}
							t.name = clean;
							dirty = true;
							say("Name: " + clean + ".");
							break;
						}
					case 8:
						{
							String[] lapItems = new String[TrackFile.MaxLaps + 1];
							lapItems[0] = "The usual number, " + Options.laps;
							for (int i = 1; i <= TrackFile.MaxLaps; i++)
								lapItems[i] = i + (i == 1 ? " lap" : " laps");
							int l = menu("How many laps?", lapItems, t.laps);
							if (l >= 0 && l != t.laps)
							{
								t.laps = l;
								dirty = true;
							}
							break;
						}
					case 9:
						{
							String[] d = { "Not set", "Easy", "Medium", "Hard", "Expert" };
							int now = Array.IndexOf(TrackFile.Difficulties, t.difficulty) + 1;
							int pick = menu("How hard is this track?", d, now);
							if (pick >= 0 && pick != now)
							{
								t.difficulty = pick == 0 ? "" : TrackFile.Difficulties[pick - 1];
								dirty = true;
							}
							break;
						}
					case 10:
						{
							String typed = Common.mainGUI.receiveInput(t.about, false, "About this track");
							if (Common.mainGUI.inputCanceled)
								break;
							t.about = typed.Replace('\n', ' ').Replace('\r', ' ').Trim();
							dirty = true;
							break;
						}
					case 11:
					case 12:
						{
							String p = t.problem();
							if (p != null)
							{
								say("This track can't be flown yet. " + p);
								break;
							}
							if (dirty || reference == null)
							{
								if (!save(t, ref reference))
									break;
								dirty = false;
							}
							beginTestFlight(reference, index == 11);
							say("Starting a test flight on " + t.name + (index == 11 ? ", alone." : ", against computer jets.")
								+ (PhoneEditing.on ? " Use the back gesture in flight to come back to the editor." : " Press ESCAPE in flight to come back to the editor."));
							return true;
						}
					case 13:
						if (save(t, ref reference))
							dirty = false;
						break;
					case 14:
						if (reference == null)
						{
							if (yes("This track was never saved. Throw it away?"))
								return false;
						}
						else if (yes("Delete " + t.name + "? This can't be undone."))
						{
							try
							{
								TrackLibrary.deleteUser(reference);
								say("Deleted " + t.name + ".");
								return false;
							}
							catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
							{
								say("It couldn't be deleted: " + e.Message);
							}
						}
						break;
					case 15:
						share(t);
						break;
				}
			}
		}

		/// <summary>The heading after piece <paramref name="i"/>, if it is a turn.</summary>
		private static String headingNote(TrackFile t, int i)
		{
			if (i < 0 || t.pieces[i].kind == TrackFile.PieceKind.straight)
				return "";
			int heading = 0;
			for (int k = 0; k <= i; k++)
			{
				TrackFile.Piece p = t.pieces[k];
				if (p.kind != TrackFile.PieceKind.straight)
					heading = TrackFile.wrap(heading + (p.kind == TrackFile.PieceKind.right ? (int)p.amount : -(int)p.amount));
			}
			return " Now facing " + TrackFile.compass(heading) + ".";
		}

		/// <summary>Asks for miles or degrees. Null if the player backed out or typed something that can't be used.</summary>
		private static TrackFile.Piece? askPiece(TrackFile.PieceKind kind, float suggested)
		{
			String label = kind == TrackFile.PieceKind.straight
				? "Miles, " + TrackFile.formatNumber(TrackFile.MinStraight) + " to " + TrackFile.formatNumber(TrackFile.MaxStraight)
				: "Degrees to turn " + kind + ", " + TrackFile.MinTurn + " to " + TrackFile.MaxTurn;
			if (PhoneEditing.on)
			{
				float? picked;
				if (!PhoneEditing.pickAmount(kind == TrackFile.PieceKind.straight, suggested, out picked))
					return null;
				if (picked != null)
					return new TrackFile.Piece(kind, picked.Value);
			}
			String typed = Common.mainGUI.receiveInput(TrackFile.formatNumber(suggested), false, label);
			if (Common.mainGUI.inputCanceled || String.IsNullOrWhiteSpace(typed))
				return null;
			TrackFile.Piece p;
			String error = TrackFile.readPiece(kind + " " + typed.Trim(), out p);
			if (error != null)
			{
				say(error);
				return null;
			}
			return p;
		}

		/// <summary>Lists the pieces; changing one returns true.</summary>
		private static bool piecesMenu(TrackFile t)
		{
			bool changed = false;
			int index = 0;
			while (t.pieces.Count > 0)
			{
				String[] items = new String[t.pieces.Count];
				for (int i = 0; i < items.Length; i++)
					items[i] = (i + 1) + ": " + TrackFile.describe(t.pieces[i]) + headingNote(t, i);
				index = menu("Pieces of " + t.name + ".", items, index);
				if (index == -1)
					return changed;
				if (pieceMenu(t, index))
					changed = true;
				index = Math.Min(index, t.pieces.Count - 1);
			}
			return changed;
		}

		private static bool pieceMenu(TrackFile t, int i)
		{
			TrackFile.Piece p = t.pieces[i];
			bool turn = p.kind != TrackFile.PieceKind.straight;
			List<String> items = new List<String> {
				turn ? "Change the degrees" : "Change the miles",
				"Delete it",
				"Insert a straight before it",
				"Insert a left turn before it",
				"Insert a right turn before it",
				"Move it earlier",
				"Move it later"
			};
			if (turn)
				items.Add(p.kind == TrackFile.PieceKind.left ? "Make it a right turn" : "Make it a left turn");
			int c = menu("Piece " + (i + 1) + ", " + TrackFile.describe(p) + ".", items.ToArray(), 0);
			switch (c)
			{
				case 0:
					{
						TrackFile.Piece? n = askPiece(p.kind, p.amount);
						if (n == null)
							return false;
						t.pieces[i] = n.Value;
						say("Now " + TrackFile.describe(n.Value).ToLowerInvariant() + "." + headingNote(t, i));
						return true;
					}
				case 1:
					t.pieces.RemoveAt(i);
					say("Deleted.");
					return true;
				case 2:
				case 3:
				case 4:
					{
						TrackFile.PieceKind kind = (TrackFile.PieceKind)(c - 2);
						TrackFile.Piece? n = askPiece(kind, kind == TrackFile.PieceKind.straight ? 2 : 90);
						if (n == null)
							return false;
						t.pieces.Insert(i, n.Value);
						say("Inserted " + TrackFile.describe(n.Value).ToLowerInvariant() + " as piece " + (i + 1) + ".");
						return true;
					}
				case 5:
					if (i == 0)
					{
						say("It is already the first piece.");
						return false;
					}
					t.pieces.RemoveAt(i);
					t.pieces.Insert(i - 1, p);
					say("Now piece " + i + ".");
					return true;
				case 6:
					if (i == t.pieces.Count - 1)
					{
						say("It is already the last piece.");
						return false;
					}
					t.pieces.RemoveAt(i);
					t.pieces.Insert(i + 1, p);
					say("Now piece " + (i + 2) + ".");
					return true;
				case 7:
					t.pieces[i] = new TrackFile.Piece(p.kind == TrackFile.PieceKind.left ? TrackFile.PieceKind.right : TrackFile.PieceKind.left, p.amount);
					say("Now " + TrackFile.describe(t.pieces[i]).ToLowerInvariant() + "." + headingNote(t, i));
					return true;
			}
			return false;
		}

		private static bool save(TrackFile t, ref String reference)
		{
			String p = t.problem();
			if (p != null)
			{
				say("It can't be saved yet. " + p);
				return false;
			}
			if (TrackLibrary.wouldReplace(t, reference) && !yes("You already have a track called " + t.name + ". Replace it?"))
				return false;
			try
			{
				reference = TrackLibrary.saveUser(t, reference);
				say("Saved " + t.name + ".");
				return true;
			}
			catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is FormatException)
			{
				say("It couldn't be saved: " + e.Message);
				return false;
			}
		}
	}
}
