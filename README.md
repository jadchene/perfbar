# PerfBar

[简体中文](README.zh-CN.md) | English

## What This Project Is

PerfBar is a portable Windows 11 taskbar monitor for Intel CPUs and NVIDIA GPUs. It shows CPU/GPU utilization, temperature, frequency and power, memory/VRAM usage, disk throughput, and Ethernet/WLAN throughput directly on the taskbar.

## Why Use It

- Everything on the taskbar in two compact rows, no dashboard and no tray icon.
- Per-item labels, colors, warning/danger thresholds, units and precision.
- Taskbar font, size, bold, background color and spacing configured in one place.
- Selectable display, left/right position, offset and refresh interval.
- Optional autostart via a per-user scheduled task; double-click opens Task Manager.
- Portable: data and logs stay in `./data`; no .NET 8 installation needed.
- Unavailable sensors degrade silently to `--` (e.g. right after a GPU driver reinstall).

## Quick Start

1. Install PawnIO from its [official releases](https://github.com/namazso/PawnIO/releases/latest) — it provides the low-level access some sensors need and is not bundled.
2. Extract the release ZIP to any writable local folder.
3. Run `PerfBar.exe` as administrator (hardware monitoring requires elevated privileges).
4. Right-click the monitor area and choose **Settings**.

Requires Windows 11 (Windows 10 is not supported), an Intel CPU and an NVIDIA GPU. .NET Framework 4.8 is built into Windows.

## Reference

### Monitored metrics

| Row | Items |
| --- | --- |
| Top row | CPU usage, temperature, frequency, power; memory usage; disk write; network upload |
| Bottom row | GPU usage, temperature, frequency, power; VRAM usage; disk read; network download |

Network monitoring only considers the physical Ethernet or WLAN adapter.

### Interactions

- Right-click: **Settings**, **Restart**, **Exit**, and the version number.
- Double-click: opens Task Manager by default (changeable in Settings).
- No taskbar or tray icon.

### Settings

- **General**: UI font, refresh interval (ms), display, network adapter, double-click action, autostart, PawnIO status and download link.
- **Items**: display name, label/normal/warning/danger colors, warning and danger values (empty disables), unit, decimals, spacing before/after, live preview.
- **Appearance**: taskbar font, size, bold, background color, padding, row/column gap, alignment (left/right) and offset.

### Data files

- `data/settings.json` — current configuration
- `data/settings.json.bak` — previous valid configuration
- `data/logs/PerfBar.log` — rotating log

## Development

Run `./build.ps1` to build and `./publish.ps1` to produce the release ZIP under `artifacts/`.

## License

MIT. LibreHardwareMonitor is distributed under MPL-2.0; its license is included in release packages.
