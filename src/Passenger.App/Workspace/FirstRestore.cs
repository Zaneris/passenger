using System.Diagnostics;
using Passenger.Core;
using Passenger.Host;
using Passenger.Packages;
using Passenger.Roslyn.Extension;
using Passenger.Workspace;

namespace Passenger.App.Workspace;

/// <summary>The restore that projects never restored on this machine have before their first design-time builds (#4330), which
/// would else be made without their packages, loaded, and made again once the language server had restored them. It is waited for
/// only while it gets on: one whose feeds don't answer goes on behind, and the projects open as they stand; one with a feed that
/// can't be reached begins again, brief, as all it can bring is on this machine already. What it can't restore it says to
/// nobody, as the server restores that again and says why; a lock file it never writes.</summary>
public sealed class FirstRestore(WorkspaceModel read, string folder, string cache, RestoreTurns turns, Func<Task<ProjectHost>> hosting)
{
    /// <summary>How long a restore may say nothing before the projects are built without it, as it says each answer of a feed's.</summary>
    private static readonly TimeSpan Silence = TimeSpan.FromSeconds(4);

    /// <summary>The longest the projects are kept waiting, however much it says.</summary>
    private static readonly TimeSpan Longest = TimeSpan.FromSeconds(60);

    /// <summary>Leaves every first restore to the language server until disposed, for a test of what the server's own does.</summary>
    public static IDisposable LeftToServer()
    {
        leaves = true;
        return new Leaving();
    }

    private static bool leaves;

    private sealed class Leaving : IDisposable
    {
        public void Dispose() => leaves = false;
    }

    private int heard;
    private bool unanswered;
    private bool away;

    /// <summary>A feed was found away: what was begun without knowing it ends, and begins again as <see cref="RestoreTurn.Unreached"/> says.</summary>
    private readonly CancellationTokenSource found = new();
    private readonly CancellationTokenSource letGo = new();

    /// <summary>Whether a project of them has a lock file. Told to keep to it, NuGet restores the others anew too, as what it was told is
    /// part of what it compares.</summary>
    private static bool Locks(IReadOnlyList<EvaluatedProject> projects) => projects.Any(p => File.Exists(ProjectModel.From(p.Path, p).LockFile));

    private bool locked;

    /// <summary>Whether any of these projects may never have been restored: by its evaluation as last <paramref name="kept"/>, which knows
    /// one that no restore writes anything for, else by where a restore writes unless the project says otherwise. Looked at
    /// first, so that a folder restored already waits for nothing.</summary>
    public static bool MayLack(IEnumerable<string> projects, Func<string, EvaluatedProject?> kept) => !leaves && projects.Any(p =>
        kept(p) is { Problem: null } known ? Due([known]).Length > 0 : !File.Exists(Path.Combine(Path.GetDirectoryName(p)!, "obj", "project.assets.json")));

    /// <summary>The projects whose restore never wrote what their evaluation says it writes.</summary>
    public static string[] Due(IEnumerable<EvaluatedProject> evaluated) =>
        [.. evaluated.Where(p => p.Properties.GetValueOrDefault(CarriedProperties.ProjectAssetsFile)?.Value is { Length: > 0 } assets && !File.Exists(assets)).Select(p => p.Path)];

    /// <summary>The projects that wait for nothing of it: restored before, their packages there, as with every project they
    /// reference. One whose evaluation failed waits too; all do where there is a lock file, as they are all restored then.</summary>
    public IReadOnlyList<string> Ready(IReadOnlyList<EvaluatedProject> projects)
    {
        if (Locks(projects))
        {
            return [];
        }
        string? solution = read.Solution?.Path is { } file ? Path.GetDirectoryName(file) : null;
        HashSet<string> waits = new(Due(projects), PathNames.Comparer);
        waits.UnionWith(PackagesFolders.Lacking(projects.Where(p => p.IsClassic).Select(p => p.Path), solution).Select(l => l.Project));
        waits.UnionWith(projects.Where(p => p.Problem is not null).Select(p => p.Path));
        List<(string Path, IReadOnlyList<string> References)> left = [.. projects.Select(p => (p.Path, ProjectModel.From(p.Path, p).ProjectReferences)).Where(p => !waits.Contains(p.Path))];
        while (left.RemoveAll(p => p.References.Any(waits.Contains) && waits.Add(p.Path)) > 0)
        {
        }
        return [.. left.Select(p => p.Path)];
    }

    /// <summary>Restores what is due of the projects, and waits for the packages.config packages <paramref name="brought"/> by whoever
    /// brings them, as long as either gets on. On any thread.</summary>
    public async Task MadeAsync(IReadOnlyList<EvaluatedProject> projects, Task brought, CancellationToken cancel)
    {
        locked = Locks(projects);
        string[] due = Due(projects);
        string? solution = read.Solution?.Path is { } file ? Path.GetDirectoryName(file) : null;
        bool lists = PackagesFolders.Lacking(projects.Where(p => p.IsClassic).Select(p => p.Path), solution).Count > 0;
        if (due.Length == 0 && !lists)
        {
            return;
        }
        turns.Opening = true;
        try
        {
            await WaitedAsync(due, lists, brought, cancel).ConfigureAwait(false);
        }
        finally
        {
            turns.Opening = false;
        }
    }

    private async Task WaitedAsync(string[] due, bool lists, Task brought, CancellationToken cancel)
    {
        long began = Stopwatch.GetTimestamp();
        Task restored = due.Length == 0 ? Task.CompletedTask : BackgroundWork.Unheld(() => RestoreAsync(due, cancel));
        IdeErrors.Observe(restored);
        Task tried = BackgroundWork.Unheld(() => TryFeedsAsync(cancel));
        IdeErrors.Observe(tried);
        Deadline last = Deadline.In(Waits.Of(Longest)), listed = Deadline.In(Waits.Of(Silence * 3));
        while (!restored.IsCompleted && !last.Passed && (!Volatile.Read(ref unanswered) || Volatile.Read(ref away)))
        {
            int before = Volatile.Read(ref heard);
            long since = Stopwatch.GetTimestamp();
            while (!restored.IsCompleted && before == Volatile.Read(ref heard) && Stopwatch.GetElapsedTime(since) < Waits.Of(Silence))
            {
                await Task.WhenAny(restored, Task.Delay(Waits.Of(Silence / 16), cancel)).ConfigureAwait(false);
                cancel.ThrowIfCancellationRequested();
            }
            if (before == Volatile.Read(ref heard))
            {
                break;
            }
        }
        bool left = !restored.IsCompleted && Volatile.Read(ref away);
        if (left)
        {
            // The server's restore, which waits for this one, tries the same again.
            await letGo.CancelAsync().ConfigureAwait(false);
            await Task.WhenAny(restored, Task.Delay(Waits.Of(FeedReach.Limit), cancel)).ConfigureAwait(false);
        }
        if (lists && !brought.IsCompleted)
        {
            await Task.WhenAny(brought, tried).ConfigureAwait(false);
            await Task.WhenAny(brought, Task.Delay(Volatile.Read(ref away) ? Waits.Of(Silence) : listed.Left, cancel)).ConfigureAwait(false);
        }
        IdeErrors.Write($"{(left ? "Gave up restoring" : restored.IsCompleted ? "Restored" : "Began to restore")} {Numbers.Said(due.Length)} projects of {folder} before their first builds at design time{(lists ? brought.IsCompleted
            ? ", packages.config's brought" : ", packages.config's still to come" : string.Empty)}, {Durations.Said(Stopwatch.GetElapsedTime(began))} waited");
    }

    private async Task TryFeedsAsync(CancellationToken cancel)
    {
        if (await FeedReach.AnyAwayAsync(read.RestoreRoot, cancel).ConfigureAwait(false))
        {
            Volatile.Write(ref away, true);
            await found.CancelAsync().ConfigureAwait(false);
        }
    }

    private async Task RestoreAsync(string[] due, CancellationToken cancel)
    {
        using IDisposable turn = await turns.TakeAsync(null, cancel).ConfigureAwait(false);
        foreach (string path in await PathsAsync(due).ConfigureAwait(false))
        {
            if (!letGo.IsCancellationRequested)
            {
                await RestoreAsync(path, cancel).ConfigureAwait(false);
            }
        }
    }

    /// <summary>What restores them all, as the server would be told (<see cref="SolutionRestores"/>).</summary>
    private async Task<IReadOnlyList<string>> PathsAsync(string[] due)
    {
        // .NET's MSBuild refuses a solution with a web site of no project file whole.
        if (read.Solution is not { } solution || solution.WebSites.Any())
        {
            return due;
        }
        RestoreTurn by = await SolutionRestores.TurnAsync(due, hosting, read, read.Build, cache).ConfigureAwait(false);
        HashSet<string> leftOut = new(by.LeftOut, PathNames.Comparer), listed = new(solution.Projects.Select(p => p.Path), PathNames.Comparer);
        string[] apart = [.. due.Where(leftOut.Contains)];
        return
        [
            .. due.Any(p => listed.Contains(p) && !leftOut.Contains(p)) ? [by.Solution ?? solution.Path] : Array.Empty<string>(),
            .. apart.Length == 0 ? [] : by.Together is { } together ? [together] : apart,
            .. due.Where(p => !listed.Contains(p)),
        ];
    }

    private async Task RestoreAsync(string path, CancellationToken cancel)
    {
        bool knowing = Volatile.Read(ref away);
        Process process;
        try
        {
            ProcessStartInfo start = ChildProcesses.DotnetCommand(["restore", path, "--nologo", "-nodeReuse:false", "-v:n"], folder);
            foreach ((string name, string value) in read.RestoredWith)
            {
                start.Environment[name] = value;
            }
            foreach ((string name, string value) in knowing ? RestoreTurn.Unreached : new Dictionary<string, string>())
            {
                start.Environment[name] = value;
            }
            if (locked)
            {
                // A lock file is kept to, never written: what it refuses, the server's restore says.
                start.Environment[CarriedProperties.RestoreLockedMode] = "true";
            }
            start.RedirectStandardOutput = true;
            start.RedirectStandardError = true;
            process = await ChildProcesses.StartAsync(start).ConfigureAwait(false);
        }
        catch (Exception unstarted) when (unstarted is FileNotFoundException || ChildFailures.Of(unstarted))
        {
            IdeErrors.Write($"The restore before the first builds of {folder} did not start: {unstarted.Message}");
            return;
        }
        using (process)
        {
            ChildProcesses.HoldFamily(process);
            using CancellationTokenRegistration stopping = cancel.Register(() => ChildProcesses.Kill(process)), leaving = (knowing ? letGo : found).Token.Register(() => ChildProcesses.Kill(process));
            await ChildProcesses.Hear(process, Heard, Heard, longest: 2000).ConfigureAwait(false);
        }
        if (!knowing && found.IsCancellationRequested && !letGo.IsCancellationRequested && !cancel.IsCancellationRequested)
        {
            await RestoreAsync(path, cancel).ConfigureAwait(false);
        }
    }

    private void Heard(string line)
    {
        Interlocked.Increment(ref heard);
        // A feed that isn't reached, or refuses: what comes of it is the server's to say.
        if (line.Contains("NU1301", StringComparison.Ordinal))
        {
            Volatile.Write(ref unanswered, true);
        }
    }
}

/// <summary>A first restore begun: the projects that wait for nothing of it (<see cref="FirstRestore.Ready"/>), and when it is over.</summary>
public sealed record BegunRestore(IReadOnlyList<string> Ready, Task Made)
{
    /// <summary>Where nothing is to be restored.</summary>
    public static BegunRestore Nothing { get; } = new([], Task.CompletedTask);
}
