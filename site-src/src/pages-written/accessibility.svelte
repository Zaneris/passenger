<script module>
    export const title = "Passenger with a screen reader: accessibility in a free C# IDE";
    export const description = "What Passenger, a free C# and .NET IDE, gives you with VoiceOver, Narrator, NVDA or JAWS, from the keyboard, and at readable contrast: system by system.";
    export const modified = "2026-12-26";
    export const nav = {
        label: "Pages",
        links: [
            ["/", "Home"],
            ["#systems", "Screen readers"],
            ["#keyboard", "Keyboard"],
            ["#seeing", "Seeing"],
        ],
    };
</script>

<script>
    import Card from "../components/Card.svelte";
</script>

<main id="main">
    <div class="hero page-hero">
        <div class="wrap">
            <p class="kicker">Accessibility</p>
            <h1>A C# IDE your screen reader can read</h1>
            <p class="lede">On Windows and macOS, a screen reader reads Passenger's code editor and terminal as it reads a text field,
                hears what Passenger tells you, and finds its way round the window from the keyboard. This page says what
                each system gets today, and what isn't there yet.</p>
            <div class="actions">
                <a class="button primary" href="/#download">Download Passenger</a>
                <a class="button" href="https://github.com/Zaneris/passenger/issues">Tell us what gets in your way</a>
            </div>
        </div>
    </div>

    <div class="wrap page-body">
        <section id="systems">
            <h2>Your screen reader, system by system</h2>
            <p class="intro">Passenger draws its own editor and terminal, so on Windows and macOS it gives the screen reader
                their text itself, through the system's own accessibility interfaces.</p>
            <div class="grid">
                <Card title="Windows: Narrator, NVDA and JAWS">
                    <p>The code editor and the terminal are read through UI Automation's text pattern, as a system text field
                        is: by character, word, line and the whole text, following the caret and every selection, reviewing
                        any line away from the caret, and finding text.</p>
                    <p>What Passenger tells you, the code's popups and every tree are heard too.</p>
                </Card>
                <Card title="macOS: VoiceOver">
                    <p>The code editor and the terminal are read as a system text area: by character, word and line,
                        following and announcing the selection, reviewing any line, and hearing what each key typed or
                        deleted and where the caret went.</p>
                    <p>What Passenger tells you, the code's popups and every tree are heard too.</p>
                </Card>
                <Card title="Linux: Orca, very little so far">
                    <p>Tried with Orca 50.2 on Ubuntu 26.04, Orca reads the Explorer's tree, each row with its level and
                        whether it is open, and in the code editor the line the caret is on as you come to it and as you
                        type.</p>
                    <p>Moving the caret is silent, and so are menus, the completion list, the controls of a dialog and what
                        the terminal prints. With a screen reader on Linux, Passenger can't really be used yet. We are
                        <a href="https://github.com/Zaneris/passenger/issues/3764">working on it</a>.</p>
                </Card>
            </div>
        </section>

        <section id="heard">
            <h2>Heard as you work</h2>
            <p class="intro">On Windows and macOS, what changes on the screen as you work is told to your screen reader, in
                the language you read Passenger in, while the keys stay where you are.</p>
            <dl class="facts">
                <div>
                    <dt>What Passenger tells you</dt>
                    <dd>The status bar's messages, a refusal or a failure at once, each stage of a long operation and what it
                        came to, and a notification or an agent's question as it comes, each heard once, your keys staying
                        where they were.</dd>
                </div>
                <div>
                    <dt>Completion</dt>
                    <dd>The item chosen as the list opens, narrows and moves (“Completion, Equals, method, item 1 of
                        4”), and that it closed. Quick Documentation with the list open reads the chosen item's
                        documentation.</dd>
                </div>
                <div>
                    <dt>Parameter Info</dt>
                    <dd>The signature as it shows, then the parameter the caret reaches as you type a comma or move through
                        the call.</dd>
                </div>
                <div>
                    <dt>Cards and fixes</dt>
                    <dd>A card a key opens, Quick Documentation or Quick Evaluate Expression, is read as it shows. The list
                        of fixes and refactorings is told once as it opens, then only its new count as more arrive, and
                        speaks as you move through it.</dd>
                </div>
                <div>
                    <dt>Searches and lists</dt>
                    <dd>A search says what it found once you pause, then each choice the arrows make. A row says whether its
                        box is ticked, and a grayed one says why it can't be chosen.</dd>
                </div>
                <div>
                    <dt>Charts and graphs</dt>
                    <dd>A chart says its latest, least and most, and the arrows go from node to node in a dependency map, a
                        diagram or a schema, each node told as its tip says it.</dd>
                </div>
                <div>
                    <dt>Trees</dt>
                    <dd>The Explorer and the Solution view, Unit Tests, Problems, Git's branches, Debug's variables and the
                        profiler's calls are trees to a screen reader: each row's level, its place among the rows beside it,
                        and whether it is open.</dd>
                </div>
                <div>
                    <dt>Read as Text</dt>
                    <dd>Ctrl+Alt+R (Ctrl+Cmd+R on the Mac) opens what the part with the keys says as plain text to read
                        line by line: the problems on the caret's line and its card, the terminal's last command and its
                        output, a diff's changes, a test's result, the problem chosen in Problems or the last message.
                        Escape gives the keys back.</dd>
                </div>
                <div>
                    <dt>Sound cues</dt>
                    <dd>A short tone as the caret reaches a line with an error, a warning, a breakpoint, a fold or a change,
                        and as a build or a test run passes or fails, the debugger stops your program, a command fails in
                        the terminal or a save is refused. They play while a screen reader runs, or always, and Settings
                        | Accessibility turns each on or off.</dd>
                </div>
            </dl>
        </section>

        <section id="keyboard">
            <h2>Round the window from the keyboard</h2>
            <p class="intro">Every part of the work above is reached from the keyboard, and so is every part of the
                window.</p>
            <dl class="facts">
                <div>
                    <dt>Regions</dt>
                    <dd>Next Region (Ctrl+Alt+` on Windows and Linux, Ctrl+Cmd+` on the Mac) and Previous Region, the same
                        with Shift, go round the toolbar, the tool windows, the editors and the status bar in the order they
                        stand, each named on Windows and macOS as you enter it: “Explorer, tool window”, “Notes.txt,
                        editor”.</dd>
                </div>
                <div>
                    <dt>Every action by name</dt>
                    <dd>Find Action runs any of the IDE's actions by its name, and Search Everywhere, Go to File and Go to
                        Symbol find the rest.</dd>
                </div>
                <div>
                    <dt>Focus you can see</dt>
                    <dd>A dialog or a popup that takes the keys opens on a control that shows it has them, and drop-downs
                        wear the ring buttons do. Left and Right move along a dialog's buttons, and a question a stray
                        Enter shouldn't agree to opens on Cancel.</dd>
                </div>
                <div>
                    <dt>Lists</dt>
                    <dd>Enter does what a double click does in every list, and Space ticks a row in the Commit
                        window.</dd>
                </div>
                <div>
                    <dt>Shortcuts at your pace</dt>
                    <dd>Settings' Wait for a shortcut's second key gives a two-key shortcut up to a minute between its keys.
                        The keys follow Visual Studio's, VS Code's or IntelliJ IDEA's keymap, and Vim mode is a setting away.</dd>
                </div>
            </dl>
        </section>

        <section id="seeing">
            <h2>Easier to see</h2>
            <p class="intro">For low vision, and for eyes that tire: contrast, size and motion.</p>
            <dl class="facts">
                <div>
                    <dt>Readable contrast</dt>
                    <dd>Passenger's own theme, dark and light, meets WCAG 2.2 AA wherever it draws: 4.5:1 for words, 3:1 for
                        icons, the caret, focus rings and fields' edges, held by a test.</dd>
                </div>
                <div>
                    <dt>High Contrast</dt>
                    <dd>A High Contrast theme, dark and light, puts every word at WCAG AAA's 7:1 and every mark and edge at
                        4.5:1, and takes over while Windows' contrast themes, macOS's Increase contrast or GNOME's High
                        Contrast is on.</dd>
                </div>
                <div>
                    <dt>Not by color alone</dt>
                    <dd>Errors, warnings and suggestions are underlined in shapes of their own, added, changed and
                        conflicted lines are marked in different shapes, a diff signs its lines and a changed file shows its
                        letter. Settings | Accessibility | Colors of states lays a color-blind safe palette
                        over any theme.</dd>
                </div>
                <div>
                    <dt>Where you are</dt>
                    <dd>The chosen row, the open tab and the open tool window carry an accent mark at 3:1 beside their
                        tinted ground, never the tint alone.</dd>
                </div>
                <div>
                    <dt>Larger</dt>
                    <dd>Settings | Appearance's display scale draws the whole interface larger on top of your system's
                        scaling, and the code's size and font are yours to choose, completion, cards and Parameter Info
                        showing code at that size too.</dd>
                </div>
                <div>
                    <dt>Steady</dt>
                    <dd>Passenger follows your system's motion and caret settings on macOS, Windows and GNOME: with less
                        motion asked, flings, the working ring and progress bars hold still, and carets stay steady or blink
                        at your rate. Caret width sets how broad the caret is, the terminal's cursor too.</dd>
                </div>
            </dl>
        </section>

        <section id="limits">
            <h2>Not there yet</h2>
            <p class="intro">What a screen reader user still meets in 0.5.10. If something else stands in your way, please
                <a href="https://github.com/Zaneris/passenger/issues">open an issue</a> naming your system and screen
                reader.</p>
            <ul class="limits">
                <li><strong>On Linux</strong>, nearly all of what is heard on Windows and macOS: the moving caret, menus,
                    completion, dialogs and the terminal are silent.</li>
            </ul>
        </section>
    </div>
</main>
