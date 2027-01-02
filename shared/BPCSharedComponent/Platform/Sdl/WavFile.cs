/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Platform layer added for the cross-platform port (2026).
*/
using System;
using System.IO;

namespace BPCSharedComponent.Platform.Sdl
{
	/// <summary>
	/// Reads a wave file into 16-bit samples. Handles PCM (8, 16, 24 and 32 bit), 32-bit float and
	/// WAVE_FORMAT_EXTENSIBLE files holding either; that covers the game's sounds.
	/// </summary>
	public sealed class WavFile
	{
		public int SampleRate { get; private set; }
		public int Channels { get; private set; }
		/// <summary>Interleaved 16-bit samples.</summary>
		public short[] Samples { get; private set; }

		public int Frames
		{
			get { return Samples.Length / Channels; }
		}

		public static WavFile Load(string fileName)
		{
			using (FileStream f = File.OpenRead(fileName))
				return Load(f, fileName);
		}

		public static WavFile Load(Stream stream, string name)
		{
			BinaryReader r = new BinaryReader(stream);
			if (new string(r.ReadChars(4)) != "RIFF")
				throw new InvalidDataException(name + " is not a wave file (no RIFF header).");
			r.ReadInt32();
			if (new string(r.ReadChars(4)) != "WAVE")
				throw new InvalidDataException(name + " is not a wave file (no WAVE tag).");
			int tag = 0, channels = 0, rate = 0, bits = 0, blockAlign = 0;
			byte[] data = null;
			while (stream.Position + 8 <= stream.Length)
			{
				string id = new string(r.ReadChars(4));
				int size = r.ReadInt32();
				long next = stream.Position + size + (size & 1);
				if (id == "fmt ")
				{
					tag = r.ReadUInt16();
					channels = r.ReadUInt16();
					rate = r.ReadInt32();
					r.ReadInt32(); // bytes per second
					blockAlign = r.ReadUInt16();
					bits = r.ReadUInt16();
					if (tag == 0xFFFE && size >= 40)
					{ // WAVE_FORMAT_EXTENSIBLE: the real tag starts the sub-format GUID.
						r.ReadUInt16(); // extra size
						r.ReadUInt16(); // valid bits
						r.ReadUInt32(); // channel mask
						tag = r.ReadUInt16();
					}
				}
				else if (id == "data")
				{
					long available = stream.Length - stream.Position;
					data = r.ReadBytes((int)Math.Min(size, available));
				}
				if (next > stream.Length)
					break;
				stream.Position = next;
			}
			if (data == null || channels == 0)
				throw new InvalidDataException(name + " has no format or data chunk.");
			short[] samples = convert(data, tag, bits, name);
			// Drop a trailing partial frame, if any.
			int whole = samples.Length - (samples.Length % channels);
			if (whole != samples.Length)
				Array.Resize(ref samples, whole);
			return new WavFile { SampleRate = rate, Channels = channels, Samples = samples };
		}

		private static short[] convert(byte[] data, int tag, int bits, string name)
		{
			if (tag == 1)
			{
				switch (bits)
				{
					case 8:
						{
							short[] s = new short[data.Length];
							for (int i = 0; i < s.Length; i++)
								s[i] = (short)((data[i] - 128) << 8);
							return s;
						}
					case 16:
						{
							short[] s = new short[data.Length / 2];
							Buffer.BlockCopy(data, 0, s, 0, s.Length * 2);
							return s;
						}
					case 24:
						{
							short[] s = new short[data.Length / 3];
							for (int i = 0; i < s.Length; i++)
								s[i] = (short)(data[i * 3 + 1] | (data[i * 3 + 2] << 8));
							return s;
						}
					case 32:
						{
							short[] s = new short[data.Length / 4];
							for (int i = 0; i < s.Length; i++)
								s[i] = (short)(BitConverter.ToInt32(data, i * 4) >> 16);
							return s;
						}
				}
			}
			else if (tag == 3 && bits == 32)
			{
				short[] s = new short[data.Length / 4];
				for (int i = 0; i < s.Length; i++)
				{
					float f = BitConverter.ToSingle(data, i * 4);
					s[i] = (short)Math.Clamp(f * 32767f, -32768f, 32767f);
				}
				return s;
			}
			throw new NotSupportedException(name + " uses wave format " + tag + " with " + bits + " bits per sample, which isn't supported.");
		}
	}
}
