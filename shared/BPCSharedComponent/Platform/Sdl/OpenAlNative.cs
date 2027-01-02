/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Platform layer added for the cross-platform port (2026).
*/
using System;
using System.Runtime.InteropServices;

namespace BPCSharedComponent.Platform.Sdl
{
	/// <summary>
	/// The OpenAL Soft functions the game uses, declared directly. The native library comes from the
	/// Silk.NET.OpenAL.Soft.Native package (libopenal on macOS and Linux, soft_oal.dll on Windows).
	/// Values follow OpenAL Soft 1.23's headers.
	/// </summary>
	internal static unsafe class AL
	{
		private const string lib = "openal";

		static AL()
		{
			// On Windows the package's library is called soft_oal.dll rather than openal.dll.
			if (OperatingSystem.IsWindows())
				NativeLibrary.SetDllImportResolver(typeof(AL).Assembly, (name, assembly, path) =>
					name == lib && NativeLibrary.TryLoad("soft_oal", assembly, path, out IntPtr handle) ? handle : IntPtr.Zero);
		}

		/// <summary>
		/// Makes sure the library resolver above is in place. Call before the first OpenAL function.
		/// </summary>
		public static void EnsureLoaded()
		{
		}

		public const int NO_ERROR = 0;
		public const int SOURCE_RELATIVE = 0x202;
		public const int PITCH = 0x1003;
		public const int LOOPING = 0x1007;
		public const int BUFFER = 0x1009;
		public const int GAIN = 0x100A;
		public const int MAX_GAIN = 0x100E;
		public const int SOURCE_STATE = 0x1010;
		public const int INITIAL = 0x1011;
		public const int PLAYING = 0x1012;
		public const int PAUSED = 0x1013;
		public const int STOPPED = 0x1014;
		public const int BUFFERS_QUEUED = 0x1015;
		public const int BUFFERS_PROCESSED = 0x1016;
		public const int ROLLOFF_FACTOR = 0x1021;
		public const int SIZE = 0x2004;
		public const int FORMAT_MONO16 = 0x1101;
		public const int FORMAT_STEREO16 = 0x1103;
		public const int DIRECT_CHANNELS_SOFT = 0x1033;
		public const int POSITION = 0x1004;
		public const int NONE = 0;

		public const int ALC_FREQUENCY = 0x1007;
		public const int ALC_MONO_SOURCES = 0x1010;
		public const int ALC_STEREO_SOURCES = 0x1011;
		public const int ALC_FORMAT_CHANNELS_SOFT = 0x1990;
		public const int ALC_FORMAT_TYPE_SOFT = 0x1991;
		public const int ALC_HRTF_SOFT = 0x1992;
		public const int ALC_SHORT_SOFT = 0x1402;
		public const int ALC_FLOAT_SOFT = 0x1406;
		public const int ALC_STEREO_SOFT = 0x1501;
		public const int ALC_OUTPUT_MODE_SOFT = 0x19AC;
		public const int ALC_STEREO_BASIC_SOFT = 0x19AE;
		public const int ALC_STEREO_HRTF_SOFT = 0x19B2;
		public const int ALC_HRTF_STATUS_SOFT = 0x1993;
		public const int ALC_HRTF_ENABLED_SOFT = 0x0001;
		public const int ALC_HRTF_SPECIFIER_SOFT = 0x1995;
		public const int ALC_ALL_DEVICES_SPECIFIER = 0x1013;
		public const int ALC_CAPTURE_DEVICE_SPECIFIER = 0x310;
		public const int ALC_CAPTURE_SAMPLES = 0x312;
		public const int ALC_CONNECTED = 0x313; // ALC_EXT_disconnect: 0 once the output device has gone away.

		[DllImport(lib)] public static extern IntPtr alcOpenDevice(byte* deviceName);
		[DllImport(lib)] public static extern byte alcCloseDevice(IntPtr device);
		[DllImport(lib)] public static extern IntPtr alcCreateContext(IntPtr device, int* attributes);
		[DllImport(lib)] public static extern byte alcMakeContextCurrent(IntPtr context);
		[DllImport(lib)] public static extern void alcDestroyContext(IntPtr context);
		[DllImport(lib)] public static extern void alcDevicePauseSOFT(IntPtr device); // ALC_SOFT_pause_device
		[DllImport(lib)] public static extern void alcDeviceResumeSOFT(IntPtr device);
		[DllImport(lib)] public static extern int alcGetError(IntPtr device);
		[DllImport(lib)] public static extern IntPtr alcLoopbackOpenDeviceSOFT(byte* deviceName);
		[DllImport(lib)] public static extern void alcRenderSamplesSOFT(IntPtr device, void* buffer, int samples);
		[DllImport(lib)] public static extern void alcGetIntegerv(IntPtr device, int param, int size, int* values);
		[DllImport(lib)] public static extern IntPtr alcGetString(IntPtr device, int param);
		[DllImport(lib)] public static extern IntPtr alcGetProcAddress(IntPtr device, byte* funcName);
		[DllImport(lib)] public static extern IntPtr alcCaptureOpenDevice(byte* deviceName, uint frequency, int format, int bufferSize);
		[DllImport(lib)] public static extern byte alcCaptureCloseDevice(IntPtr device);
		[DllImport(lib)] public static extern void alcCaptureStart(IntPtr device);
		[DllImport(lib)] public static extern void alcCaptureStop(IntPtr device);
		[DllImport(lib)] public static extern void alcCaptureSamples(IntPtr device, void* buffer, int samples);

		[DllImport(lib)] public static extern int alGetError();
		[DllImport(lib)] public static extern void alGenSources(int n, uint* sources);
		[DllImport(lib)] public static extern void alDeleteSources(int n, uint* sources);
		[DllImport(lib)] public static extern void alGenBuffers(int n, uint* buffers);
		[DllImport(lib)] public static extern void alDeleteBuffers(int n, uint* buffers);
		[DllImport(lib)] public static extern void alBufferData(uint buffer, int format, void* data, int size, int freq);
		[DllImport(lib)] public static extern void alGetBufferi(uint buffer, int param, int* value);
		[DllImport(lib)] private static extern IntPtr alGetProcAddress(byte* funcName);

		/// <summary>
		/// alBufferDataStatic (AL_EXT_STATIC_BUFFER): like alBufferData, but the buffer plays from the given memory, which
		/// must stay until the buffer is deleted. Null if this OpenAL doesn't have it.
		/// </summary>
		public static delegate* unmanaged[Cdecl]<uint, int, void*, int, int, void> BufferDataStatic
		{
			get
			{
				if (!staticLookedUp)
				{
					fixed (byte* n = "alBufferDataStatic\0"u8)
						bufferDataStatic = (delegate* unmanaged[Cdecl]<uint, int, void*, int, int, void>)alGetProcAddress(n);
					staticLookedUp = true;
				}
				return bufferDataStatic;
			}
		}

		private static delegate* unmanaged[Cdecl]<uint, int, void*, int, int, void> bufferDataStatic;
		private static volatile bool staticLookedUp;

		[DllImport(lib)] public static extern void alSourcei(uint source, int param, int value);
		[DllImport(lib)] public static extern void alSourcef(uint source, int param, float value);
		[DllImport(lib)] public static extern void alSource3f(uint source, int param, float x, float y, float z);
		[DllImport(lib)] public static extern void alListenerf(int param, float value);
		[DllImport(lib)] public static extern void alDistanceModel(int model);
		[DllImport(lib)] public static extern void alGetSourcei(uint source, int param, int* value);
		[DllImport(lib)] public static extern void alSourcePlayv(int n, uint* sources);
		[DllImport(lib)] public static extern void alSourcePausev(int n, uint* sources);
		[DllImport(lib)] public static extern void alSourceStopv(int n, uint* sources);
		[DllImport(lib)] public static extern void alSourceRewindv(int n, uint* sources);
		[DllImport(lib)] public static extern void alSourcePlay(uint source);
		[DllImport(lib)] public static extern void alSourceStop(uint source);
		[DllImport(lib)] public static extern void alSourceQueueBuffers(uint source, int n, uint* buffers);
		[DllImport(lib)] public static extern void alSourceUnqueueBuffers(uint source, int n, uint* buffers);
	}
}
