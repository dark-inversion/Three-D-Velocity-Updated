/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*
* Added in 2026: jets unlocked for offline play, kept in jet_unlocks.tdv. No game state here, so the tests can use it.
*/
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace TDV
{
	/// <summary>
	/// The jets this player has unlocked for offline play (by finishing the story mission, or by unlocking them on a
	/// server). The file is signed for this user on this computer, so editing it, or copying someone else's, unlocks
	/// nothing: a file that doesn't check out counts as no unlocks. The game is open source, so this stops casual
	/// editing, not a programmer; online, only the server's own stats count.
	/// </summary>
	public sealed class JetUnlocks
	{
		private static readonly byte[] gameKey = Encoding.UTF8.GetBytes("3D Velocity jet unlocks, 2026: change nothing here");
		private readonly String path;
		private readonly String owner;
		private readonly HashSet<byte> ids = new HashSet<byte>();
		private readonly object gate = new object();

		/// <param name="path">The unlocks file.</param>
		/// <param name="owner">Who and where the file belongs to; null means this user on this computer.</param>
		public JetUnlocks(String path, String owner = null)
		{
			this.path = path;
			this.owner = owner ?? (Environment.UserName + "@" + Environment.MachineName);
			load();
		}

		/// <summary>True if the jet is open from the start or has been unlocked here.</summary>
		public bool has(Jet jet)
		{
			if (jet == null)
				return false;
			if (!jet.NeedsUnlock)
				return true;
			lock (gate)
				return ids.Contains(jet.Id);
		}

		/// <summary>Unlocks a jet and saves the file. Returns true if it wasn't unlocked before.</summary>
		public bool unlock(Jet jet)
		{
			if (jet == null || !jet.NeedsUnlock)
				return false;
			lock (gate)
			{
				if (!ids.Add(jet.Id))
					return false;
				save();
				return true;
			}
		}

		private String sign(String body)
		{
			using (HMACSHA256 h = new HMACSHA256(gameKey))
			{
				byte[] mac = h.ComputeHash(Encoding.UTF8.GetBytes(owner + "\n" + body));
				return Convert.ToBase64String(mac);
			}
		}

		private String body()
		{
			List<byte> sorted = new List<byte>(ids);
			sorted.Sort();
			return String.Join(",", sorted);
		}

		private void load()
		{
			lock (gate)
			{
				ids.Clear();
				try
				{
					if (!File.Exists(path))
						return;
					String[] lines = File.ReadAllLines(path);
					if (lines.Length < 2 || sign(lines[0]) != lines[1].Trim())
						return; // edited or copied: no unlocks
					foreach (String part in lines[0].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
					{
						byte id;
						if (byte.TryParse(part.Trim(), out id))
							ids.Add(id);
					}
				}
				catch (Exception)
				{
					ids.Clear();
				}
			}
		}

		private void save()
		{
			try
			{
				String b = body();
				String tmp = path + ".tmp";
				File.WriteAllLines(tmp, new[] { b, sign(b) });
				File.Move(tmp, path, true);
			}
			catch (Exception)
			{
				// Not being able to save an unlock shouldn't stop the game; it's still unlocked until the game closes.
			}
		}
	}
}
