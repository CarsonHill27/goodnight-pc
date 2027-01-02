GOODNIGHT PC

One click makes your PC dark and quiet for the night while everything you have
open keeps running. One click, or Ctrl+Alt+M, brings it all back. A second
button makes room for VR by closing what VR doesn't need.


INSTALL

1. Unzip the whole folder.
2. Double-click "Set up Goodnight PC.cmd".
   Windows may say it protected your PC, because this app isn't signed by a
   known company. Click "More info", then "Run anyway", if you trust the person
   who gave you this.
3. Answer the question about the helper. You can say no and add it later.

It needs 64-bit Windows 10 or 11 on an Intel or AMD PC. To update, do the same
with the newer zip. Your settings are kept.


WHAT IT DOES AT NIGHT

- Mutes all sound outputs, including any plugged in overnight. Volumes and the
  microphone stay as they are, and anything you unmute yourself stays on.
- Turns the screens off, and keeps them off when a program moves the mouse.
  A screen that can't be switched off, like most laptop screens, goes black.
- Turns lights off (see below), plus the screen on an NZXT Kraken Z cooler.
- With the helper: holds back the CPU and an NVIDIA graphics card (70% of its
  normal limit by default, never under half), so the PC runs cooler and quieter.
  Your work takes somewhat longer. Limits lift by themselves after 90 seconds
  if the app stops checking in.
- Quiets the fans, only with an NZXT Kraken Z cooler AND the NZXT RGB & Fan
  Controller. On any other PC it never touches your fans.
- Lists any open games as a reminder without closing them.
- A switch in the window, off until you turn it on, closes Wallpaper
  Engine, Discord, Steam and Medal at Goodnight and opens them again in the
  morning. Games are never closed. Steam is asked to close and gets 15
  seconds before it is forced. An app that won't open again is named in
  the window and tried again the next time you press Good morning or
  leave VR mode.

If the fans or Ctrl+Alt+M fail, the screens stay on and the button changes to
Good morning, so you can undo the rest. The PC does not sleep, lock or sign out.
You can run Goodnight or Good morning from the window, the icon beside the
clock, the taskbar right-click menu, or Ctrl+Alt+M at night.


VR MODE

- The VR mode button under Goodnight closes Wallpaper Engine, Medal, Strata,
  ChatGPT with Codex, Claude and T3 Code, so VR gets more of the PC. Leave VR
  mode opens them again. It also closes NZXT CAM when this app runs the cooler,
  and leaves that closed.
- AI work that is still running stops, so let it finish first. Command-line
  copies of Claude and Codex close too, but can't be opened again for you.
- Steam, Discord, Spotify, Virtual Desktop, browsers and games stay open. Unity
  is only mentioned, because it may hold unsaved work.
- Sound, screens, lights, fans and power limits don't change.
- Goodnight works from VR mode. Everything stays closed until Good morning.
- VR mode stays on until you leave it, even after a restart.
- An app that won't open again is named in the window. Store copies of ChatGPT
  and Claude can't be checked that way, so look for those yourself.


WHAT YOU SEE

- The window and the taskbar popup show live CPU, GPU, RAM and VRAM use in
  percent, with thin bars that turn amber at 80% and red at 95%. Handy when
  a local AI model or other heavy work is running. Hover over the RAM or VRAM
  numbers to see used and total GB.
- GPU and VRAM use comes from NVIDIA's own driver library; CPU and RAM use
  built-in Windows calls. No extra software and no admin rights. A reading
  that is not available shows a dash.
- A dark mode switch follows Windows until you pick one yourself. Follow
  Windows beside it goes back to that. At night the window is always pure
  black, which suits OLED screens.
- If the CPU or the graphics card stays hot for a few readings, a red
  exclamation mark appears on the icon beside the clock. The window
  heading says Running hot, then Cooling down, and clears once both
  cool off. While the CPU stays that hot, the fans and pump also run
  on a harder curve than the daytime one, until it cools off. A hot
  graphics card only gets the alert. Nothing pops up unless you turn
  on the Pop up a warning when the PC runs hot switch in the window.


LIGHTS

The app knows these itself:
- NZXT RGB & Fan Controller
- Gigabyte motherboards with the RGB Fusion chip 048D:5702
- Gigabyte GeForce RTX 4070 Ti Gaming OC
- Corsair Dominator Platinum RGB DDR5 on AMD boards (needs the helper)
- Corsair K70 CORE RGB and Razer Naga Left Handed (these only go dark and come
  back, they don't follow the colour)

For everything else press "Get OpenRGB" in the app. OpenRGB is a separate, free
program that knows a very long list of parts and gear from ASUS, MSI, ASRock,
Corsair, Razer, Logitech, SteelSeries, HyperX, G.Skill, Lian Li, Cooler Master,
EVGA and many more. Look yours up at openrgb.org.

Good to know:
- Fans and strips on a motherboard's ARGB plug: open OpenRGB beside the clock
  once and set how many lights they have, or they stay as they are.
- Smart lights such as Philips Hue, Govee, WLED, Nanoleaf, LIFX or Yeelight:
  add them once in OpenRGB's settings.
- Memory and some motherboards only show up when OpenRGB runs as administrator.
- While looking for parts, OpenRGB can change what some lights show.
- iCUE, Synapse, Armoury Crate, SignalRGB and the like may turn lights back on.
  Close them if that happens.
- OpenRGB often can't tell what a light showed before. Those lights get the
  colour picked in this app in the morning.


GOOD TO KNOW

- This was made and tried on one PC. Other hardware should work as described
  but hasn't been tested. There is no warranty.
- It sends nothing anywhere. The only downloads are PawnIO and OpenRGB, and
  only if you say yes.
- Removed your NZXT cooler? Delete %LOCALAPPDATA%\GoodnightPC\settings.json, or
  the app keeps warning that it is missing.
- NZXT CAM keeps coming back after a restart? Turn off "start with Windows" in
  CAM itself. Only one app can control the cooler.
- What it did is written in %LOCALAPPDATA%\GoodnightPC\goodnight.log.

REMOVE

Press Good morning, or Leave VR mode, if either is on. Then remove it in
Windows Settings under Installed apps.
