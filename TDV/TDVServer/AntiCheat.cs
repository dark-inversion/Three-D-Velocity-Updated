/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*
* Changes (2026, security): New file. Cheap checks on the flight updates games send, without the server flying
* anything itself: impossible speed, jumping across the map, firing more than a plane carries or faster than
* possible, damage healing in mid-fight, updates for someone else's plane, and kill credit for a player who
* never fired. In "watch" mode (the default) it only logs; in "enforce" mode it also drops the bad data and
* kicks repeat offenders.
*/
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace TDVServer
{
	public enum AntiCheatMode
	{
		/// <summary>No checks.</summary>
		off,
		/// <summary>Log what looks like cheating, but change nothing. The default, until the limits are proven in real games.</summary>
		watch,
		/// <summary>Log it, drop the bad data, refuse false kill credit, and kick players who keep it up.</summary>
		enforce
	}

	/// <summary>One flight update (types 2 and 3), as far as the checks need it.</summary>
	public sealed class FlightUpdate
	{
		public string Id;
		public int? Damage;
		public float? X, Y, Z, Speed;
		public bool? OnRunway;
		/// <summary>Lock targets registered in this update, in order.</summary>
		public List<string> Locks = new List<string>();
		/// <summary>Weapons fired in this update (weapon type numbers), in order.</summary>
		public List<byte> Fired = new List<byte>();

		// Field and action numbers, as in the game's Client.Fields and Aircraft.Action.
		private const byte damageField = 1, directionField = 2, xField = 3, yField = 4, zField = 5, speedField = 6,
			throttleField = 7, runwayField = 8, afterburnerField = 9, cloakField = 10;
		private const byte registerLockAction = 15, fireWeaponAction = 16;

		/// <summary>Reads an update: sbyte type, uint size, string id, ushort field count, fields, short action count, actions.</summary>
		public static FlightUpdate Parse(byte[] update)
		{
			using (BinaryReader r = new BinaryReader(new MemoryStream(update))) {
				r.ReadSByte();
				r.ReadUInt32();
				FlightUpdate u = new FlightUpdate { Id = r.ReadString() };
				int fields = r.ReadUInt16();
				for (int i = 0; i < fields; i++) {
					byte field = r.ReadByte();
					switch (field) {
						case damageField: u.Damage = r.ReadInt32(); break;
						case directionField: r.ReadInt32(); break;
						case xField: u.X = r.ReadSingle(); break;
						case yField: u.Y = r.ReadSingle(); break;
						case zField: u.Z = r.ReadSingle(); break;
						case speedField: u.Speed = r.ReadSingle(); break;
						case throttleField: r.ReadInt32(); break;
						case runwayField: u.OnRunway = r.ReadBoolean(); break;
						case afterburnerField: r.ReadBoolean(); break;
						case cloakField: r.ReadBoolean(); break;
						default: throw new InvalidDataException("Unknown field " + field + ".");
					}
				}
				if (r.BaseStream.Position >= r.BaseStream.Length)
					return u;
				int actions = r.ReadInt16();
				for (int i = 0; i < actions; i++) {
					byte action = r.ReadByte();
					if (action == registerLockAction)
						u.Locks.Add(r.ReadString());
					else if (action == fireWeaponAction) {
						u.Fired.Add(r.ReadByte());
						r.ReadString(); // the new projectile's id
					}
				}
				return u;
			}
		}
	}

	/// <summary>
	/// The checks for one game. Called on that game's thread only.
	/// </summary>
	public sealed class AntiCheat
	{
		public static AntiCheatMode Mode = AntiCheatMode.watch;

		/// <summary>Faster than any plane in the game can fly, with room to spare (miles per hour).</summary>
		public const float MaxSpeedMph = 3000f;
		/// <summary>How far behind updates can bunch up on a slow connection, so a burst isn't mistaken for a jump.</summary>
		public static readonly TimeSpan LagAllowance = TimeSpan.FromSeconds(3);
		/// <summary>Weapons fired per second that no game sends, even strafing with the guns.</summary>
		public const int MaxShotsPerSecond = 15;
		/// <summary>How long after firing at someone a player can still be credited with shooting them down.</summary>
		public static readonly TimeSpan KillCreditWindow = TimeSpan.FromSeconds(120);
		/// <summary>Problems in StrikeWindow before an enforcing server kicks the player.</summary>
		public const int MaxStrikes = 10;
		public static readonly TimeSpan StrikeWindow = TimeSpan.FromMinutes(2);

		/// <summary>The most of each weapon a plane carries between landings (weapon type number -> count), with room to spare.
		/// Guns aren't counted: one fire action is a burst, and planes carry thousands of rounds.</summary>
		private static readonly Dictionary<byte, int> carried = new Dictionary<byte, int> {
			{ 1, 8 },   // missiles
			{ 2, 20 },  // laser cannon
			{ 3, 10 },  // cruise missiles (4, plus extras from add-ons)
			{ 7, 10 },  // missile interceptors (2, plus extras)
		};
		private const byte guns = 0;

		private sealed class Track
		{
			public bool hasPosition;
			public float x, y, z;
			public DateTime at;
			public int? damage;
			public bool onRunway;
			public readonly Dictionary<byte, int> fired = new Dictionary<byte, int>();
			public readonly Queue<DateTime> recentShots = new Queue<DateTime>();
			public string lockId;
			/// <summary>When this object last fired at each target id (or at anyone with the guns, under "").</summary>
			public readonly Dictionary<string, DateTime> firedAt = new Dictionary<string, DateTime>();
		}

		private readonly Dictionary<string, Track> tracks = new Dictionary<string, Track>();
		private readonly Dictionary<string, Queue<DateTime>> strikes = new Dictionary<string, Queue<DateTime>>();
		private readonly Dictionary<string, DateTime> lastLogged = new Dictionary<string, DateTime>();

		/// <summary>
		/// Checks one flight update. Returns false if it should be dropped (only when enforcing).
		/// ownsObject: the id is the sender's own plane or a bot they fly.
		/// </summary>
		public bool CheckUpdate(Player sender, FlightUpdate u, bool ownsObject, DateTime now)
		{
			if (Mode == AntiCheatMode.off)
				return true;
			if (!ownsObject) {
				report(sender, "sent an update for a plane that isn't theirs (" + u.Id + ")");
				return Mode != AntiCheatMode.enforce;
			}
			bool drop = false;
			Track t;
			if (!tracks.TryGetValue(u.Id, out t))
				tracks[u.Id] = t = new Track();

			if (u.Speed.HasValue && (u.Speed.Value > MaxSpeedMph || float.IsNaN(u.Speed.Value) || float.IsInfinity(u.Speed.Value))) {
				report(sender, "reported a speed of " + Math.Round(u.Speed.Value) + " miles per hour");
				drop = true;
			}

			// A plane comes back to life (or is repaired on landing) with more damage points; anything else that
			// raises them mid-flight is healing that shouldn't happen.
			bool respawnedOrLanded = (t.damage.HasValue && t.damage.Value <= 0) || t.onRunway || (u.OnRunway ?? false);
			if (u.Damage.HasValue) {
				if (t.damage.HasValue && u.Damage.Value > t.damage.Value && !respawnedOrLanded)
					report(sender, "had their damage points go up from " + t.damage.Value + " to " + u.Damage.Value + " in mid-flight");
				if (respawnedOrLanded && u.Damage.Value > (t.damage ?? 0)) {
					// New life or repaired: start counting weapons and position afresh.
					t.fired.Clear();
					t.hasPosition = false;
				}
				t.damage = u.Damage.Value;
			}
			if (u.OnRunway.HasValue) {
				if (u.OnRunway.Value)
					t.fired.Clear(); // Landed: rearmed.
				if (u.OnRunway.Value != t.onRunway)
					t.hasPosition = false; // Taking off or landing can move the plane to the runway.
				t.onRunway = u.OnRunway.Value;
			}

			if (u.X.HasValue && u.Y.HasValue && u.Z.HasValue) {
				if (t.hasPosition) {
					double miles = Math.Sqrt(Math.Pow(u.X.Value - t.x, 2) + Math.Pow(u.Y.Value - t.y, 2) + Math.Pow((u.Z.Value - t.z) / 5280.0, 2));
					double allowed = MaxSpeedMph * ((now - t.at) + LagAllowance).TotalHours;
					if (miles > allowed)
						report(sender, String.Format("jumped {0:0.0} miles in {1:0.0} seconds", miles, (now - t.at).TotalSeconds));
				}
				t.hasPosition = true;
				t.x = u.X.Value;
				t.y = u.Y.Value;
				t.z = u.Z.Value;
				t.at = now;
			}

			foreach (string lockId in u.Locks)
				t.lockId = lockId;
			foreach (byte weapon in u.Fired) {
				while (t.recentShots.Count > 0 && now - t.recentShots.Peek() > TimeSpan.FromSeconds(1))
					t.recentShots.Dequeue();
				t.recentShots.Enqueue(now);
				if (t.recentShots.Count > MaxShotsPerSecond) {
					report(sender, "fired more than " + MaxShotsPerSecond + " times in a second");
					drop = true;
				}
				int count;
				t.fired.TryGetValue(weapon, out count);
				t.fired[weapon] = ++count;
				int limit;
				if (carried.TryGetValue(weapon, out limit) && count > limit) {
					report(sender, "fired weapon " + weapon + " " + count + " times, more than a plane carries (" + limit + ")");
					drop = true;
				}
				t.firedAt[t.lockId ?? ""] = now;
				if (weapon == guns)
					t.firedAt[""] = now;
			}
			return !(drop && Mode == AntiCheatMode.enforce);
		}

		/// <summary>
		/// Checks a "I was shot down by winner" report. Returns false if the credit should be refused (only when enforcing).
		/// The winner (or a bot they fly) must have fired at the loser, or fired the guns, recently.
		/// </summary>
		public bool AllowKillCredit(Player loser, Player winner, IEnumerable<string> winnerObjects, DateTime now)
		{
			if (Mode == AntiCheatMode.off)
				return true;
			foreach (string id in winnerObjects) {
				Track t;
				if (!tracks.TryGetValue(id, out t))
					continue;
				DateTime when;
				if ((t.firedAt.TryGetValue(loser.tag, out when) || t.firedAt.TryGetValue("", out when)) && now - when <= KillCreditWindow)
					return true;
			}
			report(loser, "said " + winner.name + " shot them down, but " + winner.name + " hadn't fired at them");
			return Mode != AntiCheatMode.enforce;
		}

		/// <summary>True once an enforcing server should kick this player for repeated problems.</summary>
		public bool ShouldKick(Player p)
		{
			if (Mode != AntiCheatMode.enforce)
				return false;
			Queue<DateTime> q;
			return strikes.TryGetValue(p.tag, out q) && q.Count >= MaxStrikes;
		}

		/// <summary>Forgets a plane (it left the game or was removed).</summary>
		public void Forget(string id)
		{
			tracks.Remove(id);
			strikes.Remove(id);
		}

		private void report(Player p, string what)
		{
			DateTime now = DateTime.UtcNow;
			Queue<DateTime> q;
			if (!strikes.TryGetValue(p.tag, out q))
				strikes[p.tag] = q = new Queue<DateTime>();
			while (q.Count > 0 && now - q.Peek() > StrikeWindow)
				q.Dequeue();
			q.Enqueue(now);
			Suspects.Add(p.name, what);
			// Log each kind of problem at most every 30 seconds per player, so a cheater can't flood the log.
			string key = p.tag + "|" + what.Split(' ')[0] + what.Split(' ').ElementAtOrDefault(1);
			DateTime last;
			if (lastLogged.TryGetValue(key, out last) && now - last < TimeSpan.FromSeconds(30))
				return;
			lastLogged[key] = now;
			Server.output(LoggingLevels.info, "Anti-cheat (" + Mode + "): " + p.name + " " + what + ".");
		}
	}

	/// <summary>
	/// A short summary of suspected cheating since the server started, for the "suspects" command. Thread-safe.
	/// </summary>
	public static class Suspects
	{
		private static readonly object sync = new object();
		private static readonly Dictionary<string, Dictionary<string, int>> counts = new Dictionary<string, Dictionary<string, int>>(StringComparer.OrdinalIgnoreCase);
		private static readonly Dictionary<string, string> lastExample = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

		public static void Add(string player, string what)
		{
			// Group by the start of the description ("jumped", "fired weapon 1", ...), keeping one full example.
			string[] words = what.Split(' ');
			string kind = words.Length >= 2 && (words[0] == "fired" || words[0] == "had" || words[0] == "sent") ? words[0] + " " + words[1] : words[0];
			lock (sync) {
				Dictionary<string, int> mine;
				if (!counts.TryGetValue(player, out mine))
					counts[player] = mine = new Dictionary<string, int>();
				int n;
				mine.TryGetValue(kind, out n);
				mine[kind] = n + 1;
				lastExample[player] = what;
			}
		}

		public static List<string> Describe()
		{
			lock (sync) {
				if (counts.Count == 0)
					return new List<string> { "Nothing suspicious has been seen since the server started (anti-cheat is " + AntiCheat.Mode + ")." };
				List<string> lines = new List<string> { "Anti-cheat is " + AntiCheat.Mode + ". Suspected since the server started:" };
				foreach (var player in counts.OrderByDescending(c => c.Value.Values.Sum()))
					lines.Add("  " + player.Key + ": " + String.Join(", ", player.Value.Select(k => k.Key + " x" + k.Value))
						+ ". Latest: " + lastExample[player.Key] + ".");
				return lines;
			}
		}

		public static void Clear()
		{
			lock (sync) {
				counts.Clear();
				lastExample.Clear();
			}
		}
	}
}
