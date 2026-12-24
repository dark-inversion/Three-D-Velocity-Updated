/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Android version added in 2026.
*/
using System;
using System;
using System.IO;
using Android.Content.Res;
using Java.Util.Zip;

namespace TDV
{
	/// <summary>
	/// Unpacks the game's sounds and maps from the app. The game opens them as ordinary files, and Android keeps an app's
	/// own files packed inside the APK. Done once, and again only when an update brings different files.
	/// </summary>
	internal static class GameDataInstaller
	{
		private const string archive = "gamedata.zip", stamp = "gamedata.txt";

		/// <summary>
		/// Makes sure the files are in the folder. The stamp (made by android/pack-gamedata.sh) is a checksum and the
		/// number of bytes to unpack.
		/// </summary>
		public static void Install(AssetManager assets, string folder, Action<string> say)
		{
			string wanted;
			using (StreamReader r = new StreamReader(assets.Open(stamp)))
				wanted = r.ReadToEnd().Trim();
			string marker = Path.Combine(folder, stamp);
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
			using (Stream packed = assets.Open(archive, Access.Streaming))
			using (ZipInputStream zip = new ZipInputStream(packed)) {
				ZipEntry entry;
				while ((entry = zip.NextEntry) != null) {
					string target = Path.GetFullPath(Path.Combine(folder, entry.Name));
					if (!target.StartsWith(root, StringComparison.Ordinal))
						throw new InvalidDataException("Bad file name in the game data: " + entry.Name);
					if (entry.IsDirectory) {
						Directory.CreateDirectory(target);
						continue;
					}
					Directory.CreateDirectory(Path.GetDirectoryName(target));
					using (FileStream f = File.Create(target)) {
						int n;
						while ((n = zip.Read(buffer, 0, buffer.Length)) > 0) {
							f.Write(buffer, 0, n);
							done += n;
						}
					}
					int quarter = (int)(done * 4 / Math.Max(1, total));
					if (quarter > spoken && quarter < 4) {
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
}
