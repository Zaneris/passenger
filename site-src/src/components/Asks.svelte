<ul class="asks">
{#each asks.slice(0, few ? 4 : asks.length) as [ask, does]}    <li><p class="ask">{ask}</p><p>{does}</p></li>
{/each}</ul>
<script>
    // What a person may ask their AI agent, in their own words, and what the agent then does through Passenger's tools: the
    // agents page lists them all, the home page its first four (few).
    let { few = false } = $props();

    const asks = [
        ["The app crashes when I save an empty order. Find out why.",
            "It runs the app under the debugger, stops where the exception is thrown, reads the values there, steps back through the calls that led to it and fixes the cause."],
        ["Gray out Save until the form is filled in, and check it works.",
            "It changes the code, applies it to the running app with Hot Reload, then types into the form, clicks Save and looks at a picture of the window."],
        ["Fix the failing tests.",
            "It runs the tests, reads each failure's message and stack trace, fixes the code and runs the failing ones again."],
        ["Add a currency parameter to CalculateTotal and update every call.",
            "It changes the signature across the solution as the IDE's refactoring does, every call updated, in one step you can undo."],
        ["Why does the report page take so long?",
            "It profiles a run and reads the hot spots, each with its file and line, then speeds up the slow path and profiles it again."],
        ["How many orders came in yesterday?",
            "It reads your database through DB Deck: its tables, their columns and a query's rows. Read-only, so it can't change a row."],
        ["The player falls through the floor after a jump. Why?",
            "It runs your Godot game, pauses it, steps it a frame at a time and reads the player's node and its values at each one."],
        ["Try three ways to make the import faster, and keep the best.",
            "It starts a helper for each, in a Git worktree of its own, and Passenger answers each one about its own copy of the code: who calls what, and what no longer compiles."],
        ["Checkout fails whenever the database restarts. Why?",
            "It starts your Aspire AppHost or compose services, reads each one's logs and traces, and debugs the service that fails."],
    ];
</script>
