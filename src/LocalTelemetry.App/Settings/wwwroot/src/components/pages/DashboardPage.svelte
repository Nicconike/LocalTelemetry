<script lang="ts">
    import { onMount, untrack } from "svelte";
    import {
        telemetrySnapshot,
        systemInfo,
        settings,
        trafficToday,
    } from "../../lib/store.ts";
    import { requestTelemetrySnapshot } from "../../lib/bridge.ts";
    import { formatTrafficBytes } from "../../lib/utils.ts";
    import Sparkline from "../ui/Sparkline.svelte";
    import MetricMeter from "../ui/MetricMeter.svelte";
    import type { DiskInfo, DiskSnapshotDto } from "../../lib/types.ts";

    type TileId = "cpu" | "gpu" | "ram" | "storage" | "network" | "battery";

    const maxHistory = 40;
    let selectedTile = $state<TileId>("cpu");

    let cpuHistory = $state<number[]>([]);
    let gpuHistory = $state<number[]>([]);
    let ramHistory = $state<number[]>([]);
    let diskHistory = $state<number[]>([]);
    let netHistory = $state<number[]>([]);
    let batteryHistory = $state<number[]>([]);

    let snap = $derived($telemetrySnapshot);
    let info = $derived($systemInfo);
    let today = $derived($trafficToday);
    let useFahrenheit = $derived($settings?.monitoring?.useFahrenheit ?? false);
    let groupColors = $derived($settings?.overlay?.groupColors ?? {});
    let cpuColor = $derived(groupColors.cpu || "#38bdf8");
    let gpuColor = $derived(groupColors.gpu || "#a855f7");
    let ramColor = $derived(groupColors.ram || "#22c55e");
    let diskColor = $derived(groupColors.disk || "#f59e0b");
    let netColor = $derived(groupColors.network || "#06b6d4");
    let batColor = $derived(groupColors.battery || "#10b981");

    let primaryGpu = $derived.by(() => {
        const gpus = info?.gpus ?? [];
        return gpus.find((g) => g.dedicated) ?? gpus[0] ?? null;
    });

    let mergedDisks = $derived.by(() => {
        const sysDisks: DiskInfo[] = info?.disks ?? [];
        const liveDisks: DiskSnapshotDto[] = snap?.disks ?? [];
        if (sysDisks.length > 0) {
            return sysDisks.map((sd, i) => {
                const live =
                    liveDisks.find((ld) => ld.id === `disk${sd.diskIndex}`) ??
                    liveDisks[i] ??
                    null;
                return {
                    name: sd.model || live?.label || `Disk ${i + 1}`,
                    boot: sd.boot,
                    size:
                        sd.formattedSize ||
                        (sd.sizeGb ? `${sd.sizeGb} GB` : ""),
                    type:
                        sd.displayType || sd.busType || live?.busType || "Disk",
                    readMBps: live?.readMBps ?? 0,
                    writeMBps: live?.writeMBps ?? 0,
                    tempC: live?.temperatureC ?? sd.temperatureC ?? null,
                    health: sd.health ?? null,
                    lifePct: sd.remainingLifePercent ?? null,
                    tbw: sd.totalWrittenTb ?? null,
                    tbr: sd.totalReadTb ?? null,
                };
            });
        }
        return liveDisks.map((ld) => ({
            name: ld.label,
            boot: false,
            size: "",
            type: ld.busType || "Disk",
            readMBps: ld.readMBps,
            writeMBps: ld.writeMBps,
            tempC: ld.temperatureC ?? null,
            health: null,
            lifePct: null,
            tbw: null,
            tbr: null,
        }));
    });

    function formatTemp(c: number): string {
        if (c <= 0) return "--";
        return useFahrenheit
            ? `${((c * 9) / 5 + 32).toFixed(0)}°F`
            : `${c.toFixed(0)}°C`;
    }

    function formatSpeed(bps: number): string {
        if (bps >= 1024 * 1024) {
            return `${(bps / (1024 * 1024)).toFixed(1)} MB/s`;
        }
        if (bps >= 1024) {
            return `${(bps / 1024).toFixed(0)} KB/s`;
        }
        return `${bps.toFixed(0)} B/s`;
    }

    function pushPoint(arr: number[], value: number): number[] {
        const next = [...arr, value];
        return next.length > maxHistory
            ? next.slice(next.length - maxHistory)
            : next;
    }

    $effect(() => {
        const current = snap;
        if (!current) return;
        untrack(() => {
            cpuHistory = pushPoint(cpuHistory, current.cpuUsagePct ?? 0);
            gpuHistory = pushPoint(gpuHistory, current.gpuUsagePct ?? 0);
            ramHistory = pushPoint(ramHistory, current.ramUsagePct ?? 0);
            diskHistory = pushPoint(
                diskHistory,
                (current.diskReadMbps ?? 0) + (current.diskWriteMbps ?? 0),
            );
            netHistory = pushPoint(
                netHistory,
                ((current.netDownBps ?? 0) + (current.netUpBps ?? 0)) / 1024,
            );
            batteryHistory = pushPoint(batteryHistory, current.batteryPct ?? 0);
        });
    });

    onMount(() => {
        requestTelemetrySnapshot();
        const timer = setInterval(() => {
            requestTelemetrySnapshot();
        }, 1000);
        return () => clearInterval(timer);
    });

    let showBattery = $derived(
        Boolean(
            $settings?.monitoring?.hasBattery || (snap?.batteryPct ?? 0) > 0,
        ),
    );
</script>

<div class="page">
    <div class="dash-header">
        <h2>Dashboard</h2>
        {#if snap?.timestamp}
            <span class="dash-live-pill">Live</span>
        {:else}
            <span class="dash-live-pill idle">
                Waiting for telemetry&hellip;
            </span>
        {/if}
    </div>

    <div class="tile-grid">
        <button
            type="button"
            class="tile-card"
            class:selected={selectedTile === "cpu"}
            onclick={() => (selectedTile = "cpu")}
        >
            <div class="tile-top">
                <span class="tile-title">CPU</span>
                <span class="tile-primary">
                    {snap ? `${snap.cpuUsagePct.toFixed(0)}%` : "--"}
                </span>
            </div>
            <div class="tile-sub" title={info?.cpu || ""}>
                {info?.cpu || "Processor"}
            </div>
            <MetricMeter value={snap?.cpuUsagePct ?? 0} color={cpuColor} />
            <Sparkline values={cpuHistory} color={cpuColor} height={26} />
            <div class="tile-meta">
                <span>{snap ? formatTemp(snap.cpuTempPackageC) : "--"}</span>
                <span>
                    {snap && snap.cpuFreqGhz > 0
                        ? `${snap.cpuFreqGhz.toFixed(2)} GHz`
                        : "--"}
                </span>
                <span>
                    {snap && snap.cpuPackagePowerW > 0
                        ? `${snap.cpuPackagePowerW.toFixed(0)} W`
                        : "--"}
                </span>
            </div>
        </button>

        <button
            type="button"
            class="tile-card"
            class:selected={selectedTile === "gpu"}
            onclick={() => (selectedTile = "gpu")}
        >
            <div class="tile-top">
                <span class="tile-title">GPU</span>
                <span class="tile-primary">
                    {snap ? `${snap.gpuUsagePct.toFixed(0)}%` : "--"}
                </span>
            </div>
            <div class="tile-sub" title={primaryGpu?.name || ""}>
                {primaryGpu?.name || "Graphics"}
            </div>
            <MetricMeter value={snap?.gpuUsagePct ?? 0} color={gpuColor} />
            <Sparkline values={gpuHistory} color={gpuColor} height={26} />
            <div class="tile-meta">
                <span>{snap ? formatTemp(snap.gpuTempC) : "--"}</span>
                <span>
                    {snap && snap.gpuVramUsedMb > 0
                        ? `${snap.gpuVramUsedMb.toFixed(0)} MB`
                        : "--"}
                </span>
                <span>
                    {snap && snap.gpuPowerW > 0
                        ? `${snap.gpuPowerW.toFixed(0)} W`
                        : "--"}
                </span>
            </div>
        </button>

        <button
            type="button"
            class="tile-card"
            class:selected={selectedTile === "ram"}
            onclick={() => (selectedTile = "ram")}
        >
            <div class="tile-top">
                <span class="tile-title">Memory</span>
                <span class="tile-primary">
                    {snap ? `${snap.ramUsagePct.toFixed(0)}%` : "--"}
                </span>
            </div>
            <div class="tile-sub">
                {info?.ramGb
                    ? `${info.ramGb} GB ${info.ramType || ""}`
                    : "System RAM"}
            </div>
            <MetricMeter value={snap?.ramUsagePct ?? 0} color={ramColor} />
            <Sparkline values={ramHistory} color={ramColor} height={26} />
            <div class="tile-meta">
                <span>
                    {snap ? `${snap.ramUsedGb.toFixed(1)} GB used` : "--"}
                </span>
                <span>{info?.ramSpeed || ""}</span>
            </div>
        </button>

        <button
            type="button"
            class="tile-card"
            class:selected={selectedTile === "storage"}
            onclick={() => (selectedTile = "storage")}
        >
            <div class="tile-top">
                <span class="tile-title">Storage</span>
                <span class="tile-primary">
                    {snap
                        ? `${(snap.diskReadMbps + snap.diskWriteMbps).toFixed(1)} MB/s`
                        : "--"}
                </span>
            </div>
            <div class="tile-sub">
                {mergedDisks.length > 0
                    ? `${mergedDisks.length} drive(s) · ${snap?.primaryDiskType || mergedDisks[0].type}`
                    : "Physical Disks"}
            </div>
            <Sparkline
                values={diskHistory}
                autoScale={true}
                color={diskColor}
                height={34}
            />
            <div class="tile-meta">
                <span>
                    R {snap ? snap.diskReadMbps.toFixed(1) : "0.0"} MB/s
                </span>
                <span>
                    W {snap ? snap.diskWriteMbps.toFixed(1) : "0.0"} MB/s
                </span>
            </div>
        </button>

        <button
            type="button"
            class="tile-card"
            class:selected={selectedTile === "network"}
            onclick={() => (selectedTile = "network")}
        >
            <div class="tile-top">
                <span class="tile-title">Network</span>
                <span class="tile-primary">
                    {snap ? formatSpeed(snap.netDownBps) : "--"}
                </span>
            </div>
            <div class="tile-sub" title={snap?.netInterfaceName || ""}>
                {snap?.netInterfaceName || info?.nics?.[0] || "Active Adapter"}
            </div>
            <Sparkline
                values={netHistory}
                autoScale={true}
                color={netColor}
                height={34}
            />
            <div class="tile-meta">
                <span>↓ {snap ? formatSpeed(snap.netDownBps) : "--"}</span>
                <span>↑ {snap ? formatSpeed(snap.netUpBps) : "--"}</span>
            </div>
        </button>

        {#if showBattery}
            <button
                type="button"
                class="tile-card"
                class:selected={selectedTile === "battery"}
                onclick={() => (selectedTile = "battery")}
            >
                <div class="tile-top">
                    <span class="tile-title">Battery</span>
                    <span class="tile-primary">
                        {snap ? `${snap.batteryPct.toFixed(0)}%` : "--"}
                    </span>
                </div>
                <div class="tile-sub">
                    {info?.batteryHealthPct
                        ? `${info.batteryHealthPct}% health · ${info.batteryCycleCount ?? 0} cycles`
                        : "Power Status"}
                </div>
                <MetricMeter
                    value={snap?.batteryPct ?? 0}
                    warnAt={101}
                    critAt={101}
                    color={batColor}
                />
                <Sparkline
                    values={batteryHistory}
                    color={batColor}
                    height={26}
                />
                <div class="tile-meta">
                    <span>
                        {snap?.batteryIsCharging
                            ? "Charging"
                            : snap?.isOnACPower
                              ? "AC Power"
                              : "On Battery"}
                    </span>
                    <span>
                        {snap && snap.batteryChargeRateW !== 0
                            ? `${snap.batteryChargeRateW.toFixed(1)} W`
                            : "--"}
                    </span>
                </div>
            </button>
        {/if}
    </div>

    <div class="detail-card">
        {#if selectedTile === "cpu"}
            <div class="detail-title">
                CPU - {info?.cpu || "Processor"}
            </div>
            <div class="detail-grid">
                <div class="detail-row">
                    <span>Utilization</span>
                    <strong>
                        {snap ? `${snap.cpuUsagePct.toFixed(1)}%` : "--"}
                    </strong>
                </div>
                <div class="detail-row">
                    <span>Package Temp</span>
                    <strong>
                        {snap ? formatTemp(snap.cpuTempPackageC) : "--"}
                    </strong>
                </div>
                <div class="detail-row">
                    <span>Effective Clock</span>
                    <strong>
                        {snap && snap.cpuFreqGhz > 0
                            ? `${snap.cpuFreqGhz.toFixed(2)} GHz`
                            : "--"}
                        {#if info?.cpuMaxSpeedMhz}
                            <span class="detail-muted">
                                / {(info.cpuMaxSpeedMhz / 1000).toFixed(2)} GHz
                            </span>
                        {/if}
                    </strong>
                </div>
                <div class="detail-row">
                    <span>Package Power / TDP</span>
                    <strong>
                        {snap && snap.cpuPackagePowerW > 0
                            ? `${snap.cpuPackagePowerW.toFixed(1)} W`
                            : "--"}
                        {#if info?.cpuTdpWatts}
                            <span class="detail-muted">
                                / {info.cpuTdpWatts} W TDP{info.cpuPl2Watts &&
                                info.cpuPl2Watts > info.cpuTdpWatts
                                    ? ` (${info.cpuPl2Watts} W Max)`
                                    : ""}
                            </span>
                        {/if}
                    </strong>
                </div>
                {#if info?.cpuCores}
                    <div class="detail-row">
                        <span>Topology</span>
                        <strong>{info.cpuCores}C / {info.cpuThreads}T</strong>
                    </div>
                {/if}
                {#if info?.cpuSocket}
                    <div class="detail-row">
                        <span>Socket</span>
                        <strong>{info.cpuSocket}</strong>
                    </div>
                {/if}
            </div>
        {:else if selectedTile === "gpu"}
            <div class="detail-title">
                GPU - {primaryGpu?.name || "Graphics"}
            </div>
            <div class="detail-grid">
                <div class="detail-row">
                    <span>Utilization</span>
                    <strong>
                        {snap ? `${snap.gpuUsagePct.toFixed(1)}%` : "--"}
                    </strong>
                </div>
                <div class="detail-row">
                    <span>Temperature</span>
                    <strong>{snap ? formatTemp(snap.gpuTempC) : "--"}</strong>
                </div>
                <div class="detail-row">
                    <span>VRAM Used</span>
                    <strong>
                        {snap && snap.gpuVramUsedMb > 0
                            ? `${snap.gpuVramUsedMb.toFixed(0)} MB`
                            : "--"}
                        {#if primaryGpu?.vramGb}
                            <span class="detail-muted">
                                / {primaryGpu.vramGb} GB
                            </span>
                        {/if}
                    </strong>
                </div>
                <div class="detail-row">
                    <span>Core Clock / Power</span>
                    <strong>
                        {snap && snap.gpuFreqMHz > 0
                            ? `${snap.gpuFreqMHz.toFixed(0)} MHz`
                            : "--"}
                        {" · "}
                        {snap && snap.gpuPowerW > 0
                            ? `${snap.gpuPowerW.toFixed(1)} W`
                            : "--"}
                        {#if primaryGpu?.tdpW}
                            <span class="detail-muted">
                                / {primaryGpu.tdpW}
                            </span>
                        {/if}
                    </strong>
                </div>
            </div>
            {#if info?.gpus && info.gpus.length > 1}
                <div class="proc-section">
                    <div class="proc-header">
                        Detected Graphics Adapters ({info.gpus.length})
                    </div>
                    <div class="disk-detail-list">
                        {#each info.gpus as gpu}
                            <div class="disk-detail-item">
                                <div class="disk-detail-top">
                                    <span class="proc-name">{gpu.name}</span>
                                    <div class="disk-badges">
                                        <span
                                            class="mini-badge"
                                            class:boot={gpu.dedicated}
                                        >
                                            {gpu.dedicated
                                                ? "Dedicated"
                                                : "Integrated"}
                                        </span>
                                    </div>
                                </div>
                                {#if gpu.vramGb || gpu.driver}
                                    <div class="disk-detail-sub">
                                        {#if gpu.vramGb}
                                            <span>{gpu.vramGb} GB VRAM</span>
                                        {/if}
                                        {#if gpu.driver}
                                            <span>Driver {gpu.driver}</span>
                                        {/if}
                                    </div>
                                {/if}
                            </div>
                        {/each}
                    </div>
                </div>
            {/if}
            {#if snap?.gpuProcesses && snap.gpuProcesses.length > 0}
                <div class="proc-section">
                    <div class="proc-header">
                        Active dGPU Processes ({snap.gpuProcesses.length})
                    </div>
                    <div class="proc-list">
                        {#each snap.gpuProcesses as proc}
                            <div class="proc-row">
                                <span class="proc-name">{proc.name}</span>
                                <span class="proc-pid">PID {proc.pid}</span>
                                {#if proc.usedVramMb && proc.usedVramMb > 0}
                                    <span class="proc-vram">
                                        {proc.usedVramMb} MB
                                    </span>
                                {/if}
                            </div>
                        {/each}
                    </div>
                </div>
            {:else}
                <div class="proc-empty">
                    No active discrete GPU processes detected.
                </div>
            {/if}
        {:else if selectedTile === "ram"}
            <div class="detail-title">Memory</div>
            <div class="detail-grid">
                <div class="detail-row">
                    <span>In Use</span>
                    <strong>
                        {snap
                            ? `${snap.ramUsedGb.toFixed(2)} GB (${snap.ramUsagePct.toFixed(1)}%)`
                            : "--"}
                    </strong>
                </div>
                <div class="detail-row">
                    <span>Installed</span>
                    <strong>
                        {info?.ramGb
                            ? `${info.ramGb} GB ${info.ramType ?? ""}`
                            : "--"}
                    </strong>
                </div>
                {#if info?.ramSpeed}
                    <div class="detail-row">
                        <span>Speed / Slots</span>
                        <strong>
                            {info.ramSpeed}{info.ramSlots
                                ? ` · ${info.ramSlots} DIMM(s)`
                                : ""}
                        </strong>
                    </div>
                {/if}
                {#if info?.ramMfr}
                    <div class="detail-row">
                        <span>Manufacturer</span>
                        <strong>{info.ramMfr}</strong>
                    </div>
                {/if}
            </div>
        {:else if selectedTile === "storage"}
            <div class="detail-title">
                Storage Drives ({mergedDisks.length})
            </div>
            {#if mergedDisks.length > 0}
                <div class="disk-detail-list">
                    {#each mergedDisks as disk}
                        <div class="disk-detail-item">
                            <div class="disk-detail-top">
                                <span class="proc-name">
                                    {disk.name}
                                    {#if disk.size}({disk.size}){/if}
                                    [{disk.type}]
                                </span>
                                <div class="disk-badges">
                                    {#if disk.boot}
                                        <span class="mini-badge boot">
                                            Boot
                                        </span>
                                    {/if}
                                    {#if disk.tempC != null}
                                        <span class="mini-badge">
                                            {formatTemp(disk.tempC)}
                                        </span>
                                    {/if}
                                </div>
                            </div>
                            <div class="disk-detail-sub">
                                <span>
                                    R {disk.readMBps.toFixed(1)} · W {disk.writeMBps.toFixed(
                                        1,
                                    )} MB/s
                                </span>
                                {#if disk.tbw != null || disk.tbr != null}
                                    <span>
                                        {disk.tbw != null
                                            ? `${disk.tbw} TBW`
                                            : ""}
                                        {disk.tbw != null && disk.tbr != null
                                            ? " · "
                                            : ""}
                                        {disk.tbr != null
                                            ? `${disk.tbr} TBR`
                                            : ""}
                                    </span>
                                {/if}
                                {#if disk.health || disk.lifePct != null}
                                    <span class="disk-health-inline">
                                        {#if disk.health}
                                            <span class="mini-badge health">
                                                {disk.health}
                                            </span>
                                        {/if}
                                        {#if disk.lifePct != null}
                                            <span>{disk.lifePct}% life</span>
                                        {/if}
                                    </span>
                                {/if}
                            </div>
                        </div>
                    {/each}
                </div>
            {:else}
                <div class="proc-empty">No storage drives detected.</div>
            {/if}
        {:else if selectedTile === "network"}
            <div class="detail-title">
                Network - {snap?.netInterfaceName ||
                    info?.nics?.[0] ||
                    "Active Adapter"}
            </div>
            <div class="detail-grid">
                <div class="detail-row">
                    <span>Download</span>
                    <strong>
                        {snap ? formatSpeed(snap.netDownBps) : "--"}
                    </strong>
                </div>
                <div class="detail-row">
                    <span>Upload</span>
                    <strong>{snap ? formatSpeed(snap.netUpBps) : "--"}</strong>
                </div>
                <div class="detail-row">
                    <span>Today Downloaded</span>
                    <strong>{formatTrafficBytes(today?.downBytes ?? 0)}</strong>
                </div>
                <div class="detail-row">
                    <span>Today Uploaded</span>
                    <strong>{formatTrafficBytes(today?.upBytes ?? 0)}</strong>
                </div>
            </div>
        {:else if selectedTile === "battery"}
            <div class="detail-title">
                Battery - {[info?.batteryManufacturer, info?.batteryDeviceName]
                    .filter(Boolean)
                    .join(" ") || "Battery"}
            </div>
            <div class="detail-grid">
                <div class="detail-row">
                    <span>Charge Level</span>
                    <strong>
                        {snap ? `${snap.batteryPct.toFixed(0)}%` : "--"}
                    </strong>
                </div>
                <div class="detail-row">
                    <span>Power Source</span>
                    <strong>
                        {snap?.batteryIsCharging
                            ? "Charging"
                            : snap?.isOnACPower
                              ? "AC Power"
                              : "Battery"}
                    </strong>
                </div>
                <div class="detail-row">
                    <span>Charge / Discharge Rate</span>
                    <strong>
                        {snap
                            ? `${snap.batteryChargeRateW.toFixed(1)} W`
                            : "--"}
                    </strong>
                </div>
                {#if info?.batteryHealthPct}
                    <div class="detail-row">
                        <span>Health / Cycles</span>
                        <strong>
                            {info.batteryHealthPct}% ({info.batteryCycleCount ??
                                0} cycles)
                        </strong>
                    </div>
                {/if}
                {#if info?.batteryDesignCapacity && info?.batteryFullChargedCapacity}
                    <div class="detail-row">
                        <span>Capacity (Full / Design)</span>
                        <strong>
                            {info.batteryFullChargedCapacity} / {info.batteryDesignCapacity}
                        </strong>
                    </div>
                {/if}
            </div>
        {/if}
    </div>
</div>

<style>
    .page {
        display: flex;
        flex-direction: column;
        gap: var(--space-3);
    }
    .dash-header {
        display: flex;
        align-items: center;
        justify-content: space-between;
    }
    h2 {
        font-size: var(--text-lg);
        font-weight: 600;
        margin: 0;
    }
    .dash-live-pill {
        font-size: var(--text-xs);
        font-weight: 600;
        padding: 2px 10px;
        border-radius: 999px;
        background: rgba(34, 197, 94, 0.16);
        color: #22c55e;
    }
    .dash-live-pill.idle {
        background: rgba(148, 163, 184, 0.16);
        color: var(--color-text-muted, #94a3b8);
    }
    .tile-grid {
        display: grid;
        grid-template-columns: repeat(3, minmax(0, 1fr));
        gap: var(--space-2);
    }
    @media (max-width: 640px) {
        .tile-grid {
            grid-template-columns: repeat(2, minmax(0, 1fr));
        }
    }
    .tile-card {
        display: flex;
        flex-direction: column;
        gap: 5px;
        padding: 10px 12px;
        background: var(--color-surface);
        border: 1px solid var(--color-border);
        border-radius: var(--radius-lg);
        text-align: left;
        color: var(--color-text);
        cursor: pointer;
        transition: border-color 140ms ease;
        min-width: 0;
    }
    .tile-card:hover,
    .tile-card.selected {
        border-color: var(--color-accent, #38bdf8);
    }
    .tile-top {
        display: flex;
        align-items: baseline;
        justify-content: space-between;
        gap: var(--space-2);
    }
    .tile-title {
        font-size: 11px;
        font-weight: 600;
        text-transform: uppercase;
        letter-spacing: 0.04em;
        color: var(--color-text-muted, #94a3b8);
    }
    .tile-primary {
        font-size: var(--text-base, 1rem);
        font-weight: 700;
    }
    .tile-sub {
        font-size: 11px;
        color: var(--color-text-secondary, #cbd5e1);
        white-space: nowrap;
        overflow: hidden;
        text-overflow: ellipsis;
    }
    .tile-meta {
        display: flex;
        justify-content: space-between;
        gap: var(--space-2);
        font-size: 11px;
        color: var(--color-text-muted, #94a3b8);
    }
    .detail-card {
        background: var(--color-surface);
        border: 1px solid var(--color-border);
        border-radius: var(--radius-lg);
        padding: var(--space-3) var(--space-4);
        display: flex;
        flex-direction: column;
        gap: var(--space-3);
    }
    .detail-title {
        font-size: var(--text-sm);
        font-weight: 600;
    }
    .detail-grid {
        display: grid;
        grid-template-columns: repeat(auto-fit, minmax(160px, 1fr));
        gap: var(--space-2) var(--space-3);
    }
    .detail-row {
        display: flex;
        flex-direction: column;
        gap: 2px;
        font-size: var(--text-xs);
        color: var(--color-text-muted, #94a3b8);
    }
    .detail-row strong {
        font-weight: 500;
        font-size: var(--text-sm);
        color: var(--color-text);
    }
    .detail-muted {
        font-weight: 400;
        font-size: var(--text-xs);
        color: var(--color-text-muted, #94a3b8);
    }
    .disk-detail-list {
        display: flex;
        flex-direction: column;
        gap: 10px;
    }
    .disk-detail-item {
        display: flex;
        flex-direction: column;
        gap: 4px;
        padding-top: 8px;
        border-top: 1px solid
            var(--color-border-subtle, rgba(255, 255, 255, 0.06));
    }
    .disk-detail-item:first-child {
        padding-top: 0;
        border-top: none;
    }
    .disk-detail-top {
        display: flex;
        align-items: center;
        justify-content: space-between;
        gap: var(--space-2);
    }
    .disk-badges,
    .disk-health-inline {
        display: flex;
        align-items: center;
        gap: 6px;
    }
    .disk-detail-sub {
        display: flex;
        flex-wrap: wrap;
        align-items: center;
        justify-content: space-between;
        gap: 6px 12px;
        font-size: var(--text-xs);
        color: var(--color-text-muted, #94a3b8);
    }
    .mini-badge {
        font-size: 10px;
        font-weight: 600;
        padding: 1px 6px;
        border-radius: 4px;
        background: var(--color-surface-elevated, rgba(255, 255, 255, 0.08));
        color: var(--color-text-secondary, #cbd5e1);
    }
    .mini-badge.boot {
        background: rgba(56, 189, 248, 0.16);
        color: #38bdf8;
    }
    .mini-badge.health {
        background: rgba(34, 197, 94, 0.15);
        color: #22c55e;
    }
    .proc-section {
        display: flex;
        flex-direction: column;
        gap: var(--space-2);
        padding-top: var(--space-2);
        border-top: 1px solid var(--color-border);
    }
    .proc-header {
        font-size: var(--text-xs);
        font-weight: 600;
        color: var(--color-text-muted, #94a3b8);
    }
    .proc-list {
        display: flex;
        flex-direction: column;
        gap: 6px;
    }
    .proc-row {
        display: flex;
        align-items: center;
        justify-content: space-between;
        gap: var(--space-2);
        font-size: var(--text-xs);
    }
    .proc-name {
        font-size: var(--text-xs);
        font-weight: 600;
        color: var(--color-text);
    }
    .proc-pid,
    .proc-vram {
        color: var(--color-text-muted, #94a3b8);
    }
    .proc-empty {
        font-size: var(--text-xs);
        color: var(--color-text-muted, #94a3b8);
    }
</style>
