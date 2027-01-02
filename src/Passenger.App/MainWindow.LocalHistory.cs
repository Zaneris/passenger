using Avalonia.Controls;
using Passenger.App.Editors;
using Passenger.App.History;
using Passenger.App.Settings;
using Passenger.App.Vcs;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Text;
using Passenger.Vcs;

namespace Passenger.App;

/// <summary>Local History: each version of the open folder's files saved, changed elsewhere ("External change"),
/// deleted or moved, with labels (Put Label's, a test run's, a Git operation's, a refactoring's), in its tool window.
/// File and the editor's menu have Local History's Show History (the file shown, or the Explorer's chosen row), Show
/// Project History, Recent Changes and Put Label; the Explorer has Show Local History. A version shows beside the file
/// now, an arrow putting one change back; Revert puts the whole version back as one undoable step.</summary>
public partial class MainWindow
{
    private const string LocalHistoryMenu = "File/Local History";

    private LocalHistoryView? localHistoryView;

    /// <summary>The refactoring last asked for, which names what it writes in Local History.</summary>
    private string? refactoring;

    /// <summary>The change an agent's call is making, which names what it writes in Local History before the person's.</summary>
    private AgentsChange? agentsChange;

    /// <summary>How long and how much Local History keeps, and its clock: 5 days of activity unless given.</summary>
    public HistoryKeeping HistoryKeeping { get; init; } = new();

    /// <summary>The open folder's Local History, or null with none open.</summary>
    public LocalHistory? LocalHistory => session.LocalHistory;

    /// <summary>The Local History tool window, built as it is first shown or asked for.</summary>
    public LocalHistoryView LocalHistoryWindow => localHistoryView ?? (LocalHistoryView)Dock[ToolWindowIds.LocalHistory].Content;

    /// <summary>Why Local History keeps nothing new while Keep Local History is off, naming the row that turns it on: the
    /// Local History window's banner, Put Label's refusal and an agent's answer.</summary>
    public static Words LocalHistoryOff =>
        Refusals.LocalHistoryOff(SettingsDialog.PlaceOf(SettingsDialog.VersionControlPage, SettingsWords.KeepLocalHistoryLabel));

    /// <summary>Local History keeping, or not, what happens from now on, as Keep Local History says, its window saying so.</summary>
    private void FollowLocalHistory(bool keeps)
    {
        session.LocalHistory?.KeepsNew = keeps;
        if (!keeps)
        {
            unsavedTexts!.Forget();
        }
        localHistoryView?.SayOff(keeps ? null : LocalHistoryOff);
    }

    private void AddLocalHistory()
    {
        Dock.Add(new Docking.ToolWindow(ToolWindowIds.LocalHistory, ToolWindowTitles.LocalHistory, IconKeys.History, () =>
        {
            localHistoryView = new LocalHistoryView();
            localHistoryView.ActionRequested += (_, action) => Request(action);
            localHistoryView.SayOff(settings.KeepLocalHistory ? null : LocalHistoryOff);
            localHistoryView.CameEmpty += (_, _) => ShowLatestHistory();
            return localHistoryView;
        }, Docking.ToolAnchor.BottomLeft)
        {
            Purpose = ToolWindowPurposes.LocalHistory,
            Serves = ToolWindowServes.EveryFolder,
            Comes = Docking.ToolWindowComes.WhenShown,
            Action = AppActions.ShowLocalHistoryWindow,
            Leaves = Docking.ToolWindowLeaves.Emptied(() => localHistoryView?.CloseAll()),
            Tools = () => localHistoryView?.Tabs,
        });
        // The menus' names, and Find Action's (Show Local History...) beside the Git window's Show History.
        actions!.Add(new IdeAction(AppActions.ShowLocalHistory, ActionTitles.ShowLocalHistory, ActionGroups.LocalHistory, context => ShowLocalHistory(Target(context, fileOnly: false)!))
        {
            TitleIn = _ => ActionTitles.ShowLocalHistoryInMenu,
            WhyNot = context => NeedsFolder(context) ?? WhyNoTarget(context, fileOnly: false),
            Menus = [new MenuPlace(LocalHistoryMenu, 0, 0)],
        });
        actions.Add(new IdeAction(AppActions.ShowProjectHistory, ActionTitles.ShowProjectHistory, ActionGroups.LocalHistory, _ => ShowLocalHistory(Folder!))
        {
            TitleIn = _ => ActionTitles.ShowProjectHistoryInMenu,
            WhyNot = NeedsFolder,
            Menus = [new MenuPlace(LocalHistoryMenu, 1, 0)],
        });
        actions.Add(new IdeAction(AppActions.RecentChanges, ActionTitles.RecentChanges, ActionGroups.LocalHistory, context => IdeErrors.Observe(ShowRecentChangesAsync()))
        {
            WhyNot = NeedsFolder,
            Menus = [new MenuPlace(LocalHistoryMenu, 1, 1)],
        });
        actions.Add(new IdeAction(AppActions.PutLabel, ActionTitles.PutLabel, ActionGroups.LocalHistory, _ => ShowPutLabel())
        {
            WhyNot = context => NeedsFolder(context) ?? (settings.KeepLocalHistory ? null : LocalHistoryOff),
            Menus = [new MenuPlace(LocalHistoryMenu, 1, 2)],
        });
        Editors.Opened += (_, document) => LookAt(document);
        Editors.Moved += (_, move) => localHistoryView?.Move(move.From, move.To);
        Editors.Followed += (_, move) => localHistoryView?.Move(move.From, move.To);
        // A file shown to the person keeps its history from then on, though Git ignore it: an agent's own Passenger shows none to anybody.
        Editors.ActiveChanged += (_, _) =>
        {
            if (!AgentsOwn && Editors.ActiveFile is { OfNoFile: false, HoldsText: true } shown)
            {
                session.LocalHistory?.ShownToPerson(shown.Path);
            }
        };
        // What an agent's Passenger on the same state kept while the person was away is listed as they come back.
        Activated += (_, _) => IdeErrors.Observe(session.LocalHistory?.LookAgainAsync() ?? Task.CompletedTask);
        // A refactoring's activity; another action since (a quick fix) is not the refactoring.
        actions.Running += (_, running) => refactoring = running.Action.Menus.Any(m => m.Path == "Refactor") ? running.Action.Title.Shown.TrimEnd('…') : null;
        // What a refactoring writes to files not open is one change set under its name; a quick fix's is not named.
        Editors.Recording = () =>
        {
            if (agentsChange is { } agents)
            {
                return agents.Recorded(session.LocalHistory);
            }
            string? name = refactoring;
            refactoring = null;
            return name is null ? null : session.LocalHistory?.During(name);
        };
    }

    /// <summary>Names the change an agent's call makes one change set in Local History, as a refactoring run from the window
    /// is, until disposed: <paramref name="name"/> says the tool's change, said more closely once the call knows what it
    /// changes (<see cref="AgentsChange.Names"/>). The set holds what the call saves until it ends, its open files too.</summary>
    public AgentsChange NameAgentsChange(string name) => agentsChange = new AgentsChange(name, ended =>
    {
        if (agentsChange == ended)
        {
            agentsChange = null;
        }
    });

    /// <summary>A file the editor opened: its content is what the history knows of it from now.</summary>
    private void LookAt(OpenDocument document)
    {
        // A preview's or a workbook's bytes are no text the history keeps, and an image's run to 64 MB: never read for nothing.
        if (session.LocalHistory is not { } history || !document.HoldsText || !history.Keeps(document.Path))
        {
            return;
        }
        try
        {
            if (new FileInfo(document.Path).Length <= FileText.KeptLimit)
            {
                history.Looked(document.Path, FileText.Read(document.Path));
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Gone or held as it opened: the history learns of it at its next save.
        }
    }

    /// <summary>Show History: a file's or folder's versions in a tab of the Local History window (the one open for it, if
    /// any); null, with why in the status bar, for one outside the open folder that is no DB Deck console of it.</summary>
    public HistoryTab? ShowLocalHistory(string path) => ShowLocalHistory(path, () => ShowToolWindow(ToolWindowIds.LocalHistory));

    /// <summary>The open folder's latest changes, where the window came by itself with nothing to show; it takes no keys.</summary>
    private void ShowLatestHistory()
    {
        if (session.LocalHistory is not null && Folder is { } folder)
        {
            ShowLocalHistory(folder, () => { });
        }
    }

    private HistoryTab? ShowLocalHistory(string path, Action show)
    {
        if (session.LocalHistory is not { } history || Folder is not { } folder)
        {
            Refuse(Refusals.NoFolder);
            return null;
        }
        bool remote = ShareFiles.Is(path);
        string full = remote ? path : PathNames.Canonical(path);
        // A share's may lie on a drive or a mount that is gone since, its text kept all the same.
        if (!PathNames.Within(full, folder) && !history.KeepsUnsaved(full) && !leftTexts.Any(l => PathNames.Same(l.Path, full)))
        {
            status.Text = WindowWords.NotInOpenFolder(Path.GetFileName(full));
            return null;
        }
        bool isFolder = !remote && Directory.Exists(full);
        // The tab lists what this takes in as it is kept.
        IdeErrors.Observe(history.LookAgainAsync());
        show();
        HistoryHost host = new(Editors, RevertAsync, Diffs, (view, file) => WireDiff(view, file, () => { }, () => TopLevel.GetTopLevel(view) == this, null))
        {
            Vcs = () => session.Vcs,
            Open = file => OpenFile(file),
            ShowDiff = (file, then) => ObserveGit(ShowHistoryDiffAsync(history, file, then)),
            Request = action => Request(action),
        };
        return LocalHistoryWindow.Show(full, () => new HistoryTab(history, host, full, isFolder));
    }

    /// <summary>A file as Local History has it before a change set, named <paramref name="then"/>, beside the file now, the right side
    /// the open file's own text; an empty side where there was, or is, no file.</summary>
    private async Task<IDiffHost?> ShowHistoryDiffAsync(LocalHistory history, HistoryDifference file, Words then)
    {
        string path = file.Path;
        string name = Path.GetFileName(path);
        Func<Task<IDiffHost?>> again = () => ShowHistoryDiffAsync(history, file, then);
        DiffContent waiting = DiffContent.Waiting(VcsWords.VersionAndYours(name, then), DiffKey(file.Then ?? "none", path, path), path, again);
        return await ReadDiffAsync(waiting, follows: false, async show =>
        {
            FileEncoding? now = Editors.EncodingOf(path);
            string before = await BackgroundWork.Run(() => file.Then is { } hash && history.Content(hash) is { } bytes ? FileVersion.Kept(bytes, now, path).Text ?? string.Empty : string.Empty);
            (OpenDocument? open, IDisposable? lent) = WorkingFile(path);
            using IDisposable? lending = lent;
            TextDocument mine = open?.Text ?? new TextDocument(EditorArea.ReadText(path) ?? string.Empty);
            FileDiff diff = await ComparedAsync(before, mine.Snapshot);
            MergeSide? noFile = file.Then is null ? MergeSide.Left : open is null && !File.Exists(path) ? MergeSide.Right : null;
            show(new DiffContent(waiting.Title, waiting.Key, path, open, () => Diffs.ForFile(name, diff, mine, open,
                (file.Then is null ? HistoryWords.FileGone : then, noFile == MergeSide.Right ? HistoryWords.FileGone : HistoryWords.Current), path, path,
                (null, noFile == MergeSide.Right ? null : FilePlace(path)), noFile)) { Again = again });
        });
    }

    /// <summary>The longest Recent Changes waits for the changes made elsewhere it has yet to read.</summary>
    private static readonly TimeSpan LooksWithin = TimeSpan.FromSeconds(3);

    /// <summary>Recent Changes: the folder's change sets, newest first; the one chosen opens in the project's
    /// history.</summary>
    public async Task<ChoicePopup?> ShowRecentChangesAsync()
    {
        if (session.LocalHistory is not { } history || Folder is not { } open)
        {
            Refuse(Refusals.NoFolder);
            return null;
        }
        using Working? reading = BeginWork(AppActions.RecentChanges, History.HistoryWords.ReadingRecentChanges);
        if (reading is null)
        {
            return null;
        }
        // Another Passenger may hold the history for longer: the list then has what was kept before.
        await Task.WhenAny(history.LookAgainAsync(), Task.Delay(Waits.Of(LooksWithin)));
        IReadOnlyList<HistoryEvent> events = history.Snapshot().Events;
        IReadOnlyList<HistoryRow> rows = await BackgroundWork.Run(() => HistoryRows.OfFolder(events, open));
        ChoicePopup popup = new(History.HistoryWords.RecentChanges, History.HistoryWords.SearchByName,
            [.. rows.Select(r => new Choice(r.Title, Moments.Words(r.Time, MomentParts.Recent), r))], History.HistoryWords.NoRecentChanges);
        popups.Show(popup, chosen =>
        {
            if (chosen?.Value is HistoryRow row)
            {
                ShowLocalHistory(open)?.SelectSet(row.Set);
            }
        });
        return popup;
    }

    /// <summary>Put Label: a name, put across the folder's history now.</summary>
    public NamePopup? ShowPutLabel()
    {
        if (session.LocalHistory is not { } history)
        {
            Refuse(Refusals.NoFolder);
            return null;
        }
        if (!history.KeepsNew)
        {
            Refuse(LocalHistoryOff);
            return null;
        }
        NamePopup popup = new(History.HistoryWords.PutLabelTitle, string.Empty, name =>
        {
            string label = name.Trim();
            if (label.Length == 0)
            {
                return Task.FromResult<Words?>(History.HistoryWords.LabelNeedsName);
            }
            history.Label(label);
            status.Text = History.HistoryWords.LabelCreated(label);
            return Task.FromResult<Words?>(null);
        });
        popups.Show(popup, _ => { });
        return popup;
    }

    /// <summary>Revert Selected and Later Changes on a file or folder of the open folder, as its history's tab does with the
    /// row of a change set chosen: what it was before that set put back. Null once written, else why not.</summary>
    public async Task<Words?> RevertLocalHistoryAsync(string path, long set)
    {
        if (session.LocalHistory is not { } history || Folder is not { } folder)
        {
            return Refusals.NoFolder;
        }
        string full = PathNames.Canonical(path);
        bool isFolder = Directory.Exists(full);
        (IReadOnlyList<HistoryEvent> events, IReadOnlyDictionary<string, string?> known) = history.Snapshot();
        IReadOnlyList<HistoryRow> rows = await BackgroundWork.Run(() => isFolder ? HistoryRows.OfFolder(events, full) : HistoryRows.OfFile(events, known, full));
        if (rows.FirstOrDefault(r => r.Set == set) is not { } row)
        {
            return WindowWords.NoChangeSetThere(set.ToString(System.Globalization.CultureInfo.InvariantCulture), PathNames.Shown(full, folder));
        }
        IReadOnlyList<(string Path, string? Version)> files = isFolder
            ? [.. (await BackgroundWork.Run(() => HistoryRows.Since(events, known, set, full))).Select(f => (f.Path, f.Then))]
            : [(full, row.Version)];
        return await RevertAsync(files, HistoryTab.RevertName(row));
    }

    /// <summary>Puts files back to versions, as one command of Undo (an open file's own undoable step when it is all the
    /// revert changes) and one change set of the history: an open file's text and encoding over the lines that differ
    /// (<see cref="OpenDocument.Revert"/>), saved; a closed one's bytes written as they were, off the window's thread in
    /// turn with every other write of closed files (one made anew taken away by its Undo); one that did not exist then
    /// moved to the Trash, which its Undo brings it back from, and kept in the history. Null once all are written, else why not.</summary>
    private async Task<Words?> RevertAsync(IReadOnlyList<(string Path, string? Version)> files, Words activity)
    {
        if (session.LocalHistory is not { } history)
        {
            return Refusals.NoFolder;
        }
        foreach ((string path, _) in files.Where(f => ShareFiles.Is(f.Path)))
        {
            if (await BackgroundWork.UnheldThread(() => ShareFiles.Look(path)) == ShareAnswer.Unreached)
            {
                status.Text = EditorWords.ShareAway(ShareFiles.ShareOf(path));
                return EditorWords.ShareAway(ShareFiles.ShareOf(path));
            }
        }
        List<Words> refused = [];
        // A file deleted then is followed as its delete goes; one written may come back, with the folders it was in.
        List<string> written = [.. files.Where(f => f.Version is not null).Select(f => f.Path)];
        Dictionary<string, bool> stood = Standing(written);
        using LocalHistory.Activity named = history.During(activity.Shown);
        using (CommandHistory.Recording recording = Editors.Commands.RecordWrites(activity))
        {
            if (await recording.ClearAsync([.. files.Select(f => f.Path)]) is { } held)
            {
                status.Text = held;
                return held;
            }
            List<(string Path, string Version, OpenDocument? Tab)> closed = [];
            foreach ((string path, string? version) in files)
            {
                if (version is null)
                {
                    if ((File.Exists(path) || Directory.Exists(path)) && !await DeleteAsync(path, asked: true, within: recording))
                    {
                        refused.Add(Words.Verbatim(Path.GetFileName(path)));
                    }
                    continue;
                }
                // Closed, or in a tab holding none of its text (a preview's, a workbook's, a binary file's): its bytes, in turn.
                if (Editors.Find(path) is not { HoldsText: true } open)
                {
                    closed.Add((path, version, Editors.Find(path)));
                    continue;
                }
                byte[]? bytes = await BackgroundWork.Run(() => history.Content(version));
                if (bytes is null)
                {
                    refused.Add(WindowWords.RevertContentGone(Path.GetFileName(path)));
                    continue;
                }
                recording.Watch(path);
                try
                {
                    open.Revert(bytes);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    refused.Add(WindowWords.FileWithWhy(Path.GetFileName(path), RefusedException.Of(error)));
                    continue;
                }
                if (open.IsModified && !Editors.Save(open))
                {
                    refused.Add(Words.Verbatim(open.Name));
                }
            }
            recording.TakeOpen();
            // From here the history names only the revert's own writes, not what is saved meanwhile.
            named.Dispose();
            LandedFiles? whole = closed.Count == 0 ? null : recording.Bytes;
            IReadOnlyList<Restored> restored = closed.Count == 0 ? [] : await Editors.Commands.InTurnAsync(activity, [.. closed.Select(c => c.Path)], wrote =>
            {
                using IDisposable own = named.Own();
                return closed.Select(c => Restore(history, c.Path, c.Version, whole, wrote)).ToList();
            });
            foreach ((Restored done, OpenDocument? tab) in restored.Zip(closed.Select(c => c.Tab)))
            {
                if (done.Refused is { } why)
                {
                    refused.Add(why);
                    continue;
                }
                if (done.Bytes)
                {
                    recording.Held(done.Path, done.Unkept);
                }
                if (done.After is { } after && (done.Before is not null || done.Made))
                {
                    if (done.Made)
                    {
                        recording.Made(done.Path);
                    }
                    recording.Wrote(done.Path, done.Before ?? TextSnapshot.Empty, after);
                }
                if (tab is not null)
                {
                    FollowDisk(tab);
                }
            }
            refused.AddRange((await recording.LandedAsync(waiting => status.Text = waiting)).Select(u => WindowWords.FileWithWhy(Path.GetFileName(u.Path), RefusedException.Of(u.Refused))));
        }
        Followed(stood, [], written);
        Words? problem = refused.Count == 0 ? null : WindowWords.RevertNotWritten(refused.Aggregate(Clauses.Beside));
        status.Text = problem ?? activity;
        return problem;
    }

    /// <summary>A closed file put back to a version's bytes on the calling thread, <paramref name="wrote"/> told: its own bytes
    /// kept first (<paramref name="kept"/>), its texts before (none where it was made anew) and after, either null where it is no
    /// text the editor takes, or why it could not be.</summary>
    private static Restored Restore(LocalHistory history, string path, string version, LandedFiles? kept, Action<string> wrote)
    {
        string name = Path.GetFileName(path);
        if (history.Content(version) is not { } bytes)
        {
            return new Restored(path, null, null, false, WindowWords.RevertContentGone(name));
        }
        try
        {
            bool made = !File.Exists(path);
            FileText? before = made ? null : FileText.Load(path);
            // By its bytes, as the version may be in another encoding than the file is now.
            Words? unkept = made ? null : kept?.Hold([path], throughLinks: true);
            FileText.Restore(path, bytes);
            wrote(path);
            FileText? after = FileVersion.Kept(bytes, null, path).Stored;
            return new Restored(path, before is null ? null : TextSnapshot.From(before.Text), after is null ? null : TextSnapshot.From(after.Text), made, null)
            {
                Bytes = !made && (before is null || (kept is not null && unkept is null)),
                Unkept = unkept,
            };
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return new Restored(path, null, null, false, WindowWords.FileWithWhy(name, RefusedException.Of(error)));
        }
    }

    /// <summary>A closed file a revert wrote: its texts before and after, whether it made it, or why it could not.</summary>
    private sealed record Restored(string Path, TextSnapshot? Before, TextSnapshot? After, bool Made, Words? Refused)
    {
        /// <summary>Whether its bytes are what Undo puts back, its texts left out, and why they could not be kept.</summary>
        public bool Bytes { get; init; }

        public Words? Unkept { get; init; }
    }
}

/// <summary>The change set of an agent's call (<see cref="MainWindow.NameAgentsChange"/>): begun by the first change the call
/// records, and under way from then until the call ends.</summary>
public sealed class AgentsChange(string name, Action<AgentsChange> ended) : IDisposable
{
    private string said = name;
    private LocalHistory.Activity? held;

    /// <summary>The name said more closely, unless a change began the set already.</summary>
    public void Names(string closer)
    {
        if (held is null)
        {
            said = closer;
        }
    }

    /// <summary>A change the call records, named as the set: the first begins it.</summary>
    internal LocalHistory.Activity? Recorded(LocalHistory? history)
    {
        if (history is null)
        {
            return null;
        }
        held ??= history.During(said);
        return history.During(said);
    }

    public void Dispose()
    {
        held?.Dispose();
        ended(this);
    }
}
