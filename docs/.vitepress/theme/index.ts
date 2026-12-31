import { h, nextTick } from 'vue';
import DefaultTheme from 'vitepress/theme';
import { inBrowser, type EnhanceAppContext } from 'vitepress';
import PageFeedback from './PageFeedback.vue';
import BackToTop from './BackToTop.vue';
import VersionBanner from './VersionBanner.vue';
import MermaidViewer from './MermaidViewer.vue';
import Mermaid from './Mermaid.vue';
import VersionNavDropdown from './VersionNavDropdown.vue';
import { initTelemetryListeners, resetScrollTracking, track404, trackEvent } from './telemetry.js';
import { versions } from '../versions.mjs';
import './custom.css';

function extractDocVersion(pathname: string): string {
    const match = /(?:^|\/)(v\d[\w.-]*)(?:\/|$)/.exec(pathname);
    return match ? match[1] : 'Latest';
}

function normalizeBase(base: string): string {
    const withLeading = base.startsWith('/') ? base : `/${base}`;
    return withLeading.endsWith('/') ? withLeading : `${withLeading}/`;
}

function resolveLegacyRedirect(pathname: string, base: string): string | null {
    const normalizedBase = normalizeBase(base);
    let relPath = pathname;
    if (normalizedBase !== '/' && relPath.startsWith(normalizedBase)) {
        relPath = '/' + relPath.slice(normalizedBase.length);
    }

    // Redirect removed/superseded versioned URLs (e.g. /v1.2.0/about -> /about)
    const versionMatch = /^\/(v\d[^/]+)(\/.*)?$/.exec(relPath);
    if (versionMatch) {
        const versionTag = versionMatch[1];
        const isActiveVersion = versions.some((v) => v.text === versionTag);
        if (!isActiveVersion) {
            const subPath = (versionMatch[2] || '/').replace(/^\//, '');
            return `${normalizedBase}${subPath}`;
        }
    }

    // Redirect legacy unprefixed /reference/* paths to /developer-guide/reference/*
    if (relPath.startsWith('/reference/')) {
        return `${normalizedBase}developer-guide${relPath}`;
    }

    return null;
}

let currentDocVersion = typeof window !== 'undefined' ? extractDocVersion(window.location.pathname) : 'Latest';
const tracked404Paths = new Set<string>();

async function adjustTableColumnWidths(): Promise<void> {
    await nextTick();
    const tables = document.querySelectorAll<HTMLTableElement>('.vp-doc table');
    for (const table of tables) {
        const rows = Array.from(table.rows);
        if (rows.length === 0) continue;
        const colCount = rows[0].cells.length;
        if (colCount <= 1) continue;

        const maxLengths = new Array<number>(colCount).fill(0);
        const totalLengths = new Array<number>(colCount).fill(0);

        for (const row of rows) {
            for (let c = 0; c < colCount; c++) {
                const cell = row.cells[c];
                if (!cell) continue;
                const len = (cell.textContent ?? '').trim().length;
                if (len > maxLengths[c]) maxLengths[c] = len;
                totalLengths[c] += len;
            }
        }

        const weights = new Array<number>(colCount).fill(0);
        let weightSum = 0;
        for (let c = 0; c < colCount; c++) {
            if (maxLengths[c] <= 16) {
                weights[c] = 0;
            } else {
                const avg = totalLengths[c] / rows.length;
                const w = Math.max(12, avg * 1.3 + maxLengths[c] * 0.25);
                weights[c] = w;
                weightSum += w;
            }
        }

        for (let rIdx = 0; rIdx < rows.length; rIdx++) {
            const row = rows[rIdx];
            for (let c = 0; c < colCount; c++) {
                const cell = row.cells[c];
                if (!cell) continue;
                cell.classList.remove('col-compact', 'col-medium', 'col-expand', 'col-flex');
                cell.style.width = '';
                if (weights[c] === 0 && weightSum > 0) {
                    cell.classList.add('col-compact');
                } else {
                    cell.classList.add('col-flex');
                    if (rIdx === 0 && weightSum > 0) {
                        const pct = Math.round((weights[c] / weightSum) * 100);
                        cell.style.width = `${pct}%`;
                    }
                }
            }
        }
    }
}

async function checkAndTrack404(path: string, router: EnhanceAppContext['router'], base: string): Promise<void> {
    await nextTick();
    const is404 =
        document.title.includes('404') ||
        document.title.toLowerCase().includes('page not found') ||
        document.querySelector('.NotFound, .VPNotFound') !== null;

    if (!is404) return;

    const currentPath = path || window.location.pathname;
    const redirectTarget = resolveLegacyRedirect(currentPath, base);
    if (redirectTarget && redirectTarget !== currentPath) {
        void router.go(redirectTarget);
        return;
    }

    if (!tracked404Paths.has(currentPath)) {
        tracked404Paths.add(currentPath);
        track404(currentPath, document.referrer);
    }
}

export default {
    extends: DefaultTheme,
    Layout() {
        return h(DefaultTheme.Layout, null, {
            'doc-before': () => h(VersionBanner),
            'doc-after': () => [
                h(PageFeedback),
                h('footer', { class: 'doc-privacy-footer' }, [
                    h('div', [
                        h('span', 'Released under the '),
                        h(
                            'a',
                            {
                                href: 'https://github.com/Nicconike/LocalTelemetry/blob/master/LICENSE',
                                target: '_blank',
                                rel: 'noreferrer'
                            },
                            'GNU General Public License v3.0'
                        )
                    ]),
                    h('div', { class: 'doc-privacy-copyright' }, [
                        h(
                            'span',
                            `Copyright © ${new Date().getFullYear() > 2026 ? `2026-${new Date().getFullYear()}` : '2026'} Nicconike · `
                        ),
                        h(
                            'a',
                            {
                                href: 'https://github.com/Nicconike/LocalTelemetry/blob/master/.github/PRIVACY.md',
                                target: '_blank',
                                rel: 'noreferrer'
                            },
                            'Privacy Policy'
                        )
                    ])
                ])
            ],
            'layout-bottom': () => [h(BackToTop), h(MermaidViewer)]
        });
    },
    enhanceApp({ app, router, siteData }: EnhanceAppContext) {
        app.component('Mermaid', Mermaid);
        app.component('VersionNavDropdown', VersionNavDropdown);

        if (inBrowser) {
            initTelemetryListeners();
            const base = siteData.value?.base || '/';

            // Check 404 state and apply dynamic table column sizing on initial load
            void checkAndTrack404(window.location.pathname, router, base);
            void adjustTableColumnWidths();

            // Track client-side route transitions
            router.onAfterRouteChange = (to: string) => {
                resetScrollTracking();

                const newVersion = extractDocVersion(to);
                if (newVersion !== currentDocVersion) {
                    trackEvent('version_switch', {
                        from_version: currentDocVersion,
                        to_version: newVersion,
                        page_path: to
                    });
                    currentDocVersion = newVersion;
                }

                void checkAndTrack404(to, router, base);
                void adjustTableColumnWidths();
            };
        }
    }
};
