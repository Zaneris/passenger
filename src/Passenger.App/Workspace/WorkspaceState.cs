using System.Text.Json.Nodes;
using Passenger.App.Editors;
using Passenger.App.State;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Workspace;

/// <summary>What a folder's window had open, kept in the folder's place in the store: the editors' splits, tabs (pinned
/// or not) and carets, the editor windows, the recent files, the projects unloaded, the target frameworks chosen, the
/// Migrations window's choices, environments and output folders, the files' folds, the Explorer's view and its rows
/// open, where Attach to Process's programs run, the NuGet window's order and filters and whether Godot's script editor was offered, so opening the folder
/// again brings them back. Only the window a person uses keeps it, as with the layout.</summary>
public sealed record WorkspaceState : IStateDocument<WorkspaceState>
{
    public EditorLayout? Editors { get; init; }

    /// <summary>The editor windows (tabs taken out into windows of their own), each where it stood with its splits.</summary>
    public List<KeptEditorWindow> EditorWindows { get; init; } = [];

    /// <summary>The files opened lately, the latest first, for Recent Files and Go to File.</summary>
    [KeptPath]
    public List<string> RecentFiles { get; init; } = [];

    /// <summary>The projects unloaded in the Solution view, by path.</summary>
    [KeptPath]
    public List<string> UnloadedProjects { get; init; } = [];

    /// <summary>The target framework chosen for each multi-targeted project, by its path (<see cref="TargetFrameworkChoices"/>).</summary>
    [KeptPath]
    public Dictionary<string, string> TargetFrameworks { get; init; } = [];

    /// <summary>The environment the Migrations window runs dotnet ef in for each startup project chosen in it, by its path
    /// (<see cref="Migrations.EfEnvironmentChoices"/>).</summary>
    [KeptPath]
    public Dictionary<string, string> MigrationEnvironments { get; init; } = [];

    /// <summary>The folder Add Migration was last given for each context, by its project's path then the context's name
    /// (<see cref="Migrations.EfFolderChoices"/>).</summary>
    [KeptPath]
    public Dictionary<string, Dictionary<string, string>> MigrationFolders { get; init; } = [];

    /// <summary>The project, startup projects and contexts chosen in the Migrations window (<see cref="Migrations.EfChoices"/>).</summary>
    public Migrations.KeptMigrationChoices MigrationChoices { get; init; } = new();

    /// <summary>Where each project of devices, emulators or simulators runs, by its path (<see cref="Run.Devices.DeviceChoices"/>).</summary>
    [KeptPath]
    public Dictionary<string, Run.Devices.KeptTarget> RunTargets { get; init; } = [];

    /// <summary>The build configuration and platform chosen, with what the solution mapped each project to under them
    /// (<see cref="BuildConfigurationChoices"/>); null for the one MSBuild takes given none.</summary>
    public KeptBuildChoice? Build { get; init; }

    /// <summary>The folds of the files opened lately, each as it closed, the latest first.</summary>
    public List<KeptFolds> Folds { get; init; } = [];

    /// <summary>The project style whose C# script templates for Godot were last written or offered, which a style changed
    /// since offers to write again, once.</summary>
    public string? GodotTemplatesStyle { get; init; }

    /// <summary>The Explorer's view the person last switched to, which it opens in: the Solution view unless they chose the
    /// Files view.</summary>
    public Explorer.ExplorerViewKind ExplorerView { get; init; }

    /// <summary>The Explorer's rows open as the person left them, under each top it showed (the solution, a project opened
    /// alone, the folder's files), by its key and theirs (<see cref="Explorer.ExplorerTree.KeyOf"/>); a top with none opens
    /// as a first look at it does (<see cref="Explorer.ExplorerTree.OpenFirstLook"/>).</summary>
    [KeptPath(Values = true)]
    public Dictionary<string, List<string>> ExplorerRows { get; init; } = [];

    /// <summary>What the folder's last looks at upgrading from .NET Framework left for the person (<see cref="Conversion.UpgradeNotes"/>).</summary>
    public List<Conversion.KeptUpgradeNote> UpgradeNotes { get; init; } = [];

    /// <summary>The names the person gave the folder's terminal tabs, in the tabs' order, which come back with a shell in each.</summary>
    public List<string> TerminalNames { get; init; } = [];

    /// <summary>The most terminal tabs that come back.</summary>
    private const int MostTerminals = 20;

    /// <summary>Where the programs Attach to Process lists run, as the person last chose; null for anywhere.</summary>
    public Debugging.AttachScope? AttachScope { get; init; }

    /// <summary>The feed, prereleases, order and filter of the NuGet window as the person left them.</summary>
    public ToolWindows.KeptNuGetView NuGet { get; init; } = new();

    /// <summary>Whether the person closed the folder's top README tab, so opening the folder again with no tabs does
    /// not open it again.</summary>
    public bool ReadmeClosed { get; init; }

    public static IReadOnlyList<Action<JsonObject>> Upgrades { get; } = [StateStore.Unversioned];

    /// <summary>The members, as the file names them, that configure the work rather than record where the person was: what
    /// New Worktree… carries into the worktree it makes (<see cref="PassengerFolder.CarryOver"/>).</summary>
    public static IReadOnlyList<string> Configuring { get; } = [.. new[] { nameof(UnloadedProjects), nameof(TargetFrameworks), nameof(Build), nameof(MigrationEnvironments), nameof(MigrationChoices) }
        .Select(StateFile.Options.PropertyNamingPolicy!.ConvertName)];

    /// <summary>The files open are the person's with those the folder brings after them, never one twice; the recent files,
    /// projects unloaded and folds by path, every other choice by itself.</summary>
    public static WorkspaceState Joined(WorkspaceState own, WorkspaceState shared, WorkspaceState last, Joining joining)
    {
        HashSet<string> open = new((own.Editors?.AllTabs ?? []).Concat(own.EditorWindows.SelectMany(w => w.Editors?.AllTabs ?? [])).Select(t => t.Path), PathNames.Comparer);
        bool kept = !Joining.Same(own.Editors, last.Editors) && !Joining.Same(shared.Editors, last.Editors) && own.Editors?.AllTabs.Any() == true;
        List<KeptTab> more = kept ? [.. (shared.Editors?.AllTabs ?? []).Where(t => open.Add(t.Path))] : [];
        return Joining.Whole(own, shared, last) with
        {
            Editors = kept ? more.Count == 0 ? own.Editors : own.Editors!.With(more)
                : own.Editors?.AllTabs.Any() == true ? Joining.Value(own.Editors, shared.Editors, last.Editors) : shared.Editors ?? own.Editors,
            EditorWindows = Joining.Same(own.EditorWindows, last.EditorWindows) ? shared.EditorWindows
                : [.. own.EditorWindows, .. shared.EditorWindows.Where(w => !(w.Editors?.AllTabs ?? []).Any(t => open.Contains(t.Path)))],
            RecentFiles = Joining.Entries(own.RecentFiles, shared.RecentFiles, last.RecentFiles, f => f, PathNames.Comparer),
            UnloadedProjects = Joining.Entries(own.UnloadedProjects, shared.UnloadedProjects, last.UnloadedProjects, p => p, PathNames.Comparer),
            Folds = [.. Joining.Entries(own.Folds, shared.Folds, last.Folds, f => f.Path, PathNames.Comparer).Take(FoldMemory.Kept)],
        };
    }

    /// <summary>A tab or a path without its file is left out, and a window without editors; the editors bring the rest (a
    /// caret, a split's share, a window with no room, which opens over the IDE, or off every screen) into range as they
    /// open them. A file's folds are left out without its path, and a fold that is not a start and an end in order.</summary>
    public WorkspaceState Clamped() => this with
    {
        ExplorerView = Enum.IsDefined(ExplorerView) ? ExplorerView : Explorer.ExplorerViewKind.Solution,
        ExplorerRows = (ExplorerRows ?? []).Where(p => p.Key is { Length: > 0 } && p.Value is not null)
            .ToDictionary(p => p.Key, p => (List<string>)[.. p.Value.Where(k => k is { Length: > 0 })], StringComparer.Ordinal),
        AttachScope = AttachScope is { } scope && Enum.IsDefined(scope.Where) && (scope.Where == Debugging.AttachWhere.Container) == scope.Container is { Length: > 0 } ? scope : null,
        NuGet = (NuGet ?? new()).Clamped(),
        Folds = [.. (Folds ?? []).Where(f => f is { Path.Length: > 0 }).Take(FoldMemory.Kept).Select(f => f with
        {
            Folded = [.. (f.Folded ?? []).Where(r => r is [>= 0 and var start, var end] && end > start)],
            Own = [.. (f.Own ?? []).Where(r => r is [>= 0 and var start, var end] && end > start)],
        })],
        Editors = Editors is { } editors ? Clamp(editors) : null,
        EditorWindows = [.. (EditorWindows ?? []).Where(w => w?.Editors is not null).Select(w => w with
        {
            Editors = Clamp(w.Editors!),
            Bounds = w.Bounds is [_, _, > 0, > 0] ? w.Bounds : null,
        })],
        UpgradeNotes = [.. (UpgradeNotes ?? []).Where(n => n is { Path.Length: > 0, Said: not null, Project: not null, Line: >= 0 }).Take(Conversion.UpgradeNotes.Limit)],
        TerminalNames = [.. (TerminalNames ?? []).Where(n => !string.IsNullOrWhiteSpace(n)).Take(MostTerminals)],
        RecentFiles = [.. (RecentFiles ?? []).Where(f => !string.IsNullOrEmpty(f))],
        UnloadedProjects = [.. (UnloadedProjects ?? []).Where(p => !string.IsNullOrEmpty(p))],
        TargetFrameworks = (TargetFrameworks ?? []).Where(p => p.Key is { Length: > 0 } && p.Value is { Length: > 0 })
            .ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal),
        MigrationEnvironments = (MigrationEnvironments ?? []).Where(p => p.Key is { Length: > 0 } && p.Value is { } environment && Migrations.EfEnvironmentChoices.WhyNot(environment) is null)
            .ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal),
        MigrationFolders = Migrations.EfOutputFolders.Clamped(MigrationFolders),
        MigrationChoices = (MigrationChoices ?? new()).Clamped(),
        Build = Build is { Configuration.Length: > 0, Platform.Length: > 0 } build
            ? build with { Mapped = [.. (build.Mapped ?? []).Where(m => m is { Project.Length: > 0, Configuration.Length: > 0, Platform.Length: > 0 })] }
            : null,
        RunTargets = (RunTargets ?? []).Where(p => p.Key is { Length: > 0 } && p.Value is { Key.Length: > 0, Name.Length: > 0 } t
                && Enum.IsDefined(t.Platform) && Enum.IsDefined(t.Kind))
            .ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal),
    };

    private static EditorLayout Clamp(EditorLayout layout) => layout with
    {
        First = layout.First is { } first ? Clamp(first) : null,
        Second = layout.Second is { } second ? Clamp(second) : null,
        Tabs = layout.Tabs is { } tabs ? [.. tabs.Where(t => t is { Path.Length: > 0 })] : null,
    };
}

/// <summary>A file's folds as it closed: the regions folded, and the stretches the person folded themselves, each its
/// start and end in the file's text.</summary>
public sealed record KeptFolds
{
    [KeptPath]
    public string Path { get; init; } = string.Empty;

    public List<int[]> Folded { get; init; } = [];

    public List<int[]> Own { get; init; } = [];
}

/// <summary>The folds of the files a folder's window opened: each file's as it last closed, the latest first, so one
/// opened again opens folded as it was, after a restart too (the window keeps them in
/// <see cref="WorkspaceState.Folds"/>); the oldest go past <see cref="Kept"/>.</summary>
public sealed class FoldMemory
{
    public const int Kept = 200;

    private readonly List<KeptFolds> files = [];

    /// <summary>Which regions a file opens folded: those it closed with, by where they start and end; null for a file
    /// it has none of.</summary>
    public Func<FoldRegion, bool>? Of(string path)
    {
        if (files.FirstOrDefault(f => f.Path == path) is not { } kept)
        {
            return null;
        }
        HashSet<(int Start, int End)> folded = [.. kept.Folded.Select(f => (f[0], f[1]))];
        return region => folded.Contains((region.Start, region.End));
    }

    /// <summary>The stretches a file closed with folded by the person themselves; none for a file it has none of.</summary>
    public IReadOnlyList<(int Start, int End)> OwnOf(string path) =>
        files.FirstOrDefault(f => f.Path == path) is { } kept ? [.. kept.Own.Select(f => (f[0], f[1]))] : [];

    /// <summary>Keeps a file's folds as they are, once its regions have been found.</summary>
    public void Remember(OpenDocument document)
    {
        if (!document.FoldsFound)
        {
            return;
        }
        files.RemoveAll(f => f.Path == document.Path);
        files.Insert(0, new KeptFolds
        {
            Path = document.Path,
            Folded = [.. document.FoldRegions.Where(r => r.Folded && r.Kind != FoldKind.Own).Select(r => new[] { r.Start, r.End })],
            Own = [.. document.OwnFolds.Select(f => new[] { f.Start, f.End })],
        });
        if (files.Count > Kept)
        {
            files.RemoveRange(Kept, files.Count - Kept);
        }
    }

    /// <summary>Every file's folds, the open files' as they stand.</summary>
    public List<KeptFolds> Capture(IEnumerable<OpenDocument> open)
    {
        foreach (OpenDocument document in open.Reverse())
        {
            Remember(document);
        }
        return [.. files];
    }

    public void Restore(IEnumerable<KeptFolds> kept)
    {
        files.Clear();
        files.AddRange(kept.Take(Kept));
    }

    public void Clear() => files.Clear();
}
