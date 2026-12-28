<script>
    let {
        value = $bindable(50),
        min = 0,
        max = 100,
        step = 1,
        label = "",
        unit = "",
        defaultValue = undefined,
        oninput,
        onchange,
    } = $props();
</script>

<div class="slider-wrap">
    {#if label}
        <div class="slider-header">
            <span class="lbl">{label}</span>
            <span class="val-group">
                {#if defaultValue !== undefined && value !== defaultValue}
                    <button
                        type="button"
                        class="reset-btn"
                        title="Reset to {defaultValue}{unit}"
                        aria-label="Reset {label}"
                        onclick={() => {
                            value = defaultValue;
                            oninput?.({ currentTarget: { value: String(defaultValue) } });
                            onchange?.({ currentTarget: { value: String(defaultValue) } });
                        }}
                    >
                        ↺
                    </button>
                {/if}
                <span class="val">{value}{unit}</span>
            </span>
        </div>
    {/if}
    <input
        type="range"
        {min}
        {max}
        {step}
        bind:value
        aria-label={label}
        aria-valuemin={min}
        aria-valuemax={max}
        aria-valuenow={value}
        oninput={(e) => {
            oninput?.(e);
        }}
        {onchange}
    />
</div>

<style>
    .slider-wrap {
        display: flex;
        flex-direction: column;
        gap: var(--space-1);
    }
    .slider-header {
        display: flex;
        justify-content: space-between;
    }
    .lbl {
        font-size: var(--text-sm);
        color: var(--color-text-muted);
    }
    .val-group {
        display: inline-flex;
        align-items: center;
        gap: 6px;
    }
    .reset-btn {
        background: transparent;
        border: 1px solid var(--color-border);
        border-radius: var(--radius-sm);
        color: var(--color-text-muted);
        cursor: pointer;
        font-size: 11px;
        line-height: 1;
        padding: 1px 5px;
    }
    .reset-btn:hover {
        color: var(--color-text);
        border-color: var(--color-primary);
    }
    .val {
        font-size: var(--text-sm);
        color: var(--color-primary);
        font-variant-numeric: tabular-nums;
    }

    input[type="range"] {
        -webkit-appearance: none;
        appearance: none;
        width: 100%;
        height: 4px;
        border-radius: var(--radius-full);
        background: var(--color-surface-offset);
        outline: none;
        cursor: pointer;
    }
    input[type="range"]::-webkit-slider-thumb {
        -webkit-appearance: none;
        width: 14px;
        height: 14px;
        border-radius: var(--radius-full);
        background: var(--color-primary);
        border: 2px solid var(--color-bg);
        transition:
            background var(--transition),
            transform var(--transition);
    }
    input[type="range"]::-webkit-slider-thumb:hover {
        background: var(--color-primary-hover);
        transform: scale(1.2);
    }
    input[type="range"]:focus-visible::-webkit-slider-thumb {
        outline: 2px solid var(--color-primary);
        outline-offset: 2px;
    }
</style>
