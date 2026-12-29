// ── DTO types mirroring C# SettingsDto.cs
export interface SettingsDto {
    runAtStartup: boolean;
    showSystemTrayIcon: boolean;
    enableFileLogging: boolean;
    systemLogLevel: 'Off' | 'Error' | 'Warning' | 'Info' | 'Debug';
    monitoring: MonitoringDto;
    overlay: OverlayDto;
    alerts: AlertsDto;
    netUsage: NetUsageDto;
    updates: UpdateConfigDto;
    gamingOsd?: GamingOsdDto;
    windowTheme: string;
}

export interface GamingOsdDto {
    enabled: boolean;
    autoShowInGames: boolean;
    previewOnDesktop: boolean;
    preset: 'minimal' | 'compact' | 'enthusiast' | 'benchmark' | 'custom';
    refreshIntervalMs: number;
    targetProcessName?: string;
    autoDetectInstalledGames: boolean;
    detectFullscreen3DApps: boolean;
    customGameFolders?: string[];
    includedProcesses: string[];
    excludedProcesses: string[];
    corner: 'top-left' | 'top-right' | 'bottom-left' | 'bottom-right';
    offsetX: number;
    offsetY: number;
    layout: 'vertical' | 'horizontal' | 'compact-grid';
    scale: number;
    paddingPx: number;
    cornerRadiusPx: number;
    fontFamily: string;
    customFontPath?: string;
    fontSizePt: number;
    fontBold: boolean;
    textShadow: boolean;
    backgroundColor: string;
    backgroundOpacity: number;
    borderOpacity: number;
    labelColor: string;
    valueColor: string;
    groupColors?: Record<string, string>;
    toggleHotkey: string;
    cyclePresetHotkey: string;
    resetStatsHotkey: string;
    toggleBenchmarkHotkey: string;
    useThresholdColors: boolean;
    fpsWarningThreshold: number;
    fpsCriticalThreshold: number;
    thresholdGoodColor: string;
    thresholdWarningColor: string;
    thresholdCriticalColor: string;
    showTargetProcess: boolean;
    showInlineBars: boolean;
    showFps: boolean;
    showOnePercentLow: boolean;
    showZeroPointOnePercentLow: boolean;
    showMinFps: boolean;
    showAvgFps: boolean;
    showMaxFps: boolean;
    showPresentMode: boolean;
    showFrameTimeMs: boolean;
    showFrameTimeGraph: boolean;
    graphHeightPx: number;
    showGraphBackground?: boolean;
    graphColor?: string;
    graphBackgroundColor?: string;
    showGpuUsage: boolean;
    showGpuTemp: boolean;
    showGpuClock: boolean;
    showGpuMemClock?: boolean;
    showGpuPower: boolean;
    showVram: boolean;
    showVramPct?: boolean;
    showGpuFan?: boolean;
    showGpuFanPct?: boolean;
    showCpuUsage: boolean;
    showCpuTemp: boolean;
    showCpuClock: boolean;
    showCpuPower: boolean;
    showCpuFan?: boolean;
    showRamUsed: boolean;
    showRamPct: boolean;
    showCommitUsed?: boolean;
    showDiskIo?: boolean;
    showDiskTemp?: boolean;
    showNetDown: boolean;
    showNetUp: boolean;
    showBatteryPct: boolean;
    showBatteryPower: boolean;
    showSystemClock: boolean;
    clockFormat?: "system" | "24h" | "12h";
    showHardwareNames: boolean;
    showLimitIndicators?: boolean;
    enableExclusiveFullscreenHook?: boolean;
    hideFromScreenshots?: boolean;
    savedPresets?: Record<string, Record<string, unknown>>;
    perGamePresets?: Record<string, string>;
    hotkeyCyclePresets?: string[];
}

export interface DiscoveredGameDto {
    processName: string;
    displayName: string;
    source: string;
}

export interface MonitoringDto {
    intervalMs: number;
    useFahrenheit: boolean;
    useNetBits: boolean;
    preferredNic: string;
    hasBattery: boolean;
    trackCpu: boolean;
    trackGpu: boolean;
    trackRam: boolean;
    trackNet: boolean;
    trackDisk: boolean;
    trackBattery: boolean;
    gpuUsageSource: string;
    cpuFreqMode?: string;
    cpuUsageMode?: string;
    logCpuMode: number;
    logGpuMode: number;
    logRamMode: number;
    logNetMode: number;
    logDiskMode: number;
    logBatteryMode: number;
}

export interface DetectedDisplayDto {
    id: string;
    name: string;
    isPrimary: boolean;
    hasTaskbar: boolean;
}

export interface OverlayDto {
    visible: boolean;
    doubleClickAction: string;
    position: string;
    taskbarAlignment?: 'left' | 'center';
    offsetX: number;
    opacity: number;
    scale: number;
    bgColor: string;
    textColor: string;
    fontSizePx: number;
    fontBold: boolean;
    labelColor: string;
    metricColors: Record<string, string>;
    groupColors: Record<string, string>;
    defaultMetricColors: Record<string, string>;
    followWindowsTheme: boolean;
    layoutPreset?: string;
    columns: string[][];
    row1: string[];
    userCustomizedMetricColors: string[];
    userCustomizedGroupColors: string[];
    taskbarSpaceConstrained?: boolean;
    availableSlotWidth?: number;
    displayMode?: 'primary' | 'all' | 'custom';
    enabledDisplays?: string[];
    detectedDisplays?: DetectedDisplayDto[];
}

export interface AlertsDto {
    enabled: boolean;
    alertCpuTemp: boolean;
    alertGpuTemp: boolean;
    alertCpuUsage: boolean;
    alertRamUsage: boolean;
    alertGpuUsage: boolean;
    alertGpuVram: boolean;
    alertBatteryLow: boolean;
    alertCpuFreq: boolean;
    alertCpuPower: boolean;
    alertGpuFreq: boolean;
    alertGpuPower: boolean;
    alertGpuAwakeOnBattery?: boolean;
    alertDiskTemp: boolean;
    alertNetDaily: boolean;
    alertNetMonthly: boolean;
    cpuUsageMaxPct: number;
    ramUsageMaxPct: number;
    gpuUsageMaxPct: number;
    gpuVramMaxMb: number;
    cpuTempMaxC: number;
    gpuTempMaxC: number;
    diskTempMaxC: number;
    batteryLowPct: number;
    cpuFreqMinMhz: number;
    cpuPowerMaxW: number;
    gpuFreqMinMhz: number;
    gpuPowerMaxW: number;
    netDailyMaxGb: number;
    netMonthlyMaxGb: number;
    showToastNotif: boolean;
    flashOverlay: boolean;
    sustainedSecs?: number;
    cooldownSecs: number;
    fireOncePerSession: boolean;
}

export interface NetUsageDto {
    enabled: boolean;
}

export interface UpdateConfigDto {
    checkFrequency: string;
    includePrereleases: boolean;
}

export interface UpdateCheckResultDto {
    isUpdateAvailable: boolean;
    isPrerelease: boolean;
    currentVersion: string;
    latestVersion: string;
    releaseUrl: string;
    releaseNotes: string;
    publishedAt: string;
    installerUrl?: string;
    installerSize?: number;
    portableZipUrl?: string;
    portableZipSize?: number;
    checksumsUrl?: string;
    errorMessage?: string | null;
}

export interface UpdateDownloadProgressDto {
    state: "downloading" | "verifying" | "installing" | "error" | "cancelled";
    bytesDownloaded: number;
    totalBytes?: number | null;
    percent: number;
    errorMessage?: string | null;
}

// ── SystemInfo ────────────────────────────────────────────
export interface GpuInfo {
    name: string;
    vendor: string;
    dedicated: boolean;
    vramGb?: string | null;
    driver?: string | null;
    tdpW?: string | null;
}

export interface RamModuleInfo {
    sizeGb?: number | string;
    speed?: string | null;
}

export interface DiskInfo {
    model: string;
    vendor: string;
    busType: string;
    mediaType?: string | null;
    displayType?: string | null;
    formattedSize?: string | null;
    sizeGb?: string | null;
    diskIndex?: number | null;
    boot: boolean;
    health?: string | null;
    temperatureC?: number | null;
    remainingLifePercent?: number | null;
    totalWrittenTb?: string | null;
    totalReadTb?: string | null;
}

export interface SystemInfo {
    version: string;
    buildDate: string;
    deviceName: string;
    os: string;
    cpu: string;
    cpuVendor: string;
    cpuCores: number;
    cpuThreads: number;
    cpuBaseSpeedMhz: number;
    cpuMaxSpeedMhz: number;
    cpuSocket: string;
    cpuTdpWatts?: number | null;
    cpuPl2Watts?: number | null;
    gpus: GpuInfo[];
    installedRamGb: number;
    ramGb?: string | null;
    ramMfr?: string | null;
    ramSpeed?: string | null;
    ramSlots: number;
    ramModules?: RamModuleInfo[];
    disk: string;
    disks: DiskInfo[];
    motherboardMfr: string;
    motherboardModel: string;
    motherboardVersion: string;
    motherboardSerial: string;
    bios: string;
    biosUefi: boolean;
    systemModel: string;
    ramType: string;
    nics: string[];
    systemType: string;
    deploymentMode?: string;
    targetRuntime?: string;
    exeDir?: string;
    dataDir?: string;
    logsDir?: string;
    isStandardMode?: boolean;
    batteryManufacturer?: string;
    batteryDeviceName?: string;
    batteryDesignCapacity?: string;
    batteryFullChargedCapacity?: string;
    batteryHealthPct?: number;
    batteryWearLevelPct?: number;
    batteryCycleCount?: number;
    psu?: string;
    psuCapacity?: string;
    compatibility?: TelemetryCapabilityDto[];
}

export interface TelemetryCapabilityDto {
    name: string;
    category: string;
    state: "Active" | "Fallback" | "Unavailable";
    provider: string;
    reason: string;
}

export interface DiagnosticReportResultPayload {
    success: boolean;
    markdown?: string;
    error?: string;
}

export interface GpuProcessDto {
    pid: number;
    name: string;
    usedVramMb?: number;
}

export interface DiskSnapshotDto {
    id: string;
    label: string;
    busType: string;
    readMBps: number;
    writeMBps: number;
    temperatureC?: number | null;
}

export interface TelemetrySnapshotDto {
    cpuUsagePct: number;
    cpuTempPackageC: number;
    cpuFreqGhz: number;
    cpuPackagePowerW: number;
    ramUsagePct: number;
    ramUsedGb: number;
    gpuUsagePct: number;
    gpuTempC: number;
    gpuVramUsedMb: number;
    gpuFreqMHz: number;
    gpuPowerW: number;
    netDownBps: number;
    netUpBps: number;
    netInterfaceName: string;
    netTotalBytes: number;
    diskReadMbps: number;
    diskWriteMbps: number;
    primaryDiskType: string;
    disks: DiskSnapshotDto[];
    batteryPct: number;
    batteryIsCharging: boolean;
    isOnACPower: boolean;
    batteryChargeRateW: number;
    gpuProcesses?: GpuProcessDto[];
    timestamp?: string;
}

// ── Traffic history ───────────────────────────────────────
export interface TrafficDay {
    date: string;
    downBytes: number;
    upBytes: number;
    interfaceName?: string;
    source?: string;
}

export interface TrafficHistoryAllPayload {
    records: TrafficDay[];
    todayDown: number;
    todayUp: number;
}

export interface TrafficTodayPayload {
    downBytes: number;
    upBytes: number;
}

export interface DatImportResult {
    daysImported: number;
    error?: string;
}

export interface WindowsUsageImportResultPayload {
    success: boolean;
    daysImported: number;
    downBytes: number;
    upBytes: number;
    message?: string;
}

// ── Theme types ───────────────────────────────────────────
export interface Theme {
    value: string;
    label: string;
    vars: Record<string, string>;
}

export interface TaskbarItemsState {
    widgetsEnabled: boolean;
    taskViewEnabled: boolean;
    searchMode: number;
    combineButtonsAlways?: boolean;
    widgetsLocked?: boolean;
}

// ── Bridge envelope types ─────────────────────────────────
export type BridgeMessageType =
    | "getSettings"
    | "saveSettings"
    | "getNics"
    | "getTrafficMonths"
    | "getSystemInfo"
    | "getDiscoveredGames"
    | "getRunningProcesses"
    | "browseOsdExe"
    | "browseOsdGameFolder"
    | "getInstalledFonts"
    | "browseOsdFont"
    | "applyOsdPreset"
    | "getTrafficHistoryAll"
    | "getHistoryData"
    | "getHistoryMonths"
    | "importDat"
    | "importWindowsUsage"
    | "checkForUpdates"
    | "downloadAndInstallUpdate"
    | "cancelUpdateDownload"
    | "openFolder"
    | "openUrl"
    | "exportDatabase"
    | "copyDiagnosticReport"
    | "getTelemetrySnapshot"
    | "getTaskbarItems"
    | "setTaskbarItem"
    | "checkTaskbarSpace"
    | "log";

export type BridgeEventType =
    | "settings"
    | "saved"
    | "nics"
    | "systemInfo"
    | "discoveredGames"
    | "runningProcesses"
    | "browsedOsdExe"
    | "browsedOsdGameFolder"
    | "installedFonts"
    | "osdFontImported"
    | "osdCustomFontData"
    | "osdPresetApplied"
    | "trafficHistoryAll"
    | "trafficHistory"
    | "trafficMonths"
    | "trafficToday"
    | "importDatResult"
    | "windowsUsageImportResult"
    | "exportDatabaseResult"
    | "updateCheckResult"
    | "updateDownloadProgress"
    | "diagnosticReportResult"
    | "telemetrySnapshot"
    | "taskbarSlotChanged"
    | "taskbarItems";

export interface BridgeMessage<T = unknown> {
    type: BridgeMessageType;
    payload?: T;
}

export interface BridgeEvent<T = unknown> {
    type: BridgeEventType;
    payload?: T;
    error?: string;
}
