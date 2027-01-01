    <meta charset="utf-8">
    <meta name="viewport" content="width=device-width, initial-scale=1">
    <title>{title}</title>
{#if page === "404"}    <meta name="robots" content="noindex">
    <link rel="icon" href="/favicon.svg" type="image/svg+xml">
{:else}    <meta name="description" content={description}>
    <link rel="canonical" href={here}>
{#each others as other}    <link rel="alternate" hreflang={other.hreflang} href={ORIGIN + address(page, other)}>
{/each}    <link rel="alternate" hreflang="x-default" href={ORIGIN + address(page)}>
    <link rel="icon" href="/favicon.svg" type="image/svg+xml">
    <link rel="icon" href="/favicon-32.png" type="image/png" sizes="32x32">
    <link rel="apple-touch-icon" href="/apple-touch-icon.png">
    <meta property="og:type" content="website">
    <meta property="og:site_name" content="Passenger">
    <meta property="og:locale" content={language.locale}>
{#each others.filter(other => other !== language) as other}    <meta property="og:locale:alternate" content={other.locale}>
{/each}    <meta property="og:url" content={here}>
    <meta property="og:title" content={title}>
    <meta property="og:description" content={description}>
    <meta property="og:image" content={card}>
    <meta property="og:image:type" content="image/png">
    <meta property="og:image:width" content="1200">
    <meta property="og:image:height" content="630">
    <meta property="og:image:alt" content={alt}>
    <meta name="twitter:card" content="summary_large_image">
    <meta name="twitter:site" content="@Zaneris">
    <meta name="twitter:creator" content="@Zaneris">
    <meta name="twitter:title" content={title}>
    <meta name="twitter:description" content={description}>
    <meta name="twitter:image" content={card}>
    <meta name="twitter:image:alt" content={alt}>
    <meta name="theme-color" content="#0F131C" media="(prefers-color-scheme: dark)">
    <meta name="theme-color" content="#FFFFFF" media="(prefers-color-scheme: light)">
    <meta name="theme-color" content="#2F6BF2">
{#if structured}    {@html structured}
{/if}{/if}    <link rel="stylesheet" href="/style.css">
<ScriptWords {language} />
<script>
    // A page's head in its language: its title and description, its address and each other language's, its Open Graph
    // and X cards, its JSON-LD and the words of the site's script; the not-found page has its title alone, kept from
    // search engines.
    import { ORIGIN, address } from "../site/languages.js";
    import { cardOf, languagesOf } from "../site/pages.js";
    import ScriptWords from "./ScriptWords.svelte";

    let { page, language, title, description = null, jsonLd = null, cardAlt = null } = $props();

    const here = ORIGIN + address(page, language);
    const others = languagesOf(page);
    const card = cardOf(language, page);
    const data = jsonLd && JSON.stringify({ ...jsonLd, url: here, image: card,
        ...(language.tag === "en" ? {} : { inLanguage: language.lang }) }, null, 4);
    const structured = data && `<script type="application/ld+json">\n${data}\n    <${"/"}script>`;
    const alt = cardAlt ?? "C# code in Passenger's debugger, stopped at a breakpoint with the code its values say won't run grayed and the values ahead beside it, next to the words: Step back debugging. The free IDE for C# and .NET.";
</script>
