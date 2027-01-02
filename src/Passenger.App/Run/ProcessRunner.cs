using System.Diagnostics;
using System.Globalization;
using System.Text;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.App.Run;

/// <summary>A child process whose output and errors stream into a console as they arrive, through its sink: read off the
/// UI thread, its colour codes read into its colours, standard error in the error colour. A program run (not a build)
/// reads what the person types into the console and is told it may write its colours there; a build's input is closed,
/// so a step that reads ends rather than waits. Stopping asks a program that can be asked to end first
/// (<see cref="ProgramStop"/>), else kills the whole process tree, and a runner of builds the MSBuild nodes its builds left
/// with what they run (<see cref="Stop"/>); let go of, a runner of builds asks its nodes to end
/// first (<see cref="EndNodesAsync"/>), as the watchdog does where Passenger ends unasked.
/// The console is the window's; a runner lets go of it when disposed, its folder left, and another folder's runner writes
/// there.</summary>
public sealed class ProcessRunner : IDisposable, IRunningProgram
{
    /// <summary>The line each of the program's streams has begun and not yet ended, its output's and its errors'.</summary>
    private readonly StringBuilder[] partialLines = [new(), new()];
    private readonly OutputView console;
    private readonly bool takesInput;
    private Process? process;
    private bool running;
    private Task draining = Task.CompletedTask;
    private Task reading = Task.CompletedTask;
    private Task? deferredStop;

    /// <summary>Stop of the process last started, null before one.</summary>
    private ProgramStop? stop;

    /// <summary>What a runner of builds adds to the MSBuild handshake salt of each dotnet command it starts, so that only its
    /// own later commands, which run one at a time, take up the nodes its commands leave (on macOS and Linux in their
    /// process groups), and only those are asked to end with it (<see cref="EndNodesAsync"/>); null for any other runner.</summary>
    private readonly string? ownNodes;

    /// <summary>Each command a runner of builds has started on macOS and Linux, by id, whose process group may still hold the
    /// nodes it left for the next and what they run for it: the groups Stop and the runner's end kill.</summary>
    private readonly List<int> builds = [];

    /// <summary>The dotnet a runner of builds' last command ran (whose MSBuild the nodes' handshake names), the folder it ran
    /// in and the salt it ran under: what asks its nodes to end (<see cref="EndNodesAsync"/>); null before one.</summary>
    private (string Host, string Folder, string Salt)? nodesOf;

    /// <summary>The end of what a runner of builds' commands left, once its owner let it go (<see cref="EndNodesAsync"/>).</summary>
    private Task? nodesEnded;

    /// <summary>How long the nodes are given to end as asked before what is left is killed.</summary>
    private static readonly TimeSpan NodesEndFor = TimeSpan.FromSeconds(10);

    private static int runnersOfBuilds;

    /// <summary>The pairs of lines the console passes over in what the process last started writes (<see cref="ConsolePairs"/>),
    /// or null for none.</summary>
    private ConsolePairs? pairs;

    /// <summary>What takes the output of what a person's program that ended left running out of the console
    /// (<see cref="LetGoOfLeft"/>); null where none is shown there still.</summary>
    private Func<Task>? leftOutput;

    /// <summary>The wait of a run whose process has yet to start, which Stop ends.</summary>
    private CancellationTokenSource? waiting;

    /// <summary>A start forking off the window's thread (<see cref="StartAsync(ProcessStartInfo, IReadOnlyDictionary{string, string}?, ConsolePairs?)"/>):
    /// a Stop meanwhile ends the process as it comes.</summary>
    private bool forking;
    private TaskCompletionSource<int> ended = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>A runner writing to its console; one that <paramref name="builds"/> keeps the MSBuild nodes of its dotnet
    /// commands its own (<see cref="ownNodes"/>).</summary>
    public ProcessRunner(OutputView console, bool takesInput = false, bool builds = false)
    {
        this.console = console;
        this.takesInput = takesInput;
        ownNodes = builds ? string.Create(CultureInfo.InvariantCulture, $"-builds-{Interlocked.Increment(ref runnersOfBuilds)}") : null;
        tellLine = line => Line?.Invoke(this, line);
        console.Written += OnWritten;
    }

    /// <summary>Tells <see cref="Line"/> a line: made once, as every batch of output is split by it.</summary>
    private readonly Action<string> tellLine;

    private void OnWritten(object? sender, ConsoleWritten written)
    {
        if (running && Line is not null)
        {
            foreach (ConsoleRun run in written.Runs)
            {
                Lines(written.Text.AsSpan(run.Start, run.Length), partialLines[run.Stream == ConsoleStream.Error ? 1 : 0]);
            }
        }
    }

    /// <summary>Lets go of the console, its process stopped first: nothing more it reads is taken as its lines. The nodes its
    /// builds left end, as no other command takes them up: killed here, unless their end was asked for already.</summary>
    public void Dispose()
    {
        console.Written -= OnWritten;
        IdeErrors.Observe(LetGoOfLeft());
        if (nodesEnded is null)
        {
            EndBuilds();
        }
    }

    /// <summary>Ends what the commands of a runner of builds left, as its owner lets it go: the MSBuild nodes under its salt
    /// asked to end as MSBuild's own shutdown asks (dotnet build-server shutdown --msbuild), so each takes its temporary
    /// folder with it, which a kill leaves for good; then what is left in their groups killed. Begun once, on the window's
    /// thread; one that started nothing asks nothing.</summary>
    public Task EndNodesAsync()
    {
        UiThread.Check();
        if (nodesEnded is null)
        {
            int[] left = [.. builds.Where(ChildProcesses.Leaves)];
            builds.Clear();
            ProcessStartInfo? shutdown = null;
            if (nodesOf is { } nodes && (left.Length > 0 || OperatingSystem.IsWindows()))
            {
                shutdown = NodesShutdown(nodes);
            }
            nodesOf = null;
            nodesEnded = EndingNodesAsync(shutdown, left, WatchdogKey);
        }
        return nodesEnded;
    }

    private static async Task EndingNodesAsync(ProcessStartInfo? shutdown, int[] left, string watchdogKey)
    {
        if (shutdown is not null)
        {
            try
            {
                await ChildProcesses.RunAsync(shutdown, limit: NodesEndFor);
            }
            catch (Exception unasked) when (unasked is TimeoutException || ChildFailures.Of(unasked))
            {
                // What did not end as asked is killed with the rest.
            }
        }
        foreach (int build in left)
        {
            ChildProcesses.KillLeft(build);
        }
        // Only now: a Passenger killed meanwhile has its watchdog ask them again.
        ChildProcesses.BeforeIdeEnd(watchdogKey, null);
    }

    /// <summary>MSBuild's shutdown of the nodes left under the salt of a runner of builds' last command, as its dotnet and
    /// folder take that MSBuild.</summary>
    private static ProcessStartInfo NodesShutdown((string Host, string Folder, string Salt) nodes)
    {
        ProcessStartInfo shutdown = ChildProcesses.DotnetCommand(nodes.Host, ["build-server", "shutdown", "--msbuild"], nodes.Folder);
        shutdown.Environment[MSBuildNames.NodeHandshakeSalt] = nodes.Salt;
        return shutdown;
    }

    /// <summary>The key under which a runner of builds has the watchdog ask its nodes to end (<see cref="ChildProcesses.BeforeIdeEnd"/>).</summary>
    private string WatchdogKey => $"{nameof(ProcessRunner)}{ownNodes}";

    /// <summary>Kills what is left in the groups of the commands a runner of builds started: the nodes they left for the
    /// next and whatever those run, a step of the build Stop ends among them, which the node would otherwise end by
    /// itself through a kill of the step's tree that passes over a child forked as it kills. Nothing is left for the
    /// watchdog to ask.</summary>
    private void EndBuilds()
    {
        foreach (int build in builds)
        {
            ChildProcesses.KillLeft(build);
        }
        builds.Clear();
        if (ownNodes is not null)
        {
            ChildProcesses.BeforeIdeEnd(WatchdogKey, null);
        }
    }

    /// <summary>A whole line of output, for whoever reads it (the build's error list, dotnet watch's words of a save); UI
    /// thread.</summary>
    public event EventHandler<string>? Line;

    /// <summary>The process ended, with its exit code; UI thread.</summary>
    public event EventHandler<int>? Exited;

    /// <summary>A line of the program's output or errors as it wrote it, before the console formats it, without its line
    /// end; told to those listening as it starts, on the UI thread.</summary>
    public event EventHandler<ProcessOutput>? OutputLine;

    public TextDocument Output => console.Document;

    /// <summary>What the console shows of the process now, what is on its way to it taken in first: what an agent reads of
    /// a run, rather than the window's view of it.</summary>
    public TextSnapshot Shown()
    {
        console.Flush();
        return console.Document.Snapshot;
    }

    /// <summary>What the console holds of the process now as an agent reads it, the IDE's own lines in English
    /// (<see cref="OutputView.ForAgents"/>).</summary>
    public TextSnapshot ForAgents() => console.ForAgents();

    /// <summary>From the start until <see cref="Exited"/> is raised, so nothing starts again before whoever waits hears the end.</summary>
    public bool IsRunning => running;

    /// <summary>Whether the last run ended, or is to end, because Stop was pressed.</summary>
    public bool WasStopped { get; private set; }

    public StopWay? Stopped => stop?.Way;

    /// <summary>Why the last run's process could not start once its wait was over; null for one that started.</summary>
    public Words? Unstarted { get; private set; }

    /// <summary>The process last started (dotnet run, dotnet watch, a build), for a test to see it gone.</summary>
    public int? ProcessId => process?.Id;

    /// <summary>The exit code of the process last started, once <see cref="Exited"/> has said it ended: its own end,
    /// whatever starts after it.</summary>
    public Task<int> Ended => ended.Task;

    /// <summary>Starts the .NET command line; why it could not, or null once it runs. Given a wait, it runs from now as its
    /// callers see it (<see cref="IsRunning"/>, <see cref="Stop"/>, <see cref="Ended"/>) and its process starts once the
    /// wait is over; stopped meanwhile, or unable to start then (<see cref="Unstarted"/>), it ends with exit code -1.</summary>
    public Words? StartDotnet(IReadOnlyList<string> arguments, string folder, IReadOnlyDictionary<string, string>? environment = null,
        Func<CancellationToken, Task>? after = null)
    {
        ProcessStartInfo start;
        try
        {
            start = ChildProcesses.DotnetCommand(arguments, folder);
        }
        catch (FileNotFoundException missing)
        {
            console.Say(RefusedException.Of(missing), error: true);
            return RefusedException.Of(missing);
        }
        KeepNodesEnd(start);
        return Start(start, environment, after);
    }

    /// <summary><see cref="StartDotnet"/> with no wait, its fork off the window's thread as <see cref="StartAsync(ProcessStartInfo,
    /// IReadOnlyDictionary{string, string}?, ConsolePairs?)"/>'s is, its start <paramref name="placed"/> where given (a desktop of
    /// its own), the console passing over the <paramref name="pairs"/> of lines given.</summary>
    public Task<Words?> StartDotnetAsync(IReadOnlyList<string> arguments, string folder, IReadOnlyDictionary<string, string>? environment = null,
        Func<ProcessStartInfo, ProcessStartInfo>? placed = null, ConsolePairs? pairs = null)
    {
        ProcessStartInfo start;
        try
        {
            start = ChildProcesses.DotnetCommand(arguments, folder);
            start = placed?.Invoke(start) ?? start;
            KeepNodesEnd(start);
        }
        catch (FileNotFoundException missing)
        {
            console.Say(RefusedException.Of(missing), error: true);
            return Task.FromResult<Words?>(RefusedException.Of(missing));
        }
        return StartAsync(start, environment, pairs);
    }

    /// <summary>For a runner of builds, what asks the nodes a dotnet command of its leaves to end: that command's dotnet and
    /// folder, and the salt it runs with (<see cref="Prepare"/>), told the watchdog too, which asks them where Passenger
    /// ends unasked (killed, or as the system ends it).</summary>
    private void KeepNodesEnd(ProcessStartInfo command)
    {
        if (ownNodes is not null && command.Environment.TryGetValue(MSBuildNames.NodeHandshakeSalt, out string? salt) && salt is not null)
        {
            nodesOf = (command.FileName, command.WorkingDirectory, salt + ownNodes);
            ChildProcesses.BeforeIdeEnd(WatchdogKey, NodesShutdown(nodesOf.Value));
        }
    }

    /// <summary>Starts a program; why it could not (a working folder gone, a missing program), or null once it runs.</summary>
    public Words? Start(string file, IReadOnlyList<string> arguments, string folder, IReadOnlyDictionary<string, string>? environment = null) =>
        Start(ChildProcesses.Command(file, arguments, folder), environment);

    public Words? Start(ProcessStartInfo start, IReadOnlyDictionary<string, string>? environment = null, Func<CancellationToken, Task>? after = null)
    {
        Prepare(start, environment, null);
        if (after is null)
        {
            return Launch(start, null);
        }
        running = true;
        IdeErrors.Observe(LaunchAfterAsync(start, after, ended = new(TaskCreationOptions.RunContinuationsAsynchronously)));
        return null;
    }

    /// <summary>Starts a program as <see cref="Start(string, IReadOnlyList{string}, string, IReadOnlyDictionary{string, string}?)"/>
    /// does, its fork off the window's thread, which costs a large process tens of milliseconds (#233): it runs from now as
    /// its callers see it (<see cref="IsRunning"/>, <see cref="Stop"/>, <see cref="Ended"/>), its id known once the task is
    /// done; why it could not start, or null.</summary>
    public Task<Words?> StartAsync(string file, IReadOnlyList<string> arguments, string folder, IReadOnlyDictionary<string, string>? environment = null) =>
        StartAsync(ChildProcesses.Command(file, arguments, folder), environment);

    /// <inheritdoc cref="StartAsync(string, IReadOnlyList{string}, string, IReadOnlyDictionary{string, string}?)"/>
    public async Task<Words?> StartAsync(ProcessStartInfo start, IReadOnlyDictionary<string, string>? environment = null, ConsolePairs? pairs = null)
    {
        Prepare(start, environment, pairs);
        running = true;
        TaskCompletionSource<int> ending = ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
        if ((Unstarted = await LaunchAsync(start, ending)) is { } refused)
        {
            running = false;
            ending.TrySetResult(-1);
        }
        return Unstarted;
    }

    /// <summary>A start's program made ready to run in this console: its output read, its input the console's when it takes
    /// one, the environment given put in, the pairs of lines given passed over in what it writes.</summary>
    [VerbatimWords("a call made wrongly, which only a bug reaches and a bug report reads")]
    private void Prepare(ProcessStartInfo start, IReadOnlyDictionary<string, string>? environment, ConsolePairs? passedOver)
    {
        UiThread.Check();
        ObjectDisposedException.ThrowIf(deferredStop is not null, this);
        if (IsRunning)
        {
            throw new InvalidOperationException("The process is still running.");
        }
        IdeErrors.Observe(LetGoOfLeft());
        WasStopped = false;
        Unstarted = null;
        stop = null;
        pairs = passedOver;
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        // Otherwise ChildProcesses closes it as the program starts.
        start.RedirectStandardInput = takesInput;
        ChildProcesses.WithVariables(start, environment);
        if (takesInput)
        {
            ConsoleSink.TellColours(start.Environment);
            ChildEncoding.ForTyping(start);
        }
        if (ownNodes is not null && start.Environment.TryGetValue(MSBuildNames.NodeHandshakeSalt, out string? salt) && salt is not null)
        {
            start.Environment[MSBuildNames.NodeHandshakeSalt] = salt + ownNodes;
        }
    }

    /// <summary>The process started once its wait is over, unless it was stopped meanwhile.</summary>
    private async Task LaunchAfterAsync(ProcessStartInfo start, Func<CancellationToken, Task> after, TaskCompletionSource<int> ending)
    {
        using (CancellationTokenSource stopping = waiting = new())
        {
            try
            {
                await after(stopping.Token);
            }
            catch (OperationCanceledException)
            {
                WasStopped = true;
            }
            catch (Exception error)
            {
                // What it waited for is a courtesy to others: the process starts anyway.
                IdeErrors.Report(error);
            }
            finally
            {
                waiting = null;
            }
        }
        if (WasStopped || (Unstarted = await LaunchAsync(start, ending)) is not null)
        {
            running = false;
            ending.TrySetResult(-1);
            Exited?.Invoke(this, -1);
        }
    }

    private Words? Launch(ProcessStartInfo start, TaskCompletionSource<int>? waited)
    {
        console.Append($"{ChildProcesses.Shown(start)}\n");
        Process started;
        try
        {
            started = ChildProcesses.Start(start);
        }
        catch (Exception error) when (ChildFailures.Of(error))
        {
            return Refused(start, error);
        }
        Run(started, start, waited);
        return null;
    }

    /// <summary><see cref="Launch"/> with the fork off the window's thread, held as background work, so what waits for the
    /// window to be quiet finds the program started; one stopped meanwhile is ended as it comes.</summary>
    private async Task<Words?> LaunchAsync(ProcessStartInfo start, TaskCompletionSource<int> waited)
    {
        console.Append($"{ChildProcesses.Shown(start)}\n");
        Process started;
        forking = true;
        BackgroundWork.Begin();
        try
        {
            started = await ChildProcesses.StartAsync(start);
        }
        catch (Exception error) when (ChildFailures.Of(error))
        {
            return Refused(start, error);
        }
        finally
        {
            forking = false;
            BackgroundWork.End();
        }
        Run(started, start, waited);
        if (WasStopped)
        {
            stop?.End();
        }
        return null;
    }

    /// <summary>Why a program could not start, said in the console.</summary>
    private Words Refused(ProcessStartInfo start, Exception error)
    {
        Words problem = WhyNotStarted(start, error);
        console.Say(problem, error: true);
        return problem;
    }

    /// <summary>Why a program could not start, from what its start threw: its working folder gone, or the error's words.</summary>
    public static Words WhyNotStarted(ProcessStartInfo start, Exception error)
    {
        string file = Path.GetFileName(start.FileName);
        return Directory.Exists(start.WorkingDirectory) ? LaunchWords.CouldNotStartProgram(file, RefusedException.Of(error)) : LaunchWords.ProgramFolderGone(file, start.WorkingDirectory);
    }

    /// <summary>A program started in this console from <paramref name="start"/>: its output read into it, its input the
    /// console's, its end landed.</summary>
    private void Run(Process started, ProcessStartInfo start, TaskCompletionSource<int>? waited)
    {
        process = started;
        running = true;
        if (ownNodes is not null && !OperatingSystem.IsWindows())
        {
            builds.RemoveAll(build => !ChildProcesses.Leaves(build));
            builds.Add(started.Id);
        }
        TaskCompletionSource<int> ending = waited ?? (ended = new(TaskCreationOptions.RunContinuationsAsynchronously));
        stop = new ProgramStop(() => ChildProcesses.AskToEnd(started, start), () => EndNow(started), said =>
        {
            if (ReferenceEquals(process, started))
            {
                console.Say(said);
            }
        }, ending.Task);
        ConsoleInput? input = takesInput ? ProgramInput.Of(ChildProcesses.Input(started)) : null;
        if (input is not null)
        {
            console.Input = input;
        }
        ConsoleSink sink = console.Sink;
        Landing landing = new();
        started.Exited += (_, _) => landing.Ended();
        if (!DotnetProcesses.Runs(started))
        {
            landing.Ended();
        }
        CancellationTokenSource letGo = new();
        Task outputs = reading = Task.WhenAll(Pump(ChildProcesses.Output(started), sink, ConsoleStream.Output, letGo.Token, pairs),
            Pump(ChildProcesses.Errors(started), sink, ConsoleStream.Error, letGo.Token, pairs));
        draining = LandAsync(started, outputs, letGo, input, ending, landing, ChildProcesses.IsThePersons(start));
    }

    /// <summary>What a program that ended under dotnet watch left running is the person's from now on
    /// (<see cref="ChildProcesses.Leave"/>): Stop ends dotnet watch and its builds without it.</summary>
    public void LeaveStarted()
    {
        UiThread.Check();
        if (running && process is { } watch)
        {
            IdeErrors.Observe(SayLeftAsync());

            async Task SayLeftAsync()
            {
                IReadOnlyList<LeftProgram> left = await BackgroundWork.Run(() => ChildProcesses.Leave(watch.Id, runsOn: true));
                if (left.Count > 0 && ReferenceEquals(process, watch))
                {
                    console.Say(LeftRunning(left));
                }
            }
        }
    }

    /// <summary>What a console says of the programs a person's program left running as it ended.</summary>
    public static Words LeftRunning(IReadOnlyList<LeftProgram> left) =>
        LaunchWords.LeftRunning(Plural.Listed([.. left.Select(each => WindowWords.HolderProgram(each.Name, each.Id.ToString(CultureInfo.InvariantCulture)))]));

    /// <summary>Takes what a program that ended left running out of the console, which is another's now, or no one's: what it
    /// writes from here on is read into nothing, so it never waits on a full pipe. Done once that is so.</summary>
    public Task LetGoOfLeft()
    {
        UiThread.Check();
        if (leftOutput is not { } take)
        {
            return Task.CompletedTask;
        }
        leftOutput = null;
        Task taken = take();
        // Its last lines go above the next start's, not among them.
        console.Flush();
        return taken;
    }

    /// <summary>What a program that ended left running goes on writing to the console until the next start there, or the
    /// folder's end, has <paramref name="take"/> read it into nothing.</summary>
    public void ShowsLeft(Func<Task> take)
    {
        UiThread.Check();
        leftOutput = take;
    }

    /// <summary>Ends a process and all it started, now, and what a runner of builds' commands left.</summary>
    private void EndNow(Process started)
    {
        ChildProcesses.Kill(started);
        EndBuilds();
    }

    /// <summary>Says in the console that the program ended, once it has exited and the console has what it wrote, never waiting
    /// past ChildProcesses' grace for what it left holding its output. What a person's program (<paramref name="persons"/>)
    /// left runs on, named, its output shown here until the next start; another's is ended with its group, or, out of the
    /// kill's reach, dropped. A program Stop asked to end takes all it left running with it.</summary>
    private async Task LandAsync(Process started, Task outputs, CancellationTokenSource letGo, ConsoleInput? input, TaskCompletionSource<int> ending, Landing landing,
        bool persons)
    {
        // Off the UI thread from here on, whose dispatcher may end first: a program still running holds nothing.
        await started.WaitForExitAsync().ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        // However its reads end, a failed one included, they are over.
        Task read = outputs.Ended();
        bool held = false;
        IReadOnlyList<LeftProgram> left = [];
        if (persons)
        {
            held = !await ChildProcesses.OutputEndsByItselfAsync(read).ConfigureAwait(false);
            left = WasStopped ? [] : ChildProcesses.Leave(started.Id);
            // Nothing is left to hold it: a busy machine reads the last of it still.
            held = held && (left.Count > 0 || !await ChildProcesses.OutputEndsByItselfAsync(read).ConfigureAwait(false));
        }
        else if (!await ChildProcesses.OutputEndsAsync(started, read).ConfigureAwait(false))
        {
            letGo.Cancel();
        }
        if (WasStopped)
        {
            ChildProcesses.Kill(started);
        }
        int code = started.ExitCode;
        if (!ReferenceEquals(Volatile.Read(ref process), started))
        {
            ending.TrySetResult(code);
            landing.Landed();
            return;
        }
        UiThread.Post(() =>
        {
            try
            {
                if (!ReferenceEquals(process, started))
                {
                    ending.TrySetResult(code);
                    return;
                }
                // Typing goes on to whatever has had the console since.
                if (console.Input == input)
                {
                    console.Input = null;
                }
                console.Flush();
                foreach (StringBuilder partialLine in partialLines.Where(p => p.Length > 0))
                {
                    Line?.Invoke(this, partialLine.ToString());
                    partialLine.Clear();
                }
                console.Append("\n");
                if (left.Count > 0)
                {
                    console.Say(LeftRunning(left));
                }
                console.Say(LaunchWords.ProcessFinished(ExitCodes.Words(code)));
                if (held)
                {
                    ShowsLeft(() =>
                    {
                        letGo.Cancel();
                        return DropAsync(started, read);
                    });
                }
                running = false;
                ending.TrySetResult(code);
                Exited?.Invoke(this, code);
            }
            finally
            {
                landing.Landed();
            }
        }, landing.Landed);
    }

    /// <summary>What a program that ended left running writes read into nothing, once the console's reads have ended.</summary>
    private static async Task DropAsync(Process ended, Task read)
    {
        await read.ConfigureAwait(false);
        ChildProcesses.DropOutput(ChildProcesses.Output(ended), ChildProcesses.Errors(ended));
    }

    /// <summary>A program's end until the console has all it wrote and says it ended: background work, so a screenshot or
    /// a test finds the last of its output and its exit code there. A program still running holds nothing, since it may
    /// never end; what it writes meanwhile is the sink's to hold as it crosses.</summary>
    private sealed class Landing
    {
        private readonly object gate = new();
        private IDisposable? held;
        private bool landed;

        /// <summary>The program has ended (its process's Exited, on any thread): held until <see cref="Landed"/>.</summary>
        public void Ended()
        {
            lock (gate)
            {
                if (!landed && held is null)
                {
                    held = BackgroundWork.Scope();
                }
            }
        }

        /// <summary>The console says it ended, or never will, its dispatcher gone (a test's, once over); an end heard only
        /// after this holds nothing.</summary>
        public void Landed()
        {
            lock (gate)
            {
                landed = true;
                held?.Dispose();
                held = null;
            }
        }
    }

    /// <summary>Stops the process: a program that can be asked to end is asked first, a second Stop, or its limit, ending it
    /// (<see cref="ProgramStop"/>); any other is ended now (<see cref="End"/>).</summary>
    public void Stop(Func<Words>? says = null) => Stop(stop => stop.Press(says));

    /// <summary>Ends the process and all it started now, and on macOS and Linux what it left holding its output after it
    /// ended, which the console would otherwise end only after its grace; a runner of builds also the nodes its builds left,
    /// in which this one may run its steps.</summary>
    public void End() => Stop(stop => stop.End());

    private void Stop(Action<ProgramStop> how)
    {
        UiThread.Check();
        if (!running)
        {
            return;
        }
        if (waiting is { } wait)
        {
            WasStopped = true;
            wait.Cancel();
        }
        else if (forking)
        {
            WasStopped = true;
        }
        else if (process is not null && stop is { } begun)
        {
            WasStopped = true;
            how(begun);
        }
    }

    /// <summary>Transfers this closing runner's process to background cleanup after its owner's prerequisite finishes.
    /// The runner cannot start again. Completion includes output drainage, without waiting for UI landing.</summary>
    public Task DeferStopAfter(Task prerequisite)
    {
        UiThread.Check();
        if (deferredStop is not null)
        {
            return deferredStop;
        }
        if (waiting is not null || forking)
        {
            Stop();
            return deferredStop = Task.CompletedTask;
        }
        if (!running || process is not { } owned)
        {
            return Task.CompletedTask;
        }
        WasStopped = true;
        running = false;
        process = null;
        console.Input = null;
        Task drained = draining;
        Task readers = reading;
        TaskCompletionSource<int> finished = ended;
        // Not held: the window's end waits for it with no UI thread to come back to (MainWindow.Ended).
        return deferredStop = BackgroundWork.Unheld(async () =>
        {
            try
            {
                await prerequisite.ConfigureAwait(false);
            }
            finally
            {
                ChildProcesses.Kill(owned);
                try
                {
                    await drained.ConfigureAwait(false);
                    finished.TrySetResult(owned.ExitCode);
                }
                finally
                {
                    try
                    {
                        ChildProcesses.Output(owned).Dispose();
                        ChildProcesses.Errors(owned).Dispose();
                        if (takesInput)
                        {
                            ChildProcesses.Input(owned).Dispose();
                        }
                    }
                    finally
                    {
                        owned.Dispose();
                        try
                        {
                            await readers.ConfigureAwait(false);
                        }
                        catch (Exception error) when (error is OperationCanceledException or ObjectDisposedException)
                        {
                        }
                    }
                }
            }
        });
    }

    /// <summary>Reads a stream into the sink as it comes, a read at a time, and ends the stream's state at its end; once let
    /// go of (its program ended, and what holds the stream is out of the kill's reach), what still comes is nobody's,
    /// since the console may be another program's by then. Its lines go to <see cref="OutputLine"/> where someone listens, as
    /// written, the <paramref name="passedOver"/> pairs among them.</summary>
    private Task Pump(TextReader reader, ConsoleSink sink, ConsoleStream stream, CancellationToken letGo, ConsolePairs? passedOver)
        => sink.PumpAsync(reader, stream, letGo, lines: OutputLine is null ? null : line =>
        {
            ProcessOutput output = new(line, stream == ConsoleStream.Error);
            UiThread.Post(() => OutputLine?.Invoke(this, output));
        }, pairs: passedOver);

    private void Lines(ReadOnlySpan<char> text, StringBuilder partialLine) => ConsoleLines.Split(text, partialLine, tellLine);
}

public sealed record ProcessOutput(string Text, bool IsError);
