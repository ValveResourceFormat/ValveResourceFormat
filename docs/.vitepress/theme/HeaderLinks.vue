<script setup>
import { withBase } from "vitepress";

defineProps({
    screen: Boolean,
});
</script>

<template>
    <div class="header-links" :class="{ screen }">
        <nav class="site-links" aria-label="Source 2 Viewer sites">
            <!-- A target attribute stops the VitePress router handling the link -->
            <a href="https://s2v.app/release/" target="_self">Releases</a>
            <a :href="withBase('/')" aria-current="page">Docs</a>
            <a href="https://s2v.app/SchemaExplorer/" target="_self"
                >Schema Explorer</a
            >
            <a v-if="screen" href="https://www.source2.wiki">Wiki</a>
            <a v-if="screen" href="https://discord.gg/s9QQ7Wg7r4">Discord</a>
            <a
                v-if="screen"
                href="https://github.com/ValveResourceFormat/ValveResourceFormat"
                >GitHub</a
            >
        </nav>
        <a v-if="!screen" class="wiki" href="https://www.source2.wiki">Wiki</a>
        <a
            v-if="!screen"
            class="icon-link"
            href="https://discord.gg/s9QQ7Wg7r4"
            aria-label="Discord"
        >
            <svg viewBox="0 0 16 16">
                <path
                    d="M13.54 2.9a13.2 13.2 0 00-3.25-1c-.02 0-.04 0-.05.02-.15.25-.3.58-.41.83a12.18 12.18 0 00-3.66 0 8.4 8.4 0 00-.41-.83.05.05 0 00-.05-.02 13.16 13.16 0 00-3.28 1.03 13.5 13.5 0 00-2.34 9.14c1.37 1 2.7 1.61 4 2.02.01 0 .04 0 .05-.02.3-.42.58-.86.82-1.33a.05.05 0 00-.03-.07 8.76 8.76 0 01-1.25-.6.05.05 0 010-.08l.24-.2a.05.05 0 01.05 0 9.46 9.46 0 008.05 0h.05l.25.2c.03.02.02.07 0 .09-.4.23-.82.43-1.26.59a.05.05 0 00-.02.07c.24.47.51.91.81 1.33.02.02.04.03.06.02a13.23 13.23 0 004.02-2.06 13.41 13.41 0 00-2.39-9.12zm-8.2 7.31c-.78 0-1.43-.72-1.43-1.6 0-.9.64-1.62 1.44-1.62.8 0 1.45.73 1.43 1.61 0 .89-.63 1.61-1.43 1.61zm5.32 0c-.79 0-1.43-.72-1.43-1.6 0-.9.63-1.62 1.43-1.62.81 0 1.45.73 1.44 1.61 0 .89-.63 1.61-1.44 1.61z"
                />
            </svg>
        </a>
        <a
            v-if="!screen"
            class="icon-link"
            href="https://github.com/ValveResourceFormat/ValveResourceFormat"
            aria-label="GitHub"
        >
            <svg viewBox="0 0 16 16">
                <path
                    d="M8 0c4.42 0 8 3.58 8 8a8.013 8.013 0 0 1-5.45 7.59c-.4.08-.55-.17-.55-.38 0-.27.01-1.13.01-2.2 0-.75-.25-1.23-.54-1.48 1.78-.2 3.65-.88 3.65-3.95 0-.88-.31-1.59-.82-2.15.08-.2.36-1.02-.08-2.12 0 0-.67-.22-2.2.82-.64-.18-1.32-.27-2-.27-.68 0-1.36.09-2 .27-1.53-1.03-2.2-.82-2.2-.82-.44 1.1-.16 1.92-.08 2.12-.51.56-.82 1.28-.82 2.15 0 3.06 1.86 3.75 3.64 3.95-.23.2-.44.55-.51 1.07-.46.21-1.61.55-2.33-.66-.15-.24-.6-.83-1.23-.82-.67.01-.27.38.01.53.34.19.73.9.82 1.13.16.45.68 1.31 2.69.94 0 .67.01 1.3.01 1.49 0 .21-.15.45-.55.38A7.995 7.995 0 0 1 0 8c0-4.42 3.58-8 8-8Z"
                />
            </svg>
        </a>
        <a class="download" href="https://s2v.app/" target="_self">Download</a>
    </div>
</template>

<style scoped>
.header-links:not(.screen) {
    display: contents;
}

.site-links a:focus-visible,
.wiki:focus-visible,
.icon-link:focus-visible,
.download:focus-visible {
    outline: 2px solid var(--vp-c-brand-1);
    outline-offset: 3px;
}

.site-links {
    display: flex;
    gap: 1.25rem;
}

.site-links a {
    font-size: 0.875rem;
    font-weight: 500;
    line-height: normal;
    color: var(--vp-c-text-2);
}

.site-links a:hover {
    color: var(--vp-c-text-1);
}

.wiki {
    order: 1;
    margin-right: 8px;
    font-size: 0.875rem;
    font-weight: 500;
    line-height: normal;
    color: var(--vp-c-text-2);
}

.wiki:hover {
    color: var(--vp-c-text-1);
}

/* Arrow marking a link to another site */
.wiki::after {
    content: "";
    width: 11px;
    height: 11px;
    margin-left: 4px;
    background: currentColor;
    opacity: 0.7;
    mask-image: url("data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 24 24'%3E%3Cpath d='M9 5v2h6.59L4 18.59 5.41 20 17 8.41V15h2V5H9z'/%3E%3C/svg%3E");
}

.site-links a[aria-current="page"],
.site-links a[aria-current="page"]:hover {
    color: var(--vp-c-brand-1);
}

.icon-link {
    order: 2;
    flex-shrink: 0;
    width: 36px;
    height: 36px;
    color: var(--vp-c-text-2);
}

.icon-link:hover {
    color: var(--vp-c-text-1);
}

.icon-link svg {
    width: 20px;
    height: 20px;
    fill: currentColor;
}

.download {
    position: relative;
    order: 4;
    margin-left: 33px;
    padding: 7px 1.1rem;
    border-radius: 8px;
    font-size: 1rem;
    font-weight: 700;
    line-height: 1.5;
    color: var(--download-text);
    background: color-mix(in srgb, var(--vp-c-brand-1) 15%, transparent);
}

/* Short divider between the icons and the Download button */
.header-links:not(.screen) .download::before {
    content: "";
    position: absolute;
    top: calc(50% - 12px);
    left: -17px;
    width: 1px;
    height: 24px;
    background: var(--vp-c-divider);
}

.download:hover {
    text-decoration: underline;
    background: color-mix(in srgb, var(--vp-c-brand-1) 25%, transparent);
}

.header-links:not(.screen) .site-links,
.header-links:not(.screen) .wiki,
.header-links:not(.screen) .icon-link,
.header-links:not(.screen) .download {
    display: none;
}

@media (min-width: 768px) {
    .header-links:not(.screen) .site-links {
        display: flex;
        order: -1;
        margin-left: 20px;
        margin-right: 16px;
    }
}

@media (min-width: 1101px) {
    .header-links:not(.screen) .wiki {
        display: flex;
        align-items: center;
    }

    .header-links:not(.screen) .icon-link {
        display: flex;
        justify-content: center;
        align-items: center;
    }
}

@media (min-width: 961px) {
    .header-links:not(.screen) .download {
        display: block;
    }
}

.screen .site-links {
    flex-direction: column;
    gap: 0;
    padding: 0;
}

.screen .site-links a {
    border-bottom: 1px solid var(--vp-c-divider);
    padding: 12px 0 11px;
    line-height: 24px;
    color: var(--vp-c-text-1);
}

.screen .site-links a[aria-current="page"] {
    color: var(--vp-c-brand-1);
}

.screen .download {
    display: inline-block;
    margin: 16px 0 0;
}
</style>
