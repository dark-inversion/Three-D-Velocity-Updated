/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Built-in updater for this fork's GitHub releases (2026).
*/
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Formats.Tar;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;

namespace BPCSharedComponent.Updates
{
	/// <summary>A newer release found on GitHub.</summary>
	public sealed class UpdateInfo
	{
		public string Tag;
		public string PageUrl;
		/// <summary>The release file for this system, or null if the release has none (then only the page can be offered).</summary>
		public string AssetName;
		public string AssetUrl;
		public long AssetSize;
		public string SumsUrl;
		/// <summary>The file's checksum, where it's already known (Android); otherwise it's in the file at SumsUrl.</summary>
		public string Sha256;
	}

	/// <summary>
	/// Finds, downloads, checks and installs the game's GitHub releases. It has no user interface: the game
	/// asks the player and reports progress through the say callback (TDV/Updater.cs).
	///
	/// Installing downloads the file for this system from the release, checks it against the release's
	/// SHA256SUMS.txt, and starts a small script that waits for the game to close, replaces it, and starts
	/// the new version. Settings and saved games are not in the downloads, so they are kept.
	/// </summary>
	public sealed class GitHubUpdater
	{
		private readonly string repository;
		private readonly string currentTag;
		private readonly string apiBase;
		private readonly string webBase;

		/// <param name="repository">owner/name of the GitHub repository.</param>
		/// <param name="currentTag">The release this program is, such as v1.2.0.</param>
		/// <param name="apiBase">The GitHub API address; only changed by tests.</param>
		/// <param name="webBase">The GitHub web site, used when the API can't be reached; only changed by tests.</param>
		public GitHubUpdater(string repository, string currentTag, string apiBase = "https://api.github.com", string webBase = "https://github.com")
		{
			this.repository = repository;
			this.currentTag = currentTag;
			this.apiBase = apiBase.TrimEnd('/');
			this.webBase = webBase.TrimEnd('/');
		}

		private HttpClient newClient(TimeSpan timeout, bool followRedirects = true)
		{
			HttpClient client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = followRedirects }) { Timeout = timeout };
			client.DefaultRequestHeaders.UserAgent.ParseAdd("ThreeDVelocity-Updater/" + currentTag.TrimStart('v'));
			return client;
		}

		/// <summary>
		/// Returns the latest release if it is newer than this program and isn't the skipped one, otherwise null.
		/// </summary>
		public async Task<UpdateInfo> FindNewerAsync(string skippedTag)
		{
			try
			{
				return await findWithApiAsync(skippedTag).ConfigureAwait(false);
			}
			catch (Exception e) when (e is HttpRequestException || e is TaskCanceledException || e is JsonException || e is KeyNotFoundException)
			{
				// GitHub's API answers only 60 checks an hour from one internet address, which a shared connection
				// can use up, and it can be down on its own. The release page on the web site says the same thing.
				Trace.WriteLine("The GitHub API couldn't be used (" + e.Message + "); asking the release page instead.");
				return await findWithWebAsync(skippedTag).ConfigureAwait(false);
			}
		}

		private async Task<UpdateInfo> findWithApiAsync(string skippedTag)
		{
			using HttpClient client = newClient(TimeSpan.FromSeconds(15));
			client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
			string json = await client.GetStringAsync(apiBase + "/repos/" + repository + "/releases/latest").ConfigureAwait(false);
			using JsonDocument doc = JsonDocument.Parse(json);
			JsonElement root = doc.RootElement;
			string tag = root.GetProperty("tag_name").GetString();
			if (!IsNewer(tag, currentTag) || tag == skippedTag)
				return null;
			UpdateInfo release = new UpdateInfo { Tag = tag, PageUrl = root.GetProperty("html_url").GetString() };
			string wanted = AssetNameForThisSystem();
			foreach (JsonElement asset in root.GetProperty("assets").EnumerateArray())
			{
				string name = asset.GetProperty("name").GetString();
				string url = asset.GetProperty("browser_download_url").GetString();
				if (name == wanted)
				{
					release.AssetName = name;
					release.AssetUrl = url;
					release.AssetSize = asset.GetProperty("size").GetInt64();
				}
				else if (name == "SHA256SUMS.txt")
				{
					release.SumsUrl = url;
				}
			}
			// Only install files that can be checked.
			if (release.SumsUrl == null)
				release.AssetUrl = release.AssetName = null;
			return release;
		}

		/// <summary>
		/// Finds the latest release from the web site: its "latest release" address sends the browser on to the
		/// release's own page, whose address ends with the tag. Release files have fixed addresses from there.
		/// </summary>
		private async Task<UpdateInfo> findWithWebAsync(string skippedTag)
		{
			using HttpClient client = newClient(TimeSpan.FromSeconds(15), false);
			using HttpResponseMessage response = await client.GetAsync(webBase + "/" + repository + "/releases/latest").ConfigureAwait(false);
			Uri location = response.Headers.Location;
			if (location == null)
				throw new HttpRequestException("the release page gave no latest release (" + (int)response.StatusCode + ")");
			string path = location.IsAbsoluteUri ? location.AbsolutePath : location.OriginalString.Split('?')[0];
			string tag = Uri.UnescapeDataString(path.TrimEnd('/').Split('/').Last());
			if (!IsNewer(tag, currentTag) || tag == skippedTag)
				return null;
			string releaseBase = webBase + "/" + repository + "/releases";
			UpdateInfo release = new UpdateInfo { Tag = tag, PageUrl = releaseBase + "/tag/" + Uri.EscapeDataString(tag) };
			string wanted = AssetNameForThisSystem();
			if (wanted != null)
			{
				release.AssetName = wanted;
				release.AssetUrl = releaseBase + "/download/" + Uri.EscapeDataString(tag) + "/" + wanted;
				release.SumsUrl = releaseBase + "/download/" + Uri.EscapeDataString(tag) + "/SHA256SUMS.txt";
			}
			return release;
		}

		/// <summary>
		/// True if release tag a is a later version than b. Tags are compared number by number
		/// (v1.10.0 is newer than v1.9.2); "dev" or a tag without numbers is never newer.
		/// </summary>
		public static bool IsNewer(string a, string b)
		{
			int[] x = numbers(a), y = numbers(b);
			if (x.Length == 0)
				return false;
			if (y.Length == 0)
				return false;
			for (int i = 0; i < Math.Max(x.Length, y.Length); i++)
			{
				int p = i < x.Length ? x[i] : 0, q = i < y.Length ? y[i] : 0;
				if (p != q)
					return p > q;
			}
			return false;
		}

		private static int[] numbers(string tag)
		{
			if (String.IsNullOrEmpty(tag))
				return new int[0];
			// v1.2.3, 1.2.3 or v1.2.3-beta: the numbers before any suffix.
			string core = tag.TrimStart('v', 'V').Split('-', '+')[0];
			List<int> result = new List<int>();
			foreach (string part in core.Split('.'))
			{
				if (!int.TryParse(part, out int n))
					return new int[0];
				result.Add(n);
			}
			return result.ToArray();
		}

		/// <summary>
		/// The release file that replaces this copy of the game. Names match the Release workflow.
		/// </summary>
		public static string AssetNameForThisSystem()
		{
			bool arm = RuntimeInformation.ProcessArchitecture == Architecture.Arm64;
			if (OperatingSystem.IsWindows())
				return arm ? null : "ThreeDVelocity-win-x64.zip";
			if (OperatingSystem.IsMacOS())
				return arm ? "ThreeDVelocity-mac-apple-silicon.zip" : "ThreeDVelocity-mac-intel.zip";
			if (OperatingSystem.IsLinux())
			{
				if (AppImagePath != null)
					return arm ? null : "ThreeDVelocity-linux-x64.AppImage";
				return arm ? "ThreeDVelocity-linux-arm64.tar.gz" : "ThreeDVelocity-linux-x64.tar.gz";
			}
			return null;
		}

		/// <summary>The AppImage file the game was started from, if it was.</summary>
		public static string AppImagePath => Environment.GetEnvironmentVariable("APPIMAGE") is string p && File.Exists(p) ? p : null;

		/// <summary>The folder (or Mac app bundle, or AppImage file) that an update replaces: the running game.</summary>
		public static string DefaultInstallTarget()
		{
			if (OperatingSystem.IsLinux() && AppImagePath != null)
				return AppImagePath;
			string exeDir = Path.GetFullPath(AppContext.BaseDirectory).TrimEnd('/', '\\');
			if (OperatingSystem.IsMacOS())
			{
				// .../Three-D Velocity.app/Contents/MacOS
				string app = Path.GetFullPath(Path.Combine(exeDir, "..", ".."));
				if (!app.EndsWith(".app", StringComparison.OrdinalIgnoreCase))
					throw new InvalidOperationException("the game is not running from its app");
				return app;
			}
			return exeDir;
		}

		/// <summary>
		/// Downloads and checks the update, then starts the script that installs it once process waitForPid
		/// has ended. The caller must then exit. Throws with a message for the player if anything fails.
		/// </summary>
		/// <param name="target">What to replace: DefaultInstallTarget(), or another folder in tests.</param>
		public void Install(UpdateInfo release, Action<string> say, int waitForPid, string target)
		{
			if (release.AssetUrl == null)
				throw new InvalidOperationException("this release has no download for this system");
			string appImage = target.EndsWith(".AppImage", StringComparison.Ordinal) ? target : null;
			string parent = Path.GetDirectoryName(appImage ?? (OperatingSystem.IsMacOS() ? target : Path.Combine(target, "x")));
			if (!canWrite(parent))
				throw new InvalidOperationException("the game's folder can't be changed from here (" + parent + ")");

			// Downloads go next to an AppImage, so the finished file can be renamed into place.
			string work = appImage != null ? parent : Path.Combine(Path.GetTempPath(), "tdv-update-" + Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(work);
			string download = Path.Combine(work, release.AssetName + ".part");

			try
			{
				using (HttpClient client = newClient(TimeSpan.FromMinutes(30)))
				{
					string sums = client.GetStringAsync(release.SumsUrl).GetAwaiter().GetResult();
					string expected = expectedHash(sums, release.AssetName)
						?? throw new InvalidOperationException("the release has no checksum for " + release.AssetName);
					// The size isn't known when the release was found through the web site instead of the API.
					say("Downloading " + release.Tag + (release.AssetSize > 0 ? ", " + Math.Max(1, release.AssetSize / 1048576)
						+ " megabytes" : "") + ". Please wait.");
					downloadFile(client, release.AssetUrl, download, release.AssetSize, say);
					string actual;
					using (FileStream f = File.OpenRead(download))
						actual = Convert.ToHexString(SHA256.HashData(f));
					if (!actual.Equals(expected, StringComparison.OrdinalIgnoreCase))
					{
						File.Delete(download);
						throw new InvalidOperationException("the download was damaged (its checksum doesn't match)");
					}
				}
			}
			catch
			{
				// Leave nothing behind: a temporary folder, or a partial file next to an AppImage.
				try
				{
					if (appImage != null)
						File.Delete(download);
					else
						Directory.Delete(work, true);
				}
				catch (Exception)
				{
				}
				throw;
			}

			say("Download finished. Installing. The game will close and start again.");
			int pid = waitForPid;
			if (appImage != null)
			{
				// Replacing a running AppImage's file is fine on Linux: the running copy keeps the old one open.
				if (!OperatingSystem.IsWindows())
					File.SetUnixFileMode(download, (UnixFileMode)Convert.ToInt32("755", 8));
				File.Move(download, appImage, true);
				string script = Path.Combine(Path.GetTempPath(), "tdv-update-" + Guid.NewGuid().ToString("N") + ".sh");
				File.WriteAllText(script, appImageScript);
				StartDetached("/bin/sh", new string[] { script, pid.ToString(), appImage }, parent);
			}
			else if (OperatingSystem.IsWindows())
			{
				string unpacked = Path.Combine(work, "new");
				ZipFile.ExtractToDirectory(download, unpacked);
				string src = singleFolder(unpacked);
				string script = Path.Combine(work, "update.ps1");
				File.WriteAllText(script, windowsScript);
				StartDetached("powershell.exe", new string[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-WindowStyle", "Hidden",
					"-File", script, "-GamePid", pid.ToString(), "-Source", src, "-Target", target, "-Work", work }, work);
			}
			else
			{
				string unpacked = Path.Combine(work, "new");
				Directory.CreateDirectory(unpacked);
				string src;
				if (OperatingSystem.IsMacOS())
				{
					// ditto keeps the app's permissions and signature, as when it was zipped.
					runAndWait("/usr/bin/ditto", "-x", "-k", download, unpacked);
					src = Directory.GetDirectories(singleFolder(unpacked), "*.app").FirstOrDefault()
						?? throw new InvalidOperationException("the download has no app in it");
				}
				else
				{
					using (FileStream f = File.OpenRead(download))
					using (GZipStream gz = new GZipStream(f, CompressionMode.Decompress))
						TarFile.ExtractToDirectory(gz, unpacked, true);
					src = singleFolder(unpacked);
				}
				string script = Path.Combine(work, "update.sh");
				File.WriteAllText(script, OperatingSystem.IsMacOS() ? macScript : linuxScript);
				StartDetached("/bin/sh", new string[] { script, pid.ToString(), src, target, work }, work);
			}
		}

		private static void downloadFile(HttpClient client, string url, string path, long size, Action<string> say)
		{
			using HttpResponseMessage response = client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult();
			response.EnsureSuccessStatusCode();
			long total = response.Content.Headers.ContentLength ?? size;
			using Stream input = response.Content.ReadAsStream();
			using FileStream output = File.Create(path);
			byte[] buffer = new byte[1 << 16];
			long done = 0;
			int lastQuarter = 0;
			int read;
			while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
			{
				output.Write(buffer, 0, read);
				done += read;
				if (total > 0)
				{
					int quarter = (int)(done * 4 / total);
					if (quarter > lastQuarter && quarter < 4)
					{
						lastQuarter = quarter;
						say((quarter * 25) + " percent");
					}
				}
			}
		}

		private static string expectedHash(string sums, string name)
		{
			// sha256sum output: "<hash>  <name>" (a * before the name in binary mode).
			foreach (string line in sums.Split('\n'))
			{
				string[] parts = line.Trim().Split((char[])null, 2, StringSplitOptions.RemoveEmptyEntries);
				if (parts.Length == 2 && parts[1].TrimStart('*') == name)
					return parts[0];
			}
			return null;
		}

		/// <summary>The downloads hold one top-level folder (ThreeDVelocity-...); returns it.</summary>
		private static string singleFolder(string dir)
		{
			string[] dirs = Directory.GetDirectories(dir);
			if (dirs.Length == 1 && Directory.GetFiles(dir).Length == 0)
				return dirs[0];
			return dir;
		}

		private static bool canWrite(string dir)
		{
			try
			{
				string probe = Path.Combine(dir, ".tdv-write-test-" + Guid.NewGuid().ToString("N"));
				File.WriteAllText(probe, "");
				File.Delete(probe);
				return true;
			}
			catch (Exception)
			{
				return false;
			}
		}

		private static void runAndWait(string file, params string[] args)
		{
			ProcessStartInfo info = new ProcessStartInfo(file) { UseShellExecute = false };
			foreach (string a in args)
				info.ArgumentList.Add(a);
			using Process p = Process.Start(info);
			p.WaitForExit();
			if (p.ExitCode != 0)
				throw new InvalidOperationException(Path.GetFileName(file) + " failed with code " + p.ExitCode);
		}

		public static void StartDetached(string file, string[] args, string workingDirectory)
		{
			ProcessStartInfo info = new ProcessStartInfo(file) { UseShellExecute = false, WorkingDirectory = workingDirectory, CreateNoWindow = true };
			foreach (string a in args)
				info.ArgumentList.Add(a);
			Process.Start(info)?.Dispose();
		}

		/// <summary>The file the Windows install script leaves in the game's folder when it could not copy every file.</summary>
		public const string FailedUpdateNote = "update-failed.txt";

		/// <summary>
		/// True if the last update did not finish copying into this folder (some files are new, some old).
		/// Removes the note, so this is reported once.
		/// </summary>
		public static bool TakeFailedUpdateNote(string target)
		{
			try
			{
				string note = Path.Combine(target, FailedUpdateNote);
				if (!File.Exists(note))
					return false;
				File.Delete(note);
				return true;
			}
			catch (Exception)
			{
				return false;
			}
		}

		// Waits for the game to close, copies the new files over the old ones (the data folder isn't in the
		// download, so it is kept), starts the new game and removes the download.
		private const string windowsScript = @"param([int]$GamePid, [string]$Source, [string]$Target, [string]$Work)
Wait-Process -Id $GamePid -ErrorAction SilentlyContinue
$Note = Join-Path $Target '" + FailedUpdateNote + @"'
# robocopy merges the new files into the game folder and retries files that are still locked for a moment
# (for example by antivirus). Exit codes below 8 mean success; 8 or more mean some files were not copied.
robocopy $Source $Target /E /R:30 /W:1 /NFL /NDL /NJH /NJS /NP | Out-Null
$Code = $LASTEXITCODE
if ($Code -ge 8) {
    Start-Sleep -Seconds 5
    robocopy $Source $Target /E /R:30 /W:1 /NFL /NDL /NJH /NJS /NP | Out-Null
    $Code = $LASTEXITCODE
}
# The game is started either way, since that is the only way it can tell the player. After a failed copy it
# finds this note, says the update did not finish, and offers the update again.
if ($Code -ge 8) {
    Set-Content -Path $Note -Value $Code -ErrorAction SilentlyContinue
} else {
    Remove-Item -Path $Note -Force -ErrorAction SilentlyContinue
}
Start-Process -FilePath (Join-Path $Target 'tdv.exe') -WorkingDirectory $Target
Start-Sleep -Seconds 2
Remove-Item -Path $Work -Recurse -Force -ErrorAction SilentlyContinue
";

		private const string linuxScript = @"#!/bin/sh
pid=""$1""; src=""$2""; target=""$3""; work=""$4""
while kill -0 ""$pid"" 2>/dev/null; do sleep 0.5; done
# -p keeps the new files' permissions, so the program stays executable.
cp -Rpf ""$src""/. ""$target""/
rm -rf ""$work""
cd ""$target"" && exec ./tdv
";

		private const string appImageScript = @"#!/bin/sh
pid=""$1""; appimage=""$2""
while kill -0 ""$pid"" 2>/dev/null; do sleep 0.5; done
rm -f ""$0""
exec ""$appimage""
";

		private const string macScript = @"#!/bin/sh
pid=""$1""; src=""$2""; target=""$3""; work=""$4""
while kill -0 ""$pid"" 2>/dev/null; do sleep 0.5; done
old=""$target.old-$$""
mv ""$target"" ""$old"" && mv ""$src"" ""$target"" && rm -rf ""$old"" || { [ -d ""$old"" ] && [ ! -d ""$target"" ] && mv ""$old"" ""$target""; }
rm -rf ""$work""
open ""$target""
";
	}
}
