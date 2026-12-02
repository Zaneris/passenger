    <template id="site-words">
{#each keys as key}        <span data-word={key}>{@html word(key, language)}</span>
{/each}    </template>
<script>
    // The words the site's script says, in the page's language: each one a span named by its key, held in a template so
    // nothing of them shows or is read until the script takes them.
    import { shared, word } from "../site/words.js";

    let { language } = $props();

    const keys = Object.keys(shared).filter(key => shared[key].script);
</script>
