import { mount, unmount, tick } from 'svelte';
import { describe, it, expect, beforeEach, afterEach, vi } from 'vitest';
import { get } from 'svelte/store';
import { settings } from '../../../../../../../src/LocalTelemetry.App/Settings/wwwroot/src/lib/store';
import TaskbarSpaceModal from '../../../../../../../src/LocalTelemetry.App/Settings/wwwroot/src/components/ui/TaskbarSpaceModal.svelte';

describe('TaskbarSpaceModal.svelte', () => {
    let component: ReturnType<typeof mount> | undefined;
    let messageHandlers: ((e: MessageEvent) => void)[];
    let postMessage: ReturnType<typeof vi.fn>;

    beforeEach(() => {
        document.body.innerHTML = '';
        messageHandlers = [];
        postMessage = vi.fn();
        (globalThis as any).window.chrome = {
            webview: {
                postMessage,
                addEventListener: vi.fn((type: string, fn: any) => {
                    if (type === 'message') messageHandlers.push(fn);
                }),
                removeEventListener: vi.fn(),
            },
        };
        settings.set({
            overlay: {
                layoutPreset: 'default',
                scale: 100,
                displayMode: 'primary',
                detectedDisplays: [{ id: 'primary' }, { id: 'display_2' }],
                columns: [['cpu_pct']],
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

    it('renders clutter controls, handles taskbarItems messages, space savers, and close actions', async () => {
        const onclose = vi.fn();
        component = mount(TaskbarSpaceModal, {
            target: document.body,
            props: { open: true, constrained: true, availableSlotWidth: 140, onclose },
        });
        await tick();

        expect(document.body.textContent).toContain('Free Taskbar Space');
        expect(document.body.textContent).toContain('140 px slot available');

        // Emit taskbarItems message
        messageHandlers.forEach((fn) =>
            fn({
                data: {
                    type: 'taskbarItems',
                    payload: {
                        widgetsEnabled: true,
                        taskViewEnabled: true,
                        searchMode: 1,
                        combineButtonsAlways: false,
                        widgetsLocked: false,
                    },
                },
            } as MessageEvent),
        );
        await tick();

        // Toggle widgets & taskView, change searchMode
        const checkboxes = Array.from(document.querySelectorAll('input[type="checkbox"]')) as HTMLInputElement[];
        checkboxes[0].checked = false;
        checkboxes[0].dispatchEvent(new Event('change', { bubbles: true }));
        checkboxes[1].checked = false;
        checkboxes[1].dispatchEvent(new Event('change', { bubbles: true }));

        const select = document.querySelector('select') as HTMLSelectElement;
        select.value = '2';
        select.dispatchEvent(new Event('change', { bubbles: true }));
        await tick();

        expect(postMessage).toHaveBeenCalledWith({ type: 'setTaskbarItem', payload: { item: 'widgets', value: false } });
        expect(postMessage).toHaveBeenCalledWith({ type: 'setTaskbarItem', payload: { item: 'taskView', value: false } });
        expect(postMessage).toHaveBeenCalledWith({ type: 'setTaskbarItem', payload: { item: 'searchMode', value: 2 } });

        // Click space saver buttons
        const findBtn = (text: string) =>
            Array.from(document.querySelectorAll('button')).find((b) => b.textContent?.includes(text)) as HTMLButtonElement;

        findBtn('Always Combine Taskbar Buttons').click();
        findBtn('Reduce Scale to 75%').click();
        findBtn('Move to Secondary Display').click();
        findBtn('Switch to Compact Layout').click();
        findBtn('Switch to Micro Layout').click();
        await tick();

        expect(get(settings)?.overlay?.scale).toBe(75);
        expect(get(settings)?.overlay?.displayMode).toBe('secondary');
        expect(get(settings)?.overlay?.layoutPreset).toBe('micro');

        // Hide all clutter, then click Show controls
        messageHandlers.forEach((fn) =>
            fn({
                data: {
                    type: 'taskbarItems',
                    payload: { widgetsEnabled: true, taskViewEnabled: true, searchMode: 1, widgetsLocked: false },
                },
            } as MessageEvent),
        );
        await tick();

        findBtn('Hide All').click();
        await tick();
        expect(document.body.textContent).toContain('Show controls');

        findBtn('Show controls').click();
        await tick();

        // Escape key & backdrop click & Close button
        window.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
        (document.querySelector('.modal-backdrop') as HTMLElement).click();
        (document.querySelector('.close-btn') as HTMLButtonElement).click();
        expect(onclose).toHaveBeenCalledTimes(3);
    });
});
