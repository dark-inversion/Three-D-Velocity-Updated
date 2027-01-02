/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Changes (2026): loads plain text tracks and built-in tracks through TrackLibrary; a track may set its own laps.
*/
using System;
using System.IO;

namespace TDV
{
	public class Track : Area
	{
		private Straightaway[] m_track;

		/// <summary>
		/// Constructs a new Track with the given filename.
		/// </summary>
		/// <param name="fileName">The file name from which to construct the Track</param>
		public Track(string fileName)
		{
			if (!Options.isRacing)
			{
				name = "generic area";
				m_track = new Straightaway[] { new Straightaway(0, 0, 0, 0) };
				return;
			}
			// A racing track has been selected: an original .trk file, or a plain text track (see TrackLibrary).
			TrackFile.Segment[] segments;
			try
			{
				TrackLibrary.Entry e = TrackLibrary.load(fileName);
				name = e.name;
				laps = e.laps;
				segments = e.segments;
			}
			catch (Exception e) when (e is IOException || e is FormatException || e is UnauthorizedAccessException)
			{
				// A track that went missing or was broken by hand: race a plain 5 mile straight rather than crash.
				System.Diagnostics.Trace.WriteLine("Couldn't load track " + fileName + ": " + e.Message);
				name = "straight run";
				segments = new TrackFile.Segment[] { new TrackFile.Segment(0, 5f) };
			}
			m_track = new Straightaway[segments.Length];
			for (int i = 0; i < segments.Length; i++)
				setStraightaway(i, new Straightaway(segments[i].heading, segments[i].miles, 0, (byte)i));
		}

		/// <summary>
		/// The laps this track asks for, or 0 to use the game's usual number (Options.laps).
		/// </summary>
		public int laps { get; private set; }

		/// <summary>The laps to race on this track.</summary>
		public int lapsToRace
		{
			get { return laps > 0 ? laps : Options.laps; }
		}

		////--------
		////Property to return length of track in miles
		public float length
		{
			get
			{
				byte i = 0;
				float l = 0;
				for (i = 0; i <= m_track.Length - 1; i++)
				{
					l += getStraightaway(i).length;
				}
				return (l);
			}
		}
		private byte totalStraightaways
		{
			get { return (((byte)m_track.Length)); }
		}
		private byte maxStraightawayPosition
		{
			get { return (byte)(totalStraightaways - 1); }
		}

		////Returns true if the Straightaway supplied is the end of the track,
		////false otherwise.
		public bool isEnd(Straightaway s)
		{
			return (s.id >= maxStraightawayPosition);
		}
		public Straightaway getStraightaway(int i)
		{
			return (m_track[i]);
		}
		public void setStraightaway(int i, Straightaway s)
		{
			m_track[i] = s;
		}
	}
}
