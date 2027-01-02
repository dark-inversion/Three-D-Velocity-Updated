/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*
* Changes (2026): New file. Saved server passwords are kept out of servers.json as plain text: on Windows they are
* encrypted with the Windows account (DPAPI), on the Mac they go in the login Keychain, and on Linux in the
* keyring through secret-tool. Where none of those works (a Linux system with no keyring), the password stays
* in servers.json as before and the game says so. No game menus here, so the tests can use it.
*/
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace TDV
{
	/// <summary>Somewhere safer than a plain file to keep a saved password.</summary>
	public interface ISecretStore
	{
		/// <summary>What it is, for messages: "your Windows account", "the Keychain", "your keyring".</summary>
		String Description { get; }
		/// <summary>
		/// Keeps a password. Returns the text to write in servers.json instead of it (an encrypted copy, or a marker
		/// saying it's in the Keychain or keyring), or null if it couldn't be kept.
		/// </summary>
		String Protect(String key, String secret);
		/// <summary>Gets a password back from what Protect returned, or null if it can't.</summary>
		String Unprotect(String key, String stored);
		/// <summary>Removes a kept password (nothing to do for an encrypted copy, which goes with servers.json).</summary>
		void Forget(String key, String stored);
	}

	public static class SecretStores
	{
		private static ISecretStore current;
		private static bool chosen;

		/// <summary>This computer's store, or null if there is none (the password then stays in servers.json).</summary>
		public static ISecretStore Current
		{
			get
			{
				if (!chosen)
				{
					chosen = true;
					try
					{
						if (OperatingSystem.IsWindows())
							current = new WindowsDpapiStore();
						else if (OperatingSystem.IsMacOS())
							current = new MacKeychainStore(null);
						else if (LinuxKeyringStore.Available())
							current = new LinuxKeyringStore();
					}
					catch (Exception e)
					{
						Trace.WriteLine("No secure password store: " + e.Message);
						current = null;
					}
				}
				return current;
			}
			set
			{
				current = value;
				chosen = true;
			}
		}

		/// <summary>The name a password is kept under: the server's address and the call sign, in lower case.</summary>
		public static String KeyFor(String address, String callSign)
		{
			return (address ?? "").Trim().ToLowerInvariant() + "/" + (callSign ?? "").Trim().ToLowerInvariant();
		}

		/// <summary>Runs a program with some text on its standard input; returns its exit code and output, or -1 if it couldn't run or took too long.</summary>
		internal static int run(String file, String[] args, String input, out String output, int timeoutMs = 10000)
		{
			return run(file, args, input, out output, out String ignored, timeoutMs);
		}

		/// <summary>The same, also returning what the program wrote to standard error.</summary>
		internal static int run(String file, String[] args, String input, out String output, out String errors, int timeoutMs = 10000)
		{
			output = "";
			errors = "";
			try
			{
				ProcessStartInfo psi = new ProcessStartInfo(file)
				{
					RedirectStandardInput = true,
					RedirectStandardOutput = true,
					RedirectStandardError = true,
					UseShellExecute = false,
					CreateNoWindow = true
				};
				foreach (String a in args)
					psi.ArgumentList.Add(a);
				using (Process p = Process.Start(psi))
				{
					if (p == null)
						return -1;
					var outTask = p.StandardOutput.ReadToEndAsync();
					var errTask = p.StandardError.ReadToEndAsync();
					if (input != null)
						p.StandardInput.Write(input);
					p.StandardInput.Close();
					if (!p.WaitForExit(timeoutMs))
					{
						// A keyring waiting for someone to unlock it: give up rather than hang the game.
						try { p.Kill(true); } catch (Exception) { }
						return -1;
					}
					output = outTask.Result;
					errors = errTask.Result;
					return p.ExitCode;
				}
			}
			catch (Exception e)
			{
				Trace.WriteLine("Could not run " + file + ": " + e.Message);
				return -1;
			}
		}
	}

	/// <summary>Windows: encrypted with the player's Windows account (DPAPI), so only they, on this computer, can read it.</summary>
	public sealed class WindowsDpapiStore : ISecretStore
	{
		private const String Prefix = "dpapi:";
		private static readonly byte[] entropy = Encoding.UTF8.GetBytes("Three-D Velocity saved server login");

		public String Description { get { return "your Windows account"; } }

		public String Protect(String key, String secret)
		{
			byte[] blob = transform(Encoding.UTF8.GetBytes(secret ?? ""), true);
			return blob == null ? null : Prefix + Convert.ToBase64String(blob);
		}

		public String Unprotect(String key, String stored)
		{
			if (stored == null || !stored.StartsWith(Prefix, StringComparison.Ordinal))
				return null;
			try
			{
				byte[] plain = transform(Convert.FromBase64String(stored.Substring(Prefix.Length)), false);
				return plain == null ? null : Encoding.UTF8.GetString(plain);
			}
			catch (FormatException)
			{
				return null;
			}
		}

		public void Forget(String key, String stored)
		{
		}

		[StructLayout(LayoutKind.Sequential)]
		private struct DataBlob
		{
			public int cbData;
			public IntPtr pbData;
		}

		[DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
		private static extern bool CryptProtectData(ref DataBlob dataIn, String description, ref DataBlob entropy, IntPtr reserved, IntPtr prompt, int flags, ref DataBlob dataOut);

		[DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
		private static extern bool CryptUnprotectData(ref DataBlob dataIn, IntPtr description, ref DataBlob entropy, IntPtr reserved, IntPtr prompt, int flags, ref DataBlob dataOut);

		[DllImport("kernel32.dll")]
		private static extern IntPtr LocalFree(IntPtr mem);

		private const int UiForbidden = 1;

		private static byte[] transform(byte[] input, bool protect)
		{
			GCHandle inHandle = GCHandle.Alloc(input, GCHandleType.Pinned);
			GCHandle entHandle = GCHandle.Alloc(entropy, GCHandleType.Pinned);
			DataBlob inBlob = new DataBlob { cbData = input.Length, pbData = inHandle.AddrOfPinnedObject() };
			DataBlob entBlob = new DataBlob { cbData = entropy.Length, pbData = entHandle.AddrOfPinnedObject() };
			DataBlob outBlob = new DataBlob();
			try
			{
				bool ok = protect
					? CryptProtectData(ref inBlob, "Three-D Velocity", ref entBlob, IntPtr.Zero, IntPtr.Zero, UiForbidden, ref outBlob)
					: CryptUnprotectData(ref inBlob, IntPtr.Zero, ref entBlob, IntPtr.Zero, IntPtr.Zero, UiForbidden, ref outBlob);
				if (!ok)
					return null;
				byte[] result = new byte[outBlob.cbData];
				Marshal.Copy(outBlob.pbData, result, 0, outBlob.cbData);
				return result;
			}
			catch (Exception e)
			{
				Trace.WriteLine("DPAPI failed: " + e.Message);
				return null;
			}
			finally
			{
				inHandle.Free();
				entHandle.Free();
				if (outBlob.pbData != IntPtr.Zero)
					LocalFree(outBlob.pbData);
			}
		}
	}

	/// <summary>
	/// Mac: the login Keychain, through Apple's own security tool. Its commands go in on standard input (security -i),
	/// so the password never appears in the list of running programs. Each game update is a new build, so the item
	/// lets any app of this user read it (-A); otherwise the Mac would ask for the Keychain password after every update.
	/// </summary>
	public sealed class MacKeychainStore : ISecretStore
	{
		private const String Service = "Three-D Velocity";
		private const String Marker = "keychain";
		private readonly String keychain;
		/// <summary>What the security tool last answered (output and errors), for the tests' log.</summary>
		public static String LastAnswer = "";

		private static int security(String commands, out String output)
		{
			int code = SecretStores.run("/usr/bin/security", new[] { "-i" }, commands, out output, out String errors);
			LastAnswer = "exit " + code + ", output [" + output + "], errors [" + errors + "]";
			return code;
		}

		/// <param name="keychainPath">A keychain file to use instead of the login keychain (the tests use their own), or null.</param>
		public MacKeychainStore(String keychainPath)
		{
			keychain = keychainPath;
		}

		public String Description { get { return "the Keychain"; } }

		/// <summary>Quotes one word for security -i, which splits its lines like a shell.</summary>
		internal static String quote(String s)
		{
			return "\"" + (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
		}

		private String command(params String[] words)
		{
			String line = String.Join(" ", words);
			if (keychain != null)
				line += " " + quote(keychain);
			return line + "\n";
		}

		public String Protect(String key, String secret)
		{
			// Changing an item that's already there (-U) makes the Mac ask its owner to allow it, so the old item is
			// removed and a new one added. The password goes in as base64: the tool prints a password with any
			// non-ASCII letter as hex when reading it back, and base64 needs no quoting.
			String encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes(secret ?? ""));
			String cmd = command("delete-generic-password", "-s", quote(Service), "-a", quote(key))
				+ command("add-generic-password", "-A", "-s", quote(Service), "-a", quote(key), "-l", quote(Service + ": " + key), "-w", quote(encoded));
			int code = security(cmd, out String output);
			if (code != 0)
				return null;
			// security -i doesn't fail its exit code when a command fails, so read the password back to be sure.
			return Unprotect(key, Marker) == (secret ?? "") ? Marker : null;
		}

		public String Unprotect(String key, String stored)
		{
			if (stored != Marker)
				return null;
			String cmd = command("find-generic-password", "-s", quote(Service), "-a", quote(key), "-w");
			if (security(cmd, out String output) != 0)
				return null;
			// Interactive mode may print its "security> " prompt before each answer.
			foreach (String raw in output.Split('\n'))
			{
				String line = raw.TrimEnd('\r');
				while (line.StartsWith("security> ", StringComparison.Ordinal))
					line = line.Substring("security> ".Length);
				line = line.Trim();
				if (line.Length == 0 || line == "security>")
					continue;
				try
				{
					return Encoding.UTF8.GetString(Convert.FromBase64String(line));
				}
				catch (FormatException)
				{
					continue; // a message from the tool, not the password
				}
			}
			return null;
		}

		public void Forget(String key, String stored)
		{
			if (stored != Marker)
				return;
			SecretStores.run("/usr/bin/security", new[] { "-i" }, command("delete-generic-password", "-s", quote(Service), "-a", quote(key)), out String ignored);
		}
	}

	/// <summary>Linux: the desktop keyring (GNOME Keyring, KWallet and others) through secret-tool from libsecret.</summary>
	public sealed class LinuxKeyringStore : ISecretStore
	{
		private const String Marker = "keyring";

		public String Description { get { return "your keyring"; } }

		/// <summary>True if secret-tool is installed. Whether a keyring answers is only known when saving.</summary>
		public static bool Available()
		{
			foreach (String dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(':'))
			{
				if (dir.Length > 0 && System.IO.File.Exists(System.IO.Path.Combine(dir, "secret-tool")))
					return true;
			}
			return false;
		}

		private static String[] attributes(String key)
		{
			return new[] { "application", "three-d-velocity", "login", key };
		}

		public String Protect(String key, String secret)
		{
			List<String> args = new List<String> { "store", "--label", "Three-D Velocity: " + key };
			args.AddRange(attributes(key));
			if (SecretStores.run("secret-tool", args.ToArray(), secret ?? "", out String ignored) != 0)
				return null;
			return Unprotect(key, Marker) == (secret ?? "") ? Marker : null;
		}

		public String Unprotect(String key, String stored)
		{
			if (stored != Marker)
				return null;
			List<String> args = new List<String> { "lookup" };
			args.AddRange(attributes(key));
			if (SecretStores.run("secret-tool", args.ToArray(), null, out String output) != 0)
				return null;
			return output.TrimEnd('\n');
		}

		public void Forget(String key, String stored)
		{
			if (stored != Marker)
				return;
			List<String> args = new List<String> { "clear" };
			args.AddRange(attributes(key));
			SecretStores.run("secret-tool", args.ToArray(), null, out String ignored);
		}
	}

	/// <summary>
	/// Moves saved passwords between servers.json and the store: filled in after loading, and replaced by what the
	/// store returns before saving.
	/// </summary>
	public static class SavedLoginSecrets
	{
		/// <summary>
		/// Fills in each saved login's password from the store. Returns how many couldn't be read back (their
		/// passwords are left empty, so the game asks for them).
		/// </summary>
		public static int AfterLoad(IEnumerable<SavedServer> servers, ISecretStore store)
		{
			int lost = 0;
			foreach (SavedServer s in servers)
			{
				s.Normalize();
				if (s.Logins == null)
					continue;
				foreach (SavedLogin l in s.Logins)
				{
					if (l.Secure == null)
						continue;
					String secret = store?.Unprotect(SecretStores.KeyFor(s.Address, l.CallSign), l.Secure);
					if (secret == null)
					{
						lost++;
						l.Password = null;
						l.Secure = null;
						continue;
					}
					l.Password = secret;
					l.ProtectedPassword = secret;
				}
			}
			return lost;
		}

		/// <summary>
		/// What to write to servers.json: a copy where each password the store could keep is replaced by what it
		/// returned. plainCount is how many passwords had to stay in the file as plain text.
		/// </summary>
		public static List<SavedServer> ForSaving(IEnumerable<SavedServer> servers, ISecretStore store, out int plainCount)
		{
			plainCount = 0;
			List<SavedServer> copy = new List<SavedServer>();
			foreach (SavedServer s in servers)
			{
				s.Normalize();
				SavedServer c = s.CopyForSaving();
				if (s.Logins != null)
				{
					for (int i = 0; i < s.Logins.Count; i++)
					{
						SavedLogin live = s.Logins[i], saved = c.Logins[i];
						if (String.IsNullOrEmpty(live.Password))
						{
							// A guest (blank password), or one that couldn't be read back: nothing to protect.
							saved.Password = live.Password;
							saved.Secure = null;
							continue;
						}
						// Kept already and unchanged: don't ask the Keychain or keyring again.
						if (live.Secure != null && live.ProtectedPassword == live.Password)
						{
							saved.Secure = live.Secure;
							saved.Password = null;
							continue;
						}
						String secure = store?.Protect(SecretStores.KeyFor(s.Address, live.CallSign), live.Password);
						if (secure == null)
						{
							saved.Password = live.Password;
							saved.Secure = null;
							live.Secure = null;
							plainCount++;
							continue;
						}
						live.Secure = secure;
						live.ProtectedPassword = live.Password;
						saved.Secure = secure;
						saved.Password = null;
					}
				}
				copy.Add(c);
			}
			return copy;
		}
	}
}
