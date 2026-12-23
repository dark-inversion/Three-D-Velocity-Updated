using System;
using System.Collections.Generic;
using System.Text.Json;
using TDV;

/// <summary>
/// Checks saved logins (TDV/SavedLogins.cs): two accounts on one server, such as an admin call sign and a normal
/// one, each keep their own password. Before, only the last one used was kept, so the other was forgotten.
/// </summary>
static class SavedLoginTests
{
	public static void run(Action<String, bool, bool> check)
	{
		DateTime t = new DateTime(2026, 12, 14, 0, 0, 0, DateTimeKind.Utc);
		SavedServer s = new SavedServer { Name = "vps", Address = "vps.example" };
		s.Remember("Cory", "adminpass", t);
		s.Remember("Pilot", "playerpass", t.AddMinutes(1));
		check("Saved logins: the admin call sign keeps its password after logging on as another", true, s.PasswordFor("Cory") == "adminpass");
		check("Saved logins: the other call sign keeps its password", true, s.PasswordFor("Pilot") == "playerpass");
		check("Saved logins: call signs match in any case", true, s.PasswordFor(" cory ") == "adminpass");
		check("Saved logins: a call sign never gets another account's password", true, s.PasswordFor("Someone") == null);
		check("Saved logins: the last call sign is offered first", true, s.CallSign == "Pilot");
		check("Saved logins: both call signs are listed, newest first", true, String.Join(",", s.CallSigns()) == "Pilot,Cory");
		s.Remember("CORY", "newpass", t.AddMinutes(2));
		check("Saved logins: logging on again updates that call sign, not a new one", true, s.Logins.Count == 2 && s.PasswordFor("cory") == "newpass");

		// Changing a call sign on the server.
		SavedServer renamed = new SavedServer { Name = "vps", Address = "vps.example" };
		renamed.Remember("Other", "otherpass", t);
		renamed.Remember("Cory", "adminpass", t.AddMinutes(1));
		SavedLogin gone = renamed.Rename("cory", "Maverick");
		check("Changed call sign: keeps the password", true, renamed.PasswordFor("Maverick") == "adminpass");
		check("Changed call sign: the old one is no longer saved", true, renamed.PasswordFor("Cory") == null && gone != null && gone.CallSign == "Cory");
		check("Changed call sign: used for the next automatic log on", true, renamed.AutomaticLogin()?.CallSign == "Maverick");
		check("Changed call sign: other call signs are untouched", true, renamed.Logins.Count == 2 && renamed.PasswordFor("Other") == "otherpass");
		check("Changed call sign: only capitals keeps one login", true, renamed.Rename("Maverick", "MAVERICK") == null && renamed.CallSign == "MAVERICK" && renamed.Logins.Count == 2 && renamed.PasswordFor("maverick") == "adminpass");
		check("Changed call sign: a login that isn't saved changes nothing", true, renamed.Rename("Nobody", "Somebody") == null && renamed.Logins.Count == 2);

		// A save from v1.1.15 or earlier: one call sign and password, no Logins list.
		SavedServer old = JsonSerializer.Deserialize<SavedServer>("{\"Name\":\"vps\",\"Address\":\"vps.example\",\"CallSign\":\"Cory\",\"Password\":\"adminpass\"}");
		check("Older save: its password still fills in", true, old.PasswordFor("Cory") == "adminpass");
		old.Remember("Pilot", "playerpass", t);
		check("Older save: logging on as another call sign keeps the first one's password", true, old.PasswordFor("Cory") == "adminpass" && old.PasswordFor("Pilot") == "playerpass");

		// Survives being written to servers.json and read back.
		SavedServer back = JsonSerializer.Deserialize<List<SavedServer>>(JsonSerializer.Serialize(new List<SavedServer> { s }))[0];
		check("Saved logins: both passwords survive saving servers.json", true, back.PasswordFor("Cory") == "newpass" && back.PasswordFor("Pilot") == "playerpass");

		// Server names: a server saved under its address takes the name it gives itself; a player's own name stays.
		SavedServer byAddress = new SavedServer { Name = "vps.example", Address = "vps.example" };
		byAddress.ApplyServerName("The Dark Inversion Server");
		check("Server names: a server saved by its address takes its own name", true, byAddress.Name == "The Dark Inversion Server");
		byAddress.ApplyServerName("Dark Inversion Two");
		check("Server names: a new name from the server replaces the old one", true, byAddress.Name == "Dark Inversion Two");
		byAddress.Name = "My server";
		byAddress.ApplyServerName("Dark Inversion Three");
		check("Server names: a name the player chose is kept", true, byAddress.Name == "My server" && byAddress.ServerName == "Dark Inversion Three");
		byAddress.ApplyServerName(null);
		check("Server names: an older server that gives no name changes nothing", true, byAddress.Name == "My server");

		// The built-in server is always offered, once.
		int savedCount;
		List<SavedServer> fresh = SavedServer.WithBuiltIn(new List<SavedServer>(), out savedCount);
		check("Built-in server: a new player has tdvserver.duckdns.org to join", true, savedCount == 0 && fresh.Count == 1 && fresh[0].Address == "tdvserver.duckdns.org");
		List<SavedServer> withSaved = SavedServer.WithBuiltIn(new List<SavedServer> { s }, out savedCount);
		check("Built-in server: listed after the saved servers", true, savedCount == 1 && withSaved.Count == 2 && withSaved[1].Address == "tdvserver.duckdns.org");
		SavedServer builtInSaved = new SavedServer { Name = "Dark Inversion Server", Address = "TDVServer.duckdns.org" };
		List<SavedServer> once = SavedServer.WithBuiltIn(new List<SavedServer> { builtInSaved }, out savedCount);
		check("Built-in server: not listed twice once it's saved", true, savedCount == 1 && once.Count == 1);
		builtInSaved.ApplyServerName("The Dark Inversion Server");
		check("Built-in server: takes the server's own name", true, builtInSaved.Name == "The Dark Inversion Server");
	}
}
