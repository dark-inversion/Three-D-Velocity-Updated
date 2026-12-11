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
	/// with a spoken menu: Update now, Remind me next time, or Skip this version.
	///
	/// A release build knows its own version (the release tag, such as v1.2.0) and the repository it came from;
	/// the Release workflow writes both into the program (ReleaseTag and UpdateRepository in the project file).
	/// Builds made any other way say "dev" and never check, so developers and test builds aren't nagged.
	/// Set TDV_NO_UPDATE_CHECK=1 to turn the check off. The downloading and installing is in
	/// shared/BPCSharedComponent/Updates/GitHubUpdater.cs.
	/// </summary>
	internal static class Updater
	{
		private const string devTag = "dev";
		private static Task<UpdateInfo> check;
		private static GitHubUpdater updater;

		/// <summary>The version this program was released as, such as v1.2.0, or "dev".</summary>
		public static string CurrentTag => metadata("ReleaseTag") ?? devTag;

		private static string metadata(string key)
		{
			foreach (AssemblyMetadataAttribute a in typeof(Updater).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()) {
				if (a.Key == key && !String.IsNullOrWhiteSpace(a.Value))
					return a.Value.Trim();
			}
			return null;
		}

		private static string skipFile => Path.Combine(Addendums.File.appPath, "update_skip.txt");

		/// <summary>
		/// Starts looking for a new release in the background. Call early at start-up; it never throws.
		/// </summary>
		public static void BeginCheck()
		{
			if (CurrentTag == devTag || Environment.GetEnvironmentVariable("TDV_NO_UPDATE_CHECK") == "1")
				return;
			string repository = metadata("UpdateRepository") ?? "dark-inversion/three-d-velocity-updated";
			updater = new GitHubUpdater(repository, CurrentTag);
			string skipped = null;
			try {
				if (File.Exists(skipFile))
					skipped = File.ReadAllText(skipFile).Trim();
			} catch (Exception) {
			}
			Trace.WriteLine("Checking " + repository + " for a release newer than " + CurrentTag + ".");
			check = updater.FindNewerAsync(skipped);
		}

		/// <summary>
		/// If BeginCheck found a newer release, asks the player what to do and installs it if they agree
		/// (the game then closes and the new version starts). Waits a few seconds at most for the check.
		/// </summary>
		public static void OfferIfAvailable()
		{
			if (check == null)
				return;
			UpdateInfo release = null;
			try {
				if (check.Wait(5000))
					release = check.Result;
				else
					Trace.WriteLine("Update check is taking too long; skipped this time.");
			} catch (Exception e) {
				// Offline, GitHub unreachable, no releases yet: just play.
				Trace.WriteLine("Update check failed: " + e.GetBaseException().Message);
			}
			check = null;
			if (release == null)
				return;

			string intro = "Three-D Velocity " + release.Tag + " is available. You have " + CurrentTag + ".";
			string[] choices = release.AssetUrl != null
				? new string[] { "Update now", "Remind me next time", "Skip this version" }
				: new string[] { "Open the download page", "Remind me next time", "Skip this version" };
			int choice = Common.GenerateMenu(intro, choices);
			if (choice == 2) {
				try {
					Directory.CreateDirectory(Addendums.File.appPath);
					File.WriteAllText(skipFile, release.Tag);
				} catch (Exception e) {
					Trace.WriteLine("Could not save the skipped version: " + e.Message);
				}
				return;
			}
			if (choice != 0)
				return;
			if (release.AssetUrl == null) {
				openPage(release.PageUrl);
				return;
			}
			try {
				updater.Install(release, say, Environment.ProcessId, GitHubUpdater.DefaultInstallTarget());
			} catch (Exception e) {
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
			try {
				if (OperatingSystem.IsWindows())
					Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();
				else
					GitHubUpdater.StartDetached(OperatingSystem.IsMacOS() ? "/usr/bin/open" : "xdg-open", new string[] { url }, Path.GetTempPath());
				SapiSpeech.speak("The download page is opening in your web browser.", SapiSpeech.SpeakFlag.noInterrupt);
			} catch (Exception e) {
				Trace.WriteLine("Could not open " + url + ": " + e.Message);
				SapiSpeech.speak("Could not open the web browser. The download page is " + url, SapiSpeech.SpeakFlag.noInterrupt);
			}
		}
	}
}
