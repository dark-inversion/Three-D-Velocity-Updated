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

		public void InitializeScreenReaders()
		{
			initializeJAWS();
			initializeWinEyes(); //if they have both JAWS and winEyes installed, load both since
								 //they could unload JAWS at any time.
		}

		public bool SpeakThroughScreenReader(string text, bool interrupt)
		{
			if (initializeJAWS() && sayThroughJAWS(text, interrupt))
				return true;
			return ((Environment.Is64BitProcess) ? nvdaController64_speakText(text) : nvdaController_speakText(text)) == 0;
		}

		public void StopScreenReader()
		{
			if (JAWS != null) {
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
				voice = new SpeechSynthesizer();
			voice.SpeakAsync(text);
		}

		public bool IsVoiceSpeaking
		{
			get { return voice != null && voice.State == SynthesizerState.Speaking; }
		}

		public void StopVoice()
		{
			if (voice == null)
				return;
			try {
				voice.SpeakAsyncCancelAll();
			} catch (System.OperationCanceledException) {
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
			try {
				if (winEyes != null)
					return true;
				winEyes = Type.GetTypeFromProgID("GWSpeak.Speak");
				if (winEyes == null)
					return false;
				oWinEyes = Activator.CreateInstance(winEyes);
				return true;
			} catch {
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
