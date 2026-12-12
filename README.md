# Three-D Velocity: a fighter jet simulator for blind and visually impaired players

Three-D Velocity (TDV) is an audio-only fighter jet game. You fly a jet at up to Mach 2, find enemies by sound, lock on, and fight, all with speech and 3D sound and nothing to see. It has a story mode, racing, death matches, training, and online multiplayer.

This repository is an **updated version** of the game. It runs on Windows, Mac and Linux, updates itself, and adds voice chat, gamepads, headphone 3D audio, accounts and leaderboards, and more realistic flight.

**Download:** [Windows](https://github.com/dark-inversion/Three-D-Velocity-Updated/releases/latest/download/ThreeDVelocity-win-x64.zip) · [Mac with Apple chip (M1 or newer)](https://github.com/dark-inversion/Three-D-Velocity-Updated/releases/latest/download/ThreeDVelocity-mac-apple-silicon.zip) · [Mac with Intel chip](https://github.com/dark-inversion/Three-D-Velocity-Updated/releases/latest/download/ThreeDVelocity-mac-intel.zip) · [Linux AppImage](https://github.com/dark-inversion/Three-D-Velocity-Updated/releases/latest/download/ThreeDVelocity-linux-x64.AppImage) · [all downloads and release notes](https://github.com/dark-inversion/Three-D-Velocity-Updated/releases/latest)

Website: https://dark-inversion.github.io/Three-D-Velocity-Updated/

## Contents

* [Credits and license](#credits-and-license)
* [What's new in this version](#whats-new-in-this-version)
* [Download and install](#download-and-install)
  * [Windows](#windows)
  * [Mac](#mac)
  * [Linux](#linux)
  * [Updating](#updating)
* [Getting started](#getting-started)
* [Keyboard controls](#keyboard-controls)
  * [Flying](#flying)
  * [Weapons and targeting](#weapons-and-targeting)
  * [Status readouts (HUD)](#status-readouts-hud)
  * [Game and sound](#game-and-sound)
  * [Online play](#online-play)
  * [Hand-to-hand fights](#hand-to-hand-fights)
* [Gamepads and flight sticks](#gamepads-and-flight-sticks)
* [Settings](#settings)
* [Playing online](#playing-online)
* [Hosting a server](#hosting-a-server)
* [Troubleshooting](#troubleshooting)
* [Building from source](#building-from-source)
* [About the original game](#about-the-original-game)
* [Parental advisory](#parental-advisory)

## Credits and license

Three-D Velocity was created by **Munawar Bijani** and his company BPCPrograms, and released in 2010. He later published it as open source at [munawarb/Three-D-Velocity](https://github.com/munawarb/Three-D-Velocity), with its sounds in [munawarb/Three-D-Velocity-Binaries](https://github.com/munawarb/Three-D-Velocity-Binaries). Everything that makes this game what it is, the story, the voices, the sound design, the music and the original code, comes from that team. This version would not exist without their work.

The project leaders were:

* Munawar Bijani: team lead, developer, and script author.
* Patrick Kelly: lead sound designer, and script co-author.
* Drew Weber: assistant sound designer.

The cast:

* Lee Davies as Captain Chase, Colonel Hustler, and Admiral O'Malley
* Patrick Kelly as Lieutenant Orion
* Drew Weber as First Lieutenant Turner
* Brett Donnelly as Julius Brutis, and the credits roll
* Eric Baud as the Radio Intercept Officer, also known as Senturian, and other members of the cast
* Munawar Bijani as Agent Bijani
* Juliette Arilis as main menu voice one
* Michael Breedlove as Colonel Trask, the Epsilon 2 clone, the radar voice, and main menu voice two
* Myla Bel'varno as main menu voice three, and Lieutenant Orion's fiancée
* Warren Logan as the Beta 9 clone, aircraft carrier control, and the bombing scene advisor
* Ryan Miller as the refuel tanker captain
* Schott Shade as aircraft carrier control
* Amanda Holland as Dr. Larson

Music by Patrick Kelly, Kelly John Sapergia, and Ben Breen.

Documentation testers: Søren Jensen and Tarrin Lorne. Beta testers: Mike Breedlove, Tj Squires, Ben Breen, Patrick Kelly, John Dwen Follis, Robert Collett, Igor Gueths, Ryan Conroy, Nick Killen, Ronald Kolesar, Krishna Jariwala, Søren Jensen, Lukáš Hosnedl, and Roland Engelsma.

The original team's special thanks go to Ronny Woods for military information from his own service, Ryan Miller for his connection to the U.S. Air Force, Lewis Briant for helping brainstorm the idea, Alexandre Mutel for the SharpDX library, and ioctlLR for the NVorbis Ogg decoder.

The game is dedicated to Munawar Bijani's twin, Muntazir Hussein Bijani, his father, Alihussein Rajabali Bijani, and his mother, Zeenat Alihussein Bijani.

This version also uses [SDL3](https://libsdl.org) (window, keyboard, gamepads and rumble on Mac and Linux), [OpenAL Soft](https://openal-soft.org) (sound on Mac and Linux, and headphone 3D audio), [Concentus](https://github.com/lostromb/concentus) (the Opus voice codec, for voice chat), and Speech Dispatcher on Linux.

### License and modification notice

Three-D Velocity is free software under the [GNU Affero General Public License, version 3](LICENSE) (AGPLv3). Copyright Munawar Bijani.

**This is a modified version.** It was changed in December 2026 by Cory ([dark-inversion](https://github.com/dark-inversion)), starting from the upstream repository's master branch (version 2.44). The main changes are listed under [What's new in this version](#whats-new-in-this-version), and every change is in this repository's [commit history](https://github.com/dark-inversion/Three-D-Velocity-Updated/commits/master) and [releases](https://github.com/dark-inversion/Three-D-Velocity-Updated/releases). The original authors are not responsible for these changes, and bugs in this version should be reported [here](https://github.com/dark-inversion/Three-D-Velocity-Updated/issues), not to the original project.

The AGPL also covers the multiplayer server. If you run a modified server for other people, you must offer them its source code.

## What's new in this version

The first release of this version is v1.1.0. Each release's notes are on the [Releases page](https://github.com/dark-inversion/Three-D-Velocity-Updated/releases), and [changelog.md](changelog.md) has the original game's history.

**Runs everywhere**

* The game now runs on .NET 10 instead of .NET Framework 4.7.2. Downloads include everything they need; you don't install .NET.
* A Windows version (64-bit).
* A Mac version, for Apple chips (M1 and newer) and Intel Macs, on macOS 14 (Sonoma) or newer. It speaks through VoiceOver, or the system voice when VoiceOver is off.
* A Linux version, as an AppImage or a folder (64-bit Intel/AMD, and ARM). It speaks through Speech Dispatcher, the speech service the Orca screen reader uses.
* The multiplayer server runs on Linux and Windows, unattended, with a config file, a systemd service and a Docker image.
* A built-in updater: the game tells you when a new version is out, and installs it if you want.

**Flying and fighting**

* Realistic flight, on by default: thrust, drag, gravity, g limits, stalls, a pitch rate that depends on speed, and landing gear that must be up above about 345 mph. Computer-flown jets use the same physics. You can turn it off in the in-flight options menu (press O). Online, the player who creates a game chooses it for that game.
* Missiles steer toward their target, and missiles and bullets now add the launching jet's own speed.
* Weapons need a closer aim: the hit zone around jets is 0.4 miles instead of 0.6.
* Flight physics bugs fixed, including stalls falling at three times real gravity and afterburners using four times too much fuel.

**Sound and controls**

* Headphone 3D audio (HRTF): with headphones, sounds above, below and behind you are easier to place. Turn it on in Settings.
* Pick which speakers or headphones and which microphone the game uses.
* Xbox, PlayStation, Switch Pro and most other gamepads, with rumble, and the buttons spoken by name.

**Online**

* Voice chat: hold backslash (\\) to talk to the other players. It uses UDP, and falls back to the game connection if UDP is blocked.
* Accounts: register your call sign on a server with a password, so nobody else can use it.
* Stats and leaderboards for kills, deaths, matches won, valor points and time played.
* Admin tools for server owners: kick, ban, announcements, message of the day, restart, and password resets.
* Saved servers: every server you join is remembered with your call sign, so you pick it from a list next time.
* Many multiplayer crashes and freezes fixed. A lost connection or a server that stops answering now returns you to the main menu instead of hanging the game.

## Download and install

Every release has these files. The links below always give the newest version.

| You have | Download |
| --- | --- |
| Windows 10 or 11 (64-bit) | [ThreeDVelocity-win-x64.zip](https://github.com/dark-inversion/Three-D-Velocity-Updated/releases/latest/download/ThreeDVelocity-win-x64.zip) |
| Mac with an Apple chip (M1 or newer) | [ThreeDVelocity-mac-apple-silicon.zip](https://github.com/dark-inversion/Three-D-Velocity-Updated/releases/latest/download/ThreeDVelocity-mac-apple-silicon.zip) |
| Mac with an Intel chip | [ThreeDVelocity-mac-intel.zip](https://github.com/dark-inversion/Three-D-Velocity-Updated/releases/latest/download/ThreeDVelocity-mac-intel.zip) |
| Linux, one file | [ThreeDVelocity-linux-x64.AppImage](https://github.com/dark-inversion/Three-D-Velocity-Updated/releases/latest/download/ThreeDVelocity-linux-x64.AppImage) |
| Linux, a folder (Intel or AMD) | [ThreeDVelocity-linux-x64.tar.gz](https://github.com/dark-inversion/Three-D-Velocity-Updated/releases/latest/download/ThreeDVelocity-linux-x64.tar.gz) |
| Linux, a folder (ARM) | [ThreeDVelocity-linux-arm64.tar.gz](https://github.com/dark-inversion/Three-D-Velocity-Updated/releases/latest/download/ThreeDVelocity-linux-arm64.tar.gz) |
| Server for Linux (Intel or AMD) | [TDVServer-linux-x64.tar.gz](https://github.com/dark-inversion/Three-D-Velocity-Updated/releases/latest/download/TDVServer-linux-x64.tar.gz) |
| Server for Linux (ARM, such as a Raspberry Pi) | [TDVServer-linux-arm64.tar.gz](https://github.com/dark-inversion/Three-D-Velocity-Updated/releases/latest/download/TDVServer-linux-arm64.tar.gz) |
| Server for Windows | [TDVServer-win-x64.zip](https://github.com/dark-inversion/Three-D-Velocity-Updated/releases/latest/download/TDVServer-win-x64.zip) |

[SHA256SUMS.txt](https://github.com/dark-inversion/Three-D-Velocity-Updated/releases/latest/download/SHA256SUMS.txt) lists each file's checksum.

### Windows

1. Download ThreeDVelocity-win-x64.zip.
2. Extract it anywhere you can write to, for example your Documents or Desktop folder. (Avoid Program Files: the updater can't replace files there.)
3. Open the ThreeDVelocity-win-x64 folder and run tdv.exe.

The game isn't signed with a Microsoft certificate, so Windows may say "Windows protected your PC" the first time. Choose "More info", then "Run anyway".

The folder also has TDVServer.exe, for hosting your own games. Settings, saved games and logs are kept in the `data` folder next to tdv.exe.

### Mac

1. Download the zip for your Mac: "apple-silicon" for M1 or newer, "intel" for older Macs. (Apple menu, About This Mac, shows the chip.)
2. Unzip it and move "Three-D Velocity" (the app) to your Applications folder.
3. Open the app once. macOS refuses, because the app isn't signed with an Apple Developer certificate. Close the message with Done or OK.
4. Open System Settings, go to Privacy & Security, and move down to the Security section. It says "Three-D Velocity was blocked to protect your Mac". Choose "Open Anyway", then confirm with your password or Touch ID.
5. From now on the app opens normally.

If you prefer the Terminal, this one command does the same as steps 3 and 4:

```
xattr -dr com.apple.quarantine "/Applications/Three-D Velocity.app"
```

With VoiceOver on, the game speaks through VoiceOver. With VoiceOver off, it uses the system voice set in System Settings, Accessibility, Spoken Content. If the arrow keys do nothing in the game, VoiceOver's Quick Nav may be on: press Left Arrow and Right Arrow together to turn it off.

Settings, saved games and logs are kept in `~/Library/Application Support/Three-D Velocity/data`. The zip also has "How to open on a Mac.txt" with these steps.

### Linux

The AppImage is one file. Make it executable once, then run it:

```
chmod +x ThreeDVelocity-linux-x64.AppImage
./ThreeDVelocity-linux-x64.AppImage
```

AppImages need FUSE 2. If it says "dlopen(): error loading libfuse.so.2", install `libfuse2t64` (Ubuntu 24.04 or newer), `libfuse2` (older Ubuntu and Debian) or `fuse-libs` (Fedora), or run it with `--appimage-extract-and-run`.

The tarball is a folder:

```
tar -xzf ThreeDVelocity-linux-x64.tar.gz
cd ThreeDVelocity-linux-x64
./tdv
```

Run `./install-desktop-entry.sh` from that folder to add the game to your applications menu.

The game speaks through Speech Dispatcher, so it uses the voice and rate you set up for Orca. If it is silent, install the `speech-dispatcher` package. You can keep Orca running while you play. Sound plays through PipeWire, PulseAudio or ALSA.

Settings, saved games and logs are kept in `~/.local/share/three-d-velocity/data`. The tarball also has "How to play on Linux.txt" with more details.

### Updating

When the game starts, it checks for a newer release. If there is one, it tells you before the main menu and offers "Update now", "Remind me next time" or "Skip this version". "Update now" downloads the right file, checks it against the release's checksums, closes the game, puts the new version in place and starts it again. Your settings, saved games and mission records are kept.

You can also update by hand: download the newest release and extract it over your old copy.

## Getting started

When the game first starts, it asks whether menus and status messages should use the original recorded voices ("self-voicing") or your screen reader. You can change this later.

Menus use the arrow keys, Enter to choose, and Escape to back out. Home and End jump to the top and bottom. Menus wrap around. F6 and F7 lower and raise the music.

The main menu has Start a new game, Load a saved game, Mode selection, Test speakers, Settings, Sound description, and Exit. Under Mode selection you'll find Racing mode, Death match mode, Training mode, Mission mode (the story), Autoplay mode, and Multiplayer mode. **Training mode** is the best place to start: it teaches the basics.

To take off: throttle up with Up Arrow, and once you pass 150 mph (press F2 to hear your speed), hold Page Down to climb. Raise the landing gear with G once you are above 1,000 feet, and press Home to level off.

The [original manual](https://htmlpreview.github.io/?https://github.com/munawarb/Three-D-Velocity-Binaries/blob/master/docs/documentation.htm) explains flying, weapons, refueling, landing and the story in depth. It describes the original game, so some details (such as the flight stick buttons below) have changed.

## Keyboard controls

These are the default keys. Most of them can be changed in Settings, Map keys. Keys marked "fixed" can't be changed.

### Flying

| Action | Key |
| --- | --- |
| Throttle up | Up Arrow |
| Throttle down | Down Arrow |
| Turn left (rudder) | Left Arrow |
| Turn right (rudder) | Right Arrow |
| Bank left | Left Shift + Left Arrow |
| Bank right | Left Shift + Right Arrow |
| Climb (nose up) | Page Down |
| Dive (nose down) | Page Up |
| Return to level flight | Home |
| Left barrel roll | Left Alt + Left Arrow |
| Right barrel roll | Left Alt + Right Arrow |
| Split-S | Left Alt + Down Arrow |
| Afterburners | A (full throttle also lights them) |
| Brake | Left Control |
| Landing gear up or down | G |
| Autopilot to a sector | N, then type the sector and press Enter |
| Auto elevation to your target's altitude | E |
| Request refuel and rearm | F (press again to call it off) |

### Weapons and targeting

| Action | Key |
| --- | --- |
| Fire | Space |
| Guns | 1 |
| Missiles | 2 |
| Laser tag system (LTS) | 3 |
| Cruise missile | 4 |
| Missile interceptor, when fitted | 5 |
| Lock on to a target (opens a list, nearest first) | L |
| Weapons radar (incoming missiles) | R |

### Status readouts (HUD)

Press a function key, or press Tab and then a letter. After Tab the game says "Status", and the next key reads that item. The F keys are fixed.

| Readout | Function key | Tab, then |
| --- | --- | --- |
| Position of your locked target | F1 | T |
| Speed | F2 | S |
| Altitude | F3 | A |
| Angle of attack | F4 | N |
| Your jet's integrity | F5 | H |
| Fuel | Alt + F1 | F |
| Ammunition for the current weapon | Alt + F2 | M |
| Race position | Alt + F3 | P |
| Engine integrity | Alt + F5 | I |
| Current sector | Shift + F1 | X |
| Lap number (racing) | Shift + F2 | L |
| Distance traveled | Shift + F3 | D |
| Course (heading in degrees) | Shift + F4 | C |
| Locked target's integrity | Shift + F5 | Tab, then H |
| Refuel calls left | | Shift + F |
| Climb or descent rate | | R |
| Bank angle | | B |
| Turn rate | | E |
| Turn radius | | U |
| Upright or inverted | | Z |
| Repeat the mission objective | | O |

Pressing Tab twice announces your locked target's name; then H reads its integrity.

### Game and sound

| Action | Key |
| --- | --- |
| Pause or resume | P |
| In-flight options (announcements, realistic flight, save and load) | O |
| Stop the current speech | Q |
| Switch point of view | V |
| Music quieter | F6 |
| Music louder | F7 |
| Skip a cut scene | Enter (fixed) |
| Leave the game | Escape (fixed) |

### Online play

| Action | Key |
| --- | --- |
| Push to talk (voice chat) | Hold Backslash (\\) (fixed) |
| Send a chat message | Grave accent (\`), the key left of 1 |
| Who's online (Enter on a name sends a private message) | W |
| Previous chat message | F8 |
| Next chat message | F9 |
| Copy the current chat message | F10 |
| Add a bot to the game | M |
| Remove a bot | Comma |
| Server admin menu, for admins, in the hangar | F3 |

### Hand-to-hand fights

In the story's close-quarters fights, the arrow keys move you, Space punches, holding Left Control grabs your opponent, and letting go of Left Alt throws them. H reads your health and T your opponent's.

## Gamepads and flight sticks

### Gamepads

Xbox, PlayStation, Switch Pro and most other gamepads work on Windows, Mac and Linux. Choose your gamepad in Settings, Change input device; each controller is listed by name. The default layout (Xbox name, then PlayStation name):

* Left stick: bank left and right; pull back to climb and push forward to dive. Let go to level off.
* Right stick, left and right: rudder (turn).
* Right trigger: throttle up. Left trigger: throttle down. The throttle stays where you leave it, and at full throttle the afterburners stay lit once you light them.
* A or Cross: fire. B or Circle: switch weapons, and back out of menus.
* X or Square: lock target. Y or Triangle: weapons radar.
* Left bumper or L1: brake. Right bumper or R1: afterburners.
* Left stick click or L3: landing gear. Right stick click or R3: stop speech.
* Menu or Options: pause. View or Create: options menu. Touchpad (PlayStation): autopilot to a sector.
* D-pad: moves through menus. In flight, up and down change the music volume, and left and right switch the point of view.

Everything else stays on the keyboard. To change a button, go to Settings, Map keys, and choose Gamepad. Each action is read with its current button, and the new button is spoken when you press it. The gamepad rumbles for the afterburners, g-forces, firing, hits and explosions.

### Flight sticks

The stick banks and pitches the jet, the rudder (or a twist of the stick) turns, the throttle lever sets the throttle, and the hat switch changes the point of view (left and right) and the music volume (up and down). Default buttons:

| Action | Button |
| --- | --- |
| Fire | 1 |
| Switch weapon | 2 |
| Lock on to a target | 3 |
| Options menu | 4 |
| Pause | 5 |
| Afterburners | 6 |
| Brake | 7 |
| Landing gear | 8 |
| Stop speech | 10 |
| Weapons radar | 11 |
| Auto elevation | 12 |
| Autopilot to a sector | 13 |
| Request refuel and rearm | 14 |

Flight sticks with force feedback get it on Windows. Gamepads and flight sticks keep separate button maps (gpkeymap.tdv and jskeymap.tdv in the data folder; the keyboard's is keymap.tdv). "Restore default keymap" in the Map keys menu puts the defaults back.

## Settings

Settings, in the main menu, has:

* **Map keys**: change keyboard, gamepad or flight stick controls.
* **Change input device**: keyboard, gamepad or flight stick.
* **Change performance options**: helps if the sound stutters.
* **Select screen reader**: "Auto detect" speaks through your screen reader (NVDA or JAWS on Windows, VoiceOver on Mac, Speech Dispatcher on Linux). "Microsoft SAPI" uses the system voice (on Mac and Linux, the system's own speech).
* **Headphone 3D audio**: on or off. Best with headphones.
* **Audio devices**: choose your speakers or headphones (takes effect when you restart the game), your microphone, and turn voice chat on or off.

In flight, the options menu (O) has the announcement settings, Realistic flight on or off, and in Mission mode, Save game and Load game.

## Playing online

1. In the main menu, choose Mode selection, then Multiplayer mode.
2. Pick a server from your saved servers (the last one you used is at the top), or choose "Connect to a new server" and type its address.
3. Type your call sign, and a password. The first time you use a password on a server, it registers your call sign there, and from then on nobody else can use it without your password. Leave the password blank to play as a guest; guests can fly, but their stats aren't saved. The connection isn't encrypted, so don't reuse a password you use anywhere else.

You arrive in the hangar. From there you can connect to the free-for-all game, join an existing game, start a new game (death match or team death match; you choose whether it uses realistic flight), hear stats and leaderboards, or join or create a chat room. Admins also get "Server admin".

The game connects on TCP port 4444, and tries 4445, 4567, 6969 and 32000 if that fails. Voice chat uses the same port number over UDP.

## Hosting a server

The server is a small program with no screen of its own. It runs on Linux or Windows, needs no .NET install, and can run unattended.

### Quick start on a Linux VPS

```
wget https://github.com/dark-inversion/Three-D-Velocity-Updated/releases/latest/download/TDVServer-linux-x64.tar.gz
tar -xzf TDVServer-linux-x64.tar.gz
cd TDVServer-linux-x64
./TDVServer
```

Use TDVServer-linux-arm64.tar.gz on ARM machines. On Windows, run TDVServer.exe from the game's folder, or from TDVServer-win-x64.zip.

### Firewall

Open the ports for TCP (the game) and UDP (voice chat). With ufw:

```
sudo ufw allow 4444/tcp
sudo ufw allow 4444/udp
sudo ufw allow 4445
sudo ufw allow 4567
sudo ufw allow 6969
sudo ufw allow 32000
```

(`sudo ufw allow 4445` with no protocol opens both TCP and UDP.) Players connect to 4444 first, so 4444 is the one that matters most. If UDP is blocked, voice chat still works over the game connection, just with a bit more delay.

### Options

Every option can be given on the command line, as a `TDV_` environment variable, or as a `name = value` line in a config file passed with `--config`. If an option is set in more than one place, the command line wins over the environment, which wins over the config file.

| Option | Environment variable | What it does | Default |
| --- | --- | --- | --- |
| `--config <file>` | `TDV_CONFIG` | Read options from this file. A relative `data-dir` in it is relative to the file. | `tdvserver.conf` next to the server program, otherwise `/etc/tdvserver/tdvserver.conf` on Linux, if either exists |
| `--ports <list>` | `TDV_PORTS` | TCP ports to listen on, separated by commas. Voice chat uses the same numbers over UDP. | 4444,4445,4567,6969,60385,32000 |
| `--bind <address>` | `TDV_BIND` | Address to listen on. | 0.0.0.0 (all) |
| `--log <levels>` | `TDV_LOG` | info, debug, error, chat, messages, all or none, separated by commas. | none |
| `--data-dir <folder>` | `TDV_DATA_DIR` | Where logs, `settings`, `players.json` and `bans.json` are kept. The server prints the full path of `players.json` when it starts. | the folder the server program is in (or the current folder, if an older `players.json` is only there) |
| `--log-to-file <true/false>` | `TDV_LOG_TO_FILE` | Write log and chat files to the data folder. | true |
| `--interactive <true/false>`, or `--non-interactive` | `TDV_INTERACTIVE` | Read admin commands typed into the server window (type `help` to list them). | only in a terminal |
| `--motd <text>` | `TDV_MOTD` | Message of the day, sent to players when they log on. | saved value |
| `--timeout <seconds>` | `TDV_TIMEOUT` | How long to wait for a player's data before giving up. | saved value |
| `--admins <call signs>` | `TDV_ADMINS` | Call signs that are admins, separated by commas. Each only counts if it was already registered when the server started. | none |
| `--allow-guests <true/false>` | `TDV_ALLOW_GUESTS` | Let players log on without a password. | true |
| `--realistic-flight <true/false>` | `TDV_REALISTIC_FLIGHT` | Realistic flight in the free-for-all game. (Players who create a game choose for that game.) | true |
| `--voice-chat <true/false>` | `TDV_VOICE_CHAT` | Pass voice chat between players. | true |
| `--max-players <n>` | `TDV_MAX_PLAYERS` | Most players on at once (0 = no limit). | 100 |
| `--max-per-address <n>` | `TDV_MAX_PER_ADDRESS` | Most connections from one internet address, logging on or playing (0 = no limit). Players in one house share an address. | 8 |
| `--new-accounts-per-hour <n>` | `TDV_NEW_ACCOUNTS_PER_HOUR` | New call signs one address may register per hour (0 = no limit). | 5 |
| `--allow-unencrypted <true/false>` | `TDV_ALLOW_UNENCRYPTED` | Let older games that don't encrypt log on. Set it to false once your players have updated. | true |
| `--anti-cheat <watch/enforce/off>` | `TDV_ANTI_CHEAT` | `watch` logs flight data that looks like cheating; `enforce` also drops it, refuses false kill credit and kicks players who keep it up. | watch |
| `--reset-password <call sign>` | | Give a player a one-time code (printed) to log on with, then exit. Stop the server first. | |
| `--version` | | Print the server version and exit. | |
| `--help` | | List the options and exit. | |

An example config file is [TDV/TDVServer/deploy/tdvserver.conf.example](TDV/TDVServer/deploy/tdvserver.conf.example).

### Encryption

Connections are encrypted, so passwords and voice chat keys can't be read on the way. There's nothing to set up: the first time the server starts, it makes its own key, `tdvserver-key.pfx`, in the data folder, and prints its fingerprint. Back that file up along with `players.json`.

The game remembers each server's key the first time it connects, the way SSH does. If the key is ever different, or a server that used to encrypt stops, the game warns the player and asks before logging on, because that can mean someone is trying to intercept the connection. If you reinstall the server without restoring `tdvserver-key.pfx`, players get that warning once and can choose to trust the new key.

Older games (before encryption) can still log on unencrypted while `allow-unencrypted` is true, which is the default. Once your players have updated, set `allow-unencrypted = false` so passwords are never sent in the clear. Voice chat sound sent over UDP isn't encrypted.

### Anti-cheat

Each game works out whether its own plane was hit, so a cheater can't make their shots hit someone else. The server doesn't fly anything itself (that would add lag and load), but it checks every flight update cheaply for things no honest game sends:

- a speed faster than any plane can fly, or a jump across the map
- an update for a plane that isn't the sender's (their own, or a bot they fly)
- more missiles, laser shots, cruise missiles or interceptors than a plane carries between landings, or firing faster than possible
- damage points going back up in the middle of a flight
- "I was shot down by X" when X hadn't fired at them, which is how two friends could pad the leaderboard

It starts in `watch` mode: it only logs what it notices (`Anti-cheat (watch): ...`) and blocks nothing. Type `suspects` in the server window to see a summary. Once you've played some real games and it hasn't flagged honest players, set `anti-cheat = enforce`. It will then drop that data, refuse the false kill credit, and remove a player after 10 problems in 2 minutes.

What it can't catch: a game that ignores the hits on its own plane. Stopping that would need the server to fly every missile itself.

### Becoming an admin

1. Log on to the server with your call sign and a password, which registers it.
2. Add your call sign to the config file: `admins = YourCallSign` (several are separated by commas), and restart the server. (Or type `makeadmin YourCallSign` in the server window.) A name in `admins` only counts if it was registered when the server started, so nobody can become an admin by registering your call sign before you do. The server says so when it starts if a name in `admins` isn't registered yet.
3. In the hangar, press F3 or choose "Server admin". You can kick or ban a player, lift a ban, send an announcement, set the message of the day, restart the server with a countdown, or reset a player's password.

Bans cover both the call sign and the IP address, and last an hour, a day, a week, 30 days or forever. Admins can't kick or ban each other. If you forget your own password, stop the server, run `TDVServer --config /etc/tdvserver/tdvserver.conf --reset-password YourCallSign`, and start it again. It prints a one-time code: log on with the code, then choose Stats and leaderboards, then Change my password. Resetting someone else's password from the admin menu works the same way: you hear the code to pass on to them privately.

The server also protects itself from floods: a few wrong passwords in a minute from one address make it wait, a call sign that gets many wrong passwords is locked for 15 minutes for addresses it hasn't logged on from, chat is limited to 500 characters and a few messages every few seconds, and a game can have at most 16 bots. New passwords need at least 6 characters (older, shorter ones still work).

When you run the server yourself in a terminal (or in `screen`), you can also type admin commands into its window. Type `help` to list them: `players`, `kick <name> [reason]`, `ban <name> [minutes] [reason]`, `bans`, `unban <number or name>`, `announce <text>`, `message`, `resetpassword <name>`, `suspects`, `admins`, `makeadmin <name>`, `removeadmin <name>`, `restart <minutes>`, `shutdown` and `exit`. `makeadmin` and `removeadmin` are saved in `players.json`, so they last after restarts; someone listed in the `admins` option stays an admin until they're taken out of it. The system service has no window to type into, so use the game's admin menu there.

### Running it as a service (systemd)

The extracted TDVServer-linux-x64 folder already has the two files you need, `tdvserver.conf.example` and `tdvserver.service` (they are also in [TDV/TDVServer/deploy](TDV/TDVServer/deploy)). From inside that folder:

```
sudo install -m 755 TDVServer /usr/local/bin/TDVServer
sudo install -D -m 644 tdvserver.conf.example /etc/tdvserver/tdvserver.conf
sudo install -m 644 tdvserver.service /etc/systemd/system/tdvserver.service
sudo systemctl daemon-reload
sudo systemctl enable --now tdvserver
```

Edit `/etc/tdvserver/tdvserver.conf` to set `admins` and anything else, then `sudo systemctl restart tdvserver`. Watch the log with `journalctl -u tdvserver -f`. The service keeps its data in `/var/lib/tdvserver`, and starts the server again when an admin restarts it from the game.

To update the server later, download and extract the newest TDVServer-linux-x64.tar.gz, then:

```
sudo systemctl stop tdvserver
sudo install -m 755 TDVServer /usr/local/bin/TDVServer
sudo systemctl start tdvserver
```

Players and the server must be on the same version: an older game can't log on to a newer server, and the other way round.

### Docker

From a copy of this repository:

```
docker build -t tdvserver -f TDV/TDVServer/Dockerfile .
docker run -d --name tdvserver -p 4444:4444/tcp -p 4444:4444/udp -p 4445:4445 -v tdvdata:/data tdvserver
```

Add more `-p` options for the other ports, and pass options as environment variables, for example `-e TDV_ADMINS=YourCallSign`.

### Data files

The data folder holds `players.json` (accounts and stats; passwords are stored only as salted hashes), `bans.json`, the saved `settings`, and daily log files. Back up `players.json` and `bans.json` if you move the server.

## Troubleshooting

* **Windows: an XAudio2 or DirectX error at start-up.** Install the [DirectX End-User Runtime](https://www.microsoft.com/en-us/download/details.aspx?id=35).
* **Mac: "cannot be opened" or "damaged".** Follow the [Mac steps](#mac). Make sure you downloaded the right zip for your chip. To see an error message, run `"/Applications/Three-D Velocity.app/Contents/MacOS/tdv"` in Terminal.
* **Linux: no speech.** Install `speech-dispatcher`, and check that `spd-say hello` speaks.
* **Can't connect to a server.** Check that the server's firewall allows TCP port 4444. To wait longer for a slow server, set `TDV_RESPONSE_TIMEOUT` to the number of seconds (the default is 20).
* **Detailed log.** Start the game with `TDV_TRACE=1` set, and it writes `trace.log` to its data folder. On Windows: `set TDV_TRACE=1` then `tdv.exe` in a Command Prompt in the game's folder.
* **Turn off the update check.** Set `TDV_NO_UPDATE_CHECK=1`.
* **Keep settings somewhere else**, for example for a portable copy: set `TDV_DATA_DIR` to a folder.

Report bugs on the [Issues page](https://github.com/dark-inversion/Three-D-Velocity-Updated/issues).

## Building from source

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download) and the sounds, which are in a submodule:

```
git clone --recursive https://github.com/dark-inversion/Three-D-Velocity-Updated.git
cd Three-D-Velocity-Updated
```

* Windows game: `dotnet build "TDV/Three-D Velocity.sln" -c Release` puts tdv.exe in TDV/Three-D-Velocity-Binaries, next to the sounds. For a self-contained folder: `dotnet publish "TDV/Three-D Velocity.csproj" -c Release -f net10.0-windows -r win-x64 -o out`, then copy the `s`, `maps`, `tracks` and `docs` folders and the two `nvdaControllerClient` DLLs from TDV/Three-D-Velocity-Binaries into it.
* Linux game: `linux/package.sh linux-x64 out` (set `APPIMAGETOOL` to also build the AppImage).
* Mac game: see `.github/workflows/client-macos.yml`.
* Server: `dotnet publish TDV/TDVServer/TDVServer.csproj -c Release -r linux-x64 -o out`.

The Windows game uses SharpDX (XAudio2 and DirectInput) for sound and input, with SDL3 for gamepads. The Mac and Linux games share one build that uses SDL3 and OpenAL Soft. Platform code is in shared/BPCSharedComponent/Platform.

GitHub Actions builds and tests every platform on each change. To publish a release, open the Actions tab, choose "Release", then "Run workflow", type a version such as `v1.2.0`, and confirm. The release notes are written automatically from the pull requests merged since the previous release; to write your own instead, add a file named after the version to [release-notes](release-notes), for example `release-notes/v1.2.0.md`, before running it.

## About the original game

From the original README, by Munawar Bijani:

> In 2007, as I was watching "Top Gun," I thought to myself: "How cool would it be if a blind person could fly a fighter jet?" Until this time, there had been no fighter jet simulators that blind people could play. So, a handful of friends and I embarked on the journey to create the world's first ever fully accessible fighter jet simulation.
>
> **We succeeded.** In 2010, my company at that time, BPCPrograms, released Three-D Velocity. It was complete with a story line and a minimally realistic fighter jet that the player controlled.
>
> Over time, we improved the simulator, and then in 2012 decided to redo most of it to make it more realistic. We also remastered the sounds to make them more real. This is how Three-D Velocity version 2 was born. Unfortunately, we were not able to release TDV 2 as planned, and the company was later dissolved.
>
> I decided to make TDV available as open source for two reasons. First, I feel that people can learn from what it has to offer. There is full support for flight controllers in this game, along with many other things that developers can benefit from. Second, flying a jet at mach-2 is a unique experience for blind people, and now that the company no longer exists, this is my best option to get TDV to people who will enjoy it.

### The story

The goal in Three-D Velocity is to shut down the Cloning Malice project, a privately funded project whose sole goal is to harness the power of today's scientific advances to build a new breed of superhuman soldiers, each clones of one another. The first attempt to shut the project down failed, and the world finds itself faced with the horrors of this project once again as the scientist behind it builds his army quicker than ever, and makes known his plans for world domination.

The player is Lieutenant Orion, a pilot at the center of an effort led by the United States to crash the project once again. The game follows Orion as he's sent on a mission to stage airstrikes on the project's headquarters.

### Features

* A real-time fighter jet that reaches Mach 2, with afterburners.
* Directional sound: hear missiles rocketing toward you, surface-to-air guns, and other aircraft speeding past.
* Auditory crosshairs to lock on to aircraft and land on runways and aircraft carriers.
* A radar that reads out the objects around you with human-recorded speech.
* A Radio Intercept Officer (RIO) who warns you in time to roll away from a missile.
* Guns, missiles, the laser tag system, and active-radar-guided cruise missiles that follow their targets.
* A weapons radar showing every missile coming toward you.
* Racing, Death Match, Training, Autoplay and Mission modes, and online multiplayer.
* Completely self-voicing: no screen reader is required.

## Parental advisory

Three-D Velocity contains adult-oriented cut scenes and is not suitable for minors; parental guidance is advised.
