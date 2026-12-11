# Three-D Velocity: A Fighter Jet Flight Simulator For The Blind and Visually Impaired

## Table Of Contents
* [Introduction](#introduction)
* [Support The Project](#support-the-project)
* [Features](#features)
  * [Playing with a gamepad](#playing-with-a-gamepad)
* [Background](#background)
* [Status](#status)
* [Documentation](#documentation)
* [What's new](#what's-new)
  * [Updating From Previous Versions](#updating-from-previous-versions)
* [Downloading the game](#downloading-the-game)
  * [Dependencies](#dependencies)
* [The Multiplayer Server](#the-multiplayer-server)
* [Parental Advisory](#parental-advisory)

## Introduction
In 2007, as I was watching "Top Gun," I thought to myself: "How cool would it be if a blind person could fly a fighter jet?" Until this time, there had been no fighter jet simulators that blind people could play. So, a handful of friends and I embarked on the journey to create the world's first ever fully accessible fighter jet simulation.

**We succeeded.** In 2010, my company at that time, BPCPrograms, released Three-D Velocity. It was complete with a story line and a minimally realistic fighter jet that the player controlled.

Over time, we improved the simulator, and then in 2012 decided to redo most of it to make it more realistic. We also remastered the sounds to make them more real. This is how Three-D Velocity version 2 was born. Unfortunately, we were not able to release TDV 2 as planned, and the company was later dissolved.

I decided to make TDV available as open source for two reasons. First, I feel that people can learn from what it has to offer. There is full support for flight controllers in this game, along with many other things that developers can benefit from. Second, flying a jet at mach-2 is a unique experience for blind people, and now that the company no longer exists, this is my best option to get TDV to people who will enjoy it.

## Features
Three-D Velocity is a real-time fighter jet simulation designed for blind and visually impaired people. Your craft is designed to get you out of the tightest of situations, provided that you are  willing to try daring maneuvers. Your jet is able to go at a top airspeed of mach 2, and is equipped with afterburner jets to give you that extra boost in speed that can mean the difference between a success or a bust.

The simulator features directional sound to let the blind player know of their current environment. Hear missiles rocketing toward your aircraft, the fire of surface-to-air guns, other aircraft speeding past, and completely engage yourself in a sky-lighting fight taking place fifty-thousand feet above sealevel.

Blind players can use auditory cross-hairs to lock on to other aircraft and land on runways and aircraft carriers. The radar reads out information using human-recorded speech, making for a clear, verbal readout of the surrounding objects which allow players to make split-second decisions.

Three-D Velocity even features a Radio Intercept Officer (RIO) who gives the player vital feedback during missions, allowing them to roll just in time to avoid being slammed by a missile or suffer damage to the aircraft because of a strafe from an enemy.

Best of all, the game is completely real-time!

Here are some of the features in the game:
- A realistic aircraft which you will pilot.
- Afterburner jets to assist your aircraft in achieving its top airspeed.
- Support for combat flight controllers.
- Support for Xbox, PlayStation and other gamepads, with rumble.
- Force feedback support.
- Completely self-voicing (no screen reader is required.)
- Surround sound support.
- A variety of weapons, including guns, missiles, and active-radar-guided missiles which will follow their targets.
- A weapons radar to view all missiles coming towards your aircraft.
- Racing, Death Match, and Auto Play modes.
- Mission Mode to follow the story.
- A comprehensive [manual in HTML format](http://htmlpreview.github.io/?https://github.com/munawarb/Three-D-Velocity-Binaries/blob/master/docs/documentation.htm).

### Playing with a gamepad
Xbox, PlayStation, Switch Pro and most other gamepads work on Windows, Mac and Linux (through SDL3). Choose your gamepad under Settings, then "Change input device". With a screen reader, each controller is listed by name. The default layout (Xbox name, then PlayStation name):

- Left stick: bank left and right, pull back to climb and push forward to dive. Let go to level off.
- Right stick, left and right: rudder (turn).
- Right trigger: push the throttle up. Left trigger: pull it back. The throttle stays where you leave it, and at full throttle the afterburners stay lit once you light them.
- A / Cross: fire. B / Circle: switch weapons, and back out of menus.
- X / Square: lock target. Y / Triangle: weapons radar.
- Left bumper / L1: brake. Right bumper / R1: afterburners.
- Left stick click / L3: landing gear. Right stick click / R3: stop speech.
- Menu / Options: pause. View / Create: options menu. Touchpad (PlayStation): sector navigation.
- D-pad: moves through menus. In flight, up and down change the music volume, and left and right switch the point of view.

Everything else stays on the keyboard. To change a button, go to Settings, then "Map keys", and choose Gamepad. With a screen reader each action is read with its current button, and the new button is spoken when you press it. Gamepads keep their own map (gpkeymap.tdv), so a flight stick's map is not touched. The gamepad rumbles for the afterburners, g-forces, firing, hits and explosions (the triggers rumble too on Xbox One and Series pads).

## Background
The goal in Three-D Velocity is to shut down the Cloning Malice project, which is a privately funded project whose sole goal is to harness the power of today's scientific advances to build a new breed of superhuman soldiers, each clones of one another. The first attempt to shut the project down failed, and the world finds itself faced with the horrors of this project once again as the scientist behind the project builds his army quicker than ever, and has become a formiddable thret to the world, making known his plans for world domination using his army of superhuman soldiers.

Three-D Velocity picks up after the first attempt failed. The player acts as Lieutenant Orion, a pilot at the center of an effort led by the United States to crash the project once again. The game follows Orion as he's sent on a mission to stage airstrikes on the project's headquarters.

## Status
"Is it abandonware?" Yes. I have no further plans for this game and will not be working on bug fixes and new features.

## Documentation
There's a training mode in the game that will help you get familiar with the basic concepts of TDV. [Full documentation can be found here.](http://htmlpreview.github.io/?https://github.com/munawarb/Three-D-Velocity-Binaries/blob/master/docs/documentation.htm)

## What's new
The latest version is 2.44, released on 09/10/2019. If you'd like to check out a list of new features, you can view the [change log here](changelog.md). When you download the binary distribution, you're always getting the most recent version noted in the change log. The Master branch might incorporate code that hasn't made it into the binary release yet.

### Updating From Previous Versions
The game updates itself from this fork's [Releases page](https://github.com/dark-inversion/three-d-velocity-updated/releases). When it starts, it checks for a newer release. If there is one, it says so before the main menu and offers "Update now", "Remind me next time" or "Skip this version". "Update now" downloads the file for your system (Windows, Mac, Linux AppImage or Linux tarball), checks it against the release's SHA256SUMS.txt, closes the game, puts the new version in place and starts it again. Your settings, saved games and mission records are kept.

Only builds from the Release workflow check for updates (they know their version, such as v1.2.0); a build you make yourself is a "dev" build and never checks. Set `TDV_NO_UPDATE_CHECK=1` to turn the check off. If the game's folder can't be written to (for example under Program Files), it offers to open the download page instead. The original game's updater, which downloaded the original project's binaries, was removed.

You can always update by hand too: download the latest release and extract it over your old folder; your `data` folder is kept.

## Downloading The Game
There are several ways to download TDV, depending on your situation and what you want.

If you find any bugs or have any suggestions, please post them on the [Issues Page.](https://github.com/munawarb/Three-D-Velocity/issues)

### Dependencies
TDV uses XAudio2 to output sound. XAudio2 is not guaranteed to exist on all systems, no matter how new. If you get an XAudio2 or DirectX error at startup, please download and install the [DirectX Web Installer from Microsoft](https://www.microsoft.com/en-us/download/details.aspx?id=35). The Windows build from this fork's GitHub Actions is self-contained: it includes the .NET 10 runtime, so nothing else needs to be installed. It is 64-bit only.

### I just want to play it
This fork publishes ready-to-play builds on its [Releases page](https://github.com/dark-inversion/three-d-velocity-updated/releases). Download `ThreeDVelocity-win-x64.zip` from the latest release, extract it, and run `tdv.exe`. It includes the sounds, the .NET runtime and `TDVServer.exe`. This link always gives the newest one: https://github.com/dark-inversion/three-d-velocity-updated/releases/latest/download/ThreeDVelocity-win-x64.zip

The original game's binaries, from before this fork's changes: if all you want is the executable and supporting files and you're not interested in the source code, you can always [download the latest version here](https://github.com/munawarb/Three-D-Velocity-Binaries/archive/master.zip).

The zip file contains the TDV executable, all sounds, and the server executable. Run the file tdv.exe to start Three-D Velocity.

### I just want the source code
If you just want the source code without the TDV executable and media files, use the git clone command, like this:
```
git clone https://github.com/munawarb/Three-D-Velocity.git
```

Three-D Velocity is written in C#. You will need the .NET 10 SDK, either on its own or with Visual Studio 2026 (the free Community Edition is fine). Open up the TDV/Three-D Velocity.sln solution in your C# IDE of choice and the project files will load. If you want to successfully run TDV, you must fetch the binaries submodule to include all dependencies and sound files.

### I want everything!
Now we're talking! If you want the whole thing which includes the source code and the huge binary release, use the git clone command, like this:
```
git clone --recursive https://github.com/munawarb/Three-D-Velocity.git
```

The `--recursive` option will tell Git to fetch the binaries submodule. It will be placed in TDV/Three-D-Velocity-Binaries

Three-D Velocity is written in C#. You will need the .NET 10 SDK, either on its own or with Visual Studio 2026 (the free Community Edition is fine). Libraries such as SharpDX, NVorbis and System.Speech are NuGet packages and are downloaded automatically on the first build. Open up the Three-D Velocity.sln solution in your C# IDE of choice and then build the solution. The client is placed in TDV/Three-D-Velocity-Binaries, next to the sounds, so you can run it straight from Visual Studio.

### Client troubleshooting options
These are set as environment variables before starting the game, for example in a command prompt: `set TDV_TRACE=1` and then `tdv.exe`.

* `TDV_TRACE=1` writes a detailed log of what the game is doing, with times, to `trace.log` in the `data` folder next to `tdv.exe`. It is off by default because it grows quickly. Each run replaces the previous log.
* `TDV_RESPONSE_TIMEOUT=30` sets how many seconds the game waits for the multiplayer server to answer a menu request (default 20). If the server doesn't answer in time, the game says "The server didn't respond" and returns to the main menu.

### Publishing a release
The "Release" GitHub Actions workflow builds everything and publishes it on the Releases page. Start it from the Actions tab: choose "Release", then "Run workflow", type a version such as `v1.1.0`, and confirm. Pushing a tag that starts with `v` (for example `git tag v1.1.0` then `git push origin v1.1.0`) does the same.

### Building the Windows client
The client (TDV) and its shared library (shared/BPCSharedComponent) target .NET 10. The Windows build (`net10.0-windows`) still uses SharpDX 4.2 for sound and input, so the game plays the same as before. The Mac build is described below.

The "Client (Windows)" GitHub Actions workflow builds a ready-to-play folder, `ThreeDVelocity-win-x64`, with the game, its sounds and the .NET runtime included. Download it from the workflow run's artifacts, extract it, and run `tdv.exe`.

To build it yourself with the .NET 10 SDK, after fetching the submodule:

```
dotnet build "TDV/Three-D Velocity.sln" -c Release
```

or, for a self-contained folder like the CI one (then copy the `s`, `maps`, `tracks` and `docs` folders and the two `nvdaControllerClient` DLLs from TDV/Three-D-Velocity-Binaries into it):

```
dotnet publish "TDV/Three-D Velocity.csproj" -c Release -f net10.0-windows -r win-x64 -o out
```

### The Mac version
The Mac build (`net10.0`) uses SDL3 for the window, keyboard, joysticks and rumble, OpenAL Soft for sound (mixed to match what XAudio2 does on Windows: same panning, distance and volume), and VoiceOver or the system voice for speech. The code is in shared/BPCSharedComponent/Platform/Sdl, TDV/SdlGameWindow.cs and TDV/ClientPlatform.Sdl.cs.

The "Client (Mac)" GitHub Actions workflow builds `ThreeDVelocity-mac-apple-silicon.zip` and `ThreeDVelocity-mac-intel.zip`, each with a ready-to-play `Three-D Velocity.app` (it needs macOS 14 or newer). The app is not signed with an Apple Developer certificate, so macOS blocks it the first time: open it once, then go to System Settings, Privacy & Security, and choose Open Anyway. The zip includes "How to open on a Mac.txt" (from the mac folder) with the full steps. On a Mac, settings, saved games and logs are kept in `~/Library/Application Support/Three-D Velocity/data`.

The same workflow also runs tests/PlatformTests, which checks the OpenAL mixing against XAudio2's math and loads every game sound, and starts the game on Linux with no screen or sound card to check it reaches the first menu.

### The Linux version
The Linux game is the same `net10.0` build as the Mac one (SDL3 and OpenAL Soft), with speech through Speech Dispatcher, the speech service the Orca screen reader uses, so it speaks with the voice and rate you set up for Orca. The speech code is shared/BPCSharedComponent/Platform/Sdl/LinuxSpeech.cs.

Each release has `ThreeDVelocity-linux-x64.AppImage` (one file: `chmod +x` it and run it), plus `ThreeDVelocity-linux-x64.tar.gz` and `ThreeDVelocity-linux-arm64.tar.gz` (extract and run `./tdv`). Nothing else needs to be installed except the `speech-dispatcher` package, which desktops with Orca already have. Settings, saved games and logs are kept in `~/.local/share/three-d-velocity/data`; set `TDV_DATA_DIR` to keep them somewhere else. "How to play on Linux.txt" (in the linux folder) has the details.

The "Client (Linux)" GitHub Actions workflow builds these with linux/package.sh (`linux/package.sh linux-x64 out`; set `APPIMAGETOOL` to also build the AppImage) and starts the AppImage with no screen or sound card to check it reaches the first menu.

## The Multiplayer Server
Yes, you read that correctly! TDV contains a multiplayer server so you can fight other aircraft online. If you want to run the server, run the file TDVServer.exe in the binary distribution, or download the server on its own from the [Releases page](https://github.com/dark-inversion/three-d-velocity-updated/releases). For those of you who have the source code, the source code for the server is located in TDV/TDVServer. If you compile the server, the executable will be placed in TDV/three-d-velocity-binaries.

To connect to someone else's server, launch the game and select "Multiplayer Mode" from the "Mode Selection" menu. You'll get a list of your saved servers, with the one you used last at the top. Pick one, or pick "Connect to a new server" and type its IP address or domain. Then enter the call sign you wish to use on the server. Every server you connect to is saved automatically, along with the call sign you used there, and the same menu lets you rename or remove saved servers. You should allow ports 4444 and 4445 through your firewall, since these are the ports TDV will attempt to connect on.

Controlling the server is documented in the manual under the section "Running The Server."

### Running the server on Linux
The server in TDV/TDVServer now targets .NET 10 and runs on Linux (as well as Windows and macOS). The "Server (Linux and Windows)" GitHub Actions workflow builds self-contained single-file binaries for linux-x64, linux-arm64 and win-x64. No .NET install is needed to run them. Each release has them, and these links always point at the newest one, which makes it easy to install or update on a VPS:

```
wget https://github.com/dark-inversion/three-d-velocity-updated/releases/latest/download/TDVServer-linux-x64.tar.gz
tar -xzf TDVServer-linux-x64.tar.gz
./TDVServer-linux-x64/TDVServer --help
```

Use `TDVServer-linux-arm64.tar.gz` on ARM machines and `TDVServer-win-x64.zip` on Windows.

To build it yourself with the .NET 10 SDK:

```
dotnet publish TDV/TDVServer/TDVServer.csproj -c Release -r linux-x64 -o out
./out/TDVServer --help
```

The server can run unattended. Every option can be given on the command line, as a `TDV_*` environment variable, or in a `name=value` config file passed with `--config` (precedence: config file, then environment, then command line):

| Option | Environment | Default |
| --- | --- | --- |
| `--ports 4444,4445` | `TDV_PORTS` | 4444,4445,4567,6969,60385,32000 |
| `--bind 0.0.0.0` | `TDV_BIND` | 0.0.0.0 |
| `--log info,error,chat` | `TDV_LOG` | none |
| `--data-dir /var/lib/tdvserver` | `TDV_DATA_DIR` | current directory |
| `--log-to-file false` | `TDV_LOG_TO_FILE` | true |
| `--interactive false` / `--non-interactive` | `TDV_INTERACTIVE` | auto (only when stdin is a terminal) |
| `--motd "Welcome"` | `TDV_MOTD` | saved value |
| `--timeout 5` | `TDV_TIMEOUT` | saved value |
| `--admins Cory,Sam` | `TDV_ADMINS` | none |
| `--allow-guests false` | `TDV_ALLOW_GUESTS` | true |

The server stops cleanly on SIGTERM or SIGINT. When it runs in a terminal it still accepts the old admin commands (message, options, shutdown, exit) on stdin. The automatic update check against the original upstream repository has been removed.

### Accounts, stats and admins
Players can register their call sign on a server by logging on with a password. The first password used for a call sign registers it, and from then on nobody else can use that call sign without the password. Players who leave the password blank play as guests: they can fly, but their stats aren't saved and they aren't on the leaderboards. Set `allow-guests` to false to require everyone to register. The connection to the server isn't encrypted, so players shouldn't reuse a password they use anywhere else.

The server saves each registered player's kills, deaths, matches won and lost, valor points and time played in `players.json` in the data directory, with passwords stored only as salted hashes. In the hangar, "Stats and leaderboards" reads your own stats, the leaderboards (valor, kills, kill-to-death ratio, matches won, time played) and any player's stats. Only kills between players count, not kills by or of bots.

Call signs listed in `admins` are admins once they have registered. Admins press F3 while online, or pick "Server admin" in the hangar, to kick or ban a player, lift a ban, send an announcement, set the message of the day, restart the server with a countdown, or reset a player's password (their next password becomes the new one). Admins can't kick or ban each other. Bans cover both the call sign and the IP address, last an hour, a day, a week, 30 days or forever, and are saved in `bans.json`. A restart exits with code 3, so the systemd unit (Restart=on-failure) starts the server again.

If an admin forgets their own password, stop the server and run `TDVServer --config /etc/tdvserver/tdvserver.conf --reset-password <call sign>`, then start it again.

Ready-made files are in TDV/TDVServer/deploy: an example config file and a systemd unit. A Dockerfile is in TDV/TDVServer:

```
docker build -t tdvserver -f TDV/TDVServer/Dockerfile .
docker run -d -p 4444:4444 -p 4445:4445 -v tdvdata:/data tdvserver
```

## Parental Advisory
Three-D Velocity contains adult-oriented cut scenes and is not suitable for minors; parental guidance is advised.
