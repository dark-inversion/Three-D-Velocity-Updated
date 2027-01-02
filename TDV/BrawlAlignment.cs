/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Changes (2026, forum request): new file. Alignment beeps for the story-mode brawls, so players can tell
* when the opponent is lined up with them. The tones are made here, so no new sound files are needed.
*/
using System;
using System.IO;

namespace TDV
{
	/// <summary>
	/// Works out when the brawl opponent is lined up with the player, and makes the two alignment tones.
	/// The brawl room is a grid: Up and Down arrows change y (Up is ahead), Left and Right change x.
	/// A punch only lands on the next square in the same row or column, so being lined up is what matters.
	/// </summary>
	public static class BrawlAlignment
	{
		public enum Line
		{
			/// <summary>Not lined up.</summary>
			none,
			/// <summary>Same column, opponent ahead: walk with the Up arrow.</summary>
			ahead,
			/// <summary>Same column, opponent behind: walk with the Down arrow.</summary>
			behind,
			/// <summary>Same row, opponent to the left.</summary>
			left,
			/// <summary>Same row, opponent to the right.</summary>
			right
		}

		/// <summary>How often the tone repeats while the opponent stays lined up.</summary>
		public const int RepeatMs = 2000;

		public const int SampleRate = 22050;

		/// <summary>
		/// Which line, if any, the opponent is on as seen from the player.
		/// </summary>
		public static Line lineFrom(int playerX, int playerY, int opponentX, int opponentY)
		{
			if (playerX == opponentX && playerY != opponentY)
				return opponentY > playerY ? Line.ahead : Line.behind;
			if (playerY == opponentY && playerX != opponentX)
				return opponentX < playerX ? Line.left : Line.right;
			return Line.none;
		}

		/// <summary>
		/// Decides whether to beep now: when the opponent comes into line (or moves to another line),
		/// and again every <see cref="RepeatMs"/> while they stay there.
		/// </summary>
		public sealed class Watcher
		{
			private Line last = Line.none;
			private double lastBeepMs = double.NegativeInfinity;

			/// <returns>The line to beep for, or <see cref="Line.none"/> for silence.</returns>
			public Line update(Line now, double nowMs)
			{
				bool changed = now != last;
				last = now;
				if (now == Line.none)
					return Line.none;
				if (changed || nowMs - lastBeepMs >= RepeatMs)
				{
					lastBeepMs = nowMs;
					return now;
				}
				return Line.none;
			}
		}

		/// <summary>
		/// Same column (ahead or behind): two quick bright blips, rising when the opponent is ahead and
		/// falling when behind. Same row (left or right): one low, longer tone, panned to the opponent's side
		/// by the caller.
		/// </summary>
		public static byte[] makeWave(Line line)
		{
			short[] samples;
			switch (line)
			{
				case Line.ahead:
					samples = concat(tone(660, 70), silence(30), tone(990, 70));
					break;
				case Line.behind:
					samples = concat(tone(990, 70), silence(30), tone(660, 70));
					break;
				case Line.left:
				case Line.right:
					samples = tone(330, 160);
					break;
				default:
					samples = new short[0];
					break;
			}
			return wav(samples);
		}

		private static short[] tone(double frequency, int ms)
		{
			int n = SampleRate * ms / 1000;
			short[] s = new short[n];
			double edge = SampleRate * 0.008; // short fade in and out, so the tone doesn't click
			for (int i = 0; i < n; i++)
			{
				double fade = Math.Min(1.0, Math.Min(i, n - 1 - i) / edge);
				s[i] = (short)(Math.Sin(2 * Math.PI * frequency * i / SampleRate) * 9000 * fade);
			}
			return s;
		}

		private static short[] silence(int ms)
		{
			return new short[SampleRate * ms / 1000];
		}

		private static short[] concat(params short[][] parts)
		{
			int n = 0;
			foreach (short[] p in parts)
				n += p.Length;
			short[] all = new short[n];
			int at = 0;
			foreach (short[] p in parts)
			{
				Array.Copy(p, 0, all, at, p.Length);
				at += p.Length;
			}
			return all;
		}

		/// <summary>A 16-bit mono PCM wave file.</summary>
		private static byte[] wav(short[] samples)
		{
			using (MemoryStream m = new MemoryStream())
			using (BinaryWriter w = new BinaryWriter(m))
			{
				int data = samples.Length * 2;
				w.Write(new[] { (byte)'R', (byte)'I', (byte)'F', (byte)'F' });
				w.Write(36 + data);
				w.Write(new[] { (byte)'W', (byte)'A', (byte)'V', (byte)'E', (byte)'f', (byte)'m', (byte)'t', (byte)' ' });
				w.Write(16);
				w.Write((short)1); // PCM
				w.Write((short)1); // mono
				w.Write(SampleRate);
				w.Write(SampleRate * 2);
				w.Write((short)2);
				w.Write((short)16);
				w.Write(new[] { (byte)'d', (byte)'a', (byte)'t', (byte)'a' });
				w.Write(data);
				foreach (short s in samples)
					w.Write(s);
				w.Flush();
				return m.ToArray();
			}
		}
	}
}
