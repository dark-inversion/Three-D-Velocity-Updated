/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*/
using System;
using System.Threading;
using BPCSharedComponent.Platform;

namespace BPCSharedComponent.ExtendedAudio
{
	public class ExtendedAudioBuffer : IDisposable
	{
		/// <summary>
		/// Represents the state of our buffer. We have to implement our own states since there's no way to query
		/// the SourceVoice and ask it about its state without attaching to its handles.
		/// </summary>
		public enum State
		{
			playing,
			stopped
		}
		private ISoundVoice voice;
		private bool isInitializingPlayback; // If a consumer happens to query the state of this buffer while we're loading data, they might get State.stopped which is incorrect. So we'll use this flag to force this buffer to send State.playing.
		private bool hasNeverPlayed;
		private bool isStopped;
		private bool looping;
		private Action onEnd;

		/// <summary>
		///  The state of the audio. It will begin in the stopped state.
		/// </summary>
		public State state
		{
			get
			{
				if (isInitializingPlayback)
					return State.playing;
				else
				{
					// If this track is looping, we can't rely on buffersQueued since none of the buffers get flushed.
					// So the only way to stop a looping track is if we explicitly call the stop method.
					if (looping)
					{
						if (!isStopped)
							return State.playing;
					}
					else
					{ // Not looping, just use buffersQueued.
						if (voice.BuffersQueued > 0)
							return State.playing;
					}
					return State.stopped;
				}
			}
		}

		/// <summary>
		///  Constructs a new ExtendedAudioBuffer.
		/// </summary>
		/// <param name="voice">The loaded sound, from the platform's audio backend. In order to use onEnd, it must have been loaded with notifications support.</param>
		public ExtendedAudioBuffer(ISoundVoice voice)
		{
			this.voice = voice;
			hasNeverPlayed = true;
			// Will only fire if callback support is enabled.
			voice.StreamEnd += () =>
			{
				if (onEnd != null)
					new Thread(() => onEnd()).Start();
			};
		}

		/// <summary>
		/// The platform voice behind this buffer.
		/// </summary>
		internal ISoundVoice Voice
		{
			get { return voice; }
		}

		/// <summary>
		/// Sets a callback to be executed when this sound is done playing. Querying state during the callback will return State.stopped. In order for this callback to be fired, the SourceVoice must have been created with delegate support enabled. Use one of the overloads of DSound.LoadSound to achieve this.
		/// </summary>
		/// <param name="onEnd">A function to execute when this sound stops playing.</param>
		public void setOnEnd(Action onEnd)
		{
			this.onEnd = onEnd;
		}

		/// <summary>
		/// Plays the audio.
		/// </summary>
		/// <param name="stop">If true, will stop the sound and return its position to 0 before playing it. Passing false will have the effect of resuming the sound from the last position it was stopped at.</param>
		/// <param name="loop">Whether or not to loop the sound.</param>
		public void play(bool stop, bool loop)
		{
			this.looping = loop;
			isInitializingPlayback = true;
			// We'll start the buffer from the beginning if we've never played this buffer before so that the sound can be loaded.
			// Otherwise, the sound might start from a random position in the buffer.
			bool restart = stop || hasNeverPlayed;
			hasNeverPlayed = false;
			voice.Play(restart, loop);
			isStopped = false;
			isInitializingPlayback = false;
		}

		/// <summary>
		/// Stops playback of the sound.
		/// </summary>
		public void stop()
		{
			voice.Stop();
			isStopped = true;
		}

		/// <summary>
		/// Gets the frequency of the sound expressed in semitones.
		/// </summary>
		/// <returns>The semitones.</returns>
		public float getFrequency()
		{
			return frequencyRatioToSemitones(voice.FrequencyRatio);
		}

		/// <summary>
		/// Sets the frequency of the sound.
		/// </summary>
		/// <param name="f">The frequency ratio of the sound expressed in semitones.</param>
		public void setFrequency(float f)
		{
			voice.FrequencyRatio = semitonesToFrequencyRatio(f);
		}

		/// <summary>
		/// Gets the volume of the sound.
		/// </summary>
		/// <returns>The volume setting.</returns>
		public float getVolume()
		{
			return voice.Volume;
		}

		/// <summary>
		/// Sets the volume of the sound.
		/// </summary>
		/// <param name="v">The volume to set the sound at.</param>
		public void setVolume(float v)
		{
			voice.Volume = v;
		}

		// Exactly the conversions SharpDX's XAudio2 class used, so pitch behaves as it always did.
		// Note that SharpDX's ratio-to-semitones formula (log10 * 12 * pi) is not the true inverse of the
		// semitones-to-ratio one (true value: 39.863 * log10); the game was tuned with it, so it is kept.
		private static float semitonesToFrequencyRatio(float semitones)
		{
			return (float)Math.Pow(2.0, semitones / 12f);
		}

		private static float frequencyRatioToSemitones(float ratio)
		{
			return (float)(Math.Log10(ratio) * 12.0 * Math.PI);
		}

		#region IDisposable Support
		private bool disposedValue = false; // To detect redundant calls

		protected virtual void Dispose(bool disposing)
		{
			if (!disposedValue)
			{
				if (disposing)
				{
					voice.Dispose();
				}
				disposedValue = true;
			}
		}

		// TODO: override a finalizer only if Dispose(bool disposing) above has code to free unmanaged resources.
		// ~ExtendedAudioBuffer() {
		//   // Do not change this code. Put cleanup code in Dispose(bool disposing) above.
		//   Dispose(false);
		// }

		// This code added to correctly implement the disposable pattern.
		public void Dispose()
		{
			// Do not change this code. Put cleanup code in Dispose(bool disposing) above.
			Dispose(true);
			// TODO: uncomment the following line if the finalizer is overridden above.
			// GC.SuppressFinalize(this);
		}
		#endregion
	}
}
