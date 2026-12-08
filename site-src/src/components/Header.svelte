<header class="top">
    <div class="wrap">
        <a class="brand" href="/"><img src="/favicon.svg" alt="" width="28" height="28">Passenger</a>
{#if nav}        <nav aria-label={nav.label}>
            <div class="sections">
{#each nav.links as [href, words]}                <a {href}>{words}</a>
{/each}            </div>
            <a href="/agents" aria-current={page === "agents" ? "page" : undefined}>AI agents</a>
            <a href={page === "index" ? "#download" : "/#download"}>Download</a>
            <a href="https://github.com/Zaneris/passenger">GitHub</a>
        </nav>
{/if}<LanguageSwitch {page} {language} />
    </div>
</header>
<script>
    // The top bar: the brand, the page's own links (its sections, or other pages), as many as the bar has room for, the AI
    // agents, download and source links every page has, and the language switch. The not-found page has the brand and
    // the switch alone.
    import LanguageSwitch from "./LanguageSwitch.svelte";

    let { page, language, nav = null } = $props();
</script>
