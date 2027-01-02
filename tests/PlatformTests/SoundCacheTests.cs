/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
* Added in 2027.
*/
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using BPCSharedComponent.Platform;
using BPCSharedComponent.Platform.Sdl;

internal static partial class Program
{
	private sealed class FakeSound : ICachedSound
	{
		public string Name;
		public int Freed;

		public long Bytes
		{
			get { return 10; }
		}

		public void Free()
		{
			System.Threading.Interlocked.Increment(ref Freed);
		}
	}

	/// <summary>Sound files stay in memory for the next sound, up to a limit, so a fight doesn't keep reading them.</summary>
	private static void soundCache()
	{
		Console.WriteLine("Sounds kept in memory:");
		long limit = SoundMemory.IdleLimit;
		List<string> reads = new List<string>();
		List<FakeSound> made = new List<FakeSound>();
		FakeSound read(string name)
		{
			if (name == "missing")
				throw new FileNotFoundException(name);
			FakeSound s = new FakeSound { Name = name };
			lock (made)
			{
				reads.Add(name);
				made.Add(s);
			}
			return s;
		}
		try
		{
			SoundMemory.IdleLimit = 30;
			SoundCache<FakeSound> cache = new SoundCache<FakeSound>(read);
			FakeSound a = cache.Acquire("a");
			check("two sounds share a file", cache.Acquire("a") == a && reads.Count == 1);
			cache.Release(a);
			check("a file in use isn't counted as unused", cache.IdleBytes, 0);
			cache.Release(a);
			check("an unused file stays", a.Freed == 0 && cache.IdleBytes == 10);
			check("and isn't read again", cache.Acquire("a") == a && reads.Count == 1 && cache.IdleBytes == 0);
			foreach (string name in new[] { "b", "c", "d", "e" })
				cache.Release(cache.Acquire(name));
			check("past the limit the longest unused goes", string.Join(" ", made.Where(s => s.Freed > 0).Select(s => s.Name)) == "b" && cache.IdleBytes == 30);
			check("a file in use never goes", a.Freed == 0);
			cache.Release(cache.Acquire("c"));
			cache.Release(a);
			check("using a file again keeps it longer", string.Join(" ", made.Where(s => s.Freed > 0).Select(s => s.Name)) == "b d");
			reads.Clear();
			cache.Preload(new[] { "v", "missing", "w", "x", "y", "z" });
			check("loading ahead stops at the limit and survives a bad file", cache.IdleBytes == 30 && !reads.Contains("z"));
			cache.FreeIdle();
			check("unused files can be given back", cache.IdleBytes == 0 && a.Freed == 1);

			Parallel.For(0, 20000, i => cache.Release(cache.Acquire("f" + i % 7)));
			cache.FreeIdle();
			check("used from many threads, every file is freed exactly once", made.All(s => s.Freed == 1) && cache.IdleBytes == 0);
		}
		finally
		{
			SoundMemory.IdleLimit = limit;
		}

		// The real thing: a sound played from a file that was already unloaded once sounds the same.
		string file = Path.Combine(Path.GetTempPath(), "tdv-cache-" + Guid.NewGuid() + ".wav");
		OpenAlBackend b = new OpenAlBackend(rate);
		try
		{
			using (BinaryWriter w = new BinaryWriter(File.Create(file)))
			{
				w.Write("RIFF".ToCharArray()); w.Write(36 + rate * 4); w.Write("WAVE".ToCharArray());
				w.Write("fmt ".ToCharArray()); w.Write(16); w.Write((short)1); w.Write((short)2); w.Write(rate);
				w.Write(rate * 4); w.Write((short)4); w.Write((short)16);
				w.Write("data".ToCharArray()); w.Write(rate * 4);
				for (int f = 0; f < rate; f++)
				{
					w.Write((short)8192);
					w.Write((short)-16384);
				}
			}
			b.Initialize();
			b.Preload(new[] { file });
			File.Delete(file); // so it can only come from memory
			for (int i = 1; i <= 2; i++)
			{
				ISoundVoice v = b.LoadSound(file, AudioChannel.main, false);
				v.Play(true, false);
				(float left, float right) = measure(b);
				check("from memory, time " + i + ", left", left, 0.25f);
				check("from memory, time " + i + ", right", right, -0.5f);
				v.Dispose();
				measure(b);
			}
			b.FreeUnusedSounds();
		}
		finally
		{
			File.Delete(file);
			b.Dispose();
		}
	}
}
