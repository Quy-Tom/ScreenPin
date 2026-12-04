# ScreenPin

Pin anything on your screen.

ScreenPin is a lightweight Windows desktop utility that allows you to capture and pin screen regions, application windows, and browser tabs as floating, always-on-top windows.

## Features

- **Static Pin** — Capture and pin any region of your screen.
- **Live Pin** — Display a real-time region of another application window.
- **Browser Tab Capture** — Pin a Chrome tab or a selected region, even when the source tab is in the background.
- **Background Browser Capture** — Continue capturing after closing the browser preview window.
- **Automatic Pairing** — Enter the pairing key once and reuse it for subsequent connections.
- **GPU Rendering** — Hardware-accelerated live rendering using Direct3D 11 and DirectComposition.
- **CPU Rendering** — Alternative rendering mode for compatible desktop capture scenarios.
- H.264 browser streaming with adaptive FPS and quality profiles up to 1440p at 60 FPS.
- Multiple simultaneous pins, including multiple regions from a single browser capture session.
- Automatic pause and resume when all browser pins in a session are hidden or shown.
- Adjustable opacity and resizable floating windows.
- Aspect ratio locking and click-through mode.
- Copy pinned images to the clipboard.
- Customizable global keyboard shortcuts.
- System tray integration and Start with Windows.
- Configurable live capture FPS.

## Download

Download the following files from the Releases section of this repository:

| File | Description |
|---|---|
| `ScreenPin.exe` | Portable Windows desktop application |
| `ScreenPin.BrowserExtension.zip` | Optional Chrome extension for browser tab capture |

No installation or separate .NET Runtime is required for the desktop application.

## System Requirements

- Windows 10 version 2004 or later, or Windows 11.
- 64-bit Windows (x64).
- Compatible graphics hardware for GPU rendering.
- Google Chrome 116 or later for browser tab capture.
- Compatible H.264 encoding and decoding support for browser capture.

## Getting Started

Download and launch `ScreenPin.exe`. The application can also be accessed from the Windows system tray.

### Static Pin

1. Select **Static Pin** or press `Ctrl + Shift + P`.
2. Drag to select a region of your screen.
3. The selected image appears in a floating window.

### Live Pin

1. Select **Live Pin** or press `Ctrl + Shift + L`.
2. Select the application window you want to capture.
3. Select a region in the preview or pin the entire window.
4. The floating window updates as the source changes.

### Browser Tab Capture

#### Install the Chrome Extension

1. Download and extract `ScreenPin.BrowserExtension.zip`.
2. Open `chrome://extensions` in Google Chrome.
3. Enable **Developer mode**.
4. Click **Load unpacked** and select the extracted folder containing `manifest.json`.
5. Optionally, pin the ScreenPin extension to the Chrome toolbar.

#### First-time Pairing

1. Launch ScreenPin Desktop.
2. Open **Settings > Browser Integration**.
3. Click **Copy key**.
4. Open the Chrome tab you want to capture and click the ScreenPin extension icon.
5. Select a quality profile and choose **Pin entire tab** or **Pin region**.
6. Paste the pairing key when prompted.

After successful authentication, the extension remembers the key. Keep the pairing key private.

#### Capture and Manage Browser Pins

1. Open the desired Chrome tab and click the ScreenPin extension icon.
2. Select a quality profile.
3. Choose **Pin entire tab**, or drag to select an area and choose **Pin region**.
4. Use **Add region** or **Add entire tab** to create additional pins from the same session.
5. Click **Done** or close the preview window to continue capturing in the background.
6. To add more pins, reopen the extension from the source tab.

Closing the last pin ends its capture session. You can also use **Stop capture** to end the session. Closing the source tab ends capture.

### Browser Capture Quality

| Profile | Maximum resolution | Target FPS | Target bitrate |
|---|---|---:|---:|
| Performance | 1280 × 720 | 15 | 2 Mbps |
| Balanced | 1920 × 1080 | 30 | 6 Mbps |
| High Quality | 2560 × 1440 | 30 | 12 Mbps |
| Ultra | 2560 × 1440 | 60 | 20 Mbps |

Actual resolution, frame rate, and bitrate depend on the source, encoder support, and system load. Adaptive FPS reduces the frame rate under load. Higher quality profiles may increase CPU and GPU usage.

### Pin Controls

Drag a pinned window to move it, or drag its edges to resize it. Right-click a pinned window to access its available options, including opacity, aspect ratio locking, click-through mode, copying an image, resetting its size, and closing the pin.

Use the global unlock shortcut to restore mouse interaction with click-through pins.

## Default Keyboard Shortcuts

| Shortcut | Action |
|---|---|
| Ctrl + Shift + P | Static Pin |
| Ctrl + Shift + L | Live Pin |
| Ctrl + Shift + U | Unlock All Pins |
| Ctrl + Shift + H | Hide / Show All Pins |
| Ctrl + Shift + X | Close All Pins |

Keyboard shortcuts can be customized in Settings.

## Troubleshooting

- **Cannot connect to ScreenPin:** Make sure ScreenPin Desktop is running and the extension is compatible with the desktop release.
- **Pairing failed:** Copy the current pairing key from Settings and retry.
- **Low frame rate:** Try a lower quality profile and check CPU and GPU usage.
- **Live Pin freezes when a browser is minimized:** Try Browser Tab Capture instead of desktop window capture.
- **Cannot interact with a pin:** Press `Ctrl + Shift + U` (or your configured unlock shortcut).

Some protected content may not be available for capture. Browser capture behavior depends on browser and system support.

## Technology Stack

- C# and .NET 10
- WPF
- Windows Graphics Capture
- Direct3D 11, DXGI and DirectComposition
- Windows Media Foundation (H.264 decoding)
- Vortice.Windows libraries
- Win32 API
- ASP.NET Core and WebSocket
- JavaScript and Chrome Extensions Manifest V3
- Chrome Tab Capture and Offscreen Documents
- WebCodecs (H.264 encoding)

## Application Settings

Settings, pairing information, and diagnostic logs are stored locally in:

`%LocalAppData%\ScreenPin\`

Browser capture communicates with the desktop application over an authenticated local WebSocket connection. The extension stores its pairing information locally.

## Version

Current version: 1.0.0

## Screenshots

### Main Window

![Main Window](ScreenPin.Desktop/docs/screenshots/main-window.png)

### Source Picker

![Source Picker](ScreenPin.Desktop/docs/screenshots/source-picker.png)

### System Tray

![System Tray](ScreenPin.Desktop/docs/screenshots/system-tray.png)

### Settings

![Settings](ScreenPin.Desktop/docs/screenshots/settings.png)
