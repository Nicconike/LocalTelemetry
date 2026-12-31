import { defineConfig, type HeadConfig } from 'vitepress';
import type { DefaultTheme } from 'vitepress/theme';
import { MermaidMarkdown } from 'vitepress-plugin-mermaid';
import { lucideMarkdownPlugin, lucideFrontmatterPlugin } from './markdown-lucide.js';
import { versions } from './versions.mjs';

// Retrieve Umami Website ID from environment variable
const umamiWebsiteId = process.env.UMAMI_WEBSITE_ID;

// Subpath base for GitHub Pages project sites (e.g. /LocalTelemetry/)
const rawBase = process.env.VITE_BASE || '/';
const base = rawBase.endsWith('/') ? rawBase : `${rawBase}/`;

const headConfigs: HeadConfig[] = [
    ['link', { rel: 'icon', type: 'image/x-icon', href: `${base}app.ico` }],
    ['meta', { name: 'theme-color', content: '#0284c7' }],
    ['meta', { name: 'og:type', content: 'website' }],
    ['meta', { name: 'og:title', content: 'LocalTelemetry Documentation' }],
    ['meta', { name: 'og:description', content: 'Real-time hardware telemetry displayed on the Windows taskbar' }]
];

if (umamiWebsiteId && umamiWebsiteId !== 'UMAMI_WEBSITE_ID') {
    headConfigs.push(
        [
            'script',
            {},
            `window.__ltIsBot = function() {
                if (typeof navigator === 'undefined' || typeof window === 'undefined') return true;
                if (navigator.webdriver) return true;
                if (window.outerWidth === 0 && window.outerHeight === 0) return true;
                if (!navigator.languages || navigator.languages.length === 0) return true;
                if (/HeadlessChrome|PhantomJS|Playwright|Puppeteer|Selenium|WebDriver|bot|crawl|spider|slurp|lighthouse|pagespeed/i.test(navigator.userAgent)) return true;
                return false;
            };
            window.umamiBeforeSend = function(type, payload) {
                if (window.__ltIsBot()) return false;
                if (type === 'event' && payload && !payload.name && typeof document !== 'undefined' && (document.title.includes('404') || document.title.toLowerCase().includes('page not found'))) {
                    return false;
                }
                return payload;
            };
            (function() {
                if (typeof window === 'undefined' || typeof document === 'undefined' || window.__ltIsBot()) return;
                var verified = false;
                var lastTracked = '';
                var trackCurrent = function() {
                    if (!verified || !window.umami || typeof window.umami.track !== 'function') return;
                    var key = location.pathname + location.search;
                    if (key === lastTracked) return;
                    lastTracked = key;
                    window.umami.track();
                };
                window.__ltTrackOnUmamiLoad = trackCurrent;
                var verify = function() {
                    if (verified) return;
                    verified = true;
                    ['pointerdown', 'keydown', 'scroll', 'touchstart'].forEach(function(evt) {
                        window.removeEventListener(evt, verify, true);
                    });
                    trackCurrent();
                };
                ['pointerdown', 'keydown', 'scroll', 'touchstart'].forEach(function(evt) {
                    window.addEventListener(evt, verify, { capture: true, once: true, passive: true });
                });
                var scheduleDwell = function() {
                    if (document.visibilityState === 'visible') {
                        setTimeout(function() {
                            if (document.visibilityState === 'visible') verify();
                        }, 1500);
                    }
                };
                if (document.visibilityState === 'visible') {
                    scheduleDwell();
                } else {
                    document.addEventListener('visibilitychange', scheduleDwell, { once: true });
                }
                var origPushState = history.pushState;
                history.pushState = function() {
                    origPushState.apply(this, arguments);
                    setTimeout(trackCurrent, 50);
                };
                window.addEventListener('popstate', function() {
                    setTimeout(trackCurrent, 50);
                });
            })();`
        ],
        [
            'script',
            {
                defer: '',
                src: 'https://cloud.umami.is/script.js',
                'data-website-id': umamiWebsiteId,
                'data-auto-track': 'false',
                'data-before-send': 'umamiBeforeSend',
                onload: 'window.__ltTrackOnUmamiLoad && window.__ltTrackOnUmamiLoad()'
            }
        ]
    );
}

// Sidebar definitions with page links relative to each guide root
const userGuideSidebar = [
    {
        text: 'Getting Started',
        items: [
            { text: 'Overview & Introduction', link: '' },
            { text: 'Quickstart Guide', link: 'quickstart' },
            { text: 'Installation & Setup', link: 'installation' }
        ]
    },
    {
        text: 'Features & Customization',
        items: [
            { text: 'Live Telemetry Dashboard', link: 'dashboard' },
            { text: 'System Tray & Taskbar Overlay', link: 'tray-and-overlay' },
            { text: 'Gaming OSD & FPS Overlay', link: 'gaming-osd' },
            { text: 'Telemetry Metrics & Sensors', link: 'metrics-and-sensors' },
            { text: 'Threshold Alerts & Toast Notifications', link: 'alerts-and-notifications' },
            { text: 'Traffic & Network History', link: 'network-history' },
            { text: 'Svelte 5 Settings & Customization', link: 'customization' }
        ]
    },
    {
        text: 'Help & Support',
        items: [
            { text: 'Troubleshooting & FAQ', link: 'troubleshooting' }
        ]
    }
];

const developerGuideSidebar = [
    {
        text: 'Developer Overview',
        items: [
            { text: 'Architecture & System Overview', link: '' },
            { text: 'Dev Environment Setup', link: 'setup' },
            { text: 'Repository Structure', link: 'repository-structure' }
        ]
    },
    {
        text: 'Technical Deep Dives',
        items: [
            { text: 'Core Engine & Backend (.NET 11)', link: 'backend-architecture' },
            { text: 'Hardware Drivers & Sensor Polling', link: 'hardware-drivers' },
            { text: 'Win32 Taskbar Hooking & Overlay', link: 'taskbar-overlay-interop' },
            { text: 'Gaming OSD & Native Hook', link: 'gaming-osd-hook' },
            { text: 'Svelte 5 Frontend & WebView2 Bridge', link: 'frontend-webview' },
            { text: 'Standalone Notifier IPC Subsystem', link: 'notifier-ipc' }
        ]
    },
    {
        text: 'Reference & Specifications',
        items: [
            { text: 'C# Core API & Models', link: 'reference/core-api' },
            { text: 'WebView2 & Named Pipe IPC Protocol', link: 'reference/ipc-protocol' },
            { text: 'Configuration Settings Schema', link: 'reference/settings-schema' }
        ]
    },
    {
        text: 'Release & Contribution',
        items: [
            { text: 'Building & Inno Setup Packaging', link: 'building-and-packaging' },
            { text: 'CI/CD Pipelines & Workflows', link: 'ci-cd' },
            { text: 'Contributing & Coding Standards', link: 'contributing' }
        ]
    }
];

const aboutSidebar = [
    {
        text: 'About LocalTelemetry',
        items: [
            { text: 'Why I Built LocalTelemetry', link: '' },
            { text: 'Code Signing, Localization & Support', link: 'support' }
        ]
    }
];

// Expand the relative sidebar definitions into one sidebar per docs version
function buildSidebar(): DefaultTheme.Sidebar {
    const sidebar: DefaultTheme.Sidebar = {};
    for (const { link: versionBase } of versions) {
        const base = versionBase === '/' ? '/' : versionBase;
        sidebar[`${base}about/`] = aboutSidebar.map((group) => ({
            ...group,
            items: group.items.map(({ text, link }) => ({
                text,
                link: `${base}about/${link}`
            }))
        }));
        sidebar[`${base}user-guide/`] = userGuideSidebar.map((group) => ({
            ...group,
            items: group.items.map(({ text, link }) => ({
                text,
                link: `${base}user-guide/${link}`
            }))
        }));
        sidebar[`${base}developer-guide/`] = developerGuideSidebar.map((group) => ({
            ...group,
            items: group.items.map(({ text, link }) => ({
                text,
                link: `${base}developer-guide/${link}`
            }))
        }));
    }
    return sidebar;
}

export default defineConfig({
    title: 'LocalTelemetry',
    description: 'Real-time hardware telemetry displayed on the Windows taskbar',
    lang: 'en-US',
    base,
    cleanUrls: true,
    lastUpdated: true,
    head: headConfigs,

    markdown: {
        headers: {
            level: [2, 3]
        },
        config: (md) => {
            md.use(lucideMarkdownPlugin);
            md.use(MermaidMarkdown);
        }
    },

    rewrites: {
        'latest/index.md': 'index.md',
        'latest/about/:path': 'about/:path',
        'latest/user-guide/:path': 'user-guide/:path',
        'latest/developer-guide/:path': 'developer-guide/:path',
        'latest/developer-guide/reference/:path': 'developer-guide/reference/:path'
    },

    vite: {
        plugins: [lucideFrontmatterPlugin()],
        build: {
            chunkSizeWarningLimit: 3000,
            reportCompressedSize: false,
            target: 'esnext'
        }
    },

    themeConfig: {
        siteTitle: 'LocalTelemetry',
        logo: '/app.ico',

        nav: [
            { text: 'Home', link: '/' },
            {
                text: 'User Guide',
                link: '/user-guide/',
                activeMatch: String.raw`^/(?:v\d[^/]+/)?user-guide`
            },
            {
                text: 'Developer Guide',
                link: '/developer-guide/',
                activeMatch: String.raw`^/(?:v\d[^/]+/)?developer-guide`
            },
            {
                text: 'Support',
                link: '/about/support',
                activeMatch: String.raw`^/(?:v\d[^/]+/)?about/support`
            },
            {
                text: 'About',
                link: '/about/',
                activeMatch: String.raw`^/(?:v\d[^/]+/)?about(?!/support)`
            },
            {
                component: 'VersionNavDropdown'
            }
        ],

        sidebar: buildSidebar(),

        editLink: {
            pattern: 'https://github.com/Nicconike/LocalTelemetry/edit/master/docs/:path',
            text: 'Edit this page on GitHub'
        },

        docFooter: {
            prev: 'Previous page',
            next: 'Next page'
        },

        lastUpdated: {
            text: 'Last updated',
            formatOptions: {
                dateStyle: 'medium',
                timeStyle: 'short'
            }
        },

        search: {
            provider: 'local'
        },

        outline: {
            level: [2, 3],
            label: 'On this page'
        },

        returnToTopLabel: 'Return to top',
        externalLinkIcon: true,

        socialLinks: [
            { icon: 'github', link: 'https://github.com/Nicconike/LocalTelemetry' },
            { icon: 'discord', link: 'https://discord.gg/M2QevSgW3S' },
            { icon: 'x', link: 'https://x.com/Nicco_nike' }
        ],

        footer: {
            message: 'Released under the <a href="https://github.com/Nicconike/LocalTelemetry/blob/master/LICENSE" target="_blank" rel="noreferrer">GNU General Public License v3.0</a>',
            copyright: `Copyright © ${new Date().getFullYear() > 2026 ? `2026-${new Date().getFullYear()}` : '2026'} Nicconike · <a href="https://github.com/Nicconike/LocalTelemetry/blob/master/.github/PRIVACY.md" target="_blank" rel="noreferrer">Privacy Policy</a>`
        }
    }
});
