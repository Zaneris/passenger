using System.Diagnostics;
using System.Globalization;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Passenger.App.Workspace;
using Passenger.Core;

namespace Passenger.App.Mcp;

/// <summary>The Passengers that answer an agent's calls about other worktrees of its open folder's repository
/// (<see cref="Elsewhere"/>), one each: with no window (<c>--mcp</c>, this process's child), started when a worktree is
/// first asked about, trusting that alone; or the person's window there, joined by its socket. Each goes after
/// <see cref="WorktreeRoom.Idle"/> with no call, as its worktree goes from the disk or another repository takes its place, or
/// with this (<see cref="EndAsync()"/>): beside a person, as the agent loses the window that let it in. As many run on the
/// machine as <see cref="WorktreeRoom.Most"/> says, the one unused longest here making room. Any thread.</summary>
/// <param name="beside">Whether a person is there, whose settings say what one reaches on the network.</param>
internal sealed class WorktreePassengers(bool beside)
{
    /// <summary>How often each is looked at: whether it is used, and whether its worktree is there still.</summary>
    private static readonly TimeSpan Every = TimeSpan.FromSeconds(1);

    /// <summary>How long one's start may take, until it answers.</summary>
    private static readonly TimeSpan StartLimit = TimeSpan.FromMinutes(2);

    /// <summary>How long those ended together have to end by themselves: they keep nothing, and an update waits for them.</summary>
    private static readonly TimeSpan EndLimit = TimeSpan.FromSeconds(2);

    private readonly Lock gate = new();

    /// <summary>Those that answer or are starting, by the worktree, or by the socket of the person's window there.</summary>
    private readonly Dictionary<string, Answering> answering = new(PathNames.Comparer);

    private bool ended;

    /// <summary>Whether <see cref="LookAsync"/> runs.</summary>
    private bool looking;

    /// <summary>What a call's leave to go to a worktree stands on, counted up as the repository's trust is taken back: read
    /// before the leave is asked for, and given with the call.</summary>
    public int Stands
    {
        get
        {
            lock (gate)
            {
                return stands;
            }
        }
    }

    private int stands;

    /// <summary>A call answered by a Passenger with no window on its worktree, started now where none runs, or anew where the
    /// open folder's solution is another than it was started on; refused where the machine has room for no more and each is
    /// in use, one does not start, or what gave the call leave no longer stands (<paramref name="leave"/>, <see cref="Stands"/>).</summary>
    public async Task<CallToolResult> CallAsync(Elsewhere there, int leave, CallToolRequestParams call, McpServer agent, AgentCall telling, CancellationToken cancel)
    {
        try
        {
            Answering one = await TakeAsync(there.Worktree, there, leave, taken => StartAsync(taken, agent.ClientInfo, agent.NegotiatedProtocolVersion), telling, cancel);
            return await AnswerAsync(one, there, call, telling, cancel) ?? ConnectedTool.Refused($"The Passenger that answers about {there.Worktree} ended before it answered {call.Name}; a later call starts another.");
        }
        catch (NotAnswered why)
        {
            telling.Logged($"no Passenger on {there.Worktree}: {why.Message}");
            return ConnectedTool.Refused(why.Message);
        }
    }

    /// <summary>A call answered by the person's window on its worktree, reached at <paramref name="socket"/>, by that
    /// window's rules; null where the window has gone.</summary>
    public async Task<CallToolResult?> CallAsync(Elsewhere there, string socket, CallToolRequestParams call, McpServer agent, AgentCall telling, CancellationToken cancel)
    {
        try
        {
            Answering one = await TakeAsync(socket, there, null, taken =>
            {
                taken.Begun.SetResult();
                return JoinAsync(there, socket, agent.ClientInfo, agent.NegotiatedProtocolVersion);
            }, telling, cancel);
            return await AnswerAsync(one, there, call, telling, cancel) ?? ConnectedTool.Refused($"The connection to the Passenger window on {there.Worktree} ended before it answered {call.Name}; a later call joins one again.");
        }
        catch (NotAnswered)
        {
            return null;
        }
    }

    /// <summary>Ends each that runs or is starting, all at once and within <see cref="EndLimit"/>, its calls refused as those of
    /// a connection that ended; no other starts.</summary>
    public Task EndAsync()
    {
        lock (gate)
        {
            ended = true;
        }
        return EndRunningAsync("its agent's connection ended");
    }

    /// <summary>Ends each that runs now, as the trust of their repository was taken back: a call let go to one before, however
    /// long it waited, is refused (<see cref="Stands"/>), and a later one may start one again.</summary>
    public Task EndRunningAsync(string why)
    {
        Answering[] running;
        lock (gate)
        {
            stands++;
            running = [.. answering.Values];
        }
        return Task.WhenAll(running.Select(one => EndAsync(one, why)));
    }

    private static async Task<CallToolResult?> AnswerAsync(Answering one, Elsewhere there, CallToolRequestParams call, AgentCall telling, CancellationToken cancel)
    {
        try
        {
            telling.Logged($"forwarded to the Passenger on {there.Worktree}");
            AgentCall.Say($"Waiting for the Passenger on {there.Worktree} to answer");
            return await (await one.Peer.WaitAsync(cancel)).CallAsync(there.Sent(call), telling, cancel);
        }
        finally
        {
            one.Left();
        }
    }

    /// <summary>The one that answers under <paramref name="key"/>, started by <paramref name="start"/> where none does, and
    /// answering: taken for a call, which lets it go when answered (<see cref="Answering.Left"/>). One of its own takes a
    /// call only while its <paramref name="leave"/> stands, looked at again after every wait; null for a person's window.</summary>
    private async Task<Answering> TakeAsync(string key, Elsewhere there, int? leave, Func<Answering, Task<PassengerPeer>> start, AgentCall telling, CancellationToken cancel)
    {
        while (true)
        {
            Answering? one;
            Task? going = null;
            lock (gate)
            {
                Leave(there, leave);
                if (answering.TryGetValue(key, out one))
                {
                    if (!one.Answers)
                    {
                        going = EndAsync(one, "it ended by itself");
                    }
                    else if (leave is not null && !PathNames.Same(one.Opens!, there.Opens!))
                    {
                        going = EndAsync(one, $"{there.Opens} is asked about now, as another solution is open beside it");
                    }
                    else
                    {
                        one.Taken();
                    }
                }
                else
                {
                    one = answering[key] = new Answering(there, ownProcess: leave is not null);
                    one.Taken();
                    Answering begun = one;
                    // Not held, and no one call's: it goes on where the call that began it gives up.
                    one.Peer = BackgroundWork.Unheld(async () => begun.Connected = await start(begun));
                    UnawaitedWork.Dismiss(one.Peer);
                    if (!looking)
                    {
                        looking = true;
                        IdeErrors.Observe(BackgroundWork.Unheld(LookAsync));
                    }
                }
            }
            if (going is not null)
            {
                await going.WaitAsync(cancel);
                continue;
            }
            bool answers = false;
            try
            {
                if (!one!.Peer.IsCompleted)
                {
                    telling.Waits(leave is not null ? $"Starting a Passenger on {there.Worktree} to answer about it (at most {Durations.Said(StartLimit)})" : $"Joining the Passenger window on {there.Worktree}");
                }
                await one.Peer.WaitAsync(cancel);
                lock (gate)
                {
                    Leave(there, leave);
                }
                answers = true;
                return one;
            }
            catch (NoRoom full)
            {
                going = MadeRoom(one!, full);
            }
            catch (NotAnswered)
            {
                await EndAsync(one!, "it did not start").WaitAsync(cancel);
                throw;
            }
            finally
            {
                telling.Waited(answers ? "it answers" : "it does not answer");
                if (!answers)
                {
                    one!.Left();
                }
            }
            await going.WaitAsync(cancel);
        }
    }

    /// <summary>Refuses a call whose leave no longer stands, or that comes once all have ended. Under the gate.</summary>
    private void Leave(Elsewhere there, int? leave)
    {
        if (ended)
        {
            throw new NotAnswered($"The agent's connection to Passenger ended before {there.Worktree} was asked about; a later call joins it again.");
        }
        if (leave is { } given && given != stands)
        {
            throw new NotAnswered($"The trust of the repository {there.Worktree} is a worktree of was taken back as the call waited, so nothing answers about it.");
        }
    }

    /// <summary>The end of one that found no room, and of the one here unused longest, which makes it; where each here is in
    /// use, the call is refused, naming those that run.</summary>
    private Task MadeRoom(Answering one, NoRoom full)
    {
        lock (gate)
        {
            Answering[] running = [.. answering.Values.Where(each => each != one && each.OwnProcess && each.Ending is null)];
            int least = WorktreeRoom.MakingRoom([.. running.Select(each => (each.Calls > 0, each.Unused))]);
            Task gone = EndAsync(one, "there was no room for it");
            IdeErrors.Observe(gone);
            return least >= 0 ? Task.WhenAll(gone, EndAsync(running[least], "it made room for another"))
                : throw new NotAnswered($"Passenger answers agents about {Plural.Of(full.Running.Count, "other worktree")} at once on this machine, and each is in use: "
                    + $"{string.Join(", ", full.Running.Order(StringComparer.Ordinal))}. Try again in a few minutes, "
                    + (running.Length > 0 ? $"as one this agent asked about makes room once it has rested for {Durations.Said(WorktreeRoom.Resting)}." : "once the agents that asked about them are done."));
        }
    }

    /// <summary>A Passenger with no window started on what it opens as this process's child, which ends with its input: in no
    /// folder of the worktree's, so it holds none from being deleted, and told the worktree is all it trusts.</summary>
    private async Task<PassengerPeer> StartAsync(Answering one, Implementation? agent, string? protocol)
    {
        ProcessStartInfo start = ChildProcesses.Command(Product.Program, ["--mcp", one.Opens!], Path.GetTempPath());
        start.Environment[McpProxy.WorktreeVariable] = one.Worktree;
        if (beside)
        {
            start.Environment[McpProxy.StartedForVariable] = McpProxy.StartedForWorktree;
        }
        start.RedirectStandardInput = true;
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        // On Windows alone, where the folder can't go while a process works in it (Watch); LookAsync sees it elsewhere.
        if (OperatingSystem.IsWindows())
        {
            one.Watch = new WatchedFile(Path.Combine(one.Worktree, ".git"), "a worktree an agent asks about", _ =>
            {
                EndedAsGone(one);
                return true;
            }, asSeen: true, followsLag: false, makesFolder: false);
        }
        Process child;
        try
        {
            (one.Claim, IReadOnlyList<string> running) = WorktreeClaims.Take(one.Worktree, WorktreeRoom.Most(GC.GetGCMemoryInfo().TotalAvailableMemoryBytes));
            if (one.Claim is null)
            {
                throw new NoRoom(running);
            }
            // Looked at as it starts, whatever was found as the call was let go.
            Stays(one);
            child = ChildProcesses.Start(start);
            ChildProcesses.HoldFamily(child);
            one.Child = child;
            one.Claim.Started(child.Id);
            Stays(one);
        }
        catch (Exception error) when (ChildFailures.Of(error) || error is IOException or UnauthorizedAccessException)
        {
            throw new NotAnswered($"No Passenger started on {one.Worktree} to answer about it: {error.Message}");
        }
        finally
        {
            one.Begun.SetResult();
        }
        IdeErrors.Write(string.Create(CultureInfo.InvariantCulture, $"Agents: Passenger {child.Id} started on {one.Opens}, with no window, to answer an agent about that worktree"));
        IdeErrors.Observe(ChildProcesses.Hear(child, errors: line => IdeErrors.Write($"Agents: the Passenger on {one.Worktree} said: {line}")));
        using CancellationTokenSource limit = new(StartLimit);
        try
        {
            return await PassengerPeer.ConnectAsync(new StreamClientTransport(ChildProcesses.Input(child).BaseStream, ChildProcesses.OutputStream(child)), agent, protocol, limit.Token);
        }
        catch (Exception error) when (error is IOException or ModelContextProtocol.McpException or InvalidOperationException or OperationCanceledException)
        {
            throw new NotAnswered(DotnetProcesses.Runs(child) ? $"The Passenger started on {one.Worktree} did not answer: {error.Message}"
                : $"The Passenger started on {one.Worktree} ended with {ExitCodes.Said(child.ExitCode)} before it answered.");
        }
    }

    /// <summary>Refuses one ended before it started, whose worktree is not as it was as the call was let go, or which the
    /// person removes.</summary>
    private void Stays(Answering one)
    {
        bool going;
        lock (gate)
        {
            going = one.Ending is not null;
        }
        if (going || WorktreeClaims.IsRemoving(one.Worktree) || !Elsewhere.IsThere(one.Worktree, one.Repository) || WorktreeRouter.WhyNotOpened(one.Opens!, one.Worktree) is not null)
        {
            throw new NotAnswered($"{one.Worktree} is no longer as it was when it was asked about, so nothing answers about it; a later call looks again.");
        }
    }

    private static async Task<PassengerPeer> JoinAsync(Elsewhere there, string socket, Implementation? agent, string? protocol)
    {
        using CancellationTokenSource limit = new(StartLimit);
        try
        {
            return await McpProxy.ConnectAsync([socket], limit.Token) is ({ } stream, _)
                ? await PassengerPeer.ConnectAsync(new StreamClientTransport(stream, stream), agent, protocol, limit.Token)
                : throw new NotAnswered($"The Passenger window on {there.Worktree} has gone");
        }
        catch (Exception error) when (error is IOException or ModelContextProtocol.McpException or InvalidOperationException or OperationCanceledException)
        {
            throw new NotAnswered($"The Passenger window on {there.Worktree} did not answer: {error.Message}");
        }
    }

    /// <summary>Looks at each, <see cref="Every"/>, until none is left: one that ended by itself is let go of, and one whose
    /// worktree has gone, or that nobody called for <see cref="WorktreeRoom.Idle"/>, ends.</summary>
    private async Task LookAsync()
    {
        TimeSpan idle = WorktreeRoom.Idle;
        while (true)
        {
            await Task.Delay(Every < idle ? Every : idle);
            Answering[] running;
            lock (gate)
            {
                if (answering.Count == 0)
                {
                    looking = false;
                    return;
                }
                running = [.. answering.Values];
            }
            foreach (Answering one in running)
            {
                if (EndedAsGone(one))
                {
                    continue;
                }
                // Taken for a call and ended under one gate, so none is ended as a call takes it.
                lock (gate)
                {
                    string? why = !one.Answers ? "it ended by itself"
                        : one.Calls == 0 && one.Unused >= idle ? $"nobody asked about it for {Durations.Said(idle)}"
                        : null;
                    if (why is not null)
                    {
                        IdeErrors.Observe(EndAsync(one, why));
                    }
                }
            }
        }
    }

    /// <summary>Ends one whose worktree goes from the disk, as its <c>.git</c> is among the first of it git deletes, or whose
    /// place another repository takes: at once and with all it started, since what works in the folder keeps Windows from
    /// deleting it, and what writes there would leave a part of it behind. Whether it goes.</summary>
    private bool EndedAsGone(Answering one)
    {
        if (Elsewhere.IsThere(one.Worktree, one.Repository))
        {
            return false;
        }
        lock (gate)
        {
            if (one.Ending is null)
            {
                if (one.Child is { } child)
                {
                    ChildProcesses.Ending(child);
                    ChildProcesses.KillLeft(child.Id);
                }
                IdeErrors.Observe(EndAsync(one, "its worktree has gone"));
            }
        }
        return true;
    }

    /// <summary>One ended, once: its process through its input, then with all it started where it still runs, its connection
    /// closed, and let go of.</summary>
    private Task EndAsync(Answering one, string why)
    {
        lock (gate)
        {
            return one.Ending ??= BackgroundWork.Unheld(async () =>
            {
                Task answered = one.Peer.EndedWithin(EndLimit);
                await one.Begun.Task;
                one.Watch?.Dispose();
                if (one.Child is { } child)
                {
                    IdeErrors.Write(string.Create(CultureInfo.InvariantCulture, $"Agents: Passenger {child.Id}, which answered about the worktree {one.Worktree}, ends: {why}"));
                    await ChildProcesses.EndThroughInputAsync(child, EndLimit);
                }
                one.Claim?.Dispose();
                await answered;
                if (one.Connected is { } connected)
                {
                    await connected.DisposeAsync();
                }
                one.Child?.Dispose();
                lock (gate)
                {
                    foreach (string key in answering.Where(each => each.Value == one).Select(each => each.Key).ToArray())
                    {
                        answering.Remove(key);
                    }
                }
            });
        }
    }

    /// <summary>Why no Passenger answers about a worktree, in the agent's words.</summary>
    private sealed class NotAnswered(string message) : Exception(message);

    /// <summary>As many run on the machine as it has room for, on these worktrees.</summary>
    private sealed class NoRoom(IReadOnlyList<string> running) : Exception("No room for another Passenger that answers about a worktree")
    {
        public IReadOnlyList<string> Running { get; } = running;
    }

    /// <summary>A Passenger that answers for a worktree or is starting to, and how it is used. Its counts are read and changed
    /// from any thread.</summary>
    private sealed class Answering(Elsewhere there, bool ownProcess)
    {
        private int calls;
        private long used = Stopwatch.GetTimestamp();

        public string Worktree { get; } = there.Worktree;

        /// <summary>The folder git keeps its repository in, which its own files lead to while it is that worktree.</summary>
        public string Repository { get; } = there.Repository;

        /// <summary>What it was started on; null for a person's window.</summary>
        public string? Opens { get; } = there.Opens;

        /// <summary>Whether it is a Passenger of its own, which takes room, not a window of the person's.</summary>
        public bool OwnProcess { get; } = ownProcess;

        /// <summary>Its start, which ends once it answers.</summary>
        public Task<PassengerPeer> Peer { get; set; } = null!;

        /// <summary>The connection to it, once it answers.</summary>
        public PassengerPeer? Connected { get; set; }

        /// <summary>Ends once its process has started, or has none to start.</summary>
        public TaskCompletionSource Begun { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Its process, once started.</summary>
        public Process? Child { get; set; }

        /// <summary>Its place among those that run on the machine, let go once it has ended.</summary>
        public WorktreeClaims? Claim { get; set; }

        /// <summary>What hears its worktree go at once, on Windows. None elsewhere: macOS's file events leave threads of its
        /// lowest class, which a loaded Mac runs seconds late, and a relay becomes the updated app's only once each of its
        /// threads has run to its end, so an update would end the agent's session.</summary>
        public IDisposable? Watch { get; set; }

        /// <summary>Its end, once begun.</summary>
        public Task? Ending { get; set; }

        /// <summary>Whether a call may go to it: it is starting, or connected still, and not ending.</summary>
        public bool Answers => Ending is null && (Connected is { } connected ? !connected.Completion.IsCompleted : !Peer.IsCompleted);

        public int Calls => Volatile.Read(ref calls);

        /// <summary>How long ago the last call of it was taken or answered.</summary>
        public TimeSpan Unused => Stopwatch.GetElapsedTime(Interlocked.Read(ref used));

        public void Taken()
        {
            Interlocked.Increment(ref calls);
            Interlocked.Exchange(ref used, Stopwatch.GetTimestamp());
        }

        public void Left()
        {
            Interlocked.Exchange(ref used, Stopwatch.GetTimestamp());
            Interlocked.Decrement(ref calls);
        }
    }
}
