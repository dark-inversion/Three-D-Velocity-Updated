/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Platform layer added for the cross-platform port (2026).
*/
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Speech.Synthesis;

namespace BPCSharedComponent.Platform.Windows
{
	/// <summary>
	/// Speech on Windows: the JAWS and NVDA screen readers, and SAPI as the text-to-speech voice.
	/// This is the code the game always used, moved here from the game's SapiSpeech class.
	/// Both 32-bit and 64-bit processes are supported with respect to NVDA.
	/// </summary>
	public sealed class WindowsSpeech : ISpeechBackend
	{
		// For the 32-bit versions, we'll keep the function names the same as in the headers.
		[DllImport("nvdaControllerClient32.dll", CharSet = CharSet.Unicode)]
		static extern int nvdaController_speakText(String text);
		[DllImport("nvdaControllerClient32.dll", CharSet = CharSet.Unicode)]
		static extern int nvdaController_cancelSpeech();
		[DllImport("nvdaControllerClient32.dll", CharSet = CharSet.Unicode)]
		static extern int nvdaController_testIfRunning();

		// For the 64-bit counterparts, we'll use the nvdaController64 prefix.
		[DllImport("nvdaControllerClient64.dll", EntryPoint = "nvdaController_speakText", CharSet = CharSet.Unicode)]
		static extern int nvdaController64_speakText(String text);
		[DllImport("nvdaControllerClient64.dll", EntryPoint = "nvdaController_cancelSpeech", CharSet = CharSet.Unicode)]
		static extern int nvdaController64_cancelSpeech();
		[DllImport("nvdaControllerClient64.dll", EntryPoint = "nvdaController_testIfRunning", CharSet = CharSet.Unicode)]
		static extern int nvdaController64_testIfRunning();

		private SpeechSynthesizer voice = null;
		private Type JAWS, winEyes;
		private Object oJAWS, oWinEyes;
		private readonly PrismScreenReader prism;

		/// <param name="dataFolder">The game's data folder, or null.</param>
		public WindowsSpeech(string dataFolder = null)
		{
			prism = new PrismScreenReader(() => new PrismSession(), dataFolder == null ? null : System.IO.Path.Combine(dataFolder, "prism-starting"));
		}

		private bool usesPrism
		{
			get { return ScreenReaderOutput == ScreenReaderOutput.Prism; }
		}

		public void InitializeScreenReaders()
		{
			if (usesPrism)
				prism.Start();
			initializeJAWS();
			initializeWinEyes(); //if they have both JAWS and winEyes installed, load both since
								 //they could unload JAWS at any time.
		}

		public bool SpeakThroughScreenReader(string text, bool interrupt)
		{
			if (usesPrism && prism.Speak(text, interrupt))
				return true;
			if (initializeJAWS() && sayThroughJAWS(text, interrupt))
				return true;
			return ((Environment.Is64BitProcess) ? nvdaController64_speakText(text) : nvdaController_speakText(text)) == 0;
		}

		public void StopScreenReader()
		{
			if (usesPrism && prism.Stop())
				return;
			if (JAWS != null)
			{
				stopJAWSSpeech();
			}
			// NVDA fails silently so we can safely make these calls even with a system that has no NVDA installed.
			if (Environment.Is64BitProcess)
				nvdaController64_cancelSpeech();
			else
				nvdaController_cancelSpeech();
		}

		public void SpeakWithVoice(string text)
		{
			if (voice == null)
				voice = makeVoice();
			voice.SpeakAsync(text);
		}

		private string voiceName;
		private int voiceRate;

		/// <summary>
		/// A SAPI voice with the chosen voice and speed. With none chosen it is the plain SpeechSynthesizer the game always used.
		/// </summary>
		private SpeechSynthesizer makeVoice()
		{
			SpeechSynthesizer v = new SpeechSynthesizer();
			if (voiceName != null)
			{
				try
				{
					v.SelectVoice(voiceName);
				}
				catch (Exception e)
				{
					// Uninstalled since it was chosen: keep the default voice.
					Trace.WriteLine("Could not select the voice " + voiceName + ": " + e.Message);
				}
			}
			if (voiceRate != 0)
				v.Rate = Math.Max(-10, Math.Min(10, voiceRate));
			return v;
		}

		// JAWS and NVDA can't say when they've finished, so the game keeps estimating it. Through Prism, some screen readers can.
		public bool? IsScreenReaderSpeaking
		{
			get { return usesPrism ? prism.IsSpeaking : null; }
		}

		public ScreenReaderOutput ScreenReaderOutput { get; set; }

		// Screen readers here keep their own voice and speed.
		public bool UsesEngineVoice
		{
			get { return false; }
		}

		public EngineVoice[] ListEngineVoices()
		{
			return new EngineVoice[0];
		}

		public void SetEngineVoice(string id, int rate)
		{
		}

		public string[] ListVoices()
		{
			try
			{
				using (SpeechSynthesizer s = new SpeechSynthesizer())
				{
					var names = new System.Collections.Generic.List<string>();
					foreach (InstalledVoice v in s.GetInstalledVoices())
					{
						if (v.Enabled)
							names.Add(v.VoiceInfo.Name);
					}
					return names.ToArray();
				}
			}
			catch (Exception e)
			{
				Trace.WriteLine("Could not list the SAPI voices: " + e.Message);
				return new string[0];
			}
		}

		public void SetVoiceOptions(string voiceName, int rate)
		{
			this.voiceName = string.IsNullOrEmpty(voiceName) ? null : voiceName;
			voiceRate = rate;
			if (voice != null)
			{
				StopVoice();
				voice.Dispose();
				voice = null;
			}
		}

		public bool IsVoiceSpeaking
		{
			get { return voice != null && voice.State == SynthesizerState.Speaking; }
		}

		public void StopVoice()
		{
			if (voice == null)
				return;
			try
			{
				voice.SpeakAsyncCancelAll();
			}
			catch (System.OperationCanceledException)
			{
			}
		}

		/// <summary>
		/// Reinstates the JAWS keyboard hook.
		/// </summary>
		public void EnableScreenReaderKeys()
		{
			if (JAWS == null)
				return;
			invokeJAWSMethod("Enable", new Object[] { true });
		}

		/// <summary>
		/// Disables the JAWS keyboard hook.
		/// </summary>
		public void DisableScreenReaderKeys()
		{
			if (!initializeJAWS())
				return;
			invokeJAWSMethod("Disable");
		}

		private bool initializeJAWS()
		{
			if (JAWS != null)
				return true;
			JAWS = Type.GetTypeFromProgID("FreedomSci.JawsApi");
			if (JAWS == null)
				return false;
			oJAWS = Activator.CreateInstance(JAWS);
			return true;
		}

		private bool initializeWinEyes()
		{
			try
			{
				if (winEyes != null)
					return true;
				winEyes = Type.GetTypeFromProgID("GWSpeak.Speak");
				if (winEyes == null)
					return false;
				oWinEyes = Activator.CreateInstance(winEyes);
				return true;
			}
			catch
			{
				winEyes = null;
			}
			return false;
		}

		private bool invokeJAWSMethod(String methodName, params Object[] args)
		{
			if (JAWS == null)
				return false;
			Object res = JAWS.InvokeMember(methodName, System.Reflection.BindingFlags.InvokeMethod, null, oJAWS, args);
			if (res == null)
				return false;
			return (bool)res;
		}

		private bool sayThroughJAWS(String text, bool stop)
		{
			return invokeJAWSMethod("SayString", new Object[] { text, stop });
		}

		private void stopJAWSSpeech()
		{
			invokeJAWSMethod("StopSpeech");
		}
	}
}
