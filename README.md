# TrayTemp

A lightweight Windows system tray application that displays CPU and GPU temperatures in real-time.

**Note**: This entire project is AI slop.

## Features

- **Dual Temperature Display** - Shows CPU and GPU temperatures as separate icons in the Windows notification area
- **Real-time Updates** - Temperatures refresh every second
- **DPI-Aware Icons** - Automatically scales icons for high-DPI displays (125%, 150%, 175%, 200%)
- **Light/Dark Theme Support** - Icon text color automatically matches your Windows taskbar theme
- **Multi-GPU Support** - Choose which GPU to monitor from a list of detected GPUs
- **Max Temperature Tracking** - Optionally display the maximum temperature over a configurable interval (1, 2, 5, or 10 minutes)
- **Auto-Start** - Option to launch TrayTemp automatically when Windows starts

## Temperature Sources

- **CPU**: Displays Tdie temperature for AMD Ryzen processors, or CPU Package temperature for Intel processors
- **GPU**: Displays GPU Core temperature for the selected graphics card (NVIDIA, AMD, or Intel)

## Requirements

- Windows 10 or later
- .NET 10.0 Runtime
- Administrator privileges (required for hardware sensor access)
- [PawnIO](https://pawnio.eu) driver (required for CPU temperature; the installer can install it for you)

PawnIO is shared with other hardware monitoring programs, so uninstalling TrayTemp leaves it installed. You can remove it separately in Windows Settings.

## Usage

1. Run TrayTemp as Administrator
2. Two temperature icons will appear in your system tray
3. Hover over each icon to see whether it displays CPU or GPU temperature
4. Right-click either icon to access the context menu:
   - **Options** - Configure application settings
   - **Quit** - Exit the application

## Options

- **Start TrayTemp when Windows starts** - Enable/disable automatic startup, using a scheduled task. Only works for administrator accounts
- **Show maximum temperature over interval** - Display peak temperature instead of current temperature
- **Interval** - Choose the time window for max temperature tracking (1/2/5/10 minutes)
- **GPU** - Select which GPU to monitor (for systems with multiple GPUs)

## Building

```bash
dotnet build
```

To build the installer, with [Inno Setup 6](https://jrsoftware.org/isinfo.php):

```bash
dotnet publish -c Release
iscc installer.iss
```

## Dependencies

- [LibreHardwareMonitorLib](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) - Hardware monitoring library

## License

See [LICENSE](LICENSE) for details.
