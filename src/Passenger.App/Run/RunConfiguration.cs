using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Passenger.App.Aspire;
using Passenger.App.State;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Run;

/// <summary>Where a run's program reads and writes: the Run or Debug window's console, or a tab of the Terminal window,
/// which gives it a real terminal (<see cref="TerminalRun"/>). Profile keeps to the Run window's console either
/// way.</summary>
public enum ConsoleKind
{
    Internal,
    Terminal,
}

/// <summary>What a run configuration launches: a .NET project on this machine, a Compose application, one project's
/// Dockerfile, or a project as the .NET SDK makes its container (<c>EnableSdkContainerSupport</c>), each container kind
/// run by the person's engine from Passenger's own build of its .NET services (<see cref="Containers.ContainerRun"/>); or
/// a run of several parts on this machine together (<see cref="RunPart"/>), kept in Visual Studio's multi-project launch
/// profile beside the solution where it can hold them (<see cref="SolutionLaunch"/>), else in the folder's
/// <see cref="RunsFile"/>; or a Node package's script, run with its package manager (<see cref="NodeProjects"/>); or a
/// shell's script, a file or typed in place (<see cref="ShellCommands"/>).</summary>
public enum RunKind
{
    Project,
    Compose,
    Dockerfile,
    SdkContainer,
    Projects,
    Script,
    Shell,
}

/// <summary>What a Compose configuration does with one .NET service: run it, debug it, or leave it unstarted.</summary>
public enum ServiceStart
{
    Run,
    Debug,
    DontStart,
}

/// <summary>How a container configuration's .NET services run: fast, in their image's runtime stage with Passenger's host
/// build mounted in (a code change needs no image rebuild), or from the images Compose builds, as deployed.</summary>
public enum ContainerMode
{
    Fast,
    Images,
}

/// <summary>Something Run, Debug and Profile launch: a project (its framework, or the first), the program's arguments,
/// environment and working directory, whether the project is built first, the console, and the browser a web project
/// opens; or containers (<see cref="Kind"/>): a Compose application's files, profiles and services, a Dockerfile, or an
/// SDK container project. Data alone: <see cref="LaunchPlan.ResolveAsync"/> and <see cref="Containers.ContainerRun"/>
/// work out what it launches. The folder's own are kept with its state; the generated ones come from its executable
/// projects, their launch profiles and its container files.</summary>
public sealed record RunConfiguration
{
    public string Name { get; init; } = string.Empty;

    /// <summary>What it launches: a project here, or containers.</summary>
    public RunKind Kind { get; init; }

    /// <summary>The project's file: a canonical path in the window, relative to the open folder in the store. A script's
    /// is its package's package.json.</summary>
    [KeptPath]
    public string Project { get; init; } = string.Empty;

    /// <summary>For a Node package's, the script of its package.json it runs.</summary>
    public string Script { get; init; } = string.Empty;

    /// <summary>For a shell command's, the script file it runs: a canonical path in the window, relative to the open folder in
    /// the store.</summary>
    [KeptPath]
    public string ScriptFile { get; init; } = string.Empty;

    /// <summary>For a shell command's, the commands typed in place, a line each, which it runs rather than a file where
    /// <see cref="TypedInPlace"/> says.</summary>
    public string Commands { get; init; } = string.Empty;

    /// <summary>For a shell command's, whether it runs its commands typed in place rather than its script file.</summary>
    public bool TypedInPlace { get; init; }

    /// <summary>For a shell command's, the shell that runs it as a command line, by its path or its name on the PATH; empty for
    /// the one its script's first line or extension names, else the system's (<see cref="ShellScripts"/>).</summary>
    [KeptPath]
    public string Shell { get; init; } = string.Empty;

    /// <summary>The configurations run before its program starts, by their names, each once the one before it has ended with exit
    /// code 0 (<see cref="RunSteps"/>).</summary>
    public List<string> Before { get; init; } = [];

    /// <summary>The configurations run once its program has ended, by their names, one after another.</summary>
    public List<string> After { get; init; } = [];

    /// <summary>Whether it runs others before or after its program.</summary>
    [JsonIgnore]
    public bool HasSteps => Before.Count > 0 || After.Count > 0;

    /// <summary>Whether it runs one program on this machine that may end by itself, as one run before or after another must:
    /// no containers, AppHost, several parts, nor an engine's or a web server's.</summary>
    [JsonIgnore]
    public bool IsOneProgram => !IsContainer && !IsMultiple && !Aspire && !GodotEditor && !PlaysInEditor && !WebSite;

    /// <summary>Whether Passenger coordinates this AppHost and its project resources.</summary>
    public bool Aspire { get; init; }

    /// <summary>Additional AppHosts started and stopped with this Aspire configuration.</summary>
    [KeptPath]
    public IReadOnlyList<string> LinkedAppHosts { get; init; } = [];

    /// <summary>Whether it runs its project's program as a Windows app package, registered from the build's layout and
    /// started by Windows (an MSIX package launch profile's, <see cref="WindowsPackages"/>).</summary>
    public bool Packaged { get; init; }

    /// <summary>For a Godot project's (one Godot.NET.Sdk builds, with its project.godot), whether it starts Godot's editor
    /// on the project rather than its game; either runs on the Godot found (<see cref="GodotLaunch"/>) unless it names a
    /// program of its own.</summary>
    public bool GodotEditor { get; init; }

    /// <summary>For a Godot project's game, whether Godot's editor open on the project plays it, as its own Play does, rather
    /// than Passenger starting it: through Passenger's addon there where it is installed, else through the editor's IDE
    /// messaging (<see cref="MainWindow"/>'s Run in Godot Editor).</summary>
    public bool GodotInEditor { get; init; }

    /// <summary>For a Unity project's (its folder as <see cref="Project"/>), the Unity Editor open on the project plays it, as
    /// its own Play does: Run plays, Debug attaches the debugger to the editor and plays, Stop stops (<see cref="MainWindow"/>'s
    /// Play in Unity Editor). Nothing is built, as the editor compiles the project's code itself.</summary>
    public bool UnityEditor { get; init; }

    /// <summary>For a Unity project's (its folder as <see cref="Project"/>), its player for this machine, which the project's
    /// editor builds before each start (<see cref="UnityLaunch"/>), then started, its log in the Run window, as any program is.</summary>
    public bool UnityPlayer { get; init; }

    /// <summary>For a web site of no project file (its folder as <see cref="Project"/>), which IIS Express serves as it stands,
    /// its pages compiled as they are asked for (<see cref="Passenger.Workspace.WebSite"/>).</summary>
    public bool WebSite { get; init; }

    /// <summary>Whether it is a Unity project's, its editor's or its player's, which needs no .NET SDK: Unity compiles.</summary>
    [JsonIgnore]
    public bool Unity => UnityEditor || UnityPlayer;

    /// <summary>Whether an engine's editor open on the project plays it, Godot's or Unity's, rather than Passenger starting it.</summary>
    [JsonIgnore]
    public bool PlaysInEditor => GodotInEditor || UnityEditor;

    /// <summary>For a Godot project's game, whether it draws in Passenger's Game window rather than a window of its own, its
    /// window held over the window's place as Godot's editor holds a game it embeds (<see cref="Godot.GameWindows"/>); a
    /// system or game that cannot runs it in its own, saying why.</summary>
    public bool GodotInPane { get; init; }

    /// <summary>For a Godot project's game, the scene it starts in: its project.godot's main scene (null), the scene open in the
    /// editor as it starts (<see cref="CurrentScene"/>: a scene, or one a script open runs in), or a scene's res:// path.</summary>
    public string? GodotScene { get; init; }

    /// <summary>What <see cref="GodotScene"/> is for the scene open in the editor.</summary>
    public const string CurrentScene = "current";

    /// <summary>For a Godot project's game, how many copies of it a launch starts side by side (a server and its clients),
    /// each a run of its own (<see cref="GameCopies"/>); one for one game.</summary>
    public int GodotCopies { get; init; } = 1;

    /// <summary>Each copy's own arguments after the configuration's, by its place from the first: a copy past them has none.</summary>
    public List<string> CopyArguments { get; init; } = [];

    /// <summary>The target framework run, for a project with several; empty for the first.</summary>
    public string Framework { get; init; } = string.Empty;

    /// <summary>The launch profile its values came from, if one did.</summary>
    public string LaunchProfile { get; init; } = string.Empty;

    /// <summary>A program run in place of the project's own (an <c>Executable</c> profile's); empty for the project's.
    /// MSBuild's <c>$(Property)</c> and the environment's <c>%NAME%</c> are expanded, as below.</summary>
    [KeptPath]
    public string Program { get; init; } = string.Empty;

    /// <summary>The program's arguments as one command line; empty for the project's RunArguments, if it has any.</summary>
    public string Arguments { get; init; } = string.Empty;

    public Dictionary<string, string> Environment { get; init; } = [];

    /// <summary>Where the program runs, relative to the project's folder; empty for the project's RunWorkingDirectory, else
    /// its output folder.</summary>
    [KeptPath]
    public string WorkingDirectory { get; init; } = string.Empty;

    /// <summary>Where dotnet run runs a program: the project's RunWorkingDirectory, which when empty leaves the project's own
    /// folder. A file-based program's working folder, and what a launch profile naming none is written as.</summary>
    public const string DotnetRunFolder = $"$({MSBuildNames.RunWorkingDirectory})";

    /// <summary>The working folder of one made for a project, or from a launch profile that names none: a file-based
    /// program's beside its file, as what it builds lies out of sight; any other's empty, for the project's
    /// RunWorkingDirectory (a web or worker project's own folder), else its output folder.</summary>
    public static string WorkingFolderOf(ProjectModel project) => project.IsProgram ? DotnetRunFolder : string.Empty;

    public bool BuildBeforeLaunch { get; init; } = true;

    /// <summary>The build configuration and platform its run builds, evaluates and starts as, by its key (Release|Any CPU,
    /// <see cref="Passenger.Workspace.BuildConfiguration.Key"/>), in place of the folder's choice; empty for the folder's
    /// (<see cref="ProjectSession.WorkspaceOfAsync"/>).</summary>
    public string BuildConfiguration { get; init; } = string.Empty;

    public ConsoleKind Console { get; init; }

    /// <summary>Whether the browser opens at <see cref="BrowserUrl"/> once the program listens there, as a launch profile's
    /// <c>launchBrowser</c> asks.</summary>
    public bool LaunchBrowser { get; init; }

    /// <summary>Where the browser opens: a profile's <c>launchUrl</c> against its first <c>applicationUrl</c>; for containers
    /// Visual Studio's <c>{Scheme}://{ServiceHost}:{ServicePort}</c> filled from the published port.</summary>
    public string BrowserUrl { get; init; } = string.Empty;

    /// <summary>The browser its page opens in, and Debug drives to debug a Blazor app's WebAssembly half, as a command line
    /// naming a program and its arguments, in place of Settings' (<see cref="PageBrowsers"/>): the person's alone, kept with
    /// the folder and never written to a launch profile; empty for Settings'.</summary>
    public string Browser { get; init; } = string.Empty;

    /// <summary>A Compose configuration's files, the first the base and the rest its overrides, as <c>-f</c> gives them:
    /// canonical paths in the window, relative to the open folder in the store.</summary>
    [KeptPath]
    public List<string> ComposeFiles { get; init; } = [];

    /// <summary>The env files Compose reads for its variables (<c>--env-file</c>); none for the .env beside the first file.</summary>
    [KeptPath]
    public List<string> EnvFiles { get; init; } = [];

    /// <summary>The Compose profiles turned on (<c>--profile</c>).</summary>
    public List<string> Profiles { get; init; } = [];

    /// <summary>The services started, with what they depend on; none for every service the profiles turn on.</summary>
    public List<string> Services { get; init; } = [];

    /// <summary>What each .NET service does by its name (Run when unnamed): run, debug or stay unstarted.</summary>
    public Dictionary<string, ServiceStart> ServiceActions { get; init; } = [];

    /// <summary>The project a service runs where its Dockerfile does not say (no <c>ENTRYPOINT ["dotnet", "X.dll"]</c> nor
    /// <c>dotnet publish X.csproj</c>): the person's choice, kept, by the service's name (canonical in the window).</summary>
    [KeptPath(Values = true)]
    public Dictionary<string, string> ServiceProjects { get; init; } = [];

    /// <summary>Fast (Passenger's build mounted into the runtime stage), or the images Compose builds.</summary>
    public ContainerMode Mode { get; init; }

    /// <summary>Whether Stop leaves the services that are not .NET's (a database, a cache) running for the next run; they
    /// still go with the folder and the IDE.</summary>
    public bool KeepBackingServices { get; init; }

    /// <summary>Whether a container run collects its .NET services' logs and traces, or a project run its program's (an AppHost's
    /// has a dashboard of its own): Aspire's dashboard run beside them, which they are told to send OpenTelemetry to. Off unless
    /// chosen, since its image is pulled the first time.</summary>
    public bool Telemetry { get; init; }

    /// <summary>The service whose published port fills the browser's <c>{ServicePort}</c>: Visual Studio's
    /// composeLaunchServiceName; the first .NET service when none is named.</summary>
    public string LaunchService { get; init; } = string.Empty;

    /// <summary>A Dockerfile configuration's Dockerfile (canonical in the window, relative in the store); empty for the
    /// project's <c>DockerfileFile</c>, else its own beside it.</summary>
    [KeptPath]
    public string Dockerfile { get; init; } = string.Empty;

    /// <summary>A Dockerfile configuration's build context (canonical in the window, relative in the store); empty for the
    /// project's <c>DockerfileContext</c>, else the solution's folder.</summary>
    [KeptPath]
    public string Context { get; init; } = string.Empty;

    /// <summary>A Dockerfile configuration's build arguments as one command line of <c>NAME=value</c> words.</summary>
    public string BuildArguments { get; init; } = string.Empty;

    /// <summary>A container configuration's <c>docker run</c> words for its container (<c>-p</c>, <c>-e</c>, <c>--env-file</c>,
    /// <c>-v</c>), as a launch profile's DockerfileRunArguments or containerRunArguments give them.</summary>
    public string RunArguments { get; init; } = string.Empty;

    /// <summary>A run of several parts' parts in the order they start, each with what Run and Debug do with it.</summary>
    public List<RunPart> Starts { get; init; } = [];

    /// <summary>For a run of several parts, whether the team shares it (in the solution's <c>.slnLaunch</c>, else the folder's
    /// <see cref="RunsFile"/>), rather than the person keeping it (in <c>.slnLaunch.user</c>, else with their own
    /// configurations).</summary>
    public bool Shared { get; init; } = true;

    /// <summary>For a run of several parts, the profile as Visual Studio's file held it when read, which a change is written
    /// over; null for one not read from it.</summary>
    [JsonIgnore]
    public SolutionLaunchProfile? Launch { get; init; }

    /// <summary>For a run of several parts, it as the folder's <see cref="RunsFile"/> held it when read; null for one not read
    /// from it.</summary>
    [JsonIgnore]
    public RunsFileRun? RunRead { get; init; }

    /// <summary>For a run of several parts, whether Visual Studio's <c>.slnLaunch</c> can hold it, beside a solution: each part
    /// a .NET project with nothing of its own but its action and launch profile (<see cref="RunPart.FitsSolutionLaunch"/>), and
    /// nothing run before or after them.</summary>
    public bool FitsSolutionLaunch(string? solution) => solution is not null && !HasSteps && Starts.All(s => s.FitsSolutionLaunch);

    /// <summary>Whether it runs containers rather than programs on this machine.</summary>
    [JsonIgnore]
    public bool IsContainer => Kind is RunKind.Compose or RunKind.Dockerfile or RunKind.SdkContainer;

    /// <summary>Whether it runs a Node package's script, which Run alone starts: nothing is built, debugged or profiled.</summary>
    [JsonIgnore]
    public bool IsScript => Kind == RunKind.Script;

    /// <summary>Whether it runs a shell's script, which Run alone starts as it does a package's.</summary>
    [JsonIgnore]
    public bool IsShell => Kind == RunKind.Shell;

    /// <summary>Whether it is a shell command that names nothing to run.</summary>
    [JsonIgnore]
    public bool RunsNoShellCommand => IsShell && string.IsNullOrWhiteSpace(TypedInPlace ? Commands : ScriptFile);

    /// <summary>Why Debug and Profile take no start of it, whatever its projects: it runs a script, a package's or a shell's,
    /// which Run alone starts; null for any other.</summary>
    [JsonIgnore]
    public Words? OnlyRuns => IsScript ? Refusals.ScriptOnlyRuns(Name) : IsShell ? Refusals.ShellOnlyRuns(Name) : null;

    /// <summary>Whether it is a script a package of the folder's names, made from its package.json.</summary>
    [JsonIgnore]
    public bool IsPackageScript => IsScript && Generated;

    /// <summary>Whether it is a run of several parts started together.</summary>
    [JsonIgnore]
    public bool IsMultiple => Kind == RunKind.Projects;

    /// <summary>Made from the folder's projects and container files rather than by the person: changed in place, its
    /// changes kept with the folder over what its source makes (<see cref="Source"/>), or copied to be the person's own.</summary>
    [JsonIgnore]
    public bool Generated { get; init; }

    /// <summary>For a generated one the person changed in place, the configuration its source makes now, which every field
    /// they left alone follows (<see cref="ConfigurationEdit"/>); null for one unchanged and for the person's own.</summary>
    [JsonIgnore]
    public RunConfiguration? Source { get; init; }

    /// <summary>Where a generated container configuration came from, in words (a .dcproj, a compose file, a Dockerfile).</summary>
    [JsonIgnore]
    public Words? Origin { get; init; }

    /// <summary>For a generated one, the package its program draws for a terminal with (<see cref="DrawingPackage"/>), which
    /// runs it in the terminal unless the person says otherwise; null for one that draws none.</summary>
    [JsonIgnore]
    public string? DrawsWith { get; init; }

    /// <summary>Why it cannot launch here (a launch profile of a kind Passenger does not run), or null.</summary>
    [JsonIgnore]
    public Words? Unsupported { get; init; }

    /// <summary>For one of the person's own, why the launch profile it names cannot run here, without which it runs its
    /// project itself (<see cref="RunConfigurations.Told"/>); null where it can, or where it names none.</summary>
    [JsonIgnore]
    public Words? WithoutProfile { get; init; }

    /// <summary>Whether it runs a Godot project's game or editor on Godot among these projects (<see cref="GodotLaunch"/>):
    /// one of a project Godot.NET.Sdk builds that names no program of its own, or names Godot as a launch profile does
    /// (<see cref="NamesGodot"/>).</summary>
    public bool RunsGodot(IEnumerable<ProjectModel> projects) =>
        Kind == RunKind.Project && (Program.Length == 0 || NamesGodot) && (RunsScriptGame || projects.FirstOrDefault(p => Core.PathNames.Same(p.Path, Project))?.GodotFolder is not null);

    /// <summary>Whether it runs an Azure Functions app among these projects, which func runs (<see cref="Aspire.FunctionsHost"/>):
    /// one of a Functions project that names no program of its own.</summary>
    public bool RunsFunctions(IEnumerable<ProjectModel> projects) =>
        Kind == RunKind.Project && Program.Length == 0 && projects.FirstOrDefault(p => Core.PathNames.Same(p.Path, Project))?.IsFunctionsApp == true;

    /// <summary>Whether the program it names is Godot (%GODOT%, a path to a Godot executable: <see cref="GodotExecutables.NamesGodot"/>),
    /// which for a Godot project's runs its game as one naming no program does, on the Godot Settings names or the one found.</summary>
    [JsonIgnore]
    public bool NamesGodot => Program.Length > 0 && GodotExecutables.NamesGodot(Program, OperatingSystem.IsWindows());

    /// <summary>Whether it runs its project's program as a Windows app package: an MSIX package profile's does, another
    /// profile's runs the program as it is named, and one of no profile as its build packages it
    /// (<see cref="ProjectModel.IsPackagedWindowsApp"/>).</summary>
    public bool RunsPackage(IEnumerable<ProjectModel> projects) => OperatingSystem.IsWindows() && Kind == RunKind.Project && Program.Length == 0
        && (Packaged || LaunchProfile.Length == 0 && projects.FirstOrDefault(p => PathNames.Same(p.Path, Project)) is { IsPackagedWindowsApp: true });

    /// <summary>Whether it runs its project's own program among these projects: it names none, or Godot for a Godot project's game.</summary>
    public bool NamesNoOtherProgram(IEnumerable<ProjectModel> projects) => Program.Length == 0 || RunsGodot(projects);

    /// <summary>Whether it runs a Godot project of GDScript alone, its project.godot its project (<see cref="ProjectModel.IsScriptGame"/>):
    /// no C# project is built or debugged for it.</summary>
    [JsonIgnore]
    public bool RunsScriptGame => Kind == RunKind.Project && Path.GetFileName(Project) == GodotProject.FileName;

    /// <summary>Why it cannot launch here among these projects: its launch profile's kind, or, when it runs its project's
    /// own program, a project that runs only on Windows (WPF, Windows Forms) elsewhere; null when it can.</summary>
    public Words? WhyNotHere(IEnumerable<ProjectModel> projects) => Unsupported
        ?? (IsMultiple ? WhyNotStarted(projects) : null)
        ?? (IsScript && Script.Length == 0 ? LaunchWords.NamesNoScript : null)
        ?? (RunsNoShellCommand ? LaunchWords.NamesNoShellCommand : null)
        ?? (!IsContainer && Aspire && Path.GetExtension(Project).Equals(".cs", StringComparison.OrdinalIgnoreCase)
            ? AspireAppHosts.SingleFileWhyNot(Project, projects.Select(project => project.Path)) : null)
        ?? (WebSite && Program.Length == 0 && !OperatingSystem.IsWindows() ? ProjectWords.NetFrameworkOnWindowsAlone(SiteFramework) : null)
        ?? (!IsContainer && Program.Length == 0 && projects.FirstOrDefault(p => Core.PathNames.Same(p.Path, Project)) is { } project ? project.RunsOnlyOnWindows(Framework) : null);

    /// <summary>Why the debugger takes no start of it among these projects: its project's program runs on .NET Framework,
    /// off Windows; null where it does, and for what runs no project's own program.</summary>
    public Words? NotDebugged(IEnumerable<ProjectModel> projects) => NetFramework(projects) is { } framework ? Refusals.NetFrameworkUndebugged(Name, framework) : null;

    /// <summary>Whether its project's own program runs on .NET Framework among these projects, which Run with Hot Reload takes no start
    /// of.</summary>
    public bool OnNetFramework(IEnumerable<ProjectModel> projects) => NetFramework(projects) is not null;

    /// <summary>Why Hot Reload takes no edits of its program, as Run starts it: .NET Framework can't be held at its start for the
    /// debugger, so it takes them only as Debug starts it; null for any other.</summary>
    public Words? ReloadedDebugged(IEnumerable<ProjectModel> projects) => NetFramework(projects) is { } framework
        ? Refusals.NetFrameworkUndebugged(Name, framework) ?? Refusals.NetFrameworkReloadsDebugged(name: Name, framework: framework) : null;

    /// <summary>The .NET Framework its project's own program runs on; null for one on .NET, and for what runs none.</summary>
    private string? NetFramework(IEnumerable<ProjectModel> projects) => WebSite && Program.Length == 0 ? SiteFramework : OwnProgramOf(projects)?.NetFrameworkOf(Framework);

    /// <summary>The .NET Framework a web site's pages are compiled for, 4's where its Web.config is gone.</summary>
    private string SiteFramework => Passenger.Workspace.WebSite.FrameworkIn(Project) ?? "net40";

    /// <summary>The framework it starts its project's own program on, where the project targets several: the one it names, else
    /// the one the project runs (<see cref="ProjectModel.RunFramework"/>); null for a project of one, one whose run target
    /// chooses its framework, and what runs no project's own program.</summary>
    public string? StartsOn(IEnumerable<ProjectModel> projects) =>
        OwnProgramOf(projects) is { TargetFrameworks.Count: > 1 } project && Devices.DeviceTargets.PlatformsOf(project.TargetFrameworks).Count == 0
            ? Framework.Length > 0 ? Framework : project.RunFramework : null;

    /// <summary>The build configuration (Debug) a start of it builds its project's own program as in a workspace: the one it
    /// names, else the folder's, as its solution maps the project; null where it builds no program of its project's.</summary>
    public string? BuildsAs(WorkspaceModel workspace) => !BuildBeforeLaunch || OwnProgramOf(workspace.Projects) is not { } project ? null
        : Passenger.Workspace.BuildConfiguration.Of(BuildConfiguration)?.Configuration
            ?? workspace.BuildPropertiesOf(project.Path).GetValueOrDefault(MSBuildNames.Configuration, BuildConfigurations.GivenNone.Configuration);

    /// <summary>It building its project's own program as Release where it builds it as another and Release is offered for the
    /// same platform, for a Profile of the optimized build; null where there is none to build, a Godot game's among them,
    /// which Godot runs as Debug alone.</summary>
    public RunConfiguration? AsRelease(WorkspaceModel workspace, Workspace.BuildConfigurationChoices choices)
    {
        if (Aspire || OwnProgramOf(workspace.Projects) is not { GodotFolder: null } || BuildsAs(workspace) is null)
        {
            return null;
        }
        Passenger.Workspace.BuildConfiguration? now = Passenger.Workspace.BuildConfiguration.Of(BuildConfiguration) ?? choices.Chosen;
        return now is not null && choices.Offered.FirstOrDefault(o => o.Is(now with { Configuration = BuildConfigurations.Release })) is { } release && !release.Is(now)
            ? this with { BuildConfiguration = release.Key } : null;
    }

    /// <summary>The project among these whose own program it runs; null for what runs none.</summary>
    private ProjectModel? OwnProgramOf(IEnumerable<ProjectModel> projects) => Kind == RunKind.Project && !IsMultiple && !IsScript && !IsContainer && Program.Length == 0
        ? projects.FirstOrDefault(p => Core.PathNames.Same(p.Path, Project)) : null;

    /// <summary>Why a run of several parts cannot start here among these projects: it starts none, or a part it starts cannot
    /// be read, or is a .NET project that is not loaded, runs only on Windows, is an AppHost, or takes an action Passenger
    /// does not know; null when it can.</summary>
    private Words? WhyNotStarted(IEnumerable<ProjectModel> projects)
    {
        List<RunPart> starting = [.. Starts.Where(s => s.Action != ProjectLaunchAction.None)];
        if (starting.Count == 0)
        {
            return LaunchWords.StartsNoPart;
        }
        if (starting.Count(s => s.Kind == RunPartKind.Compose) > 1)
        {
            return LaunchWords.TwoComposeParts;
        }
        List<ProjectModel> loaded = [.. projects];
        foreach (RunPart start in starting)
        {
            string name = RunsFile.NameOf(start);
            if (start.Unread is { } unread)
            {
                return LaunchWords.PartSays(name, unread);
            }
            if (start.Action is null)
            {
                return LaunchWords.UnknownPartAction(name);
            }
            if (start.Kind == RunPartKind.Command && start.Command.Trim().Length == 0)
            {
                return LaunchWords.PartNamesNoCommand(name);
            }
            if (start.Kind == RunPartKind.Compose && start.ComposeFiles.Count == 0)
            {
                return LaunchWords.PartNamesNoComposeFile(name);
            }
            if (start.Kind == RunPartKind.Script && start.Script.Length == 0)
            {
                return LaunchWords.PartNamesNoScript(name);
            }
            if (start.Ready == ReadyWhen.Line && start.ReadyText.Length == 0)
            {
                return LaunchWords.PartLineNoPattern(name);
            }
            if (start.Ready == ReadyWhen.Listening && start.ReadyText.Length == 0 && start.Kind != RunPartKind.Project)
            {
                return LaunchWords.PartListenNoAddress(name);
            }
            if (start.Kind != RunPartKind.Project)
            {
                continue;
            }
            if (loaded.FirstOrDefault(p => p.Exists && Core.PathNames.Same(p.Path, start.Project)) is not { } project)
            {
                return LaunchWords.PartProjectNotLoaded(Path.GetFileNameWithoutExtension(start.Project));
            }
            if (project.IsAspireHost)
            {
                return LaunchWords.PartIsAppHost(project.Name);
            }
            if (project.RunsOnlyOnWindows(string.Empty) is { } windows)
            {
                return LaunchWords.PartSays(project.Name, windows);
            }
        }
        return null;
    }

    /// <summary>The configurations the folder's projects make: one per launch profile, "Project: profile", and the project
    /// itself when none runs it here (a Godot project's game, a device test project's app), a library's profiles starting a
    /// program of their own alone (<see cref="LaunchProfile.OfLibrary"/>), a Godot project's editor ("Project: Godot Editor"),
    /// Godot projects of GDScript alone (<see cref="WorkspaceModel.ScriptGames"/>), a Unity project's editor and player ("Probe: Unity Editor", "Probe: Unity Player"); then single-file AppHosts,
    /// the container ones (<see cref="Containers.ContainerConfigurations"/>), and each Node package's scripts (<see cref="OfScript"/>).</summary>
    public static IReadOnlyList<RunConfiguration> Generate(IEnumerable<ProjectModel> projects, WorkspaceModel? workspace = null,
        IEnumerable<string>? singleFileAppHosts = null, IEnumerable<NodePackage>? packages = null, GenerationKept? kept = null)
    {
        List<RunConfiguration> generated = [];
        IReadOnlyList<ProjectModel> all = projects as IReadOnlyList<ProjectModel> ?? [.. projects];
        // Projects in the order their names read, never as read; one found making none, still the same model, passed over.
        foreach (ProjectModel project in all.Where(p => p.Exists && kept?.MakesNone(p) != true).Concat(workspace?.ScriptGames(all).Select(ProjectModel.OfScriptGame) ?? [])
            .OrderBy(p => NameOf(p), Collation.Shown))
        {
            // A program still the same model, reaching what draws for a terminal as it did, makes what it made.
            if (kept?.MadeBy(project) is { } was && was.Drawing == DrawingPackage(project, all))
            {
                generated.AddRange(was.Configurations);
                continue;
            }
            int first = generated.Count;
            bool godot = project.Godot() is not null;
            // A library runs only as its profiles start a program loading it.
            IReadOnlyList<LaunchProfile> ofLibrary = Run.LaunchProfile.OfLibrary(project);
            if (!project.IsRunnable && !godot && ofLibrary.Count == 0 && !Devices.DeviceTargets.TestsInApp(project))
            {
                kept?.MadeNone(project);
                continue;
            }
            string name = NameOf(project);
            // A profile tied to a platform its apps run on makes none: the project's own takes it where that platform is the target.
            IReadOnlyList<LaunchProfile> profiles = project.IsScriptGame ? [] : ofLibrary.Count > 0 ? ofLibrary
                : Devices.DeviceTargets.OwnProfiles(project.TargetFrameworks, Run.LaunchProfile.Read(project));
            string? drawing = DrawingPackage(project, all);
            WebServing? serving = project.IsWebApplication ? WebServing.OfProject(project) : null;
            ConsoleKind console = drawing is null ? ConsoleKind.Internal : ConsoleKind.Terminal;
            if (ofLibrary.Count == 0 && !profiles.Any(p => p.Unsupported is null && !p.RunsInContainer))
            {
                generated.Add(new RunConfiguration
                {
                    Name = name,
                    Project = project.Path,
                    Aspire = project.IsAspireHost,
                    Generated = true,
                    WorkingDirectory = WorkingFolderOf(project),
                    Console = console,
                    DrawsWith = drawing,
                    LaunchBrowser = serving is { Opens: true },
                    BrowserUrl = serving is null ? string.Empty : ServedApp.Of(name, project.Folder, serving).Page.AbsoluteUri,
                });
            }
            foreach (LaunchProfile profile in profiles)
            {
                RunConfiguration made = From(project, profile) with { Name = NameOf(project, profile.Name), Generated = true };
                generated.Add(made.Kind == RunKind.Project ? made with { Console = console, DrawsWith = drawing } : made);
            }
            if (godot)
            {
                generated.Add(new RunConfiguration { Name = NameOf(project, GodotEditorName), Project = project.Path, GodotEditor = true, Generated = true });
            }
            kept?.Made(project, drawing, generated[first..]);
        }
        if (workspace?.Unity is { } unity)
        {
            generated.Add(new RunConfiguration { Name = $"{Path.GetFileName(unity)}: {UnityEditorName}", Project = unity, UnityEditor = true, Generated = true });
            generated.Add(new RunConfiguration { Name = $"{Path.GetFileName(unity)}: {UnityPlayerName}", Project = unity, UnityPlayer = true, Generated = true });
        }
        foreach (WebSite site in workspace?.WebSites ?? [])
        {
            generated.Add(new RunConfiguration
            {
                Name = site.Name,
                Project = site.Folder,
                WebSite = true,
                Generated = true,
                BuildBeforeLaunch = false,
                LaunchBrowser = true,
                BrowserUrl = ServedApp.Of(site.Name, site.Folder, site.Serving).Page.AbsoluteUri,
            });
        }
        foreach (string path in singleFileAppHosts ?? [])
        {
            generated.Add(new RunConfiguration
            {
                Name = $"Aspire: {Path.GetFileNameWithoutExtension(path)}",
                Project = path,
                Aspire = true,
                Generated = true,
            });
        }
        HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < generated.Count; i++)
        {
            string name = UniqueName(generated[i].Name, names);
            generated[i] = name == generated[i].Name ? generated[i] : generated[i] with { Name = name };
            names.Add(name);
        }
        // The names taken so far, which a container's or a script's is then told apart from.
        if (workspace is not null)
        {
            foreach (RunConfiguration container in Containers.ContainerConfigurations.Generate(workspace, all, kept))
            {
                if (names.Add(container.Name))
                {
                    generated.Add(container.Generated ? container : container with { Generated = true });
                }
            }
        }
        foreach (NodePackage package in packages ?? [])
        {
            foreach (NodeScript script in package.Runnable)
            {
                string name = UniqueName(OfScript(package, script.Name).Name, names);
                names.Add(name);
                generated.Add(OfScript(package, script.Name) with { Name = name, Generated = true });
            }
        }
        return generated;
    }

    /// <summary>The package a project's program draws for a terminal with, its own or a referenced project's
    /// (<see cref="ProjectModel.DrawsWith"/>): its generated configurations run in the Terminal window, the one place what
    /// it draws shows; null for a program that draws none, and for one Passenger starts its own way (Godot's game, an
    /// AppHost, a Functions app, an Android or browser app).</summary>
    public static string? DrawingPackage(ProjectModel project, IReadOnlyList<ProjectModel> projects) => StartedItsOwnWay.Of(project) ? null : Drawing.Of(project, projects);

    /// <summary>Whether Passenger starts a project's program its own way, read once for each model.</summary>
    private static readonly ProjectFact<bool> StartedItsOwnWay = new(project =>
        project.GodotFolder is not null || project.IsAspireHost || project.IsFunctionsApp || project.IsAndroidApp || project.RunsInBrowser);

    /// <summary>The first package drawing for a terminal among a project and those it reaches, kept while they stand.</summary>
    private static readonly ReachFact<string?> Drawing = new((_, reached) => reached.Select(p => p.DrawsWith).FirstOrDefault(p => p is not null));

    /// <summary>The configuration running a Node package's script, named "package: script".</summary>
    public static RunConfiguration OfScript(NodePackage package, string script) => new()
    {
        Name = $"{package.Name}: {script}",
        Kind = RunKind.Script,
        Project = package.Manifest,
        Script = script,
        BuildBeforeLaunch = false,
        Origin = LaunchWords.FromScript(script, package.Name, NodeProjects.ProgramOf(package.Manager)),
    };

    /// <summary>It with a launch profile's values where it gives none of its own, as it runs on the platform the profile is
    /// tied to: the profile's arguments, working folder and browser where it names none, the profile's variables under its
    /// own, and the profile's name, which dotnet run names it by.</summary>
    public RunConfiguration TakingProfile(ProjectModel project, LaunchProfile profile)
    {
        RunConfiguration made = From(project, profile);
        Dictionary<string, string> environment = new(made.Environment);
        foreach ((string name, string value) in Environment)
        {
            environment[name] = value;
        }
        return this with
        {
            LaunchProfile = profile.Name,
            Arguments = Arguments.Length > 0 ? Arguments : made.Arguments,
            WorkingDirectory = WorkingDirectory.Length > 0 ? WorkingDirectory : made.WorkingDirectory,
            Environment = environment,
            LaunchBrowser = LaunchBrowser || made.LaunchBrowser,
            BrowserUrl = BrowserUrl.Length > 0 ? BrowserUrl : made.BrowserUrl,
        };
    }

    /// <summary>What a Godot project's configuration that starts Godot's editor on it is called after the project's name.</summary>
    [VerbatimWords("a run configuration's name, by which it is chosen and kept")]
    public const string GodotEditorName = "Godot Editor";

    /// <summary>The name of a Unity project's configuration that plays it in the Unity Editor ("Probe: Unity Editor").</summary>
    [VerbatimWords("a run configuration's name, by which it is chosen and kept")]
    public const string UnityEditorName = "Unity Editor";

    /// <summary>The name of a Unity project's configuration that builds and runs its player ("Probe: Unity Player").</summary>
    [VerbatimWords("a run configuration's name, by which it is chosen and kept")]
    public const string UnityPlayerName = "Unity Player";

    /// <summary>The name of the configuration generated for a project itself, which those of its launch profiles begin with
    /// ("Hello", "Aspire: Host").</summary>
    public static string NameOf(ProjectModel project) => project.IsAspireHost ? $"Aspire: {project.Name}" : project.Name;

    /// <summary>The name of the configuration generated for a project's launch profile ("Hello: https"), unless another
    /// generated one took it first.</summary>
    public static string NameOf(ProjectModel project, string profile) => $"{NameOf(project)}: {profile}";

    /// <summary>A configuration with a launch profile's values: what generating one makes, and what choosing a profile in
    /// Edit Configurations fills in. A profile's own folder, else the project's (<see cref="WorkingFolderOf"/>); a container
    /// profile's (Docker, SdkContainer) a container configuration of its project.</summary>
    public static RunConfiguration From(ProjectModel project, LaunchProfile profile) => profile.RunsInContainer
        ? Containers.ContainerConfigurations.From(project, profile)
        : new()
        {
            Name = profile.Name,
            Project = project.Path,
            Aspire = project.IsAspireHost,
            LaunchProfile = profile.Name,
            Program = profile.RunsProject || profile.RunsPackage ? string.Empty : profile.ExecutablePath ?? string.Empty,
            Packaged = profile.RunsPackage,
            Arguments = profile.CommandLineArgs ?? string.Empty,
            // A Godot project's profile running Godot on it with --editor opens its editor, as the editor's configuration does.
            GodotEditor = project.GodotFolder is not null && !profile.RunsProject && profile.ExecutablePath is { } program
                && GodotExecutables.NamesGodot(program, OperatingSystem.IsWindows()) && GodotExecutables.OpensEditor(CommandLine.Split(profile.CommandLineArgs)),
            Environment = profile.Environment(),
            WorkingDirectory = string.IsNullOrWhiteSpace(profile.WorkingDirectory) ? WorkingFolderOf(project) : profile.WorkingDirectory,
            LaunchBrowser = profile.LaunchBrowser,
            BrowserUrl = profile.BrowserUrl(),
            Unsupported = profile.Unsupported,
        };

    /// <summary>The name a new or copied one takes: the one wanted, or with the first number that makes it unique; a set of
    /// names compared as names are read as it is, as making the list names each in turn against the names before it.</summary>
    public static string UniqueName(string wanted, IEnumerable<string> taken)
    {
        HashSet<string> names = taken is HashSet<string> set && Equals(set.Comparer, StringComparer.OrdinalIgnoreCase) ? set : new(taken, StringComparer.OrdinalIgnoreCase);
        if (!names.Contains(wanted))
        {
            return wanted;
        }
        int n = 1;
        while (names.Contains(string.Create(CultureInfo.InvariantCulture, $"{wanted} ({n})")))
        {
            n++;
        }
        return string.Create(CultureInfo.InvariantCulture, $"{wanted} ({n})");
    }

    /// <summary>Its values brought into range, as read from a file this build did not write: a missing value its default,
    /// a kind, console, mode or service action this build does not know the default, empty names and paths left out.</summary>
    public RunConfiguration Clamped() => this with
    {
        Kind = Enum.IsDefined(Kind) ? Kind : RunKind.Project,
        Project = Project ?? string.Empty,
        LinkedAppHosts = [.. (LinkedAppHosts ?? []).Where(p => !string.IsNullOrWhiteSpace(p)).Distinct(Core.PathNames.Comparer)],
        Framework = Framework ?? string.Empty,
        LaunchProfile = LaunchProfile ?? string.Empty,
        Program = Program ?? string.Empty,
        Script = Script ?? string.Empty,
        ScriptFile = ScriptFile ?? string.Empty,
        Commands = Commands ?? string.Empty,
        Shell = Shell?.Trim() ?? string.Empty,
        Before = [.. (Before ?? []).Where(n => !string.IsNullOrWhiteSpace(n))],
        After = [.. (After ?? []).Where(n => !string.IsNullOrWhiteSpace(n))],
        Arguments = Arguments ?? string.Empty,
        GodotCopies = Math.Clamp(GodotCopies, 1, GameCopies.Most),
        CopyArguments = [.. (CopyArguments ?? []).Select(a => a ?? string.Empty).Take(GameCopies.Most)],
        Environment = (Environment ?? []).Where(v => !string.IsNullOrEmpty(v.Key)).ToDictionary(v => v.Key, v => v.Value ?? string.Empty),
        WorkingDirectory = WorkingDirectory ?? string.Empty,
        BuildConfiguration = BuildConfiguration ?? string.Empty,
        BrowserUrl = BrowserUrl ?? string.Empty,
        Browser = Browser?.Trim() ?? string.Empty,
        Console = Enum.IsDefined(Console) ? Console : ConsoleKind.Internal,
        ComposeFiles = [.. (ComposeFiles ?? []).Where(f => !string.IsNullOrWhiteSpace(f))],
        EnvFiles = [.. (EnvFiles ?? []).Where(f => !string.IsNullOrWhiteSpace(f))],
        Profiles = [.. (Profiles ?? []).Where(f => !string.IsNullOrWhiteSpace(f))],
        Services = [.. (Services ?? []).Where(f => !string.IsNullOrWhiteSpace(f))],
        ServiceActions = (ServiceActions ?? []).Where(a => !string.IsNullOrEmpty(a.Key))
            .ToDictionary(a => a.Key, a => Enum.IsDefined(a.Value) ? a.Value : ServiceStart.Run),
        ServiceProjects = (ServiceProjects ?? []).Where(a => !string.IsNullOrEmpty(a.Key) && !string.IsNullOrEmpty(a.Value))
            .ToDictionary(a => a.Key, a => a.Value),
        Mode = Enum.IsDefined(Mode) ? Mode : ContainerMode.Fast,
        LaunchService = LaunchService ?? string.Empty,
        Dockerfile = Dockerfile ?? string.Empty,
        Context = Context ?? string.Empty,
        BuildArguments = BuildArguments ?? string.Empty,
        RunArguments = RunArguments ?? string.Empty,
        Starts = [.. (Starts ?? []).Where(s => s is not null && (s.Kind is RunPartKind.Command or RunPartKind.Compose || !string.IsNullOrWhiteSpace(s.Project))).Select(Clamped)],
    };

    /// <summary>Whether two lists of files name the same files in the same order.</summary>
    public static bool SameFiles(IReadOnlyList<string> one, IReadOnlyList<string> other) =>
        one.Count == other.Count && one.Zip(other).All(f => Core.PathNames.Same(f.First, f.Second));

    /// <summary>A part's values brought into range, as <see cref="Clamped()"/> brings the configuration's.</summary>
    private static RunPart Clamped(RunPart part) => part with
    {
        Kind = Enum.IsDefined(part.Kind) ? part.Kind : RunPartKind.Command,
        LaunchProfile = part.LaunchProfile ?? string.Empty,
        Script = part.Script ?? string.Empty,
        Command = part.Command ?? string.Empty,
        Folder = part.Folder ?? string.Empty,
        Arguments = part.Arguments ?? string.Empty,
        Environment = (part.Environment ?? []).Where(v => !string.IsNullOrEmpty(v.Key)).ToDictionary(v => v.Key, v => v.Value ?? string.Empty),
        Ready = Enum.IsDefined(part.Ready) ? part.Ready : ReadyWhen.Started,
        ReadyText = part.ReadyText ?? string.Empty,
        Browser = part.Browser ?? string.Empty,
        Name = part.Name ?? string.Empty,
        ComposeFiles = [.. (part.ComposeFiles ?? []).Where(f => !string.IsNullOrWhiteSpace(f))],
        Services = [.. (part.Services ?? []).Where(s => !string.IsNullOrWhiteSpace(s))],
    };

    /// <summary>A deep enough copy to edit in Edit Configurations without touching the one it came from.</summary>
    public RunConfiguration Copied() => this with
    {
        Starts = [.. Starts.Select(s => s with { Environment = new Dictionary<string, string>(s.Environment), ComposeFiles = [.. s.ComposeFiles], Services = [.. s.Services] })],
        Environment = new Dictionary<string, string>(Environment),
        Before = [.. Before],
        After = [.. After],
        LinkedAppHosts = [.. LinkedAppHosts],
        ComposeFiles = [.. ComposeFiles],
        EnvFiles = [.. EnvFiles],
        Profiles = [.. Profiles],
        Services = [.. Services],
        ServiceActions = new Dictionary<string, ServiceStart>(ServiceActions),
        ServiceProjects = new Dictionary<string, string>(ServiceProjects),
    };
}

/// <summary>A folder's own run configurations, the person's changes to the generated ones and the one chosen, kept in its
/// place in the store. The generated ones are not kept: they are made again from the projects each time, each one's
/// changes (<see cref="Edits"/>) put over it.</summary>
public sealed record RunConfigurationsState : IStateDocument<RunConfigurationsState>
{
    public List<RunConfiguration> Configurations { get; init; } = [];

    /// <summary>The person's changes to generated configurations, by the generated one's name (<see cref="ConfigurationEdit"/>),
    /// its paths relative to the folder: kept while its source is gone too, for a launch profile a branch takes away and
    /// brings back.</summary>
    [KeptPath(As = typeof(RunConfiguration))]
    public Dictionary<string, JsonNode?> Edits { get; init; } = [];

    /// <summary>The name of the configuration chosen in the toolbar, the person's or a generated one.</summary>
    public string? Selected { get; init; }

    /// <summary>The command lines Run Anything ran in the folder, the latest first, which it offers again.</summary>
    public List<string> RecentCommands { get; init; } = [];

    /// <summary>How many command lines Run Anything keeps to offer again.</summary>
    public const int RecentCommandsKept = 10;

    public static IReadOnlyList<Action<JsonObject>> Upgrades { get; } = [StateStore.Unversioned, Kinded, Edited];

    /// <summary>Version 2, when a configuration gained a kind: every one before it ran a project.</summary>
    private static void Kinded(JsonObject document)
    {
        if (document["configurations"] is JsonArray configurations)
        {
            foreach (JsonObject configuration in configurations.OfType<JsonObject>())
            {
                configuration["kind"] ??= nameof(RunKind.Project);
            }
        }
    }

    /// <summary>Version 3, when a generated configuration could be changed in place: none had been, and the person's own
    /// (their copies among them) stay as they are.</summary>
    private static void Edited(JsonObject document) => document["edits"] ??= new JsonObject();

    /// <summary>By name: of one both have, the person's stays as it was and the folder's is put beside it, named so, the
    /// folder's others that run it before or after them following; a change to a generated one both made is the person's.</summary>
    public static RunConfigurationsState Joined(RunConfigurationsState own, RunConfigurationsState shared, RunConfigurationsState last, Joining joining)
    {
        HashSet<string> taken = new(own.Configurations.Concat(shared.Configurations).Select(c => c.Name).Concat(own.Edits.Keys).Concat(shared.Edits.Keys), StringComparer.OrdinalIgnoreCase);
        HashSet<string> mine = new(own.Configurations.Select(c => c.Name), StringComparer.OrdinalIgnoreCase);
        List<RunConfiguration> beside = [];
        List<RunConfiguration> joined = Joining.Entries(own.Configurations, shared.Configurations, last.Configurations, c => c.Name, StringComparer.OrdinalIgnoreCase,
            (_, theirs) =>
            {
                string put = joining.PutBeside(theirs.Name, taken);
                joining.Renamed[theirs.Name] = put;
                beside.Add(theirs with { Name = put });
            });
        return new RunConfigurationsState
        {
            Configurations = [.. joined.Select(c => mine.Contains(c.Name) ? c : Following(c)), .. beside.Select(Following)],
            Edits = Joining.Entries(own.Edits, shared.Edits, last.Edits, (name, _, _) => joining.Stays(StateWords.ChangesTo(Words.Verbatim(name)))),
            Selected = Joining.Value(own.Selected, shared.Selected is { } chosen ? joining.Renamed.GetValueOrDefault(chosen, chosen) : null, last.Selected),
            RecentCommands = Joining.Members(own.RecentCommands, shared.RecentCommands, last.RecentCommands),
        };

        RunConfiguration Following(RunConfiguration configuration) => joining.Renamed.Count == 0 ? configuration : configuration with
        {
            Before = [.. configuration.Before.Select(b => joining.Renamed.GetValueOrDefault(b, b))],
            After = [.. configuration.After.Select(a => joining.Renamed.GetValueOrDefault(a, a))],
        };
    }

    /// <summary>One without a name is left out, as is a second of the same name, a project, Dockerfile or SDK container
    /// configuration without its project, a Compose one without its files, a shell command naming nothing to run and a run of several parts without parts; a kind, console, mode or service action this
    /// build does not know is the default. A change to a generated one that is no object of fields is left out, as is an
    /// empty command line, one run later and those past the ones kept.</summary>
    public RunConfigurationsState Clamped()
    {
        HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
        List<RunConfiguration> kept = [];
        foreach (RunConfiguration configuration in Configurations ?? [])
        {
            if (configuration is null || string.IsNullOrWhiteSpace(configuration.Name))
            {
                continue;
            }
            RunConfiguration clamped = configuration.Clamped();
            bool empty = clamped.Kind switch
            {
                RunKind.Compose => clamped.ComposeFiles.Count == 0,
                RunKind.Projects => clamped.Starts.Count == 0,
                RunKind.Shell => clamped.RunsNoShellCommand,
                _ => string.IsNullOrWhiteSpace(clamped.Project),
            };
            if (empty || !names.Add(clamped.Name))
            {
                continue;
            }
            kept.Add(clamped);
        }
        Dictionary<string, JsonNode?> edits = new(StringComparer.OrdinalIgnoreCase);
        foreach ((string name, JsonNode? edit) in Edits ?? [])
        {
            if (!string.IsNullOrWhiteSpace(name) && edit is JsonObject)
            {
                edits.TryAdd(name, edit);
            }
        }
        return this with
        {
            Configurations = kept,
            Edits = edits,
            RecentCommands = [.. (RecentCommands ?? []).Where(c => !string.IsNullOrWhiteSpace(c)).Distinct(StringComparer.Ordinal).Take(RecentCommandsKept)],
        };
    }
}
