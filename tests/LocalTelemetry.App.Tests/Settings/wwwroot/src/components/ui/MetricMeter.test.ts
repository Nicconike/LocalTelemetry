import { mount, unmount, tick } from 'svelte';
import { describe, it, expect, beforeEach, afterEach } from 'vitest';
import MetricMeter from '../../../../../../../src/LocalTelemetry.App/Settings/wwwroot/src/components/ui/MetricMeter.svelte';

describe('MetricMeter.svelte', () => {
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

    it('renders normal, warn, crit, and clamped zero-max states', async () => {
        component = mount(MetricMeter, {
            target: document.body,
            props: { value: 40, max: 100, warnAt: 75, critAt: 90, color: '#22c55e' },
        });
        await tick();
        let fill = document.querySelector('.meter-fill') as HTMLElement;
        expect(fill.classList.contains('warn')).toBe(false);
        expect(fill.classList.contains('crit')).toBe(false);
        expect(fill.style.width).toBe('40.0%');

        unmount(component);
        component = mount(MetricMeter, {
            target: document.body,
            props: { value: 80, max: 100, warnAt: 75, critAt: 90 },
        });
        await tick();
        fill = document.querySelector('.meter-fill') as HTMLElement;
        expect(fill.classList.contains('warn')).toBe(true);

        unmount(component);
        component = mount(MetricMeter, {
            target: document.body,
            props: { value: 95, max: 100, warnAt: 75, critAt: 90 },
        });
        await tick();
        fill = document.querySelector('.meter-fill') as HTMLElement;
        expect(fill.classList.contains('crit')).toBe(true);

        unmount(component);
        component = mount(MetricMeter, {
            target: document.body,
            props: { value: 50, max: 0 },
        });
        await tick();
        fill = document.querySelector('.meter-fill') as HTMLElement;
        expect(fill.style.width).toBe('0.0%');
    });
});
