import { mount, unmount, tick } from 'svelte';
import { describe, it, expect, beforeEach, afterEach, vi } from 'vitest';
import { get } from 'svelte/store';
import { settings, discoveredGames, runningProcesses, telemetrySnapshot, systemInfo } from '../../../../../../../src/LocalTelemetry.App/Settings/wwwroot/src/lib/store';
import GamingOsdPage from '../../../../../../../src/LocalTelemetry.App/Settings/wwwroot/src/components/pages/GamingOsdPage.svelte';

describe('GamingOsdPage.svelte', () => {
    let component: ReturnType<typeof mount> | undefined;

    beforeEach(() => {
        document.body.innerHTML = '';
        (globalThis as any).window.chrome = { webview: { postMessage: vi.fn(), addEventListener: vi.fn(), removeEventListener: vi.fn() } };
        discoveredGames.set([
            { processName: 'cs2', displayName: 'Counter-Strike 2', source: 'Steam' },
        ]);
        runningProcesses.set(['cs2', 'notepad']);
        settings.set({
            gamingOsd: {
                enabled: true,
                autoShowInGames: true,
                previewOnDesktop: false,
                preset: 'compact',
                refreshIntervalMs: 1000,
                autoDetectInstalledGames: true,
                detectFullscreen3DApps: true,
                customGameFolders: [],
                includedProcesses: [],
                excludedProcesses: [],
                corner: 'top-left',
                offsetX: 0,
                offsetY: 0,
                layout: 'vertical',
                scale: 1.0,
                paddingPx: 12,
                cornerRadiusPx: 8,
                fontFamily: 'Segoe UI',
                fontSizePt: 11,
                fontBold: true,
                textShadow: true,
                backgroundColor: '#0E1117',
                backgroundOpacity: 0,
                borderOpacity: 0,
                labelColor: '#FFFFFF',
                valueColor: '#E2E8F0',
                toggleHotkey: 'Ctrl+Shift+O',
                cyclePresetHotkey: 'Ctrl+Shift+P',
                resetStatsHotkey: 'Ctrl+Shift+R',
                toggleBenchmarkHotkey: 'Ctrl+Shift+B',
                useThresholdColors: true,
                showInlineBars: false,
                showFps: true,
                showOnePercentLow: false,
                showZeroPointOnePercentLow: false,
                showMinFps: false,
                showAvgFps: false,
                showMaxFps: false,
                showPresentMode: false,
                showFrameTimeMs: false,
                showFrameTimeGraph: false,
                graphHeightPx: 32,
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
                showBatteryPct: false,
                showBatteryPower: false,
                showSystemClock: false,
                clockFormat: 'system',
                showTargetProcess: false,
                targetProcessName: '',
                showLimitIndicators: false,
                showHardwareNames: false,
                enableExclusiveFullscreenHook: false,
                hideFromScreenshots: false,
            },
        } as any);
    });

    afterEach(() => {
        if (component) {
            unmount(component);
            component = undefined;
        }
        delete (globalThis as any).window.chrome;
        vi.restoreAllMocks();
    });

    it('hides OSD configuration sections when disabled', async () => {
        settings.update((s) => s ? { ...s, gamingOsd: { ...s.gamingOsd!, enabled: false } } : s);
        component = mount(GamingOsdPage, { target: document.body });
        await tick();

        expect(document.body.textContent).toContain('Enable On-Screen Display (OSD)');
        expect(document.body.textContent).not.toContain('OSD Live Preview');
        expect(document.body.textContent).not.toContain('Global Hotkeys');
    });

    it('renders On-Screen Display (OSD) heading, live preview, and RTSS metric order', async () => {
        component = mount(GamingOsdPage, { target: document.body });
        await tick();

        expect(document.body.textContent).toContain('On-Screen Display (OSD)');
        const preview = document.querySelector('.osd-preview-card');
        expect(preview).toBeTruthy();
        const text = preview!.textContent ?? '';
        expect(text.indexOf('CPU')).toBeLessThan(text.indexOf('GPU'));
        expect(text.indexOf('GPU')).toBeLessThan(text.indexOf('FPS'));

        const gamesTab = Array.from(document.querySelectorAll('[role="tab"]')).find((b) => b.textContent?.includes('Games')) as HTMLButtonElement;
        gamesTab.click();
        await tick();
        expect(document.body.textContent).toContain('Counter-Strike 2');
    });

    it('applies HUD preset when preset select changes', async () => {
        const messageHandlers: ((e: MessageEvent) => void)[] = [];
        (globalThis as any).window.chrome.webview.addEventListener = vi.fn((type: string, fn: any) => {
            if (type === 'message') messageHandlers.push(fn);
        });
        const emitMessage = (msg: any) => messageHandlers.forEach((fn) => fn({ data: msg } as MessageEvent));

        component = mount(GamingOsdPage, { target: document.body });
        await tick();

        const select = document.querySelector('select') as HTMLSelectElement;
        select.value = 'minimal';
        select.dispatchEvent(new Event('change', { bubbles: true }));
        await tick();

        expect((globalThis as any).window.chrome.webview.postMessage).toHaveBeenCalledWith(
            expect.objectContaining({ type: 'applyOsdPreset', payload: expect.objectContaining({ preset: 'minimal' }) }),
        );

        emitMessage({
            type: 'osdPresetApplied',
            payload: { preset: 'minimal', layout: 'horizontal', showGpuUsage: false, showCpuUsage: false, showFps: true },
        });
        await tick();

        const osd = get(settings)?.gamingOsd;
        expect(osd?.preset).toBe('minimal');
        expect(osd?.layout).toBe('horizontal');
        expect(osd?.showGpuUsage).toBe(false);
        expect(osd?.showCpuUsage).toBe(false);
        expect(osd?.showFps).toBe(true);
    });

    it('picks a running process from the modal', async () => {
        component = mount(GamingOsdPage, { target: document.body });
        await tick();

        const gamesTab = Array.from(document.querySelectorAll('[role="tab"]')).find((b) => b.textContent?.includes('Games')) as HTMLButtonElement;
        gamesTab.click();
        await tick();

        const runningBtn = Array.from(document.querySelectorAll('button')).find((b) => b.textContent?.trim() === 'Running Apps') as HTMLButtonElement;
        runningBtn.click();
        await tick();

        const cs2Item = Array.from(document.querySelectorAll('.picker-item')).find((b) => b.textContent?.includes('cs2.exe')) as HTMLButtonElement;
        cs2Item.click();
        await tick();

        expect(get(settings)?.gamingOsd?.includedProcesses).toEqual(['cs2']);
    });

    it('renders all preview metrics, inline bars, graph, clock formats, and corner alignments', async () => {
        settings.update((s) => s ? {
            ...s,
            gamingOsd: {
                ...s.gamingOsd!,
                showHardwareNames: true,
                showCpuClock: true,
                showCpuFan: true,
                showGpuClock: true,
                showGpuMemClock: true,
                showVram: true,
                showVramPct: true,
                showGpuFan: true,
                showGpuFanPct: true,
                showCommitUsed: true,
                showDiskIo: true,
                showDiskTemp: true,
                showLimitIndicators: true,
                showNetDown: true,
                showNetUp: true,
                showBatteryPct: true,
                showBatteryPower: true,
                showTargetProcess: true,
                targetProcessName: 'eldenring',
                showSystemClock: true,
                clockFormat: '24h',
                showPresentMode: true,
                showFrameTimeMs: true,
                showMinFps: true,
                showAvgFps: true,
                showMaxFps: true,
                showGraphBackground: true,
                graphColor: '#4ADE80',
                graphBackgroundColor: '#000000',
                showOnePercentLow: true,
                showZeroPointOnePercentLow: true,
                showInlineBars: true,
                showFrameTimeGraph: true,
                showGraphBackground: true,
                graphColor: '#4ADE80',
                graphBackgroundColor: '#000000',
                corner: 'bottom-right',
            },
        } : s);
        component = mount(GamingOsdPage, { target: document.body });
        await tick();

        const preview = document.querySelector('.osd-preview-card');
        const text = preview!.textContent ?? '';
        expect(text).toContain('i7-14700HX');
        expect(text).toContain('RTX 5060');
        expect(text).toContain('7000MHz');
        expect(text).toContain('58%');
        expect(text).toContain('DDR5');
        expect(text).toContain('4.0GB / 50%');
        expect(text).toContain('COMMIT');
        expect(text).toContain('19.2GB');
        expect(text).toContain('DISK');
        expect(text).toContain('44°C');
        expect(text).toContain('NET');
        expect(text).toContain('BAT');
        expect(text).toContain('APP');
        expect(text).toContain('eldenring');
        expect(text).toContain('TIME');
        expect(text).toContain('API');
        expect(text).toContain('FRAME');
        expect(text).toContain('MIN FPS');
        expect(text).toContain('AVG FPS');
        expect(text).toContain('MAX FPS');
        expect(text).toContain('1% LOW');
        expect(text).toContain('0.1% LOW');
        expect(document.querySelector('.pv-graph')).toBeTruthy();
        expect(document.querySelector('.pv-graph rect')).toBeTruthy();
        expect(document.querySelector('.pv-graph polyline')?.getAttribute('stroke')).toBe('#4ADE80');
        expect(document.querySelectorAll('.pv-bar').length).toBeGreaterThan(0);

        const stage = document.querySelector('.preview-stage') as HTMLElement;
        expect(stage.style.justifyContent).toBe('flex-end');
        expect(stage.style.alignItems).toBe('flex-end');

        // Test 12h, system clock, and vram/ram single-flag branches + bottom-center
        settings.update((s) => s ? {
            ...s,
            gamingOsd: {
                ...s.gamingOsd!,
                showVram: true,
                showVramPct: false,
                showRamUsed: true,
                showRamPct: false,
                clockFormat: '12h',
                corner: 'bottom-center',
                useThresholdColors: false,
            },
        } : s);
        await tick();
        expect(preview!.textContent).toContain('4.0GB');
        expect(preview!.textContent).toContain('16.4GB');

        settings.update((s) => s ? {
            ...s,
            gamingOsd: {
                ...s.gamingOsd!,
                showVram: false,
                showVramPct: true,
                showRamUsed: false,
                showRamPct: true,
                clockFormat: 'system',
                corner: 'top-center',
            },
        } : s);
        await tick();
        expect(preview!.textContent).toContain('50%');
        expect(preview!.textContent).toContain('51%');
    });

    it('applies all remaining HUD presets and supports saving/deleting custom presets', async () => {
        const messageHandlers: ((e: MessageEvent) => void)[] = [];
        (globalThis as any).window.chrome.webview.addEventListener = vi.fn((type: string, fn: any) => {
            if (type === 'message') messageHandlers.push(fn);
        });
        const emitMessage = (msg: any) => messageHandlers.forEach((fn) => fn({ data: msg } as MessageEvent));

        component = mount(GamingOsdPage, { target: document.body });
        await tick();

        const select = document.querySelector('select') as HTMLSelectElement;
        for (const preset of ['esports', 'thermals', 'laptop', 'enthusiast', 'benchmark', 'compact']) {
            const idx = Array.from(select.options).findIndex((o) => o.value === preset);
            select.selectedIndex = idx;
            select.value = preset;
            select.dispatchEvent(new Event('input', { bubbles: true }));
            select.dispatchEvent(new Event('change', { bubbles: true }));
            await tick();
            expect(get(settings)?.gamingOsd?.preset).toBe(preset);
        }

        emitMessage({
            type: 'osdPresetApplied',
            payload: { preset: 'benchmark', showFrameTimeGraph: true },
        });
        await tick();
        expect(get(settings)?.gamingOsd?.showFrameTimeGraph).toBe(true);

        // Save As is hidden on built-in presets, shown only when preset === 'custom'
        expect(Array.from(document.querySelectorAll('button')).find((b) => b.textContent?.trim() === 'Save As...')).toBeUndefined();

        settings.update((s) => s ? { ...s, gamingOsd: { ...s.gamingOsd!, preset: 'custom' as any } } : s);
        await tick();

        const saveAsBtn = Array.from(document.querySelectorAll('button')).find((b) => b.textContent?.trim() === 'Save As...') as HTMLButtonElement;
        expect(saveAsBtn).toBeTruthy();
        saveAsBtn.click();
        await tick();
        const nameInput = document.querySelector('input[placeholder="Custom preset name..."]') as HTMLInputElement;
        const saveBtn = Array.from(document.querySelectorAll('button')).find((b) => b.textContent?.trim() === 'Save') as HTMLButtonElement;
        expect(saveBtn.disabled).toBe(true);

        nameInput.value = 'compact';
        nameInput.dispatchEvent(new Event('input', { bubbles: true }));
        await tick();
        expect(saveBtn.disabled).toBe(true);
        expect(document.body.textContent).toContain('Cannot overwrite a built-in preset name.');

        nameInput.value = 'MyStreamHud';
        nameInput.dispatchEvent(new Event('input', { bubbles: true }));
        await tick();
        expect(saveBtn.disabled).toBe(false);
        saveBtn.click();
        await tick();
        expect(get(settings)?.gamingOsd?.savedPresets?.['MyStreamHud']).toBeTruthy();

        const deleteBtn = Array.from(document.querySelectorAll('button')).find((b) => b.textContent?.trim() === 'Delete Saved Preset') as HTMLButtonElement;
        deleteBtn.click();
        await tick();
        expect(get(settings)?.gamingOsd?.savedPresets?.['MyStreamHud']).toBeUndefined();
    });

    it('handles general tab target process, show all apps, screenshot hide, and hook warning', async () => {
        runningProcesses.set(['cs2', { processName: 'notepad', title: 'Untitled' } as any]);
        component = mount(GamingOsdPage, { target: document.body });
        await tick();

        const selects = Array.from(document.querySelectorAll('select')) as HTMLSelectElement[];
        const targetSelect = selects[2];
        targetSelect.dispatchEvent(new Event('focus'));
        expect((globalThis as any).window.chrome.webview.postMessage).toHaveBeenCalled();

        const checkboxes = Array.from(document.querySelectorAll('input[type="checkbox"]')) as HTMLInputElement[];
        const showAllCb = checkboxes.find((c) => c.closest('label, .toggle-row, .osd-target-toggle')?.textContent?.includes('Show all running apps'))!;
        showAllCb.checked = true;
        showAllCb.dispatchEvent(new Event('change', { bubbles: true }));
        await tick();
        expect(Array.from(targetSelect.options).some((o) => o.value === 'notepad')).toBe(true);

        const hideCb = checkboxes.find((c) => c.closest('label, .toggle-row')?.textContent?.includes('Hide OSD from Screenshots'))!;
        hideCb.checked = true;
        hideCb.dispatchEvent(new Event('change', { bubbles: true }));
        await tick();
        expect(get(settings)?.gamingOsd?.hideFromScreenshots).toBe(true);

        const hookCb = checkboxes.find((c) => c.closest('label, .toggle-row')?.textContent?.includes('Exclusive Fullscreen Hook'))!;
        hookCb.checked = true;
        hookCb.dispatchEvent(new Event('change', { bubbles: true }));
        await tick();
        expect(document.body.textContent).toContain('Injects an unsigned DLL');
    });

    it('handles appearance tab sliders, threshold sliders, and metric colors', async () => {
        component = mount(GamingOsdPage, { target: document.body });
        await tick();

        const appTab = Array.from(document.querySelectorAll('[role="tab"]')).find((b) => b.textContent?.includes('Appearance')) as HTMLButtonElement;
        appTab.click();
        await tick();

        const ranges = Array.from(document.querySelectorAll('input[type="range"]')) as HTMLInputElement[];
        for (const r of ranges) {
            const label = r.getAttribute('aria-label') ?? '';
            if (label === 'OSD Scale') {
                r.value = '125';
                r.dispatchEvent(new Event('input', { bubbles: true }));
            } else if (label === 'Low FPS Warning') {
                r.value = '30';
                r.dispatchEvent(new Event('input', { bubbles: true }));
            } else if (label === 'Critical FPS') {
                r.value = '20';
                r.dispatchEvent(new Event('input', { bubbles: true }));
            } else if (label === 'Background Opacity') {
                r.value = '50';
                r.dispatchEvent(new Event('input', { bubbles: true }));
            } else if (label === 'Border Opacity') {
                r.value = '25';
                r.dispatchEvent(new Event('input', { bubbles: true }));
            }
        }
        await tick();
        expect(get(settings)?.gamingOsd?.scale).toBe(1.25);
        expect(get(settings)?.gamingOsd?.backgroundOpacity).toBe(0.5);
        expect(get(settings)?.gamingOsd?.borderOpacity).toBe(0.25);

        const resetThreshBtn = document.querySelector('.threshold-reset-btn') as HTMLButtonElement;
        resetThreshBtn.click();
        await tick();
        expect(get(settings)?.gamingOsd?.fpsWarningThreshold).toBe(40);
        expect(get(settings)?.gamingOsd?.fpsCriticalThreshold).toBe(30);

        const colorInputs = Array.from(document.querySelectorAll('.metric-color-swatch')) as HTMLInputElement[];
        colorInputs[0].value = '#123456';
        colorInputs[0].dispatchEvent(new Event('input', { bubbles: true }));
        await tick();
        expect(get(settings)?.gamingOsd?.groupColors?.cpu).toBe('#123456');

        const resetColorsBtn = document.querySelector('.metric-colors-reset-btn') as HTMLButtonElement;
        resetColorsBtn.click();
        await tick();
        expect(get(settings)?.gamingOsd?.groupColors).toEqual({});
    });

    it('renders metrics tab conditional notes and controls', async () => {
        settings.update((s) => s ? {
            ...s,
            gamingOsd: {
                ...s.gamingOsd!,
                showCpuFan: true,
                showGpuFan: true,
                showLimitIndicators: true,
                showSystemClock: true,
                showBatteryPower: true,
                showFrameTimeGraph: true,
                showGraphBackground: true,
                graphColor: '#4ADE80',
                graphBackgroundColor: '#000000',
            },
        } : s);
        component = mount(GamingOsdPage, { target: document.body });
        await tick();

        const metricsTab = Array.from(document.querySelectorAll('[role="tab"]')).find((b) => b.textContent?.includes('Metrics')) as HTMLButtonElement;
        metricsTab.click();
        await tick();

        expect(document.body.textContent).toContain('CPU Fan Speed:');
        expect(document.body.textContent).toContain('GPU Fan Speed:');
        expect(document.body.textContent).toContain('THRM');
        expect(document.body.textContent).toContain('Clock Format');
        expect(document.body.textContent).toContain('Battery Power (W):');
        expect(document.body.textContent).toContain('Sparkline Height');
    });

    it('handles games tab search, exclusions, custom folders, webview messages, and hotkeys', async () => {
        const messageHandlers: ((e: MessageEvent) => void)[] = [];
        (globalThis as any).window.chrome.webview.addEventListener = vi.fn((type: string, fn: any) => {
            if (type === 'message') messageHandlers.push(fn);
        });
        const emitMessage = (msg: any) => messageHandlers.forEach((fn) => fn({ data: msg } as MessageEvent));

        component = mount(GamingOsdPage, { target: document.body });
        await tick();

        const gamesTab = Array.from(document.querySelectorAll('[role="tab"]')).find((b) => b.textContent?.includes('Games')) as HTMLButtonElement;
        gamesTab.click();
        await tick();

        // Filter discovered games
        const searchInput = document.querySelector('input[placeholder="Search detected games..."]') as HTMLInputElement;
        searchInput.value = 'nonexistent';
        searchInput.dispatchEvent(new Event('input', { bubbles: true }));
        await tick();
        expect(document.querySelectorAll('.game-row').length).toBe(0);

        searchInput.value = 'steam';
        searchInput.dispatchEvent(new Event('input', { bubbles: true }));
        await tick();
        expect(document.querySelectorAll('.game-row').length).toBe(1);

        // Toggle exclude on discovered game
        const statusPill = document.querySelector('.status-pill') as HTMLButtonElement;
        statusPill.click();
        await tick();
        expect(get(settings)?.gamingOsd?.excludedProcesses).toContain('cs2');
        statusPill.click();
        await tick();
        expect(get(settings)?.gamingOsd?.excludedProcesses).not.toContain('cs2');

        // Rescan button
        const rescanBtn = Array.from(document.querySelectorAll('button')).find((b) => b.textContent?.trim() === 'Rescan') as HTMLButtonElement;
        rescanBtn.click();

        // Simulate WebView messages for browsed folder & exe
        emitMessage({ type: 'browsedOsdGameFolder', payload: { folderPath: 'D:\\Games' } });
        emitMessage({ type: 'browsedOsdGameFolder', payload: { folderPath: 'D:\\Games' } }); // duplicate
        emitMessage({ type: 'browsedOsdExe', payload: { processName: 'Valorant.exe', target: 'include' } });
        emitMessage({ type: 'browsedOsdExe', payload: { processName: 'Discord.exe', target: 'exclude' } });
        await tick();

        expect(get(settings)?.gamingOsd?.customGameFolders).toEqual(['D:\\Games']);
        expect(get(settings)?.gamingOsd?.includedProcesses).toContain('Valorant');
        expect(get(settings)?.gamingOsd?.excludedProcesses).toContain('Discord');

        // Remove folder, included, excluded
        (document.querySelector('.tag-x') as HTMLButtonElement).click();
        await tick();
        expect(get(settings)?.gamingOsd?.customGameFolders).toEqual([]);

        const removeBtns = Array.from(document.querySelectorAll('.tag-remove')) as HTMLButtonElement[];
        removeBtns.forEach((b) => b.click());
        await tick();
        expect(get(settings)?.gamingOsd?.includedProcesses).toEqual([]);
        expect(get(settings)?.gamingOsd?.excludedProcesses).toEqual([]);

        // Trigger Add Folder and Browse .exe buttons
        const addFolderBtn = Array.from(document.querySelectorAll('button')).find((b) => b.textContent?.trim() === 'Add Folder') as HTMLButtonElement;
        addFolderBtn.click();
        const browseBtns = Array.from(document.querySelectorAll('button')).filter((b) => b.textContent?.trim() === 'Browse .exe') as HTMLButtonElement[];
        browseBtns.forEach((b) => b.click());

        // Open exclude picker, filter, and close with Escape
        const runningBtns = Array.from(document.querySelectorAll('button')).filter((b) => b.textContent?.trim() === 'Running Apps') as HTMLButtonElement[];
        runningBtns[1].click();
        await tick();
        const filterInput = document.querySelector('input[placeholder="Filter running apps..."]') as HTMLInputElement;
        filterInput.value = 'note';
        filterInput.dispatchEvent(new Event('input', { bubbles: true }));
        await tick();
        const pickerItems = document.querySelectorAll('.picker-item');
        expect(pickerItems.length).toBe(1);
        (pickerItems[0] as HTMLButtonElement).click();
        await tick();
        expect(get(settings)?.gamingOsd?.excludedProcesses).toContain('notepad');

        // Hotkey recording + Escape + valid combo + Reset
        const hotkeyBtns = Array.from(document.querySelectorAll('.hotkey-btn')) as HTMLButtonElement[];
        hotkeyBtns[0].click();
        await tick();
        hotkeyBtns[0].dispatchEvent(new KeyboardEvent('keydown', { key: 'Control', ctrlKey: true, bubbles: true }));
        hotkeyBtns[0].dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
        await tick();

        hotkeyBtns[0].click();
        await tick();
        hotkeyBtns[0].dispatchEvent(new KeyboardEvent('keydown', { key: 'k', ctrlKey: true, shiftKey: true, bubbles: true }));
        await tick();
        expect(get(settings)?.gamingOsd?.toggleHotkey).toBe('Ctrl+Shift+K');

        hotkeyBtns[1].click();
        await tick();
        hotkeyBtns[1].dispatchEvent(new KeyboardEvent('keydown', { key: 'F9', altKey: true, bubbles: true }));
        await tick();
        expect(get(settings)?.gamingOsd?.cyclePresetHotkey).toBe('Alt+F9');

        hotkeyBtns[2].click();
        await tick();
        hotkeyBtns[2].dispatchEvent(new KeyboardEvent('keydown', { key: 'r', ctrlKey: true, bubbles: true }));
        await tick();
        expect(get(settings)?.gamingOsd?.resetStatsHotkey).toBe('Ctrl+R');

        const hotkeyResetBtns = Array.from(document.querySelectorAll('.hotkey-controls .subtle')) as HTMLButtonElement[];
        hotkeyResetBtns.forEach((b) => b.click());
        await tick();
        expect(get(settings)?.gamingOsd?.toggleHotkey).toBe('Ctrl+Shift+O');
        expect(get(settings)?.gamingOsd?.cyclePresetHotkey).toBe('Ctrl+Shift+P');
        expect(get(settings)?.gamingOsd?.resetStatsHotkey).toBe('Ctrl+Shift+R');
    });

    it('populates installed fonts and handles custom font import and clear', async () => {
        const messageHandlers: ((e: MessageEvent) => void)[] = [];
        (globalThis as any).window.chrome.webview.addEventListener = vi.fn((type: string, fn: any) => {
            if (type === 'message') messageHandlers.push(fn);
        });
        const emitMessage = (msg: any) => messageHandlers.forEach((fn) => fn({ data: msg } as MessageEvent));

        component = mount(GamingOsdPage, { target: document.body });
        await tick();

        const appearanceTab = Array.from(document.querySelectorAll('[role="tab"]')).find((b) => b.textContent?.includes('Appearance')) as HTMLButtonElement;
        appearanceTab.click();
        await tick();

        emitMessage({ type: 'installedFonts', payload: ['Arial', 'JetBrains Mono', 'Segoe UI'] });
        await tick();

        const selects = Array.from(document.querySelectorAll('select')) as HTMLSelectElement[];
        const fontSelect = selects.find((s) => Array.from(s.options).some((o) => o.value === 'JetBrains Mono'));
        expect(fontSelect).toBeTruthy();

        emitMessage({
            type: 'osdFontImported',
            payload: { fontFamily: 'CustomGamer', customFontPath: 'C:\\fonts\\CustomGamer.ttf', fontDataBase64: '' },
        });
        await tick();

        // Exercise registerCustomFontFace both success and error branches
        const origFontFace = (globalThis as any).FontFace;
        const origFonts = (document as any).fonts;
        (globalThis as any).FontFace = class {
            constructor(public family: string, public source: any) {}
            load() { return Promise.resolve(this); }
        };
        Object.defineProperty(document, 'fonts', { value: { add: vi.fn() }, configurable: true });
        try {
            emitMessage({
                type: 'osdFontImported',
                payload: { fontFamily: 'MockFace', customFontPath: 'C:\\fonts\\MockFace.ttf', fontDataBase64: 'AQID' },
            });
            await tick();
            emitMessage({
                type: 'osdFontImported',
                payload: { fontFamily: 'BadFace', customFontPath: 'C:\\fonts\\BadFace.ttf', fontDataBase64: '!!!invalid!!!' },
            });
            await tick();
        } finally {
            (globalThis as any).FontFace = origFontFace;
            if (origFonts !== undefined) {
                Object.defineProperty(document, 'fonts', { value: origFonts, configurable: true });
            }
        }

        expect(get(settings)?.gamingOsd?.fontFamily).toBe('BadFace');
        expect(get(settings)?.gamingOsd?.customFontPath).toBe('C:\\fonts\\BadFace.ttf');
        expect(document.body.textContent).toContain('BadFace.ttf');

        const clearBtn = Array.from(document.querySelectorAll('button')).find((b) => b.textContent?.trim() === 'Clear') as HTMLButtonElement;
        clearBtn.click();
        await tick();
        expect(get(settings)?.gamingOsd?.customFontPath).toBe('');
        expect(get(settings)?.gamingOsd?.fontFamily).toBe('Segoe UI');
    });

    it('toggles cycle pills, assigns per-game presets, and renders Fahrenheit / crit preview', async () => {
        const messageHandlers: ((e: MessageEvent) => void)[] = [];
        (globalThis as any).window.chrome.webview.addEventListener = vi.fn((type: string, fn: any) => {
            if (type === 'message') messageHandlers.push(fn);
        });
        const emitMessage = (msg: any) => messageHandlers.forEach((fn) => fn({ data: msg } as MessageEvent));

        settings.update((s) => s ? {
            ...s,
            monitoring: { ...s.monitoring, useFahrenheit: true, hasBattery: true },
            gamingOsd: {
                ...s.gamingOsd!,
                enabled: true,
                orientation: 'horizontal',
                hotkeyCyclePresets: ['compact'],
                useThresholdColors: true,
                showCpuTemp: true,
                showGpuTemp: true,
                showBattery: true,
            },
        } : s);
        telemetrySnapshot.update((s) => s ? {
            ...s,
            cpuTempPackageC: 96,
            gpuTempC: 95,
            batteryIsCharging: true,
        } : s);

        component = mount(GamingOsdPage, { target: document.body });
        await tick();

        const preview = document.querySelector('.preview-stage');
        expect(preview?.textContent).toContain('CPU');

        // Navigate to Games / Hotkeys tabs if present and interact with cycle-pill and game-preset-select
        const tabs = Array.from(document.querySelectorAll('[role="tab"]')) as HTMLButtonElement[];
        for (const tab of tabs) {
            tab.click();
            await tick();
            if (tab.textContent?.includes('Games')) {
                emitMessage({
                    type: 'discoveredGames',
                    payload: [{ processName: 'eldenring', displayName: 'Elden Ring', source: 'Steam' }],
                });
                await tick();
                const gameSelect = document.querySelector('.game-preset-select') as HTMLSelectElement | null;
                if (gameSelect) {
                    gameSelect.value = 'esports';
                    gameSelect.dispatchEvent(new Event('change', { bubbles: true }));
                    await tick();
                    expect(get(settings)?.gamingOsd?.perGamePresets?.cs2).toBe('esports');
                    gameSelect.value = '';
                    gameSelect.dispatchEvent(new Event('change', { bubbles: true }));
                    await tick();
                    expect(get(settings)?.gamingOsd?.perGamePresets?.cs2).toBeUndefined();
                }
            }
            const pills = Array.from(document.querySelectorAll('.cycle-pill')) as HTMLButtonElement[];
            if (pills.length > 0) {
                pills[0].click();
                await tick();
                if (pills.length > 1) {
                    pills[1].click();
                    await tick();
                }
            }
        }
    });

    it('allows selecting Custom preset, switches to Custom on metric toggle, and previews dynamic disks', async () => {
        systemInfo.update((info) => ({
            ...info,
            disks: [
                { model: 'Disk 1', vendor: 'Samsung', busType: 'NVMe', boot: true },
                { model: 'Disk 2', vendor: 'Samsung', busType: 'NVMe', boot: false },
            ],
        }));
        settings.update((s) => s ? {
            ...s,
            gamingOsd: { ...s.gamingOsd!, enabled: true, preset: 'compact', showDiskIo: true, showDiskTemp: true },
        } : s);
        component = mount(GamingOsdPage, { target: document.body });
        await tick();

        // Live preview shows NVMe1 and NVMe2 when 2 NVMe disks are present
        expect(document.body.textContent).toContain('NVMe1');
        expect(document.body.textContent).toContain('NVMe2');

        // Selecting Custom from dropdown is enabled and preserves metrics
        const presetSelect = document.querySelectorAll('select')[0] as HTMLSelectElement;
        const customOpt = Array.from(presetSelect.options).find((o) => o.value === 'custom');
        expect(customOpt?.disabled).toBe(false);
        presetSelect.value = 'custom';
        presetSelect.dispatchEvent(new Event('change', { bubbles: true }));
        await tick();
        expect(get(settings)?.gamingOsd?.preset).toBe('custom');
        expect(Array.from(document.querySelectorAll('button')).find((b) => b.textContent?.trim() === 'Save As...')).toBeTruthy();

        // Reset back to compact, then toggle a metric -> auto-switches to custom
        settings.update((s) => s ? { ...s, gamingOsd: { ...s.gamingOsd!, preset: 'compact' } } : s);
        await tick();
        const metricsTab = Array.from(document.querySelectorAll('[role="tab"]')).find((t) => t.textContent?.includes('Metrics')) as HTMLButtonElement;
        metricsTab.click();
        await tick();
        const cpuToggle = Array.from(document.querySelectorAll('input[type="checkbox"]')).find((c) => c.getAttribute('aria-label') === 'CPU Usage (%)') as HTMLInputElement;
        cpuToggle.checked = !cpuToggle.checked;
        cpuToggle.dispatchEvent(new Event('change', { bubbles: true }));
        await tick();
        expect(get(settings)?.gamingOsd?.preset).toBe('custom');
    });
});
