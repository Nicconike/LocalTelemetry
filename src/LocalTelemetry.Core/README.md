# LocalTelemetry.Core

Lightweight, offline-first Windows hardware telemetry library for .NET 11 (`net11.0-windows10.0.19041.0`, `x64`).

Powers the [LocalTelemetry](https://github.com/Nicconike/LocalTelemetry) taskbar monitor with zero UI dependencies.

## Capabilities

- **CPU Sensors**: Clocks, package wattage, base/max TDP limits, and temperatures via Intel MSR and AMD SMN registers (using the signed [PawnIO](https://github.com/namazso/PawnIO) kernel driver) with ACPI fallbacks.
- **GPU Telemetry & Processes**: Dedicated and integrated GPU usage, temperatures, clocks, power draw, base/max TGP limits, VRAM, and active GPU processes via NVIDIA (`NVML`), AMD (`ADL`), Intel (`IGCL`), Windows `WDDM`, and `PDH`.
- **Storage, Battery & OEM Fans**: Disk SMART health, temperatures, remaining life percentage, TBW/TBR, I/O throughput, laptop battery charge/discharge wattage, and Lenovo/ASUS WMI fan speeds.
- **Game Detection & ETW FPS**: Automatic game discovery, foreground 3D process detection, and ETW frame-time aggregation (`EtwFpsCaptureProvider`, `FrameTimeAggregator`).
- **Network Usage & SRUM History**: Real-time interface speeds, JSONL daily history persistence, and Windows SRUM (`SRUDB.dat`) backfill.
- **Hardware State Caching & Diagnostics**: Cached static hardware inventory (`hardware_state.json`), OEM brand colors, `TelemetryCompatibility`, `SanitizedReportExporter`, and `DemoTelemetryProvider`.

## Requirements

- **OS**: Windows 10 (v2004+ / build 19041) or Windows 11 (`x64`)
- **Runtime**: .NET 11 Desktop / Runtime (`net11.0-windows10.0.19041.0`)
- **Kernel Sensors**: Administrator privileges and the [PawnIO](https://github.com/namazso/PawnIO) driver for direct CPU MSR/SMU telemetry

## Quick Start

```csharp
using LocalTelemetry.Core.Config;
using LocalTelemetry.Core.Hardware;

AppSettings settings = AppSettings.Load();
using HardwareMonitor monitor = new(settings);

monitor.SnapshotReady += snapshot =>
{
    Console.WriteLine($"CPU: {snapshot.CpuUsagePct:F0}% ({snapshot.CpuTempPackageC:F0}°C)");
    Console.WriteLine($"GPU: {snapshot.GpuUsagePct:F0}% ({snapshot.GpuTempC:F0}°C)");
};

monitor.Start();
```

## Links

- [Documentation](https://nicconike.github.io/LocalTelemetry/)
- [GitHub Repository](https://github.com/Nicconike/LocalTelemetry)
- [License (GPL-3.0-or-later)](https://github.com/Nicconike/LocalTelemetry/blob/master/LICENSE)
