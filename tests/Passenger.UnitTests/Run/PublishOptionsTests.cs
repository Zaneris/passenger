using Passenger.App.Run;
using Passenger.Core;
using Passenger.Host;
using Passenger.Workspace;

namespace Passenger.UnitTests.Run;

/// <summary>What a publish profile is written with for the Publish dialog's options: SelfContained said whenever a runtime
/// is chosen, since the SDK publishes a single file or a trimmed app self-contained where a profile leaves it out.</summary>
public class PublishOptionsTests
{
    private static readonly PublishOptions Project = new("Release", null, null, false, false, false, false, null);

    private static string? WhyNotPlatform(string runtimes, string? registry) => new ContainerImage("web", "latest", registry, runtimes).WhyNotPlatform()?.English;

    /// <summary>A system offered is one the app then runs on: Windows' desktop is Windows' alone, but for a Windows Forms app with the package that has it run elsewhere.</summary>
    [Fact]
    public void A_project_is_offered_the_systems_its_app_runs_on()
    {
        const string Package = "Passenger.WindowsForms", Core = "Microsoft.NETCore.App";
        string[] windows = ["win-x64", "win-arm64"], served = [.. windows, "osx-arm64", "osx-x64", "linux-x64", "linux-arm64"], all = [.. served, "linux-musl-x64", "linux-musl-arm64"];
        Assert.Equivalent(all, Offered("net11.0", [Core]), strict: true);
        Assert.Equivalent(windows, Offered("net11.0-windows", [Core, FrameworkNames.WindowsForms]), strict: true);
        Assert.Equivalent(windows, Offered("net11.0-windows", [Core, FrameworkNames.Wpf]), strict: true);
        Assert.Equivalent(served, Offered("net11.0-windows", [Core, FrameworkNames.WindowsForms], Package), strict: true);

        // This machine's own comes first wherever the app runs on it, and is among the others too.
        static IEnumerable<string> Offered(string framework, string[] references, params string[] packages) => PublishProfiles.RuntimesOf(ProjectModel.From("/shop/Till.csproj", new EvaluatedProject
        {
            Path = "/shop/Till.csproj",
            TargetFrameworks = [framework],
            Dependencies = [new FrameworkDependencies(null, [.. packages.Select(package => new PackageDependency(package, "1.0.0", false))], []) { FrameworkReferences = references }],
        })).Distinct();
    }

    [Fact]
    public void A_container_publish_goes_only_where_its_platform_can_run() => Cases.All(
        ("a registry takes a container of Windows or Linux", () => Cases.Each<string>(
        [
            "win-x64",
            "linux-x64;win-x64",
        ], A_registry_takes_a_container_of_Windows_or_Linux)),
        ("an image for Windows goes into no engine here and the words say where it can go", An_image_for_Windows_goes_into_no_engine_here_and_the_words_say_where_it_can_go),
        ("a name that is no containers platform is refused wherever it goes", () => Cases.Each<(string, string?)>(
        [
            ("osx-arm64", "registry.example"),
            ("x64", "registry.example"),
        ], row => A_name_that_is_no_containers_platform_is_refused_wherever_it_goes(row.Item1, row.Item2))),
        ("a new container profile names the SDKs Container method and its image and no folder target", A_new_container_profile_names_the_SDKs_Container_method_and_its_image_and_no_folder_target),
        ("a container profile of two tags and platforms writes the sdks plural properties and restores both", A_container_profile_of_two_tags_and_platforms_writes_the_sdks_plural_properties_and_restores_both));

    /// <summary>The SDK pushes an image of either system with nothing of the engine.</summary>
    private void A_registry_takes_a_container_of_Windows_or_Linux(string runtimes)
    {
        Assert.Null(WhyNotPlatform(runtimes, "registry.example"));
    }

    private void An_image_for_Windows_goes_into_no_engine_here_and_the_words_say_where_it_can_go()
    {
        Assert.Equal("The engine runs Linux containers: an image for win-x64 can only be pushed to a registry", WhyNotPlatform("linux-x64;win-x64", null));
        Assert.Null(WhyNotPlatform("linux-x64;linux-arm64", null));
    }

    private void A_name_that_is_no_containers_platform_is_refused_wherever_it_goes(string runtime, string? registry)
    {
        Assert.Equal($"{runtime} is no platform of a container (linux-x64, linux-arm64, win-x64…)", WhyNotPlatform(runtime, registry));
    }

    /// <summary>An older project's new profile is one Visual Studio reads and publishes by, and one there keeps the property it
    /// names its folder by.</summary>
    [Fact]
    public void An_older_projects_profile_is_written_as_visual_studio_writes_it()
    {
        PublishOptions chosen = new("Release", null, null, false, false, false, false, "../out/");
        Assert.Equal([("LastUsedBuildConfiguration", "Release"), ("PublishUrl", "../out/"), ("WebPublishMethod", "FileSystem")],
            PublishProfiles.Properties(chosen, null, new Dictionary<string, string>(), multiTargeted: false, fresh: true, older: true));
        Dictionary<string, string> raw = new(StringComparer.OrdinalIgnoreCase) { ["PublishDir"] = "there/" };
        Assert.Equal([("LastUsedBuildConfiguration", "Release"), ("PublishDir", "../out/")], PublishProfiles.Properties(chosen, null, raw, multiTargeted: false, fresh: false, older: true));
        Assert.Equal("there/", PublishProfiles.Options(raw, raw, null, older: true).Folder);
    }

    /// <summary>An older project's ClickOnce profile names its method, and of its version and certificate what differs from the
    /// project's; read back it is what was chosen, its folder by PublishDir, whose PublishUrl is where it is installed from.</summary>
    [Fact]
    public void An_older_projects_ClickOnce_profile_says_its_version_and_what_signs_it()
    {
        Dictionary<string, string> none = [];
        PublishOptions project = PublishProfiles.Options(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["ApplicationVersion"] = "1.2.0.*", ["ApplicationRevision"] = "7", ["ManifestKeyFile"] = "old.pfx" }, none, null, older: true);
        Assert.Equal(new ClickOnceApp("1.2.0.7", null) { Counts = true }, project.ClickOnce);
        PublishOptions chosen = new("Release", null, null, false, false, false, false, "../out/", ClickOnce: new ClickOnceApp("1.2.0.7", null));
        Assert.Equal([("LastUsedBuildConfiguration", "Release"), ("PublishDir", "../out/"), ("PublishProtocol", "ClickOnce")],
            PublishProfiles.Properties(chosen, project, none, multiTargeted: false, fresh: true, older: true));
        // One that counts stays written so, its number apart, whatever of it was typed.
        foreach ((string typed, (string, string?)[] says) in ((string, (string, string?)[])[])[("1.2.0.7", []), ("1.2.0.9", [("ApplicationRevision", "9")]), ("1.3.0.0", [("ApplicationVersion", "1.3.0.%2a"), ("ApplicationRevision", "0")])])
        {
            PublishOptions counting = chosen with { ClickOnce = new ClickOnceApp(typed, null) { Counts = true } };
            Assert.Equal(says, PublishProfiles.Properties(counting, project, none, multiTargeted: false, fresh: true, older: true).Where(p => p.Name.StartsWith("Application", StringComparison.Ordinal)));
        }
        Assert.Equal([("ApplicationVersion", "1.2.0.%2a"), ("ApplicationRevision", "7")], PublishProfiles.Properties(chosen with { ClickOnce = project.ClickOnce }, project,
            new Dictionary<string, string> { ["ApplicationVersion"] = "1.2.0.*", ["ApplicationRevision"] = "7" }, multiTargeted: false, fresh: false, older: true).Where(p => p.Name.StartsWith("Application", StringComparison.Ordinal)));
        PublishOptions signed = chosen with { ClickOnce = new ClickOnceApp("1.2.1.0", "keys/own.pfx") };
        Dictionary<string, string> written = new(StringComparer.OrdinalIgnoreCase) { ["PublishUrl"] = "http://example.com/app/" };
        foreach ((string name, string? value) in PublishProfiles.Properties(signed, project, none, multiTargeted: false, fresh: true, older: true))
        {
            written[name] = value!;
        }
        Assert.Equal(signed, PublishProfiles.Options(written, written, null, older: true));
        Assert.Null(PublishProfiles.Options(written, written, null).ClickOnce);
        Assert.All((string[])["1.0.0", "1.0.0.65536", "1.0.0.a", "1.0.0.-1", "1.0.0.*", ""], version => Assert.False(ClickOnceApp.Takes(version), $"{version} was taken as ClickOnce's version"));
        Assert.True(ClickOnceApp.Takes("1.0.0.65535"));
    }

    [Fact]
    public void A_profile_says_the_deployment_chosen_for_it() => Cases.All(
        ("a new framework dependent single file profile says SelfContained false", A_new_framework_dependent_single_file_profile_says_SelfContained_false),
        ("a profile with a runtime says its deployment however it was before", () => Cases.Each<(bool, bool, string)>(
        [
            (false, true, "false"),
            (true, false, "true"),
        ], row => A_profile_with_a_runtime_says_its_deployment_however_it_was_before(row.Item1, row.Item2, row.Item3))),
        ("a portable profile leaves SelfContained to the project and a profiles own PublishSelfContained follows the choice", A_portable_profile_leaves_SelfContained_to_the_project_and_a_profiles_own_PublishSelfContained_follows_the_choice));

    private void A_new_framework_dependent_single_file_profile_says_SelfContained_false()
    {
        PublishOptions chosen = Project with { Runtime = "osx-arm64", SingleFile = true };
        IReadOnlyList<(string Name, string? Value)> written = PublishProfiles.Properties(chosen, Project, new Dictionary<string, string>(), multiTargeted: false, fresh: true);
        Assert.True(Value(written, "SelfContained") == "false",
            $"A framework-dependent single file's profile writes [{Shown(written)}], so the SDK publishes it self-contained, the runtime and all");
        Assert.Equal(("osx-arm64", "true"), (Value(written, "RuntimeIdentifier"), Value(written, "PublishSingleFile")));
    }

    private void A_profile_with_a_runtime_says_its_deployment_however_it_was_before(bool selfContained, bool wasSelfContained, string said)
    {
        PublishOptions before = Project with { Runtime = "linux-x64", SelfContained = wasSelfContained };
        Dictionary<string, string> raw = new() { ["RuntimeIdentifier"] = "linux-x64", ["PublishTrimmed"] = "false" };
        IReadOnlyList<(string Name, string? Value)> written = PublishProfiles.Properties(before with { SelfContained = selfContained }, before, raw, multiTargeted: false, fresh: false);
        Assert.True(Value(written, "SelfContained") == said, $"A profile {(selfContained ? "self-contained" : "framework-dependent")} for linux-x64 writes [{Shown(written)}]");
    }

    private void A_portable_profile_leaves_SelfContained_to_the_project_and_a_profiles_own_PublishSelfContained_follows_the_choice()
    {
        IReadOnlyList<(string Name, string? Value)> portable = PublishProfiles.Properties(Project, Project, new Dictionary<string, string>(), multiTargeted: false, fresh: true);
        Assert.True(portable.All(p => p.Name != "SelfContained"), $"A new portable profile writes [{Shown(portable)}]");

        PublishOptions before = Project with { Runtime = "win-x64", SelfContained = true, SingleFile = true };
        Dictionary<string, string> raw = new() { ["RuntimeIdentifier"] = "win-x64", ["PublishSingleFile"] = "true", ["PublishSelfContained"] = "true" };
        IReadOnlyList<(string Name, string? Value)> written = PublishProfiles.Properties(before with { SelfContained = false }, before, raw, multiTargeted: false, fresh: false);
        Assert.True((Value(written, "SelfContained"), Value(written, "PublishSelfContained")) == ("false", "false"),
            $"A profile setting PublishSelfContained made framework-dependent writes [{Shown(written)}], which the publish still makes self-contained");
    }

    private void A_new_container_profile_names_the_SDKs_Container_method_and_its_image_and_no_folder_target()
    {
        PublishOptions image = Project with { Image = new ContainerImage("web", "t1", null) };
        IReadOnlyList<(string Name, string? Value)> written = PublishProfiles.Properties(image, Project, new Dictionary<string, string>(), multiTargeted: false, fresh: true);
        Assert.True((Value(written, "WebPublishMethod"), Value(written, "ContainerRepository"), Value(written, "ContainerImageTag")) == ("Container", "web", "t1")
            && written.All(p => p.Name is not ("ContainerRegistry" or "PublishProtocol" or Passenger.Core.MSBuildNames.PublishTargetId)),
            $"A new container profile for web:t1 in the engine writes [{Shown(written)}], which the SDK would not publish as that image there");
    }

    private void A_container_profile_of_two_tags_and_platforms_writes_the_sdks_plural_properties_and_restores_both()
    {
        PublishOptions image = Project with { Image = new ContainerImage("web", "t1;t2", null, "linux-x64;linux-arm64") };
        IReadOnlyList<(string Name, string? Value)> written = PublishProfiles.Properties(image, Project, new Dictionary<string, string>(), multiTargeted: false, fresh: true);
        Assert.True((Value(written, "ContainerImageTags"), Value(written, "ContainerRuntimeIdentifiers"), Value(written, "RuntimeIdentifiers"))
            == ("t1;t2", "linux-x64;linux-arm64", "linux-x64;linux-arm64") && written.All(p => p.Name is not ("ContainerImageTag" or "ContainerRuntimeIdentifier")),
            $"A container profile of two tags and platforms writes [{Shown(written)}], which the SDK would not publish or restore as both");

        Dictionary<string, string> raw = new() { ["WebPublishMethod"] = "Container", ["ContainerImageTags"] = "t1;t2", ["ContainerRuntimeIdentifiers"] = "linux-x64;linux-arm64",
            ["RuntimeIdentifiers"] = "linux-x64;linux-arm64" };
        IReadOnlyList<(string Name, string? Value)> one = PublishProfiles.Properties(image with { Image = new ContainerImage("web", "t1", null, "linux-arm64") }, image, raw,
            multiTargeted: false, fresh: false);
        Assert.True((Value(one, "ContainerImageTag"), Value(one, "ContainerRuntimeIdentifier")) == ("t1", "linux-arm64")
            && one.Any(p => p.Name == "ContainerImageTags" && p.Value is null) && one.Any(p => p.Name == "ContainerRuntimeIdentifiers" && p.Value is null)
            && one.Any(p => p.Name == "RuntimeIdentifiers" && p.Value is null),
            $"Made one tag and platform again, the profile writes [{Shown(one)}], leaving the several in place");
    }

    private static string? Value(IReadOnlyList<(string Name, string? Value)> written, string name) => written.LastOrDefault(p => p.Name == name).Value;

    private static string Shown(IReadOnlyList<(string Name, string? Value)> written) => string.Join(", ", written.Select(p => $"{p.Name}={p.Value ?? "(removed)"}"));
}
