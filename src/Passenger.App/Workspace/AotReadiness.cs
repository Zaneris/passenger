using System.Security.Cryptography;
using System.Text.Json;
using Passenger.App.Packages;
using Passenger.App.State;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Host;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App.Workspace;

/// <summary>What the native AOT compiler found in a project's program as it was last built, whether its memory's bound cut the
/// look short (<paramref name="Partial"/>) or kept what was found from being led back to calls (<paramref name="LedBack"/>), the hash of what it was given (<see cref="AotCompiler.Hash"/>), the calls that bring what was found in packages, and the
/// hash of what was compiled of those calls' files.</summary>
public sealed record AotProgram(string Project, string Hash, bool Partial, bool LedBack, long Held, IReadOnlyList<AotFinding> Findings, IReadOnlyList<AotCall> Calls, IReadOnlyList<AotUnplaced> Unplaced, IReadOnlyDictionary<string, string> Sources);

/// <summary>Whether the folder's programs to be published with native AOT work so, as the compiler's own analysis of each
/// whole program says: looked at in the background after a build that succeeds, with nothing published, restored or
/// downloaded, one program at a time whatever windows Passenger has. Given up as soon as the person builds, runs, tests or
/// debugs, until the next build; a program built to what it was is not looked at again. A window's-thread object, whose
/// looks hold no screenshot and no test.</summary>
public sealed class AotReadiness
{
    /// <summary>How long after a build its looks wait, for the start it was made for to have the machine first.</summary>
    private static readonly TimeSpan Settling = TimeSpan.FromSeconds(3);

    /// <summary>One look at a time in the whole of Passenger.</summary>
    private static readonly SemaphoreSlim Turn = new(1, 1);

    private readonly Func<(string? Folder, WorkspaceModel? Workspace, IReadOnlyList<ProjectModel> Projects)> open;
    private readonly string state;
    private readonly Func<bool> on;
    private readonly Debounce waiting;

    /// <summary>Each program's build as last looked at, so a build that left it as it was asks MSBuild nothing.</summary>
    private readonly Dictionary<string, FileStamp> looked = new(PathNames.Comparer);
    private CancellationTokenSource? looking;

    /// <summary>Each file edited since the last build that ended well began, as that build read it, and those edited since one
    /// under way began.</summary>
    private Dictionary<string, TextSnapshot> edited = new(PathNames.Comparer);
    private Dictionary<string, TextSnapshot>? building;

    /// <param name="open">The folder open, its workspace and projects as they stand.</param>
    /// <param name="state">The state folder in whose cache what was found is kept, by project.</param>
    /// <param name="on">Whether the person has it on.</param>
    public AotReadiness(Func<(string? Folder, WorkspaceModel? Workspace, IReadOnlyList<ProjectModel> Projects)> open, string state, Func<bool> on)
    {
        (this.open, this.state, this.on) = (open, state, on);
        waiting = new Debounce(Settling, () =>
        {
            if (Starting())
            {
                waiting!.Restart();
            }
            else
            {
                Look();
            }
            return Task.CompletedTask;
        }, unheld: "a look through a whole program takes many seconds, and nothing on screen waits for it");
    }

    /// <summary>Whether a build or a start is under way, which a look waits out.</summary>
    public Func<bool> Starting { get; set; } = static () => false;

    /// <summary>The most memory a look may take; a test's own where it gives one.</summary>
    public long Bound { get; set; } = AotCompiler.Bound;

    /// <summary>Whether programs are being looked through now.</summary>
    public bool IsLooking => looking is { IsCancellationRequested: false };

    /// <summary>Whether what was found is of the programs as they were last built: no look is waiting or under way.</summary>
    public bool IsSettled => !waiting.IsWaiting && !IsLooking;

    /// <summary>What was found in each program looked at, as it was last built.</summary>
    public IReadOnlyList<AotProgram> Now { get; private set; } = [];

    /// <summary><see cref="Now"/> changed.</summary>
    public event EventHandler? Changed;

    /// <summary>A build succeeded: the programs it made anew are looked at soon.</summary>
    public void Built()
    {
        UiThread.Check();
        Stop();
        (edited, building) = (building ?? edited, null);
        if (on())
        {
            waiting.Restart();
        }
    }

    /// <summary>A build begins: what is edited from now on is not in it.</summary>
    public void Building() => building = new Dictionary<string, TextSnapshot>(PathNames.Comparer);

    /// <summary>An open file was edited, <paramref name="before"/> its text until then.</summary>
    public void Edited(string path, TextSnapshot before)
    {
        edited.TryAdd(path, before);
        building?.TryAdd(path, before);
    }

    /// <summary>What was found in one project's program, whole; null where it was not looked at, or not to its end.</summary>
    public AotProgram? Whole(string project) => Now.FirstOrDefault(p => !p.Partial && PathNames.Same(p.Project, project));

    /// <summary>What stands in an open file, whose text is <paramref name="now"/>: each entry at its code as edits since the build
    /// have moved it. None for a file whose text the build did not read, as its lines are not known.</summary>
    public async Task<IReadOnlyList<AotEntry>> InAsync(string path, TextSnapshot now, CancellationToken cancel)
    {
        UiThread.Check();
        AotProgram[] of = [.. Now.Where(p => p.Sources.ContainsKey(path))];
        TextSnapshot? before = edited.GetValueOrDefault(path);
        return of.Length == 0 ? [] : await BackgroundWork.Run(() => In(path, of, before, now), cancel);
    }

    /// <summary>Each file edited since the last build began, as that build read it, for a reading off the window's thread.</summary>
    public Dictionary<string, TextSnapshot> Edits => new(edited, PathNames.Comparer);

    /// <summary>What programs have in a file (<see cref="InAsync"/>), <paramref name="before"/> its text as built where it was
    /// edited since.</summary>
    public static IReadOnlyList<AotEntry> In(string path, IReadOnlyList<AotProgram> programs, TextSnapshot? before, TextSnapshot now)
    {
        TextSnapshot? built = before ?? (programs.Any(p => IsAsBuilt(path, p.Sources[path])) ? now : null);
        return built is null ? [] : AotEntry.In(path, programs, built, now);
    }

    private static bool IsAsBuilt(string path, string hash)
    {
        try
        {
            byte[] file = File.ReadAllBytes(path);
            return hash == Convert.ToHexString(hash.Length == 64 ? SHA256.HashData(file) : SHA1.HashData(file));
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>A build, a run, tests or a debug session begin: a look under way ends at once, one waiting waits on.</summary>
    public void GiveWay()
    {
        UiThread.Check();
        looking?.Cancel();
        if (waiting.IsWaiting)
        {
            waiting.Restart();
        }
    }

    /// <summary>The folder closes, or the person turned it off: nothing is looked at, nor said, any more.</summary>
    public void End()
    {
        Stop();
        looked.Clear();
        if (Now.Count > 0)
        {
            Now = [];
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private void Stop()
    {
        waiting.Stop();
        looking?.Cancel();
    }

    private void Look()
    {
        (string? folder, WorkspaceModel? workspace, IReadOnlyList<ProjectModel> projects) = open();
        if (folder is null || !on())
        {
            return;
        }
        CancellationTokenSource cancel = looking = new();
        Dictionary<string, FileStamp> before = new(looked, PathNames.Comparer);
        IdeErrors.Observe(LookedAsync());

        async Task LookedAsync()
        {
            try
            {
                await BackgroundWork.Unheld(() => EachAsync(folder, workspace, projects, before, left => UiThread.Post(() => Leave(left)), found => UiThread.Post(() => Take(found)), cancel.Token), cancel.Token);
            }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested)
            {
                IdeErrors.Write("The look for what native AOT can't do was given up until the next build");
            }
            finally
            {
                // Posted behind what it found.
                UiThread.Post(() => looking = looking == cancel ? null : looking);
            }

            void Leave(IReadOnlyList<string> aot)
            {
                if (!cancel.IsCancellationRequested && Now.Any(p => !aot.Contains(p.Project, PathNames.Comparer)))
                {
                    Now = [.. Now.Where(p => aot.Contains(p.Project, PathNames.Comparer))];
                    Changed?.Invoke(this, EventArgs.Empty);
                }
            }

            void Take((AotProgram Program, FileStamp? Built) found)
            {
                if (cancel.IsCancellationRequested)
                {
                    return;
                }
                if (found.Built is { } built)
                {
                    looked[found.Program.Project] = built;
                }
                Now = [.. Now.Where(p => !PathNames.Same(p.Project, found.Program.Project)), found.Program];
                Changed?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    private async Task EachAsync(string folder, WorkspaceModel? workspace, IReadOnlyList<ProjectModel> projects, Dictionary<string, FileStamp> before,
        Action<IReadOnlyList<string>> left, Action<(AotProgram Program, FileStamp? Built)> found, CancellationToken cancel)
    {
        ProjectModel[] aot = [.. projects.Where(p => p.Exists && string.Equals(p.Property(MSBuildNames.PublishAot), "true", StringComparison.OrdinalIgnoreCase))];
        left([.. aot.Select(p => p.Path)]);
        foreach (ProjectModel project in aot)
        {
            FileStamp? built = project.Property(CarriedProperties.TargetPath) is { } target ? FileStamp.Of(target) : null;
            if (built is { } stamp && before.TryGetValue(project.Path, out FileStamp known) && known == stamp)
            {
                continue;
            }
            await Turn.WaitAsync(cancel).ConfigureAwait(false);
            try
            {
                if (await ProgramAsync(folder, workspace, project, cancel).ConfigureAwait(false) is { } program)
                {
                    found((program, built));
                }
            }
            catch (Exception failed) when (failed is ProjectHostFailed or IOException or UnauthorizedAccessException || ChildFailures.Of(failed))
            {
                IdeErrors.Write($"{project.Name} could not be looked through for native AOT: {(failed is ProjectHostFailed host ? host.Why.English : failed.Message)}");
            }
            finally
            {
                Turn.Release();
            }
        }
    }

    /// <summary>What is found in one program: as kept where it was built to the same, else by a look through it.</summary>
    private async Task<AotProgram?> ProgramAsync(string folder, WorkspaceModel? workspace, ProjectModel project, CancellationToken cancel)
    {
        if (!WorkspaceTrust.Trusts(folder))
        {
            return null;
        }
        string name = FileNames.Hash(project.Path, 16), kept = StateStore.CacheIn(state, "aot", name + ".json");
        string own = Path.Combine(UserTemporary.OfThisProcess(UserTemporary.Own(UserTemporary.Of(state, UserTemporary.AotLooks))), name);
        ProjectHost host = await ProjectHosts.ForAsync(folder, cancel).ConfigureAwait(false);
        AotArgumentsAnswer answer = await host.AotArgumentsAsync(new AotArgumentsParams(project.Path, ProjectModels.Properties(workspace, project), project.TargetFrameworks.Count > 1 ? project.RunFramework : null, own), cancel)
            .ConfigureAwait(false);
        if (answer is not { Compiler: { } compiler, Arguments: { } written })
        {
            IdeErrors.Write($"{project.Name} was not looked through for native AOT: {answer.Problem}");
            return null;
        }
        string[] arguments = await File.ReadAllLinesAsync(written, cancel).ConfigureAwait(false);
        string at = Path.GetDirectoryName(project.Path)!, hash = AotCompiler.Hash(arguments, at, PackageFolders.All, own);
        if (Kept(kept) is { Calls: not null, Unplaced: not null, Sources: not null } known && known.Hash == hash && PathNames.Same(known.Project, project.Path))
        {
            IdeErrors.Write($"{project.Name} is the program last looked through for native AOT, {Numbers.Said(known.Findings.Count)} findings in it");
            return known;
        }
        AotLook look = await AotCompiler.LookAsync(compiler, arguments, at, PackageFolders.IdOf, own, Kept(kept) is { Calls: not null } last && PathNames.Same(last.Project, project.Path) ? (last.LedBack, last.Held) : null, Bound, cancel).ConfigureAwait(false);
        if (look.Problem is { } problem)
        {
            IdeErrors.Write($"{project.Name} could not be looked through for native AOT: {problem}");
            return null;
        }
        IdeErrors.Write($"{project.Name} was looked through for native AOT in {Durations.Said(look.Took)}, holding {Sizes.Said(look.Held)} at most: {Numbers.Said(look.Findings.Count)} findings"
            + (look.Partial ? ", a part of them, as it was cut short by the memory it may take" : look.LedBack ? string.Empty : ", with no calls that bring them in, as that takes more memory than it may"));
        AotProgram program = new(project.Path, hash, look.Partial, look.LedBack, look.Held, look.Findings, look.Calls, look.Unplaced, look.Sources);
        Directory.CreateDirectory(Path.GetDirectoryName(kept)!);
        AtomicFile.Write(kept, JsonSerializer.SerializeToUtf8Bytes(program));
        return program;
    }

    private static AotProgram? Kept(string file)
    {
        try
        {
            return File.Exists(file) ? JsonSerializer.Deserialize<AotProgram>(File.ReadAllBytes(file)) : null;
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or JsonException)
        {
            // Looked through again.
            return null;
        }
    }
}
