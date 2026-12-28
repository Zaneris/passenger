using System.Text.RegularExpressions;
using Passenger.App.State;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Host;
using Passenger.Workspace;
using Passenger.Workspace.WinForms;

namespace Passenger.App.Run;

/// <summary>The project a launch builds first, for one framework when it has several, into the folder given where its own
/// would not do (a single-file AppHost's, kept in the state).</summary>
public sealed record BuildStep(string Project, string? Framework, string? Output = null)
{
    /// <summary>Global properties the build is given beyond the build configuration's, which make it a build of its own
    /// (a MAUI project's plain one for its preview), never checked as up to date; null for none.</summary>
    public IReadOnlyList<string>? Properties { get; init; }
}

/// <summary>A web app's build as its browser refresh needs it (<see cref="Debugging.BrowserRefresh"/>): the folder of the SDK
/// it builds with, its intermediate output folder, the global properties its build is given, and the projects it references
/// (a Razor class library, a Blazor Web App's client), whose scoped CSS its pages take in, each with the framework its build
/// of them is for where they have several.</summary>
public sealed record WebBuild(string Sdk, string Intermediate, IReadOnlyDictionary<string, string> Properties)
{
    public IReadOnlyList<(string Project, string? Framework)> Referenced { get; init; } = [];
}

/// <summary>Why a configuration cannot be launched: in the person's language where the window says it (<see cref="Why"/>),
/// its message in English, as an agent's answer and a log say it.</summary>
public class LaunchException(Words why) : Exception(why.English)
{
    public Words Why { get; } = why;
}

/// <summary>What a run configuration launches, worked out once: the program (the project's apphost, its built assembly under
/// the <c>dotnet</c> that builds it, or another program), its arguments, working folder and environment, and the build that
/// comes first. Run, Debug, Profile and a debugged test host each start a plan, so they launch the same thing.</summary>
public sealed partial record LaunchPlan
{
    /// <summary>The configuration's name, as the windows and the status bar say it.</summary>
    public required string Name { get; init; }

    /// <summary>The copy of its configuration's game it starts, where it starts one of several (<see cref="GameCopies"/>), or its
    /// place among a multi-project configuration's projects.</summary>
    public GameCopy? Copy { get; init; }

    /// <summary>The program started: the project's apphost (<see cref="ByAppHost"/>), the <c>dotnet</c> host for an assembly,
    /// or an executable.</summary>
    public required string Program { get; init; }

    /// <summary>Whether <see cref="Program"/> is the apphost the SDK made beside <see cref="Built"/>, which runs it
    /// (<see cref="AppHosts"/>).</summary>
    public bool ByAppHost { get; init; }

    /// <summary>The .NET installation of another processor its program runs on by emulation, where it runs as a 32-bit x86
    /// process (<see cref="X86Programs"/>) or as an x64 one on Arm64 (<see cref="X64Programs"/>); null for any other.</summary>
    public EmulatedDotnet? Emulated { get; init; }

    /// <summary>Whether its project is published with AOT or trimmed, for which .NET's SDK builds it to call no startup hook
    /// where the project does not say (<see cref="MSBuildNames.StartupHookSupport"/>), and dotnet watch applies nothing to it.</summary>
    public bool LimitsHooks { get; init; }

    /// <summary>The .NET installation its apphost takes its runtime from (<see cref="ByAppHost"/>); null for any other program.</summary>
    public string? AppHostRoot { get; init; }

    /// <summary>The variable that names <see cref="AppHostRoot"/> to its apphost where Passenger chose it; null where the
    /// configuration names a .NET itself, which stands.</summary>
    public string? RootVariable { get; init; }

    /// <summary>What its build's runtime configuration is to name, by its project's target, while none is built.</summary>
    public RuntimeConfig? Expected { get; init; }

    /// <summary>Why its program finds no runtime to start on (<see cref="OnItsRuntime"/>); null while one was found.</summary>
    public Words? WithoutRuntime { get; init; }

    /// <summary>The processor its program is known to run as, by its build (<see cref="Emulated"/>) or, on Windows, by its own
    /// header (<see cref="ProgramProcessors.RunsAs(string, System.Runtime.InteropServices.Architecture)"/>): where it is not
    /// Passenger's, the debugger follows it from its host for that one (<see cref="Debugging.DebuggerHosts"/>). Null where it is
    /// not known, or off Windows the machine's own.</summary>
    public System.Runtime.InteropServices.Architecture? RunsAs => Emulated is { } emulated ? emulated.Processor
        : OperatingSystem.IsWindows() && System.IO.Path.IsPathRooted(Program) ? ProgramProcessors.RunsAs(Program, System.Runtime.InteropServices.RuntimeInformation.OSArchitecture) : null;

    /// <summary>The program's arguments, the assembly first when it runs under <c>dotnet</c>.</summary>
    [VerbatimWords("a command line, as the program takes it")]
    public IReadOnlyList<string> Arguments { get; init; } = [];

    /// <summary>How many of <see cref="Arguments"/> come first to start the program, rather than being its own: the
    /// assembly under <c>dotnet</c>, or the RunArguments of the program the project's RunCommand names.</summary>
    public int Leading { get; init; }

    /// <summary>The program's own arguments, after those that start it (<see cref="Leading"/>).</summary>
    public IEnumerable<string> OwnArguments => Arguments.Skip(Leading);

    /// <summary>Whether the program's arguments are the project's own (its RunArguments, the configuration naming none),
    /// which dotnet watch gives it itself.</summary>
    public bool ArgumentsOfProject { get; init; }

    public required string WorkingDirectory { get; init; }

    /// <summary>Set over the IDE's own environment, which the program inherits.</summary>
    public IReadOnlyDictionary<string, string> Environment { get; init; } = new Dictionary<string, string>();

    /// <summary>Whether it runs an Azure Functions app by Azure Functions Core Tools' func (<see cref="Aspire.FunctionsHost"/>),
    /// which starts the app's own program, its worker, the one a debugger attaches to.</summary>
    public bool Functions { get; init; }

    /// <summary>The project, and the framework of it that runs; null for a test host VSTest describes.</summary>
    public string? Project { get; init; }

    public string? Framework { get; init; }

    /// <summary>The framework the program runs on ("net10.0"): the one chosen, else the project's own; null where unknown.</summary>
    public string? RunsOn { get; init; }

    /// <summary>The .NET Framework its program runs on; null for one on .NET.</summary>
    public string? OnNetFramework => RunsOn is { } framework && Core.FrameworkNames.IsNetFramework(framework) ? framework : null;

    /// <summary>The build before launch, or null when the configuration launches what was built last.</summary>
    public BuildStep? Build { get; init; }

    /// <summary>The workspace it was worked out in, whose build configuration its build, dotnet watch and its install on a
    /// device are given (<see cref="ProjectSession.WorkspaceOfAsync"/>); null for none.</summary>
    public WorkspaceModel? Workspace { get; init; }

    /// <summary>Whether its project builds a .NET MAUI app (UseMaui), whatever platform its head runs on: its XAML is code its
    /// build wrote, whether or not an inspector went in.</summary>
    public bool BuildsMaui => Project is { } built && Workspace?.Projects.FirstOrDefault(p => PathNames.Same(p.Path, built))?.Property(MSBuildNames.UseMaui) is { } maui
        && maui.Equals("true", StringComparison.OrdinalIgnoreCase);

    /// <summary>The file the build makes and the launch needs (the project's assembly), checked once the build is done.</summary>
    public string? Built { get; init; }

    /// <summary>The file its project builds, whichever program it names: what a <c>dotnet run</c> it names starts.</summary>
    public string? Target { get; init; }

    /// <summary>What desktop app its project says it is (<see cref="DesktopPrograms.OfProject"/>), for a program no build has
    /// made yet; null for any other project. A project named in its place says for it.</summary>
    public Words? DesktopProject { get; init; }

    /// <summary>The project a named <c>dotnet run</c> runs in place of the plan's (<see cref="DesktopPrograms.NamedProject"/>); null for none.</summary>
    public string? NamedProject { get; init; }

    public ConsoleKind Console { get; init; }

    /// <summary>Where the browser opens once the program listens, or null when the configuration opens none.</summary>
    public string? BrowserUrl { get; init; }

    /// <summary>The browser its configuration names for its page, as a command line, in place of Settings' (<see cref="PageBrowsers"/>);
    /// empty for Settings'.</summary>
    public string BrowserLine { get; init; } = string.Empty;

    /// <summary>The container's service whose HTTP answer at <see cref="BrowserUrl"/> opens the browser, since the engine
    /// takes connections on its published port before its program listens; null for a program whose port taking a connection
    /// opens it.</summary>
    public string? BrowserService { get; init; }

    /// <summary>A web app's build, which its browser refresh needs; null for any other program.</summary>
    public WebBuild? Web { get; init; }

    /// <summary>What its start says of itself in the program's console as it begins: where its logs and traces go, a variable
    /// of its own kept, why none are collected.</summary>
    public IReadOnlyList<Words> Notes { get; init; } = [];

    /// <summary>The dashboard its program's logs and traces go to (its configuration's Collect logs and traces), which its
    /// start ends with the program; null where none was brought up.</summary>
    public Telemetry.RunDashboard? Dashboard { get; init; }

    /// <summary>Why its logs and traces, which its configuration asks for, are not collected; null where they are, or none
    /// asked.</summary>
    public Words? TelemetryProblem { get; init; }

    /// <summary>The projects of what it launches whose code runs in the browser (<see cref="ProjectModel.RunsInBrowser"/>), by
    /// their project files: its own project first when it does, then those it references.</summary>
    public IReadOnlyList<string> InBrowser { get; init; } = [];

    /// <summary>Where the app's page is, whether or not the browser opens there after launch: what a debugging of its
    /// WebAssembly half opens.</summary>
    public Uri? Page { get; init; }

    /// <summary>What debugging its code in the browser takes on this machine, once Debug has found it
    /// (<see cref="Debugging.BrowserDebugging"/>); null where none debugs it.</summary>
    public Debugging.BrowserDebugging? Browser { get; init; }

    /// <summary>Why no browser debugs its code there, where Debug looked and found none (no Chromium, no proxy restored).</summary>
    public Words? BrowserWhyNot { get; init; }

    /// <summary>What a debugger of this plan cannot debug, in words for the person: code that runs in the browser where no
    /// browser debugs it, which no breakpoint stops, and why; null when it debugs all of it.</summary>
    public Words? NotDebugged => InBrowser.Count == 0 || Project is null || Browser is not null ? null
        : PathNames.Same(InBrowser[0], Project)
            ? LaunchWords.NotDebuggedServed(Plural.Listed(Words.Names(InBrowser.Select(NameOf))), BrowserWhyNot ?? LaunchWords.DebuggedWhenStarted)
            : LaunchWords.NotDebuggedBesideServer(Plural.Listed(Words.Names(InBrowser.Select(NameOf))), NameOf(Project), BrowserWhyNot ?? LaunchWords.DebuggedWhenStarted);

    /// <summary>Why a breakpoint in a WebAssembly app's own code never stops it where no browser debugs it, its development
    /// server being what runs under the debugger.</summary>
    public static Words NeverHitInBrowser(string project) => Dap.DebuggerWords.NeverHitInBrowser(NameOf(project));

    /// <summary>When a breakpoint in a Blazor Web App's client stops where no browser debugs it: only where its server runs
    /// the client's components itself.</summary>
    public static Words HitOnlyOnServer(string client, string server) => Dap.DebuggerWords.HitOnlyOnServer(NameOf(client), NameOf(server));

    private static string NameOf(string project) => System.IO.Path.GetFileNameWithoutExtension(project);

    /// <summary>Where it runs its app other than on this machine (an Android device or emulator), which its start installs it
    /// on after its build (<see cref="Devices.DeviceLaunches"/>); null for a program of this machine.</summary>
    public Devices.DeviceLaunch? Device { get; init; }

    /// <summary>The Mac Catalyst app it runs on this machine, which the system opens as it opens an app once its build says
    /// where it is (<see cref="Devices.MacCatalystApps"/>); null for any other plan.</summary>
    public Devices.MacCatalystLaunch? MacCatalyst { get; init; }

    /// <summary>The packaged Windows app it runs, which its start registers from the build's layout and Windows starts
    /// (<see cref="WindowsPackages"/>); null for any other plan.</summary>
    public WindowsPackageLaunch? Package { get; init; }

    /// <summary>The folder of the Godot project whose game or editor the plan runs on Godot (<see cref="GodotLaunch"/>);
    /// null for any other plan.</summary>
    public string? Godot { get; init; }

    /// <summary>The folder of the Unity project whose player the plan runs (<see cref="UnityLaunch"/>), which the project's
    /// editor builds before each start; null for any other plan.</summary>
    public string? Unity { get; init; }

    /// <summary>The Unity player the plan's start built, once built: its program, and the backend it runs on.</summary>
    public UnityPlayerBuilt? UnityBuilt { get; init; }

    /// <summary>The ASP.NET app on .NET Framework the plan has IIS Express serve (<see cref="IisExpress"/>), whose configuration
    /// its start writes; null for any other plan.</summary>
    public ServedApp? Served { get; init; }

    /// <summary>The user's code in the program where the folder's own is not it (a Unity player's: its project's scripts
    /// alone), or null.</summary>
    public Debugging.OwnCode? Own { get; init; }

    /// <summary>The version of the Godot a Godot game's plan runs on, where known.</summary>
    public string? GodotVersion { get; init; }

    /// <summary>The scene a Godot game's plan starts it in as its configuration names one (a res:// path, the scene open
    /// resolved as the plan was made); null where it starts in the project's main scene, or its arguments name one.</summary>
    public string? GodotScene { get; init; }

    /// <summary>Whether nobody sees the window that starts the plan's Godot (<see cref="MainWindow.Unseen"/>), which then runs
    /// it headless whatever its arguments say.</summary>
    public bool GodotUnseen { get; init; }

    /// <summary>Whether the program runs on Windows on a desktop of its own, which nobody switches to (an agent's own Godot
    /// game, drawn there for its frames): its start through ChildProcesses, and the debugger's, says so
    /// (<see cref="Passenger.Core.ChildProcesses.OnDesktopOfItsOwn"/>).</summary>
    public bool OwnDesktop { get; init; }

    /// <summary>Whether nobody sees the window that launches it (<see cref="MainWindow.Unseen"/>), so no window its program
    /// makes may reach the person's screen (<see cref="UnseenApps"/>).</summary>
    public bool Unseen { get; init; }

    /// <summary>Whether its program starts on Windows on a desktop of its own: a Godot game's where its launch says so
    /// (<see cref="OwnDesktop"/>), else a desktop app nobody is to see (<see cref="UnseenApps.TakesOwnDesktop"/>).</summary>
    public bool OnOwnDesktop => OwnDesktop || UnseenApps.TakesOwnDesktop(this);

    /// <summary>The start of the plan's program through ChildProcesses, on a desktop of its own where the plan says so
    /// (<see cref="OnOwnDesktop"/>), which Stop asks to end where it takes that (<see cref="TakesAsking"/>).</summary>
    public System.Diagnostics.ProcessStartInfo Start() => Asked(Placed(Passenger.Core.ChildProcesses.Command(Program, Arguments, WorkingDirectory)));

    /// <summary>Whether its program is one of the person's that this machine runs as a child, and so leaves what it started
    /// running as it ends by itself (<see cref="Passenger.Core.ChildProcesses.ThePersons"/>): none that tests run in, a device
    /// runs or the system starts for Passenger.</summary>
    public bool LeavesItsOwn => !Tests && Device is null && MacCatalyst is null && Package is null;

    /// <summary>A start of the plan's program, or of what runs it, made one that leaves what the program started
    /// (<see cref="LeavesItsOwn"/>), but for what the builds of one that <paramref name="builds"/> it leave.</summary>
    public System.Diagnostics.ProcessStartInfo Leaving(System.Diagnostics.ProcessStartInfo start, bool builds = false) =>
        LeavesItsOwn ? Passenger.Core.ChildProcesses.ThePersons(start, Unseen, builds) : start;

    /// <summary>Whether it runs tests, whose run's own Stop ends their program.</summary>
    public bool Tests { get; init; }

    /// <summary>Whether Stop asks its program to end before it ends it (<see cref="ProgramStop"/>): every program of this
    /// machine but a game engine's, which has a way out of its own, an app the system starts for Passenger, and tests'.</summary>
    public bool TakesAsking => !Tests && Godot is null && Unity is null && Device is null && MacCatalyst is null && Package is null;

    /// <summary>A start of the plan's program made one Stop asks to end, where it takes that (<see cref="TakesAsking"/>), and
    /// one that leaves what it started (<see cref="Leaving"/>).</summary>
    public System.Diagnostics.ProcessStartInfo Asked(System.Diagnostics.ProcessStartInfo start) =>
        Leaving(TakesAsking ? Passenger.Core.ChildProcesses.TakesAsking(start) : start);

    /// <summary>A start of the plan's program (its own, or what runs it, as dotnet watch) on a desktop of its own where the
    /// plan says so (<see cref="OnOwnDesktop"/>), else as it was.</summary>
    public System.Diagnostics.ProcessStartInfo Placed(System.Diagnostics.ProcessStartInfo start) =>
        OnOwnDesktop ? Passenger.Core.ChildProcesses.OnDesktopOfItsOwn(start, OwnDesktopWhy) : start;

    /// <summary>Why the program runs on a desktop of its own, for the log of its start.</summary>
    public string OwnDesktopWhy => OwnDesktop ? $"{Name} is an agent's game, drawn where no one sees it for its frames"
        : $"{Name} is a desktop app a Passenger nobody sees runs, whose windows reach no one's screen";

    /// <summary>Whether its Godot game is to draw in the window's Game window (<see cref="RunConfiguration.GodotInPane"/>).</summary>
    public bool GodotInPane { get; init; }

    /// <summary>The size its Godot game's window opens at, by its project (<see cref="Passenger.Workspace.GodotProject.WindowSize"/>).</summary>
    public (int Width, int Height) GodotSize { get; init; }

    /// <summary>Whether its Godot game scales what it draws to its window (<see cref="Passenger.Workspace.GodotProject.Stretches"/>).</summary>
    public bool GodotStretches { get; init; }

    /// <summary>Whether it runs a Godot game of GDScript alone (<see cref="Passenger.Workspace.ProjectModel.IsScriptGame"/>): no
    /// C# of its own to build, debug or sample, its GDScript debugged by its GDScript session alone.</summary>
    public bool ScriptsAlone { get; init; }

    /// <summary>The game's name where the plan runs a Godot game of GDScript alone, which names it as an assembly would.</summary>
    public string? GameName { get; init; }

    /// <summary>Whether the plan runs Godot's editor on its project (<c>--editor</c> among the arguments that start it).</summary>
    public bool GodotEditor => Godot is not null && Arguments.Take(Leading).Contains("--editor");

    /// <summary>The program as its messages name it: a game of GDScript alone by its name, else the project's assembly, else the
    /// executable, without its extension.</summary>
    public string ProgramName => GameName ?? System.IO.Path.GetFileNameWithoutExtension(Built ?? Program);

    /// <summary>Null when the plan can launch now, its build done: else that the build made no program or apphost (unless
    /// what starts it builds it), that the x86 or x64 .NET an emulated program runs on lacks its frameworks (<see cref="X86Programs.Lacking(string,string,IReadOnlyDictionary{string,string})"/>),
    /// that no .NET found has its runtime (<see cref="WithoutRuntime"/>), that the working folder is gone ("Could not run Hello: its working folder ... does not exist"), unless what starts it
    /// builds it there (<see cref="WorksWhereBuilt"/>), or that its windows would reach the person's screen from a Passenger
    /// nobody sees (<see cref="UnseenApps.WhyNot"/>).</summary>
    public Words? WhyNot(string verb, bool built = true)
    {
        if (built && (Built is { } file && !File.Exists(file) ? file : ByAppHost && !File.Exists(Program) ? Program : null) is { } missing)
        {
            return LaunchWords.NotBuilt(verb, ProgramName, System.IO.Path.GetFileName(missing));
        }
        if (Emulated is { } emulated && Built is { } assembly && X86Programs.Lacking(emulated.Root, assembly, Environment) is { Count: > 0 } lacking)
        {
            return LaunchWords.CouldNot(verb, ProgramName, emulated.Processor is System.Runtime.InteropServices.Architecture.X86
                ? Refusals.X86RuntimeMissing(emulated.Root, lacking) : Refusals.X64RuntimeMissing(emulated.Root, lacking));
        }
        if (built && WithoutRuntime is { } unfound)
        {
            return LaunchWords.CouldNot(verb, ProgramName, unfound);
        }
        return !Directory.Exists(WorkingDirectory) && (built || !WorksWhereBuilt)
            ? LaunchWords.NoWorkingFolder(verb, ProgramName, WorkingDirectory)
            : UnseenApps.WhyNot(this, verb, watched: !built);
    }

    /// <summary>Whether the program runs in the folder its build puts it in, which a project never built lacks until its
    /// first build makes it (dotnet watch's, for a run with Hot Reload).</summary>
    public bool WorksWhereBuilt => Built is { } file && System.IO.Path.GetDirectoryName(file) is { } output && PathNames.Same(output, WorkingDirectory);

    /// <summary>The desktop app it starts, as <see cref="DesktopPrograms.Started"/> reads it, its apphost read as the assembly
    /// it runs; null for a program of no UI framework known.</summary>
    public DesktopProgram? DesktopApp() =>
        DesktopPrograms.Started(ByAppHost && Built is { } assembly ? assembly : Program, Arguments, WorkingDirectory, Built, Target, DesktopProject, NamedProject);

    /// <summary>The runtime configuration its program starts on, read from its build as it stands; null for a program of an
    /// engine or a device, which this machine's .NET host does not start, or one with none.</summary>
    public RuntimeConfig? Configured() => Device is not null || MacCatalyst is not null || Godot is not null || Unity is not null || Served is not null ? null
        : DesktopPrograms.Configured(ByAppHost && Built is { } assembly ? assembly : Program, Arguments, WorkingDirectory);

    /// <summary>Whether its program calls the startup hooks its environment names: not where its build turned them off
    /// (<see cref="RuntimeSwitches.StartupHooks"/>), when they would only reach the .NET programs it starts in turn.</summary>
    public bool TakesHooks() => Configured()?.Switch(RuntimeSwitches.StartupHooks) != false;

    /// <summary>Whether the <c>dotnet</c> it starts runs its build's assembly, as one with no apphost starts.</summary>
    private bool UnderDotnet => DesktopPrograms.IsDotnet(Program) && Built is not null && Leading == 1 && Arguments is [var run, ..] && PathNames.Same(run, Built);

    /// <summary>The plan with its program started on the .NET installation that has the runtime its build names, by its
    /// configuration as it stands (<see cref="ProgramRuntimes"/>), or saying that none has (<see cref="WithoutRuntime"/>). As it is
    /// for a program that takes none of an installation found: one that carries its runtime, a 32-bit one, an engine's or a
    /// device's. Off the window's thread.</summary>
    public LaunchPlan OnItsRuntime()
    {
        if (Project is null || Emulated is not null || !(ByAppHost || UnderDotnet) || (Configured() ?? Expected) is not { SelfContained: false } runs)
        {
            return this;
        }
        if (ByAppHost && RootVariable is null)
        {
            return this with { WithoutRuntime = AppHostRoot is { } own ? ProgramRuntimes.Without(own, runs, Environment) : null };
        }
        (DotnetFound? found, Words? without) = ProgramRuntimes.Of(System.IO.Path.GetDirectoryName(Project)!, runs, Environment);
        if (found is null)
        {
            return this with { WithoutRuntime = without };
        }
        return ByAppHost ? this with { AppHostRoot = found.Root, Environment = new Dictionary<string, string>(Environment) { [RootVariable!] = found.Root } }
            : this with { Program = found.Host };
    }

    /// <summary>The plan with its program started on <paramref name="configuration"/> in place of its build's own, by the
    /// <c>dotnet</c> its apphost would take its runtime from; null where no <c>dotnet</c> starts it as its own start does: a
    /// program that carries its runtime, a 32-bit one, one its project's RunCommand names, or a .NET with no dotnet in it.</summary>
    public LaunchPlan? StartedOn(ConfigurationCopy configuration)
    {
        if (Built is not { } assembly || !(ByAppHost || UnderDotnet) || Emulated is not null || Configured() is not { SelfContained: false })
        {
            return null;
        }
        string host = ByAppHost ? System.IO.Path.Combine(AppHostRoot ?? string.Empty, Dotnet.HostName) : Program;
        if (ByAppHost && !Programs.Runs(host))
        {
            return null;
        }
        string dependencies = System.IO.Path.ChangeExtension(assembly, ".deps.json");
        string[] starts = ["exec", "--runtimeconfig", configuration.Path, .. File.Exists(dependencies) ? ["--depsfile", dependencies] : (string[])[], assembly];
        return this with { Program = host, ByAppHost = false, Arguments = [.. starts, .. OwnArguments], Leading = starts.Length };
    }

    /// <summary>Works out what a configuration launches among the open folder's projects (of <paramref name="workspace"/>,
    /// whose solution's properties MSBuild is given), asking MSBuild, with no build, where the project builds, where and how
    /// dotnet run runs it, and any property its values name; a Passenger it launches keeps its state in its sandbox/, a Godot
    /// project runs on the Godot <paramref name="godot"/> names or found, its editor on the scene at hand, in the user folders
    /// <paramref name="godotFolders"/> gives, headless where <paramref name="unseen"/> (the process's by default). Throws a <see cref="LaunchException"/> saying why not.</summary>
    public static async Task<LaunchPlan> ResolveAsync(RunConfiguration configuration, IReadOnlyList<ProjectModel> projects, WorkspaceModel? workspace, string stateFolder,
        CancellationToken cancel = default, string? godot = null, string? atHand = null, IReadOnlyDictionary<string, string>? godotFolders = null, bool? unseen = null,
        Func<ProjectModel, Devices.KeptTarget?>? targets = null) =>
        await ResolveWithinAsync(configuration, projects, workspace, stateFolder, cancel, godot, atHand, godotFolders, unseen, targets) with
        {
            Workspace = workspace,
            BrowserLine = configuration.Browser,
        };

    private static async Task<LaunchPlan> ResolveWithinAsync(RunConfiguration configuration, IReadOnlyList<ProjectModel> projects, WorkspaceModel? workspace, string stateFolder,
        CancellationToken cancel, string? godot, string? atHand, IReadOnlyDictionary<string, string>? godotFolders, bool? unseen,
        Func<ProjectModel, Devices.KeptTarget?>? targets)
    {
        bool headless = unseen ?? PassengerApp.ShowsNoWindow;
        if (configuration.Unsupported is { } why)
        {
            throw new LaunchException(LaunchWords.CannotRunHere(configuration.Name, why));
        }
        if (configuration.IsContainer)
        {
            // Run, Debug and Profile bring containers up themselves (BuildRunController.Containers.cs): no plan of this machine's runs them.
            throw new LaunchException(InContainers(configuration.Name));
        }
        if (configuration.IsMultiple)
        {
            // Run and Debug start each of its projects as its own configuration does (BuildRunController.Projects.cs).
            throw new LaunchException(SeveralProjects(configuration.Name));
        }
        if (configuration.OnlyRuns is { } runAlone)
        {
            // Run starts it with its package manager or its shell (BuildRunController.Scripts.cs): no .NET program to plan.
            throw new LaunchException(runAlone);
        }
        if (configuration.UnityPlayer)
        {
            // Unity's editor builds the player before each start (BuildRunController.UnityPlayerAsync): no MSBuild to ask.
            return UnityLaunch.Plan(configuration, Unnamed(configuration.Environment.ToDictionary(v => v.Key, v => System.Environment.ExpandEnvironmentVariables(v.Value)), headless),
                headless);
        }
        if (configuration.WebSite && configuration.Program.Length == 0)
        {
            // ASP.NET compiles a site's pages as they are asked for: no MSBuild to ask, nothing to build.
            string framework4 = WebSite.FrameworkIn(configuration.Project) ?? throw new LaunchException(LaunchWords.CannotRun(configuration.Name, LaunchWords.NoWebConfig(configuration.Project)));
            if (configuration.WhyNotHere(projects) is { } elsewhere)
            {
                throw new LaunchException(LaunchWords.CannotRunHere(configuration.Name, elsewhere));
            }
            WebServing serving = workspace?.WebSites.FirstOrDefault(s => PathNames.Same(s.Folder, configuration.Project))?.Serving ?? new WebServing();
            return IisExpress.Plan(configuration, ServedApp.Of(configuration.Name, configuration.Project, serving), stateFolder, System.Environment.ExpandEnvironmentVariables,
                Unnamed(configuration.Environment.ToDictionary(v => v.Key, v => System.Environment.ExpandEnvironmentVariables(v.Value)), headless), headless) with { RunsOn = framework4 };
        }
        if (configuration.RunsScriptGame)
        {
            // Godot runs a game of GDScript alone as it is: no MSBuild to ask, nothing to build.
            ProjectModel scripts = ProjectModel.OfScriptGame(System.IO.Path.GetDirectoryName(configuration.Project)!);
            Dictionary<string, string> variables = Unnamed(configuration.Environment.ToDictionary(v => v.Key, v => System.Environment.ExpandEnvironmentVariables(v.Value)), headless);
            if (configuration.Program.Length == 0 || configuration.NamesGodot)
            {
                return await GodotLaunch.PlanAsync(configuration, scripts, scripts.Folder, null, null, System.Environment.ExpandEnvironmentVariables,
                    Passenger.App.Godot.GodotUserFolders.Into(variables, godotFolders), godot, null, headless, cancel, atHand);
            }
            return new LaunchPlan
            {
                Name = configuration.Name,
                Program = Executable(System.Environment.ExpandEnvironmentVariables(configuration.Program), scripts.Folder),
                Arguments = CommandLine.Split(System.Environment.ExpandEnvironmentVariables(configuration.Arguments)),
                WorkingDirectory = configuration.WorkingDirectory is { Length: > 0 } given
                    ? System.IO.Path.TrimEndingDirectorySeparator(PathNames.Canonical(System.IO.Path.Combine(scripts.Folder, System.Environment.ExpandEnvironmentVariables(given))))
                    : scripts.Folder,
                Environment = variables,
                Project = scripts.Path,
                Console = configuration.Console,
                Unseen = headless,
            };
        }
        ProjectModel project = projects.FirstOrDefault(p => PathNames.Same(p.Path, configuration.Project))
            ?? throw new LaunchException(LaunchWords.ProjectNotLoaded(configuration.Name, System.IO.Path.GetFileName(configuration.Project)));
        // The target chosen to run on decides the framework built: its platform's, unless the configuration names one of it.
        Devices.KeptTarget? device = Devices.DeviceTargets.PlatformsOf(project.TargetFrameworks).Count > 0 ? targets?.Invoke(project) : null;
        if (device is not null && Devices.DeviceTargets.FrameworkFor(project, device.Platform) is null)
        {
            device = null;
        }
        string? framework = device is not null && Devices.DeviceTargets.PlatformOf(configuration.Framework) != device.Platform && project.TargetFrameworks.Count > 1
            ? Devices.DeviceTargets.FrameworkFor(project, device.Platform)
            : FrameworkOf(configuration.Framework, project);
        Devices.TargetPlatform? platform = device?.Platform ?? Devices.DeviceTargets.PlatformOf(framework ?? project.RunFramework ?? string.Empty);
        if (device is null && configuration.Program.Length == 0 && platform is { } needing && Devices.DevicePlatforms.Of(needing).NeedsTarget)
        {
            throw new LaunchException(Refusals.NoRunTarget(project.Shown));
        }
        if (configuration.Program.Length == 0 && platform == Devices.TargetPlatform.MacCatalyst && !OperatingSystem.IsMacOS())
        {
            throw new LaunchException(LaunchWords.CannotRunHere(configuration.Name, Refusals.MacCatalystOnMacAlone));
        }
        // The project's own configuration, named for no platform, runs its platform's profile where the target is of that platform.
        if (platform is { } on && configuration is { LaunchProfile.Length: 0, Program.Length: 0 } && Devices.DeviceTargets.ProfileFor(LaunchProfile.Read(project), on) is { } tied)
        {
            configuration = configuration.TakingProfile(project, tied);
        }
        // Before its build: the program would build here (EnableWindowsTargeting) and then fail to start for want of WindowsDesktop.
        if (configuration.Program.Length == 0 && project.RunsOnlyOnWindows(framework) is { } windows)
        {
            throw new LaunchException(LaunchWords.CannotRunHere(configuration.Name, windows));
        }
        if (configuration.Program.Length == 0 && project.IsRunnable && project.LacksFormsPackage(framework))
        {
            throw new LaunchException(LaunchWords.CannotRunHere(configuration.Name, ProjectWords.FormsLacksPackage(FormsPackage.Id)));
        }
        HashSet<string> names = new([CarriedProperties.TargetPath, MSBuildNames.ProjectDir, MSBuildNames.RunWorkingDirectory, MSBuildNames.RunArguments, .. AppHosts.Properties],
            StringComparer.OrdinalIgnoreCase);
        names.UnionWith([MSBuildNames.PublishAot, MSBuildNames.PublishTrimmed]);
        if (project.GodotFolder is not null)
        {
            names.UnionWith([MSBuildNames.GodotSdkVersion, MSBuildNames.Configuration, MSBuildNames.TargetFramework]);
        }
        if (project.IsWeb)
        {
            names.UnionWith([MSBuildNames.ExtensionsPath, MSBuildNames.IntermediateOutputPath]);
        }
        foreach (string text in (string[])[configuration.Program, configuration.Arguments, configuration.WorkingDirectory, .. configuration.Environment.Values])
        {
            foreach (Match macro in Macro().Matches(text))
            {
                names.Add(macro.Groups[1].Value);
            }
        }
        IReadOnlyDictionary<string, string> properties = await EvaluateAsync(project, framework, names, workspace, cancel);
        // A project naming its one framework in TargetFrameworks evaluates as an outer build, which builds nothing itself.
        if (framework is null && project.TargetFrameworks is [{ } only] && !properties.ContainsKey(CarriedProperties.TargetPath))
        {
            framework = only;
            properties = await EvaluateAsync(project, framework, names, workspace, cancel);
        }
        string Expand(string text) => System.Environment.ExpandEnvironmentVariables(
            Macro().Replace(text, macro => properties.GetValueOrDefault(macro.Groups[1].Value, string.Empty)));
        // The configuration's own, its launch profile named as dotnet run names it.
        Dictionary<string, string> Variables()
        {
            Dictionary<string, string> set = configuration.Environment.ToDictionary(v => v.Key, v => Expand(v.Value));
            if (configuration.LaunchProfile.Length > 0 && !set.Keys.Any(k => string.Equals(k, LaunchProfile.NameVariable, StringComparison.OrdinalIgnoreCase)))
            {
                set[LaunchProfile.NameVariable] = configuration.LaunchProfile;
            }
            return Unnamed(set, headless);
        }

        string target = PathNames.Canonical(properties.GetValueOrDefault(CarriedProperties.TargetPath) is { Length: > 0 } path
            ? path
            : throw new LaunchException(LaunchWords.BuildsUnknown(project.Shown)));
        if ((configuration.Program.Length == 0 || configuration.NamesGodot) && project.GodotFolder is { } game)
        {
            if (properties.GetValueOrDefault(MSBuildNames.Configuration) is { Length: > 0 } builtAs && !builtAs.Equals(GodotLaunch.RunsConfiguration, StringComparison.OrdinalIgnoreCase))
            {
                throw new LaunchException(LaunchWords.GodotRunsOnly(configuration.Name, GodotLaunch.RunsConfiguration, project.Shown, builtAs));
            }
            return await GodotLaunch.PlanAsync(configuration, project, game, target, framework, Expand, Passenger.App.Godot.GodotUserFolders.Into(Variables(), godotFolders), godot,
                properties.GetValueOrDefault(MSBuildNames.GodotSdkVersion), headless, cancel, atHand,
                properties.GetValueOrDefault(MSBuildNames.TargetFramework) is { Length: > 0 } evaluated ? evaluated : null);
        }
        if (configuration.Program.Length == 0 && project.IsWebApplication)
        {
            WebServing serving = WebServing.OfProject(project);
            return IisExpress.Plan(configuration, ServedApp.Of(project.Name, project.Folder, serving), stateFolder, Expand, Variables(), headless) with
            {
                Project = project.Path,
                Framework = framework,
                RunsOn = framework ?? project.RunFramework,
                Build = configuration.BuildBeforeLaunch ? new BuildStep(project.Path, framework) : null,
                Built = target,
                Target = target,
            };
        }
        List<string> arguments = [.. CommandLine.Split(Expand(configuration.Arguments))];
        IReadOnlyList<string> ofProject = [];
        string program;
        string? built = null;
        int leading = 0;
        AppHost? host = null;
        string? underDotnet = null;
        EmulatedDotnet? emulated = null;
        if (configuration.Program is { Length: > 0 } named)
        {
            program = Executable(Expand(named), project.Folder);
        }
        else if (OtherProgram(properties, target) is ({ } command, { } given))
        {
            program = Executable(command, project.Folder);
            arguments.InsertRange(0, given);
            leading = given.Count;
            built = target;
        }
        else
        {
            ofProject = arguments.Count == 0 ? ProjectArguments(properties, target) : [];
            arguments.AddRange(ofProject);
            bool assembly = target.EndsWith(".dll", StringComparison.OrdinalIgnoreCase);
            (host, underDotnet) = assembly ? AppHosts.Of(properties, target) : (null, null);
            if (assembly && (host is { Emulated: System.Runtime.InteropServices.Architecture.X86 } || X86Programs.Builds(properties)))
            {
                // A 64-bit .NET loads no x86 assembly: Windows runs it on its x86 .NET, as its apphost or the x86 dotnet finds it.
                emulated = OperatingSystem.IsWindows() ? new EmulatedDotnet(X86Programs.Root(Variables()), System.Runtime.InteropServices.Architecture.X86) : throw new LaunchException(LaunchWords.CannotRunHere(configuration.Name, Refusals.X86OnWindowsAlone));
            }
            else if (assembly && AppHosts.NotHere(properties) is { } another)
            {
                throw new LaunchException(LaunchWords.CannotRunHere(configuration.Name, Refusals.BuiltForAnother(another.Built, another.Machine)));
            }
            else if (assembly && (host is { Emulated: System.Runtime.InteropServices.Architecture.X64 } || X64Programs.Builds(properties)))
            {
                emulated = new EmulatedDotnet(X64Programs.Root(Variables()), System.Runtime.InteropServices.Architecture.X64);
            }
            if (host is not null)
            {
                program = host.Program;
                built = target;
            }
            else if (assembly)
            {
                program = emulated is null ? Dotnet.Host(project.Folder) : System.IO.Path.Combine(emulated.Root, Dotnet.HostName);
                arguments.Insert(0, target);
                built = target;
                leading = 1;
            }
            else
            {
                program = built = target;
            }
        }
        string? folder = configuration.WorkingDirectory is { Length: > 0 } own ? Expand(own) : properties.GetValueOrDefault(MSBuildNames.RunWorkingDirectory);
        string working = folder is not null
            ? System.IO.Path.TrimEndingDirectorySeparator(PathNames.Canonical(System.IO.Path.Combine(project.Folder, folder)))
            : System.IO.Path.GetDirectoryName(target)!;
        Dictionary<string, string> environment = Variables();
        // The apphost takes its runtime from the .NET that builds it (an emulated one's from its processor's .NET) until its build says which it needs (OnItsRuntime), or the one the configuration names, over any the IDE inherited.
        string? rootVariable = null;
        if (host is not null && !environment.Keys.Any(k => k.Equals(host.RootVariable, StringComparison.OrdinalIgnoreCase)))
        {
            string? theirs = environment.Where(v => v.Key.Equals(RuntimeVariables.Root, StringComparison.OrdinalIgnoreCase)).Select(v => v.Value).FirstOrDefault();
            rootVariable = theirs is null ? host.RootVariable : null;
            environment[host.RootVariable] = emulated?.Root ?? theirs ?? Dotnet.Root(project.Folder);
        }
        string? other = DesktopPrograms.NamedProject(program, arguments, working) is { } runs && !PathNames.Same(runs, project.Path) && !PathNames.Same(runs, project.Folder) ? runs : null;
        if (SandboxedState(built ?? program, environment, stateFolder) is { } sandbox)
        {
            environment[StateStore.Variable] = sandbox;
        }
        LaunchPlan plan = new()
        {
            Name = configuration.Name,
            Program = program,
            ByAppHost = host is not null,
            LimitsHooks = Array.Exists([MSBuildNames.PublishAot, MSBuildNames.PublishTrimmed], name => "true".Equals(properties.GetValueOrDefault(name), StringComparison.OrdinalIgnoreCase)),
            AppHostRoot = host is null ? null : environment.First(v => v.Key.Equals(host.RootVariable, StringComparison.OrdinalIgnoreCase)).Value,
            RootVariable = rootVariable,
            Expected = ProgramRuntimes.Expected(properties.GetValueOrDefault(MSBuildNames.TargetFrameworkVersion), project.IsWeb),
            Emulated = emulated,
            Arguments = arguments,
            Leading = leading,
            ArgumentsOfProject = ofProject.Count > 0,
            WorkingDirectory = working,
            Environment = environment,
            Project = project.Path,
            InBrowser = [.. project.WithReferenced(projects).Where(p => p.RunsInBrowser).Select(p => p.Path)],
            Framework = framework,
            RunsOn = framework ?? project.RunFramework,
            Build = configuration.BuildBeforeLaunch ? new BuildStep(project.Path, framework) : null,
            Built = built,
            Target = target,
            DesktopProject = other is null ? DesktopPrograms.OfProject(project, projects) : DesktopPrograms.OfNamed(other, projects),
            NamedProject = other,
            Console = configuration.Console,
            BrowserUrl = configuration.LaunchBrowser && configuration.BrowserUrl.Length > 0 ? Expand(configuration.BrowserUrl) : null,
            Page = configuration.BrowserUrl.Length > 0 ? BrowserLaunch.Address(Expand(configuration.BrowserUrl)) : null,
            Web = WebOf(project, framework, properties, workspace, projects),
            Unseen = headless,
            Notes = underDotnet is null ? ProfilesPassedOver(configuration, project, environment)
                : [.. ProfilesPassedOver(configuration, project, environment), LaunchWords.RunsUnderDotnet(configuration.Name, System.IO.Path.GetFileName(target), underDotnet)],
            Device = device is { Kind: not Devices.TargetKind.ThisMachine } && configuration.Program.Length == 0 ? new Devices.DeviceLaunch(device, framework ?? project.RunFramework!) : null,
            MacCatalyst = platform == Devices.TargetPlatform.MacCatalyst && configuration.Program.Length == 0
                ? new Devices.MacCatalystLaunch(framework ?? project.RunFramework!) : null,
            Package = configuration.RunsPackage(projects)
                ? new WindowsPackageLaunch(WindowsPackageLayouts.RecipeOf(System.IO.Path.GetDirectoryName(target)!, System.IO.Path.GetFileNameWithoutExtension(target))) : null,
        };
        if (configuration.Program.Length > 0 || !project.IsFunctionsApp)
        {
            return plan;
        }
        // A Functions app runs as dotnet run runs it, by func, whose SDK names it only in a target no evaluation runs.
        string func = await BackgroundWork.Run(Aspire.FunctionsHost.Func, cancel) ?? throw new LaunchException(Refusals.NoFunc(project.Shown));
        return Aspire.FunctionsHost.Plan(plan, func, [.. plan.OwnArguments]);
    }

    /// <summary>What a run of a project's own program with no launch profile says where the project's profiles are all of
    /// kinds that don't run here (an IIS Express profile alone), as dotnet run warns it applies none: each profile passed
    /// over and why, and for a web app the environment it runs in, which such a profile would have named. One of the person's own
    /// naming such a profile, whose variables it holds, says that it runs without it.</summary>
    private static List<Words> ProfilesPassedOver(RunConfiguration configuration, ProjectModel project, IReadOnlyDictionary<string, string> environment)
    {
        if (configuration.WithoutProfile is { } without)
        {
            return [LaunchWords.NamedRunsWithoutProfile(Words.Verbatim(configuration.Name), without)];
        }
        if (configuration.LaunchProfile.Length > 0 || configuration.Program.Length > 0)
        {
            return [];
        }
        IReadOnlyList<LaunchProfile> profiles = LaunchProfile.Read(project);
        if (profiles.Any(p => p.Unsupported is null && !p.RunsInContainer))
        {
            return [];
        }
        Words settings = Words.Verbatim(LaunchProfile.SettingsShown(project.Path));
        List<Words> notes = [.. profiles.Where(p => p.Unsupported is not null)
            .Select(p => LaunchWords.ProfilePassedOver(configuration.Name, Words.Verbatim(p.Name), settings, p.Unsupported!))];
        if (notes.Count > 0 && project.IsWeb)
        {
            (string name, RunEnvironmentFrom from) = AspNetCoreVariables.RunEnvironment(environment.GetValueOrDefault, ConfigurationFiles.HostDefault);
            string named = from switch
            {
                RunEnvironmentFrom.Run => "run",
                RunEnvironmentFrom.Passenger => "passenger",
                _ => "default",
            };
            notes.Add(LaunchWords.RunsInEnvironment(from: named, name: configuration.Name, environment: Words.Verbatim(name)));
        }
        return notes;
    }

    /// <summary>A configuration's variables, on Linux with no display in them where nobody is to see what they start.</summary>
    private static Dictionary<string, string> Unnamed(Dictionary<string, string> variables, bool unseen)
    {
        if (unseen && OperatingSystem.IsLinux())
        {
            NoDisplay.Over(variables);
        }
        return variables;
    }

    /// <summary>A web project's build as its evaluation says it; null for another, or one whose evaluation says too little.</summary>
    private static WebBuild? WebOf(ProjectModel project, string? framework, IReadOnlyDictionary<string, string> properties, WorkspaceModel? workspace,
        IReadOnlyList<ProjectModel> projects)
    {
        if (!project.IsWeb || properties.GetValueOrDefault(MSBuildNames.ExtensionsPath) is not { Length: > 0 } sdk
            || properties.GetValueOrDefault(MSBuildNames.IntermediateOutputPath) is not { Length: > 0 } intermediate)
        {
            return null;
        }
        Dictionary<string, string> globals = ProjectModels.Properties(workspace, project);
        if (framework is not null)
        {
            globals[MSBuildNames.TargetFramework] = framework;
        }
        // MSBuild writes its default folders with backslashes, which only Windows takes for separators.
        string folder = System.IO.Path.DirectorySeparatorChar == '\\' ? intermediate : intermediate.Replace('\\', System.IO.Path.DirectorySeparatorChar);
        return new WebBuild(System.IO.Path.TrimEndingDirectorySeparator(sdk), PathNames.Canonical(System.IO.Path.Combine(project.Folder, folder)), globals)
        {
            Referenced = LaunchedFrameworks.Referenced(project, framework ?? project.RunFramework, projects),
        };
    }

    /// <summary>Why a container configuration has no plan of this machine's: Run, Debug and Profile bring its containers up.</summary>
    public static Words InContainers(string name) => LaunchWords.InContainers(name);

    /// <summary>Why a multi-project configuration has no one plan: Run and Debug start each of its projects, and Profile records
    /// one program, which a project's own configuration starts.</summary>
    public static Words SeveralProjects(string name) => LaunchWords.SeveralProjects(name);

    /// <summary>The state folder a Passenger launched from this one is given: sandbox/ in this one's, so the two never share
    /// settings, recent solutions, a folder's editors and breakpoints, the log or agents' sockets, and the one debugged
    /// starts on Passenger's defaults (no MCP server, no Discord). Null for any other program, or when the configuration names
    /// a state folder itself.</summary>
    private static string? SandboxedState(string launched, IReadOnlyDictionary<string, string> environment, string stateFolder) =>
        string.Equals(System.IO.Path.GetFileNameWithoutExtension(launched), typeof(LaunchPlan).Assembly.GetName().Name, StringComparison.OrdinalIgnoreCase)
        && !environment.Keys.Any(k => string.Equals(k, StateStore.Variable, StringComparison.OrdinalIgnoreCase))
            ? System.IO.Path.Combine(stateFolder, "sandbox")
            : null;

    /// <summary>The program's arguments dotnet run gives it from the project's evaluation: its RunArguments, after the SDK's
    /// own <c>exec "assembly"</c> when the project runs under dotnet; none when its RunCommand starts another program
    /// (<see cref="OtherProgram"/>), whose arguments they are.</summary>
    private static IReadOnlyList<string> ProjectArguments(IReadOnlyDictionary<string, string> properties, string target)
    {
        IReadOnlyList<string> given = CommandLine.Split(properties.GetValueOrDefault(MSBuildNames.RunArguments));
        string command = properties.GetValueOrDefault(MSBuildNames.RunCommand) ?? string.Empty;
        if (DesktopPrograms.IsDotnet(command))
        {
            return given is ["exec", { } assembly, ..] && PathNames.Same(PathNames.Canonical(assembly), target) ? [.. given.Skip(2)] : [];
        }
        return AppHosts.Is(command, target) ? given : [];
    }

    /// <summary>The program dotnet run starts in place of the project's own, with the RunArguments it is given: what the
    /// project's RunCommand names, or another assembly it has <c>dotnet</c> run (a Blazor WebAssembly app's development
    /// server, which serves the app to the browser); null when it runs the project's assembly or its apphost.</summary>
    private static (string Command, IReadOnlyList<string> Arguments)? OtherProgram(IReadOnlyDictionary<string, string> properties, string target)
    {
        string command = properties.GetValueOrDefault(MSBuildNames.RunCommand) ?? string.Empty;
        IReadOnlyList<string> given = CommandLine.Split(properties.GetValueOrDefault(MSBuildNames.RunArguments));
        if (DesktopPrograms.IsDotnet(command))
        {
            IReadOnlyList<string> run = given is ["exec", ..] ? [.. given.Skip(1)] : given;
            return run is [{ } assembly, ..] && assembly.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) && !PathNames.Same(PathNames.Canonical(assembly), target)
                ? (command, given) : null;
        }
        return command.Length > 0 && !AppHosts.Is(command, target) ? (command, given) : null;
    }

    /// <summary>A program a configuration names: the .NET command line by name is the one the IDE builds with, a path is
    /// the project folder's when relative, and a bare name is looked for on the PATH as a shell would.</summary>
    private static string Executable(string named, string projectFolder)
    {
        if (named is "dotnet" or "dotnet.exe")
        {
            return Dotnet.Host(projectFolder);
        }
        if (named.IndexOfAny(['/', '\\']) >= 0 || System.IO.Path.IsPathRooted(named))
        {
            return PathNames.Canonical(System.IO.Path.Combine(projectFolder, named));
        }
        return Programs.Command(named) ?? named;
    }

    /// <summary>The framework a project runs for: the one <paramref name="chosen"/> names, else the one it runs of its
    /// several (<see cref="ProjectModel.RunFramework"/>); null for a project of one.</summary>
    internal static string? FrameworkOf(string chosen, ProjectModel project) =>
        chosen.Length > 0 ? chosen : project.TargetFrameworks.Count > 1 ? project.RunFramework : null;

    /// <summary>The properties MSBuild evaluates for the project (with its framework when it has several), with the global
    /// properties a build of it is given (<see cref="ProjectModels.Properties(WorkspaceModel, ProjectModel)"/>), asked of
    /// the warm project host; given a target, as they stand once it has run (the SDK's ComputeContainerBaseImage for
    /// ContainerBaseImage), which the host does not run, so dotnet msbuild does, and as evaluated when it does not run (a
    /// project not restored yet). A property with no value is left out.</summary>
    internal static async Task<IReadOnlyDictionary<string, string>> EvaluateAsync(ProjectModel project, string? framework, IReadOnlyCollection<string> names,
        WorkspaceModel? workspace, CancellationToken cancel, string? target = null)
    {
        Dictionary<string, string> globals = ProjectModels.Properties(workspace, project);
        if (framework is not null)
        {
            globals[MSBuildNames.TargetFramework] = framework;
        }
        if (target is not null)
        {
            return await AfterTargetAsync(project, framework, names, globals, target, cancel) ?? await EvaluateAsync(project, framework, names, workspace, cancel);
        }
        PropertiesAnswer answer;
        try
        {
            // The SDK the project's folder picks, as dotnet msbuild run there would load: the host for it, warm already.
            ProjectHost host = await ProjectHosts.ForAsync(project.Folder, cancel);
            answer = await host.PropertiesAsync(project.Path, globals, [.. names], cancel);
        }
        catch (ProjectHostFailed failed)
        {
            throw new LaunchException(LaunchWords.BuildsUnknownBecause(project.Shown, failed.Why));
        }
        return answer.Problem is { } problem
            ? throw new LaunchException(LaunchWords.BuildsUnknownBecause(project.Shown, problem))
            : new Dictionary<string, string>(answer.Values, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The properties as they stand once a target has run, asked of MSBuild; null when it did not run.</summary>
    private static async Task<IReadOnlyDictionary<string, string>?> AfterTargetAsync(ProjectModel project, string? framework, IReadOnlyCollection<string> names,
        IReadOnlyDictionary<string, string> globals, string target, CancellationToken cancel)
    {
        MSBuildAnswer answer = await MSBuildQuestions.AskAsync(project.Path, framework, globals, new MSBuildQuestion([target]) { Properties = [.. names] }, cancel);
        return answer.Succeeded && answer.Answered ? answer.Properties : null;
    }

    /// <summary>An MSBuild property named in a launch profile's value, <c>$(TargetDir)</c>.</summary>
    [GeneratedRegex(@"\$\(([A-Za-z_][A-Za-z0-9_.-]*)\)")]
    private static partial Regex Macro();
}
