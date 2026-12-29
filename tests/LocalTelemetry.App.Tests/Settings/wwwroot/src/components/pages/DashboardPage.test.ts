import { mount, unmount, tick } from "svelte";
import { describe, it, expect, beforeEach, afterEach, vi } from "vitest";
import DashboardPage from "../../../../../../../src/LocalTelemetry.App/Settings/wwwroot/src/components/pages/DashboardPage.svelte";
import { telemetrySnapshot, systemInfo, settings, trafficToday } from "../../../../../../../src/LocalTelemetry.App/Settings/wwwroot/src/lib/store";
import type { SettingsDto, SystemInfo, TelemetrySnapshotDto } from "../../../../../../../src/LocalTelemetry.App/Settings/wwwroot/src/lib/types";

describe("DashboardPage", () => {
    let component: ReturnType<typeof mount> | undefined;

    beforeEach(() => {
        document.body.innerHTML = "";
        settings.set({
            monitoring: { useFahrenheit: false, hasBattery: true },
        } as unknown as SettingsDto);

        systemInfo.set({
            cpu: "Intel(R) Core(TM) i7-14700HX",
            cpuCores: 20,
            cpuThreads: 28,
            ramGb: "32.0",
            ramType: "DDR5",
            ramSpeed: "5600 MT/s",
            gpus: [
                { name: "Intel(R) UHD Graphics", vendor: "Intel", dedicated: false, vramGb: "0.5", driver: "31.0.101" },
                { name: "NVIDIA GeForce RTX 4060", vendor: "NVIDIA", dedicated: true, vramGb: "8.0", driver: "566.36" },
            ],
            disks: [
                {
                    model: "SAMSUNG MZAL81T0HFLB-00BL2",
                    displayType: "NVMe SSD",
                    formattedSize: "1 TB",
                    diskIndex: 0,
                    boot: true,
                    health: "Healthy",
                    remainingLifePercent: 99,
                    totalWrittenTb: "18.0",
                    totalReadTb: "16.6",
                },
            ],
            batteryManufacturer: "Sunwoda",
            batteryDeviceName: "L21M4PC0",
            batteryHealthPct: 96,
            batteryCycleCount: 42,
        } as unknown as SystemInfo);

        trafficToday.set({ downBytes: 1_500_000_000, upBytes: 250_000_000 });

        telemetrySnapshot.set({
            cpuUsagePct: 42,
            cpuTempPackageC: 61,
            cpuFreqGhz: 4.2,
            cpuPackagePowerW: 35,
            ramUsagePct: 50,
            ramUsedGb: 16,
            gpuUsagePct: 68,
            gpuTempC: 66,
            gpuVramUsedMb: 4096,
            gpuFreqMHz: 1950,
            gpuPowerW: 85,
            netDownBps: 2_097_152,
            netUpBps: 524_288,
            netInterfaceName: "Wi-Fi 6E",
            netTotalBytes: 1_000_000,
            diskReadMbps: 25,
            diskWriteMbps: 10,
            primaryDiskType: "NVMe",
            disks: [{ id: "disk0", label: "NVMe0", busType: "NVMe", readMBps: 25, writeMBps: 10, temperatureC: 41 }],
            batteryPct: 84,
            batteryIsCharging: false,
            isOnACPower: false,
            batteryChargeRateW: -14.5,
            gpuProcesses: [{ pid: 1234, name: "Cyberpunk2077", usedVramMb: 3400 }],
            timestamp: "2026-12-19T08:00:00Z",
        } as TelemetrySnapshotDto);
    });

    afterEach(() => {
        if (component) {
            unmount(component);
            component = undefined;
        }
    });

    it("renders live hardware tiles and shows SystemInfo details on click", async () => {
        component = mount(DashboardPage, { target: document.body });
        await tick();

        expect(document.body.textContent).toContain("Dashboard");
        expect(document.body.textContent).toContain("Live");
        expect(document.body.textContent).toContain("CPU - Intel(R) Core(TM) i7-14700HX");
        expect(document.body.textContent).toContain("20C / 28T");

        const buttons = Array.from(document.body.querySelectorAll("button.tile-card"));
        const gpuBtn = buttons.find((b) => b.textContent?.includes("GPU")) as HTMLButtonElement | undefined;
        expect(gpuBtn).toBeDefined();
        gpuBtn!.click();
        await tick();

        expect(document.body.textContent).toContain("GPU - NVIDIA GeForce RTX 4060");
        expect(document.body.textContent).toContain("Active dGPU Processes (1)");
        expect(document.body.textContent).toContain("Cyberpunk2077");

        const storageBtn = buttons.find((b) => b.textContent?.includes("Storage")) as HTMLButtonElement | undefined;
        expect(storageBtn).toBeDefined();
        storageBtn!.click();
        await tick();

        expect(document.body.textContent).toContain("SAMSUNG MZAL81T0HFLB-00BL2");
        expect(document.body.textContent).toContain("18.0 TBW");
        expect(document.body.textContent).toContain("Healthy");

        const batteryBtn = buttons.find((b) => b.textContent?.includes("Battery")) as HTMLButtonElement | undefined;
        expect(batteryBtn).toBeDefined();
        batteryBtn!.click();
        await tick();

        expect(document.body.textContent).toContain("Battery - Sunwoda L21M4PC0");

        const networkBtn = buttons.find((b) => b.textContent?.includes("Network")) as HTMLButtonElement | undefined;
        expect(networkBtn).toBeDefined();
        networkBtn!.click();
        await tick();
        expect(document.body.textContent).toContain("Network - Wi-Fi 6E");

        const ramBtn = buttons.find((b) => b.textContent?.includes("Memory")) as HTMLButtonElement | undefined;
        expect(ramBtn).toBeDefined();
        ramBtn!.click();
        await tick();
        expect(document.body.textContent).toContain("Memory");

        const cpuBtn = buttons.find((b) => b.textContent?.includes("CPU")) as HTMLButtonElement | undefined;
        expect(cpuBtn).toBeDefined();
        cpuBtn!.click();
        await tick();
        expect(document.body.textContent).toContain("20C / 28T");
    });

    it("handles Fahrenheit, charging/AC states, and empty snapshot/system info", async () => {
        settings.set({
            monitoring: { useFahrenheit: true, hasBattery: true },
        } as unknown as SettingsDto);
        telemetrySnapshot.update((s) => s ? { ...s, batteryIsCharging: true, isOnACPower: true, gpuProcesses: [] } : s);

        component = mount(DashboardPage, { target: document.body });
        await tick();
        expect(document.body.textContent).toContain("°F");

        const buttons = Array.from(document.body.querySelectorAll("button.tile-card"));
        (buttons.find((b) => b.textContent?.includes("Battery")) as HTMLButtonElement).click();
        await tick();
        expect(document.body.textContent).toContain("Charging");

        telemetrySnapshot.set(null);
        systemInfo.set(null);
        await tick();
        expect(document.body.textContent).toContain("Waiting");
    });

    it("covers B/s speed, zero temps, fallback liveDisks, history trimming, timer, and custom groupColors", async () => {
        vi.useFakeTimers();
        try {
            settings.set({
                monitoring: { useFahrenheit: false, hasBattery: false },
                overlay: {
                    groupColors: {
                        cpu: "#111111",
                        gpu: "#222222",
                        ram: "#333333",
                        disk: "#444444",
                        network: "#555555",
                        battery: "#666666",
                    },
                },
            } as unknown as SettingsDto);

            systemInfo.set({
                cpu: "",
                gpus: [{ name: "Integrated GPU", vendor: "AMD", dedicated: false }],
                disks: [],
            } as unknown as SystemInfo);

            component = mount(DashboardPage, { target: document.body });
            await tick();

            // Trigger interval callback
            vi.advanceTimersByTime(1000);

            // Push > 30 history points and exercise 0 / <1024 B/s branches
            for (let i = 0; i < 32; i++) {
                telemetrySnapshot.set({
                    cpuUsagePct: i,
                    cpuTempPackageC: 0,
                    cpuFreqGhz: 0,
                    cpuPackagePowerW: 0,
                    ramUsagePct: i,
                    ramUsedGb: 0,
                    gpuUsagePct: i,
                    gpuTempC: 0,
                    gpuVramUsedMb: 0,
                    gpuFreqMHz: 0,
                    gpuPowerW: 0,
                    netDownBps: 500,
                    netUpBps: 200,
                    netInterfaceName: "",
                    netTotalBytes: 0,
                    diskReadMbps: 0,
                    diskWriteMbps: 0,
                    primaryDiskType: "",
                    disks: [{ id: "disk0", label: "RawDisk0", busType: "", readMBps: 1, writeMBps: 2 }],
                    batteryPct: 0,
                    batteryIsCharging: false,
                    isOnACPower: false,
                    batteryChargeRateW: 0,
                    gpuProcesses: [],
                } as unknown as TelemetrySnapshotDto);
                await tick();
            }

            expect(document.body.textContent).toContain("500 B/s");
            expect(document.body.textContent).toContain("--");

            const storageBtn = Array.from(document.body.querySelectorAll("button.tile-card"))
                .find((b) => b.textContent?.includes("Storage")) as HTMLButtonElement | undefined;
            storageBtn?.click();
            await tick();
            expect(document.body.textContent).toContain("RawDisk0");
        } finally {
            vi.useRealTimers();
        }
    });
});
