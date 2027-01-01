using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Passenger.App.Mcp;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>tests/Debuggees/AgentApp made a desktop app as a person's is, written once for the class and restored: on the
/// desktop's own platforms (Avalonia.Desktop), its BuildAvaloniaApp() choosing them (UsePlatformDetect). Its Main starts no
/// UI: it says it ran and ends, so a Passenger that let it run would fail the test with no window opened.</summary>
public class DesktopAgentAppFolder : IAsyncLifetime
{
    /// <summary>What the app's Main writes, never written where its BuildAvaloniaApp() is started in its place.</summary>
    public const string MainRan = "AgentApp's Main ran";

    public DesktopAgentAppFolder()
    {
        Folder = PathNames.Canonical(TestFolders.Create("desktopapp-"));
    }

    /// <summary>The app's project file.</summary>
    protected virtual string Project => AvaloniaApp.DesktopProject();

    /// <summary>The app's Properties/launchSettings.json, where it has one.</summary>
    protected virtual string? LaunchSettings => null;

    /// <summary>The app's Program.cs.</summary>
    protected virtual string Program => $$"""
        using Avalonia;

        namespace AgentApp;

        public static class Program
        {
            public static int Main(string[] args)
            {
                System.Console.WriteLine("{{MainRan}}");
                return 3;
            }

            public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont();
        }
        """;

    public ValueTask InitializeAsync() => new(TestFolders.PrepareAsync(async () =>
    {
        AvaloniaApp.Debuggee(Folder, "AgentApp", Project);
        File.WriteAllText(Path.Combine(Folder, "Program.cs"), Program);
        if (LaunchSettings is { } profiles)
        {
            File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(Folder, "Properties")).FullName, "launchSettings.json"), profiles);
        }
        await Restore.RunAsync(Folder);
    }, Folder));

    public string Folder { get; }

    public ValueTask DisposeAsync()
    {
        TestFolders.Delete(Folder);
        return ValueTask.CompletedTask;
    }
}

/// <summary>The desktop app carrying Avalonia's headless platform too, as an app does for its tests, none of its own code
/// using it.</summary>
public sealed class HeadlessCarryingAppFolder : DesktopAgentAppFolder
{
    protected override string Project => AvaloniaApp.DesktopProject("Avalonia.Headless");
}

/// <summary>The desktop app on Avalonia 12.0 (Avalonia120Version), carrying no headless platform of its own, as a person's
/// app on an older Avalonia than Passenger's is.</summary>
public sealed class Avalonia120AppFolder : DesktopAgentAppFolder
{
    protected override string Project => AvaloniaApp.DesktopProjectOn(AvaloniaApp.Metadata("Avalonia120Version"));
}

/// <summary>The desktop app run by a launch profile that names its program, the app's assembly under dotnet, rather than its
/// project's.</summary>
public sealed class NamedProgramAppFolder : DesktopAgentAppFolder
{
    /// <summary>The configuration the profile makes.</summary>
    public const string Configuration = "AgentApp: Named";

    protected override string LaunchSettings => """
        { "profiles": { "Named": { "commandName": "Executable", "executablePath": "dotnet", "commandLineArgs": "$(TargetPath)" } } }
        """;
}

/// <summary>The desktop app whose own Main chooses its platform: asked for it the headless one, after UsePlatformDetect has
/// loaded the desktop's, else X11, set up with no window, which no Mac or Windows has to start and nothing opens on Linux.</summary>
public sealed class PlatformChoosingAppFolder : DesktopAgentAppFolder
{
    /// <summary>The argument that has its Main choose the headless platform.</summary>
    public const string Unseen = "--unseen";

    /// <summary>What the app writes once a platform of a screen has started.</summary>
    public const string PlatformStarted = "AgentApp's platform started";

    protected override string Project => AvaloniaApp.DesktopProject("Avalonia.Headless");

    protected override string Program => $$"""
        using Avalonia;
        using Avalonia.Headless;

        namespace AgentApp;

        public static class Program
        {
            public static int Main(string[] args)
            {
                if (args is ["{{Unseen}}"])
                {
                    return AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont()
                        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }).StartWithClassicDesktopLifetime(args);
                }
                // A helper holding the app's output a moment past its end, which the run's end waits for and its inspector's does not.
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("sleep", "1") { UseShellExecute = false })!.Dispose();
                AppBuilder.Configure<App>().UseX11().UseSkia().UseHarfBuzz().WithInterFont().SetupWithoutStarting();
                System.Console.WriteLine("{{PlatformStarted}}");
                return 3;
            }
        }
        """;
}

/// <summary>tests/Debuggees/AgentApp laid out as a cross-platform Avalonia solution is: its XAML and code in a library, a
/// desktop head holding its Main and naming Avalonia.Desktop alone, no package called Avalonia.</summary>
public sealed class DesktopHeadAppFolder : IAsyncLifetime
{
    public string Folder { get; } = PathNames.Canonical(TestFolders.Create("desktophead-"));

    public ValueTask InitializeAsync() => new(TestFolders.PrepareAsync(async () =>
    {
        string library = Directory.CreateDirectory(Path.Combine(Folder, "Shared")).FullName;
        string head = Directory.CreateDirectory(Path.Combine(Folder, "Head")).FullName;
        AvaloniaApp.Debuggee(library, "AgentApp", TestProjects.Library("<Nullable>enable</Nullable>", "<ImplicitUsings>enable</ImplicitUsings>").With(AvaloniaApp.Packages("Avalonia", "Avalonia.Themes.Fluent")));
        File.Delete(Path.Combine(library, "Program.cs"));
        File.WriteAllText(Path.Combine(head, "Head.csproj"), TestProjects.Console("<Nullable>enable</Nullable>", "<ImplicitUsings>enable</ImplicitUsings>")
            .With(AvaloniaApp.Packages("Avalonia.Desktop", "Avalonia.Fonts.Inter")).With("  <ItemGroup>\n    <ProjectReference Include=\"../Shared/AgentApp.csproj\" />\n  </ItemGroup>\n"));
        File.WriteAllText(Path.Combine(head, "Program.cs"), $$"""
            using Avalonia;

            namespace AgentApp;

            public static class Program
            {
                public static int Main(string[] args)
                {
                    System.Console.WriteLine("{{DesktopAgentAppFolder.MainRan}}");
                    return 3;
                }

                public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont();
            }
            """);
        string solution = Path.Combine(Folder, "App.slnx");
        File.WriteAllText(solution, "<Solution>\n  <Project Path=\"Head/Head.csproj\" />\n  <Project Path=\"Shared/AgentApp.csproj\" />\n</Solution>\n");
        await Restore.RunAsync(solution);
    }, Folder));

    public ValueTask DisposeAsync()
    {
        TestFolders.Delete(Folder);
        return ValueTask.CompletedTask;
    }
}

/// <summary>The six unseen desktop app folders restored together in parallel once for <see cref="McpUnseenAppTests"/>.</summary>
public sealed class UnseenAppFolders : IAsyncLifetime
{
    public DesktopAgentAppFolder App { get; } = new();

    public HeadlessCarryingAppFolder Carrying { get; } = new();

    public PlatformChoosingAppFolder Choosing { get; } = new();

    public NamedProgramAppFolder Named { get; } = new();

    public DesktopHeadAppFolder Head { get; } = new();

    public Avalonia120AppFolder Older { get; } = new();

    public async ValueTask InitializeAsync()
    {
        IAsyncLifetime[] all = [App, Carrying, Choosing, Named, Head, Older];
        try
        {
            await Task.WhenAll(all.Select(folder => folder.InitializeAsync().AsTask()));
        }
        catch
        {
            await DisposeAsync();
            throw;
        }
    }

    public async ValueTask DisposeAsync()
    {
        foreach (IAsyncLifetime folder in (IAsyncLifetime[])[App, Carrying, Choosing, Named, Head, Older])
        {
            await folder.DisposeAsync();
        }
    }
}

/// <summary>An agent's own Passenger running a desktop app whose Main would open its window on the screen: the app's
/// inspector starts it through its BuildAvaloniaApp() on Avalonia's headless platform in the Main's place, before the Main,
/// so no window reaches a screen and the app tools see and use it as they do any app's.</summary>
[Collection(ProcessAlone.Name)]
[AboutMacOS]
public sealed class McpUnseenAppTests(UnseenAppFolders folders) : McpRig, IClassFixture<UnseenAppFolders>
{
    private readonly string appFolder = folders.App.Folder;
    private readonly string carryingFolder = folders.Carrying.Folder;
    private readonly string choosingFolder = folders.Choosing.Folder;
    private readonly string namedFolder = folders.Named.Folder;
    private readonly string headFolder = folders.Head.Folder;
    private readonly string olderFolder = folders.Older.Folder;

    /// <summary>Run with no window on any screen: its window and picture are the app's own, a click and a XAML edit Hot
    /// Reload applies reach it, its Main never runs; then debugged and profiled the same way, its arguments its Main's.</summary>
    [Fact]
    public async Task An_agents_own_passenger_runs_debugs_and_profiles_a_desktop_avalonia_app_on_the_headless_platform_and_its_tools_use_it()
    {
        await using McpClient client = await Start(["--mcp", appFolder], languageServer: false);
        JsonElement built = await Call(client, McpTools.ProjectBuild);
        Assert.True(built.GetProperty("succeeded").GetBoolean(), $"The app did not build: {built}");
        // The app never ends by itself, so run must come back once its UI is up: an hour's wait would outlast the call's limit.
        JsonElement ran = await Call(client, McpTools.RunStart, new() { ["waitSeconds"] = 3600, ["hotReload"] = false });
        Assert.True(ran.GetProperty("stillRunning").GetBoolean() && ran.GetProperty("status").GetString()!.Contains("its BuildAvaloniaApp() started in place of its Main", StringComparison.Ordinal),
            $"The desktop app did not come up on the headless platform: {ran}");
        Assert.DoesNotContain(DesktopAgentAppFolder.MainRan, Text(await Call(client, McpTools.RunOutput)), StringComparison.Ordinal);

        AppTreeWindows.Window main = Assert.Single(AppTreeWindows.Of(Text(await Call(client, McpTools.UiTree, new() { ["depth"] = 0 }))));
        Assert.Equal(("Agent App", 480d, 360d), (main.Title, main.Width, main.Height));
        CallToolResult picture = await Result(client, McpTools.UiShow);
        ImageContentBlock image = Assert.Single(picture.Content.OfType<ImageContentBlock>());
        double scaling = main.Scaling;
        Assert.Equal(((int)(480 * scaling), (int)(360 * scaling)), PngSize(image.DecodedData.ToArray()));
        // A window drawn blank (nothing rendered) is a few hundred bytes of PNG; this one has text and controls.
        Assert.True(image.DecodedData.Length > 4000, $"The app's picture is {image.DecodedData.Length} bytes, as a blank one would be");

        Assert.StartsWith("Clicked Button#Count @", Text(await Call(client, McpTools.UiUse, new() { ["action"] = "click", ["control"] = "#Count" })), StringComparison.Ordinal);
        Assert.Contains("\"Clicked once\"", Text(await Call(client, McpTools.UiTree, new() { ["control"] = "#Counter" })), StringComparison.Ordinal);
        // Its text boxes take its system's command key on the headless platform as on its screen, the one primary holds.
        Assert.Contains("it shows \"Ada\"", Text(await Call(client, McpTools.UiUse, new() { ["action"] = "type", ["control"] = "#NameBox", ["text"] = "Ada" })), StringComparison.Ordinal);
        string replaced = Text(await Call(client, McpTools.UiUse, new() { ["action"] = "key", ["control"] = "#NameBox", ["keys"] = "primary+A G" }));
        Assert.True(replaced.Contains("it shows \"g\"", StringComparison.Ordinal),
            $"primary+A, {(OperatingSystem.IsMacOS() ? "Cmd" : "Ctrl")}+A, did not select the text box's text for G to replace: {replaced}");

        await Call(client, McpTools.CodeEdit, new() { ["path"] = "MainWindow.axaml", ["oldText"] = "Text=\"Nobody greeted\"", ["newText"] = "Text=\"Greeted unseen\"" });
        JsonElement reloaded = await Call(client, McpTools.RunHotReload);
        Assert.True(reloaded.GetProperty("result").GetString() == "applied", $"The window's XAML edit was not applied to the app: {reloaded}");
        Assert.Contains("\"Greeted unseen\"", Text(await Call(client, McpTools.UiTree, new() { ["control"] = "#Greeting" })), StringComparison.Ordinal);
        await Call(client, McpTools.RunStop);

        JsonElement started = await Call(client, McpTools.DebugStart, new() { ["waitSeconds"] = 3600 });
        Assert.True(started.GetProperty("status").GetString()!.Contains("its BuildAvaloniaApp() started in place of its Main", StringComparison.Ordinal),
            $"The debugged desktop app did not come up on the headless platform: {started}");
        Assert.Single(AppTreeWindows.Of(Text(await Call(client, McpTools.UiTree, new() { ["depth"] = 0 }))));
        await Call(client, McpTools.RunStop);

        // Its Main's arguments reach the app it ends by itself once drawn, as its Main's would.
        JsonElement frames = (await Call(client, McpTools.RunProfile, new() { ["arguments"] = "--quit-once-drawn" })).GetProperty("frames");
        Assert.True(frames.GetProperty("count").GetInt32() > 0, $"The profile of the desktop app on the headless platform has no frames: {frames}");
        Assert.DoesNotContain(DesktopAgentAppFolder.MainRan, Text(await Call(client, McpTools.RunOutput)), StringComparison.Ordinal);
    }

    /// <summary>The six non-profiling unseen desktop app scenarios run concurrently across their own folders.</summary>
    [Fact]
    public Task Desktop_apps_of_each_shape_run_unseen_without_a_display_or_screen_platform() =>
        Flow.ApartAllAsync(3, () => new McpUnseenAppTests(folders),
            ("a desktop app on avalonia 12.0 runs on the headless platform built for its avalonia and its tools use it",
                t => t.A_desktop_app_on_avalonia_12_0_runs_on_the_headless_platform_built_for_its_avalonia_and_its_tools_use_it()),
            ("a desktop heads run with hot reload goes through its inspector and a xaml edit in its library reaches it",
                t => t.A_desktop_heads_run_with_hot_reload_goes_through_its_inspector_and_a_xaml_edit_in_its_library_reaches_it()),
            ("on linux nothing an agents own passenger starts has a display to reach",
                t => t.On_Linux_nothing_an_agents_own_passenger_starts_has_a_display_to_reach()),
            ("a desktop app that only carries the headless platform is started on it in its mains place",
                t => t.A_desktop_app_that_only_carries_the_headless_platform_is_started_on_it_in_its_mains_place()),
            ("a desktop app a launch profile names is started on the headless platform in its mains place",
                t => t.A_desktop_app_a_launch_profile_names_is_started_on_the_headless_platform_in_its_mains_place()),
            ("a main choosing its platform runs on the headless one and ends as it starts one of a screen",
                t => t.A_main_choosing_its_platform_runs_on_the_headless_one_and_ends_as_it_starts_one_of_a_screen()));

    /// <summary>An app on an older Avalonia 12 than Passenger's is given the headless platform and XAML compiler built against
    /// its own Avalonia, whose platform's interfaces they implement and call as it declares them, and the inspector calls
    /// nothing it lacks: it runs where nobody sees it, its picture is taken, and a click and a XAML edit reach it.</summary>
    private async Task A_desktop_app_on_avalonia_12_0_runs_on_the_headless_platform_built_for_its_avalonia_and_its_tools_use_it()
    {
        await using McpClient client = await Start(["--mcp", olderFolder], languageServer: false);
        JsonElement built = await Call(client, McpTools.ProjectBuild);
        Assert.True(built.GetProperty("succeeded").GetBoolean(), $"The app on Avalonia {AvaloniaApp.Metadata("Avalonia120Version")} did not build: {built}");

        JsonElement ran = await Call(client, McpTools.RunStart, new() { ["waitSeconds"] = 3600, ["hotReload"] = false });

        Assert.True(ran.GetProperty("stillRunning").GetBoolean() && ran.GetProperty("status").GetString()!.Contains("its BuildAvaloniaApp() started in place of its Main", StringComparison.Ordinal),
            $"The app on Avalonia {AvaloniaApp.Metadata("Avalonia120Version")} did not come up on the headless platform: {ran}\n{Text(await Call(client, McpTools.RunOutput))}");
        Assert.DoesNotContain(DesktopAgentAppFolder.MainRan, Text(await Call(client, McpTools.RunOutput)), StringComparison.Ordinal);
        AppTreeWindows.Window main = Assert.Single(AppTreeWindows.Of(Text(await Call(client, McpTools.UiTree, new() { ["depth"] = 0 }))));
        CallToolResult picture = await Result(client, McpTools.UiShow);
        ImageContentBlock image = Assert.Single(picture.Content.OfType<ImageContentBlock>());
        double scaling = main.Scaling;
        Assert.Equal(((int)(480 * scaling), (int)(360 * scaling)), PngSize(image.DecodedData.ToArray()));
        Assert.True(image.DecodedData.Length > 4000, $"The app's picture is {image.DecodedData.Length} bytes, as a blank one would be");
        Assert.StartsWith("Clicked Button#Count @", Text(await Call(client, McpTools.UiUse, new() { ["action"] = "click", ["control"] = "#Count" })), StringComparison.Ordinal);
        Assert.Contains("\"Clicked once\"", Text(await Call(client, McpTools.UiTree, new() { ["control"] = "#Counter" })), StringComparison.Ordinal);
        await Call(client, McpTools.CodeEdit, new() { ["path"] = "MainWindow.axaml", ["oldText"] = "Text=\"Nobody greeted\"", ["newText"] = "Text=\"Greeted unseen\"" });
        JsonElement reloaded = await Call(client, McpTools.RunHotReload);
        Assert.True(reloaded.GetProperty("result").GetString() == "applied", $"The window's XAML edit was not applied to the app: {reloaded}");
        Assert.Contains("\"Greeted unseen\"", Text(await Call(client, McpTools.UiTree, new() { ["control"] = "#Greeting" })), StringComparison.Ordinal);
        await Call(client, McpTools.RunStop);
    }

    /// <summary>A desktop head is an Avalonia app to Run with Hot Reload, however little it says so itself: its inspector goes
    /// in where dotnet watch's would not, and a XAML edit in the library holding its window reaches it.</summary>
    private async Task A_desktop_heads_run_with_hot_reload_goes_through_its_inspector_and_a_xaml_edit_in_its_library_reaches_it()
    {
        await using McpClient client = await Start(["--mcp", headFolder], languageServer: false);
        JsonElement built = await Call(client, McpTools.ProjectBuild);
        Assert.True(built.GetProperty("succeeded").GetBoolean(), $"The head did not build: {built}");

        JsonElement ran = await Call(client, McpTools.RunStart, new() { ["waitSeconds"] = 3600, ["hotReload"] = true });

        Assert.True(ran.GetProperty("stillRunning").GetBoolean() && ran.GetProperty("status").GetString()!.Contains("its BuildAvaloniaApp() started in place of its Main", StringComparison.Ordinal),
            $"The head was left to dotnet watch, which gives it no inspector: {ran}");
        await Call(client, McpTools.CodeEdit, new() { ["path"] = "Shared/MainWindow.axaml", ["oldText"] = "Text=\"Nobody greeted\"", ["newText"] = "Text=\"Greeted unseen\"" });
        JsonElement reloaded = await Call(client, McpTools.RunHotReload);
        Assert.True(reloaded.GetProperty("result").GetString() == "applied", $"The XAML edit in the head's library was not applied to the app: {reloaded}");
        Assert.Contains("\"Greeted unseen\"", Text(await Call(client, McpTools.UiTree, new() { ["control"] = "#Greeting" })), StringComparison.Ordinal);
        await Call(client, McpTools.RunStop);
    }

    /// <summary>No start of an agent's own Passenger has a display to reach, whatever it runs and however it starts: here the
    /// Terminal's shell, forked from the process's own environment rather than .NET's copy.</summary>
    private async Task On_Linux_nothing_an_agents_own_passenger_starts_has_a_display_to_reach()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Only Linux finds its display in the environment");
        await using McpClient client = await Start(["--mcp", appFolder], environment: new() { [NoDisplay.X11] = ":77", [NoDisplay.Wayland] = "wayland-7" }, languageServer: false);

        string answer = (await Call(client, McpTools.TerminalRun, new() { ["command"] = $"echo \"x=[$DISPLAY] w=[$WAYLAND_DISPLAY]\"" })).GetString()!;

        Assert.Contains($"x=[] w=[{NoDisplay.Nowhere}]", answer, StringComparison.Ordinal);
    }

    /// <summary>Carrying the headless platform says nothing of the Main beside it: the app goes as it goes without the package,
    /// so its Main, which would draw on the screen, never runs.</summary>
    private async Task A_desktop_app_that_only_carries_the_headless_platform_is_started_on_it_in_its_mains_place()
    {
        await using McpClient client = await Start(["--mcp", carryingFolder], languageServer: false);
        JsonElement built = await Call(client, McpTools.ProjectBuild);
        Assert.True(built.GetProperty("succeeded").GetBoolean(), $"The app did not build: {built}");
        JsonElement ran = await Call(client, McpTools.RunStart, new() { ["waitSeconds"] = 3600, ["hotReload"] = false });
        Assert.True(ran.GetProperty("stillRunning").GetBoolean() && ran.GetProperty("status").GetString()!.Contains("its BuildAvaloniaApp() started in place of its Main", StringComparison.Ordinal),
            $"The package alone was taken to mean the app draws headless, which would leave its Main to open its windows on the person's screen: {ran}");
        Assert.DoesNotContain(DesktopAgentAppFolder.MainRan, Text(await Call(client, McpTools.RunOutput)), StringComparison.Ordinal);
        await Call(client, McpTools.RunStop);
    }

    /// <summary>A launch profile naming the app's assembly under dotnet starts the same desktop app, so it goes the same way,
    /// though the project's build is not what the plan runs.</summary>
    private async Task A_desktop_app_a_launch_profile_names_is_started_on_the_headless_platform_in_its_mains_place()
    {
        await using McpClient client = await Start(["--mcp", namedFolder], languageServer: false);
        JsonElement built = await Call(client, McpTools.ProjectBuild);
        Assert.True(built.GetProperty("succeeded").GetBoolean(), $"The app did not build: {built}");
        JsonElement ran = await Call(client, McpTools.RunStart, new() { ["configuration"] = NamedProgramAppFolder.Configuration, ["waitSeconds"] = 3600 });
        Assert.True(ran.GetProperty("stillRunning").GetBoolean() && ran.GetProperty("status").GetString()!.Contains("its BuildAvaloniaApp() started in place of its Main", StringComparison.Ordinal),
            $"The named desktop app was started as it is, where its windows would reach the person's screen: {ran}");
        Assert.DoesNotContain(DesktopAgentAppFolder.MainRan, Text(await Call(client, McpTools.RunOutput)), StringComparison.Ordinal);
        await Call(client, McpTools.RunStop);
    }

    /// <summary>A Main whose own code uses the headless platform chooses for itself: the platform loaded and left is no end,
    /// the headless one comes up with no Main left out, and one of a screen ends the app as it starts, before it has done
    /// anything there, answered as ended though a helper it started holds its output a moment longer, so its inspector's
    /// end is heard well before the run's. Windows puts the app on a desktop of its own instead.</summary>
    private async Task A_main_choosing_its_platform_runs_on_the_headless_one_and_ends_as_it_starts_one_of_a_screen()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows runs an app nobody is to see on a desktop of its own, where its Main needs no stopping");
        await using McpClient client = await Start(["--mcp", choosingFolder], languageServer: false);
        JsonElement built = await Call(client, McpTools.ProjectBuild);
        Assert.True(built.GetProperty("succeeded").GetBoolean(), $"The app did not build: {built}");

        JsonElement headless = await Call(client, McpTools.RunStart, new() { ["waitSeconds"] = 3600, ["hotReload"] = false, ["arguments"] = PlatformChoosingAppFolder.Unseen });
        string up = headless.GetProperty("status").GetString()!;
        Assert.True(headless.GetProperty("stillRunning").GetBoolean() && up.Contains("on Avalonia's headless platform", StringComparison.Ordinal) && !up.Contains("in place of its Main", StringComparison.Ordinal),
            $"A Main choosing the headless platform did not come up there itself: {headless}");
        await Call(client, McpTools.RunStop);

        JsonElement ended = await Call(client, McpTools.RunStart, new() { ["waitSeconds"] = 3600, ["hotReload"] = false });
        Assert.True(!ended.GetProperty("stillRunning").GetBoolean() && ended.GetProperty("status").GetString()!.Contains("It was ended as it started", StringComparison.Ordinal),
            $"A Main starting a platform of a screen was not ended as it did, saying why: {ended}");
        Assert.DoesNotContain(PlatformChoosingAppFolder.PlatformStarted, Text(await Call(client, McpTools.RunOutput)), StringComparison.Ordinal);
    }
}
