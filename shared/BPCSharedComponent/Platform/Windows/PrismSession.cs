/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* The Prism speech choice added (2026), from johanntan's Prism work (pull request 119).
*/
using System;
using System.Diagnostics;
using Refractor;

namespace BPCSharedComponent.Platform.Windows
{
	/// <summary>
	/// Prism (https://github.com/ethindp/prism), by way of its .NET binding Refractor, on Windows.
	/// Only its screen readers are used. For a plain voice the game keeps its own SAPI code, which follows the voice and
	/// speed the player chose.
	/// </summary>
	public sealed class PrismSession : IPrismSession
	{
		// In the order Prism itself tries them. Its UI Automation backend (Narrator) isn't here: it reports success
		// whether or not anything is listening, so the game could go silent.
		private static readonly BackendId[] readers = {
			BackendId.Nvda, BackendId.PCTalker, BackendId.Zdsr, BackendId.BoyPCReader,
			BackendId.Jaws, BackendId.ZoomText, BackendId.SenseReader
		};

		private readonly Prism prism = new Prism();
		private Backend reader;
		private bool canTell;

		/// <summary>The screen reader in use, by Prism's name for it, or null.</summary>
		public string ReaderName
		{
			get { return reader?.Name; }
		}

		public bool FindReader()
		{
			reader?.Dispose();
			reader = null;
			foreach (BackendId id in readers)
			{
				if (!prism.HasBackend(id))
					continue;
				Backend b = prism.Create(id);
				try
				{
					// Starting Prism's Sense Reader backend would start Sense Reader itself, so check that it's running first.
					if (id == BackendId.SenseReader && !b.Supports(BackendFeatures.IsSupportedAtRuntime))
						throw new PrismException(PrismError.BackendNotAvailable);
					b.Initialize();
					canTell = b.Supports(BackendFeatures.IsSpeaking);
					reader = b;
					Trace.WriteLine("Prism speaks through " + b.Name);
					return true;
				}
				catch (Exception)
				{
					// Not running, or not installed.
					b.Dispose();
				}
			}
			return false;
		}

		public void Speak(string text, bool interrupt)
		{
			reader.Speak(text, interrupt);
		}

		public void Stop()
		{
			reader.Stop();
		}

		public bool? IsSpeaking
		{
			get { return canTell ? reader.IsSpeaking : (bool?)null; }
		}
	}
}
