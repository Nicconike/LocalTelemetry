<script lang="ts">
    import { onMount } from "svelte";
    import {
        onMessage,
        openUrl,
        requestCheckTaskbarSpace,
        requestTaskbarItems,
        saveSettings,
        setTaskbarItem,
    } from "../../lib/bridge.ts";
    import { settings } from "../../lib/store.ts";
    import { compactMetrics, microMetrics, toColumns } from "../../lib/presets.ts";
    import type { TaskbarItemsState } from "../../lib/types.ts";
    import Toggle from "./Toggle.svelte";
    import Select from "./Select.svelte";

    let {
        open = false,
        constrained = false,
        availableSlotWidth = 0,
        onclose,
    }: {
        open: boolean;
        constrained: boolean;
        availableSlotWidth?: number;
        onclose: () => void;
    } = $props();

    let items = $state<TaskbarItemsState>({
        widgetsEnabled: true,
        taskViewEnabled: true,
        searchMode: 1,
        combineButtonsAlways: true,
        widgetsLocked: false,
    });
    let showClutterControls = $state(false);

    const searchModeOptions = [
        { value: "0", label: "Hide" },
        { value: "1", label: "Search icon only" },
        { value: "3", label: "Search icon and label" },
        { value: "2", label: "Search box" },
    ];

    const hasAnyClutter = $derived(
        (items.widgetsEnabled && !items.widgetsLocked) ||
            items.taskViewEnabled ||
            items.searchMode !== 0,
    );

    const currentPreset = $derived($settings?.overlay?.layoutPreset ?? "default");
    const currentScale = $derived($settings?.overlay?.scale ?? 100);
    const canUseCompact = $derived(
        currentPreset !== "compact" && currentPreset !== "micro",
    );
    const canUseMicro = $derived(currentPreset !== "micro");
    const canReduceScale = $derived(currentScale > 75);
    const canCombineButtons = $derived(items.combineButtonsAlways === false);
    const canMoveToSecondary = $derived(
        ($settings?.overlay?.detectedDisplays?.length ?? 0) > 1 &&
            ($settings?.overlay?.displayMode ?? "primary") === "primary",
    );
    const hasAnySpaceSaver = $derived(
        canUseCompact ||
            canUseMicro ||
            canReduceScale ||
            canCombineButtons ||
            canMoveToSecondary,
    );

    onMount(() => {
        return onMessage("taskbarItems", (payload) => {
            const data = payload as Partial<TaskbarItemsState> | null;
            if (!data) return;
            items = {
                widgetsEnabled: data.widgetsEnabled ?? items.widgetsEnabled,
                taskViewEnabled: data.taskViewEnabled ?? items.taskViewEnabled,
                searchMode:
                    typeof data.searchMode === "number"
                        ? data.searchMode
                        : items.searchMode,
                combineButtonsAlways:
                    data.combineButtonsAlways ?? items.combineButtonsAlways,
                widgetsLocked: data.widgetsLocked ?? items.widgetsLocked,
            };
        });
    });

    $effect(() => {
        if (open) {
            showClutterControls = false;
            requestTaskbarItems();
        }
    });

    function onWidgetsChange(e: Event) {
        const checked = (e.currentTarget as HTMLInputElement).checked;
        items = { ...items, widgetsEnabled: checked };
        setTaskbarItem("widgets", checked);
    }

    function onTaskViewChange(e: Event) {
        const checked = (e.currentTarget as HTMLInputElement).checked;
        items = { ...items, taskViewEnabled: checked };
        setTaskbarItem("taskView", checked);
    }

    function onSearchModeChange(e: Event) {
        const val = (e.currentTarget as HTMLSelectElement).value;
        const mode = Number.parseInt(val, 10);
        if (Number.isNaN(mode)) return;
        items = { ...items, searchMode: mode };
        setTaskbarItem("searchMode", mode);
    }

    function enableCombineButtons() {
        items = { ...items, combineButtonsAlways: true };
        setTaskbarItem("combineButtons", true);
    }

    function hideAllClutter() {
        if (items.widgetsEnabled && !items.widgetsLocked) {
            setTaskbarItem("widgets", false);
        }
        if (items.taskViewEnabled) {
            setTaskbarItem("taskView", false);
        }
        if (items.searchMode !== 0) {
            setTaskbarItem("searchMode", 0);
        }
        items = {
            ...items,
            widgetsEnabled: items.widgetsLocked ? items.widgetsEnabled : false,
            taskViewEnabled: false,
            searchMode: 0,
        };
    }

    function applyOverlayOptimization(
        updater: (overlay: NonNullable<typeof $settings>["overlay"]) => void,
    ) {
        let updatedSnapshot: typeof $settings = null;
        settings.update((s) => {
            if (!s?.overlay) return s;
            const nextOverlay = { ...s.overlay };
            updater(nextOverlay);
            updatedSnapshot = { ...s, overlay: nextOverlay };
            return updatedSnapshot;
        });
        if (updatedSnapshot) {
            saveSettings(updatedSnapshot);
            setTimeout(() => requestCheckTaskbarSpace(), 250);
        }
    }

    function switchToPreset(preset: "compact" | "micro") {
        const flat = preset === "micro" ? microMetrics : compactMetrics;
        const cols = toColumns(flat);
        applyOverlayOptimization((o) => {
            o.layoutPreset = preset;
            o.columns = cols;
        });
    }

    function reduceScale() {
        applyOverlayOptimization((o) => {
            o.scale = 75;
        });
    }

    function moveToSecondaryDisplay() {
        applyOverlayOptimization((o) => {
            o.displayMode = "secondary";
        });
    }

    function handleKeydown(e: KeyboardEvent) {
        if (open && e.key === "Escape") {
            e.preventDefault();
            onclose();
        }
    }
</script>

<svelte:window onkeydown={handleKeydown} />

{#if open}
    <!-- svelte-ignore a11y_click_events_have_key_events -->
    <div
        class="modal-backdrop"
        role="presentation"
        onclick={(e) => {
            if (e.target === e.currentTarget) onclose();
        }}
    >
        <div
            class="modal-card"
            role="dialog"
            aria-modal="true"
            aria-labelledby="taskbar-space-modal-title"
        >
            <div class="modal-header">
                <div>
                    <h3 id="taskbar-space-modal-title">Free Taskbar Space</h3>
                    <p class="modal-subtitle">
                        {#if hasAnyClutter}
                            Hide unused Windows taskbar items or shrink the
                            overlay to make room. Changes apply immediately.
                        {:else}
                            Windows taskbar clutter is already hidden, but the
                            slot is still tight. Try shrinking the overlay or
                            adjusting taskbar layout below.
                        {/if}
                    </p>
                </div>
                <button
                    type="button"
                    class="close-btn"
                    aria-label="Close"
                    onclick={onclose}
                >
                    ✕
                </button>
            </div>

            <div
                class="status-pill"
                class:status-ok={!constrained}
                role="status"
            >
                {#if constrained}
                    <span>
                        Taskbar space is currently constrained
                        {availableSlotWidth > 0
                            ? ` (${availableSlotWidth} px slot available)`
                            : ""}.
                    </span>
                {:else}
                    <span>
                        Taskbar space is now sufficient for the overlay.
                    </span>
                {/if}
            </div>

            {#if hasAnyClutter || showClutterControls}
                <div class="items-list">
                    <div class="item-row">
                        <Toggle
                            checked={items.widgetsEnabled}
                            disabled={Boolean(items.widgetsLocked)}
                            onchange={onWidgetsChange}
                            label={items.widgetsEnabled && !items.widgetsLocked
                                ? "Widgets (Recommended to hide)"
                                : "Widgets"}
                            description={items.widgetsLocked
                                ? "Protected by Windows - change in Windows Taskbar Settings"
                                : "Weather and news feed button on the taskbar"}
                        />
                    </div>

                    <div class="item-row">
                        <Toggle
                            checked={items.taskViewEnabled}
                            onchange={onTaskViewChange}
                            label="Task view"
                            description="Virtual desktops switcher button"
                        />
                    </div>

                    <div class="item-row">
                        <Select
                            value={String(items.searchMode)}
                            onchange={onSearchModeChange}
                            label="Search"
                            options={searchModeOptions}
                        />
                    </div>
                </div>
            {:else}
                <div class="clutter-cleared-row">
                    <span>
                        Windows clutter (Widgets, Task view, Search) is already
                        hidden.
                    </span>
                    <button
                        type="button"
                        class="btn-link"
                        onclick={() => (showClutterControls = true)}
                    >
                        Show controls
                    </button>
                </div>
            {/if}

            {#if constrained}
                <div class="savers-section">
                    <div class="savers-title">
                        Overlay & Taskbar Space Savers
                    </div>
                    {#if hasAnySpaceSaver}
                        <div class="savers-grid">
                            {#if canUseCompact}
                                <button
                                    type="button"
                                    class="btn-saver"
                                    onclick={() => switchToPreset("compact")}
                                >
                                    Switch to Compact Layout
                                </button>
                            {/if}
                            {#if canUseMicro}
                                <button
                                    type="button"
                                    class="btn-saver"
                                    onclick={() => switchToPreset("micro")}
                                >
                                    Switch to Micro Layout
                                </button>
                            {/if}
                            {#if canReduceScale}
                                <button
                                    type="button"
                                    class="btn-saver"
                                    onclick={reduceScale}
                                >
                                    Reduce Scale to 75%
                                </button>
                            {/if}
                            {#if canCombineButtons}
                                <button
                                    type="button"
                                    class="btn-saver"
                                    onclick={enableCombineButtons}
                                >
                                    Always Combine Taskbar Buttons
                                </button>
                            {/if}
                            {#if canMoveToSecondary}
                                <button
                                    type="button"
                                    class="btn-saver"
                                    onclick={moveToSecondaryDisplay}
                                >
                                    Move to Secondary Display
                                </button>
                            {/if}
                        </div>
                    {:else}
                        <p class="exhausted-tip">
                            All quick space savers are already applied. Unpin
                            unused taskbar apps or enable taskbar auto-hide in
                            Windows Taskbar Settings.
                        </p>
                    {/if}
                </div>
            {/if}

            <div class="modal-footer">
                <div class="footer-left">
                    {#if hasAnyClutter}
                        <button
                            type="button"
                            class="btn-secondary"
                            onclick={hideAllClutter}
                        >
                            Hide All Clutter
                        </button>
                    {/if}
                    <button
                        type="button"
                        class="btn-link"
                        onclick={() => openUrl("ms-settings:taskbar")}
                    >
                        Windows Taskbar Settings
                    </button>
                </div>
                <button type="button" class="btn-primary" onclick={onclose}>
                    Done
                </button>
            </div>
        </div>
    </div>
{/if}

<style>
    .modal-backdrop {
        position: fixed;
        inset: 0;
        z-index: 1000;
        background: rgba(0, 0, 0, 0.58);
        backdrop-filter: blur(4px);
        display: flex;
        align-items: center;
        justify-content: center;
        padding: var(--space-4);
    }

    .modal-card {
        width: 100%;
        max-width: 490px;
        background: var(--color-surface);
        border: 1px solid var(--color-divider);
        border-radius: var(--radius-lg, 12px);
        padding: var(--space-4);
        display: flex;
        flex-direction: column;
        gap: var(--space-3);
        box-shadow: 0 18px 48px rgba(0, 0, 0, 0.45);
    }

    .modal-header {
        display: flex;
        align-items: flex-start;
        justify-content: space-between;
        gap: var(--space-3);
    }

    .modal-header h3 {
        margin: 0 0 4px 0;
        font-size: var(--text-md, 15px);
        font-weight: 600;
        color: var(--color-text);
    }

    .modal-subtitle {
        margin: 0;
        font-size: var(--text-xs);
        color: var(--color-text-muted);
        line-height: 1.45;
    }

    .close-btn {
        background: transparent;
        border: 1px solid transparent;
        color: var(--color-text-muted);
        border-radius: var(--radius-sm);
        width: 26px;
        height: 26px;
        display: flex;
        align-items: center;
        justify-content: center;
        cursor: pointer;
        flex-shrink: 0;
    }
    .close-btn:hover {
        background: var(--color-surface-dynamic);
        color: var(--color-text);
    }

    .status-pill {
        padding: 8px 12px;
        border-radius: var(--radius-md);
        font-size: var(--text-xs);
        font-weight: 500;
        background: color-mix(in srgb, #f59e0b 14%, transparent);
        border: 1px solid color-mix(in srgb, #f59e0b 38%, transparent);
        color: #fbbf24;
    }

    .status-pill.status-ok {
        background: color-mix(in srgb, #22c55e 14%, transparent);
        border-color: color-mix(in srgb, #22c55e 38%, transparent);
        color: #4ade80;
    }

    .items-list {
        display: flex;
        flex-direction: column;
        gap: var(--space-2);
        padding: var(--space-2) 0;
        border-top: 1px solid var(--color-divider);
        border-bottom: 1px solid var(--color-divider);
    }

    .item-row {
        padding: 2px 0;
    }

    .clutter-cleared-row {
        display: flex;
        align-items: center;
        justify-content: space-between;
        gap: var(--space-2);
        padding: 6px 10px;
        border-radius: var(--radius-md);
        background: var(--color-surface-dynamic);
        border: 1px solid var(--color-divider);
        font-size: var(--text-xs);
        color: var(--color-text-muted);
    }

    .savers-section {
        display: flex;
        flex-direction: column;
        gap: 8px;
    }

    .savers-title {
        font-size: var(--text-xs);
        font-weight: 600;
        color: var(--color-text-muted);
        text-transform: uppercase;
        letter-spacing: 0.03em;
    }

    .savers-grid {
        display: flex;
        flex-wrap: wrap;
        gap: 6px;
    }

    .btn-saver {
        padding: 6px 10px;
        border-radius: var(--radius-md);
        background: var(--color-surface-dynamic);
        border: 1px solid var(--color-divider);
        color: var(--color-text);
        font-size: var(--text-xs);
        font-weight: 500;
        cursor: pointer;
    }
    .btn-saver:hover {
        border-color: var(--color-brand, var(--color-primary));
        background: color-mix(in srgb, var(--color-brand, var(--color-primary)) 12%, transparent);
    }

    .exhausted-tip {
        margin: 0;
        font-size: var(--text-xs);
        color: var(--color-text-muted);
        line-height: 1.45;
    }

    .modal-footer {
        display: flex;
        align-items: center;
        justify-content: space-between;
        gap: var(--space-2);
        flex-wrap: wrap;
        padding-top: 2px;
    }

    .footer-left {
        display: flex;
        align-items: center;
        gap: var(--space-2);
        flex-wrap: wrap;
    }

    .btn-primary {
        padding: 6px 16px;
        border-radius: var(--radius-md);
        background: var(--color-brand, var(--color-primary));
        border: 1px solid transparent;
        color: #091016;
        font-size: var(--text-xs);
        font-weight: 600;
        cursor: pointer;
    }
    .btn-primary:hover {
        filter: brightness(1.08);
    }

    .btn-secondary {
        padding: 6px 12px;
        border-radius: var(--radius-md);
        background: var(--color-surface-dynamic);
        border: 1px solid var(--color-divider);
        color: var(--color-text);
        font-size: var(--text-xs);
        font-weight: 500;
        cursor: pointer;
    }
    .btn-secondary:hover {
        border-color: var(--color-brand, var(--color-primary));
    }

    .btn-link {
        padding: 4px 6px;
        background: transparent;
        border: none;
        color: var(--color-text-muted);
        font-size: var(--text-xs);
        cursor: pointer;
        white-space: nowrap;
    }
    .btn-link:hover {
        color: var(--color-text);
        text-decoration: underline;
    }
</style>
