# Working on Goodnight PC

A Windows app (C#, .NET 10, WPF) that makes a PC dark and quiet at night while programs keep running, and puts everything back in the morning. A second button, VR mode, closes programs that VR doesn't need and opens them again. This file is for people and coding agents who change it.

This code controls real cooling, power limits and memory-bus devices. A mistake can overheat a PC or damage a part, so read the safety rules first.

## Commands

```powershell
dotnet test tests/Goodnight.Tests   # safe on any PC; takes seconds
.\install.ps1                       # build, install for this user and restart the app
.\setup-helper.ps1                  # build and install the helper; Windows asks for permission
.\uninstall.ps1                     # remove the app, helper and startup entries for this user
.\package.ps1                       # make dist\Goodnight PC.zip, the zip people download
.\calibrate.ps1                     # ~20 min CPU load test to measure slow fans/pump (ask first)
```

You need 64-bit Windows and the .NET 10 SDK. Only one copy of the app can run, so use `install.ps1` to try a change. `install.ps1` accepts `-TakeOver` to replace NZXT CAM at startup; `setup-helper.ps1` accepts `-RetireGigabyte` and `-Remove`.

## Where things are

| Path | What it is |
|---|---|
| `src/Goodnight/Core/` | Rules without hardware: `Night`, `Curves`, `Health`, `Settings`, `Sound`, `Light`, `Dimmer`, `OtherLights`, `Usage` |
| `src/Goodnight/Hardware/` | Talks to NZXT devices (`NzxtDevice`, `Messages`, `PumpScreen`), lights (`Lights`, `GpuLights`), `Gpu` (temp, load and VRAM via `nvml.dll`), `SystemMonitor` (CPU and RAM load via built-in Windows calls), `Screens`, `Speakers`, `Apps`, OpenRGB (`OpenRgb`, `OpenRgbApp`) and `HelperLink` |
| `src/Goodnight/Engine.cs` | Owns the NZXT cooler and fan controller, on one thread of its own (plus pump dial and `KeepAwake`) |
| `src/Goodnight/World.cs` | Does each night and morning step for real |
| `src/Goodnight/App.cs` | Startup, CLI flags, single-instance mutex, tray icon, `Ctrl+Alt+M` shortcut, JumpList, background sound/OpenRGB loops |
| `src/Goodnight/MainWindow.*`, `QuickPanel.*`, `Look.*` | What people see. `Look.Palette(night, dark)` is the 3-mode palette: light day, dark day, and `#000000` OLED black night. `Look.BarWidthConverter` sizes the usage bars, `Look.BarBrush` turns them amber at 80% and red at 95% |
| `src/Goodnight/ClockIcon.cs`, `Cover.cs`, `PumpPicture.cs`, `Log.cs` | Tray icon, black click-through cover for non-DDC/CI screens, Kraken Z dial drawing, rolling log |
| `src/Goodnight/Guard.cs` | Second process (`--guard <pid>`) that restarts the app after a crash |
| `src/Helper/` | Windows service with full rights: CPU temperature (`Sensors`), power limits (`Limits`, `Machine`), Corsair memory lights (`Ram`, `Smbus`, `SmbusPIIX4.bin`) |
| `tests/Goodnight.Tests/` | Automated unit tests plus opt-in hardware and preview tests |
| `package/` | Setup scripts, README and licences that go in the zip |

Goodnight runs `Night.Begin` in `Core/Night.cs`, which calls each step on `IWorld`. Good morning runs `Night.End`. The VR button runs `Night.EnterVr` and `Night.LeaveVr`; both modes share one list of what to open again (`NightAppsSaved`). Tests replace `IWorld` with a fake.

Single-instance commands passed to `GoodnightPC.exe`: `--show` (default), `--background`, `--take-over`, `--goodnight`, `--morning`, `--quit` and `--guard <pid>`.

The app talks to the helper over the local pipe `GoodnightPC.Helper` (allowed only for `LocalSystem` and the installing user's SID; network denied). `src/Helper/Commands.cs` is the full list of requests: `status`, `limit <watts|auto> <boost|noboost>`, `ram`, `ram off`, `ram on`, `ram <RRGGBB>`, and `restore`.

Settings and the log (`goodnight.log`, rotated to `goodnight.log.old` past 1 MB) are in `%LOCALAPPDATA%\GoodnightPC`. In `settings.json`, `LightsAreOurs` is still saved under the property name `BoardIsOurs`. `DarkMode` is a `bool?`: `null` means follow Windows' light or dark setting, and the app's night mode is always pure black regardless. `Vr` stays on across restarts until someone leaves VR mode or presses Good morning.

The tests write to the same `goodnight.log` as the installed app. "no answer" and "no NZXT cooler, so the PC runs its own fans" a few seconds apart are usually a test run with a made-up PC, not the real cooler.

`UsageTests.cs` covers the usage math (CPU percent from `GetSystemTimes`, clamped percentages, tooltips) and the theme rules. Don't add per-program video memory through NVML: on Windows the driver answers "not available" for each program (checked on an RTX 4070 Ti).

## Safety rules

- Never sleep, lock or sign out. Never close, suspend or restart the user's programs or games, with only these exceptions:
  - **NZXT CAM**, when this app controls or takes over its cooler.
  - **The night-apps switch** (`CloseAppsAtNight`, off by default): Goodnight closes Wallpaper Engine, Discord, Steam and Medal. Steam is asked to close first and gets 15 seconds.
  - **The VR mode button**: closes Wallpaper Engine, Medal, Strata, ChatGPT/Codex, Claude and T3 Code. Never Steam, Discord, Spotify, Virtual Desktop or Unity; Unity may hold unsaved work and is only mentioned.
- `KnownApps` in `Hardware/Apps.cs` is the full list of what those two may close. It matches exact program names and install folders, never process trees, because a game or Unity may have been started from one of these apps.
- What was closed is saved in `NightAppsSaved` before anything is closed, and opened again by Good morning or by leaving VR mode, except CAM. Only each app's own program is saved, never its helper programs or command-line tools. Store apps are saved by their Store ID, since their folder changes with every update; Windows opens those, so a failure there isn't noticed. Any other app that won't open again is a failed step and is kept for the next try.
- Don't offer VR mode at night, while CAM has the cooler, or before the first reading (`MainWindow.OffersVr`), because it would take the cooler without asking.
- Never control a fan or pump on hardware that hasn't been tested. Without the known NZXT parts, leave cooling to the PC.
- If a temperature can't be trusted, run the fans at full speed. A cooler that was found once and then disappears is an error, not a PC without one.
- `Core/Health.cs` forces full speed after 4 consecutive bad readings: pump `< 800 rpm`, fan `< 200 rpm` (at `>= 15%` duty), or coolant `>= 55 °C` (clears at `<= 51 °C`). CPU `>= 85 °C` for 4 readings switches from the quiet night curve to a hot curve stronger than the day curve until it drops to `<= 75 °C`. The same 4-reading patience drives the heat alert: CPU `>= 85 °C` or graphics `>= 83 °C` puts a red `!` on the tray icon, and a balloon tip naming the chip only shows with the `HeatPopups` switch on (off by default); while it cools it says "Cooling down" and clears once both drop to `<= 75 °C`.
- Don't lower the night curves in `Core/Curves.cs` without measuring under full load. The current ones were measured on one PC.
- A failed step is named and never stops the others. Screens stay on if the `Fans` or `Morning shortcut` step fails.
- `Engine.SetNight` saves the night setting before it waits for the cooler, so a failed fan step still leaves Good morning on the button. Keep that order.
- When the app closes, it puts the case fans at `Curves.HandOver` and the pump and cooler fan on their day curves.
- `Engine` keeps the chip heat counters (`_chips`) when the cooler reconnects; only the cooler's own counters (`_health`) start over.
- Save the daytime value before changing anything, and restore that value, not an assumed default. Pressing Goodnight twice must not overwrite it.
- The helper runs with full rights. Keep its command list short and check every argument. Never let it run a program or open a path that a request names. Install it only in `C:\Program Files\GoodnightPC`, and don't publish it as a single self-extracting file (that unpacks files into a folder other programs can write to).
- On the memory bus, use only addresses 0x18 to 0x1F (enforced in both `Ram.cs` and `Smbus.cs`), and write light settings only after the stick has identified itself. Nearby addresses hold the memory's own settings and power chips.
- Overnight limits only ever lower power, and end by themselves if the app stops checking in for 90 seconds (`Limits.Lease`). `auto` sets the GPU to 70% of default (`Limits.Share`), never under `max(GpuLeastWatts, GpuDefaultWatts / 2)` or over `GpuDefaultWatts`.
- A new install changes no lights until someone picks one or presses Goodnight.
- Don't add anything that sends data off the PC. Installing PawnIO or OpenRGB always needs the user's yes.

## Tests that touch hardware

These do nothing unless you set the variable. Ask the PC's owner before running them.

| Variable | Effect |
|---|---|
| `GOODNIGHT_LIVE` | Turns mouse and keyboard lights off for 1.2 seconds and back on |
| `GOODNIGHT_LIVE_GPU` | Turns graphics card lights off for 10 seconds, then restores the picked light |
| `GOODNIGHT_LIVE_BOARD` | Turns motherboard lights off and leaves them off |
| `GOODNIGHT_LIVE_INSIDE` | Turns memory, graphics card and motherboard lights off for 10 seconds, then restores the picked light |
| `GOODNIGHT_LIVE_SOUND` | Mutes all sound outputs for 1 second and restores them |
| `GOODNIGHT_LIVE_APPS` | `list` only shows what VR mode would close. Names like `Medal,Strata` close those apps and open them again. Send the output to a file: a reopened app keeps a pipe open |
| `GOODNIGHT_CALIBRATE` | Set by `calibrate.ps1` to a log file path. About 20 minutes of CPU load and slow fans |
| `GOODNIGHT_CALIBRATE_SECONDS` | Optional load duration override for `GOODNIGHT_CALIBRATE` (default 1200) |
| `GOODNIGHT_OPENRGB` | Port of an OpenRGB set up with only its pretend "Debug" devices. The test refuses real ones |
| `GOODNIGHT_PREVIEW` | Harmless. A folder that gets pictures of the window in each state |

## Releasing

1. Raise `<Version>` in `src/Goodnight/Goodnight.csproj` and run the tests.
2. If the window changed, set `GOODNIGHT_PREVIEW` to a folder, run the tests and copy `day.png` and `night.png` to `pictures/`.
3. Commit, then run `.\package.ps1`. It makes `dist\Goodnight PC.zip` and stops if it finds personal details.
4. Unzip it, run `files\install.ps1` from that copy and check in the log that the app starts.
5. Put the commit on top of `origin/main`. If your local history differs from it, add only the new commit; never force-push.
6. Tag that commit `v<version>` and attach the zip to a GitHub release as `Goodnight.PC.zip`, the name the README uses.

Use a GitHub no-reply address for every commit. `package.ps1` checks the zip, not the commits.

## Adding support for a light

Check [OpenRGB](https://openrgb.org) first. If it supports the part, it already works through `Core/OtherLights.cs` and needs no code here.

To control a part directly:

1. Add it in `src/Goodnight/Hardware/`. Match the exact vendor and product numbers, and return "Not found" when it is missing.
2. If its brightness can be read back, implement `IDimmable` and use `Dimmer`, which saves and restores it.
3. Call it from a step in `World.cs`. A new step also goes in `IWorld` and in both lists in `Core/Night.cs`. If it follows the picked colour or needs restoring after restart, add it to `Repaint()` and `LightsAfterStart()` in `World.cs` too.
4. Add it to both `DoneHere` overloads in `World.cs`, so OpenRGB doesn't control it too (`OpenRgbApp.LeaveAlone` writes the names from `DoneHere(Settings)` to OpenRGB's config).
5. Test the exact bytes it sends. Say in the pull request which real part you tried it on.

OpenRGB is GPL-2.0 and this project is MIT. Don't copy its code here.

## Style

- Plain words in the window, errors and comments. An error says what went wrong and what to do about it.
- Small changes, no new packages without a good reason, and a test for each new rule.
- In `.ps1` files use plain ASCII and syntax that works in Windows PowerShell 5.1.
- No names, e-mail addresses or personal paths in code, tests or the zip. `package.ps1` stops if it finds yours.
- If you bundle something new, add its licence to `package/licences`.
- Say what you tested on real hardware and what you didn't.
