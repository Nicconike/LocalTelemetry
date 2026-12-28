<script lang="ts">
    import { onMount } from "svelte";
    import {
        settings,
        systemInfo,
        discoveredGames,
        runningProcesses,
    } from "../../lib/store.ts";
    import {
        requestDiscoveredGames,
        requestRunningProcesses,
        browseOsdExe,
        browseOsdGameFolder,
        requestInstalledFonts,
        browseOsdFont,
        onMessage,
    } from "../../lib/bridge.ts";
    import Toggle from "../ui/Toggle.svelte";
    import Slider from "../ui/Slider.svelte";
    import Select from "../ui/Select.svelte";
    import SectionCard from "../ui/SectionCard.svelte";

    let isLaptop = $derived(
        ($systemInfo?.systemType ?? "").toLowerCase().includes("laptop") ||
            !!$systemInfo?.batteryDeviceName,
    );
    let isDesktop = $derived(!!$systemInfo?.systemType && !isLaptop);

    const presetOptions = [
        { value: "minimal", label: "Minimal FPS (Casual)" },
        { value: "compact", label: "Compact Gaming (Default)" },
        { value: "esports", label: "Competitive / Esports" },
        { value: "thermals", label: "Thermals & Fans" },
        { value: "laptop", label: "Laptop / Battery" },
        { value: "enthusiast", label: "Enthusiast" },
        { value: "benchmark", label: "Benchmark / Frame Pacing" },
        { value: "custom", label: "Custom", disabled: true },
    ];

    let availablePresetOptions = $derived(
        isDesktop
            ? presetOptions.filter((p) => p.value !== "laptop")
            : presetOptions,
    );

    const refreshOptions = [
        { value: 1000, label: "1s (1 Hz)" },
        { value: 2000, label: "2s (0.5 Hz)" },
        { value: 5000, label: "5s (0.2 Hz)" },
    ];

    const clockFormatOptions = [
        { value: "system", label: "Windows Default" },
        { value: "24h", label: "24-Hour (14:30)" },
        { value: "12h", label: "12-Hour (2:30 PM)" },
    ];

    const cornerOptions = [
        { value: "top-left", label: "Top Left" },
        { value: "top-center", label: "Top Center" },
        { value: "top-right", label: "Top Right" },
        { value: "bottom-left", label: "Bottom Left" },
        { value: "bottom-center", label: "Bottom Center" },
        { value: "bottom-right", label: "Bottom Right" },
    ];

    const layoutOptions = [
        { value: "vertical", label: "Vertical" },
        { value: "horizontal", label: "Horizontal" },
        { value: "compact-grid", label: "Compact 2-Column Grid" },
    ];

    const defaultFontFamilies = [
        "Segoe UI",
        "Consolas",
        "Cascadia Mono",
        "Bahnschrift",
        "Tahoma",
        "Verdana",
        "Calibri",
        "Arial",
    ];
    let installedFonts = $state<string[]>([]);
    let fontOptions = $derived.by(() => {
        const list =
            installedFonts.length > 0 ? installedFonts : defaultFontFamilies;
        const cur = $settings?.gamingOsd?.fontFamily;
        const merged = cur && !list.includes(cur) ? [cur, ...list] : list;
        return merged.map((name) => ({
            value: name,
            label: name === "Consolas" ? "Consolas (Monospace)" : name,
        }));
    });

    function registerCustomFontFace(fontFamily: string, base64: string) {
        if (
            typeof FontFace === "undefined" ||
            !document?.fonts ||
            !fontFamily ||
            !base64
        ) {
            return;
        }
        try {
            const binary = atob(base64);
            const bytes = new Uint8Array(binary.length);
            for (let i = 0; i < binary.length; i++) {
                bytes[i] = binary.charCodeAt(i);
            }
            const face = new FontFace(fontFamily, bytes);
            void face.load().then((loaded) => {
                document.fonts.add(loaded);
            });
        } catch (err) {
            console.debug("Skipping custom font preview registration:", fontFamily, err);
        }
    }

    let showAllTargetProcesses = $state(false);

    let targetProcessOptions = $derived.by(() => {
        const opts = [{ value: "", label: "Auto (Active Game Only)" }];
        const seen = new Set<string>();
        const cur = $settings?.gamingOsd?.targetProcessName ?? "";
        if (cur) {
            seen.add(cur.toLowerCase());
            opts.push({ value: cur, label: `${cur}.exe` });
        }
        const gameNames = new Set(
            ($discoveredGames ?? []).map((g) => g.processName.toLowerCase()),
        );
        for (const inc of $settings?.gamingOsd?.includedProcesses ?? []) {
            gameNames.add(inc.replace(/\.exe$/i, "").toLowerCase());
        }
        for (const p of $runningProcesses ?? []) {
            const procName =
                typeof p === "string"
                    ? p
                    : (p as { processName?: string })?.processName;
            if (!procName) continue;
            const key = procName.toLowerCase();
            if (!showAllTargetProcesses && !gameNames.has(key)) continue;
            if (!seen.has(key)) {
                seen.add(key);
                const title =
                    typeof p === "string"
                        ? ""
                        : (p as { title?: string })?.title;
                opts.push({
                    value: procName,
                    label: title
                        ? `${procName}.exe - ${title}`
                        : `${procName}.exe`,
                });
            }
        }
        return opts;
    });

    type OsdTab = "general" | "appearance" | "metrics" | "games";
    type HotkeyField =
        | "toggleHotkey"
        | "cyclePresetHotkey"
        | "resetStatsHotkey";

    let activeTab = $state<OsdTab>("general");
    let recordingField = $state<HotkeyField | null>(null);
    let gameSearch = $state("");
    let showProcessPicker = $state(false);
    let pickerTarget = $state<"include" | "exclude">("include");
    let processSearch = $state("");

    let filteredDiscovered = $derived(
        ($discoveredGames ?? []).filter((g) => {
            const q = gameSearch.trim().toLowerCase();
            if (!q) return true;
            return (
                g.displayName.toLowerCase().includes(q) ||
                g.processName.toLowerCase().includes(q) ||
                g.source.toLowerCase().includes(q)
            );
        }),
    );

    let filteredProcesses = $derived(
        ($runningProcesses ?? []).filter((p) =>
            p.toLowerCase().includes(processSearch.trim().toLowerCase()),
        ),
    );

    function getBrandColor(key: string, fallback: string): string {
        return (
            $settings?.gamingOsd?.groupColors?.[key] ||
            $settings?.overlay?.groupColors?.[key] ||
            fallback
        );
    }

    function setOsdGroupColor(key: string, hex: string) {
        settings.update((s) => {
            if (!s?.gamingOsd) return s;
            return {
                ...s,
                gamingOsd: {
                    ...s.gamingOsd,
                    groupColors: {
                        ...(s.gamingOsd.groupColors ?? {}),
                        [key]: hex,
                    },
                },
            };
        });
    }

    function resetOsdGroupColors() {
        settings.update((s) => {
            if (!s?.gamingOsd) return s;
            return {
                ...s,
                gamingOsd: {
                    ...s.gamingOsd,
                    groupColors: {},
                },
            };
        });
    }

    // Sample items matching GamingOsdWindow.BuildItems 1:1 (one row per hardware device, separate FPS rows at bottom)
    let previewItems = $derived.by(() => {
        const osd = $settings?.gamingOsd;
        if (!osd) return [];
        const items: {
            label: string;
            value: string;
            color: string;
            pct?: number;
        }[] = [];
        const useThresh = osd.useThresholdColors ?? true;
        const valColor = osd.valueColor || "#e2e8f0";
        const gpuColor = getBrandColor("gpu", "#76B900");
        const cpuColor = getBrandColor("cpu", "#0068B5");
        const ramColor = getBrandColor("ram", "#fbbf24");
        const netColor = getBrandColor("network", "#38bdf8");
        const batColor = getBrandColor("battery", "#34d399");
        const fpsColor = getBrandColor("fps", "#4ade80");

        if (
            osd.showCpuUsage ||
            osd.showCpuTemp ||
            osd.showCpuClock ||
            osd.showCpuPower ||
            osd.showCpuFan
        ) {
            const parts: string[] = [];
            if (osd.showCpuUsage) parts.push("28%");
            if (osd.showCpuTemp) parts.push("78°C");
            if (osd.showCpuClock) parts.push("4.65GHz");
            if (osd.showCpuPower) parts.push("48W");
            if (osd.showCpuFan) parts.push("1800RPM");
            if (osd.showLimitIndicators) parts.push("PWR");
            items.push({
                label: osd.showHardwareNames ? "i7-14700HX" : "CPU",
                value: parts.join("  "),
                color: cpuColor,
                pct: osd.showCpuUsage ? 28 : undefined,
            });
        }

        if (
            osd.showGpuUsage ||
            osd.showGpuTemp ||
            osd.showGpuClock ||
            osd.showGpuMemClock ||
            osd.showGpuPower ||
            osd.showVram ||
            osd.showVramPct ||
            osd.showGpuFan ||
            osd.showGpuFanPct
        ) {
            const parts: string[] = [];
            if (osd.showGpuUsage) parts.push("63%");
            if (osd.showGpuTemp) parts.push("74°C");
            if (osd.showGpuClock) parts.push("2490MHz");
            if (osd.showGpuMemClock) parts.push("7000MHz");
            if (osd.showGpuPower) parts.push("95W");
            if (osd.showVram && osd.showVramPct) {
                parts.push("4.0GB / 50%");
            } else if (osd.showVram) {
                parts.push("4.0GB");
            } else if (osd.showVramPct) {
                parts.push("50%");
            }
            if (osd.showGpuFan) parts.push("1450RPM");
            if (osd.showGpuFanPct) parts.push("58%");
            if (osd.showLimitIndicators) parts.push("PWR");
            items.push({
                label: osd.showHardwareNames ? "RTX 5060" : "GPU",
                value: parts.join("  "),
                color: gpuColor,
                pct: osd.showGpuUsage ? 63 : undefined,
            });
        }

        if (osd.showRamUsed || osd.showRamPct) {
            const ramText =
                osd.showRamUsed && osd.showRamPct
                    ? "16.4GB  51%"
                    : osd.showRamUsed
                      ? "16.4GB"
                      : "51%";
            items.push({
                label: osd.showHardwareNames ? "DDR5" : "RAM",
                value: ramText,
                color: ramColor,
                pct: osd.showRamPct ? 51 : undefined,
            });
        }

        if (osd.showCommitUsed) {
            items.push({
                label: "COMMIT",
                value: "19.2GB",
                color: ramColor,
                pct: 48,
            });
        }

        if (osd.showDiskIo || osd.showDiskTemp) {
            const diskParts: string[] = [];
            if (osd.showDiskIo) diskParts.push("R 145 / W 12 MB/s");
            if (osd.showDiskTemp) diskParts.push("44°C");
            items.push({
                label: "DISK",
                value: diskParts.join("  "),
                color: "#a78bfa",
            });
        }

        if (osd.showNetDown || osd.showNetUp) {
            const netParts: string[] = [];
            if (osd.showNetDown) netParts.push("↓ 1.2 MB/s");
            if (osd.showNetUp) netParts.push("↑ 180 KB/s");
            items.push({
                label: "NET",
                value: netParts.join("  "),
                color: netColor,
            });
        }

        if (osd.showBatteryPct || osd.showBatteryPower) {
            const batParts: string[] = [];
            if (osd.showBatteryPct) batParts.push("86%");
            if (osd.showBatteryPower) batParts.push("24.5 W");
            items.push({
                label: "BAT",
                value: batParts.join("  "),
                color: batColor,
                pct: osd.showBatteryPct ? 86 : undefined,
            });
        }

        if (osd.showTargetProcess) {
            items.push({
                label: "APP",
                value: osd.targetProcessName || "cs2",
                color: valColor,
            });
        }

        if (osd.showSystemClock) {
            const now = new Date();
            let timeStr: string;
            if (osd.clockFormat === "24h") {
                timeStr = now.toLocaleTimeString("en-GB", {
                    hour: "2-digit",
                    minute: "2-digit",
                    hour12: false,
                });
            } else if (osd.clockFormat === "12h") {
                timeStr = now.toLocaleTimeString("en-US", {
                    hour: "numeric",
                    minute: "2-digit",
                    hour12: true,
                });
            } else {
                timeStr = now.toLocaleTimeString([], {
                    hour: "numeric",
                    minute: "2-digit",
                });
            }
            items.push({
                label: "TIME",
                value: timeStr,
                color: valColor,
            });
        }

        if (osd.showPresentMode) {
            items.push({
                label: "API",
                value: "D3D11",
                color: useThresh ? "#94a3b8" : valColor,
            });
        }

        if (osd.showFrameTimeMs) {
            items.push({
                label: "FRAME",
                value: "4.2 ms",
                color: valColor,
            });
        }

        if (osd.showMinFps) {
            items.push({
                label: "MIN FPS",
                value: "142",
                color: useThresh ? "#93c5fd" : valColor,
            });
        }

        if (osd.showAvgFps) {
            items.push({
                label: "AVG FPS",
                value: "224",
                color: useThresh ? "#93c5fd" : valColor,
            });
        }

        if (osd.showMaxFps) {
            items.push({
                label: "MAX FPS",
                value: "289",
                color: useThresh ? "#93c5fd" : valColor,
            });
        }

        if (osd.showOnePercentLow) {
            items.push({
                label: "1% LOW",
                value: "172",
                color: useThresh ? "#93c5fd" : valColor,
            });
        }

        if (osd.showZeroPointOnePercentLow) {
            items.push({
                label: "0.1% LOW",
                value: "138",
                color: useThresh ? "#a5b4fc" : valColor,
            });
        }

        if (osd.showFps) {
            items.push({
                label: "FPS",
                value: "238",
                color: fpsColor,
            });
        }

        return items;
    });

    let previewAlign = $derived.by(() => {
        const c = $settings?.gamingOsd?.corner ?? "top-left";
        return {
            justify: c.endsWith("center")
                ? "center"
                : c.endsWith("right")
                  ? "flex-end"
                  : "flex-start",
            align: c.startsWith("bottom") ? "flex-end" : "flex-start",
        };
    });

    onMount(() => {
        const unsubExe = onMessage("browsedOsdExe", (payload) => {
            const p = payload as {
                processName?: string;
                target?: "include" | "exclude";
            } | null;
            if (p?.processName) {
                addProcess(
                    p.target === "exclude"
                        ? "excludedProcesses"
                        : "includedProcesses",
                    p.processName,
                );
            }
        });
        const unsubFolder = onMessage("browsedOsdGameFolder", (payload) => {
            const p = payload as { folderPath?: string } | null;
            if (p?.folderPath) {
                addCustomFolder(p.folderPath);
            }
        });
        const unsubFonts = onMessage("installedFonts", (payload) => {
            if (Array.isArray(payload)) {
                installedFonts = payload.filter(
                    (f): f is string => typeof f === "string" && f.length > 0,
                );
            }
        });
        const unsubImportedFont = onMessage("osdFontImported", (payload) => {
            const p = payload as {
                fontFamily?: string;
                customFontPath?: string;
                fontDataBase64?: string;
            } | null;
            if (p?.fontFamily && p?.customFontPath) {
                if (p.fontDataBase64) {
                    registerCustomFontFace(p.fontFamily, p.fontDataBase64);
                }
                settings.update((s) => {
                    if (!s?.gamingOsd) return s;
                    return {
                        ...s,
                        gamingOsd: {
                            ...s.gamingOsd,
                            fontFamily: p.fontFamily!,
                            customFontPath: p.customFontPath!,
                        },
                    };
                });
            }
        });
        const unsubCustomFontData = onMessage(
            "osdCustomFontData",
            (payload) => {
                const p = payload as {
                    fontFamily?: string;
                    fontDataBase64?: string;
                } | null;
                if (p?.fontFamily && p?.fontDataBase64) {
                    registerCustomFontFace(p.fontFamily, p.fontDataBase64);
                }
            },
        );
        requestInstalledFonts();
        return () => {
            unsubExe();
            unsubFolder();
            unsubFonts();
            unsubImportedFont();
            unsubCustomFontData();
        };
    });

    function addCustomFolder(folderPath: string) {
        const clean = folderPath.trim();
        if (!clean) return;
        let nextFolders: string[] = [];
        settings.update((s) => {
            if (!s?.gamingOsd) return s;
            const list = s.gamingOsd.customGameFolders ?? [];
            if (list.some((f) => f.toLowerCase() === clean.toLowerCase())) {
                nextFolders = list;
                return s;
            }
            nextFolders = [...list, clean];
            return {
                ...s,
                gamingOsd: {
                    ...s.gamingOsd,
                    customGameFolders: nextFolders,
                },
            };
        });
        requestDiscoveredGames(nextFolders);
    }

    function removeCustomFolder(folderPath: string) {
        let nextFolders: string[] = [];
        settings.update((s) => {
            if (!s?.gamingOsd) return s;
            nextFolders = (s.gamingOsd.customGameFolders ?? []).filter(
                (f) => f !== folderPath,
            );
            return {
                ...s,
                gamingOsd: {
                    ...s.gamingOsd,
                    customGameFolders: nextFolders,
                },
            };
        });
        requestDiscoveredGames(nextFolders);
    }

    function applyPreset(preset: string) {
        settings.update((s) => {
            if (!s?.gamingOsd) return s;
            const osd = { ...s.gamingOsd, preset: preset as any };
            if (preset === "minimal") {
                Object.assign(osd, {
                    layout: "horizontal",
                    showFps: true,
                    showOnePercentLow: false,
                    showZeroPointOnePercentLow: false,
                    showMinFps: false,
                    showAvgFps: false,
                    showMaxFps: false,
                    showPresentMode: false,
                    showFrameTimeMs: false,
                    showFrameTimeGraph: false,
                    showInlineBars: false,
                    showGpuUsage: false,
                    showGpuTemp: false,
                    showGpuClock: false,
                    showGpuPower: false,
                    showVram: false,
                    showCpuUsage: false,
                    showCpuTemp: false,
                    showCpuClock: false,
                    showCpuPower: false,
                    showRamUsed: false,
                    showRamPct: false,
                    showNetDown: false,
                    showNetUp: false,
                    showBatteryPct: false,
                    showBatteryPower: false,
                    showSystemClock: false,
                });
            } else if (preset === "compact") {
                Object.assign(osd, {
                    layout: "vertical",
                    showFps: true,
                    showOnePercentLow: false,
                    showZeroPointOnePercentLow: false,
                    showMinFps: false,
                    showAvgFps: false,
                    showMaxFps: false,
                    showPresentMode: false,
                    showFrameTimeMs: false,
                    showFrameTimeGraph: false,
                    showInlineBars: false,
                    graphHeightPx: 32,
                    showGpuUsage: true,
                    showGpuTemp: true,
                    showGpuClock: false,
                    showGpuPower: true,
                    showVram: false,
                    showCpuUsage: true,
                    showCpuTemp: true,
                    showCpuClock: false,
                    showCpuPower: true,
                    showRamUsed: true,
                    showRamPct: true,
                    showNetDown: false,
                    showNetUp: false,
                    showBatteryPct: false,
                    showBatteryPower: false,
                    showSystemClock: false,
                });
            } else if (preset === "esports") {
                Object.assign(osd, {
                    layout: "vertical",
                    showFps: true,
                    showOnePercentLow: true,
                    showZeroPointOnePercentLow: false,
                    showMinFps: false,
                    showAvgFps: false,
                    showMaxFps: false,
                    showPresentMode: false,
                    showFrameTimeMs: true,
                    showFrameTimeGraph: false,
                    showInlineBars: false,
                    showGpuUsage: false,
                    showGpuTemp: true,
                    showGpuClock: false,
                    showGpuPower: false,
                    showVram: false,
                    showVramPct: false,
                    showGpuFan: false,
                    showCpuUsage: false,
                    showCpuTemp: true,
                    showCpuClock: false,
                    showCpuPower: false,
                    showCpuFan: false,
                    showRamUsed: false,
                    showRamPct: false,
                    showNetDown: false,
                    showNetUp: false,
                    showBatteryPct: false,
                    showBatteryPower: false,
                    showSystemClock: false,
                    showLimitIndicators: false,
                });
            } else if (preset === "thermals") {
                Object.assign(osd, {
                    layout: "vertical",
                    showFps: true,
                    showOnePercentLow: false,
                    showZeroPointOnePercentLow: false,
                    showMinFps: false,
                    showAvgFps: false,
                    showMaxFps: false,
                    showPresentMode: false,
                    showFrameTimeMs: false,
                    showFrameTimeGraph: false,
                    showInlineBars: false,
                    showGpuUsage: true,
                    showGpuTemp: true,
                    showGpuClock: false,
                    showGpuPower: true,
                    showVram: false,
                    showVramPct: false,
                    showGpuFan: true,
                    showCpuUsage: true,
                    showCpuTemp: true,
                    showCpuClock: false,
                    showCpuPower: true,
                    showCpuFan: true,
                    showRamUsed: false,
                    showRamPct: false,
                    showNetDown: false,
                    showNetUp: false,
                    showBatteryPct: false,
                    showBatteryPower: false,
                    showSystemClock: false,
                    showLimitIndicators: true,
                });
            } else if (preset === "laptop") {
                Object.assign(osd, {
                    layout: "vertical",
                    showFps: true,
                    showOnePercentLow: false,
                    showZeroPointOnePercentLow: false,
                    showMinFps: false,
                    showAvgFps: false,
                    showMaxFps: false,
                    showPresentMode: false,
                    showFrameTimeMs: false,
                    showFrameTimeGraph: false,
                    showInlineBars: false,
                    showGpuUsage: true,
                    showGpuTemp: true,
                    showGpuClock: false,
                    showGpuPower: true,
                    showVram: false,
                    showVramPct: false,
                    showGpuFan: false,
                    showCpuUsage: true,
                    showCpuTemp: true,
                    showCpuClock: false,
                    showCpuPower: true,
                    showCpuFan: false,
                    showRamUsed: true,
                    showRamPct: true,
                    showNetDown: false,
                    showNetUp: false,
                    showBatteryPct: true,
                    showBatteryPower: true,
                    showSystemClock: true,
                    showLimitIndicators: false,
                });
            } else if (preset === "enthusiast") {
                Object.assign(osd, {
                    layout: "vertical",
                    showFps: true,
                    showOnePercentLow: true,
                    showZeroPointOnePercentLow: false,
                    showMinFps: false,
                    showAvgFps: false,
                    showMaxFps: false,
                    showPresentMode: false,
                    showFrameTimeMs: true,
                    showFrameTimeGraph: false,
                    showGpuUsage: true,
                    showGpuTemp: true,
                    showGpuClock: true,
                    showGpuPower: true,
                    showVram: true,
                    showVramPct: false,
                    showGpuFan: false,
                    showCpuUsage: true,
                    showCpuTemp: true,
                    showCpuClock: true,
                    showCpuPower: true,
                    showCpuFan: false,
                    showRamUsed: true,
                    showRamPct: true,
                    showNetDown: false,
                    showNetUp: false,
                    showBatteryPct: false,
                    showBatteryPower: false,
                    showSystemClock: false,
                    showLimitIndicators: true,
                });
            } else if (preset === "benchmark") {
                Object.assign(osd, {
                    layout: "vertical",
                    showFps: true,
                    showOnePercentLow: true,
                    showZeroPointOnePercentLow: true,
                    showMinFps: true,
                    showAvgFps: true,
                    showMaxFps: true,
                    showPresentMode: true,
                    showFrameTimeMs: true,
                    showFrameTimeGraph: true,
                    graphHeightPx: 48,
                    showGpuUsage: true,
                    showGpuTemp: true,
                    showGpuClock: false,
                    showGpuPower: true,
                    showVram: false,
                    showCpuUsage: true,
                    showCpuTemp: true,
                    showCpuClock: false,
                    showCpuPower: true,
                    showRamUsed: false,
                    showRamPct: false,
                    showNetDown: false,
                    showNetUp: false,
                    showSystemClock: false,
                });
            }
            return { ...s, gamingOsd: osd };
        });
    }

    function handleHotkeyKeyDown(field: HotkeyField, e: KeyboardEvent) {
        if (recordingField !== field) return;
        e.preventDefault();
        e.stopPropagation();

        if (e.key === "Escape") {
            recordingField = null;
            return;
        }

        const modifiers: string[] = [];
        if (e.ctrlKey) modifiers.push("Ctrl");
        if (e.shiftKey) modifiers.push("Shift");
        if (e.altKey) modifiers.push("Alt");

        const ignoreKeys = ["Control", "Shift", "Alt", "Meta"];
        if (modifiers.length === 0 || ignoreKeys.includes(e.key)) {
            return;
        }

        const keyLabel = e.key.length === 1 ? e.key.toUpperCase() : e.key;
        const combo = `${modifiers.join("+")}+${keyLabel}`;

        settings.update((s) => {
            if (!s?.gamingOsd) return s;
            return { ...s, gamingOsd: { ...s.gamingOsd, [field]: combo } };
        });
        recordingField = null;
    }

    function resetHotkey(field: HotkeyField, defaultVal: string) {
        settings.update((s) => {
            if (!s?.gamingOsd) return s;
            return { ...s, gamingOsd: { ...s.gamingOsd, [field]: defaultVal } };
        });
    }

    function addProcess(
        listKey: "includedProcesses" | "excludedProcesses",
        raw: string,
    ) {
        const clean = raw.trim().replace(/\.exe$/i, "");
        if (!clean) return;
        settings.update((s) => {
            if (!s?.gamingOsd) return s;
            const list = s.gamingOsd[listKey] ?? [];
            if (list.some((p) => p.toLowerCase() === clean.toLowerCase()))
                return s;
            return {
                ...s,
                gamingOsd: { ...s.gamingOsd, [listKey]: [...list, clean] },
            };
        });
    }

    function removeProcess(
        listKey: "includedProcesses" | "excludedProcesses",
        proc: string,
    ) {
        settings.update((s) => {
            if (!s?.gamingOsd) return s;
            const list = (s.gamingOsd[listKey] ?? []).filter((p) => p !== proc);
            return { ...s, gamingOsd: { ...s.gamingOsd, [listKey]: list } };
        });
    }

    function openPicker(target: "include" | "exclude") {
        pickerTarget = target;
        processSearch = "";
        showProcessPicker = true;
        requestRunningProcesses();
    }

    function pickProcess(proc: string) {
        addProcess(
            pickerTarget === "exclude"
                ? "excludedProcesses"
                : "includedProcesses",
            proc,
        );
        showProcessPicker = false;
    }

    function isExcluded(proc: string): boolean {
        return ($settings?.gamingOsd?.excludedProcesses ?? []).some(
            (p) => p.toLowerCase() === proc.toLowerCase(),
        );
    }

    function toggleDiscoveredExclude(proc: string) {
        if (isExcluded(proc)) {
            removeProcess("excludedProcesses", proc);
        } else {
            addProcess("excludedProcesses", proc);
        }
    }
</script>

{#if $settings?.gamingOsd}
    <div class="page">
        <h2>On-Screen Display (OSD)</h2>

        <SectionCard title="Status &amp; Live Preview">
            <Toggle
                bind:checked={$settings.gamingOsd.enabled}
                label="Enable On-Screen Display (OSD)"
                description="Show real-time FPS, frame pacing, and hardware telemetry over active games."
            />

            {#if $settings.gamingOsd.enabled}
                <div
                    class="preview-stage"
                    aria-label="OSD Live Preview"
                    style:justify-content={previewAlign.justify}
                    style:align-items={previewAlign.align}
                >
                    <div
                        class="osd-preview-card"
                        class:horizontal={$settings.gamingOsd.layout ===
                            "horizontal"}
                        class:grid={$settings.gamingOsd.layout ===
                            "compact-grid"}
                        style:font-family={$settings.gamingOsd.fontFamily}
                        style:font-size="{(
                            $settings.gamingOsd.fontSizePt *
                            $settings.gamingOsd.scale
                        ).toFixed(1)}pt"
                        style:font-weight={$settings.gamingOsd.fontBold
                            ? "700"
                            : "400"}
                        style:background="color-mix(in srgb, {$settings
                            .gamingOsd.backgroundColor}
                        {Math.round(
                            $settings.gamingOsd.backgroundOpacity * 100,
                        )}%, transparent)"
                        style:border="1px solid rgba(255,255,255,{$settings
                            .gamingOsd.borderOpacity})"
                        style:border-radius="{Math.round(
                            $settings.gamingOsd.cornerRadiusPx *
                                $settings.gamingOsd.scale,
                        )}px"
                        style:padding="{Math.round(
                            $settings.gamingOsd.paddingPx *
                                0.75 *
                                $settings.gamingOsd.scale,
                        )}px {Math.round(
                            $settings.gamingOsd.paddingPx *
                                $settings.gamingOsd.scale,
                        )}px"
                        style:margin="{Math.round(
                            $settings.gamingOsd.offsetY * 0.35,
                        )}px {Math.round($settings.gamingOsd.offsetX * 0.35)}px"
                        style:text-shadow={$settings.gamingOsd.textShadow
                            ? "1px 1px 1px rgba(0,0,0,0.9)"
                            : "none"}
                    >
                        {#each previewItems as item}
                            <div class="pv-item">
                                <span
                                    style:color={$settings.gamingOsd.labelColor}
                                >
                                    {item.label}
                                </span>
                                <span class="pv-val-wrap">
                                    <span
                                        class="pv-val"
                                        style:color={item.color}
                                    >
                                        {item.value}
                                    </span>
                                    {#if $settings.gamingOsd.showInlineBars && item.pct !== undefined && $settings.gamingOsd.layout !== "horizontal"}
                                        <span class="pv-bar">
                                            <span
                                                class="pv-bar-fill"
                                                style:width="{item.pct}%"
                                                style:background={item.color}
                                            ></span>
                                        </span>
                                    {/if}
                                </span>
                            </div>
                        {/each}

                        {#if $settings.gamingOsd.showFrameTimeGraph}
                            <svg
                                class="pv-graph"
                                viewBox="0 0 120 28"
                                style:height="{Math.max(
                                    18,
                                    Math.round(
                                        $settings.gamingOsd.graphHeightPx *
                                            $settings.gamingOsd.scale,
                                    ),
                                )}px"
                                preserveAspectRatio="none"
                                aria-hidden="true"
                            >
                                {#if $settings.gamingOsd.showGraphBackground !== false}
                                    <rect
                                        x="0"
                                        y="0"
                                        width="120"
                                        height="28"
                                        fill={$settings.gamingOsd
                                            .graphBackgroundColor ?? "#000000"}
                                        fill-opacity="0.35"
                                        rx="2"
                                    />
                                {/if}
                                <polyline
                                    fill="none"
                                    stroke={$settings.gamingOsd.graphColor ??
                                        "#4ADE80"}
                                    stroke-width="1.6"
                                    points="2,18 12,16 22,19 32,15 42,17 52,11 62,17 72,16 82,18 92,15 102,16 118,15"
                                />
                            </svg>
                        {/if}
                    </div>
                </div>
            {/if}
        </SectionCard>

        {#if $settings.gamingOsd.enabled}
            <div
                class="osd-tabs"
                role="tablist"
                aria-label="OSD Configuration Sections"
            >
                <button
                    type="button"
                    role="tab"
                    class="osd-tab"
                    class:active={activeTab === "general"}
                    onclick={() => (activeTab = "general")}
                >
                    General &amp; Presets
                </button>
                <button
                    type="button"
                    role="tab"
                    class="osd-tab"
                    class:active={activeTab === "appearance"}
                    onclick={() => (activeTab = "appearance")}
                >
                    Appearance &amp; Layout
                </button>
                <button
                    type="button"
                    role="tab"
                    class="osd-tab"
                    class:active={activeTab === "metrics"}
                    onclick={() => (activeTab = "metrics")}
                >
                    Metrics
                </button>
                <button
                    type="button"
                    role="tab"
                    class="osd-tab"
                    class:active={activeTab === "games"}
                    onclick={() => (activeTab = "games")}
                >
                    Games &amp; Hotkeys
                </button>
            </div>

            {#if activeTab === "general"}
                <SectionCard title="Presets &amp; Behavior">
                    <div class="osd-behavior-selects">
                        <Select
                            bind:value={$settings.gamingOsd.preset}
                            label="HUD Preset"
                            options={availablePresetOptions}
                            onchange={(e: Event) =>
                                applyPreset(
                                    (e.currentTarget as HTMLSelectElement)
                                        .value,
                                )}
                        />
                        <Select
                            bind:value={$settings.gamingOsd.refreshIntervalMs}
                            label="OSD Refresh Rate"
                            options={refreshOptions}
                        />
                    </div>
                    <div class="osd-target-row">
                        <Select
                            bind:value={$settings.gamingOsd.targetProcessName}
                            label="Target Process"
                            options={targetProcessOptions}
                            onfocus={() => requestRunningProcesses()}
                        />
                        <div class="osd-target-toggle">
                            <Toggle
                                checked={showAllTargetProcesses}
                                onchange={(e: Event) => {
                                    showAllTargetProcesses = (
                                        e.currentTarget as HTMLInputElement
                                    ).checked;
                                    requestRunningProcesses();
                                }}
                                label="Show all running apps"
                            />
                        </div>
                    </div>
                    <div class="osd-behavior-toggles">
                        <Toggle
                            bind:checked={$settings.gamingOsd.previewOnDesktop}
                            label="Preview OSD on Desktop"
                            description="Show the live OSD over the desktop and non-game apps while customizing."
                        />
                        <Toggle
                            checked={$settings.gamingOsd.hideFromScreenshots ??
                                false}
                            onchange={(e: Event) => {
                                if ($settings.gamingOsd) {
                                    $settings.gamingOsd.hideFromScreenshots = (
                                        e.currentTarget as HTMLInputElement
                                    ).checked;
                                }
                            }}
                            label="Hide OSD from Screenshots &amp; Capture"
                            description="Excludes the OSD from Windows screen captures and pauses the in-game hook on PrintScreen / F12."
                        />
                        <Toggle
                            bind:checked={
                                $settings.gamingOsd
                                    .enableExclusiveFullscreenHook
                            }
                            label="Exclusive Fullscreen Hook"
                            description="Renders the OSD inside legacy Exclusive Fullscreen games (DX9, DX11, DX12, OpenGL, and Vulkan). Only attaches when true Exclusive Fullscreen is active."
                        />
                    </div>
                    {#if $settings.gamingOsd.enableExclusiveFullscreenHook}
                        <div class="hook-warning-note">
                            <strong>Warning:</strong> Injects an unsigned DLL into
                            the game process. Anti-cheat systems (VAC, Vanguard,
                            EAC, BattlEye) may block it or flag your account - use
                            Fullscreen Windowed / Borderless mode for online games
                            instead.
                        </div>
                    {/if}
                </SectionCard>
            {:else if activeTab === "appearance"}
                <SectionCard title="Position &amp; Layout">
                    <Toggle
                        bind:checked={$settings.gamingOsd.showHardwareNames}
                        label="Show Hardware Names"
                        description="Show your GPU, CPU, and RAM model names instead of generic labels."
                    />
                    <div class="osd-behavior-selects">
                        <Select
                            bind:value={$settings.gamingOsd.corner}
                            label="Screen Corner"
                            options={cornerOptions}
                        />
                        <Select
                            bind:value={$settings.gamingOsd.layout}
                            label="HUD Layout"
                            options={layoutOptions}
                        />
                    </div>
                    <Slider
                        bind:value={$settings.gamingOsd.offsetX}
                        label="Horizontal Margin (X)"
                        min={0}
                        max={200}
                        step={2}
                        unit=" px"
                        defaultValue={0}
                    />
                    <Slider
                        bind:value={$settings.gamingOsd.offsetY}
                        label="Vertical Margin (Y)"
                        min={0}
                        max={200}
                        step={2}
                        unit=" px"
                        defaultValue={0}
                    />
                    <Slider
                        value={Math.round($settings.gamingOsd.scale * 100)}
                        label="OSD Scale"
                        min={75}
                        max={175}
                        step={5}
                        unit="%"
                        defaultValue={100}
                        oninput={(e: Event) => {
                            const n = Number(
                                (e.currentTarget as HTMLInputElement).value,
                            );
                            if (!isNaN(n)) {
                                settings.update((s) =>
                                    s?.gamingOsd
                                        ? {
                                              ...s,
                                              gamingOsd: {
                                                  ...s.gamingOsd,
                                                  scale: Number(
                                                      (n / 100).toFixed(2),
                                                  ),
                                              },
                                          }
                                        : s,
                                );
                            }
                        }}
                    />
                    <Slider
                        bind:value={$settings.gamingOsd.paddingPx}
                        label="Card Padding"
                        min={0}
                        max={24}
                        step={1}
                        unit=" px"
                        defaultValue={0}
                    />
                    <Slider
                        bind:value={$settings.gamingOsd.cornerRadiusPx}
                        label="Corner Radius"
                        min={0}
                        max={20}
                        step={1}
                        unit=" px"
                        defaultValue={8}
                    />
                </SectionCard>

                <SectionCard title="Typography &amp; Colors">
                    <div class="font-picker-row">
                        <div class="font-picker-select">
                            <Select
                                value={$settings.gamingOsd.fontFamily ||
                                    "Segoe UI"}
                                onchange={(e: Event) => {
                                    const val = (
                                        e.currentTarget as HTMLSelectElement
                                    ).value;
                                    if ($settings.gamingOsd) {
                                        $settings.gamingOsd.fontFamily = val;
                                        $settings.gamingOsd.customFontPath = "";
                                    }
                                }}
                                label="Font Family"
                                options={fontOptions}
                            />
                        </div>
                        <button
                            type="button"
                            class="action-btn font-browse-btn"
                            onclick={() => browseOsdFont()}
                            title="Import a custom .ttf or .otf font file"
                        >
                            Import .ttf / .otf
                        </button>
                    </div>
                    {#if $settings.gamingOsd.customFontPath}
                        <div class="custom-font-active">
                            <span
                                class="custom-font-badge"
                                title={$settings.gamingOsd.customFontPath}
                            >
                                Custom font: {$settings.gamingOsd.customFontPath
                                    .split(/[\\/]/)
                                    .pop()}
                            </span>
                            <button
                                type="button"
                                class="action-btn subtle"
                                onclick={() => {
                                    if ($settings.gamingOsd) {
                                        $settings.gamingOsd.customFontPath = "";
                                        $settings.gamingOsd.fontFamily =
                                            "Segoe UI";
                                    }
                                }}
                            >
                                Clear
                            </button>
                        </div>
                    {/if}
                    <Slider
                        bind:value={$settings.gamingOsd.fontSizePt}
                        label="Font Size"
                        min={8}
                        max={18}
                        step={0.5}
                        unit=" pt"
                        defaultValue={11}
                    />
                    <Toggle
                        bind:checked={$settings.gamingOsd.fontBold}
                        label="Bold Text"
                    />
                    <Toggle
                        bind:checked={$settings.gamingOsd.textShadow}
                        label="Text Outline / Shadow"
                        description="Keeps text crisp with zero background."
                    />
                    <Toggle
                        bind:checked={$settings.gamingOsd.useThresholdColors}
                        label="Threshold Colors"
                        description="Highlight high temperatures (per CPU/GPU limits) and low FPS."
                    />
                    {#if $settings.gamingOsd.useThresholdColors}
                        <div class="threshold-custom-box">
                            <div class="threshold-fps-row">
                                <Slider
                                    value={$settings.gamingOsd
                                        .fpsWarningThreshold ?? 40}
                                    label="Low FPS Warning"
                                    min={30}
                                    max={60}
                                    step={5}
                                    unit=" FPS"
                                    defaultValue={40}
                                    oninput={(e: Event) => {
                                        const v = Number(
                                            (
                                                e.currentTarget as HTMLInputElement
                                            ).value,
                                        );
                                        if (!isNaN(v)) {
                                            settings.update((s) => {
                                                if (!s?.gamingOsd) return s;
                                                const crit =
                                                    s.gamingOsd
                                                        .fpsCriticalThreshold ??
                                                    30;
                                                return {
                                                    ...s,
                                                    gamingOsd: {
                                                        ...s.gamingOsd,
                                                        fpsWarningThreshold: v,
                                                        fpsCriticalThreshold:
                                                            crit >= v
                                                                ? Math.max(
                                                                      15,
                                                                      v - 5,
                                                                  )
                                                                : crit,
                                                    },
                                                };
                                            });
                                        }
                                    }}
                                />
                                <Slider
                                    value={$settings.gamingOsd
                                        .fpsCriticalThreshold ?? 30}
                                    label="Critical FPS"
                                    min={15}
                                    max={45}
                                    step={5}
                                    unit=" FPS"
                                    defaultValue={30}
                                    oninput={(e: Event) => {
                                        const v = Number(
                                            (
                                                e.currentTarget as HTMLInputElement
                                            ).value,
                                        );
                                        if (!isNaN(v)) {
                                            settings.update((s) => {
                                                if (!s?.gamingOsd) return s;
                                                const warn =
                                                    s.gamingOsd
                                                        .fpsWarningThreshold ??
                                                    40;
                                                return {
                                                    ...s,
                                                    gamingOsd: {
                                                        ...s.gamingOsd,
                                                        fpsCriticalThreshold:
                                                            Math.min(
                                                                v,
                                                                warn - 5,
                                                            ),
                                                    },
                                                };
                                            });
                                        }
                                    }}
                                />
                            </div>
                            <div class="threshold-colors-row">
                                <label class="threshold-color-item">
                                    <span>Healthy FPS</span>
                                    <input
                                        type="color"
                                        bind:value={
                                            $settings.gamingOsd
                                                .thresholdGoodColor
                                        }
                                    />
                                </label>
                                <label class="threshold-color-item">
                                    <span>Warning</span>
                                    <input
                                        type="color"
                                        bind:value={
                                            $settings.gamingOsd
                                                .thresholdWarningColor
                                        }
                                    />
                                </label>
                                <label class="threshold-color-item">
                                    <span>Critical / Hot</span>
                                    <input
                                        type="color"
                                        bind:value={
                                            $settings.gamingOsd
                                                .thresholdCriticalColor
                                        }
                                    />
                                </label>
                                <button
                                    type="button"
                                    class="btn-secondary threshold-reset-btn"
                                    onclick={() => {
                                        if ($settings.gamingOsd) {
                                            $settings.gamingOsd.fpsWarningThreshold = 40;
                                            $settings.gamingOsd.fpsCriticalThreshold = 30;
                                            $settings.gamingOsd.thresholdGoodColor =
                                                "#4ADE80";
                                            $settings.gamingOsd.thresholdWarningColor =
                                                "#FACC15";
                                            $settings.gamingOsd.thresholdCriticalColor =
                                                "#F87171";
                                        }
                                    }}
                                >
                                    Reset
                                </button>
                            </div>
                        </div>
                    {/if}
                    <Toggle
                        bind:checked={$settings.gamingOsd.showInlineBars}
                        label="Inline Usage Bars"
                        description="Show compact percentage bars next to GPU, CPU, RAM, and battery rows."
                    />
                    <Slider
                        value={Math.round(
                            $settings.gamingOsd.backgroundOpacity * 100,
                        )}
                        label="Background Opacity"
                        min={0}
                        max={100}
                        step={5}
                        unit="%"
                        defaultValue={0}
                        oninput={(e: Event) => {
                            const n = Number(
                                (e.currentTarget as HTMLInputElement).value,
                            );
                            if (!isNaN(n)) {
                                settings.update((s) =>
                                    s?.gamingOsd
                                        ? {
                                              ...s,
                                              gamingOsd: {
                                                  ...s.gamingOsd,
                                                  backgroundOpacity: Number(
                                                      (n / 100).toFixed(2),
                                                  ),
                                              },
                                          }
                                        : s,
                                );
                            }
                        }}
                    />
                    <Slider
                        value={Math.round(
                            $settings.gamingOsd.borderOpacity * 100,
                        )}
                        label="Border Opacity"
                        min={0}
                        max={100}
                        step={5}
                        unit="%"
                        defaultValue={0}
                        oninput={(e: Event) => {
                            const n = Number(
                                (e.currentTarget as HTMLInputElement).value,
                            );
                            if (!isNaN(n)) {
                                settings.update((s) =>
                                    s?.gamingOsd
                                        ? {
                                              ...s,
                                              gamingOsd: {
                                                  ...s.gamingOsd,
                                                  borderOpacity: Number(
                                                      (n / 100).toFixed(2),
                                                  ),
                                              },
                                          }
                                        : s,
                                );
                            }
                        }}
                    />
                    <div class="color-row">
                        <label class="color-item">
                            <span>Background</span><input
                                type="color"
                                bind:value={$settings.gamingOsd.backgroundColor}
                            />
                        </label>
                        <label class="color-item">
                            <span>Labels</span><input
                                type="color"
                                bind:value={$settings.gamingOsd.labelColor}
                            />
                        </label>
                        <label class="color-item">
                            <span>Values</span><input
                                type="color"
                                bind:value={$settings.gamingOsd.valueColor}
                            />
                        </label>
                    </div>
                </SectionCard>
                <SectionCard title="Metric Colors">
                    <div class="metric-colors-grid">
                        {#each [{ key: "cpu", label: "CPU", fallback: "#0068B5" }, { key: "gpu", label: "GPU", fallback: "#76B900" }, { key: "ram", label: "RAM", fallback: "#FBBF24" }, { key: "network", label: "Network", fallback: "#38BDF8" }, { key: "battery", label: "Battery", fallback: "#34D399" }, { key: "fps", label: "FPS", fallback: "#4ADE80" }, { key: "frametime", label: "Frame Pacing", fallback: $settings.gamingOsd.valueColor || "#E2E8F0" }] as item (item.key)}
                            {@const hex = getBrandColor(
                                item.key,
                                item.fallback,
                            )}
                            <label
                                class="metric-color-card"
                                style="border-left: 3px solid {hex}"
                            >
                                <div class="metric-color-text">
                                    <span class="metric-color-name">
                                        {item.label}
                                    </span>
                                    <span class="metric-color-hex">
                                        {hex.toUpperCase()}
                                    </span>
                                </div>
                                <input
                                    type="color"
                                    class="metric-color-swatch"
                                    value={hex}
                                    oninput={(e: Event) =>
                                        setOsdGroupColor(
                                            item.key,
                                            (
                                                e.currentTarget as HTMLInputElement
                                            ).value,
                                        )}
                                />
                            </label>
                        {/each}
                        <button
                            type="button"
                            class="metric-color-card metric-colors-reset-card metric-colors-reset-btn"
                            onclick={resetOsdGroupColors}
                        >
                            <span>Reset to Brand Defaults</span>
                        </button>
                    </div>
                </SectionCard>
            {:else if activeTab === "metrics"}
                <SectionCard title="CPU">
                    <div class="metrics-grid">
                        <Toggle
                            bind:checked={$settings.gamingOsd.showCpuUsage}
                            label="CPU Usage (%)"
                        />
                        <Toggle
                            bind:checked={$settings.gamingOsd.showCpuTemp}
                            label="CPU Temperature"
                        />
                        <Toggle
                            bind:checked={$settings.gamingOsd.showCpuClock}
                            label="CPU Clock (GHz)"
                        />
                        <Toggle
                            bind:checked={$settings.gamingOsd.showCpuPower}
                            label="CPU Power Draw (W)"
                        />
                        <Toggle
                            bind:checked={$settings.gamingOsd.showCpuFan}
                            label="CPU Fan Speed"
                        />
                    </div>
                    {#if $settings.gamingOsd.showCpuFan}
                        <div class="metric-section-note">
                            <strong>CPU Fan Speed:</strong> Uses OEM firmware on
                            supported laptops (such as Lenovo WMI); hidden automatically
                            if no CPU fan sensor is exposed.
                        </div>
                    {/if}
                </SectionCard>

                <SectionCard title="GPU">
                    <div class="metrics-grid">
                        <Toggle
                            bind:checked={$settings.gamingOsd.showGpuUsage}
                            label="GPU Usage (%)"
                        />
                        <Toggle
                            bind:checked={$settings.gamingOsd.showGpuTemp}
                            label="GPU Temperature"
                        />
                        <Toggle
                            bind:checked={$settings.gamingOsd.showGpuClock}
                            label="GPU Core Clock (MHz)"
                        />
                        <Toggle
                            checked={$settings.gamingOsd.showGpuMemClock ??
                                false}
                            onchange={(e: Event) => {
                                if ($settings.gamingOsd) {
                                    $settings.gamingOsd.showGpuMemClock = (
                                        e.currentTarget as HTMLInputElement
                                    ).checked;
                                }
                            }}
                            label="GPU Memory Clock (MHz)"
                        />
                        <Toggle
                            bind:checked={$settings.gamingOsd.showGpuPower}
                            label="GPU Power Draw (W)"
                        />
                        <Toggle
                            bind:checked={$settings.gamingOsd.showVram}
                            label="GPU VRAM Used"
                        />
                        <Toggle
                            bind:checked={$settings.gamingOsd.showVramPct}
                            label="GPU VRAM (%)"
                        />
                        <Toggle
                            bind:checked={$settings.gamingOsd.showGpuFan}
                            label="GPU Fan Speed (RPM)"
                        />
                        {#if !isLaptop}
                            <Toggle
                                checked={$settings.gamingOsd.showGpuFanPct ??
                                    false}
                                onchange={(e: Event) => {
                                    if ($settings.gamingOsd) {
                                        $settings.gamingOsd.showGpuFanPct = (
                                            e.currentTarget as HTMLInputElement
                                        ).checked;
                                    }
                                }}
                                label="GPU Fan Speed (%)"
                            />
                        {/if}
                    </div>
                    {#if $settings.gamingOsd.showGpuFan}
                        <div class="metric-section-note">
                            <strong>GPU Fan Speed:</strong> Uses driver telemetry
                            on desktop GPUs or OEM firmware on supported laptops;
                            hidden automatically if no fan sensor is exposed.
                        </div>
                    {/if}
                </SectionCard>

                <SectionCard title="RAM, Network &amp; System">
                    <div class="metrics-grid">
                        <Toggle
                            bind:checked={$settings.gamingOsd.showRamUsed}
                            label="RAM Used (GB)"
                        />
                        <Toggle
                            bind:checked={$settings.gamingOsd.showRamPct}
                            label="RAM Usage (%)"
                        />
                        <Toggle
                            checked={$settings.gamingOsd.showCommitUsed ??
                                false}
                            onchange={(e: Event) => {
                                if ($settings.gamingOsd) {
                                    $settings.gamingOsd.showCommitUsed = (
                                        e.currentTarget as HTMLInputElement
                                    ).checked;
                                }
                            }}
                            label="Commit Charge (GB)"
                        />
                        <Toggle
                            checked={$settings.gamingOsd.showDiskIo ?? false}
                            onchange={(e: Event) => {
                                if ($settings.gamingOsd) {
                                    $settings.gamingOsd.showDiskIo = (
                                        e.currentTarget as HTMLInputElement
                                    ).checked;
                                }
                            }}
                            label="Disk Read / Write (MB/s)"
                        />
                        <Toggle
                            checked={$settings.gamingOsd.showDiskTemp ?? false}
                            onchange={(e: Event) => {
                                if ($settings.gamingOsd) {
                                    $settings.gamingOsd.showDiskTemp = (
                                        e.currentTarget as HTMLInputElement
                                    ).checked;
                                }
                            }}
                            label="Disk Temperature"
                        />
                        <Toggle
                            bind:checked={$settings.gamingOsd.showNetDown}
                            label="Network Download"
                        />
                        <Toggle
                            bind:checked={$settings.gamingOsd.showNetUp}
                            label="Network Upload"
                        />
                        {#if !isDesktop}
                            <Toggle
                                bind:checked={
                                    $settings.gamingOsd.showBatteryPct
                                }
                                label="Battery Level (%)"
                            />
                            <Toggle
                                bind:checked={
                                    $settings.gamingOsd.showBatteryPower
                                }
                                label="Battery Power (W)"
                            />
                        {/if}
                        <Toggle
                            bind:checked={$settings.gamingOsd.showSystemClock}
                            label="System Clock"
                        />
                        <Toggle
                            bind:checked={$settings.gamingOsd.showTargetProcess}
                            label="Active Process Name"
                        />
                        <Toggle
                            bind:checked={
                                $settings.gamingOsd.showLimitIndicators
                            }
                            label="Throttle / Limit Indicators"
                        />
                    </div>
                    {#if $settings.gamingOsd.showLimitIndicators}
                        <div class="limit-legend">
                            <div class="limit-intro">
                                Shows red hardware limit flags next to CPU/GPU
                                metrics when a cap is reached:
                            </div>
                            <div class="limit-item">
                                <span class="limit-badge">THRM</span>
                                <span>
                                    Thermal Limit - CPU or GPU is reducing
                                    clocks due to high temperature.
                                </span>
                            </div>
                            <div class="limit-item">
                                <span class="limit-badge">PWR</span>
                                <span>
                                    Power Limit - CPU or GPU reached its wattage
                                    / TDP cap.
                                </span>
                            </div>
                            <div class="limit-item">
                                <span class="limit-badge">VLT</span>
                                <span>
                                    Voltage Limit - GPU reached its safe voltage
                                    ceiling.
                                </span>
                            </div>
                        </div>
                    {/if}
                    {#if $settings.gamingOsd.showSystemClock}
                        <Select
                            bind:value={$settings.gamingOsd.clockFormat}
                            label="Clock Format"
                            options={clockFormatOptions}
                        />
                    {/if}
                    {#if $settings.gamingOsd.showBatteryPower}
                        <div class="metric-section-note">
                            <strong>Battery Power (W):</strong> Shown only on laptops
                            while actively charging or discharging (hidden at 0 W
                            on AC or on desktops).
                        </div>
                    {/if}
                </SectionCard>

                <SectionCard title="FPS &amp; Frame Pacing">
                    <div class="metrics-grid">
                        <Toggle
                            bind:checked={$settings.gamingOsd.showFps}
                            label="Current FPS"
                        />
                        <Toggle
                            bind:checked={$settings.gamingOsd.showFrameTimeMs}
                            label="Frame Time (ms)"
                        />
                        <Toggle
                            bind:checked={$settings.gamingOsd.showOnePercentLow}
                            label="1% Low FPS"
                        />
                        <Toggle
                            bind:checked={
                                $settings.gamingOsd.showZeroPointOnePercentLow
                            }
                            label="0.1% Low FPS"
                        />
                        <Toggle
                            bind:checked={$settings.gamingOsd.showMinFps}
                            label="Min FPS"
                        />
                        <Toggle
                            bind:checked={$settings.gamingOsd.showAvgFps}
                            label="Avg FPS"
                        />
                        <Toggle
                            bind:checked={$settings.gamingOsd.showMaxFps}
                            label="Max FPS"
                        />
                        <Toggle
                            bind:checked={$settings.gamingOsd.showPresentMode}
                            label="Graphics API Label"
                        />
                        <Toggle
                            bind:checked={
                                $settings.gamingOsd.showFrameTimeGraph
                            }
                            label="Frame-Time Sparkline"
                        />
                    </div>
                    {#if $settings.gamingOsd.showFrameTimeGraph}
                        <div class="threshold-config-card">
                            <Slider
                                bind:value={$settings.gamingOsd.graphHeightPx}
                                label="Sparkline Height"
                                min={20}
                                max={64}
                                step={2}
                                unit=" px"
                                defaultValue={32}
                            />
                            <Toggle
                                checked={$settings.gamingOsd
                                    .showGraphBackground ?? true}
                                onchange={(e: Event) => {
                                    if ($settings.gamingOsd) {
                                        $settings.gamingOsd.showGraphBackground =
                                            (
                                                e.currentTarget as HTMLInputElement
                                            ).checked;
                                    }
                                }}
                                label="Sparkline Background"
                                description="Show a dark track behind the frame-time sparkline."
                            />
                            <div class="threshold-colors-row">
                                <label class="threshold-color-item">
                                    <span>Sparkline Color</span>
                                    <input
                                        type="color"
                                        value={$settings.gamingOsd.graphColor ??
                                            "#4ADE80"}
                                        oninput={(e: Event) => {
                                            if ($settings.gamingOsd) {
                                                $settings.gamingOsd.graphColor =
                                                    (
                                                        e.currentTarget as HTMLInputElement
                                                    ).value;
                                            }
                                        }}
                                    />
                                </label>
                                {#if $settings.gamingOsd.showGraphBackground !== false}
                                    <label class="threshold-color-item">
                                        <span>Background Color</span>
                                        <input
                                            type="color"
                                            value={$settings.gamingOsd
                                                .graphBackgroundColor ??
                                                "#000000"}
                                            oninput={(e: Event) => {
                                                if ($settings.gamingOsd) {
                                                    $settings.gamingOsd.graphBackgroundColor =
                                                        (
                                                            e.currentTarget as HTMLInputElement
                                                        ).value;
                                                }
                                            }}
                                        />
                                    </label>
                                {/if}
                            </div>
                        </div>
                    {/if}
                    {#if $settings.gamingOsd.showFps}
                        <div class="metric-section-note">
                            Measured from active 3D rendering (DXGI, DxgKrnl, or
                            D3D9); shows <code>--</code> when no 3D frames are being
                            presented.
                        </div>
                    {/if}
                </SectionCard>
            {:else if activeTab === "games"}
                <SectionCard
                    title="Auto-Detected Games ({$discoveredGames.length}) &amp; Process Rules"
                >
                    <div class="games-toolbar">
                        <input
                            type="text"
                            class="text-input"
                            placeholder="Search detected games..."
                            bind:value={gameSearch}
                        />
                        <button
                            type="button"
                            class="action-btn"
                            onclick={() =>
                                requestDiscoveredGames(
                                    $settings?.gamingOsd?.customGameFolders,
                                )}
                        >
                            Rescan
                        </button>
                    </div>

                    {#if filteredDiscovered.length > 0}
                        <div class="games-list">
                            {#each filteredDiscovered as game}
                                {@const excluded = isExcluded(game.processName)}
                                <div class="game-row" class:excluded>
                                    <div class="game-meta">
                                        <span class="game-title">
                                            {game.displayName}
                                        </span>
                                        <span class="game-sub">
                                            {game.processName}.exe · {game.source}
                                        </span>
                                    </div>
                                    <button
                                        type="button"
                                        class="status-pill"
                                        class:is-active={!excluded}
                                        class:is-excluded={excluded}
                                        title={excluded
                                            ? "Click to enable OSD for this game"
                                            : "Click to exclude this game from OSD"}
                                        onclick={() =>
                                            toggleDiscoveredExclude(
                                                game.processName,
                                            )}
                                    >
                                        <span class="status-dot"></span>
                                        {excluded ? "Excluded" : "Active"}
                                    </button>
                                </div>
                            {/each}
                        </div>
                    {/if}

                    <div class="rules-divider"></div>
                    <Toggle
                        bind:checked={
                            $settings.gamingOsd.autoDetectInstalledGames
                        }
                        label="Auto-Detect Installed Games"
                    />
                    <Toggle
                        bind:checked={
                            $settings.gamingOsd.detectFullscreen3DApps
                        }
                        label="Auto-Attach to Active 3D Apps (Windowed &amp; Fullscreen)"
                        description="Automatically show OSD on any non-excluded process actively presenting 3D frames via ETW."
                    />

                    <div class="rules-divider"></div>
                    <div class="rule-row">
                        <span class="field-label">Custom Game Folders</span>
                        <div class="btn-row">
                            <button
                                type="button"
                                class="action-btn"
                                onclick={() => browseOsdGameFolder()}
                            >
                                Add Folder
                            </button>
                        </div>
                    </div>
                    {#if ($settings.gamingOsd.customGameFolders ?? []).length > 0}
                        <div class="tag-list">
                            {#each $settings.gamingOsd.customGameFolders ?? [] as folder}
                                <span class="tag-chip">
                                    {folder}
                                    <button
                                        type="button"
                                        class="tag-x"
                                        aria-label="Remove folder {folder}"
                                        onclick={() =>
                                            removeCustomFolder(folder)}
                                    >
                                        ×
                                    </button>
                                </span>
                            {/each}
                        </div>
                    {/if}

                    <div class="rule-row">
                        <span class="field-label">Always Show (Included)</span>
                        <div class="btn-row">
                            <button
                                type="button"
                                class="action-btn"
                                onclick={() => browseOsdExe("include")}
                            >
                                Browse .exe
                            </button>
                            <button
                                type="button"
                                class="action-btn subtle"
                                onclick={() => openPicker("include")}
                            >
                                Running Apps
                            </button>
                        </div>
                    </div>
                    {#if ($settings.gamingOsd.includedProcesses ?? []).length > 0}
                        <div class="tag-list">
                            {#each $settings.gamingOsd.includedProcesses as proc}
                                <span class="tag-chip">
                                    {proc}<button
                                        type="button"
                                        class="tag-remove"
                                        onclick={() =>
                                            removeProcess(
                                                "includedProcesses",
                                                proc,
                                            )}
                                    >
                                        ×
                                    </button>
                                </span>
                            {/each}
                        </div>
                    {/if}

                    <div class="rule-row">
                        <span class="field-label">Never Show (Excluded)</span>
                        <div class="btn-row">
                            <button
                                type="button"
                                class="action-btn"
                                onclick={() => browseOsdExe("exclude")}
                            >
                                Browse .exe
                            </button>
                            <button
                                type="button"
                                class="action-btn subtle"
                                onclick={() => openPicker("exclude")}
                            >
                                Running Apps
                            </button>
                        </div>
                    </div>
                    {#if ($settings.gamingOsd.excludedProcesses ?? []).length > 0}
                        <div class="tag-list">
                            {#each $settings.gamingOsd.excludedProcesses as proc}
                                <span class="tag-chip">
                                    {proc}<button
                                        type="button"
                                        class="tag-remove"
                                        onclick={() =>
                                            removeProcess(
                                                "excludedProcesses",
                                                proc,
                                            )}
                                    >
                                        ×
                                    </button>
                                </span>
                            {/each}
                        </div>
                    {/if}
                </SectionCard>

                <SectionCard title="Global Hotkeys">
                    <div class="hotkey-row">
                        <span class="field-label">Toggle OSD Visibility</span>
                        <div class="hotkey-controls">
                            <button
                                type="button"
                                class="action-btn hotkey-btn"
                                class:recording={recordingField ===
                                    "toggleHotkey"}
                                onclick={() =>
                                    (recordingField =
                                        recordingField === "toggleHotkey"
                                            ? null
                                            : "toggleHotkey")}
                                onkeydown={(e) =>
                                    handleHotkeyKeyDown("toggleHotkey", e)}
                            >
                                {recordingField === "toggleHotkey"
                                    ? "Press shortcut..."
                                    : $settings.gamingOsd.toggleHotkey}
                            </button>
                            <button
                                type="button"
                                class="action-btn subtle"
                                onclick={() =>
                                    resetHotkey("toggleHotkey", "Ctrl+Shift+O")}
                            >
                                Reset
                            </button>
                        </div>
                    </div>
                    <div class="hotkey-row">
                        <span class="field-label">Cycle HUD Preset</span>
                        <div class="hotkey-controls">
                            <button
                                type="button"
                                class="action-btn hotkey-btn"
                                class:recording={recordingField ===
                                    "cyclePresetHotkey"}
                                onclick={() =>
                                    (recordingField =
                                        recordingField === "cyclePresetHotkey"
                                            ? null
                                            : "cyclePresetHotkey")}
                                onkeydown={(e) =>
                                    handleHotkeyKeyDown("cyclePresetHotkey", e)}
                            >
                                {recordingField === "cyclePresetHotkey"
                                    ? "Press shortcut..."
                                    : $settings.gamingOsd.cyclePresetHotkey}
                            </button>
                            <button
                                type="button"
                                class="action-btn subtle"
                                onclick={() =>
                                    resetHotkey(
                                        "cyclePresetHotkey",
                                        "Ctrl+Shift+P",
                                    )}
                            >
                                Reset
                            </button>
                        </div>
                    </div>
                    <div class="hotkey-row">
                        <span class="field-label">Reset Benchmark Lows</span>
                        <div class="hotkey-controls">
                            <button
                                type="button"
                                class="action-btn hotkey-btn"
                                class:recording={recordingField ===
                                    "resetStatsHotkey"}
                                onclick={() =>
                                    (recordingField =
                                        recordingField === "resetStatsHotkey"
                                            ? null
                                            : "resetStatsHotkey")}
                                onkeydown={(e) =>
                                    handleHotkeyKeyDown("resetStatsHotkey", e)}
                            >
                                {recordingField === "resetStatsHotkey"
                                    ? "Press shortcut..."
                                    : $settings.gamingOsd.resetStatsHotkey}
                            </button>
                            <button
                                type="button"
                                class="action-btn subtle"
                                onclick={() =>
                                    resetHotkey(
                                        "resetStatsHotkey",
                                        "Ctrl+Shift+R",
                                    )}
                            >
                                Reset
                            </button>
                        </div>
                    </div>
                </SectionCard>
            {/if}
        {/if}

        {#if showProcessPicker}
            <div
                class="modal-backdrop"
                role="presentation"
                onclick={() => (showProcessPicker = false)}
            >
                <div
                    class="modal-card"
                    role="dialog"
                    aria-label="Select Running Process"
                    tabindex="-1"
                    onclick={(e) => e.stopPropagation()}
                    onkeydown={(e) =>
                        e.key === "Escape" && (showProcessPicker = false)}
                >
                    <div class="modal-header">
                        <strong>Select Running Application</strong>
                        <button
                            type="button"
                            class="action-btn subtle"
                            onclick={() => (showProcessPicker = false)}
                        >
                            Close
                        </button>
                    </div>
                    <input
                        type="text"
                        class="text-input"
                        placeholder="Filter running apps..."
                        bind:value={processSearch}
                    />
                    <div class="games-list">
                        {#each filteredProcesses as proc}
                            <button
                                type="button"
                                class="game-row picker-item"
                                onclick={() => pickProcess(proc)}
                            >
                                <span class="game-title">{proc}.exe</span>
                                <span class="game-sub">Select</span>
                            </button>
                        {/each}
                    </div>
                </div>
            </div>
        {/if}
    </div>
{/if}

<style>
    .page {
        display: flex;
        flex-direction: column;
        gap: var(--space-4);
    }
    h2 {
        font-size: var(--text-lg);
        font-weight: 600;
    }
    .preview-stage {
        background: radial-gradient(circle at 30% 30%, #263142, #121720 75%);
        border: 1px solid var(--color-border);
        border-radius: var(--radius-md);
        display: flex;
        min-height: 170px;
        overflow: auto;
        padding: var(--space-2);
    }
    .osd-preview-card {
        display: grid;
        grid-template-columns: max-content auto;
        align-items: center;
        gap: 2px 10px;
        width: fit-content;
        line-height: 1.35;
    }
    .osd-preview-card.horizontal {
        display: flex;
        flex-direction: row;
        flex-wrap: wrap;
        gap: 4px 14px;
        align-items: center;
    }
    .osd-preview-card.grid {
        display: grid;
        grid-template-columns: repeat(2, auto);
        gap: 2px 10px;
    }
    .pv-item {
        display: contents;
    }
    .osd-preview-card.horizontal .pv-item,
    .osd-preview-card.grid .pv-item {
        display: flex;
        align-items: center;
        justify-content: flex-start;
        gap: 10px;
        white-space: nowrap;
    }
    .pv-val-wrap {
        display: inline-flex;
        align-items: center;
        gap: 6px;
    }
    .pv-val {
        font-family: Consolas, monospace;
    }
    .pv-bar {
        display: inline-block;
        width: 28px;
        height: 4px;
        border-radius: 2px;
        background: rgba(255, 255, 255, 0.14);
        overflow: hidden;
    }
    .pv-bar-fill {
        display: block;
        height: 100%;
        border-radius: 2px;
    }
    .pv-graph {
        grid-column: 1 / -1;
        margin-top: 4px;
        width: 100%;
        min-width: 110px;
    }
    .osd-tabs {
        display: flex;
        gap: var(--space-2);
        border-bottom: 1px solid var(--color-border);
        padding-bottom: var(--space-2);
    }
    .metrics-grid {
        display: grid;
        grid-template-columns: repeat(2, minmax(0, 1fr));
        gap: var(--space-2) var(--space-4);
    }
    .osd-tab {
        background: var(--color-surface);
        border: 1px solid var(--color-border);
        border-radius: var(--radius-sm);
        color: var(--color-text-muted);
        cursor: pointer;
        font-size: var(--text-xs);
        font-weight: 600;
        padding: var(--space-1) var(--space-3);
        transition:
            background var(--transition),
            color var(--transition),
            border-color var(--transition);
    }
    .osd-tab.active {
        background: color-mix(
            in srgb,
            var(--color-primary) 16%,
            var(--color-surface)
        );
        border-color: var(--color-primary);
        color: var(--color-text);
    }
    .games-toolbar,
    .btn-row {
        display: flex;
        gap: var(--space-2);
    }
    .games-list {
        display: flex;
        flex-direction: column;
        gap: 4px;
        max-height: 170px;
        overflow-y: auto;
    }
    .game-row {
        display: flex;
        align-items: center;
        justify-content: space-between;
        gap: var(--space-2);
        padding: var(--space-1) var(--space-2);
        background: var(--color-surface);
        border: 1px solid var(--color-border);
        border-radius: var(--radius-sm);
    }
    .game-row.excluded {
        opacity: 0.55;
    }
    .picker-item {
        cursor: pointer;
        width: 100%;
        text-align: left;
    }
    .picker-item:hover {
        background: var(--color-surface-hover);
    }
    .game-meta {
        display: flex;
        flex-direction: column;
        align-items: flex-start;
        gap: 1px;
        min-width: 0;
        flex: 1;
    }
    .game-title {
        font-size: var(--text-xs);
        font-weight: 600;
        color: var(--color-text);
        white-space: nowrap;
        overflow: hidden;
        text-overflow: ellipsis;
        max-width: 100%;
    }
    .game-sub {
        font-size: 11px;
        color: var(--color-text-muted);
        white-space: nowrap;
        overflow: hidden;
        text-overflow: ellipsis;
        max-width: 100%;
    }
    .status-pill {
        display: inline-flex;
        align-items: center;
        gap: 6px;
        padding: 3px 10px;
        border-radius: 999px;
        font-size: 11px;
        font-weight: 600;
        cursor: pointer;
        flex-shrink: 0;
        border: 1px solid transparent;
        transition:
            background 0.15s ease,
            border-color 0.15s ease,
            color 0.15s ease;
    }
    .status-pill.is-active {
        background: color-mix(in srgb, var(--color-success) 14%, transparent);
        border-color: color-mix(in srgb, var(--color-success) 35%, transparent);
        color: var(--color-success);
    }
    .status-pill.is-active:hover {
        background: color-mix(in srgb, var(--color-success) 22%, transparent);
    }
    .status-pill.is-excluded {
        background: color-mix(in srgb, var(--color-error) 12%, transparent);
        border-color: color-mix(in srgb, var(--color-error) 30%, transparent);
        color: var(--color-error);
    }
    .status-pill.is-excluded:hover {
        background: color-mix(in srgb, var(--color-error) 20%, transparent);
    }
    .status-dot {
        width: 6px;
        height: 6px;
        border-radius: 50%;
        background: currentColor;
    }
    .rules-divider {
        height: 1px;
        background: var(--color-border);
        margin: 4px 0;
        opacity: 0.6;
    }
    .osd-behavior-selects {
        display: grid;
        grid-template-columns: repeat(auto-fit, minmax(200px, 1fr));
        gap: 12px;
    }
    .osd-target-row {
        display: grid;
        grid-template-columns: 1fr auto;
        align-items: end;
        gap: 12px 18px;
    }
    .osd-target-toggle {
        padding-bottom: 6px;
    }
    .metric-colors-grid {
        display: grid;
        grid-template-columns: repeat(2, minmax(0, 1fr));
        gap: 10px;
    }
    .metric-color-card {
        display: flex;
        align-items: center;
        justify-content: space-between;
        gap: 10px;
        padding: 8px 12px;
        border-radius: var(--radius-sm);
        background: color-mix(
            in srgb,
            var(--color-surface-elevated) 75%,
            transparent
        );
        border: 1px solid var(--color-border);
        cursor: pointer;
        transition:
            border-color 0.15s ease,
            background 0.15s ease;
    }
    .metric-color-card:hover {
        border-color: var(--color-accent);
        background: var(--color-surface-elevated);
    }
    .metric-color-text {
        display: flex;
        flex-direction: column;
        gap: 2px;
        min-width: 0;
    }
    .metric-color-name {
        font-size: 12px;
        font-weight: 600;
        color: var(--color-text);
        line-height: 1.2;
    }
    .metric-color-hex {
        font-size: 10px;
        font-family: "Consolas", monospace;
        color: var(--color-text-muted);
        line-height: 1.2;
    }
    .metric-color-swatch {
        width: 30px;
        height: 22px;
        padding: 0;
        border: 1px solid var(--color-border);
        border-radius: var(--radius-sm);
        background: transparent;
        overflow: hidden;
        cursor: pointer;
        flex-shrink: 0;
    }
    .metric-color-swatch::-webkit-color-swatch-wrapper {
        padding: 0;
    }
    .metric-color-swatch::-webkit-color-swatch {
        border: none;
        border-radius: 3px;
    }
    .metric-colors-reset-card {
        justify-content: center;
        font-size: 12px;
        font-weight: 600;
        color: var(--color-text-secondary);
        border-style: dashed;
    }
    .metric-colors-reset-card:hover {
        color: var(--color-text);
    }
    .osd-behavior-toggles {
        display: grid;
        grid-template-columns: repeat(auto-fit, minmax(280px, 1fr));
        gap: 10px 16px;
    }
    .threshold-custom-box {
        display: flex;
        flex-direction: column;
        gap: 10px;
        padding: 10px 12px;
        border-radius: var(--radius-sm);
        background: color-mix(
            in srgb,
            var(--color-surface-elevated) 60%,
            transparent
        );
        border: 1px solid var(--color-border);
    }
    .threshold-fps-row {
        display: grid;
        grid-template-columns: repeat(auto-fit, minmax(200px, 1fr));
        gap: 12px;
    }
    .threshold-colors-row {
        display: flex;
        flex-wrap: wrap;
        align-items: center;
        gap: 14px;
    }
    .threshold-color-item {
        display: inline-flex;
        align-items: center;
        gap: 8px;
        font-size: 12px;
        color: var(--color-text-secondary);
    }
    .threshold-color-item input[type="color"] {
        width: 28px;
        height: 24px;
        padding: 0;
        border: 1px solid var(--color-border);
        border-radius: var(--radius-sm);
        background: transparent;
        cursor: pointer;
    }
    .threshold-reset-btn {
        margin-left: auto;
        padding: 4px 10px;
        font-size: 11px;
    }
    .hook-warning-note {
        padding: 8px 10px;
        border-radius: var(--radius-sm);
        background: color-mix(in srgb, var(--color-error) 10%, transparent);
        border: 1px solid
            color-mix(in srgb, var(--color-error) 35%, transparent);
        color: var(--color-text);
        font-size: 11px;
        line-height: 1.4;
    }
    .hook-warning-note strong {
        color: var(--color-error);
    }
    .limit-legend {
        display: flex;
        flex-direction: column;
        gap: 4px;
        padding: 8px 10px;
        background: var(--color-surface);
        border: 1px solid var(--color-border);
        border-radius: var(--radius-sm);
        font-size: 11px;
        color: var(--color-text-muted);
    }
    .metric-section-note {
        padding: 7px 10px;
        background: var(--color-surface);
        border: 1px solid var(--color-border);
        border-radius: var(--radius-sm);
        font-size: 11px;
        line-height: 1.4;
        color: var(--color-text-muted);
    }
    .metric-section-note strong {
        color: var(--color-text);
    }
    .metric-section-note code {
        font-family: var(--font-mono, monospace);
        font-size: 10px;
        padding: 1px 4px;
        border-radius: 3px;
        background: var(--color-surface-2, var(--color-surface));
        color: var(--color-text);
    }
    .limit-intro {
        color: var(--color-text);
        margin-bottom: 2px;
    }
    .limit-item {
        display: flex;
        align-items: center;
        gap: 8px;
        line-height: 1.35;
    }
    .limit-badge {
        display: inline-block;
        min-width: 38px;
        text-align: center;
        padding: 1px 5px;
        border-radius: 4px;
        background: color-mix(in srgb, var(--color-error) 14%, transparent);
        border: 1px solid
            color-mix(in srgb, var(--color-error) 35%, transparent);
        color: var(--color-error);
        font-family: var(--font-mono, monospace);
        font-size: 10px;
        font-weight: 700;
        flex-shrink: 0;
    }
    .rule-row,
    .hotkey-row {
        display: flex;
        align-items: center;
        justify-content: space-between;
        gap: var(--space-2);
        padding: 2px 0;
    }
    .field-label {
        font-size: var(--text-sm);
        font-weight: 500;
        color: var(--color-text);
    }
    .hotkey-controls {
        display: flex;
        align-items: center;
        gap: var(--space-2);
    }
    .action-btn {
        background: var(--color-surface);
        border: 1px solid var(--color-border);
        border-radius: var(--radius-sm);
        color: var(--color-text);
        cursor: pointer;
        font-size: var(--text-xs);
        font-weight: 600;
        padding: var(--space-1) var(--space-3);
    }
    .action-btn:hover {
        background: var(--color-surface-hover);
    }
    .action-btn.subtle {
        color: var(--color-text-muted);
        font-weight: 500;
    }
    .hotkey-btn {
        min-width: 120px;
    }
    .hotkey-btn.recording {
        border-color: var(--color-primary);
    }
    .text-input {
        flex: 1;
        padding: var(--space-1) var(--space-2);
        border-radius: var(--radius-sm);
        border: 1px solid var(--color-border);
        background: var(--color-surface);
        color: var(--color-text);
        font-size: var(--text-xs);
    }
    .tag-list {
        display: flex;
        flex-wrap: wrap;
        gap: 4px;
    }
    .tag-chip {
        display: inline-flex;
        align-items: center;
        gap: 4px;
        padding: 2px 8px;
        border-radius: var(--radius-sm);
        background: color-mix(
            in srgb,
            var(--color-primary) 15%,
            var(--color-surface)
        );
        border: 1px solid
            color-mix(in srgb, var(--color-primary) 35%, transparent);
        font-size: var(--text-xs);
        color: var(--color-text);
    }
    .tag-remove {
        border: none;
        background: transparent;
        color: var(--color-text-muted);
        cursor: pointer;
        font-size: var(--text-sm);
        line-height: 1;
        padding: 0;
    }
    .color-row {
        display: flex;
        flex-wrap: wrap;
        align-items: center;
        gap: var(--space-4);
        padding-top: var(--space-1);
    }
    .color-item {
        display: flex;
        align-items: center;
        gap: var(--space-2);
        font-size: var(--text-xs);
        color: var(--color-text);
    }
    .modal-backdrop {
        position: fixed;
        inset: 0;
        background: rgba(0, 0, 0, 0.55);
        display: flex;
        align-items: center;
        justify-content: center;
        z-index: 100;
    }
    .modal-card {
        width: 380px;
        max-width: 90vw;
        background: var(--color-surface);
        border: 1px solid var(--color-border);
        border-radius: var(--radius-md);
        padding: var(--space-3);
        display: flex;
        flex-direction: column;
        gap: var(--space-2);
    }
    .modal-header {
        display: flex;
        align-items: center;
        justify-content: space-between;
    }
    .font-picker-row {
        display: flex;
        align-items: flex-end;
        gap: var(--space-2);
    }
    .font-picker-select {
        flex: 1;
        min-width: 0;
    }
    .font-browse-btn {
        flex-shrink: 0;
        height: 32px;
    }
    .custom-font-active {
        display: flex;
        align-items: center;
        justify-content: space-between;
        gap: var(--space-2);
        padding: 4px 0;
    }
    .custom-font-badge {
        font-size: var(--text-xs);
        padding: 3px 8px;
        border-radius: var(--radius-sm);
        background: var(--color-surface-elevated, rgba(255, 255, 255, 0.08));
        border: 1px solid var(--color-border);
        color: var(--color-text);
        overflow: hidden;
        text-overflow: ellipsis;
        white-space: nowrap;
    }
</style>
