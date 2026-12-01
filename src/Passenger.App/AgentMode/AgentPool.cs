using System.Diagnostics;
using Passenger.Acp;
using Passenger.AgentMode.Agents;
using Passenger.AgentMode.Gates;
using Passenger.AgentMode.Issues;
using Passenger.AgentMode.Plans;
using Passenger.Core;

namespace Passenger.App.AgentMode;

/// <summary>Which agents work: Claude Code's, or stand-ins that answer in a set way, to try the flow with no account.</summary>
public enum AgentKind
{
    ClaudeCode,
    StandIn,
}

/// <summary>One agent as the person sees it: its number, the issue it works on (null while free), what it does in a few
/// words, its last steps, and the issue it left waiting for the person, while it is free.</summary>
/// <summary>One step of an issue's session as its page lists it: the phase it was in (Plan, Build, Test, Review), its
/// kind (read, edit, execute, search, or note for what Passenger said), its words, when, and what it carried as it ran: the
/// files it changed (before and after) and the output it gave.</summary>
public sealed class SessionStep(string id, string phase, string kind, string words, string when)
{
    public string Id { get; } = id;

    public string Phase { get; } = phase;

    public string Kind { get; } = kind;

    public string Words { get; set; } = words;

    public string When { get; } = when;

    /// <summary>Who took it: an agent by number, or the orchestrator, with the model where the adapter said it.</summary>
    public string Who { get; init; } = "";

    /// <summary>Whether it ended failed.</summary>
    public bool Failed { get; set; }

    /// <summary>The files it changed: path, what it held before (null for a new file or one not sent), what it holds after.</summary>
    public List<(string Path, string? Before, string After)> Changes { get; } = [];

    /// <summary>The output it gave, as the agent sent it, at most <see cref="MostOutput"/> characters.</summary>
    public List<string> Output { get; } = [];

    /// <summary>How much of a file's text a step keeps, before and after.</summary>
    public const int MostFile = 200_000;

    /// <summary>How much output a step keeps.</summary>
    public const int MostOutput = 64_000;

    /// <summary>What a file's text was replaced by where it is longer than a step keeps.</summary>
    public const string TooLarge = "(This file is too large to show here: Open Changes shows it whole.)";

    private int heard;

    /// <summary>Changes since a page last drew the step: each update of its output or files moves it.</summary>
    public int Version { get; private set; }

    /// <summary>A file's text as a step keeps it.</summary>
    public static string Kept(string text) => text.Length > MostFile ? TooLarge : text;

    /// <summary>A changed file's path as the step names it, below the folder the agent works in.</summary>
    public static string PathIn(string path, string folder) => PathNames.Relative(path, folder) ?? Path.GetFileName(path);

    /// <summary>Output heard, kept once and only while there is room.</summary>
    public void Hear(string text)
    {
        if (Output.Contains(text))
        {
            return;
        }
        if (heard + text.Length > MostOutput)
        {
            if (heard < MostOutput)
            {
                Output.Add(text[..Math.Max(0, MostOutput - heard)] + "\n… (the rest is left out)");
                heard = MostOutput;
                Version++;
            }
            return;
        }
        heard += text.Length;
        Output.Add(text);
        Version++;
    }

    /// <summary>A file it changed, kept.</summary>
    public void Changed() => Version++;
}

public sealed record AgentSlot(int Number, int? Issue, string Doing, IReadOnlyList<string> Steps, int? LeftWaiting)
{
    /// <summary>The files the agent wrote on its issue, by their paths below its folder, in the order first written.</summary>
    public IReadOnlyList<string> Files { get; init; } = [];

    /// <summary>How long it has worked on its issue, in words; empty while free.</summary>
    public string For { get; init; } = "";
}

/// <summary>An agent's ask waiting for the person: a command the policy leaves to them (no choices: Allow or Deny), or a
/// question of the agent's own with its choices; the issue and agent, and the answer to come (the choice, "Allow", or null
/// for Deny or Skip).</summary>
public sealed class AgentAsk(int issue, int agent, string words, IReadOnlyList<string> choices)
{
    /// <summary>The answer a command's Allow gives.</summary>
    public const string Allow = "Allow";

    public int Issue { get; } = issue;

    public int Agent { get; } = agent;

    /// <summary>The command it would run, or its question.</summary>
    public string Words { get; } = words;

    /// <summary>A question's choices; none for a command.</summary>
    public IReadOnlyList<string> Choices { get; } = choices;

    public bool IsCommand => Choices.Count == 0;

    /// <summary>Its buttons' words and the answer each gives: Allow and Deny for a command, a choice each and Skip for a question.</summary>
    public IReadOnlyList<(string Words, string? Answer)> Options =>
        IsCommand ? [("Allow", Allow), ("Deny", null)] : [.. Choices.Select(c => (c, (string?)c)), ("Skip", null)];

    internal TaskCompletionSource<string?> Answer { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
}

/// <summary>The folder's agents: up to <see cref="Capacity"/> at once, each taking one issue at a time as
/// <see cref="Dispatch"/> chooses it in the milestone shown: an approved plan to build first (or a change sent back), then
/// an issue the person delegated (Plan It), then, with <see cref="Autoplan"/> on, the backlog's next ready issue. Each step
/// runs in an agent session of its own: planning in the folder, every change refused; building in the issue's worktree,
/// which <paramref name="prepare"/> makes first, under <see cref="CommandPolicy"/>, each build's work kept on its branch by
/// <paramref name="built"/>. What the policy leaves to the person waits in <see cref="Asks"/>. Pause stops them taking
/// more; a step under way ends first. Closing the folder ends them.</summary>
public sealed class AgentPool(AgentModeFiles files, Func<string?> milestone, Action<string> say,
    Func<int, Task<string?>>? prepare = null, Func<Issue, int, bool, Task<string?>>? built = null, Func<int, string?>? worktreeOf = null,
    Func<int, Task<string?>>? land = null)
{
    /// <summary>The most agents that work at once.</summary>
    public const int MostAgents = 4;

    /// <summary>How many steps an agent keeps to show.</summary>
    public const int StepsKept = 6;

    private readonly List<Worker> workers = [];
    private readonly List<int> delegated = [];
    private readonly HashSet<int> passedOver = [];
    private readonly List<AgentAsk> asks = [];

    private readonly Dictionary<int, List<string>> logs = [];
    private readonly Dictionary<int, List<SessionStep>> sessions = [];

    /// <summary>How many steps each stand-in agent streams at every prompt before it answers (<see cref="PretendAgent"/>).</summary>
    public int StandInStreams { get; set; }

    /// <summary>How many steps of an issue's session are kept.</summary>
    public const int SessionKept = 600;

    /// <summary>An issue's session as it ran while Passenger was open, oldest step first.</summary>
    public IReadOnlyList<SessionStep> SessionOf(int issue) => sessions.TryGetValue(issue, out List<SessionStep>? steps) ? [.. steps] : [];

    /// <summary>A step of an issue's session, kept (the oldest let go past <see cref="SessionKept"/>).</summary>
    private SessionStep Note(int issue, Worker worker, string kind, string words, string id = "")
    {
        string phase = worker.Phase;
        if (!sessions.TryGetValue(issue, out List<SessionStep>? steps))
        {
            sessions[issue] = steps = [];
        }
        SessionStep step = new(id, phase, kind, words, $"{DateTimeOffset.Now:HH:mm}")
        {
            Who = (phase == "Review" ? "The orchestrator" : $"Agent {worker.Number}") + (worker.Model is { } model ? " · " + model : ""),
        };
        steps.Add(step);
        if (steps.Count > SessionKept)
        {
            steps.RemoveAt(0);
        }
        return step;
    }

    /// <summary>How many lines of an issue's agent log are kept.</summary>
    public const int LogKept = 400;

    /// <summary>The account Claude Code is signed in as, as its adapter last said; null until one says.</summary>
    public string? Account { get; private set; }

    /// <summary>Whether Claude Code is signed in, as a look, a sign-out or an agent last found; null until known. Signed
    /// out, no agent starts: each would only fail.</summary>
    public bool? SignedIn { get; private set; }

    /// <summary>The command Claude Code names to sign in with in a terminal; null until a look finds one.</summary>
    public AuthMethod? SignInMethod { get; private set; }

    /// <summary>The plan Claude Code's account is on ("Claude Max"), as it last said; null where it named none.</summary>
    public string? Plan { get; private set; }

    /// <summary>Whether the person's sign-in runs now: Claude Code's own, in a tab of the Terminal.</summary>
    public bool SigningIn { get; private set; }

    /// <summary>The person's sign-in begun or ended.</summary>
    public void SignInRuns(bool runs)
    {
        UiThread.Check();
        SigningIn = runs;
        Tell();
    }

    /// <summary>Whether Passenger is asking Claude Code itself now (a look or a sign-out), with no task.</summary>
    public bool Asking { get; private set; }

    /// <summary>Claude Code asked, with no task: which models it offers and whether it is signed in, from a session opened
    /// and let go of with no prompt sent, so it costs nothing of the person's usage.</summary>
    public async Task LookAsync()
    {
        UiThread.Check();
        if (Kind != AgentKind.ClaudeCode || Asking || ClaudeAgents.WhyNot() is not null || !WorkspaceTrust.Trusts(files.Folder))
        {
            return;
        }
        Asking = true;
        Tell();
        AgentLink? link = null;
        try
        {
            using (AgentModeLog.During("asking Claude Code its models and account"))
            {
                link = await ClaudeAgents.StartAsync(files.Folder);
            }
            AcpSession session = link.Session;
            session.AccountChanged += UiThread.Marshal<AccountStatus>(TakeAccount);
            await session.InitializeAsync();
            SignInMethod = session.AuthMethods.FirstOrDefault(m => m.Command is not null) ?? SignInMethod;
            await session.NewSessionAsync(files.Folder);
            SignedIn = true;
            if (ModelOption(session.Config) is { } model)
            {
                Models = model.Choices;
                DefaultModel = model.Current;
            }
            AgentModeLog.Write($"Claude Code is signed in{(Account is { } who ? " as " + who : "")}; it offers {Models.Count} models");
        }
        catch (AcpError failed) when (failed.IsAuthRequired)
        {
            SignedIn = false;
            Account = null;
            AgentModeLog.Write("Claude Code is not signed in: no agent starts until the person signs in");
        }
        catch (AcpError failed)
        {
            AgentModeLog.Write($"Claude Code could not be asked its models and account: {failed.Message}");
        }
        finally
        {
            if (link is not null)
            {
                await link.DisposeAsync();
            }
            Asking = false;
            Tell();
            Pump();
        }
    }

    /// <summary>Sign Out: Claude Code's account let go of, the agents working stopped first (their tasks keep their state
    /// and files, taken again once the person signs in); null once out, else why not.</summary>
    public async Task<string?> SignOutAsync()
    {
        UiThread.Check();
        if (Asking)
        {
            return "Passenger is asking Claude Code already: try again in a moment";
        }
        bool? was = SignedIn;
        Asking = true;
        SignedIn = false;
        foreach (int issue in workers.Select(w => w.Issue).OfType<int>().ToList())
        {
            LetGo(issue);
        }
        Tell();
        AgentLink? link = null;
        try
        {
            link = await ClaudeAgents.StartAsync(files.Folder);
            await link.Session.InitializeAsync();
            SignInMethod = link.Session.AuthMethods.FirstOrDefault(m => m.Command is not null) ?? SignInMethod;
            await link.Session.LogoutAsync();
            Account = null;
            AgentModeLog.Write("Claude Code signed out by the person");
            return null;
        }
        catch (AcpError failed)
        {
            SignedIn = was;
            return $"Claude Code did not sign out: {failed.Message}";
        }
        finally
        {
            if (link is not null)
            {
                await link.DisposeAsync();
            }
            Asking = false;
            Tell();
            Pump();
        }
    }

    /// <summary>Who Claude Code says it is signed in as; an account update with none in use is a sign-out.</summary>
    private void TakeAccount(AccountStatus status)
    {
        AgentAccount? active = status.Accounts.FirstOrDefault(a => a.Active);
        Account = active is null ? null : active.Email ?? active.Label;
        Plan = active is { Email: not null } ? active.Label : null;
        if (Account is not null)
        {
            SignedIn = true;
        }
        Tell();
    }

    /// <summary>Claude's usage, as its adapter last said: the limit reached (with when it resets), or how much of a window is
    /// used; null until one says.</summary>
    public string? Usage { get; private set; }

    /// <summary>The usage window nearest its limit, as the adapter last told it; null until an agent starts.</summary>
    public UsageWindow? UsageNow { get; private set; }

    /// <summary>A usage window's name in words ("five_hour" is the 5-hour window).</summary>
    public static string WindowName(string name) => name switch
    {
        "five_hour" => "5-hour window",
        "seven_day" => "This week",
        "seven_day_opus" => "This week, Opus",
        "seven_day_sonnet" => "This week, Sonnet",
        _ => name.Replace('_', ' '),
    };

    /// <summary>Whether Claude refuses requests until its usage limit resets.</summary>
    public bool LimitReached { get; private set; }

    /// <summary>The models the adapter offers, as its model option lists them; none until a session starts.</summary>
    public IReadOnlyList<ConfigChoice> Models { get; private set; } = [];

    /// <summary>The model Claude Code uses where none is chosen, as a session of its own first said; null until one says.</summary>
    public string? DefaultModel { get; private set; }

    /// <summary>The skills and commands the agents have, by name, as the adapter last listed them.</summary>
    public IReadOnlyList<string> Skills { get; private set; } = [];

    /// <summary>The model the building agents use (a value of <see cref="Models"/>); null for the adapter's own.</summary>
    public string? AgentModel { get; set; }

    /// <summary>The model the orchestrator and its reviews use; null for the adapter's own.</summary>
    public string? OrchestratorModel { get; set; }

    /// <summary>An issue's agent log: each step, what its agents said of themselves, and why one stopped, oldest first.</summary>
    public IReadOnlyList<string> LogOf(int issue) => logs.TryGetValue(issue, out List<string>? lines) ? [.. lines] : [];

    /// <summary>The model an agent on an issue uses and how full its context is, in a few words; null where none works on it.</summary>
    public string? MindOf(int issue) => workers.FirstOrDefault(w => w.Issue == issue) is { } w && (w.Model is not null || w.ContextSize > 0)
        ? string.Join(" · ", new[] { w.Model, w.ContextSize > 0 ? $"context {100 * w.ContextUsed / w.ContextSize}%" : null }.OfType<string>())
        : null;

    /// <summary>The issues whose plan is approved and which wait for a free agent to build them.</summary>
    public int QueuedIn(IssueBoard board) => board.Issues.Count(i => i.Value.State is IssueState.Building or IssueState.ChangesRequested
        && !workers.Any(w => w.Issue == i.Value.Id) && !Dispatch.Needs(i.Value));

    /// <summary>An issue an agent stopped on taken again: passed over no more, its agents free to take it.</summary>
    public void Retry(int issue)
    {
        UiThread.Check();
        passedOver.Remove(issue);
        Pump();
    }

    /// <summary>How many agents may work at once, 1 to <see cref="MostAgents"/>.</summary>
    public int Capacity { get; private set; } = 3;

    /// <summary>Which agents work; Claude Code's unless the person chose stand-ins.</summary>
    public AgentKind Kind { get; set; } = AgentKind.ClaudeCode;

    /// <summary>Whether agents take the backlog's ready issues of themselves.</summary>
    public bool Autoplan { get; private set; }

    /// <summary>Whether the person paused them: none takes new work until they delegate or switch Autoplan on again.</summary>
    public bool Paused { get; private set; }

    /// <summary>The issues the person delegated that no agent has taken yet, in the order delegated.</summary>
    public IReadOnlyList<int> Delegated => delegated;

    /// <summary>The agents' asks waiting for the person, the oldest first.</summary>
    public IReadOnlyList<AgentAsk> Asks => asks;

    /// <summary>Each agent there is, the busy and the free.</summary>
    public IReadOnlyList<AgentSlot> Slots =>
    [
        .. Enumerable.Range(1, Capacity).Select(n => workers.FirstOrDefault(w => w.Number == n) is { } w
            ? new AgentSlot(n, w.Issue, w.Doing, [.. w.Steps], w.Issue is null ? w.LeftWaiting : null)
            {
                Files = [.. w.Files],
                For = w.Issue is null ? "" : Durations.Said(Stopwatch.GetElapsedTime(w.Started)),
            }
            : new AgentSlot(n, null, "Free", [], null)),
    ];

    /// <summary>What an agent does on an issue now, with how long it has worked on it; null where none works on it.</summary>
    public string? DoingOn(int issue) => workers.FirstOrDefault(w => w.Issue == issue) is { } w
        ? $"{w.Doing} · {Durations.Said(Stopwatch.GetElapsedTime(w.Started))}"
        : null;

    /// <summary>Who works on an issue now, in a few words: the agent (the orchestrator for a review), its model and how full
    /// its context is; null where none does.</summary>
    public string? WhoOn(int issue) => workers.FirstOrDefault(w => w.Issue == issue) is { } w
        ? string.Join(" · ", new[]
        {
            w.Phase == "Review" ? "The orchestrator" : $"Agent {w.Number}",
            w.Model,
            w.ContextSize > 0 ? $"context {(int)(100.0 * w.ContextUsed / w.ContextSize)}%" : null,
        }.OfType<string>())
        : null;

    /// <summary>The steps the agent working on an issue has taken, oldest first; none where none works on it.</summary>
    public IReadOnlyList<string> StepsOn(int issue) => workers.FirstOrDefault(w => w.Issue == issue) is { } w ? [.. w.Steps] : [];

    /// <summary>The person's words to the agent working on an issue, put into the turn it is on; false where none works on it.</summary>
    public async Task<bool> SteerAsync(int issue, string words)
    {
        UiThread.Check();
        if (workers.FirstOrDefault(w => w.Issue == issue)?.Link is not { } link)
        {
            return false;
        }
        await link.Session.SteerAsync(words);
        return true;
    }

    /// <summary>How many agents work now.</summary>
    public int Busy => workers.Count(w => w.Issue is not null);

    /// <summary>The agents' work changed: one took an issue, took a step, asked, or came free.</summary>
    public event EventHandler? Changed;

    /// <summary>An issue the person hands to an agent to plan, taken as soon as one is free.</summary>
    public void Delegate(int issue)
    {
        UiThread.Check();
        if (!delegated.Contains(issue))
        {
            delegated.Add(issue);
        }
        passedOver.Remove(issue);
        Paused = false;
        Tell();
        Pump();
    }

    public void SetAutoplan(bool on)
    {
        UiThread.Check();
        Autoplan = on;
        Paused &= !on;
        Tell();
        Pump();
    }

    public void SetCapacity(int agents)
    {
        UiThread.Check();
        Capacity = Math.Clamp(agents, 1, MostAgents);
        Tell();
        Pump();
    }

    /// <summary>Every agent stops now and none takes new work; Autoplan goes off. An issue an agent worked on keeps its
    /// state, so it is taken again from where its files stand once the person resumes.</summary>
    public void PauseAll()
    {
        UiThread.Check();
        Paused = true;
        Autoplan = false;
        List<Worker> stopping = [.. workers.Where(w => w.Link is not null)];
        foreach (Worker worker in stopping)
        {
            // Let go of before its link ends, so its run ends quietly rather than as an agent that failed.
            workers.Remove(worker);
            AgentModeLog.Write($"agent {worker.Number} paused on #{worker.Issue}");
            if (worker.Link is { } link)
            {
                worker.Link = null;
                IdeErrors.Observe(link.DisposeAsync().AsTask());
            }
        }
        Tell();
    }

    private readonly HashSet<int> held = [];

    /// <summary>Whether the person paused this one issue: no agent takes it until they resume it.</summary>
    public bool IsHeld(int issue) => held.Contains(issue);

    /// <summary>The agent on one issue stops now and none takes it again until the person resumes it; the other agents
    /// work on. The issue keeps its state, so it is taken again from where its files stand.</summary>
    public void PauseIssue(int issue)
    {
        UiThread.Check();
        held.Add(issue);
        LetGo(issue);
        AgentModeLog.Write($"#{issue} paused by the person");
        Tell();
        Pump();
    }

    /// <summary>The agent on an issue the person dropped stops now; nothing holds the issue, as no agent takes a dropped one.</summary>
    public void StopOn(int issue)
    {
        UiThread.Check();
        if (LetGo(issue))
        {
            AgentModeLog.Write($"#{issue}'s agent stopped: the person dropped it");
            Tell();
        }
    }

    /// <summary>The agent on an issue let go of, if one works on it; whether one did.</summary>
    private bool LetGo(int issue)
    {
        if (workers.FirstOrDefault(w => w.Issue == issue) is not { } worker)
        {
            return false;
        }
        // Let go of before its link ends, so its run ends quietly rather than as an agent that failed.
        workers.Remove(worker);
        if (worker.Link is { } link)
        {
            worker.Link = null;
            IdeErrors.Observe(link.DisposeAsync().AsTask());
        }
        return true;
    }

    /// <summary>An issue paused alone is taken again by the next free agent.</summary>
    public void ResumeIssue(int issue)
    {
        UiThread.Check();
        if (held.Remove(issue))
        {
            AgentModeLog.Write($"#{issue} resumed by the person");
            Tell();
            Pump();
        }
    }

    /// <summary>The agents take work again: each paused issue is taken from where its files stand.</summary>
    public void Resume()
    {
        UiThread.Check();
        Paused = false;
        AgentModeLog.Write("the agents resume");
        Tell();
        Pump();
    }

    /// <summary>The person's answer to an agent's ask: a choice, <see cref="AgentAsk.Allow"/>, or null for Deny or Skip.</summary>
    public void Answer(AgentAsk ask, string? answer)
    {
        UiThread.Check();
        if (asks.Remove(ask))
        {
            ask.Answer.TrySetResult(answer);
            Tell();
        }
    }

    /// <summary>Gives each free agent its next work, while there is some: called again as the board changes, so a plan the
    /// person approves is built and the next issue planned.</summary>
    public void Pump()
    {
        UiThread.Check();
        if (Paused || SignedIn == false && Kind == AgentKind.ClaudeCode)
        {
            return;
        }
        IssueBoard board = files.Board;
        for (int number = 1; number <= Capacity; number++)
        {
            Worker? worker = workers.FirstOrDefault(w => w.Number == number);
            if (worker?.Issue is not null)
            {
                continue;
            }
            HashSet<int> busy = [.. workers.Select(w => w.Issue).OfType<int>(), .. passedOver, .. held];
            if (Dispatch.Next(board, milestone(), busy, delegated, Autoplan) is not { } next)
            {
                return;
            }
            if (worker is null)
            {
                worker = new Worker(number);
                workers.Add(worker);
            }
            worker.Issue = next.Id;
            worker.LeftWaiting = null;
            worker.Steps.Clear();
            worker.Seen.Clear();
            worker.Files.Clear();
            worker.Model = null;
            worker.Calls.Clear();
            worker.Phase = next.Kind switch
            {
                WorkKind.Build => "Build",
                WorkKind.ReviewPlan or WorkKind.ReviewChange => "Review",
                _ => "Plan",
            };
            worker.ContextUsed = 0;
            worker.ContextSize = 0;
            worker.Started = Stopwatch.GetTimestamp();
            delegated.Remove(next.Id);
            IdeErrors.Observe(WorkAsync(worker, next.Id, next.Kind));
        }
    }

    /// <summary>Ends every agent, a step under way let go with its last change kept, every ask answered no.</summary>
    public async Task EndAsync()
    {
        UiThread.Check();
        Paused = true;
        foreach (AgentAsk ask in asks)
        {
            ask.Answer.TrySetResult(null);
        }
        asks.Clear();
        List<Worker> ending = [.. workers];
        workers.Clear();
        foreach (Worker worker in ending)
        {
            if (worker.Link is { } link)
            {
                worker.Link = null;
                using (AgentModeLog.During($"ending agent {worker.Number}'s Claude Code"))
                {
                    await link.DisposeAsync();
                }
            }
        }
    }

    private async Task WorkAsync(Worker worker, int id, WorkKind kind)
    {
        bool standIn = Kind == AgentKind.StandIn;
        AgentModeLog.Write($"agent {worker.Number} takes #{id} to {kind}");
        try
        {
            IssueBoard board = files.Board;
            string? stopped;
            if (board.IssueOf(id) is not { } issue)
            {
                stopped = $"#{id} is gone from the folder's issues";
            }
            else if (!standIn && ClaudeAgents.WhyNot() is { } noClaude)
            {
                stopped = noClaude;
            }
            else if (!standIn && !WorkspaceTrust.Trusts(files.Folder))
            {
                stopped = Refusals.Untrusted;
            }
            else if (kind is WorkKind.ReviewPlan or WorkKind.ReviewChange)
            {
                ControlLevel level = ControlLevels.Of(board, issue.Value).Level;
                if (board.PlanOf(id) is not { } reviewedPlan)
                {
                    stopped = $"#{id} has no plan to review";
                }
                else if (kind == WorkKind.ReviewPlan)
                {
                    Step(worker, $"Orchestrator reviewing #{id}'s plan");
                    IssueRun run = await StartAsync(worker, id, files.Folder, planning: true, standIn, reviews: true);
                    stopped = await run.ReviewPlanAsync(issue.Value, reviewedPlan.Value, level);
                }
                else
                {
                    Step(worker, $"Orchestrator reviewing #{id}'s change");
                    string folder = worktreeOf?.Invoke(id) ?? files.Folder;
                    IssueRun run = await StartAsync(worker, id, folder, planning: true, standIn, reviews: true);
                    stopped = await run.ReviewChangeAsync(issue.Value, reviewedPlan.Value, board.ReportOf(id) ?? "", folder, level,
                        land ?? (_ => Task.FromResult<string?>("Nothing lands changes here")));
                }
            }
            else if (kind == WorkKind.Build)
            {
                Step(worker, $"Making #{id}'s worktree");
                string? notes = board.ReportOf(id) is { } report ? Sections.Text(report, 0, IssueChanges.YourNotesOnChange) : null;
                // After the orchestrator gave up, the person's answer is what its agent builds again from.
                if (IssueFile.HistoryOf(issue.Value).LastOrDefault(l => l.Contains("You answered: ", StringComparison.Ordinal)) is { } answered
                    && issue.Value.State == IssueState.Building)
                {
                    notes = answered[(answered.IndexOf("You answered: ", StringComparison.Ordinal) + "You answered: ".Length)..];
                }
                if (board.PlanOf(id) is not { } plan)
                {
                    stopped = $"#{id} has no plan to build from: {Path.GetFileName(PlanFile.PathOf(board.Folder, id))} is not there";
                }
                else if (prepare is not null && await prepare(id) is { } unmade)
                {
                    stopped = unmade;
                }
                else
                {
                    string folder = worktreeOf?.Invoke(id) ?? files.Folder;
                    IssueRun run = await StartAsync(worker, id, folder, planning: false, standIn);
                    stopped = await run.BuildAsync(issue.Value, plan.Value, issue.Value.State is IssueState.ChangesRequested or IssueState.Building ? notes : null);
                }
            }
            else
            {
                if (issue.Value.State == IssueState.Backlog)
                {
                    await files.ChangeAsync(b => IssueChanges.Logged(b, id, Moments.Now(), $"The orchestrator handed it to Agent {worker.Number}"));
                }
                Step(worker, $"Planning #{id}");
                IssueRun run = await StartAsync(worker, id, files.Folder, planning: true, standIn);
                stopped = await run.PlanAsync(issue.Value);
            }
            if (stopped is not null)
            {
                passedOver.Add(id);
                await StoppedAsync(id, stopped);
            }
            else
            {
                worker.LeftWaiting = id;
            }
        }
        catch (AcpError) when (!workers.Contains(worker))
        {
            // Ended while the agent worked: its connection was let go under the step.
            return;
        }
        catch (AcpError failed)
        {
            if (failed.IsAuthRequired)
            {
                SignedIn = false;
                Account = null;
            }
            passedOver.Add(id);
            await StoppedAsync(id, LimitReached ? $"Claude's usage limit is reached ({failed.Message})"
                : standIn ? $"its agent stopped: {failed.Message}"
                : $"its Claude Code agent stopped: {failed.Message}. If it is not signed in, run claude in the Terminal and log in");
        }
        finally
        {
            AgentModeLog.Write($"agent {worker.Number} is done with #{id} after {Durations.Said(Stopwatch.GetElapsedTime(worker.Started))}");
            if (worker.Link is { } link)
            {
                worker.Link = null;
                using (AgentModeLog.During($"ending agent {worker.Number}'s Claude Code"))
                {
                    await link.DisposeAsync();
                }
            }
            worker.Issue = null;
            worker.Doing = "Free";
        }
        Tell();
        Pump();
    }

    /// <summary>Why an agent stopped on an issue, logged and kept on the issue as what needs the person (Retry takes it
    /// again); said in the status bar too where the issue can't keep it.</summary>
    private async Task StoppedAsync(int id, string why)
    {
        AgentModeLog.Write($"#{id} stopped: {why}");
        Log(id, "Stopped: " + why);
        if (files.Board.IssueOf(id)?.Value is { } issue && !Dispatch.Needs(issue)
            && await files.ChangeAsync(b => IssueChanges.GaveUp(b, id, why, Moments.Now(), Mover.Orchestrator)) is { } unkept)
        {
            say($"#{id}: {why} ({unkept})");
        }
    }

    /// <summary>What the adapter says of itself as a session runs: its usage and limit, the account, the models and the
    /// skills, kept for the side's card, and the agent's own model and context on its tile.</summary>
    private void Follow(Worker worker, int id, AcpSession session)
    {
        session.UsageUpdated += UiThread.Marshal<UsageUpdated>(usage =>
        {
            if (workers.Contains(worker) && worker.Issue == id)
            {
                worker.ContextUsed = usage.Used;
                worker.ContextSize = usage.Size;
            }
            if (usage.Windows.OrderByDescending(w => w.Used).FirstOrDefault() is { } window)
            {
                LimitReached = window.Used >= 1;
                UsageNow = window;
                string resets = window.Resets is { } at ? $", resets {at.ToLocalTime():HH:mm}" : "";
                Usage = LimitReached ? $"Usage limit reached{resets}" : $"{WindowName(window.Name)} {(int)(window.Used * 100)}% used{resets}";
            }
            Tell();
        });
        session.AccountChanged += UiThread.Marshal<AccountStatus>(TakeAccount);
        session.CommandsChanged += UiThread.Marshal<IReadOnlyList<AgentCommand>>(commands =>
        {
            Skills = [.. commands.Select(c => c.Name)];
            Tell();
        });
        session.ConfigChanged += UiThread.Marshal<IReadOnlyList<ConfigOption>>(options => TakeModels(worker, id, options));
    }

    /// <summary>The model option the adapter offers, kept as the models to choose from, and the agent's own model named.</summary>
    private void TakeModels(Worker worker, int id, IReadOnlyList<ConfigOption> options)
    {
        if (ModelOption(options) is { } model)
        {
            Models = model.Choices;
            DefaultModel ??= model.Current;
            if (workers.Contains(worker) && worker.Issue == id)
            {
                worker.Model = model.Choices.FirstOrDefault(c => c.Value == model.Current)?.Name ?? model.Current;
            }
            Tell();
        }
    }

    /// <summary>The adapter's option that chooses the model, by its category or its id.</summary>
    public static ConfigOption? ModelOption(IReadOnlyList<ConfigOption> options) =>
        options.FirstOrDefault(o => string.Equals(o.Category, "model", StringComparison.OrdinalIgnoreCase))
        ?? options.FirstOrDefault(o => o.Id.Contains("model", StringComparison.OrdinalIgnoreCase));

    /// <summary>A session's model set as chosen, where the adapter offers that choice.</summary>
    public static async Task ChooseModelAsync(AcpSession session, string? model)
    {
        if (model is not null && ModelOption(session.Config) is { } option && option.Current != model && option.Choices.Any(c => c.Value == model))
        {
            await session.SetConfigAsync(option.Id, model);
        }
    }

    /// <summary>An agent session for one step: a stand-in's, or Claude Code's in <paramref name="folder"/> with Passenger's
    /// rule over each tool it asks for, each file it writes kept inside that folder, and its tool calls told as steps.</summary>
    private async Task<IssueRun> StartAsync(Worker worker, int id, string folder, bool planning, bool standIn, bool reviews = false)
    {
        AgentLink link;
        if (standIn)
        {
            PretendAgent pretend = new(StandInStreams);
            link = new AgentLink(pretend.Session, () => pretend.DisposeAsync());
        }
        else
        {
            using IDisposable starting = AgentModeLog.During($"starting agent {worker.Number}'s Claude Code on #{id}");
            link = await ClaudeAgents.StartAsync(folder, UiThread.Marshal<string>(line =>
            {
                if (line.Contains(ClaudeOrchestrator.LimitReached, StringComparison.Ordinal))
                {
                    LimitReached = true;
                    Usage = "Usage limit reached: agents wait until it resets";
                    Log(id, "Claude's usage limit is reached: requests are refused until it resets");
                    Tell();
                }
            }));
            AcpSession session = link.Session;
            Follow(worker, id, session);
            session.AskPermission = (request, stop) => DecideAsync(worker, id, folder, planning, request, stop);
            session.AskQuestions = (request, stop) => QuestionsAsync(worker, id, request, stop);
            session.WriteFile = write =>
            {
                // A path outside its folder is refused by the write itself; it is named by its file alone here.
                string named = PathNames.Relative(write.Path, folder) ?? Path.GetFileName(write.Path);
                UiThread.Post(() =>
                {
                    if (workers.Contains(worker) && worker.Issue == id && !worker.Files.Contains(named))
                    {
                        worker.Files.Add(named);
                    }
                });
                return WriteAsync(write, folder, planning);
            };
            session.ToolCallChanged += UiThread.Marshal<ToolCall>(call =>
            {
                if (!workers.Contains(worker) || worker.Issue != id)
                {
                    return;
                }
                // A tool is told first as pending or under way, then again as it ends: each is a step once, filled as it goes.
                if (call.Title.Length > 0 && worker.Seen.Add(call.Id))
                {
                    Step(worker, Plainly.Step(call.Title, call.Kind));
                    worker.Calls[call.Id] = Note(id, worker, call.Kind, Plainly.Step(call.Title, call.Kind), call.Id);
                }
                if (worker.Calls.TryGetValue(call.Id, out SessionStep? step))
                {
                    int before = step.Version;
                    // A command is told first as "Terminal", its own words coming in a later update.
                    if (Plainly.Step(call.Title, call.Kind) is { Length: > 0 } named && named != step.Words)
                    {
                        step.Words = named;
                        step.Changed();
                    }
                    if (step.Failed != (call.Status == "failed"))
                    {
                        step.Failed = call.Status == "failed";
                        step.Changed();
                    }
                    foreach (FileDiff diff in call.Diffs)
                    {
                        string path = SessionStep.PathIn(diff.Path, folder);
                        string after = SessionStep.Kept(diff.NewText);
                        if (!step.Changes.Any(c => c.Path == path && c.After == after))
                        {
                            step.Changes.Add((path, diff.OldText is null ? null : SessionStep.Kept(diff.OldText), after));
                            step.Changed();
                        }
                    }
                    foreach (string text in call.Texts.Where(t => t.Length > 0))
                    {
                        step.Hear(text);
                    }
                    // The adapter tells a call again with nothing new as it streams: only what changed is drawn.
                    if (step.Version != before)
                    {
                        Tell();
                    }
                }
            });
        }
        worker.Link = link;
        await link.Session.InitializeAsync();
        await link.Session.NewSessionAsync(folder);
        if (!standIn)
        {
            TakeModels(worker, id, link.Session.Config);
            await ChooseModelAsync(link.Session, reviews ? OrchestratorModel ?? AgentModel : AgentModel);
            TakeModels(worker, id, link.Session.Config);
        }
        return new IssueRun(link.Session, files.ChangeAsync, words => Told(worker, words),
            built is null ? null : (issue, run) => built(issue, run, standIn));
    }

    /// <summary>The policy's verdict on a tool an agent asks for, the person asked where it leaves it to them; the
    /// option of the kind that verdict takes, or null (cancelled) where the agent offers none.</summary>
    private async Task<string?> DecideAsync(Worker worker, int id, string folder, bool planning, PermissionRequest request, CancellationToken stop)
    {
        bool allow = CommandPolicy.Of(request.ToolCall, folder, planning) switch
        {
            Verdict.Allow => true,
            Verdict.Refuse => false,
            _ => await AskPersonAsync(worker, id, CommandPolicy.CommandOf(request.ToolCall), [], stop) == AgentAsk.Allow,
        };
        string[] kinds = allow ? ["allow_once", "allow_always"] : ["reject_once", "reject_always"];
        return kinds.Select(kind => request.Options.FirstOrDefault(o => o.Kind == kind)?.Id).FirstOrDefault(option => option is not null);
    }

    /// <summary>The agent's own questions, each asked of the person in turn with its choices; null (skipped) where they
    /// skip one, as the agent then goes on without.</summary>
    private async Task<QuestionsAnswer?> QuestionsAsync(Worker worker, int id, QuestionsRequest request, CancellationToken stop)
    {
        Dictionary<string, IReadOnlyList<string>> picked = [];
        foreach (AgentQuestion question in request.Questions)
        {
            string[] choices = [.. question.Choices.Select(c => c.Label)];
            if (choices.Length == 0 || await AskPersonAsync(worker, id, question.Text, choices, stop) is not { } chosen)
            {
                return null;
            }
            picked[question.Id] = [chosen];
        }
        return new QuestionsAnswer(picked, new Dictionary<string, string>());
    }

    private async Task<string?> AskPersonAsync(Worker worker, int id, string words, IReadOnlyList<string> choices, CancellationToken stop)
    {
        AgentAsk ask = new(id, worker.Number, words, choices);
        UiThread.Post(() =>
        {
            asks.Add(ask);
            Tell();
        });
        await using CancellationTokenRegistration stopped = stop.Register(() => ask.Answer.TrySetResult(null));
        string? answered = await ask.Answer.Task;
        UiThread.Post(() =>
        {
            if (asks.Remove(ask))
            {
                Tell();
            }
        });
        return answered;
    }

    /// <summary>A file the agent writes: inside its worktree while it builds, written whole; refused anywhere else.</summary>
    private static Task<bool> WriteAsync(FileWriteRequest write, string folder, bool planning)
    {
        if (!CommandPolicy.MayWrite(write.Path, folder, planning))
        {
            return Task.FromResult(false);
        }
        return BackgroundWork.Run(() =>
        {
            Directory.CreateDirectory(Path.GetDirectoryName(write.Path)!);
            AtomicFile.Write(write.Path, System.Text.Encoding.UTF8.GetBytes(write.Content));
            return true;
        });
    }

    private void Log(int issue, string words)
    {
        if (!logs.TryGetValue(issue, out List<string>? lines))
        {
            logs[issue] = lines = [];
        }
        lines.Add($"{DateTimeOffset.Now:HH:mm:ss}  {words}");
        if (lines.Count > LogKept)
        {
            lines.RemoveAt(0);
        }
    }

    /// <summary>What Passenger says of a run (building, testing, a try's end), a step of the session that moves its phase.</summary>
    private void Told(Worker worker, string words)
    {
        worker.Phase = words.StartsWith("Testing", StringComparison.Ordinal) || words.StartsWith("Tests", StringComparison.Ordinal) ? "Test"
            : words.StartsWith("Building", StringComparison.Ordinal) ? "Build"
            : words.StartsWith("The orchestrator is", StringComparison.Ordinal) || words.Contains("waits for you to land", StringComparison.Ordinal) ? "Review"
            : worker.Phase;
        if (worker.Issue is int issue)
        {
            Note(issue, worker, "note", words);
        }
        Step(worker, words);
    }

    private void Step(Worker worker, string words)
    {
        if (worker.Issue is int issue)
        {
            Log(issue, words);
        }
        worker.Doing = words;
        worker.Steps.Add(words);
        if (worker.Steps.Count > StepsKept)
        {
            worker.Steps.RemoveAt(0);
        }
        Tell();
    }

    private void Tell()
    {
        AgentModeLog.Updated();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>One agent's own state: the session of the step under way, and the issue it works on.</summary>
    private sealed class Worker(int number)
    {
        public int Number { get; } = number;

        public AgentLink? Link { get; set; }

        public int? Issue { get; set; }

        public int? LeftWaiting { get; set; }

        public string Doing { get; set; } = "Free";

        public List<string> Steps { get; } = [];

        /// <summary>The files written on its issue, by their paths below its folder.</summary>
        public List<string> Files { get; } = [];

        /// <summary>The tool calls already told as steps, by id.</summary>
        public HashSet<string> Seen { get; } = new(StringComparer.Ordinal);

        /// <summary>When it took its issue (a <see cref="Stopwatch"/> timestamp).</summary>
        public long Started { get; set; }

        /// <summary>The phase of its issue it works in now: Plan, Build, Test or Review.</summary>
        public string Phase { get; set; } = "Plan";

        /// <summary>Its tool calls' steps, by call id, filled as the calls go on.</summary>
        public Dictionary<string, SessionStep> Calls { get; } = new(StringComparer.Ordinal);

        /// <summary>The model its session uses, by name; null until the adapter says.</summary>
        public string? Model { get; set; }

        /// <summary>How much of its context is used, of how much, as the adapter last said.</summary>
        public long ContextUsed { get; set; }

        public long ContextSize { get; set; }
    }
}
