# iPhone trial

A trial to find out whether the game runs on an iPhone. It has only been played in Apple's simulator; nobody has flown it on a
real phone, and it is not in any release.

It compiles the game, the shared code, and the Android version's gestures, tilt mathematics, command menu and game window
(`android/Touch`, `TouchControls.cs`, `TouchScheme.cs`, `TiltSettings.cs`, `PhoneGameWindow.cs`) as they are, and adds its own
app, speech, touch and tilt reading. So a change to those Android files also changes this.

## Building

`.github/workflows/client-ios.yml` does all of this, plays the game in the simulator, records what it sounds like, and builds it
for a real iPhone without signing it:

1. `dotnet workload install ios --from-rollback-file ios/workload.json`. The tools' version must fit the installed Xcode: 26.5.10318
   is for Xcode 26.6.
2. `git submodule update --init` for the sounds, and `ios/build-openal.sh` for the sound library.
3. `dotnet build ios/ThreeDVelocity.iOS.csproj -c Release -r iossimulator-arm64` (or `iossimulator-x64` on an Intel Mac, or `ios-arm64`
   for a phone). With `-p:EnableCodeSigning=false`, sign the simulator's app with `codesign --force -s -` afterwards, its libraries
   first, or it's stopped as it starts.

## Differences from Android

- Back is a tap with four fingers, since iPhones have no back gesture for all apps.
- VoiceOver is meant to stay on: the game area is a direct touch area that stays silent when touched. Not tried yet.

## Missing

Microphone, calls and other interruptions, online games going on in the background, gamepads and keyboards, vibration, sharing
and opening tracks and missions, sharing the log, and updates (that would be TestFlight). See `Unfinished.cs`.
