/* Tests for the built-in updater. See UpdaterTests.csproj. */
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Formats.Tar;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using BPCSharedComponent.Updates;

internal static class Program
{
	private static int failures;
	private static readonly Dictionary<string, byte[]> served = new Dictionary<string, byte[]>();
	private static string baseUrl;
	private static volatile string latestTag;

	private static void check(string name, bool condition)
	{
		if (!condition)
			failures++;
		Console.WriteLine($"{(condition ? "ok  " : "FAIL")} {name}");
	}

	private static int Main()
	{
		versions();
		if (OperatingSystem.IsLinux())
		{
			startServer();
			string root = Path.Combine(Path.GetTempPath(), "tdv-updater-test-" + Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(root);
			try
			{
				tarballUpdate(root);
				badChecksum(root);
				webFallback(root);
				appImageUpdate(root);
			}
			finally
			{
				Directory.Delete(root, true);
			}
		}
		else
		{
			Console.WriteLine("(The install checks only run on Linux.)");
		}
		Console.WriteLine(failures == 0 ? "All checks passed." : failures + " check(s) failed.");
		return failures == 0 ? 0 : 1;
	}

	private static void versions()
	{
		Console.WriteLine("Version comparison:");
		check("v1.2.0 is newer than v1.1.9", GitHubUpdater.IsNewer("v1.2.0", "v1.1.9"));
		check("v1.10.0 is newer than v1.9.0", GitHubUpdater.IsNewer("v1.10.0", "v1.9.0"));
		check("v1.1 equals v1.1.0", !GitHubUpdater.IsNewer("v1.1", "v1.1.0") && !GitHubUpdater.IsNewer("v1.1.0", "v1.1"));
		check("v1.0.0 is not newer than v1.0.1", !GitHubUpdater.IsNewer("v1.0.0", "v1.0.1"));
		check("v2.0.0-beta counts as 2.0.0", GitHubUpdater.IsNewer("v2.0.0-beta", "v1.9"));
		check("a tag without numbers is never newer", !GitHubUpdater.IsNewer("nightly", "v1.0"));
		check("nothing is newer than a dev build", !GitHubUpdater.IsNewer("v9.0", "dev"));
	}

	// A pretend api.github.com and release download server.
	private static void startServer()
	{
		HttpListener listener = null;
		for (int port = 18700; port < 18800 && listener == null; port++)
		{
			try
			{
				listener = new HttpListener();
				listener.Prefixes.Add($"http://127.0.0.1:{port}/");
				listener.Start();
				baseUrl = $"http://127.0.0.1:{port}";
			}
			catch (HttpListenerException)
			{
				listener = null;
			}
		}
		new Thread(() =>
		{
			while (true)
			{
				HttpListenerContext c = listener.GetContext();
				byte[] body;
				string path = c.Request.Url.AbsolutePath;
				if (path.StartsWith("/ratelimited/"))
				{
					// What api.github.com says once an address has used up its 60 checks an hour.
					c.Response.StatusCode = 403;
					c.Response.Close();
					continue;
				}
				if (path == "/web/owner/game/releases/latest")
				{
					// github.com sends the "latest release" address on to the release's own page.
					c.Response.StatusCode = 302;
					c.Response.RedirectLocation = baseUrl + "/web/owner/game/releases/tag/" + latestTag;
					c.Response.Close();
					continue;
				}
				lock (served)
					served.TryGetValue(path, out body);
				c.Response.StatusCode = body == null ? 404 : 200;
				if (body != null)
				{
					c.Response.ContentLength64 = body.Length;
					c.Response.OutputStream.Write(body, 0, body.Length);
				}
				c.Response.Close();
			}
		})
		{ IsBackground = true }.Start();
	}

	private static void publish(string tag, string assetName, byte[] asset, bool damage = false)
	{
		string hash = Convert.ToHexString(SHA256.HashData(asset)).ToLowerInvariant();
		if (damage)
			hash = new string('0', 64);
		string json = "{\"tag_name\":\"" + tag + "\",\"html_url\":\"" + baseUrl + "/release\",\"assets\":["
			+ "{\"name\":\"" + assetName + "\",\"size\":" + asset.Length + ",\"browser_download_url\":\"" + baseUrl + "/dl/" + assetName + "\"},"
			+ "{\"name\":\"SHA256SUMS.txt\",\"size\":10,\"browser_download_url\":\"" + baseUrl + "/dl/SHA256SUMS.txt\"}]}";
		latestTag = tag;
		lock (served)
		{
			served["/web/owner/game/releases/download/" + tag + "/" + assetName] = asset;
			served["/web/owner/game/releases/download/" + tag + "/SHA256SUMS.txt"] = Encoding.UTF8.GetBytes(hash + "  " + assetName + "\n");
			served["/repos/owner/game/releases/latest"] = Encoding.UTF8.GetBytes(json);
			served["/dl/" + assetName] = asset;
			served["/dl/SHA256SUMS.txt"] = Encoding.UTF8.GetBytes(hash + "  " + assetName + "\n" + new string('1', 64) + "  other.zip\n");
		}
	}

	// A stand-in for the game: a script that writes which version started into a file.
	private static string fakeGame(string version, string marker)
	{
		return "#!/bin/sh\necho \"" + version + " started in $(pwd)\" > \"" + marker + "\"\n";
	}

	[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
	private static void makeExecutable(string path)
	{
		File.SetUnixFileMode(path, (UnixFileMode)Convert.ToInt32("755", 8));
	}

	private static byte[] tarball(string version, string marker)
	{
		using MemoryStream ms = new MemoryStream();
		using (GZipStream gz = new GZipStream(ms, CompressionLevel.Fastest, true))
		using (TarWriter tar = new TarWriter(gz))
		{
			PaxTarEntry game = new PaxTarEntry(TarEntryType.RegularFile, "ThreeDVelocity-linux-x64/tdv")
			{
				Mode = (UnixFileMode)Convert.ToInt32("755", 8),
				DataStream = new MemoryStream(Encoding.UTF8.GetBytes(fakeGame(version, marker)))
			};
			tar.WriteEntry(game);
			tar.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, "ThreeDVelocity-linux-x64/s/new.wav")
			{
				DataStream = new MemoryStream(new byte[] { 1, 2, 3 })
			});
		}
		return ms.ToArray();
	}

	/// <summary>A process that stands in for the running game, ending after a moment.</summary>
	private static Process runningGame()
	{
		return Process.Start(new ProcessStartInfo("sleep", "2") { UseShellExecute = false });
	}

	private static bool waitFor(string file, int seconds)
	{
		for (int i = 0; i < seconds * 10; i++)
		{
			if (File.Exists(file) && new FileInfo(file).Length > 0)
				return true;
			Thread.Sleep(100);
		}
		return false;
	}

	private static void tarballUpdate(string root)
	{
		Console.WriteLine("Update of a game folder (tarball):");
		Environment.SetEnvironmentVariable("APPIMAGE", null);
		string install = Path.Combine(root, "game folder");
		Directory.CreateDirectory(Path.Combine(install, "data"));
		Directory.CreateDirectory(Path.Combine(install, "s"));
		File.WriteAllText(Path.Combine(install, "tdv"), "old");
		File.WriteAllText(Path.Combine(install, "data", "settings.tdv"), "my settings");
		File.WriteAllText(Path.Combine(install, "s", "old.wav"), "old sound");
		string marker = Path.Combine(root, "started-tarball.txt");

		publish("v1.1.0", "ThreeDVelocity-linux-x64.tar.gz", tarball("v1.1.0", marker));
		GitHubUpdater updater = new GitHubUpdater("owner/game", "v1.0.0", baseUrl);
		check("an older release is not offered",
			new GitHubUpdater("owner/game", "v1.1.0", baseUrl).FindNewerAsync(null).GetAwaiter().GetResult() == null);
		check("a skipped release is not offered", updater.FindNewerAsync("v1.1.0").GetAwaiter().GetResult() == null);
		UpdateInfo info = updater.FindNewerAsync(null).GetAwaiter().GetResult();
		check("the newer release is found", info != null && info.Tag == "v1.1.0");
		check("the tarball is picked for this system", info?.AssetName == "ThreeDVelocity-linux-x64.tar.gz");
		if (info == null)
			return;

		List<string> said = new List<string>();
		using Process game = runningGame();
		updater.Install(info, said.Add, game.Id, install);
		check("progress was spoken", said.Count >= 2);
		check("the game isn't replaced while it is still running", File.ReadAllText(Path.Combine(install, "tdv")) == "old");
		check("the new version starts after the old one closes", waitFor(marker, 15));
		check("the new version started in the game folder", File.Exists(marker) && File.ReadAllText(marker).Contains(install));
		check("the program was replaced", File.ReadAllText(Path.Combine(install, "tdv")).Contains("v1.1.0"));
		check("new sounds were added", File.Exists(Path.Combine(install, "s", "new.wav")));
		check("settings were kept", File.ReadAllText(Path.Combine(install, "data", "settings.tdv")) == "my settings");
		check("the download was cleaned up", Directory.GetDirectories(Path.GetTempPath(), "tdv-update-*").Length == 0);
	}

	private static void badChecksum(string root)
	{
		Console.WriteLine("Damaged download:");
		string install = Path.Combine(root, "game folder 2");
		Directory.CreateDirectory(install);
		File.WriteAllText(Path.Combine(install, "tdv"), "old");
		publish("v1.2.0", "ThreeDVelocity-linux-x64.tar.gz", tarball("v1.2.0", Path.Combine(root, "never.txt")), damage: true);
		GitHubUpdater updater = new GitHubUpdater("owner/game", "v1.0.0", baseUrl);
		UpdateInfo info = updater.FindNewerAsync(null).GetAwaiter().GetResult();
		bool threw = false;
		try
		{
			updater.Install(info, s => { }, Environment.ProcessId, install);
		}
		catch (InvalidOperationException e)
		{
			threw = e.Message.Contains("checksum");
		}
		check("a download with the wrong checksum is refused", threw);
		check("the game was left alone", File.ReadAllText(Path.Combine(install, "tdv")) == "old");
	}

	private static void webFallback(string root)
	{
		Console.WriteLine("GitHub API unavailable (rate limit), release page used instead:");
		Environment.SetEnvironmentVariable("APPIMAGE", null);
		string install = Path.Combine(root, "game folder 3");
		Directory.CreateDirectory(install);
		File.WriteAllText(Path.Combine(install, "tdv"), "old");
		publish("v1.2.5", "ThreeDVelocity-linux-x64.tar.gz", tarball("v1.2.5", Path.Combine(root, "never.txt")), damage: true);
		GitHubUpdater updater = new GitHubUpdater("owner/game", "v1.0.0", baseUrl + "/ratelimited", baseUrl + "/web");
		UpdateInfo info = updater.FindNewerAsync(null).GetAwaiter().GetResult();
		check("the newer release is found from the release page", info != null && info.Tag == "v1.2.5");
		check("its download is the file for this system", info?.AssetUrl == baseUrl + "/web/owner/game/releases/download/v1.2.5/ThreeDVelocity-linux-x64.tar.gz");
		check("a skipped release is still not offered", updater.FindNewerAsync("v1.2.5").GetAwaiter().GetResult() == null);
		check("an older release is still not offered",
			new GitHubUpdater("owner/game", "v1.2.5", baseUrl + "/ratelimited", baseUrl + "/web").FindNewerAsync(null).GetAwaiter().GetResult() == null);
		if (info == null)
			return;
		// The release was published with a bad checksum, so getting as far as the checksum test shows
		// both the download and SHA256SUMS.txt were fetched from the release page's addresses.
		bool threw = false;
		try
		{
			updater.Install(info, s => { }, Environment.ProcessId, install);
		}
		catch (InvalidOperationException e)
		{
			threw = e.Message.Contains("checksum");
		}
		check("the download and its checksum come from the release page", threw);
	}

	private static void appImageUpdate(string root)
	{
		Console.WriteLine("Update of an AppImage:");
		string appImage = Path.Combine(root, "ThreeDVelocity-linux-x64.AppImage");
		File.WriteAllText(appImage, "old");
		makeExecutable(appImage);
		Environment.SetEnvironmentVariable("APPIMAGE", appImage);
		string marker = Path.Combine(root, "started-appimage.txt");
		publish("v1.3.0", "ThreeDVelocity-linux-x64.AppImage", Encoding.UTF8.GetBytes(fakeGame("v1.3.0", marker)));
		GitHubUpdater updater = new GitHubUpdater("owner/game", "v1.0.0", baseUrl);
		UpdateInfo info = updater.FindNewerAsync(null).GetAwaiter().GetResult();
		check("the AppImage is picked when the game runs from one", info?.AssetName == "ThreeDVelocity-linux-x64.AppImage");
		check("the install target is the AppImage file", GitHubUpdater.DefaultInstallTarget() == appImage);
		if (info == null)
			return;
		using Process game = runningGame();
		updater.Install(info, s => { }, game.Id, appImage);
		check("the new AppImage starts after the old one closes", waitFor(marker, 15));
		check("the AppImage file was replaced", File.ReadAllText(appImage).Contains("v1.3.0"));
		check("no partial download is left", Directory.GetFiles(root, "*.part").Length == 0);
		Environment.SetEnvironmentVariable("APPIMAGE", null);
	}
}
