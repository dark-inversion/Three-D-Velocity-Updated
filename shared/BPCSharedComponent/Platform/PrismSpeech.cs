/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Speech through Prism (the Refractor binding) replaced the per-platform speech code (2026).
*/
using System;
using System.Collections.Generic;
using System.Diagnostics;
using Refractor;

namespace BPCSharedComponent.Platform
{
	/// <summary>
	/// Speech on every platform through Prism (https://github.com/ethindp/prism), by way of Refractor.
	///
	/// Screen reader speech goes to the best backend Prism finds: the running screen reader (NVDA, JAWS, Orca and
	/// so on), else a system voice. On the Mac it goes to Apple speech (AVSpeech), whose voice and speed the game
	/// chooses, or to VoiceOver announcements if the player picked those.
	/// The text-to-speech voice (the "SAPI" choice in the game's options) is SAPI on Windows, AVSpeech on the Mac
	/// and Speech Dispatcher on Linux.
	/// </summary>
	public sealed class PrismSpeech : ISpeechBackend
	{
		private readonly object sync = new object();
		private Prism prism;
		private bool unavailable;
		private Backend reader, voice, engine;
		private ScreenReaderOutput output;
		private string voiceName, engineVoiceName;
		private int voiceRate, engineRate;

		// JAWS' keyboard hook: Prism has no call for it, so it stays on JAWS' own COM API.
		private Type jaws;
		private object jawsObject;

		private static BackendId systemVoiceId
		{
			get
			{
				if (OperatingSystem.IsWindows())
					return BackendId.Sapi;
				return OperatingSystem.IsMacOS() ? BackendId.AVSpeech : BackendId.SpeechDispatcher;
			}
		}

		public void InitializeScreenReaders()
		{
			lock (sync)
				readerLocked();
		}

		public ScreenReaderOutput ScreenReaderOutput
		{
			get { return output; }
			set
			{
				lock (sync) {
					if (output == value)
						return;
					output = value;
					// Picked again on the next line, since on the Mac this chooses the backend.
					if (reader != engine)
						reader?.Dispose();
					reader = null;
				}
			}
		}

		public bool SpeakThroughScreenReader(string text, bool interrupt)
		{
			lock (sync)
				return run(readerLocked(), b => b.Speak(text, interrupt));
		}

		public void StopScreenReader()
		{
			lock (sync)
				run(reader, b => b.Stop());
		}

		public bool? IsScreenReaderSpeaking
		{
			get
			{
				lock (sync) {
					Backend b = reader;
					if (b == null)
						return false;
					if (!b.Supports(BackendFeatures.IsSpeaking))
						return null; // The game estimates it from the reading speed.
					bool speaking = false;
					return run(b, x => speaking = x.IsSpeaking) ? speaking : (bool?)null;
				}
			}
		}

		public void SpeakWithVoice(string text)
		{
			lock (sync) {
				Backend b = voiceLocked();
				run(b, x => x.Speak(text, false));
			}
		}

		public bool IsVoiceSpeaking
		{
			get
			{
				lock (sync) {
					bool speaking = false;
					return run(voice, b => speaking = b.IsSpeaking) && speaking;
				}
			}
		}

		public void StopVoice()
		{
			lock (sync)
				run(voice, b => b.Stop());
		}

		public string[] ListVoices()
		{
			lock (sync) {
				List<string> names = new List<string>();
				run(voiceLocked(), b => {
					foreach (Refractor.Voice v in b.GetVoices())
						names.Add(v.Name);
				});
				return names.ToArray();
			}
		}

		public void SetVoiceOptions(string voiceName, int rate)
		{
			lock (sync) {
				this.voiceName = string.IsNullOrEmpty(voiceName) ? null : voiceName;
				voiceRate = rate;
				if (voice != null)
					applyVoice(voice, this.voiceName, voiceRate);
			}
		}

		public bool UsesEngineVoice
		{
			get { return OperatingSystem.IsMacOS() && output != ScreenReaderOutput.Announcements; }
		}

		public EngineVoice[] ListEngineVoices()
		{
			if (!OperatingSystem.IsMacOS())
				return new EngineVoice[0];
			lock (sync) {
				List<EngineVoice> list = new List<EngineVoice>();
				run(engineLocked(), b => {
					// Prism names voices but has no separate id, so the name is what is saved.
					foreach (Refractor.Voice v in b.GetVoices())
						list.Add(new EngineVoice(v.Name, v.Name, v.Language));
				});
				return VoiceLists.SortEngineVoices(list.ToArray(), System.Globalization.CultureInfo.CurrentUICulture.Name);
			}
		}

		public void SetEngineVoice(string id, int rate)
		{
			lock (sync) {
				engineVoiceName = string.IsNullOrEmpty(id) ? null : id;
				engineRate = rate;
				if (engine != null)
					applyVoice(engine, engineVoiceName, engineRate);
			}
		}

		/// <summary>
		/// Reinstates the JAWS keyboard hook.
		/// </summary>
		public void EnableScreenReaderKeys()
		{
			if (jaws != null)
				invokeJaws("Enable", true);
		}

		/// <summary>
		/// Disables the JAWS keyboard hook.
		/// </summary>
		public void DisableScreenReaderKeys()
		{
			if (!OperatingSystem.IsWindows())
				return;
			if (jaws == null) {
				jaws = Type.GetTypeFromProgID("FreedomSci.JawsApi");
				if (jaws == null)
					return;
				jawsObject = Activator.CreateInstance(jaws);
			}
			invokeJaws("Disable");
		}

		private void invokeJaws(string method, params object[] args)
		{
			try {
				jaws.InvokeMember(method, System.Reflection.BindingFlags.InvokeMethod, null, jawsObject, args);
			} catch (Exception e) {
				Trace.WriteLine("JAWS " + method + " failed: " + e.Message);
			}
		}

		private Backend readerLocked()
		{
			if (reader != null || !openLocked())
				return reader;
			if (OperatingSystem.IsMacOS()) {
				// Apple speech is the engine the voice menu sets; announcements go to VoiceOver if it is there.
				if (output == ScreenReaderOutput.Announcements)
					reader = create(BackendId.VoiceOver);
				return reader ??= engineLocked();
			}
			try {
				reader = prism.CreateBest();
			} catch (Exception e) {
				Trace.WriteLine("Prism found no speech backend: " + e.Message);
			}
			return reader;
		}

		private Backend engineLocked()
		{
			if (engine == null && openLocked()) {
				engine = create(BackendId.AVSpeech);
				if (engine != null)
					applyVoice(engine, engineVoiceName, engineRate);
			}
			return engine;
		}

		private Backend voiceLocked()
		{
			if (voice == null && openLocked()) {
				voice = create(systemVoiceId);
				if (voice != null)
					applyVoice(voice, voiceName, voiceRate);
			}
			return voice;
		}

		private bool openLocked()
		{
			if (prism != null)
				return true;
			if (unavailable)
				return false;
			try {
				prism = new Prism();
			} catch (Exception e) {
				// DllNotFoundException and the like: the native library didn't ship for this system.
				unavailable = true;
				Trace.WriteLine("Prism could not be loaded: " + e.Message);
			}
			return prism != null;
		}

		/// <summary>
		/// A started backend of its own (not shared, so the voice and screen reader settings stay apart), or null.
		/// </summary>
		private Backend create(BackendId id)
		{
			Backend b = null;
			try {
				if (!prism.HasBackend(id))
					return null;
				b = prism.Create(id);
				b.Initialize();
				return b;
			} catch (Exception e) {
				Trace.WriteLine("Prism backend " + prism.GetBackendName(id) + " did not start: " + e.Message);
				b?.Dispose();
				return null;
			}
		}

		/// <summary>
		/// Sets the voice (by name; an uninstalled one keeps the default) and speed, where the backend allows it.
		/// </summary>
		private static void applyVoice(Backend b, string name, int rate)
		{
			if (name != null && b.Supports(BackendFeatures.SetVoice)) {
				run(b, x => {
					foreach (Refractor.Voice v in x.GetVoices()) {
						if (v.Name == name) {
							x.VoiceIndex = v.Index;
							return;
						}
					}
					Trace.WriteLine("The voice " + name + " is not installed; using the default.");
				});
			}
			// Prism's rate runs 0 to 1 with 0.5 the backend's default, the same scale as AVSpeech.
			if (b.Supports(BackendFeatures.SetRate))
				run(b, x => x.Rate = VoiceLists.AppleRate(rate));
		}

		/// <summary>
		/// Runs a call on a backend, logging instead of throwing: speech failing must never end the game.
		/// </summary>
		private static bool run(Backend b, Action<Backend> call)
		{
			if (b == null)
				return false;
			try {
				call(b);
				return true;
			} catch (PrismException e) {
				Trace.WriteLine("Prism (" + b.Name + "): " + e.Message);
				return false;
			}
		}
	}
}
