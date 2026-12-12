<script module>
    export const title = "Passenger for Godot 4: a free C# and GDScript IDE";
    export const description = "A free, open-source IDE for Godot 4 games in C# and GDScript: C# checked against your scenes, GDScript read as Godot reads it, and the running game in your code.";
    export const modified = "2026-12-12";
    export const nav = {
        label: "Pages",
        links: [
            ["/", "Home"],
            ["#run", "Run and debug"],
            ["#scenes", "Scenes"],
            ["#gdscript", "GDScript"],
            ["#running", "The running game"],
        ],
    };
    export const footer = "Passenger is free and open source under the MIT license. It is not affiliated with the Godot Foundation.";
</script>

<script>
    import Card from "../components/Card.svelte";
    import Shot from "../components/Shot.svelte";
    import Version from "../components/Version.svelte";
</script>

<main id="main">
    <div class="hero page-hero">
        <div class="wrap">
            <p class="kicker">Godot</p>
            <h1>A free IDE for Godot 4 games in C# and GDScript</h1>
            <p class="lede">Passenger runs, debugs, profiles and Hot Reloads your game, checks its C# against its scenes,
                reads its GDScript and shaders as Godot does, and shows the running game's tree and values beside your
                code. It works beside Godot's editor, or as its script editor. Free and open source, on Windows, macOS
                and Linux.</p>
            <div class="actions">
                <a class="button primary" href="/#download">Download Passenger</a>
                <a class="button" href="https://github.com/Zaneris/passenger/releases/tag/v0.3.0">What's new in 0.3.0</a>
            </div>
        </div>
    </div>

    <div class="wrap page-body">
        <Shot name="godot-values" first alt="A Godot 4 game running from Passenger: its C# script's properties and fields each with their value now after their lines, the tank's litres and the day changing as the game plays" />

        <section id="run">
            <h2>Run, debug and Hot Reload the game</h2>
            <p class="intro">Run and Debug start the game on the Godot that Settings names or the one found, a game of
                GDScript alone too. Passenger is its remote debugger, as Godot's editor is: its C# under Passenger's
                debugger and its GDScript under Passenger's GDScript debugger, both at once.</p>
            <div class="grid">
                <Card title="Both languages, one stop">
                    <p>A breakpoint in C# or GDScript stops the game. Godot's types read as you think of them in Variables
                        and the hover, Vector3, Transform2D and Color among them.</p>
                </Card>
                <Card title="Changed as it runs">
                    <p>Hot Reload puts your C# edits in the running game, under Run too, and a GDScript you save reloads in
                        it.</p>
                </Card>
                <Card title="The game in a pane">
                    <p>On Windows, macOS and Linux under X11, the game can draw in Passenger's Game window beside its code.
                        It takes the keys when you click it, and Ctrl+F11 takes them back.</p>
                </Card>
                <Card title="A scene, or several copies">
                    <p>Run Current Scene plays the scene open in the editor. Run Another Copy plays up to 16 copies for a
                        multiplayer game, each in a Run tab of its own that restarts or stops it alone, debugged as one group
                        that one Stop ends.</p>
                </Card>
                <Card title="From a new game to an export">
                    <p>New Solution and New Project make a Godot 4 game, C# or GDScript, ready to run, a C# game on the .NET
                        your Godot builds and runs. Publish exports it through the presets of your
                        <code>export_presets.cfg</code>.</p>
                </Card>
                <Card title="The project at a glance">
                    <p><code>project.godot</code> opens as a page of its main scene, autoloads, input map, export presets and
                        plugins. A project's launch profiles run as configurations, Chickensoft's <code>%GODOT%</code> ones
                        too, and F1 opens Godot's documentation at the class or member.</p>
                </Card>
            </div>
            <Shot name="godot-game" height={1543} caption="Squash the Creeps (3D) with C#, from the Godot demo projects, © Godot Engine contributors, MIT license." alt="A Godot game playing in Passenger's Game window beside its C# script, whose members show their running values at their lines, with the Live Visual Tree below the game." />
        </section>

        <section id="scenes">
            <h2>Your scenes, read with your code</h2>
            <div class="feature">
                <div class="text">
                    <h3>The scene's tree beside its C#</h3>
                    <p>A <code>.tscn</code> opens as Structure's tree of its nodes, each with its type and script, its
                        properties edited there. A scene is marked where Godot would not load what it says, with fixes, and a
                        script shows the scenes it runs in.</p>
                    <h3>C# that knows its scenes</h3>
                    <p>The C# of a script is checked against every scene that runs it. <code>GetNode&lt;T&gt;</code> paths
                        and types, <code>res://</code> and <code>uid://</code> paths and <code>[Export]</code> values
                        complete and are checked, and every string Godot takes (input actions, groups, animations,
                        autoloads, shader parameters, translations, layers and theme items) completes, is checked and
                        renames. Signals and their handlers lead to each other, and a rename reaches the scenes.</p>
                </div>
                <Shot name="godot-scene" alt="A Godot game's C# script beside its scene, whose tree Structure shows: the greenhouse's benches, plants, sprinkler and tank, each with its type and script" />
            </div>

            <div class="grid two">
                <Card title="C# and GDScript, together">
                    <p>Calls, connections, usages and renames lead across both languages, so a C# member's GDScript callers
                        are found and renamed with it.</p>
                </Card>
                <Card title="Your Godot editor's work kept">
                    <p>What your Godot editor holds unsaved is safe: Passenger asks before it writes over it, and the
                        headless Godot behind GDScript's language server never changes your project.</p>
                </Card>
            </div>
        </section>

        <section id="gdscript">
            <h2>GDScript and shaders, read as Godot reads them</h2>
            <div class="feature flip">
                <div class="text">
                    <h3>GDScript of its own</h3>
                    <p>Passenger's port of Godot's parser and analyzer gives Godot's warnings and errors with their fixes,
                        and answers completion, the hover, Find Usages, Rename and the outline, mostly without starting
                        Godot. It marks only what Godot would, in Godot's order.</p>
                    <p>Rename, Change Signature and Move reach every caller, through scenes' connections and C# strings.
                        Reformat Code follows Godot's style guide, and Order Script's Parts puts a script in its order.</p>
                </div>
                <Shot name="gdscript" alt="A GDScript in Passenger with its code help open and a Godot warning marked in Godot's own words, no Godot editor running" />
            </div>

            <div class="feature">
                <div class="text">
                    <h3>Shaders checked as Godot's compiler checks them</h3>
                    <p>A <code>.gdshader</code> shows every error and warning at once, with no Godot running, its built-ins
                        completed and explained on hover. A scene's shader is checked too, and a <code>.tres</code>, uids and
                        <code>res://</code> paths are read and checked.</p>
                </div>
                <Shot name="godot-shader" alt="A Godot .gdshader in Passenger: its marks in Godot's words, and a built-in explained" />
            </div>
        </section>

        <section id="running">
            <h2>The running game, in your code</h2>
            <p class="intro">While the game runs, Passenger follows it over Godot's own remote debug protocol: its tree, its
                values and its errors, beside the code that made them.</p>
            <div class="feature flip">
                <div class="text">
                    <h3>The live tree</h3>
                    <p>The Live Visual Tree shows the game's nodes as they are, each property with its value now. Tune one
                        with a swatch, a slider or a vector's parts and the game takes it at once; Keep writes it back into
                        the scene. Click in the game to select a node, and pause the game or step it a frame.</p>
                    <h3>Values and errors at their lines</h3>
                    <p>The values of a script's members show after their lines as the game plays, with no breakpoint. An
                        error the game hits stays pinned to its line after the run, and frame time and your own monitors are
                        charted live.</p>
                </div>
                <Shot name="godot-live-tree" alt="A running Godot game's Live Visual Tree in Passenger: its scene's nodes as they are, a plant chosen and its properties and values in the Properties window under it, beside the plant's GDScript with each member's value after its line" />
            </div>

            <div class="grid two">
                <Card title="With Godot's editor">
                    <p>Tools | Make Passenger Godot's Script Editor… has Godot open each script in Passenger at
                        its line, and Open in Godot Editor goes the other way. Passenger's addon has a game Godot's Play
                        starts debugged in Passenger, and lets Passenger play and stop the game in your editor.</p>
                </Card>
                <Card title="For your coding agent">
                    <p>An agent plays and debugs the game through Passenger's MCP server: its tree, values, clicks and keys,
                        a picture of its frame with no window on your screen, and the scenes of your open Godot editor
                        changed, each change one step of Godot's Undo.</p>
                </Card>
            </div>
        </section>

        <section id="tests">
            <h2>Your game's tests, run and debugged</h2>
            <div class="feature">
                <div class="text">
                    <p>GdUnit4, GUT and GoDotTest tests are found in the Unit Tests window, and run and debugged there as
                        any other test is.</p>
                </div>
                <Shot name="godot-tests" alt="The Unit Tests window over a Godot game's tests in Passenger, one failed with its line, beside the test's code" />
            </div>
        </section>

        <section id="profile">
            <h2>One profile, GDScript and C#</h2>
            <div class="feature flip">
                <div class="text">
                    <p>Profile the game and its call tree holds both languages: its GDScript's functions as Godot's own
                        profiler measured them, each opening at its line, beside the C# it sampled, in one scale. The Frames
                        page charts each frame's time and opens the slowest on what it spent, its costliest function chosen,
                        GDScript's or C#'s. Memory snapshots of the game are taken too.</p>
                    <a class="more" href="/#profiling">The profiler</a>
                </div>
                <Shot name="godot-profile" alt="A Godot game profiled in Passenger: one call tree with the C# greenhouse's Forecast method and its calls above the GDScript plants' _process and grow functions, each with its time, the GDScript opened at its line" />
            </div>
        </section>

        <section id="limits">
            <h2>Good to know</h2>
            <ul class="limits">
                <li><strong>Godot 4.</strong> GDScript works with any Godot 4; C# needs Godot's .NET build. Passenger finds
                    it from <code>GODOT</code>, the PATH or your applications, or where Settings | Languages and Frameworks | Godot names it,
                    and is tested on Godot <Version of="godot.tested.0" /> and <Version of="godot.tested.1" />.</li>
                <li><strong>The Game window</strong> takes Godot 4.4 or newer (4.5 or newer on macOS), and under Wayland it
                    needs XWayland; otherwise the game draws in a window of its own.</li>
                <li><strong>GdUnit4 on Godot 4.8:</strong> its tests that need the engine don't run yet, since
                    GdUnit4's runner doesn't build there; each such test's details say why. They run on Godot 4.7.</li>
                <li><strong>A <code>.gdshaderinc</code></strong> is checked on its own, as Godot's shader editor checks
                    one.</li>
            </ul>
        </section>
    </div>
</main>
