using System.Runtime.Versioning;
using LocalTelemetry.Core.Hardware;

namespace LocalTelemetry.Core.Diagnostics;

/// <summary>Availability state for an individual hardware telemetry backend.</summary>
public enum TelemetryProbeState
{
    /// <summary>Primary driver or kernel interface is active and reporting.</summary>
    Active,

    /// <summary>Operating via a secondary or user-mode fallback provider.</summary>
    Fallback,

    /// <summary>Backend is unavailable on this hardware or under current permissions.</summary>
    Unavailable,
}

/// <summary>Describes the runtime status and diagnostic reason for a telemetry capability.</summary>
/// <param name="Name">Human-readable capability name.</param>
/// <param name="Category">Subsystem category (e.g., CPU, GPU, Storage, Network, Battery).</param>
/// <param name="State">Current probe state.</param>
/// <param name="Provider">Active or attempted provider name.</param>
/// <param name="Reason">Clear explanation of why the capability is in its current state.</param>
public sealed record TelemetryCapabilityStatus(
    string Name,
    string Category,
    TelemetryProbeState State,
    string Provider,
    string Reason);

/// <summary>Aggregated compatibility matrix describing all telemetry backends.</summary>
/// <param name="GeneratedUtc">UTC timestamp when the report was evaluated.</param>
/// <param name="IsElevated">Whether the process is running with administrator privileges.</param>
/// <param name="Capabilities">Evaluated telemetry capabilities.</param>
public sealed record CompatibilityReport(
    DateTime GeneratedUtc,
    bool IsElevated,
    IReadOnlyList<TelemetryCapabilityStatus> Capabilities);

/// <summary>Input snapshot of runtime driver probes used to build a <see cref="CompatibilityReport"/>.</summary>
/// <param name="IsElevated">Whether the process has administrator privileges.</param>
/// <param name="PawnIoInstalled">Whether the PawnIO driver is installed on the system.</param>
/// <param name="PawnIoConnected">Whether the PawnIO transport is currently connected.</param>
/// <param name="NvmlActive">Whether NVML is initialized and reporting.</param>
/// <param name="AdlActive">Whether AMD ADL is initialized and reporting.</param>
/// <param name="IgclActive">Whether Intel IGCL is initialized and reporting.</param>
/// <param name="WddmActive">Whether WDDM D3DKMT statistics are active.</param>
/// <param name="IntelPowerGadgetActive">Whether Intel Power Gadget fallback is active.</param>
/// <param name="SrumAvailable">Whether the Windows SRUM database is accessible.</param>
public sealed record TelemetryProbeSnapshot(
    bool IsElevated,
    bool PawnIoInstalled,
    bool PawnIoConnected,
    bool NvmlActive,
    bool AdlActive,
    bool IgclActive,
    bool WddmActive,
    bool IntelPowerGadgetActive,
    bool SrumAvailable);

/// <summary>Evaluates hardware and driver availability into a structured compatibility matrix.</summary>
[SupportedOSPlatform("windows")]
public static class TelemetryCompatibilityEvaluator
{
    /// <summary>Builds a <see cref="CompatibilityReport"/> containing only hardware present on the system.</summary>
    public static CompatibilityReport Evaluate(ISystemInfo sysInfo, TelemetryProbeSnapshot probes)
    {
        ArgumentNullException.ThrowIfNull(sysInfo);
        ArgumentNullException.ThrowIfNull(probes);

        (string Name, string Vendor, bool IsDedicated, long? VramBytes, string? DriverVersion)[] gpus = sysInfo.GetGpus();
        bool hasDedicatedGpu = gpus.Any(g => g.IsDedicated);
        bool ShouldIncludeGpu((string Name, string Vendor, bool IsDedicated, long? VramBytes, string? DriverVersion)? gpu) =>
            gpu is { } g && !string.IsNullOrEmpty(g.Name) && (g.IsDedicated || !hasDedicatedGpu);

        (string Name, string Vendor, bool IsDedicated, long? VramBytes, string? DriverVersion)? nvidiaGpu =
            gpus.FirstOrDefault(g => g.Vendor.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase));
        (string Name, string Vendor, bool IsDedicated, long? VramBytes, string? DriverVersion)? amdGpu =
            gpus.FirstOrDefault(g => g.Vendor.Contains("AMD", StringComparison.OrdinalIgnoreCase) || g.Vendor.Contains("ATI", StringComparison.OrdinalIgnoreCase));
        (string Name, string Vendor, bool IsDedicated, long? VramBytes, string? DriverVersion)? intelGpu =
            gpus.FirstOrDefault(g => g.Vendor.Contains("Intel", StringComparison.OrdinalIgnoreCase));

        List<TelemetryCapabilityStatus> items = [EvaluateCpuMsr(sysInfo, probes)];

        if (ShouldIncludeGpu(nvidiaGpu))
        {
            items.Add(EvaluateVendorGpu("NVIDIA GPU Telemetry", "NVML", nvidiaGpu!.Value.Name, probes.NvmlActive, "NVML library failed to load"));
        }

        if (ShouldIncludeGpu(amdGpu))
        {
            items.Add(EvaluateVendorGpu("AMD GPU Telemetry", "ADL", amdGpu!.Value.Name, probes.AdlActive, "ADL library failed to load"));
        }

        if (ShouldIncludeGpu(intelGpu))
        {
            if (probes.IgclActive || !probes.WddmActive)
            {
                items.Add(EvaluateVendorGpu("Intel GPU Telemetry", "IGCL", intelGpu!.Value.Name, probes.IgclActive, "IGCL library failed to load"));
            }
            else
            {
                items.Add(new TelemetryCapabilityStatus(
                    "Intel GPU Telemetry",
                    "GPU",
                    TelemetryProbeState.Fallback,
                    "WDDM D3DKMT",
                    $"{intelGpu!.Value.Name}: IGCL sensors not exposed; using WDDM fallback"));
            }
        }

        if (gpus.Length > 0)
        {
            items.Add(new TelemetryCapabilityStatus(
                "WDDM GPU Engine Usage",
                "GPU",
                probes.WddmActive ? TelemetryProbeState.Active : TelemetryProbeState.Unavailable,
                "WDDM D3DKMT",
                probes.WddmActive ? "Direct3D kernel thunk active" : "WDDM D3DKMT adapter query unavailable"));
        }

        List<DiskInfo> disks = sysInfo.GetAllDisks();
        if (disks.Count > 0)
        {
            items.Add(new TelemetryCapabilityStatus(
                "Storage SMART Temperature",
                "Storage",
                probes.IsElevated ? TelemetryProbeState.Active : TelemetryProbeState.Unavailable,
                "SMART / NVMe",
                probes.IsElevated
                    ? $"Monitoring {disks.Count} physical disk(s)"
                    : "Requires administrator privileges for SMART IOCTL"));
        }

        string srumReason = "Requires administrator privileges to read SRUDB.dat";
        if (probes.SrumAvailable)
        {
            srumReason = "SRUDB.dat accessible for historical traffic import";
        }
        else if (probes.IsElevated)
        {
            srumReason = "SRUDB.dat not found or locked";
        }

        items.Add(new TelemetryCapabilityStatus(
            "Windows Network History",
            "Network",
            probes.SrumAvailable ? TelemetryProbeState.Active : TelemetryProbeState.Unavailable,
            "SRUM (esent)",
            srumReason));

        if (sysInfo.HasBattery())
        {
            string batName = sysInfo.GetBatteryDeviceName();
            string batReason = string.IsNullOrWhiteSpace(batName)
                ? "Battery detected and reporting"
                : $"{batName} detected and reporting";
            items.Add(new TelemetryCapabilityStatus(
                "Battery Telemetry",
                "Battery",
                TelemetryProbeState.Active,
                "WMI / PowerStatus",
                batReason));
        }

        return new CompatibilityReport(DateTime.UtcNow, probes.IsElevated, items);
    }

    private static TelemetryCapabilityStatus EvaluateCpuMsr(ISystemInfo sysInfo, TelemetryProbeSnapshot probes)
    {
        string cpuName = sysInfo.GetCpuName();
        string cpuLabel = string.IsNullOrWhiteSpace(cpuName) ? "CPU" : cpuName;

        if (probes.PawnIoConnected)
        {
            return new TelemetryCapabilityStatus(
                "CPU Temperature & MSR Power",
                "CPU",
                TelemetryProbeState.Active,
                "PawnIO MSR/SMU",
                $"PawnIO kernel driver connected for {cpuLabel}");
        }

        if (probes.IntelPowerGadgetActive)
        {
            return new TelemetryCapabilityStatus(
                "CPU Temperature & MSR Power",
                "CPU",
                TelemetryProbeState.Fallback,
                "Intel Power Gadget",
                probes.PawnIoInstalled ? "PawnIO disconnected; using Intel Power Gadget" : "PawnIO not installed; using Intel Power Gadget");
        }

        string reason = "PawnIO driver not installed";
        if (!probes.IsElevated)
        {
            reason = "Requires administrator privileges for MSR/SMU access";
        }
        else if (probes.PawnIoInstalled)
        {
            reason = "PawnIO installed but failed to connect";
        }

        return new TelemetryCapabilityStatus(
            "CPU Temperature & MSR Power",
            "CPU",
            TelemetryProbeState.Unavailable,
            "PawnIO MSR/SMU",
            reason);
    }

    private static TelemetryCapabilityStatus EvaluateVendorGpu(
        string name,
        string provider,
        string gpuName,
        bool driverActive,
        string failedDriverReason)
    {
        return driverActive
            ? new TelemetryCapabilityStatus(name, "GPU", TelemetryProbeState.Active, provider, $"{gpuName} ({provider} active)")
            : new TelemetryCapabilityStatus(name, "GPU", TelemetryProbeState.Unavailable, provider, $"{gpuName}: {failedDriverReason}");
    }
}