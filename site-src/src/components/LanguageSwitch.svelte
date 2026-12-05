        <details class="languages">
            <summary><Globe /><span class="label">{word("language", language)}{colonOf(language)}</span><span class="name">{language.name}</span></summary>
            <ul>
{#each LANGUAGES as other}{#if has(other, page)}                <li><a href={address(page === "404" ? "index" : page, other)} hreflang={other.hreflang} lang={other.lang} aria-current={other === language ? "true" : undefined}>{other.name}</a></li>
{:else}                <li><span class="missing"><span lang={other.lang}>{other.name}</span> <small>{word("untranslated", language)}</small></span></li>
{/if}{/each}            </ul>
        </details>
<script>
    // The language switch: a globe, named as the page's language, listing this page in each language, or said
    // untranslated in one it is not yet in.
    import Globe from "./Globe.svelte";
    import { LANGUAGES, address, colonOf } from "../site/languages.js";
    import { has } from "../site/pages.js";
    import { word } from "../site/words.js";

    let { page, language } = $props();
</script>
