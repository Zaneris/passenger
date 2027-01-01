<script module>
    export const title = "Passenger: free C# and .NET IDE for Windows, macOS and Linux";
    export const description = "A free, open-source C# and .NET IDE for Windows, macOS and Linux: step back debugging, Hot Reload, a profiler, database tools, a Windows Forms designer, and tools your AI coding agent can use.";
    export const modified = "2026-12-26";
    export const nav = {
        label: "Sections",
        links: [
            ["#new", "New"],
            ["/debugging", "Debugger"],
            ["/databases", "DB Deck"],
            ["/designers", "Designers"],
            ["#mobile", "Mobile"],
            ["/containers", "Containers"],
            ["/languages", "Languages"],
            ["/accessibility", "Accessibility"],
        ],
    };
    export const footer = "Passenger is free and open source under the MIT license. It is not affiliated with JetBrains, Microsoft or the Godot Foundation.";
    // What search engines read of the app; its address and its share card are the page's language's, as the head writes.
    export const jsonLd = {
        "@context": "https://schema.org",
        "@type": "SoftwareApplication",
        "name": "Passenger",
        "description": description,
        "url": null,
        "applicationCategory": "DeveloperApplication",
        "operatingSystem": "Windows, macOS, Linux",
        "softwareVersion": "0.5.10",
        "downloadUrl": "https://github.com/Zaneris/passenger/releases",
        "releaseNotes": "https://github.com/Zaneris/passenger/releases/tag/v0.5.10",
        "offers": {
            "@type": "Offer",
            "price": "0",
            "priceCurrency": "USD"
        },
        "license": "https://opensource.org/licenses/MIT",
        "featureList": [
            "Debugger with Hot Reload, step back debugging and snapshot points",
            "DB Deck: database tools for SQL Server, PostgreSQL, MySQL, SQLite, Azure, AWS, MongoDB, Redis, DynamoDB and more",
            "Windows Forms designer, and WinUI apps run, debugged and inspected",
            "Code coverage and continuous testing",
            "The interface in English, German, French, Spanish, Italian, Brazilian Portuguese, Turkish, Simplified Chinese, Japanese, Hindi and Punjabi",
            ".NET MAUI, Android and iOS apps run, debugged and Hot Reloaded on a device, emulator or simulator",
            "CPU and memory profiler",
            "XAML tooling for Avalonia and WPF, with previews, the Live Visual Tree and XAML Hot Reload",
            "MCP server for coding agents",
            "Live HTTP requests with their SQL and N+1 queries marked",
            "EF Core migrations window",
            "Debugging and profiling .NET services in Docker Compose and Dockerfile containers",
            "Aspire AppHosts run, debugged and profiled, their metrics charted",
            "Blazor WebAssembly components debugged in the browser",
            "Godot 4 games in C# and GDScript, run, debugged, profiled and Hot Reloaded",
            "Reqnroll and SpecFlow feature files matched to their steps, run and debugged",
            "Vim mode",
            "The code editor and terminal read by VoiceOver, Narrator, NVDA and JAWS"
        ],
        "image": null,
        "screenshot": "https://passenger-ide.net/images/debugger-dark.webp",
        "author": {
            "@type": "Person",
            "name": "Zaneris",
            "url": "https://github.com/Zaneris",
            "sameAs": [
                "https://x.com/Zaneris",
                "https://github.com/Zaneris"
            ]
        },
        "sameAs": [
            "https://github.com/Zaneris/passenger"
        ]
    };
</script>

<script>
    import Asks from "../components/Asks.svelte";
    import Card from "../components/Card.svelte";
    import Shot from "../components/Shot.svelte";
    import Version from "../components/Version.svelte";
</script>

<main id="main">
    <div class="hero">
        <div class="wrap">
            <a class="news" href="https://github.com/Zaneris/passenger/releases/tag/v0.5.10"><span class="tag">New in 0.5.10</span>
                <span class="what">Wide database results no longer freeze the window, and your code stays put after Go to Declaration</span><span class="short">What's
                new</span><span class="arrow" aria-hidden="true">→</span></a>
            <h1><span class="lead">Debugger, profiler and Hot&nbsp;Reload, built&nbsp;in.</span> The free IDE for C# and .NET.</h1>
            <p class="lede">Step back through a debug session to what led to the bug, see which code a stop won't run,
                change the code while it runs, on your machine or a phone, see where the time and memory go, query and edit
                your databases, and design your windows as you type. Your coding agent can use all of it too.</p>
            <div class="actions">
                <a class="button primary" id="primary-download" href="#download">Download</a>
                <a class="button" href="https://github.com/Zaneris/passenger">Source on GitHub</a>
            </div>
            <p class="under" id="primary-note">For Windows, macOS and Linux.</p>
            <p class="under">Free and open source under MIT: no account, no license key, no telemetry.</p>
            <Shot name="debug-ahead" first alt="Passenger stopped at a breakpoint at the start of a C# method: the early return and the clamp to 30 minutes, which the stop's values say won't run, grayed, and the values the locals will take shown after the lines ahead, missing 0.4 and minutes 1" />
        </div>
    </div>

    <section id="new">
        <div class="wrap">
            <p class="kicker">New in 0.5.0</p>
            <h2>The largest release yet</h2>
            <p class="intro">A debugger that goes back as well as forward, database tools, a Windows Forms designer, tests that
                rerun as you edit, and Passenger in ten more languages. All of it free, as everything in Passenger is.
                <a href="https://github.com/Zaneris/passenger/releases/tag/v0.5.0">Read the release notes</a>.</p>

            <div class="feature">
                <div class="text">
                    <h3>Step back debugging</h3>
                    <p>Nothing to set up and nothing to remember to turn on: every program you debug records as it runs, so
                        whenever it stops, Step Back and Step Forward walk the moments that led there: each call your code
                        made with its arguments and return value, async methods followed across threads, the values beside
                        the code as they were. Stopped on an unhandled exception, its card's Step Back to the Call That Threw
                        goes straight to the call it was thrown in, with the arguments it was given.</p>
                    <h3>The code ahead, before it runs</h3>
                    <p>At every stop the editor grays the code the current values say won't run, and shows the values its
                        locals will take, in async methods too, worked out without running any of yours.</p>
                    <a class="more" href="/debugging">Debugging in depth</a>
                </div>
                <Shot name="step-back" alt="Passenger stopped on an unhandled exception in a C# method: the exception's card under the line that threw it, with its message, Step Back to the Call That Threw and its stack trace, and below it the Debug window's Timeline listing the method's three recorded calls with their arguments and results, beside the frames and the values" />
            </div>

            <div class="grid">
                <Card title="DB Deck" more={["/databases", "DB Deck"]}>
                    <p>SQLite, PostgreSQL, SQL Server, MySQL, DuckDB, Snowflake, Azure's and AWS's databases, MongoDB, Redis,
                        DynamoDB and more: browse, query with completion, and edit rows in one transaction.</p>
                </Card>
                <Card title="A Windows Forms designer" more={["/designers", "The designers"]}>
                    <p>On Windows, a form drawn by Windows Forms as you type, controls dragged in from the Toolbox, every
                        change written to its <code>.Designer.cs</code> as Windows Forms' own designer writes it.</p>
                </Card>
                <Card title="Passenger in your language" more={["/languages", "The languages"]}>
                    <p>German, French, Spanish, Italian, Brazilian Portuguese, Turkish, Simplified Chinese, Japanese, Hindi and
                        Punjabi, following your system's, switched at once.</p>
                </Card>
                <Card title="Coverage, as you edit">
                    <p>Run with Coverage marks the lines and branches a run reached, and continuous testing reruns only the
                        tests your change reaches as you save.</p>
                </Card>
                <Card title="Snapshot points">
                    <p>A running program's stack and values captured at a line without stopping it, each capture read later
                        as a stop.</p>
                </Card>
                <Card title="WinUI apps">
                    <p>WinUI's XAML completed and checked, <code>{"{x:Bind}"}</code> too, packaged apps run and debugged, and the
                        running app in the Live Visual Tree.</p>
                </Card>
                <Card title="Code, understood">
                    <p>Signposts above each member, a dependency map with layer rules, duplicated code found and extracted,
                        and the IL your build made.</p>
                </Card>
                <Card title="Git, in depth">
                    <p>An interactive rebase previewed as the history it will make, worktrees, tags, remotes and several
                        repositories in one Commit window.</p>
                </Card>
                <Card title="Runs of several parts">
                    <p>One configuration starts your .NET projects, <code>package.json</code> scripts and Compose services in
                        order, each in a tab of its own, and Debug debugs every .NET part.</p>
                </Card>
            </div>
        </div>
    </section>

    <section id="included" class="included">
        <div class="wrap">
            <p class="kicker">Included</p>
            <h2>Everything included, nothing to pay</h2>
            <p class="intro">Tools like these are usually found in paid IDEs or add-ons. In Passenger they are part of the
                IDE, free and open source under MIT, for work and personal projects alike.</p>
            <ul class="checks">
                <li><a href="/debugging"><strong>Step back debugging</strong>
                    <span>Step back from any stop, with nothing to turn on, and see the code a stop won't run.</span></a></li>
                <li><a href="/databases"><strong>Database tools</strong>
                    <span>DB Deck, for SQL Server, PostgreSQL, MongoDB, Redis and more, Azure's and AWS's too.</span></a></li>
                <li><a href="/designers"><strong>A Windows Forms designer</strong>
                    <span>Drawn by Windows Forms itself, written as its own designer writes it.</span></a></li>
                <li><a href="#tests"><strong>Coverage and continuous testing</strong>
                    <span>The lines each run covered, and the tests your edit reaches rerun as you save.</span></a></li>
                <li><a href="#understanding"><strong>Dependency maps and clones</strong>
                    <span>Layer rules checked as you type, and the code a solution repeats, found.</span></a></li>
                <li><a href="#debugging"><strong>A debugger with Hot Reload</strong>
                    <span>Edits put in the running program, the values methods returned, Smart Step Into.</span></a></li>
                <li><a href="#mobile"><strong>Mobile apps on devices</strong>
                    <span>.NET MAUI, Android and iOS apps run, debugged and Hot Reloaded on a device, emulator or simulator.</span></a></li>
                <li><a href="#profiling"><strong>CPU and memory profiling</strong>
                    <span>Call trees, flame graphs, and heap snapshots compared.</span></a></li>
                <li><a href="#xaml"><strong>XAML previews and live trees</strong>
                    <span>Avalonia, WPF and MAUI drawn as you type, the running app's tree, XAML Hot Reload.</span></a></li>
                <li><a href="#agents"><strong>Your AI agent in the IDE</strong>
                    <span>Claude Code, Codex, GitHub Copilot or Antigravity debugs, tests and tries the running app through it.</span></a></li>
                <li><a href="#web"><strong>Live requests with their SQL</strong>
                    <span>Each request a running app serves, the queries it ran, N+1s marked.</span></a></li>
                <li><a href="#migrations"><strong>EF Core migrations</strong>
                    <span>Listed, added and applied, with what would stop <code>dotnet&nbsp;ef</code> fixed first.</span></a></li>
                <li><a href="/containers"><strong>Debugging in containers</strong>
                    <span>Every .NET service of a compose file or Dockerfile, inside its container.</span></a></li>
                <li><a href="/containers#aspire"><strong>Aspire, as the AppHost's IDE</strong>
                    <span>Each resource debugged, reloaded and profiled, its metrics charted.</span></a></li>
                <li><a href="#blazor"><strong>Blazor WebAssembly, debugged</strong>
                    <span>Components stopped in the browser, beside the server's code.</span></a></li>
                <li><a href="#tests"><strong>Failed tests, pictured</strong>
                    <span>A failed Avalonia headless test shows each of its windows as it was.</span></a></li>
                <li><a href="#history"><strong>Local History and a three-way merge</strong>
                    <span>Every version of your files Passenger has seen, and Git's conflicts merged.</span></a></li>
                <li><a href="/godot"><strong>Godot 4 games</strong>
                    <span>C# and GDScript run, debugged, profiled and Hot Reloaded, checked against their scenes.</span></a></li>
                <li><a href="#bdd"><strong>Reqnroll and SpecFlow</strong>
                    <span>Each step matched to its definition with no build, each scenario run or debugged.</span></a></li>
            </ul>
        </div>
    </section>

    <section id="mobile">
        <div class="wrap">
            <p class="kicker">Mobile</p>
            <h2>.NET MAUI and mobile apps, on a device, emulator or simulator</h2>
            <p class="intro">From .NET 11, .NET MAUI, Android and iOS apps run on CoreCLR, the runtime Passenger's own
                debugger is built for. Choose where the app runs beside the run configuration, and Run, Debug and Hot
                Reload work there as they do on the desktop.</p>
            <Shot name="maui" alt="A .NET MAUI page's XAML in Passenger, and XAML Preview beside it drawing the page on an iOS phone's screen: the greenhouse's plants as cards, each with how wet its pot is, the thirsty ones marked, the card at the caret outlined" />
            <div class="grid">
                <Card title="Android, iOS and Mac Catalyst" id="devices">
                    <p>An Android device or emulator, an iOS simulator on a Mac, or the Mac itself for Mac Catalyst: Run
                        installs and starts the app there, its log in the Run window, and a .NET 11 device test project's
                        tests run and debug there, each result in the Tests window. A MAUI app opened on Windows runs its
                        Windows head from the same chooser.</p>
                </Card>
                <Card title="The same debugger, on the device">
                    <p>Breakpoints, steps and values, and C# Hot Reload calling your app's own update handlers after
                        each edit, for MAUI, Avalonia and .NET for Android apps alike.</p>
                </Card>
                <Card title="MAUI's XAML, as you type">
                    <p>Completion, Go to Declaration, Find Usages and live checks, compiled bindings and .NET 11's C#
                        expressions included, with MAUI's own source generator's warnings on their lines.</p>
                </Card>
                <Card title="Previewed before it runs">
                    <p>A MAUI 11 page, view or shell previews beside its XAML on Windows, macOS and Linux, as a phone,
                        tablet or desktop, light or dark, and draws again as you edit a view it includes. A click on an
                        element finds its tag. Avalonia previews at a phone's or a tablet's size too.</p>
                </Card>
                <Card title="The running app, from its XAML">
                    <p>A running MAUI or Avalonia app's controls in the Live Visual Tree, each with its properties, and
                        your coding agent sees and taps the app where it runs.</p>
                </Card>
                <Card title="What it needs, said">
                    <p>A missing workload, Android SDK, JDK or simulator runtime is said and installed, New Project lists
                        the mobile templates, and a .NET 10 app is told each edit it needs for .NET 11, made in one step
                        you can undo.</p>
                </Card>
            </div>
        </div>
    </section>

    <section id="dotnet11">
        <div class="wrap">
            <p class="kicker">.NET 11</p>
            <h2>Built on .NET 11, ready for your .NET 11 code</h2>
            <p class="intro">Passenger runs on its own copy of .NET 11, carried inside it, and reads what .NET 11 and C# 15
                bring to your code in the editor, the debugger and the profiler. Your projects can target .NET <Version of="dotnet.least" /> or later.</p>
            <div class="grid">
                <Card title="Runtime async, stepped as written">
                    <p>Code compiled with .NET 11's runtime async debugs as you wrote it: Step Over an <code>await</code>
                        stops on the method's next line once it goes on, whichever thread it goes on, and Step Out stops in
                        the caller that awaited it, showing the value the method returned.</p>
                </Card>
                <Card title="C# 15, read as C# 15">
                    <p>A union is colored as you declare it, and a collection expression's <code>with(…)</code>
                        arguments build with no preview error. In the debugger a union shows the value it holds, as that
                        value's own type.</p>
                </Card>
                <Card title="Measured from its first moment">
                    <p>Live metrics, the Requests window and your agent's telemetry read a .NET 11 program from its start,
                        where an older one is first left a few seconds, and a memory snapshot reads a .NET 11 program's
                        heap.</p>
                </Card>
                <Card title="Web apps on the new SDK">
                    <p>Under Hot Reload a debugged web app's open pages follow your edits through the .NET 11 SDK's browser
                        refresh, as through the older SDKs', and the Migrations window runs EF Core 11's
                        <code>dotnet&nbsp;ef</code> with the defaults your <code>.config/dotnet-ef.json</code> names.</p>
                </Card>
                <Card title="Several frameworks, one project">
                    <p>A project built for .NET 10 and .NET 11 runs its tests under each, every framework's results shown
                        apart, and project files complete <code>net11.0</code> and C# 15's <code>LangVersion</code>.</p>
                </Card>
                <Card title="The SDK it needs, named">
                    <p>Open a .NET 11 project on a machine without its SDK and Passenger names the one it needs. Once it's
                        installed, by you or by your repository's own build where <code>global.json</code> looks for it,
                        Passenger, its terminal and what it starts take it up, with no restart.</p>
                </Card>
            </div>
        </div>
    </section>

    <section id="debugging">
        <div class="wrap">
            <p class="kicker">Debugger</p>
            <h2>Fix bugs while the program runs</h2>
            <p class="intro">Passenger's own debugger, over ICorDebug and .NET's browser debug proxy, works the same on your
                machine, inside a container, on a phone and in the browser. <a href="/debugging">Debugging in depth</a>.</p>

            <div class="grid two">
                <Card title="Step back, and look ahead">
                    <p>Step back through the moments that led to a stop, recorded as every program you debug runs, and see
                        the code a stop won't run with the values its locals will take.</p>
                </Card>
                <Card title="Values where you read them">
                    <p>The values each line used, drawn after it, and the values methods returned, an async method's too,
                        without a watch to set up.</p>
                </Card>
                <Card title="Hot Reload while debugging">
                    <p>Edit the code, paused or running, and Hot Reload puts it in the program. An edit it can't apply is
                        listed with why, and by default the program restarts to take it.</p>
                </Card>
                <Card title="Breakpoints and steps that fit">
                    <p>Conditions, hit counts and log messages, breakpoints that wait for another, temporary and method
                        breakpoints, snapshot points that don't stop, Smart Step Into, Run to Cursor and Set Next
                        Statement.</p>
                </Card>
                <Card title="Attach to anything running">
                    <p>A .NET program already running, in a container too, and on a Mac with nothing to set up. Several
                        programs debug at once, a tab each, 32-bit ones on Windows too, and with Just My Code off you step into
                        a library's code, from Source Link or decompiled.</p>
                </Card>
                <Card title="Down to the bytes">
                    <p>Mark Object, values pinned in the editor, each stop's time since the last, a Modules window, and a
                        Memory tab showing the bytes where a variable points.</p>
                </Card>
            </div>

            <div class="feature flip" id="blazor">
                <div class="text">
                    <h3>Blazor, in the browser too</h3>
                    <p>Debug a Blazor Web App and its server stops in one tab while its WebAssembly components stop in the
                        browser in the tab beside it: breakpoints, stepping, Variables, watches and the hover card, under
                        Aspire and in containers too.</p>
                    <p>With Hot Reload a component's edit shows at once and a saved stylesheet applies in place, the page
                        kept up. The page opens in Chrome, Edge, Chromium or Brave, on a profile of Passenger's own.</p>
                </div>
                <Shot name="blazor-wasm" alt="A Blazor Web App debugged in Passenger: its WebAssembly component stopped at a breakpoint in the browser, in a WebAssembly tab beside the server's, the component's fields in Variables" />
            </div>
        </div>
    </section>

    <section id="profiling">
        <div class="wrap">
            <p class="kicker">Profiler</p>
            <h2>See where the time and memory go</h2>
            <p class="intro">A profiler of Passenger's own, over the runtime's EventPipe, for a program you run, one already
                running, or a service in its container.</p>

            <div class="feature">
                <div class="text">
                    <h3>Where the time goes</h3>
                    <p>Sampling from a program's first instruction or attached to one already running: its call tree, hot
                        spots, flame graph, allocations and garbage collections, narrowed to any stretch of the
                        timeline.</p>
                    <h3>What holds the memory</h3>
                    <p>A memory snapshot counts the heap by type, with each object's retained size, and shows the shortest
                        paths that keep it alive. Two snapshots compared say which objects are new, which died and which
                        survived.</p>
                </div>
                <Shot name="profiler" alt="Passenger's .NET performance profiler: a run's timeline above its call tree, the hot path opened" />
            </div>
        </div>
    </section>

    <section id="xaml">
        <div class="wrap" id="avalonia">
            <p class="kicker">XAML</p>
            <h2>See your XAML as you write it, and as it runs</h2>
            <p class="intro">Passenger is built with Avalonia, and it gives XAML the help C# gets, from the project's own
                assemblies and the framework's own compiler and previewer, for Avalonia, WPF, WinUI and .NET MAUI alike, and
                Windows Forms gets a designer of its own. <a href="/designers">The designers in depth</a>.</p>

            <div class="feature">
                <div class="text">
                    <h3>XAML as you type</h3>
                    <p>Completion of controls, properties, values, resources, selectors and binding paths, checked against
                        <code>x:DataType</code> or WPF's design-time data context, the XAML compiler's errors on their lines,
                        and a missing property, command or converter made from where it is used. A rename reaches across C#
                        and XAML, either way.</p>
                    <p>XAML Preview draws the file beside it as you type (WPF's on Windows), and the XAML workspace sets the
                        file, its preview and the running app's tree side by side, one selection across the three.</p>
                </div>
                <Shot name="xaml" alt="An Avalonia .axaml file with XAML completion of a binding path, and XAML Preview drawing it beside the editor" />
            </div>

            <div class="feature flip">
                <div class="text">
                    <h3>The running app, from its XAML</h3>
                    <p>Debug an Avalonia app, or a WPF app on Windows, and the Live Visual Tree shows its controls as they are,
                        each property with where its value came from and each style with why it applies or not. In Avalonia
                        the XAML shows each binding's value after its line, and a breakpoint goes on an element.</p>
                    <p>Save a XAML file and XAML Hot Reload puts it in the running Avalonia, WPF or MAUI app. A binding that
                        fails is a row in Problems with a fix, and can stop the debugger like an exception, and a breakpoint
                        in a MAUI or WPF page's XAML stops where its element is made.</p>
                </div>
                <Shot name="live-tree" alt="Debugging an Avalonia app: an element chosen in the Live Visual Tree, its details in the Properties window under it, and binding values after the XAML's lines" />
            </div>
        </div>
    </section>

    <section id="agents">
        <div class="wrap">
            <p class="kicker">AI agents</p>
            <h2>Ask your AI agent, and it uses the whole IDE</h2>
            <p class="intro">Connect Claude Code, Codex, GitHub Copilot, Antigravity or another AI coding agent to Passenger, and
                it debugs, tests and tries your app as you would, instead of guessing from the text. It asks you before it
                changes anything in your window, and you can allow a tool once, until you close the window, or always in
                that folder.</p>

            <Asks few />
            <div class="actions">
                <a class="button primary" href="/agents#setup">Connect your agent</a>
                <a class="button" href="/agents">What else it can do</a>
            </div>
            <p class="under">Passenger is an MCP server, the standard way agents use tools, so any agent that can add one works
                with it.</p>
            <Shot name="agent" alt="A coding agent in Passenger's terminal driving the Avalonia app it builds over MCP: it starts the app under the debugger, finds its Water button, clicks it and reads the plants' moisture back, while the Live Visual Tree shows the button it clicked and the Properties window its details" />
        </div>
    </section>

    <section id="web">
        <div class="wrap">
            <p class="kicker">Web apps and their data</p>
            <h2>See every request your app serves, with its SQL</h2>
            <p class="intro">For ASP.NET Core and EF Core: what your app serves and what it asks of the database, as it runs,
                with no change to the app.</p>
            <div class="feature">
                <div class="text">
                    <h3>Live requests and their queries</h3>
                    <p>The Requests window lists each request a running app serves, and the database commands it ran, with
                        their times and rows. A command run again for every row (an N+1) or a slow one is marked, and a
                        request opens at its handler, or at the exception that ended it.</p>
                    <p>It works for Run, Debug and Profile, and for the services of a compose run or an AppHost.</p>
                </div>
                <Shot name="requests" alt="Passenger's Requests window following an ASP.NET Core API as it runs: each GET /plants/thirsty request marked N+1, its repeated SQL query marked with its reads and times" />
            </div>
            <div class="grid">
                <Card title="Your databases, in DB Deck" id="databases" more={["/databases", "DB Deck"]}>
                    <p>The databases your app uses, found in its settings and its Compose or Aspire run: browse their schema,
                        run SQL with completion from the live database, and edit rows you submit in one transaction.</p>
                </Card>
                <Card title="EF Core migrations that run" id="migrations">
                    <p>The Migrations window lists each context's migrations and whether the database has them: add, remove,
                        update, script and bundle. Before <code>dotnet&nbsp;ef</code> runs it finds what would stop it (the
                        tool missing or of another version, the Design package, a provider behind) and offers the fix. Each
                        action runs in the environment you choose, Staging or Production among them, and during a compose run
                        or an AppHost it works on the database that run uses.</p>
                </Card>
                <Card title="Endpoints from your code">
                    <p>Minimal APIs, controllers, Razor Pages, Blazor, SignalR and gRPC routes read from the code with no
                        build, each sent to the running app from its icon. An app's OpenAPI document becomes requests, each
                        response checked against it.</p>
                </Card>
                <Card title="Logs, traces and settings">
                    <p>Turn on Collect logs and traces and a project's run shows its OpenTelemetry logs and traces beside its
                        console. <code>appsettings.json</code> and user secrets complete the keys your code reads, and a
                        stopped EF Core query shows its SQL in the debugger.</p>
                </Card>
            </div>
        </div>
    </section>

    <section id="services">
        <div class="wrap">
            <p class="kicker">Containers and Aspire</p>
            <h2>Debug Docker Compose and Aspire services</h2>
            <p class="intro">Passenger runs an app made of several services as one. Your compose files, Dockerfiles and
                Aspire AppHosts are run configurations as the solution opens, and every .NET service in them runs under
                Passenger's debugger, Hot Reload and profiler, wherever it runs.</p>

            <div class="feature">
                <div class="text">
                    <h3>Every service under the debugger</h3>
                    <p>Debug holds each .NET service at its start, attaches inside its container and lets it go, so a
                        breakpoint in <code>Main</code> stops. Each service gets a Debug tab with its log as its console, and
                        Hot Reload reaches them all. A code change needs no image rebuild, and Rerun restarts only the
                        services whose build changed.</p>
                    <h3>Aspire's IDE</h3>
                    <p>Run or debug an AppHost and Aspire asks Passenger to start each project. The Aspire window shows its
                        resources, their consoles, logs and traces, charts each one's metrics and draws the AppHost as a
                        graph, and its code help checks every connection string against the AppHost.</p>
                    <a class="more" href="/containers">Containers and Aspire in depth</a>
                </div>
                <Shot name="aspire" alt="An Aspire AppHost debugged in Passenger: the API service stopped at a breakpoint with its values after the lines, a Debug tab for each service, and the Aspire window listing both services running with the API's details" />
            </div>

            <div class="grid">
                <Card title="One service at a time">
                    <p>From a service's row, or the run icon beside it in the compose file: debug it, attach to it, restart
                        or profile it in its container while the others run on.</p>
                </Card>
                <Card title="The Containers window">
                    <p>Compose projects and their services, containers, images, volumes and networks: logs, stats, files,
                        details and a shell.</p>
                </Card>
                <Card title="Compose files, understood">
                    <p>Each <code>{"${VAR}"}</code> shown as it comes out, names completed, renamed and checked, and a connection
                        string a service never gets warned of, with its fix.</p>
                </Card>
                <Card title="Images published and checked">
                    <p>Publish ships the SDK's container image, several tags and platforms, to your registry. An image's
                        known vulnerabilities show through your own Docker Scout, when you ask.</p>
                </Card>
                <Card title="Your engine, as it is">
                    <p>Docker Desktop, Colima, OrbStack, Rancher Desktop, Podman or a remote engine, through your own
                        <code>docker</code> command.</p>
                </Card>
                <Card title="Nothing left behind">
                    <p>Stop, closing the folder or a crash takes down what a run started. Your own containers are never
                        touched without asking.</p>
                </Card>
            </div>
        </div>
    </section>

    <section id="godot">
        <div class="wrap">
            <p class="kicker">Games</p>
            <h2>Godot 4 games, in C# and GDScript</h2>
            <p class="intro">Passenger checks your C# against your scenes, reads GDScript and shaders as Godot does, and
                debugs, profiles and Hot Reloads the running game, beside Godot's editor or as its script editor.
                <a href="/godot">Godot in depth</a>.</p>
            <div class="grid">
                <Card title="C# that knows its scenes">
                    <p>Node paths, <code>res://</code> paths, exports, signals and input actions complete and are checked
                        against the scenes that run the script.</p>
                </Card>
                <Card title="Both languages, one debugger">
                    <p>A breakpoint in C# or GDScript stops the game, and a script you save reloads in it.</p>
                </Card>
                <Card title="The running game, tuned">
                    <p>Its nodes and values in the Live Visual Tree, changed while it plays and kept into the scene.</p>
                </Card>
            </div>
        </div>
    </section>

    <section id="tour">
        <div class="wrap">
            <p class="kicker">The rest</p>
            <h2>Everything else a full .NET IDE has</h2>
            <p class="intro">Passenger is .NET from the window to the debugger, over the libraries a C# IDE
                needs: Roslyn, MSBuild, ICorDebug, EventPipe, VSTest and Microsoft.Testing.Platform.</p>

            <div class="switch">
                <p><strong>Coming from Visual Studio?</strong> Visual Studio's keys are the default, chords included.
                    Coming from VS Code, IntelliJ IDEA or Emacs, choose its keys at the first start or in Settings; from Vim,
                    turn on <a href="#vim">Vim mode</a>. Coming from Rider, each keymap is the one Rider gives the same name,
                    so its actions are where your hands expect them.</p>
                <p><strong>A full .NET IDE on the Mac.</strong> Visual Studio for Mac was retired in August 2024. Passenger
                    runs natively on Apple Silicon and Intel Macs, and its debugger attaches with nothing to set up.</p>
            </div>

            <div class="feature">
                <div class="text">
                    <h3>The editor and C#</h3>
                    <p>A text control of its own over an immutable rope: multiple carets, folding, soft wrap, live, postfix
                        and surround templates, inlay hints, and splits and tabs in windows of their own. A key costs what it
                        changed, not the file's size.</p>
                    <p>C# comes from Roslyn: diagnostics, completion, signature help, quick fixes a light bulb points to,
                        refactorings such as Change Signature, Extract Interface, Move and Safe Delete, Go to Declaration,
                        Implementation and Base Symbols, Find Usages, hierarchies and decompiled library sources. Problems
                        lists the whole solution's without a build, and Razor and Blazor files get C# and HTML help together. A
                        regex, JSON or SQL in a string is colored as its own language, and a click on the swatch before a
                        color in C#, XAML or CSS picks another.</p>
                </div>
                <Shot name="editor" alt="Passenger's C# editor: completion open after a dot, inlay hints, and the change bars of uncommitted lines" />
            </div>

            <div class="feature flip" id="git">
                <div class="text">
                    <h3>Git</h3>
                    <p>The Commit window with its changes, where ticking changes in a file's diff commits only those and
                        what you untick stays held back until you tick it again, the log with its branch graph and
                        branches, side-by-side diffs with the changed words marked, blame, change
                        bars in the gutter that roll a change back, the history of a file, a folder or a selection, stashes,
                        push, pull and fetch with the commits to pull and push in the status bar, conflicts resolved in a
                        three-way merge, and commits signed with SSH, GPG or X.509. An interactive rebase shows the history
                        it will make before it runs, and worktrees, tags, remotes and submodules each have a place, several
                        repositories in one Commit window.</p>
                </div>
                <Shot name="git" alt="The Git window's log with its branch graph and a commit's details, beside the Commit window's changes" />
            </div>

            <div class="feature">
                <div class="text">
                    <h3>Find anything</h3>
                    <p>Search Everywhere, Go to File, Go to Symbol and Find Action. Find and Replace in Files across the
                        solution, a project, a folder or a scope, with a file mask and a preview. Find Usages in a window of its
                        own, Recent Files and Recent Locations, bookmarks and File Structure.</p>
                </div>
                <Shot name="find-in-files" alt="Find in Files across a .NET solution: every match with its file and line, the chosen one previewed below" />
            </div>

            <div class="feature flip">
                <div class="text">
                    <h3>Show Usages</h3>
                    <p>Every use of the symbol at the caret in a popup over the code, its own file's first, each with its
                        line, a C# member's uses in XAML among them. Choose one to go there, or keep them all in the Find
                        window. A click with a modifier, or a mouse button of its own, runs any action you bind to it.</p>
                </div>
                <Shot name="usages" alt="Show Usages of a C# property: every place the solution uses it in a popup at the caret, each with its file and line" />
            </div>

            <div class="feature">
                <div class="text">
                    <h3>Project files</h3>
                    <p>In a <code>.csproj</code>, <code>.props</code> or <code>.targets</code>: completion of elements,
                        properties, items and their values, and of package ids and versions from your feeds, the version going to
                        <code>Directory.Packages.props</code> under central package management. A property's hover shows its
                        evaluated value and where it was set.</p>
                </div>
                <Shot name="project-files" alt="An MSBuild project file with code help: a property's evaluated value and where it is set" />
            </div>

            <div class="feature flip">
                <div class="text">
                    <h3>The web languages</h3>
                    <p>JavaScript, TypeScript, HTML, CSS, SCSS, Less, JSON, Dockerfiles and YAML through their language
                        servers on Node.js or Bun: completion, checks, navigation and formatting, TypeScript on the
                        project's own version and JSON against its schema. The project's own ESLint, Oxlint and Biome show
                        their problems as you type with their fixes, its Prettier, Oxfmt or Biome formats on Reformat Code
                        and on save, and a class attribute completes from every stylesheet the page uses.</p>
                </div>
                <Shot name="web" alt="A TypeScript file with completion from its language server" />
            </div>

            <div class="feature">
                <div class="text">
                    <h3>Your page, as you write it</h3>
                    <p>An HTML file previews beside its markup in your system's own web view, following each edit and
                        keeping your place as you type. Markdown and SVG files preview beside their text the same way, an
                        SVG with the images it names.</p>
                </div>
                <Shot name="html-preview" alt="An HTML file in Passenger with its live preview beside it: a styled landing page next to its markup" />
            </div>

            <div class="feature flip">
                <div class="text">
                    <h3>Resources and translations</h3>
                    <p>A <code>.resx</code> opens as a table of its keys, values and comments, each cell written in place,
                        and an XLIFF file as its units' sources, targets and states. A localizer's keys complete in your C#,
                        and a key a language lacks is warned of where the code reads it, its fix asking for the
                        translation.</p>
                </div>
                <Shot name="resx" alt="An app's .resx strings as a table of keys, values and comments, in Passenger" />
            </div>

            <div class="grid">
                <Card title="Code, understood" id="understanding">
                    <p>Signposts above each type and member count its usages, implementations and authors, a dependency map
                        shows how your projects depend on each other with layer rules checked as you type, Find Code Clones
                        finds what the solution repeats, Code Metrics measures it, and the Compiled Code and Syntax Tree
                        windows show what the compiler makes of it.</p>
                </Card>
                <Card title="Vim mode" id="vim">
                    <p>Turned on in Settings, live, in every editor: normal, insert, replace and visual modes (by
                        characters, lines or a block), counts, motions, marks and search, the operators <code>d c y &lt; &gt;
                        = gq gu gU g~</code> with text objects, registers with the clipboard as <code>+</code> and
                        <code>*</code>, <code>.</code>, macros, and ex commands from <code>:s</code> and <code>:g</code> to
                        <code>:normal</code>. <code>=</code> lays code out as Reformat Code does, <code>:action</code> runs
                        any action of the IDE, and a <code>vimrc</code> beside the settings keeps your mappings and leader.
                        Completion, refactorings, multiple carets and relative line numbers work with it, each Ctrl key Vim
                        and your keymap both want goes to the one you choose, and where Vim's and Neovim's defaults differ
                        it takes Neovim's.</p>
                </Card>
                <Card title="Build, run and publish">
                    <p>A Solution view as MSBuild evaluates it, shared projects and source generators' files included,
                        builds in the configuration and platform you choose with their errors in Problems, run configurations
                        from your launch profiles and a Node package's scripts, runs of several parts started in order, Run
                        Anything on a double Ctrl, consoles whose stack frames link to their lines, and Publish to a folder, a
                        container image or an AppHost's own deploy steps.</p>
                </Card>
                <Card title="Unit tests" id="tests">
                    <p>xUnit, NUnit, MSTest and TUnit, through VSTest or Microsoft.Testing.Platform: found from the code before
                        any build, bUnit's tests in <code>.razor</code> files among them, run marks in the gutter, any test
                        debugged, and results kept across restarts. Coverage
                        marks the lines and branches a run reached, continuous testing reruns what your edit reaches as you
                        save, sessions keep sets of tests, and Create Fake writes a test double. A failed Avalonia headless
                        test (xUnit v3) carries a picture of each window as it was.</p>
                </Card>
                <Card title="Reqnroll and SpecFlow" id="bdd">
                    <p>A <code>.feature</code> file checked as you type, each step matched to its definition with no build,
                        completed, renamed and found everywhere, and an undefined one defined in a step. Run or debug a
                        scenario from its line and every step shows how it went; a Step Library lists every
                        definition.</p>
                </Card>
                <Card title="Local History" id="history">
                    <p>Every version of your files Passenger has seen, for five days of work, whatever Git knows: compared,
                        labeled and put back.</p>
                </Card>
                <Card title="NuGet" id="nuget">
                    <p>The feeds your <code>nuget.config</code> names, packages installed, updated and removed per project or
                        in every project at once, updates that keep to each reference's version range, central package
                        management, what each package brings in, and deprecated or vulnerable versions marked before they go
                        in, with the version to use instead.</p>
                </Card>
                <Card title="Terminal">
                    <p>A terminal emulator of its own with a shell per tab, where vim, less and htop run full-screen. A console
                        program can run and be debugged in it, and one drawn with Spectre.Console or Terminal.Gui runs
                        there from the start.</p>
                </Card>
                <Card title="Previews and tables">
                    <p>Images zoom, SVG and HTML files preview, fonts open as previews, and CSV, TSV and Excel workbooks
                        open as tables that sort and that Find searches.</p>
                </Card>
                <Card title="Windows and layout">
                    <p>Tool windows docked, floating or as tabs among your files, titled tabs, editor tabs split, down a side
                        or in windows of their own, a menu bar and a toolbar in a row of its own if you want them, diffs
                        beside your files, a layout for ultrawide screens, and the whole interface scaled larger.</p>
                </Card>
                <Card title="New projects and files">
                    <p>New Solution and New Project offer every template <code>dotnet&nbsp;new</code> has, with their
                        options, the mobile ones with the workload they need, and a Godot 4 game of Passenger's own. New
                        Item groups what a project can take by kind, and says what it will make before it does.</p>
                </Card>
                <Card title="Updates">
                    <p>Each new release downloads in the background and installs as Passenger closes, then shows what's
                        new, on Windows, macOS and Linux.</p>
                </Card>
                <Card title="Accessibility" more={["/accessibility", "What each system gets"]}>
                    <p>VoiceOver, Narrator, NVDA and JAWS read the code editor and the terminal, Read as Text opens the
                        rest as plain text, sound cues mark errors and breakpoints, and a High Contrast theme comes on when
                        your system asks for one.</p>
                </Card>
            </div>
        </div>
    </section>

    <section id="looks" class="looks">
        <div class="wrap">
            <p class="kicker">Make it yours</p>
            <h2>Themes with character</h2>
            <p class="intro">A theme sets more than colors: the layout, the code's and the window's fonts, its shapes, colors
                for each language and a faint picture behind your code. Passenger carries its own theme and Cubicle, with
                a menu bar, a full toolbar and each panel a box of its own in a cool blue frame, and Settings offers eleven
                more from Passenger's themes repository, each with a character of its own.</p>
            <Shot name="themes" width={1920} height={1092} still="themes-still" kind="cycle" alt="Passenger's window changing theme every two seconds, each named in its title bar: Passenger, Cubicle, Harbour, Sorbet, Nocturne, Saffron, Bonbon, Ledger, Slate, Orbit, Nightjar, Moss and Phosphor, the light page passing over Nocturne, Slate and Nightjar, which are dark only" />
            <div class="grid">
                <Card title="Pictures, fonts and layouts">
                    <p>Harbour's tide lines, Nocturne's crescent moon, Ledger's graph paper, Moss's ferns and Phosphor's
                        scanlines, each theme with open fonts that suit it and the layout it opens on, its own colors
                        checked for contrast.</p>
                </Card>
                <Card title="VS Code themes, from Open VSX">
                    <p>Browse VS Code Themes searches Open VSX and draws the theme you choose at once, and a Passenger
                        theme can lay its shapes, fonts and pictures over a VS Code theme's colors. A theme is read as
                        data, nothing of its extension run.</p>
                </Card>
                <Card title="Yours to add">
                    <p>Themes come from a folder, a GitHub repository or an address you add in Settings, kept once chosen,
                        so they draw offline. Every file has an icon of its own in each theme's colors, a theme can draw
                        them from a VS Code icon theme such as Catppuccin's, and the editor's and the terminal's fonts are
                        yours to choose.</p>
                </Card>
            </div>
        </div>
    </section>

    <section id="teams">
        <div class="wrap">
            <p class="kicker">For teams</p>
            <h2>Ready for your company's code</h2>
            <p class="intro">Passenger works with what your team already has in the repository, and asks nothing of your
                company.</p>
            <dl class="facts">
                <div>
                    <dt>Private feeds</dt>
                    <dd>The feeds your <code>nuget.config</code> names, with their credentials or a credential provider such
                        as Azure Artifacts', and package source mapping, as restore reads them.</dd>
                </div>
                <div>
                    <dt>Vulnerable and deprecated packages</dt>
                    <dd>Versions with a known advisory, or deprecated by their owner, marked from your feeds' data before
                        they go in, with the version to use instead.</dd>
                </div>
                <div>
                    <dt>Shared run configurations</dt>
                    <dd>Run configurations come from the launch profiles, compose files and AppHosts in the repository, and
                        Write to Launch Profile puts a change back there for everyone.</dd>
                </div>
                <div>
                    <dt>Your <code>.editorconfig</code></dt>
                    <dd>Indentation, line endings, charset and Reformat Code follow it, file by file, the status bar says
                        where a file's indent came from, and Settings shows what it sets over each option.</dd>
                </div>
                <div>
                    <dt>Signed commits</dt>
                    <dd>Commits signed with SSH, GPG or X.509 as your Git configuration asks, the passphrase asked in
                        Passenger, and each commit's signature shown in the log.</dd>
                </div>
                <div>
                    <dt>Database credentials kept safe</dt>
                    <dd>DB Deck keeps passwords in your system's credential store, never in a file, and a production
                        connection asks before any statement that changes data.</dd>
                </div>
                <div>
                    <dt>Agents for the whole team</dt>
                    <dd>A <code>.mcp.json</code> committed to the repository gives everyone there who uses Claude Code or
                        GitHub Copilot Passenger's tools.</dd>
                </div>
                <div>
                    <dt>Code that waits for your trust</dt>
                    <dd>A folder opened for the first time asks whether you trust it; until you do, none of its code runs,
                        its builds and Git's hooks included.</dd>
                </div>
                <div>
                    <dt>Nothing to sign up for</dt>
                    <dd>No account, no license server and no telemetry: nothing to approve but the licenses its notices
                        list, and nothing sent about your code.</dd>
                </div>
            </dl>
        </div>
    </section>

    <section id="faq">
        <div class="wrap">
            <h2>Questions</h2>
            <div class="faq">
                <details>
                    <summary>Is it really free? What's the catch?</summary>
                    <p>It is free and open source under the MIT license, for work and personal projects alike, with no paid
                        edition, no trial and no account. There is no catch to find in the code: it is all
                        <a href="https://github.com/Zaneris/passenger">on GitHub</a>, and the notices list every package and
                        asset it carries, each with its license: two Microsoft assemblies inside Roslyn's server aren't
                        open source.</p>
                </details>
                <details>
                    <summary>Is it ready for daily work?</summary>
                    <p>Passenger is young (0.5.10), and its own development runs through it every day: the coding agents
                        that write much of it work through its MCP server. Its tests drive the whole IDE, a window with real
                        keys and clicks, on macOS, Windows and Linux, and a release ships only once its core tests pass
                        on all three. Each release's notes say what it does and its known limits, so you can judge for
                        your own projects.</p>
                </details>
                <details>
                    <summary>Which systems and projects does it run on?</summary>
                    <p>Windows (x64 and Arm64), macOS (Apple Silicon and Intel), and Linux (x64 and Arm64), with a .NET SDK from 8 for your projects.
                        It works with modern .NET (CoreCLR): console, ASP.NET Core, Blazor, Avalonia, WPF and .NET MAUI
                        projects, Windows Forms and WinUI apps on Windows, Android and iOS apps from .NET 11, Godot 4 games in
                        C# and GDScript, and the services of a
                        compose file or an Aspire AppHost. .NET Framework and Mono aren't Passenger's.</p>
                </details>
                <details>
                    <summary>Does it need an account or send data?</summary>
                    <p>No account, no sign-in and no telemetry. Passenger reaches the network only for what you use (your
                        package feeds, a JSON file's schema, a Dockerfile's base image) and once a day to ask GitHub whether
                        a newer release is out, sending nothing but its version, which Settings can turn off.</p>
                </details>
                <details>
                    <summary>How are bugs reported and fixed?</summary>
                    <p>In <a href="https://github.com/Zaneris/passenger/issues">GitHub's issues</a>: say what you did, what
                        you expected and what happened, with the log (Help, Show Log). Fixes land on <code>main</code> and ship
                        in the next release's notes.</p>
                </details>
                <details>
                    <summary>Is it in my language?</summary>
                    <p>Passenger speaks English, German, French, Spanish, Italian, Brazilian Portuguese, Turkish, Simplified
                        Chinese, Japanese, Hindi and Punjabi, following your system's language by default. <a href="/languages">The
                        languages</a>, and how to help make a translation better.</p>
                </details>
                <details>
                    <summary>Can I use it with a screen reader?</summary>
                    <p>Yes, on Windows and macOS: Narrator, NVDA, JAWS and VoiceOver read the code editor and the terminal by
                        character, word and line, and hear completion, status messages and the trees. On Linux, Orca reads
                        the code editor, the terminal and dialogs, not menus and completion yet. <a href="/accessibility">What each system gets</a>, and what isn't there
                        yet.</p>
                </details>
                <details>
                    <summary>Can my AI coding agent use it?</summary>
                    <p>Yes: Claude Code, Codex, GitHub Copilot, Antigravity and any agent that can add an MCP server use
                        Passenger's tools. <a href="/agents#setup">Set it up</a> in a minute.</p>
                </details>
            </div>
        </div>
    </section>

    <section id="download">
        <div class="wrap">
            <h2>Download</h2>
            <p class="status" id="release-status"></p>
            <div class="downloads">
                <div class="platform" id="macos">
                    <h3>macOS</h3>
                    <ul>
                        <li><a data-asset="Passenger-macos-arm64.dmg" href="https://github.com/Zaneris/passenger/releases/latest/download/Passenger-macos-arm64.dmg">Apple Silicon <span class="kind">.dmg</span></a></li>
                        <li><a data-asset="Passenger-macos-x64.dmg" href="https://github.com/Zaneris/passenger/releases/latest/download/Passenger-macos-x64.dmg">Intel <span class="kind">.dmg</span></a></li>
                    </ul>
                    <p class="note">Apple Silicon for a Mac with an M chip, Intel for one with an Intel processor (About
                        This Mac says which). Drag Passenger onto Applications, then choose Tools | Add the
                        passenger-ide Command… for its <code>passenger-ide</code> command in a terminal. Or
                        install it with Homebrew, <code>brew install passenger-ide</code>, which puts the command
                        on your PATH too. Each new release downloads in the background and installs as Passenger
                        closes.</p>
                </div>
                <div class="platform">
                    <h3>Windows</h3>
                    <ul>
                        <li><a data-asset="Passenger-windows-x64.exe" href="https://github.com/Zaneris/passenger/releases/latest/download/Passenger-windows-x64.exe">x64 <span class="kind">installer</span></a></li>
                        <li><a data-asset="Passenger-windows-arm64.exe" href="https://github.com/Zaneris/passenger/releases/latest/download/Passenger-windows-arm64.exe">Arm64 <span class="kind">installer</span></a></li>
                    </ul>
                    <p class="note">Arm64 for a PC with an Arm processor, such as a Snapdragon, x64 for one with Intel or
                        AMD (Settings | System | About says which). Installs for you alone, with no
                        administrator, and puts the <code>passenger-ide</code> command on your Path. Or install it with
                        WinGet, <code>winget install PassengerIDE.Passenger</code>, which puts the command on your Path
                        too. Each new release
                        downloads in the background and installs as Passenger closes.</p>
                </div>
                <div class="platform">
                    <h3>Linux</h3>
                    <ul>
                        <li><a data-asset="Passenger-linux-x64.tar.gz" href="https://github.com/Zaneris/passenger/releases/latest/download/Passenger-linux-x64.tar.gz">x64 <span class="kind">.tar.gz</span></a></li>
                        <li><a data-asset="Passenger-linux-arm64.tar.gz" href="https://github.com/Zaneris/passenger/releases/latest/download/Passenger-linux-arm64.tar.gz">Arm64 <span class="kind">.tar.gz</span></a></li>
                    </ul>
                    <p class="note">Unpack it and run its <code>install.sh</code>, for you alone or for everyone, which
                        links the <code>passenger-ide</code> command. Installed so, it updates itself as on macOS and
                        Windows.</p>
                    <a class="more" href="/linux">How to install on Linux</a>
                </div>
                <div class="platform portable" id="portable">
                    <h3>Portable</h3>
                    <ul>
                        <li><a data-asset="Passenger-windows-x64-portable.zip" href="https://github.com/Zaneris/passenger/releases/latest/download/Passenger-windows-x64-portable.zip">Windows x64 <span class="kind">.zip</span></a></li>
                        <li><a data-asset="Passenger-windows-arm64-portable.zip" href="https://github.com/Zaneris/passenger/releases/latest/download/Passenger-windows-arm64-portable.zip">Windows Arm64 <span class="kind">.zip</span></a></li>
                        <li><a data-asset="Passenger-macos-arm64.zip" href="https://github.com/Zaneris/passenger/releases/latest/download/Passenger-macos-arm64.zip">macOS, Apple Silicon <span class="kind">.zip</span></a></li>
                        <li><a data-asset="Passenger-macos-x64.zip" href="https://github.com/Zaneris/passenger/releases/latest/download/Passenger-macos-x64.zip">macOS, Intel <span class="kind">.zip</span></a></li>
                    </ul>
                    <p class="note">Unpack it anywhere, a USB stick included, and make a folder named <code>data</code>
                        in the Passenger folder it gives. That copy keeps its settings, layout, trusted folders and
                        history there, never in your own folders, and says when a release is out without replacing
                        itself. Linux's archive is portable the same way.</p>
                </div>
            </div>
            <p class="under">Want what comes next before it's finished? <a href="/previews">Try a preview</a>.</p>
            <div class="needs">
                <p>Passenger needs:</p>
                <ul>
                    <li><strong>A .NET SDK for the projects you open,
                        .NET <Version of="dotnet.least" /> or later.</strong> It builds and runs them with it; without one, it names the one that is
                        missing. Its own language server, project host and debugger run on
                        the .NET it carries, whatever the machine has.</li>
                    <li><strong>Git</strong>, for version control.</li>
                    <li><strong>Node.js</strong>, or Bun
                        for a folder that uses it, for JavaScript, TypeScript, HTML,
                        CSS, JSON, Dockerfiles and YAML: Node.js <Version of="node.least.typescript" /> or later for TypeScript,
                        <Version of="node.least.yaml.0" /> or later for YAML.
                        C#, XAML, GDScript and shaders do without them.</li>
                    <li><strong>Chrome, Edge or another Chromium browser</strong>, for debugging Blazor's WebAssembly.</li>
                    <li><strong>For mobile apps</strong>, .NET's workload for each platform, with the Android SDK and a JDK
                        for Android, which Passenger installs once you agree, and Xcode on a Mac for iOS and Mac
                        Catalyst. Android apps build on Windows, macOS and x64 Linux.</li>
                    <li><strong>A container engine running Linux containers</strong> (Docker Desktop, Colima, OrbStack,
                        Rancher Desktop, Podman or a remote engine), only for compose files, Dockerfiles and an AppHost's
                        containers.</li>
                    <li><strong>Godot 4</strong>, for Godot games (its .NET build for C#), found from <code>GODOT</code>,
                        the PATH or your applications, or named in Settings.</li>
                </ul>
                <p>Every release, with its notes and its <code>SHA256SUMS</code>, is on
                    <a href="https://github.com/Zaneris/passenger/releases">GitHub</a>.</p>
            </div>
        </div>
    </section>
</main>
