<script lang="ts">
    let {
        value = 0,
        max = 100,
        warnAt = 75,
        critAt = 90,
        color = "var(--color-accent, #38bdf8)",
    }: {
        value?: number;
        max?: number;
        warnAt?: number;
        critAt?: number;
        color?: string;
    } = $props();

    let pct = $derived.by(() => {
        if (max <= 0) return 0;
        return Math.min(100, Math.max(0, (value / max) * 100));
    });

    let level = $derived.by(() => {
        if (pct >= critAt) return "crit";
        if (pct >= warnAt) return "warn";
        return "normal";
    });
</script>

<div
    class="meter-track"
    role="progressbar"
    aria-valuenow={Math.round(pct)}
    aria-valuemin={0}
    aria-valuemax={100}
>
    <div
        class="meter-fill"
        class:warn={level === "warn"}
        class:crit={level === "crit"}
        style="width: {pct.toFixed(1)}%; {level === 'normal'
            ? `background: ${color};`
            : ''}"
    ></div>
</div>

<style>
    .meter-track {
        width: 100%;
        height: 5px;
        border-radius: 999px;
        background: var(--color-surface-elevated, rgba(255, 255, 255, 0.08));
        overflow: hidden;
    }
    .meter-fill {
        height: 100%;
        border-radius: 999px;
        background: var(--color-accent, #38bdf8);
        transition: width 180ms ease-out;
    }
    .meter-fill.warn {
        background: #eab308;
    }
    .meter-fill.crit {
        background: #ef4444;
    }
</style>
