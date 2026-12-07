// passenger-ide.net: its pages, written once in Svelte, made in each language the site carries, into artifacts/site/built,
// from which just site (tools/site.py) takes them into site/.
import { fileURLToPath } from "node:url";
import { defineConfig } from "astro/config";
import svelte from "@astrojs/svelte";

const root = fileURLToPath(new URL("..", import.meta.url));

export default defineConfig({
    site: "https://passenger-ide.net",
    outDir: "../artifacts/site/built",
    cacheDir: "../artifacts/site/cache",
    compressHTML: false,
    devToolbar: { enabled: false },
    build: { format: "preserve" },
    vite: {
        define: { __SITE_ROOT__: JSON.stringify(root) },
        build: { assetsInlineLimit: 0 },
    },
    integrations: [svelte()],
    i18n: {
        locales: ["en", "de", "fr", "es", "it", "pt", "tr", "zh-Hans", "ja", "hi", "pa"],
        defaultLocale: "en",
        routing: { prefixDefaultLocale: false },
    },
});
