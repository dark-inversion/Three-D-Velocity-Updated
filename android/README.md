# Android test version

An early test of the game on phones (Android 9 or later), flown by tilting the phone and with touch gestures. It shares
the game's code with the computer versions and has its own window, speech (the phone's text to speech), touch and tilt.

## Building

`.github/workflows/client-android.yml` does all of this and tries the result in an emulator:

1. `dotnet workload install android`, plus the Android SDK and NDK and Java 21.
2. `git submodule update --init` for the sounds, then `android/pack-gamedata.sh`.
3. `ANDROID_NDK_HOME=... android/build-openal.sh` for the sound library.
4. `dotnet publish android/ThreeDVelocity.Android.csproj -c Release`.

`test-signing.keystore` is public on purpose, so test versions can be installed over each other. A real release needs a
private key and another application id.

## Test builds and updates

After every merge that changes the Android version, the workflow puts the new APK in the
[android-test pre-release](https://github.com/dark-inversion/three-d-velocity-updated/releases/tag/android-test) once it
has passed its test flight. The app looks there when it starts and offers to install a newer build. The computer versions
only look at the latest full release, so they never offer it.

## Playing

Pause TalkBack while playing (hold both volume keys for three seconds); the game speaks by itself and needs the whole
screen. Hold the phone sideways.

Menus: swipe left or right to move, double tap to choose, the back gesture for Escape, two-finger swipe up or down for
the first or last item.

To see who's on the server, choose Who's online in the hangar menu, or in a game or chat room three-finger tap, then
Online, then Who's online.

Flying:

| Gesture | What it does |
| --- | --- |
| Tilt left or right | Bank |
| Tilt the far edge up or down | Nose up or down. Level is how the phone is held when the flight starts |
| Tilt back and well over to one side | Hard turn: 80 degrees of bank with the stick all the way back |
| Turn the phone over to the left or right, onto its edge or further | Barrel roll, until it is turned back |
| Shake the phone a few times, then hold it still | Make the way the phone is held now level |
| Flip the far edge up quickly until the screen faces you | Split-S; a slow pull only climbs |
| Three-finger swipe up | Make the way the phone is held now level |
| Swipe up or down | Throttle; keep the finger down to continue |
| Swipe right or left | Next or previous target |
| Two-finger tap, or hold | Fire once, or keep firing |
| One-finger hold | Next weapon |
| Two-finger swipe up and hold | Afterburners; at full throttle they stay on after letting go, until you throttle down |
| Two-finger swipe down and hold | Brake |
| Tap a corner | Top left altitude, top right speed, bottom left heading, bottom right sector |
| Tap the middle | Target |
| Two-finger swipe right or left | Voice chat microphone on or off (also in menus and chat rooms) |
| Double tap | Enter, or skip a scene |
| Three-finger swipe left or right | Landing gear up or down |
| Three-finger swipe down | Pause (not online) |
| The phone's back gesture | Leave the game, after a question |
| Three-finger tap | Menu of all other commands |

The phone buzzes when a hard turn, roll or split-S starts. After a roll or split-S the jet flies level until the phone is
back within 30 degrees of level.

Fights on foot, in the story:

| Gesture | What it does |
| --- | --- |
| Swipe, finger kept down | Walk that way |
| Tap | Punch |
| Two fingers held down | Block |
| Two-finger swipe down and hold | Grab; letting go throws |
| Tap the top left or right corner | Your health, or your opponent's |

Voice reaches the other players in the same game, or, from the hangar, the others in the hangar. "Test the microphone" under
Phone and help in the three-finger menu records a few seconds and plays them back, without a server.

The microphone beeps when it goes on and off, and switches itself off after two minutes or when the game isn't in front.

Moving the nose up or down says its angle, such as "Nose up 20". This is on by default on phones (off on computers) and can
be switched off under Nose angle announcements, in Settings on the main menu or in the in-flight options.

"Try your controls", under Tutorial and controls on the main menu, says what each gesture and way of tilting does, without anything
happening. Leave it with the back gesture twice in a row.

### Touch and tilt settings

"Touch and tilt" is the first item in Settings on the main menu, and also in the three-finger menu, where a setting can be
tried out at once in flight. Double tap a setting to go on to its next choice. The middle choice is the standard one.

| Setting | Choices |
| --- | --- |
| Bank sensitivity | Low, normal or high: how much the jet banks for each degree you tilt |
| Nose sensitivity | Low, normal or high: the same for the nose |
| Level zone | Narrow, normal or wide: 5, 8 or 12 degrees around level that still count as level |
| Barrel roll | Starts sooner, normal or starts later: 55, 65 or 78 degrees over to one side |
| Split-S | Easier to start, normal or harder to start: how far and how quickly to flip the phone up |

### Track and mission editors

Both editors work as on a computer: Race track editor on the main menu, and Mission editor at the end of the strike missions.
Distances, turns and sectors are picked from menus, with typing as the last choice. Names, briefings and quick track entry
use the phone's keyboard, for which TalkBack must be on.

"Share this track" or "Share this mission", at the end of the menu for one track or mission, sends it as a file with any app. "Open a
track from a file" and "Open a mission from a file" add one that came from a computer or another player. The files are the same on all versions.

### Calls, headphones and other apps

| What happens | Offline | Online |
| --- | --- | --- |
| A call or alarm rings while the game is in front | The flight stops, silent | The flight goes on, quieter |
| You answer, or go to another app | The flight stops, silent | The jet flies on, straight and level and silent, and can still be shot down |
| Headphones are unplugged or disconnected | The flight stops, before the speaker plays | The flight goes on, and the game says so |
| Headphones are connected | The sound moves to them | The same |
| A notification sounds | The game is quieter for a moment | The same |
| Another app starts playing music | The flight stops | The flight goes on |

A stopped flight says "Paused" when you're back, and waits for a double tap (or Enter, or any gamepad button). How the phone
is held then is level. Calls and leaving the game also switch the microphone off.

Android would stop a game in the background within seconds, so while you're away from an online game a notification keeps
it going (`Interruptions.cs`). It gives up after 15 minutes; the server then drops you, and the game says so when you return.

### Keyboards and gamepads

A keyboard or gamepad connected by Bluetooth or USB has the same controls as on a computer. Whatever you last steered with
flies the jet: any use of a gamepad, or the steering keys of a keyboard, puts tilting to rest. A three-finger swipe up, or
disconnecting the gamepad, brings it back. The touch gestures always work. Flight sticks don't work on a phone.
