/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*
* Changes (2026): New file. A saved server and every call sign used on it, each with its own password, so a
* player with more than one account on a server (for example an admin account and a normal one) has all of
* them remembered. Before, only the last call sign and password were kept, so the other account's password
* was forgotten. Kept apart from SavedServers.cs, which needs the game's menus, so the tests can use it.
* Changes (2026, server names): a saved server takes the name the server gives itself, unless the player renamed
* it; and the game comes with a built-in server, so there is always at least one to join.
* Changes (2026, logins): passwords go to a safer store (SecretStore.cs) with only a marker or encrypted copy in
* servers.json (Secure); each server can log on automatically with its last call sign (AutoLogin); and the last
* welcome message is kept (LastMotd) so an unchanged one isn't read again.
*/
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace TDV
{
	public sealed class SavedLogin
	{
		public String CallSign { get; set; }
		/// <summary>The password, in plain text. Only written to servers.json when there is no safer place for it.</summary>
		public String Password { get; set; }
		/// <summary>What the safer store gave back for the password (an encrypted copy or a marker), or null.</summary>
		public String Secure { get; set; }
		public DateTime LastUsed { get; set; }
		/// <summary>The password that Secure holds, so an unchanged one isn't stored again on every save.</summary>
		[JsonIgnore]
		public String ProtectedPassword { get; set; }
	}

	public sealed class SavedServer
	{
		/// <summary>
		/// Servers the game always offers, even to a brand new player. The name is used until the server says its own.
		/// </summary>
		public static readonly SavedServer[] BuiltIn = {
			new SavedServer { Name = "Dark Inversion Server", Address = "tdvserver.duckdns.org" }
		};

		public String Name { get; set; }
		public String Address { get; set; }
		/// <summary>The name the server last gave itself (its server-name setting), if it gives one.</summary>
		public String ServerName { get; set; }

		/// <summary>
		/// The saved servers followed by the built-in ones that aren't saved yet. A built-in server that has been
		/// connected to is saved like any other, so it isn't listed twice.
		/// </summary>
		public static List<SavedServer> WithBuiltIn(IEnumerable<SavedServer> saved, out int savedCount)
		{
			List<SavedServer> result = saved.ToList();
			savedCount = result.Count;
			foreach (SavedServer b in BuiltIn)
			{
				if (!result.Any(s => String.Equals(s.Address?.Trim(), b.Address, StringComparison.OrdinalIgnoreCase)))
					result.Add(new SavedServer { Name = b.Name, Address = b.Address });
			}
			return result;
		}

		/// <summary>The name this server had built in, or null if it isn't a built-in server.</summary>
		private String builtInName()
		{
			return BuiltIn.FirstOrDefault(b => String.Equals(b.Address, Address?.Trim(), StringComparison.OrdinalIgnoreCase))?.Name;
		}

		/// <summary>
		/// Takes the name the server gave itself, unless the player has named this server themselves (a name other
		/// than its address, the built-in name, or the name the server gave last time).
		/// </summary>
		public void ApplyServerName(String serverName)
		{
			if (String.IsNullOrWhiteSpace(serverName))
				return;
			serverName = serverName.Trim();
			bool playerNamed = !String.IsNullOrWhiteSpace(Name)
				&& !String.Equals(Name, Address, StringComparison.OrdinalIgnoreCase)
				&& !String.Equals(Name, ServerName, StringComparison.Ordinal)
				&& !String.Equals(Name, builtInName(), StringComparison.Ordinal);
			if (!playerNamed)
				Name = serverName;
			ServerName = serverName;
		}
		/// <summary>The call sign last used on this server.</summary>
		public String CallSign { get; set; }
		/// <summary>The password last used on this server (with CallSign). Kept so older saves still work.</summary>
		public String Password { get; set; }
		public DateTime LastUsed { get; set; }
		/// <summary>Every call sign used on this server, each with its own password.</summary>
		public List<SavedLogin> Logins { get; set; }

		private SavedLogin findLogin(String callSign)
		{
			if (Logins == null || String.IsNullOrWhiteSpace(callSign))
				return null;
			return Logins.FirstOrDefault(l => String.Equals(l.CallSign?.Trim(), callSign.Trim(), StringComparison.OrdinalIgnoreCase));
		}

		/// <summary>
		/// The saved password for this call sign on this server, or null if it has none saved. Never another call
		/// sign's password: sending that would only be refused as a wrong password, and count against the account.
		/// </summary>
		public String PasswordFor(String callSign)
		{
			SavedLogin l = findLogin(callSign);
			if (l != null)
				return l.Password ?? "";
			// Saves from before every call sign was kept: only the last one used.
			if (!String.IsNullOrWhiteSpace(CallSign) && String.Equals(CallSign.Trim(), callSign?.Trim(), StringComparison.OrdinalIgnoreCase))
				return Password ?? "";
			return null;
		}

		/// <summary>Records a successful log on, keeping the passwords of the other call signs used here.</summary>
		public void Remember(String callSign, String password, DateTime now)
		{
			if (Logins == null)
				Logins = new List<SavedLogin>();
			// Carry over the single login an older save held, so it isn't lost when another call sign is used.
			if (!String.IsNullOrWhiteSpace(CallSign) && findLogin(CallSign) == null)
				Logins.Add(new SavedLogin { CallSign = CallSign.Trim(), Password = Password ?? "", LastUsed = LastUsed });
			SavedLogin l = findLogin(callSign);
			if (l == null)
			{
				l = new SavedLogin();
				Logins.Add(l);
			}
			l.CallSign = callSign.Trim();
			l.Password = password ?? "";
			l.LastUsed = now;
			CallSign = l.CallSign;
			Password = null; // kept in Logins only
			LastUsed = now;
		}

		/// <summary>Log on with the last call sign and its saved password without asking (on unless the player turns it off).</summary>
		public bool AutoLogin { get; set; } = true;
		/// <summary>The welcome message (message of the day) the player last heard from this server.</summary>
		public String LastMotd { get; set; }

		/// <summary>
		/// The login to use without asking: the last call sign used, if it has a saved password (blank for a guest)
		/// and the player hasn't turned automatic log on off for this server. Otherwise null.
		/// </summary>
		public SavedLogin AutomaticLogin()
		{
			if (!AutoLogin || String.IsNullOrWhiteSpace(CallSign))
				return null;
			SavedLogin l = findLogin(CallSign);
			return l != null && l.Password != null ? l : null;
		}

		/// <summary>Makes this call sign the one offered first and used to log on automatically.</summary>
		public void UseNext(String callSign, DateTime now)
		{
			SavedLogin l = findLogin(callSign);
			if (l == null)
				return;
			l.LastUsed = now;
			CallSign = l.CallSign;
			Password = null;
			LastUsed = now;
		}

		/// <summary>Removes a call sign and its saved password. Returns the removed login, or null.</summary>
		public SavedLogin Forget(String callSign)
		{
			Normalize();
			SavedLogin l = findLogin(callSign);
			if (l == null)
				return null;
			Logins.Remove(l);
			if (String.Equals(CallSign?.Trim(), l.CallSign, StringComparison.OrdinalIgnoreCase))
			{
				SavedLogin next = Logins.OrderByDescending(x => x.LastUsed).FirstOrDefault();
				CallSign = next?.CallSign;
				LastUsed = next?.LastUsed ?? LastUsed;
			}
			Password = null;
			return l;
		}

		/// <summary>
		/// Gives a saved login its new call sign after the player changed it on the server, keeping the password.
		/// The password has to go to the safer store again, as it is kept there under the call sign.
		/// </summary>
		/// <returns>The login under the old call sign, to take out of the safer store, or null if there is none.</returns>
		public SavedLogin Rename(String oldCallSign, String newCallSign)
		{
			Normalize();
			SavedLogin l = findLogin(oldCallSign);
			if (l == null || String.IsNullOrWhiteSpace(newCallSign))
				return null;
			newCallSign = newCallSign.Trim();
			if (String.Equals(CallSign?.Trim(), l.CallSign, StringComparison.OrdinalIgnoreCase))
				CallSign = newCallSign;
			if (String.Equals(l.CallSign, newCallSign, StringComparison.OrdinalIgnoreCase))
			{
				l.CallSign = newCallSign; // Only the capitals changed, and the store ignores those.
				return null;
			}
			Logins.Remove(l);
			Logins.Remove(findLogin(newCallSign));
			Logins.Add(new SavedLogin { CallSign = newCallSign, Password = l.Password, LastUsed = l.LastUsed });
			return l;
		}

		/// <summary>
		/// Moves the single call sign and password that saves from before v1.1.16 held into Logins, so every
		/// password is in one place. The old Password field is then no longer needed.
		/// </summary>
		public void Normalize()
		{
			if (Logins == null)
				Logins = new List<SavedLogin>();
			if (!String.IsNullOrWhiteSpace(CallSign) && findLogin(CallSign) == null)
				Logins.Add(new SavedLogin { CallSign = CallSign.Trim(), Password = Password ?? "", LastUsed = LastUsed });
			Password = null;
		}

		/// <summary>A copy to write to servers.json (SavedLoginSecrets fills in each login's password or Secure).</summary>
		public SavedServer CopyForSaving()
		{
			return new SavedServer
			{
				Name = Name,
				Address = Address,
				ServerName = ServerName,
				CallSign = CallSign,
				Password = null,
				LastUsed = LastUsed,
				AutoLogin = AutoLogin,
				LastMotd = LastMotd,
				Logins = Logins?.Select(l => new SavedLogin { CallSign = l.CallSign, LastUsed = l.LastUsed }).ToList()
			};
		}

		/// <summary>The call signs used on this server, most recent first.</summary>
		public List<String> CallSigns()
		{
			if (Logins == null || Logins.Count == 0)
				return String.IsNullOrWhiteSpace(CallSign) ? new List<String>() : new List<String> { CallSign };
			return Logins.OrderByDescending(l => l.LastUsed).Select(l => l.CallSign).ToList();
		}
	}
}
