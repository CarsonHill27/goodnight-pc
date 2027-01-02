# Goodnight PC

One click makes a Windows PC dark and quiet for the night while everything you have open keeps running. One click, or Ctrl+Alt+M, brings it all back in the morning. A second button makes room for VR by closing what VR doesn't need.

<img src="pictures/day.png" width="300" alt="The window by day, with the coolant temperature in a sun and a Goodnight button"> <img src="pictures/night.png" width="300" alt="The window at night, with a moon and a Good morning button">

## Install

1. Download `Goodnight.PC.zip` from the [latest release](../../releases/latest) and unzip it.
2. Double-click **Set up Goodnight PC**.
3. Windows may warn that the publisher is unknown, because the app isn't signed. If you want to go ahead, click **More info**, then **Run anyway**.

It needs 64-bit Windows 10 or 11 on an Intel or AMD PC. To update, do the same with the newer zip; your settings are kept. To remove it, press Good morning or **Leave VR mode** first if either is on, then use Installed apps in Windows Settings.

**This was made and tried on one PC.** Other hardware should work as described but hasn't been tested. There is no warranty.

## What it does at night

- Mutes every connected sound output, including any plugged in overnight. Volumes and the microphone aren't touched, and anything you unmute yourself stays on.
- Turns the screens off, and keeps them off when a program moves the mouse. A screen that can't be switched off, like most laptop screens, goes black. Windows' screen timeout is held off while night mode is active.
- Turns the lights off, plus the screen on an NZXT Kraken Z cooler (which shows a live CPU/GPU/coolant dial by day).
- Quiets the fans, only with an NZXT Kraken Z cooler and the NZXT RGB & Fan Controller. On any other PC it never touches the fans.
- With the optional helper, holds back the CPU and an NVIDIA graphics card so the PC runs cooler and quieter. Work takes somewhat longer.
- Lists any open games as a reminder without closing them.
- Closes Wallpaper Engine, Discord, Steam and Medal at Goodnight and opens them again in the morning, but only when you turn on the **Close Discord, Steam, Medal, wallpaper at night** switch in the window. It's off by default, and games are never closed. Steam is asked to close and gets 15 seconds before it is forced. An app that won't open again is named in the window and tried again the next time you press Good morning or leave VR mode.

If the fan step or the `Ctrl+Alt+M` morning shortcut fails, the screens stay on and the button changes to **Good morning**, so you can undo the rest. Goodnight PC never sleeps, locks or signs out.

If NZXT CAM keeps coming back after a restart, turn off "start with Windows" in CAM itself. Only one app can control the cooler.

You can run Goodnight or Good morning from the main window, the icon beside the clock, the taskbar right-click menu, or `Ctrl+Alt+M` at night. A small watcher process restarts the app if it crashes. Settings and `goodnight.log` are in `%LOCALAPPDATA%\GoodnightPC`.

## VR mode

The **VR mode** button under Goodnight, also in the taskbar popup, closes programs that take power away from VR: Wallpaper Engine, Medal, Strata, ChatGPT with Codex, Claude and T3 Code. It also closes NZXT CAM when this app runs the cooler. **Leave VR mode** opens them again, except CAM.

- AI work that is still running stops, so let it finish first. Command-line copies of Claude and Codex close too, but can't be opened again for you.
- Steam, SteamVR, Discord, Spotify, Virtual Desktop, browsers and games stay open. Unity is never closed, because it may hold unsaved work, but you get a reminder that it's open.
- Sound, screens, lights, fans and power limits don't change.
- You can press Goodnight from VR mode. Everything stays closed until Good morning.
- VR mode stays on until you leave it, even after a restart. Windows may have started some of the apps again by then; leaving VR mode only opens the ones that aren't running.
- An app that won't open again is named in the window. ChatGPT and Claude are the exception when they come from the Microsoft Store: Windows opens those and doesn't report back, so check them yourself.

## Live usage and themes

- The main window and the taskbar popup both show live CPU, GPU, RAM and VRAM use as percentages, with thin load bars that turn amber at 80% and red at 95%. Hover over the RAM or VRAM numbers to see used and total GB.
- GPU and VRAM load comes from NVIDIA's own driver library (`nvml.dll`). CPU and RAM use built-in Windows calls, so nothing extra is needed and no admin rights are required. A reading that isn't available shows a dash (`–`).
- A dark mode switch in the window (and a button in the taskbar popup) follows Windows' light or dark setting until you pick one yourself; **Follow Windows** beside the switch goes back to that. Night mode is always pure black `#000000` for OLED screens, whatever the day setting is.
- If the CPU (85 °C) or graphics card (83 °C) stays hot for a few readings in a row, a red exclamation mark appears on the clock icon. The window heading shows **Running hot**, then **Cooling down** while it falls, and clears once both are 75 °C or below. While the CPU stays that hot, the fans and pump also run on a harder curve than the daytime one, until it drops below 75 °C. A hot graphics card only gets the alert: its heat never passes through the loop the fans cool. Nothing pops up by default; the **Pop up a warning when the PC runs hot** switch in the window turns on a balloon tip that names the chip. These warnings keep working when the cooler can't be reached.

## Lights

The app controls a few parts itself:

| Part | What it can do |
|---|---|
| NZXT RGB & Fan Controller | Colour, rainbow, off |
| Gigabyte motherboards with the 048D:5702 light chip | Colour, rainbow, off |
| Gigabyte GeForce RTX 4070 Ti Gaming OC | Colour, rainbow, off |
| Corsair Dominator Platinum RGB DDR5 on AMD boards (needs the helper) | Colour, rainbow, off |
| Corsair K70 CORE RGB, Razer Naga Left Handed | Off and back on |

Other brands go through [OpenRGB](https://openrgb.org), a separate free program the app can install for you. This has only been tested with OpenRGB's pretend devices. The README in the zip covers the one-time setup some gear needs.

## The helper

Setup asks whether you want it. It is a small Windows service with administrator rights that reads the CPU temperature, applies the night limits and controls the Corsair memory lights. It installs the PawnIO hardware driver, which some games' anti-cheat may object to. Everything else works without it.

By default it caps an NVIDIA graphics card at 70% of its normal limit (never below half or the card's own minimum) and turns CPU boost off. If the app closes or stops checking in for 90 seconds, the daytime limits come back by themselves. Run `.\setup-helper.ps1 -Remove` (or uninstall Goodnight PC) to remove it.

## Build it yourself

With the .NET 10 SDK:

```powershell
.\install.ps1        # build and install the app
.\setup-helper.ps1   # build and install the helper
.\uninstall.ps1      # remove the app, helper and startup entries
.\package.ps1        # make the zip (stops if it finds personal info)
dotnet test tests/Goodnight.Tests
```

[AGENTS.md](AGENTS.md) explains how the code fits together and the safety rules for changing it, for people and coding agents.

## Licence

Goodnight PC is under the [MIT licence](LICENSE). The parts bundled with it keep [their own licences](package/licences).
