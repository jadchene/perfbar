# PerfBar

## What This Project Is

PerfBar is a portable Windows 11 taskbar monitor for Intel CPUs and NVIDIA GPUs. It shows CPU/GPU load, temperature, clock and power, memory/VRAM usage, disk throughput, and Ethernet/WLAN throughput.

## Why Use It

- Taskbar-only display with no permanent dashboard or tray icon.
- Defaults to the left side of the primary display, adapts to both Windows 11 taskbar alignments, and can target the notification area or another display.
- Portable data under `./data`.
- No .NET 8 runtime requirement.
- Silent sensor degradation: unavailable values are shown as `--`.
- Per-item labels, fonts, colors, spacing, thresholds, units, and precision.

## Quick Start

1. Install PawnIO from its [official releases page](https://github.com/namazso/PawnIO/releases/latest).
2. Extract the release ZIP to a writable local directory.
3. Run `PerfBar.exe` as administrator.
4. Right-click the taskbar monitor area and choose Settings.

## Reference

Runtime data is stored beside the executable:

- `data/settings.json`: settings
- `data/settings.json.bak`: previous valid settings
- `data/logs/PerfBar.log`: rotating log

The default double-click action opens Task Manager. Autostart is optional and uses a per-user scheduled task.

## Development

Run `./build.ps1`. The script restores fixed NuGet dependencies into `.packages` and builds a .NET Framework 4.8 x64 executable with the Windows Framework compiler. Visual Studio and the .NET 8 SDK are not required.

## License

PerfBar is licensed under MIT. LibreHardwareMonitor is distributed under MPL-2.0; its license is included in release packages.
