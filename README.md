# NetSpeed

An ultra-lightweight internet speed meter that lives **inside the Windows taskbar**, right next to the system tray (Windows 10 and Windows 11).

It shows live download and upload speed, updated every second:

```
↓ 1.25 MB/s
↑ 84.0 KB/s
```

No installer, no dependencies, no background services. It is a single small `.exe` that you build yourself from one source file using the .NET compiler that already ships with Windows.

<!-- Add a screenshot: put taskbar.png in the repo and uncomment the next line -->
<!-- ![NetSpeed on the taskbar](taskbar.png) -->

## Features

- Embedded in the real taskbar. On Windows 10 your app icons never run underneath it.
- Tested on Windows 10. Windows 11 support is experimental and untested, with an automatic floating fallback if embedding is not possible.
- Very low resource use: well under 1% CPU and roughly 10-15 MB RAM.
- Matches your light or dark theme, with an optional custom background color.
- DPI-aware, so the text stays sharp on high-DPI screens.
- Starts automatically at login and recovers if Explorer restarts.
- Single instance: launching it twice does nothing.

## Requirements

- Windows 10 or Windows 11, taskbar at the bottom or top of the screen
- .NET Framework 4.x (already included with Windows)

## Installation

1. Download or clone this repository.
2. Double-click **`build.bat`**.

`build.bat` will stop any running copy, compile `NetSpeed.cs` into `NetSpeed.exe`, create a shortcut in your Startup folder so it runs at login, and start the meter.

> Keep the folder in a permanent location. The startup shortcut points to `NetSpeed.exe` inside it.

## Usage

The meter appears just left of the system tray. Right-click it for:

- **Float above taskbar**: switch between embedded and floating mode. In floating mode you can drag the meter anywhere.
- **Background color...** / **Reset color**: match your taskbar color. The text color adjusts automatically.
- **Exit**

### If the meter is invisible on Windows 11

Windows 11 support is experimental: it has not been tested on a real Windows 11 PC, and Windows 11 changes its taskbar between updates, so embedding may not work on every build. Double-click **`mode-float.bat`** to switch to floating mode without needing to see the meter. Use **`mode-embedded.bat`** to switch back.

Settings are stored in `%APPDATA%\netspeed.txt`.

## Uninstall

1. Right-click the meter and choose **Exit**.
2. Press `Win + R`, type `shell:startup`, and delete the `NetSpeed` shortcut.
3. Delete the folder (and `%APPDATA%\netspeed.txt` if you like).

## How it works

Windows does not allow normal programs to add widgets to the taskbar. NetSpeed makes its window a child of the taskbar (`Shell_TrayWnd`) and places itself next to the tray (`TrayNotifyWnd`). On Windows 10 it also narrows the taskbar's app-icon area (`ReBarWindow32`) by the meter's width. On Windows 11 there is no such area, so the meter is drawn over the free space beside the tray. Once per second it reads the byte counters of your active network adapters and shows the difference.

## Limitations

- Embedding relies on undocumented taskbar internals, so it may break after a Windows update. Floating mode always works.
- On Windows 11 the meter covers part of the taskbar next to the tray. If you left-align taskbar icons and have many open, the meter may sit over some of them.
- The background is a solid color, not transparent. Use **Background color...** to match your taskbar.
- Horizontal taskbars only.
- Speeds are summed across all active network adapters, including virtual ones such as VPN or VM adapters, so traffic can be counted more than once in some setups.
- If you kill the process from Task Manager instead of using **Exit**, the Windows 10 taskbar's app area may stay slightly narrower until you start NetSpeed again and exit it properly, or restart Explorer.

## Troubleshooting

- **Doesn't start at login:** check the **Startup apps** tab in Task Manager and make sure NetSpeed is not set to Disabled.
- **Something looks wrong:** errors are logged to `%TEMP%\netspeed.log`. Paste that path into the `Win + R` box to open it.
- **Build fails:** make sure `NetSpeed.cs` and `build.bat` are in the same folder.

## License

MIT. See [LICENSE](LICENSE) if present, or add one to your fork.
