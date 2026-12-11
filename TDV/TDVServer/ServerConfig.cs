/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*
* Changes (2026): New file. Adds non-interactive configuration for the server
* through command-line arguments, TDV_* environment variables and a key=value
* config file, so the server can run under systemd or in a container.
*/
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;

namespace TDVServer
{
	/// <summary>
	/// Server startup options. Sources are applied in this order, later ones winning:
	/// built-in defaults, config file, TDV_* environment variables, command-line arguments.
	/// </summary>
	public sealed class ServerConfig
	{
		public static readonly int[] DefaultPorts = { 4444, 4445, 4567, 6969, 60385, 32000 };

		public int[] Ports { get; private set; } = DefaultPorts;
		public IPAddress BindAddress { get; private set; } = IPAddress.Any;
		public LoggingLevels LogLevel { get; private set; } = LoggingLevels.indiscriminate;
		public string DataDirectory { get; private set; } = Directory.GetCurrentDirectory();
		public bool LogToFile { get; private set; } = true;
		/// <summary>Null means "auto": interactive only when stdin is a terminal.</summary>
		public bool? Interactive { get; private set; }
		/// <summary>Null means "not set here"; the saved settings file value is kept.</summary>
		public string MessageOfTheDay { get; private set; }
		/// <summary>Null means "not set here"; the saved settings file value is kept.</summary>
		public int? TimeoutSeconds { get; private set; }
		public string ConfigFile { get; private set; }
		/// <summary>Call signs that are admins once registered (logged on with a password).</summary>
		public string[] Admins { get; private set; } = new string[0];
		/// <summary>Whether players may log on without a password, as guests whose stats aren't saved.</summary>
		public bool AllowGuests { get; private set; } = true;
		/// <summary>If set, reset this player's password and exit instead of starting the server.</summary>
		public string ResetPassword { get; private set; }
		/// <summary>Whether free-for-all games use realistic flight. Hosts choose for their own games.</summary>
		public bool RealisticFlight { get; private set; } = true;
		/// <summary>Whether the server passes voice chat between players.</summary>
		public bool VoiceChat { get; private set; } = true;
		public bool ShowHelp { get; private set; }
		public bool ShowVersion { get; private set; }

		public bool IsInteractive
		{
			get { return Interactive ?? !Console.IsInputRedirected; }
		}

		private static readonly Dictionary<string, string> EnvironmentKeys = new Dictionary<string, string>
		{
			{ "TDV_PORTS", "ports" },
			{ "TDV_BIND", "bind" },
			{ "TDV_LOG", "log" },
			{ "TDV_DATA_DIR", "data-dir" },
			{ "TDV_LOG_TO_FILE", "log-to-file" },
			{ "TDV_INTERACTIVE", "interactive" },
			{ "TDV_MOTD", "motd" },
			{ "TDV_TIMEOUT", "timeout" },
			{ "TDV_ADMINS", "admins" },
			{ "TDV_ALLOW_GUESTS", "allow-guests" },
			{ "TDV_REALISTIC_FLIGHT", "realistic-flight" },
			{ "TDV_VOICE_CHAT", "voice-chat" },
		};

		public static string Usage
		{
			get
			{
				return
@"Usage: TDVServer [options]

Options (each can also be set as TDV_<NAME> environment variable or name=value line in a config file):
  --config <file>          Read options from a key=value file (env: TDV_CONFIG).
  --ports <list>           Comma-separated TCP ports. Default: 4444,4445,4567,6969,60385,32000.
  --bind <address>         Address to listen on. Default: 0.0.0.0.
  --log <levels>           Comma-separated: info,debug,error,chat,messages (or all, none).
  --data-dir <dir>         Where logs, 'settings', players.json and bans.json live. Default: current directory.
  --log-to-file <bool>     Write log and chat files to the data directory. Default: true.
  --interactive <bool>     Read admin commands from stdin. Default: auto (only when stdin is a terminal).
  --non-interactive        Same as --interactive false.
  --motd <text>            Message of the day sent to players on login.
  --timeout <seconds>      Seconds to wait for a client payload before giving up.
  --admins <list>          Comma-separated call signs that are admins once registered.
                           Admins use F3 in the game to kick, ban, announce and restart.
  --allow-guests <bool>    Let players log on without a password (stats not saved). Default: true.
  --reset-password <name>  Clear a player's password, then exit. Their next password becomes
                           the new one. Stop the server first.
  --realistic-flight <bool> Free-for-all games use realistic flight physics. Default: true.
                           (Players who create a game choose for that game.)
  --voice-chat <bool>      Pass voice chat between players over their game connection. Default: true.
  --version                Print the server version and exit.
  --help                   Print this help and exit.

Precedence: defaults < config file < environment < command line.
The server shuts down cleanly on SIGTERM or SIGINT.";
			}
		}

		public static ServerConfig Load(string[] args)
		{
			ServerConfig config = new ServerConfig();
			List<KeyValuePair<string, string>> cli = ParseArgs(args);

			// Find the config file first: command line wins over environment.
			string configFile = Environment.GetEnvironmentVariable("TDV_CONFIG");
			foreach (KeyValuePair<string, string> kv in cli)
				if (kv.Key == "config")
					configFile = kv.Value;
			if (!string.IsNullOrWhiteSpace(configFile)) {
				config.ConfigFile = Path.GetFullPath(configFile);
				if (!File.Exists(config.ConfigFile))
					throw new ConfigException("Config file not found: " + config.ConfigFile);
				int lineNumber = 0;
				foreach (string rawLine in File.ReadAllLines(config.ConfigFile)) {
					lineNumber++;
					string line = rawLine.Trim();
					if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";"))
						continue;
					int eq = line.IndexOf('=');
					if (eq <= 0)
						throw new ConfigException(String.Format("{0}:{1}: expected name=value", config.ConfigFile, lineNumber));
					config.Set(line.Substring(0, eq).Trim().ToLowerInvariant(), line.Substring(eq + 1).Trim(), "config file");
				}
			}

			foreach (KeyValuePair<string, string> kv in EnvironmentKeys) {
				string value = Environment.GetEnvironmentVariable(kv.Key);
				if (value != null)
					config.Set(kv.Value, value, kv.Key);
			}

			foreach (KeyValuePair<string, string> kv in cli)
				if (kv.Key != "config")
					config.Set(kv.Key, kv.Value, "--" + kv.Key);

			return config;
		}

		private static List<KeyValuePair<string, string>> ParseArgs(string[] args)
		{
			List<KeyValuePair<string, string>> result = new List<KeyValuePair<string, string>>();
			for (int i = 0; i < args.Length; i++) {
				string arg = args[i];
				if (!arg.StartsWith("--"))
					throw new ConfigException("Unexpected argument: " + arg);
				string name = arg.Substring(2).ToLowerInvariant();
				string value = null;
				int eq = name.IndexOf('=');
				if (eq >= 0) {
					value = arg.Substring(2 + eq + 1);
					name = name.Substring(0, eq);
				}
				switch (name) {
					case "help":
					case "version":
					case "non-interactive":
						result.Add(new KeyValuePair<string, string>(name, value ?? "true"));
						continue;
				}
				if (value == null) {
					if (i + 1 >= args.Length)
						throw new ConfigException("Missing value for --" + name);
					value = args[++i];
				}
				result.Add(new KeyValuePair<string, string>(name, value));
			}
			return result;
		}

		private void Set(string name, string value, string source)
		{
			try {
				switch (name) {
					case "ports":
						Ports = ParsePorts(value);
						break;
					case "bind":
						BindAddress = IPAddress.Parse(value);
						break;
					case "log":
						LogLevel = ParseLogLevels(value);
						break;
					case "data-dir":
						DataDirectory = Path.GetFullPath(value);
						break;
					case "log-to-file":
						LogToFile = ParseBool(value);
						break;
					case "interactive":
						Interactive = value.Trim().ToLowerInvariant() == "auto" ? (bool?)null : ParseBool(value);
						break;
					case "non-interactive":
						Interactive = !ParseBool(value);
						break;
					case "motd":
						MessageOfTheDay = value;
						break;
					case "timeout":
						int seconds = int.Parse(value, NumberStyles.Integer, CultureInfo.InvariantCulture);
						if (seconds <= 0)
							throw new FormatException("must be a positive number of seconds");
						TimeoutSeconds = seconds;
						break;
					case "admins":
						Admins = value.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
							.Select(a => a.Trim()).Where(a => a.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
						break;
					case "allow-guests":
						AllowGuests = ParseBool(value);
						break;
					case "reset-password":
						if (String.IsNullOrWhiteSpace(value))
							throw new FormatException("give the call sign whose password to reset");
						ResetPassword = value.Trim();
						break;
					case "realistic-flight":
						RealisticFlight = ParseBool(value);
						break;
					case "voice-chat":
						VoiceChat = ParseBool(value);
						break;
					case "help":
						ShowHelp = ParseBool(value);
						break;
					case "version":
						ShowVersion = ParseBool(value);
						break;
					default:
						throw new ConfigException("Unknown option '" + name + "' (from " + source + ")");
				}
			} catch (ConfigException) {
				throw;
			} catch (Exception e) {
				throw new ConfigException(String.Format("Invalid value '{0}' for {1} (from {2}): {3}", value, name, source, e.Message));
			}
		}

		private static int[] ParsePorts(string value)
		{
			int[] ports = value.Split(new[] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries)
				.Select(p => int.Parse(p, NumberStyles.Integer, CultureInfo.InvariantCulture))
				.Distinct()
				.ToArray();
			if (ports.Length == 0)
				throw new FormatException("no ports given");
			foreach (int p in ports)
				if (p < 1 || p > 65535)
					throw new FormatException("port " + p + " is out of range");
			return ports;
		}

		public static LoggingLevels ParseLogLevels(string value)
		{
			LoggingLevels levels = LoggingLevels.indiscriminate;
			foreach (string raw in value.Split(new[] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries)) {
				switch (raw.Trim().ToLowerInvariant()) {
					case "none":
						break;
					case "messages":
						levels |= LoggingLevels.messages;
						break;
					case "info":
						levels |= LoggingLevels.info;
						break;
					case "error":
						levels |= LoggingLevels.error;
						break;
					case "chat":
						levels |= LoggingLevels.chat;
						break;
					case "debug":
						levels |= LoggingLevels.debug;
						break;
					case "all":
						levels |= LoggingLevels.messages | LoggingLevels.info | LoggingLevels.error | LoggingLevels.chat | LoggingLevels.debug;
						break;
					default:
						throw new FormatException("unknown log level '" + raw + "'");
				}
			}
			return levels;
		}

		private static bool ParseBool(string value)
		{
			switch (value.Trim().ToLowerInvariant()) {
				case "1":
				case "true":
				case "yes":
				case "on":
					return true;
				case "0":
				case "false":
				case "no":
				case "off":
					return false;
			}
			throw new FormatException("expected true or false");
		}

		public string Describe()
		{
			return String.Format(CultureInfo.InvariantCulture,
				"ports={0} bind={1} log={2} data-dir={3} log-to-file={4} interactive={5} realistic-flight={7} voice-chat={8} allow-guests={9}{6}",
				String.Join(",", Ports), BindAddress, LogLevel, DataDirectory, LogToFile, IsInteractive,
				ConfigFile != null ? " config=" + ConfigFile : "", RealisticFlight, VoiceChat, AllowGuests);
		}
	}

	public sealed class ConfigException : Exception
	{
		public ConfigException(string message) : base(message) { }
	}
}
