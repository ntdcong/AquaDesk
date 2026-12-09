# AquaDesk

A tiny ASCII aquarium for your Windows 10 desktop. Built it because I wanted something chill to leave running while coding — no video loops, no heavy wallpaper app, no extra runtime to install.

Inspired by [POWER-PILL/ASCII-Aquarium](https://github.com/POWER-PILL/ASCII-Aquarium) (which runs on ESP32 hardware). This is a separate rewrite for Windows, not a port of its code or art.

## Features

- Draggable, resizable glass tank widget
- True per-pixel alpha glass with 5 presets + custom RGB
- Six fish species, bubbles, seaweed, castle, snail, occasional jellyfish
- Control panel: fish count, FPS, font size, glass color/opacity, toggles per element
- Pauses itself when a fullscreen app is in the foreground or the session is locked

## Build

No Visual Studio needed. Uses the `csc.exe` that ships with .NET Framework on Windows 10.

```text
AquaDesk/
├─ Program.cs
├─ build.bat
└─ README.md
```

Run `build.bat`. It produces `AquaDesk.exe` and launches it. Save `Program.cs` as UTF-8.

Note: the code targets C# 5 on purpose, since the in-box compiler doesn't support newer syntax.

## Usage

Everything lives in the tray icon (orange fish, bottom-right — check the `^` overflow if hidden).

- Double-click: open the control panel
- Right-click: quick menu (mode, fish count, FPS, pause, exit)
- Drag inside the tank to move it, drag the bottom-right corner to resize

### Display modes

| Mode | Behavior |
|------|----------|
| Widget | Default. Normal window, draggable, other apps cover it normally |
| Desktop | Attaches behind desktop icons via WorkerW. Falls back to Widget if unsupported — never forces an overlay |
| Overlay | Always on top, click-through. Opt-in only |

## Config

Stored at `%APPDATA%\AquaDesk\settings.ini`. Delete it to reset everything (position, colors, mode).

Autostart is a tray toggle; it writes to the current user's Run key, no admin needed.

## Notes

- The glass is real alpha transparency, not a background blur. Proper acrylic would need WPF/DirectComposition — out of scope for a GDI+ app this light.
- Defaults are 12 FPS and ~70 bubbles max. If your machine struggles, drop to 8 FPS and fewer fish.
- Transparency uses `UpdateLayeredWindow`, not `TransparencyKey` — color-keying can't do semi-transparent glass.

## Troubleshooting

- **Tank missing?** Check the tray icon, try "Reset tank position", or delete the config file.
- **Build fails on Vietnamese strings?** Re-save `Program.cs` as UTF-8.
- **SmartScreen warning?** Expected for a locally built exe: More info → Run anyway.

## License

MIT.