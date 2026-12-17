using System.Diagnostics;
using System.Globalization;
using Passenger.Core;
using Passenger.Lsp;

namespace Passenger.App.Web;

/// <summary>One language server on the web servers' runtime for the folder open (Node.js, Bun or Deno; or, <see cref="Elsewhere"/>,
/// one that runs on none: GDScript's, in Godot's editor, and F#'s, on .NET), from its start to its end: started on the runtime
/// found, a carried one once its packages are unpacked (<see cref="Unpacked"/>), unless it cannot run there (none, one too
/// old for its package or lacking what it needs, the server missing from the app's folder or not unpacked),
/// which <see cref="Unavailable"/> hears; its log heard; its end (during its start too) or hang told to <see cref="Lost"/> while it is the one kept. A UI-thread object: what the server says from its threads crosses through
/// <see cref="UiThread"/>.</summary>
internal sealed class NodeServer
{
    private readonly string folder;
    private readonly Func<Task<NodeRuntime>> node;
    private CancellationTokenSource? cancel;
    private bool ended;

    /// <summary>A server named as the status bar names it ("TypeScript", "ESLint"), on the runtime
    /// <paramref name="node"/> finds, counting its restarts in <paramref name="restarts"/>.</summary>
    public NodeServer(string name, string folder, Func<Task<NodeRuntime>> node, ServerRestarts restarts)
    {
        Name = name;
        this.folder = folder;
        this.node = node;
        Restarts = restarts;
    }

    public string Name { get; }

    /// <summary>The restarts of the servers that came before this one in its place.</summary>
    public ServerRestarts Restarts { get; }

    /// <summary>The package.json whose <c>engines.node</c> says which Node.js the server needs.</summary>
    public required string Package { get; init; }

    /// <summary>Whether its package is among those the app carries as one archive, unpacked before it starts
    /// (<see cref="WebServerPackages"/>), the status bar saying so meanwhile.</summary>
    public bool Unpacked { get; init; }

    /// <summary>Its <see cref="State"/> changed during its start other than by its end or a failure (its packages being
    /// unpacked), for the status bar.</summary>
    public Action? Changed { get; init; }

    /// <summary>The Node.js Passenger's preload for the server needs beside what its package says, as npm writes a range;
    /// null for a server run with none that needs more.</summary>
    public string? PreloadNeeds { get; init; }

    /// <summary>How it starts on the runtime found.</summary>
    public required Func<NodeRuntime, ServerStart> Command { get; init; }

    /// <summary>Why it cannot run on the runtime found (one lacking what Passenger's part of it needs), null where it can.</summary>
    public Func<NodeRuntime, Words?>? Refused { get; init; }

    /// <summary>How a server that runs on no Node.js starts, in place of <see cref="Command"/>: made on the UI thread as its
    /// start begins, then run off it to the server connected and initialized; a <see cref="ServerUnavailable"/> says why
    /// it cannot.</summary>
    public Func<Func<CancellationToken, Task<LanguageSession>>>? Elsewhere { get; init; }

    /// <summary>Why this build cannot run it (a script missing from the app's folder), null when it can.</summary>
    public Func<Words?>? Missing { get; init; }

    /// <summary>What it is told once it has started, before any file.</summary>
    public Func<LanguageServer, Task>? Configure { get; init; }

    /// <summary>The owner's own listeners, hung on before it is kept; without <see cref="HearsOwnLog"/>, its errors and
    /// warnings go to the IDE's log.</summary>
    public Action<LanguageSession>? Listen { get; init; }

    public bool HearsOwnLog { get; init; }

    /// <summary>It started and is kept: its files are connected to it.</summary>
    public Action<LanguageSession>? Started { get; init; }

    /// <summary>It cannot run: <see cref="Problem"/> says why, <see cref="State"/> in a few words.</summary>
    public Action? Unavailable { get; init; }

    /// <summary>Called where its start found nothing to start yet (<see cref="Godot.GodotScripts.Unstarted"/>), its files
    /// left to Passenger's own reading.</summary>
    public Action? Unasked { get; init; }

    /// <summary>It asked for every file's diagnostics again.</summary>
    public Action? Refresh { get; init; }

    /// <summary>It ended (as it started too) or stopped answering, as the status bar says it ("The TypeScript language
    /// server ended").</summary>
    public Action<Words>? Lost { get; init; }

    public LanguageSession? Session { get; private set; }

    public Task<LanguageSession?>? Starting { get; private set; }

    /// <summary>The runtime it runs on, once it has started.</summary>
    public NodeRuntime? Runtime { get; private set; }

    /// <summary>Why it cannot run, null while it can.</summary>
    public Words? Problem { get; private set; }

    /// <summary>Whether it cannot run for want of a runtime that runs at all, which every web server lacks alike.</summary>
    public bool WithoutRuntime { get; private set; }

    /// <summary>What the status bar says of it while it cannot answer: starting, ready, or why not in a few words.</summary>
    public Words State { get; private set; } = Words.Verbatim(string.Empty);

    /// <summary>Whether it was left stopped (<see cref="Stop"/>) rather than unable to run: a start at a person's word may
    /// run it.</summary>
    public bool LeftStopped { get; private set; }

    public void Start()
    {
        CancellationTokenSource started = new();
        cancel = started;
        State = WebWords.Starting;
        BackgroundWork.Begin();
        Task<LanguageSession?> start = StartAsync(started.Token);
        // One that could not start said so before it returned, its end already past.
        Starting = start.IsCompleted ? null : start;
    }

    /// <summary>Left stopped without a start, for the reason given.</summary>
    public void Stop(Words problem)
    {
        Problem = problem;
        State = WebWords.ServerStopped;
        LeftStopped = true;
    }

    private async Task<LanguageSession?> StartAsync(CancellationToken cancelled)
    {
        long began = Stopwatch.GetTimestamp();
        try
        {
            if (Elsewhere is { } elsewhere)
            {
                Func<CancellationToken, Task<LanguageSession>> starting = elsewhere();
                LanguageSession own;
                try
                {
                    own = await BackgroundWork.Run(() => starting(cancelled), cancelled);
                }
                catch (ServerUnavailable unavailable)
                {
                    Fail(unavailable.Why, unavailable.Label);
                    return null;
                }
                catch (Godot.GodotScripts.Unstarted)
                {
                    // Nothing to start yet: its files are Passenger's own reading's until one is asked for, which starts it then.
                    State = WebWords.OwnReading;
                    Unasked?.Invoke();
                    return null;
                }
                if (Configure is { } configureOwn)
                {
                    await configureOwn(own.Server);
                }
                if (cancelled.IsCancellationRequested || ended)
                {
                    IdeErrors.Observe(BackgroundWork.Unheld(() => own.DisposeAsync().AsTask()));
                    return null;
                }
                Hear(own);
                Session = own;
                State = WebWords.Ready(Name);
                IdeErrors.Write($"{Name} language server ({(own.Server.ProcessId == 0 ? "the person's editor" : string.Create(CultureInfo.InvariantCulture, $"process {own.Server.ProcessId}"))}) started for {folder} "
                    + $"in {Durations.Said(Stopwatch.GetElapsedTime(began))}");
                Started?.Invoke(own);
                return own;
            }
            NodeRuntime runtime = await node();
            if (cancelled.IsCancellationRequested || ended)
            {
                return null;
            }
            if (runtime.Problem is { } none)
            {
                WithoutRuntime = true;
                Fail(none, runtime.Path is null || !FileLinks.LeadsToFile(runtime.Path) ? WebWords.NoRuntime(runtime.Name) : WebWords.RuntimeCouldNotRun(runtime.Name));
                return null;
            }
            if (Unpacked && !await UnpackedAsync(cancelled))
            {
                return null;
            }
            if (runtime.TooOldFor(Package, WebWords.TheLanguageServer(Name), PreloadNeeds) is { } old)
            {
                Fail(old, WebWords.NodeTooOld);
                return null;
            }
            if (Refused?.Invoke(runtime) is { } refused)
            {
                Fail(refused, WebWords.NotOnRuntime(runtime.Name));
                return null;
            }
            if (Missing?.Invoke() is { } missing)
            {
                Fail(missing, WebWords.ServerMissing);
                return null;
            }
            ServerStart start = Command(runtime);
            LanguageSession started = await BackgroundWork.Run(() => LanguageSession.StartAsync(start, cancelled), cancelled);
            if (cancelled.IsCancellationRequested || ended)
            {
                // Not held: a start given up ends in its own time.
                IdeErrors.Observe(BackgroundWork.Unheld(() => started.DisposeAsync().AsTask()));
                return null;
            }
            if (Configure is { } configure)
            {
                try
                {
                    await configure(started.Server);
                }
                catch
                {
                    // Not held: a start that failed ends in its own time.
                    IdeErrors.Observe(BackgroundWork.Unheld(() => started.DisposeAsync().AsTask()));
                    throw;
                }
                // Its folder closed while it was configured: never installed for a folder no longer open.
                if (cancelled.IsCancellationRequested || ended)
                {
                    IdeErrors.Observe(BackgroundWork.Unheld(() => started.DisposeAsync().AsTask()));
                    return null;
                }
            }
            Hear(started);
            Session = started;
            Runtime = runtime;
            State = WebWords.Ready(Name);
            IdeErrors.Write(string.Create(CultureInfo.InvariantCulture, $"{Name} language server (process {started.Server.ProcessId}) started for {folder} on {runtime.Name} {runtime.Version} in {Durations.Said(Stopwatch.GetElapsedTime(began))}"));
            Started?.Invoke(started);
            return started;
        }
        catch (Exception error) when (error is OperationCanceledException || cancelled.IsCancellationRequested)
        {
            return null;
        }
        catch (LanguageServerFailed failed) when (failed.Ended)
        {
            IdeErrors.Write($"The {Name} language server ended as it started for {folder}: {failed}");
            Lost?.Invoke(WebWords.EndedAsItStarted(Name));
            return null;
        }
        catch (Exception error)
        {
            IdeErrors.Write($"The {Name} language server could not start for {folder}: {error}");
            Fail(WebWords.CouldNotStartBecause(RefusedException.Of(error)), WebWords.ServerCouldNotStart);
            return null;
        }
        finally
        {
            Starting = null;
            UiThread.Post(() => BackgroundWork.End());
        }
    }

    /// <summary>Its packages unpacked from the archive the app carries, the status bar saying so while they are; false where
    /// they could not be, said as why it cannot run.</summary>
    private async Task<bool> UnpackedAsync(CancellationToken cancelled)
    {
        Task unpacking = WebServerPackages.ReadyAsync(cancelled);
        if (unpacking.IsCompletedSuccessfully)
        {
            return true;
        }
        // Said only where they are not there yet: a copy another Passenger unpacked is ready in a moment.
        bool saying = !WebServerPackages.Unpacked;
        if (saying)
        {
            State = WebWords.UnpackingServers;
            Changed?.Invoke();
        }
        try
        {
            await unpacking;
        }
        catch (Updates.ReleaseAssetException refused)
        {
            IdeErrors.Write($"The {Name} language server cannot start for {folder}: {refused.Why.English}");
            Fail(refused.Why, WebWords.ServerCouldNotStart);
            return false;
        }
        if (cancelled.IsCancellationRequested || ended)
        {
            return false;
        }
        if (saying)
        {
            State = WebWords.Starting;
            Changed?.Invoke();
        }
        return true;
    }

    private void Fail(Words problem, Words label)
    {
        Problem = problem;
        State = label;
        Unavailable?.Invoke();
    }

    /// <summary>Listens to it once it has started: its log, its call to pull diagnostics again, and its end and hang,
    /// each of which ends it as the one kept.</summary>
    private void Hear(LanguageSession started)
    {
        LanguageServer server = started.Server;
        if (!HearsOwnLog)
        {
            server.Logged += (_, message) =>
            {
                if (message.Type is MessageType.Error or MessageType.Warning)
                {
                    IdeErrors.Write(string.Create(CultureInfo.InvariantCulture, $"{Name} language server (process {server.ProcessId}) {(message.Type == MessageType.Error ? "error" : "warning")}: {message.Message}"));
                }
            };
        }
        server.Shown += (_, message) => IdeErrors.Write(string.Create(CultureInfo.InvariantCulture, $"{Name} language server (process {server.ProcessId}) says: {message.Message}"));
        Listen?.Invoke(started);
        server.DiagnosticsRefreshRequested += (_, _) => UiThread.Post(() =>
        {
            if (Session == started)
            {
                Refresh?.Invoke();
            }
        });
        void Lose(string why) => UiThread.Post(() =>
        {
            if (!ended && Session == started)
            {
                IdeErrors.Write(string.Create(CultureInfo.InvariantCulture, $"The {Name} language server (process {server.ProcessId}) ended: {why}"));
                Lost?.Invoke(WebWords.ServerEnded(Name));
            }
        });
        server.Exited += (_, why) => Lose(why);
        // One that ended before it was listened to is lost as any that ends.
        if (server.Ended is { } gone)
        {
            Lose(gone);
        }
        server.NotResponding += (_, why) => UiThread.Post(() =>
        {
            if (!ended && Session == started)
            {
                IdeErrors.Write(string.Create(CultureInfo.InvariantCulture, $"The {Name} language server (process {server.ProcessId}) is not responding: {why}"));
                server.Kill();
                Lost?.Invoke(WebWords.ServerNotResponding(Name));
            }
        });
        server.HeldTooMuch += (_, held) => UiThread.Post(() =>
        {
            if (!ended && Session == started)
            {
                IdeErrors.Write(string.Create(CultureInfo.InvariantCulture,
                    $"The {Name} language server (process {server.ProcessId}) held {Sizes.Said(held)}, past the {Sizes.Said(server.MemoryBound)} a helper may hold, so it was ended"));
                server.Kill();
                Lost?.Invoke(WebWords.ServerHeldTooMuch(Name, Sizes.Words(held)));
            }
        });
        server.Busy += (_, spell) => IdeErrors.Write(spell.Over
            ? string.Create(CultureInfo.InvariantCulture, $"The {Name} language server (process {server.ProcessId}) is no longer busy: {spell.Asked}")
            : string.Create(CultureInfo.InvariantCulture, $"The {Name} language server (process {server.ProcessId}) is busy, so it is waited for: {spell.Asked}, and it {spell.Working}: {spell.Conversation}"));
    }

    /// <summary>Ends it, or its start: a server that still comes is ended rather than kept. The task is its process's end,
    /// on a worker, so the window's end can wait for it with no UI thread to come back to.</summary>
    public Task End()
    {
        ended = true;
        cancel?.Cancel();
        Starting = null;
        LanguageSession? ending = Session;
        Session = null;
        return ending is null ? Task.CompletedTask : BackgroundWork.Unheld(() => ending.DisposeAsync().AsTask());
    }
}

/// <summary>Why a server that runs on no Node.js cannot start (<see cref="NodeServer.Elsewhere"/>), as its files' banners say it,
/// with the status bar's few words: no project.godot above a GDScript, no Godot to run its editor, a folder not trusted.</summary>
public sealed class ServerUnavailable(Words problem, Words label) : Exception(problem.English), IWordedFailure
{
    public Words Why { get; } = problem;

    public Words Label { get; } = label;
}
