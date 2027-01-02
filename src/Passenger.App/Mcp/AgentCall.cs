using System.Diagnostics;
using System.Globalization;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using Passenger.Core;

namespace Passenger.App.Mcp;

/// <summary>One agent's tool call while it is served: what it does told as MCP progress every <see cref="Every"/> when the
/// call gave a progress token, and at once when it waits on the person, so a client that gives up on a call it hears
/// nothing of (OpenCode's 60 s) waits on and one that waits for hours shows what for; with protocol traces on, its start,
/// waits and end in mcp.log with their times. Made by what serves the call (<see cref="ConnectedTool"/>, <see
/// cref="McpProxy"/>); the tools say their stage through <see cref="Say"/> and <see cref="Follow"/>.</summary>
public sealed class AgentCall : IAsyncDisposable
{
    /// <summary>The variable that gives <see cref="Every"/> in milliseconds.</summary>
    [IdentifierHome]
    public const string EveryVariable = "PASSENGER_MCP_PROGRESS_MS";

    /// <summary>The call the flow serves, so a tool's own code reaches it however deep (the dispatcher flows it too).</summary>
    private static readonly AsyncLocal<AgentCall?> Serving = new();

    private static int numbered;

    private readonly McpSession? agent;
    private readonly string where;
    private readonly string title;
    private readonly bool traced;
    private readonly int number = Interlocked.Increment(ref numbered);
    private readonly long began = Stopwatch.GetTimestamp();
    private readonly CancellationTokenSource ended = new();
    private readonly SemaphoreSlim telling = new(1, 1);
    private readonly Task beating;
    private readonly Lock passingOn = new();

    /// <summary>The last of the window's words passed on, each told after the one before it.</summary>
    private Task passed = Task.CompletedTask;
    private long lastTold;
    private long told;
    private long waitBegan;

    /// <summary>What it waits on, which comes before anything else it would say.</summary>
    private volatile string? waitingOn;

    /// <summary>What the window it was passed on to said last (<c>--mcp-attach</c>'s).</summary>
    private volatile string? heard;

    /// <summary>The stage of the window's work it follows, while that works.</summary>
    private volatile string? stage;

    /// <summary>What the tool said it does, last.</summary>
    private volatile string? said;

    private ActionWork? followed;
    private EventHandler<WorkChange>? following;

    private AgentCall(McpSession? agent, AgentConnection? connection, ProgressToken? token, string tool, string title, Words agentName, string where, bool traced)
    {
        this.agent = agent;
        Connection = connection;
        Agent = agentName;
        Token = token;
        Tool = tool;
        this.title = title;
        this.where = where;
        this.traced = traced;
        lastTold = began;
        // Not held: it changes nothing drawn, and ends with the call.
        beating = token is null ? Task.CompletedTask : BackgroundWork.Unheld(BeatAsync);
    }

    /// <summary>How often a call that takes a while tells its agent so: 10 s, or what <see cref="EveryVariable"/>
    /// gives; a value there that is no whole number of milliseconds above 0 is fatal.</summary>
    public static TimeSpan Every => EnvironmentValues.Milliseconds(EveryVariable, TimeSpan.FromSeconds(10));

    /// <summary>The call this flow serves, or null outside one.</summary>
    public static AgentCall? Current => Serving.Value;

    /// <summary>The token the agent's progress is told under, or null when it asked for none.</summary>
    public ProgressToken? Token { get; }

    /// <summary>The tool called.</summary>
    public string Tool { get; }

    /// <summary>The agent calling, as its client names itself.</summary>
    public Words Agent { get; }

    /// <summary>The connection of the agent calling, by which what the call starts is known as that agent's; null in the relay.</summary>
    public AgentConnection? Connection { get; }

    /// <summary>Whether its answer names each path in full: one sent here for another worktree than its agent's window or
    /// folder (<see cref="Elsewhere"/>), whose relative paths are not this folder's.</summary>
    public bool NamesInFull { get; set; }

    /// <summary>What its answer is not of, said after it, an error's too: the rest of a place it names, or the worktree its
    /// agent works in, where it names none; null for one that leaves out nothing.</summary>
    public string? LeftOut { get; set; }

    /// <summary>What the person was told of what it is about that its agent is to know too, said after its answer (a database
    /// connection no longer marked read-only); null for nothing.</summary>
    public string? ToldToo { get; private set; }

    /// <summary>Has the answer say this after it too (<see cref="ToldToo"/>), on a line of its own.</summary>
    public void TellToo(string said) => ToldToo = ToldToo is { } before ? $"{before}\n{said}" : said;

    /// <summary>What the call does now, as the agent is told it: what it waits on, else what the window serving it said,
    /// else the stage of the work it follows, else what the tool said, else the tool's title.</summary>
    public string Doing => waitingOn ?? heard ?? stage ?? said ?? title;

    /// <summary>A call begun, which this flow serves from here on: told to its agent over <paramref name="agent"/> when
    /// <paramref name="token"/> is given, logged as <paramref name="where"/>'s when <paramref name="traced"/>.</summary>
    public static AgentCall Begin(McpSession? agent, AgentConnection? connection, ProgressToken? token, string tool, string title, Words agentName, string where, bool traced)
    {
        AgentCall call = new(agent, connection, token, tool, title, agentName, where, traced);
        Serving.Value = call;
        call.Log($"began, from {agentName.English}{(token is null ? string.Empty : ", told progress")}");
        return call;
    }

    /// <summary>Says what the call this flow serves does now, told at its next beat; null goes back to the tool's title.</summary>
    public static void Say(string? doing)
    {
        if (Serving.Value is { } call)
        {
            call.said = doing;
            call.stage = null;
        }
    }

    /// <summary>The call this flow serves follows the window's work under <paramref name="actions"/> (Build, Run, Debug,
    /// Profile): while one works, its stage as the status bar says it is what the call does. UI thread only.</summary>
    public static void Follow(ActionWork work, params string[] actions) => Serving.Value?.Following(work, actions);

    /// <summary>The call waits on what it cannot hurry (the person's answer, a window to start): logged, and told at once.</summary>
    public void Waits(string onWhat)
    {
        Interlocked.Exchange(ref waitBegan, Stopwatch.GetTimestamp());
        waitingOn = onWhat;
        Log($"waiting: {onWhat}");
        // Not held, and never on the caller's thread (the window's): it changes nothing drawn, and the agent's pipe may be slow.
        IdeErrors.Observe(BackgroundWork.Unheld(() => TellAsync(null, ended.Token)));
    }

    /// <summary>The wait is over, with what it came to.</summary>
    public void Waited(string outcome)
    {
        if (waitingOn is { } on)
        {
            Log($"waited {Durations.Said(Stopwatch.GetElapsedTime(Interlocked.Read(ref waitBegan)))} ({on}): {outcome}");
        }
        waitingOn = null;
    }

    /// <summary>A step of the call that is no wait, logged with the time since it began.</summary>
    public void Logged(string what) => Log($"{what} at {Durations.Said(Stopwatch.GetElapsedTime(began))}");

    /// <summary>Progress the window serving this call told, told on to the agent as this call's own, under this call's
    /// rising numbers, in the order heard and before the call's answer; the beat waits <see cref="Every"/> again from
    /// here.</summary>
    public void Heard(string? message)
    {
        if (message is { Length: > 0 })
        {
            heard = message;
        }
        lock (passingOn)
        {
            Task before = passed;
            // Not held, and never on the caller's thread (the window's reader): the agent's pipe may be slow.
            passed = BackgroundWork.Unheld(async () =>
            {
                await before.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                await TellAsync(message, CancellationToken.None);
            });
            IdeErrors.Observe(passed);
        }
    }

    /// <summary>How the call ended, logged: answered, an error, given up by the agent, failed.</summary>
    public void Ended(string how) => Log($"{how} after {Durations.Said(Stopwatch.GetElapsedTime(began))}");

    public async ValueTask DisposeAsync()
    {
        await ended.CancelAsync();
        if (followed is { } work && following is { } handler)
        {
            UiThread.Post(() => work.Changed -= handler);
        }
        Task passing;
        lock (passingOn)
        {
            passing = passed;
        }
        // Beats and words passed on go before the answer: waited briefly, as an agent reading nothing never takes them.
        await Task.WhenAll(beating, passing).WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
    }

    private void Following(ActionWork work, string[] actions)
    {
        UiThread.Check();
        if (followed is { } before && following is { } was)
        {
            before.Changed -= was;
        }
        string? Now() => (work.Latest is { } latest && actions.Contains(latest.Id, StringComparer.Ordinal) ? latest.Stage
            : actions.Select(work.Of).OfType<Working>().FirstOrDefault()?.Stage)?.English;
        followed = work;
        following = (_, change) =>
        {
            if (actions.Contains(change.Work.Id, StringComparer.Ordinal))
            {
                stage = (change.Ended ? Now() : change.Work.Stage)?.English;
            }
        };
        work.Changed += following;
        stage = Now();
    }

    private async Task BeatAsync()
    {
        try
        {
            while (!ended.IsCancellationRequested)
            {
                TimeSpan due = Every - Stopwatch.GetElapsedTime(Interlocked.Read(ref lastTold));
                if (due > TimeSpan.Zero)
                {
                    await Task.Delay(due, ended.Token);
                    continue;
                }
                if (heard is not null)
                {
                    // The window serving the call tells its own progress from here, which this one passes on as it comes.
                    Interlocked.Exchange(ref lastTold, Stopwatch.GetTimestamp());
                    continue;
                }
                await TellAsync(null, ended.Token);
            }
        }
        catch (OperationCanceledException)
        {
            // The call ended.
        }
    }

    /// <summary>Tells the agent what the call does now, or <paramref name="message"/>, its progress one more than last
    /// time: one at a time, so the numbers reach it rising.</summary>
    private async Task TellAsync(string? message, CancellationToken cancel)
    {
        if (agent is null || Token is not { } token)
        {
            return;
        }
        try
        {
            await telling.WaitAsync(cancel);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        try
        {
            Interlocked.Exchange(ref lastTold, Stopwatch.GetTimestamp());
            string words = message is { Length: > 0 } ? message : $"{Doing} ({Durations.Said(Stopwatch.GetElapsedTime(began))})";
            await agent.NotifyProgressAsync(token, new ProgressNotificationValue { Progress = ++told, Message = words }, cancellationToken: cancel);
        }
        catch (Exception error) when (error is IOException or ObjectDisposedException or OperationCanceledException or InvalidOperationException or McpException)
        {
            // The agent went, or the call ended as it was told.
        }
        finally
        {
            telling.Release();
        }
    }

    private void Log(string what)
    {
        if (traced)
        {
            IdeLog.Write(IdeLog.Mcp, string.Create(CultureInfo.InvariantCulture, $"[{where} call {number} {Tool}] {what}"));
        }
    }
}
