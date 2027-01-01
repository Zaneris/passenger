using System.Text.Json;
using Avalonia.Headless.XUnit;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Passenger.App;
using Passenger.App.Containers;
using Passenger.App.Mcp;
using Passenger.App.State;

namespace Passenger.Tests;

/// <summary>An agent's container tools on a real engine: the engine's containers listed, a log read, a container stopped
/// and started, a command run in one only once the person allows it, and what a crashed Passenger left removed as the
/// next one starts. Each skips, saying why, where no Linux engine runs.</summary>
public sealed class McpContainersTests : McpRig, IClassFixture<RestoredFolders>
{
    /// <summary>The fixture each step of a flow takes for an instance of its own.</summary>
    private readonly RestoredFolders restored;

    public McpContainersTests(RestoredFolders folders)
        : base(folders) => restored = folders;

    /// <summary>An agent's containers as one flow, every step needing a Linux container engine, each in an instance of
    /// its own: the engine's containers listed with a log read and one stopped and started, a project's image published
    /// through the SDK's container profile, and a compose configuration brought up with its services' state and taken
    /// down by Stop.</summary>
    [Fact]
    public async Task An_agent_lists_runs_and_publishes_containers_through_the_engine_and_its_compose_configurations()
    {
        await Flow.StepApartAsync("an agent lists the engines containers reads a log and stops and starts one", () => new McpContainersTests(restored), t => t.An_agent_lists_the_engines_containers_reads_a_log_and_stops_and_starts_one());
        await Flow.StepApartAsync("an agent publishes a projects container image through build with the sdks container profile", () => new McpContainersTests(restored), t => t.An_agent_publishes_a_projects_container_image_through_build_with_the_sdks_container_profile());
        await Flow.StepApartAsync("an agents run brings a compose configuration up with its services state and stop takes it down", () => new McpContainersTests(restored), t => t.An_agents_run_brings_a_compose_configuration_up_with_its_services_state_and_stop_takes_it_down());
    }

    /// <summary>An attached agent's containers as one flow, every step needing a Linux container engine, each in an
    /// instance of its own: a command in a container waiting for the person to allow it, and containers a gone
    /// Passenger of this machine left removed as the next starts while another machine's stay.</summary>
    [AvaloniaFact]
    public void An_attached_agents_container_command_waits_for_the_person_and_a_gone_Passengers_containers_are_removed_but_another_machines()
    {
        Flow.StepApart("an agents command in a container waits for the person to allow it", () => new McpContainersTests(restored), t => t.An_agents_command_in_a_container_waits_for_the_person_to_allow_it());
        Flow.StepApart("containers a passenger of this machine that is gone left are removed as the next one starts and another machines stay", () => new McpContainersTests(restored), t => t.Containers_a_passenger_of_this_machine_that_is_gone_left_are_removed_as_the_next_one_starts_and_another_machines_stay());
    }

    private async Task An_agent_lists_the_engines_containers_reads_a_log_and_stops_and_starts_one()
    {
        await Docker.SkipWithoutEngineAsync();
        string name = await Docker.ContainerAsync("agent", "seq 10001 20000; echo agent-hello; trap 'exit 0' TERM; while true; do sleep 1; done");
        try
        {
            await TakeFolderAsync();
            await using McpClient client = await Start(["--mcp", Folder], languageServer: false);

            JsonElement listed = await Call(client, McpTools.ContainerList);
            Assert.Equal("Ready", listed.GetProperty("status").GetString());
            JsonElement mine = listed.GetProperty("containers").EnumerateArray().Single(c => c.GetProperty("name").GetString() == name);
            Assert.Equal("Running", mine.GetProperty("state").GetString());
            Assert.Equal(Docker.Image, Docker.Short(mine.GetProperty("image").GetString()!));

            Assert.Contains("agent-hello", Text(await Call(client, McpTools.ContainerList, new() { ["container"] = name })), StringComparison.Ordinal);

            string whole = Text(await Call(client, McpTools.ContainerList, new() { ["container"] = name, ["tail"] = 10_000 }));
            Assert.True(whole.Length <= AgentAnswers.MostCharacters && whole.Contains(AgentAnswers.LogHolds, StringComparison.Ordinal) && whole.TrimEnd().EndsWith("\n20000\nagent-hello", StringComparison.Ordinal),
                $"A log of 10,000 lines was answered in {whole.Length} characters, beginning {whole[..200]} and ending {whole[^60..]}");

            Assert.Equal($"{name}: stop done", Text(await Call(client, McpTools.ContainerAct, new() { ["container"] = name, ["action"] = "stop" })));
            Assert.Equal("exited", await Docker.StateAsync(name));
            Assert.Equal($"{name}: start done", Text(await Call(client, McpTools.ContainerAct, new() { ["container"] = name, ["action"] = "start" })));
            Assert.Equal("running", await Docker.StateAsync(name));

            CallToolResult unknown = await Result(client, McpTools.ContainerAct, new() { ["container"] = $"{name}-not", ["action"] = "stop" });
            Assert.True(unknown.IsError == true && Text(unknown).Contains($"{McpTools.ContainerList} lists them", StringComparison.Ordinal), $"A stop of no such container answered: {Text(unknown)}");
        }
        finally
        {
            await Docker.RemoveAsync(name);
        }
    }

    /// <summary>An agent publishes a project's container image through build's publish with the SDK's own container profile,
    /// no file of its own: the image, on a base a stand-in registry serves and labelled for the run, is in the engine, and the
    /// answer names it.</summary>
    private async Task An_agent_publishes_a_projects_container_image_through_build_with_the_sdks_container_profile()
    {
        await Docker.SkipWithoutEngineAsync();
        await using StandInRegistry registry = new();
        string folder = Plain("mcp-image-");
        // From nuget.org alone: a publish for the container's Linux platform takes .NET's packs for it.
        TestFolders.Write(folder, "nuget.config", TestRun.FromNuGetOrg);
        string image = $"ptest{Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture)}agentimage";
        (string key, string value) = (Docker.RunLabel.Split('=', 2)[0], Docker.RunLabel.Split('=', 2)[1]);
        TestFolders.Write(folder, "Shipped/Shipped.csproj", TestProjects.Console($"<ContainerBaseImage>{registry.BaseImage}</ContainerBaseImage>",
            $"<ContainerRepository>{image}</ContainerRepository>").With($"  <ItemGroup>\n    <ContainerLabel Include=\"{key}\" Value=\"{value}\" />\n  </ItemGroup>\n"));
        TestFolders.Write(folder, "Shipped/Program.cs", "System.Console.WriteLine(\"shipped\");\n");
        try
        {
            await using McpClient client = await Start(["--mcp", folder], languageServer: false);
            JsonElement built = await Call(client, McpTools.ProjectBuild, new() { ["publish"] = "Shipped", ["profile"] = "DefaultContainer" });
            Assert.True(built.GetProperty("succeeded").GetBoolean(), $"The agent's publish of the image did not succeed: {built}");
            Assert.Equal($"{image}:latest", built.GetProperty("image").GetString());
            string? labelled = await Docker.SaidAsync("image", "inspect", "--format", $"{{{{index .Config.Labels \"{key}\"}}}}", $"{image}:latest");
            Assert.True(labelled == value, $"The engine holds no {image}:latest labelled for the run ({labelled}); its images of the run: "
                + await Docker.SaidAsync("images", "--filter", $"label={Docker.RunLabel}", "--format", "{{.Repository}}:{{.Tag}}") + $"; the agent was told {built}");
        }
        finally
        {
            if (await Docker.SaidAsync("images", "-q", "--filter", $"label={Docker.RunLabel}") is { Length: > 0 } ids)
            {
                await Docker.SaidAsync(["rmi", "-f", .. ids.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct()]);
            }
        }
    }

    private async Task An_agents_run_brings_a_compose_configuration_up_with_its_services_state_and_stop_takes_it_down()
    {
        await Docker.SkipWithoutEngineAsync();
        string compose = Plain("mcp-compose-");
        string project = $"ptest{Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture)}agentrun";
        File.WriteAllText(Path.Combine(compose, "compose.yaml"), $"name: {project}\nservices:\n  ticker:\n    image: {Docker.Image}\n"
            + "    command: [\"sh\", \"-c\", \"echo ticker-up; trap 'exit 0' TERM; while true; do sleep 1; done\"]\n");
        await using McpClient client = await Start(["--mcp", compose], languageServer: false);

        JsonElement ran = await Call(client, McpTools.RunStart, new() { ["configuration"] = "Compose: compose.yaml" });
        Assert.True(ran.GetProperty("stillRunning").GetBoolean(), $"The run did not go on: {ran}");
        string status = ran.GetProperty("status").GetString()!;
        Assert.Contains($"Compose project {project}", status, StringComparison.Ordinal);
        Assert.Contains("ticker: Running", status, StringComparison.Ordinal);
        Assert.Equal("running", await Docker.RunAsync("compose", "-p", project, "ps", "--format", "{{.State}}"));
        Assert.True(await Waiting.UntilAsync(async () => Text(await Call(client, McpTools.RunOutput)).Contains("ticker-up", StringComparison.Ordinal), TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken),
            "output never had the service's log");

        Assert.Equal("Stopped", Text(await Call(client, McpTools.RunStop)));
        Assert.Equal(string.Empty, await Docker.RunAsync("ps", "-aq", "--filter", $"label=com.docker.compose.project={project}"));
    }

    private void An_agents_command_in_a_container_waits_for_the_person_to_allow_it()
    {
        Assert.SkipWhen(Docker.WhyNot is not null, Docker.WhyNot ?? string.Empty);
        string name = Docker.Container("exec", "sleep 600");
        string notes = Plain("mcp-ctr-");
        MainWindow window = Ui.OpenFolder(notes);
        McpClient client = Await(Waiting.Apart(() => Start(["--mcp-attach", ProcessId])), "the agent attaching");
        try
        {
            Task<JsonElement> running = Waiting.Apart(() => Call(client, McpTools.ContainerAct, new() { ["action"] = "exec", ["container"] = name, ["command"] = "echo $((6*7)) > /tmp/answer; cat /tmp/answer" }));
            Press(Admission(window, "the window to ask whether the agent may work there"), McpWords.Allow.English);
            Avalonia.Controls.Window asked = Question(window, "the question for the agent's command in the container");
            Assert.Equal(WantsTo(McpTools.ContainerAct, "exec"), asked.Title);
            Assert.False(Docker.Run("exec", name, "sh", "-c", "test -e /tmp/answer && echo there || echo absent") == "there", "The command ran before the person allowed it");
            Press(asked, McpWords.AllowUntilClose.English);
            JsonElement ran = Await(running, "the command in the container");
            Assert.Equal(0, ran.GetProperty("exitCode").GetInt32());
            Assert.Equal("42\n", ran.GetProperty("output").GetString());
            // However much it writes, its answer is one an agent's client takes: the end of it, and its exit code.
            JsonElement counted = Unasked(window, client, McpTools.ContainerAct, new() { ["container"] = name, ["action"] = "exec", ["command"] = "seq 1 20000; seq 1 20000 >&2; exit 3" });
            Assert.True(counted.GetRawText().Length <= AgentAnswers.MostCharacters && counted.GetProperty("exitCode").GetInt32() == 3 && counted.GetProperty("output").GetString()!.EndsWith("\n20000\n", StringComparison.Ordinal)
                && counted.GetProperty("errors").GetString()!.EndsWith("\n20000\n", StringComparison.Ordinal) && counted.GetProperty("more").GetString()!.Contains(AgentAnswers.RunAgain, StringComparison.Ordinal),
                $"container_act of a command writing 40,000 lines answered {counted.GetRawText().Length} characters: {counted.GetRawText()[..300]}");
        }
        finally
        {
            Gone(client);
            window.Close();
            Docker.Remove(name);
        }
    }

    /// <summary>An agent's run of a configuration whose service serves HTTPS, the development certificate not trusted, asks the
    /// person nothing (their answer could keep the call waiting for good): it runs the service over HTTP, its answer and the
    /// status bar saying so. dev-certs is ContainerRunsTests' stand-in, which trusts nothing on this machine.</summary>
    [AvaloniaFact]
    public void An_agents_run_of_a_service_that_serves_HTTPS_with_no_trusted_certificate_runs_it_over_HTTP_asking_no_one()
    {
        Assert.SkipWhen(Docker.WhyNot is not null, Docker.WhyNot ?? string.Empty);
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The stand-in dev-certs is a shell script");
        string standIn = TestFolders.Create("devcerts-");
        File.WriteAllText(Path.Combine(standIn, "check"), "7");
        (string shop, string project) = ContainerRunsTests.Shop("agentcerts");
        Restore.Run(Path.Combine(shop, "Shop.slnx"));
        File.WriteAllText(Path.Combine(shop, "compose.yaml"), File.ReadAllText(Path.Combine(shop, "compose.yaml"))
            .Replace("    ports: [\"8080\"]\n    depends_on", "    ports: [\"8081\"]\n    environment: { ASPNETCORE_HTTPS_PORTS: \"8081\", ASPNETCORE_HTTP_PORTS: \"\" }\n    depends_on", StringComparison.Ordinal));
        MainWindow window = ContainerRunsTests.Open(shop, DevCerts.In(standIn));
        global::Passenger.App.Run.RunConfiguration web = window.Configurations.First(c => c.Kind == global::Passenger.App.Run.RunKind.Compose).Copied() with
        {
            Name = "Web over HTTPS",
            Services = ["web"],
            Generated = false,
        };
        window.SetConfigurations([web], web.Name);
        McpClient client = Await(Waiting.Apart(() => Start(["--mcp-attach", ProcessId])), "the agent attaching");
        try
        {
            Task<JsonElement> running = Waiting.Apart(() => Call(client, McpTools.RunStart, new() { ["configuration"] = web.Name }));
            Press(Admission(window, "the window to ask whether the agent may work there"), McpWords.Allow.English);
            Press(Question(window, "the question for the agent's run"), McpWords.AllowUntilClose.English);
            WaitFor(() => running.IsCompleted || window.CertificateQuestion is not null, "the agent's run", TimeSpan.FromMinutes(5));
            Assert.Null(window.CertificateQuestion);
            const string Said = "web over HTTP for this run: the development certificate is not trusted, and an agent's call started this run, and asks no one";
            Assert.Contains(Said, Await(running, "the agent's run").GetProperty("status").GetString(), StringComparison.Ordinal);
            Assert.Contains(Said, window.Status, StringComparison.Ordinal);
            Assert.Equal("dev-certs https --check --trust\n", File.ReadAllText(Path.Combine(standIn, "asked")));
        }
        finally
        {
            Gone(client);
            Docker.Stopped(window, project, "Stop to take web down");
            window.Close();
        }
    }

    [AvaloniaFact]
    public void An_agent_lists_an_engine_without_compose_by_its_containers_labels_and_reads_a_log()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The stand-in engine is a shell script");
        (string cli, _) = ContainersTests.StandInEngine(TestFolders.Create("ctr-standin-"), up: true);
        MainWindow window = new() { Width = 1200, Height = 800, Engine = new ContainerEngine(cli: cli) };
        window.Show();
        window.OpenFolder(Plain("mcp-nocompose-"));
        Ui.Settle();
        McpClient client = Await(Waiting.Apart(() => Start(["--mcp-attach", ProcessId])), "the agent attaching");
        try
        {
            Task<JsonElement> listing = Waiting.Apart(() => Call(client, McpTools.ContainerList));
            Press(Admission(window, "the window to ask whether the agent may work there"), McpWords.Allow.English);
            JsonElement listed = Await(listing, "the engine's containers, though its CLI has no compose to list projects");
            Assert.Equal("NoCompose", listed.GetProperty("status").GetString());
            JsonElement project = Assert.Single(listed.GetProperty("projects").EnumerateArray());
            Assert.Equal(("shop", "Running (1)"), (project.GetProperty("name").GetString(), project.GetProperty("status").GetString()));
            Assert.Equal(["shop-web-1", "solo"], listed.GetProperty("containers").EnumerateArray().Select(c => c.GetProperty("name").GetString()));
            Assert.Contains("hello from the stand-in web", Text(Await(Waiting.Apart(() => Call(client, McpTools.ContainerList, new() { ["container"] = "shop-web-1" })), "the container's log")),
                StringComparison.Ordinal);
            // The start both containers' ids share names neither: an action is never taken on the one listed first.
            CallToolResult either = Await(Waiting.Apart(() => Result(client, McpTools.ContainerList, new() { ["container"] = "5a5d0c0ffee" })), "the log of an id's start two share");
            Assert.True(either.IsError == true && Text(either).Contains("begins the ids of 2 containers (shop-web-1, solo)", StringComparison.Ordinal),
                $"An id's start two containers share answered: {Text(either)}");
            // A project's log is Compose's to read, so the engine's refusal is the agent's answer.
            CallToolResult merged = Await(Waiting.Apart(() => Result(client, McpTools.ContainerList, new() { ["container"] = "shop" })), "the project's log");
            Assert.True(merged.IsError == true && Text(merged).Contains("'compose' is not a docker command", StringComparison.Ordinal)
                && !Text(merged).Contains(PassengerTools.Faulted, StringComparison.Ordinal), $"The project's log answered: {Text(merged)}");
        }
        finally
        {
            Gone(client);
            window.Close();
        }
    }

    private void Containers_a_passenger_of_this_machine_that_is_gone_left_are_removed_as_the_next_one_starts_and_another_machines_stay()
    {
        Assert.SkipWhen(Docker.WhyNot is not null, Docker.WhyNot ?? string.Empty);
        MainWindow window = Ui.OpenFolder(Plain("mcp-left-"));
        // The labels a folder's containers carry, which also record that this state labelled something: a start then looks.
        string[] labels = [.. window.Session.Containers.Labels.Where(word => word != "--label")];
        ContainerLabels.Flush();
        string state = labels.Single(l => l.StartsWith(ContainerLabels.State, StringComparison.Ordinal));
        string machine = labels.Single(l => l.StartsWith(ContainerLabels.Machine, StringComparison.Ordinal));
        // A crashed Passenger's of this state, one of this living process, and one another machine's on a shared engine.
        string gone = $"{ContainerLabels.Process}={ContainerLabels.Of(int.MaxValue - 7, 1)}";
        string left = Docker.Container("left", "sleep 600", state, machine, gone);
        string living = Docker.Container("living", "sleep 600", labels);
        string elsewhere = Docker.Container("elsewhere", "sleep 600", state, $"{ContainerLabels.Machine}=0123456789abcdef", gone);
        // Taken here, on the UI thread, where the folder is restored.
        string taken = Folder;
        McpClient client = Await(Waiting.Apart(() => Start(["--mcp", taken], environment: new() { [StateStore.Variable] = TestRun.Settings }, languageServer: false)), "Passenger starting");
        try
        {
            Ui.WaitFor(() => Docker.State(left) is null, $"{left}, labelled with this state and a process that is gone, removed as Passenger started",
                TimeSpan.FromSeconds(60));
            Assert.Equal("running", Docker.State(living));
            Assert.Equal("running", Docker.State(elsewhere));
        }
        finally
        {
            Gone(client);
            window.Close();
            Docker.Remove(left, living, elsewhere);
        }
    }
}
