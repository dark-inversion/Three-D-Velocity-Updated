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
using System.Linq;
using Android.App;
using Android.OS;
using Android.Speech.Tts;
using Android.Util;
using BPCSharedComponent.Platform;

namespace TDV
{
	/// <summary>
	/// Speaks through the phone's own text to speech. TalkBack has to be paused while playing, because it takes the
	/// touches meant for the game, so the game can't speak through it.
	/// </summary>
	public sealed class PhoneSpeech : UtteranceProgressListener, ISpeechBackend, TextToSpeech.IOnInitListener
	{
		public static readonly PhoneSpeech Instance = new PhoneSpeech();

		private readonly object sync = new object();
		private readonly HashSet<string> speaking = new HashSet<string>();
		private readonly List<string> waiting = new List<string>(); // said before the engine was ready
		private TextToSpeech tts;
		private bool ready, failed;
		private long lastId, lastSpoke;
		private string voiceId;
		private int rate;

		/// <summary>True while the player is away from a game that goes on: nothing is spoken, over a call for example.</summary>
		public volatile bool Silent;

		private PhoneSpeech()
		{
		}

		/// <summary>Starts connecting to the speech engine. Anything said before it answers waits.</summary>
		public void Start()
		{
			lock (sync)
			{
				if (tts == null)
					tts = new TextToSpeech(Application.Context, this);
			}
		}

		public void OnInit(OperationResult status)
		{
			lock (sync)
			{
				if (status != OperationResult.Success)
				{
					failed = true;
					waiting.Clear();
					Log.Error("TDV", "Text to speech could not start: " + status);
					return;
				}
				tts.SetOnUtteranceProgressListener(this);
				ready = true;
				applyVoice();
				foreach (string s in waiting)
					sayLocked(s);
				waiting.Clear();
			}
		}

		private void say(string text, bool interrupt)
		{
			if (string.IsNullOrWhiteSpace(text))
				return;
			// Only for testing: adb shell setprop log.tag.TDVSPEECH DEBUG
			if (Log.IsLoggable("TDVSPEECH", LogPriority.Debug))
				Log.Debug("TDVSPEECH", text);
			if (Silent)
				return;
			lock (sync)
			{
				if (interrupt)
					stopLocked();
				if (failed)
					return;
				if (!ready)
					waiting.Add(text);
				else
					sayLocked(text);
			}
		}

		private void sayLocked(string text)
		{
			int max = TextToSpeech.MaxSpeechInputLength - 1;
			for (int at = 0; at < text.Length; at += max)
			{
				string id = (++lastId).ToString();
				speaking.Add(id);
				lastSpoke = SystemClock.ElapsedRealtime();
				if (tts.Speak(text.Substring(at, Math.Min(max, text.Length - at)), QueueMode.Add, null, id) != OperationResult.Success)
					speaking.Remove(id);
			}
		}

		private void stopLocked()
		{
			waiting.Clear();
			if (ready && speaking.Count > 0)
				tts.Stop();
			speaking.Clear();
		}

		public bool Speaking
		{
			get
			{
				lock (sync)
				{
					if (waiting.Count > 0)
						return true;
					if (speaking.Count == 0)
						return false;
					// If the engine died it never says it finished; don't let the game wait for it forever.
					if (SystemClock.ElapsedRealtime() - lastSpoke > 3000 && !tts.IsSpeaking)
						speaking.Clear();
					return speaking.Count > 0;
				}
			}
		}

		private void finished(string id)
		{
			lock (sync)
				speaking.Remove(id);
		}

		public override void OnStart(string utteranceId)
		{
		}

		public override void OnDone(string utteranceId)
		{
			finished(utteranceId);
		}

		public override void OnStop(string utteranceId, bool interrupted)
		{
			finished(utteranceId);
		}

		[Obsolete]
		public override void OnError(string utteranceId)
		{
			finished(utteranceId);
		}

		public override void OnError(string utteranceId, TextToSpeechError errorCode)
		{
			Log.Warn("TDV", "Text to speech error " + errorCode);
			finished(utteranceId);
		}

		private void applyVoice()
		{
			try
			{
				if (rate != 0)
					tts.SetSpeechRate((float)Math.Pow(1.12, rate)); // -10 to 10: about a third to three times
				if (voiceId != null)
				{
					Voice v = tts.Voices?.FirstOrDefault(x => x.Name == voiceId);
					if (v != null)
						tts.SetVoice(v);
				}
			}
			catch (Exception e)
			{
				Log.Warn("TDV", "Could not set the voice: " + e.Message);
			}
		}

		public void InitializeScreenReaders()
		{
			Start();
		}

		public bool SpeakThroughScreenReader(string text, bool interrupt)
		{
			say(text, interrupt);
			return true;
		}

		public void StopScreenReader()
		{
			lock (sync)
				stopLocked();
		}

		public void SpeakWithVoice(string text)
		{
			say(text, true);
		}

		public bool IsVoiceSpeaking
		{
			get { return Speaking; }
		}

		public void StopVoice()
		{
			StopScreenReader();
		}

		public bool? IsScreenReaderSpeaking
		{
			get { return Speaking; }
		}

		public ScreenReaderOutput ScreenReaderOutput { get; set; }

		public string[] ListVoices()
		{
			return new string[0];
		}

		public void SetVoiceOptions(string voice, int newRate)
		{
		}

		public bool UsesEngineVoice
		{
			get { return true; }
		}

		public EngineVoice[] ListEngineVoices()
		{
			lock (sync)
			{
				if (!ready)
					return new EngineVoice[0];
				try
				{
					return tts.Voices
						.Where(v => v.Locale != null && v.Locale.Language == "en" && !v.IsNetworkConnectionRequired
							&& (v.Features == null || !v.Features.Contains(TextToSpeech.Engine.KeyFeatureNotInstalled)))
						.OrderBy(v => v.Name, StringComparer.Ordinal)
						.Select(v => new EngineVoice(v.Name, v.Name.Replace('-', ' '), null)).ToArray();
				}
				catch (Exception e)
				{
					Log.Warn("TDV", "Could not list the voices: " + e.Message);
					return new EngineVoice[0];
				}
			}
		}

		public void SetEngineVoice(string id, int newRate)
		{
			lock (sync)
			{
				bool backToDefault = (id == null && voiceId != null) || (newRate == 0 && rate != 0);
				voiceId = id;
				rate = newRate;
				if (!ready)
					return;
				if (backToDefault)
				{
					// Only a new connection goes back to the voice and speed set in the phone's settings.
					stopLocked();
					ready = false;
					tts.Shutdown();
					tts = null;
					Start();
				}
				else
					applyVoice();
			}
		}

		public void EnableScreenReaderKeys()
		{
		}

		public void DisableScreenReaderKeys()
		{
		}
	}
}
