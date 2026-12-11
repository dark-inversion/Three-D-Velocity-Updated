/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*
* Changes (2026): New file. A list of saved multiplayer servers to pick from, instead of typing the address
* every time. Servers are saved automatically after a successful connection and can be renamed or removed.
*/
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace TDV
{
	public sealed class SavedServer
	{
		public String Name { get; set; }
		public String Address { get; set; }
		/// <summary>The call sign last used on this server.</summary>
		public String CallSign { get; set; }
		/// <summary>The password last used on this server, so the player only has to press Enter.</summary>
		public String Password { get; set; }
		public DateTime LastUsed { get; set; }
	}

	public static class SavedServers
	{
		private static List<SavedServer> servers;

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
			try {
				if (File.Exists(path))
					servers = JsonSerializer.Deserialize<List<SavedServer>>(File.ReadAllText(path)) ?? new List<SavedServer>();
			}
			catch (Exception e) {
				System.Diagnostics.Trace.WriteLine("Could not read saved servers: " + e.Message);
				servers = new List<SavedServer>();
			}
			servers.RemoveAll(s => String.IsNullOrWhiteSpace(s.Address));
			// Players who connected before this list existed keep their last server.
			if (!File.Exists(path) && !String.IsNullOrWhiteSpace(Options.ipOrDomain))
				servers.Add(new SavedServer { Name = Options.ipOrDomain, Address = Options.ipOrDomain, CallSign = Options.callSign, LastUsed = DateTime.UtcNow });
		}

		private static void save()
		{
			try {
				File.WriteAllText(path, JsonSerializer.Serialize(list, new JsonSerializerOptions { WriteIndented = true }));
			}
			catch (Exception e) {
				System.Diagnostics.Trace.WriteLine("Could not save servers: " + e.Message);
			}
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

		/// <summary>The password last used on this server, or the last password used anywhere.</summary>
		public static String passwordFor(String address)
		{
			SavedServer s = find(address);
			return s != null && s.Password != null ? s.Password : (Options.onlinePassword ?? "");
		}

		/// <summary>
		/// Saves (or updates) a server after a successful connection, so it is first in the list next time.
		/// </summary>
		public static void remember(String address, String callSign, String password)
		{
			SavedServer s = find(address);
			if (s == null) {
				s = new SavedServer { Name = address, Address = address };
				list.Add(s);
			}
			s.CallSign = callSign;
			s.Password = password ?? "";
			s.LastUsed = DateTime.UtcNow;
			save();
		}

		/// <summary>
		/// Lets the player pick a saved server, type a new address, or rename and remove saved servers.
		/// </summary>
		/// <returns>The address to connect to, or null if the player backed out.</returns>
		public static String chooseAddress()
		{
			while (true) {
				List<SavedServer> sorted = list.OrderByDescending(s => s.LastUsed).ToList();
				List<String> items = sorted.Select(s => s.Name == s.Address ? s.Name : s.Name + ", " + s.Address).ToList();
				int newIndex = items.Count;
				items.Add("Connect to a new server");
				if (sorted.Count > 0) {
					items.Add("Rename a saved server");
					items.Add("Remove a saved server");
				}
				String intro = sorted.Count == 0
					? "Choose a server. You have no saved servers yet; servers you connect to are saved here."
					: "Choose a server. " + sorted.Count + (sorted.Count == 1 ? " saved server." : " saved servers.");
				int choice = Common.GenerateMenu(intro, items.ToArray(), Common.getIncDecVol());
				if (choice == -1)
					return null;
				if (choice < newIndex)
					return sorted[choice].Address;
				if (choice == newIndex) {
					SapiSpeech.speak("Enter the IP address or domain to connect to.", SapiSpeech.SpeakFlag.interruptable);
					String address = Common.mainGUI.receiveInput();
					if (!String.IsNullOrWhiteSpace(address))
						return address.Trim();
					continue;
				}
				bool rename = choice == newIndex + 1;
				int which = Common.GenerateMenu(rename ? "Which server do you want to rename?" : "Which server do you want to remove?",
					items.Take(sorted.Count).ToArray(), Common.getIncDecVol());
				if (which == -1)
					continue;
				if (rename) {
					SapiSpeech.speak("Enter a name for " + sorted[which].Address + ".", SapiSpeech.SpeakFlag.interruptable);
					String name = Common.mainGUI.receiveInput(sorted[which].Name, false);
					if (!String.IsNullOrWhiteSpace(name)) {
						sorted[which].Name = name.Trim();
						save();
						SapiSpeech.speak("Renamed.", SapiSpeech.SpeakFlag.interruptable);
					}
				} else {
					list.Remove(sorted[which]);
					save();
					SapiSpeech.speak("Removed " + sorted[which].Name + ".", SapiSpeech.SpeakFlag.interruptable);
				}
			}
		}
	}
}
