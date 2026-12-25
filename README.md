<p align="center">
  <img src="assets/icon.png" width="96" alt="TinyFPS icon">
</p>

<h1 align="center">TinyFPS</h1>

<p align="center">
  A tiny, free FPS counter for Windows that appears in the corner when you play a game, and stays out of the way when you don't.
</p>

<p align="center">
  <a href="https://github.com/wahajahmed-ftw/TinyFPS/releases/latest"><img src="https://img.shields.io/github/v/release/wahajahmed-ftw/TinyFPS?label=download&color=4c1" alt="Download"></a>
  <img src="https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0078D4" alt="Windows 10 and 11">
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MITNC--1.1-blue" alt="MITNC-1.1 licence"></a>
</p>

<p align="center">
  <img src="assets/hero.png" alt="TinyFPS showing 144 FPS in the top-right corner of the screen">
</p>

## Why TinyFPS

Most FPS overlays are paid, come bundled with a big app, or cover half the screen with stats. TinyFPS shows one number.

- **Shows up on its own.** Start a game and the counter appears. Alt-Tab out and it disappears. There's nothing to set up.
- **Tiny.** One small badge in the corner. About 50 MB of RAM and almost no CPU.
- **Doesn't touch your games.** No code is injected or hooked into games. It reads the frame timings Windows already records, the same way Intel's own tools do.
- **Works with any game.** DirectX 9, 10, 11 and 12, Vulkan and OpenGL; Steam, Epic, Xbox, Riot, GOG or anything else.
- **Clicks pass through it.** It never steals focus or blocks your mouse.

<p align="center">
  <img src="assets/variants.png" alt="Green at 60 FPS and up, yellow from 30, red below 30, plus optional frame time and 1% low">
</p>

The number is green at 60 FPS and above, yellow from 30 to 59, and red below 30. Frame time and 1% low are optional extras, off by default.

## Install

1. Download **`TinyFPS-1.0.0.zip`** from the [latest release](https://github.com/wahajahmed-ftw/TinyFPS/releases/latest) and unzip it.
2. Double-click **`Install.cmd`** and click **Yes** on the Windows permission prompt.

That's it. TinyFPS is installed to `C:\Program Files\TinyFPS`, starts now, and starts by itself every time you log in.

> **Windows may warn you the first time.** TinyFPS isn't code-signed (signing certificates are costly for a free hobby project), so SmartScreen may say *"Windows protected your PC"*. Click **More info → Run anyway**. The full source is here if you'd rather build it yourself.

**Why does it need admin rights?** Windows only lets admin programs read other apps' frame timings. You approve this once at install. After that, a startup task launches TinyFPS at login without asking again.

## Using it

| | |
|---|---|
| **`Ctrl+Shift+F11`** | Switch mode: **Auto** (only in games) → **Always show** → **Hidden** |
| **Tray icon** (three green bars) | Right-click for mode, corner, size, extras, start with Windows, settings and log |
| **Double-click the tray icon** | Same as the hotkey |

### When does it show?

In Auto mode, the app in front must be drawing frames, must not be on the ignore list, and must be **any** of:

- running fullscreen or borderless
- a game Windows has recognised (Xbox Game Bar's game list)
- installed in a game folder (Steam, Epic, Xbox, Riot, GOG, Ubisoft, EA, Rockstar, or any folder called `Games`)
- on your `alwaysShow` list

Browsers, video players, Discord, OBS and game launchers are ignored out of the box, so a fullscreen YouTube video won't trigger it.

## Settings

Right-click the tray icon → **Edit settings file**, or open `%APPDATA%\TinyFPS\config.ini`. Changes apply a few seconds after you save.

| Setting | Default | What it does |
|---|---|---|
| `mode` | `auto` | `auto`, `always` or `hidden` |
| `corner` | `topright` | `topright`, `topleft`, `bottomright`, `bottomleft` |
| `margin` | `10` | Distance from the edge, in pixels |
| `fontSize` | `15` | Text size (tray menu: Small 12, Medium 15, Large 20) |
| `backgroundOpacity` | `140` | `0` = no background, `255` = solid |
| `showFrameTime` | `false` | Adds frame time, e.g. `6.9 ms` |
| `showOnePercentLow` | `false` | Adds 1% low FPS |
| `goodFps` / `okFps` | `60` / `30` | Where the colour turns yellow and red |
| `hotkey` | `Ctrl+Shift+F11` | Modifiers: `Ctrl`, `Alt`, `Shift`, `Win` |
| `startWithWindows` | `true` | Start at login |
| `ignore` | browsers, players, launchers… | Apps that never count as games |
| `alwaysShow` | *(empty)* | Apps that always count as games, e.g. `javaw.exe` for Minecraft |

## Troubleshooting

**It doesn't appear in a game.** The game is probably using *exclusive fullscreen*, which no normal window can draw over. Switch the game to **Borderless** or **Windowed Fullscreen**. If the game runs in a small window, add its `.exe` name to `alwaysShow`.

**It appears over something that isn't a game.** Add that app's `.exe` name to `ignore`.

**It says it can't read frames.** Make sure TinyFPS was started with admin rights (reinstall with `Install.cmd`). The log explains what went wrong.

**Why did it show or hide?** Right-click the tray icon → **Open log**. Each time the app in front changes, the log says what TinyFPS saw and what it decided. Set `debugLog=true` for more detail.

**Will anti-cheat ban me for this?** TinyFPS never injects into, hooks or reads the memory of a game. It only reads timing data Windows publishes for every app. No tool can promise how every anti-cheat behaves, but this is the least intrusive way to measure FPS.

## How it works

```
Game draws a frame ──► Windows records a "frame presented" event (ETW)
                                 │
                       PresentMon (Intel) listens for those events
                                 │  one line per frame
                                 ▼
                       TinyFPS averages the last ~1.5 s of frame times
                                 │
           4× a second: is the app in front a game?
                  │ yes                         │ no
                  ▼                             ▼
        draw the badge in the corner          hide
```

- [`FrameSource.cs`](src/FrameSource.cs) runs [PresentMon](https://github.com/GameTechDev/PresentMon) hidden and turns its frame timings into FPS.
- [`GameDetector.cs`](src/GameDetector.cs) decides whether the app in front is a game.
- [`OverlayWindow.cs`](src/OverlayWindow.cs) is the click-through, always-on-top badge.
- [`TrayApp.cs`](src/TrayApp.cs) ties it together: tray menu, hotkey and the show/hide check.

## Build from source

You need Windows 10 or 11 and nothing else: the build uses the C# compiler included with Windows.

```powershell
git clone https://github.com/wahajahmed-ftw/TinyFPS.git
cd TinyFPS
.\build.ps1          # builds dist\TinyFPS.exe (downloads PresentMon and checks its fingerprint)
.\install.ps1        # installs to C:\Program Files\TinyFPS and starts it
```

`.\build.ps1 -Release` also makes the release zip, and `.\build.ps1 -Images` redraws the pictures in `assets\`.

## Uninstall

Double-click **`Uninstall.cmd`** (in the zip, or run `uninstall.ps1` from `C:\Program Files\TinyFPS`). It stops TinyFPS, removes the startup task and the program folder. Your settings in `%APPDATA%\TinyFPS` are kept. Add `-RemoveSettings` to `uninstall.ps1` to delete them too.

## Credits

Frame timing comes from [PresentMon](https://github.com/GameTechDev/PresentMon) by Intel, MIT licence, see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
TinyFPS itself is under the [MIT + No Capture License (MITNC-1.1)](LICENSE). You can use, change, share and sell it, unless you are an AI company that the licence excludes for how it restricts its models. That exception makes it source-available, not open source.
