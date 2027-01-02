/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Android version added in 2026.
*/
using System;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Media;
using Android.OS;
using Android.Runtime;

namespace TDV
{
	/// <summary>
	/// What happens to a flight when something else needs the player: a call or an alarm, another app, headphones coming off.
	/// Offline the game waits, silent, until the player goes on. An online game can't wait, so the jet flies straight and level
	/// until they are back. Used on the activity's main thread only, except for the two properties.
	/// </summary>
	internal static class Interruptions
	{
		/// <summary>How long an online game goes on without the player. After that Android stops the app, and the server drops it.</summary>
		public const int AwayMinutes = 15;
		private const string goOnHelp = "Paused. Double tap to go on. The way you hold the phone then is level.";
		private const float quiet = 0.3f;

		private static volatile bool waiting, away;
		private static bool started, ducked, silenced; // the last two: what another app's sound asks for
		private static bool wasFlying;
		private static readonly Handler main = new Handler(Looper.MainLooper);
		private static AudioManager audio;
		private static AudioFocusRequestClass request;

		/// <summary>True while an interrupted flight waits for the player to go on.</summary>
		public static bool Waiting
		{
			get { return waiting; }
		}

		/// <summary>True while an online game goes on without the player.</summary>
		public static bool Away
		{
			get { return away; }
		}

		private static bool online
		{
			get { return Options.isPlayingOnline && !Client.closed; }
		}

		/// <summary>Call once the game is running, and whenever it comes to the front.</summary>
		private static void listen()
		{
			if (!started)
			{
				started = true;
				audio = (AudioManager)Application.Context.GetSystemService(Context.AudioService);
				AudioAttributes attributes = new AudioAttributes.Builder().SetUsage(AudioUsageKind.Game).SetContentType(AudioContentType.Music).Build();
				request = new AudioFocusRequestClass.Builder(AudioFocus.Gain).SetAudioAttributes(attributes)
					.SetWillPauseWhenDucked(true) // Android can't lower this game's kind of sound itself, so it must say when to
					.SetOnAudioFocusChangeListener(new FocusListener(), main).Build();
				Application.Context.RegisterReceiver(new HeadphonesGone(), new IntentFilter(AudioManager.ActionAudioBecomingNoisy));
			}
			if (audio.RequestAudioFocus(request) == AudioFocusRequest.Granted)
				ducked = silenced = false;
			setLevel();
		}

		private static void setLevel()
		{
			// Online the player still flies while the phone rings, so the game is only quieter then.
			ClientPlatform.SetSoundLevel(away || (silenced && !online) ? 0 : ducked || silenced ? quiet : 1);
		}

		/// <summary>The game can start listening: it is running and in front.</summary>
		public static void GameReady()
		{
			main.Post(() =>
			{
				if (MainActivity.InFront)
					listen();
			});
		}

		// ---- Waiting, offline

		/// <summary>Stops an offline flight or fight until the player goes on. False if there is none, or it's paused already.</summary>
		private static bool hold()
		{
			if (waiting)
				return true;
			if (online || Options.isPaused || Common.inMenu || TouchControls.Instance.MenuOpen || !(Aircraft.playerIsFlying || Interaction.isBrawling))
				return false;
			waiting = true;
			Options.isPaused = true;
			TouchControls.Instance.Reader.Cancel();
			PhoneInput.Instance.ReleaseEverything();
			PhoneSpeech.Instance.StopVoice();
			ClientPlatform.SuspendSound(true);
			return true;
		}

		public static void SayWaiting()
		{
			PhoneSpeech.Instance.SpeakThroughScreenReader(goOnHelp, true);
		}

		/// <summary>The player goes on with the flight.</summary>
		public static void GoOn()
		{
			if (!waiting)
				return;
			PhoneSpeech.Instance.StopVoice();
			PhoneInput.Instance.LevelAgain(0);
			listen();
			ClientPlatform.SuspendSound(false);
			TouchControls.Instance.FlightResumes();
			waiting = false;
			Options.isPaused = false;
		}

		// ---- Leaving and returning

		/// <summary>The player left the app, or a call covers it. Returns true if the game goes on without them.</summary>
		public static bool Leave()
		{
			wasFlying = Aircraft.playerIsFlying;
			if (!online)
			{
				hold();
				return false;
			}
			away = true;
			PhoneSpeech.Instance.Silent = true;
			setLevel(); // not suspended: the game waits for some of its sounds to finish
			if (wasFlying)
				TouchControls.Instance.LevelByKey();
			AwayService.Start();
			return true;
		}

		/// <summary>The player is back in the app. Returns true if the flight waits for them to go on.</summary>
		public static bool Return()
		{
			bool wasAway = away;
			away = false;
			PhoneSpeech.Instance.Silent = false;
			AwayService.Stop();
			listen();
			if (Aircraft.playerIsFlying)
				PhoneInput.Instance.LevelAgain(500);
			if (waiting)
				SayWaiting();
			else if (wasAway)
			{
				if (Client.closed)
					say("The connection to the server was lost while you were away." + menuHint());
				else if (wasFlying)
					say(Aircraft.playerIsFlying ? "You're back in the game. The way you hold the phone now is level." : "Your flight ended while you were away." + menuHint());
			}
			return waiting;
		}

		private static string menuHint()
		{
			return Common.inMenu ? " You're in a menu; swipe to hear it." : "";
		}

		private static void say(string text)
		{
			PhoneSpeech.Instance.SpeakThroughScreenReader(text, true);
		}

		// ---- Other apps' sounds

		private static void focusChanged(AudioFocus change)
		{
			// Only for testing, like the speech (PhoneSpeech.cs).
			if (Android.Util.Log.IsLoggable("TDVSPEECH", Android.Util.LogPriority.Debug))
				Android.Util.Log.Debug("TDVTOUCH", "sound focus " + change);
			switch (change)
			{
				case AudioFocus.LossTransientCanDuck: // a notification
					ducked = true;
					break;
				case AudioFocus.LossTransient: // a call or an alarm
					silenced = true;
					VoiceChat.switchMicrophone(false);
					hold();
					break;
				case AudioFocus.Loss: // another app plays for good, so nothing will say when it's over
					ducked = silenced = false;
					if (hold())
						main.PostDelayed(sayIfWaiting, 1500);
					break;
				case AudioFocus.Gain:
					ducked = silenced = false;
					sayIfWaiting();
					break;
			}
			setLevel();
		}

		private static void sayIfWaiting()
		{
			if (waiting && MainActivity.InFront)
				SayWaiting();
		}

		private sealed class FocusListener : Java.Lang.Object, AudioManager.IOnAudioFocusChangeListener
		{
			public void OnAudioFocusChange([GeneratedEnum] AudioFocus focusChange)
			{
				focusChanged(focusChange);
			}
		}

		/// <summary>Headphones were unplugged or disconnected, and the sound is about to come from the phone's speaker.</summary>
		private sealed class HeadphonesGone : BroadcastReceiver
		{
			public override void OnReceive(Context context, Intent intent)
			{
				if (!MainActivity.InFront)
					return; // silent already
				bool first = !waiting;
				if (hold() && first)
					say("Headphones disconnected. " + goOnHelp);
				else
					say("Headphones disconnected");
			}
		}
	}

	/// <summary>
	/// Keeps the app running while an online game goes on without the player: Android stops apps in the background within
	/// seconds otherwise. Its notification leads back to the game.
	/// </summary>
	[Service(Exported = false, ForegroundServiceType = ForegroundService.TypeMediaPlayback)]
	public sealed class AwayService : Service
	{
		private const int notificationId = 1;
		private const string channel = "away";
		private static AwayService running;
		private static bool wanted;
		private readonly Handler timer = new Handler(Looper.MainLooper);

		/// <summary>Call while the app is still visible; Android doesn't allow it later.</summary>
		public static void Start()
		{
			wanted = true;
			try
			{
				Application.Context.StartForegroundService(new Intent(Application.Context, typeof(AwayService)));
			}
			catch (Java.Lang.IllegalStateException e)
			{ // the game then lasts as long as Android lets it
				Android.Util.Log.Warn("TDV", "Can't go on in the background: " + e.Message);
			}
		}

		public static void Stop()
		{
			wanted = false;
			running?.StopSelf(); // one that is still starting stops itself
		}

		public override IBinder OnBind(Intent intent)
		{
			return null;
		}

		[return: GeneratedEnum]
		public override StartCommandResult OnStartCommand(Intent intent, [GeneratedEnum] StartCommandFlags flags, int startId)
		{
			running = this;
			NotificationManager manager = (NotificationManager)GetSystemService(NotificationService);
			manager.CreateNotificationChannel(new NotificationChannel(channel, "Online game while you're away", NotificationImportance.Low));
			PendingIntent open = PendingIntent.GetActivity(this, 0, new Intent(this, typeof(MainActivity)), PendingIntentFlags.Immutable);
			Notification n = new Notification.Builder(this, channel).SetSmallIcon(ApplicationInfo.Icon)
				.SetContentTitle("Your online game goes on").SetContentText("Open Three-D Velocity to fly again.").SetContentIntent(open).SetOngoing(true).Build();
			// Android insists on this call for every start, even one that is no longer wanted.
			if (Build.VERSION.SdkInt >= BuildVersionCodes.Q)
				StartForeground(notificationId, n, ForegroundService.TypeMediaPlayback);
			else
				StartForeground(notificationId, n);
			if (!wanted)
				StopSelf();
			else
			{
				timer.RemoveCallbacksAndMessages(null);
				timer.PostDelayed(StopSelf, Interruptions.AwayMinutes * 60000);
			}
			return StartCommandResult.NotSticky;
		}

		public override void OnDestroy()
		{
			running = null;
			timer.RemoveCallbacksAndMessages(null);
			base.OnDestroy();
		}
	}
}
