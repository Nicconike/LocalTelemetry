<script lang="ts">
    let {
        values = [],
        max = 100,
        autoScale = false,
        color = "var(--color-accent, #38bdf8)",
        height = 28,
    }: {
        values?: number[];
        max?: number;
        autoScale?: boolean;
        color?: string;
        height?: number;
    } = $props();

    const width = 160;

    let safeMax = $derived.by(() => {
        if (autoScale && values && values.length > 0) {
            const peak = Math.max(...values);
            return peak > 0 ? peak * 1.15 : 1;
        }
        return max > 0 ? max : 100;
    });

    let points = $derived.by(() => {
        if (!values || values.length === 0) {
            return `0,${height} ${width},${height}`;
        }
        if (values.length === 1) {
            const y =
                height -
                Math.min(1, Math.max(0, values[0] / safeMax)) * (height - 4) -
                2;
            return `0,${y.toFixed(1)} ${width},${y.toFixed(1)}`;
        }
        const step = width / (values.length - 1);
        return values
            .map((v, i) => {
                const x = i * step;
                const clamped = Math.min(1, Math.max(0, v / safeMax));
                const y = height - clamped * (height - 4) - 2;
                return `${x.toFixed(1)},${y.toFixed(1)}`;
            })
            .join(" ");
    });

    let areaPoints = $derived(`0,${height} ${points} ${width},${height}`);
</script>

<svg
    class="sparkline"
    style="height: {height}px"
    viewBox="0 0 {width} {height}"
    preserveAspectRatio="none"
    aria-hidden="true"
>
    <polygon points={areaPoints} fill={color} fill-opacity="0.14" />
    <polyline
        {points}
        fill="none"
        stroke={color}
        stroke-width="1.75"
        stroke-linecap="round"
        stroke-linejoin="round"
    />
</svg>

<style>
    .sparkline {
        width: 100%;
        display: block;
    }
</style>
