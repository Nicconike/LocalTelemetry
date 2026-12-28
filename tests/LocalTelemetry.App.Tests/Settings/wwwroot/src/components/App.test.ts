import { mount, unmount, tick } from 'svelte';
import { get } from 'svelte/store';
import { describe, it, expect, beforeEach, afterEach } from 'vitest';
import { settings, pristineSettings, activePage, allTrafficHistory, saveStatus, taskbarSpaceModalOpen } from '../../../../../../src/LocalTelemetry.App/Settings/wwwroot/src/lib/store';
import type { SettingsDto } from '../../../../../../src/LocalTelemetry.App/Settings/wwwroot/src/lib/types';
import App from '../../../../../../src/LocalTelemetry.App/Settings/wwwroot/src/components/App.svelte';

function makePayload(): SettingsDto {
    return {
        runAtStartup: false,
        showSystemTrayIcon: true,
        enableFileLogging: true,
        systemLogLevel: 'Info',
        windowTheme: 'default',
        monitoring: {
            intervalMs: 1000,
            useFahrenheit: false,
            useNetBits: false,
            preferredNic: 'auto',
            hasBattery: false,
            trackCpu: true,
            trackGpu: true,
            trackRam: true,
            trackNet: true,
            trackDisk: true,
            trackBattery: false,
            gpuUsageSource: 'driver',
            logCpuMode: 0,
            logGpuMode: 0,
            logRamMode: 0,
            logNetMode: 0,
            logDiskMode: 0,
            logBatteryMode: 0,
        },
        overlay: {
            visible: true,
            doubleClickAction: 'none',
            position: 'left',
            offsetX: 0,
            opacity: 100,
            scale: 100,
            bgColor: '#000000',
            textColor: '#FFFFFF',
            fontSizePx: 18,
            fontBold: false,
            labelColor: '#FFFFFF',
            metricColors: {},
            groupColors: {},
            defaultMetricColors: {},
            followWindowsTheme: true,
            columns: [],
            row1: [],
            userCustomizedMetricColors: [],
            userCustomizedGroupColors: [],
        },
        alerts: {
            enabled: false,
            alertCpuTemp: false,
            alertGpuTemp: false,
            alertCpuUsage: false,
            alertRamUsage: false,
            alertGpuUsage: false,
            alertGpuVram: false,
            alertBatteryLow: false,
            alertCpuFreq: false,
            alertCpuPower: false,
            alertGpuFreq: false,
            alertGpuPower: false,
            alertDiskTemp: false,
            alertNetDaily: false,
            alertNetMonthly: false,
            cpuUsageMaxPct: 90,
            ramUsageMaxPct: 90,
            gpuUsageMaxPct: 90,
            gpuVramMaxMb: 8192,
            cpuTempMaxC: 90,
            gpuTempMaxC: 90,
            diskTempMaxC: 70,
            batteryLowPct: 20,
            cpuFreqMinMhz: 400,
            cpuPowerMaxW: 100,
            gpuFreqMinMhz: 400,
            gpuPowerMaxW: 300,
            netDailyMaxGb: 50,
            netMonthlyMaxGb: 1000,
            showToastNotif: true,
            flashOverlay: true,
            sustainedSecs: 3,
            cooldownSecs: 30,
            fireOncePerSession: false,
        },
        netUsage: { enabled: false },
        updates: { checkFrequency: 'weekly', includePrereleases: true },
    };
}

function navButton(label: string): HTMLButtonElement {
    const buttons = Array.from(document.querySelectorAll<HTMLButtonElement>('.nav-item'));
    const match = buttons.find((b) => b.textContent?.trim() === label);
    if (!match) throw new Error(`sidebar item not found: ${label}`);
    return match;
}

describe('App.svelte', () => {
    let component: ReturnType<typeof mount> | undefined;

    beforeEach(() => {
        document.body.innerHTML = '';
        settings.set(null);
        pristineSettings.set('');
        saveStatus.set('idle');
        activePage.set('alerts');
    });

    afterEach(() => {
        if (component) {
            unmount(component);
            component = undefined;
        }
        delete (globalThis as any).window?.chrome;
    });

    it('navigates directly when there are no unsaved changes', async () => {
        const payload = makePayload();
        settings.set(structuredClone(payload));
        pristineSettings.set(JSON.stringify(payload));

        component = mount(App, { target: document.body });
        await tick();

        navButton('General').click();
        await tick();

        expect(get(activePage)).toBe('general');
        expect(document.querySelector('.nav-modal-overlay')).toBeNull();
    });

    it('shows the unsaved-changes modal and cancel keeps the page', async () => {
        const payload = makePayload();
        settings.set(structuredClone(payload));
        pristineSettings.set(JSON.stringify(payload));

        component = mount(App, { target: document.body });
        await tick();

        const toggle = document.querySelector(
            'input[aria-label="Enable Threshold Alerts"]',
        ) as HTMLInputElement;
        toggle.checked = true;
        toggle.dispatchEvent(new Event('change'));
        await tick();

        navButton('General').click();
        await tick();

        expect(document.querySelector('.nav-modal-overlay')).not.toBeNull();
        expect(get(activePage)).toBe('alerts');

        const cancel = Array.from(document.querySelectorAll<HTMLButtonElement>('.nav-modal button')).find(
            (b) => b.textContent?.trim() === 'Cancel',
        )!;
        cancel.click();
        await tick();

        expect(document.querySelector('.nav-modal-overlay')).toBeNull();
        expect(get(activePage)).toBe('alerts');
    });

    it('discard moves to the target page and reverts unsaved changes', async () => {
        const payload = makePayload();
        settings.set(structuredClone(payload));
        pristineSettings.set(JSON.stringify(payload));

        component = mount(App, { target: document.body });
        await tick();

        const toggle = document.querySelector(
            'input[aria-label="Enable Threshold Alerts"]',
        ) as HTMLInputElement;
        toggle.checked = true;
        toggle.dispatchEvent(new Event('change'));
        await tick();

        navButton('General').click();
        await tick();
        expect(document.querySelector('.nav-modal-overlay')).not.toBeNull();

        const discard = Array.from(document.querySelectorAll<HTMLButtonElement>('.nav-modal button')).find(
            (b) => b.textContent?.trim() === 'Discard',
        )!;
        discard.click();
        await tick();

        expect(get(activePage)).toBe('general');
        expect(document.querySelector('.nav-modal-overlay')).toBeNull();
        expect(get(settings)).toEqual(payload);
    });

    it('toggling alerts on then off hides the save bar', async () => {
        const payload = makePayload();
        settings.set(payload);
        pristineSettings.set(JSON.stringify(payload));

        component = mount(App, { target: document.body });
        await tick();

        const bar = document.querySelector('.save-bar');
        expect(bar).not.toBeNull();

        const toggle = document.querySelector(
            'input[aria-label="Enable Threshold Alerts"]',
        ) as HTMLInputElement;
        expect(toggle).not.toBeNull();

        expect(bar!.classList.contains('visible')).toBe(false);

        toggle.checked = true;
        toggle.dispatchEvent(new Event('change'));
        await tick();
        expect(bar!.classList.contains('visible')).toBe(true);

        toggle.checked = false;
        toggle.dispatchEvent(new Event('change'));
        await tick();
        expect(bar!.classList.contains('visible')).toBe(false);
    });

    it('discard button in save bar reverts changes and hides save bar', async () => {
        const payload = makePayload();
        payload.alerts.enabled = true;
        settings.set(payload);
        pristineSettings.set(JSON.stringify(payload));

        component = mount(App, { target: document.body });
        await tick();

        const bar = document.querySelector('.save-bar');
        expect(bar!.classList.contains('visible')).toBe(false);

        const toggle = document.querySelector(
            'input[aria-label="Enable Threshold Alerts"]',
        ) as HTMLInputElement;
        toggle.checked = false;
        toggle.dispatchEvent(new Event('change'));
        await tick();

        expect(bar!.classList.contains('visible')).toBe(true);

        const discardBtn = document.querySelector('.save-bar .btn-discard') as HTMLButtonElement;
        expect(discardBtn).not.toBeNull();
        discardBtn.click();
        await tick();

        expect(bar!.classList.contains('visible')).toBe(false);
        expect(get(settings)?.alerts.enabled).toBe(true);
    });

    it('initializes bridge messages and handles incoming webview events', async () => {
        const postedMessages: any[] = [];
        const wv = new EventTarget();
        (wv as any).postMessage = (msg: any) => postedMessages.push(msg);
        (globalThis as any).window.chrome = {
            webview: wv,
        };

        const payload = makePayload();
        component = mount(App, { target: document.body });
        await tick();

        expect(postedMessages.some(m => m.type === 'getSettings')).toBe(true);

        // Simulate incoming settings message
        wv.dispatchEvent(new MessageEvent('message', {
            data: { type: 'settings', payload }
        }));
        await tick();
        expect(get(settings)).toEqual(payload);

        // Simulate incoming saved message
        wv.dispatchEvent(new MessageEvent('message', {
            data: { type: 'saved' }
        }));
        await tick();

        // Simulate nics
        wv.dispatchEvent(new MessageEvent('message', {
            data: { type: 'nics', payload: ['Ethernet', 'WiFi'] }
        }));
        await tick();

        // Simulate systemInfo
        wv.dispatchEvent(new MessageEvent('message', {
            data: { type: 'systemInfo', payload: { os: 'Windows 11' } }
        }));
        await tick();

        // Simulate trafficHistoryAll
        wv.dispatchEvent(new MessageEvent('message', {
            data: {
                type: 'trafficHistoryAll',
                payload: { records: [{ date: '01-10-2026', interfaceName: 'Ethernet', downBytes: 100, upBytes: 50 }], todayDown: 100, todayUp: 50 }
            }
        }));
        await tick();

        // Simulate trafficToday
        wv.dispatchEvent(new MessageEvent('message', {
            data: { type: 'trafficToday', payload: { downBytes: 200, upBytes: 100 } }
        }));
        await tick();

        // Simulate importDatResult
        wv.dispatchEvent(new MessageEvent('message', {
            data: { type: 'importDatResult', payload: { daysImported: 2 } }
        }));
        await tick();

        // Simulate windowsUsageImportResult
        wv.dispatchEvent(new MessageEvent('message', {
            data: { type: 'windowsUsageImportResult', payload: { success: true, daysImported: 3 } }
        }));
        await tick();

        delete (globalThis as any).window.chrome;
    });

    it('supports saving via Save Changes button and save & move modal action', async () => {
        const wv = new EventTarget() as any;
        wv.postMessage = vi.fn();
        (globalThis as any).window.chrome = { webview: wv };

        const payload = makePayload();
        settings.set(structuredClone(payload));
        pristineSettings.set(JSON.stringify(payload));

        component = mount(App, { target: document.body });
        await tick();

        // Modify settings to make it dirty
        settings.update(s => {
            if (s) s.monitoring.intervalMs = 2500;
            return s;
        });
        await tick();

        const saveBtn = document.querySelector('.save-bar .btn-save') as HTMLButtonElement;
        expect(saveBtn).not.toBeNull();
        saveBtn.click();
        await tick();

        // Simulate saved event from bridge to finish saving
        wv.dispatchEvent(new MessageEvent('message', {
            data: { type: 'saved' }
        }));
        await tick();

        // Re-dirty settings so navigation triggers the modal
        settings.update(s => {
            if (s) s.monitoring.intervalMs = 3000;
            return s;
        });
        await tick();

        // Try navigating while dirty to open nav modal
        navButton('Monitoring').click();
        await tick();

        const saveAndMoveBtn = Array.from(document.querySelectorAll<HTMLButtonElement>('.nav-modal button')).find(
            b => b.textContent?.trim() === 'Save'
        );
        expect(saveAndMoveBtn).toBeDefined();
        saveAndMoveBtn!.click();
        await tick();

        // Simulate saved event after modal save
        wv.dispatchEvent(new MessageEvent('message', {
            data: { type: 'saved' }
        }));
        await tick();

        expect(get(activePage)).toBe('monitoring');
    });

    it('navigates through all application pages', async () => {
        const payload = makePayload();
        settings.set(structuredClone(payload));
        pristineSettings.set(JSON.stringify(payload));

        component = mount(App, { target: document.body });
        await tick();

        const pages = ['Monitoring', 'Overlay', 'Layout', 'Network', 'Traffic', 'Alerts', 'System', 'Appearance', 'About', 'General'];
        for (const p of pages) {
            navButton(p).click();
            await tick();
            expect(get(activePage)).toBe(p.toLowerCase());
        }
    });

    it('handles modal Escape key, discard button, and invalid pristine settings', async () => {
        const wv = new EventTarget() as any;
        wv.postMessage = vi.fn();
        (globalThis as any).window.chrome = { webview: wv };

        const payload = makePayload();
        settings.set(structuredClone(payload));
        pristineSettings.set(JSON.stringify(payload));

        component = mount(App, { target: document.body });
        await tick();

        // Make dirty
        settings.update(s => {
            if (s) s.monitoring.intervalMs = 4000;
            return s;
        });
        await tick();

        // Navigate while dirty to show modal
        navButton('Monitoring').click();
        await tick();

        const modal = document.querySelector('.nav-modal') as HTMLElement;
        expect(modal).not.toBeNull();

        // Press Escape inside modal dialog
        modal.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
        await tick();
        expect(document.querySelector('.nav-modal')).toBeNull();

        // Navigate while dirty again
        navButton('Monitoring').click();
        await tick();
        const overlay = document.querySelector('.nav-modal-overlay') as HTMLElement;
        expect(overlay).not.toBeNull();

        // Press Escape on overlay
        overlay.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
        await tick();
        expect(document.querySelector('.nav-modal-overlay')).toBeNull();

        // Navigate while dirty and test modal keydown non-Escape and click
        navButton('Monitoring').click();
        await tick();
        const navOverlay = document.querySelector('.nav-modal-overlay') as HTMLElement;
        const navModal = document.querySelector('.nav-modal') as HTMLElement;
        expect(navModal).not.toBeNull();

        navOverlay.dispatchEvent(new KeyboardEvent('keydown', { key: 'Tab', bubbles: true }));
        navModal.dispatchEvent(new KeyboardEvent('keydown', { key: 'Tab', bubbles: true }));
        navModal.dispatchEvent(new MouseEvent('click', { bubbles: true }));
        await tick();

        // Click Save button in modal (covers onSaveAndMove)
        const modalSaveBtn = document.querySelector('.nav-modal .btn-save') as HTMLButtonElement;
        expect(modalSaveBtn).not.toBeNull();
        modalSaveBtn.click();
        await tick();
        expect(document.querySelector('.nav-modal')).toBeNull();

        // Simulate saved event from bridge so saving state resets
        wv.dispatchEvent(new MessageEvent('message', { data: { type: 'saved' } }));
        await tick();

        // Navigate while dirty again and test discard & move
        settings.update(s => {
            if (s) s.monitoring.intervalMs = 7777;
            return s;
        });
        await tick();
        navButton('Overlay').click();
        await tick();
        const discardBtn = document.querySelector('.nav-modal .btn-discard') as HTMLButtonElement;
        discardBtn.click();
        await tick();
        expect(get(activePage)).toBe('overlay');

        // Test bottom bar discard with invalid JSON
        const consoleErrorSpy = vi.spyOn(console, 'error').mockImplementation(() => { });
        const consoleDebugSpy = vi.spyOn(console, 'debug').mockImplementation(() => { });
        pristineSettings.set('invalid json');
        settings.update(s => {
            if (s) s.monitoring.intervalMs = 9999;
            return s;
        });
        await tick();
        const barDiscardBtn = document.querySelector('.btn-discard') as HTMLButtonElement;
        expect(barDiscardBtn).not.toBeNull();
        barDiscardBtn.click();
        await tick();
        consoleDebugSpy.mockRestore();
        consoleErrorSpy.mockRestore();

        delete (globalThis as any).window.chrome;
    });

    it('receives IPC events with null payloads gracefully', async () => {
        const wv = new EventTarget() as any;
        wv.postMessage = vi.fn();
        (globalThis as any).window.chrome = { webview: wv };

        const payload = makePayload();
        settings.set(structuredClone(payload));
        pristineSettings.set(JSON.stringify(payload));

        component = mount(App, { target: document.body });
        await tick();

        // Dispatch IPC messages with null or missing payload fields
        wv.dispatchEvent(new MessageEvent('message', { data: { type: 'nics', payload: null } }));
        wv.dispatchEvent(new MessageEvent('message', { data: { type: 'systemInfo', payload: null } }));
        wv.dispatchEvent(new MessageEvent('message', { data: { type: 'trafficMonths', payload: null } }));
        wv.dispatchEvent(new MessageEvent('message', { data: { type: 'trafficHistoryAll', payload: {} } }));
        wv.dispatchEvent(new MessageEvent('message', { data: { type: 'trafficToday', payload: {} } }));
        wv.dispatchEvent(new MessageEvent('message', { data: { type: 'importDatResult', payload: null } }));
        wv.dispatchEvent(new MessageEvent('message', { data: { type: 'windowsUsageImportResult', payload: null } }));
        wv.dispatchEvent(new MessageEvent('message', { data: { type: 'taskbarSlotChanged', payload: null } }));
        wv.dispatchEvent(new MessageEvent('message', { data: { type: 'taskbarSlotChanged', payload: 'string-payload' } }));
        wv.dispatchEvent(new MessageEvent('message', {
            data: {
                type: 'taskbarSlotChanged',
                payload: { taskbarSpaceConstrained: true, availableSlotWidth: 260 }
            }
        }));
        await tick();
        expect(get(settings)?.overlay.taskbarSpaceConstrained).toBe(true);
        expect(get(settings)?.overlay.availableSlotWidth).toBe(260);
        const saveBar = document.querySelector('.save-bar');
        expect(saveBar?.classList.contains('visible')).toBe(false);

        // When settings is null
        settings.set(null as any);
        wv.dispatchEvent(new MessageEvent('message', {
            data: {
                type: 'taskbarSlotChanged',
                payload: { taskbarSpaceConstrained: false }
            }
        }));
        await tick();
        settings.set(structuredClone(payload));
        await tick();

        // Dispatch trafficToday when multiple records exist for today
        const today = new Date();
        const todayStr = `${String(today.getDate()).padStart(2, '0')}-${String(today.getMonth() + 1).padStart(2, '0')}-${today.getFullYear()}`;
        allTrafficHistory.set([
            { date: todayStr, downBytes: 10, upBytes: 10, interfaceName: 'Ethernet', source: 'A' },
            { date: todayStr, downBytes: 20, upBytes: 20, interfaceName: 'WiFi', source: 'B' }
        ]);
        wv.dispatchEvent(new MessageEvent('message', { data: { type: 'trafficToday', payload: { downBytes: 30, upBytes: 30 } } }));
        await tick();

        // Dispatch navigate event with current page or empty page (should be ignored)
        window.dispatchEvent(new CustomEvent('navigate', { detail: 'monitoring' }));
        window.dispatchEvent(new CustomEvent('navigate', { detail: '' }));
        await tick();

        // Test Saving button state and repeated click while saving
        settings.update(s => {
            if (s) s.monitoring.intervalMs = 999;
            return s;
        });
        await tick();
        const saveBtn = document.querySelector('.btn-save') as HTMLButtonElement;
        saveBtn.click();
        await tick();
        expect(document.body.textContent).toContain('Saving changes…');

        // Repeated click while saving (covers if (saving) return)
        saveBtn.click();
        await tick();

        // Discard when pristineSettings is empty
        pristineSettings.set('');
        const discardBtn = document.querySelector('.btn-discard') as HTMLButtonElement;
        discardBtn?.click();
        await tick();

        // Switch activePage to unknown_page to cover the final empty else branch of the page routing
        activePage.set('unknown_page');
        saveStatus.set('idle');
        await tick();
        expect(document.querySelector('.content')?.children).toHaveLength(0);

        // Set saveStatus to saved when clean to cover auto-save class
        saveStatus.set('saved');
        await tick();
        expect(document.querySelector('.save-bar.auto-save')).not.toBeNull();
    });

    it('opens TaskbarSpaceModal globally when taskbarSpaceConstrained transitions to true on any page', async () => {
        const postMessageMock = vi.fn();
        (window as any).chrome = {
            webview: {
                postMessage: postMessageMock,
                addEventListener: vi.fn(),
                removeEventListener: vi.fn(),
            },
        };

        settings.set({
            windowTheme: 'dark',
            showSystemTrayIcon: true,
            overlay: {
                visible: true,
                taskbarSpaceConstrained: false,
                availableSlotWidth: 200,
                position: 'right',
                doubleClickAction: 'none',
                opacity: 100,
                scale: 100,
                fontSizePx: 18,
                fontBold: false,
                offsetX: 0,
            },
            monitoring: { pollIntervalMs: 1000, metrics: [] },
            alerts: { enabled: false },
            network: {},
            gamingOsd: {},
        } as any);
        activePage.set('layout');
        taskbarSpaceModalOpen.set(false);

        component = mount(App, { target: document.body });
        await tick();
        expect(document.querySelector('[role="dialog"]')).toBeNull();

        settings.update((s: any) => ({
            ...s,
            overlay: { ...s.overlay, taskbarSpaceConstrained: true, availableSlotWidth: 42 },
        }));
        await tick();

        const dialog = document.querySelector('[role="dialog"]');
        expect(dialog).not.toBeNull();
        expect(dialog?.textContent).toContain('Free Taskbar Space');
        expect(postMessageMock).toHaveBeenCalledWith({ type: 'getTaskbarItems' });

        // Clicking Widgets toggle inside modal sends a real boolean (not DOM Event)
        const widgetsCheckbox = dialog!.querySelector('input[type="checkbox"]') as HTMLInputElement;
        expect(widgetsCheckbox).not.toBeNull();
        widgetsCheckbox.checked = false;
        widgetsCheckbox.dispatchEvent(new Event('change', { bubbles: true }));
        await tick();
        expect(postMessageMock).toHaveBeenCalledWith({
            type: 'setTaskbarItem',
            payload: { item: 'widgets', value: false },
        });

        // Changing Search select inside modal sends numeric mode (not NaN)
        const searchSelect = dialog!.querySelector('select') as HTMLSelectElement;
        expect(searchSelect).not.toBeNull();
        searchSelect.value = '0';
        searchSelect.dispatchEvent(new Event('change', { bubbles: true }));
        await tick();
        expect(postMessageMock).toHaveBeenCalledWith({
            type: 'setTaskbarItem',
            payload: { item: 'searchMode', value: 0 },
        });
    });

    it('shows overlay space savers when Windows clutter is already hidden and applies Micro layout', async () => {
        const listeners: ((event: MessageEvent) => void)[] = [];
        const postMessageMock = vi.fn();
        (window as any).chrome = {
            webview: {
                postMessage: postMessageMock,
                addEventListener: (_: string, fn: (event: MessageEvent) => void) => {
                    listeners.push(fn);
                },
                removeEventListener: vi.fn(),
            },
        };

        settings.set({
            windowTheme: 'dark',
            showSystemTrayIcon: true,
            overlay: {
                visible: true,
                taskbarSpaceConstrained: true,
                availableSlotWidth: 50,
                layoutPreset: 'gaming',
                position: 'right',
                doubleClickAction: 'none',
                opacity: 100,
                scale: 100,
                fontSizePx: 18,
                fontBold: false,
                offsetX: 0,
            },
            monitoring: { pollIntervalMs: 1000, metrics: [] },
            alerts: { enabled: false },
            network: {},
            gamingOsd: {},
        } as any);
        activePage.set('overlay');
        taskbarSpaceModalOpen.set(true);

        component = mount(App, { target: document.body });
        await tick();

        for (const fn of listeners) {
            fn({
                data: {
                    type: 'taskbarItems',
                    payload: {
                        widgetsEnabled: false,
                        taskViewEnabled: false,
                        searchMode: 0,
                        combineButtonsAlways: true,
                    },
                },
            } as MessageEvent);
        }
        await tick();

        const dialog = document.querySelector('[role="dialog"]')!;
        expect(dialog.textContent).toContain('already hidden');

        const microBtn = Array.from(dialog.querySelectorAll('button')).find((b) =>
            b.textContent?.includes('Switch to Micro Layout'),
        ) as HTMLButtonElement;
        expect(microBtn).not.toBeUndefined();
        microBtn.click();
        await tick();

        expect(get(settings)?.overlay?.layoutPreset).toBe('micro');
    });
});

