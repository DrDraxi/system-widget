# SystemWidget

A Windows 11 taskbar widget with CPU, GPU and RAM usage, and the GPU's temperature.

![SystemWidget on the taskbar](docs/screenshot.png)

- **CPU**: total usage; hover for the model, a 2-minute graph and a bar per thread
- **GPU**: usage of the busiest engine (like Task Manager), and its temperature; hover for the busiest engines, video memory, temperature, fan and power
- **RAM**: usage; hover for used / total, available memory and the commit charge
- Four layouts: `tiles` (label, number, small graph), `compact` (one line), `bars` (number over a bar) and `graph` (number over a filled graph). Switch from the right-click menu
- Click to open Task Manager

| | |
|---|---|
| ![CPU card](docs/cpu-card.png) | ![GPU card](docs/gpu-card.png) |

Built on [taskbar-widget](https://github.com/DrDraxi/taskbar-widget): Direct2D, drag to reorder, drag up to move it to another monitor's taskbar, and a single ~2 MB NativeAOT exe.

## Install

Download `SystemWidget-<version>-win-x64.exe` from the releases and run it. It starts with Windows (untick it in the right-click menu).

## Where the numbers come from

No admin rights, drivers or vendor SDKs are needed:

- CPU: the kernel's idle / kernel / user times (`GetSystemTimes`, and per thread `NtQuerySystemInformation`)
- RAM: `GlobalMemoryStatusEx`
- GPU usage and video memory: the "GPU Engine" and "GPU Adapter Memory" performance counters, the same ones Task Manager shows
- GPU name, memory size, temperature, fan and power: the display driver (`D3DKMTQueryAdapterInfo`), so it works for NVIDIA, AMD and Intel cards

CPU temperature isn't shown: Windows has no source for it that works without admin rights and a kernel driver (the ACPI "thermal zone" is usually a fixed motherboard value, not the CPU).

## Settings

`%LOCALAPPDATA%\SystemWidget\config.json` (right-click → Edit settings…). Edits apply within a second.

| Key | Default | |
|---|---|---|
| `ShowCpu`, `ShowGpu`, `ShowRam` | `true` | Which tiles to show |
| `ShowTemperatures` | `true` | GPU temperature on the taskbar |
| `ShowGraphs` | `true` | Small graphs in the `tiles` layout |
| `Layout` | `tiles` | `tiles`, `compact`, `bars` or `graph` |
| `TemperatureUnit` | `C` | `C` or `F` |
| `RefreshSeconds` | `1` | 1–10 |
| `Gpu` | `null` | Part of a GPU's name, when there are several (default: the one with the most video memory) |
| `StartWithWindows` | `true` | |

## Building

```bash
git submodule update --init --recursive
dotnet build -p:Platform=x64
dotnet test src/SystemWidget.Tests/SystemWidget.Tests.csproj -p:Platform=x64
dotnet publish src/SystemWidget/SystemWidget.csproj -c Release -r win-x64 -p:Platform=x64 -o publish
```

Publishing needs the Visual Studio "Desktop development with C++" workload, with `vswhere.exe` on `PATH`.
