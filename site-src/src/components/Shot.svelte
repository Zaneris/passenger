<figure class={kind ? `shot ${kind}` : "shot"}>
    <picture>
{#if still}        <source media="(prefers-reduced-motion: reduce) and (prefers-color-scheme: light)" srcset="/images/{still}-light.webp" {width} {height}>
        <source media="(prefers-reduced-motion: reduce)" srcset="/images/{still}-dark.webp" {width} {height}>
{/if}        <source media="(prefers-color-scheme: light)" srcset="/images/{name}-light.webp" {width} {height}>
{#if first}        <img src="/images/{name}-dark.webp" {width} {height} fetchpriority="high" {alt}>
{:else}        <img src="/images/{name}-dark.webp" {width} {height} loading="lazy" decoding="async" {alt}>
{/if}    </picture>
{#if caption}    <figcaption>{@html caption}</figcaption>
{/if}</figure>
<script>
    // A picture of Passenger in both themes, the system's choosing which: by its name under /images (its language's own
    // where the language has it), its size, what it shows said for a screen reader, whether it is the page's first, a
    // still one in place of a moving one for whoever asks for less motion, and a caption.
    let { name, alt, width = 2400, height = 1500, first = false, still = null, caption = null, kind = null } = $props();
</script>
