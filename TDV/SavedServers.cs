/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*
* Changes (2026): New file. A list of saved multiplayer servers to pick from, instead of typing the address
* every time. Servers are saved automatically after a successful connection and can be renamed or removed.
* Changes (2026): every call sign used on a server keeps its own saved password (SavedLogins.cs), so switching
* between two accounts on one server no longer forgets the other one's password.
* Changes (2026, server names): servers are listed by the name they give themselves, and the built-in server
* (SavedServer.BuiltIn) is always in the list.
* Changes (2026, logins): passwords are kept in the Windows account's encryption, the Mac Keychain or the Linux
* keyring (SecretStore.cs) instead of plain text in servers.json; a saved server logs on by itself with its last
* call sign; an unchanged welcome message is skipped; Settings > Saved servers and logins manages all of it.
*/
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace TDV
{
	public static class SavedServers
	{
		private static List<SavedServer> servers;
		/// <summary>True once the player has been told this session that passwords are kept as plain text.</summary>
		private static bool toldPlain;

		private static String path
		{
			get { return Addendums.File.appPath + "/servers.json"; }
		}

		private static List<SavedServer> list
		{
			get
			{
				if (servers == null)
					load();
				return servers;
			}
		}

		private static void load()
		{
			servers = new List<SavedServer>();
			try
			{
				if (File.Exists(path))
					servers = JsonSerializer.Deserialize<List<SavedServer>>(File.ReadAllText(path)) ?? new List<SavedServer>();
			}
			catch (Exception e)
			{
				System.Diagnostics.Trace.WriteLine("Could not read saved servers: " + e.Message);
				servers = new List<SavedServer>();
			}
			servers.RemoveAll(s => String.IsNullOrWhiteSpace(s.Address));
			int lost = SavedLoginSecrets.AfterLoad(servers, SecretStores.Current);
			if (lost > 0)
				System.Diagnostics.Trace.WriteLine(lost + " saved passwords couldn't be read back; the game will ask for them.");
			bool hadPlain = servers.Any(s => s.Logins != null && s.Logins.Any(l => !String.IsNullOrEmpty(l.Password) && l.Secure == null));
			if (hadPlain && SecretStores.Current != null && File.Exists(path))
				save(); // move passwords saved by older versions out of servers.json
						// Players who connected before this list existed keep their last server.
			if (!File.Exists(path) && !String.IsNullOrWhiteSpace(Options.ipOrDomain))
				servers.Add(new SavedServer { Name = Options.ipOrDomain, Address = Options.ipOrDomain, CallSign = Options.callSign, LastUsed = DateTime.UtcNow });
		}

		private static void save()
		{
			try
			{
				List<SavedServer> toWrite = SavedLoginSecrets.ForSaving(list, SecretStores.Current, out int plain);
				File.WriteAllText(path, JsonSerializer.Serialize(toWrite, new JsonSerializerOptions { WriteIndented = true }));
				if (plain > 0 && !toldPlain)
				{
					toldPlain = true;
					SapiSpeech.speak(SecretStores.Current == null
						? "Note: your password is saved in servers.json next to the game without encryption, because this computer has no keyring the game can use. To keep it in your keyring instead, install secret-tool (the libsecret-tools package)."
						: "Note: " + SecretStores.Current.Description + " didn't accept your password, so it is saved in servers.json next to the game without encryption.",
						SapiSpeech.SpeakFlag.noInterrupt);
				}
			}
			catch (Exception e)
			{
				System.Diagnostics.Trace.WriteLine("Could not save servers: " + e.Message);
			}
		}

		/// <summary>Removes the call sign's password from the Keychain or keyring too.</summary>
		private static void forgetSecret(SavedServer s, SavedLogin l)
		{
			if (l?.Secure != null)
				SecretStores.Current?.Forget(SecretStores.KeyFor(s.Address, l.CallSign), l.Secure);
		}

		/// <summary>
		/// For a full reset: removes every saved password from the Keychain or keyring and forgets the servers.
		/// The caller deletes servers.json.
		/// </summary>
		public static void forgetAll()
		{
			foreach (SavedServer s in list)
				foreach (SavedLogin l in s.Logins ?? new List<SavedLogin>())
					forgetSecret(s, l);
			servers = new List<SavedServer>();
		}

		/// <summary>
		/// The call sign and password to log on with without asking, or null to ask: the server's last call sign,
		/// when it has a saved password and automatic log on is on for that server.
		/// </summary>
		public static SavedLogin automaticLoginFor(String address)
		{
			return find(address)?.AutomaticLogin();
		}

		/// <summary>The welcome message last heard from this server, or null.</summary>
		public static String lastMotdFor(String address)
		{
			return find(address)?.LastMotd;
		}

		private static SavedServer find(String address)
		{
			return list.FirstOrDefault(s => String.Equals(s.Address, address, StringComparison.OrdinalIgnoreCase));
		}

		/// <summary>The call sign last used on this server, or the last call sign used anywhere.</summary>
		public static String callSignFor(String address)
		{
			SavedServer s = find(address);
			return s != null && !String.IsNullOrWhiteSpace(s.CallSign) ? s.CallSign : Options.callSign;
		}

		/// <summary>The call signs used on this server, most recent first.</summary>
		public static List<String> callSignsFor(String address)
		{
			SavedServer s = find(address);
			return s == null ? new List<String>() : s.CallSigns();
		}

		/// <summary>
		/// The password saved for this call sign on this server. Blank if this call sign has none saved here,
		/// rather than another account's password.
		/// </summary>
		public static String passwordFor(String address, String callSign)
		{
			SavedServer s = find(address);
			String saved = s?.PasswordFor(callSign);
			if (saved != null)
				return saved;
			// A server not in the list yet: the last password used anywhere, if it was for this call sign.
			if (s == null && String.Equals(Options.callSign?.Trim(), callSign?.Trim(), StringComparison.OrdinalIgnoreCase))
				return Options.onlinePassword ?? "";
			return "";
		}

		/// <summary>
		/// Saves (or updates) a server after a successful connection, so it is first in the list next time.
		/// serverName is the name the server gave itself, or null for a server too old to say.
		/// </summary>
		/// <param name="motd">The welcome message the server sent, so the same one isn't read next time; null keeps the last one.</param>
		public static void remember(String address, String callSign, String password, String serverName = null, String motd = null)
		{
			SavedServer s = find(address);
			if (s == null)
			{
				SavedServer builtIn = SavedServer.BuiltIn.FirstOrDefault(b => String.Equals(b.Address, address?.Trim(), StringComparison.OrdinalIgnoreCase));
				s = new SavedServer { Name = builtIn?.Name ?? address, Address = address };
				list.Add(s);
			}
			s.ApplyServerName(serverName);
			s.Remember(callSign, password, DateTime.UtcNow);
			if (motd != null)
				s.LastMotd = motd;
			save();
		}

		/// <summary>Moves a saved login to the player's new call sign on this server.</summary>
		public static void renameCallSign(String address, String oldCallSign, String newCallSign)
		{
			SavedServer s = find(address);
			if (s == null)
				return;
			SavedLogin old = s.Rename(oldCallSign, newCallSign);
			save();
			forgetSecret(s, old);
		}

		/// <summary>
		/// Lets the player pick a saved server, type a new address, or rename and remove saved servers.
		/// </summary>
		/// <param name="askLogin">True if the player chose to log on with another call sign, so automatic log on is skipped.</param>
		/// <returns>The address to connect to, or null if the player backed out.</returns>
		public static String chooseAddress(out bool askLogin)
		{
			askLogin = false;
			while (true)
			{
				int savedCount;
				// Saved servers, most recent first, then the built-in server if it isn't saved yet.
				List<SavedServer> sorted = SavedServer.WithBuiltIn(list.OrderByDescending(s => s.LastUsed), out savedCount);
				List<String> items = sorted.Select(s => s.Name == s.Address ? s.Name : s.Name + ", " + s.Address).ToList();
				int newIndex = items.Count;
				items.Add("Connect to a new server");
				int otherIndex = -1;
				if (sorted.Any(s => s.AutomaticLogin() != null))
				{
					otherIndex = items.Count;
					items.Add("Log on with a different call sign");
				}
				int renameIndex = items.Count;
				if (savedCount > 0)
				{
					items.Add("Rename a saved server");
					items.Add("Remove a saved server");
				}
				String intro = savedCount == 0
					? "Choose a server. Servers you connect to are saved here."
					: "Choose a server. " + savedCount + (savedCount == 1 ? " saved server." : " saved servers.");
				int choice = Common.GenerateMenu(intro, items.ToArray(), Common.getIncDecVol());
				if (choice == -1)
					return null;
				if (choice < newIndex)
					return sorted[choice].Address;
				if (choice == newIndex)
				{
					SapiSpeech.speak("Enter the IP address or domain to connect to.", SapiSpeech.SpeakFlag.interruptable);
					String address = Common.mainGUI.receiveInput();
					if (!String.IsNullOrWhiteSpace(address))
						return address.Trim();
					continue;
				}
				if (choice == otherIndex)
				{
					int server = Common.GenerateMenu("Which server?", items.Take(newIndex).ToArray(), Common.getIncDecVol());
					if (server == -1)
						continue;
					askLogin = true;
					return sorted[server].Address;
				}
				bool rename = choice == renameIndex;
				int which = Common.GenerateMenu(rename ? "Which server do you want to rename?" : "Which server do you want to remove?",
					items.Take(savedCount).ToArray(), Common.getIncDecVol());
				if (which == -1)
					continue;
				if (rename)
				{
					SapiSpeech.speak("Enter a name for " + sorted[which].Address + ".", SapiSpeech.SpeakFlag.interruptable);
					String name = Common.mainGUI.receiveInput(sorted[which].Name, false);
					if (!String.IsNullOrWhiteSpace(name))
					{
						sorted[which].Name = name.Trim();
						save();
						SapiSpeech.speak("Renamed.", SapiSpeech.SpeakFlag.interruptable);
					}
				}
				else
				{
					list.Remove(sorted[which]);
					foreach (SavedLogin l in sorted[which].Logins ?? new List<SavedLogin>())
						forgetSecret(sorted[which], l);
					save();
					SapiSpeech.speak("Removed " + sorted[which].Name + ".", SapiSpeech.SpeakFlag.interruptable);
				}
			}
		}

		/// <summary>
		/// Settings > Saved servers and logins: for each saved server, whether it logs on by itself, which call sign it
		/// uses, forgetting a call sign's password, and removing the server.
		/// </summary>
		public static void settingsMenu()
		{
			while (true)
			{
				List<SavedServer> sorted = list.OrderByDescending(s => s.LastUsed).ToList();
				if (sorted.Count == 0)
				{
					SapiSpeech.speak("No saved servers yet. A server is saved when you connect to it.", SapiSpeech.SpeakFlag.interruptable);
					return;
				}
				String where = SecretStores.Current == null ? "in servers.json next to the game, without encryption" : "in " + SecretStores.Current.Description;
				int which = Common.GenerateMenu("Saved servers and logins. Passwords are kept " + where + ". Choose a server.",
					sorted.Select(describe).ToArray(), Common.getIncDecVol());
				if (which == -1)
					return;
				serverSettings(sorted[which]);
			}
		}

		private static String describe(SavedServer s)
		{
			SavedLogin auto = s.AutomaticLogin();
			return s.Name + (auto != null ? ", logs on as " + auto.CallSign : ", asks for your call sign");
		}

		private static void serverSettings(SavedServer s)
		{
			int index = 0;
			while (true)
			{
				List<String> signs = s.CallSigns();
				List<String> items = new List<String> {
					"Log on automatically: " + (s.AutoLogin ? "on" : "off")
				};
				foreach (String cs in signs)
					items.Add((String.Equals(cs, s.CallSign, StringComparison.OrdinalIgnoreCase) ? "Logging on as " : "Log on as ") + cs);
				int forgetIndex = items.Count;
				if (signs.Count > 0)
					items.Add("Forget a call sign and its password");
				int removeIndex = items.Count;
				items.Add("Remove this server");
				index = Common.GenerateMenu(s.Name, items.ToArray(), Math.Min(index, items.Count - 1), Common.getIncDecVol());
				if (index == -1)
					return;
				if (index == 0)
				{
					s.AutoLogin = !s.AutoLogin;
					save();
					SapiSpeech.speak(s.AutoLogin
						? "Log on automatically on. Choosing this server logs you on with your last call sign. To use another, choose Log on with a different call sign in the server list."
						: "Log on automatically off. The game asks for your call sign and password each time.", SapiSpeech.SpeakFlag.interruptable);
				}
				else if (index < forgetIndex)
				{
					s.UseNext(signs[index - 1], DateTime.UtcNow);
					save();
					SapiSpeech.speak("You'll log on to " + s.Name + " as " + signs[index - 1] + ".", SapiSpeech.SpeakFlag.interruptable);
				}
				else if (index == forgetIndex)
				{
					int f = Common.GenerateMenu("Forget which call sign?", signs.ToArray(), Common.getIncDecVol());
					if (f == -1)
						continue;
					SavedLogin gone = s.Forget(signs[f]);
					forgetSecret(s, gone);
					save();
					SapiSpeech.speak("Forgot " + signs[f] + " and its password. The account stays on the server.", SapiSpeech.SpeakFlag.interruptable);
				}
				else if (index == removeIndex)
				{
					list.Remove(s);
					foreach (SavedLogin l in s.Logins ?? new List<SavedLogin>())
						forgetSecret(s, l);
					save();
					SapiSpeech.speak("Removed " + s.Name + " and its saved passwords.", SapiSpeech.SpeakFlag.interruptable);
					return;
				}
			}
		}
	}
}
