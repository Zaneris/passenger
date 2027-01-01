<footer>
    <div class="wrap">
        <p>{note}</p>
{#if language.tag !== "en"}        <p class="machine-made">{@html word("machineMade", language)}</p>
{/if}        <nav aria-label="More">
{#if page !== "index"}            <a href="/">Home</a>
{/if}            <a href="https://github.com/Zaneris/passenger">GitHub</a>
            <a href="https://x.com/Zaneris">X (@Zaneris)</a>
{#each pages as [href, words]}            <a {href}>{words}</a>
{/each}            <a href="https://github.com/Zaneris/passenger/blob/main/LICENSE">License</a>
            <a href="https://github.com/Zaneris/passenger/blob/main/THIRD_PARTY_NOTICES.md">Third-party notices</a>
        </nav>
    </div>
</footer>
<script>
    // The foot of a page: what it says of Passenger's license (and whose trademark or foundation it is not), a translated
    // page's word that a machine translated it, and the links to every page.
    import { word } from "../site/words.js";

    let { page, language, note = "Passenger is free and open source under the MIT license." } = $props();

    const pages = [["/debugging", "Debugging"], ["/databases", "DB Deck"], ["/designers", "Designers"], ["/languages", "Languages"],
        ["/godot", "Godot"], ["/containers", "Containers and Aspire"], ["/agents", "AI agents"], ["/linux", "Linux"],
        ["/accessibility", "Accessibility"], ["/previews", "Previews"]];
</script>
