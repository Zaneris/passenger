using Passenger.App.Web;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Run;

/// <summary>Run of a Node package's script (<see cref="RunKind.Script"/>): its package.json read as it is now, the Node.js
/// Settings names (else the PATH's) checked against what its <c>engines</c> asks, and the script started by its own package
/// manager (<see cref="ScriptRuns"/>) in the Run window's console, or the Terminal window's where the configuration says, as
/// Run's program: Stop and Rerun end it as they end any.</summary>
public sealed partial class BuildRunController
{
    /// <summary>A Node package's manifest read as it is now, off the window's thread, the Node.js Settings names (else the
    /// PATH's) found, and what the package, or its workspace's root, asks of Node.js that this one is not.</summary>
    private async Task<(NodePackage? Package, NodeRuntime Node, IReadOnlyList<Words> Needs)> PackageReadAsync(string top, string manifest)
    {
        string? configured = parts.Settings().NodeInterpreter;
        string? root = session.NodeFiles.Packages.FirstOrDefault(p => PathNames.Same(p.Manifest, manifest))?.Root;
        return await BackgroundWork.Run(async () =>
        {
            NodePackage? read = NodeProjects.Read(top, [manifest]).FirstOrDefault();
            NodeRuntime found = await NodeRuntime.FindAsync(configured);
            IReadOnlyList<Words> needs = read is null ? [] : [.. ((Words?[])[found.TooOldFor(read.Manifest, read.Name),
                root is null ? null : found.TooOldFor(root, WebWords.PackageWorkspace(Path.GetFileName(Path.GetDirectoryName(root))!))]).OfType<Words>().Distinct()];
            return (read, found, needs);
        });
    }

    /// <summary>Runs a script configuration; null once it runs, else why it could not, said.</summary>
    private async Task<Words?> RunScriptAsync(RunConfiguration chosen, string? arguments, Working work)
    {
        using IDisposable held = BackgroundWork.Scope();
        if (await parts.Editors.SaveAllLandedAsync(work, work.Stopping) is { } unsaved)
        {
            return Said(unsaved);
        }
        work.Say(LaunchWords.ReadingPackage(chosen.Name));
        string top = session.Folder ?? Path.GetDirectoryName(chosen.Project)!;
        (NodePackage? package, NodeRuntime node, IReadOnlyList<Words> notes) = await PackageReadAsync(top, chosen.Project);
        if (work.Stopping.IsCancellationRequested)
        {
            return Said(StoppedStarting(chosen.Name));
        }
        if (package is null)
        {
            return Said(LaunchWords.CannotRun(chosen.Name, LaunchWords.PackageUnread(PathNames.Shown(chosen.Project, session.Folder))));
        }
        if (!package.Scripts.Any(s => s.Name == chosen.Script))
        {
            return Said(LaunchWords.CannotRun(chosen.Name, LaunchWords.NoScriptNamed(package.Name, chosen.Script)));
        }
        IReadOnlyList<string> extra = CommandLine.Split(arguments ?? chosen.Arguments);
        (System.Diagnostics.ProcessStartInfo? start, Words? problem) = ScriptRuns.Start(package, chosen.Script, extra, node);
        if (start is null)
        {
            return Said(problem!);
        }
        Words running = notes.Aggregate(LaunchWords.RunningScript(chosen.Name, ScriptRuns.Said(package, chosen.Script, extra), PathNames.Shown(package.Folder, session.Folder)),
            (said, note) => Clauses.Then(said, note));
        ran = chosen.Name;
        RunProject = package.Folder;
        session.RunPlan = null;
        parts.Views.Run.Fold = null;
        UnfollowWatched();
        Dictionary<string, string> variables = new(chosen.Environment);
        if (chosen.Console == ConsoleKind.Terminal)
        {
            return await RunInTerminalAsync(chosen.Name, start, variables, running, work);
        }
        parts.Views.Run.Clear();
        editorConsole = string.Empty;
        ShowInRun(null);
        session.InTerminal = null;
        parts.Views.Run.SetRunning(true);
        parts.Dock.Show(ToolWindowIds.Run);
        foreach (Words note in notes)
        {
            parts.Views.Run.Say(note);
        }
        Running(work, running);
        return Started(await session.Runner.StartAsync(start, variables));
    }
}
