<script module>
    export const title = "Passenger: debug .NET in Docker Compose and Aspire, free";
    export const description = "Debug, Hot Reload and profile every .NET service of a Docker Compose file, a Dockerfile or an Aspire AppHost, in a free and open-source IDE.";
    export const modified = "2026-12-20";
    export const nav = {
        label: "Pages",
        links: [
            ["/", "Home"],
            ["#compose", "Compose"],
            ["#aspire", "Aspire"],
        ],
    };
    export const footer = "Passenger is free and open source under the MIT license. Docker is a trademark of Docker, Inc.";
</script>

<script>
    import Card from "../components/Card.svelte";
    import Shot from "../components/Shot.svelte";
    import Version from "../components/Version.svelte";
</script>

<main id="main">
    <div class="hero page-hero">
        <div class="wrap">
            <p class="kicker">Containers and Aspire</p>
            <h1>Debug and profile .NET services in Docker Compose and Aspire</h1>
            <p class="lede">A container is one more place a .NET service runs. Passenger runs a compose file's services, a
                Dockerfile's or an Aspire app's as one, every .NET service under its debugger, Hot Reload and profiler,
                with nothing to set up beyond the files you have, and New Solution writes those for a new service. Free and
                open source, on Windows, macOS and Linux.</p>
            <div class="actions">
                <a class="button primary" href="/#download">Download Passenger</a>
                <a class="button" href="https://github.com/Zaneris/passenger/releases/tag/v0.5.4">What's new in 0.5.4</a>
            </div>
        </div>
    </div>

    <div class="wrap page-body">
        <Shot name="aspire" first alt="An Aspire AppHost debugged in Passenger: the API service stopped at a breakpoint with its values after the lines, a Debug tab for each service, and the Aspire window listing both services running with the API's details" />

        <section id="compose">
            <h2>Docker Compose and Dockerfiles</h2>
            <p class="intro">Passenger works through your own <code>docker</code> command and whatever its context reaches:
                Docker Desktop, Colima, OrbStack, Rancher Desktop, Podman or a remote engine.</p>
            <div class="grid two">
                <Card title="Containers are run configurations">
                    <p>Each compose file with its override, each project with a Dockerfile, each project that asks the .NET
                        SDK for its image, and each Docker Compose project (<code>.dcproj</code>) is found as the solution
                        opens. <code>Docker</code>, <code>DockerCompose</code> and <code>SdkContainer</code> launch profiles
                        run. Edit Configurations chooses Run, Debug or Don't start for each .NET service.</p>
                </Card>
                <Card title="Fast, or as deployed">
                    <p>By default Passenger builds the .NET services itself and runs each from its build, mounted into its
                        image's runtime stage: a code change needs no image rebuild, and Rerun restarts only the services whose
                        build changed, on the same ports. Or run the images as Compose builds them.</p>
                </Card>
                <Card title="Every service debugged at once">
                    <p>Debug holds each .NET service at its start, attaches Passenger's debugger inside its container and lets
                        it go, so a breakpoint in <code>Main</code> stops. Each gets a Debug tab with its container's log as
                        its console. Run with Hot Reload applies your edits to every service as it runs, and an edit it can't
                        apply rebuilds and restarts only the service that holds it.</p>
                </Card>
                <Card title="One service at a time">
                    <p>From a service's row in the Containers window, or the run icon beside it in the compose file: debug it,
                        attach to it, run it without the debugger, restart or profile it while the others run on. A service
                        marked Don't start can be started later in the same run.</p>
                </Card>
                <Card title="Attach to Process, inside containers">
                    <p>Attach to Process lists the .NET programs in every running container, those Passenger didn't start
                        too, narrowed to this machine, all containers or one, and debugs the one you choose there.</p>
                </Card>
                <Card title="Profiled where it runs">
                    <p>CPU traces and memory snapshots are taken in the container and shown as any others: hot spots at their
                        lines, snapshots compared. Profile records a service from its first instruction, Attach Profiler one
                        already running.</p>
                </Card>
                <Card title="The Containers window">
                    <p>Compose projects with their services, then every other container, images, volumes and networks, each
                        with its state, health and ports as links: start, stop, restart, pull, scale, prune and inspect, a
                        container's log with Find, its stats, files and details, and a shell in a Terminal tab.</p>
                </Card>
                <Card title="Logs and traces from a compose app">
                    <p>Turn on Collect logs and traces and Aspire's dashboard runs beside your services: their structured logs
                        and traces show in the Containers window's Telemetry tab, a request's spans put together across
                        services. A plain project's run takes the same choice, its records beside its console.</p>
                </Card>
                <Card title="Code help in Dockerfiles and compose files">
                    <p>Language servers for both, BuildKit's own checks, and Compose's own reading as you type: errors on their
                        lines, each <code>{"${VAR}"}</code> followed by what it comes to (a secret as dots), Go to Declaration,
                        Rename and completion of services, volumes and networks, and fixes for a name nothing declares. A
                        connection string a service reads but never gets is warned of, with its fix.</p>
                </Card>
                <Card title="Add Docker Support and Compose">
                    <p>A Dockerfile and <code>.dockerignore</code> for a project, or the SDK's container properties, and a
                        <code>compose.yaml</code> with the backing services your packages call for (Postgres, SQL Server,
                        MongoDB, Redis, RabbitMQ), each with a healthcheck and its connection string. Undo takes either back.</p>
                </Card>
            </div>
        </section>

        <section id="aspire">
            <h2>The IDE of your Aspire AppHost</h2>
            <p class="intro">An AppHost, a project or a single-file <code>apphost.cs</code>, is a run configuration, and
                Aspire's orchestrator asks Passenger to start each project resource, so every .NET service runs under
                Passenger.</p>
            <div class="feature">
                <div class="text">
                    <h3>Each resource's metrics, charted</h3>
                    <p>The Aspire window charts the metrics each resource sends, read only while you look, shows what it
                        references and waits for, both ways, and draws the AppHost as a graph.</p>
                </div>
                <Shot name="aspire-metrics" alt="The Aspire window's Stats tab in Passenger charting a running resource's metrics" />
            </div>

            <div class="grid two">
                <Card title="Run, debug, reload and profile the whole app">
                    <p>Debug debugs every service at once, a Debug tab each, or those you mark. Hot Reload reaches each;
                        Profile records the service you choose from its first instruction. Rerun builds and restarts only what
                        changed, the AppHost too when its own code did. The Azure Functions apps an AppHost adds are
                        debugged with it.</p>
                </Card>
                <Card title="The Aspire window">
                    <p>The AppHost's resources with their state, health and addresses, their details with secrets masked, their
                        consoles merged into one log with Find, the structured logs and traces they send, and the AppHost's
                        own log. A resource's commands run from its row, and the AppHost's prompts come up as dialogs.</p>
                </Card>
                <Card title="Code help across the AppHost">
                    <p>Resource names complete, <code>AddDotnetProject</code> and <code>AddProject</code> go to their
                        project, and a connection string's name in a service goes to the AppHost line that declares it. A service that reads a connection string its
                        AppHost never gives it is marked with a fix that adds the <code>WithReference</code>, and Rename
                        renames a resource everywhere it is read.</p>
                </Card>
                <Card title="Aspire 17">
                    <p>Attach to a resource already running without restarting it, secrets for each environment and
                        parameters left unset, the AppHost's graph as Mermaid, and AppHosts written in Go, TypeScript or
                        Python run through <code>aspire run</code>, their .NET services debugged and Hot Reloaded as a C#
                        AppHost's are.</p>
                </Card>
                <Card title="Its containers go with it">
                    <p>The containers an AppHost makes are listed under it in the Containers window and removed with the run,
                        however it ends. A container you made Persistent stays yours. Add | Aspire Orchestration adds
                        an AppHost to a solution that has none.</p>
                </Card>
            </div>
        </section>

        <section id="publish">
            <h2>Ship it, and know what it carries</h2>
            <p class="intro">Publish takes a service, or a whole AppHost, to where it runs, and the Containers window says
                what an image carries.</p>
            <div class="grid">
                <Card title="Container images">
                    <p>Publish builds the SDK's container image with several tags and platforms, into your engine or
                        pushed to a registry your <code>docker</code> is logged in to.</p>
                </Card>
                <Card title="An AppHost's deploy">
                    <p>Publish takes an Aspire AppHost through its own publishers into a folder, or its deploy steps as
                        the AppHost declares them, each saying where its cloud login is missing.</p>
                </Card>
                <Card title="Known vulnerabilities">
                    <p>An image's known vulnerabilities in the Containers window and at a Dockerfile's <code>FROM</code>,
                        through your own Docker Scout, only when you ask.</p>
                </Card>
            </div>
        </section>

        <section id="data">
            <h2>What your services ask of the database</h2>
            <div class="feature flip">
                <div class="text">
                    <p>The Requests window follows the services of a compose run or an AppHost, as it follows a program you
                        run: each request they serve, the SQL each ran, N+1s and slow commands marked. The Migrations window
                        works on the database the run uses, at the port the engine published it on, and
                        <a href="/databases">DB Deck</a> lists every database the run starts while it runs, to browse and
                        query.</p>
                    <a class="more" href="/#web">Requests, SQL and migrations</a>
                </div>
                <Shot name="requests" alt="Passenger's Requests window following an Aspire app's ASP.NET Core API as it runs, under the minimal API handler that loops over the plants: each GET /plants/thirsty request marked N+1, its repeated SQL query marked ×6 with its reads and times" />
            </div>
        </section>

        <section id="limits">
            <h2>Good to know</h2>
            <ul class="limits">
                <li><strong>Linux containers.</strong> Windows containers aren't supported; while Docker Desktop runs them,
                    the status bar says so.</li>
                <li><strong>Podman</strong> works with Docker's command and Compose v2 on its socket, or alone with
                    <code>podman compose</code> running Docker's Compose v2.</li>
                <li><strong>The container tools</strong> Passenger debugs and profiles with are downloaded for the container's
                    system (Linux x64 or Arm64, glibc or musl) from the release the first time, checked against its
                    checksums.</li>
                <li><strong>Aspire</strong> <Version of="aspire.least.0" /> or later, Aspire <Version of="aspire.least.1" /> included.</li>
                <li><strong>WSL Containers</strong> on Windows is an engine Passenger works with, as it works with Docker and
                    Podman. It has been checked against a stand-in, but not yet on a real WSL 2 machine: if you use it,
                    please <a href="https://github.com/Zaneris/passenger/issues">tell us how it works</a>.</li>
            </ul>
        </section>
    </div>
</main>
