using Avalonia;
using Avalonia.VisualTree;
using Passenger.App.Editors;
using Passenger.App.State;
using Passenger.App.Welcome;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.App;

/// <summary>The files on a share the person opened by hand in the open folder (<see cref="ShareFilesState"/>), whose tabs come
/// back with it and whose breakpoints' code is read, where a share only the folder's .passenger names is never asked. One is
/// looked for off the window's thread as it is opened, and comes once its host answers (<see cref="OpenFromShare"/>).</summary>
public partial class MainWindow
{
    /// <summary>A place on a share asked for by hand: how it opens, in the flow it was asked in (a person's, or an agent's
    /// input), and what stood in the editor then, by which the person is known to have gone on.</summary>
    private sealed record AskedShare(string Path, string Share, Navigation.OpenedAs? Opened, TextPosition? At, Action<ShareFound>? Chosen, ExecutionContext? Flow)
    {
        public (OpenDocument? Shown, int Version, Selection? Caret) Stood { get; set; }

        /// <summary>The look for it, once it has begun.</summary>
        public Task<ShareFound>? Finding { get; set; }
    }

    /// <summary>What is asked for and yet to come, in the order asked.</summary>
    private readonly List<AskedShare> askedShares = [];

    /// <summary>The shares whose hosts are being asked, each for one file at a time.</summary>
    private readonly HashSet<string> askingShares = new(PathNames.Comparer);

    private CancellationTokenSource shareWaits = new();

    /// <summary>The wait as the status bar says it, once a host has taken its moment.</summary>
    private Working? shareWork;

    private readonly HashSet<string> sharesOpened = new(PathNames.Comparer);

    private void AddShares()
    {
        Editors.Opened += (_, document) =>
        {
            if (!AgentActs && FoundPaths.IsShares(document.Path))
            {
                sharesOpened.Add(document.Path);
            }
        };
        Editors.ShareUnreached += (share, tabs) => Say(WindowWords.ShareUnreached(count: tabs, share: share));
        Editors.ReopensFromShare = (path, at) => OpenFile(path, null, at);
        AddHandler(KeyDownEvent, (_, e) =>
        {
            // Esc that nothing in the window took gives up the wait.
            if (e.Key == Avalonia.Input.Key.Escape && shareWork is not null)
            {
                e.Handled = true;
                GiveUpShares();
            }
        });
        Closed += (_, _) => ForgetAskedShares();
    }

    /// <summary>Opens a file on a share: here and now where its host answers at once, else once it does, the window working meanwhile,
    /// in front with its caret at <paramref name="at"/> where the person has done nothing since in the file shown, else in a tab
    /// behind. Asked for again, it is waited for once and opens as asked last. <paramref name="chosen"/> opens in its stead a folder
    /// or a file that is no tab's. Null once it is open, else why not, or what the wait is for.</summary>
    private Words? OpenFromShare(string path, Navigation.OpenedAs? opened, TextPosition? at = null, Action<ShareFound>? chosen = null)
    {
        UiThread.Check();
        string share = ShareFiles.ShareOf(path);
        askedShares.RemoveAll(a => PathNames.Same(a.Path, path));
        AskedShare asked = new(path, share, opened, at, chosen, ExecutionContext.Capture()) { Stood = Standing() };
        if (!askingShares.Contains(share))
        {
            // Unheld: a host that is away keeps its thread for as long as the system tries it.
            Task<ShareFound> finding = asked.Finding = BackgroundWork.UnheldThread(() => ShareFiles.Find(path));
            // The caller goes on with the file open, as with any other's, where its host is there.
            Synchronously.Run(() => finding.EndedWithin(RemoteVolume.AtOnce));
            if (finding.IsCompletedSuccessfully && finding.Result is { Answer: not ShareAnswer.Unreached } found)
            {
                return Come(asked, found, null);
            }
        }
        askedShares.Add(asked);
        if (askingShares.Add(share))
        {
            // Held from now, unseen until the host takes its moment, so an agent's action hears what comes of it.
            IdeErrors.Observe(AskShareAsync(share, work.Unseen(AppActions.OpenFile), shareWaits.Token));
        }
        return EditorWords.WaitingForShare(share);
    }

    /// <summary>Asks a share's host for each file asked for there in turn, and for no more once it didn't answer.</summary>
    private async Task AskShareAsync(string share, Working asking, CancellationToken givenUp)
    {
        using Working held = asking;
        try
        {
            while (askedShares.Find(a => PathNames.Same(a.Share, share)) is { } next)
            {
                Task<ShareFound> finding = next.Finding ??= BackgroundWork.UnheldThread(() => ShareFiles.Find(next.Path));
                if (await Task.WhenAny(finding, Task.Delay(Waits.Of(ShareFiles.Moment), givenUp)) != finding && !givenUp.IsCancellationRequested)
                {
                    SayWaiting(share);
                }
                ShareFound found = await finding.WaitAsync(givenUp);
                if (found.Answer == ShareAnswer.Unreached)
                {
                    List<AskedShare> lost = askedShares.FindAll(a => PathNames.Same(a.Share, share));
                    askedShares.RemoveAll(lost.Contains);
                    SayOfShare(asking, WindowWords.ShareNotOpened(share: share, files: FewNames.Of([.. lost.Select(l => Path.GetFileName(l.Path))])));
                }
                else if (askedShares.Find(a => PathNames.Same(a.Path, next.Path)) is { } asked)
                {
                    askedShares.Remove(asked);
                    if (asked.Flow is { } flow)
                    {
                        ExecutionContext.Run(flow, _ => Come(asked, found, asking), null);
                    }
                    else
                    {
                        Come(asked, found, asking);
                    }
                }
            }
        }
        catch (OperationCanceledException) when (givenUp.IsCancellationRequested)
        {
        }
        finally
        {
            // Given up, another wait for the share may have begun.
            if (!givenUp.IsCancellationRequested)
            {
                askingShares.Remove(share);
                EndWaiting();
            }
        }
    }

    /// <summary>Opens what was found on a share as it was asked for: null once it is open, else why not, said.</summary>
    private Words? Come(AskedShare asked, ShareFound found, Working? asking)
    {
        if (found.Refused is not null || found.Answer == ShareAnswer.Gone || found.IsFolder && asked.Chosen is null)
        {
            Words why = found.Refused ?? WindowWords.NotOpenedMissing(RecentRow.Home(asked.Path));
            SayOfShare(asking, why);
            return why;
        }
        if (asked.Chosen is { } chosen && (found.IsFolder || Passenger.Workspace.WorkspaceModel.Opens(found.Path) || Folder is null && Passenger.Workspace.WorkspaceModel.OpensAsProgram(found.Path)))
        {
            chosen(found);
            return null;
        }
        bool wentOn = asked.Stood != Standing();
        // The keys stay in a terminal, a popup or a tool window they were taken to meanwhile.
        Visual? focused = FocusManager?.GetFocusedElement() as Visual;
        bool keys = popups.Open is null && (focused is null || focused == this || Editors.IsVisualAncestorOf(focused));
        Words? problem = OpenFound(found.Path, asked.Opened, found.Read, focus: !wentOn && keys, behind: wentOn);
        SayOnWelcome(problem);
        if (problem is null && !wentOn && asked.At is { } place && Editors.Active?.FilePath == found.Path)
        {
            Editors.CodeEditor.GoTo(place);
        }
        if (!wentOn)
        {
            // What came is no doing of the person's: the next asked for still comes in front.
            foreach (AskedShare later in askedShares)
            {
                later.Stood = Standing();
            }
        }
        return problem;
    }

    /// <summary>The file shown, its text and its caret, which stay as they are while the person does nothing there.</summary>
    private (OpenDocument? Shown, int Version, Selection? Caret) Standing() =>
        Editors.Active is { } shown ? (shown, shown.Text.Version, Editors.CodeEditor.Selections.Primary) : (null, 0, null);

    private void SayWaiting(string share)
    {
        SayOnWelcome(EditorWords.WaitingForShare(share));
        if (shareWork is { } under)
        {
            under.Say(EditorWords.WaitingForShare(share));
            return;
        }
        if (work.Begin(AppActions.OpenFile, EditorWords.WaitingForShare(share)) is { } begun)
        {
            shareWork = begun;
            begun.TakesAgain = () => true;
            begun.Stopping.Register(() => UiThread.Post(GiveUpShares));
        }
    }

    /// <summary>What came of a share asked, in the status bar in the wait's place, and on the Welcome screen.</summary>
    private void SayOfShare(Working? asking, Words said)
    {
        if (askedShares.Count == 0)
        {
            EndWaiting();
        }
        asking?.Tell(succeeded: false, said);
        Say(said);
        SayOnWelcome(said);
    }

    /// <summary>The status bar's word of a wait goes, unless another share is waited for still.</summary>
    private void EndWaiting()
    {
        if (askedShares.Count == 0)
        {
            shareWork?.Dispose();
            shareWork = null;
        }
    }

    /// <summary>Gives up the wait for every share, by Stop or Esc.</summary>
    private void GiveUpShares()
    {
        if (askedShares.Count == 0)
        {
            return;
        }
        Words said = WindowWords.ShareGivenUp(askedShares[^1].Share);
        ForgetAskedShares();
        Say(said);
        SayOnWelcome(said);
    }

    /// <summary>Lets go of what is asked for, as its wait is given up, its window closes or another folder opens in it.</summary>
    private void ForgetAskedShares()
    {
        askedShares.Clear();
        askingShares.Clear();
        shareWaits.Cancel();
        shareWaits = new CancellationTokenSource();
        EndWaiting();
    }

    /// <summary>Takes what the state folder keeps of them for a folder opening; where it keeps the tabs and breakpoints too,
    /// those are the person's own, each of them.</summary>
    private void TakeShares(ProjectState opening, WorkspaceState kept)
    {
        ForgetAskedShares();
        sharesOpened.Clear();
        sharesOpened.UnionWith((opening.InFolder ? opening.ShareFiles.Value : ShareFilesState.Of(kept, opening.Breakpoints.Value)).Files);
    }

    /// <summary>Keeps those a tab still shows or a breakpoint still stands in.</summary>
    private void KeepShares(ProjectState kept, WorkspaceState now)
    {
        IEnumerable<string> named = ShareFilesState.Of(now, null).Files.Concat(session.Debug.Breakpoints.All.Select(b => b.Path));
        ShareFilesState shares = new ShareFilesState { Files = [.. named.Where(sharesOpened.Contains)] }.Clamped();
        if (!shares.Files.SequenceEqual(kept.ShareFiles.Value.Files))
        {
            kept.ShareFiles.Set(shares);
        }
    }
}
