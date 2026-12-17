using System.Collections.Concurrent;
using System.Diagnostics;
using Passenger.Core;

namespace Passenger.App.Packages;

/// <summary>What a package change came to: whether dotnet did it, the files it changed and left so (the project, its lock
/// file, its Directory.Packages.props), what dotnet said, and, for one refused, why (another change under way, an
/// open file that would not save).</summary>
public sealed record PackageOutcome(bool Done, IReadOnlyList<string> Changed, IReadOnlyList<Words> Said)
{
    public Words? Refused { get; init; }

    /// <summary>The change as Undo names it: "Install Passenger.Sample 1.0.0 in Lib".</summary>
    public Words Name { get; init; } = Words.Verbatim(string.Empty);

    /// <summary>The files the change wrote, those of one that failed among them, which it put back where it could.</summary>
    public IReadOnlyList<string> Written { get; init; } = [];

    /// <summary>The files of a change that failed that were saved while it ran, which it left as saved rather than put back.</summary>
    public IReadOnlyList<string> Meanwhile { get; init; } = [];

    /// <summary>The Unity project manifest a change of a Unity project's packages wrote, which Unity resolves; null for a
    /// change of a .NET project's.</summary>
    public string? Manifest { get; init; }

    /// <summary>Under central package management, the packages whose central versions Passenger's own writes moved, those
    /// sharing a property set among them; null without it.</summary>
    public IReadOnlyCollection<string>? Moved { get; init; }

    /// <summary>For a change that failed having written files, what became of them: put back as before, those the disk
    /// would not take back left changed, and those saved meanwhile left as saved; else null.</summary>
    public Words? Left
    {
        get
        {
            if (Done || Written.Count == 0)
            {
                return null;
            }
            List<string> unsaved = [.. Changed.Where(c => !Meanwhile.Contains(c, PathNames.Comparer))];
            List<string> back = [.. Written.Where(w => !Meanwhile.Contains(w, PathNames.Comparer))];
            Words? kept = Meanwhile.Count > 0 ? PackagesWords.SavedMeanwhile(Named(Meanwhile)) : null;
            Words? rest = unsaved.Count > 0 ? PackagesWords.LeftChanged(Named(unsaved)) : back.Count > 0 ? PackagesWords.PutBack(Named(back)) : null;
            return rest is null ? kept : kept is null ? rest : Clauses.Then(rest, kept);
        }
    }

    /// <summary>Why a change was refused or failed, in dotnet's last words (else <paramref name="otherwise"/>), with what
    /// became of the files it wrote; null for one done.</summary>
    public Words? Failure(Words otherwise)
    {
        if (Done)
        {
            return null;
        }
        Words why = Refused ?? (Said.LastOrDefault(l => l.English.Trim().Length > 0) is { } last ? Trimmed(last) : otherwise);
        return Left is { } left ? Clauses.Then(why.TrimmedEnd('.'), left) : why;
    }

    /// <summary>A line said without the white space around it, where it is a program's own.</summary>
    private static Words Trimmed(Words line) => line.IsVerbatim ? Words.Verbatim(line.Key.Trim()) : line;

    /// <summary>Files by their names, "Shop.csproj and packages.lock.json".</summary>
    public static Words Named(IReadOnlyList<string> files) => files.Count == 0 ? PackagesWords.NoFile : Plural.Listed(Words.Names(files.Select(file => Path.GetFileName(file))));
}

/// <summary>Adds, updates and removes a project's packages through dotnet add and remove package, so the SDK checks the
/// package fits and writes a central version where it belongs, none in a folder not trusted. What the command says goes
/// to the log.</summary>
public sealed class PackageManager
{
    /// <summary>How many times a command is run that found its project file in another program's hands.</summary>
    private const int Attempts = 3;

    /// <summary>What .NET says of a file Windows would not open because another program had it open.</summary>
    private const string InUse = "being used by another process";

    private Process? running;
    private bool stopped;

    /// <summary>A line the command printed, for the NuGet window's log; raised on the UI thread in the order heard, each
    /// before the command's run returns.</summary>
    public event EventHandler<Words>? Line;

    /// <summary>Adds a package at a version, or moves it to that version when the project has it.</summary>
    public Task<bool> InstallAsync(string project, string id, string version) =>
        Refused(id, version) ? Task.FromResult(false) : RunAsync(["add", project, "package", id, "--version", version]);

    public Task<bool> RemoveAsync(string project, string id) => Refused(id) ? Task.FromResult(false) : RunAsync(["remove", project, "package", id]);

    /// <summary>Moves several packages to their versions together (EF Core's packages and a provider): each written without a
    /// restore, so none is refused for a downgrade the others take back, then one restore of the project, resolving every
    /// package <paramref name="again"/> where a floating version is to take a newer one.</summary>
    public async Task<bool> InstallSetAsync(string project, IReadOnlyList<(string Id, string Version)> packages, bool again, CancellationToken cancel = default)
    {
        if (packages.Any(p => Refused(p.Id, p.Version)))
        {
            return false;
        }
        foreach ((string id, string version) in packages)
        {
            if (cancel.IsCancellationRequested || !await RunAsync(["add", project, "package", id, "--version", version, "--no-restore"]))
            {
                return false;
            }
        }
        return !cancel.IsCancellationRequested && await RestoreAsync(project, again);
    }

    /// <summary>Restores the project as it is; <paramref name="again"/>, resolving every package again though nothing
    /// changed, its feeds asked afresh, so a floating version takes the newest they now hold.</summary>
    public Task<bool> RestoreAsync(string project, bool again = false) => RunAsync(["restore", project, .. again ? new[] { "--force", "--no-http-cache" } : []]);

    /// <summary>Whether the last change was stopped (<see cref="Stop"/>), as its folder was left.</summary>
    public bool Stopped => stopped;

    /// <summary>Ends a change still under way, its whole process tree.</summary>
    public void Stop()
    {
        UiThread.Check();
        stopped = true;
        if (running is { } change)
        {
            ChildProcesses.Kill(change);
        }
    }

    /// <summary>Whether an id or a version would be read as an option: the command takes each as a word, never as an
    /// option, whoever gave it (an agent).</summary>
    private bool Refused(params string[] words)
    {
        if (words.FirstOrDefault(w => w.Length == 0 || w.StartsWith('-')) is not { } option)
        {
            return false;
        }
        Line?.Invoke(this, PackagesWords.NotIdOrVersion(Words.Verbatim(option)));
        return true;
    }

    private async Task<bool> RunAsync(IReadOnlyList<string> arguments)
    {
        UiThread.Check();
        // A folder left stops the change under way; the next folder's changes run, retried as ever.
        stopped = false;
        string folder = Path.GetDirectoryName(arguments[1]) ?? Environment.CurrentDirectory;
        // dotnet's restore runs the project's MSBuild and its packages' build targets.
        if (!WorkspaceTrust.Trusts(folder))
        {
            Line?.Invoke(this, Refusals.Untrusted);
            return false;
        }
        for (int attempt = 1; ; attempt++)
        {
            // Each run its own start: a child's is its own once it has started.
            ProcessStartInfo start;
            try
            {
                start = ChildProcesses.DotnetCommand(arguments, folder);
            }
            catch (FileNotFoundException missing)
            {
                Line?.Invoke(this, RefusedException.Of(missing));
                return false;
            }
            start.RedirectStandardOutput = true;
            start.RedirectStandardError = true;
            Line?.Invoke(this, Words.Verbatim(ChildProcesses.Shown(start)));
            (bool succeeded, bool fileInUse) = await RunOnceAsync(start);
            if (succeeded || !fileInUse || attempt == Attempts || stopped)
            {
                return succeeded;
            }
            await Task.Delay(TimeSpan.FromMilliseconds(500));
        }
    }

    /// <summary>Runs the command once, what it says to the log: whether it succeeded, and whether it failed only because
    /// another program had a file it writes open (Windows refuses that), which leaves the project as it was, so the command
    /// can be run again.</summary>
    private async Task<(bool Succeeded, bool FileInUse)> RunOnceAsync(ProcessStartInfo start)
    {
        Process process;
        try
        {
            process = await ChildProcesses.StartAsync(start);
        }
        catch (Exception failed) when (ChildFailures.Of(failed))
        {
            Line?.Invoke(this, PackagesWords.CouldNotStartDotnet(RefusedException.Of(failed)));
            return (false, false);
        }
        running = process;
        // A Stop that came as it started found nothing to end.
        if (stopped)
        {
            ChildProcesses.Kill(process);
        }
        bool fileInUse = false;
        ConcurrentQueue<string> untold = new();
        try
        {
            Task heard = ChildProcesses.Hear(process, Heard, Heard);
            await process.WaitForExitAsync();
            await heard;
            // Lines the window has yet to run are told now: the caller reads what the command said once this returns.
            Tell();
            return (process.ExitCode == 0, fileInUse);
        }
        finally
        {
            running = null;
            process.Dispose();
        }

        void Heard(string line)
        {
            if (line.Contains(InUse, StringComparison.Ordinal))
            {
                fileInUse = true;
            }
            untold.Enqueue(line);
            UiThread.Post(Tell);
        }

        void Tell()
        {
            while (untold.TryDequeue(out string? line))
            {
                Line?.Invoke(this, Words.Verbatim(line));
            }
        }
    }
}
