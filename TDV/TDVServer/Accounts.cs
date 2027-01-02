/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*
* Changes (2026): New file. Player accounts (call sign + password), saved stats, leaderboards and bans.
* Everything is kept in players.json and bans.json in the server's data directory.
* Changes (2026): Saves are forced to disk, keep the previous copy as a .bak file that is used if the main file is
* damaged, and never run two at once. Admins can be made and removed from the server window.
* Changes (2026): accounts can be listed and deleted from the server window.
* Changes (2026, call signs): players can change their call sign and keep their account; the old one stays theirs.
* Changes (2026, mutes): every account has an id that never changes, so other players' mutes last when the call sign changes.
*/
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TDVServer
{
	/// <summary>
	/// A player's stats. For registered call signs this is the saved account; guests get one that is never saved.
	/// Read and change it only under Accounts.Lock.
	/// </summary>
	public sealed class PlayerRecord
	{
		public string Name { get; set; }
		/// <summary>
		/// Says which account this is, whatever its call sign: random, never changed, and safe to tell other players,
		/// whose games keep it with their mutes. Null for guests.
		/// </summary>
		[System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
		public string Id { get; set; }
		/// <summary>
		/// Call signs this account had before, oldest first, or null. They stay the account's: nobody else can take
		/// them, and logging on with one still works, so the player's other computers aren't locked out.
		/// </summary>
		[System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
		public List<string> FormerNames { get; set; }
		/// <summary>When the call sign was changed since the server started, for the limit on changes. Never saved.</summary>
		internal readonly List<DateTime> renameTimes = new List<DateTime>();
		/// <summary>PBKDF2-SHA256 hash, base64. Null means the password was reset: the next password used sets it.</summary>
		public string PasswordHash { get; set; }
		public string PasswordSalt { get; set; }
		public int PasswordIterations { get; set; }
		public bool Admin { get; set; }
		/// <summary>True while the password is a one-time code from an admin's reset, until the player picks their own.</summary>
		public bool TemporaryPassword { get; set; }
		public DateTime Created { get; set; }
		public DateTime LastSeen { get; set; }
		public int Kills { get; set; }
		public int Deaths { get; set; }
		public int MatchesWon { get; set; }
		public int MatchesLost { get; set; }
		public int Valor { get; set; }
		public long SecondsPlayed { get; set; }

		/// <summary>True for guests, whose stats last only until they log off.</summary>
		[System.Text.Json.Serialization.JsonIgnore]
		public bool Guest { get; set; }

		public double KillDeathRatio
		{
			get { return Deaths == 0 ? Kills : Kills / (double)Deaths; }
		}
	}

	public sealed class BanRecord
	{
		public string Id { get; set; }
		/// <summary>Banned call sign (any case), or null.</summary>
		public string Name { get; set; }
		/// <summary>Banned IP address, or null.</summary>
		public string Ip { get; set; }
		public string Reason { get; set; }
		public string BannedBy { get; set; }
		public DateTime Created { get; set; }
		/// <summary>Null means the ban never ends.</summary>
		public DateTime? Expires { get; set; }

		public bool IsActive(DateTime now)
		{
			return Expires == null || Expires.Value > now;
		}
	}

	public enum LoginOutcome
	{
		/// <summary>Logged in to an existing account.</summary>
		account,
		/// <summary>A new account was registered with the password given.</summary>
		registered,
		/// <summary>No password given and the call sign is not registered.</summary>
		guest,
		refused
	}

	public static class Accounts
	{
		public static readonly object Lock = new object();
		/// <summary>Held for a whole save, so an older copy can never be written over a newer one.</summary>
		private static readonly object saveLock = new object();
		private const int Iterations = 100000;
		public const int MaxNameLength = 24;
		/// <summary>The shortest password for a new account or a changed password. Older accounts keep working.</summary>
		public const int MinPasswordLength = 6;
		/// <summary>Password checks that may run at once. Each takes tens of milliseconds of processor time on purpose.</summary>
		private static readonly System.Threading.SemaphoreSlim hashing = new System.Threading.SemaphoreSlim(Math.Max(2, Environment.ProcessorCount));

		private static Dictionary<string, PlayerRecord> players = new Dictionary<string, PlayerRecord>(StringComparer.OrdinalIgnoreCase);
		/// <summary>Call signs that accounts had before, and whose they are.</summary>
		private static Dictionary<string, PlayerRecord> formerNames = new Dictionary<string, PlayerRecord>(StringComparer.OrdinalIgnoreCase);
		private static List<BanRecord> bans = new List<BanRecord>();
		private static HashSet<string> configAdmins = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		/// <summary>
		/// The admins option as written. configAdmins differs: it leaves out names that don't count yet, and follows
		/// an admin who changes their call sign.
		/// </summary>
		private static HashSet<string> adminsOption = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		private static string dataDir = ".";
		private static bool dirty;
		private static readonly JsonSerializerOptions jsonOptions = new JsonSerializerOptions { WriteIndented = true };

		/// <summary>Names from the admins option that weren't registered when the server started, so aren't admins.</summary>
		public static IReadOnlyList<string> PendingConfigAdmins { get { lock (Lock) return pendingConfigAdmins.ToList(); } }
		private static List<string> pendingConfigAdmins = new List<string>();

		public static string PlayersPath { get { return Path.Combine(dataDir, "players.json"); } }
		public static string BansPath { get { return Path.Combine(dataDir, "bans.json"); } }
		/// <summary>The folder players.json and the other saved files are in.</summary>
		public static string DataDir { get { return dataDir; } }

		/// <summary>Set by Load() when a damaged file was replaced by its backup; the server logs it.</summary>
		public static string LoadWarning { get; private set; }

		/// <summary>
		/// Loads saved accounts and bans. Call names listed in admins are admins once they have registered.
		/// </summary>
		public static void Load(string directory, IEnumerable<string> admins)
		{
			lock (Lock)
			{
				dataDir = directory;
				configAdmins = new HashSet<string>(admins ?? new string[0], StringComparer.OrdinalIgnoreCase);
				adminsOption = new HashSet<string>(configAdmins, StringComparer.OrdinalIgnoreCase);
				players = new Dictionary<string, PlayerRecord>(StringComparer.OrdinalIgnoreCase);
				formerNames = new Dictionary<string, PlayerRecord>(StringComparer.OrdinalIgnoreCase);
				pendingConfigAdmins = new List<string>();
				List<string> warnings = new List<string>();
				bool restored;
				foreach (PlayerRecord p in readList<PlayerRecord>(PlayersPath, warnings, out restored))
					if (p != null && !String.IsNullOrWhiteSpace(p.Name))
						players[p.Name] = p;
				foreach (PlayerRecord p in players.Values)
					foreach (string former in p.FormerNames ?? new List<string>())
						if (!String.IsNullOrWhiteSpace(former))
							formerNames.TryAdd(former, p);
				bool bansRestored;
				bans = readList<BanRecord>(BansPath, warnings, out bansRestored);
				// An admin listed in the config only counts once their call sign is registered when the server starts.
				// Otherwise whoever registered that call sign first, anyone at all, would become an admin.
				foreach (string name in configAdmins.ToList())
					if (!players.ContainsKey(name))
					{
						configAdmins.Remove(name);
						PlayerRecord renamed;
						if (formerNames.TryGetValue(name, out renamed))
							configAdmins.Add(renamed.Name); // An admin who has changed their call sign since.
						else
							pendingConfigAdmins.Add(name);
					}
				LoadWarning = warnings.Count == 0 ? null : String.Join(" ", warnings);
				// Write a good copy back straight away if a backup had to be used.
				dirty = restored || bansRestored;
				// Accounts from before they had ids, or a copied entry in a file edited by hand.
				HashSet<string> ids = new HashSet<string>();
				foreach (PlayerRecord p in players.Values)
					if (String.IsNullOrWhiteSpace(p.Id) || !ids.Add(p.Id))
					{
						p.Id = newId();
						ids.Add(p.Id);
						dirty = true;
					}
			}
		}

		private static string newId()
		{
			return Guid.NewGuid().ToString("N");
		}

		/// <summary>Those of the ids that belong to accounts on this server.</summary>
		public static List<string> KnownIds(IEnumerable<string> ids)
		{
			HashSet<string> wanted = new HashSet<string>(ids);
			if (wanted.Count == 0)
				return new List<string>();
			lock (Lock)
				return players.Values.Where(p => wanted.Contains(p.Id)).Select(p => p.Id).ToList();
		}

		public static int Count
		{
			get { lock (Lock) return players.Count; }
		}

		/// <summary>Marks the saved data as changed so the next Save() writes it.</summary>
		public static void MarkDirty()
		{
			lock (Lock)
				dirty = true;
		}

		/// <summary>
		/// Writes players.json and bans.json if anything changed. Files are written to a temporary name first,
		/// so a crash or full disk never leaves half a file behind.
		/// </summary>
		public static void Save()
		{
			lock (saveLock)
				saveLocked();
		}

		private static void saveLocked()
		{
			string playersJson, bansJson;
			lock (Lock)
			{
				if (!dirty)
					return;
				DateTime now = DateTime.UtcNow;
				bans.RemoveAll(b => !b.IsActive(now));
				playersJson = JsonSerializer.Serialize(players.Values.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList(), jsonOptions);
				bansJson = JsonSerializer.Serialize(bans, jsonOptions);
				dirty = false;
			}
			try
			{
				writeAtomically(PlayersPath, playersJson);
				writeAtomically(BansPath, bansJson);
			}
			catch (Exception e)
			{
				MarkDirty(); // Try again next time.
				Server.output(LoggingLevels.error, "Could not save players and bans: " + e.Message);
			}
		}

		/// <summary>
		/// Reads a saved list. If the file is missing or damaged (for example left empty by a crash or power cut
		/// before it reached the disk) the .bak copy from the save before is used instead, and the damaged file is
		/// kept aside. Throws if neither can be read, so the server never starts empty and saves over real data.
		/// </summary>
		private static List<T> readList<T>(string path, List<string> warnings, out bool restored)
		{
			restored = false;
			string backup = path + ".bak";
			Exception problem = null;
			if (File.Exists(path))
			{
				try
				{
					return parseList<T>(path);
				}
				catch (Exception e) when (e is JsonException || e is IOException || e is NotSupportedException)
				{
					problem = e;
				}
			}
			if (!File.Exists(backup))
			{
				if (problem != null)
					throw new IOException(Path.GetFileName(path) + " is damaged (" + problem.Message + ") and there is no "
						+ Path.GetFileName(backup) + " to restore from.", problem);
				return new List<T>();
			}
			List<T> list = parseList<T>(backup); // Throws if the backup is damaged too.
			string name = Path.GetFileName(path);
			if (problem != null)
			{
				string aside = path + ".damaged-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
				File.Move(path, aside, true);
				warnings.Add(name + " was damaged (" + problem.Message + "), so it was moved to " + Path.GetFileName(aside)
					+ " and the previous save in " + Path.GetFileName(backup) + " was used instead.");
			}
			else
			{
				warnings.Add(name + " was missing, so the previous save in " + Path.GetFileName(backup) + " was used instead.");
			}
			restored = true;
			return list;
		}

		internal static List<T> parseList<T>(string path)
		{
			string text = File.ReadAllText(path);
			if (text.Trim('\0', ' ', '\t', '\r', '\n', '\uFEFF').Length == 0)
				throw new JsonException("the file is empty");
			List<T> list = JsonSerializer.Deserialize<List<T>>(text, jsonOptions);
			if (list == null)
				throw new JsonException("the file holds no list");
			return list;
		}

		/// <summary>
		/// Replaces a file so that a crash at any moment leaves either the old or the new contents, both forced onto
		/// the disk, and the old contents are kept as a .bak file.
		/// </summary>
		internal static void writeAtomically(string path, string text)
		{
			writeAtomically(path, new UTF8Encoding(false).GetBytes(text));
		}

		/// <summary>The same for a file that isn't text, such as the server's settings file.</summary>
		internal static void writeAtomically(string path, byte[] bytes)
		{
			string temp = path + ".tmp";
			using (FileStream stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
			{
				stream.Write(bytes, 0, bytes.Length);
				stream.Flush(true); // Make sure it is on the disk, not just in the system's write cache.
			}
			if (File.Exists(path))
				File.Copy(path, path + ".bak", true);
			File.Move(temp, path, true);
		}

		/// <summary>The account with this call sign, now or before, or null. Call under Lock.</summary>
		private static PlayerRecord lookup(string name)
		{
			PlayerRecord p;
			name = name.Trim();
			return players.TryGetValue(name, out p) || formerNames.TryGetValue(name, out p) ? p : null;
		}

		/// <summary>Trims a call sign and checks it is usable. Returns null if it is fine, or the reason it isn't.</summary>
		public static string CheckName(string name)
		{
			if (String.IsNullOrWhiteSpace(name))
				return "Please enter a call sign.";
			if (name.Length > MaxNameLength)
				return "Call signs can be at most " + MaxNameLength + " characters long.";
			foreach (char c in name)
				if (Char.IsControl(c))
					return "Call signs can't contain control characters.";
			return null;
		}

		/// <summary>
		/// Checks a login. A registered call sign needs its password. An unregistered one with a password is
		/// registered with it; with no password the player is a guest whose stats are not saved.
		/// </summary>
		/// <param name="message">Why the login was refused, or a note for the player (for example "registered").</param>
		public static LoginOutcome Login(string name, string password, string ip, bool allowGuests, out PlayerRecord record, out string message)
		{
			record = null;
			message = null;
			password = password ?? "";
			PlayerRecord existing;
			string salt, hash;
			int iterations;
			lock (Lock)
			{
				existing = lookup(name);
				// Logging on with a former call sign doesn't get round a ban on the current one.
				BanRecord ban = findBan(name, ip) ?? (existing == null ? null : findBan(existing.Name, ip));
				if (ban != null)
				{
					message = describeBanForPlayer(ban);
					return LoginOutcome.refused;
				}
				salt = existing?.PasswordSalt;
				hash = existing?.PasswordHash;
				iterations = existing?.PasswordIterations ?? 0;
			}
			if (existing != null)
			{
				bool legacyReset = hash == null;
				// The call sign to say: for a former one, as typed, so nobody learns the new one without the password.
				string shown = String.Equals(name, existing.Name, StringComparison.OrdinalIgnoreCase) ? existing.Name : name;
				if (legacyReset)
				{
					// Reset by an older server, which left no code: whatever the player types now becomes the new password.
					if (password.Length < MinPasswordLength)
					{
						message = "The password for " + shown + " was reset. Log in with a new password of at least " + MinPasswordLength + " characters to set it.";
						return LoginOutcome.refused;
					}
				}
				else if (password.Length == 0)
				{
					message = "The call sign " + shown + " is registered. Enter its password to log in, or pick another call sign to play as a guest.";
					return LoginOutcome.refused;
				}
				else
				{
					string wait = Limits.CheckPasswordAllowed(existing.Name, ip, shown);
					if (wait != null)
					{
						message = wait;
						return LoginOutcome.refused;
					}
					// The check is slow on purpose, so it runs outside the lock: one player's login mustn't hold up
					// everyone's stats, or every other login.
					if (!checkPassword(salt, hash, iterations, password))
					{
						Limits.PasswordFailed(existing.Name, ip);
						message = "Wrong password for " + shown + ". If that isn't your call sign, it's already taken, so please pick another.";
						return LoginOutcome.refused;
					}
					Limits.PasswordAccepted(existing.Name, ip);
				}
				string newHash = null, newSalt = null;
				if (legacyReset)
					hashPassword(password, out newSalt, out newHash);
				lock (Lock)
				{
					if (legacyReset)
					{
						if (existing.PasswordHash != null)
						{
							message = "Someone else just set the password for " + shown + ". Log in with that password.";
							return LoginOutcome.refused;
						}
						applyPassword(existing, newSalt, newHash, false);
						message = "Your new password is set.";
					}
					else if (existing.TemporaryPassword)
					{
						message = "You logged on with a one-time code from an admin. Please choose your own password: in the hangar, open Stats and leaderboards, then Change my password.";
					}
					if (!String.Equals(name, existing.Name, StringComparison.OrdinalIgnoreCase))
						message = "You changed your call sign from " + name + " to " + existing.Name + ", so you're logged on as " + existing.Name + "."
							+ (message == null ? "" : " " + message);
					existing.LastSeen = DateTime.UtcNow;
					if (configAdmins.Contains(existing.Name))
						existing.Admin = true;
					dirty = true;
					record = existing;
				}
				return LoginOutcome.account;
			}
			if (password.Length == 0)
			{
				if (!allowGuests)
				{
					message = "This server only allows registered players. Enter a password to register your call sign.";
					return LoginOutcome.refused;
				}
				record = new PlayerRecord { Name = name, Guest = true, Created = DateTime.UtcNow, LastSeen = DateTime.UtcNow };
				return LoginOutcome.guest;
			}
			if (password.Length < MinPasswordLength)
			{
				message = "Passwords need at least " + MinPasswordLength + " characters.";
				return LoginOutcome.refused;
			}
			string tooMany = Limits.CheckRegistrationAllowed(ip);
			if (tooMany != null)
			{
				message = tooMany;
				return LoginOutcome.refused;
			}
			string createdSalt, createdHash;
			hashPassword(password, out createdSalt, out createdHash);
			lock (Lock)
			{
				if (lookup(name) != null)
				{
					message = "Someone registered the call sign " + name + " a moment ago. Please pick another.";
					return LoginOutcome.refused;
				}
				PlayerRecord created = new PlayerRecord { Name = name, Id = newId(), Created = DateTime.UtcNow, LastSeen = DateTime.UtcNow };
				applyPassword(created, createdSalt, createdHash, false);
				// Never an admin just by registering, even if the name is in the admins option (see Load).
				created.Admin = false;
				players[name] = created;
				dirty = true;
				record = created;
			}
			Limits.Registered(ip);
			message = "Your call sign " + name + " is now registered with that password. Use it every time you log on here.";
			return LoginOutcome.registered;
		}

		/// <summary>
		/// Changes a registered player's password after checking their current one.
		/// </summary>
		/// <returns>True if it changed; message says what happened either way.</returns>
		public static bool ChangePassword(PlayerRecord p, string ip, string current, string replacement, out string message)
		{
			if (p == null || p.Guest)
			{
				message = "Guests don't have a password. Log on with a password to register your call sign.";
				return false;
			}
			current = current ?? "";
			replacement = replacement ?? "";
			if (replacement.Length < MinPasswordLength)
			{
				message = "Passwords need at least " + MinPasswordLength + " characters.";
				return false;
			}
			string salt, hash;
			int iterations;
			lock (Lock)
			{
				salt = p.PasswordSalt;
				hash = p.PasswordHash;
				iterations = p.PasswordIterations;
			}
			string wait = Limits.CheckPasswordAllowed(p.Name, ip);
			if (wait != null)
			{
				message = wait;
				return false;
			}
			if (hash == null || !checkPassword(salt, hash, iterations, current))
			{
				Limits.PasswordFailed(p.Name, ip);
				message = "That isn't your current password, so it wasn't changed.";
				return false;
			}
			string newSalt, newHash;
			hashPassword(replacement, out newSalt, out newHash);
			lock (Lock)
			{
				applyPassword(p, newSalt, newHash, false);
				dirty = true;
			}
			Save();
			message = "Your password is changed. Use the new one from now on.";
			return true;
		}

		/// <summary>Call signs an account keeps after changing them. Older ones are free for anyone again.</summary>
		public const int MaxFormerNames = 3;
		/// <summary>How often one player may change their call sign in RenameWindow.</summary>
		public const int MaxRenames = 3;
		public static readonly TimeSpan RenameWindow = TimeSpan.FromHours(1);

		/// <summary>
		/// Changes a registered player's call sign. Everything else about the account stays: password, stats, admin
		/// rights. The old call sign stays theirs too (see PlayerRecord.FormerNames).
		/// </summary>
		/// <returns>True if it changed; message says what happened either way.</returns>
		public static bool ChangeCallSign(PlayerRecord p, string wanted, out string message)
		{
			if (p == null || p.Guest)
			{
				message = "Guests don't have an account. To use another call sign, log on with it.";
				return false;
			}
			wanted = (wanted ?? "").Trim();
			message = CheckName(wanted);
			if (message != null)
				return false;
			DateTime now = DateTime.UtcNow;
			lock (Lock)
			{
				string old = p.Name;
				PlayerRecord holder;
				if (!players.TryGetValue(old, out holder) || holder != p)
				{
					message = "Your account isn't on this server any more.";
					return false;
				}
				if (wanted == old)
				{
					message = "Your call sign is already " + old + ".";
					return false;
				}
				holder = lookup(wanted);
				if (holder != null && holder != p)
				{
					message = "The call sign " + wanted + " is taken. Please pick another.";
					return false;
				}
				// A name in the admins option makes whoever has it an admin at the next start, so only admins may take it.
				if (findBan(wanted, null) != null || (holder == null && adminsOption.Contains(wanted) && !IsAdmin(p)))
				{
					message = "The call sign " + wanted + " can't be used on this server. Please pick another.";
					return false;
				}
				p.renameTimes.RemoveAll(t => t < now - RenameWindow);
				if (p.renameTimes.Count >= MaxRenames)
				{
					message = "You've changed your call sign " + MaxRenames + " times in the last hour. Try again later.";
					return false;
				}
				p.renameTimes.Add(now);
				players.Remove(old);
				List<string> former = p.FormerNames ?? new List<string>();
				former.RemoveAll(n => String.Equals(n, wanted, StringComparison.OrdinalIgnoreCase));
				formerNames.Remove(wanted);
				if (!String.Equals(old, wanted, StringComparison.OrdinalIgnoreCase))
				{
					former.Add(old);
					formerNames[old] = p;
				}
				while (former.Count > MaxFormerNames)
				{
					// Never let go of a name in the admins option: whoever registered it would become an admin.
					int oldest = former.FindIndex(n => !adminsOption.Contains(n));
					if (oldest == -1)
						break;
					formerNames.Remove(former[oldest]);
					former.RemoveAt(oldest);
				}
				p.FormerNames = former.Count == 0 ? null : former;
				p.Name = wanted;
				players[wanted] = p;
				if (configAdmins.Remove(old))
					configAdmins.Add(wanted);
				dirty = true;
				message = "You are now called " + wanted + ". Your password and stats are the same, and nobody else can use " + old + ".";
				if (String.Equals(old, wanted, StringComparison.OrdinalIgnoreCase))
					message = "You are now called " + wanted + ".";
			}
			Save();
			return true;
		}

		private static void hashPassword(string password, out string salt, out string hash)
		{
			byte[] saltBytes = RandomNumberGenerator.GetBytes(16);
			hashing.Wait();
			try
			{
				hash = Convert.ToBase64String(Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), saltBytes, Iterations, HashAlgorithmName.SHA256, 32));
			}
			finally
			{
				hashing.Release();
			}
			salt = Convert.ToBase64String(saltBytes);
		}

		/// <summary>Stores a hash made by hashPassword. Call under Lock.</summary>
		private static void applyPassword(PlayerRecord p, string salt, string hash, bool temporary)
		{
			p.PasswordSalt = salt;
			p.PasswordHash = hash;
			p.PasswordIterations = Iterations;
			p.TemporaryPassword = temporary;
		}

		private static bool checkPassword(string saltText, string hashText, int iterations, string password)
		{
			if (saltText == null || hashText == null || iterations <= 0)
				return false;
			hashing.Wait();
			try
			{
				byte[] salt = Convert.FromBase64String(saltText);
				byte[] expected = Convert.FromBase64String(hashText);
				byte[] actual = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, iterations, HashAlgorithmName.SHA256, expected.Length);
				return CryptographicOperations.FixedTimeEquals(expected, actual);
			}
			catch (FormatException)
			{
				return false;
			}
			finally
			{
				hashing.Release();
			}
		}

		/// <summary>
		/// Replaces a player's password with a new one-time code, for the admin to pass on. The player logs on with
		/// the code and is asked to choose their own password. Nobody else can claim the account in the meantime.
		/// </summary>
		/// <param name="code">The code, eight digits, or null if there is no such account.</param>
		/// <returns>The account's name as saved, or null if there is no such account.</returns>
		public static string ResetPassword(string name, out string code)
		{
			code = null;
			PlayerRecord p = Find(name);
			if (p == null)
				return null;
			string newCode = "";
			for (int i = 0; i < 8; i++)
				newCode += (char)('0' + RandomNumberGenerator.GetInt32(10));
			string salt, hash;
			hashPassword(newCode, out salt, out hash);
			lock (Lock)
			{
				applyPassword(p, salt, hash, true);
				dirty = true;
			}
			code = newCode;
			return p.Name;
		}

		/// <summary>A one-time code spaced out in two groups of four, so it is easy to read aloud.</summary>
		public static string SpokenCode(string code)
		{
			if (code == null || code.Length != 8)
				return code;
			return String.Join(" ", code.Substring(0, 4).ToCharArray()) + ", " + String.Join(" ", code.Substring(4).ToCharArray());
		}

		/// <summary>The account with this call sign, now or before it was changed, or null.</summary>
		public static PlayerRecord Find(string name)
		{
			lock (Lock)
				return lookup(name);
		}

		public static bool IsAdmin(PlayerRecord p)
		{
			if (p == null || p.Guest)
				return false;
			lock (Lock)
				return p.Admin || configAdmins.Contains(p.Name);
		}

		/// <summary>Registered players who are admins, saved or from the admins option, in name order.</summary>
		public static List<string> AdminNames()
		{
			lock (Lock)
			{
				return players.Values.Where(p => p.Admin || configAdmins.Contains(p.Name)).Select(p => p.Name)
					.Concat(pendingConfigAdmins.Select(n => n + " (in the admins option, but wasn't registered when the server started, so not an admin yet)"))
					.OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
			}
		}

		/// <summary>
		/// Makes a registered player an admin, or takes it away. Saved in players.json, so it lasts after restarts.
		/// </summary>
		/// <returns>The account's name as saved if it changed, otherwise null; message says what happened.</returns>
		public static string SetAdmin(string name, bool admin, out string message)
		{
			string changed = null;
			lock (Lock)
			{
				PlayerRecord p = lookup(name);
				if (p == null)
				{
					message = "There is no registered player called " + name.Trim() + ". They need to log on once with a password to register first.";
					return null;
				}
				if (!admin && configAdmins.Contains(p.Name))
				{
					string listed = adminsOption.Contains(p.Name) ? "" : " under an earlier call sign, " + p.FormerNames?.Find(adminsOption.Contains) + ",";
					message = p.Name + " is listed" + listed + " in the admins option of the server's config, so they stay an admin. Take them out of that list and restart the server.";
					return null;
				}
				if (p.Admin == admin)
				{
					message = p.Name + (admin ? " is already an admin." : " isn't an admin.");
					return null;
				}
				p.Admin = admin;
				dirty = true;
				changed = p.Name;
				message = admin ? p.Name + " is now an admin. If they're on, they get the admin menu the next time they log on."
					: p.Name + " is no longer an admin.";
			}
			Save();
			return changed;
		}

		/// <summary>Every registered account, in name order, as lines for the server window.</summary>
		public static List<string> DescribeAccounts()
		{
			lock (Lock)
			{
				return players.Values.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
					.Select(p => p.Name + (p.Admin || configAdmins.Contains(p.Name) ? " (admin)" : "")
						+ ", registered " + p.Created.ToString("MMM d, yyyy", CultureInfo.InvariantCulture)
						+ ", last on " + p.LastSeen.ToString("MMM d, yyyy HH:mm", CultureInfo.InvariantCulture) + " UTC")
					.ToList();
			}
		}

		/// <summary>Every registered account as (call sign, description) pairs, in name order, for the admin menu.</summary>
		public static List<KeyValuePair<string, string>> ListAccounts()
		{
			lock (Lock)
			{
				return players.Values.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
					.Select(p => new KeyValuePair<string, string>(p.Name, p.Name + (p.Admin || configAdmins.Contains(p.Name) ? ", admin" : "")
						+ ", registered " + p.Created.ToString("MMMM d, yyyy", CultureInfo.InvariantCulture)
						+ ", last on " + p.LastSeen.ToString("MMMM d, yyyy", CultureInfo.InvariantCulture)))
					.ToList();
			}
		}

		/// <summary>
		/// Deletes a registered account and its stats for good, and saves. The call sign is free to register again.
		/// </summary>
		/// <returns>The account's name as saved, or null if there is no such account.</returns>
		public static string DeleteAccount(string name)
		{
			string deleted;
			lock (Lock)
			{
				PlayerRecord p = lookup(name);
				if (p == null)
					return null;
				players.Remove(p.Name);
				List<string> names = new List<string>(p.FormerNames ?? new List<string>());
				foreach (string former in names)
					formerNames.Remove(former);
				names.Add(p.Name);
				// Listed in the config's admins option: they'd only be an admin again if registered at the next start.
				if (configAdmins.Remove(p.Name))
					pendingConfigAdmins.AddRange(names.Where(adminsOption.Contains));
				dirty = true;
				deleted = p.Name;
			}
			Save();
			return deleted;
		}

		// ---- Stats ----

		/// <summary>Records that winner shot down loser. Returns the valor points the winner earned.</summary>
		public static int RecordKill(PlayerRecord winner, PlayerRecord loser, bool endsMatch)
		{
			const int valor = 10;
			lock (Lock)
			{
				winner.Kills++;
				winner.Valor += valor;
				loser.Deaths++;
				if (endsMatch)
				{
					winner.MatchesWon++;
					loser.MatchesLost++;
				}
				dirty = true;
			}
			return valor;
		}

		public static void RecordMatch(PlayerRecord p, bool won, int valor)
		{
			lock (Lock)
			{
				if (won)
					p.MatchesWon++;
				else
					p.MatchesLost++;
				p.Valor += valor;
				dirty = true;
			}
		}

		public static void AddPlayTime(PlayerRecord p, long seconds)
		{
			if (seconds <= 0)
				return;
			lock (Lock)
			{
				p.SecondsPlayed += seconds;
				if (!p.Guest)
					dirty = true;
			}
		}

		// ---- Leaderboards ----

		private sealed class Board
		{
			public string Title;
			public Func<PlayerRecord, double> Score;
			public Func<PlayerRecord, string> Describe;
			public Func<PlayerRecord, bool> Eligible;
		}

		/// <summary>Players need this many kills before they appear on the kill-to-death ratio board.</summary>
		public const int MinKillsForRatio = 10;

		private static readonly Board[] boards = {
			new Board { Title = "Valor points", Score = p => p.Valor, Describe = p => plural(p.Valor, "valor point"), Eligible = p => p.Valor > 0 },
			new Board { Title = "Kills", Score = p => p.Kills, Describe = p => plural(p.Kills, "kill") + ", " + plural(p.Deaths, "death"), Eligible = p => p.Kills > 0 },
			new Board { Title = "Kill-to-death ratio (at least " + MinKillsForRatio + " kills)", Score = p => p.KillDeathRatio,
				Describe = p => "ratio " + ratio(p) + " from " + plural(p.Kills, "kill") + " and " + plural(p.Deaths, "death"), Eligible = p => p.Kills >= MinKillsForRatio },
			new Board { Title = "Matches won", Score = p => p.MatchesWon, Describe = p => plural(p.MatchesWon, "match", "matches") + " won, " + p.MatchesLost + " lost", Eligible = p => p.MatchesWon > 0 },
			new Board { Title = "Time played", Score = p => p.SecondsPlayed, Describe = p => describeDuration(p.SecondsPlayed), Eligible = p => p.SecondsPlayed >= 60 },
		};

		public static string[] LeaderboardTitles()
		{
			return boards.Select(b => b.Title).ToArray();
		}

		/// <summary>
		/// The top ten for a leaderboard as lines ready to be spoken, followed by where the asking player stands.
		/// </summary>
		public static List<string> Leaderboard(int index, PlayerRecord me, out string title)
		{
			List<string> lines = new List<string>();
			if (index < 0 || index >= boards.Length)
			{
				title = "Leaderboard";
				lines.Add("That leaderboard doesn't exist.");
				return lines;
			}
			Board board = boards[index];
			title = board.Title;
			lock (Lock)
			{
				List<PlayerRecord> ranked = rank(board);
				if (ranked.Count == 0)
					lines.Add("Nobody is on this leaderboard yet.");
				for (int i = 0; i < ranked.Count && i < 10; i++)
					lines.Add(ordinal(i + 1) + ": " + ranked[i].Name + ", " + board.Describe(ranked[i]));
				if (me == null)
					return lines;
				if (me.Guest)
				{
					lines.Add("You're playing as a guest, so you're not ranked. Log on with a password to register your call sign.");
					return lines;
				}
				int myRank = ranked.IndexOf(me);
				if (myRank >= 10)
					lines.Add("You are " + ordinal(myRank + 1) + " of " + ranked.Count + ", " + board.Describe(me) + ".");
				else if (myRank < 0)
					lines.Add(board == boards[2] && me.Kills < MinKillsForRatio
						? "You need " + plural(MinKillsForRatio - me.Kills, "more kill") + " to appear here."
						: "You're not on this leaderboard yet.");
			}
			return lines;
		}

		private static List<PlayerRecord> rank(Board board)
		{
			return players.Values.Where(board.Eligible)
				.OrderByDescending(board.Score)
				.ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
				.ToList();
		}

		/// <summary>A player's stats as lines ready to be spoken. Returns null if there is no such player.</summary>
		public static List<string> DescribeStats(PlayerRecord p)
		{
			List<string> lines = new List<string>();
			lock (Lock)
			{
				lines.Add(p.Name + (p.Guest ? ", playing as a guest. Guest stats are kept only until you log off." : ""));
				lines.Add(plural(p.Kills, "kill") + " and " + plural(p.Deaths, "death") + ". Kill-to-death ratio " + ratio(p) + ".");
				lines.Add(plural(p.MatchesWon, "match", "matches") + " won and " + p.MatchesLost + " lost.");
				lines.Add(plural(p.Valor, "valor point") + ".");
				lines.Add("Time played: " + describeDuration(p.SecondsPlayed) + ".");
				if (!p.Guest)
				{
					int valorRank = rank(boards[0]).IndexOf(p);
					if (valorRank >= 0)
						lines.Add("Ranked " + ordinal(valorRank + 1) + " for valor points.");
					lines.Add("Registered " + p.Created.ToString("MMMM d, yyyy", CultureInfo.InvariantCulture) + ".");
				}
			}
			return lines;
		}

		private static string ratio(PlayerRecord p)
		{
			return p.KillDeathRatio.ToString("0.##", CultureInfo.InvariantCulture);
		}

		public static string plural(long n, string singular, string pluralForm = null)
		{
			return n.ToString(CultureInfo.InvariantCulture) + " " + (n == 1 ? singular : (pluralForm ?? singular + "s"));
		}

		public static string ordinal(int n)
		{
			string suffix = "th";
			if (n % 100 < 11 || n % 100 > 13)
			{
				switch (n % 10)
				{
					case 1: suffix = "st"; break;
					case 2: suffix = "nd"; break;
					case 3: suffix = "rd"; break;
				}
			}
			return n.ToString(CultureInfo.InvariantCulture) + suffix;
		}

		public static string describeDuration(long seconds)
		{
			long hours = seconds / 3600, minutes = (seconds % 3600) / 60;
			if (hours == 0 && minutes == 0)
				return "less than a minute";
			if (hours == 0)
				return plural(minutes, "minute");
			if (minutes == 0)
				return plural(hours, "hour");
			return plural(hours, "hour") + " " + plural(minutes, "minute");
		}

		// ---- Bans ----

		private static BanRecord findBan(string name, string ip)
		{
			DateTime now = DateTime.UtcNow;
			return bans.FirstOrDefault(b => b.IsActive(now)
				&& ((b.Name != null && String.Equals(b.Name, name, StringComparison.OrdinalIgnoreCase))
					|| (b.Ip != null && ip != null && b.Ip == ip)));
		}

		/// <param name="minutes">How long the ban lasts; 0 or less means forever.</param>
		public static BanRecord Ban(string name, string ip, int minutes, string reason, string bannedBy)
		{
			BanRecord ban = new BanRecord
			{
				Id = Guid.NewGuid().ToString("N").Substring(0, 8),
				Name = name,
				Ip = ip,
				Reason = String.IsNullOrWhiteSpace(reason) ? null : reason.Trim(),
				BannedBy = bannedBy,
				Created = DateTime.UtcNow,
				Expires = minutes > 0 ? DateTime.UtcNow.AddMinutes(minutes) : (DateTime?)null
			};
			lock (Lock)
			{
				bans.Add(ban);
				dirty = true;
			}
			return ban;
		}

		/// <summary>Active bans as (id, description) pairs.</summary>
		public static List<KeyValuePair<string, string>> ListBans()
		{
			DateTime now = DateTime.UtcNow;
			lock (Lock)
			{
				return bans.Where(b => b.IsActive(now))
					.Select(b => new KeyValuePair<string, string>(b.Id, describeBan(b, now)))
					.ToList();
			}
		}

		/// <summary>The id of an active ban on this call sign, or null.</summary>
		public static string FindBanIdByName(string name)
		{
			DateTime now = DateTime.UtcNow;
			lock (Lock)
				return bans.FirstOrDefault(b => b.IsActive(now) && b.Name != null && String.Equals(b.Name, name.Trim(), StringComparison.OrdinalIgnoreCase))?.Id;
		}

		public static BanRecord Unban(string id)
		{
			lock (Lock)
			{
				BanRecord ban = bans.FirstOrDefault(b => b.Id == id);
				if (ban != null)
				{
					bans.Remove(ban);
					dirty = true;
				}
				return ban;
			}
		}

		public static string describeBanTarget(BanRecord b)
		{
			if (b.Name != null)
				return b.Name;
			return "address " + b.Ip;
		}

		private static string describeBan(BanRecord b, DateTime now)
		{
			string text = describeBanTarget(b) + ", ";
			text += b.Expires == null ? "permanent" : describeDuration((long)(b.Expires.Value - now).TotalSeconds) + " left";
			if (b.Reason != null)
				text += ", reason: " + b.Reason;
			if (b.BannedBy != null)
				text += ", by " + b.BannedBy;
			return text;
		}

		private static string describeBanForPlayer(BanRecord b)
		{
			string text = "You are banned from this server";
			if (b.Expires == null)
				text += ".";
			else
				text += " for another " + describeDuration(Math.Max(60, (long)(b.Expires.Value - DateTime.UtcNow).TotalSeconds)) + ".";
			if (b.Reason != null)
				text += " Reason: " + b.Reason;
			return text;
		}
	}
}
