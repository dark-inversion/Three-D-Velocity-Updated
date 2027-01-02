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
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Content.Res;
using Android.Graphics;
using Android.OS;
using Android.Runtime;
using Android.Text;
using Android.Util;
using Android.Views;
using Android.Views.Accessibility;
using Android.Views.InputMethods;
using Android.Widget;
using TDV.Touch;
using Path = System.IO.Path;

namespace TDV
{
	/// <summary>
	/// The app: a full-screen touch surface. Starts the game (Common.Main) on its own thread once the sounds are unpacked,
	/// and passes on touches, tilt, the back gesture and leaving and returning to the app.
	/// </summary>
	[Activity(Label = "Three-D Velocity Test", MainLauncher = true, Exported = true, LaunchMode = LaunchMode.SingleTask,
		ScreenOrientation = ScreenOrientation.Landscape, Theme = "@android:style/Theme.DeviceDefault.NoActionBar",
		WindowSoftInputMode = SoftInput.AdjustResize,
		ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.SmallestScreenSize | ConfigChanges.ScreenLayout
			| ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden | ConfigChanges.Navigation | ConfigChanges.UiMode | ConfigChanges.Density
			| ConfigChanges.FontScale | ConfigChanges.Locale | ConfigChanges.LayoutDirection | ConfigChanges.Touchscreen)]
	public sealed class MainActivity : Activity, AccessibilityManager.ITouchExplorationStateChangeListener
	{
		private const string talkBackHelp = "TalkBack is on, and takes the touches meant for the game. To pause TalkBack, hold both volume keys for about 3 seconds. Hold them again when you want TalkBack back.";

		private static MainActivity current;
		private static bool started;
		public static volatile bool GameStarted;
		/// <summary>Whether the player is in the game now, not in another app or a system page.</summary>
		public static volatile bool InFront;
		private AccessibilityManager accessibility;
		private static bool paused; // the whole game, since the player left it
		private static Task focusChanges = Task.CompletedTask;
		private static volatile bool asking; // static: Android may replace this window while one of its own pages is open
		private AlertDialog question;

		public static MainActivity Current
		{
			get { return current; }
		}

		public static volatile SurfaceOrientation Rotation = SurfaceOrientation.Rotation90;

		protected override void OnCreate(Bundle savedInstanceState)
		{
			base.OnCreate(savedInstanceState);
			current = this;
			Window.AddFlags(WindowManagerFlags.KeepScreenOn);
			VolumeControlStream = Android.Media.Stream.Music;
			SetContentView(new TouchSurface(this));
			hideBars();
			accessibility = (AccessibilityManager)GetSystemService(AccessibilityService);
			accessibility.AddTouchExplorationStateChangeListener(this);
			PhoneSpeech.Instance.Start();
			if (started)
				return;
			started = true;
			PhoneGamepad.Instance.Start();
			// Only when testing over adb (see PhoneSpeech.cs): another app must not be able to choose where updates come from.
			if (Log.IsLoggable("TDVSPEECH", LogPriority.Debug))
				PhoneUpdater.TestAddress = Intent.GetStringExtra("updates");
			Updater.source = new PhoneUpdater();
			Updater.openWebPage = url => RunOnUiThread(() => StartActivity(new Intent(Intent.ActionView, Android.Net.Uri.Parse(url))));
			if (accessibility.IsTouchExplorationEnabled)
				PhoneSpeech.Instance.SpeakThroughScreenReader(talkBackHelp, false);
			new Thread(run) { Name = "Start" }.Start();
		}

		private void run()
		{
			string home = FilesDir.AbsolutePath, data = Path.Combine(home, "data"), game = Path.Combine(home, "game");
			// Read by Addendums.File and TraceLog the first time they are used.
			System.Environment.SetEnvironmentVariable("TDV_DATA_DIR", data);
			// The trace has dozens of lines for every tenth of a second, too much for a phone unless someone is testing
			// (see PhoneSpeech.say). Reports of errors are always kept.
			System.Diagnostics.Trace.Listeners.Clear();
			if (Log.IsLoggable("TDVSPEECH", LogPriority.Debug))
				System.Environment.SetEnvironmentVariable("TDV_TRACE", "1");
			AppDomain.CurrentDomain.UnhandledException += (s, e) =>
			{
				if (e.ExceptionObject is Exception x)
					Common.logError(x, "Unhandled");
			};
			try
			{
				Directory.CreateDirectory(data);
				string stamp;
				using (StreamReader r = new StreamReader(Assets.Open("gamedata.txt")))
					stamp = r.ReadToEnd().Trim();
				GameDataInstaller.Install(stamp, openGameData, game, text => PhoneSpeech.Instance.SpeakThroughScreenReader(text, false));
			}
			catch (Exception e)
			{
				Log.Error("TDV", e.ToString());
				PhoneSpeech.Instance.SpeakThroughScreenReader("The game's sounds could not be set up. The phone may be out of space; the game needs about 700 megabytes. " + e.Message, false);
				return;
			}
			Directory.SetCurrentDirectory(game);
			Log.Info("TDV", "Game data ready");
			Common.Main(new string[0]);
		}

		private System.IO.Stream openGameData()
		{
			using (Android.Content.Res.AssetFileDescriptor f = Assets.OpenFd("gamedata.zip"))
				return new FilePart(ApplicationInfo.SourceDir, f.StartOffset, f.Length);
		}

		// ---- Leaving and returning

		protected override void OnResume()
		{
			base.OnResume();
			InFront = true;
			Rotation = WindowManager.DefaultDisplay.Rotation;
			PhoneInput.Instance.StartSensors();
			if (!GameStarted)
				return;
			bool waits = Interruptions.Return();
			if (!paused)
				return; // an online game went on
			paused = false;
			if (!waits)
				ClientPlatform.SuspendSound(false);
			focus(true);
		}

		protected override void OnPause()
		{
			base.OnPause();
			InFront = false;
			PhoneInput.Instance.StopSensors();
			PhoneInput.Instance.ReleaseEverything();
			TouchControls.Instance.Reader.Cancel();
			VoiceChat.switchMicrophone(false); // never listens while another app is in front
			if (!GameStarted)
				return;
			PhoneSpeech.Instance.StopVoice();
			if (Interruptions.Leave())
				return;
			paused = true;
			focus(false);
			ClientPlatform.SuspendSound(true);
		}

		private static void focus(bool active)
		{
			// Off the main thread: the music fades, which takes a moment. One after the other, or leaving and coming straight
			// back could leave the game paused.
			focusChanges = focusChanges.ContinueWith(_ =>
			{
				try
				{
					if (active)
						GameFlow.windowActivated();
					else
						GameFlow.windowDeactivated();
				}
				catch (Exception e)
				{
					Log.Warn("TDV", "Focus change: " + e);
				}
			});
		}

		public override void OnLowMemory()
		{
			base.OnLowMemory();
			ClientPlatform.FreeUnusedSounds();
		}

		public override void OnWindowFocusChanged(bool hasFocus)
		{
			base.OnWindowFocusChanged(hasFocus);
			if (hasFocus)
				hideBars();
		}

		protected override void OnDestroy()
		{
			accessibility?.RemoveTouchExplorationStateChangeListener(this);
			if (IsFinishing)
				AwayService.Stop();
			question?.Cancel(); // the game waits for its answer
			base.OnDestroy();
			// Android also replaces this window by a new one now and then, for example after a change in the phone's
			// settings, and the game goes on in the new one. It ends only when the player closes it; its state is in
			// static fields, so it can't start twice in one process.
			if (IsFinishing)
				Java.Lang.JavaSystem.Exit(0);
		}

		public static void Quit()
		{
			MainActivity a = current;
			if (a == null)
				System.Environment.Exit(0);
			else
				a.RunOnUiThread(a.FinishAndRemoveTask);
		}

		public override void OnConfigurationChanged(Configuration newConfig)
		{
			base.OnConfigurationChanged(newConfig);
			Rotation = WindowManager.DefaultDisplay.Rotation;
		}

		/// <summary>
		/// Uses the whole screen, but leaves the navigation bar: without it Android covers the app with a help window that takes every
		/// touch until its button is found, and the back gesture has to be made twice.
		/// </summary>
		private void hideBars()
		{
			if (Build.VERSION.SdkInt >= BuildVersionCodes.R)
			{
				Window.SetDecorFitsSystemWindows(false);
				IWindowInsetsController c = Window.InsetsController;
				if (c != null)
				{
					c.Hide(WindowInsets.Type.StatusBars());
				}
			}
			else
			{
#pragma warning disable CA1422, CS0618 // the only way before Android 11
				Window.DecorView.SystemUiFlags = SystemUiFlags.Fullscreen;
#pragma warning restore CA1422, CS0618
			}
		}

		public void OnTouchExplorationStateChanged(bool enabled)
		{
			if (enabled)
			{
				if (!asking)
					PhoneSpeech.Instance.SpeakThroughScreenReader(talkBackHelp, true);
			}
			else if (!asking)
				PhoneSpeech.Instance.SpeakThroughScreenReader("TalkBack is paused. The game has the touch screen.", true);
		}

		// ---- Keys

		public override bool DispatchKeyEvent(KeyEvent e)
		{
			if ((e.Action == KeyEventActions.Down || e.Action == KeyEventActions.Up) && PhoneGamepad.Instance.Key(e, e.Action == KeyEventActions.Down))
				return true;
			if (e.KeyCode == Keycode.Back)
			{
				if (e.Action == KeyEventActions.Up && !e.IsCanceled)
					TouchControls.Instance.Back();
				return true;
			}
			if (e.Action == KeyEventActions.Down || e.Action == KeyEventActions.Up)
				if (PhoneInput.Instance.HardwareKey(e, e.Action == KeyEventActions.Down))
					return true;
			return base.DispatchKeyEvent(e);
		}

		public override bool DispatchGenericMotionEvent(MotionEvent e)
		{
			return PhoneGamepad.Instance.Motion(e) || base.DispatchGenericMotionEvent(e);
		}

		// ---- Services for the game, callable from any thread

		/// <summary>Asks for a line of text with Android's own text box. Answers null if it was cancelled.</summary>
		public void AskText(string label, string text, bool password, Action<string> answer)
		{
			RunOnUiThread(() =>
			{
				asking = true;
				EditText box = new EditText(this) { Text = text, Hint = label };
				box.SetSingleLine(true);
				box.InputType = password ? InputTypes.ClassText | InputTypes.TextVariationPassword : InputTypes.ClassText | InputTypes.TextFlagNoSuggestions;
				box.ImeOptions = ImeAction.Done;
				box.SetSelection(box.Text.Length);
				bool answered = false;
				void finish(string result)
				{
					if (answered)
						return;
					answered = true;
					asking = false;
					question = null;
					hideBars();
					answer(result);
					if (accessibility.IsTouchExplorationEnabled)
						PhoneSpeech.Instance.SpeakThroughScreenReader("To go on playing, pause TalkBack: hold both volume keys for about 3 seconds.", false);
				}
				AlertDialog dialog = new AlertDialog.Builder(this)
					.SetTitle(label)
					.SetView(box)
					.SetPositiveButton("OK", (s, e) => finish(box.Text))
					.SetNegativeButton("Cancel", (s, e) => finish(null))
					.Create();
				dialog.CancelEvent += (s, e) => finish(null);
				dialog.DismissEvent += (s, e) => finish(null);
				box.EditorAction += (s, e) =>
				{
					if (e.ActionId == ImeAction.Done || e.Event?.KeyCode == Keycode.Enter)
					{
						string typed = box.Text;
						finish(typed);
						dialog.Dismiss();
					}
				};
				dialog.Window.SetSoftInputMode(SoftInput.StateAlwaysVisible);
				question = dialog;
				dialog.Show();
				box.RequestFocus();
				PhoneSpeech.Instance.SpeakThroughScreenReader(label + ". A text box is open."
					+ (accessibility.IsTouchExplorationEnabled ? "" : " To type with TalkBack, hold both volume keys for about 3 seconds."), false);
			});
		}

		private const int microphoneRequest = 1;
		internal const int OpenFileRequest = 2;

		/// <summary>One of Android's own pages is about to open or open, for which the player may switch TalkBack on.</summary>
		public bool UsesSystemPage
		{
			set { asking = value; }
		}

		public bool TalkBackOn
		{
			get { return accessibility.IsTouchExplorationEnabled; }
		}

		protected override void OnActivityResult(int requestCode, [GeneratedEnum] Result resultCode, Intent data)
		{
			base.OnActivityResult(requestCode, resultCode, data);
			if (requestCode == OpenFileRequest)
				PhoneFiles.Chosen(resultCode == Result.Ok ? data?.Data : null);
		}

		/// <summary>Switches the voice chat microphone on or off, first asking Android's permission if it was never given.</summary>
		public void SwitchMicrophone(bool on)
		{
			if (on && VoiceChat.isRunning && !microphoneAllowed())
				return;
			if (!VoiceChat.switchMicrophone(on))
				PhoneSpeech.Instance.SpeakThroughScreenReader("Voice chat works once you're on a server that offers it.", true);
		}

		/// <summary>Records a few seconds and plays them back, to hear whether the microphone works without a second player.</summary>
		public void TestMicrophone()
		{
			if (microphoneAllowed())
				VoiceChat.testMicrophone();
		}

		/// <summary>Whether the game may use the microphone. If not, Android asks the player.</summary>
		private bool microphoneAllowed()
		{
			if (CheckSelfPermission(Android.Manifest.Permission.RecordAudio) == Permission.Granted)
				return true;
			asking = true;
			PhoneSpeech.Instance.SpeakThroughScreenReader("Android is asking whether the game may use the microphone. Choose While using the app."
				+ (accessibility.IsTouchExplorationEnabled ? "" : " To hear the choices with TalkBack, hold both volume keys for about 3 seconds."), true);
			RequestPermissions(new string[] { Android.Manifest.Permission.RecordAudio }, microphoneRequest);
			return false;
		}

		public override void OnRequestPermissionsResult(int requestCode, string[] permissions, [GeneratedEnum] Permission[] grantResults)
		{
			base.OnRequestPermissionsResult(requestCode, permissions, grantResults);
			if (requestCode != microphoneRequest)
				return;
			asking = false;
			string back = accessibility.IsTouchExplorationEnabled ? " To go on playing, pause TalkBack: hold both volume keys for about 3 seconds." : "";
			if (grantResults.Length > 0 && grantResults[0] == Permission.Granted)
				PhoneSpeech.Instance.SpeakThroughScreenReader("The microphone is allowed. Swipe right with two fingers to talk, and left to stop." + back, true);
			else
				PhoneSpeech.Instance.SpeakThroughScreenReader("The microphone isn't allowed, so you can listen but not talk. If Android doesn't ask again, you can allow it in the phone's settings, under Apps, Three-D Velocity Test, Permissions." + back, true);
		}

		public void CopyText(string text)
		{
			RunOnUiThread(() => ((Android.Content.ClipboardManager)GetSystemService(ClipboardService)).PrimaryClip = ClipData.NewPlainText("Message", text));
		}

		/// <summary>Opens Android's share sheet with the end of the game's log and its newest error report.</summary>
		public void ShareLog()
		{
			StringBuilder b = new StringBuilder();
			b.AppendLine("Three-D Velocity for Android " + PackageManager.GetPackageInfo(PackageName, 0).VersionName
				+ ", " + Build.Manufacturer + " " + Build.Model + ", Android " + Build.VERSION.Release);
			try
			{
				string data = Path.Combine(FilesDir.AbsolutePath, "data");
				string error = Directory.GetFiles(data, "error*.log").OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
				if (error != null)
					b.AppendLine("Newest error report, " + File.GetLastWriteTime(error) + ":").AppendLine(File.ReadAllText(error));
				string trace = Path.Combine(data, "trace.log");
				if (File.Exists(trace))
				{
					using FileStream f = new FileStream(trace, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
					f.Seek(-Math.Min(f.Length, 40000), SeekOrigin.End);
					b.AppendLine("End of the log:").Append(new StreamReader(f).ReadToEnd());
				}
			}
			catch (Exception e)
			{
				b.AppendLine("Could not read the log: " + e.Message);
			}
			Intent send = new Intent(Intent.ActionSend);
			send.SetType("text/plain");
			send.PutExtra(Intent.ExtraSubject, "Three-D Velocity Android log");
			send.PutExtra(Intent.ExtraText, b.ToString());
			StartActivity(Intent.CreateChooser(send, "Share the game's log"));
		}

		/// <summary>The whole screen: passes touches to the gesture reader, in units of 1/160 inch.</summary>
		private sealed class TouchSurface : View
		{
			private readonly float density;
			private readonly Handler handler = new Handler(Looper.MainLooper);
			private readonly Paint paint = new Paint { Color = Color.White, AntiAlias = true };

			public TouchSurface(Context context) : base(context)
			{
				density = Resources.DisplayMetrics.Density;
				paint.TextSize = 24 * density;
				paint.TextAlign = Paint.Align.Center;
				ContentDescription = "Game area. Pause TalkBack to play: hold both volume keys for about 3 seconds.";
				SetBackgroundColor(Color.Black);
				Focusable = true;
				tick();
			}

			// Holds and single taps depend on time passing, not only on touches.
			private void tick()
			{
				TouchControls.Instance.Reader.Tick(PhoneInput.Now);
				handler.PostDelayed(tick, 20);
			}

			protected override void OnSizeChanged(int w, int h, int oldw, int oldh)
			{
				base.OnSizeChanged(w, h, oldw, oldh);
				TouchControls.Instance.SetSize(w / density, h / density);
				if (Build.VERSION.SdkInt >= BuildVersionCodes.Q) // keep swipes near the sides from becoming system gestures where Android allows it
					SystemGestureExclusionRects = new Rect[] { new Rect(0, h / 2, w, h) };
			}

			protected override void OnDraw(Canvas canvas)
			{
				base.OnDraw(canvas);
				canvas.DrawText("Three-D Velocity", Width / 2f, Height / 2f, paint);
			}

			public override bool OnTouchEvent(MotionEvent e)
			{
				GestureReader r = TouchControls.Instance.Reader;
				long now = PhoneInput.Now;
				int i = e.ActionIndex;
				switch (e.ActionMasked)
				{
					case MotionEventActions.Down:
					case MotionEventActions.PointerDown:
						r.Down(e.GetPointerId(i), e.GetX(i) / density, e.GetY(i) / density, now);
						break;
					case MotionEventActions.Move:
						for (int p = 0; p < e.PointerCount; p++)
							r.Move(e.GetPointerId(p), e.GetX(p) / density, e.GetY(p) / density, now);
						break;
					case MotionEventActions.Up:
					case MotionEventActions.PointerUp:
						r.Up(e.GetPointerId(i), e.GetX(i) / density, e.GetY(i) / density, now);
						break;
					case MotionEventActions.Cancel:
						r.Cancel();
						break;
				}
				return true;
			}
		}
	}
}
