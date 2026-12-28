<script>
    import { settings, systemInfo } from "../../lib/store.ts";
    import { deepClone } from "../../lib/utils.ts";
    import { compactMetrics, microMetrics, toColumns } from "../../lib/presets.ts";

    function busTypeToLabel(t) {
        if (!t) return "DISK";
        t = t.toUpperCase();
        if (t.startsWith("BUSTYPE") || t === "DISK" || t === "SCSI")
            return "DISK";
        return t;
    }

    const staticMetrics = [
        { id: "cpu_pct", label: "CPU Usage" },
        { id: "cpu_temp", label: "CPU Temperature" },
        { id: "cpu_freq", label: "CPU Clock" },
        { id: "cpu_power", label: "CPU Power" },
        { id: "cpu_fan", label: "CPU Fan" },
        { id: "gpu_pct", label: "GPU Usage" },
        { id: "gpu_temp", label: "GPU Temperature" },
        { id: "gpu_vram", label: "GPU VRAM" },
        { id: "gpu_freq", label: "GPU Clock" },
        { id: "gpu_power", label: "GPU Power" },
        { id: "gpu_fan", label: "GPU Fan" },
        { id: "ram_pct", label: "RAM Usage" },
        { id: "ram_used", label: "RAM Used" },
        { id: "net_down", label: "Download Speed" },
        { id: "net_up", label: "Upload Speed" },
        { id: "net_total", label: "Total Traffic" },
    ];

    function computeDiskMetrics() {
        const disks = $systemInfo.disks || [];
        const typeCount = {};
        for (const d of disks) {
            const t = d.displayType || busTypeToLabel(d.busType);
            typeCount[t] = (typeCount[t] || 0) + 1;
        }
        const typeIdx = {};
        return disks.flatMap((d, i) => {
            const t = d.displayType || busTypeToLabel(d.busType);
            typeIdx[t] = (typeIdx[t] || 0) + 1;
            const num = typeCount[t] > 1 ? ` ${typeIdx[t]}` : "";
            return [
                { id: `disk_disk${i}_read`, label: `${t}${num} Read` },
                { id: `disk_disk${i}_write`, label: `${t}${num} Write` },
                { id: `disk_disk${i}_temp`, label: `${t}${num} Temp` },
            ];
        });
    }
    let diskMetrics = $derived(computeDiskMetrics());

    const batteryMetrics = [
        { id: "battery_pct", label: "Battery" },
        { id: "battery_rate", label: "Charge Rate" },
    ];

    let allMetrics = $derived([
        ...staticMetrics,
        ...diskMetrics,
        ...($settings?.monitoring?.hasBattery ? batteryMetrics : []),
    ]);

    const defaultMetrics = [
        "cpu_pct",
        "gpu_pct",
        "cpu_temp",
        "gpu_temp",
        "ram_pct",
        "ram_used",
        "gpu_vram",
        "net_total",
        "net_down",
        "net_up",
    ];

    const gamingMetrics = [
        "cpu_pct",
        "gpu_pct",
        "cpu_temp",
        "gpu_temp",
        "cpu_power",
        "gpu_power",
        "net_total",
        "gpu_vram",
        "ram_pct",
        "ram_used",
        "net_down",
        "net_up",
    ];

    const thermalsMetrics = [
        "cpu_pct",
        "gpu_pct",
        "cpu_temp",
        "gpu_temp",
        "cpu_freq",
        "gpu_freq",
        "cpu_power",
        "gpu_power",
        "cpu_fan",
        "gpu_fan",
    ];

    const coolingMetrics = [
        "cpu_temp",
        "gpu_temp",
        "cpu_fan",
        "gpu_fan",
        "cpu_power",
        "gpu_power",
    ];

    function getLaptopMetrics() {
        const battIds = $settings?.monitoring?.hasBattery
            ? ["battery_pct", "battery_rate"]
            : [];
        return [
            "cpu_pct",
            "gpu_pct",
            "cpu_temp",
            "gpu_temp",
            "ram_pct",
            "ram_used",
            ...battIds,
            "net_down",
            "net_up",
        ];
    }

    function getIoMetrics() {
        const ioDisks = diskMetrics.filter(
            (d) => d.id.endsWith("_read") || d.id.endsWith("_write"),
        );
        const diskIds =
            ioDisks.length > 0
                ? ioDisks.map((d) => d.id)
                : ["disk_disk0_read", "disk_disk0_write"];
        return [
            "cpu_pct",
            "ram_pct",
            "net_down",
            "net_up",
            ...diskIds,
        ];
    }

    function getWorkstationMetrics() {
        const ioDisks = diskMetrics.filter(
            (d) => d.id.endsWith("_read") || d.id.endsWith("_write"),
        );
        const diskIds =
            ioDisks.length > 0
                ? ioDisks.map((d) => d.id)
                : ["disk_disk0_read", "disk_disk0_write"];
        return [
            "cpu_pct",
            "gpu_pct",
            "cpu_temp",
            "gpu_temp",
            "ram_pct",
            "ram_used",
            "net_down",
            "net_up",
            ...diskIds,
        ];
    }

    const networkMetrics = [
        "cpu_pct",
        "ram_pct",
        "net_down",
        "net_up",
        "net_total",
        "ram_used",
    ];

    function getFullMetrics() {
        const base = [
            "cpu_pct",
            "gpu_pct",
            "cpu_temp",
            "gpu_temp",
            "cpu_freq",
            "gpu_freq",
            "cpu_power",
            "gpu_power",
            "cpu_fan",
            "gpu_fan",
            "ram_pct",
            "ram_used",
            "gpu_vram",
            "net_total",
            "net_down",
            "net_up",
        ];
        const diskIds = diskMetrics.map((d) => d.id);
        const battIds = $settings?.monitoring?.hasBattery
            ? batteryMetrics.map((b) => b.id)
            : [];
        return [...base, ...diskIds, ...battIds];
    }

    let presets = $derived([
        {
            id: "default",
            label: "Default",
            tooltip: "Standard balanced layout for everyday system monitoring",
            count: defaultMetrics.length,
        },
        {
            id: "gaming",
            label: "Gaming",
            tooltip:
                "CPU top row and GPU bottom row with wattage, memory, and network telemetry",
            count: gamingMetrics.length,
        },
        {
            id: "compact",
            label: "Compact",
            tooltip:
                "Minimal taskbar footprint with core utilization and network speed",
            count: compactMetrics.length,
        },
        {
            id: "micro",
            label: "Micro",
            tooltip:
                "Ultra-compact 2-column strip for narrow taskbars and small displays",
            count: microMetrics.length,
        },
        {
            id: "thermals",
            label: "Thermals & Power",
            tooltip:
                "Dual-column CPU and GPU thermal, fan, wattage, and clock diagnostics",
            count: thermalsMetrics.length,
        },
        {
            id: "cooling",
            label: "Cooling & Fans",
            tooltip:
                "Focused CPU and GPU temperature, fan RPM, and power draw",
            count: coolingMetrics.length,
        },
        {
            id: "laptop",
            label: "Laptop & Battery",
            tooltip:
                "Balanced mobile view with CPU/GPU pairing, battery percentage, charge rate, and network",
            getCount: () => getLaptopMetrics().length,
        },
        {
            id: "io",
            label: "Storage & I/O",
            tooltip:
                "CPU, memory, network speeds, and read/write throughput for all detected drives",
            getCount: () => getIoMetrics().length,
        },
        {
            id: "workstation",
            label: "Workstation",
            tooltip:
                "Productivity pairing: CPU/GPU compute, RAM pool, network, and all detected drive I/O",
            getCount: () => getWorkstationMetrics().length,
        },
        {
            id: "network",
            label: "Network & Traffic",
            tooltip:
                "Bandwidth focus: live download/upload speeds, cumulative transfer, and core load",
            count: networkMetrics.length,
        },
        {
            id: "full",
            label: "Full Telemetry",
            tooltip:
                "Comprehensive hardware overview across all sensors, drives, and battery",
            getCount: () => getFullMetrics().length,
        },
    ]);

    function getPresetMetrics(id) {
        switch (id) {
            case "gaming":
                return [...gamingMetrics];
            case "compact":
                return [...compactMetrics];
            case "micro":
                return [...microMetrics];
            case "thermals":
                return [...thermalsMetrics];
            case "cooling":
                return [...coolingMetrics];
            case "laptop":
                return getLaptopMetrics();
            case "io":
                return getIoMetrics();
            case "workstation":
                return getWorkstationMetrics();
            case "network":
                return [...networkMetrics];
            case "full":
                return getFullMetrics();
            case "default":
            default:
                return [...defaultMetrics];
        }
    }

    function serializeColumns(cols) {
        return (cols || []).map((c) => c.join("/")).join(",");
    }

    let currentCols = $derived.by(() => {
        if (!$settings?.overlay) return [];
        if (
            $settings.overlay.columns !== undefined &&
            Array.isArray($settings.overlay.columns)
        ) {
            return $settings.overlay.columns.filter(
                (c) => Array.isArray(c) && c.length > 0,
            );
        }
        if (
            $settings.overlay.row1 !== undefined &&
            Array.isArray($settings.overlay.row1)
        ) {
            return toColumns($settings.overlay.row1.filter(Boolean));
        }
        return [];
    });

    let items = $derived(currentCols.flatMap((c) => c));

    function detectPreset(cols) {
        const cur = serializeColumns(cols);
        if (cur === serializeColumns(toColumns(defaultMetrics)))
            return "default";
        if (cur === serializeColumns(toColumns(gamingMetrics))) return "gaming";
        if (cur === serializeColumns(toColumns(compactMetrics)))
            return "compact";
        if (cur === serializeColumns(toColumns(microMetrics))) return "micro";
        if (cur === serializeColumns(toColumns(thermalsMetrics)))
            return "thermals";
        if (cur === serializeColumns(toColumns(coolingMetrics)))
            return "cooling";
        if (cur === serializeColumns(toColumns(getLaptopMetrics())))
            return "laptop";
        if (cur === serializeColumns(toColumns(getIoMetrics()))) return "io";
        if (cur === serializeColumns(toColumns(getWorkstationMetrics())))
            return "workstation";
        if (cur === serializeColumns(toColumns(networkMetrics)))
            return "network";
        if (cur === serializeColumns(toColumns(getFullMetrics())))
            return "full";
        return "custom";
    }

    let activePreset = $derived(detectPreset(currentCols));

    let columns = $derived.by(() => {
        const cols = [];
        let linearIdx = 0;
        for (let i = 0; i < currentCols.length; i++) {
            const c = currentCols[i];
            const topIdx = linearIdx++;
            const hasBot = c.length > 1;
            const botIdx = hasBot ? linearIdx++ : -1;
            cols.push({
                colIdx: i,
                topIdx,
                topId: c[0],
                botIdx,
                botId: hasBot ? c[1] : null,
            });
        }
        return cols;
    });

    function applyPreset(presetId) {
        saveColumns(toColumns(getPresetMetrics(presetId)), presetId);
    }

    function saveColumns(nextCols, presetId) {
        const next = deepClone($settings);
        const validCols = (nextCols || []).filter(
            (c) => Array.isArray(c) && c.length > 0,
        );
        next.overlay.columns = validCols;
        next.overlay.row1 = validCols.flatMap((c) => c);

        if (presetId) {
            next.overlay.layoutPreset = presetId;
        } else {
            next.overlay.layoutPreset = detectPreset(validCols);
        }
        swapSourceCol = -1;
        settings.set(next);
    }

    function saveFlat(flatList) {
        let ptr = 0;
        const next = currentCols.map((c) => {
            const col = [];
            for (let i = 0; i < c.length; i++) {
                if (ptr < flatList.length) {
                    col.push(flatList[ptr++]);
                }
            }
            return col;
        });
        saveColumns(next, "custom");
    }

    function resetLayout() {
        saveColumns(toColumns(defaultMetrics), "default");
    }

    function moveUp(idx) {
        if (!$settings) return;
        const cur = [...items];
        if (idx <= 0 || idx >= cur.length) return;
        [cur[idx - 1], cur[idx]] = [cur[idx], cur[idx - 1]];
        saveFlat(cur);
    }

    function moveDown(idx) {
        if (!$settings) return;
        const cur = [...items];
        if (idx < 0 || idx >= cur.length - 1) return;
        [cur[idx], cur[idx + 1]] = [cur[idx + 1], cur[idx]];
        saveFlat(cur);
    }

    function findColRow(idx) {
        let count = 0;
        for (let c = 0; c < currentCols.length; c++) {
            for (let r = 0; r < currentCols[c].length; r++) {
                if (count === idx) return { colIdx: c, rowIdx: r };
                count++;
            }
        }
        return null;
    }

    function remove(idx) {
        if (!$settings) return;
        const target = findColRow(idx);
        if (!target) return;
        const next = currentCols.map((c) => [...c]);
        const col = next[target.colIdx];
        if (col.length > 1) {
            col.splice(target.rowIdx, 1);
        } else {
            next.splice(target.colIdx, 1);
        }
        saveColumns(next, "custom");
    }

    function add(metricId) {
        if (!metricId || !$settings) return;
        if (items.includes(metricId)) return;
        const next = currentCols.map((c) => [...c]);
        next.push([metricId]);
        saveColumns(next, "custom");
    }

    function pairMetric(colIdx, metricId) {
        if (!metricId || !$settings) return;
        if (items.includes(metricId)) return;
        if (colIdx < 0 || colIdx >= currentCols.length) return;
        const next = currentCols.map((c) => [...c]);
        if (next[colIdx].length === 1) {
            next[colIdx].push(metricId);
            saveColumns(next, "custom");
        }
    }

    function removeColumn(colIdx) {
        if (colIdx < 0 || colIdx >= currentCols.length) return;
        const next = currentCols.map((c) => [...c]);
        next.splice(colIdx, 1);
        saveColumns(next, "custom");
    }

    function swapRowsInColumn(colIdx) {
        if (colIdx < 0 || colIdx >= currentCols.length) return;
        const next = currentCols.map((c) => [...c]);
        if (next[colIdx].length > 1) {
            [next[colIdx][0], next[colIdx][1]] = [
                next[colIdx][1],
                next[colIdx][0],
            ];
            saveColumns(next, "custom");
        }
    }

    function swapColumn(colIdx) {
        swapRowsInColumn(colIdx);
    }

    let swapSourceCol = $state(-1);

    function handleSwapClick(colIdx) {
        if (columns.length <= 1) return;
        if (columns.length === 2) {
            swapColumns(0, 1);
            swapSourceCol = -1;
            return;
        }
        if (swapSourceCol === -1) {
            swapSourceCol = colIdx;
        } else if (swapSourceCol === colIdx) {
            swapSourceCol = -1;
        } else {
            swapColumns(swapSourceCol, colIdx);
            swapSourceCol = -1;
        }
    }

    function swapColumns(colIdx1, colIdx2) {
        if (colIdx1 === colIdx2 || colIdx1 < 0 || colIdx2 < 0) return;
        if (colIdx1 >= currentCols.length || colIdx2 >= currentCols.length)
            return;
        const next = currentCols.map((c) => [...c]);
        [next[colIdx1], next[colIdx2]] = [next[colIdx2], next[colIdx1]];
        saveColumns(next, "custom");
    }

    function moveColumn(colIdx, direction) {
        const targetCol = colIdx + direction;
        if (
            colIdx < 0 ||
            targetCol < 0 ||
            colIdx >= currentCols.length ||
            targetCol >= currentCols.length
        )
            return;
        const next = currentCols.map((c) => [...c]);
        [next[colIdx], next[targetCol]] = [next[targetCol], next[colIdx]];
        saveColumns(next, "custom");
    }

    function formatMetric(id) {
        const m = allMetrics.find((x) => x.id === id);
        return m ? m.label : id;
    }

    function formatShortMetric(id) {
        const shortMap = {
            cpu_pct: "CPU %",
            cpu_temp: "CPU Temp",
            cpu_freq: "CPU Clock",
            cpu_power: "CPU Power",
            gpu_pct: "GPU %",
            gpu_temp: "GPU Temp",
            gpu_vram: "VRAM",
            gpu_freq: "GPU Clock",
            gpu_power: "GPU Power",
            ram_pct: "RAM %",
            ram_used: "RAM Used",
            net_down: "Net Down",
            net_up: "Net Up",
            net_total: "Traffic",
            battery_pct: "Battery",
            battery_rate: "Charge",
        };
        if (shortMap[id]) return shortMap[id];
        if (id && id.startsWith("disk_")) {
            const m = allMetrics.find((x) => x.id === id);
            if (m) return m.label;
            if (id.endsWith("_temp")) return "Disk Temp";
            const isRead = id.endsWith("_read");
            return `Disk ${isRead ? "Read" : "Write"}`;
        }
        return formatMetric(id);
    }

    let dragIdx = $state(-1);
    let dropIdx = $state(-1);

    function handleDragStart(e, idx) {
        dragIdx = idx;
        e.dataTransfer.effectAllowed = "move";
        e.dataTransfer.setData("text/plain", idx);
    }

    function handleDragOver(e, idx) {
        e.preventDefault();
        e.dataTransfer.dropEffect = "move";
        dropIdx = idx;
    }

    function handleDragLeave() {
        dropIdx = -1;
    }

    function handleDrop(e, idx) {
        e.preventDefault();
        if (dragIdx < 0 || dragIdx === idx) {
            dragIdx = -1;
            dropIdx = -1;
            return;
        }
        const cur = [...items];
        if (
            dragIdx < 0 ||
            dragIdx >= cur.length ||
            idx < 0 ||
            idx >= cur.length
        ) {
            dragIdx = -1;
            dropIdx = -1;
            return;
        }
        const [moved] = cur.splice(dragIdx, 1);
        cur.splice(idx, 0, moved);
        saveFlat(cur);
        dragIdx = -1;
        dropIdx = -1;
    }

    function handleDragEnd() {
        dragIdx = -1;
        dropIdx = -1;
    }

    let available = $derived(allMetrics.filter((m) => !items.includes(m.id)));

    function handleAdd(e) {
        const el = e.currentTarget;
        const metricId = el.value;
        if (!metricId) return;
        add(metricId);
        el.value = "";
    }
</script>

{#if $settings}
    <div class="page">
        <div class="page-header">
            <h2>Widget Metric Layout</h2>
            <p class="desc">
                Configure your dual-row taskbar telemetry. Even metrics form the
                top row, and odd metrics form the bottom row of each column.
            </p>
        </div>

        <div class="preset-section">
            <div class="preset-header">
                <span class="preset-label">Layout Presets</span>
            </div>
            <div
                class="preset-tiles"
                role="radiogroup"
                aria-label="Layout Presets"
            >
                {#each presets as p (p.id)}
                    <button
                        type="button"
                        class="preset-tile preset-pill preset-card-item"
                        class:active={activePreset === p.id}
                        onclick={() => applyPreset(p.id)}
                        role="radio"
                        aria-checked={activePreset === p.id}
                        title={p.tooltip}
                    >
                        <span class="tile-title">{p.label}</span>
                        <span class="tile-count">
                            {p.getCount ? p.getCount() : p.count}
                        </span>
                    </button>
                {/each}
                {#if activePreset === "custom"}
                    <button
                        type="button"
                        class="preset-tile preset-pill preset-card-item custom-card active"
                        role="radio"
                        aria-checked="true"
                        title="User-defined custom layout with {items.length} metrics"
                    >
                        <span class="tile-title">Custom</span>
                        <span class="tile-count">{items.length}</span>
                    </button>
                {/if}
            </div>
        </div>

        <div class="metrics-section">
            {#if columns.length > 0}
                <div class="mini-preview-card">
                    <div class="mini-preview-head">
                        <span class="mini-preview-label">
                            Live Taskbar Widget Preview
                        </span>
                        <span class="mini-preview-sub">
                            2-row column preview
                        </span>
                    </div>
                    <div
                        class="mini-taskbar-widget"
                        role="region"
                        aria-label="Taskbar Widget Preview"
                    >
                        {#each columns as col (col.colIdx)}
                            <div class="mini-col">
                                <div class="mini-row top">
                                    <span class="mini-dot top"></span>
                                    <span class="mini-text">
                                        {formatShortMetric(col.topId)}
                                    </span>
                                </div>
                                <div class="mini-row bot">
                                    {#if col.botId}
                                        <span class="mini-dot bot"></span>
                                        <span class="mini-text">
                                            {formatShortMetric(col.botId)}
                                        </span>
                                    {:else}
                                        <span class="mini-empty">-</span>
                                    {/if}
                                </div>
                            </div>
                        {/each}
                    </div>
                </div>

                <div class="columns-container">
                    {#each columns as col (col.colIdx)}
                        <div
                            class="column-card"
                            class:swap-source={swapSourceCol === col.colIdx}
                        >
                            <div class="column-head">
                                <div class="column-title-group">
                                    <span class="column-tag">
                                        Column {col.colIdx + 1}
                                    </span>
                                </div>
                                <div class="column-actions">
                                    {#if columns.length > 1}
                                        <button
                                            type="button"
                                            class="btn-col-action btn-swap"
                                            class:active={swapSourceCol ===
                                                col.colIdx}
                                            title={swapSourceCol === -1
                                                ? "Swap this column with another column"
                                                : swapSourceCol === col.colIdx
                                                  ? "Cancel swap"
                                                  : `Swap Column ${col.colIdx + 1} with Column ${swapSourceCol + 1}`}
                                            onclick={() =>
                                                handleSwapClick(col.colIdx)}
                                        >
                                            {#if swapSourceCol === -1}
                                                ⇅ Swap
                                            {:else if swapSourceCol === col.colIdx}
                                                ✕ Cancel
                                            {:else}
                                                ⇅ With Col {swapSourceCol + 1}
                                            {/if}
                                        </button>
                                    {/if}
                                    <button
                                        type="button"
                                        class="btn-col-action btn-col-remove"
                                        title="Remove entire column"
                                        onclick={() => {
                                            if (swapSourceCol !== -1)
                                                swapSourceCol = -1;
                                            removeColumn(col.colIdx);
                                        }}
                                    >
                                        ✖ Col
                                    </button>
                                </div>
                            </div>

                            <!-- Top Row Metric -->
                            <div
                                class="metric-row"
                                role="listitem"
                                draggable="true"
                                class:dragging={dragIdx === col.topIdx}
                                class:drag-over={dropIdx === col.topIdx &&
                                    dragIdx !== col.topIdx}
                                ondragstart={(e) =>
                                    handleDragStart(e, col.topIdx)}
                                ondragover={(e) =>
                                    handleDragOver(e, col.topIdx)}
                                ondragleave={handleDragLeave}
                                ondrop={(e) => handleDrop(e, col.topIdx)}
                                ondragend={handleDragEnd}
                            >
                                <span class="drag-handle">&#x2630;</span>
                                <span class="metric-idx">
                                    {col.topIdx + 1}.
                                </span>
                                <span class="metric-name">
                                    {formatMetric(col.topId)}
                                </span>
                                <span class="row-badge top">Top Row</span>
                                <div class="metric-actions">
                                    <button
                                        class="btn-icon"
                                        title="Move up"
                                        disabled={col.topIdx === 0}
                                        onclick={() => moveUp(col.topIdx)}
                                    >
                                        &#x25B2;
                                    </button>
                                    <button
                                        class="btn-icon"
                                        title="Move down"
                                        disabled={col.topIdx >=
                                            items.length - 1}
                                        onclick={() => moveDown(col.topIdx)}
                                    >
                                        &#x25BC;
                                    </button>
                                    <button
                                        class="btn-icon btn-remove"
                                        title="Remove"
                                        onclick={() => remove(col.topIdx)}
                                    >
                                        &#x2716;
                                    </button>
                                </div>
                            </div>

                            <!-- Bottom Row Metric -->
                            {#if col.botId}
                                <div
                                    class="metric-row"
                                    role="listitem"
                                    draggable="true"
                                    class:dragging={dragIdx === col.botIdx}
                                    class:drag-over={dropIdx === col.botIdx &&
                                        dragIdx !== col.botIdx}
                                    ondragstart={(e) =>
                                        handleDragStart(e, col.botIdx)}
                                    ondragover={(e) =>
                                        handleDragOver(e, col.botIdx)}
                                    ondragleave={handleDragLeave}
                                    ondrop={(e) => handleDrop(e, col.botIdx)}
                                    ondragend={handleDragEnd}
                                >
                                    <span class="drag-handle">&#x2630;</span>
                                    <span class="metric-idx">
                                        {col.botIdx + 1}.
                                    </span>
                                    <span class="metric-name">
                                        {formatMetric(col.botId)}
                                    </span>
                                    <span class="row-badge bottom">
                                        Bottom Row
                                    </span>
                                    <div class="metric-actions">
                                        <button
                                            class="btn-icon"
                                            title="Move up"
                                            disabled={col.botIdx === 0}
                                            onclick={() => moveUp(col.botIdx)}
                                        >
                                            &#x25B2;
                                        </button>
                                        <button
                                            class="btn-icon"
                                            title="Move down"
                                            disabled={col.botIdx >=
                                                items.length - 1}
                                            onclick={() => moveDown(col.botIdx)}
                                        >
                                            &#x25BC;
                                        </button>
                                        <button
                                            class="btn-icon btn-remove"
                                            title="Remove"
                                            onclick={() => remove(col.botIdx)}
                                        >
                                            &#x2716;
                                        </button>
                                    </div>
                                </div>
                            {:else}
                                <div class="col-slot empty-slot">
                                    <span class="empty-slot-text">
                                        Empty Bottom Row
                                    </span>
                                    {#if available.length > 0}
                                        <select
                                            class="pair-select"
                                            aria-label="Pair metric in column {col.colIdx +
                                                1}"
                                            onchange={(e) => {
                                                const el = e.currentTarget;
                                                if (el.value) {
                                                    pairMetric(
                                                        col.colIdx,
                                                        el.value,
                                                    );
                                                    el.value = "";
                                                }
                                            }}
                                        >
                                            <option value="">
                                                + Pair Metric
                                            </option>
                                            {#each available as m (m.id)}
                                                <option value={m.id}>
                                                    {m.label}
                                                </option>
                                            {/each}
                                        </select>
                                    {/if}
                                </div>
                            {/if}
                        </div>
                    {/each}
                </div>
            {:else}
                <p class="empty">No metrics configured. Add one above.</p>
            {/if}

            {#if available.length > 0}
                <div class="add-row">
                    <span class="add-label">+ Add metric:</span>
                    <select class="add-select" onchange={handleAdd}>
                        <option value="">-- Select --</option>
                        {#each available as m (m.id)}
                            <option value={m.id}>{m.label}</option>
                        {/each}
                    </select>
                </div>
            {/if}

            <div class="footer-actions">
                <button
                    class="reset-btn"
                    onclick={resetLayout}
                    disabled={items.join(",") === defaultMetrics.join(",")}
                >
                    Reset Layout to Defaults
                </button>
            </div>
        </div>
    </div>
{/if}

<style>
    .page {
        display: flex;
        flex-direction: column;
        gap: var(--space-3);
    }
    .page-header {
        display: flex;
        flex-direction: column;
        gap: 2px;
    }
    h2 {
        font-size: var(--text-lg);
        font-weight: 600;
    }
    .desc {
        font-size: var(--text-sm);
        color: var(--color-text-muted);
    }

    .preset-section {
        display: flex;
        flex-direction: column;
        gap: 6px;
    }
    .preset-header {
        display: flex;
        justify-content: space-between;
        align-items: center;
        padding: 0 2px;
    }
    .preset-label {
        font-size: var(--text-xs);
        font-weight: 700;
        text-transform: uppercase;
        letter-spacing: 0.6px;
        color: var(--color-text-muted);
    }

    .preset-tiles {
        display: grid;
        grid-template-columns: repeat(3, minmax(0, 1fr));
        gap: 6px;
    }
    .preset-tile {
        display: flex;
        align-items: center;
        justify-content: space-between;
        gap: var(--space-2);
        padding: 6px 10px;
        background: var(--color-surface);
        border: 1px solid var(--color-border);
        border-radius: var(--radius-md);
        cursor: pointer;
        min-width: 0;
        transition:
            border-color var(--transition),
            background-color var(--transition),
            box-shadow var(--transition);
        user-select: none;
        text-align: left;
    }
    .preset-tile:hover:not(.active) {
        border-color: var(--color-text-muted);
        background: var(--color-surface-2, var(--color-surface));
    }
    .preset-tile.active {
        border-color: var(--color-primary);
        background: color-mix(
            in srgb,
            var(--color-primary) 10%,
            var(--color-surface)
        );
        box-shadow: 0 0 0 1px var(--color-primary);
    }
    .tile-title {
        font-size: var(--text-xs);
        font-weight: 600;
        color: var(--color-text);
        white-space: nowrap;
        overflow: hidden;
        text-overflow: ellipsis;
    }
    .preset-tile.active .tile-title {
        color: var(--color-primary);
    }
    .tile-count {
        font-size: 11px;
        font-weight: 500;
        color: var(--color-text-muted);
        background: var(--color-bg);
        border: 1px solid var(--color-border);
        border-radius: 9999px;
        padding: 1px 6px;
        line-height: 1.2;
        flex-shrink: 0;
    }
    .preset-tile.active .tile-count {
        border-color: color-mix(in srgb, var(--color-primary) 40%, transparent);
        color: var(--color-primary);
        background: color-mix(
            in srgb,
            var(--color-primary) 15%,
            var(--color-bg)
        );
    }

    .metrics-section {
        display: flex;
        flex-direction: column;
        gap: var(--space-3);
    }

    /* Live Mini Taskbar Preview */
    .mini-preview-card {
        display: flex;
        flex-direction: column;
        gap: 6px;
        background: var(--color-surface);
        border: 1px solid var(--color-border);
        border-radius: var(--radius-md);
        padding: 8px 12px;
        margin-bottom: 0;
    }
    .mini-preview-head {
        display: flex;
        justify-content: space-between;
        align-items: center;
        gap: var(--space-2);
    }
    .mini-preview-label {
        font-size: 11px;
        font-weight: 700;
        text-transform: uppercase;
        letter-spacing: 0.5px;
        color: var(--color-text-muted);
    }
    .mini-preview-sub {
        font-size: 11px;
        color: var(--color-text-muted);
        opacity: 0.8;
    }
    .mini-taskbar-widget {
        display: flex;
        align-items: center;
        gap: var(--space-2);
        overflow-x: auto;
        padding: var(--space-2) var(--space-3);
        background: var(--color-surface);
        border: 1px solid var(--color-border);
        border-radius: var(--radius-sm);
        user-select: none;
        scrollbar-width: thin;
        scrollbar-color: transparent transparent;
        transition: scrollbar-color var(--transition);
    }
    .mini-taskbar-widget:hover,
    .mini-taskbar-widget:focus-within {
        scrollbar-color: var(--color-border) transparent;
    }
    .mini-taskbar-widget::-webkit-scrollbar {
        height: 4px;
    }
    .mini-taskbar-widget::-webkit-scrollbar-button {
        display: none;
        width: 0;
        height: 0;
    }
    .mini-taskbar-widget::-webkit-scrollbar-track {
        background: transparent;
    }
    .mini-taskbar-widget::-webkit-scrollbar-thumb {
        background: transparent;
        border-radius: var(--radius-full);
        transition: background-color var(--transition);
    }
    .mini-taskbar-widget:hover::-webkit-scrollbar-thumb,
    .mini-taskbar-widget:focus-within::-webkit-scrollbar-thumb {
        background: var(--color-border);
    }
    .mini-taskbar-widget::-webkit-scrollbar-thumb:hover {
        background: var(--color-text-faint);
    }
    .mini-col {
        display: flex;
        flex-direction: column;
        gap: 3px;
        padding: 4px 8px;
        background: var(--color-bg);
        border: 1px solid var(--color-border);
        border-radius: var(--radius-sm);
        flex-shrink: 0;
        min-width: 65px;
    }
    .mini-row {
        display: flex;
        align-items: center;
        gap: 5px;
        font-size: 11px;
        line-height: 1.2;
    }
    .mini-dot {
        width: 6px;
        height: 6px;
        border-radius: 9999px;
        flex-shrink: 0;
    }
    .mini-dot.top {
        background: var(--color-primary);
        box-shadow: 0 0 3px
            color-mix(in srgb, var(--color-primary) 60%, transparent);
    }
    .mini-dot.bot {
        background: var(--color-secondary);
        box-shadow: 0 0 3px
            color-mix(in srgb, var(--color-secondary) 60%, transparent);
    }
    .mini-text {
        font-weight: 600;
        white-space: nowrap;
        color: var(--color-text);
        font-size: 11px;
    }
    .mini-empty {
        font-size: 10px;
        color: var(--color-text-muted);
        font-style: italic;
    }

    /* Columns Container & Column Cards */
    .columns-container {
        display: flex;
        flex-direction: column;
        gap: 8px;
    }
    .column-card {
        background: var(--color-surface);
        border: 1px solid var(--color-border);
        border-radius: var(--radius-md);
        padding: 8px 10px;
        display: flex;
        flex-direction: column;
        gap: 6px;
        transition: border-color var(--transition);
    }
    .column-card:hover {
        border-color: color-mix(
            in srgb,
            var(--color-primary) 30%,
            var(--color-border)
        );
    }
    .column-card.swap-source {
        border-color: var(--color-primary);
        box-shadow: 0 0 0 1px var(--color-primary);
    }
    .column-head {
        display: flex;
        justify-content: space-between;
        align-items: center;
        padding-bottom: var(--space-1);
        border-bottom: 1px solid var(--color-divider, rgba(255, 255, 255, 0.05));
    }
    .column-title-group {
        display: flex;
        align-items: center;
        gap: var(--space-2);
        overflow: hidden;
    }
    .column-tag {
        font-size: 11px;
        font-weight: 700;
        text-transform: uppercase;
        letter-spacing: 0.5px;
        color: var(--color-text);
        background: var(--color-bg);
        border: 1px solid var(--color-border);
        padding: 1px 7px;
        border-radius: var(--radius-sm);
        flex-shrink: 0;
    }
    .column-actions {
        display: flex;
        align-items: center;
        gap: var(--space-1);
        flex-shrink: 0;
    }
    .btn-col-action {
        font-size: 11px;
        font-weight: 600;
        padding: 2px 7px;
        background: var(--color-bg);
        border: 1px solid var(--color-border);
        border-radius: var(--radius-sm);
        color: var(--color-text-muted);
        cursor: pointer;
        transition: all var(--transition);
        white-space: nowrap;
    }
    .btn-col-action:hover:not(:disabled) {
        color: var(--color-text);
        border-color: var(--color-text-muted);
    }
    .btn-col-action:disabled {
        opacity: 0.3;
        cursor: not-allowed;
    }
    .btn-col-action.btn-swap {
        color: var(--color-primary);
        border-color: color-mix(in srgb, var(--color-primary) 40%, transparent);
        background: color-mix(
            in srgb,
            var(--color-primary) 8%,
            var(--color-bg)
        );
    }
    .btn-col-action.btn-swap:hover {
        background: color-mix(
            in srgb,
            var(--color-primary) 18%,
            var(--color-bg)
        );
        border-color: var(--color-primary);
    }
    .btn-col-action.btn-swap.active {
        background: var(--color-primary);
        color: #fff;
        border-color: var(--color-primary);
    }
    .btn-col-action.btn-col-remove:hover:not(:disabled) {
        color: var(--color-error);
        border-color: var(--color-error);
    }

    .row-badge {
        font-size: 10px;
        font-weight: 600;
        text-transform: uppercase;
        letter-spacing: 0.4px;
        padding: 2px 6px;
        border-radius: var(--radius-sm);
        white-space: nowrap;
        flex-shrink: 0;
        user-select: none;
        margin-left: auto;
    }
    .row-badge.top {
        background: color-mix(in srgb, var(--color-primary) 14%, transparent);
        color: var(--color-primary);
        border: 1px solid
            color-mix(in srgb, var(--color-primary) 32%, transparent);
    }
    .row-badge.bottom {
        background: color-mix(in srgb, var(--color-secondary) 14%, transparent);
        color: var(--color-secondary);
        border: 1px solid
            color-mix(in srgb, var(--color-secondary) 32%, transparent);
    }

    .metric-row {
        display: flex;
        align-items: center;
        gap: var(--space-2);
        padding: 5px 8px;
        background: var(--color-bg);
        border: 1px solid var(--color-border);
        border-radius: var(--radius-sm);
        cursor: grab;
        transition:
            opacity 0.15s,
            border-color 0.15s,
            background 0.15s;
    }
    .metric-row:active {
        cursor: grabbing;
    }
    .metric-row.dragging {
        opacity: 0.4;
    }
    .metric-row.drag-over {
        border-color: var(--color-primary);
        background: color-mix(
            in srgb,
            var(--color-primary) 15%,
            var(--color-bg)
        );
    }
    .col-slot.empty-slot {
        display: flex;
        align-items: center;
        gap: var(--space-2);
        padding: var(--space-2) var(--space-3);
        border: 1px dashed var(--color-border);
        border-radius: var(--radius-sm);
        opacity: 0.6;
        cursor: default;
        justify-content: center;
        background: transparent;
    }
    .empty-slot-text {
        font-size: var(--text-xs);
        color: var(--color-text-muted);
        font-style: italic;
    }
    .pair-select {
        color-scheme: dark;
        font-size: var(--text-xs);
        padding: 3px 8px;
        background: var(--color-surface-2);
        color: var(--color-text);
        border: 1px solid var(--color-border);
        border-radius: var(--radius-sm);
        cursor: pointer;
        transition: border-color var(--transition);
        outline: none;
    }
    .pair-select:hover,
    .pair-select:focus-visible {
        border-color: var(--color-primary);
    }
    .pair-select option {
        background-color: var(--color-surface-2);
        color: var(--color-text);
    }

    .drag-handle {
        font-size: 14px;
        color: var(--color-text-muted);
        cursor: grab;
        flex-shrink: 0;
        line-height: 1;
        user-select: none;
    }
    .metric-idx {
        font-size: var(--text-xs);
        color: var(--color-text-muted);
        min-width: 20px;
        flex-shrink: 0;
    }
    .metric-name {
        flex: 1;
        font-size: var(--text-sm);
        font-weight: 500;
        overflow: hidden;
        text-overflow: ellipsis;
        white-space: nowrap;
    }
    .metric-actions {
        display: flex;
        gap: var(--space-1);
    }

    .btn-icon {
        background: var(--color-surface-2);
        border: 1px solid var(--color-border);
        border-radius: var(--radius-sm);
        padding: 2px 6px;
        cursor: pointer;
        font-size: 11px;
        color: var(--color-text-muted);
        transition: all var(--transition);
    }
    .btn-icon:hover:not(:disabled) {
        color: var(--color-text);
        border-color: var(--color-text-muted);
    }
    .btn-icon:disabled {
        opacity: 0.3;
        cursor: not-allowed;
    }
    .btn-remove:hover:not(:disabled) {
        color: var(--color-error);
        border-color: var(--color-error);
    }

    .add-row {
        display: flex;
        align-items: center;
        gap: var(--space-2);
        margin-top: var(--space-3);
    }
    .add-label {
        font-size: var(--text-sm);
        color: var(--color-text-muted);
        white-space: nowrap;
    }
    .add-select {
        flex: 1;
        padding: var(--space-1) var(--space-2);
        border-radius: var(--radius-sm);
        border: 1px solid var(--color-border);
        background: var(--color-surface-2);
        color: var(--color-text);
        font-size: var(--text-sm);
        color-scheme: dark;
        cursor: pointer;
        transition: border-color var(--transition);
        outline: none;
    }
    .add-select:hover,
    .add-select:focus-visible {
        border-color: var(--color-primary);
    }
    .add-select option {
        background-color: var(--color-surface-2);
        color: var(--color-text);
    }
    .empty {
        font-size: var(--text-sm);
        color: var(--color-text-muted);
        text-align: center;
        padding: var(--space-4);
    }
    .footer-actions {
        margin-top: var(--space-4);
        padding-top: var(--space-3);
        border-top: 1px solid var(--color-divider, rgba(255, 255, 255, 0.08));
    }
    .reset-btn {
        padding: var(--space-1) var(--space-3);
        border-radius: var(--radius-md);
        font-size: var(--text-sm);
        color: var(--color-text-muted);
        border: 1px solid var(--color-border);
        background: transparent;
        cursor: pointer;
        transition: all var(--transition);
    }
    .reset-btn:hover {
        color: var(--color-text);
        border-color: var(--color-text-muted);
    }
    .reset-btn:disabled {
        opacity: 0.5;
        cursor: not-allowed;
    }

    @media (max-width: 600px) {
        .preset-tiles {
            grid-template-columns: repeat(2, 1fr);
        }
    }
</style>
