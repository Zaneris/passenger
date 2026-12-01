using System.Text;
using Avalonia.Controls;
using Passenger.Acp;
using Passenger.AgentMode.Agents;
using Passenger.AgentMode.Gates;
using Passenger.AgentMode.Issues;
using Passenger.App.AgentMode;
using Passenger.App.Vcs;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;
using Passenger.Vcs;
using A = Passenger.App.AppActions;

namespace Passenger.App;

/// <summary>Agent mode and Human mode, the IDE as it is. Agent mode's page lies over the window's rows below the toolbar,
/// whose Human and Agent segments switch between them; what it covers is hidden, never ended, so the editors, the
/// terminal and what runs go on, and the editor takes the keys again where it had them. Only the person switches, as it
/// changes what they look at. The folder's agent mode files, its agents and its conversation with the orchestrator last
/// while the folder is open, so switching modes leaves the agents working; closing the folder ends them.</summary>
public partial class MainWindow
{
    private AgentModePage? agentPage;
    private BoardActions? boardActions;
    private AgentLink? orchestrator;
    private Conversation? conversation;
    private double agentListWidth;
    private double agentSideWidth;

    /// <summary>Agent mode's page while it shows; null in Human mode.</summary>
    public AgentModePage? AgentModePage => agentPage;

    /// <summary>The folder's agent mode files, read again each time Agent mode opens; null until it first opens.</summary>
    public AgentModeFiles? AgentModeFiles { get; private set; }

    /// <summary>The folder's agents, made as Agent mode first opens; null until then.</summary>
    public AgentPool? AgentPool { get; private set; }

    private void AddAgentMode()
    {
        actions!.Add(new IdeAction(A.AgentMode, "Agent Mode", "IDE", _ => SwitchMode())
        {
            WhyNot = c => AskedByAgent(c) ? Refusals.ModeIsThePersons : agentPage is null ? NeedsFolder(c) : null,
            IsChecked = _ => agentPage is not null,
            Menus = [new("View", 0, 0)],
        });
        Segments.Made(HumanModeButton, "Human");
        Segments.Made(AgentModeButton, "Agent");
        ShowModeSwitch();
        // Each segment switches only from the other mode; both then show the mode in force, a refused switch included.
        HumanModeButton.Click += (_, _) =>
        {
            if (agentPage is not null)
            {
                Request(A.AgentMode);
            }
            ShowModeSwitch();
        };
        AgentModeButton.Click += (_, _) =>
        {
            if (agentPage is null)
            {
                Request(A.AgentMode);
            }
            ShowModeSwitch();
        };
        string? BoardWhyNot(ActionContext c) => AskedByAgent(c) ? Refusals.IssuesAreThePersons : agentPage is null ? Refusals.AgentModeClosed : null;
        actions.Add(new IdeAction(A.NewIssue, "New Issue…", "Agent Mode", _ => OnBoard(b => b.NewIssueAsync())) { WhyNot = BoardWhyNot });
        actions.Add(new IdeAction(A.NewMilestone, "New Milestone…", "Agent Mode", _ => OnBoard(b => b.NewMilestoneAsync())) { WhyNot = BoardWhyNot });
        actions.Add(new IdeAction(A.RunAgents, "Autoplan the Backlog", "Agent Mode", _ => SwitchAutoplan())
        {
            WhyNot = BoardWhyNot,
            IsChecked = _ => AgentPool is { Autoplan: true },
        });
        actions.Add(new IdeAction(A.PauseAgents, "Pause All Agents", "Agent Mode", _ => PauseAgents())
        {
            WhyNot = c => BoardWhyNot(c) ?? (AgentPool is { Paused: true } ? null
                : AgentPool is { Busy: 0, Autoplan: false, Delegated.Count: 0 } or null ? Refusals.AgentsIdle : null),
        });
        actions.Add(new IdeAction(A.ResumeAgents, "Resume All Agents", "Agent Mode", _ => ResumeAgents())
        {
            WhyNot = c => BoardWhyNot(c) ?? (AgentPool is { Paused: true } ? null : Refusals.AgentsNotPaused),
        });
    }

    /// <summary>Autoplan on or off: agents take the backlog's ready issues of themselves, or only those delegated.</summary>
    private void SwitchAutoplan()
    {
        if (!RefusedToAgentsInput(Refusals.IssuesAreThePersons) && AgentPool is { } pool)
        {
            pool.SetAutoplan(!pool.Autoplan);
        }
    }

    /// <summary>Pause All Agents; while they are paused, the same button resumes them.</summary>
    private void PauseAgents()
    {
        if (AgentPool is { Paused: true })
        {
            ResumeAgents();
        }
        else if (!RefusedToAgentsInput(Refusals.IssuesAreThePersons) && AgentPool is { } pool)
        {
            pool.PauseAll();
        }
    }

    private void ResumeAgents()
    {
        if (!RefusedToAgentsInput(Refusals.IssuesAreThePersons) && AgentPool is { } pool)
        {
            pool.Resume();
        }
    }

    /// <summary>The mode switch's two segments, the mode in force chosen.</summary>
    private void ShowModeSwitch()
    {
        HumanModeButton.IsChecked = agentPage is null;
        AgentModeButton.IsChecked = agentPage is not null;
    }

    /// <summary>The program the orchestrator runs as; one place to name another (Pi) later.</summary>
    private IOrchestratorAgent OrchestratorAgent { get; } = new ClaudeOrchestrator();

    /// <summary>The folder's conversation with the orchestrator, begun as the person first sends it a message and kept
    /// while the folder is open, so leaving Agent mode loses none of it: Claude Code in the folder, reading only (a change
    /// or a command refused), told its brief with the first message; a stand-in where the person chose stand-ins, Claude
    /// Code cannot start here, or the folder is not trusted.</summary>
    private async Task<Conversation> ConverseAsync()
    {
        if (conversation is { } going)
        {
            return going;
        }
        string folder = Folder!;
        bool real = AgentPool is not { Kind: AgentKind.StandIn } && OrchestratorAgent.WhyNot() is null && WorkspaceTrust.Trusts(folder);
        AgentLink link;
        if (real)
        {
            link = await OrchestratorAgent.StartAsync(folder);
            link.Session.AskPermission = (request, _) => Task.FromResult(ReadOnly(request));
            link.Session.WriteFile = _ => Task.FromResult(false);
            link.Session.AskQuestions = (request, stop) => UiThread.InvokeAsync(() => agentPage is { } page
                ? page.Orchestrator.AskAsync(request, stop)
                : Task.FromResult<QuestionsAnswer?>(null));
        }
        else
        {
            PretendAgent pretend = new();
            link = new AgentLink(pretend.Session, () => pretend.DisposeAsync());
        }
        orchestrator = link;
        await link.Session.InitializeAsync();
        await link.Session.NewSessionAsync(folder);
        if (real)
        {
            await Passenger.App.AgentMode.AgentPool.ChooseModelAsync(link.Session, AgentPool?.OrchestratorModel);
        }
        conversation = new Conversation(link.Session, real ? words => Passenger.AgentMode.Agents.Orchestrator.Brief(AgentModeFiles!.Board, agentPage?.Board.Milestone, words) : null);
        return conversation;
    }

    /// <summary>The orchestrator's ask to use a tool, as reading only allows it: reading and searching go ahead; every change
    /// and every command is refused, as it plans and builds nothing itself.</summary>
    private static string? ReadOnly(PermissionRequest request)
    {
        bool allow = request.ToolCall.Kind is "read" or "search" or "think" or "fetch";
        string[] kinds = allow ? ["allow_once", "allow_always"] : ["reject_once", "reject_always"];
        return kinds.Select(kind => request.Options.FirstOrDefault(o => o.Kind == kind)?.Id).FirstOrDefault(option => option is not null);
    }

    /// <summary>The agents as they work, in every view: the bar's switches, each card and row, each agent's tile.</summary>
    /// <summary>How often at most the agents' updates are drawn: three agents streaming send dozens a second.</summary>
    public static readonly TimeSpan AgentRedrawEvery = TimeSpan.FromMilliseconds(100);

    private Debounce? agentRedraw;
    private WindowWatch? windowWatch;

    /// <summary>The board agent mode's page last drew, which a read finding the same files leaves drawn.</summary>
    private IssueBoard? drawnBoard;

    /// <summary>The agents' updates drawn together within <see cref="AgentRedrawEvery"/>: the first starts the wait, those
    /// coming during it are drawn with it.</summary>
    private void ShowAgentPoolSoon()
    {
        agentRedraw ??= new Debounce(AgentRedrawEvery, () =>
        {
            ShowAgentPool();
            return Task.CompletedTask;
        });
        if (!agentRedraw.IsWaiting)
        {
            agentRedraw.Restart();
        }
    }

    private void ShowAgentPool()
    {
        if (agentPage is not { } page || AgentPool is not { } pool || AgentModeFiles is not { } files)
        {
            return;
        }
        using IDisposable redraw = AgentModeLog.Redrawing("agent mode's " + page.View);
        page.Bar.ShowAgents(pool);
        page.Bar.PauseButton.Content = actions?[pool.Paused ? A.ResumeAgents : A.PauseAgents]?.Title;
        page.Start.ShowAgents(pool.Kind == AgentKind.StandIn ? "Stand-in agents" : "Claude Code");
        page.Side.ShowAgents(pool, ControlLevels.ForMilestone(files.Board, page.Board.Milestone), pool.QueuedIn(files.Board));
        page.Start.ShowLimit(pool.LimitReached ? pool.Usage : null);
        page.ShowDoing(pool.DoingOn, pool.Asks, pool.MindOf, pool.LogOf, pool.SessionOf, pool.WhoOn, pool.Paused, pool.IsHeld);
        if (page.Agents.IsVisible)
        {
            page.Agents.Show(pool.Slots, files.Board, page.Board.Milestone, pool.Delegated, pool.Asks);
        }
        ShowWaiting(files.Board);
    }

    /// <summary>The mode switch's words: how many of the folder's issues wait for the person, seen from either mode.</summary>
    private void ShowWaiting(IssueBoard board)
    {
        int waiting = BoardColumns.WaitingForPerson(board) + (AgentPool?.Asks.Count ?? 0);
        AgentModeButton.Content = waiting == 0 ? "Agent" : $"Agent · {waiting} {(waiting == 1 ? "needs" : "need")} you";
        // Something more waiting asks for the person's attention, never their keys: the window is not brought forward.
        if (waiting > waitingBefore)
        {
            CallPerson(forward: false);
        }
        waitingBefore = waiting;
    }

    private int waitingBefore;

    /// <summary>The person's answer to an issue's plan waiting for them: Open Plan reads it full width; Approve and Ask
    /// Again change it.</summary>
    private void OnPlan(int id, PlanAnswer answer, string note = "")
    {
        if (answer == PlanAnswer.Open)
        {
            agentPage?.OpenPlan(id);
            return;
        }
        OnBoard(b => answer == PlanAnswer.Approve ? b.ApprovePlanAsync(id) : b.AskAgainAsync(id, note));
    }

    /// <summary>The step an issue's thread offers, taken: added to the backlog, handed to an agent, its plan or report read.</summary>
    private void OnNextStep(int id, NextStep step)
    {
        switch (step)
        {
            case NextStep.AddToBacklog:
                OnBoard(b => b.AddToBacklogAsync(id));
                break;
            case NextStep.PlanIt when !RefusedToAgentsInput(Refusals.IssuesAreThePersons):
                AgentPool?.Delegate(id);
                break;
            case NextStep.ReviewPlan:
                agentPage?.OpenPlan(id);
                break;
            case NextStep.ReviewChange:
                IdeErrors.Observe(OpenReviewAsync(id));
                break;
            case NextStep.Retry when !RefusedToAgentsInput(Refusals.IssuesAreThePersons):
                IdeErrors.Observe(RetryAsync(id));
                break;
            case NextStep.Revert when !RefusedToAgentsInput(Refusals.IssuesAreThePersons):
                IdeErrors.Observe(RevertAsync(id));
                break;
        }
    }

    /// <summary>A level the person picked: written, then the agents take what it lets them; refused to an agent's input.</summary>
    private void OnLevel(Func<IssueBoard, IssueChange> change)
    {
        if (RefusedToAgentsInput(Refusals.IssuesAreThePersons) || AgentModeFiles is not { } files)
        {
            return;
        }
        IdeErrors.Observe(LevelAsync(files, change));
    }

    private async Task LevelAsync(AgentModeFiles files, Func<IssueBoard, IssueChange> change)
    {
        if (await files.ChangeAsync(change) is { } refused)
        {
            Refuse(refused);
        }
        AgentPool?.Pump();
    }

    /// <summary>Retry on an issue an agent stopped on: its stop let go and logged, and the agents free to take it again.</summary>
    private async Task RetryAsync(int id)
    {
        if (AgentModeFiles is { } files && files.Board.IssueOf(id)?.Value is { } issue && Dispatch.Needs(issue)
            && await files.ChangeAsync(b => IssueChanges.AnsweredNeeds(b, id, "Retry", Moments.Now(), Mover.Person)) is { } refused)
        {
            Refuse(refused);
            return;
        }
        AgentPool?.Retry(id);
    }

    /// <summary>A change the person makes from the board, refused to an agent's input into the window.</summary>
    private void OnBoard(Func<BoardActions, Task> act)
    {
        if (!RefusedToAgentsInput(Refusals.IssuesAreThePersons) && boardActions is { } board)
        {
            IdeErrors.Observe(act(board));
        }
    }

    private void SwitchMode()
    {
        UiThread.Check();
        if (RefusedToAgentsInput(Refusals.ModeIsThePersons))
        {
            return;
        }
        if (agentPage is null)
        {
            ShowAgentMode();
        }
        else
        {
            LeaveAgentMode();
        }
    }

    private void ShowAgentMode()
    {
        AgentModePage page = new(address => Browse(address), ConverseAsync, BranchDiffAsync, PlanChangesAsync, BranchFilesOfAsync);
        page.Artifacts.OpenChangesRequested += (_, id) => OpenChanges(id);
        page.Thread.OpenChangesRequested += (_, id) => OpenChanges(id);
        page.Thread.HoldRequested += (_, asked) =>
        {
            if (!RefusedToAgentsInput(Refusals.IssuesAreThePersons) && AgentPool is { } pool)
            {
                if (asked.Pause)
                {
                    pool.PauseIssue(asked.Issue);
                }
                else
                {
                    pool.ResumeIssue(asked.Issue);
                }
            }
        };
        page.StepRequested += (_, step) => OnNextStep(step.Issue, step.Step);
        page.DropRequested += (_, ids) => IdeErrors.Observe(DropIssuesAsync(ids));
        page.Thread.DiffOf = (path, before, after) => AgentDiffAsync(path, before ?? "", after);
        page.Artifacts.PlanRequested += (_, id) => page.OpenPlan(id);
        page.Artifacts.PlanItRequested += (_, id) => OnNextStep(id, NextStep.PlanIt);
        foreach (ApprovalSwitches switches in (ReadOnlySpan<ApprovalSwitches>)[page.Start.Switches, page.Orchestrator.Switches])
        {
            switches.Picked += (_, level) => OnLevel(b => IssueChanges.ProjectLevel(b, level, Mover.Person));
        }
        if (conversation is { } going)
        {
            page.Orchestrator.Attach(going);
        }
        page.TakeWidths(agentListWidth, agentSideWidth);
        Grid.SetRow(page, 1);
        foreach (Control under in Rows.Children.OfType<Control>().Where(c => Grid.GetRow(c) == 1))
        {
            under.IsVisible = false;
        }
        Rows.Children.Add(page);
        agentPage = page;
        // A new page has drawn nothing: its first read draws, whatever was drawn on the one before.
        drawnBoard = null;
        ShowModeSwitch();
        page.Focus();
        if (AgentModeFiles is null)
        {
            AgentModeFiles = new AgentModeFiles(Folder!, (title, paths, write) => ChangeFileAsync(title, paths, write));
            AgentModeFiles.BoardRead += (_, board) =>
            {
                if (drawnBoard is { } drawn && board.ReadsAs(drawn))
                {
                    AgentPool?.Pump();
                    return;
                }
                drawnBoard = board;
                using (AgentModeLog.Redrawing("agent mode after its files were read"))
                {
                    agentPage?.Show(board);
                }
                if (agentPage is { ReviewMode: { IsVisible: true, Issue: { } reviewed } })
                {
                    IdeErrors.Observe(OpenReviewAsync(reviewed.Id));
                }
                ShowWaiting(board);
                AgentPool?.Pump();
                ShowAgentPoolSoon();
            };
        }
        if (AgentPool is null)
        {
            AgentPool = new AgentPool(AgentModeFiles, () => agentPage is { } shownPage ? shownPage.Board.Milestone : shownMilestone, why => Refuse(why),
                PrepareWorktreeAsync, KeepBuiltAsync, id => session.Vcs.Repository is { } git ? Worktrees.PathOf(git.Root, id) : null,
                id => UiThread.InvokeAsync(() => LandAsync(id, Mover.Orchestrator)));
            AgentPool.Changed += (_, _) => ShowAgentPoolSoon();
            // Asked once as Agent mode opens, so the models and the account show before any agent runs.
            IdeErrors.Observe(AgentPool.LookAsync());
            if (!Unseen && windowWatch is null)
            {
                WindowWatch watch = WindowWatch.Start();
                windowWatch = watch;
                Closed += (_, _) => watch.Dispose();
            }
        }
        boardActions = new BoardActions(AgentModeFiles, page.Board, (title, initial, refused) => AskNameAsync(title, initial, refused), why => Refuse(why));
        page.Board.KeyAction = e => keys.Keymap.ActionFor(new Shortcut(Keystroke.From(e)));
        page.Board.OpenRequested += (_, place) => OpenFromAgentMode(place.Path, place.Line);
        page.Board.IssueRequested += (_, card) => page.OpenIssue(card.Id);
        page.Board.RenameRequested += (_, card) => OnBoard(b => b.RenameAsync(card));
        page.Board.DropRequested += (_, card) => OnBoard(b => b.DropAsync(card));
        page.Board.MoveToRequested += (_, asked) => OnBoard(b => b.MoveToAsync(asked.Card, asked.To));
        page.Board.MoveRequested += (_, asked) => OnBoard(b => b.MoveAsync(asked.Card, asked.Step));
        page.Board.PlaceRequested += (_, asked) => OnBoard(b => b.PlaceAsync(asked.Card, asked.To, asked.Index));
        page.Board.PlanAnswered += (_, asked) => OnPlan(asked.Card.Id, asked.Answer);
        page.Board.MilestoneChanged += (_, _) =>
        {
            shownMilestone = page.Board.Milestone;
            AgentPool?.Pump();
            ShowAgentPool();
        };
        page.Thread.NextRequested += (_, asked) => OnNextStep(asked.Issue, asked.Step);
        page.Thread.Replied += (_, said) => IdeErrors.Observe(OnReplyAsync(said.Issue, said.Words));
        page.PlanReview.Answered += (_, asked) =>
        {
            OnPlan(asked.Issue, asked.Answer, asked.Note);
            if (asked.Answer == PlanAnswer.Approve)
            {
                page.GoToNext(asked.Issue);
            }
            else if (asked.Note.Length > 0)
            {
                page.ClosePlan();
            }
        };
        page.Next.Requested += (_, next) =>
        {
            if (next.Step == NextStep.None)
            {
                page.OpenIssue(next.Issue);
            }
            else
            {
                OnNextStep(next.Issue, next.Step);
            }
        };
        page.Orchestrator.ProposalAdded += (_, added) => OnBoard(async b =>
        {
            int first = AgentModeFiles?.Board.NextId ?? 0;
            await b.AddProposalAsync(added.Proposal);
            if (added.Start && AgentPool is { } pool)
            {
                // Each added issue is handed out; one that waits on another plans now and builds once that one lands.
                for (int id = first; id < first + added.Proposal.Issues.Count; id++)
                {
                    pool.Delegate(id);
                }
            }
        });
        page.Orchestrator.RevertRequested += (_, id) => OnNextStep(id, NextStep.Revert);
        page.ReviewMode.Answered += (_, asked) => OnChange(asked.Issue, asked.Answer, asked.Notes);
        page.Artifacts.IssueEdited += (_, edited) => OnBoard(async b =>
        {
            await b.EditIssueAsync(edited);
            if (edited.PlanIt)
            {
                OnNextStep(edited.Issue, NextStep.PlanIt);
            }
        });
        page.Thread.AskAnswered += (_, answered) => OnAsk(answered.Ask, answered.Answer);
        page.Agents.AskAnswered += (_, answered) => OnAsk(answered.Ask, answered.Answer);
        page.Bar.Kind.Chosen += (_, kind) =>
        {
            if (AgentPool is { } pool && pool.Kind != kind && !RefusedToAgentsInput(Refusals.IssuesAreThePersons))
            {
                pool.Kind = kind;
                ShowAgentPool();
                if (pool.SignedIn is null || pool.Models.Count == 0)
                {
                    IdeErrors.Observe(pool.LookAsync());
                }
            }
        };
        page.Bar.Autoplan.IsCheckedChanged += (_, _) =>
        {
            if (AgentPool is { } pool && page.Bar.Autoplan.IsChecked != pool.Autoplan)
            {
                Request(A.RunAgents);
                page.Bar.Autoplan.IsChecked = pool.Autoplan;
            }
        };
        page.Bar.AccountAsked += (_, ask) => OnAccount(ask);
        page.Side.SignInRequested += (_, _) => OnAccount(AccountAsk.SignIn);
        page.Bar.ModelPicked += (_, picked) =>
        {
            if (AgentPool is { } pool && !RefusedToAgentsInput(Refusals.IssuesAreThePersons))
            {
                if (picked.Orchestrator)
                {
                    pool.OrchestratorModel = picked.Model;
                }
                else
                {
                    pool.AgentModel = picked.Model;
                }
            }
        };
        page.Bar.Capacity.Chosen += (_, agents) =>
        {
            if (AgentPool is { } pool && agents != pool.Capacity && !RefusedToAgentsInput(Refusals.IssuesAreThePersons))
            {
                pool.SetCapacity(agents);
            }
        };
        page.Side.NewIssueWords = actions![A.NewIssue]!.Title;
        ActionButtons.Bind(page.Side.NewIssueButton, A.NewIssue, actions, action => Request(action));
        foreach ((Button button, string id) in (ReadOnlySpan<(Button, string)>)[(page.Bar.PauseButton, A.PauseAgents)])
        {
            button.Content = actions![id]!.Title;
            ActionButtons.Bind(button, id, actions, action => Request(action));
        }
        ShowAgentPool();
        IdeErrors.Observe(AgentModeFiles.ReadAsync());
    }

    /// <summary>An issue's worktree made where it is not yet, beside the repository; why not, where it could not be.</summary>
    private async Task<string?> PrepareWorktreeAsync(int id)
    {
        if (session.Vcs.Repository is not { } git)
        {
            return Refusals.AgentsNeedGit;
        }
        string path = Worktrees.PathOf(git.Root, id);
        if (Directory.Exists(path))
        {
            return null;
        }
        GitResult made = await git.AddWorktreeAsync(path, Worktrees.BranchOf(id));
        return made.Succeeded ? null : $"#{id}'s worktree could not be made: {made.Error.Trim()}";
    }

    /// <summary>A note the person leaves on an issue, for the orchestrator, logged on the issue: their answer where the
    /// orchestrator gave up on it (its agent builds again from it); passed on to its agent while one works on it; a note
    /// asking for the plan again while a plan waits; else kept on the issue for whoever takes it next.</summary>
    private async Task OnReplyAsync(int id, string words)
    {
        if (RefusedToAgentsInput(Refusals.IssuesAreThePersons) || AgentModeFiles is not { } files || files.Board.IssueOf(id)?.Value is not { } issue)
        {
            return;
        }
        string when = Moments.Now();
        if (Dispatch.Needs(issue))
        {
            if (await files.ChangeAsync(b => IssueChanges.AnsweredNeeds(b, id, words, when, Mover.Person)) is { } refused)
            {
                Refuse(refused);
            }
            AgentPool?.Retry(id);
            return;
        }
        if (await files.ChangeAsync(b => IssueChanges.Logged(b, id, when, "You noted: " + words)) is { } unlogged)
        {
            Refuse(unlogged);
            return;
        }
        if (AgentPool is { } pool && await pool.SteerAsync(id, "The orchestrator passes on the person's note: " + words))
        {
            await files.ChangeAsync(b => IssueChanges.Logged(b, id, when, "The orchestrator passed it to its agent"));
            return;
        }
        if (issue.State == IssueState.PlanWaiting)
        {
            OnPlan(id, PlanAnswer.AskAgain, words);
        }
    }

    /// <summary>The person's answer to an agent's ask, refused to an agent's own input into the window.</summary>
    private void OnAsk(AgentAsk ask, string? answer)
    {
        if (!RefusedToAgentsInput(Refusals.IssuesAreThePersons))
        {
            AgentPool?.Answer(ask, answer);
        }
    }

    /// <summary>A build's work kept on its issue's branch, committed in its worktree unsigned, as the landing alone is the
    /// person's commit. A stand-in changes no code, so what it built is a note of its own under .passenger.</summary>
    private async Task<string?> KeepBuiltAsync(Issue issue, int run, bool standIn)
    {
        if (session.Vcs.Repository is not { } git)
        {
            return Refusals.AgentsNeedGit;
        }
        string worktree = Worktrees.PathOf(git.Root, issue.Id);
        string note = Path.Combine(worktree, IssueFolder.Kept, "pretend", issue.Id.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".md");
        if (standIn)
        {
            await BackgroundWork.Run(() =>
            {
                Directory.CreateDirectory(Path.GetDirectoryName(note)!);
                AtomicFile.Write(note, Encoding.UTF8.GetBytes($"# #{issue.Id} {issue.Title}\n\nA stand-in agent's change, build {run}: a real agent changes the code here.\n"));
            });
        }
        if ((await Git.OpenAsync(worktree)).Tree is not { } tree)
        {
            return $"#{issue.Id}'s worktree is not a git working tree: {worktree}";
        }
        GitResult kept = await tree.CommitAllAsync($"#{issue.Id} build {run}");
        return kept.Succeeded ? null : $"#{issue.Id}'s build could not be kept on its branch: {kept.Error.Trim()}";
    }

    /// <summary>A file of an issue's change in one column (<see cref="UnifiedDiff"/>): from the version its branch went apart
    /// from to the branch's own, removed lines red, added green.</summary>
    private async Task<Control?> BranchDiffAsync(int id, BranchFile file)
    {
        if (session.Vcs.Repository is not { } git)
        {
            return null;
        }
        string branch = Worktrees.BranchOf(id);
        string full = Path.Combine(git.Root, file.Path.Replace('/', Path.DirectorySeparatorChar));
        string? from = await git.MergeBaseAsync(branch);
        string before = from is null || file.Kind == ChangeKind.Added ? string.Empty : (await session.Vcs.VersionAsync(from, full, full))?.Text ?? string.Empty;
        string after = file.Kind == ChangeKind.Deleted ? string.Empty : (await session.Vcs.VersionAsync(branch, full, full))?.Text ?? string.Empty;
        return await AgentDiffAsync(full, before, after);
    }

    /// <summary>A change to a file in one column, as agent mode shows one (<see cref="ChangeDiff.Of"/>): in the
    /// file's colours, its removed lines and its added ones tinted, read-only.</summary>
    private static async Task<Control> AgentDiffAsync(string path, string before, string after)
    {
        TextSnapshot text = new TextDocument(after).Snapshot;
        Passenger.Vcs.FileDiff diff = await BackgroundWork.Run(() => Passenger.Vcs.FileDiff.Compare(before, text));
        return ChangeDiff.Of(path, diff, after);
    }

    /// <summary>Sign Out of Claude Code, from Agent mode's settings: the agents working stopped first, none started until
    /// the person signs in again.</summary>
    private async Task SignOutAsync()
    {
        if (AgentPool is { } pool && await pool.SignOutAsync() is { } why)
        {
            Refuse(why);
        }
    }

    /// <summary>The account's card or the side's Sign in: each refused to an agent's input, as the account is the person's.</summary>
    private void OnAccount(AccountAsk ask)
    {
        if (RefusedToAgentsInput(Refusals.AccountIsThePersons))
        {
            return;
        }
        switch (ask)
        {
            case AccountAsk.SignIn:
                IdeErrors.Observe(SignInAsync());
                break;
            case AccountAsk.SignOut:
                IdeErrors.Observe(SignOutAsync());
                break;
            case AccountAsk.ShowTerminal:
                LeaveAgentMode();
                ShowToolWindow(ToolWindowIds.Terminal);
                break;
            case AccountAsk.CancelSignIn:
                signInRun?.Stop();
                break;
        }
    }

    /// <summary>The person's sign-in under way, in its Terminal tab; null while none runs.</summary>
    private Passenger.App.Run.TerminalRun? signInRun;

    /// <summary>Sign in: Claude Code's own sign-in in a tab of the Terminal, which opens the person's browser, Agent mode
    /// left as it is (Show the Terminal goes there); once it ends, Claude Code is asked again and the agents go on.</summary>
    private async Task SignInAsync()
    {
        if (AgentPool is not { } pool || Folder is not { } folder)
        {
            return;
        }
        if (signInRun is not null)
        {
            OnAccount(AccountAsk.ShowTerminal);
            return;
        }
        if (pool.SignInMethod is not { Command: { } command } method)
        {
            Refuse(Refusals.NoClaudeSignIn);
            return;
        }
        Passenger.App.Run.TerminalRun run = await TerminalPanel.RunAsync("Claude Code sign-in", ChildProcesses.Command(command, method.Args, folder));
        signInRun = run;
        pool.SignInRuns(true);
        try
        {
            await run.Ended;
        }
        finally
        {
            signInRun = null;
            pool.SignInRuns(false);
        }
        await pool.LookAsync();
    }

    /// <summary>Drop from the task list or Progress: the issues out of the board as the board's own Drop takes them, one
    /// change Undo takes back, the agent on any of them stopped first.</summary>
    private async Task DropIssuesAsync(IReadOnlyList<int> ids)
    {
        if (ids.Count == 0 || RefusedToAgentsInput(Refusals.IssuesAreThePersons) || AgentModeFiles is not { } files)
        {
            return;
        }
        foreach (int id in ids)
        {
            AgentPool?.StopOn(id);
        }
        if (await files.ChangeAsync(b => IssueChanges.Dropped(b, ids, Mover.Person)) is { } refused)
        {
            Refuse(refused);
            AgentPool?.Pump();
        }
    }

    /// <summary>A plan's changes since its agent last wrote it again, in one column (<see cref="UnifiedDiff"/>).</summary>
    private Task<Control?> PlanChangesAsync(int id) =>
        Task.FromResult<Control?>(AgentModeFiles is { } files && files.Board.PreviousPlanOf(id) is { } before && files.Board.PlanOf(id) is { } plan
            ? UnifiedDiff.Of(before, plan.Value.Text)
            : null);

    /// <summary>The files an issue's branch changed, by path, none where the folder has no repository or no such branch.</summary>
    private async Task<IReadOnlyList<BranchFile>> BranchFilesOfAsync(int id) =>
        // Git is asked only while the issue's worktree stands: before its plan is approved and once it lands there is no branch.
        session.Vcs.Repository is { } git && Directory.Exists(Worktrees.PathOf(git.Root, id)) ? await git.BranchFilesAsync(Worktrees.BranchOf(id)) : [];

    /// <summary>Open Changes: the issue's worktree in a window of its own, in Human mode, where the editor and its diff
    /// read the code, as the owner's design keeps line-by-line reading out of Agent mode.</summary>
    private void OpenChanges(int id)
    {
        if (session.Vcs.Repository is not { } git || Worktrees.PathOf(git.Root, id) is not { } worktree || !Directory.Exists(worktree))
        {
            Refuse($"#{id} has no worktree to open: it is made once its plan is approved, and taken out once it lands");
            return;
        }
        PassengerApp.OpenProject(worktree, OpenTarget.NewWindow, this);
    }

    /// <summary>Review mode for an issue's change: the files its branch changed, why it would not land now, its plan and its
    /// report, over the workspace.</summary>
    private async Task OpenReviewAsync(int id)
    {
        if (agentPage is not { } page || AgentModeFiles is not { } files || files.Board.IssueOf(id) is not { } issue)
        {
            return;
        }
        if (session.Vcs.Repository is not { } git)
        {
            Refuse(Refusals.AgentsNeedGit);
            return;
        }
        string branch = Worktrees.BranchOf(id);
        IReadOnlyList<BranchFile> changed = await git.BranchFilesAsync(branch);
        string? why = issue.Value.State == IssueState.ReviewWaiting ? await git.WhyNotLandedAsync(branch) : null;
        page.ReviewMode.Show(issue.Value, changed, why, files.Board.PlanOf(id)?.Value, files.Board.ReportOf(id));
        if (!page.ReviewMode.IsVisible)
        {
            page.ShowReviewMode();
        }
    }

    /// <summary>The person's answer to a change: landed by Passenger, or sent back to its agent with their notes.</summary>
    private void OnChange(int id, ChangeAnswer answer, string notes)
    {
        if (!RefusedToAgentsInput(Refusals.IssuesAreThePersons))
        {
            IdeErrors.Observe(answer == ChangeAnswer.Land ? LandAsync(id, Mover.Person) : RequestChangesAsync(id, notes));
        }
    }

    private async Task RequestChangesAsync(int id, string notes)
    {
        if (AgentModeFiles is not { } files)
        {
            return;
        }
        if (await files.ChangeAsync(b => IssueChanges.RequestChanges(b, id, notes, Mover.Person)) is { } why)
        {
            agentPage?.ReviewMode.ShowSent(why);
            return;
        }
        agentPage?.ReviewMode.ShowSent(null);
        // Back on its page, where the timeline says it was sent back and its agent takes it again.
        agentPage?.OpenIssue(id);
        AgentPool?.Retry(id);
    }

    /// <summary>Approve &amp; Land: the issue landing at the person's word, its branch landed by Passenger as one commit,
    /// then landed and its worktree taken out; a landing that fails goes back to waiting for review, saying why.</summary>
    private async Task<string?> LandAsync(int id, Mover by)
    {
        if (AgentModeFiles is not { } files || session.Vcs.Repository is not { } git || files.Board.IssueOf(id) is not { } issue)
        {
            return $"#{id} cannot land: Agent mode has no repository open";
        }
        if (by == Mover.Person)
        {
            agentPage?.ReviewMode.ShowLanding(null);
        }
        if (await files.ChangeAsync(b => IssueChanges.NewState(b, id, IssueState.Landing, by)) is { } refused)
        {
            agentPage?.ReviewMode.ShowLanding(null, refused);
            Refuse(refused);
            return refused;
        }
        VcsOutcome landed = await session.Vcs.LandAsync(Worktrees.BranchOf(id), Worktrees.LandingMessage(id, issue.Value.Title));
        if (!landed.Succeeded)
        {
            await files.ChangeAsync(b => IssueChanges.NewState(b, id, IssueState.ReviewWaiting, Mover.Passenger));
            agentPage?.ReviewMode.ShowLanding(null, landed.Message);
            Refuse(landed.Message);
            return landed.Message;
        }
        string commit = (await git.HeadAsync())?.Hash ?? "";
        await files.ChangeAsync(b => IssueChanges.Landed(b, id, commit, Mover.Passenger));
        if (by == Mover.Person && agentPage is { } page)
        {
            page.ReviewMode.ShowLanding(commit);
            // Its own page says it landed, as one commit, with what comes next in the list beside it.
            page.OpenIssue(id);
        }
        GitResult removed = await git.RemoveWorktreeAsync(Worktrees.PathOf(git.Root, id), Worktrees.BranchOf(id));
        if (!removed.Succeeded)
        {
            Refuse($"#{id} landed, but its worktree stays: {removed.Error.Trim()}");
        }
        return null;
    }

    /// <summary>Revert…: a landed change taken back by a commit of its own, as the Git log's Revert makes one, the person
    /// asked first; the issue back in the backlog.</summary>
    private async Task RevertAsync(int id)
    {
        if (AgentModeFiles is not { } files || files.Board.IssueOf(id)?.Value is not { LandedAs: { } hash } issue)
        {
            return;
        }
        if (!await Confirm($"Revert #{id}?", $"\"{Worktrees.LandingMessage(id, issue.Title)}\" is taken back by a new commit on the current branch, and the issue goes back to the backlog.", "Revert"))
        {
            return;
        }
        VcsOutcome reverted = await session.Vcs.RevertAsync(hash);
        if (!reverted.Succeeded)
        {
            Refuse(reverted.Message);
            return;
        }
        if (await files.ChangeAsync(b => IssueChanges.Reverted(b, id, Mover.Person)) is { } why)
        {
            Refuse(why);
        }
    }

    /// <summary>The milestone the board last showed, which the agents keep working in while Agent mode is left.</summary>
    private string? shownMilestone;

    /// <summary>Leaves Agent mode for a file of it in the editor, at a line from 0.</summary>
    private void OpenFromAgentMode(string path, int line)
    {
        LeaveAgentMode();
        NavigateTo(path, new TextPosition(Math.Max(0, line), 0));
    }

    /// <summary>The board read again, as the folder's watcher hears a change of its files (another editor's, a git pull's,
    /// Passenger's own), or hears it lost changes, which may have been any.</summary>
    private void AgentModeFolderChanged(FolderChanges changes)
    {
        if (AgentModeFiles is not { } files || Folder is not { } folder)
        {
            return;
        }
        string kept = Path.Combine(folder, IssueFolder.Kept);
        if (changes.Lost || changes.Paths.Any(path => PathNames.Within(path, kept)))
        {
            IdeErrors.Observe(files.ReadAsync());
        }
    }

    /// <summary>Human mode again: the page gone, what it covered shown as it was, the editor given the keys it had.</summary>
    private void LeaveAgentMode()
    {
        if (agentPage is not { } page)
        {
            return;
        }
        shownMilestone = page.Board.Milestone;
        (double list, double side) = page.PaneWidths;
        if (list > 0)
        {
            agentListWidth = list;
            agentSideWidth = side > 0 ? side : agentSideWidth;
            KeepWorkspace();
        }
        agentPage = null;
        Rows.Children.Remove(page);
        foreach (Control under in Rows.Children.OfType<Control>().Where(c => Grid.GetRow(c) == 1))
        {
            under.IsVisible = true;
        }
        ShowModeSwitch();
        if (Editors.Active is not null)
        {
            FocusEditor();
        }
    }

    /// <summary>The folder closed: back to Human mode, its agents ended and its files let go.</summary>
    private void EndAgentMode()
    {
        LeaveAgentMode();
        if (AgentPool is { } pool)
        {
            IdeErrors.Observe(pool.EndAsync());
        }
        AgentPool = null;
        agentRedraw?.Stop();
        windowWatch?.Dispose();
        windowWatch = null;
        AgentModeFiles = null;
        boardActions = null;
        conversation = null;
        shownMilestone = null;
        if (orchestrator is { } talking)
        {
            orchestrator = null;
            IdeErrors.Observe(talking.DisposeAsync().AsTask());
        }
    }
}
