/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Audio device selection added for the cross-platform port (2026).
*/
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace BPCSharedComponent.Platform.Windows
{
	/// <summary>
	/// Lists Windows' active sound devices (the Core Audio MMDevice API), with the names Windows shows
	/// in its Sound settings and the ids XAudio2 opens them by.
	/// </summary>
	public static class WindowsAudioDevices
	{
		private const int eRender = 0, eCapture = 1;
		private const int DEVICE_STATE_ACTIVE = 1;
		private const int STGM_READ = 0;
		private const ushort VT_LPWSTR = 31;

		[StructLayout(LayoutKind.Sequential)]
		private struct PropertyKey
		{
			public Guid fmtid;
			public int pid;
		}

		[StructLayout(LayoutKind.Explicit, Size = 24)]
		private struct PropVariant
		{
			[FieldOffset(0)] public ushort vt;
			[FieldOffset(8)] public IntPtr pointer;
		}

		// PKEY_Device_FriendlyName
		private static readonly PropertyKey friendlyNameKey = new PropertyKey
		{
			fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"),
			pid = 14
		};

		[ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
		private class MMDeviceEnumerator
		{
		}

		[ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
		private interface IMMDeviceEnumerator
		{
			[PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IMMDeviceCollection devices);
			[PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice endpoint);
			[PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
			[PreserveSig] int RegisterEndpointNotificationCallback(IntPtr client);
			[PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr client);
		}

		[ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
		private interface IMMDeviceCollection
		{
			[PreserveSig] int GetCount(out int count);
			[PreserveSig] int Item(int index, out IMMDevice device);
		}

		[ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
		private interface IMMDevice
		{
			[PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, out IntPtr result);
			[PreserveSig] int OpenPropertyStore(int access, out IPropertyStore properties);
			[PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
			[PreserveSig] int GetState(out int state);
		}

		[ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
		private interface IPropertyStore
		{
			[PreserveSig] int GetCount(out int count);
			[PreserveSig] int GetAt(int index, out PropertyKey key);
			[PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
			[PreserveSig] int SetValue(ref PropertyKey key, ref PropVariant value);
			[PreserveSig] int Commit();
		}

		[DllImport("ole32.dll")]
		private static extern int PropVariantClear(ref PropVariant value);

		/// <summary>
		/// A sound device: the name to show and the id to open it by.
		/// </summary>
		public readonly struct Device
		{
			public readonly string Name, Id;

			public Device(string name, string id)
			{
				Name = name;
				Id = id;
			}
		}

		/// <summary>
		/// The active output devices (speakers, headphones). Empty if they can't be listed.
		/// </summary>
		public static IList<Device> Outputs()
		{
			return list(eRender);
		}

		/// <summary>
		/// The active input devices (microphones). Empty if they can't be listed.
		/// </summary>
		public static IList<Device> Inputs()
		{
			return list(eCapture);
		}

		/// <summary>
		/// The id of the output device with this name, or null if there is none.
		/// </summary>
		public static string OutputId(string name)
		{
			if (string.IsNullOrEmpty(name))
				return null;
			foreach (Device d in Outputs())
				if (string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase))
					return d.Id;
			return null;
		}

		private static IList<Device> list(int dataFlow)
		{
			List<Device> devices = new List<Device>();
			try
			{
				IMMDeviceEnumerator enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
				if (enumerator.EnumAudioEndpoints(dataFlow, DEVICE_STATE_ACTIVE, out IMMDeviceCollection collection) != 0)
					return devices;
				collection.GetCount(out int count);
				for (int i = 0; i < count; i++)
				{
					if (collection.Item(i, out IMMDevice device) != 0)
						continue;
					device.GetId(out string id);
					string name = id;
					if (device.OpenPropertyStore(STGM_READ, out IPropertyStore store) == 0)
					{
						PropertyKey key = friendlyNameKey;
						if (store.GetValue(ref key, out PropVariant value) == 0)
						{
							if (value.vt == VT_LPWSTR && value.pointer != IntPtr.Zero)
								name = Marshal.PtrToStringUni(value.pointer);
							PropVariantClear(ref value);
						}
					}
					if (id != null)
						devices.Add(new Device(name, id));
				}
			}
			catch (Exception e)
			{
				System.Diagnostics.Trace.WriteLine("Could not list sound devices: " + e.Message);
			}
			return devices;
		}
	}
}
