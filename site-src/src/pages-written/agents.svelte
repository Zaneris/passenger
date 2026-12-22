<script module>
    export const title = "Passenger: a whole C# IDE for your AI coding agent";
    export const description = "Your AI coding agent debugs, tests, profiles and tries your C# app through Passenger, free. Connect Claude Code, Codex, GitHub Copilot, Antigravity or any MCP agent.";
    export const modified = "2026-12-21";
    export const nav = {
        label: "Pages",
        links: [
            ["/", "Home"],
            ["#examples", "Examples"],
            ["#setup", "Setup"],
            ["#asks", "Permissions"],
            ["/containers", "Containers"],
        ],
    };
</script>

<script>
    import Asks from "../components/Asks.svelte";
    import Shot from "../components/Shot.svelte";
</script>

<main id="main">
    <div class="hero page-hero">
        <div class="wrap">
            <p class="kicker">For AI coding agents</p>
            <h1>Give your AI agent a whole C# IDE, free</h1>
            <p class="lede">Connect Claude Code, Codex, GitHub Copilot, Antigravity or another AI coding agent to Passenger, and it
                works as you do: it debugs, runs the tests, profiles and tries the app it changed, instead of guessing from
                the text.</p>
            <div class="actions">
                <a class="button primary" href="#setup">Connect your agent</a>
                <a class="button" href="/#download">Download Passenger</a>
            </div>
            <p class="named">Set up in a minute: <a href="#claude-code">Claude Code</a>, <a href="#claude-desktop">Claude
                Desktop</a>, <a href="#codex">Codex</a>, <a href="#copilot">GitHub Copilot</a>, <a
                href="#antigravity">Antigravity</a>, <a href="#grok-build">Grok Build</a>, <a href="#opencode">OpenCode</a>,
                <a href="#pi">Pi</a> and <a href="#t3-code">T3 Code</a>.</p>
            <p class="under">It connects over MCP, the standard way agents use tools, so any agent that can add an MCP server
                works with it.</p>
        </div>
    </div>

    <div class="wrap page-body">
        <section id="examples">
            <h2>What you can ask your AI agent</h2>
            <p class="intro">Ask in your own words. Your agent does the work through Passenger, in the window you have open,
                and asks you before it changes anything there.</p>
            <Asks />
        </section>

        <section id="setup" class="agents setup">
            <div>
                <h2>Connect your agent</h2>
                <p>The quickest way in: Passenger finds the AI agents installed on your computer and offers to connect
                    them in one click, for this project or everywhere. Settings | Agents lists them, and shows what it
                    changes before it does.</p>
                <p>To set one up by hand, Settings | Agents shows each agent's setup with your copy's own path filled
                    in, each with a Copy button. The agent starts Passenger from where it is installed:</p>
                <ul class="paths">
                    <li><span>macOS</span><code>/Applications/Passenger.app/Contents/MacOS/Passenger</code></li>
                    <li><span>Windows</span><code>%LOCALAPPDATA%\PassengerIDE\current\Passenger.exe</code></li>
                    <li><span>Linux</span><code>~/.local/bin/passenger-ide</code></li>
                </ul>
                <p>Installed for everyone on Linux, it is <code>/usr/local/bin/passenger-ide</code>. Any other agent that can add
                    an MCP server connects the same way: the command, then <code>--mcp-attach</code>.</p>
                <p>In a JSON file on Windows, write each <code>\</code> of Passenger.exe's path as <code>\\</code>. Where an
                    agent starts Passenger outside your project's folder, name the folder after <code>--mcp-attach</code>,
                    as Claude Desktop's setup does.</p>
            </div>
            <div>
                <details class="client" id="claude-code" open>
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
                <details class="client" id="claude-desktop">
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
                </details>
                <details class="client" id="codex">
                    <summary>Codex CLI</summary>
<pre>codex mcp add passenger -- \
    /Applications/Passenger.app/Contents/MacOS/Passenger \
    --mcp-attach</pre>
                    <p>Codex's own time limit would cut off a long build or test run, so give a call 30 minutes in
                        <code>~/.codex/config.toml</code>, or add Passenger there whole:</p>
<pre>[mcp_servers.passenger]
command = "/Applications/Passenger.app/Contents/MacOS/Passenger"
args = ["--mcp-attach"]
tool_timeout_sec = 1800</pre>
                </details>
                <details class="client">
                    <summary>Codex in the ChatGPT desktop app</summary>
                    <p>In the app's Settings | MCP servers, choose Add server, name it <code>passenger</code>, choose STDIO,
                        give Passenger's path as the command and <code>--mcp-attach</code> as its argument, then save the
                        server and choose Restart. The app, the Codex CLI and the Codex IDE extension share this
                        configuration, so adding it in one adds it to all three.</p>
                    <p>Give a call 30 minutes in <code>~/.codex/config.toml</code>, as for the CLI.</p>
                </details>
                <details class="client" id="copilot">
                    <summary>GitHub Copilot</summary>
                    <p>Copilot in VS Code and the Copilot CLI both read <code>~/.copilot/mcp-config.json</code> (in VS Code, run
                        MCP: Add Server, then choose Global, Copilot Global). The timeout gives a call 10 minutes, and ten
                        times that while Passenger tells Copilot its progress:</p>
<pre>{`{
  "mcpServers": {
    "passenger": {
      "type": "stdio",
      "command": "/Applications/Passenger.app/Contents/MacOS/Passenger",
      "args": ["--mcp-attach"],
      "tools": ["*"],
      "timeout": 600000
    }
  }
}`}</pre>
                    <p>Or the Copilot CLI writes the same entry:</p>
<pre>copilot mcp add --timeout 600000 passenger -- \
    /Applications/Passenger.app/Contents/MacOS/Passenger \
    --mcp-attach</pre>
                </details>
                <details class="client" id="antigravity">
                    <summary>Antigravity</summary>
                    <p>Google Antigravity's app, IDE and CLI read <code>~/.gemini/config/mcp_config.json</code>, or a
                        project's <code>.agents/mcp_config.json</code>. Antigravity stops a call after 3 minutes unless
                        <code>timeoutSeconds</code> gives it longer, here 30 minutes:</p>
<pre>{`{
  "mcpServers": {
    "passenger": {
      "command": "/Applications/Passenger.app/Contents/MacOS/Passenger",
      "args": ["--mcp-attach"],
      "timeoutSeconds": 1800
    }
  }
}`}</pre>
                </details>
                <details class="client" id="grok-build">
                    <summary>Grok Build</summary>
                    <p>Grok Build, formerly Cursor, still reads Cursor's file: put this in your project's
                        <code>.cursor/mcp.json</code>, where <code>{"${workspaceFolder}"}</code> names the project's folder
                        for Passenger to work in:</p>
<pre>{`{
  "mcpServers": {
    "passenger": {
      "type": "stdio",
      "command": "/Applications/Passenger.app/Contents/MacOS/Passenger",
      "args": ["--mcp-attach", "\${workspaceFolder}"]
    }
  }
}`}</pre>
                    <p>For Grok Build's terminal agent, which gives a call 100 minutes, run:</p>
<pre>grok mcp add passenger -- \
    /Applications/Passenger.app/Contents/MacOS/Passenger \
    --mcp-attach</pre>
                </details>
                <details class="client" id="opencode">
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
                        OpenCode calls its tools itself. OpenCode 2 counts a call's whole time whatever progress it hears,
                        so a call that never comes back ends after 30 minutes rather than 12 hours:</p>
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
                <details class="client" id="pi">
                    <summary>Pi</summary>
                    <p>With <code>--exposure direct</code>, Pi calls Passenger's tools itself rather than from codemode's
                        scripts, and a call runs on for as long as Passenger tells Pi its progress, every 10 seconds:</p>
<pre>pi mcp add passenger --exposure direct -- \
    /Applications/Passenger.app/Contents/MacOS/Passenger \
    --mcp-attach</pre>
                </details>
                <details class="client" id="t3-code">
                    <summary>T3 Code</summary>
                    <p>In T3 Code's Settings | Tools, or in <code>~/.t3/userdata/settings.json</code>, Passenger reaches every
                        agent T3 Code runs but Pi and Muse Code:</p>
<pre>{`{
  "mcpServers": {
    "passenger": {
      "command": "/Applications/Passenger.app/Contents/MacOS/Passenger",
      "args": ["--mcp-attach"]
    }
  }
}`}</pre>
                    <p>T3 Code keeps no time limit for a call, so each agent's own applies. For long builds and test runs,
                        set Passenger up in each agent instead, as above: T3 Code's sessions load each agent's own setup as
                        it is.</p>
                </details>
            </div>
        </section>

        <section>
            <h2>What it can do</h2>
            <Shot name="agent" alt="A coding agent in Passenger's terminal driving the Avalonia app it builds over MCP: it starts the app under the debugger, finds its Water button, clicks it and reads the plants' moisture back, while the Live Visual Tree shows the button it clicked and the Properties window its details" />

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
                    <p>The agent works in the Passenger window you have open over its folder, or on a folder inside it,
                        rather than opening another. Its breakpoints and stops show in your editor, its runs in your Run
                        window, and the status bar names what it is doing. It never brings a window forward or takes your
                        keys, and the files it opens come in tabs behind yours.</p>
                    <p>Set it up before Passenger is even running: the agent has its tools from the start, and its first
                        call opens the folder in Passenger, starting it if need be. It never joins a window on an unrelated
                        folder, and its tools reach only the folder you have open and, once you trust it, the projects its
                        solution names beside it.</p>
                    <h3>An agent for each worktree</h3>
                    <p>Several agents can work at once, each in a Git worktree of its own. Passenger answers each about the
                        code in its own worktree, even helpers that share one agent's connection, and opens no window for
                        it. Beside you, a helper there only reads until you open that worktree in a window.</p>
                </div>
                <div>
                    <h3><code>--mcp FOLDER</code>: one of its own</h3>
                    <p>The agent starts a Passenger of its own with no window, over a folder or solution, for work it does
                        alone. It asks nothing, so it suits an agent you leave to work while you're away.</p>
                    <h3>It knows which tool to use</h3>
                    <p>As it connects, Passenger tells the agent which tool does what: finding code, changing it across the
                        solution, testing, debugging and trying your app, and what your window will ask you. It's short
                        enough for Claude Code to read whole, so you have nothing to explain.</p>
                    <h3>Long calls</h3>
                    <p>A call that takes a while (a build, a test run, a debug session waiting for a stop) tells the agent what
                        it is doing every 10 seconds when the agent asks for progress, so an agent that gives up on a silent
                        call waits on.</p>
                    <h3>For the whole team</h3>
                    <p>A <code>.mcp.json</code> committed to your repository gives everyone who works there with Claude
                        Code or GitHub Copilot Passenger's tools.</p>
                </div>
            </div>
        </section>

        <section id="asks">
            <h2>You decide what it may do</h2>
            <p class="intro">Your window asks before it lets an agent in: Allow, Don't allow, or Always for this folder
                (Settings | Agents | Enable MCP Server lets agents in unasked). Then it asks before each call of a tool
                that changes anything, runs code in a paused program or opens another folder there, saying in your
                language what the agent wants to do and what it gave the tool.</p>
            <dl class="facts">
                <div>
                    <dt>Allow Once</dt>
                    <dd>That call goes on, and the next one asks again.</dd>
                </div>
                <div>
                    <dt>Allow until Close</dt>
                    <dd>Any agent may use that tool in this window until you close it or open another folder in it.</dd>
                </div>
                <div>
                    <dt>Allow Always</dt>
                    <dd>Any agent may use that tool in this folder from now on. Settings | Agents lists the tools you
                        allowed so, each to take back.</dd>
                </div>
                <div>
                    <dt>Every tool at once</dt>
                    <dd>An agent about to make several changes can ask once for all of them. Allow Once then lasts until it
                        disconnects, and Deny keeps each tool asking.</dd>
                </div>
                <div>
                    <dt>If nobody answers</dt>
                    <dd>The question closes after two minutes, and the agent is told so.</dd>
                </div>
                <div>
                    <dt>Only you answer</dt>
                    <dd>An agent can't answer for you or trust a folder, whatever it clicks or types. Until you trust the
                        folder, none of its code runs.</dd>
                </div>
            </dl>
        </section>
    </div>
</main>
