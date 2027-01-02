/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Platform layer added for the cross-platform port (2026).
*/
using System;
using System.Windows.Forms;
using BPCSharedComponent.Platform.Sdl;

namespace BPCSharedComponent.Platform.Windows
{
	/// <summary>
	/// Message boxes and the event queue through WinForms.
	/// </summary>
	public sealed class WinFormsDesktop : IDesktop
	{
		public void ShowMessage(string text, string caption, MessageKind kind)
		{
			MessageBoxIcon icon = MessageBoxIcon.Information;
			if (kind == MessageKind.error)
				icon = MessageBoxIcon.Error;
			else if (kind == MessageKind.question)
				icon = MessageBoxIcon.Question;
			MessageBox.Show(text, caption, MessageBoxButtons.OK, icon);
		}

		public bool AskYesNo(string text, string caption)
		{
			return MessageBox.Show(text, caption, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
		}

		public void ProcessEvents()
		{
			Application.DoEvents();
		}

		public void Exit()
		{
			Application.Exit();
		}
	}

	/// <summary>
	/// Installs the Windows implementations of the platform services.
	/// </summary>
	public static class WindowsPlatform
	{
		/// <summary>
		/// Call once at start-up, before the game uses sound, input, speech or message boxes.
		/// </summary>
		/// <param name="audioSettings">The sound settings; null for the defaults.</param>
		public static void Install(AudioSettings audioSettings = null)
		{
			PlatformServices.Input = new DirectInputBackend();
			PlatformServices.Audio = createAudio(audioSettings);
			PlatformServices.Speech = new WindowsSpeech(audioSettings?.Folder);
			if (audioSettings != null)
			{
				PlatformServices.Speech.SetVoiceOptions(audioSettings.SpeechVoice, audioSettings.SpeechRate);
				PlatformServices.Speech.SetEngineVoice(audioSettings.AppleVoice, audioSettings.SpeechRate);
			}
			PlatformServices.Desktop = new WinFormsDesktop();
		}

		/// <summary>
		/// XAudio2, as always, unless the "Headphone 3D audio" option is on: XAudio2 has no HRTF, so then the
		/// sound goes through OpenAL Soft (the same mixer the Mac uses). If OpenAL Soft can't start, XAudio2 is used.
		/// </summary>
		private static IAudioBackend createAudio(AudioSettings settings)
		{
			if (settings != null && settings.Headphone3D)
			{
				OpenAlBackend openAl = new OpenAlBackend(true, settings.OutputDevice);
				try
				{
					openAl.Initialize();
					return openAl;
				}
				catch (Exception e)
				{
					System.Diagnostics.Trace.WriteLine("Headphone 3D audio could not start, using XAudio2: " + e);
					try
					{
						openAl.Dispose();
					}
					catch (Exception)
					{
					}
				}
			}
			return new XAudio2Backend(settings?.OutputDevice);
		}
	}
}
