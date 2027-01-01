namespace Passenger.Core;

/// <summary>Whether Passenger runs a folder's own code: its MSBuild targets, analyzers, generators and restore, its
/// TypeScript, ESLint and Prettier, the programs its Git configuration names, a dotnet its global.json names, Godot's
/// editor on its native extensions, its built assemblies in a previewer. One answer per folder, a folder trusted with
/// every folder under it: the person's, which the App keeps in their state and gives here (<see cref="Trust"/>), and
/// every folder's in a process nobody is asked in (<see cref="TrustEverything"/>). A folder in a Git repository is trusted
/// with the whole repository (<see cref="FolderToTrust"/>), whose build files its builds take in. A trust given stands
/// until the person takes it back (<see cref="TakeBack"/>). Any thread.</summary>
public static partial class WorkspaceTrust
{
    private static readonly Lock Gate = new();
    private static TrustedFolders folders = TrustedFolders.None;

    /// <summary>Whether a folder (or a file) is trusted: under a folder trusted, or anywhere in a process that trusts
    /// every folder but one held to the person's answer (<see cref="Ask"/>).</summary>
    public static bool Trusts(string folder) => Volatile.Read(ref folders).Trusts(folder);

    /// <summary>The gate every MSBuild question or target run of a folder's project goes through before it starts (the App's
    /// MSBuildQuestions: a workload's question, a listing of devices, an installer), whoever asks and whatever the window
    /// holds of the project (a kept evaluation): one on a path not trusted is refused, <see cref="UntrustedFolderException"/>
    /// saying <see cref="Untrusted"/>.</summary>
    public static void Check(string path)
    {
        if (!Trusts(path))
        {
            throw new UntrustedFolderException(path);
        }
    }

    /// <summary>Whether this process trusts every folder: nobody is here to ask.</summary>
    public static bool TrustsEverything => Volatile.Read(ref folders).Everything;

    /// <summary>The trust changed: a folder was trusted or taken back, or the process came to trust every folder. Raised on
    /// the thread that changed it.</summary>
    public static event EventHandler? Changed;

    /// <summary>Every folder trusted from now on, but one held to the person's answer: a Passenger nobody sees (an agent's
    /// own, a screenshot's) and a test run, where whoever started it chose the folder; none more in one that trusts one
    /// folder alone (<see cref="TrustOnly"/>).</summary>
    public static void TrustEverything() => Change(now => now.Only ? now : now with { Everything = true });

    /// <summary>Folders trusted from now on, each with every folder under it, a folder in a Git repository trusting the
    /// repository (<see cref="FolderToTrust"/>): the person's answer, and those their state keeps. Canonical paths.</summary>
    public static void Trust(params IEnumerable<string> trusted)
    {
        string[] folders = [.. trusted.Select(FolderToTrust)];
        Change(now => now.Only ? now : now.With(folders));
    }

    /// <summary>The folder trusting <paramref name="folder"/> trusts: the top of the Git repository holding it
    /// (<see cref="RepositoryOf"/>), as MSBuild takes the build files above a project (Directory.Build.props,
    /// Directory.Packages.props) from anywhere in it, else the folder itself. A canonical path.</summary>
    public static string FolderToTrust(string folder) => RepositoryOf(folder) ?? folder;

    /// <summary>Whether trusting a folder trusts it alone, no Git repository above it holding it (<see cref="FolderToTrust"/>):
    /// what Passenger made for the person (a new solution, a clone) is trusted as it is made only where it does, as only
    /// the person trusts a repository it is in. A canonical path, there or not yet.</summary>
    public static bool TrustsAlone(string folder) => PathNames.Same(FolderToTrust(folder), folder);

    /// <summary>The one rule a linked worktree is trusted by: as its repository is, the folder git keeps it in
    /// (<paramref name="repository"/>, its common folder, which trusting the main worktree trusts), never as another of its
    /// worktrees happens to be, and only where trusting it would trust it alone (<see cref="TrustsAlone"/>); never one the
    /// person said not to trust (<see cref="Decline"/>), whatever else they trust. Canonical paths.</summary>
    public static bool TrustsWorktree(string worktree, string repository) =>
        !Volatile.Read(ref folders).Declines(worktree) && (Trusts(worktree) || Trusts(repository) && TrustsAlone(worktree));

    /// <summary>Folders the person said not to trust, each by the folder the question named (<see cref="FolderToTrust"/>), with
    /// every folder under it: their answer, and those their state keeps. It stands, against a trust given around it before
    /// and one lent, until they trust that folder or one around it (<see cref="Trust"/>), or take the answer back
    /// (<see cref="Forget"/>). Canonical paths.</summary>
    public static void Decline(params IEnumerable<string> declined)
    {
        string[] given = [.. declined.Select(FolderToTrust)];
        Change(now => now.Declining(given));
    }

    /// <summary>What the person answered for a folder they did not trust (<see cref="Decline"/>), taken back. A canonical path.</summary>
    public static void Forget(string folder)
    {
        string named = FolderToTrust(folder);
        Change(now => now with { Declined = [.. now.Declined.Where(f => !PathNames.Same(f, named))] });
    }

    /// <summary>This process trusts one folder alone from now on, not the repository that holds it, nor what its solution
    /// reaches outside it (<see cref="Lend"/>), though a build of that solution takes such a project in, as any trusted
    /// solution's does: a Passenger that answers about one worktree. A canonical path.</summary>
    public static void TrustOnly(string folder) => Change(_ => TrustedFolders.None.With([folder]) with { Only = true });

    /// <summary>The top of the Git work tree holding a folder, the outermost where one holds another (a submodule in its
    /// superproject, a clone in another's folder): the highest of <see cref="WorkTreeTops"/>. A canonical path, or null.</summary>
    public static string? RepositoryOf(string folder) => WorkTreeTops(folder).LastOrDefault();

    /// <summary>The top of the Git work tree holding a folder, the innermost where one holds another (a worktree or a
    /// submodule inside its repository's folder, a clone in another's): its own checkout's, as git names its top, the
    /// nearest of <see cref="WorkTreeTops"/>. A canonical path, or null.</summary>
    public static string? WorkTreeOf(string folder) => WorkTreeTops(folder).FirstOrDefault();

    /// <summary>The tops of the Git work trees holding a folder, the nearest first: each folder of the walk up
    /// (<see cref="FoldersUp"/>) with a <c>.git</c> folder or a <c>.git</c> file naming one (a worktree's, a submodule's),
    /// read by Passenger, never asked of git. Never the home folder, a folder holding it or a disk's root.</summary>
    public static IEnumerable<string> WorkTreeTops(string folder)
    {
        if (!Path.IsPathFullyQualified(folder))
        {
            yield break;
        }
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string? canonicalHome = home.Length > 0 ? PathNames.Canonical(home) : null;
        foreach (string at in FoldersUp.From(Path.TrimEndingDirectorySeparator(folder)))
        {
            if (Path.GetDirectoryName(at) is null || canonicalHome is not null && PathNames.Within(canonicalHome, at))
            {
                yield break;
            }
            if (FoldersUp.Found(at, ".git") is { } git && (Directory.Exists(git) || NamesGitFolder(git)))
            {
                yield return at;
            }
        }
    }

    /// <summary>A folder the person trusted, and every folder trusted under it, no longer trusted from now on: what runs of
    /// its code is the caller's to end. A folder above it still trusted, or one lent, keeps it trusted. A canonical path.</summary>
    public static void TakeBack(string folder) => Change(now => now.Without(folder));

    /// <summary>The folders a trusted workspace whose own folder is <paramref name="open"/> reaches outside it (its solution's
    /// projects beside it), trusted while it is open, in place of those it lent before; none lets them go. Canonical paths;
    /// one no workspace may lend (<see cref="Lends"/>) is refused, whoever asks.</summary>
    public static void Lend(object workspace, string open, IEnumerable<string> reached)
    {
        string[] folders = [.. reached.Where(f => Lends(f, open))];
        Change(now => now.Lending(workspace, folders));
    }

    /// <summary>Whether a workspace whose own folder is <paramref name="open"/> may lend its trust to <paramref name="folder"/>,
    /// a folder of one of its projects outside it: never a disk's root, the home folder or a folder holding it, nor a folder
    /// holding <paramref name="open"/>, each of which would trust what the person never chose; none in a process that trusts
    /// one folder alone (<see cref="TrustOnly"/>). Canonical paths.</summary>
    public static bool Lends(string folder, string open) => !Volatile.Read(ref folders).Only && WhyNotLent(folder, open) is null;

    /// <summary>Why a workspace whose own folder is <paramref name="open"/> may not lend its trust to <paramref name="folder"/>
    /// (<see cref="Lends"/>); null where it may. Canonical paths.</summary>
    public static Unlent? WhyNotLent(string folder, string open)
    {
        if (!Path.IsPathFullyQualified(folder))
        {
            return Unlent.Relative;
        }
        if (Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(folder)) is null)
        {
            return Unlent.Root;
        }
        if (PathNames.Within(open, folder))
        {
            return Unlent.HoldsOpen;
        }
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return home.Length > 0 && PathNames.Within(PathNames.Canonical(home), folder) ? Unlent.HoldsHome : null;
    }

    /// <summary>A folder held to the person's answer while the hold lasts, in a process that trusts every other: a test's
    /// own folder, a screenshot asked to open untrusted. A canonical path.</summary>
    public static IDisposable Ask(string folder)
    {
        Change(now => now with { Asked = [.. now.Asked, folder] });
        return new Asking(folder);
    }

    private static void Change(Func<TrustedFolders, TrustedFolders> change)
    {
        lock (Gate)
        {
            TrustedFolders next = change(folders);
            if (next.Equals(folders))
            {
                return;
            }
            Volatile.Write(ref folders, next);
        }
        Changed?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>Whether a <c>.git</c> file names a git folder, as a worktree's and a submodule's do (<c>gitdir: …</c>);
    /// never opened where it only looks like a file (a FIFO, whose open waits for a writer).</summary>
    private static bool NamesGitFolder(string file)
    {
        if (FileKinds.Of(file) is not (null or FileKind.File))
        {
            return false;
        }
        try
        {
            using FileStream stream = new(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            Span<byte> start = stackalloc byte[GitFolderNamed.Length];
            return stream.ReadAtLeast(start, start.Length, throwOnEndOfStream: false) == start.Length && start.SequenceEqual(GitFolderNamed);
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>How a <c>.git</c> file begins that names a git folder.</summary>
    private static ReadOnlySpan<byte> GitFolderNamed => "gitdir:"u8;

    private static int IndexOf(IReadOnlyList<string> asked, string folder)
    {
        for (int at = 0; at < asked.Count; at++)
        {
            if (ReferenceEquals(asked[at], folder))
            {
                return at;
            }
        }
        return -1;
    }

    private sealed class Asking(string folder) : IDisposable
    {
        private int disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) == 0)
            {
                Change(now => IndexOf(now.Asked, folder) is int at and >= 0 ? now with { Asked = [.. now.Asked.Take(at), .. now.Asked.Skip(at + 1)] } : now);
            }
        }
    }
}

/// <summary>Why a workspace lends a folder none of its trust (<see cref="WorkspaceTrust.WhyNotLent"/>).</summary>
public enum Unlent
{
    /// <summary>The folder is named by no full path.</summary>
    Relative,

    /// <summary>The folder is a disk's root.</summary>
    Root,

    /// <summary>The folder is the open folder or holds it.</summary>
    HoldsOpen,

    /// <summary>The folder is the home folder or holds it.</summary>
    HoldsHome,
}

/// <summary>A run of a folder's code refused at <see cref="WorkspaceTrust.Check"/>: the path is not trusted.</summary>
public sealed class UntrustedFolderException(string path) : InvalidOperationException(WorkspaceTrust.Untrusted.English), IWordedFailure
{
    public Words Why => WorkspaceTrust.Untrusted;

    /// <summary>The path refused.</summary>
    public string Path { get; } = path;
}

/// <summary>Folders trusted, each with every folder under it, and whether every other is too but those held to the
/// person's answer.</summary>
public sealed record TrustedFolders
{
    public static TrustedFolders None { get; } = new();

    /// <summary>Whether every folder is trusted that is not held to the person's answer (<see cref="Asked"/>).</summary>
    public bool Everything { get; init; }

    /// <summary>The folders trusted, canonical.</summary>
    public IReadOnlyList<string> Roots { get; init; } = [];

    /// <summary>The folders whose trust is the person's answer alone, where <see cref="Everything"/> trusts the rest.</summary>
    public IReadOnlyList<string> Asked { get; init; } = [];

    /// <summary>The folders the person said not to trust, canonical.</summary>
    public IReadOnlyList<string> Declined { get; init; } = [];

    /// <summary>Whether <see cref="Roots"/> alone are trusted, whatever they reach.</summary>
    public bool Only { get; init; }

    /// <summary>The folders trusted workspaces reach outside their own, each with the workspace that lent it.</summary>
    public IReadOnlyList<(object Workspace, string Folder)> Lent { get; init; } = [];

    /// <summary>These with a workspace's lent folders replaced.</summary>
    public TrustedFolders Lending(object workspace, IReadOnlyList<string> folders) => this with
    {
        Lent = [.. Lent.Where(l => !ReferenceEquals(l.Workspace, workspace)), .. folders.Distinct(PathNames.Comparer).Select(f => (workspace, f))],
    };

    /// <summary>Whether a path is trusted: as given, or as the file system names it (one reached through a link).</summary>
    public bool Trusts(string path)
    {
        if (TrustsAsGiven(path))
        {
            return true;
        }
        string canonical = FoundPaths.Canonical(path);
        return canonical != path && TrustsAsGiven(canonical);
    }

    /// <summary>These with more folders trusted, those trusted already (or under one, and not declined) passed over. A folder
    /// the person said not to trust before is declined no longer where it is one of them or under one, as this is what they
    /// said last; one around them stays declined but for them.</summary>
    public TrustedFolders With(IReadOnlyCollection<string> trusted)
    {
        List<string> roots = [.. Roots];
        string[] declined = [.. Declined.Where(f => !trusted.Any(t => Path.IsPathFullyQualified(t) && PathNames.Within(f, t)))];
        TrustedFolders next = this with { Roots = roots, Declined = declined };
        foreach (string folder in trusted)
        {
            if (folder.Length > 0 && Path.IsPathFullyQualified(folder) && (!roots.Any(r => PathNames.Within(folder, r)) || next.Declines(folder)))
            {
                roots.RemoveAll(r => PathNames.IsUnder(r, folder));
                roots.Add(Path.TrimEndingDirectorySeparator(folder));
            }
        }
        return roots.SequenceEqual(Roots) && declined.Length == Declined.Count ? this : next;
    }

    /// <summary>These with more folders the person said not to trust.</summary>
    public TrustedFolders Declining(IEnumerable<string> folders) =>
        this with { Declined = [.. Declined.Concat(folders.Where(f => f.Length > 0 && Path.IsPathFullyQualified(f))).Distinct(PathNames.Comparer)] };

    /// <summary>Whether the person said not to trust a folder, or one that holds it, and trusted none between.</summary>
    public bool Declines(string folder) =>
        Declined.Any(f => PathNames.Within(folder, f) && !Roots.Any(r => PathNames.IsUnder(r, f) && PathNames.Within(folder, r)));

    /// <summary>These with a folder no longer trusted, nor any trusted under it.</summary>
    public TrustedFolders Without(string folder)
    {
        List<string> roots = [.. Roots.Where(r => !PathNames.Within(r, folder))];
        return roots.Count == Roots.Count ? this : this with { Roots = roots };
    }

    /// <summary>Whether a path as given is trusted: by the person's nearest answer, a no among them, whatever a workspace lends.</summary>
    private bool TrustsAsGiven(string path) => (Roots.Any(r => PathNames.Within(path, r)) || Lent.Any(l => PathNames.Within(path, l.Folder))) && !Declines(path)
        || Everything && !Asked.Any(a => PathNames.Within(path, a));

    public bool Equals(TrustedFolders? other) => other is not null && Everything == other.Everything && Only == other.Only && Declined.SequenceEqual(other.Declined)
        && Roots.SequenceEqual(other.Roots) && Asked.SequenceEqual(other.Asked)
        && Lent.Count == other.Lent.Count && Lent.Zip(other.Lent).All(p => ReferenceEquals(p.First.Workspace, p.Second.Workspace) && p.First.Folder == p.Second.Folder);

    public override int GetHashCode() => HashCode.Combine(Everything, Roots.Count, Asked.Count);
}
