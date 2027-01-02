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

namespace BPCSharedComponent.Platform
{
	/// <summary>
	/// What a <see cref="SoundCache{T}"/> keeps for one sound file.
	/// </summary>
	public interface ICachedSound
	{
		/// <summary>How much memory it takes.</summary>
		long Bytes { get; }

		/// <summary>Gives that memory back. Called once, when no sound uses it any more.</summary>
		void Free();
	}

	/// <summary>How much memory sound files may take. See <see cref="SoundCache{T}"/>.</summary>
	public static class SoundMemory
	{
		/// <summary>
		/// The most memory, in bytes, that sound files nothing is using may take. Files in use come on top of it, as they
		/// always did. The Android version lowers it, because the phone closes apps that take a lot.
		/// Set it before the sound device is opened.
		/// </summary>
		public static long IdleLimit = 200L * 1024 * 1024;
	}

	/// <summary>
	/// The sound files in memory, each shared by every sound loaded from it. A file nothing uses any more stays, up to
	/// <see cref="SoundMemory.IdleLimit"/>, so the next missile or hit doesn't read it from disk again in the middle of a
	/// fight. Past the limit the files unused for longest go first.
	/// </summary>
	/// <typeparam name="T">The form the audio backend plays a file in.</typeparam>
	public sealed class SoundCache<T> where T : class, ICachedSound
	{
		private sealed class Entry
		{
			public string Key;
			public T Sound;
			public int References;
			/// <summary>Its place in the list of unused files while References is 0.</summary>
			public LinkedListNode<Entry> Node;
		}

		private readonly Func<string, T> load;
		private readonly long idleLimit;
		// Guards everything below. Never held while reading a file.
		private readonly object sync = new object();
		private readonly Dictionary<string, Entry> files =
			new Dictionary<string, Entry>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
		private readonly Dictionary<T, Entry> entries = new Dictionary<T, Entry>();
		// The files nothing is using, least recently used first, and how much memory they take.
		private readonly LinkedList<Entry> idle = new LinkedList<Entry>();
		private long idleBytes;

		/// <param name="load">Reads a file. May be called on several threads at once.</param>
		public SoundCache(Func<string, T> load)
		{
			this.load = load;
			idleLimit = SoundMemory.IdleLimit;
		}

		/// <summary>How much memory the files nothing is using take now, in bytes.</summary>
		public long IdleBytes
		{
			get
			{
				lock (sync)
					return idleBytes;
			}
		}

		/// <summary>
		/// Gives a file's sound, reading it only if it isn't in memory. Each call must be matched by one <see cref="Release"/>.
		/// </summary>
		public T Acquire(string fileName)
		{
			string key = Path.GetFullPath(fileName);
			lock (sync)
			{
				if (files.TryGetValue(key, out Entry cached))
					return use(cached).Sound;
			}
			// Read outside the lock, so one slow read doesn't hold up every other sound being loaded.
			T loaded = load(fileName);
			lock (sync)
			{
				// Another thread may have read the same file in the meantime; then its copy is the one to share.
				if (!files.TryGetValue(key, out Entry entry))
				{
					entry = new Entry { Key = key, Sound = loaded, References = 1 };
					entry.Node = new LinkedListNode<Entry>(entry);
					files.Add(key, entry);
					entries.Add(loaded, entry);
					return loaded;
				}
				loaded.Free();
				return use(entry).Sound;
			}
		}

		private Entry use(Entry entry)
		{
			if (entry.References++ == 0)
			{
				idle.Remove(entry.Node);
				idleBytes -= entry.Sound.Bytes;
			}
			return entry;
		}

		/// <summary>
		/// One sound is done with its file, and no longer plays from it.
		/// </summary>
		public void Release(T sound)
		{
			lock (sync)
			{
				Entry entry = entries[sound];
				if (--entry.References > 0)
					return;
				idle.AddLast(entry.Node);
				idleBytes += sound.Bytes;
				trim(idleLimit);
			}
		}

		/// <summary>
		/// Reads files that will be needed soon, most important first, as far as they fit the limit. Unused files from
		/// before make room for them.
		/// </summary>
		public void Preload(IEnumerable<string> fileNames)
		{
			long total = 0;
			foreach (string fileName in fileNames)
			{
				T sound;
				try
				{
					sound = Acquire(fileName);
				}
				catch (Exception e)
				{
					// Whatever is wrong with the file is reported when the game really needs it.
					System.Diagnostics.Trace.WriteLine("Could not load " + fileName + " ahead: " + e.Message);
					continue;
				}
				total += sound.Bytes;
				bool full = total > idleLimit;
				Release(sound);
				if (full)
					return;
			}
		}

		/// <summary>Frees every file nothing is using, when the system is short of memory.</summary>
		public void FreeIdle()
		{
			lock (sync)
				trim(0);
		}

		private void trim(long limit)
		{
			while (idleBytes > limit)
			{
				Entry oldest = idle.First.Value;
				idle.RemoveFirst();
				idleBytes -= oldest.Sound.Bytes;
				files.Remove(oldest.Key);
				entries.Remove(oldest.Sound);
				oldest.Sound.Free();
			}
		}
	}
}
