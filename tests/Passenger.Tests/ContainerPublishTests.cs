using System.Globalization;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Containers;
using Passenger.App.Run;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>Publish beside a folder's: a project's container image made by the SDK into the test's engine through a container
/// profile, on a base image a stand-in registry serves (each image labelled for the run and removed after); a push to a
/// registry that asks for a login docker doesn't hold refused, saying how to log in, and one to a registry that asks for none
/// taken with no engine at all; an AppHost's Docker Compose files, written by its
/// publishers, landed in the folder chosen as one step of Undo, which <c>docker compose config</c> reads, its binary output
/// byte for byte; an AppHost's deploy steps offered as it declares them, one whose Azure login is missing refused naming
/// it; and its steps and their listing run under the build configuration chosen. Alone: the refusals point the process's DOCKER_CONFIG and AZURE_CONFIG_DIR at folders of the test's while they ask.</summary>
[Collection(ProcessAlone.Name)]
public sealed class ContainerPublishTests : IClassFixture<StandInAppHost>, IDisposable
{
    private readonly StandInAppHost appHost;
    private readonly string folder = TestFolders.Create("container-publish-");

    public ContainerPublishTests(StandInAppHost appHost) => this.appHost = appHost;

    public void Dispose() => TestFolders.Delete(folder);

    /// <summary>Publishing with no engine of its own as one flow, each step one test's check in an instance of its own:
    /// a push to a registry asking for a login with none found refused saying how to log in, one asking for none going
    /// on, an AppHost's binary output landing in the open folder byte for byte under Undo and Redo, its deploy steps
    /// offered as it declares them with a missing Azure login refused, and its steps run under the build configuration
    /// chosen.</summary>
    [AvaloniaFact]
    public void A_push_asks_for_a_login_only_where_the_registry_does_and_an_AppHosts_steps_publish_byte_for_byte()
    {
        Flow.StepApart("a push to a registry asking for a login with none found is refused saying how to log in", () => new ContainerPublishTests(appHost), t => t.A_push_to_a_registry_asking_for_a_login_with_none_found_is_refused_saying_how_to_log_in());
        Flow.StepApart("a push to a registry asking for no login goes on with none found", () => new ContainerPublishTests(appHost), t => t.A_push_to_a_registry_asking_for_no_login_goes_on_with_none_found());
        Flow.StepApart("an AppHosts binary output lands in the open folder byte for byte and Undo and Redo keep every byte", () => new ContainerPublishTests(appHost), t => t.An_AppHosts_binary_output_lands_in_the_open_folder_byte_for_byte_and_Undo_and_Redo_keep_every_byte());
        Flow.StepApart("an AppHost published again keeps what was filled in of its env file", () => new ContainerPublishTests(appHost), t => t.An_AppHost_published_again_keeps_what_was_filled_in_of_its_env_file());
        Flow.StepApart("an AppHosts deploy steps are offered as it declares them and one needing a missing azure login is refused naming it", () => new ContainerPublishTests(appHost), t => t.An_AppHosts_deploy_steps_are_offered_as_it_declares_them_and_one_needing_a_missing_azure_login_is_refused_naming_it());
        Flow.StepApart("an AppHosts steps and their listing run under the build configuration chosen", () => new ContainerPublishTests(appHost), t => t.An_AppHosts_steps_and_their_listing_run_under_the_build_configuration_chosen());
    }

    /// <summary>Publishing into the engine as one flow, every step needing a Linux container engine, each in an
    /// instance of its own: a project's container image published through a container profile, and an AppHost's Docker
    /// Compose files that docker compose config reads written as one step of Undo.</summary>
    [AvaloniaFact]
    public void A_projects_image_and_an_AppHosts_compose_files_are_published_into_the_engine_as_one_step_of_Undo()
    {
        Flow.StepApart("a projects container image is published into the engine through a container profile never into another the SDK finds first", () => new ContainerPublishTests(appHost), t => t.A_projects_container_image_is_published_into_the_engine_through_a_container_profile());
        Flow.StepApart("an AppHost publishes Docker Compose files that docker compose config reads as one step of Undo", () => new ContainerPublishTests(appHost), t => t.An_AppHost_publishes_Docker_Compose_files_that_docker_compose_config_reads_as_one_step_of_Undo());
    }

    /// <summary>Apple's own engine stands on the PATH (a <c>container</c> that answers every command), which the SDK on
    /// macOS loads an image into before Docker unless told the engine: the image goes into the test's engine, the other never
    /// asked.</summary>
    private void A_projects_container_image_is_published_into_the_engine_through_a_container_profile()
    {
        string? noEngine = Docker.WhyNot;
        Assert.SkipWhen(noEngine is not null, noEngine ?? string.Empty);
        using StandInRegistry registry = new();
        string project = WriteApp(registry.BaseImage);
        string image = $"ptest{Environment.ProcessId.ToString(CultureInfo.InvariantCulture)}publish";
        string engines = TestFolders.Create("other-engine-");
        string asked = Path.Combine(engines, "asked.txt");
        TestFolders.StandIn(engines, "container", TestFolders.RecordsCmd(asked), TestFolders.RecordsSh(asked));
        string? path = Environment.GetEnvironmentVariable("PATH");
        Environment.SetEnvironmentVariable("PATH", engines + Path.PathSeparator + path);
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            PublishDialog dialog = DialogButtonsTests.Check(Show(window, project));
            dialog.Container = true;
            Assert.Equal("ContainerProfile", dialog.ProfileName);
            dialog.ImageName = image;
            dialog.ImageTag = "t1";
            Ui.Settle();
            Assert.Equal($"dotnet publish {Path.Combine("Shipped", "Shipped.csproj")} -c Release -p:PublishProfile=ContainerProfile -t:PublishContainer", dialog.Command);
            Assert.Equal($"Makes {image}:t1 in the engine on this machine", dialog.ImageSaid);

            BuildOutcome ended = Publish(window, dialog.PublishAsync);
            Assert.True(ended.Succeeded, $"The image was not published: {ended.Message}\n{string.Join('\n', ended.Output)}");
            Assert.Equal($"{image}:t1", ended.Image);
            Assert.Equal($"Published Shipped (ContainerProfile) as the image {image}:t1, into the engine", window.Status);
            string? labelled = Docker.Said("image", "inspect", "--format", $"{{{{index .Config.Labels \"{Docker.RunLabel.Split('=', 2)[0]}\"}}}}", $"{image}:t1");
            Assert.True(labelled == Docker.RunLabel.Split('=', 2)[1], $"The engine holds no {image}:t1 labelled for the run ({labelled}); the publish said:\n{string.Join('\n', ended.Output)}\nThe registry had {registry.Connections} connections and was asked: {string.Join(", ", registry.Requests)}");
            string profile = File.ReadAllText(Path.Combine(folder, "Shipped", "Properties", "PublishProfiles", "ContainerProfile.pubxml"));
            Assert.True(profile.Contains("<WebPublishMethod>Container</WebPublishMethod>", StringComparison.Ordinal)
                && profile.Contains($"<ContainerRepository>{image}</ContainerRepository>", StringComparison.Ordinal)
                && profile.Contains("<ContainerImageTag>t1</ContainerImageTag>", StringComparison.Ordinal) && !profile.Contains("ContainerRegistry", StringComparison.Ordinal),
                $"The container profile says:\n{profile}");
            Assert.Contains(registry.Requests, request => request.EndsWith("/manifests/1", StringComparison.Ordinal));
            Assert.False(File.Exists(asked), $"The SDK asked another engine than the test's, as it would load the image into it: {(File.Exists(asked) ? File.ReadAllText(asked) : string.Empty)}");
        }
        finally
        {
            Environment.SetEnvironmentVariable("PATH", path);
            window.Close();
            RemoveImages();
            TestFolders.Delete(engines);
        }
    }

    /// <summary>A container profile of two platforms and two tags, as the SDK reads them (ContainerRuntimeIdentifiers,
    /// ContainerImageTags), makes one image of both platforms under each tag in the engine, on a base the stand-in
    /// registry serves for both; an engine without containerd's image store holds no such image, and the test skips.</summary>
    [AvaloniaFact]
    public void A_two_platform_image_with_two_tags_is_published_into_the_engine_through_its_profile()
    {
        string? noEngine = Docker.WhyNot;
        Assert.SkipWhen(noEngine is not null, noEngine ?? string.Empty);
        Assert.SkipWhen(Docker.Said("info", "--format", "{{json .DriverStatus}}")?.Contains("io.containerd.snapshotter", StringComparison.Ordinal) != true,
            "The engine keeps its images without containerd's image store, which alone holds an image of more than one platform");
        using StandInRegistry registry = new("amd64", "arm64");
        // No app host, which a runtime's publish would take from a package of each platform's: framework-dependent, it needs none.
        string project = WriteApp(registry.BaseImage, "<UseAppHost>false</UseAppHost>");
        string image = $"ptest{Environment.ProcessId.ToString(CultureInfo.InvariantCulture)}platforms";
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            PublishDialog dialog = Show(window, project);
            dialog.Container = true;
            dialog.ImageName = image;
            dialog.ImageTag = "t1; t2";
            dialog.Runtimes = "linux-x64;linux-arm64";
            Ui.Settle();
            Assert.Equal($"Makes {image}:t1 and {image}:t2 for linux-x64 and linux-arm64 in the engine on this machine", dialog.ImageSaid);

            BuildOutcome ended = Publish(window, dialog.PublishAsync);
            Assert.True(ended.Succeeded, $"The image was not published: {ended.Message}\n{string.Join('\n', ended.Output)}");
            Assert.Equal($"{image}:t1, {image}:t2", ended.Image);
            string profile = File.ReadAllText(Path.Combine(folder, "Shipped", "Properties", "PublishProfiles", "ContainerProfile.pubxml"));
            Assert.True(profile.Contains("<ContainerImageTags>t1;t2</ContainerImageTags>", StringComparison.Ordinal)
                && profile.Contains("<ContainerRuntimeIdentifiers>linux-x64;linux-arm64</ContainerRuntimeIdentifiers>", StringComparison.Ordinal)
                && !profile.Contains("<ContainerImageTag>", StringComparison.Ordinal), $"The container profile says:\n{profile}");
            (string key, string value) = (Docker.RunLabel.Split('=', 2)[0], Docker.RunLabel.Split('=', 2)[1]);
            foreach (string tag in (string[])["t1", "t2"])
            {
                foreach (string platform in (string[])["linux/amd64", "linux/arm64"])
                {
                    string? labelled = Docker.Said("image", "inspect", "--platform", platform, "--format", $"{{{{index .Config.Labels \"{key}\"}}}}", $"{image}:{tag}");
                    Assert.True(labelled == value, $"The engine holds no {image}:{tag} for {platform} labelled for the run ({labelled}); the publish said:\n{string.Join('\n', ended.Output)}");
                }
            }
        }
        finally
        {
            window.Close();
            RemoveImages();
        }
    }

    private void A_push_to_a_registry_asking_for_a_login_with_none_found_is_refused_saying_how_to_log_in()
    {
        using StandInRegistry registry = new() { AsksForLogin = true };
        string project = WriteApp("localhost:1/standin/base:1");
        WritePushProfile(registry.Host);
        string config = TestFolders.Write(folder, "docker-config/config.json", "{\n  \"auths\": {\n    \"https://index.docker.io/v1/\": {}\n  }\n}\n");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        string? had = Environment.GetEnvironmentVariable(EngineVariables.DockerConfig);
        try
        {
            PublishDialog dialog = Show(window, project);
            dialog.ChooseProfile("Pushed");
            Ui.WaitFor(() => !dialog.IsReading, "the Publish dialog to read the profile that pushes", TimeSpan.FromMinutes(1));
            Assert.Equal((true, registry.Host), (dialog.Container, dialog.Registry));
            Assert.Contains($"with docker's login for {registry.Host}", dialog.ImageSaid, StringComparison.Ordinal);
            // Docker's configuration the test's own, holding a login for another registry, while the publish asks it.
            OwnEnvironment.Set(EngineVariables.DockerConfig, Path.GetDirectoryName(config));
            BuildOutcome ended = Publish(window, dialog.PublishAsync);
            OwnEnvironment.Set(EngineVariables.DockerConfig, had);
            Assert.Equal(BuildStatus.Refused, ended.Status);
            Assert.Equal($"Shipped (Pushed) was not pushed: No docker login for {registry.Host} was found in {PathNames.Shown(config, null)}: "
                + $"run docker login {registry.Host} in a terminal, then publish again", ended.Message.English);
            Assert.False(window.IsBuilding, "The refused push started a build");
            Assert.Equal(["GET /v2/"], registry.Requests);
        }
        finally
        {
            OwnEnvironment.Set(EngineVariables.DockerConfig, had);
            window.Close();
        }
    }

    /// <summary>The SDK looks for a login only on a 401, so a registry asking for none takes the push with none found, the
    /// image built on its base and pushed by the SDK alone: no engine is asked.</summary>
    private void A_push_to_a_registry_asking_for_no_login_goes_on_with_none_found()
    {
        using StandInRegistry registry = new();
        // No app host, which a runtime's publish would take from a package of the platform's: framework-dependent, it needs none.
        string project = WriteApp(registry.BaseImage, "<UseAppHost>false</UseAppHost>");
        WritePushProfile(registry.Host, "    <ContainerRepository>pushed</ContainerRepository>\n    <ContainerImageTag>t1</ContainerImageTag>\n");
        string config = TestFolders.Write(folder, "docker-config/config.json", "{}\n");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        string? had = Environment.GetEnvironmentVariable(EngineVariables.DockerConfig);
        try
        {
            PublishDialog dialog = Show(window, project);
            dialog.ChooseProfile("Pushed");
            Ui.WaitFor(() => !dialog.IsReading, "the Publish dialog to read the profile that pushes", TimeSpan.FromMinutes(1));
            OwnEnvironment.Set(EngineVariables.DockerConfig, Path.GetDirectoryName(config));
            BuildOutcome ended = Publish(window, dialog.PublishAsync);
            OwnEnvironment.Set(EngineVariables.DockerConfig, had);
            Assert.True(ended.Succeeded, $"The push was not taken: {ended.Message}\n{string.Join('\n', ended.Output)}\nThe registry was asked: {string.Join(", ", registry.Requests)}");
            Assert.Equal($"{registry.Host}/pushed:t1", ended.Image);
            Assert.Equal($"Published Shipped (Pushed): pushed the image {registry.Host}/pushed:t1", ended.Message.English);
            Assert.Contains("/v2/pushed/manifests/t1", registry.Pushed);
        }
        finally
        {
            OwnEnvironment.Set(EngineVariables.DockerConfig, had);
            window.Close();
        }
    }

    private void An_AppHost_publishes_Docker_Compose_files_that_docker_compose_config_reads_as_one_step_of_Undo()
    {
        string? noEngine = Docker.WhyNot;
        Assert.SkipWhen(noEngine is not null, noEngine ?? string.Empty);
        appHost.Reset();
        MainWindow window = appHost.Open(appHost.Program, languageServer: false);
        try
        {
            string host = PathNames.Canonical(appHost.ProjectFile);
            AppHostPublishDialog dialog = DialogButtonsTests.Check(window.ShowAppHostPublish(host) ?? throw new InvalidOperationException($"Publish did not open: {window.Status}"));
            Assert.Equal("aspire-output", dialog.OutputFolder);
            dialog.OutputFolder = "deploy";
            Ui.Settle();
            string deploy = Path.Combine(Path.GetDirectoryName(host)!, "deploy");
            Assert.Equal($"dotnet run --project {Path.Combine(StandInAppHost.Name, $"{StandInAppHost.Name}.csproj")} --no-launch-profile -- --operation publish --step publish "
                + $"--output-path {Path.Combine(StandInAppHost.Name, "deploy")}", dialog.Command);

            BuildOutcome ended = Publish(window, () => Task.FromResult(dialog.Publish()));
            Assert.True(ended.Succeeded, $"The AppHost was not published: {ended.Message}\n{string.Join('\n', ended.Output)}");
            string compose = Path.Combine(deploy, "docker-compose.yaml");
            Assert.True(ended.Published is { } at && PathNames.Same(at, deploy), $"The publish says it landed in {ended.Published}, not in {deploy}");
            Assert.Equal($"Published {StandInAppHost.Name} to {Path.Combine(StandInAppHost.Name, "deploy")}: docker-compose.yaml", window.Status);
            Assert.Contains("standin-api:latest", Docker.Run("compose", "-f", compose, "config"), StringComparison.Ordinal);
            Assert.Equal($"Publish {StandInAppHost.Name}", window.EditorArea.Commands.ToUndo(null)?.Name.English);

            // Published again, the folder is the one it published to.
            AppHostPublishDialog again = window.ShowAppHostPublish(host)!;
            Assert.Equal("deploy", again.OutputFolder);
            again.Close();
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>What an AppHost's publishers write lands in the open folder byte for byte, a binary file over a binary one, and
    /// text no save writes back as it found it, and one step of Undo puts back each byte, Redo each byte landed. A file
    /// changed since refuses it, naming the file.</summary>
    private void An_AppHosts_binary_output_lands_in_the_open_folder_byte_for_byte_and_Undo_and_Redo_keep_every_byte()
    {
        byte[] binary = [0x7F, 0x45, 0x4C, 0x46, 0xFF, 0x00, 0x80, 0x0A];
        byte[] had = [0x00, 0xFF, 0xC0, 0x80, 0x0D];
        byte[] text = [0xEF, 0xBB, 0xBF, .. System.Text.Encoding.UTF8.GetBytes("one\r\ntwo\rthree\n")];
        string given = Path.Combine(folder, "given");
        Directory.CreateDirectory(given);
        File.WriteAllBytes(Path.Combine(given, "server.pfx"), binary);
        File.WriteAllBytes(Path.Combine(given, "notes.txt"), text);
        appHost.Reset();
        string host = PathNames.Canonical(appHost.ProjectFile);
        string deploy = Path.Combine(Path.GetDirectoryName(host)!, "deploy-bytes");
        Directory.CreateDirectory(deploy);
        string certificate = Path.Combine(deploy, "server.pfx");
        string notes = Path.Combine(deploy, "notes.txt");
        string compose = Path.Combine(deploy, "docker-compose.yaml");
        File.WriteAllBytes(certificate, had);
        const string Publishes = "PASSENGER_STAND_IN_PUBLISHES";
        string? was = Environment.GetEnvironmentVariable(Publishes);
        OwnEnvironment.Set(Publishes, given);
        MainWindow window = appHost.Open(appHost.Program, languageServer: false);
        try
        {
            AppHostPublishDialog dialog = window.ShowAppHostPublish(host) ?? throw new InvalidOperationException($"Publish did not open: {window.Status}");
            dialog.OutputFolder = "deploy-bytes";
            Ui.Settle();
            BuildOutcome ended = Publish(window, () => Task.FromResult(dialog.Publish()));
            Assert.True(ended.Succeeded, $"The AppHost was not published: {ended.Message}\n{string.Join('\n', ended.Output)}");
            Assert.True(binary.AsSpan().SequenceEqual(File.ReadAllBytes(certificate)), $"The publisher's binary file landed as {Convert.ToHexString(File.ReadAllBytes(certificate))}");
            Assert.True(text.AsSpan().SequenceEqual(File.ReadAllBytes(notes)), $"The publisher's text landed as {Convert.ToHexString(File.ReadAllBytes(notes))}");
            Assert.Equal($"Publish {StandInAppHost.Name}", window.EditorArea.Commands.ToUndo(null)?.Name.English);

            MigrationsTests.UndoFromExplorer(window, host);
            Ui.WaitFor(() => !File.Exists(compose), () => $"Undo to take away what the publish made: {window.Status}");
            Assert.False(File.Exists(notes), $"Undo left a file the publish made: {window.Status}");
            Assert.True(File.Exists(certificate) && had.AsSpan().SequenceEqual(File.ReadAllBytes(certificate)),
                $"Undo did not put back the binary file the publish wrote over: {window.Status}");

            FromExplorer(Passenger.Editor.EditorActions.Redo);
            Ui.WaitFor(() => File.Exists(compose), () => $"Redo to land the files again: {window.Status}");
            Assert.True(binary.AsSpan().SequenceEqual(File.ReadAllBytes(certificate)), $"Redo landed {Convert.ToHexString(File.ReadAllBytes(certificate))}");
            Assert.True(text.AsSpan().SequenceEqual(File.ReadAllBytes(notes)), $"Redo landed {Convert.ToHexString(File.ReadAllBytes(notes))}");

            File.WriteAllBytes(certificate, had);
            FromExplorer(Passenger.Editor.EditorActions.Undo);
            Ui.WaitFor(() => window.Status == $"Cannot undo Publish {StandInAppHost.Name}: server.pfx has been changed since", () => $"Undo to refuse, not {window.Status}");
            Assert.True(File.Exists(compose), "Undo refused, it took away a file all the same");
        }
        finally
        {
            OwnEnvironment.Set(Publishes, was);
            window.Close();
            Directory.Delete(deploy, recursive: true);
        }

        void FromExplorer(string action)
        {
            window.ExplorerView.Reveal(host);
            Ui.Settle();
            Ui.ClickRow(window, window.ExplorerView.Tree.Rows.First(r => r.Name.StartsWith(StandInAppHost.Name, StringComparison.Ordinal)));
            Ui.Run(window, action);
        }
    }

    /// <summary>The .env beside an AppHost's published files (#4241), in the open folder and outside it: what the person typed in it
    /// stays through the next publish, whose own values go on and whose new variables come after.</summary>
    private void An_AppHost_published_again_keeps_what_was_filled_in_of_its_env_file()
    {
        string given = Path.Combine(folder, "given-env");
        Directory.CreateDirectory(given);
        appHost.Reset();
        string host = PathNames.Canonical(appHost.ProjectFile);
        string beside = PathNames.Canonical(TestFolders.Create("publish-beside-"));
        const string Publishes = "PASSENGER_STAND_IN_PUBLISHES";
        string? was = Environment.GetEnvironmentVariable(Publishes);
        OwnEnvironment.Set(Publishes, given);
        MainWindow window = appHost.Open(appHost.Program, languageServer: false);
        string inside = Path.Combine(Path.GetDirectoryName(host)!, "deploy-env");
        try
        {
            foreach (string deploy in new[] { inside, beside })
            {
                string env = Path.Combine(deploy, ".env");
                Published(deploy, "# Parameter pw\nPW=\n\n# Image\nAPI_IMAGE=api:1\n");
                File.WriteAllText(env, File.ReadAllText(env).Replace("PW=", "PW=typed by hand", StringComparison.Ordinal));
                Published(deploy, "# Parameter pw\nPW=\n\n# Image\nAPI_IMAGE=api:2\n\n# Port\nPORT=\n");
                Assert.Equal("# Parameter pw\nPW=typed by hand\n\n# Image\nAPI_IMAGE=api:2\n# Port\nPORT=\n", File.ReadAllText(env));
            }
        }
        finally
        {
            OwnEnvironment.Set(Publishes, was);
            window.Close();
            TestFolders.Delete(beside);
            TestFolders.Delete(inside);
        }

        void Published(string deploy, string env)
        {
            File.WriteAllText(Path.Combine(given, ".env"), env);
            AppHostPublishDialog dialog = window.ShowAppHostPublish(host) ?? throw new InvalidOperationException($"Publish did not open: {window.Status}");
            dialog.OutputFolder = deploy;
            Ui.Settle();
            BuildOutcome ended = Publish(window, () => Task.FromResult(dialog.Publish()));
            Assert.True(ended.Succeeded, $"The AppHost was not published to {deploy}: {ended.Message}\n{string.Join('\n', ended.Output)}");
        }
    }

    /// <summary>The Publish dialog of an AppHost reads its deploy steps from the AppHost itself, as Aspire's CLI lists them,
    /// and offers deploy and each environment's last step beside publish, each it runs Azure's login step for refused while
    /// the Azure CLI holds no account, saying how to log in; a refused step cannot be chosen, and publish stays chosen.</summary>
    private void An_AppHosts_deploy_steps_are_offered_as_it_declares_them_and_one_needing_a_missing_azure_login_is_refused_naming_it()
    {
        appHost.Reset();
        string azure = Path.Combine(folder, "azure");
        Directory.CreateDirectory(azure);
        string? had = Environment.GetEnvironmentVariable(Passenger.App.Aspire.DeployLogins.AzureConfigFolder);
        OwnEnvironment.Set(Passenger.App.Aspire.DeployLogins.AzureConfigFolder, azure);
        MainWindow window = appHost.Open(appHost.Program, languageServer: false);
        try
        {
            string host = PathNames.Canonical(appHost.ProjectFile);
            AppHostPublishDialog dialog = window.ShowAppHostPublish(host) ?? throw new InvalidOperationException($"Publish did not open: {window.Status}");
            Ui.WaitFor(() => !dialog.IsReadingSteps, () => $"the AppHost's deploy steps to be read, where the dialog says: {dialog.StepsSaid}", TimeSpan.FromMinutes(2));
            Assert.True(dialog.Steps.Select(s => s.Name).SequenceEqual(["publish", "deploy", "deploy-api"]),
                $"The dialog offers {string.Join(", ", dialog.Steps.Select(s => s.Name))}, not publish, deploy and the Azure environment's last step: {dialog.StepsSaid}");
            Assert.Null(dialog.Steps[0].WhyNot);
            foreach ((string name, Words? refused) in dialog.Steps.Skip(1))
            {
                string? why = refused?.English;
                Assert.True(why is not null && why.StartsWith(name, StringComparison.Ordinal) && why.Contains("the Azure CLI's login", StringComparison.Ordinal)
                    && why.Contains("az login", StringComparison.Ordinal),
                    $"{name}, which runs Azure's login step, was not refused naming the Azure CLI's missing login: {why ?? "offered"}");
            }
            Assert.True(dialog.StepsSaid.Contains("deploy and deploy-api need the Azure CLI's login", StringComparison.Ordinal),
                $"The dialog does not say once why both steps are refused: {dialog.StepsSaid}");
            dialog.Step = "deploy";
            Assert.Equal("publish", dialog.Step);
            Assert.Contains("-- --operation publish --step publish --output-path ", dialog.Command, StringComparison.Ordinal);
            dialog.Close();
        }
        finally
        {
            OwnEnvironment.Set(Passenger.App.Aspire.DeployLogins.AzureConfigFolder, had);
            window.Close();
        }
    }

    /// <summary>An AppHost's publish, deploy steps and their listing run it as the folder's builds run it, under the build
    /// configuration chosen, as its solution maps it: the dialog's command says so, its steps are listed from its Release
    /// build, and its publish runs that build.</summary>
    private void An_AppHosts_steps_and_their_listing_run_under_the_build_configuration_chosen()
    {
        appHost.Reset();
        string host = PathNames.Canonical(appHost.ProjectFile);
        string release = Path.Combine(Path.GetDirectoryName(host)!, "bin", "Release", TestProjects.Framework) + Path.DirectorySeparatorChar;
        string deploy = Path.Combine(Path.GetDirectoryName(host)!, "deploy-release");
        // A state of its own, so the configuration chosen is not the next test's.
        MainWindow window = appHost.Open(appHost.Program, state: TestFolders.Create("apphost-release-state-"), languageServer: false);
        try
        {
            Ui.WaitFor(() => BuildConfigurationTests.Offered(window).Split(", ").Contains("Release"),
                () => $"Release offered, where the widget offers {BuildConfigurationTests.Offered(window)}");
            BuildConfigurationTests.Choose(window, "Release");
            AppHostPublishDialog dialog = window.ShowAppHostPublish(host) ?? throw new InvalidOperationException($"Publish did not open: {window.Status}");
            Ui.WaitFor(() => !dialog.IsReadingSteps, () => $"the AppHost's deploy steps to be read, where the dialog says: {dialog.StepsSaid}", TimeSpan.FromMinutes(2));
            Assert.True(dialog.Steps.Count > 1, $"No deploy steps were read from the AppHost under Release: {dialog.StepsSaid}");
            Assert.True(Directory.Exists(release), $"The AppHost's steps were not listed from its Release build, in {release}");
            dialog.OutputFolder = "deploy-release";
            Ui.Settle();
            Assert.Equal($"dotnet run --project {Path.Combine(StandInAppHost.Name, $"{StandInAppHost.Name}.csproj")} --no-launch-profile -c Release -p:Platform=AnyCPU -- --operation publish "
                + $"--step publish --output-path {Path.Combine(StandInAppHost.Name, "deploy-release")}", dialog.Command);

            BuildOutcome ended = Publish(window, () => Task.FromResult(dialog.Publish()));
            Assert.True(ended.Succeeded, $"The AppHost was not published: {ended.Message}\n{string.Join('\n', ended.Output)}");
            Assert.True(ended.Output.Any(line => line.Contains($"Built into {release}", StringComparison.Ordinal)),
                $"The AppHost's publish did not run its Release build, in {release}:\n{string.Join('\n', ended.Output)}");
        }
        finally
        {
            window.Close();
            if (Directory.Exists(deploy))
            {
                Directory.Delete(deploy, recursive: true);
            }
        }
    }

    /// <summary>A console app in the test's folder whose image builds on the base given and carries the run's label, restored
    /// from nuget.org alone: its publish for the container's Linux platform takes .NET's runtime and host packs for it,
    /// which no restore of the solution's brings.</summary>
    private string WriteApp(string baseImage, params string[] properties)
    {
        TestFolders.Write(folder, "nuget.config", TestRun.FromNuGetOrg);
        (string key, string value) = (Docker.RunLabel.Split('=', 2)[0], Docker.RunLabel.Split('=', 2)[1]);
        TestFolders.Write(folder, "Shipped/Shipped.csproj", TestProjects.Console([$"<ContainerBaseImage>{baseImage}</ContainerBaseImage>", .. properties])
            .With($"  <ItemGroup>\n    <ContainerLabel Include=\"{key}\" Value=\"{value}\" />\n  </ItemGroup>\n"));
        TestFolders.Write(folder, "Shipped/Program.cs", "System.Console.WriteLine(\"shipped\");\n");
        return PathNames.Canonical(Path.Combine(folder, "Shipped", "Shipped.csproj"));
    }

    /// <summary>The app's profile Pushed, pushing to a registry, with what else it says.</summary>
    private void WritePushProfile(string registry, string properties = "") =>
        TestFolders.Write(folder, "Shipped/Properties/PublishProfiles/Pushed.pubxml", "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<Project>\n  <PropertyGroup>\n"
            + $"    <WebPublishMethod>Container</WebPublishMethod>\n    <ContainerRegistry>{registry}</ContainerRegistry>\n{properties}  </PropertyGroup>\n</Project>\n");

    private static PublishDialog Show(MainWindow window, string project)
    {
        PublishDialog dialog = window.ShowPublish(project) ?? throw new InvalidOperationException($"Publish did not open: {window.Status}");
        Ui.WaitFor(() => !dialog.IsReading, "the Publish dialog to read how the project publishes", TimeSpan.FromMinutes(1));
        Assert.True(dialog.Problem.Length == 0, $"The Publish dialog says: {dialog.Problem}");
        return dialog;
    }

    /// <summary>A publish the window starts waited for to its end.</summary>
    private static BuildOutcome Publish(MainWindow window, Func<Task<string?>> start)
    {
        Task<string?> asked = start();
        Ui.WaitFor(() => window.LastPublish is { IsCompleted: true } || (asked.IsCompleted && asked.Result is not null), "the publish to end", TimeSpan.FromMinutes(4));
        Assert.True(window.LastPublish is not null, $"The publish did not start: {(asked.IsCompleted ? asked.Result : "still asking")}; the status bar says {window.Status}");
        return Ui.Await(window.LastPublish, "the publish's outcome", TimeSpan.FromMinutes(4));
    }

    /// <summary>The images this run's publishes made, by its label, removed.</summary>
    internal static void RemoveImages()
    {
        if (Docker.Said("images", "-q", "--filter", $"label={Docker.RunLabel}") is { Length: > 0 } ids)
        {
            Docker.Said(["rmi", "-f", .. ids.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct()]);
        }
    }
}
