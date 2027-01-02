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
using System.Text;
using System.Threading;
using Android.App;
using Android.Content;
using Android.Database;
using Android.OS;
using Android.Provider;

namespace TDV
{
	/// <summary>Sends tracks and missions to other apps, and opens ones that came from elsewhere (see PhoneEditing).</summary>
	internal static class PhoneFiles
	{
		private static readonly AutoResetEvent answered = new AutoResetEvent(false);
		private static Android.Net.Uri chosen;

		public static void Hook()
		{
			PhoneEditing.share = Share;
			PhoneEditing.open = Open;
		}

		/// <summary>The files on offer to other apps. Only the last one shared is kept.</summary>
		internal static string Folder
		{
			get { return Path.Combine(Application.Context.CacheDir.AbsolutePath, "shared"); }
		}

		public static void Share(string name, string text)
		{
			if (Directory.Exists(Folder))
				Directory.Delete(Folder, true);
			Directory.CreateDirectory(Folder);
			File.WriteAllText(Path.Combine(Folder, name), text, new UTF8Encoding(false));
			Android.Net.Uri uri = new Android.Net.Uri.Builder().Scheme("content").Authority(SharedFileProvider.Authority).AppendPath(name).Build();
			announce("Choose an app to send " + name + " with.");
			MainActivity a = MainActivity.Current;
			a.RunOnUiThread(() =>
			{
				Intent send = new Intent(Intent.ActionSend);
				send.SetType(SharedFileProvider.FileType);
				send.PutExtra(Intent.ExtraStream, uri);
				send.PutExtra(Intent.ExtraSubject, name);
				send.ClipData = ClipData.NewRawUri(name, uri); // which lets the chosen app read it
				send.AddFlags(ActivityFlags.GrantReadUriPermission);
				a.StartActivity(Intent.CreateChooser(send, name));
			});
			waitForReturn();
		}

		public static string Open()
		{
			announce("Choose the file.");
			answered.Reset();
			chosen = null;
			MainActivity a = MainActivity.Current;
			a.RunOnUiThread(() =>
			{
				Intent open = new Intent(Intent.ActionOpenDocument);
				open.AddCategory(Intent.CategoryOpenable);
				open.SetType("*/*"); // Android knows no type for these files
				open.PutExtra(DocumentsContract.ExtraInitialUri, DocumentsContract.BuildDocumentUri("com.android.externalstorage.documents", "primary:Download"));
				try
				{
					a.StartActivityForResult(open, MainActivity.OpenFileRequest);
				}
				catch (ActivityNotFoundException)
				{
					answered.Set();
				}
			});
			answered.WaitOne();
			waitForReturn();
			if (chosen == null)
				return null;
			try
			{
				using Stream s = Application.Context.ContentResolver.OpenInputStream(chosen);
				using MemoryStream all = new MemoryStream();
				byte[] part = new byte[8192];
				for (int n; (n = s.Read(part, 0, part.Length)) > 0;)
				{
					all.Write(part, 0, n);
					if (all.Length > PhoneEditing.MaxFileBytes)
						throw new IOException("it is too big.");
				}
				all.Position = 0;
				return new StreamReader(all, Encoding.UTF8).ReadToEnd();
			}
			catch (Exception e) when (e is not IOException)
			{ // whatever the app that keeps the file throws
				throw new IOException(e.Message);
			}
		}

		/// <summary>The player chose a file, or none (null).</summary>
		public static void Chosen(Android.Net.Uri file)
		{
			chosen = file;
			answered.Set();
		}

		/// <summary>Speaks before one of Android's own pages opens: leaving the game cuts speech off.</summary>
		private static void announce(string text)
		{
			MainActivity a = MainActivity.Current;
			a.UsesSystemPage = true;
			PhoneSpeech.Instance.SpeakThroughScreenReader(text + (a.TalkBackOn ? "" : " Android's own list opens now. To use it with TalkBack, hold both volume keys for about 3 seconds."), true);
			waitWhile(() => PhoneSpeech.Instance.Speaking, 15000);
		}

		private static void waitForReturn()
		{
			// Sharing opens its page a moment later. If none ever opens, the game must still go on.
			waitWhile(() => MainActivity.InFront, 3000);
			while (!MainActivity.InFront)
				Thread.Sleep(50);
			Thread.Sleep(300);
			MainActivity a = MainActivity.Current;
			a.UsesSystemPage = false;
			if (a.TalkBackOn)
			{
				PhoneSpeech.Instance.SpeakThroughScreenReader("To go on in the game, pause TalkBack: hold both volume keys for about 3 seconds.", true);
				waitWhile(() => PhoneSpeech.Instance.Speaking, 15000);
			}
		}

		private static void waitWhile(Func<bool> busy, int ms)
		{
			for (long end = System.Environment.TickCount64 + ms; busy() && System.Environment.TickCount64 < end;)
				Thread.Sleep(50);
		}
	}

	/// <summary>Hands the shared file to the app the player chose. No other app may read it, and none can change it.</summary>
	[ContentProvider(new[] { Authority }, Exported = false, GrantUriPermissions = true)]
	public sealed class SharedFileProvider : ContentProvider
	{
		internal const string Authority = "io.github.darkinversion.threedvelocity.test.files";
		internal const string FileType = "application/octet-stream";

		private static Java.IO.File find(Android.Net.Uri uri)
		{
			// Only the name counts, so nothing outside the folder can be asked for.
			string path = Path.Combine(PhoneFiles.Folder, Path.GetFileName(uri.LastPathSegment ?? ""));
			if (!File.Exists(path))
				throw new Java.IO.FileNotFoundException("No such file");
			return new Java.IO.File(path);
		}

		public override bool OnCreate()
		{
			return true;
		}

		public override string GetType(Android.Net.Uri uri)
		{
			return FileType;
		}

		public override ParcelFileDescriptor OpenFile(Android.Net.Uri uri, string mode)
		{
			return ParcelFileDescriptor.Open(find(uri), ParcelFileMode.ReadOnly);
		}

		public override ICursor Query(Android.Net.Uri uri, string[] projection, string selection, string[] selectionArgs, string sortOrder)
		{
			Java.IO.File f = find(uri);
			string[] columns = projection ?? new[] { IOpenableColumns.DisplayName, IOpenableColumns.Size };
			MatrixCursor c = new MatrixCursor(columns);
			c.AddRow(Array.ConvertAll(columns, name => name == IOpenableColumns.DisplayName ? new Java.Lang.String(f.Name)
				: name == IOpenableColumns.Size ? (Java.Lang.Object)Java.Lang.Long.ValueOf(f.Length()) : null));
			return c;
		}

		public override Android.Net.Uri Insert(Android.Net.Uri uri, ContentValues values)
		{
			throw new Java.Lang.UnsupportedOperationException();
		}

		public override int Delete(Android.Net.Uri uri, string selection, string[] selectionArgs)
		{
			throw new Java.Lang.UnsupportedOperationException();
		}

		public override int Update(Android.Net.Uri uri, ContentValues values, string selection, string[] selectionArgs)
		{
			throw new Java.Lang.UnsupportedOperationException();
		}
	}
}
