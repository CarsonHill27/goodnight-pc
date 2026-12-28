# Goodnight PC

One click makes a Windows PC dark and quiet for the night while everything you have open keeps running. One click, or Ctrl+Alt+M, brings it all back in the morning.

<img src="pictures/day.png" width="300" alt="The window by day, with the coolant temperature in a sun and a Goodnight button"> <img src="pictures/night.png" width="300" alt="The window at night, with a moon and a Good morning button">

## Install

1. Download `Goodnight.PC.zip` from the [latest release](../../releases/latest) and unzip it.
2. Double-click **Set up Goodnight PC**.
3. Windows may warn that the publisher is unknown, because the app isn't signed. If you want to go ahead, click **More info**, then **Run anyway**.

It needs 64-bit Windows 10 or 11 on an Intel or AMD PC. To remove it, use Installed apps in Windows Settings.

**This was made and tried on one PC.** Other hardware should work as described but hasn't been tested. There is no warranty.

## What it does at night

- Mutes the sound.
- Turns the screens off, and keeps them off when a program moves the mouse. A screen that can't be switched off, like most laptop screens, goes black.
- Turns the lights off.
- Quiets the fans, only with an NZXT Kraken Z cooler and the NZXT RGB & Fan Controller. On any other PC it never touches the fans.
- With the optional helper, holds back the CPU and an NVIDIA graphics card so the PC runs cooler and quieter. Work takes somewhat longer.

It never sleeps, locks or signs out.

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

## Build it yourself

With the .NET 10 SDK:

```powershell
.\install.ps1        # build and install the app
.\setup-helper.ps1   # build and install the helper
.\package.ps1        # make the zip
dotnet test tests/Goodnight.Tests
```

[AGENTS.md](AGENTS.md) explains how the code fits together and the safety rules for changing it, for people and coding agents.

## Licence

Goodnight PC is under the [MIT licence](LICENSE). The parts bundled with it keep [their own licences](package/licences).
