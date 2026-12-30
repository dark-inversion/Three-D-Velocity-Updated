/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* iPhone trial added in 2026.
*/
using System;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AVFoundation;
using CoreGraphics;
using Foundation;
using TDV.Touch;
using UIKit;

namespace TDV
{
	/// <summary>
	/// The iPhone's side of the app. It has the name and the methods of Android's (android/MainActivity.cs), because the
	/// touch files both use call it.
	/// </summary>
	public sealed class MainActivity
	{
		public static readonly MainActivity Current = new MainActivity();
		public static volatile bool GameStarted;
		/// <summary>Which way round the phone is held.</summary>
		public static volatile bool TopIsLeft = true;
		public static float Width = 1, Height = 1;
		private static bool started;
		private static Task focusChanges = Task.CompletedTask;

		private static void Main(string[] args)
		{
			UIApplication.Main(args, null, typeof(AppDelegate));
		}

		public static void OnMainThread(Action what)
		{
			UIApplication.SharedApplication.BeginInvokeOnMainThread(what);
		}

		/// <summary>Starts the game on a thread of its own.</summary>
		internal static void Start()
		{
			if (started)
				return;
			started = true;
			UIApplication.SharedApplication.IdleTimerDisabled = true;
			AVAudioSession session = AVAudioSession.SharedInstance();
			// Heard with the ring switch on silent too: without sound there is no game.
			if (!session.SetCategory(AVAudioSessionCategory.Playback, AVAudioSessionCategoryOptions.MixWithOthers, out NSError error) || !session.SetActive(true, out error))
				Console.WriteLine("Audio session: " + error);
			new Thread(run) { Name = "Start" }.Start();
		}

		private static void run()
		{
			string data = Path.Combine(NSSearchPath.GetDirectories(NSSearchPathDirectory.ApplicationSupportDirectory, NSSearchPathDomain.User)[0], "data");
			Directory.CreateDirectory(data);
			SimulatorTest.Start(data);
			// Read by Addendums.File and TraceLog the first time they are used.
			Environment.SetEnvironmentVariable("TDV_DATA_DIR", data);
			System.Diagnostics.Trace.Listeners.Clear(); // see android/MainActivity.cs
			if (SimulatorTest.On)
				Environment.SetEnvironmentVariable("TDV_TRACE", "1");
			AppDomain.CurrentDomain.UnhandledException += (s, e) => {
				SimulatorTest.Log("TDVTEST", "unhandled " + e.ExceptionObject);
				if (e.ExceptionObject is Exception x)
					Common.logError(x, "Unhandled");
			};
			// Unlike an APK, an iPhone app is a folder, so the sounds and maps are ordinary files in it.
			Directory.SetCurrentDirectory(Path.Combine(NSBundle.MainBundle.ResourcePath, "game"));
			SimulatorTest.Log("TDVTEST", "code compiled as it runs: " + System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeCompiled
				+ ", voices: " + PhoneSpeech.Instance.ListEngineVoices().Length);
			Common.Main(new string[0]);
		}

		/// <summary>The game left the screen, or is back.</summary>
		internal static void Focus(bool active)
		{
			if (!GameStarted)
				return;
			if (!active) {
				TouchControls.Instance.Reader.Cancel();
				PhoneInput.Instance.ReleaseEverything();
			}
			// Off the main thread: the music fades, which takes a moment. One after the other, as on Android.
			focusChanges = focusChanges.ContinueWith(_ => {
				if (active) {
					ClientPlatform.SuspendSound(false);
					GameFlow.windowActivated();
				} else {
					GameFlow.windowDeactivated();
					ClientPlatform.SuspendSound(true);
				}
			});
		}

		public static void Quit()
		{
			Environment.Exit(0);
		}

		// ---- Services for the game, callable from any thread

		/// <summary>Asks for a line of text with an ordinary text box, which VoiceOver can read. Answers null if it was cancelled.</summary>
		public void AskText(string label, string text, bool password, Action<string> answer)
		{
			OnMainThread(() => {
				UIAlertController box = UIAlertController.Create(label, null, UIAlertControllerStyle.Alert);
				box.AddTextField(f => {
					f.Text = text;
					f.SecureTextEntry = password;
					f.AutocorrectionType = UITextAutocorrectionType.No;
				});
				box.AddAction(UIAlertAction.Create("Cancel", UIAlertActionStyle.Cancel, a => answer(null)));
				box.AddAction(UIAlertAction.Create("OK", UIAlertActionStyle.Default, a => answer(box.TextFields[0].Text)));
				SceneDelegate.Controller.PresentViewController(box, true, null);
				PhoneSpeech.Instance.SpeakThroughScreenReader(label + ". A text box is open.", false);
			});
		}

		public void SwitchMicrophone(bool on)
		{
			PhoneSpeech.Instance.SpeakThroughScreenReader("The iPhone trial has no microphone yet.", true);
		}

		public void TestMicrophone()
		{
			SwitchMicrophone(true);
		}

		public void ShareLog()
		{
			PhoneSpeech.Instance.SpeakThroughScreenReader("The iPhone trial can't share its log yet.", true);
		}

		public void CopyText(string text)
		{
			OnMainThread(() => UIPasteboard.General.String = text);
		}
	}

	[Register("AppDelegate")]
	public sealed class AppDelegate : UIApplicationDelegate
	{
		public override bool FinishedLaunching(UIApplication application, NSDictionary launchOptions)
		{
			return true;
		}
	}

	[Register("SceneDelegate")]
	public sealed class SceneDelegate : UIWindowSceneDelegate
	{
		internal static UIViewController Controller;

		public override UIWindow Window { get; set; }

		public override void WillConnect(UIScene scene, UISceneSession session, UISceneConnectionOptions options)
		{
			Controller = new GameController();
			Window = new UIWindow((UIWindowScene)scene) { RootViewController = Controller };
			Window.MakeKeyAndVisible();
			MainActivity.Start();
		}

		public override void DidBecomeActive(UIScene scene)
		{
			PhoneInput.Instance.StartSensors();
			MainActivity.Focus(true);
		}

		public override void WillResignActive(UIScene scene)
		{
			PhoneInput.Instance.StopSensors();
			MainActivity.Focus(false);
		}
	}

	internal sealed class GameController : UIViewController
	{
		public override void LoadView()
		{
			View = new TouchSurface();
		}

		public override UIInterfaceOrientationMask GetSupportedInterfaceOrientations()
		{
			return UIInterfaceOrientationMask.Landscape;
		}

		public override bool PrefersStatusBarHidden()
		{
			return true;
		}

		/// <summary>Swipes from the edges are the game's; leaving it then takes a second swipe.</summary>
		public override UIRectEdge PreferredScreenEdgesDeferringSystemGestures { get { return UIRectEdge.All; } }

		public override void ViewDidLayoutSubviews()
		{
			base.ViewDidLayoutSubviews();
			CGSize size = View.Bounds.Size;
			MainActivity.Width = (float)size.Width;
			MainActivity.Height = (float)size.Height;
			TouchControls.Instance.SetSize(MainActivity.Width, MainActivity.Height);
			// The side of the Home button, or where it was: the top of the phone is on the other side.
			UIWindowScene scene = View.Window?.WindowScene;
			if (scene != null)
				MainActivity.TopIsLeft = scene.EffectiveGeometry.InterfaceOrientation != UIInterfaceOrientation.LandscapeLeft;
			SimulatorTest.Log("TDVTEST", "screen " + size.Width + " by " + size.Height + ", top of the phone to the " + (MainActivity.TopIsLeft ? "left" : "right"));
		}
	}

	/// <summary>The whole screen: passes touches to the gesture reader. A point is close to its 1/160 inch.</summary>
	internal sealed class TouchSurface : UIView
	{
		private readonly Dictionary<IntPtr, int> fingers = new Dictionary<IntPtr, int>();
		private bool backGesture; // four fingers are, or were, down: nothing else until all are up

		public TouchSurface()
		{
			BackgroundColor = UIColor.Black;
			MultipleTouchEnabled = true;
			AddSubview(new UILabel(new CGRect(60, 20, 400, 40)) { Text = "Three-D Velocity", TextColor = UIColor.White, IsAccessibilityElement = false });
			// VoiceOver, if it's on, lets these touches through and stays quiet (since iOS 17).
			IsAccessibilityElement = true;
			AccessibilityLabel = "Game area";
			AccessibilityTraits = UIAccessibilityTrait.AllowsDirectInteraction;
			AccessibilityDirectTouchOptions = UIAccessibilityDirectTouchOptions.SilentOnTouch;
			// Holds and single taps depend on time passing, not only on touches.
			NSTimer.CreateRepeatingScheduledTimer(0.02, t => TouchControls.Instance.Reader.Tick(PhoneInput.Now));
		}

		private int finger(UITouch t)
		{
			if (!fingers.TryGetValue(t.Handle, out int id)) {
				while (fingers.ContainsValue(id))
					id++;
				fingers[t.Handle] = id;
			}
			return id;
		}

		public override void TouchesBegan(NSSet touches, UIEvent evt)
		{
			foreach (UITouch t in touches.ToArray<UITouch>()) {
				CGPoint p = t.LocationInView(this);
				int id = finger(t);
				SimulatorTest.Log("TDVTOUCH", "finger " + id + " down at " + (int)p.X + "," + (int)p.Y);
				if (!backGesture)
					TouchControls.Instance.Reader.Down(id, (float)p.X, (float)p.Y, PhoneInput.Now);
			}
			if (fingers.Count >= 4 && !backGesture) {
				backGesture = true;
				TouchControls.Instance.Reader.Cancel();
			}
		}

		public override void TouchesMoved(NSSet touches, UIEvent evt)
		{
			if (backGesture)
				return;
			foreach (UITouch t in touches.ToArray<UITouch>()) {
				CGPoint p = t.LocationInView(this);
				TouchControls.Instance.Reader.Move(finger(t), (float)p.X, (float)p.Y, PhoneInput.Now);
			}
		}

		public override void TouchesEnded(NSSet touches, UIEvent evt)
		{
			foreach (UITouch t in touches.ToArray<UITouch>()) {
				CGPoint p = t.LocationInView(this);
				int id = finger(t);
				fingers.Remove(t.Handle);
				if (!backGesture)
					TouchControls.Instance.Reader.Up(id, (float)p.X, (float)p.Y, PhoneInput.Now);
			}
			if (backGesture && fingers.Count == 0) {
				backGesture = false;
				TouchControls.Instance.Back();
			}
		}

		public override void TouchesCancelled(NSSet touches, UIEvent evt)
		{
			fingers.Clear();
			backGesture = false;
			TouchControls.Instance.Reader.Cancel();
		}
	}
}
