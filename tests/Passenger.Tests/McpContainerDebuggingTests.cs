using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using ModelContextProtocol.Client;
using Passenger.App.Mcp;

namespace Passenger.Tests;

/// <summary>An agent debugging in containers on a real engine: debug_start on a compose configuration debugs each .NET
/// service in a session of its own, answering with each one's state, and its container_act on a debugged service goes
/// through the run; debug_state of processes lists a program in a container Passenger did not start, and debug_start with attach attaches to
/// it there. Skipped, saying why, where no Linux engine runs; the tools are the run's one publish, made before the class's
/// first test (<see cref="ContainerRunDebuggingTests.Tools"/>).</summary>
[Collection(ProcessAlone.Name)]
public sealed class McpContainerDebuggingTests(ContainerRunDebuggingTests.Tools tools) : McpRig, IClassFixture<ContainerRunDebuggingTests.Tools>
{
    /// <summary>An agent debugging containers as one flow, every step needing a Linux container engine and the
    /// container tools, each in an instance of its own in parallel: each service of a compose configuration debugged
    /// with its container action going through the run, a container configuration's published address answered and its
    /// input refused, a service marked Don't start started later, and a start given up on or stopped coming down.</summary>
    [Fact]
    public async Task An_agents_debug_start_of_a_compose_or_container_configuration_debugs_its_services_and_comes_down_with_it()
    {
        Assert.SkipWhen(tools.WhyNot is not null, tools.WhyNot ?? string.Empty);
        await Flow.ApartAllAsync(4, () => new McpContainerDebuggingTests(tools),
            ("an agents debug start debugs each service of a compose configuration its container action goes through the run and debug attach reaches a program in a container", t => t.An_agents_debug_start_debugs_each_service_of_a_compose_configuration_its_container_action_goes_through_the_run_and_debug_attach_reaches_a_program_in_a_container()),
            ("an agents debug start of a container configuration answers the address published here and refuses its input", t => t.An_agents_debug_start_of_a_container_configuration_answers_the_address_published_here_and_refuses_its_input()),
            ("an agents debug start of a service marked Dont start starts it later in the run and stop takes it down", t => t.An_agents_debug_start_of_a_service_marked_Dont_start_starts_it_later_in_the_run_and_stop_takes_it_down()),
            ("a compose start an agent gives up on or stops comes down and a run up goes with the ides end", t => t.A_compose_start_an_agent_gives_up_on_or_stops_comes_down_and_a_run_up_goes_with_the_ides_end()));
    }

    /// <summary>debug_start of a compose configuration debugs each service; container_act's restart of a debugged one
    /// ends its session, restarts it held and attaches again, so it stops in Main again, and its stop ends the session
    /// before the container goes; then a program in a container Passenger did not start is listed and attached to.</summary>
    private async Task An_agents_debug_start_debugs_each_service_of_a_compose_configuration_its_container_action_goes_through_the_run_and_debug_attach_reaches_a_program_in_a_container()
    {
        Assert.SkipWhen(tools.WhyNot is not null, tools.WhyNot ?? string.Empty);
        CancellationToken test = TestContext.Current.CancellationToken;
        (string shop, string project) = ContainerRunsTests.Shop("agentdebug");
        DeleteAtEnd(shop);
        await Restore.RunAsync(Path.Combine(shop, "Shop.slnx"));
        // A second Compose configuration whose files run web too, so a resource no run has names two.
        File.WriteAllText(Path.Combine(shop, "Web", "compose.yaml"),
            $"name: {project}web\nservices:\n  web:\n    build: {{ context: .., dockerfile: Web/Dockerfile }}\n    ports: [\"8080\"]\n");
        await using McpClient client = await Start(["--mcp", shop], languageServer: false);
        foreach (string app in (string[])["Web", "Api"])
        {
            await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = $"{app}/Program.cs", ["line"] = 1 });
        }
        string? attached = null;
        try
        {
            // No run has web and the chosen configuration is a project's, so both Compose configurations with it are named.
            JsonElement opened = await Call(client, McpTools.IdeWorkspace);
            Assert.False(opened.GetProperty("chosenConfiguration").GetString()!.StartsWith("Compose:", StringComparison.Ordinal), $"The chosen configuration: {opened}");
            Assert.False(opened.TryGetProperty("containerRun", out _), $"workspace listed a container run before any: {opened}");
            ModelContextProtocol.Protocol.CallToolResult which = await Result(client, McpTools.RunStart, new() { ["resource"] = "web" });
            Assert.True(which.IsError == true && Text(which).Contains("web is a service of 2 configurations", StringComparison.Ordinal)
                && Text(which).Contains("Compose: compose.yaml", StringComparison.Ordinal) && Text(which).Contains("Compose: Web/compose.yaml", StringComparison.Ordinal),
                $"run of a service two configurations have answered: {Text(which)}");
            Assert.True(await Docker.NoneLeftAsync(project), "A refused run started containers");

            JsonElement stop = await Call(client, McpTools.DebugStart, new() { ["configuration"] = "Compose: compose.yaml", ["waitSeconds"] = 120 });
            Assert.True(stop.TryGetProperty("sessions", out JsonElement sessions), $"debug_start of two services answered no sessions: {stop}");
            string[] each = [.. sessions.EnumerateArray().Select(s => s.GetString()!)];
            Assert.True(each.Any(s => s.StartsWith("web:", StringComparison.Ordinal)) && each.Any(s => s.StartsWith("api:", StringComparison.Ordinal)),
                $"debug_start answered: {stop}");
            Assert.Equal("paused", stop.GetProperty("state").GetString());
            Assert.Contains("Program.cs:1:", stop.GetProperty("location").GetString(), StringComparison.Ordinal);

            JsonElement run = (await Call(client, McpTools.IdeWorkspace)).GetProperty("containerRun");
            Assert.Equal(("Compose: compose.yaml", project, "debug"),
                (run.GetProperty("configuration").GetString(), run.GetProperty("project").GetString(), run.GetProperty("how").GetString()));
            Dictionary<string, JsonElement> services = run.GetProperty("resources").EnumerateArray().ToDictionary(r => r.GetProperty("name").GetString()!);
            foreach (string service in (string[])["web", "api"])
            {
                JsonElement it = services[service];
                Assert.True((it.GetProperty("type").GetString(), it.GetProperty("state").GetString(), it.GetProperty("held").GetString(), it.GetProperty("session").GetString(),
                    it.GetProperty("target").GetString()) == ("Project", "Running", "debug", service, service)
                    && it.GetProperty("debugger").GetString() is "paused" or "running", $"workspace listed {service} as {it}");
            }
            Assert.True((services["cache"].GetProperty("type").GetString(), services["cache"].GetProperty("state").GetString(), services["cache"].TryGetProperty("held", out _))
                == ("Container", "Running", false), $"workspace listed the cache as {services["cache"]}");

            foreach (string service in (string[])["web", "api"])
            {
                JsonElement paused = default;
                Assert.True(await Waiting.UntilAsync(async () => (paused = await Call(client, McpTools.DebugState, new() { ["session"] = service })).GetProperty("state").GetString() == "paused",
                    TimeSpan.FromMinutes(1), test), $"{service} did not stop in Main: {paused}");
                await Call(client, McpTools.DebugStep, new() { ["kind"] = "continue", ["session"] = service, ["waitSeconds"] = 2 });
            }
            string before = await ContainerRunsTests.StartedAsync(project, "web");

            Assert.Equal($"{project}/web: restart done", Text(await Call(client, McpTools.ContainerAct, new() { ["container"] = $"{project}/web", ["action"] = "restart" })));
            Assert.NotEqual(before, await ContainerRunsTests.StartedAsync(project, "web"));
            JsonElement again = default;
            Assert.True(await Waiting.UntilAsync(async () => (again = await Call(client, McpTools.DebugState, new() { ["session"] = "web" })).GetProperty("state").GetString() == "paused",
                TimeSpan.FromMinutes(1), test), $"web, restarted through the run, did not stop in Main again: {again}");
            Assert.Contains("Program.cs:1:", again.GetProperty("location").GetString(), StringComparison.Ordinal);

            // run of a debugged service lets its session go, the program running on, and debug_start with attach attaches again.
            JsonElement unheld = await Call(client, McpTools.RunStart, new() { ["resource"] = "web" });
            string said = unheld.GetProperty("status").GetString()!;
            Assert.True(unheld.GetProperty("stillRunning").GetBoolean() && said.StartsWith("web of Compose: compose.yaml is up\nServices of Compose: compose.yaml:\n", StringComparison.Ordinal)
                && said.Contains("\n  cache: Running (Healthy)", StringComparison.Ordinal) && said.Contains("\n  api: Running", StringComparison.Ordinal), $"run of web answered: {unheld}");
            JsonElement letGo = (await Call(client, McpTools.IdeWorkspace)).GetProperty("containerRun").GetProperty("resources").EnumerateArray().Single(r => r.GetProperty("name").GetString() == "web");
            Assert.False(letGo.TryGetProperty("held", out _) || letGo.TryGetProperty("session", out _), $"web, run without the debugger, is listed as {letGo}");
            JsonElement reattached = await Call(client, McpTools.DebugStart, new() { ["attach"] = true, ["resource"] = "web", ["waitSeconds"] = 2 });
            Assert.True(reattached.GetProperty("state").GetString() is "running" or "paused", $"debug_start of the compose service web answered: {reattached}");

            string log = string.Empty;
            Assert.True(await Waiting.UntilAsync(async () => (log = Text(await Call(client, McpTools.RunOutput, new() { ["resource"] = "web" })))
                .Contains("Application started", StringComparison.Ordinal), TimeSpan.FromMinutes(1), test), $"output of web never had its log: {log}");
            ModelContextProtocol.Protocol.CallToolResult uncollected = await Result(client, McpTools.RunTelemetry);
            Assert.True(uncollected.IsError == true && Text(uncollected).Contains("Collect logs and traces with Aspire's dashboard", StringComparison.Ordinal),
                $"telemetry of a run that collects none answered: {Text(uncollected)}");

            Assert.Equal($"{project}/api: stop done", Text(await Call(client, McpTools.ContainerAct, new() { ["container"] = $"{project}/api", ["action"] = "stop" })));
            Assert.Equal("exited", (await ContainerRunsTests.StatesAsync(project))["api"]);
            JsonElement state = await Call(client, McpTools.DebugState);
            Assert.True(!state.TryGetProperty("sessions", out JsonElement live) || !live.EnumerateArray().Any(s => s.GetString()!.StartsWith("api:", StringComparison.Ordinal)
                && !s.GetString()!.Contains("ended", StringComparison.Ordinal)), $"api is still debugged after its container stopped: {state}");
            Assert.Equal("Stopped web", Text(await Call(client, McpTools.RunStop, new() { ["resource"] = "web" })));
            Assert.Equal("exited", (await ContainerRunsTests.StatesAsync(project))["web"]);

            Assert.Equal("Stopped", Text(await Call(client, McpTools.RunStop)));
            Assert.True(await Waiting.UntilAsync(() => Docker.NoneLeftAsync(project), TimeSpan.FromMinutes(2),
                TestContext.Current.CancellationToken), "stop left the configuration's containers behind");

            // With no run, a resource starts the configuration that has it; debug_start of api, which it lacks, starts api's own.
            JsonElement started = await Call(client, McpTools.RunStart, new() { ["resource"] = "web", ["waitSeconds"] = 60 });
            string up = started.GetProperty("status").GetString()!;
            Assert.True(started.GetProperty("stillRunning").GetBoolean() && up.StartsWith("web of Compose: compose.yaml: web is up\n", StringComparison.Ordinal)
                && up.Contains("\n  cache: Running (Healthy)", StringComparison.Ordinal) && up.Contains("\n  api: Not started", StringComparison.Ordinal),
                $"run of web with no run under way answered: {started}");
            Assert.False((await ContainerRunsTests.StatesAsync(project)).ContainsKey("api"), "run of web started api too");
            JsonElement apiStop = await Call(client, McpTools.DebugStart, new() { ["resource"] = "api", ["waitSeconds"] = 120 });
            Assert.True(apiStop.GetProperty("state").GetString() == "paused" && apiStop.GetProperty("location").GetString()!.Contains("Program.cs:1:", StringComparison.Ordinal),
                $"debug_start of api with no run under way that starts it answered: {apiStop}");
            Dictionary<string, string> states = await ContainerRunsTests.StatesAsync(project);
            Assert.True(states.GetValueOrDefault("api") == "running" && !states.ContainsKey("web"), $"debug_start of api left these: {string.Join(", ", states)}");
            Assert.Equal("Stopped", Text(await Call(client, McpTools.RunStop)));
            Assert.True(await Waiting.UntilAsync(() => Docker.NoneLeftAsync(project), TimeSpan.FromMinutes(2),
                TestContext.Current.CancellationToken), "stop left the service's run's containers behind");

            string output = Path.Combine(shop, "Web", "bin", "Debug", TestProjects.Framework);
            attached = $"ptest{Environment.ProcessId.ToString(CultureInfo.InvariantCulture)}agentattach";
            await Docker.RunAsync(["run", "-d", .. Docker.AnyPids, "--name", attached, "--label", Docker.RunLabel, "-v", $"{output}:/app:ro", SupportedVersions.Images.Containers.DotnetAspnet,
                "dotnet", "/app/Web.dll"]);
            JsonElement listed = default;
            Assert.True(await Waiting.UntilAsync(async () => (listed = await Call(client, McpTools.DebugState, new() { ["of"] = "processes" })).EnumerateArray()
                .Any(p => p.TryGetProperty("container", out JsonElement c) && c.GetString() == attached), TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken),
                $"debug_state of processes never listed the program in {attached}: {listed}");
            JsonElement at = await Call(client, McpTools.DebugStart, new() { ["attach"] = true, ["program"] = "Web", ["container"] = attached, ["waitSeconds"] = 2 });
            Assert.True(at.GetProperty("state").GetString() is "running" or "paused", $"debug_start in the container answered: {at}");
            await Call(client, McpTools.RunStop, new() { ["detach"] = true });
            Assert.Equal("running", await Docker.StateAsync(attached));
        }
        finally
        {
            if (attached is not null)
            {
                await Docker.RemoveAsync(attached);
            }
            await Call(client, McpTools.RunStop);
            // The headless IDE's state is not the run's, whose end removes only its own images: these go here.
            foreach (string image in (await Docker.RunAsync("images", "-q", "--filter", $"label=com.docker.compose.project={project}")).Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                await Docker.RunAsync("rmi", "-f", image);
            }
        }
    }

    /// <summary>debug_start of a Dockerfile configuration's web app answers once it serves, at the address its container's
    /// 8080 is published on here, as workspace lists its port, never the one the app says it listens at inside its container,
    /// and the app answers there; run_input to it, which reads its input in its container, is refused, saying so.</summary>
    private async Task An_agents_debug_start_of_a_container_configuration_answers_the_address_published_here_and_refuses_its_input()
    {
        Assert.SkipWhen(tools.WhyNot is not null, tools.WhyNot ?? string.Empty);
        (string shop, _) = ContainerRunsTests.Shop("agentserves");
        DeleteAtEnd(shop);
        await Restore.RunAsync(Path.Combine(shop, "Shop.slnx"));
        await using McpClient client = await Start(["--mcp", shop], languageServer: false);
        string? project = null;
        try
        {
            JsonElement started = await Call(client, McpTools.DebugStart, new() { ["configuration"] = "Web: Dockerfile", ["waitSeconds"] = 180 });
            JsonElement run = (await Call(client, McpTools.IdeWorkspace)).GetProperty("containerRun");
            project = run.GetProperty("project").GetString();
            JsonElement web = run.GetProperty("resources").EnumerateArray().Single(r => r.GetProperty("type").GetString() == "Project");
            Match published = Regex.Match(web.TryGetProperty("ports", out JsonElement ports) ? ports.GetString() ?? string.Empty : string.Empty, @"(\d+)->8080/tcp");
            Assert.True(published.Success, $"workspace listed the debugged service with no port published for its 8080: {web}");
            string address = $"http://localhost:{published.Groups[1].Value}";
            string status = started.GetProperty("status").GetString() ?? string.Empty;
            Assert.True(started.GetProperty("state").GetString() == "running" && status.EndsWith($", listening at {address}", StringComparison.Ordinal),
                $"debug_start of a container configuration did not answer the address its 8080 is published on here ({address}): {started.GetRawText()}");
            using (HttpClient http = new())
            {
                Assert.Equal("web 1", await http.GetStringAsync(new Uri(address), TestContext.Current.CancellationToken));
            }

            string session = web.GetProperty("session").GetString()!;
            ModelContextProtocol.Protocol.CallToolResult typed = await Result(client, McpTools.RunInput, new() { ["text"] = "hello" });
            Assert.True(typed.IsError == true && Text(typed).Contains($"{session}'s Debug console takes no input: the debugger attached to it, so it reads its standard input in its container, ",
                StringComparison.Ordinal), $"run_input to a service the debugger attached to in its container did not refuse, saying where it reads its input: {Text(typed)}");

            Assert.Equal("Stopped", Text(await Call(client, McpTools.RunStop)));
            Assert.True(await Waiting.UntilAsync(() => Docker.NoneLeftAsync(project!), TimeSpan.FromMinutes(2), TestContext.Current.CancellationToken),
                "stop left the configuration's container behind");
        }
        finally
        {
            await Call(client, McpTools.RunStop);
            if (project is not null)
            {
                // The headless IDE's state is not the run's, whose end removes only its own images: these go here.
                foreach (string image in (await Docker.RunAsync("images", "-q", "--filter", $"label=com.docker.compose.project={project}")).Split('\n', StringSplitOptions.RemoveEmptyEntries))
                {
                    await Docker.RunAsync("rmi", "-f", image);
                }
            }
        }
    }

    /// <summary>A run whose configuration (a Docker Compose project's launch profile) says Don't start web lists it not started;
    /// an agent's debug_start naming it as its resource starts it later in that run, built and held, stopped in its Main,
    /// api left as it runs; and stop takes every container of the project down, web's with the rest.</summary>
    private async Task An_agents_debug_start_of_a_service_marked_Dont_start_starts_it_later_in_the_run_and_stop_takes_it_down()
    {
        Assert.SkipWhen(tools.WhyNot is not null, tools.WhyNot ?? string.Empty);
        CancellationToken test = TestContext.Current.CancellationToken;
        (string shop, string project) = ContainerRunsTests.Shop("agentlater");
        DeleteAtEnd(shop);
        await Restore.RunAsync(Path.Combine(shop, "Shop.slnx"));
        File.Move(Path.Combine(shop, "compose.yaml"), Path.Combine(shop, "docker-compose.yml"));
        File.WriteAllText(Path.Combine(shop, "docker-compose.dcproj"), """
            <?xml version="1.0" encoding="utf-8"?>
            <Project ToolsVersion="15.0" Sdk="Microsoft.Docker.Sdk">
              <PropertyGroup Label="Globals">
                <ProjectVersion>2.1</ProjectVersion>
                <DockerTargetOS>Linux</DockerTargetOS>
              </PropertyGroup>
            </Project>
            """);
        Directory.CreateDirectory(Path.Combine(shop, "Properties"));
        File.WriteAllText(Path.Combine(shop, "Properties", "launchSettings.json"), """
            {
              "profiles": {
                "Web later": {
                  "commandName": "DockerCompose",
                  "serviceActions": { "web": "DoNotStart", "api": "StartWithoutDebugging", "cache": "StartWithoutDebugging" }
                }
              }
            }
            """);
        File.WriteAllText(Path.Combine(shop, "Shop.slnx"),
            "<Solution>\n  <Project Path=\"Web/Web.csproj\" />\n  <Project Path=\"Api/Api.csproj\" />\n  <Project Path=\"docker-compose.dcproj\" />\n</Solution>\n");
        await using McpClient client = await Start(["--mcp", shop], languageServer: false);
        await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "Web/Program.cs", ["line"] = 1 });
        try
        {
            JsonElement ran = await Call(client, McpTools.RunStart, new() { ["configuration"] = "docker-compose: Web later" });
            Dictionary<string, string> states = await ContainerRunsTests.StatesAsync(project);
            Assert.True(states.GetValueOrDefault("api") == "running" && !states.ContainsKey("web"), $"The run left these: {string.Join(", ", states)}; it answered {ran}");
            JsonElement unstarted = (await Call(client, McpTools.IdeWorkspace)).GetProperty("containerRun").GetProperty("resources").EnumerateArray()
                .Single(r => r.GetProperty("name").GetString() == "web");
            Assert.True(unstarted.GetProperty("state").GetString() == "Not started", $"workspace listed web, marked Don't start, as {unstarted}");
            string apiStarted = await ContainerRunsTests.StartedAsync(project, "api");

            JsonElement stop = await Call(client, McpTools.DebugStart, new() { ["resource"] = "web", ["waitSeconds"] = 120 });
            Assert.True(stop.GetProperty("state").GetString() == "paused" && stop.GetProperty("location").GetString()!.Contains($"{Path.Combine("Web", "Program.cs")}:1:", StringComparison.Ordinal),
                $"debug_start of web, marked Don't start, answered: {stop}");
            states = await ContainerRunsTests.StatesAsync(project);
            Assert.True(states.GetValueOrDefault("web") == "running" && states.GetValueOrDefault("api") == "running", $"debug_start of web left these: {string.Join(", ", states)}");
            Assert.Equal(apiStarted, await ContainerRunsTests.StartedAsync(project, "api"));

            Assert.Equal("Stopped", Text(await Call(client, McpTools.RunStop)));
            Assert.True(await Waiting.UntilAsync(() => Docker.NoneLeftAsync(project), TimeSpan.FromMinutes(2), test),
                $"stop left the project's containers behind: {await Docker.RunAsync("ps", "-a", "--filter", $"label=com.docker.compose.project={project}", "--format", "{{.Names}} {{.Status}}")}");
        }
        finally
        {
            await Call(client, McpTools.RunStop);
            // The headless IDE's state is not the run's, whose end removes only its own images: these go here.
            foreach (string image in (await Docker.RunAsync("images", "-q", "--filter", $"label=com.docker.compose.project={project}")).Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                await Docker.RunAsync("rmi", "-f", image);
            }
        }
    }

    /// <summary>An agent's run never replaces the person's own containers of the project, refusing with why; a compose
    /// configuration's debug_start an agent gives up on as its held services come up, and a run it stops as it comes up,
    /// take the run down rather than leaving it up for no one; and a run up as a --mcp IDE's input ends goes with the IDE.</summary>
    private async Task A_compose_start_an_agent_gives_up_on_or_stops_comes_down_and_a_run_up_goes_with_the_ides_end()
    {
        Assert.SkipWhen(tools.WhyNot is not null, tools.WhyNot ?? string.Empty);
        CancellationToken test = TestContext.Current.CancellationToken;
        (string shop, string project) = ContainerRunsTests.Shop("agentgone");
        DeleteAtEnd(shop);
        await Restore.RunAsync(Path.Combine(shop, "Shop.slnx"));
        async Task<bool> Up() => await Docker.SaidAsync("ps", "-aq", "--filter", $"label=com.docker.compose.project={project}") is { Length: > 0 };
        McpClient client = await Start(["--mcp", shop], languageServer: false);
        try
        {
            // The person's own cache, from their own compose up.
            File.WriteAllText(Path.Combine(shop, "theirs.yaml"), $"services:\n  cache:\n    labels: [\"{Docker.RunLabel}\"]\n");
            await Docker.RunAsync("compose", "-f", Path.Combine(shop, "compose.yaml"), "-f", Path.Combine(shop, "theirs.yaml"), "up", "-d", "cache");
            string theirs = await ContainerRunsTests.ContainerAsync(project, "cache");
            ModelContextProtocol.Protocol.CallToolResult refused = await Result(client, McpTools.RunStart, new() { ["configuration"] = "Compose: compose.yaml" });
            Assert.True(refused.IsError == true && Text(refused).Contains($"would replace {project}-cache-1 of {project}, which Passenger did not make", StringComparison.Ordinal),
                $"run answered: {Text(refused)}");
            Assert.Equal(theirs, await ContainerRunsTests.ContainerAsync(project, "cache"));
            await Docker.RemoveAsync(theirs);

            Task<ModelContextProtocol.Protocol.CallToolResult> running = Result(client, McpTools.RunStart, new() { ["configuration"] = "Compose: compose.yaml" });
            Assert.True(await Waiting.UntilAsync(async () => await Up() || running.IsCompleted, TimeSpan.FromMinutes(5), test), "run never brought a container up");
            Assert.False(running.IsCompleted, $"run answered before it could be stopped: {(running.IsCompleted ? Text(await running) : null)}");
            Assert.Equal("Stopped", Text(await Call(client, McpTools.RunStop)));
            ModelContextProtocol.Protocol.CallToolResult stopped = await running;
            Assert.True(stopped.IsError == true && Text(stopped).Contains("was stopped as it started", StringComparison.Ordinal), $"The run stopped as it came up answered: {Text(stopped)}");
            Assert.True(await Waiting.UntilAsync(async () => !await Up(), TimeSpan.FromMinutes(2), test), $"The run stopped as it came up left its containers up: "
                + $"{await Docker.RunAsync("ps", "-a", "--filter", $"label=com.docker.compose.project={project}", "--format", "{{.Names}} {{.Status}} {{.Labels}}")}\n{LogTail()}");

            using CancellationTokenSource giveUp = new();
            Task<ModelContextProtocol.Protocol.CallToolResult> starting = CallGivingUp(client, McpTools.DebugStart,
                new() { ["configuration"] = "Compose: compose.yaml", ["waitSeconds"] = 120 }, giveUp.Token);
            Assert.True(await Waiting.UntilAsync(async () => await Up() || starting.IsCompleted, TimeSpan.FromMinutes(5), test), "debug_start never brought a container up");
            Assert.False(starting.IsCompleted, "debug_start answered before it could be given up on");
            await giveUp.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => starting);
            Assert.True(await Waiting.UntilAsync(async () => !await Up(), TimeSpan.FromMinutes(2), test), $"The start the agent gave up on left its containers up: "
                + $"{await Docker.RunAsync("ps", "-a", "--filter", $"label=com.docker.compose.project={project}", "--format", "{{.Names}} {{.Status}} {{.Labels}}")}\n{LogTail()}");

            await Call(client, McpTools.RunStart, new() { ["configuration"] = "Compose: compose.yaml" });
            Assert.True(await Up(), "run answered with no container up");
        }
        finally
        {
            await client.DisposeAsync();
        }
        bool gone = await Waiting.UntilAsync(async () => !await Up(), TimeSpan.FromMinutes(2), test);
        foreach (string left in (await Docker.RunAsync("ps", "-aq", "--filter", $"label=com.docker.compose.project={project}")).Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            await Docker.RemoveAsync(left);
        }
        // The headless IDE's state is not the run's, whose end removes only its own images: these go here.
        foreach (string image in (await Docker.RunAsync("images", "-q", "--filter", $"label=com.docker.compose.project={project}")).Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            await Docker.RunAsync("rmi", "-f", image);
        }
        Assert.True(gone, $"The --mcp IDE's end left its run's containers up: {LogTail()}");

        // The headless IDE's log, whose last lines say how its start and end went.
        string LogTail()
        {
            string log = Path.Combine(OwnState, "logs", "passenger.log");
            if (!File.Exists(log))
            {
                return "(no log)";
            }
            using FileStream read = new(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            string text = new StreamReader(read).ReadToEnd();
            return text[Math.Max(0, text.Length - 3000)..];
        }
    }
}
