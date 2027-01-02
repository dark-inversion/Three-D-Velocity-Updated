/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Voice chat added for the cross-platform port (2026).
*/
using System;
using System.Text;

namespace BPCSharedComponent.Platform.Sdl
{
	/// <summary>A microphone that records 16-bit mono sound, to be read in pieces.</summary>
	public interface IMicrophone : IDisposable
	{
		/// <summary>Starts recording, dropping anything left over from before.</summary>
		void Start();
		/// <summary>Stops recording. What was already recorded can still be read.</summary>
		void Stop();
		/// <summary>How many samples are waiting to be read.</summary>
		int Available { get; }
		/// <summary>Reads recorded samples; there must be at least this many available.</summary>
		void Read(short[] destination, int count);
	}

	/// <summary>
	/// Records 16-bit mono sound from a microphone through OpenAL Soft, on every platform.
	/// </summary>
	public sealed unsafe class OpenAlCapture : IMicrophone
	{
		private IntPtr device;
		private readonly object sync = new object();

		/// <summary>
		/// The sample rate being recorded at.
		/// </summary>
		public int SampleRate { get; }

		/// <summary>
		/// Opens the microphone with this name (see <see cref="OpenAlDevices.Inputs"/>), or the system default
		/// if the name is null or not found. On a Mac, the first time asks the player for microphone permission.
		/// </summary>
		/// <exception cref="InvalidOperationException">No microphone could be opened.</exception>
		public OpenAlCapture(string inputDevice, int sampleRate)
		{
			SampleRate = sampleRate;
			AL.EnsureLoaded();
			string specifier = OpenAlDevices.InputSpecifier(inputDevice);
			int bufferSamples = sampleRate; // One second, plenty between reads.
			if (specifier != null)
			{
				byte[] name = Encoding.UTF8.GetBytes(specifier + "\0");
				fixed (byte* n = name)
					device = AL.alcCaptureOpenDevice(n, (uint)sampleRate, AL.FORMAT_MONO16, bufferSamples);
			}
			if (device == IntPtr.Zero)
				device = AL.alcCaptureOpenDevice(null, (uint)sampleRate, AL.FORMAT_MONO16, bufferSamples);
			if (device == IntPtr.Zero)
				throw new InvalidOperationException("No microphone could be opened.");
		}

		/// <summary>
		/// Starts recording, dropping anything left over from before.
		/// </summary>
		public void Start()
		{
			lock (sync)
			{
				if (device == IntPtr.Zero)
					return;
				AL.alcCaptureStart(device);
				short[] discard = new short[Available];
				if (discard.Length > 0)
					Read(discard, discard.Length);
			}
		}

		/// <summary>
		/// Stops recording. What was already recorded can still be read.
		/// </summary>
		public void Stop()
		{
			lock (sync)
			{
				if (device != IntPtr.Zero)
					AL.alcCaptureStop(device);
			}
		}

		/// <summary>
		/// How many samples are waiting to be read.
		/// </summary>
		public int Available
		{
			get
			{
				lock (sync)
				{
					if (device == IntPtr.Zero)
						return 0;
					int n = 0;
					AL.alcGetIntegerv(device, AL.ALC_CAPTURE_SAMPLES, 1, &n);
					return n;
				}
			}
		}

		/// <summary>
		/// Reads recorded samples; there must be at least <paramref name="count"/> available.
		/// </summary>
		public void Read(short[] destination, int count)
		{
			if (count > destination.Length)
				throw new ArgumentOutOfRangeException(nameof(count));
			lock (sync)
			{
				if (device == IntPtr.Zero)
					return;
				fixed (short* d = destination)
					AL.alcCaptureSamples(device, d, count);
			}
		}

		public void Dispose()
		{
			lock (sync)
			{
				if (device != IntPtr.Zero)
				{
					AL.alcCaptureStop(device);
					AL.alcCaptureCloseDevice(device);
					device = IntPtr.Zero;
				}
			}
		}
	}
}
