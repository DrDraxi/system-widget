# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project Overview

SystemWidget is a Windows taskbar widget with CPU, GPU and RAM usage (and GPU temperature), in one of four layouts, with hover cards for details. Rendered with Direct2D via the TaskbarWidget submodule and published as a NativeAOT exe.

## Build Commands

```bash
dotnet build -p:Platform=x64
dotnet run --project src/SystemWidget/SystemWidget.csproj -p:Platform=x64
dotnet test src/SystemWidget.Tests/SystemWidget.Tests.csproj -p:Platform=x64

# Publish the release exe: NativeAOT, single ~2 MB native file
# (needs the VS "Desktop development with C++" workload; vswhere.exe must be on PATH)
dotnet publish src/SystemWidget/SystemWidget.csproj -c Release -r win-x64 -p:Platform=x64 -o publish

# Build against a local taskbar-widget checkout instead of the submodule
dotnet build src/SystemWidget/SystemWidget.csproj -p:Platform=x64 -p:TaskbarWidgetDir=../taskbar-widget
```

## Architecture

```
src/SystemWidget/
├── Program.cs        # Entry point: SystemApp.Start() + Widget.Run()
├── SystemApp.cs      # Tiles (four layouts), hover cards, menu, sampling schedule
├── Sensors.cs        # CpuSampler, MemorySampler, GpuSampler, History, SensorMath (pure, unit-tested)
├── Win.cs            # P/Invoke: GetSystemTimes, NtQuerySystemInformation, GlobalMemoryStatusEx, PDH, D3DKMT
└── SystemConfig.cs   # config.json
```

- Sampling runs on the thread pool every `RefreshSeconds` and posts the result to the UI thread; histories keep 120 samples.
- GPU: the adapter with the most dedicated memory (or the one matching `Gpu`). Usage = busiest engine type, summing the `GPU Engine(*)\Utilization Percentage` instances for the adapter's LUID (`luid_0x…_0x…`), like Task Manager. Counters are added with `PdhAddEnglishCounterW` because counter names are localized.
- `D3DKMT_ADAPTER_PERFDATA` (query type 62) is 64 bytes on current drivers (no `PowerStateOverride`); temperature is in tenths of °C, power in tenths of a percent.
- No CPU temperature: there's no admin-free source. The ACPI thermal zone counter is a fixed motherboard value on most desktops.
- Config: `%LOCALAPPDATA%\SystemWidget\config.json` (re-read every tick). Logs: `%LOCALAPPDATA%\TaskbarWidget\logs\System.log`.

## Gotchas

- **Platform required**: Use `-p:Platform=x64` for all build commands.
- **Submodule**: Must initialize submodule before building.
- **NativeAOT**: P/Invoke structs must stay blittable; no reflection-based JSON.

## Releases

Version is derived from git tags. The GitHub Actions workflow automatically creates releases when a tag is pushed.

### How to Release

1. **Update CHANGELOG.md** with the new version section:
   ```markdown
   ## [v1.1.0] - YYYY-MM-DD

   ### Added
   - New feature description

   ### Changed
   - Changed behavior description

   ### Fixed
   - Bug fix description
   ```

2. **Commit the changelog**:
   ```bash
   git add CHANGELOG.md
   git commit -m "docs: update changelog for v1.1.0"
   git push
   ```

3. **Create and push the tag**:
   ```bash
   git tag v1.1.0
   git push origin v1.1.0
   ```

4. The workflow will automatically:
   - Build the exe and zip artifacts
   - Extract release notes from CHANGELOG.md for this version
   - Create a GitHub release with the artifacts and notes

### Changelog Format

Follow [Keep a Changelog](https://keepachangelog.com/) format:
- `### Added` - New features
- `### Changed` - Changes in existing functionality
- `### Deprecated` - Soon-to-be removed features
- `### Removed` - Removed features
- `### Fixed` - Bug fixes
- `### Security` - Security fixes

### Version Numbering

Follow [Semantic Versioning](https://semver.org/):
- **Major** (v2.0.0): Breaking changes
- **Minor** (v1.1.0): New features, backwards compatible
- **Patch** (v1.0.1): Bug fixes, backwards compatible

## CI/CD

### Workflows

- **CI** (`.github/workflows/ci.yml`): Runs on all pushes and PRs
  - Builds debug and release
  - Uploads portable exe artifact

- **Release** (`.github/workflows/release.yml`): Runs on version tags
  - Builds the NativeAOT exe and zip
  - Extracts changelog notes
  - Creates GitHub release with artifacts

## Commit Guidelines

Do not add `Co-Authored-By: Claude` or similar co-author lines to commits.
