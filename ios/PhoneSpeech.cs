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
using System.Linq;
using AVFoundation;
using BPCSharedComponent.Platform;
using CoreFoundation;

namespace TDV
{
	/// <summary>Speaks with the iPhone's own voices, not through VoiceOver, so it works the same with VoiceOver on or off.</summary>
	public sealed class PhoneSpeech : AVSpeechSynthesizerDelegate, ISpeechBackend
	{
		public static readonly PhoneSpeech Instance = new PhoneSpeech();

		private readonly object sync = new object();
		private readonly HashSet<IntPtr> speaking = new HashSet<IntPtr>();
		private AVSpeechSynthesizer synthesizer; // only used on the main thread
		private long lastSpoke;
		private string voiceId;
		private int rate;

		private PhoneSpeech()
		{
		}

		private void say(string text, bool interrupt)
		{
			if (string.IsNullOrWhiteSpace(text))
				return;
			// The shared texts name Android's back gesture, which an iPhone doesn't have.
			text = text.Replace("use the phone's back gesture", "tap with four fingers").Replace("use the back gesture", "tap with four fingers")
				.Replace("the phone's back gesture", "a tap with four fingers").Replace("The phone's back gesture", "A tap with four fingers").Replace("The back gesture", "A tap with four fingers");
			SimulatorTest.Log("TDVSPEECH", text);
			AVSpeechUtterance u = new AVSpeechUtterance(text);
			lock (sync) {
				if (rate != 0) // -10 to 10
					u.Rate = Math.Clamp(AVSpeechUtterance.DefaultSpeechRate + rate * 0.02f, AVSpeechUtterance.MinimumSpeechRate, AVSpeechUtterance.MaximumSpeechRate);
				AVSpeechSynthesisVoice v = voiceId == null ? null : AVSpeechSynthesisVoice.FromIdentifier(voiceId);
				if (v != null)
					u.Voice = v;
				if (interrupt)
					speaking.Clear();
				speaking.Add(u.Handle);
				lastSpoke = PhoneInput.Now;
				// Queued while holding the lock, so two threads' lines reach the main thread in the order they were counted.
				DispatchQueue.MainQueue.DispatchAsync(() => {
					synthesizer ??= new AVSpeechSynthesizer { Delegate = this };
					if (interrupt)
						synthesizer.StopSpeaking(AVSpeechBoundary.Immediate);
					synthesizer.SpeakUtterance(u);
				});
			}
		}

		private void finished(AVSpeechUtterance u, string how)
		{
			lock (sync)
				speaking.Remove(u.Handle);
			SimulatorTest.Log("TDVVOICE", how + " " + u.SpeechString);
		}

		public override void DidStartSpeechUtterance(AVSpeechSynthesizer s, AVSpeechUtterance u)
		{
			SimulatorTest.Log("TDVVOICE", "started " + u.SpeechString);
		}

		public override void DidFinishSpeechUtterance(AVSpeechSynthesizer s, AVSpeechUtterance u)
		{
			finished(u, "finished");
		}

		public override void DidCancelSpeechUtterance(AVSpeechSynthesizer s, AVSpeechUtterance u)
		{
			finished(u, "stopped");
		}

		public bool Speaking
		{
			get
			{
				lock (sync) {
					if (speaking.Count == 0)
						return false;
					// If the voice never starts it never finishes; don't let the game wait for it forever.
					AVSpeechSynthesizer s = synthesizer;
					if (PhoneInput.Now - lastSpoke > 3000 && (s == null || !s.Speaking))
						speaking.Clear();
					return speaking.Count > 0;
				}
			}
		}

		public void InitializeScreenReaders()
		{
		}

		public bool SpeakThroughScreenReader(string text, bool interrupt)
		{
			say(text, interrupt);
			return true;
		}

		public void StopScreenReader()
		{
			lock (sync) {
				if (speaking.Count == 0)
					return;
				speaking.Clear();
				DispatchQueue.MainQueue.DispatchAsync(() => synthesizer?.StopSpeaking(AVSpeechBoundary.Immediate));
			}
		}

		public void SpeakWithVoice(string text)
		{
			say(text, true);
		}

		public bool IsVoiceSpeaking { get { return Speaking; } }

		public void StopVoice()
		{
			StopScreenReader();
		}

		public bool? IsScreenReaderSpeaking { get { return Speaking; } }
		public ScreenReaderOutput ScreenReaderOutput { get; set; }

		public string[] ListVoices()
		{
			return new string[0];
		}

		public void SetVoiceOptions(string voice, int newRate)
		{
		}

		public bool UsesEngineVoice { get { return true; } }

		public EngineVoice[] ListEngineVoices()
		{
			return AVSpeechSynthesisVoice.GetSpeechVoices().Where(v => v.Language != null && v.Language.StartsWith("en", StringComparison.Ordinal))
				.OrderBy(v => v.Name, StringComparer.Ordinal).Select(v => new EngineVoice(v.Identifier, v.Name + " " + v.Language, null)).ToArray();
		}

		public void SetEngineVoice(string id, int newRate)
		{
			lock (sync) {
				voiceId = id;
				rate = newRate;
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
