/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*/
using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using BPCSharedComponent.Platform;
using System.IO;
using System.Runtime.InteropServices;
using NVorbis;
namespace BPCSharedComponent.ExtendedAudio
{
	/// <summary>
	/// Buffers and plays Ogg Vorbis data.
	/// </summary>
	public class OggBuffer
	{
		public enum Status
		{
			stopped,
			playing
		}
		private const int minimumNumberOfBuffers = 5;
		private bool started;
		private AudioChannel channel;
		private IStreamVoice sourceVoice;
		private String[] fileNames = null;
		private bool stopNow;
		private Status m_status;
		public Status status
		{
			get { return m_status; }
		}

		/// <summary>
		/// Creates a player for one or more Ogg Vorbis files.
		/// </summary>
		/// <param name="channel">The mix to play on.</param>
		/// <param name="fileNames">The files, played in order; the last one is looped if there is more than one.</param>
		public OggBuffer(AudioChannel channel, String[] fileNames)
		{
			this.fileNames = fileNames;
			this.channel = channel;
		}

		public void stopOgg()
		{
			if (stopNow)
				return;
			stopNow = true;
			while (isPlaying())
				Thread.Sleep(10);
		}
		public bool isPlaying()
		{
			return status == Status.playing;
		}

		public void play(bool loop)
		{
			m_status = Status.playing;
			process(0, loop);
			while (!started)
				Thread.Sleep(10);
		}
		public void play()
		{
			play(false);
		}

		private void process(int playPointer, bool loop)
		{
			bool noMoreData = false;
			VorbisReader vorbis = new VorbisReader(fileNames[playPointer]);
			if (fileNames.Length > 1)
			{
				if (playPointer < fileNames.Length - 1)
					loop = false;
				else
					loop = true;
			}
			float[] outBuffer = new float[vorbis.Channels * vorbis.SampleRate / 5];
			// If this is a consecutive track, we've already initialized the sourceVoice so we don't need to do it again.
			// We can just fill the already-playing voice with data from the new track.
			if (playPointer == 0)
			{
				sourceVoice = PlatformServices.Audio.CreateStream(channel, vorbis.SampleRate, vorbis.Channels);
			}
			const int rescaleFactor = 32767;
			Func<int, List<byte[]>> getAtLeast = howMany =>
			{
				List<byte[]> samples = new List<byte[]>();
				if (noMoreData)
					return samples;
				int PcmBytes = 0;
				int howManySoFar = 0;
				while ((PcmBytes = vorbis.ReadSamples(outBuffer, 0, outBuffer.Length)) > 0)
				{
					byte[] data = new byte[PcmBytes * 2];
					// Written straight into the bytes as 16-bit samples. This used to make a new two-byte array for
					// every sample, tens of thousands a second while music played.
					Span<short> pcm = MemoryMarshal.Cast<byte, short>(data.AsSpan());
					for (int index = 0; index < PcmBytes; index++)
						pcm[index] = (short)(outBuffer[index] * rescaleFactor);
					samples.Add(data);
					if (++howManySoFar == howMany)
						break;
				}
				if (howManySoFar < howMany)
					noMoreData = true;
				return samples;
			};
			new Thread(() =>
			{
				int buffersQueued;
				List<byte[]> buffers = getAtLeast(minimumNumberOfBuffers);
				sourceVoice.Submit(buffers);
				// If this isn't the first consecutive track, we've already started playing this sourceVoice and are just filling it with data from the new track.
				if (playPointer == 0)
					sourceVoice.Start();
				started = true;
				while (true)
				{
					if (stopNow)
						break;
					buffersQueued = sourceVoice.BuffersQueued;
					if (buffersQueued < minimumNumberOfBuffers)
					{
						// Fill the source with more samples since we're running low.
						List<byte[]> moreBuffers = getAtLeast(minimumNumberOfBuffers);
						if (moreBuffers.Count < minimumNumberOfBuffers && loop)
						{
							vorbis.SamplePosition = 0;
							noMoreData = false;
						}
						if (buffersQueued == 0 && moreBuffers.Count == 0)
							break; // Nothing remaining to fill the source with and we've played everything.
								   // The voice frees the buffers that are already played.
						sourceVoice.Submit(moreBuffers);
					}
					Thread.Sleep(10);
				}
				// If we're transitioning to the next track and haven't received a stop signal.
				if (!stopNow && playPointer < (fileNames.Length - 1))
				{
					process(playPointer + 1, loop);
					vorbis.Dispose();
					return;
				}
				// Stops, drops what is queued and frees the voice.
				sourceVoice.Dispose();
				vorbis.Dispose();
				m_status = Status.stopped;
			}).Start();
		}
	}
}
