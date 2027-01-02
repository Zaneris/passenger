using System.Text.Json;
using System.Text.Json.Nodes;
using Avalonia.Controls;
using Passenger.App.Editors;
using Passenger.App.History;
using Passenger.App.State;
using Passenger.App.Vcs;
using Passenger.App.Welcome;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Vcs;

namespace Passenger.App;

/// <summary>The open folder gone from disk (a worktree removed by a coding agent's clean-up, a folder deleted or moved, a
/// drive unplugged): looked at twice, a moment apart, as a checkout or a rename may bring it back, then left as Close
/// Solution leaves one, the Welcome screen saying which went. A file with changes no save could take, or whose last save
/// went with the folder, stays open under a banner that saves it elsewhere, and the terminals stay, as what removed the
/// folder may run in one. Renamed, or a worktree git moved, the Welcome screen offers it where it is now; for a worktree it
/// offers the repository's others too, the main one first, each opening what the window had open.</summary>
public partial class MainWindow
{
    /// <summary>How long the folder found gone has to come back before it is taken for removed: a checkout or a script puts
    /// one in its place within it.</summary>
    private static readonly TimeSpan FolderComesBack = TimeSpan.FromSeconds(2);

    /// <summary>The same where the folder it was in is gone too, as with a drive unplugged or a share not reached for a
    /// moment.</summary>
    private static readonly TimeSpan DriveComesBack = TimeSpan.FromSeconds(10);

    /// <summary>What the window had open in a folder now gone: what it was opened as (its solution or project, else the
    /// folder), the working tree it was in, or none, and what it is found again by (<see cref="FolderPlace"/>).</summary>
    private sealed record GoneFolder(string Folder, string OpenedAs, Git? Tree, FolderPlace Stood)
    {
        /// <summary>What went, and how it is said: where the folder is now, it or one above it renamed; else the linked worktree it
        /// was in, where that has no .git any more, else the folder. Off the window's thread.</summary>
        public Went Read()
        {
            string? now = Directory.Exists(Folder) ? null : Stood.Renamed();
            (string path, Words said) = Tree is { } tree && IsLinked(tree) && WentWhole(tree)
                ? (tree.Root, WindowWords.WorktreeGone(Path.GetFileName(tree.Root), RecentRow.Home(tree.Root)))
                : (Folder, WindowWords.RecentGone(RecentRow.Home(Folder)));
            return new Went(path, now is null ? said : SaidMoved(now), now);
        }

        public Words SaidMoved(string now) => WindowWords.FolderMoved(path: RecentRow.Home(Folder), now: RecentRow.Home(now));

        /// <summary>Whether the folder was removed: it is not there, or it was in a worktree Git let go of, and neither what
        /// was open in it nor any file at its top is. Off the window's thread.</summary>
        public bool IsRemoved => Missing() && RemoteVolume.Of(Folder)?.Answers() != false;

        /// <summary>Whether the disk says so, as it does of every folder of a share whose host is away.</summary>
        private bool Missing()
        {
            try
            {
                return !Directory.Exists(Folder)
                    || Tree is { } tree && IsLinked(tree) && WentWhole(tree) && !Directory.Exists(tree.GitDir)
                        && !File.Exists(OpenedAs) && !Directory.EnumerateFiles(Folder).Any();
            }
            catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
            {
                // It went as its files were listed, or they can't be: whether it is there says which.
                return !Directory.Exists(Folder);
            }
        }

        /// <summary>Whether a linked worktree has no .git any more, which goes as Git begins to remove it.</summary>
        public static bool WentWhole(Git worktree) => !File.Exists(Path.Combine(worktree.Root, ".git"));
    }

    /// <summary>What went of a folder gone, how that is said, and where the folder is now, where that is known.</summary>
    private sealed record Went(string Path, Words Said, string? Now);

    /// <summary>The folder the window left as it was gone, or is asking about leaving; null once another opens.</summary>
    private GoneFolder? goneFolder;

    /// <summary>What went, as <see cref="GoneFolder.Read"/> read it, null until something did.</summary>
    private Went? went;

    /// <summary>The session's folder as it stood when it was opened, or was last back, to be found again by.</summary>
    private Task<FolderPlace>? stood;

    /// <summary>What the window had open in the folder it left as it was gone, which a folder writes down only as it is left:
    /// carried to its new place as it opens there (<see cref="CarryLeftOpenAsync"/>).</summary>
    private WorkspaceState? leftOpen;

    /// <summary>The session whose folder was found gone, what is heard of it passed over until it is back or left.</summary>
    private ProjectSession? goneFrom;

    /// <summary>The look at the folder under way, given up as the window takes another session or closes.</summary>
    private CancellationTokenSource? goneLook;

    /// <summary>What the session's folder was last opened as: kept once its solution is gone, which goes before the folder.</summary>
    private string? lastOpenedAs;

    /// <summary>The working tree the folder was last in: kept once it is gone, though the folder lie in another's.</summary>
    private Git? lastTree;

    /// <summary>The open files saved since they were opened, each with whether its last save went into a worktree being
    /// removed.</summary>
    private readonly Dictionary<OpenDocument, bool> saved = [];

    /// <summary>The banner's Open Worktree…, there while the window has none open and what went was in a repository.</summary>
    private Button? keptWorktrees;

    /// <summary>Whether the folder was found gone and is to be looked at again, for a test that brings it back meanwhile.</summary>
    public bool AwaitsFolder => goneFrom == session && goneLook is not null;

    /// <summary>What the banner of the files kept says, null while it says nothing.</summary>
    public string? KeptUnsavedSaid => GoneBanner.Said;

    /// <summary>Asks where to save a file kept, in the system's panel.</summary>
    public Func<OpenDocument, Task<string?>> PickSaveElsewhere
    {
        get => pickSaveElsewhere ?? PickSaveElsewhereAsync;
        set => pickSaveElsewhere = value;
    }

    private Func<OpenDocument, Task<string?>>? pickSaveElsewhere;

    private void AddFolderGone()
    {
        // Each link goes before those made earlier.
        keptWorktrees = GoneBanner.Link(ActionTitles.Worktrees, () => Request(AppActions.Worktrees));
        GoneBanner.Link(WindowWords.CloseWithoutSaving, () => IdeErrors.Observe(CloseKeptAsync()));
        GoneBanner.Link(WindowWords.SaveElsewhere, () => IdeErrors.Observe(SaveElsewhereAsync()));
        Editors.Opened += (_, document) => document.Saved += (_, _) => FollowSaved(document);
        Editors.Closed += (_, document) =>
        {
            saved.Remove(document);
            Editors.LeftBehind.Remove(document);
            ShowKeptUnsaved();
        };
        Editors.ActiveChanged += (_, _) => ShowKeptUnsaved();
        Closed += (_, _) => goneLook?.Cancel();
    }

    /// <summary>A session the window takes: nothing of the last one's folder is looked at any more, and one with a folder has
    /// the last gone forgotten, its worktrees offered no more.</summary>
    private void BindFolderGone(ProjectSession next)
    {
        goneLook?.Cancel();
        goneFrom = null;
        ForgetLook();
        (lastOpenedAs, lastTree) = (next.Workspace?.OpenedAs, null);
        if (next.Folder is null)
        {
            return;
        }
        goneFolder = null;
        // One made again where it was, and opened, is written as any other.
        foreach (OpenDocument document in Editors.LeftBehind.Keys.Where(d => PathNames.Within(d.Path, next.Folder)).ToList())
        {
            Editors.LeftBehind.Remove(document);
        }
        ShowKeptUnsaved();
        LeftOnWelcome(null, moved: false, null, []);
        KeepPlace(next.Folder);
        next.WorkspaceChanged += (_, _) => WhileBound(next, () =>
            lastOpenedAs = next.Workspace is { } now && !PathNames.Same(now.OpenedAs, now.Folder) ? now.OpenedAs : lastOpenedAs);
        next.Vcs.Changed += (_, _) => WhileBound(next, () => FollowTree(next));
    }

    private void KeepPlace(string folder) => stood = BackgroundWork.Run(() => FolderPlace.Of(folder));

    /// <summary>Git was read: a linked worktree it found no more, the folder in none or in another's now, may have been removed
    /// with something of its folder left, as Windows leaves what a program holds, so the folder is looked at.</summary>
    private void FollowTree(ProjectSession open)
    {
        if (lastTree is { } was && IsLinked(was) && !(open.Vcs.Repository is { } now && PathNames.Same(now.Root, was.Root)))
        {
            IdeErrors.Observe(LookTwiceAsync(open));
        }
        else
        {
            lastTree = open.Vcs.Repository ?? lastTree;
        }
    }

    /// <summary>Whether what was heard of the folder is of its going, so nothing of it is read: the window keeps what it
    /// shows until a second look says whether the folder is back.</summary>
    private bool FolderGoes(FolderChanges changes)
    {
        if (goneFrom != session && changes.Gone)
        {
            goneFrom = session;
            IdeErrors.Observe(LookTwiceAsync(session));
        }
        return goneFrom == session;
    }

    /// <summary>Whether a working tree is one linked to its repository's main one, which may be removed with its folder.</summary>
    private static bool IsLinked(Git tree) => !PathNames.Same(tree.GitDir, tree.CommonDir);

    private async Task LookTwiceAsync(ProjectSession open)
    {
        if (goneLook is { IsCancellationRequested: false })
        {
            return;
        }
        using CancellationTokenSource look = goneLook = new();
        // Held while it waits, so a screenshot or a test finds the window as the wait leaves it.
        using IDisposable held = BackgroundWork.Scope();
        GoneFolder folder = new(open.Folder!, lastOpenedAs ?? open.Folder!, lastTree, await stood!);
        Went? read;
        try
        {
            look.Token.ThrowIfCancellationRequested();
            read = await BackgroundWork.Run(Look);
            if (read is { } first && !look.IsCancellationRequested)
            {
                // Nothing is written into what may be left of it from now on.
                foreach (OpenDocument document in Editors.Documents.Where(d => PathNames.Within(d.Path, first.Path)))
                {
                    Editors.LeftBehind.TryAdd(document, null);
                }
                read = await BackgroundWork.Run(async () =>
                {
                    await Task.Delay(first.Now is not null || Directory.Exists(Path.GetDirectoryName(folder.Folder)) ? FolderComesBack : DriveComesBack, look.Token);
                    return Look();
                });
            }
        }
        catch (OperationCanceledException) when (look.IsCancellationRequested)
        {
            return;
        }
        finally
        {
            goneLook = goneLook == look ? null : goneLook;
        }
        if (session != open)
        {
            return;
        }
        if (read is not { } gone)
        {
            ForgetLook();
            lastTree = open.Vcs.Repository ?? lastTree;
            FolderBack(open);
            return;
        }
        IdeErrors.Write($"{folder.Folder} is gone: the window leaves it");
        (goneFrom, goneFolder, went) = (open, folder, gone);
        if (CloseSolution() is not null)
        {
            // Asked about what leaving it would end: the window stays on it until the person answers.
            status.Text = gone.Said;
        }

        Went? Look() => folder.IsRemoved ? folder.Read() : null;
    }

    /// <summary>The folder found gone is there again: read again whole, its watches made anew.</summary>
    private void FolderBack(ProjectSession open)
    {
        if (goneFrom == open)
        {
            (goneFrom, goneFolder) = (null, null);
            ForgetLook();
            // What is there now may be another folder made in its place.
            KeepPlace(open.Folder!);
            open.Watcher?.Returned();
        }
    }

    /// <summary>The files of a folder that may have gone are written again as any others are.</summary>
    private void ForgetLook()
    {
        foreach (OpenDocument document in Editors.LeftBehind.Where(left => left.Value is null).Select(left => left.Key).ToList())
        {
            Editors.LeftBehind.Remove(document);
        }
    }

    /// <summary>The window comes in front on a folder it was not left from, the person having kept it: back, it is read
    /// again.</summary>
    private async Task SeekFolderAsync()
    {
        if (goneFolder is { } folder && goneFrom is { } open && open == session && goneLook is null && await BackgroundWork.Run(() => !folder.IsRemoved) && session == open)
        {
            FolderBack(open);
        }
    }

    /// <summary>A file was saved: into a worktree Git is removing, the save may go with it.</summary>
    private void FollowSaved(OpenDocument document)
    {
        saved[document] = lastTree is { } tree && IsLinked(tree) && PathNames.Within(document.Path, tree.Root) && GoneFolder.WentWhole(tree);
        ShowKeptUnsaved();
    }

    /// <summary>An open file found deleted, its text as last saved: whether that save went into a worktree being removed, so
    /// what was typed is unsaved again and its tab stays.</summary>
    private bool WentWithSave(OpenDocument document)
    {
        if (!saved.GetValueOrDefault(document))
        {
            return false;
        }
        document.TakeUnsaved();
        return true;
    }

    /// <summary>The window leaves the folder at <paramref name="gone"/>: its files are written there no more, and one whose
    /// last save went as the folder did, lies in what is left of it or is still on its way there is unsaved again.</summary>
    private void LeaveBehind(string gone, bool away = false)
    {
        foreach (OpenDocument document in Editors.Documents.Where(d => PathNames.Within(d.Path, gone)))
        {
            Editors.LeftBehind[document] = gone;
            if (!document.IsModified && (document.Landing is { IsCompleted: false } || saved.TryGetValue(document, out bool going) && (going || !away && File.Exists(document.Path))))
            {
                document.TakeUnsaved();
            }
        }
        HoldLeftTexts(session.Folder!, went?.Now ?? session.Folder!);
    }

    /// <summary>The folders left while the share they lie on was away, whose files left open may be saved there once it is back.</summary>
    private readonly HashSet<string> leftAway = new(PathNames.Comparer);

    /// <summary>Leaves a folder whose share is away as one gone, asking the share nothing: no file is saved there, and one with
    /// changes stays open. Whether it did.</summary>
    private bool LeaveAway()
    {
        if (session is not { Volume.IsAway: true, Folder: { } folder })
        {
            return false;
        }
        leftAway.Add(folder);
        LeaveBehind(folder, away: true);
        return true;
    }

    /// <summary>The question whether the open folder's share is there, asked before its files are saved as it is left, where
    /// it isn't answered at once, as one that is there does; null where it is answered, or known to be away.</summary>
    private Task<bool>? AskedOfVolume()
    {
        if (session.Volume is not { IsAway: false } volume)
        {
            return null;
        }
        Task<bool> answers = volume.AnswersAsync();
        Synchronously.Run(() => answers.EndedWithin(RemoteVolume.AtOnce));
        return answers.IsCompleted ? null : answers;
    }

    /// <summary>Does what waits for that question's answer, unless the window took another folder meanwhile.</summary>
    private async Task OnceVolumeAskedAsync(Task<bool> answers, Func<Task> then)
    {
        ProjectSession open = session;
        using IDisposable held = BackgroundWork.Scope();
        await answers.Ended();
        if (session == open)
        {
            await then();
        }
    }

    /// <summary>What is typed in the files a folder gone left open is kept in the Local History of the folder where it is now,
    /// or, not known, where it was: the one it opens on next, should the session end first.</summary>
    private void HoldLeftTexts(string was, string now) =>
        unsavedTexts!.HoldFor(Editors.LeftBehind.Keys.Where(d => PathNames.IsUnder(d.Path, was)), () =>
        {
            LocalHistory history = LocalHistory.Open(now, StateFolder, HistoryKeeping);
            history.KeepsNew = settings.KeepLocalHistory;
            return history;
        }, path => PathNames.Moved(path, was, now));

    /// <summary>The folder gone was left: which went is said, its files with changes kept in their tabs, and a worktree's
    /// repository asked for its others to offer.</summary>
    private void ShowLeft(GoneFolder left)
    {
        status.Text = went!.Said;
        LeftOnWelcome(went.Said, went.Now is not null, null, []);
        ShowKeptUnsaved();
        if (left.Tree is { } tree)
        {
            IdeErrors.Observe(OfferWorktreesAsync(left, tree));
        }
    }

    /// <summary>The repository's worktrees that are there, offered on the Welcome screen, the main one first; nothing where
    /// the folder was in no worktree and there is none but its own.</summary>
    private async Task OfferWorktreesAsync(GoneFolder left, Git tree)
    {
        IReadOnlyList<WorktreeRow> rows = WorktreeRows(await Git.WorktreesAsync(tree.CommonDir));
        string[] places = [.. rows.Select(row => PathNames.Canonical(row.Worktree.Folder))];
        string? now = went!.Now ?? await BackgroundWork.Run(() => left.Stood.AmongTops(tree.Root, places));
        if (goneFolder != left || session.Folder is not null)
        {
            return;
        }
        if (went.Now is null && now is not null)
        {
            went = went with { Said = left.SaidMoved(now), Now = now };
            HoldLeftTexts(left.Folder, now);
            status.Text = went.Said;
        }
        // The one the folder is in now is offered as the folder's new place, not among the others.
        IReadOnlyList<WorktreeRow> others = [.. rows.Zip(places).Where(row => now is null || !PathNames.Within(now, row.Second)).Select(row => row.First)];
        if (others.All(row => PathNames.Same(PathNames.Canonical(row.Worktree.Folder), tree.Root)))
        {
            LeftOnWelcome(went.Said, now is not null, null, []);
            return;
        }
        string main = PathNames.Same(Path.GetFileName(tree.CommonDir), ".git") ? Path.GetDirectoryName(tree.CommonDir)! : tree.CommonDir;
        LeftOnWelcome(went.Said, now is not null, WelcomeWords.OtherWorktrees(Path.GetFileName(main)), WorktreeRow.Ordered(others));
    }

    /// <summary>Open There: what the window had open, where its folder is now. Trusted as its repository is only where git lists
    /// a linked worktree there and it is the one the window had; any other (a repository of its own, a worktree git has lost
    /// sight of) is asked about as one opened for the first time, before it opens, as only then does it open on what its
    /// .passenger keeps; the question closed unanswered leaves it offered.</summary>
    private async Task OpenMovedAsync()
    {
        if (goneFolder is not { } left || went?.Now is not { } now)
        {
            return;
        }
        if (left.Tree is { } tree && IsLinked(tree))
        {
            IReadOnlyList<WorktreeInfo> listed = await Git.WorktreesAsync(tree.CommonDir);
            string? worktree = await BackgroundWork.Run(() => listed.Where(w => !w.IsMain && !w.Bare && w.Gone is null).Select(w => PathNames.Canonical(w.Folder))
                .FirstOrDefault(place => left.Stood.AmongTops(tree.Root, [place]) is { } there && PathNames.Same(there, now)));
            if (goneFolder != left || session.Folder is not null)
            {
                return;
            }
            if (worktree is not null)
            {
                TrustAsRepository(worktree, tree.CommonDir);
            }
        }
        if (!await AsksTrustFirstAsync(now) || goneFolder != left || session.Folder is not null)
        {
            return;
        }
        await CarryLeftOpenAsync(left.Folder, now);
        if (goneFolder == left && session.Folder is null)
        {
            OpenChosen(SameInWorktree(left.OpenedAs, left.Folder, now), null);
        }
    }

    /// <summary>Keeps what the window had open in a folder now elsewhere as that folder's own, its paths there, for its next
    /// opening; not where another window has it open already, which keeps its own.</summary>
    private async Task CarryLeftOpenAsync(string was, string now)
    {
        if (leftOpen is not { } open || !keepsWorkspace || Store().Folders.Contains(now))
        {
            return;
        }
        WorkspaceState moved = await BackgroundWork.Run(() =>
        {
            JsonObject document = (JsonObject)JsonSerializer.SerializeToNode(open, StateFile.Options)!;
            return new KeptPaths(now).FromDisk(new KeptPaths(was).ToDisk(document, typeof(WorkspaceState), StateFile.Options)).Deserialize<WorkspaceState>(StateFile.Options)!;
        });
        StateStore store = Store();
        ProjectState kept = await store.HoldAsync(now);
        await kept.Workspace.ValueAsync();
        kept.Workspace.Set(moved);
        store.LetGo(now);
    }

    /// <summary>The files kept with their changes, still open and still unsaved, whichever folder gone each was in.</summary>
    private IReadOnlyList<OpenDocument> KeptUnsaved() => Editors.LeftBehind.Count == 0 ? [] : [.. Editors.Documents.Where(d => d.IsModified && Editors.LeftBehind.GetValueOrDefault(d) is not null)];

    /// <summary>The one of them the banner's links act on: the file in front, else the first.</summary>
    private OpenDocument? KeptShown() => KeptUnsaved() is { Count: > 0 } kept ? kept.FirstOrDefault(d => d == Editors.ActiveFile) ?? kept[0] : null;

    /// <summary>The banner names the folder the file its links act on was in, and how many of that folder's are kept.</summary>
    private void ShowKeptUnsaved()
    {
        string? gone = KeptShown() is { } shown ? Editors.LeftBehind[shown] : null;
        int count = gone is null ? 0 : KeptUnsaved().Count(d => PathNames.Same(Editors.LeftBehind[d]!, gone));
        GoneBanner.Say(gone is null ? null : leftAway.Contains(gone) && RemoteVolume.Of(gone) is { } volume ? WindowWords.KeptUnsavedAway(count: count, share: Words.Verbatim(volume.Name))
            : WindowWords.KeptUnsaved(path: RecentRow.Home(gone), count: count));
        keptWorktrees!.IsVisible = LeftTree is not null;
    }

    /// <summary>Save Elsewhere…: the file written where the person says, as every file they name is, and open there in place
    /// of the one kept; one typed in meanwhile stays, its later text its own.</summary>
    private async Task SaveElsewhereAsync()
    {
        if (KeptShown() is not { } document || await PickSaveElsewhere(document) is not { } picked)
        {
            return;
        }
        string path = PathNames.Canonical(picked);
        if (PathNames.Same(path, document.Path))
        {
            Editors.SaveAsked(document);
            return;
        }
        Text.TextSnapshot saved = document.Text.Snapshot;
        if (await ExportAsync(WindowWords.SaveElsewhere.TrimmedEnd('…'), path, saved.ToString()) is { } refused)
        {
            status.Text = EditorWords.CouldNotBeSaved(document.Name, refused);
            return;
        }
        if (Editors.Documents.Contains(document) && ReferenceEquals(document.Text.Snapshot, saved))
        {
            Editors.CloseDeleted(document);
        }
        OpenFile(path);
    }

    /// <summary>The system's panel, on the same folder of the repository's main worktree where the file was in a worktree
    /// that has one.</summary>
    private async Task<string?> PickSaveElsewhereAsync(OpenDocument document)
    {
        string folder = Path.GetDirectoryName(document.Path)!;
        string? beside = went?.Now is { } now && goneFolder is { } moved ? SameInWorktree(folder, moved.Folder, now) : goneFolder?.Tree is { } tree ? await BackgroundWork.Run(() => SameInWorktree(folder, tree.Root, Path.GetDirectoryName(tree.CommonDir)!)) : Folder;
        string extension = Path.GetExtension(document.Path);
        return await Pickers.SaveAsync(this, WindowWords.SaveElsewhere.TrimmedEnd('…'), document.Name, extension.TrimStart('.'),
            Pickers.Type(Words.Verbatim($"*{extension}"), [$"*{extension}"]), beside ?? BesideLast());
    }

    /// <summary>Close Without Saving: the file in front closed with its changes, once the person agrees.</summary>
    private async Task CloseKeptAsync()
    {
        if (KeptShown() is { } document
            && await ConfirmAsync(WindowWords.UnsavedChangesTitle, WindowWords.ChangesNotSaved(1, Words.Verbatim(document.Name)), WindowWords.CloseWithoutSaving, null, lasting: true)
            && Editors.Documents.Contains(document))
        {
            Editors.CloseDeleted(document);
        }
    }
}
