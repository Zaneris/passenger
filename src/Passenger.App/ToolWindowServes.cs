using Passenger.App.Migrations;
using Passenger.App.Run;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App;

/// <summary>The kinds of project, or what runs, that a tool window may serve, as the open folder holds them
/// (<see cref="FolderHolding"/>).</summary>
[Flags]
public enum FolderHolds
{
    None = 0,

    /// <summary>A Godot project: a game a project builds on Godot.NET.Sdk, or one of GDScript alone.</summary>
    GodotProject = 1,

    /// <summary>An Aspire AppHost: a project Aspire's SDK makes one, or a single-file AppHost.</summary>
    AppHost = 2,

    /// <summary>An ASP.NET Core app: a project a web SDK builds.</summary>
    WebApp = 4,

    /// <summary>An .http or .rest file of requests.</summary>
    HttpFile = 8,

    /// <summary>A project referencing EF Core or a provider of it, or one whose restore holds EF Core.</summary>
    EfCore = 16,

    /// <summary>A Reqnroll or SpecFlow project.</summary>
    StepDefinitions = 32,

    /// <summary>An app Passenger's inspector looks into (an Avalonia, WPF, Windows Forms or .NET MAUI app), or one it looks into now.</summary>
    InspectedApp = 64,

    /// <summary>A project that builds with Windows Forms, whose forms the Toolbox adds to.</summary>
    WindowsForms = 128,

    /// <summary>A Unity project the folder is or lies in.</summary>
    UnityProject = 256,

    /// <summary>A project of XAML pages Passenger previews (Avalonia's, WPF's, WinUI's or .NET MAUI's), an app or a library of views.</summary>
    XamlPages = 512,

    /// <summary>A compose file or a Dockerfile.</summary>
    ContainerFiles = 1024,

    /// <summary>A line the person bookmarked, now or since the folder was opened.</summary>
    Bookmarks = 2048,

    /// <summary>A program debugged now.</summary>
    Debugging = 4096,
}

/// <summary>What a tool window serves, declared as each is made (<see cref="Docking.ToolWindow.Serves"/>): every folder, or
/// kinds of project the open folder must hold one of. Such a window shows (its stripe icon, its tab, its place in a layout)
/// only while the folder holds one, no list of the windows names it, and its action greys saying why (<see cref="WhyNot"/>); its
/// place in a kept or a theme's layout stays meanwhile, so it comes back where it stood.</summary>
public sealed class ToolWindowServes
{
    private readonly Words? why;

    private ToolWindowServes(FolderHolds kinds, Words? why)
    {
        Kinds = kinds;
        this.why = why;
    }

    /// <summary>The kinds of project it serves, any one of which the folder must hold; none for a window of every folder.</summary>
    public FolderHolds Kinds { get; }

    /// <summary>Every folder: the Explorer, Find, the Terminal, Problems, Git and the like.</summary>
    public static ToolWindowServes EveryFolder { get; } = new(FolderHolds.None, null);

    /// <summary>A Godot project, whose game the Game window draws.</summary>
    public static ToolWindowServes GodotProjects { get; } = new(FolderHolds.GodotProject, Refusals.NoGodotProject);

    /// <summary>An Aspire AppHost, whose resources the Aspire window shows.</summary>
    public static ToolWindowServes AppHosts { get; } = new(FolderHolds.AppHost, Refusals.NoAppHost);

    /// <summary>A Unity project, whose packages the Unity Packages window lists.</summary>
    public static ToolWindowServes UnityProjects { get; } = new(FolderHolds.UnityProject, Refusals.NoUnityProject);

    /// <summary>An ASP.NET Core app, whose live requests the Requests window hears.</summary>
    public static ToolWindowServes WebApps { get; } = new(FolderHolds.WebApp, Refusals.NoWebApp);

    /// <summary>An ASP.NET Core app's routes, or an .http file's requests, which the Endpoints window sends.</summary>
    public static ToolWindowServes WebRequests { get; } = new(FolderHolds.WebApp | FolderHolds.HttpFile, Refusals.NoWebRequests);

    /// <summary>An EF Core project, whose migrations the Migrations window lists.</summary>
    public static ToolWindowServes EfCore { get; } = new(FolderHolds.EfCore, Refusals.NoEfCore);

    /// <summary>A Reqnroll or SpecFlow project, whose step definitions the Step Library lists.</summary>
    public static ToolWindowServes StepDefinitions { get; } = new(FolderHolds.StepDefinitions, Refusals.NoStepDefinitions);

    /// <summary>An app Live Visual Tree looks into: an Avalonia, WPF, Windows Forms or .NET MAUI app, a Godot game, or one inspected now.</summary>
    public static ToolWindowServes InspectedApps { get; } = new(FolderHolds.InspectedApp | FolderHolds.GodotProject, Refusals.NoInspectedApp);

    /// <summary>A Windows Forms project, whose forms' designs the Toolbox adds to.</summary>
    public static ToolWindowServes FormsProjects { get; } = new(FolderHolds.WindowsForms, Refusals.NoFormsProject);

    /// <summary>What Passenger designs, whose chosen element the Properties window shows: a Windows Forms form, an Avalonia,
    /// WPF or .NET MAUI project's XAML, a library's too, a Godot scene.</summary>
    public static ToolWindowServes Designs { get; } = new(FolderHolds.WindowsForms | FolderHolds.InspectedApp | FolderHolds.GodotProject | FolderHolds.XamlPages, Refusals.NoDesigns);

    /// <summary>Why it serves nothing in a folder holding <paramref name="holds"/>, in Refusals' words; null where it serves
    /// it. With no folder open (null), only a window of every folder serves.</summary>
    public Words? WhyNot(FolderHolds? holds) => Kinds == FolderHolds.None ? null
        : holds is not { } held ? Refusals.NoFolder
        : (held & Kinds) != 0 ? null
        : why;
}

/// <summary>What the open folder holds of the kinds of project a tool window may serve (<see cref="ToolWindowServes"/>), read
/// from its projects as evaluated and what the session found and runs, never from a walk of its own.</summary>
public static class FolderHolding
{
    /// <summary>The packages, each with its family, a Reqnroll or SpecFlow project takes.</summary>
    private static readonly string[] StepPackages = ["Reqnroll", "SpecFlow"];

    /// <summary>What a folder's projects and files hold: its <paramref name="projects"/> as evaluated, the Godot projects of
    /// GDScript alone its walk found, whether it holds a single-file AppHost, what its <paramref name="files"/> alone say
    /// (<see cref="OfFiles"/>), and whether a project's
    /// restore holds EF Core though no evaluation names it (<see cref="EfProjects.ReachedByRestore"/>, read off the window's
    /// thread). An app inspected now is the session's to add (<see cref="FolderHolds.InspectedApp"/>).</summary>
    public static FolderHolds Of(IReadOnlyList<ProjectModel> projects, IReadOnlyList<string> godotGames, bool appHostFiles, FolderHolds files, bool efRestored)
    {
        FolderHolds holds = files;
        bool inspected = false;
        foreach (ProjectModel project in projects)
        {
            holds |= Own.Of(project);
        }
        if (godotGames.Count > 0)
        {
            holds |= FolderHolds.GodotProject;
        }
        if (appHostFiles)
        {
            holds |= FolderHolds.AppHost;
        }
        if (efRestored)
        {
            holds |= FolderHolds.EfCore;
        }
        foreach (ProjectModel project in projects)
        {
            if (project.IsRunnable && DesktopPrograms.Inspected(project, projects))
            {
                inspected = true;
                break;
            }
        }
        return inspected ? holds | FolderHolds.InspectedApp : holds;
    }

    /// <summary>What a project holds by itself, kept for each model of it: a batch of evaluations landing reads its own.</summary>
    private static readonly ProjectFact<FolderHolds> Own = new(project =>
    {
        FolderHolds holds = FolderHolds.None;
        if (project.GodotFolder is not null)
        {
            holds |= FolderHolds.GodotProject;
        }
        if (project.IsAspireHost)
        {
            holds |= FolderHolds.AppHost;
        }
        if (project.IsWeb)
        {
            holds |= FolderHolds.WebApp;
        }
        if (EfTargets.UsesEf(project))
        {
            holds |= FolderHolds.EfCore;
        }
        if (project.Packages.Any(package => StepPackages.Any(family => ProjectModel.InFamily(package.Name, family))))
        {
            holds |= FolderHolds.StepDefinitions;
        }
        if (FrameworkNames.UsesWindowsForms(project.DesktopReferences()))
        {
            holds |= FolderHolds.WindowsForms;
        }
        if (DesktopPrograms.WritesXaml(project))
        {
            holds |= FolderHolds.XamlPages;
        }
        return holds;
    });

    /// <summary>What files say by their names alone, wherever they are in the folder: an .http or .rest file of requests, a
    /// compose file or a Dockerfile.</summary>
    public static FolderHolds OfFiles(IEnumerable<string> files)
    {
        const FolderHolds All = FolderHolds.HttpFile | FolderHolds.ContainerFiles;
        FolderHolds holds = FolderHolds.None;
        foreach (string file in files)
        {
            holds |= IsRequests(file) ? FolderHolds.HttpFile
                : Containers.ComposeFiles.IsCompose(file) || Languages.Language.Dockerfile.Claims(file) ? FolderHolds.ContainerFiles
                : FolderHolds.None;
            if (holds == All)
            {
                break;
            }
        }
        return holds;
    }

    /// <summary>Whether a file is one of requests the Endpoints window sends: an .http or a .rest file.</summary>
    public static bool IsRequests(string path) =>
        path.EndsWith(".http", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".rest", StringComparison.OrdinalIgnoreCase);
}
