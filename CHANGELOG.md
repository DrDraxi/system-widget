# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/),
and this project adheres to [Semantic Versioning](https://semver.org/).

## [v1.0.1] - 2026-12-02

### Fixed
- The widget finds its monitor again after Windows renames the display (after sleep, or when the monitor is turned off and on), instead of staying on the main taskbar. The monitor is now remembered by its hardware id
- Reordering on the main taskbar while the widget's monitor is off no longer forgets that monitor

## [v1.0.0] - 2026-12-01

### Added
- Taskbar widget with CPU, GPU and RAM usage, and the GPU's temperature
- Four layouts: `tiles`, `compact`, `bars` and `graph`, switchable from the right-click menu
- Hover cards: CPU model, 2-minute graph and per-thread load; GPU engines, video memory, temperature, fan and power; RAM used / available and commit charge
- Settings: `ShowCpu`, `ShowGpu`, `ShowRam`, `ShowTemperatures`, `ShowGraphs`, `Layout`, `TemperatureUnit`, `RefreshSeconds`, `Gpu`, `StartWithWindows`
