/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Android version added in 2026.
*/
using System;
using System.IO;
using System.IO.Compression;

namespace TDV
{
	/// <summary>
	/// Unpacks the game's sounds and maps from the app. The game opens them as ordinary files, and Android keeps an app's
	/// own files packed inside the APK. Done once, and again only when an update brings different files.
	/// </summary>
	internal static class GameDataInstaller
	{
		/// <summary>
		/// Makes sure the files are in the folder.
		/// </summary>
		/// <param name="wanted">The stamp made by android/pack-gamedata.sh: a checksum and the number of bytes to unpack.</param>
		/// <param name="openArchive">Opens gamedata.zip.</param>
		public static void Install(string wanted, Func<Stream> openArchive, string folder, Action<string> say)
		{
			string marker = Path.Combine(folder, "gamedata.txt");
			if (File.Exists(marker) && File.ReadAllText(marker).Trim() == wanted)
				return;
			say("Setting up the game's sounds. This happens only once, and can take a minute.");
			long total = long.Parse(wanted.Split(' ')[1]), done = 0;
			int spoken = 0;
			if (Directory.Exists(folder))
				Directory.Delete(folder, true);
			Directory.CreateDirectory(folder);
			string root = Path.GetFullPath(folder) + "/";
			byte[] buffer = new byte[256 * 1024];
			using (ZipArchive zip = new ZipArchive(openArchive(), ZipArchiveMode.Read))
			{
				foreach (ZipArchiveEntry entry in zip.Entries)
				{
					string target = Path.GetFullPath(Path.Combine(folder, entry.FullName));
					if (!target.StartsWith(root, StringComparison.Ordinal))
						throw new InvalidDataException("Bad file name in the game data: " + entry.FullName);
					Directory.CreateDirectory(Path.GetDirectoryName(target));
					using (Stream packed = entry.Open())
					using (FileStream f = File.Create(target))
					{
						int n;
						while ((n = packed.Read(buffer, 0, buffer.Length)) > 0)
						{
							f.Write(buffer, 0, n);
							done += n;
						}
					}
					int quarter = (int)(done * 4 / Math.Max(1, total));
					if (quarter > spoken && quarter < 4)
					{
						spoken = quarter;
						say(quarter * 25 + " percent");
					}
				}
			}
			if (done != total)
				throw new InvalidDataException("The game data is incomplete: " + done + " of " + total + " bytes.");
			File.WriteAllText(marker, wanted);
		}
	}

	/// <summary>
	/// A part of a file as a stream of its own: the archive sits uncompressed inside the APK. (Reading it through
	/// Android's asset stream works too, but far too slowly.)
	/// </summary>
	internal sealed class FilePart : Stream
	{
		private readonly FileStream file;
		private readonly long start, length;

		public FilePart(string path, long start, long length)
		{
			file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024);
			this.start = start;
			this.length = length;
			file.Position = start;
		}

		public override bool CanRead => true;
		public override bool CanSeek => true;
		public override bool CanWrite => false;
		public override long Length => length;

		public override long Position
		{
			get { return file.Position - start; }
			set { file.Position = start + value; }
		}

		public override int Read(byte[] buffer, int offset, int count)
		{
			return file.Read(buffer, offset, (int)Math.Max(0, Math.Min(count, length - Position)));
		}

		public override long Seek(long offset, SeekOrigin origin)
		{
			return Position = offset + (origin == SeekOrigin.Begin ? 0 : origin == SeekOrigin.Current ? Position : length);
		}

		public override void Flush() { }
		public override void SetLength(long value) { throw new NotSupportedException(); }
		public override void Write(byte[] buffer, int offset, int count) { throw new NotSupportedException(); }

		protected override void Dispose(bool disposing)
		{
			if (disposing)
				file.Dispose();
			base.Dispose(disposing);
		}
	}
}
