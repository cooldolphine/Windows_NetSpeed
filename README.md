# Windows_NetSpeed

An ultra-lightweight internet speed meter that lives **inside the Windows 10 taskbar**, right next to the system tray.

It shows live download and upload speed, updated every second:

```
↓ 1.25 MB/s
↑ 84.0 KB/s
```

No installer, no dependencies, no background services. It is a single small `.exe` that you build yourself from one source file using the .NET compiler that already ships with Windows.

<!-- Add a screenshot: put taskbar.png in the repo and uncomment the next line -->
<!-- ![NetSpeed on the taskbar](taskbar.png) -->

## Features

- Embedded in the real taskbar, not a floating window. Your app icons never run underneath it.
- Very low resource use: well under 1% CPU and roughly 10–15 MB RAM.
- Automatically matches your light or dark taskbar theme.
- DPI-aware, so the text stays sharp on high-DPI screens.
- Adds itself to your Startup folder, so it launches at login.
- Recovers on its own if Explorer restarts.
- Single instance: launching it twice does nothing.

## Requirements

- Windows 10 with the taskbar at the bottom or top of the screen
- .NET Framework 4.x (already included with Windows 10)

## Installation

1. Download or clone this repository.
2. Double-click **`build.bat`**.

That's it. `build.bat` will:

1. Stop any running copy of NetSpeed.
2. Compile `NetSpeed.cs` into `NetSpeed.exe`.
3. Create a shortcut in your Startup folder so it runs at login.
4. Start the meter.

> Keep the folder in a permanent location. The startup shortcut points to `NetSpeed.exe` inside it.

## Usage

- The meter appears just left of the system tray.
- **Right-click** it and choose **Exit** to close it. The taskbar gets its full width back.

## Uninstall

1. Right-click the meter and choose **Exit**.
2. Press `Win + R`, type `shell:startup`, and delete the `NetSpeed` shortcut.
3. Delete the folder.

## How it works

Windows does not allow normal programs to add widgets to the taskbar. NetSpeed makes its window a child of the taskbar (`Shell_TrayWnd`), narrows the taskbar's app-icon area (`ReBarWindow32`) by the meter's width, and places itself next to the tray (`TrayNotifyWnd`). Once per second it reads the byte counters of your active network adapters and shows the difference. The list of adapters is refreshed every 10 seconds.

## Limitations

- Works on **Windows 10 only**. Windows 11 uses a different taskbar, so the embedding does not work there.
- Horizontal taskbars only. A vertical (side) taskbar is not supported.
- Speeds are summed across all active network adapters, including virtual ones such as VPN or VM adapters, so traffic can be counted more than once in some setups.
- If you kill the process from Task Manager instead of using **Exit**, the taskbar's app area may stay slightly narrower until you start NetSpeed again and exit it properly, or restart Explorer.

## Troubleshooting

- **Doesn't start at login:** check the **Startup apps** tab in Task Manager and make sure NetSpeed is not set to Disabled.
- **Something looks wrong:** errors are logged to `%TEMP%\netspeed.log`. Paste that path into the `Win + R` box to open it.
- **Build fails:** make sure `NetSpeed.cs` and `build.bat` are in the same folder.

## License

MIT. See [LICENSE](LICENSE) if present, or add one to your fork.
