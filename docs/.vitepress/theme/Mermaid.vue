<template>
    <div v-html="svg" :class="props.class"></div>
</template>

<script setup lang="ts">
import { ref, watch, nextTick, onMounted, onUnmounted } from 'vue';

let globalRenderSeq = 0;

const props = defineProps({
    graph: {
        type: String,
        required: true
    },
    id: {
        type: String,
        required: true
    },
    class: {
        type: String,
        required: false,
        default: 'mermaid'
    }
});

const svg = ref<string>('');
let observer: MutationObserver | null = null;
let renderCounter = 0;

interface MermaidApi {
    initialize: (config: Record<string, unknown>) => void;
    render: (id: string, text: string) => Promise<{ svg: string }>;
}

declare global {
    interface Window {
        mermaid?: MermaidApi;
    }
}

let mermaidScriptPromise: Promise<MermaidApi> | null = null;

function loadMermaid(src: string): Promise<MermaidApi> {
    if (typeof window === 'undefined') {
        return Promise.reject(new Error('SSR environment'));
    }
    if (window.mermaid) {
        return Promise.resolve(window.mermaid);
    }
    if (mermaidScriptPromise) {
        return mermaidScriptPromise;
    }

    mermaidScriptPromise = new Promise<MermaidApi>((resolve, reject) => {
        const existingScript = document.querySelector<HTMLScriptElement>('script[data-mermaid-runtime]');
        if (existingScript) {
            existingScript.addEventListener('load', () => {
                if (window.mermaid) resolve(window.mermaid);
                else reject(new Error('Mermaid failed to initialize'));
            });
            existingScript.addEventListener('error', () => {
                reject(new Error(`Failed to load Mermaid runtime script from ${src}`));
            });
            return;
        }

        const script = document.createElement('script');
        script.src = src;
        script.async = true;
        script.dataset.mermaidRuntime = 'true';
        script.onload = () => {
            if (window.mermaid) resolve(window.mermaid);
            else reject(new Error('Mermaid failed to initialize'));
        };
        script.onerror = () => {
            mermaidScriptPromise = null;
            reject(new Error(`Failed to load Mermaid runtime script from ${src}`));
        };
        document.head.appendChild(script);
    });

    return mermaidScriptPromise;
}

const renderChart = async () => {
    if (typeof window === 'undefined') return;

    try {
        const { withBase } = await import('vitepress');
        const mermaid = await loadMermaid(withBase('/mermaid.min.js'));
        const isDark = document.documentElement.classList.contains('dark');

        mermaid.initialize({
            startOnLoad: false,
            securityLevel: 'loose',
            theme: isDark ? 'dark' : 'default',
            themeVariables: {
                fontFamily: 'Inter, system-ui, sans-serif',
                fontSize: '13px'
            },
            flowchart: {
                useMaxWidth: true,
                htmlLabels: true,
                curve: 'basis',
                padding: 20,
                subGraphTitleMargin: {
                    top: 12,
                    bottom: 20
                }
            },
            sequence: {
                useMaxWidth: true,
                showSequenceNumbers: true
            }
        });

        await nextTick();
        const graphCode = decodeURIComponent(props.graph);
        const renderId = `${props.id}-${++globalRenderSeq}`;
        const { svg: svgCode } = await mermaid.render(renderId, graphCode);
        renderCounter += 1;
        svg.value = `${svgCode} <span style="display: none">${renderCounter}</span>`;
    } catch (err) {
        console.error(`[Mermaid] Failed to render diagram ${props.id}:`, err);
        svg.value = `<pre class="mermaid-error">${err}</pre>`;
    }
};

onMounted(async () => {
    observer = new MutationObserver(async (mutations) => {
        for (const m of mutations) {
            if (m.attributeName === 'class') {
                await renderChart();
                break;
            }
        }
    });

    observer.observe(document.documentElement, { attributes: true, attributeFilter: ['class'] });
    await renderChart();
});

watch(() => [props.graph, props.id], () => {
    void renderChart();
});

onUnmounted(() => {
    if (observer) {
        observer.disconnect();
        observer = null;
    }
});
</script>