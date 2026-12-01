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
import './custom.css';

function extractDocVersion(pathname: string): string {
    const match = /(?:^|\/)(v\d[\w.-]*)(?:\/|$)/.exec(pathname);
    return match ? match[1] : 'Latest';
}

let currentDocVersion = typeof window !== 'undefined' ? extractDocVersion(window.location.pathname) : 'Latest';

async function checkAndTrack404(path: string): Promise<void> {
    await nextTick();
    const is404 =
        document.title.includes('404') ||
        document.title.toLowerCase().includes('page not found') ||
        document.querySelector('.VPNotFound') !== null;

    if (is404) {
        track404(path || window.location.pathname, document.referrer);
    }
}

export default {
    extends: DefaultTheme,
    Layout() {
        return h(DefaultTheme.Layout, null, {
            'doc-before': () => h(VersionBanner),
            'doc-after': () => h(PageFeedback),
            'layout-bottom': () => [h(BackToTop), h(MermaidViewer)]
        });
    },
    enhanceApp({ app, router }: EnhanceAppContext) {
        app.component('Mermaid', Mermaid);
        app.component('VersionNavDropdown', VersionNavDropdown);

        if (inBrowser) {
            initTelemetryListeners();

            // Check 404 state on initial page load after DOM hydration
            void checkAndTrack404(window.location.pathname);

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

                void checkAndTrack404(to);
            };
        }
    }
};
