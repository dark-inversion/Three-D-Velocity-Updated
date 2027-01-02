using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using TDV;

static class Program
{
	static int failures;

	static void check(String name, bool ok)
	{
		Console.WriteLine((ok ? "PASS " : "FAIL ") + name);
		if (!ok)
			failures++;
	}

	/// <summary>A store kept in memory, counting how often it's asked to keep something.</summary>
	sealed class FakeStore : ISecretStore
	{
		public Dictionary<String, String> kept = new Dictionary<String, String>();
		public int protects;
		public bool refuse;
		public String Description { get { return "the test store"; } }
		public String Protect(String key, String secret)
		{
			protects++;
			if (refuse)
				return null;
			kept[key] = secret;
			return "fake";
		}
		public String Unprotect(String key, String stored)
		{
			return stored == "fake" && kept.TryGetValue(key, out String s) ? s : null;
		}
		public void Forget(String key, String stored)
		{
			kept.Remove(key);
		}
	}

	static String json(List<SavedServer> servers)
	{
		return JsonSerializer.Serialize(servers);
	}

	static int Main()
	{
		DateTime t = new DateTime(2026, 12, 18, 0, 0, 0, DateTimeKind.Utc);
		FakeStore store = new FakeStore();

		// A save from an older version: passwords in plain text, one in the old single-login fields.
		List<SavedServer> servers = JsonSerializer.Deserialize<List<SavedServer>>(
			"[{\"Name\":\"vps\",\"Address\":\"vps.example\",\"CallSign\":\"Cory\",\"Password\":\"adminpass\",\"LastUsed\":\"2026-12-17T00:00:00Z\"}]");
		check("An older save logs on automatically by default", servers[0].AutoLogin);
		SavedLoginSecrets.AfterLoad(servers, store);
		check("An older save's password is read", servers[0].PasswordFor("Cory") == "adminpass");
		List<SavedServer> written = SavedLoginSecrets.ForSaving(servers, store, out int plain);
		String file = json(written);
		check("Saving moves the password out of servers.json", !file.Contains("adminpass") && plain == 0);
		check("The store keeps it under the server and call sign", store.kept.TryGetValue("vps.example/cory", out String k) && k == "adminpass");

		// Reading the file back gets the password from the store.
		List<SavedServer> back = JsonSerializer.Deserialize<List<SavedServer>>(file);
		check("Read back, nothing is lost", SavedLoginSecrets.AfterLoad(back, store) == 0);
		check("Read back, the password comes from the store", back[0].PasswordFor("Cory") == "adminpass");
		int before = store.protects;
		SavedLoginSecrets.ForSaving(back, store, out plain);
		check("An unchanged password isn't stored again", store.protects == before);
		back[0].Remember("Cory", "newpass", t);
		file = json(SavedLoginSecrets.ForSaving(back, store, out plain));
		check("A changed password is stored again, and still not in the file", store.protects == before + 1 && store.kept["vps.example/cory"] == "newpass" && !file.Contains("newpass"));

		// A guest (blank password) has nothing to protect.
		back[0].Remember("Visitor", "", t.AddMinutes(1));
		SavedLoginSecrets.ForSaving(back, store, out plain);
		check("A guest's blank password isn't sent to the store", !store.kept.ContainsKey("vps.example/visitor") && plain == 0);

		// Automatic log on: the last call sign used, with its saved password.
		check("Automatic log on uses the last call sign (a guest here)", back[0].AutomaticLogin()?.CallSign == "Visitor");
		back[0].UseNext("Cory", t.AddMinutes(2));
		check("Choosing a call sign makes it the automatic one", back[0].AutomaticLogin()?.CallSign == "Cory" && back[0].AutomaticLogin().Password == "newpass");
		back[0].AutoLogin = false;
		check("With automatic log on off, the game asks", back[0].AutomaticLogin() == null);
		back[0].AutoLogin = true;
		SavedLogin gone = back[0].Forget("Cory");
		store.Forget(SecretStores.KeyFor("vps.example", gone.CallSign), gone.Secure);
		check("Forgetting a call sign removes its password from the store", gone != null && !store.kept.ContainsKey("vps.example/cory"));
		check("After forgetting, the next call sign is used", back[0].AutomaticLogin()?.CallSign == "Visitor");
		check("Settings survive saving", JsonSerializer.Deserialize<List<SavedServer>>(json(SavedLoginSecrets.ForSaving(back, store, out plain)))[0].AutoLogin);

		// A store that can't be read back (Keychain item deleted, another Windows account): the game asks again.
		List<SavedServer> lost = JsonSerializer.Deserialize<List<SavedServer>>(
			"[{\"Name\":\"x\",\"Address\":\"x.example\",\"CallSign\":\"Ann\",\"Logins\":[{\"CallSign\":\"Ann\",\"Secure\":\"fake\"}]}]");
		check("A password the store lost is counted", SavedLoginSecrets.AfterLoad(lost, new FakeStore()) == 1);
		check("...and the game asks for it instead of logging on automatically", lost[0].AutomaticLogin() == null);

		// No store, or one that refuses: the password stays in the file, and the game is told.
		FakeStore refusing = new FakeStore { refuse = true };
		SavedServer p = new SavedServer { Name = "y", Address = "y.example" };
		p.Remember("Bo", "bopass", t);
		file = json(SavedLoginSecrets.ForSaving(new List<SavedServer> { p }, refusing, out plain));
		check("A refusing store leaves the password in the file and says so", file.Contains("bopass") && plain == 1);
		file = json(SavedLoginSecrets.ForSaving(new List<SavedServer> { p }, null, out plain));
		check("No store leaves the password in the file and says so", file.Contains("bopass") && plain == 1);

		// The welcome message is saved.
		p.LastMotd = "Welcome!";
		check("The last welcome message survives saving", JsonSerializer.Deserialize<List<SavedServer>>(file.Replace("\"LastMotd\":null", "\"LastMotd\":\"Welcome!\""))[0].LastMotd == "Welcome!"
			&& json(SavedLoginSecrets.ForSaving(new List<SavedServer> { p }, null, out plain)).Contains("Welcome!"));

		check("Mac quoting escapes quotes and backslashes", MacKeychainStore.quote("a \"b\" c\\d") == "\"a \\\"b\\\" c\\\\d\"");

		realStore();
		Console.WriteLine(failures == 0 ? "All secret store tests passed." : failures + " secret store tests failed.");
		return failures == 0 ? 0 : 1;
	}

	/// <summary>This computer's own store keeps and gives back a password with awkward characters.</summary>
	static void realStore()
	{
		const String secret = "pa ss\"w\\o'rd $HOME é";
		String key = SecretStores.KeyFor("test.example", "Tester " + Environment.ProcessId);
		ISecretStore store;
		String keychain = null;
		if (OperatingSystem.IsWindows())
		{
			store = new WindowsDpapiStore();
		}
		else if (OperatingSystem.IsMacOS())
		{
			// A throwaway keychain, so the test never touches the login keychain of the Mac it runs on.
			keychain = Path.Combine(Path.GetTempPath(), "tdv-test-" + Environment.ProcessId + ".keychain-db");
			SecretStores.run("/usr/bin/security", new[] { "create-keychain", "-p", "tdvtest", keychain }, null, out String o1);
			SecretStores.run("/usr/bin/security", new[] { "unlock-keychain", "-p", "tdvtest", keychain }, null, out String o2);
			store = new MacKeychainStore(keychain);
			// What security -i answers, so a failure below can be understood from the CI log.
			String probe = "add-generic-password -U -A -s \"TDV Probe\" -a \"probe key\" -w \"pro be\" " + MacKeychainStore.quote(keychain) + "\n"
				+ "find-generic-password -s \"TDV Probe\" -a \"probe key\" -w " + MacKeychainStore.quote(keychain) + "\n";
			int code = SecretStores.run("/usr/bin/security", new[] { "-i" }, probe, out String pout, out String perr);
			Console.WriteLine("security -i probe: exit " + code + "\n--- stdout:\n" + pout + "\n--- stderr:\n" + perr + "\n---");
			code = SecretStores.run("/usr/bin/security", new[] { "find-generic-password", "-s", "TDV Probe", "-a", "probe key", "-w", keychain }, null, out pout, out perr);
			Console.WriteLine("security direct find: exit " + code + "\n--- stdout:\n" + pout + "\n--- stderr:\n" + perr + "\n---");
		}
		else if (LinuxKeyringStore.Available())
		{
			store = new LinuxKeyringStore();
		}
		else
		{
			Console.WriteLine("SKIP real store: no secret-tool on this Linux system (the game keeps passwords in servers.json and says so)");
			return;
		}
		try
		{
			String stored = store.Protect(key, secret);
			if (store is MacKeychainStore)
			{
				Console.WriteLine("security after keeping: " + MacKeychainStore.LastAnswer);
				SecretStores.run("/usr/bin/security", new[] { "add-generic-password", "-h" }, null, out String help, out String helpErr);
				Console.WriteLine("add-generic-password help: " + help + helpErr);
			}
			if (stored == null && store is LinuxKeyringStore)
			{
				Console.WriteLine("SKIP real store: secret-tool is installed but no keyring answered");
				return;
			}
			check("Real store (" + store.Description + ") keeps a password", stored != null);
			check("Real store gives it back exactly", store.Unprotect(key, stored) == secret);
			check("Real store doesn't keep it as plain text", stored == null || !stored.Contains("ss\"w"));
			String again = store.Protect(key, "second");
			if (store is MacKeychainStore)
				Console.WriteLine("security after replacing: " + MacKeychainStore.LastAnswer);
			check("Real store replaces a kept password", again != null && store.Unprotect(key, again) == "second");
			store.Forget(key, again);
			if (!(store is WindowsDpapiStore))
				check("Real store forgets it", store.Unprotect(key, again) == null);
		}
		finally
		{
			if (keychain != null)
				SecretStores.run("/usr/bin/security", new[] { "delete-keychain", keychain }, null, out String o3);
		}
	}
}
