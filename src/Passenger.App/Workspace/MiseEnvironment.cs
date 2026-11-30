using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Workspace;

/// <summary>The open folder's tools as mise answers for it: asked when the folder starts trusted or comes to be trusted,
/// the answer kept for what Passenger starts there (<see cref="Mise"/>), and taken again when a config mise read changes,
/// a config comes or goes, or an install does (<see cref="ProjectSession.MiseChanged"/> then, for the language server and
/// the evaluations to start again on it). A refusal is kept too, for the banner's words.</summary>
public sealed class MiseEnvironment(ProjectSession session) : IDisposable
{
    private readonly List<WatchedFile> watching = [];
    private WatchedTree? installs;
    private MiseAnswer? answer;
    private int asks;

    /// <summary>The answer kept, mise's or its refusal; null until asked.</summary>
    public MiseAnswer? Answer => answer;

    /// <summary>Whether mise was asked, answered or refused; the first ask is the session's alone.</summary>
    public bool Asked => answer is not null;

    /// <summary>Whether mise gave an environment for the folder.</summary>
    public bool Answers => answer is { Asked: true };

    /// <summary>Asks mise for the folder and keeps its answer, unless a later ask began or the folder is gone or no longer
    /// trusted; one that moves the dotnet the folder takes or its environment, asked after the first, tells the session.</summary>
    public async Task AskAsync(bool first)
    {
        string folder = session.Folder!;
        int mine = ++asks;
        DotnetFound? before = first ? null : Dotnet.Find(folder);
        MiseVariables? had = answer?.Variables;
        MiseAnswer read = await BackgroundWork.Run(() => Mise.AskAsync(folder));
        if (mine != asks || session.IsEnded || !session.Trusted)
        {
            return;
        }
        answer = read;
        Mise.Keep(folder, read);
        Watch();
        string? said = await BackgroundWork.Run(() => Refusals.Mise(read, folder));
        if (session.IsEnded)
        {
            return;
        }
        session.MiseAnswerChanged(new MiseChange(!first && (before != Dotnet.Find(folder) || !Same(had, read.Variables)), said));
    }

    /// <summary>Lets go of the answer and its watches: the folder's trust was taken back, mise was turned off, or its
    /// program moved.</summary>
    public void Forget()
    {
        asks++;
        answer = null;
        Mise.Forget(session.Folder);
        Watch();
    }

    /// <summary>Files the folder's index saw come or go: a config mise reads by name has it asked again.</summary>
    public void CameAndWent(IReadOnlyList<string> came, IReadOnlyList<string> gone)
    {
        if (came.Concat(gone).Any(Names))
        {
            Again();
        }
    }

    /// <summary>The settings of mise changed: a program named elsewhere or mise turned off or on asks again (off, what was
    /// kept is let go of and the session told); what reaches what Passenger starts changed with the answer kept.</summary>
    public void Follow(bool wasUsed, string? wasNamed, bool used, string? named, bool elseMoved)
    {
        if (wasUsed != used || !PathNames.Same(wasNamed ?? string.Empty, named ?? string.Empty))
        {
            Forget();
            if (used)
            {
                Again();
            }
            else
            {
                session.MiseAnswerChanged(new MiseChange(Moved: true, Said: null));
            }
        }
        else if (elseMoved && Answers)
        {
            session.MiseAnswerChanged(new MiseChange(Moved: true, Said: null));
        }
    }

    /// <summary>Whether a file is one mise reads by its name alone.</summary>
    public static bool Names(string path) =>
        Mise.ConfigNames.Contains(Path.GetFileName(path), PathNames.NamesIn(Path.GetDirectoryName(path) ?? path)) || Path.GetFileName(path) == "config.toml" && Path.GetFileName(Path.GetDirectoryName(path)) == ".mise";

    /// <summary>Watches what has the answer taken again: each config mise read, and its installs' folder.</summary>
    private void Watch()
    {
        foreach (WatchedFile file in watching)
        {
            file.Dispose();
        }
        watching.Clear();
        installs?.Dispose();
        installs = null;
        foreach (string config in answer?.Configs ?? [])
        {
            if (File.Exists(config))
            {
                watching.Add(new WatchedFile(config, "mise", _ => { Again(); return true; }, asSeen: true));
            }
        }
        if (Mise.Used && Mise.Installs() is { } root && Directory.Exists(root))
        {
            installs = new MiseInstalls(root, Again);
        }
    }

    /// <summary>Asks again on the window's thread, telling the session what moved.</summary>
    private void Again() => UiThread.Post(() =>
    {
        if (!session.IsEnded && session.Trusted)
        {
            IdeErrors.Observe(AskAsync(first: false));
        }
    });

    /// <summary>Whether two of mise's environments say the same.</summary>
    private static bool Same(MiseVariables? one, MiseVariables? two) => one is null ? two is null : two is not null
        && one.Variables.Count == two.Variables.Count && one.Variables.All(pair => two.Variables.TryGetValue(pair.Key, out string? value) && value == pair.Value);

    public void Dispose()
    {
        asks++;
        Mise.Forget(session.Folder);
        foreach (WatchedFile file in watching)
        {
            file.Dispose();
        }
        watching.Clear();
        installs?.Dispose();
    }

    /// <summary>Mise's installs folder, its tools' folders each on its own (what is under an install is passed over), and
    /// the folder itself, for a tool installed or removed by hand.</summary>
    private sealed class MiseInstalls : WatchedTree
    {
        private readonly Action moved;
        private bool changed;

        public MiseInstalls(string root, Action moved) : base(root, FolderWatching.Platform, eachFolder: true)
        {
            this.moved = moved;
            Begin();
        }

        protected override string Shown => $"mise's installs: the watcher of {Top}";

        /// <summary>Nothing drawn waits on mise's installs.</summary>
        protected override bool WalksApart => true;

        protected override bool Kept(string path) => PathNames.Same(path, Top) || IsTool(path);

        protected override bool Records(string at, string name, bool folder) => !PathNames.Same(at, Top) || folder;

        protected override Notice Noticed(string path, bool created) =>
            PathNames.Same(path, Top) || IsTool(path) || (Path.GetDirectoryName(path) is { } parent && IsTool(parent))
                ? new Notice(Takes: true, Counts: true, PathNames.Canonical(path))
                : default;

        protected override void Take(string path, bool created, Notice notice) => changed = true;

        protected override FolderChanges? Gathered(bool lost, bool overflowed)
        {
            bool any = changed || lost || overflowed;
            changed = false;
            return any ? new FolderChanges(new HashSet<string>(), Structure: false, Projects: false, Git: false) : null;
        }

        protected override void Hand(FolderChanges changes)
        {
            if (!IsDisposed)
            {
                moved();
            }
        }

        protected override void Unwatched(string at, Exception error) =>
            IdeErrors.Write($"mise's installs are not watched in {at}: {OutOfWatches(error) ?? error.Message}");

        /// <summary>Whether a path is one of the tools' folders, in the installs' own.</summary>
        private bool IsTool(string path) => Path.GetDirectoryName(path) is { } parent && PathNames.Same(parent, Top);
    }
}

/// <summary>Mise's answer for the folder changed: whether what chose the folder's dotnet or its environment must start
/// again (never after the first answer, which nothing started before), and what the banner says of it, null for nothing.</summary>
public sealed record MiseChange(bool Moved, string? Said);
