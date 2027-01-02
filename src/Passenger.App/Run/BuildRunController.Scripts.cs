using Passenger.App.Web;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Run;

/// <summary>Run of a Node package's script (<see cref="RunKind.Script"/>): its package.json read as it is now, the Node.js
/// Settings names (else the PATH's) checked against what its <c>engines</c> asks, and the script started by its own package
/// manager (<see cref="ScriptRuns"/>), beside whatever else runs (<see cref="RunBesideAsync"/>).</summary>
public sealed partial class BuildRunController
{
    /// <summary>A Node package's manifest read as it is now with the Node.js Settings names (<see cref="ScriptRuns.ReadAsync"/>),
    /// its workspace's root as the folder's packages name it.</summary>
    private Task<(NodePackage? Package, NodeRuntime Node, IReadOnlyList<Words> Needs)> PackageReadAsync(string top, string manifest) =>
        ScriptRuns.ReadAsync(top, manifest, parts.Settings().NodeInterpreter, session.NodeFiles.Packages.FirstOrDefault(p => PathNames.Same(p.Manifest, manifest))?.Root);

    /// <summary>A package's script as its start was worked out: how it starts, what is said of its start, and what it runs in
    /// words.</summary>
    private sealed record ScriptStart(System.Diagnostics.ProcessStartInfo Start, IReadOnlyList<Words> Notes, Words Running);

    /// <summary>How a script configuration starts, its package.json read as it is now, or why it cannot.</summary>
    private async Task<(ScriptStart? Script, Words? Problem)> ScriptStartAsync(RunConfiguration chosen, string? arguments, Working work)
    {
        work.Say(LaunchWords.ReadingPackage(chosen.Name));
        string top = session.Folder ?? Path.GetDirectoryName(chosen.Project)!;
        (NodePackage? package, NodeRuntime node, IReadOnlyList<Words> notes) = await PackageReadAsync(top, chosen.Project);
        if (work.Stopping.IsCancellationRequested)
        {
            return (null, StoppedStarting(chosen.Name));
        }
        if (package is null)
        {
            return (null, LaunchWords.CannotRun(chosen.Name, LaunchWords.PackageUnread(PathNames.Shown(chosen.Project, session.Folder))));
        }
        if (!package.Scripts.Any(s => s.Name == chosen.Script))
        {
            return (null, LaunchWords.CannotRun(chosen.Name, LaunchWords.NoScriptNamed(package.Name, chosen.Script)));
        }
        IReadOnlyList<string> extra = CommandLine.Split(arguments ?? chosen.Arguments);
        (System.Diagnostics.ProcessStartInfo? start, Words? problem) = ScriptRuns.Start(package, chosen.Script, extra, node);
        if (start is null)
        {
            return (null, problem);
        }
        Words running = notes.Aggregate(LaunchWords.RunningScript(chosen.Name, ScriptRuns.Said(package, chosen.Script, extra), PathNames.Shown(package.Folder, session.Folder)),
            (said, note) => Clauses.Then(said, note));
        return (new ScriptStart(start, notes, running), null);
    }
}
