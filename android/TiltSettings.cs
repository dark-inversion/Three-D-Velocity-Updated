/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Android version added in 2026.
*/
using System;
using System.Collections.Generic;
using System.IO;
using TDV.Touch;

namespace TDV
{
	/// <summary>
	/// The "Touch and tilt" settings: in Settings on the main menu, and in the three-finger menu, where they can be tried out
	/// in flight.
	/// </summary>
	internal static class TiltSettings
	{
		public static readonly TiltFeel Feel = new TiltFeel();

		private static string file
		{
			get { return Path.Combine(Addendums.File.appPath, TiltFeel.FileName); }
		}

		public static void Load()
		{
			try
			{
				Feel.Load(file);
			}
			catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
			{
				Android.Util.Log.Warn("TDV", "Can't read the tilt settings: " + e.Message);
			}
		}

		public static void Next(TiltFeel.Setting s)
		{
			s.Next();
			save();
		}

		public static void Reset()
		{
			Feel.Reset();
			save();
		}

		private static void save()
		{
			try
			{
				Feel.Save(file);
			}
			catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
			{
				Android.Util.Log.Warn("TDV", "Can't save the tilt settings: " + e.Message);
			}
		}

		/// <summary>The menu in Settings. Choosing an item changes it and says it again.</summary>
		public static void Menu()
		{
			string intro = "Touch and tilt. Double tap a setting to change it. To try them out as you fly, find Touch and tilt in the three-finger menu.";
			int index = 0;
			while (true)
			{
				List<string> items = new List<string>();
				foreach (TiltFeel.Setting s in Feel.Settings)
					items.Add(s.Describe());
				items.Add(ResetName);
				index = GameFlow.spokenMenu(intro, items.ToArray(), index);
				intro = null;
				if (index == -1)
					return;
				if (index < Feel.Settings.Count)
					Next(Feel.Settings[index]);
				else
				{
					Reset();
					intro = ResetDone;
				}
			}
		}

		public const string ResetName = "Set all of these back to normal";
		public const string ResetDone = "All back to normal.";
	}
}
