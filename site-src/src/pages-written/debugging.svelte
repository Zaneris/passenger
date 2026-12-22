<script module>
    export const title = "Passenger: step back debugging for .NET, free";
    export const description = "Step back through a .NET debug session, see which code a stop won't run, and capture snapshots without stopping, in a free and open-source C# IDE.";
    export const modified = "2026-12-23";
    export const nav = {
        label: "Pages",
        links: [
            ["/", "Home"],
            ["#step-back", "Step back"],
            ["#ahead", "The code ahead"],
            ["#snapshots", "Snapshots"],
            ["#breakpoints", "Breakpoints"],
        ],
    };
</script>

<script>
    import Card from "../components/Card.svelte";
    import Shot from "../components/Shot.svelte";
    import Version from "../components/Version.svelte";
</script>

<main id="main">
    <div class="hero page-hero">
        <div class="wrap">
            <p class="kicker">Debugger</p>
            <h1>Step back through your .NET program, and see where it goes next</h1>
            <p class="lede">Passenger's own debugger records every program you debug, with nothing to turn on, so you can step
                back from any stop, grays the code a stop won't run, and captures a running program's values without stopping it. It debugs your code on your
                machine, in a container, on a phone and in the browser, the same way each time. Free and open source, on
                Windows, macOS and Linux.</p>
            <div class="actions">
                <a class="button primary" href="/#download">Download Passenger</a>
                <a class="button" href="https://github.com/Zaneris/passenger/releases/tag/v0.5.4">What's new in 0.5.4</a>
            </div>
        </div>
    </div>

    <div class="wrap page-body">
        <Shot name="step-back" first alt="Passenger stopped on an unhandled exception in a C# method: the exception's card under the line that threw it, with its message, Step Back to the Call That Threw and its stack trace, and below it the Debug window's Timeline listing the method's three recorded calls with their arguments and results, beside the frames and the values" />

        <section id="step-back">
            <h2>Step back debugging</h2>
            <p class="intro">A bug's cause is often a few calls before the line where you stopped. There's nothing to set up
                and nothing to remember to turn on: every program you debug records as it runs, so you can step back
                whenever it stops instead of starting it again, from an unhandled exception straight to its throw.</p>
            <div class="feature">
                <div class="text">
                    <h3>Back and forward through what ran</h3>
                    <p>At a stop, Step Back and Step Forward walk what led there one step at a time, on the lines of the
                        method you're in, as past stops: each call it made, at the line that made it, with its arguments and
                        the value it returned, then its start and the line that called it, back to where the program began.
                        Step Into goes into a call and Step Out back to its caller, with the frames and the values beside the
                        code as they were. The Timeline lists every call of the method you're in, each argument in a column
                        of its own, over an overview of the whole run, and plots any number across the calls. Each call's
                        time is your program's own, the time the debugger held it left out.</p>
                    <h3>The moments that matter</h3>
                    <p>Async methods are followed across the threads they run on, so stepping back from a stop after an
                        <code>await</code> goes through everything that led to it. Exceptions thrown and caught, and the
                        breakpoints passed by without stopping, are moments too, as are an async iterator's items and
                        what a lambda returned to LINQ.</p>
                    <h3>From an exception to its cause</h3>
                    <p>Stopped on an exception, a card under the line that threw it gives its message whole, says whether
                        it is unhandled or which catch takes it, links each frame of its stack, and steps back to the throw,
                        or to the call that threw it, in one click.</p>
                </div>
            </div>
            <div class="grid">
                <Card title="Nothing of yours runs to record it">
                    <p>Values are read as the debugger reads a stop's, running none of your program's code, so recording
                        never changes what the program does.</p>
                </Card>
                <Card title="Fast enough for a game">
                    <p>Recording runs inside your program and never stops it, adding about a quarter of a microsecond to
                        each call of your code it keeps, so a web app answers as fast recorded as not, and a Godot game
                        making 6,000 calls a frame takes about a third of a millisecond more a frame. A hot loop of tiny
                        calls runs about 13 times slower, where .NET's own hooks alone make it 7, and a program's start
                        takes longer, as .NET runs none of its precompiled code while calls are recorded. Settings turns
                        recording off where that counts.</p>
                </Card>
                <Card title="Within bounds">
                    <p>A recording keeps 10,000 moments and 64&nbsp;MB of calls, shared by method: past them, the method
                        holding the most lets its oldest go first, so a busy loop leaves your rarer calls within
                        reach. A method called more than 10,000 times a second records no more until the next, and a
                        recording follows 262,144 methods, saying when a program has more.</p>
                </Card>
            </div>
        </section>

        <section id="ahead">
            <h2>The code ahead, before it runs</h2>
            <div class="feature flip">
                <div class="text">
                    <p>At every stop, the editor grays the code ahead in the stopped method that the current values say won't
                        run: an <code>if</code>'s other branch, a <code>switch</code>'s other cases, a loop that won't turn,
                        and what an early <code>return</code> skips. The lines ahead show the values their locals will take,
                        as the lines behind show the values they took: numbers, strings, enums and nullables, in async
                        methods too, and on the stop's own line after an arrow.</p>
                    <p>The debugger works this out from the method's compiled code and the frame's values, running none of
                        yours. Where a condition calls a method it can't read, it stops there and leaves the rest as it is,
                        rather than guess. It's on by default, and Settings turns it off.</p>
                </div>
                <Shot name="debug-ahead" alt="Passenger stopped at a breakpoint at the start of a C# method: the early return and the clamp to 30 minutes, which the stop's values say won't run, grayed, and the values the locals will take shown after the lines ahead, missing 0.4 and minutes 1" />
            </div>
        </section>

        <section id="snapshots">
            <h2>Snapshot points: a stop that doesn't stop</h2>
            <p class="intro">For a program that mustn't pause, such as a web app answering requests: at a snapshot point the
                debugger captures the stack and the values of your code's top frames, then lets the program go on.</p>
            <div class="grid">
                <Card title="Read later, as a stop">
                    <p>The Snapshots tab lists each capture, newest first, kept through and after the session. Open one and
                        it reads as a past stop in Frames and Variables, lists, dictionaries and records included.</p>
                </Card>
                <Card title="Held only while copied">
                    <p>The program is held only while the values are copied, and each capture says for how long: a web
                        app's first capture held it 168&nbsp;ms.</p>
                </Card>
                <Card title="Kept from flooding">
                    <p>A condition and a hit count work as on a breakpoint, and a limit, 100 a session by default, keeps a
                        busy line in check. It works in a local program, a container or one you attached to.</p>
                </Card>
            </div>
        </section>

        <section id="breakpoints">
            <h2>Breakpoints for the bug in front of you</h2>
            <div class="grid two">
                <Card title="Every kind, in every debugger">
                    <p>Conditions, hit counts and log messages, breakpoints that wait for another to be hit first,
                        temporary ones that go once hit, and method breakpoints on any overload or constructor, set at its
                        declaration or by name. Export them to a file and import them on another machine.</p>
                </Card>
                <Card title="In your XAML">
                    <p>A breakpoint on a line or an attribute of a .NET MAUI or WPF page's XAML stops where that element is
                        made or that property set, the new element in Variables. In Avalonia, a breakpoint goes on an
                        element too.</p>
                </Card>
                <Card title="Steps that do what you mean">
                    <p>Smart Step Into, Run to Cursor and Set Next Statement, and Force Step Into, Force Step Over and Force
                        Run to Cursor to pass breakpoints and Just My Code by. A step leaves the view still while its line is
                        on screen.</p>
                </Card>
                <Card title="Into library code">
                    <p>Turn Just My Code off and steps go into libraries, shown from their embedded source, Source Link or
                        decompiled, and breakpoints bind there. Symbols download from the symbol servers you allow, off by
                        default.</p>
                </Card>
            </div>
        </section>

        <section id="values">
            <h2>Values you can follow</h2>
            <div class="grid two">
                <Card title="Where you read them">
                    <p>The values each line used, drawn after it, those a step changed in a color of their own, the values
                        methods returned, and each stop's time since the last, without a watch to set up.</p>
                </Card>
                <Card title="Where you stand">
                    <p>Frames outside your code fold into one row, the thread a stop came on is marked, and each program's
                        tab says whether it is running or paused.</p>
                </Card>
                <Card title="Marked and pinned">
                    <p>Mark Object gives a value an id that follows it across stops and frames, and a value pinned in the
                        editor updates at each stop.</p>
                </Card>
                <Card title="Down to the bytes">
                    <p>The Memory tab shows the bytes at an address or where a variable points, changes marked, beside a
                        data inspector. The Modules window lists what's loaded, with its symbols and version.</p>
                </Card>
            </div>
        </section>

        <section id="everywhere">
            <h2>One debugger, wherever .NET runs</h2>
            <p class="intro">Passenger's debugger is its own, over the runtime's ICorDebug and .NET's browser debug proxy,
                and works the same in each of these.</p>
            <div class="grid">
                <Card title="Hot Reload while debugging">
                    <p>Edit the code, paused or running, and Hot Reload puts it in the program, stops and locals correct in
                        the changed code. An edit it can't apply is listed with why.</p>
                </Card>
                <Card title="Containers and Aspire">
                    <p>Every .NET service of a compose file, a Dockerfile or an Aspire AppHost, debugged inside its
                        container, a tab each. <a href="/containers">Containers and Aspire</a>.</p>
                </Card>
                <Card title="Phones and the Mac">
                    <p>.NET MAUI, Android and iOS apps from .NET 11 on a device, an emulator, an iOS simulator or the Mac
                        itself, with Hot Reload there too.</p>
                </Card>
                <Card title="The browser">
                    <p>Blazor WebAssembly components stop in the browser, in a tab beside the server's code.</p>
                </Card>
                <Card title="32-bit programs">
                    <p>On Windows x64 and Arm64, x86 programs debug as any other, breakpoints, steps, locals and Hot
                        Reload included.</p>
                </Card>
                <Card title="Your coding agent">
                    <p>An agent sets breakpoints, steps back and forward, reads the code a stop won't run and the
                        snapshots taken, through Passenger's <a href="/agents">MCP server</a>.</p>
                </Card>
            </div>
        </section>

        <section id="limits">
            <h2>Good to know</h2>
            <ul class="limits">
                <li><strong>Modern .NET.</strong> Passenger debugs programs on .NET's CoreCLR runtime, .NET <Version of="dotnet.least" /> or later, and
                    Blazor's WebAssembly. .NET Framework and Mono aren't Passenger's.</li>
                <li><strong>Recording</strong> keeps the calls of your own code, as Just My Code counts it, not every call
                    the framework makes inside itself, in a program Passenger starts on this machine. One attached to as
                    it ran, run with Hot Reload or in a container, on a device, a simulator or as Mac Catalyst, an Azure
                    Functions worker, or one loading a .NET profiler of its own records nothing, and the Timeline says
                    why, as it does where the recorder didn't load.</li>
                <li><strong>The code ahead</strong> is read from a statement's start in the stopped method, and goes no
                    further than the first call whose result it can't read.</li>
                <li><strong>The 32-bit debugger</strong> downloads once, about 33&nbsp;MB, the first time you debug a 32-bit
                    program, checked against the release's checksums.</li>
            </ul>
        </section>
    </div>
</main>
