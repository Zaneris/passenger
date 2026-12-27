using Passenger.App.Web;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Run;

/// <summary>Run of a Node package's script (<see cref="RunKind.Script"/>): its package.json read as it is now, the Node.js
/// Settings names (else the PATH's) checked against what its <c>engines</c> asks, and the script started by its own package
/// manager (<see cref="ScriptRuns"/>) in the Run window's console, or the Terminal window's where the configuration says, as
/// Run's program: Stop and Rerun end it as they end any. A shell command's script (<see cref="RunKind.Shell"/>) runs the same
/// way, by its shell (<see cref="ShellCommands"/>).</summary>
public sealed partial class BuildRunController
{
    /// <summary>A Node package's manifest read as it is now with the Node.js Settings names (<see cref="ScriptRuns.ReadAsync"/>),
    /// its workspace's root as the folder's packages name it.</summary>
    private Task<(NodePackage? Package, NodeRuntime Node, IReadOnlyList<Words> Needs)> PackageReadAsync(string top, string manifest) =>
        ScriptRuns.ReadAsync(top, manifest, parts.Settings().NodeInterpreter, session.NodeFiles.Packages.FirstOrDefault(p => PathNames.Same(p.Manifest, manifest))?.Root);

    /// <summary>A package's script as its start was worked out: how it starts, its package's folder, what is said of its start,
    /// and what it runs in words.</summary>
    private sealed record ScriptStart(System.Diagnostics.ProcessStartInfo Start, string Folder, IReadOnlyList<Words> Notes, Words Running);

    /// <summary>Runs a script configuration; null once it runs, else why it could not, said.</summary>
    private async Task<Words?> RunScriptAsync(RunConfiguration chosen, string? arguments, Working work)
    {
        using IDisposable held = BackgroundWork.Scope();
        if (await parts.Editors.SaveAllLandedAsync(work, work.Stopping) is { } unsaved)
        {
            return Said(unsaved);
        }
        (ScriptStart? script, Words? problem) = await ScriptStartAsync(chosen, arguments, work);
        return script is null ? Said(problem!) : await RunApartAsync(chosen, script.Start, script.Folder, chosen.Environment, script.Notes, script.Running, work);
    }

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
        return (new ScriptStart(start, package.Folder, notes, running), null);
    }

    /// <summary>Runs a shell command; null once it runs, else why it could not, said. The file its commands typed in place are
    /// written to goes once it has ended.</summary>
    private async Task<Words?> RunShellAsync(RunConfiguration chosen, string? arguments, Working work)
    {
        using IDisposable held = BackgroundWork.Scope();
        if (Untrusted() is { } untrusted)
        {
            return Said(untrusted);
        }
        if (chosen.RunsNoShellCommand)
        {
            return Said(LaunchWords.CannotRun(chosen.Name, LaunchWords.NamesNoShellCommand));
        }
        if (await parts.Editors.SaveAllLandedAsync(work, work.Stopping) is { } unsaved)
        {
            return Said(unsaved);
        }
        work.Say(LaunchWords.Starting(chosen.Name));
        (ShellStart? shell, Words? problem) = await ShellCommands.StartAsync(chosen, arguments, session.Folder ?? Environment.CurrentDirectory, parts.StateFolder());
        if (shell is null)
        {
            return Said(LaunchWords.CannotRun(chosen.Name, problem!));
        }
        if (work.Stopping.IsCancellationRequested)
        {
            IdeErrors.Observe(shell.LetGoAsync(Task.CompletedTask));
            return Said(StoppedStarting(chosen.Name));
        }
        Words? refused = await RunApartAsync(chosen, shell.Start, shell.Start.WorkingDirectory, [], [], LaunchWords.Running(chosen.Name), work);
        IdeErrors.Observe(shell.LetGoAsync(refused is null ? session.RunProgram.Ended : Task.CompletedTask));
        return refused;
    }

    /// <summary>Runs a script worked out as the configuration's program, in the Run window's console or, where it says, a tab of
    /// the Terminal window, its links found from <paramref name="folder"/> first; null once it runs, else why not, said.</summary>
    private async Task<Words?> RunApartAsync(RunConfiguration chosen, System.Diagnostics.ProcessStartInfo start, string folder, Dictionary<string, string> environment, IReadOnlyList<Words> notes,
        Words running, Working work)
    {
        ChildProcesses.ThePersons(ChildProcesses.TakesAsking(start), parts.Unseen);
        ran = chosen.Name;
        RunProject = folder;
        session.RunPlan = null;
        parts.Views.Run.Fold = null;
        UnfollowWatched();
        Dictionary<string, string> variables = new(environment);
        if (chosen.Console == ConsoleKind.Terminal)
        {
            return await RunInTerminalAsync(chosen.Name, start, variables, running, work);
        }
        parts.Views.Run.Clear();
        editorConsole = string.Empty;
        ShowInRun(chosen.Name);
        session.InTerminal = null;
        parts.Views.Run.SetRunning(true);
        parts.Dock.Come(ToolWindowIds.Run);
        foreach (Words note in notes)
        {
            parts.Views.Run.Say(note);
        }
        Running(work, running);
        return Started(await session.Runner.StartAsync(start, variables));
    }
}
