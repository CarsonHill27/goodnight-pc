# Working on Goodnight PC

A Windows app (C#, .NET 10, WPF) that makes a PC dark and quiet at night while programs keep running, and puts everything back in the morning. This file is for people and coding agents who change it.

This code controls real cooling, power limits and memory-bus devices. A mistake can overheat a PC or damage a part, so read the safety rules first.

## Commands

```powershell
dotnet test tests/Goodnight.Tests   # safe on any PC; takes seconds
.\install.ps1                       # build, install for this user and restart the app
.\setup-helper.ps1                  # build and install the helper; Windows asks for permission
.\package.ps1                       # make dist\Goodnight PC.zip, the zip people download
```

You need 64-bit Windows and the .NET 10 SDK. Only one copy of the app can run, so use `install.ps1` to try a change.

## Where things are

| Path | What it is |
|---|---|
| `src/Goodnight/Core/` | Rules without hardware: night steps, fan curves, health checks, settings, sound, lights |
| `src/Goodnight/Hardware/` | Talks to devices, screens, sound outputs, OpenRGB and the helper |
| `src/Goodnight/Engine.cs` | Owns the NZXT cooler and fan controller, on one thread of its own |
| `src/Goodnight/World.cs` | Does each night and morning step for real |
| `src/Goodnight/App.cs` | Startup, tray icon, shortcut, background checks |
| `src/Goodnight/MainWindow.*`, `QuickPanel.*`, `Look.*` | What people see |
| `src/Goodnight/Guard.cs` | Second process that restarts the app after a crash |
| `src/Helper/` | Windows service with full rights: CPU temperature, power limits, Corsair memory lights |
| `package/` | Setup, README and licences that go in the zip |

Goodnight runs `Night.Begin` in `Core/Night.cs`, which calls each step on `IWorld`. Good morning runs `Night.End`. Tests replace `IWorld` with a fake.

The app talks to the helper over the local pipe `GoodnightPC.Helper`. `src/Helper/Commands.cs` is the full list of requests it accepts.

Settings and the log are in `%LOCALAPPDATA%\GoodnightPC`.

## Safety rules

- Never close, suspend or restart the user's programs or games. Never sleep, lock or sign out. NZXT CAM is the one exception, and only when this app takes over its cooler.
- Never control a fan or pump on hardware that hasn't been tested. Without the known NZXT parts, leave cooling to the PC.
- If a temperature can't be trusted, run the fans at full speed. A cooler that was found once and then disappears is an error, not a PC without one.
- Don't lower the night curves in `Core/Curves.cs` without measuring under full load. The current ones were measured on one PC.
- A failed step is named and never stops the others. Screens stay on if the fan step or the morning shortcut fails.
- Save the daytime value before changing anything, and restore that value, not an assumed default. Pressing Goodnight twice must not overwrite it.
- The helper runs with full rights. Keep its command list short and check every argument. Never let it run a program or open a path that a request names. Install it only in `C:\Program Files\GoodnightPC`.
- On the memory bus, use only addresses 0x18 to 0x1F, and write light settings only after the stick has identified itself. Nearby addresses hold the memory's own settings and power chips.
- Overnight limits only ever lower power, and end by themselves if the app stops checking in.
- A new install changes no lights until someone picks one or presses Goodnight.
- Don't add anything that sends data off the PC. Installing PawnIO or OpenRGB always needs the user's yes.

## Tests that touch hardware

These do nothing unless you set the variable. Ask the PC's owner before running them.

| Variable | Effect |
|---|---|
| `GOODNIGHT_LIVE` | Turns mouse and keyboard lights off and on |
| `GOODNIGHT_LIVE_GPU` | Turns graphics card lights off for 10 seconds |
| `GOODNIGHT_LIVE_BOARD` | Turns motherboard lights off and leaves them off |
| `GOODNIGHT_LIVE_INSIDE` | Turns memory, graphics card and motherboard lights off for 10 seconds |
| `GOODNIGHT_LIVE_SOUND` | Mutes and restores all sound outputs |
| `GOODNIGHT_CALIBRATE` | Set by `calibrate.ps1`. About 20 minutes of CPU load and slow fans |
| `GOODNIGHT_OPENRGB` | Port of an OpenRGB set up with only its pretend "Debug" devices. The test refuses real ones |
| `GOODNIGHT_PREVIEW` | Harmless. A folder that gets pictures of the window in each state |

## Adding support for a light

Check [OpenRGB](https://openrgb.org) first. If it supports the part, it already works through `Core/OtherLights.cs` and needs no code here.

To control a part directly:

1. Add it in `src/Goodnight/Hardware/`. Match the exact vendor and product numbers, and return "Not found" when it is missing.
2. If its brightness can be read back, implement `IDimmable` and use `Dimmer`, which saves and restores it.
3. Call it from a step in `World.cs`. A new step also goes in `IWorld` and in both lists in `Core/Night.cs`.
4. Add it to both `DoneHere` methods in `World.cs`, so OpenRGB doesn't control it too.
5. Test the exact bytes it sends. Say in the pull request which real part you tried it on.

OpenRGB is GPL-2.0 and this project is MIT. Don't copy its code here.

## Style

- Plain words in the window, errors and comments. An error says what went wrong and what to do about it.
- Small changes, no new packages without a good reason, and a test for each new rule.
- In `.ps1` files use plain ASCII and syntax that works in Windows PowerShell 5.1.
- No names, e-mail addresses or personal paths in code, tests or the zip. `package.ps1` stops if it finds yours.
- If you bundle something new, add its licence to `package/licences`.
- Say what you tested on real hardware and what you didn't.
