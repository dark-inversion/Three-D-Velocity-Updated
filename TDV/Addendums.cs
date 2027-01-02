/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*/
using System;
using System.IO;
using System.Reflection;
using BPCSharedComponent.Platform;

namespace TDV.Addendums
{
	public class File
	{
		/// <summary>
		/// Where settings, saved games and logs go. On Windows this is the data folder next to the game, as it always was.
		/// On a Mac the game is an app bundle that may sit in the read-only Applications folder, so it is
		/// ~/Library/Application Support/Three-D Velocity/data instead.
		/// On Linux the game may run from a read-only AppImage, so it follows the XDG convention:
		/// $XDG_DATA_HOME/three-d-velocity/data, which is usually ~/.local/share/three-d-velocity/data.
		/// TDV_DATA_DIR overrides the folder on any system, for example to keep a portable copy on a USB stick.
		/// </summary>
		private static readonly String dataPath = findDataPath();

		private static String findDataPath()
		{
			String custom = Environment.GetEnvironmentVariable("TDV_DATA_DIR");
			if (!String.IsNullOrWhiteSpace(custom))
				return Path.GetFullPath(custom);
			if (OperatingSystem.IsLinux())
			{
				String dataHome = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
				if (String.IsNullOrWhiteSpace(dataHome) || !Path.IsPathRooted(dataHome))
					dataHome = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
				return Path.Combine(dataHome, "three-d-velocity", "data");
			}
			if (OperatingSystem.IsMacOS())
				return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
					"Library", "Application Support", "Three-D Velocity", "data");
			return Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) + "/data";
		}

		public static String appPath
		{
			get
			{
				return dataPath;
			}
		}
		public static String commonAppPath
		{
			get
			{
				return dataPath;
			}
		}
		/// <summary>
		/// The following property returns the version of the running executable.
		/// </summary>
		public static string FileVersion
		{
			get
			{
				return Assembly.GetExecutingAssembly().GetName().Version.ToString();
			}
		}
	} //class

	public class System
	{
		/// <summary>
		/// <summary>
		/// The following method pauses the program for the specified number of milliseconds.
		/// </summary>
		/// <param name="TimeToWait">Time in ms</param>
		public static void pause(long TimeToWait)
		{
			long M1 = Environment.TickCount;
			while (((Environment.TickCount - M1) < TimeToWait))
			{
				PlatformServices.Desktop.ProcessEvents();
			}
		}
	}
}
