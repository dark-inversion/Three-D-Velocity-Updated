/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Added for the Linux port (2026).
*/
using System;
using System.IO;

namespace BPCSharedComponent
{
	/// <summary>
	/// The game was written on Windows, where "S/Menu.wav" and "s/menu.wav" are the same file. Linux file names
	/// are case-sensitive, so if a sound can't be found exactly as written, this looks for it ignoring case.
	/// </summary>
	public static class GameFiles
	{
		/// <summary>
		/// Returns the path as given if that file exists, otherwise the path of a file whose name only differs
		/// in upper and lower case, otherwise the path as given (so the caller reports it as missing).
		/// </summary>
		public static string Find(string path)
		{
			if (string.IsNullOrEmpty(path) || File.Exists(path) || OperatingSystem.IsWindows())
				return path;
			string[] parts = path.Replace('\\', '/').Split('/');
			string current = Path.IsPathRooted(path) ? "/" : ".";
			for (int i = 0; i < parts.Length; i++)
			{
				string part = parts[i];
				if (part.Length == 0 || part == ".")
					continue;
				bool last = i == parts.Length - 1;
				string exact = Path.Combine(current, part);
				if (last ? File.Exists(exact) : Directory.Exists(exact))
				{
					current = exact;
					continue;
				}
				string match = null;
				try
				{
					foreach (string entry in last ? Directory.EnumerateFiles(current) : Directory.EnumerateDirectories(current))
					{
						if (string.Equals(Path.GetFileName(entry), part, StringComparison.OrdinalIgnoreCase))
						{
							match = entry;
							break;
						}
					}
				}
				catch (IOException)
				{
				}
				catch (UnauthorizedAccessException)
				{
				}
				if (match == null)
					return path;
				current = match;
			}
			return Path.IsPathRooted(path) ? current : Path.GetRelativePath(".", current);
		}
	}
}
