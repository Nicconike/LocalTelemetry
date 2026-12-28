import { mount, unmount, tick } from 'svelte';
import { describe, it, expect, beforeEach, afterEach, vi } from 'vitest';
import { activePage, systemInfo, settings } from '../../../../../../src/LocalTelemetry.App/Settings/wwwroot/src/lib/store';
import * as bridge from '../../../../../../src/LocalTelemetry.App/Settings/wwwroot/src/lib/bridge';
import Sidebar from '../../../../../../src/LocalTelemetry.App/Settings/wwwroot/src/components/Sidebar.svelte';

describe('Sidebar.svelte', () => {
    let component: ReturnType<typeof mount> | undefined;
    let wv: EventTarget;

    beforeEach(() => {
        document.body.innerHTML = '';
        activePage.set('general');
        wv = new EventTarget();
        (wv as any).postMessage = vi.fn();
        (globalThis as any).window.chrome = { webview: wv };
        systemInfo.set({ appVersion: '1.3.0-beta.2' } as any);
        settings.set({ updates: { includePrereleases: false, checkFrequency: 'weekly' } } as any);
    });

    afterEach(() => {
        if (component) {
            unmount(component);
            component = undefined;
        }
        delete (globalThis as any).window.chrome;
        vi.restoreAllMocks();
    });

    it('renders sidebar navigation items', async () => {
        component = mount(Sidebar, { target: document.body });
        await tick();

        const items = document.querySelectorAll('.nav-item');
        expect(items.length).toBeGreaterThan(5);
        expect(document.body.textContent).toContain('General');
        expect(document.body.textContent).toContain('Monitoring');
        expect(document.body.textContent).toContain('About');
    });

    it('navigates when clicking a navigation item', async () => {
        let dispatchedPage = '';
        component = mount(Sidebar, {
            target: document.body,
            events: {
                navigate: (e: any) => {
                    dispatchedPage = e.detail;
                }
            }
        });
        await tick();

        const aboutBtn = Array.from(document.querySelectorAll<HTMLButtonElement>('.nav-item')).find((b) =>
            b.textContent?.includes('About')
        );
        expect(aboutBtn).toBeDefined();
        aboutBtn?.click();
        await tick();

        expect(dispatchedPage).toBe('about');
    });

    it('updates active state when activePage changes and handles click without listener', async () => {
        component = mount(Sidebar, { target: document.body });
        await tick();

        activePage.set('network');
        await tick();

        const networkBtn = Array.from(document.querySelectorAll<HTMLButtonElement>('.nav-item')).find((b) =>
            b.textContent?.includes('Network')
        );
        expect(networkBtn?.classList.contains('active')).toBe(true);
        expect(networkBtn?.getAttribute('aria-current')).toBe('page');

        networkBtn?.click();
        await tick();

        activePage.set('none');
        await tick();
        const activeItems = document.querySelectorAll('.nav-item.active');
        expect(activeItems).toHaveLength(0);
    });

    it('renders CTA footer with Star, Discord, and installed version', async () => {
        const { systemInfo } = await import('../../../../../../src/LocalTelemetry.App/Settings/wwwroot/src/lib/store.ts');
        systemInfo.set({ version: '1.4.0-beta.1' } as any);
        const openUrlSpy = vi.spyOn(bridge, 'openUrl').mockImplementation(() => { });
        let dispatched = '';
        component = mount(Sidebar, {
            target: document.body,
            events: {
                navigate: (e: any) => {
                    dispatched = e.detail;
                }
            }
        });
        await tick();

        const starBtn = document.querySelector<HTMLButtonElement>('.star-btn');
        const discordBtn = document.querySelector<HTMLButtonElement>('.discord-btn');
        const verBtn = document.querySelector<HTMLButtonElement>('.version-btn');

        expect(starBtn).not.toBeNull();
        expect(discordBtn).not.toBeNull();
        expect(verBtn?.textContent?.trim()).toBe('v1.4.0-beta.1');

        starBtn?.click();
        expect(openUrlSpy).toHaveBeenCalledWith('https://github.com/Nicconike/LocalTelemetry');

        discordBtn?.click();
        expect(openUrlSpy).toHaveBeenCalledWith('https://discord.gg/M2QevSgW3S');

        verBtn?.click();
        await tick();
        expect(dispatched).toBe('about');
    });

    it('keeps installed version and sets has-update class when updateCheckResult reports an update', async () => {
        const { systemInfo } = await import('../../../../../../src/LocalTelemetry.App/Settings/wwwroot/src/lib/store.ts');
        systemInfo.set({ version: '1.4.0-beta.1' } as any);
        settings.set({ updates: { includePrereleases: true, checkFrequency: 'weekly' } } as any);
        component = mount(Sidebar, { target: document.body });
        await tick();

        const verBtn = document.querySelector<HTMLButtonElement>('.version-btn');
        expect(verBtn?.textContent?.trim()).toBe('v1.4.0-beta.1');

        // Simulate update check returning a newer release
        const msgEvent = new MessageEvent('message', {
            data: {
                type: 'updateCheckResult',
                payload: {
                    isUpdateAvailable: true,
                    isPrerelease: true,
                    latestVersion: '1.4.0-beta.2',
                    currentVersion: '1.4.0-beta.1'
                }
            }
        });
        wv.dispatchEvent(msgEvent);
        await tick();

        expect(verBtn?.textContent?.trim()).toBe('v1.4.0-beta.1');
        expect(verBtn?.classList.contains('has-update')).toBe(true);
    });

    it('keeps installed version when updateCheckResult returns no update', async () => {
        const { systemInfo } = await import('../../../../../../src/LocalTelemetry.App/Settings/wwwroot/src/lib/store.ts');
        systemInfo.set({ version: '1.4.0-beta.1' } as any);
        settings.set({ updates: { includePrereleases: false, checkFrequency: 'weekly' } } as any);
        component = mount(Sidebar, { target: document.body });
        await tick();

        const msgEvent = new MessageEvent('message', {
            data: {
                type: 'updateCheckResult',
                payload: {
                    isUpdateAvailable: false,
                    isPrerelease: false,
                    latestVersion: '1.3.0',
                    currentVersion: '1.4.0-beta.1'
                }
            }
        });
        wv.dispatchEvent(msgEvent);
        await tick();

        const verBtn = document.querySelector<HTMLButtonElement>('.version-btn');
        expect(verBtn?.textContent?.trim()).toBe('v1.4.0-beta.1');
        expect(verBtn?.classList.contains('has-update')).toBe(false);
    });

    it('navigates to about page on version button click', async () => {
        let dispatched = '';
        component = mount(Sidebar, {
            target: document.body,
            events: {
                navigate: (e: any) => {
                    dispatched = e.detail;
                }
            }
        });
        await tick();

        const verBtn = document.querySelector<HTMLButtonElement>('.version-btn');
        expect(verBtn).not.toBeNull();

        verBtn?.click();
        await tick();
        expect(dispatched).toBe('about');
    });

    it('preserves installed systemInfo version and rechecks updates when includePrereleases toggles', async () => {
        const { systemInfo } = await import('../../../../../../src/LocalTelemetry.App/Settings/wwwroot/src/lib/store.ts');
        const checkSpy = vi.spyOn(bridge, 'checkForUpdates').mockImplementation(() => { });
        systemInfo.set({ version: 'v1.4.0-beta.1' } as any);
        settings.set({ updates: { includePrereleases: true, checkFrequency: 'weekly' } } as any);

        component = mount(Sidebar, { target: document.body });
        await tick();
        expect(document.querySelector('.version-btn')?.textContent?.trim()).toBe('v1.4.0-beta.1');

        settings.set({ updates: { includePrereleases: false, checkFrequency: 'weekly' } } as any);
        await tick();
        expect(document.querySelector('.version-btn')?.textContent?.trim()).toBe('v1.4.0-beta.1');
        expect(checkSpy).toHaveBeenCalledWith(true);

        systemInfo.set({ version: '1.3.0' } as any);
        await tick();
        expect(document.querySelector('.version-btn')?.textContent?.trim()).toBe('v1.3.0');
    });
});
