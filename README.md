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
* [Race tracks and the track editor](#race-tracks-and-the-track-editor)
* [Gamepads and flight sticks](#gamepads-and-flight-sticks)
* [Settings](#settings)
* [Strike missions and the mission editor](#strike-missions-and-the-mission-editor)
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

This version also uses [SDL3](https://libsdl.org) (window, keyboard, gamepads and rumble on Mac and Linux), [OpenAL Soft](https://openal-soft.org) (sound on Mac and Linux, and headphone 3D audio), [Concentus](https://github.com/lostromb/concentus) (the Opus voice codec, for voice chat), Speech Dispatcher on Linux, and [Prism](https://github.com/ethindp/prism) (Mozilla Public License 2.0; its source code is at that link) through [Refractor](https://github.com/trypsynth/refractor) for the Prism speech choice on Windows. The Prism choice is based on work by [johanntan](https://github.com/johanntan). The licenses of Prism and the libraries in it are in the Windows download's `licenses` folder.

The safer saving and loading of the story and its scores, and the fix for the speed brake coming on in race turns, come from [Michael (MG) Bledig](https://github.com/mg-bledig/Three-D-Velocity)'s fixes to the original game.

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
* A Linux version, as an AppImage or a folder (64-bit Intel/AMD, and ARM). It speaks through Speech Dispatcher, which works with any Linux screen reader, or straight through Orca or Linda.
* The multiplayer server runs on Linux and Windows, unattended, with a config file, a systemd service and a Docker image.
* A built-in updater: the game tells you when a new version is out, and installs it if you want.

**Flying and fighting**

* Realistic flight, on by default: thrust, drag, gravity, g limits, stalls, a pitch rate that depends on speed, and landing gear that must be up above about 345 mph (300 knots on the speed key). Computer-flown jets use the same physics. You can turn it off in Settings on the main menu, or in the in-flight options menu (press O). Online, the player who creates a game chooses it for that game. Training and the tutorial ask each time whether to fly with realistic flight or the simpler classic handling they were first made for. With realistic flight a split-S costs thousands of feet, more the faster you go, just as in a real jet.
* Choose your jet (main menu, or the hangar online): the original F-16, F-15 Eagle, Su-27 Flanker, A-10 Thunderbolt 2, F-22 Raptor or Gripen. Each has its own top speed, acceleration, armor, weapons, realistic-flight handling and engine sound, and a spoken description. Online, other players hear your jet and its armor counts. The experimental X-29 is unlocked by finishing the story mission (for offline play) or by 25 kills in a server's stats (on that server). A host can make everyone in their game fly the host's jet. Training and the tutorial always use the original jet. "About the jets" in Tutorial and controls reads them all.
* Landing gear goes up or down at any height. (The original game only allowed it below 1,000 feet.) With realistic flight it still has to be up above about 345 mph (300 knots on the speed key).
* Missiles steer toward their target with realistic flight. With classic flight they fly straight along your heading, as in the original, so line the target up dead ahead before you fire, unless you set Missile guidance to heat-seeking (Settings, or the in-flight options menu): then a missile with a lock steers toward its target, yours and the enemy's alike. Every heat-seeker, whoever fires it, loses a jet that gets more than 15 degrees off its nose, and flies at the height the jet was at when it was fired, so climbing or diving dodges it (missiles from radar stations and guard towers still hit within 300 feet of that height). Ground targets can't dodge. Online, the host's choice applies to everyone in the game; training and the tutorial always fly straight missiles. Missiles and bullets now add the launching jet's own speed.
* Aircraft, ground units and weapons fade with distance, whatever their height: clear up to about 5 miles, faint by 20, and silent from 30. You hear your own shots hit from any distance. The carrier fades sooner, from 2 miles. In the original, anything a few hundred feet above or below you was silent. The sound of a roll comes from the side you roll toward; in the original it always came from the left (Olivier Bert's fix).
* Radar stations fire at you at any height and aim where you will be (in the original they only fired at a jet within 300 feet of their height, and always due north). The refueler can be called 7 times in the story (was 5). Shift+F says how many refueler calls you have left (it used to say how many you had used; Olivier Bert's idea). The discovery and Julius cut scenes lower the game sound instead of silencing it, so your engine keeps going. In the original, every ground defense stops firing once the fight with Julius starts; set Ground defenses in the final fight (Settings) to keep the ones you left standing firing, and their shots can hit Julius too. As the manual says, you can have only one cruise missile in flight at a time (the original never enforced it), and so can Julius; other computer jets can still fire several.
* A missile that hits does 50 to 250 damage, not 0 to 300, so a hit always counts and the average is the same. Every pilot can have one cruise missile in the air at a time.
* Outside the story, a burst from your guns does 36 to 40 damage to computer enemies, the most with the target dead ahead. Computer pilots' guns, and everyone's in a game between players, do 32. Battleship shells do about 10 percent more than in the original, and a cruise missile flies 22.5 miles. The story missions keep their own strengths: 30 for guns, the original shells, and 30 miles for cruise missiles.
* The engine sound rises with your speed as well as your throttle, so top speed sounds different from the runway.
* Weapons need a closer aim: the hit zone around jets is 0.4 miles instead of 0.6.
* Flight physics bugs fixed, including stalls falling at three times real gravity and afterburners using four times too much fuel.

**Sound and controls**

* A spoken tutorial and a "try your controls" explorer, under Tutorial and controls in the main menu. Both name your own keys or buttons for the keyboard, gamepads and flight sticks.
* Headphone 3D audio (HRTF): with headphones, sounds above, below and behind you are easier to place. Turn it on in Settings.
* Pick which speakers or headphones and which microphone the game uses.
* Xbox, PlayStation, Switch Pro and most other gamepads, with rumble, and the buttons spoken by name.
* Settings profiles: save your controls (key map, gamepad or joystick buttons, keyboard or controller) under a name, and switch setups in one step from Settings.

**Learning and help**

* Practice range (under Mode selection): three slow target jets fly the circuit and never fire back, so you can practise locking on and shooting before facing real computer pilots. At the end the game tells you how many you hit and how long it took.
* Race tracks: eleven new tracks from easy to expert, plus a spoken race track editor (on the main menu) for making your own and sharing them as files. See [Race tracks and the track editor](#race-tracks-and-the-track-editor).
* Strike missions (under Mode selection): short missions against ground targets, ships, choppers and fighters, with a spoken briefing at the start and a spoken result at the end. Twenty come with the game, from easy to expert, including clearing SAM sites, stopping a tank column, cutting a supply line, sinking an enemy carrier, an intercept, defending the carrier and a night strike, and [four big battles](#full-squad-missions) you fly with a full squad of allies. Missions can have up to 8 allies, fighters and choppers, that you command from a squad menu, allied ground units and battleships that fight on their own, and enemy fighters can fly any of the game's jets. You can make your own with the spoken mission editor and share them as files (see [Strike missions and the mission editor](#strike-missions-and-the-mission-editor)).
* Key help: press H in flight to hear what the last few keys you pressed do, such as "Space: fire the selected weapon".
* What just happened: press Backspace in flight to hear the last announcement again. Keep pressing to go further back.

**Online**

* Voice chat: hold backslash (\\) to talk to the other players. It uses UDP, and falls back to the game connection if UDP is blocked. Alt+F6 and Alt+F7 change how loud other players are. The game says each player's call sign when they start talking (turn this off under Audio devices in Settings). Several people talking at once are all heard together. If your microphone sends only silence (usually because the system hasn't given the game permission to use it), the game tells you.
* Accounts: register your call sign on a server with a password, so nobody else can use it.
* Stats and leaderboards for kills, deaths, matches won, valor points and time played.
* Admin tools for server owners: kick, ban, announcements, message of the day, restart, password resets, permanent chat rooms, and adding race tracks and strike missions to the server.
* Saved servers: every server you join is remembered with your call sign, so you pick it from a list next time and the game logs you on by itself. Saved passwords are kept in the Keychain, the Linux keyring or encrypted with your Windows account. The Dark Inversion Server is built in, so it's in the list from the first time you play.
* Encrypted connections, so passwords can't be read on the way, and anti-cheat checks on the server.
* Private messages to anyone on the server, wherever they are (W, and Shift+W to reply), their stats, and muting a player's chat and voice.
* Every pilot's jet is said with their name, such as "Dana, F-15" (see [Which jet everyone is flying](#which-jet-everyone-is-flying)).
* Chat rooms that work with your screen reader on every computer, with Tab between the message box, the history and the list of who's there.
* Online races: the server times every racer and decides the finishing order.
* Death match scoring: last jet standing (the original), timed, or first to a number of kills, with pilots coming back into the fight in the timed and kill target games.
* Co-op strike missions: fly a strike mission together with other pilots, with targets shared between you and the server deciding the result. The host can fly a mission they made themselves, and admins can add missions to the server for everyone.
* Many multiplayer crashes and freezes fixed. A lost connection or a server that stops answering now returns you to the main menu instead of hanging the game. Players who sit idle in the hangar or a chat room stay connected.
* On Windows, the game ignores keys and controller buttons while another program is in front, so typing in another window after Alt+Tab doesn't fly your jet.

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

The game speaks with Apple speech, the Mac's built-in speech engine, and waits for each line to finish. Choose its voice and speed in Settings, Speech. The backups there are System voice (the say command) and VoiceOver announcements (which can cut long lines off). If the arrow keys do nothing in the game, VoiceOver's Quick Nav may be on: press Left Arrow and Right Arrow together to turn it off.

Settings, saved games and logs are kept in `~/Library/Application Support/Three-D Velocity/data`. The zip also has "How to open on a Mac.txt" with these steps.

### Linux

The AppImage is one file. Make it executable once, then run it:

```
chmod +x ThreeDVelocity-linux-x64.AppImage
./ThreeDVelocity-linux-x64.AppImage
```

If it says "No suitable fusermount binary found", the game still starts, a little slower. To avoid that, install the `fuse3` package.

The game needs Ubuntu 22.04, Debian 12, Fedora 35 or anything newer, with Speech Dispatcher (speech), PulseAudio's or ALSA's library (sound) and OpenSSL (online play and updates). Desktops normally have all of these. If something is missing, the AppImage offers to install it when it starts; with the folder download below, run `./check-requirements.sh`.

The tarball is a folder:

```
tar -xzf ThreeDVelocity-linux-x64.tar.gz
cd ThreeDVelocity-linux-x64
./tdv
```

Run `./install-desktop-entry.sh` from that folder to add the game to your applications menu.

The game speaks through Speech Dispatcher, the speech service Orca, Fenrir, Speakup and other Linux screen readers use, with Speech Dispatcher's own voice and rate (set with `spd-conf`). To hear the game in your screen reader's own voice instead, choose "Orca" (Orca 49 or later) or "Linda" in Settings > Speech > Speak with; if that screen reader isn't running, the game falls back to Speech Dispatcher. If it is silent, install the `speech-dispatcher` package. You can keep Orca running while you play. Sound plays through PipeWire, PulseAudio or ALSA.

Settings, saved games and logs are kept in `~/.local/share/three-d-velocity/data`. The tarball also has "How to play on Linux.txt" with more details.

### Updating

When the game starts, it checks for a newer release. If there is one, it tells you before the main menu and offers "Update now", "Remind me next time" or "Skip this version". "Update now" downloads the right file, checks it against the release's checksums, closes the game, puts the new version in place and starts it again. Your settings, saved games and mission records are kept.

You can also update by hand: download the newest release and extract it over your old copy.

## Getting started

When the game first starts, it asks whether menus and status messages should use the original recorded voices ("self-voicing") or your screen reader. If you pick your screen reader, it also asks how fast your screen reader talks (slow, normal, fast or very fast), so the game waits the right time before it speaks again. If speech gets cut off, or the game is slow to go on, change it in Settings, Speech, Screen reader speed, which can also time your screen reader reading a sentence. You can change all of this later.

Menus use the arrow keys, Enter to choose, and Escape to back out. Home and End jump to the top and bottom. A letter jumps to the next option starting with it (in the lock list, the target's name, not its number); press it again for the one after. Letters only move, so you still press Enter to choose. In the hangar, W lists who's on the server instead, as does Who's online in the menu. Menus wrap around. F6 and F7 lower and raise the music, Shift+F6 and Shift+F7 the game sounds, and Alt+F6 and Alt+F7 voice chat.

The main menu has Start a new game, Load a saved game, Mode selection, Test speakers, Settings, Tutorial and controls, Race track editor, Sound description, Choose your jet, and Exit. Under Mode selection you'll find Racing mode, Death match mode, Training mode, Mission mode (the story), Autoplay mode, Multiplayer mode, the Practice range, and Strike missions. Exit, or Escape in the main menu, asks whether you really want to quit.

**Tutorial and controls** is the best place to start. The game offers it once when it first starts. It has:

* **The tutorial**: a practice flight that talks you through eight lessons (the basics, taking off, speed and throttle, turning and banking, finding your way, aerobatics, combat and landing), using your speech settings. It names your own keys or buttons from your key map, whether you play with the keyboard, a gamepad or a flight stick, and waits for you to do each step. If you seem stuck it gives you a hint. During the tutorial, the options menu key (O, or View on an Xbox pad) opens the tutorial menu to repeat an instruction or skip a step or lesson, and Backspace (or F12) repeats the last instruction or hint. Press Backspace again quickly to go back through earlier announcements. You can start at any lesson, and carry on later from where you got to. If you crash, the game offers to try that lesson again (the landing lesson starts at 6,000 feet, close to the runway), start over, or go back to the main menu. The original recorded training does the same: a crash lets you try that part of the flight again, such as the landing, instead of starting from the runway.
* **Try your controls**: press any key, button, stick, trigger or D-pad direction to hear what it does in a flight, without anything happening. Press Escape (or the back button) twice in a row to leave.
* **List all controls**, and **Online play basics**.

Training mode, under Mode selection, is the original game's recorded training, which names keyboard keys.

After the tutorial, try the **Practice range** under Mode selection: three slow target jets fly the circuit without firing back, so you can practise locking on and shooting before a death match.

Then try a **Strike mission** under Mode selection. Pick one from the list (easiest first), listen to the briefing, and take off. During the mission, press Tab then O to hear what's left to destroy, how much time is left, and where the carrier is. The game says each kill and what's left, and warns you when new enemies arrive. Pausing the game or opening a menu stops the mission clock too (online, nothing pauses), but it keeps running while you're on the carrier. When the refueler is close and the game stops for its radio call, press Enter or Q to skip the call.

To take off: throttle up with Up Arrow, and once you pass 150 mph (press F2 to hear your speed), hold Page Down to climb. Raise the landing gear with G once you are off the ground, and press Home to level off.

The speed key (F2) says your airspeed in knots, as a real cockpit does: 100 knots is about 115 mph. It is your speed along your flight path, so it reads true in steep climbs and dives too. The speeds the game asks for while you fly are in knots too. With a screen reader it also says your throttle as a percentage (0 is idle, 100 is full power).

To land: you can only land when the game sends you in to land, such as at the end of a race, when a fight ends, or in training and the tutorial. Your target is then the landing beacon at the runway. Touch down within 5 miles of it, right way up, with the gear down (G). With realistic flight, be at 215 knots or less with the nose no more than 10 degrees down; with classic flight, 345 knots or less with the nose no more than 30 degrees down. Descending speeds the jet up, so pull the throttle back as you go down. If a landing goes wrong, the game says why.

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
| Level the wings only, and keep climbing or descending | Left Shift + Home |
| Level the nose only: stop climbing or descending, and keep turning | End |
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
| Lock on to a target (opens a numbered list, nearest first) | L |
| Lock on to the next target, nearest first, without opening the list | K |
| Lock on to the previous target | Shift + K |
| Lock list shows all, enemies or allies (in free for all and death match: all, players or computer jets) | Apostrophe (Shift goes back) |
| Lock list shows all, air or surface targets | Semicolon (Shift goes back) |
| Weapons radar (incoming missiles) | R |
| Squad menu: command all your allies (strike missions that have them) | S |
| Dispatch menu: command one or some of your allies | D |

With the cruise missile selected, a solid tone means the target you are locked on to is tagged with the LTS and is within reach, so it can be fired: 22.5 miles, or 30 in the story missions. That is as far as the missile's fuel lasts, so a target flying away from you near the edge of it can still outrun it. Only one can be in the air at a time, for you and for computer pilots alike. Your tag is remembered when you switch to another target: the tone stops, and it comes back when you lock on to the tagged target again. Tagging another target replaces the tag.

With the missile interceptor selected, a solid tone means a cruise missile is coming at you and is within 10 miles. You don't need a lock, and it doesn't matter which way your jet points or whether the jet that fired it is still flying: press Space, and the interceptor goes for the nearest one. Each interceptor takes a different cruise missile, so the tone stops once there is one on its way to every missile in range. No tone means there is nothing to fire at, and pressing Space uses nothing up. The number of interceptors you carry is limited.

### Status readouts (HUD)

Press a function key, or press Tab and then a letter. After Tab the game says "Status", and the next key reads that item. The F keys are fixed.

| Readout | Function key | Tab, then |
| --- | --- | --- |
| Position of your locked target: clock direction, distance in miles, and height difference | F1 | T |
| Speed | F2 | S |
| Altitude | F3 | A |
| Angle of attack | F4 | N |
| Your jet's integrity | F5 | H |
| Position of your nearest ally, read like a locked target, without locking on: an allied fighter or chopper, another pilot in a co-op strike, a team mate in a team death match, or your carrier if no ally is in the air. On an Android phone it's "Nearest ally" under Readouts in the three-finger menu | = (Equals) | |
| Fuel | Alt + F1 | F |
| Ammunition for the current weapon | Alt + F2 | M |
| Race position | Alt + F3 | P |
| Engine integrity | Alt + F5 | I |
| Current sector | Shift + F1 | X |
| Lap number (racing) | Shift + F2 | L |
| Distance flown in miles (in a race, along the current straight). Not the distance to your target; use F1 for that | Shift + F3 | D |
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
| In-flight options (announcements, realistic flight, auto-level, save and load) | O |
| Stop the current speech | Q |
| Key help: say what your last few keys did | H |
| Repeat the last announcement; press again to go further back | Backspace |
| Switch point of view | V |
| Music quieter | F6 |
| Music louder | F7 |
| Game sounds quieter (spoken, saved) | Shift+F6 |
| Game sounds louder | Shift+F7 |
| Voice chat quieter (spoken, saved) | Alt+F6 (Option+F6 on a Mac) |
| Voice chat louder, up to 200 percent | Alt+F7 (Option+F7 on a Mac) |
| Skip a cut scene | Enter (fixed) |
| Skip your explosion, and the commentary after it | Enter or Q (fixed) |
| Save the story (Mission mode) | Alt+S (Option+S on a Mac) |
| Load a saved story (Mission mode; it asks before loading) | Alt+L (Option+L on a Mac) |
| Leave the game | Escape (fixed) |

### Online play

| Action | Key |
| --- | --- |
| Push to talk (voice chat) | Hold Backslash (\\) (fixed) |
| Send a chat message | Grave accent (\`), the key left of 1 |
| Everyone on the server, wherever they are: Enter on a name to send a private message, hear their stats, or mute them | W |
| Reply to the last private message | Shift+W |
| Hear your ping to the server, in milliseconds | Shift+P |
| Previous chat message | F8 |
| Next chat message | F9 |
| Copy the current chat message | F10 |
| Add a bot to the game | M |
| Remove a bot | Comma |
| Server admin menu, for admins, in the hangar | F3 |

### Hand-to-hand fights

In the story's close-quarters fights, the arrow keys move you (Up and Down move you ahead and back), Space punches, holding Shift blocks, holding Control grabs your opponent, and letting go of Control throws them. H reads your health and T your opponent's. A punch only reaches the next square in the same row or column, never diagonally.

Alignment beeps tell you when your opponent is lined up with you. Two quick bright blips mean they're straight ahead or behind: rising when ahead (walk with Up), falling when behind (walk with Down). One low tone means they're in the same row, to your left or right, and it comes from their side. The beep plays when they come into line and every 2 seconds while they stay there. B turns the beeps off and on.

## Race tracks and the track editor

In Racing mode you choose the track before the race, or pick Random track. The game has eleven built-in tracks from easy to expert (Training Circuit, Lakeside Oval, Coastal Run, Harbor Figure Eight, River Bends, Mountain Pass, Canyon Run, Hairpin Alley, Island Hopper, Needle Run and Grand Tour), plus the original game's tracks and any you make. The story campaign picks one of the original tracks for you, at random.

A track is a list of straights and turns. You fly each straight's distance, then the turn signal tells you which way to turn; once you face the new heading, the next piece starts. Turning the wrong way slows you down.

**Race track editor**, on the main menu, makes your own tracks with speech:

* Add a straight (in miles), a left turn or a right turn (in degrees). After each turn you hear which way the track now faces.
* Type several pieces at once, such as `straight 2, left 45, straight 3`.
* Read the whole track back, or pick a piece to change, delete, move, or insert another before it.
* Set the name, the number of laps, the difficulty and a short description.
* Test fly it alone, or race it against computer jets. Press Escape in flight to come back to the editor.
* Copy any track, built-in or classic, to make your own version of it.

Your tracks are saved as plain text files in the `tracks` folder inside the game's data folder, so you can also write them by hand or share them. One line per piece:

```
# Lines starting with # are notes.
name My Track
laps 3
difficulty medium
about A short loop with one hairpin.
straight 3
right 90
straight 0.5
right 90
straight 3
left 45
```

Only the name line is required. A track starts with a straight of at least 1 mile (for the take off). Straights are 0.5 to 50 miles, turns are whole degrees from 10 to 170 (for a hairpin, use two turns in a row), and laps are 1 to 10. A file with a mistake is left out of the track list, and the editor and track menu say which line is wrong.

### Online races

On a server that runs races, the hangar's Start a new game menu has Race: pick one of the server's tracks and the number of laps, wait for others to join (or add bots with M), then press Enter to start. The server follows every racer and decides the finishing order and times itself, so a changed game can't claim a win. It says when each racer starts a new lap and who finishes in which place. After you finish, press Escape to go back to the hangar, or stay to hear the others. The race ends when every player has finished or left, or a while after the first finish (half the winner's time, between 90 seconds and 5 minutes). Everyone who raced hears the results, and stats count first place as a win, with valor points for the top places. Tracks a server sends you are kept, so you can race them offline too ("from the server" in the track list). Crashing puts you out of the race.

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
* Share (Xbox Series) or Mute (PlayStation 5), where the pad has one: repeat the last announcement.
* D-pad or left stick: moves through menus (hold the stick to keep moving). In flight, up and down change the music volume, and left and right switch the point of view.

Everything else stays on the keyboard. Split-S and the barrel rolls have no gamepad button at first, so Left Alt with the arrow keys still does them; you can put them on any button you like. To change a button, go to Settings, Map keys, and choose Gamepad. Each action is read with its current button, and the new button is spoken when you press it. The gamepad rumbles for the afterburners, g-forces, firing, hits and explosions.

### Flight sticks

The stick banks and pitches the jet, the rudder (or a twist of the stick) turns, the throttle lever sets the throttle (the throttle keys work too, until you next move the lever), and the hat switch changes the point of view (left and right) and the music volume (up and down).

**Turning with the stick.** Push the stick to the side to bank, and the jet turns: the more bank, the tighter the turn, up to 80 degrees just short of the edge. Pull back while banked to tighten the turn the way a real jet does: the steeper the bank, the more of the pull goes into the turn instead of the climb, up to the g your jet can pull at its speed. Pull back with the stick a little over halfway to the side for a barrel roll. Pushing the stick all the way to the side rolls the jet over instead. Gamepads work the same way with the left stick. A twist of the stick (or the rudder pedals) makes small, gentle heading changes, and has a small dead zone so a stick resting slightly off centre doesn't turn you.

**Split-S and barrel rolls.** Map them to buttons in Settings, Map keys, and one press does the whole move. Without a button, Left Alt with the arrow keys still works while a stick is plugged in, and so does the stick: push it all the way to the side to roll upside down, then pull back to finish a split-S. In realistic flight a banked turn is often better than a split-S, which costs thousands of feet.

Default buttons:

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
| Readout button (hold) | 9 |

**Readouts on the stick.** Hold button 9 and the other buttons read your instruments instead of doing their usual jobs. Let go and they go back to normal.

| With button 9 held | Says |
| --- | --- |
| 1 (trigger) | Airspeed |
| 2 | Altitude |
| 3 | Heading |
| 4 | Fuel |
| 5 | Target |
| 6 | Damage |
| 7 | Ammunition |
| 8 | Sector |
| 10 | Climb or descent rate |
| 11 | Nose angle |
| 12 | Bank angle |
| 13 | Distance flown |
| 14 | Mission objective |

Turn rate, engine damage, race place and lap are readouts too, with no button until you give them one. In Settings, Map keys, choose any readout to put it on a button, or "readout button" to choose which button you hold. A gamepad has no readout buttons until you map them; with no readout button chosen, each readout works on its own button.

Flight sticks with force feedback get it on Windows. Gamepads and flight sticks keep separate button maps (gpkeymap.tdv and jskeymap.tdv in the data folder; the keyboard's is keymap.tdv). "Restore default keymap" in the Map keys menu puts the defaults back.

### Settings profiles

Settings, Settings profiles saves your current controls under a name you type: the keyboard key map, the gamepad and joystick button maps, and whether you play with the keyboard or a game controller. Choose a saved profile to use it, replace it with your current controls, or delete it. Using a game controller profile picks up a controller you have set up before; if none is connected, the keyboard works until you connect it. Profiles are kept in the "profiles" folder in the data folder.

## Settings

Settings, in the main menu, has:

* **Map keys**: change keyboard, gamepad or flight stick controls.
* **Change input device**: keyboard, gamepad or flight stick.
* **Change performance options**: helps if the sound stutters.
* **Speech**: "Game speech" changes the answer to the question asked at first start: recorded speech or your screen reader, for menus and for status messages (fuel, speed and other announcements). "Speak with" picks what talks. "Screen reader speed" tells the game how fast your screen reader talks, so it waits the right time before speaking again (slow, normal, fast, very fast, or "Measure it", which times your screen reader reading a sentence). "Auto detect" speaks through your screen reader (NVDA or JAWS on Windows, VoiceOver on Mac); on Windows, if neither is running, it uses the text-to-speech voice. On Linux the choices are Speech Dispatcher (the default, for any screen reader), "Orca" and "Linda" (straight through that screen reader, in its own voice) and "System voice". "Microsoft SAPI" on Windows, or "System voice" on Mac and Linux, uses the computer's text-to-speech voice. "Prism", on Windows, also speaks through ZoomText, PC-Talker, ZDSR, Boy PC Reader and Sense Reader, as well as NVDA and JAWS; if none of them is running, or Prism can't start, the game uses the text-to-speech voice. It can't speak through Narrator. On the Mac the choices are "Apple speech" (the default), "System voice" and "VoiceOver announcements". The voice and speed items set the voice and speed of whatever is speaking: Apple speech on the Mac, or the text-to-speech voice; NVDA, JAWS and Orca keep their own.
* **Headphone 3D audio**: on or off. Best with headphones.
* **Audio devices**: choose your speakers or headphones (takes effect when you restart the game), your microphone, and turn voice chat on or off.
* **Settings profiles**: save your controls under a name and switch between setups, such as keyboard and gamepad (see [Settings profiles](#settings-profiles)).
* **Auto-level when you let go**: off by default. Turn it on and, when you let go of the bank keys (Shift + Left or Right), the wings ease back to level, and when you let go of Page Up or Page Down, the nose eases back to level, each in about a second, so the jet stops turning, climbing or diving. Left off, the bank and nose stay where you leave them, as in the original game, and you level with Home, or level just the wings with Shift + Home, or just the nose with End. It works with the keyboard only (a stick or gamepad already centres), and training and the tutorial don't use it.
* **Nose angle announcements**: off by default. Turn it on and the game tells you the nose angle in degrees whenever you move the nose, such as "Nose up 20", "Nose down 10" or "Nose level": now and then while it moves, and again where it stops. It's the same number as the angle of attack key (F4). It stays quiet on the runway and during rolls and split-S. It's in the in-flight options menu too.
* **Target climb and dive announcements**: off by default. Turn it on and the game tells you what the target you're locked on to does with its height: "Climbing", "Diving" or "Leveled off". You hear each one once, after the target has gone up or down about 300 feet, and nothing more until it does something else. It's in the in-flight options menu too.
* **Reset**: "Reset story progress" clears your race and death match simulation scores, so Mission mode starts again from the first race; your saved games, settings and unlocked jets are kept. "Full reset" clears everything the game keeps on your computer: settings, key maps, profiles, story progress, saved games, unlocked jets, muted players, and saved servers with their passwords. It warns you, asks twice, then closes the game, and the next start is like the first. Your online accounts and stats are kept, and so are the tracks and missions you made. Make sure you know your online passwords first.

**Choose your jet**, also in the main menu, picks the jet you fly in every mode except training and the tutorial. The choice is saved, and saved games remember the jet they were played with.

**Change a jet's engine sound** by replacing its file in the `s` folder, next to the game. Keep a copy of your file, since an update puts the game's own back.

* When you fly it: `e1-f15.wav`, `e1-su27.wav`, `e1-a10.wav`, `e1-f22.wav`, `e1-gripen.wav` and `e1-x29.wav`, stereo.
* When you hear someone else fly it: the same names with `a_` in front, such as `a_e1-f15.wav`, mono.
* The F-16 uses `e1.wav` and `a_e1.wav`, and so do computer jets. To change it without replacing those, add `e1-f16.wav` and `a_e1-f16.wav`; updates leave these two alone.

Use 16-bit, 44,100 Hz WAV files that loop smoothly. The game raises the pitch as you throttle up. A jet with no file of its own uses the F-16's sound. Only you hear your changes.

In flight, the options menu (O) has the announcement settings, Realistic flight on or off, Auto-level on or off, Nose angle announcements on or off, Target climb and dive announcements on or off, Missile guidance (straight or heat-seeking, for classic flight), and in Mission mode, Save game and Load game (also Alt+S and Alt+L).

## Strike missions and the mission editor

The easiest way to make a mission is the **Mission editor**, at the end of the Strike missions list. It's all menus. "Add hostile forces" and "Add allied forces" (allied fighters and choppers, allied ground units and battleships, and your carrier) ask what they are, how many, which jet fighters fly, where (which way and how far from the runway, or a sector you type), how spread out, what tanks and ships do (stay, patrol, or attack the carrier), what choppers and fighters do (chase you, patrol, or run away) whether choppers are classic or [realistic](#realistic-choppers), how good the [pilots](#pilots) are, when they arrive, and whether they [have to be destroyed](#must-kill-and-dont-kill-targets). Then set the goal, a [goal area or game over area](#goal-area-and-game-over-area), time limit, night, difficulty, [enemy skill](#enemy-skill), mid-air refueler calls, carrier landing, and respawns and the respawn time in co-op, choose whether shots pass through allies, hear the whole mission read back, and save it (or save and fly it straight away). If you don't write a briefing, the game makes one from what's in the mission. In a strike mission, enemy jets and choppers chase you at any height unless told to patrol or run away; until they spot you (within 10 miles) they head for the carrier in a defend mission, or for you otherwise. Your carrier is on your lock list so you can check where it is, but your weapons won't fire at it (elsewhere computer pilots only fight above the 10,000 foot hard deck), and tanks never run out of shells. To change when enemies arrive later on, choose them under **Objects**, then **Arrival**. The editor can also change any mission (the game's own are saved as your copy) and delete yours.

### Must kill and don't kill targets

Each line of enemies in a mission is normal, **must kill** or **don't kill**. The editor asks when you add them, and you can change it later under **Objects**, or for a whole group under **Groups**.

* **Must kill**: these have to be destroyed to win. As soon as a mission has any, the normal enemies are optional. To make everything count, mark nothing.
* **Don't kill**: these never have to be destroyed, and destroying one can lose the mission at once. **Don't kill targets apply to**, in the editor, says who by: a pilot or an ally (the usual), only a pilot, or anyone, which includes the enemy's own stray shots and crashes. At least one enemy has to be left that isn't don't kill.

The briefing says which there are, and you hear "must kill" or "don't kill" with a target's name when you choose what to lock on to, so listen before you fire. Tab then O lists them apart. Allies never go after don't kill targets, and you can't order them to, but a stray shot of theirs can still hit one. In a defend mission you also win by destroying the must kill targets.

It works the same in co-op, where it needs this version of the game and the server: older games can't open, host or join a mission with these marks, and older servers don't take one.

### Bombers, supply trucks and enemy carriers

The mission editor has these under "Add hostile forces", and the allied supply truck under "Add allied forces".

* **Heavy bomber**: slow (400 miles an hour at most) and tough, with an engine deeper than any fighter's. It never turns to fight you. It flies to your carrier, or in an escort mission to the allied trucks, and fires cruise missiles at them from 10 miles out. It can also fly to a sector and circle there, or patrol a square.
* **Supply truck**: unarmed, with an engine like a tank's but higher. It drives at 60 miles an hour, three times as fast as a tank, to the sector you choose and stops there. It can also patrol a square or stay parked.
* **Enemy carrier**: sounds like your own carrier, only deeper, and launches fighters until it's sunk or has none left. The editor asks how many it has, how many it launches at a time, how long between launches, and which jet they fly. The first launch is a minute after the start. About three cruise missiles sink it. The fighters it launches never have to be destroyed to win.
* **Allied supply truck**: your convoy. Enemies in an escort mission go for it.

When you send bombers or enemy trucks to a sector, the editor asks whether the mission is lost if they get there. Yes makes that sector a [game over area](#goal-area-and-game-over-area) for bombers only or trucks only, so fighters can chase you over it.

An **escort** mission is won when at least one allied truck gets where it's going and every truck still left has arrived, and lost when every truck is destroyed. Enemies marked [must kill](#must-kill-and-dont-kill-targets) have to be destroyed too; the others are optional. The game tells you when the convoy is under attack and when a truck arrives, and Tab then O says how many trucks are left and how far the first has to go.

It works the same in co-op, where it needs this version of the game and the server: older games can't open, host or join a mission with any of these, and older servers don't take one.

### Goal area and game over area

A mission can have a **goal area** and a **game over area**. Each is one sector of the map, and the editor has an item for each near the end of its menu, just before Save.

* **Goal area**: where the pilots have to go at the end. Once everything else is done (the targets destroyed, or the carrier held for long enough), the game tells you where it is, and you win by getting there. In co-op, the editor asks who has to reach it: one pilot is enough (the usual), or everyone, which means every pilot still flying has to be there at the same time. A time limit in a destroy mission covers getting there too.
* **Game over area**: the mission is lost as soon as somebody it applies to enters it. The editor asks who that is: enemies (the usual), only enemy supply trucks or only heavy bombers, pilots, allies, or any mix of them. Anything that starts inside it counts only once it has left and come back.

The briefing says where both are and what their rules are. On the way to the goal area the game says its course and distance as you get closer, and Tab then O says them at any time, for both areas. The distance is to the nearest edge, and the course is to the middle. You're warned when you come within 5 miles of a game over area that applies to you, and again at 2 miles, and when an enemy or ally it applies to comes within 5 miles.

It works the same in co-op, where it needs this version of the game and the server: older games can't open, host or join a mission with one of these, and older servers don't take one.

### Missions with special rules

Six of the game's own missions show what these marks and areas can do. You can open any of them in the mission editor, which saves your own copy, to see how it's made.

* **Prison camp** (easy): destroy three radar stations around two guard towers that hold our captured pilots. The towers are don't kill targets, and the SAM batteries are optional.
* **Smash and dash** (medium): destroy two radar stations, then outrun the fighters to a goal area in the east. You have 15 minutes.
* **Save the town** (medium): stop ten tanks, coming from two sides, before they enter the town. The town is a game over area for enemies. The first tanks get there in about 10 minutes.
* **Neutral ground** (hard): attack a command post behind a neutral country and come home again within 25 minutes, without flying over that country. It's a game over area for you.
* **The defector** (very hard): shoot down six Su-27s, but not the F-22 whose pilot is changing sides. The mission fails if anyone shoots it down, so listen to the name before you lock on.
* **The long way home** (very hard): you and 8 allies sink seven battleships before they reach the harbor, destroy three radar stations and leave two guard towers standing, then head for the new airfield. You have 30 minutes, and in co-op everyone still flying has to get there.

Three more have [bombers, supply trucks and an enemy carrier](#bombers-supply-trucks-and-enemy-carriers):

* **Cut the supply line** (medium): destroy eight enemy trucks before any of them reaches the forward base. Five are on the road when you start, and three more set off after 5 minutes.
* **Bomber raid** (hard): shoot down four heavy bombers, coming in two pairs, before they reach a town 15 miles east of the runway. Each pair needs about 6 minutes to get there.
* **Sink the carrier** (very hard): sink an enemy carrier that launches two more fighters every 3 minutes, then come home. You have 30 minutes.

In co-op they all need this version of the game and the server, as any mission with marks, areas or these units does.

### Full squad missions

Four of the game's own missions are battles for you and 8 allies, with enemies arriving in waves. (The long way home, above, is a fifth.) Each takes about 15 to 30 minutes. [The squad menu](#allies-and-the-squad-menu) commands your allies.

* **Scramble** (hard): raiders are coming and your whole squad is on the runway. Choose "Take off" in the squad menu straight away, then shoot down three raids within 20 minutes. You can call the refueler 3 times.
* **Storm the fortress** (very hard, 22 minutes): 3 allied choppers and 2 A-10s attack an enemy base with 21 ground targets, while you and 3 F-15s fight 20 fighters. You can call the refueler 3 times.
* **Battle for the strait** (expert): defend the carrier against 7 battleships and 18 fighters, with 3 battleships and 8 fighters on your side.
* **Clear the skies** (expert): 44 enemy fighters in four waves, with 35 minutes to shoot them all down. The enemy pilots are [rookies](#pilots), but there can be more than 20 of them around you. Stay near the carrier.

In the last two, you and your allies can land on the carrier to rearm and repair. Send allies there with "Repair and rearm" when they run out of missiles.

As co-op strikes, everyone flies with the same squad (see [Allies in co-op](#allies-in-co-op)). Anyone shot down can come back after a minute, as often as they like.

### Realistic choppers

Enemy choppers in a strike mission can be classic or realistic. Classic ones are the original game's: as fast as a jet, with a missile that destroys whatever it hits. The story mission's choppers are always classic. Chopper hunt has realistic ones, and in the mission editor you choose for each group: "How do they fly?" when you add them, or "Make them realistic choppers" when you pick them under Objects.

* They fly 200 miles an hour at most (about 175 knots), but turn on the spot, so they face you quickly.
* They hide 200 feet up beside a SAM battery, guard tower or radar station within 10 miles of where the mission puts them. Your radar only shows them within 8 miles then, and you hear them from about there too. They attack when you come within 5 miles. With nothing to hide by, or once you destroy it, they come after you.
* They fight as a group. Lock on to one or hit it, and all the choppers of that group within 15 miles come for you, from several sides.
* Their missiles reach 4 miles, and up to 12,000 feet above or below them. One takes off about half of a jet's health, so you survive it if you're in good shape. The group fires one about every 9 seconds. When you hear a launch, turn hard, or climb or dive by 300 feet or more.
* You can fire at them from as high as they can fire at you, without coming down to their height. They have less health than classic ones.
* [How good their pilots are](#pilots) changes how fast they turn, how long they aim and how often they fire: about every 18 seconds for a group of rookies, 7.5 for veterans and 6 for aces. They don't break away from a lock as other veterans and aces do.
* If they patrol, run away or attack the carrier, they do it at that speed: 30 miles takes them 9 minutes. Put ones that attack the carrier close to it, or have them arrive early.

They work in co-op strikes too. That needs this version of the server, and a pilot on an older game meets classic ones.

### Pilots

Each line of enemy choppers or fighters in a mission can have better or worse pilots: rookies, regulars, veterans or aces. The mission editor asks "How good are the pilots?" when you add them, and you can change it later under Objects. Regulars fly as computer pilots always have, and a line that doesn't say is regulars. [Enemy skill](#enemy-skill) doesn't change them. The aircraft are the same whoever flies them: same speed, armor and weapons.

* **Rookies** turn wide, are slow to react and fire half as often.
* **Veterans** turn about one and a half times as tight as regulars, fire twice as often with shorter pauses between bursts, reverse sooner when you get behind them, and break away for a second or two when you have them locked in firing range.
* **Aces** turn about twice as tight, fire three times as often, and break away so often that a lock is hard to hold. Classic ace choppers are the deadliest thing in the game, because one of their missiles destroys whatever it hits.

[Realistic choppers](#realistic-choppers) use these in their own way. You can mix them in one mission by giving each line its own. In a co-op strike this needs this version of the server; a pilot on an older game meets regulars, and enemies that don't act as groups. Rookies, veterans, aces and groups are tlfdev's work.

### Enemy skill

**Enemy skill**, near the end of the Strike missions list, sets how often enemy ground targets and ships fire in every strike mission you fly offline, the game's own included: easy, normal or hard. Normal is how they have always fired.

* **Easy**: SAM batteries, guard towers, radar stations, tanks and battleships fire about half as often.
* **Hard**: they fire about twice as often, and the ones that can run out carry twice as much.

It doesn't change enemy choppers and fighters. They go by how good their [pilots](#pilots) are, which each mission sets, so a mission that is mostly aircraft, such as Clear the skies, is nearly the same on easy and hard.

Their health, what each hit takes off, and your allies stay the same. "As each mission says" goes back to what the mission itself has, which you set with "Enemy skill" in the mission editor and is normal otherwise. The briefing says so when it isn't normal and the mission has ground targets or ships. In a co-op strike, the host chooses it for everyone when hosting. That needs this version of the server, and a pilot on an older game meets normal enemies.

### Allies and the squad menu

In the mission editor, choose "Add allied forces", then "Allied fighter". Pick how many (up to 8 in a mission), their jet, and where they start: in the air, on the runway, or on the carrier if the mission has one. Ones in the air also get a place and something to do first: patrol an area, or look for ground targets, battleships or every target. Ones that start on the ground wait there until you tell them to take off. They're called Allied Fighter 1, Allied Fighter 2 and so on, and they're on your lock list and radar like your carrier. Enemies fight them as well as you. The game says what they destroy and when one goes down, and Tab then O says how many are left. They never run out of fuel, but they carry the same missiles and guns as you would in their jet. The game says when one has only its guns left, and when it has nothing left. Then it stays in formation with you and out of fights until it has been rearmed.

"Allied chopper" in the same menu adds choppers. They count toward the 8, start in the same places, have the same first goals, and take all the orders below. They're called Allied Chopper 1, Allied Chopper 2 and so on. They fly at about 3,000 feet and no faster than 200 miles an hour (about 175 knots), so they fall well behind a jet, and 15 miles takes them about four and a half minutes. Start them near their targets, or send them early. They rise straight up instead of rolling down the runway. They carry 8 missiles of the kind jets fire, and guns.

Allies attack enemies that come within 15 miles of them, unless they're forming up. Press **S** in flight for the squad menu, which commands all of them at once. The game waits while it's open:

* **Form up**: they follow you, or another ally you choose, and leave enemies alone. One that is locked on to fights back, then rejoins once that enemy is destroyed or the fight has taken it 15 miles away. Ordering them to form up again also pulls them out of a fight. If you land, they circle within 5 miles and attack what comes close until you take off again. If the ally they follow is shot down, they patrol there.
* **Kill order**: they all attack one target you pick from a list, then go back to what they were doing.
* **Patrol a sector**: type a sector and choose how far around it.
* **Ground sweep**: they find and destroy SAM batteries, guard towers, radar stations and tanks.
* **Take off**: for allies on the runway or the carrier. They take off one after another and patrol 5 miles around that place. Until then, the other orders don't include them.
* **Repair and rearm** (only when the mission has a carrier): they land on the carrier, are repaired and rearmed in about 15 seconds, take off by themselves and go back to what they were doing.
* **Retreat and land** (only when the mission has a carrier): they leave any fight at once, land on the carrier and wait there, repaired and rearmed, until you tell them to take off.

Press **D** for the dispatch menu, which gives the same orders to only some of them. It lists each ally with what it's doing, where it is, its health and its missiles. Press Enter on one to command it, or press Space on each one you want and then Enter to command them together. On a controller the third button selects like Space, and on an Android phone a tap with two fingers does. Both menus are in the phone's three-finger menu too, under Weapons and targets.

Allies on the carrier go down with it if it sinks. Ones still on their way to it when it sinks survive: those you sent to rearm go back to what they were doing, and those you told to retreat follow you and only fight back.

#### Allied ground units and ships

"Add allied forces" also has SAM batteries, guard towers, tanks and battleships on your side. They take no squad orders, because they fight on their own, and they don't count toward the 8 allies. The editor can put them beside the runway or beside your carrier, as well as anywhere else.

* **Allied SAM battery**: stays put and fires at enemies within 5 miles.
* **Allied guard tower**: stays put and fires missiles at enemies within 10 miles.
* **Allied tank**: fires at ground targets and battleships within 10 miles, but not at aircraft. It drives at 20 miles an hour, so put it near its targets.
* **Allied battleship**: fires at enemies within 5 miles, and sails at 50 miles an hour.

Tanks and battleships can stay where they are, patrol a square, go after ground targets, battleships or both, or guard your carrier: they circle it, and go after ground targets and battleships that come within 10 miles of it. None of them run out of ammunition. They take several hits, where an enemy ground unit usually goes down with one, and a battleship takes the most. Enemy ground units and ships fire at them as well as at you, but enemy jets and choppers leave them alone. Allied supply trucks are unarmed and only drive where they're sent (see [Bombers, supply trucks and enemy carriers](#bombers-supply-trucks-and-enemy-carriers)). They're called Allied Tank 1, Allied Battleship 1 and so on, they're on your lock list, the game says what they destroy and when you lose one, and Tab then O says how many are left.

Your shots pass through allies of every kind, and theirs through you, unless you set "Shots pass through allies" to no in the editor. Allies fly in [co-op strikes](#allies-in-co-op) too.

### Mission files

Strike missions are plain text files ending in `.tdvm`. To add one, put the file in the `missions` folder inside the game's data folder (Strike missions, then "Where to put mission files", says the exact place on your computer) and it shows up in the list. To share a mission, send someone the file.

A mission file has one setting or object per line. Lines starting with `#` are notes. For example:

```
name: Coastal SAM sweep
difficulty: 1
goal: destroy
time limit: 0
night: no
briefing: Four SAM batteries guard the coast 18 miles north of the runway.
success: The coast is clear.
failure: You didn't make it.

sam: course 10, 18 miles, count 4, spread 1.5
tank: course 40, 15 miles, patrol 1
carrier: course 45, 12 miles
battleship: course 65, 22 miles, count 2, attacks
fighter: course 20, 25 miles, count 2, after 3
```

Settings:

* **name**: what the mission is called in the list. Needed.
* **difficulty**: 1 (easy) to 5 (expert). The list is sorted by it; it doesn't change the enemies.
* **goal**: `destroy` (destroy every enemy, including ones that arrive later), `defend` (don't let the carrier be sunk; destroy every enemy to win) or `escort` (get at least one allied truck where it's going). Versions of the game from before `escort` can't open a mission file that has it.
* **time limit**: minutes, or 0 for none. In a destroy mission, running out of time loses. In a defend mission, holding out until the time is up wins.
* **enemy skill**: `easy` or `hard`: how often enemy ground targets and ships fire (see [Enemy skill](#enemy-skill)); it doesn't change choppers and fighters. Leave it out for normal. Versions of the game from before this setting can't open a mission file that has it.
* **night**: `yes` means your radar only picks things up within 8 miles.
* **refuels**: how many times pilots can call the mid-air refueler with F (0 to 7; leave it out for none). It refuels, rearms and repairs some damage.
* **carrier landing**: `yes` lets pilots press F to land on the carrier to rearm and repair, then be launched again. The mission needs a carrier.
* **respawns**: in a co-op strike, how many times each pilot can come back after being shot down: 1 to 10, or `unlimited`. Leave it out for none. It changes nothing when you fly the mission offline. Versions of the game from before this setting can't open a mission file that has it.
* **respawn time**: in a co-op strike with respawns, how long a pilot who is shot down waits before they can come back, in seconds, such as `30 seconds` (10 to 600). Leave it out for the usual 3 minutes. Versions of the game from before this setting can't open a mission file that has it.
* **friendly fire**: `yes` means shots hit allies. Leave it out, and they pass through.
* **don't kill applies to**: who loses the mission by destroying a don't kill target: `pilots and allies`, `pilots` or `anyone`. Leave it out for pilots and allies.
* **goal area**: a sector to reach once everything else is done, such as `goal area: sector c12`. Add `everyone` if every pilot still flying has to be there in co-op: `goal area: sector c12, everyone` (see [Goal area and game over area](#goal-area-and-game-over-area)). Versions of the game from before this can't open a mission file that has it.
* **game over area**: a sector that loses the mission when it's entered, and by whom: `enemies`, `trucks` or `bombers` (only those enemies), `pilots`, `allies` or several of them, such as `game over area: sector d5, enemies, pilots`. Naming nobody means enemies. Versions of the game from before this can't open a mission file that has it.
* **briefing**, **success**, **failure**: what the game says at the start, and when you win or lose. Each goes on one line.

Objects: `sam` (SAM battery), `tower` (guard tower), `radar` (radar station), `tank`, `battleship`, `chopper`, `fighter`, `bomber` (heavy bomber), `truck` (supply truck), `enemy carrier` (one to a line, there from the start), `ally` (an allied fighter), `ally chopper` (an allied chopper; 8 allies at most, of both kinds), `ally sam`, `ally tower`, `ally tank`, `ally battleship` and `ally truck` (allied ground units and ships, which don't count toward the 8) and `carrier` (yours, to defend; one at most). Each needs a course and a distance from the runway you take off from (except an ally that starts landed): course 0 is north and 90 is east, and the map covers courses 0 to 90. Or give a sector instead, as the sector key (Shift + F1) says it, such as `sam: sector c12`: the object goes in the middle of that sector, which can be anywhere on the map. Then any of:

* **count N**: that many of them (up to 12).
* **spread N**: spread a group evenly around a circle N miles from the point.
* **patrol N**: tanks and battleships drive a square N miles across. Choppers and fighters fly a square N miles across and only attack when you come within 10 miles (they go back to their square once you are 15 miles away). Without patrol or flees, choppers and fighters chase you.
* **jet NAME**: which jet fighters and allies fly: `f15`, `su27`, `a10`, `f22`, `gripen` or `x29`. Leave it out for the F-16. They're said with it, such as "Fighter 3, Su-27", and have its speed, armor, weapons and engine sound.
* **to sector NAME**: where trucks and bombers go, such as `truck: course 40, 60 miles, count 4, to sector d5`. Trucks stop there, and have to start at least 3 miles away; bombers circle there. Allied trucks need it. Without it or patrol, enemy trucks stay parked and bombers go for your carrier or convoy.
* **launches N**, **every N** and **planes N**: for an enemy carrier, how many fighters it launches at a time (1 to 6, 2 if left out), how many minutes apart (1 to 60, 3 if left out), and how many it has (1 to 30, 6 if left out), such as `enemy carrier: sector f10, launches 2, every 3, planes 10, jet su27`. Its fighters count toward the mission's 100 objects. A jet or a pilot rank on the line is for its fighters.
* **seeks NAME**: what allies look for: `ground` (SAM batteries, guard towers, radar stations and tanks), `surface` (battleships) or `all`. Without it they patrol, 5 miles around where they start unless patrol says otherwise. Allied tanks and battleships can have it too: they go after the nearest of those, except aircraft, and without it or patrol or guards they stay put.
* **guards**: allied tanks and battleships stay by the carrier, and go after ground targets and battleships within 10 miles of it.
* **landed runway** or **landed carrier**: allies start there and wait for your order to take off, such as `ally: landed carrier, count 2, jet f15`. They take only a count and a jet, with no course, distance, patrol or seeks. Versions of the game from before this can't open a mission file that has it.
* **attacks**: tanks and battleships head for the carrier; choppers and fighters do too, and only turn on you when you come within 5 miles (back to the carrier once you are 8 miles away). Attackers within 3 miles of the carrier fire on it: one battleship sinks it in a little over 3 minutes, several much faster. If it sinks, a defend mission is lost, carrier landing and the refueler are gone, ships and tanks patrol where it went down, and choppers and fighters chase you. Online, the first pilot's game to sink it sinks it for everyone. Your own shots pass by your carrier and refueler.
* **realistic**: enemy choppers fly like real ones (see [Realistic choppers](#realistic-choppers)). Leave it out for classic ones. Versions of the game from before this can't open a mission file that has it.
* **flees**: choppers and fighters run from you while you are within 12 miles, and circle near where they started otherwise.
* **rookie**, **veteran** or **ace**: how good the [pilots](#pilots) of choppers and fighters are, such as `fighter: course 0, 30 miles, count 2, ace`. Leave it out (or write `regular`) for pilots who fly as they always have. Versions of the game from before ranks can't open a mission file that has one.
* **group N**: puts the line in group N (1 to 20), such as `tank: course 10, 20 miles, count 4, group 2`. Lines with the same number are one group, and they can be any kinds of enemy (not your carrier). A group by itself changes nothing about how its members act: the game gives every object its group's number so that group tactics can be built on it. In the mission editor, **Groups** makes groups, adds new or existing objects to them, takes objects out, sets when a whole group arrives, breaks a group up or removes it with everything in it; an object's group can also be changed under **Objects**. Versions of the game from before groups can't open a mission file that has one.
* **must kill** or **don't kill**: whether these enemies have to be destroyed or must not be, such as `radar: course 10, 30 miles, must kill` (see [Must kill and don't kill targets](#must-kill-and-dont-kill-targets)). Versions of the game from before these can't open a mission file that has one.
* **after N**: they arrive N minutes after you take off (up to 60), and the game tells you when. Choppers and fighters sent to attack a carrier that has already sunk chase you instead.

A group can be given a way of acting on a line of its own, such as `group 1: offensive, target carrier` or `group 2: defensive, protects group 1`. The group's settings then replace its members' own patrol, flees and attacks settings. Versions of the game from before group settings can't open a mission file that has them.

* **offensive**: the group goes to its target and attacks it: `target carrier`, `target pilots` (the same as naming no target) or `target sector c12`. Its tanks and ships drive there. Its choppers and fighters stay over the tanks and ships on the way instead of flying ahead; with none to stay with, they fly straight to the target, and turn on a pilot who comes within 5 miles (8 once the group knows a pilot is about). A group after the pilots simply chases them. If the carrier is sunk, a group that was going for it goes for the pilots.
* **defensive**: the group stays with what it protects: `protects group 1`, `protects sector c12`, or with nothing named its own ground objects. Its choppers and fighters circle there, 2 to 4 miles out. Once the group knows a pilot is about, they go for a pilot who comes within 12 miles of what they protect, and give up when the pilot is 16 miles from it. They are on a leash: one that is drawn more than 8 miles from what it protects turns back, whether or not you follow, and takes up the fight again once it is within 4 miles. Follow it and you are back over the group's SAM batteries, towers, tanks and ships. Its tanks and ships drive to what it protects and keep up with a group that moves.
* **neutral**: the group stays where it is. Its aircraft circle its ground objects and only fight a pilot who comes within 5 miles of them, until one of the group is hit; after that it acts like a defensive group.

What one member of a group sees, all of them know: a group notices a pilot within 10 miles of any member, or within 25 miles if a radar station in the group is still standing, and stays alert for 45 seconds after the last sign of one. A member being hit alerts the group too. Seeing a pilot is a call for help to the rest of the group, and each chopper and fighter answers when its pilot's rank says: an ace after 2 seconds, a veteran after 5, a regular after 10 and a rookie after 15. One that sees the pilot itself goes at once. This also works for a group without settings: its patrolling aircraft leave their squares to answer. With several pilots in a co-op strike, each aircraft goes for the nearest pilot it knows of, and stays on them unless another comes 2 miles nearer. SAM batteries, guard towers and radar stations can't move, but they can be in any group: they are what its aircraft circle and lead you back to.

Veteran and ace choppers and fighters heading for you come in side by side, closing in over the last few miles, instead of one behind another: veterans three quarters of a mile apart, aces a mile. Rookies and regulars come straight at you, as computer pilots always have; several put on one spot start a mile out from it.

A mission can hold up to 100 objects. Versions of the game and server from before this limit was raised from 60 can't open a mission with more than 60. More than about 24 enemy fighters close to you at once can make the sound distort, so in a big mission, give some of them a later arrival (`after 5`). The mission editor warns you when too many arrive together. If a file has a mistake, the list says which file and which line.

Versions of the game from before allies, jets or allied ground units can't open a mission file that has them.

### Combat log

**Combat log**, in the main menu and in the online hangar, shows what happened in the mission you are flying or last flew. It starts afresh with each new mission or game. Every list begins with a line that says what was flown, and each entry has the time into the mission, such as 45s or 2m 5s, latest first.

* **Kills**: every pilot with a kill, most first. In a co-op strike that includes the other pilots. Press Enter on a pilot for how many of each kind of target they destroyed, and then each kill in order.
* **Damage dealt**, **Damage taken** and **All damage**: each hit, with what it hit or what hit you, the weapon and how much damage. A burst of gunfire on one target is one line with the hits added up.
* **Carrier**, only in a mission with a carrier: how much each attacker took off it, most first, and then what happened in order. An attacker's fire is one line that says when it began and how much it did. The last line says whether the carrier was sunk in your game or, in a co-op strike, in another pilot's, and how much it had left in yours.

## Playing online

1. In the main menu, choose Mode selection, then Multiplayer mode.
2. Pick a server from your saved servers (the last one you used is at the top), or choose "Connect to a new server" and type its address. The Dark Inversion Server (tdvserver.duckdns.org) is always in the list, even the first time you play, so you can pick it straight away.
3. Type your call sign, and a password. The first time you use a password on a server, it registers your call sign there, and from then on nobody else can use it without your password. Leave the password blank to play as a guest; guests can fly, but their stats aren't saved. The game remembers your call sign and password for each server, so next time you just pick the server and it logs you on by itself with the call sign you used last. To log on as someone else, choose "Log on with a different call sign" in the server list. A welcome message you've already heard from a server isn't read again until it changes.

To change your call sign and keep your account, choose Stats and leaderboards in the hangar, then "Change my call sign". Your password, stats and admin rights stay the same, and the players in the hangar are told. Nobody else can take your old call sign, and logging on with it still works, so the game on your other computers finds your account and switches to the new one by itself. The server keeps your last three old call signs for you. You can change your call sign three times an hour, but not while a match you were shot down in is still going. Guests don't have an account, so they just log on with another call sign. The server needs this version too.

Saved passwords aren't kept as plain text: on Windows they're encrypted with your Windows account, on the Mac they're in the Keychain, and on Linux they're in your keyring (this needs secret-tool, from the libsecret-tools package; without it the game keeps them in servers.json next to the game and tells you). Settings > Saved servers and logins lets you turn automatic log on off for a server, choose which call sign it uses, forget a call sign's password, or remove a server.

The connection to the server is encrypted, so your password can't be read on the way. The first time you connect to a server, the game remembers that server's key. If the key ever changes, the game warns you and asks before logging on, because that can mean someone is trying to intercept the connection. If the server's owner tells you they reinstalled it, it's safe to trust the new key.

You arrive in the hangar. From there you can connect to a free-for-all game (the server runs one with realistic flight and one with classic flight, and you pick which), join an existing game, start a new game (death match, team death match, race or co-op strike mission; for a death match you choose whether it uses realistic flight, and whether players fly any jet or all fly yours), hear stats and leaderboards, join or create a chat room, or choose your jet for the next game. Admins also get "Server admin".

### How a death match is won

When you start a death match, you choose how it's scored (the menu starts on the server's suggestion):

* **Last jet standing**: the original game. Shot-down pilots are out, and the last one flying wins. The server now says who it is.
* **Timed**: 3 to 30 minutes. Shot-down pilots come back into the fight 3 seconds later (press Escape during the countdown to stay in the hangar). Whoever has the most kills when the time is up wins.
* **Kill target**: first to 3, 5, 10, 15 or 20 kills wins. Shot-down pilots come back the same way.

The server announces each kill with the running total, and the winner at the end; the win goes on your stats. In flight, Tab then O says the rule and, in a timed game, the time left. Bot kills don't count. A timed or kill target game ends early if only one pilot is left for 30 seconds. The game list shows each game's rule.

In a last jet standing match, the others fight on if the host is shot down. If the host quits, the match ends for everyone.

### How a team death match is won

Two, three or four teams can play. A team is out when all its pilots have been shot down, even if its aircraft carrier is still afloat, and the last team with a pilot flying wins. The server says which team won, and every pilot on that team gets the win and 10 valor points, including those shot down earlier. The match goes on if the host is shot down, but it ends with no winner if a pilot quits while they're still flying.

### Co-op strike missions

On a server that runs them, Start a new game has "Co-op strike mission": pick one of the server's missions (the game's own, plus any an admin added) or one of your own from the mission editor (listed at the end as "Your mission"; the server sends it to everyone who joins, and doesn't keep it), wait for your flight to join, then press Enter to start. You can also fly one alone. Everyone hears the briefing and flies the same mission. A target one of you destroys is gone for everyone, and the game says who got it. The server keeps the clock and ends the mission for everyone: every enemy destroyed (or, in a defend mission, holding out until the time is up) is a win. Time running out, an attacker reaching the carrier, or every pilot being shot down or leaving is a loss. Everyone who flew hears the result with who destroyed what, even if they were shot down. A win goes on your stats, with valor for each enemy you destroyed. Tab then O says what's left. If the host is shot down, the others fly on. Bots can't join a strike mission. Each pilot's game runs the enemies itself, so an enemy fighter may chase each of you separately until one of you shoots it down (not in missions with [allies](#allies-in-co-op)). Other pilots' missiles can still hit you, so watch your locks. If the mission has a refueler or carrier landing, F works as offline, but nothing pauses: the radio calls play while the fight goes on, the refuel happens as soon as you connect, and after landing you wait about 10 to 15 seconds on the deck, hidden from enemies and with your engine and alarms quiet, while you're rearmed and repaired, then you're launched. If the carrier is sunk while you're on it, you go down with it. Each pilot has their own refueler.

If the mission allows respawns, a pilot who is shot down can come back after watching for 3 minutes, or however long the mission's respawn time says. The game tells you when you can: press Enter, and you start on the runway in a new jet with full health, fuel and weapons. Pressing Enter sooner, or Tab then O, says how long is left and how many respawns you have. Destroyed targets stay destroyed, your kills still count, refueler calls you used stay used, and the mission clock keeps running. If every pilot is down at once, the mission goes on as long as one of them still has a respawn and stays to use it. Respawns need this version of the game and the server: a pilot on an older game can join and fly the mission but can't come back, and an older server runs it without respawns. If only the respawn time is too new for the server, pilots wait 3 minutes.

You can join a mission that has already started, whether you missed the start or lost your connection. Connect to an existing game lists it with how long it has been going and how many enemies are destroyed: pick it, then "Be a pilot". The game tells you how the mission stands, and you start on the runway with a new jet. What's destroyed stays destroyed, reinforcements that have come are there, and the clock keeps running. The kills you made before you dropped out still count. If you were shot down in the mission, joining again uses one of your respawns, after the same wait as if you had stayed to watch. With none left, you can only watch. Tanks and ships that move start from where they were at the beginning of the mission in your game, and a damaged carrier starts at full health there. If your game crashes or you lose your connection when nobody else is flying, the mission waits 2 minutes for you (after your respawn wait, if you had been shot down), so you can come back even if you were playing alone. The clock keeps running. If the last pilot leaves on purpose, the mission ends at once. This needs this version of the game and the server.

When you start a co-op strike, the game asks "Can pilots join after the mission has started?". "Yes, anyone can join" is the first choice. If you pick "No", only pilots who were in the mission when it started can join it later, so somebody who loses their connection can still come back. Everyone else can only watch, and the list of games says the mission is closed to new pilots.

Enemy fighters fly the jets the mission gives them; a pilot on an older game meets F-16s instead, and so does everyone on an older server.

### Allies in co-op

If the mission has allies, everyone flies with the same squad against the same enemy jets and choppers, which go for any pilot or ally in reach.

* **Who gives the orders:** the host leads the squad. The squad menu (S) and the dispatch menu (D) work as they do offline, and "Form up" means on the leader. Everyone hears what the allies do, and Tab then O says who leads.
* **Second in command:** at the end of the squad menu, the leader can choose who takes over if they leave or are shot down for good. Otherwise it's whoever joined first after the host. The allies carry on with their last orders, and a host who comes back doesn't get the job back.
* **When the leader is shot down:** they keep the job while they can still respawn, but can't give orders until they're flying again.
* **Whose connection it uses:** one pilot's game flies the allies and the enemies for everyone, starting with the host's. If that pilot leaves, or their connection can't keep up, the server hands it to the pilot with the steadiest connection, and to a phone only if there's nobody else. The big missions need about a quarter of a megabit a second of upload. The game tells you if yours is too slow.
* **Kills:** what an ally destroys counts for the mission, but not for anyone's stats.

This needs this version of the game and the server. A pilot on an older game is told to update before joining a mission with allies, and an older server flies the mission without them.

### Watching a pilot

A spectator hears the cockpit of the pilot they're watching: the engine as it speeds up and slows down, throttle clicks, rolls, landing gear, afterburners, weapons being fired and hitting (including hits on the pilot), missiles on their way to the pilot, lock tones and alarms, along with what the pilot is told about locking on, lock filters, weapon changes and rolls. The view is always the pilot's, inside or outside the jet. Your own settings decide whether you hear radio calls (RIO), the vertical range and course changes. What a pilot asks to have read out isn't passed on.

* **L** chooses whose jet you hear.
* **F1 to F5**, alone or with Shift or Alt, and the **Tab** status panel read the watched jet's instruments, with the same keys as when you fly: its target, speed, altitude, health, fuel, ammunition and so on.
* **Q** stops what your own game is saying. It never stops the pilot's speech, and the pilot's Q never stops yours.
* **Escape** leaves.

Nothing you press reaches the pilot's jet, and pilots aren't told that they're being read. The cockpit needs this version or newer of the game for both the pilot and the spectator, and on the server. Otherwise you hear what the spectator's game can work out by itself, and readings it doesn't have, such as fuel, are said to be not known.

### Text boxes and chat rooms with a screen reader

In any text box (call sign, password, addresses), F2 has the game read what you've typed, in case your screen reader can't; on Mac and Linux the up and down arrows do too. In a chat room, Tab and Shift+Tab move between the message box, the chat history and the list of who's in the room. On Windows these are normal controls for your screen reader. On Mac and Linux the game speaks them: in the history and the list, the up and down arrows move one line, Home and End go to the first and last, and in the list a letter jumps to the next name starting with it. Enter sends your message and Escape leaves the room, wherever you are.

### Which jet everyone is flying

Online, the game says each pilot's jet after their call sign, such as "Dana, F-15": in the lock list and the K and target keys, in the list of players to watch, when someone is shot down, when a pilot destroys something in a co-op strike, and when someone finishes a race. The list of games, the list of everyone on the server (W), the "has joined this game" message and race results say it too. In the hangar, W says which jet a player has selected. Bots, chat, voice chat, kill counts and lap calls are said without a jet. If the host has everyone fly the same jet, the list of games says so once instead of after each name.

### Private messages, stats and muting

W (in the hangar or a game), or Who's online in the hangar menu, lists everyone on the server and where they are; Enter on a name offers a private message, their stats, and Mute. Shift+W replies to whoever last messaged you. In a chat room, Enter (or the Applications key on Windows) on a name in the list offers the same, Ctrl+W lists everyone on the server, and Ctrl+R replies; Escape while writing a private message goes back to the room's message instead of leaving. Messages you send are kept in your F8 and F9 history, and the server tells you if the player has left. Muting is kept on your computer and silences that player's chat, private messages and voice until you unmute them. It follows the player's account, so they stay muted if they change their call sign. Guests have no account, so they're muted by call sign, as is everyone on a server older than this feature. "Look up a player's stats" in Stats and leaderboards also lists who's on the server.

### Voice chat

Hold Backslash (\\) to talk to the other players in your game or chat room, and let go when you're done. The game says each player's call sign when they start talking (turn this off under Audio devices in Settings), and several people talking at once are all heard together. Alt+F6 and Alt+F7 (Option+F6 and Option+F7 on a Mac) make other players quieter or louder. Choose your microphone, or turn voice chat off, in Settings, Audio devices. If your microphone sends only silence, usually because the system hasn't given the game permission to use it, the game tells you.

### Races

On a server that runs races, Start a new game in the hangar has Race. See [Online races](#online-races).

### Ports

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
| `--server-name <text>` | `TDV_SERVER_NAME` | The server's name, spoken to players when they log on ("Connected to ...") and used in their saved servers list. | Three-D Velocity server |
| `--motd <text>` | `TDV_MOTD` | Message of the day, sent to players when they log on. | saved value |
| `--timeout <seconds>` | `TDV_TIMEOUT` | How long the rest of a half-sent packet may take to arrive before the connection is given up on (at least 20 seconds is used). This is not an idle timeout: idle players stay connected. | saved value |
| `--admins <call signs>` | `TDV_ADMINS` | Call signs that are admins, separated by commas. Each only counts if it was already registered when the server started. | none |
| `--allow-guests <true/false>` | `TDV_ALLOW_GUESTS` | Let players log on without a password. | true |
| `--realistic-flight <true/false>` | `TDV_REALISTIC_FLIGHT` | Which free-for-all older games join. The server always runs a realistic flight and a classic flight free-for-all, and newer games ask which. (Players who create a game choose for that game.) | true |
| `--voice-chat <true/false>` | `TDV_VOICE_CHAT` | Pass voice chat between players. | true |
| `--max-players <n>` | `TDV_MAX_PLAYERS` | Most players on at once (0 = no limit). | 100 |
| `--max-per-address <n>` | `TDV_MAX_PER_ADDRESS` | Most connections from one internet address, logging on or playing (0 = no limit). Players in one house share an address. | 8 |
| `--new-accounts-per-hour <n>` | `TDV_NEW_ACCOUNTS_PER_HOUR` | New call signs one address may register per hour (0 = no limit). | 5 |
| `--allow-unencrypted <true/false>` | `TDV_ALLOW_UNENCRYPTED` | Let older games that don't encrypt log on. Set it to false once your players have updated. | true |
| `--anti-cheat <watch/enforce/off>` | `TDV_ANTI_CHEAT` | `watch` logs flight data that looks like cheating; `enforce` also drops it, refuses false kill credit and kicks players who keep it up. | watch |
| `--scoring <last-standing/timed/kill-target>` | `TDV_SCORING` | The rule the host's menu starts on when they create a death match. Hosts can still pick any. | last-standing |
| `--time-limit <minutes>` | `TDV_TIME_LIMIT` | Suggested length of a timed death match, 1 to 60. | 10 |
| `--kill-target <kills>` | `TDV_KILL_TARGET` | Suggested kill target, 1 to 50. | 5 |
| `--reset-password <call sign>` | | Give a player a one-time code (printed) to log on with, then exit. Stop the server first. | |
| `--version` | | Print the server version (the release, such as v1.1.34, or dev for a build you made yourself) and exit. The server also prints it when it starts. | |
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
2. Add your call sign to the config file: `admins = YourCallSign` (several are separated by commas), and restart the server. (Or type `makeadmin YourCallSign` in the server window.) A name in `admins` only counts if it was registered when the server started, so nobody can become an admin by registering your call sign before you do. The server says so when it starts if a name in `admins` isn't registered yet. An admin who changes their call sign stays an admin, even if `admins` still has the old one.
3. In the hangar, press F3 or choose "Server admin". You can kick or ban a player, lift a ban, send an announcement, set the message of the day, restart the server with a countdown, reset a player's password, manage chat rooms, manage race tracks, or manage strike missions.

Bans cover both the call sign and the IP address, and last an hour, a day, a week, 30 days or forever. Admins can't kick or ban each other. If you forget your own password, stop the server, run `TDVServer --config /etc/tdvserver/tdvserver.conf --reset-password YourCallSign`, and start it again. It prints a one-time code: log on with the code, then choose Stats and leaderboards, then Change my password. Resetting someone else's password from the admin menu works the same way: you hear the code to pass on to them privately.

The server also protects itself from floods: a few wrong passwords in a minute from one address make it wait, a call sign that gets many wrong passwords is locked for 15 minutes for addresses it hasn't logged on from, chat is limited to 500 characters and a few messages every few seconds, and a game can have at most 16 bots. New passwords need at least 6 characters (older, shorter ones still work).

When you run the server yourself in a terminal (or in `screen`), you can also type admin commands into its window. Type `help` to list them: `players`, `kick <name> [reason]`, `ban <name> [minutes] [reason]`, `bans`, `unban <number or name>`, `announce <text>`, `motd` (says the message of the day), `motd <text>` (sets it), `motd clear`, `rooms`, `addroom <name>` (add `password <pw>` to lock it), `removeroom <number or name>`, `tracks`, `addtrack <file>`, `removetrack <name>`, `resetpassword <name>`, `suspects`, `admins`, `makeadmin <name>`, `removeadmin <name>`, `restart <minutes>`, `version` (which release the server is), `shutdown` and `exit`. `makeadmin` and `removeadmin` are saved in `players.json`, so they last after restarts; someone listed in the `admins` option stays an admin until they're taken out of it. The system service has no window to type into, so use the game's admin menu there.

**Race tracks.** Online races use the game's built-in tracks plus any an admin adds. In the F3 admin menu, Race tracks sends one of your own tracks (made with the track editor) to the server, or removes a track an admin added; a track with the same name is replaced. In the server window, `tracks` lists them, `addtrack <file>` adds a `.track` file, and `removetrack <name>` removes one. Added tracks are kept in the `tracks` folder of the data folder, and you can also copy `.track` files there yourself: they show up in the list at once. Built-in tracks can't be removed.

**Chat rooms.** A room a player makes lasts until the last person leaves it. Permanent rooms are saved in `rooms.json` in the server's data folder and come back after restarts; a new server starts with "Foo Bar" and "For Your Kids". Admins add permanent rooms (open or with a password) and remove any room, permanent or made by a player, with "Chat rooms" in the F3 admin menu or `addroom` and `removeroom` in the server window. Anyone in a removed room is told who closed it and goes back to the lobby.

**Strike missions.** Co-op strikes use the game's built-in missions plus any an admin adds. In the F3 admin menu, Strike missions sends one of your own missions (made with the mission editor, or a file someone shared) to the server, or removes a mission an admin added; a mission with the same name is replaced. In the server window, `missions` lists them, `addmission <file>` adds a `.tdvm` file, and `removemission <name>` removes one. Added missions are kept in the `missions` folder of the data folder, and you can also copy `.tdvm` files there yourself: they show up in the list at once. Built-in missions can't be removed.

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

The data folder holds `players.json` (accounts and stats; passwords are stored only as salted hashes), `bans.json`, `rooms.json`, the `tracks` folder of added race tracks, the `missions` folder of added strike missions, the saved `settings`, and daily log files. Back up `players.json` and `bans.json` if you move the server.

## Troubleshooting

* **Windows: an XAudio2 or DirectX error at start-up.** Install the [DirectX End-User Runtime](https://www.microsoft.com/en-us/download/details.aspx?id=35).
* **Mac: "cannot be opened" or "damaged".** Follow the [Mac steps](#mac). Make sure you downloaded the right zip for your chip. To see an error message, run `"/Applications/Three-D Velocity.app/Contents/MacOS/tdv"` in Terminal.
* **Linux: no speech.** Install `speech-dispatcher`, and check that `spd-say hello` speaks.
* **Can't connect to a server.** Check that the server's firewall allows TCP port 4444. To wait longer for a slow server, set `TDV_RESPONSE_TIMEOUT` to the number of seconds (the default is 20).
* **Detailed log.** Start the game with `TDV_TRACE=1` set, and it writes `trace.log` to its data folder. On Windows: `set TDV_TRACE=1` then `tdv.exe` in a Command Prompt in the game's folder.
* **Turn off the update check.** Set `TDV_NO_UPDATE_CHECK=1`.
* **Keep settings somewhere else**, for example for a portable copy: set `TDV_DATA_DIR` to a folder.

To report a bug, fill in the [bug report form](https://github.com/dark-inversion/Three-D-Velocity-Updated/issues/new?template=bug_report.yml). It asks for your game version, what you play on, your screen reader and what happened. You need a free GitHub account, and anyone can read what you post, so leave out passwords and other private details. Reports that are already there are on the [Issues page](https://github.com/dark-inversion/Three-D-Velocity-Updated/issues).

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
