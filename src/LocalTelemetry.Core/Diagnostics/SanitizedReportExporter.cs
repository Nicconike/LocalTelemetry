using System.Globalization;
using System.Runtime.Versioning;
using System.Text;
using System.Text.RegularExpressions;
using LocalTelemetry.Core.Config;
using LocalTelemetry.Core.Hardware;

namespace LocalTelemetry.Core.Diagnostics;

/// <summary>Optional runtime and diagnostic context appended to exported GitHub issue reports.</summary>
public sealed record DiagnosticReportContext(
    string? TargetRuntime = null,
    string? DeploymentMode = null,
    int? CpuTdpWatts = null,
    int? CpuPl2Watts = null,
    string? PrimaryGpuTdp = null,
    bool TaskbarSpaceConstrained = false,
    int AvailableSlotWidth = 0,
    IReadOnlyList<string>? RecentLogErrors = null);

/// <summary>
/// Exports a sanitized Markdown diagnostic report suitable for GitHub issues,
/// redacting hostnames, usernames, hardware serial numbers, and network identifiers.
/// </summary>
[SupportedOSPlatform("windows")]
public static partial class SanitizedReportExporter
{
    [GeneratedRegex(@"[A-Za-z]:\\Users\\[^\\/\r\n]+", RegexOptions.IgnoreCase)]
    private static partial Regex UserProfilePathRegex();

    [GeneratedRegex(@"(?:[0-9A-Fa-f]{2}[:-]){5}[0-9A-Fa-f]{2}")]
    private static partial Regex MacAddressRegex();

    [GeneratedRegex(@"[A-Za-z]:\\[^\r\n""'<>|*?]+", RegexOptions.IgnoreCase)]
    private static partial Regex WindowsDrivePathRegex();

    [GeneratedRegex(@"\\\\[^\r\n""'<>|*?]+")]
    private static partial Regex UncPathRegex();

    /// <summary>Builds a sanitized Markdown report from system info, compatibility matrix, and optional settings.</summary>
    public static string ExportMarkdown(
        ISystemInfo sysInfo,
        CompatibilityReport compatibility,
        AppSettings? settings = null,
        string? appVersion = null,
        DiagnosticReportContext? context = null)
    {
        ArgumentNullException.ThrowIfNull(sysInfo);
        ArgumentNullException.ThrowIfNull(compatibility);

        StringBuilder sb = new();
        sb.AppendLine("## LocalTelemetry Diagnostic Report");
        sb.AppendLine();
        sb.AppendLine(CultureInfo.InvariantCulture, $"- **Generated (UTC)**: {compatibility.GeneratedUtc:yyyy-MM-dd HH:mm:ss}Z");
        sb.AppendLine(CultureInfo.InvariantCulture, $"- **App Version**: {SanitizeText(string.IsNullOrWhiteSpace(appVersion) ? "unknown" : appVersion)}");
        if (!string.IsNullOrWhiteSpace(context?.DeploymentMode))
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"- **Deployment**: {SanitizeText(context.DeploymentMode)}");
        }
        if (!string.IsNullOrWhiteSpace(context?.TargetRuntime))
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"- **Runtime**: {SanitizeText(context.TargetRuntime)}");
        }
        sb.AppendLine(CultureInfo.InvariantCulture, $"- **OS**: {SanitizeText(sysInfo.GetOsDisplayVersion())}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"- **System Type**: {SanitizeText(sysInfo.GetSystemTypeLabel())}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"- **Model**: {SanitizeText(sysInfo.GetSystemModel())}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"- **Elevated**: {(compatibility.IsElevated ? "Yes" : "No")}");
        sb.AppendLine();

        AppendHardwareSection(sb, sysInfo, context);
        AppendCompatibilitySection(sb, compatibility);

        if (settings is not null)
        {
            AppendSettingsSection(sb, settings, context);
        }

        if (context?.RecentLogErrors is { Count: > 0 } errors)
        {
            sb.AppendLine();
            sb.AppendLine("<details>");
            sb.AppendLine(CultureInfo.InvariantCulture, $"<summary>Recent Warnings & Errors ({errors.Count})</summary>");
            sb.AppendLine();
            sb.AppendLine("```text");
            foreach (string line in errors)
            {
                sb.AppendLine(SanitizeText(line));
            }
            sb.AppendLine("```");
            sb.AppendLine("</details>");
        }

        return sb.ToString().TrimEnd();
    }

    /// <summary>Redacts machine names, usernames, user profile paths, and MAC addresses from text.</summary>
    public static string SanitizeText(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return string.Empty;
        }

        string result = UserProfilePathRegex().Replace(input, @"C:\Users\<redacted>");
        result = MacAddressRegex().Replace(result, "<mac-redacted>");

        string userName = Environment.UserName;
        if (!string.IsNullOrWhiteSpace(userName) && userName.Length >= 2)
        {
            result = result.Replace(userName, "<user>", StringComparison.OrdinalIgnoreCase);
        }

        string machineName = Environment.MachineName;
        if (!string.IsNullOrWhiteSpace(machineName) && machineName.Length >= 2)
        {
            result = result.Replace(machineName, "<host>", StringComparison.OrdinalIgnoreCase);
        }

        return result;
    }

    /// <summary>
    /// Redacts all local drive paths, UNC paths, usernames, machine names, and MAC addresses
    /// before displaying error text or messages in the UI.
    /// </summary>
    public static string SanitizeForUi(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return string.Empty;
        }

        string result = SanitizeText(input);
        result = WindowsDrivePathRegex().Replace(result, "<path-redacted>");
        result = UncPathRegex().Replace(result, "<path-redacted>");
        return result;
    }

    private static void AppendHardwareSection(StringBuilder sb, ISystemInfo sysInfo, DiagnosticReportContext? context)
    {
        string cpuPower = string.Empty;
        if (context?.CpuTdpWatts is > 0)
        {
            cpuPower = context.CpuPl2Watts is > 0 && context.CpuPl2Watts > context.CpuTdpWatts
                ? $", {context.CpuTdpWatts} W TDP ({context.CpuPl2Watts} W Max)"
                : $", {context.CpuTdpWatts} W TDP";
        }

        sb.AppendLine("### Hardware Summary");
        sb.AppendLine(CultureInfo.InvariantCulture, $"- **CPU**: {SanitizeText(sysInfo.GetCpuName())} ({sysInfo.GetCpuCoreCount()}C/{sysInfo.GetCpuThreadCount()}T{cpuPower})");
        sb.AppendLine(CultureInfo.InvariantCulture, $"- **RAM**: {sysInfo.GetInstalledRamGb():F1} GB {SanitizeText(sysInfo.GetRamType())} ({SanitizeText(sysInfo.GetRamSpeed())})");
        sb.AppendLine(CultureInfo.InvariantCulture, $"- **BIOS**: {SanitizeText(sysInfo.GetBiosVersion())} ({(sysInfo.GetBiosIsUefi() ? "UEFI" : "Legacy")})");

        (string Name, string Vendor, bool IsDedicated, long? VramBytes, string? DriverVersion)[] gpus = sysInfo.GetGpus();
        if (gpus.Length > 0)
        {
            foreach ((string name, string vendor, bool isDedicated, long? vramBytes, string? driverVersion) in gpus)
            {
                string kind = isDedicated ? "dGPU" : "iGPU";
                string vram = vramBytes is > 0 ? $", {vramBytes.Value / (1024 * 1024)} MB" : string.Empty;
                string drv = !string.IsNullOrWhiteSpace(driverVersion) ? $", driver {driverVersion}" : string.Empty;
                string tgp = isDedicated && !string.IsNullOrWhiteSpace(context?.PrimaryGpuTdp) ? $", TGP {context.PrimaryGpuTdp}" : string.Empty;
                sb.AppendLine(CultureInfo.InvariantCulture, $"- **GPU ({kind})**: {SanitizeText(vendor)} {SanitizeText(name)}{vram}{SanitizeText(drv)}{SanitizeText(tgp)}");
            }
        }

        List<DiskInfo>? disks = sysInfo.GetAllDisks();
        if (disks is { Count: > 0 })
        {
            foreach (DiskInfo disk in disks)
            {
                string temp = disk.TemperatureC is > 0 ? $", {disk.TemperatureC}°C" : string.Empty;
                sb.AppendLine(CultureInfo.InvariantCulture, $"- **Disk {disk.DiskIndex}**: {SanitizeText(disk.Model)} ({SanitizeText(disk.DisplayType)}, {SanitizeText(disk.FormattedSize)}, {SanitizeText(disk.HealthStatus)}{temp})");
            }
        }

        if (sysInfo.HasBattery())
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"- **Battery**: {SanitizeText(sysInfo.GetBatteryDeviceName())} (health {sysInfo.GetBatteryHealthPct()}%, cycles {sysInfo.GetBatteryCycleCount()})");
        }

        sb.AppendLine();
    }

    private static void AppendCompatibilitySection(StringBuilder sb, CompatibilityReport compatibility)
    {
        sb.AppendLine("### Telemetry Compatibility");
        sb.AppendLine("| Capability | Category | State | Provider | Reason |");
        sb.AppendLine("| --- | --- | --- | --- | --- |");
        foreach (TelemetryCapabilityStatus item in compatibility.Capabilities)
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"| {SanitizeText(item.Name)} | {SanitizeText(item.Category)} | {item.State} | {SanitizeText(item.Provider)} | {SanitizeText(item.Reason)} |");
        }

        sb.AppendLine();
    }

    private static void AppendSettingsSection(StringBuilder sb, AppSettings settings, DiagnosticReportContext? context)
    {
        sb.AppendLine("### Active Settings");
        sb.AppendLine(CultureInfo.InvariantCulture, $"- **Interval**: {settings.Monitoring.PollIntervalMs} ms");
        sb.AppendLine(CultureInfo.InvariantCulture, $"- **GPU Source**: {settings.Monitoring.GpuUsageSource}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"- **CPU Usage / Freq**: {settings.Monitoring.CpuUsageMode} / {settings.Monitoring.CpuFreqMode}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"- **Overlay Visible / Placement**: {(settings.Overlay.Visible ? "Yes" : "No")} / {settings.Overlay.Placement}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"- **Overlay Display Mode**: {settings.Overlay.DisplayMode}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"- **Layout Preset**: {settings.Overlay.LayoutPreset}");
        if (context is not null)
        {
            string slotInfo = context.AvailableSlotWidth > 0 ? $" ({context.AvailableSlotWidth} px slot)" : string.Empty;
            sb.AppendLine(CultureInfo.InvariantCulture, $"- **Taskbar Space Constrained**: {(context.TaskbarSpaceConstrained ? "Yes" : "No")}{slotInfo}");
        }
        sb.AppendLine(CultureInfo.InvariantCulture, $"- **Gaming OSD**: {(settings.GamingOsd.Enabled ? $"Enabled ({settings.GamingOsd.Corner}, {settings.GamingOsd.Preset})" : "Disabled")}");
    }
}