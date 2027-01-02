/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Built-in updater for this fork's GitHub releases (2026).
*/
using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using BPCSharedComponent.Updates;

namespace TDV
{
	/// <summary>
	/// Checks the game's GitHub repository for a newer release when the game starts, and offers to install it
	/// with a spoken menu: Update now, Remind me next time, or Skip this version. Settings has "Check for updates"
	/// to look again at any time.
	///
	/// A release build knows its own version (the release tag, such as v1.2.0) and the repository it came from;
	/// the Release workflow writes both into the program (ReleaseTag and UpdateRepository in the project file).
	/// Builds made any other way say "dev" and never check, so developers and test builds aren't nagged.
	/// Set TDV_NO_UPDATE_CHECK=1 to turn the check off. The downloading and installing is in
	/// shared/BPCSharedComponent/Updates/GitHubUpdater.cs.
	/// </summary>
	internal static class Updater
	{
		/// <summary>Finds and installs updates where GitHubUpdater can't: Android's test builds (android/PhoneUpdater.cs).</summary>
		public interface ISource
		{
			/// <summary>The version this program is, as the player is told it.</summary>
			string CurrentTag { get; }
			/// <summary>The newer version, or null if there is none or it's the skipped one.</summary>
			Task<UpdateInfo> FindNewerAsync(string skippedTag);
			/// <summary>Installs the update. The system then ends the game; returning means the player should close it.
			/// Throws with a message for the player if anything fails.</summary>
			void Install(UpdateInfo release, Action<string> say);
		}

		/// <summary>Set before the game starts to use another source of updates.</summary>
		public static ISource source;
		/// <summary>Opens a web page, where starting a program can't (Android).</summary>
		public static Action<string> openWebPage;

		private const string devTag = "dev";
		private static Task<UpdateInfo> check;
		private static GitHubUpdater updater;

		/// <summary>The version this program was released as, such as v1.2.0, or "dev".</summary>
		public static string CurrentTag => source?.CurrentTag ?? metadata("ReleaseTag") ?? devTag;

		private static string metadata(string key)
		{
			foreach (AssemblyMetadataAttribute a in typeof(Updater).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>())
			{
				if (a.Key == key && !String.IsNullOrWhiteSpace(a.Value))
					return a.Value.Trim();
			}
			return null;
		}

		private static string skipFile => Path.Combine(Addendums.File.appPath, "update_skip.txt");

		private static string repository => metadata("UpdateRepository") ?? "dark-inversion/three-d-velocity-updated";

		private static string readSkipped()
		{
			try
			{
				if (File.Exists(skipFile))
					return File.ReadAllText(skipFile).Trim();
			}
			catch (Exception)
			{
			}
			return null;
		}

		/// <summary>
		/// Tells the player if the last update could not copy all of its files (Windows: a file was in use, or the
		/// disk was full), since the game may then misbehave. Call at start-up, before OfferIfAvailable.
		/// </summary>
		public static void ReportFailedUpdate()
		{
			try
			{
				if (GitHubUpdater.TakeFailedUpdateNote(GitHubUpdater.DefaultInstallTarget()))
					say("The last update did not finish: some of the game's files could not be replaced, so the game may not work properly. "
						+ "Try Check for updates in Settings. If that finds nothing or fails again, download the game again from its web page.");
			}
			catch (Exception e)
			{
				Trace.WriteLine("Could not check for a failed update: " + e.Message);
			}
		}

		/// <summary>
		/// Starts looking for a new release in the background. Call early at start-up; it never throws.
		/// </summary>
		public static void BeginCheck()
		{
			if (CurrentTag == devTag || Environment.GetEnvironmentVariable("TDV_NO_UPDATE_CHECK") == "1")
				return;
			Trace.WriteLine("Checking " + repository + " for a release newer than " + CurrentTag + ".");
			check = find(readSkipped());
		}

		private static Task<UpdateInfo> find(string skippedTag)
		{
			if (source != null)
				return source.FindNewerAsync(skippedTag);
			updater = new GitHubUpdater(repository, CurrentTag);
			return updater.FindNewerAsync(skippedTag);
		}

		/// <summary>
		/// If BeginCheck found a newer release, asks the player what to do and installs it if they agree
		/// (the game then closes and the new version starts). Waits up to waitMs for the check. A check that
		/// is still going is kept, and OfferIfAvailable(0) at the main menu offers it once it is done:
		/// a slow connection or a slow first web request on Windows used to mean no offer until the next start.
		/// </summary>
		/// <returns>True if there was an update and the player was asked about it.</returns>
		public static bool OfferIfAvailable(int waitMs = 5000)
		{
			Task<UpdateInfo> pending = check;
			if (pending == null)
				return false;
			UpdateInfo release = null;
			try
			{
				if (!pending.Wait(waitMs))
				{
					if (waitMs > 0)
						Trace.WriteLine("Update check is taking a while; it will be offered later, when it is done.");
					return false;
				}
				release = pending.Result;
			}
			catch (Exception e)
			{
				// Offline, GitHub unreachable, no releases yet: just play.
				Trace.WriteLine("Update check failed: " + e.GetBaseException().Message);
			}
			check = null;
			if (release == null)
			{
				Trace.WriteLine("No newer release than " + CurrentTag + ".");
				return false;
			}
			offer(release);
			return true;
		}

		/// <summary>
		/// The "Check for updates" item in Settings: looks now, even for a skipped version, and says what it found.
		/// </summary>
		public static void CheckNow()
		{
			if (CurrentTag == devTag)
			{
				SapiSpeech.speak("This copy of the game was built by hand, not downloaded from a release, so it can't update itself.", SapiSpeech.SpeakFlag.noInterrupt);
				return;
			}
			check = null;
			SapiSpeech.speak("Checking for updates. You have " + CurrentTag + ".", SapiSpeech.SpeakFlag.noInterrupt);
			Task<UpdateInfo> task = find(null);
			UpdateInfo release;
			try
			{
				if (!task.Wait(35000))
				{
					SapiSpeech.speak("GitHub didn't answer. Check your internet connection and try again.", SapiSpeech.SpeakFlag.noInterrupt);
					return;
				}
				release = task.Result;
			}
			catch (Exception e)
			{
				Trace.WriteLine("Update check failed: " + e);
				SapiSpeech.speak("Couldn't check for updates: " + e.GetBaseException().Message, SapiSpeech.SpeakFlag.noInterrupt);
				return;
			}
			if (release == null)
			{
				SapiSpeech.speak("You have the latest version, " + CurrentTag + ".", SapiSpeech.SpeakFlag.noInterrupt);
				return;
			}
			offer(release);
		}

		private static void offer(UpdateInfo release)
		{
			string intro = "Three-D Velocity " + release.Tag + " is available. You have " + CurrentTag + ".";
			string[] choices = release.AssetUrl != null
				? new string[] { "Update now", "Remind me next time", "Skip this version" }
				: new string[] { "Open the download page", "Remind me next time", "Skip this version" };
			int choice = Common.GenerateMenu(intro, choices);
			if (choice == 2)
			{
				try
				{
					Directory.CreateDirectory(Addendums.File.appPath);
					File.WriteAllText(skipFile, release.Tag);
				}
				catch (Exception e)
				{
					Trace.WriteLine("Could not save the skipped version: " + e.Message);
				}
				return;
			}
			if (choice != 0)
				return;
			if (release.AssetUrl == null)
			{
				openPage(release.PageUrl);
				return;
			}
			try
			{
				if (source != null)
					source.Install(release, say);
				else
					updater.Install(release, say, Environment.ProcessId, GitHubUpdater.DefaultInstallTarget());
			}
			catch (Exception e)
			{
				Trace.WriteLine("Update failed: " + e);
				int next = Common.GenerateMenu("The update could not be installed: " + e.Message
					+ ". You can download it yourself from the release page.", new string[] { "Open the download page", "Continue playing" });
				if (next == 0)
					openPage(release.PageUrl);
				return;
			}
			// The installer waits for the game to close, replaces it and starts the new version.
			Environment.Exit(0);
		}

		private static void say(string text)
		{
			// Progress (percentages) is spoken without waiting; everything else is waited for.
			SapiSpeech.speak(text, text.EndsWith(" percent") ? SapiSpeech.SpeakFlag.none : SapiSpeech.SpeakFlag.noInterrupt);
		}

		private static void openPage(string url)
		{
			try
			{
				if (openWebPage != null)
					openWebPage(url);
				else if (OperatingSystem.IsWindows())
					Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();
				else
					GitHubUpdater.StartDetached(OperatingSystem.IsMacOS() ? "/usr/bin/open" : "xdg-open", new string[] { url }, Path.GetTempPath());
				SapiSpeech.speak("The download page is opening in your web browser.", SapiSpeech.SpeakFlag.noInterrupt);
			}
			catch (Exception e)
			{
				Trace.WriteLine("Could not open " + url + ": " + e.Message);
				SapiSpeech.speak("Could not open the web browser. The download page is " + url, SapiSpeech.SpeakFlag.noInterrupt);
			}
		}
	}
}
