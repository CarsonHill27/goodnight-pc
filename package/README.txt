GOODNIGHT PC

One click makes your PC dark and quiet for the night while everything you have
open keeps running. One click, or Ctrl+Alt+M, brings it all back.


INSTALL

1. Unzip the whole folder.
2. Double-click "Set up Goodnight PC.cmd".
   Windows may say it protected your PC, because this app isn't signed by a
   known company. Click "More info", then "Run anyway", if you trust the person
   who gave you this.
3. Answer the question about the helper. You can say no and add it later.

It needs 64-bit Windows 10 or 11 on an Intel or AMD PC.


WHAT IT DOES AT NIGHT

- Mutes the sound.
- Turns the screens off, and keeps them off when a program moves the mouse.
  A screen that can't be switched off, like most laptop screens, goes black.
- Turns lights off (see below).
- With the helper: holds back the CPU and an NVIDIA graphics card, so the PC
  runs cooler and quieter. Your work takes somewhat longer.
- Quiets the fans, only with an NZXT Kraken Z cooler AND the NZXT RGB & Fan
  Controller. On any other PC it never touches your fans.

The PC does not sleep, lock or sign out.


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
- What it did is written in %LOCALAPPDATA%\GoodnightPC.

REMOVE

Press Good morning, then remove it in Windows Settings under Installed apps.
