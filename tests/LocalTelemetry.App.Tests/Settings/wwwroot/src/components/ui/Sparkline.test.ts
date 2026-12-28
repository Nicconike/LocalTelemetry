import { mount, unmount, tick } from 'svelte';
import { describe, it, expect, beforeEach, afterEach } from 'vitest';
import Sparkline from '../../../../../../../src/LocalTelemetry.App/Settings/wwwroot/src/components/ui/Sparkline.svelte';

describe('Sparkline.svelte', () => {
    let component: ReturnType<typeof mount> | undefined;

    beforeEach(() => {
        document.body.innerHTML = '';
    });

    afterEach(() => {
        if (component) {
            unmount(component);
            component = undefined;
        }
    });

    it('renders empty, single-point, and multi-point sparklines including autoScale', async () => {
        component = mount(Sparkline, {
            target: document.body,
            props: { values: [], max: 0, height: 28 },
        });
        await tick();
        const polyEmpty = document.querySelector('polyline');
        expect(polyEmpty?.getAttribute('points')).toBe('0,28 160,28');

        unmount(component);
        component = mount(Sparkline, {
            target: document.body,
            props: { values: [50], max: 100, height: 28 },
        });
        await tick();
        const polySingle = document.querySelector('polyline');
        expect(polySingle?.getAttribute('points')).toContain('0,');

        unmount(component);
        component = mount(Sparkline, {
            target: document.body,
            props: { values: [10, 40, 20, 80], autoScale: true, height: 32 },
        });
        await tick();
        const polyAuto = document.querySelector('polyline');
        expect(polyAuto?.getAttribute('points')?.split(' ').length).toBe(4);

        unmount(component);
        component = mount(Sparkline, {
            target: document.body,
            props: { values: [0, 0], autoScale: true, height: 28 },
        });
        await tick();
        expect(document.querySelector('polyline')).not.toBeNull();
    });
});
