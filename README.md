# MusicBar

Control music from the Windows 11 taskbar. MusicBar shows album art, the track title, artist, and playback progress in the space between Widgets and Start.

![MusicBar preview with playback controls and a progress bar](MusicBar.png)

## Getting started

1. Download `MusicBar.exe` from **Releases** or [build it from source](#build-from-source).
2. On Windows 11 x64, open **Settings → Personalization → Taskbar → Taskbar behaviors** and set **Taskbar alignment** to **Center**.
3. Run `MusicBar.exe` and start playing music in your browser or media player. No installation is required.

## Controls

- **Previous, play/pause, next** — control playback without switching windows.
- **Progress bar** — click to jump to a different point in the track if your player supports seeking.
- **Exit** — right-click the widget or its system tray icon and select the only menu item. The current app interface is in Russian.

## Compatibility

MusicBar uses Windows Global System Media Transport Controls. When multiple apps are playing media, Windows selects the active session. Available controls, artwork, and timing information depend on the player. Track information and artwork have been verified with Yandex Music in Microsoft Edge.

MusicBar displays a transparent overlay on the primary taskbar. If there is too little space to the left of Start, the widget hides automatically. Try closing a few windows to free up space.

## Build from source

Open PowerShell in the repository root on Windows 11 x64 and run

```powershell
.\Compile.ps1
```

The script uses the .NET Framework compiler and Windows metadata files included with Windows. It creates `MusicBar.exe` next to the script. Close any running copy from that folder before rebuilding.

GitHub Actions also builds the app and uploads the executable as the `MusicBar-Windows` artifact. Releases are published manually.
