using Passenger.App.Editors;
using Passenger.App.ToolWindows;
using Passenger.App.Vcs;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Vcs;

namespace Passenger.App;

/// <summary>What the window started ends with it: programs and builds at once, the debugger, the test runner and the
/// language server as asked, and the process waits a little for those before it goes (<see cref="Ended"/>). Close
/// Solution ends what the folder runs the same way and leaves the window on the Welcome screen. Leaving the folder so, by
/// opening another here or by closing the window, asks the person first where it would stop a program Hot Reload changed,
/// which the debugger cannot let go (<see cref="HeldByLeaving"/>).</summary>
public partial class MainWindow
{
    /// <summary>How long the process waits, once the window has closed, for the debugger, the test runner and the
    /// language server to end as asked; each kills its own process when it will not go.</summary>
    public static readonly TimeSpan EndLimit = TimeSpan.FromSeconds(5);

    /// <summary>Finishes when what the window started has ended, or <see cref="EndLimit"/> after it closed (its apps' ends on
    /// devices <see cref="Run.Devices.DeviceLaunches.EndLimit"/>); null while it is open. It needs no UI thread, so the
    /// process waits for it once the window's loop has stopped (Program, the MCP host, a screenshot). A logout does not
    /// wait: macOS ends the process, after the programs' and builds' kills.</summary>
    public Task? Ended { get; private set; }

    /// <summary>How the folder is left, as the questions of what leaving it stops name it (a select's value in
    /// <see cref="WindowWords.HeldStops"/> and <see cref="WindowWords.LetGoAsked"/>): Close Solution, the window's close,
    /// a quit, or another folder opened here.</summary>
    private const string LeavingSolution = "solution", LeavingWindow = "window", Quitting = "quit", Opening = "open";

    /// <summary>Whether the window, closed, asks the person about what its close would end or lose
    /// (<see cref="CloseAskedAsync"/>).</summary>
    private bool askingToLeave;

    /// <summary>Whether a quit came while the window already asked about its close alone: the answer is the quit's too.</summary>
    private bool quitMet;

    /// <summary>The window closed again while it asks: nothing more is asked, and a quit, which holds until the answer
    /// (<see cref="ClosesLater"/>), brings the question forward.</summary>
    private void MeetAsking(bool quit)
    {
        if (!quit)
        {
            return;
        }
        quitMet = true;
        OwnedWindows.LastOrDefault(w => w.IsVisible)?.Activate();
    }

    /// <summary>The question of the window's close answered: a quit it held, one that came meanwhile too, carries on or is
    /// given up (<see cref="PassengerApp.Answered"/>), and with none the window closes or stays.</summary>
    private void CloseAnswered(bool goOn, bool quit)
    {
        bool quits = quit || quitMet;
        quitMet = false;
        if (quits)
        {
            PassengerApp.Answered(carryOn: goOn);
        }
        else if (goOn)
        {
            CloseAsAnswered();
        }
    }

    private void AddShutdown()
    {
        Closed += (_, _) =>
        {
            EndChildren();
            Editors.LetGoOfFiles();
        };
        // Only the person closes the solution: an agent's ide_action or input is refused, attached or in its own Passenger.
        actions!.Add(new IdeAction(AppActions.CloseSolution, ActionTitles.CloseSolution, ActionGroups.Ide, _ =>
        {
            if (!RefusedToAgentsInput(Refusals.CloseSolutionIsThePersons))
            {
                CloseSolution();
            }
        })
        {
            WhyNot = c => Folder is null ? Refusals.NoFolder : AskedByAgent(c) ? Refusals.CloseSolutionIsThePersons : null,
            Menus = [new MenuPlace("File", 0, 5)],
        });
        // In no menu: File's Recent Solutions opens them there. An agent is not shown the person's other work.
        actions!.Add(new IdeAction(AppActions.SwitchSolution, ActionTitles.SwitchSolution, ActionGroups.Ide, _ =>
        {
            if (!RefusedToAgentsInput(Refusals.SwitchSolutionIsThePersons))
            {
                ShowProjectMenu();
            }
        })
        {
            WhyNot = c => AskedByAgent(c) ? Refusals.SwitchSolutionIsThePersons : null,
            Words = ["Recent Solutions", "Recent Projects"],
        });
    }

    /// <summary>File, Exit: Passenger quits (<see cref="PassengerApp.Quit"/>), asking first where Confirm before closing says
    /// (<see cref="PassengerApp.QuitAskedAsync"/>), but for an attached agent's input into the window (<see
    /// cref="RefusedToAgentsInput"/>); an agent's own Passenger, which ends with its agent, quits as it asks.</summary>
    private void Exit()
    {
        if (!AgentsOwn && RefusedToAgentsInput(Refusals.QuitIsThePersons))
        {
            return;
        }
        if (ConfirmsQuit)
        {
            IdeErrors.Observe(PassengerApp.QuitAskedAsync(this));
            return;
        }
        PassengerApp.Quit();
    }

    /// <summary>The session's programs and builds go now, so a server lets go of its port; the rest are asked to end.</summary>
    private void EndChildren()
    {
        StopLooking();
        Ended = session.CloseAsync(
            ("the solution left before", ending),
            ("the terminal", terminal?.CloseAllAsync() ?? Task.CompletedTask),
            // Another window's Passenger runs on, and its gits with it.
            ("what Git changes", quitting || IsLastWindow ? GitChanges.EndAsync(session.Repositories.Select(r => r.Repository!.Root), VcsController.GitChangesEndLimit) : Task.CompletedTask),
            ("the files a change writes", Editors.Commands.WrittenAsync()),
            ("Discord", EndDiscord()));
    }

    /// <summary>Close Solution: its changed files saved as closing the window saves them (one that cannot be keeps it open;
    /// its folder gone, stays open alone), its editors and layout kept with it, all it runs ended, the Welcome screen in the
    /// editors' place; a program Hot Reload changed that this would stop is asked about first, the solution closed once it
    /// has stopped (<see cref="StopHeldAskedAsync"/>), as are the containers of runs Detach let go of
    /// (<see cref="LetGoAskedAsync"/>). Null once it is closed, else why not.</summary>
    public Words? CloseSolution() => CloseSolution(asked: false);

    /// <summary><see cref="CloseSolution()"/>, the folder's share <paramref name="asked"/> already whether it is there.</summary>
    private Words? CloseSolution(bool asked)
    {
        UiThread.Check();
        if (Folder is null)
        {
            return Refusals.NoFolder;
        }
        if (!asked && AskedOfVolume() is { } answers)
        {
            IdeErrors.Observe(OnceVolumeAskedAsync(answers, () =>
            {
                CloseSolution(asked: true);
                return Task.CompletedTask;
            }));
            return EditorWords.WaitingForShare(session.Volume!.Name);
        }
        GoneFolder? left = goneFrom == session ? goneFolder : null;
        // Nobody is at an agent's own IDE to ask, and its folder's going is no agent's doing to refuse.
        if ((left is null || !AgentsOwn) && HeldByLeaving() is { Count: > 0 } held)
        {
            IdeErrors.Observe(CloseSolutionAskedAsync(held));
            return HeldWords(held, LeavingSolution);
        }
        if (AsksOfLetGo)
        {
            IdeErrors.Observe(CloseSolutionLetGoAsync());
            return WindowWords.ClosesOnceLetGoAnswered;
        }
        if (AsksOfDatabase)
        {
            IdeErrors.Observe(CloseSolutionDatabaseAsync());
            return WindowWords.ClosesOnceDatabaseAnswered;
        }
        if (HoldsNewDiagram)
        {
            IdeErrors.Observe(CloseSolutionDiagramAsync());
            return WindowWords.ClosesOnceDiagramAnswered;
        }
        if (left is null && AsksOfTerminal)
        {
            IdeErrors.Observe(CloseSolutionTerminalAsync());
            return WindowWords.ClosesOnceTerminalAnswered;
        }
        bool away = left is null && LeaveAway();
        if (left is null && !away && !Autosave())
        {
            Words unsaved = WindowWords.SolutionNotClosedUnsaved;
            status.Text = unsaved;
            return unsaved;
        }
        if (left is null)
        {
            Remember(AskedAt());
        }
        ForgetOpen();
        if (keepsWorkspace)
        {
            KeepDock();
        }
        if (left is not null)
        {
            LeaveBehind(went!.Path);
        }
        if (!LeaveFolder(gone: left is not null || away))
        {
            Words open = WindowWords.SolutionNotClosed;
            status.Text = open;
            return open;
        }
        EndSession(gone: left is not null);
        AgentsGoTo(null, null);
        ProjectName[ShownWords.TextProperty] = WindowWords.NoSolution;
        ProjectBadge.IsVisible = false;
        SayOnWelcome(null);
        Editors.ShowWelcome(Welcome);
        ShowRecent();
        UpdateStatus();
        if (left is not null)
        {
            ShowLeft(left);
        }
        ShowKeptUnsaved();
        if (Editors.Documents.Count == 0 && terminal?.IsKeyboardFocusWithin != true)
        {
            Welcome.FocusSearch();
        }
        return null;
    }

    /// <summary>The Debug tabs of programs leaving the folder would stop, which the person is asked about first: attached to
    /// and changed by Hot Reload, whose runtime lets no debugger go (<see cref="Debugging.DebugController.AttachedChanged"/>),
    /// and none of a run of services, which ends with the folder anyway.</summary>
    private List<DebugTab> HeldByLeaving() => [.. session.Debug.AttachedChanged.Where(t => t.Session is { } held && buildRun.ServiceDebuggedBy(held) is null)];

    /// <summary>What leaving the folder (<paramref name="leaving"/>, one of <see cref="LeavingSolution"/> and its kin, the
    /// folder <paramref name="opening"/> where it opens another) would do to programs Hot Reload changed
    /// (<see cref="HeldByLeaving"/>).</summary>
    private static Words HeldWords(IReadOnlyList<DebugTab> held, string leaving, string? opening = null) =>
        WindowWords.HeldStops(held.Count, Plural.Listed(Words.Names(held.Select(t => t.Name))), leaving, opening ?? string.Empty);

    /// <summary>Why an agent may not open <paramref name="opening"/> now, leaving the folder, or null: it would stop a program
    /// Hot Reload changed, which is the person's to choose, so the agent stops it first itself. In English, as an agent reads it.</summary>
    public string? WhyNotLeave(string opening) => HeldByLeaving() is { Count: > 0 } held
        ? $"{HeldWords(held, Opening, opening).English}; {Mcp.McpTools.RunStop} {Plural.Agreeing(held.Count, "it", "them")} first to go on (session {string.Join(", ", held.Select(t => t.Name))})"
        : null;

    /// <summary>Asks the person whether to stop programs Hot Reload changed that leaving the folder would stop
    /// (<see cref="HeldByLeaving"/>, <see cref="HeldWords"/>), as letting them go would leave them frozen:
    /// <paramref name="stopAnd"/> stops them, true once they have; Cancel keeps them debugged, the folder open.</summary>
    private async Task<bool> StopHeldAskedAsync(IReadOnlyList<DebugTab> held, Words stopAnd, string leaving, string? opening = null)
    {
        ProjectSession asked = session;
        Words? answer = await AskAsync(WindowWords.HeldAskedTitle(held.Count), WindowWords.HeldAsked(HeldWords(held, leaving, opening), held.Count), [stopAnd], null);
        if (answer != stopAnd || session != asked)
        {
            return false;
        }
        await Task.WhenAll(held.Select(asked.Debug.StopAsync));
        return true;
    }

    /// <summary>Close Solution once the programs it would stop have stopped, as the person answered.</summary>
    private async Task CloseSolutionAskedAsync(IReadOnlyList<DebugTab> held)
    {
        if (await StopHeldAskedAsync(held, WindowWords.StopAndClose, LeavingSolution))
        {
            CloseSolution();
        }
    }

    /// <summary>The window was closed where leaving asks first (<paramref name="asked"/>, true to go on): it closes as the
    /// person answers, a quit it held carrying on, or stays open, the quit given up (<see cref="PassengerApp.Answered"/>).
    /// Closed again meanwhile, it asks nothing more (<see cref="MeetAsking"/>).</summary>
    private async Task CloseAskedAsync(Func<Task<bool>> asked, bool quit)
    {
        if (askingToLeave)
        {
            MeetAsking(quit);
            return;
        }
        askingToLeave = true;
        ClosesLater = true;
        bool goOn = false;
        try
        {
            goOn = await asked();
        }
        finally
        {
            askingToLeave = false;
            ClosesLater = false;
            try
            {
                // A question that failed is no yes: what it held is given up, never left waiting.
                CloseAnswered(goOn, quit);
            }
            finally
            {
                terminalAgreed = null;
                stopAgreed.Clear();
            }
        }
    }

    /// <summary>Work of the window's that its close would leave half done: Git changing a repository, a change writing files.</summary>
    /// <param name="IsUnderWay">Whether it is, for a quit or the window's close alone.</param>
    /// <param name="Finished">Done once it is not.</param>
    /// <param name="Leaves">What says that the close waits for it, by how the window is left.</param>
    /// <param name="Asked">What stopping it leaves, as the person is asked.</param>
    private sealed record HalfDone(Func<bool, bool> IsUnderWay, Func<Task> Finished, Func<string, Words> Leaves, Words Title, Func<Words> Asked);

    /// <summary>One that waits for the person's own answer (a passphrase) is refused it, and ends by itself; another window's Passenger runs on,
    /// and its gits with it.</summary>
    private HalfDone ByGit => field ??= new(quit => (quit || IsLastWindow) && session.Repositories.Any(r => r is { IsBusy: true, AsksPerson: false }),
        () => Task.WhenAll(session.Repositories.Select(r => r.Idle)), leaving => WindowWords.LeavesOnceGitEnds(leaving), WindowWords.StopGitTitle,
        () => WindowWords.StopGitAsked(OperatingSystem.IsWindows() ? "windows" : "other"));

    /// <summary>A change of several files is the window's, and its Undo with it, whether another window stays or not.</summary>
    private HalfDone ByWrites => field ??= new(_ => Editors.Commands.UnderWay is not null, Editors.Commands.RestedAsync,
        leaving => WindowWords.LeavesOnceWritten(leaving: leaving, change: Editors.Commands.UnderWay ?? Words.Verbatim(string.Empty)), WindowWords.StopWritingTitle,
        () => WindowWords.StopWritingAsked(Editors.Commands.UnderWay ?? Words.Verbatim(string.Empty)));

    /// <summary>What the person agreed to stop as the window closes, for the whole of that close alone.</summary>
    private readonly HashSet<HalfDone> stopAgreed = [];

    /// <summary>What the window's close waits for: true to stop it, false to stay open; null while it waits for nothing.</summary>
    private (HalfDone Work, TaskCompletionSource<bool> Stops)? closeWaits;

    /// <summary>What the window's close would leave half done, where a person is there to answer; null for nothing.</summary>
    private HalfDone? LeftHalfDone(bool quit) => Unseen || AgentsOwn ? null : new[] { ByGit, ByWrites }.FirstOrDefault(work => !stopAgreed.Contains(work) && work.IsUnderWay(quit));

    /// <summary>The window closed while work would be left half done: it closes once that has finished, or stops as the person, closing it again,
    /// agrees (<see cref="StopAskedAsync"/>); false where they stay.</summary>
    private async Task<bool> FinishedAsync(HalfDone work, bool quit)
    {
        TaskCompletionSource<bool> stops = new(TaskCreationOptions.RunContinuationsAsynchronously);
        closeWaits = (work, stops);
        status.Text = work.Leaves(quit ? Quitting : LeavingWindow);
        Task finished = work.Finished();
        try
        {
            if (await Task.WhenAny(finished, stops.Task) == finished)
            {
                return true;
            }
            if (!await stops.Task)
            {
                status.Text = null;
                return false;
            }
            stopAgreed.Add(work);
            return true;
        }
        finally
        {
            closeWaits = null;
        }
    }

    /// <summary>Whether the question whether to stop it is shown.</summary>
    private bool askingToStop;

    private async Task StopAskedAsync(HalfDone work, TaskCompletionSource<bool> stops, bool quit)
    {
        MeetAsking(quit);
        if (askingToStop)
        {
            return;
        }
        askingToStop = true;
        try
        {
            stops.TrySetResult(await ConfirmAsync(work.Title, work.Asked(), quit ? WindowWords.StopAndQuit : WindowWords.StopAndClose, null, lasting: true));
        }
        finally
        {
            askingToStop = false;
        }
    }

    /// <summary>Another folder opened here over programs Hot Reload changed that leaving would stop: asked, it opens once they
    /// have stopped, else not at all.</summary>
    private async Task OpenHeldAsync(IReadOnlyList<DebugTab> held, string path, string folder, Action? opened)
    {
        if (await StopHeldAskedAsync(held, WindowWords.StopAndOpen, Opening, Path.GetFileName(folder)))
        {
            await OpenAnsweredAsync(path, null, opened);
        }
    }
}
