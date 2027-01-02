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
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using BPCSharedComponent.Updates;

namespace TDV
{
	/// <summary>
	/// Updates the test version from the "android-test" pre-release on GitHub, which client-android.yml fills after each
	/// merge. The computer versions only look at the latest full release, so they never see it.
	/// Its latest.txt has the newest build's number, file name, size and SHA-256, one on each line.
	/// </summary>
	internal sealed class PhoneUpdater : Updater.ISource
	{
		public const string Page = "https://github.com/dark-inversion/three-d-velocity-updated/releases/tag/android-test";
		private const string downloads = "https://github.com/dark-inversion/three-d-velocity-updated/releases/download/android-test/";
		internal const string InstallAction = "io.github.darkinversion.threedvelocity.test.INSTALL";

		/// <summary>Another address to look at. Only for testing (see MainActivity).</summary>
		public static string TestAddress;

		// What Android's installer answered, from InstallReceiver.
		private static readonly AutoResetEvent answered = new AutoResetEvent(false);
		private static volatile string failure;

		private static string address
		{
			get { return TestAddress ?? downloads; }
		}

		private static long currentBuild
		{
			get
			{
				PackageInfo p = Application.Context.PackageManager.GetPackageInfo(Application.Context.PackageName, 0);
				return p.LongVersionCode;
			}
		}

		private static string name(long build)
		{
			return "test build " + build;
		}

		public string CurrentTag
		{
			get { return name(currentBuild); }
		}

		private static HttpClient newClient(TimeSpan timeout)
		{
			HttpClient c = new HttpClient(new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(15) }) { Timeout = timeout };
			c.DefaultRequestHeaders.UserAgent.ParseAdd("ThreeDVelocity-Android");
			return c;
		}

		public async Task<UpdateInfo> FindNewerAsync(string skippedTag)
		{
			using HttpClient client = newClient(TimeSpan.FromSeconds(30));
			using HttpResponseMessage answer = await client.GetAsync(address + "latest.txt").ConfigureAwait(false);
			if (answer.StatusCode == System.Net.HttpStatusCode.NotFound)
				return null; // none published yet
			answer.EnsureSuccessStatusCode();
			string[] lines = (await answer.Content.ReadAsStringAsync().ConfigureAwait(false)).Replace("\r", "").Split('\n');
			if (lines.Length < 4 || !long.TryParse(lines[0], out long build) || !long.TryParse(lines[2], out long size))
				throw new InvalidDataException("the list of test builds can't be read");
			if (build <= currentBuild || name(build) == skippedTag)
				return null;
			return new UpdateInfo
			{
				Tag = name(build),
				PageUrl = Page,
				AssetName = lines[1],
				AssetUrl = address + Uri.EscapeDataString(lines[1]),
				AssetSize = size,
				Sha256 = lines[3].Trim()
			};
		}

		public void Install(UpdateInfo build, Action<string> say)
		{
			Context context = Application.Context;
			waitUntilAllowed(context, say);
			PackageInstaller installer = context.PackageManager.PackageInstaller;
			PackageInstaller.SessionParams how = new PackageInstaller.SessionParams(PackageInstallMode.FullInstall);
			how.SetAppPackageName(context.PackageName);
			how.SetSize(build.AssetSize);
			if (sdk >= BuildVersionCodes.S)
				how.SetRequireUserAction((int)PackageInstallUserAction.NotRequired); // Android still asks the first time
			int id = installer.CreateSession(how);
			try
			{
				using (PackageInstaller.Session session = installer.OpenSession(id))
				{
					say("Downloading " + build.Tag + ", " + Math.Max(1, build.AssetSize / 1048576) + " megabytes. Please wait, and keep the game open.");
					download(build, session, say);
					say("Download finished. Android will now install it, and may ask you to confirm with an Update button; hold both volume keys for 3 seconds if you need TalkBack for that. "
						+ "The game closes when it's done. Then open it again.");
					failure = null;
					answered.Reset();
					Intent intent = new Intent(InstallAction).SetPackage(context.PackageName);
					// Android fills in the answer, so it must be allowed to change the intent.
					PendingIntentFlags flags = PendingIntentFlags.UpdateCurrent | (sdk >= BuildVersionCodes.S ? PendingIntentFlags.Mutable : 0);
					session.Commit(PendingIntent.GetBroadcast(context, id, intent, flags).IntentSender);
				}
			}
			catch
			{
				try
				{
					installer.AbandonSession(id);
				}
				catch (Exception)
				{
				}
				throw;
			}
			// Android ends the game when it replaces it, so only a failure gets past this.
			if (!answered.WaitOne(TimeSpan.FromMinutes(10)))
				throw new InvalidOperationException("Android didn't finish installing it");
			if (failure != null)
				throw new InvalidOperationException(failure);
		}

		private static BuildVersionCodes sdk
		{
			get { return Build.VERSION.SdkInt; }
		}

		/// <summary>Android lets the player decide for each app whether it may install apps; the first update asks.</summary>
		private static void waitUntilAllowed(Context context, Action<string> say)
		{
			if (context.PackageManager.CanRequestPackageInstalls())
				return;
			say("Android has to allow the game to install its updates. Its settings page for that opens now. Turn on Allow from this source, then go back to the game. "
				+ "To use TalkBack there, hold both volume keys for 3 seconds.");
			Intent settings = new Intent(Android.Provider.Settings.ActionManageUnknownAppSources, Android.Net.Uri.Parse("package:" + context.PackageName));
			MainActivity.Current?.RunOnUiThread(() => MainActivity.Current?.StartActivity(settings));
			for (int i = 0; i < 5 * 60; i++)
			{
				Thread.Sleep(1000);
				if (context.PackageManager.CanRequestPackageInstalls() && MainActivity.InFront)
					return;
			}
			throw new InvalidOperationException("Android doesn't allow the game to install updates");
		}

		/// <summary>Downloads straight into Android's installer, which only gets to use it if its checksum is right.</summary>
		private static void download(UpdateInfo build, PackageInstaller.Session session, Action<string> say)
		{
			using HttpClient client = newClient(Timeout.InfiniteTimeSpan);
			using HttpResponseMessage response = client.GetAsync(build.AssetUrl, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult();
			response.EnsureSuccessStatusCode();
			using Stream input = response.Content.ReadAsStream();
			using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
			using (Stream output = session.OpenWrite("game", 0, build.AssetSize))
			{
				byte[] buffer = new byte[1 << 17];
				long done = 0;
				int quarter = 0;
				while (true)
				{
					using CancellationTokenSource stalled = new CancellationTokenSource(TimeSpan.FromMinutes(1));
					int n = input.ReadAsync(buffer, 0, buffer.Length, stalled.Token).GetAwaiter().GetResult();
					if (n == 0)
						break;
					output.Write(buffer, 0, n);
					hash.AppendData(buffer, 0, n);
					done += n;
					int q = (int)(done * 4 / build.AssetSize);
					if (q > quarter && q < 4)
					{
						quarter = q;
						say(q * 25 + " percent");
					}
				}
				session.Fsync(output);
			}
			if (!Convert.ToHexString(hash.GetHashAndReset()).Equals(build.Sha256, StringComparison.OrdinalIgnoreCase))
				throw new InvalidOperationException("the download was damaged (its checksum doesn't match)");
		}

		internal static void Answer(string problem)
		{
			failure = problem;
			answered.Set();
		}
	}

	/// <summary>Hears from Android's installer.</summary>
	[BroadcastReceiver(Exported = false)]
	[IntentFilter(new string[] { PhoneUpdater.InstallAction })]
	internal sealed class InstallReceiver : BroadcastReceiver
	{
		public override void OnReceive(Context context, Intent intent)
		{
			int status = intent.GetIntExtra(PackageInstaller.ExtraStatus, (int)PackageInstallStatus.Failure);
			if (status == (int)PackageInstallStatus.PendingUserAction)
			{
#pragma warning disable CA1422, CS0618 // the typed version needs Android 13
				Intent ask = (Intent)intent.GetParcelableExtra(Intent.ExtraIntent);
#pragma warning restore CA1422, CS0618
				Activity front = MainActivity.Current;
				if (front != null)
					front.StartActivity(ask);
				else
					context.StartActivity(ask.AddFlags(ActivityFlags.NewTask));
			}
			else if (status == (int)PackageInstallStatus.Success)
				PhoneUpdater.Answer(null);
			else if (status == (int)PackageInstallStatus.FailureAborted)
				PhoneUpdater.Answer("it was cancelled");
			else
				PhoneUpdater.Answer(intent.GetStringExtra(PackageInstaller.ExtraStatusMessage) ?? "Android refused it");
		}
	}
}
