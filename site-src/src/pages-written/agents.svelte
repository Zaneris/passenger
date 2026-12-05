<script module>
    export const title = "Passenger: a C# and .NET MCP server for coding agents";
    export const description = "Give Claude Code, Codex or OpenCode a whole C# IDE: Passenger's MCP server builds, debugs, profiles and drives your app or Godot game. How to set it up.";
    export const modified = "2026-12-03";
    export const nav = {
        label: "Pages",
        links: [
            ["/", "Home"],
            ["/containers", "Containers"],
            ["#setup", "Setup"],
        ],
    };
</script>

<script>
    import Shot from "../components/Shot.svelte";
</script>

<main id="main">
    <div class="hero page-hero">
        <div class="wrap">
            <p class="kicker">For coding agents</p>
            <h1>An MCP server that gives your agent a whole C# IDE</h1>
            <p class="lede">Connect Claude Code, Codex, OpenCode or any MCP agent to Passenger, and it works through the IDE,
                not only your files: it asks the language server rather than guessing from the text, and checks what it
                changed by building, testing, running and debugging it, as you would.</p>
            <div class="actions">
                <a class="button primary" href="#setup">Set it up</a>
                <a class="button" href="/#download">Download Passenger</a>
            </div>
        </div>
    </div>

    <div class="wrap page-body">
        <Shot name="agent" alt="A coding agent in Passenger's terminal driving the Avalonia app it builds over MCP: it starts the app under the debugger, finds its Water button, clicks it and reads the plants' moisture back, while the Live Visual Tree shows the button it clicked and the Properties window its details" />

        <section>
            <h2>What it can do</h2>
            <div class="feature">
                <div class="text">
                    <h3>It tries the app it builds</h3>
                    <p>When the program is an Avalonia app, or a WPF, WinUI or Windows Forms app on Windows, the agent sees it
                        as a person testing it would: a picture of each window, the tree of its controls with their text and state, and clicks,
                        typing, keys and scrolling sent to the window, which never takes your focus or moves your pointer. It
                        reads the app's binding errors and can break on a property's change.</p>
                    <p>A .NET MAUI app it sees and taps where it runs, on an Android device or emulator, an iOS simulator or
                        the Mac: its pages and their controls, a picture of its window, and taps that run as a finger's
                        do.</p>
                    <h3>It plays the game it builds</h3>
                    <p>A Godot game is tried the same way: its scene tree and values, a picture of its frame, clicks and
                        keys, a breakpoint's stop in C# or GDScript, and every copy running. On macOS, on Windows, and on
                        Linux where Xvfb is installed, a game or an app it runs for itself puts no window on your screen.
                        Through Passenger's addon it changes scenes in your Godot editor, each change one step of Godot's
                        Undo.</p>
                    <h3>It works as you do</h3>
                    <p>It finds where things are declared and used, reads the warnings, renames, fixes and formats code as the
                        IDE does, in C#, Razor, XAML, the web languages and project files alike. It builds, runs and tests,
                        sets breakpoints, steps, reads and changes variables, applies Hot Reload and profiles a run. It
                        searches and replaces across files, commits, resolves conflicts, adds packages and types into the
                        terminal.</p>
                </div>
            </div>

            <dl class="tools">
                <div>
                    <dt>Code</dt>
                    <dd>Diagnostics, hovers, declarations, usages, hierarchies, rename, code actions, refactorings and
                        formatting, each file through its own language, the dependency map and the code a solution
                        repeats.</dd>
                </div>
                <div>
                    <dt>Build, run and test</dt>
                    <dd>Builds and publishes with their errors, what Problems lists, runs and their output, Hot Reload, and
                        the unit tests listed and run, with their coverage.</dd>
                </div>
                <div>
                    <dt>Debug and profile</dt>
                    <dd>Breakpoints and snapshot points, launch or attach, several sessions, steps back and forward through
                        a recording, the code a stop won't run, evaluation, values set, the program's console, and a profile's
                        hot spots and memory.</dd>
                </div>
                <div>
                    <dt>Services</dt>
                    <dd>A compose service or an Aspire resource run, debugged, profiled or stopped, its log, its logs,
                        traces and metrics, and the containers' actions.</dd>
                </div>
                <div>
                    <dt>Web apps and data</dt>
                    <dd>A web app's routes, its live requests and their SQL, the EF Core migrations' actions and fixes, and
                        DB Deck's connections, schemas and queries, read-only.</dd>
                </div>
                <div>
                    <dt>The app</dt>
                    <dd>Its windows, controls and their details, pictures, clicks, typing, keys, scrolling and binding
                        errors, on the desktop or a device.</dd>
                </div>
                <div>
                    <dt>Godot</dt>
                    <dd>A game's tree, values, frames and input, each copy running, and scenes changed in your Godot
                        editor.</dd>
                </div>
                <div>
                    <dt>Files, Git and NuGet</dt>
                    <dd>Find and Replace in Files, Local History, status, diffs, the log, commits, checkout, stashes,
                        conflicts, and packages searched, installed and removed.</dd>
                </div>
                <div>
                    <dt>The IDE</dt>
                    <dd>Passenger's own windows pictured, any action by its name, the settings, and the terminal.</dd>
                </div>
            </dl>
        </section>

        <section>
            <h2>Your window, or one of its own</h2>
            <div class="pair">
                <div>
                    <h3><code>--mcp-attach</code>: your window</h3>
                    <p>The agent joins the Passenger window you have open over the folder it works in. Its breakpoints and
                        stops show in your editor, its runs in your Run window, and the status bar names what it is doing. Set
                        it up before Passenger is even running: the agent has its tools from the start, and its first call
                        opens the folder in Passenger, starting it if need be. It never joins a window on another folder,
                        and its tools reach only the folder you have open and, once you trust it, the projects its solution
                        names beside it.</p>
                    <p>The window asks before it lets an agent in, through a socket in your own user's folder: Allow, Don't
                        allow, or Always for this folder (or turn on Settings | Agents | Enable MCP
                        Server). Either way, Passenger asks you before each call of a tool that changes anything, runs code
                        in a paused program or opens another folder in your window, showing what the agent gave it: Allow
                        Once for that call, or Allow for This Session for every call of that tool until the agent
                        disconnects. An agent about to make several changes can ask once for every tool, which Allow for
                        This Session lets it use unasked until it disconnects; Deny keeps each tool asking. A question
                        nobody answers closes after two minutes, and the agent is told so.</p>
                </div>
                <div>
                    <h3><code>--mcp FOLDER</code>: one of its own</h3>
                    <p>The agent starts a Passenger of its own with no window, over a folder or solution, for work it does
                        alone. It asks nothing, so it suits an agent you leave to work while you're away.</p>
                    <h3>Long calls</h3>
                    <p>A call that takes a while (a build, a test run, a debug session waiting for a stop) tells the agent what
                        it is doing every 10 seconds when the agent asks for progress, so an agent that gives up on a silent
                        call waits on.</p>
                    <h3>For the whole team</h3>
                    <p>A <code>.mcp.json</code> committed to your repository gives everyone who works there with Claude Code
                        Passenger's tools.</p>
                </div>
            </div>
        </section>

        <section id="setup" class="agents setup">
            <div>
                <h2>Set it up</h2>
                <p>The quickest way in: Passenger's Settings | Agents shows each agent's setup with your copy's own
                    path filled in, each with a Copy button. The agent starts Passenger from where it is installed:</p>
                <ul class="paths">
                    <li><span>macOS</span><code>/Applications/Passenger.app/Contents/MacOS/Passenger</code></li>
                    <li><span>Windows</span><code>%LOCALAPPDATA%\PassengerIDE\current\Passenger.exe</code></li>
                    <li><span>Linux</span><code>~/.local/bin/passenger-ide</code></li>
                </ul>
                <p>Installed for everyone on Linux, it is <code>/usr/local/bin/passenger-ide</code>. Any other agent that can add
                    an MCP server connects the same way: the command, then <code>--mcp-attach</code>.</p>
            </div>
            <div>
                <details class="client" open>
                    <summary>Claude Code</summary>
<pre>claude mcp add passenger -- \
    /Applications/Passenger.app/Contents/MacOS/Passenger \
    --mcp-attach</pre>
                    <p>Or for everyone working in a repository, in its <code>.mcp.json</code>:</p>
<pre>{`{
  "mcpServers": {
    "passenger": {
      "command": "/Applications/Passenger.app/Contents/MacOS/Passenger",
      "args": ["--mcp-attach"]
    }
  }
}`}</pre>
                </details>
                <details class="client">
                    <summary>Claude Desktop</summary>
                    <p>In Settings | Developer, choose Edit Config, add Passenger, then restart Claude. Claude Desktop
                        starts it in no folder of yours, so name the one to work in after <code>--mcp-attach</code>:</p>
<pre>{`{
  "mcpServers": {
    "passenger": {
      "command": "/Applications/Passenger.app/Contents/MacOS/Passenger",
      "args": ["--mcp-attach", "/Users/you/src/app"]
    }
  }
}`}</pre>
                    <p>On Windows the command is Passenger.exe's full path, each <code>\</code> written <code>\\</code>.</p>
                </details>
                <details class="client">
                    <summary>Codex CLI</summary>
<pre>codex mcp add passenger -- \
    /Applications/Passenger.app/Contents/MacOS/Passenger \
    --mcp-attach</pre>
                    <p>Or in <code>~/.codex/config.toml</code>:</p>
<pre>[mcp_servers.passenger]
command = "/Applications/Passenger.app/Contents/MacOS/Passenger"
args = ["--mcp-attach"]</pre>
                </details>
                <details class="client">
                    <summary>Codex desktop app</summary>
                    <p>In Settings | MCP servers, choose Add server, name it <code>passenger</code>, choose STDIO, give
                        Passenger's path as the command and <code>--mcp-attach</code> as its argument, then save and choose
                        Restart. The app and the Codex CLI share their settings, so adding it in one adds it to both.</p>
                </details>
                <details class="client">
                    <summary>OpenCode</summary>
                    <p>In <code>opencode.json</code>, at your project's root or in <code>~/.config/opencode/</code> for every
                        project, with a timeout of 10 minutes on a call:</p>
<pre>{`{
  "mcp": {
    "passenger": {
      "type": "local",
      "command": ["/Applications/Passenger.app/Contents/MacOS/Passenger", "--mcp-attach"],
      "enabled": true,
      "timeout": 600000
    }
  }
}`}</pre>
                </details>
                <details class="client">
                    <summary>OpenCode 2</summary>
                    <p>OpenCode 2 lists its servers under <code>mcp.servers</code>. Turn Code Mode off for Passenger, so
                        OpenCode calls its tools itself, and give a call 30 minutes, since OpenCode 2 counts a call's whole
                        time whatever progress it hears:</p>
<pre>{`{
  "mcp": {
    "servers": {
      "passenger": {
        "type": "local",
        "command": ["/Applications/Passenger.app/Contents/MacOS/Passenger", "--mcp-attach"],
        "codemode": false,
        "timeout": { "execution": 1800000 }
      }
    }
  }
}`}</pre>
                </details>
            </div>
        </section>
    </div>
</main>
