/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Android version added in 2026.
*/
using System;
using Android.Media;
using BPCSharedComponent.Platform.Sdl;

namespace TDV
{
	/// <summary>
	/// The phone's microphone for voice chat, opened the way phone calls do, so Android takes the game's own sound from
	/// the phone's speakers out of it.
	/// </summary>
	public sealed class PhoneMicrophone : IMicrophone
	{
		private readonly object sync = new object();
		private readonly short[] waiting;
		private int count;
		private AudioRecord record;

		/// <exception cref="InvalidOperationException">The microphone could not be opened.</exception>
		public PhoneMicrophone(int sampleRate)
		{
			waiting = new short[sampleRate]; // one second, plenty between reads
			int least = AudioRecord.GetMinBufferSize(sampleRate, ChannelIn.Mono, Encoding.Pcm16bit);
			record = new AudioRecord(AudioSource.VoiceCommunication, sampleRate, ChannelIn.Mono, Encoding.Pcm16bit, Math.Max(least, sampleRate));
			if (record.State != State.Initialized)
			{
				record.Release();
				record = null;
				throw new InvalidOperationException("The microphone could not be opened.");
			}
		}

		public void Start()
		{
			lock (sync)
			{
				count = 0;
				record?.StartRecording();
			}
		}

		public void Stop()
		{
			lock (sync)
			{
				if (record == null || record.RecordingState != RecordState.Recording)
					return;
				fetch();
				record.Stop();
			}
		}

		private void fetch()
		{
			if (record == null || record.RecordingState != RecordState.Recording || count == waiting.Length)
				return;
			int n = record.Read(waiting, count, waiting.Length - count, (int)AudioRecordReadOptions.NonBlocking);
			if (n > 0)
				count += n;
		}

		public int Available
		{
			get
			{
				lock (sync)
				{
					fetch();
					return count;
				}
			}
		}

		public void Read(short[] destination, int samples)
		{
			lock (sync)
			{
				samples = Math.Min(samples, count);
				Array.Copy(waiting, destination, samples);
				count -= samples;
				Array.Copy(waiting, samples, waiting, 0, count);
			}
		}

		public void Dispose()
		{
			lock (sync)
			{
				record?.Release();
				record = null;
			}
		}
	}
}
