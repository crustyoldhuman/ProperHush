<h1 align="center">
  ProperHush: Night Audio & Voice Boost
</h1>
<p align="center"><img width="400" src="https://github.com/user-attachments/assets/70ba1923-c707-47b1-b347-363e6e5becd5" /></p>

<h3 align="center">
A lightweight Windows system tray controller for late-night bass taming and dialogue clarity. Powered by Equalizer APO.</h3>

## What is ProperHush?

ProperHush is a compact, native Windows 10/11 system tray utility that puts two practical, no-nonsense audio modes one click away: **Night Mode** (to rein in wall-shaking bass when everyone else is asleep) and **Voice Boost** (to pull mumbled dialogue forward without turning explosions into ear-splitting clipping).
<p align="center"><img width="600" src="https://github.com/user-attachments/assets/a7d5e20d-98b5-498d-92ca-e66c9eb81d67" /></p>

Instead of running a bloated audio suite or hijacking your system mixer, ProperHush manipulates **Equalizer APO** cleanly under the hood from your system tray, automates itself on a schedule, and leaves your audio signal completely untouched whenever its modes are turned off.

## Is ProperHush for me?

* Are you running 64-bit Windows 10 (2004+) or Windows 11? ***YES!***
* Do you watch movies, shows, or streams late at night and constantly ride the volume remote whenever an action scene kicks in? ***YES!***
* Do you struggle to hear quiet dialogue over loud soundtracks and effects? ***YES!***
* Do you want a full-band parametric mastering suite with compressor graphs and rack plugins? ***NO!*** (Equalizer APO's own Configuration Editor has you covered there.)
* Do you want something that automatically flips Night Mode on at bedtime and shuts it back off in the morning—even if your PC was asleep or turned off? ***YES!***
* Are you using stereo speakers, headphones, or a full 5.1 / 7.1 surround setup? ***YES!***
* Are you sending raw bitstreamed Dolby/DTS audio directly to a receiver (bypassing Windows PCM mixing)? ***NO!*** (Equalizer APO only processes standard Windows PCM audio streams.)

## Features

### Sound Modes & Adjustable Strength
* **Night Mode:** Purely subtractive bass control across all channels—zero compression, zero artificial pumping. Uses strength-scaled cascaded high-pass filtering (60–150 Hz) paired with a low-shelf cut to tame booming sub-bass and subwoofer rumble while leaving mids and highs natural.
* **Voice Boost:** Targeted vocal clarity shaping (1 kHz and 2.5 kHz presence boosts with a gentle 6.5 kHz top-end roll-off) backed by a `-1.5 dB` headroom trim and the bundled **Airwindows ClipSoftly** soft clipper to keep sudden peaks smooth and distortion-free.
* **Mix & Match:** Toggle **Night Mode** and **Voice Boost** independently, or run both at the same time.
* **Per-Mode Strength Sliders:** Whenever a mode is active, a vertical strength slider appears right beside its button (**25% to 125%**, default 100%, in 5% steps with scroll-wheel support) so you can dial in anything from subtle refinement to heavy late-night suppression.
<p align="center"><img width="600" src="https://github.com/user-attachments/assets/a16d3719-f08a-4c72-b6ca-060076c48315" /></p>

### Automated Scheduler & Missed-Event Recovery
* **Day & Time Rules:** Schedule Night Mode, Voice Boost, both, or Off for any combination of days (Every day, Weekdays, Weekends, or individual days of the week).
* **Fast Time Entry:** Supports both **12-hour (AM/PM)** and **24-hour** clock modes, direct keyboard digit typing, stepper buttons, and mouse-wheel scrolling over the hour and minute controls.
* **Conflict Guard:** Prevents duplicate overlapping schedules by highlighting and smoothly scrolling directly to the conflicting entry.
* **State Recovery:** If your PC was powered off, asleep, or locked when a scheduled change should have fired, ProperHush automatically catches up to the most recent missed schedule on boot, wake, or unlock—without overwriting manual changes you've already made afterward.
<p align="center"><img width="600" src="https://github.com/user-attachments/assets/ee9e3810-7d11-48d1-a543-97e4013ddd3f" /></p>

### System Tray Widget & Live Visualizer
* **Quick Tray Access:** Left-click the tray icon to slide the popup in or out from behind the taskbar itself. Double-clicks are swallowed cleanly, and right-clicking opens the compact **Options / Exit** menu.
* **At-a-Glance Tray Icon:** The tray icon swaps automatically between active and inactive appearances so you always know if if your audio is being filtered or not with a glance.
* **Live Spectrum Visualizer:** A 25-bar logarithmic frequency visualizer (35 Hz – 14 kHz via passive, read-only WASAPI loopback) animates smoothly at the bottom of the Controls tab and pauses automatically whenever the popup is hidden or you switch to the Schedule tab.
* **Scroll-Friendly UI:** Switch between **Controls** and **Schedule** by clicking the tabs or scrolling your mouse wheel over the tab bar.

### Device Selection & Smart Speaker-Layout Handling
* **Live Output Switching:** Pick any playback endpoint registered with Equalizer APO straight from the top dropdown (or scroll over the closed dropdown with your mouse wheel to step through devices).
* **Quick EAPO Access:** Jump directly into Equalizer APO's **Device Selector / Configurator** or hit **Refresh list** to detect newly enabled audio devices without restarting ProperHush.
* **Dynamic Channel Awareness:** Automatically probes your selected device's actual speaker configuration (**Mono, Stereo, 2.1, Quad, Surround, 5.1, 6.1, 7.1**, or custom multi-channel layouts) and adapts the bundled Airwindows ClipSoftly soft-clipper routing per channel group—reacting live if your Windows speaker layout changes, preserving your surround and LFE channels.
<p align="center"><img width="600" src="https://github.com/user-attachments/assets/63bd4f4b-b679-4a1d-b94f-8b4dc9f317e0" /></p>

### Clean Audio Pass-Through
* Turning both modes **Off** or exiting ProperHush writes an empty pass-through config (`# ProperHush - Off`), unloading all ProperHush EQ and VST stages so your audio stays clean.
* On fresh Equalizer APO installations with unmodified stock defaults (`Preamp: -6 dB`, `Include: example.txt`, flat 15-band `GraphicEQ`), ProperHush automatically comments those defaults out so they don't color your sound. Any custom Equalizer APO rules you've written yourself are left untouched.

### Native Windows Integration & Options
* **Live Windows Visual Awareness:** Automatically mirrors Windows' **Transparency effects**, **Animation effects**, and **Window shadow** settings in real time—no restart needed.
* **Start on System Boot:** So it starts when your system starts.
* **Quiet Startup Option:** Choose whether manually opening ProperHush pops up the main window or launches quietly into the tray.
* **Zero Bloat, Zero Telemetry:** 100% free, open-source, offline, and private. All settings are stored locally in `%LocalAppData%\ProperHush\ProperHushSettings.json`.
<p align="center"><img width="600" src="https://github.com/user-attachments/assets/95798272-6157-4007-b207-5390c3c3a9a7" /></p>

## System Requirements

* **OS:** Windows 10 (Version 2004 / Build 19041 or newer) or Windows 11 (64-bit / x64).
* **Audio Engine:** **Equalizer APO (64-bit)** (bundled inside the GitHub Setup Installer, or installable separately for Portable / Microsoft Store builds).
* **Runtime:** None required—ProperHush ships self-contained (no separate `.NET 10 Desktop Runtime` install needed).
* **Storage:** ~125 MB of free disk space for the standard installation.
* **Hardware:** Speakers or headphones connected to your PC, and ears to judge whether the bass stopped rattling your drywall.

## Installation & Download

Choose whichever version:

* **Setup Installer (`ProperHush_<version>_Setup_x64.exe` — Recommended for GitHub):**
  Download from the [Releases](https://github.com/crustyoldhuman/ProperHush/releases) page and run the installer. If Equalizer APO is not already on your system, the Setup Wizard automatically launches the bundled official Equalizer APO (64-bit) installer before finishing and walks you through the steps, so you can select your playback device(s) right away when you first launch ProperHush.
* **Microsoft Store:**
  Easy one-click install with automatic updates (available via the [crustyoldhuman Microsoft Store page](https://apps.microsoft.com/search/publisher?name=crustyoldhuman)). Requires Equalizer APO (64-bit) to be installed separately.

### First-Time Equalizer APO Setup
1. When installing Equalizer APO (either via the bundled step in the ProperHush Setup Wizard or from [equalizerapo.com](https://equalizerapo.com/download)), check the playback device(s) you want ProperHush to control in Equalizer APO's **Device Selector / Configurator**.
2. Restart Windows if prompted (a reboot is often needed before Equalizer APO begins processing audio on newly checked devices).
3. If Equalizer APO is installed in a non-standard folder—or if you install it after ProperHush—ProperHush will show a quick **Browse** prompt in the main popup so you can point it to your Equalizer APO folder.

### Uninstalling
1. Open your Settings > Apps > Installed Apps page and search for ProperHush
2. Left-click the 3-dot menu on the right side of the ProperHush listing, and select "Uninstall" 

*Note* Uninstalling the Setup version cleanly stops ProperHush, removes startup entries, asks whether you'd like to keep or delete your saved settings and Equalizer APO integration files, and checks if you also want to uninstall Equalizer APO.

## Building from Source

1. Install the **.NET 10 SDK** on 64-bit Windows.
2. Place the 64-bit Windows VST2 build of **Airwindows ClipSoftly** (`ClipSoftly64.dll` renamed to `ClipSoftly.dll`) at `Plugins\ClipSoftly.dll` (if omitted, ProperHush still compiles with a build warning and falls back to EQ-only Voice Boost).
3. For Inno Setup installer builds, place the official `EqualizerAPO-x64-1.4.2.exe` installer and its `EqualizerAPO_LICENSE.txt` inside `Installer\Dependencies\`.
4. Build in Visual Studio or run `PUBLISHSCRIPT.ps1` to produce Portable, Inno Setup, or MSIX packages under `OutputBuilds\`.

## Licensing & Third-Party Credits

* **ProperHush** is free and open-source software licensed under the **GNU General Public License v3.0 (GPL-3.0)**. You are free to use, study, modify, and redistribute it under the terms of the GPL-3.0 license (see `LICENSE.txt` / [gpl-3.0](https://www.gnu.org/licenses/gpl-3.0.en.html)).
* **Airwindows ClipSoftly** (bundled VST2 soft clipper) is licensed under the **MIT License** (see `THIRD_PARTY_LICENSES.txt`).
* **Equalizer APO** (required dependency; official installer bundled in GitHub Setup releases) is licensed under the **GPL-2.0-or-later** license (Corresponding Source archive is provided alongside installer releases on the GitHub Releases page).

## Check Out My Other Projects

* **ProperDim:** Dependable screen brightness and dimming utility built for non-DDC displays (HD TVs, stubborn monitors, etc.) and regular monitors alike—featuring an automated scheduler with state recovery, global hotkeys, and custom minimum brightness. Win 10/11.
  * GitHub: https://github.com/crustyoldhuman/ProperDim
  * Microsoft Store: https://apps.microsoft.com/detail/9p4lhj799hxm
* **Rapt Video Player:** Zero-bloat, dark-room video and audio player with no-fuss GPU Super Resolution, ambient edge glow, CRT filter, draggable/syncable subtitles, and an audio visualizer. Win 10/11.
  * Try in Browser: https://crustyoldhuman.github.io/Rapt/RaptVideoPlayer.html
  * GitHub: https://github.com/crustyoldhuman/Rapt
  * Microsoft Store: https://apps.microsoft.com/detail/9p074tf9rtj2
* **SkyPeek:** Compact, privacy-respecting Windows system tray weather app featuring live radar, 24-hour and 10-day forecasts, granular alerts, and full keyboard accessibility with zero ads, sign-ups, or API keys. Win 10/11.
  * GitHub: https://github.com/crustyoldhuman/SkyPeek
  * Microsoft Store: https://apps.microsoft.com/detail/9pk6cb35bsgd
* **ReadyRadar:** A highly polished and immediate radar app covering all 50 states in USA. Simple to use, free, no sign ups, no API keys, and advanced features. For Android 10 and up.
  * GitHub: https://github.com/crustyoldhuman/ReadyRadar
* **FeelFile:** An easy way to log and track your emotions on your android phone. Features 100+ emotions, reminder alarms, importing/exporting, and more. For Android 10 and up.
  * GitHub: https://github.com/crustyoldhuman/FeelFile

If you like ProperHush and want to say "yo", feel free to check out my streams on [Twitch](https://www.twitch.tv/crustyoldhuman) / [YouTube](https://youtube.com/@crustyoldhuman) or [throw me a coffee](https://www.paypal.com/ncp/payment/Q8QU63UWEDDVQ).

---
*-Created with love by [crustyoldhuman](https://github.com/crustyoldhuman)*
