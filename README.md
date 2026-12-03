# ScreenPin

Pin anything on your screen.

ScreenPin is a lightweight Windows desktop utility that allows you to capture and pin screen regions as floating, always-on-top windows.

## Features

- **Static Pin** — Capture and pin any region of your screen.
- **Live Pin** — Display a real-time region of another application window.
- **GPU Rendering** — Hardware-accelerated live capture using Direct3D 11 and DirectComposition.
- **CPU Rendering** — Alternative rendering mode for compatibility.
- Multiple simultaneous pins.
- Adjustable opacity.
- Resizable floating windows.
- Aspect ratio locking.
- Click-through mode.
- Copy pinned images to the clipboard.
- Customizable global keyboard shortcuts.
- System tray integration.
- Start with Windows.
- Configurable live capture FPS.

## Download

Download ScreenPin.exe from the Releases section of this repository.

No installation or separate .NET Runtime is required.

## System Requirements

- Windows 10 version 2004 or later, or Windows 11.
- 64-bit operating system.
- Compatible graphics hardware for GPU rendering.

## Getting Started

1. Download ScreenPin.exe.
2. Launch the application.
3. Select Static Pin or Live Pin.
4. Select the region you want to pin.
5. Right-click a pinned window to access its options.

## Default Keyboard Shortcuts

| Shortcut | Action |
|---|---|
| Ctrl + Shift + P | Static Pin |
| Ctrl + Shift + L | Live Pin |
| Ctrl + Shift + U | Unlock All Pins |
| Ctrl + Shift + H | Hide / Show All Pins |
| Ctrl + Shift + X | Close All Pins |

Keyboard shortcuts can be customized in Settings.

## Technology Stack

- C#
- .NET 10
- WPF
- Windows Graphics Capture
- Direct3D 11
- DXGI
- DirectComposition
- Vortice.Windows libraries
- Win32 API

## Application Settings

Settings and diagnostic logs are stored locally in:

`%LocalAppData%\ScreenPin`

## Version

Current version: 1.0.0

## Roadmap

- Pin Manager.
- Browser Tab Capture.
- Further performance optimizations.
- Additional customization options.

## Screenshots

### Main Window

![Main Window](ScreenPin.Desktop/docs/screenshots/main-window.png)

### Source Picker

![Live Pin](ScreenPin.Desktop/docs/screenshots/source-picker.png)

### System Tray

![Live Pin](ScreenPin.Desktop/docs/screenshots/system-tray.png)

### Settings

![Settings](ScreenPin.Desktop/docs/screenshots/settings.png)