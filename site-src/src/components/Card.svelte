<div class="card" {id}>
    <h3>{@html title}</h3>{@render children?.()}
{#if more}    <a class="more" href={more[0]}>{more[1]}</a>
{/if}</div>
<script>
    // A card of a page's grid: its title, what it says, and where to read more.
    let { title, id = undefined, more = null, children } = $props();
</script>
