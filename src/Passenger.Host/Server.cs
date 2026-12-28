using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using Passenger.Core;

namespace Passenger.Host;

/// <summary>The host's side of the protocol: each request run on the thread pool as it comes, so one window's evaluation
/// never waits behind another's, and every line written whole under one lock. A request that throws answers with the
/// exception's message; the host goes on.</summary>
public sealed class Server(Replies replies, HostReady ready)
{
    /// <summary>The requests that can be cancelled, while they run, by id.</summary>
    private readonly ConcurrentDictionary<int, CancellationTokenSource> cancellable = new();

    public void Run(TextReader input)
    {
        replies.Result(0, ready);
        List<Task> running = [];
        while (JsonLines.Read(input, HostJson.Request, static (_, error) => HostLog.Write($"Passenger.Host: a request that does not read: {error.Message}"))
            is { } request)
        {
            running.RemoveAll(t => t.IsCompleted);
            // Before the next line is read, or a cancel right behind its request would find nothing and leave it running.
            CancellationTokenSource cancel = new();
            cancellable[request.Id] = cancel;
            running.Add(Task.Run(() => Handle(request, cancel)));
        }
    }

    private async Task Handle(HostRequest request, CancellationTokenSource cancel)
    {
        using CancellationTokenSource owned = cancel;
        try
        {
            object result = request.Method switch
            {
                HostMethods.Evaluate => Evaluate(request.Id, Read<EvaluateParams>(request), cancel.Token),
                HostMethods.Build => await Build(request.Id, Read<BuildParams>(request), cancel.Token),
                HostMethods.Cancel => Cancel(Read<CancelParams>(request)),
                HostMethods.Inspect => Inspection.Run(Read<InspectParams>(request), cancel.Token),
                HostMethods.Hold => await Hold(request.Id, cancel.Token),
                HostMethods.Properties => Properties.Run(Read<PropertiesParams>(request)),
                HostMethods.Inputs => BuildReads.Run(Read<InputsParams>(request), cancel.Token),
                HostMethods.Program => VirtualProjects.Take(Read<ProgramParams>(request)),
                HostMethods.Makes => Makes.Run(Read<MakesParams>(request), cancel.Token),
                HostMethods.AotArguments => await AotArguments.RunAsync(Read<AotArgumentsParams>(request), cancel.Token),
                HostMethods.AotTools => await AotTools.RunAsync(Read<AotToolsParams>(request), cancel.Token),
                HostMethods.Solution => Solutions.Run(Read<SolutionParams>(request)),
                _ => throw new InvalidOperationException($"the host has no method {request.Method}"),
            };
            replies.Result(request.Id, result);
        }
        catch (OperationCanceledException)
        {
            replies.Error(request.Id, "cancelled");
        }
        catch (Exception error)
        {
            // Whole in the host's log, which Passenger logs; its message is the answer.
            HostLog.Write($"Passenger.Host: {request.Method} failed: {error}");
            replies.Error(request.Id, error.Message);
        }
        finally
        {
            cancellable.TryRemove(request.Id, out _);
        }
    }

    private bool Cancel(CancelParams asked)
    {
        if (!cancellable.TryGetValue(asked.Request, out CancellationTokenSource? running))
        {
            return false;
        }
        try
        {
            running.Cancel();
            return true;
        }
        catch (ObjectDisposedException)
        {
            // It ended between being found and being cancelled.
            return false;
        }
    }

    private static T Read<T>(HostRequest request) =>
        request.Params.Deserialize<T>(PeerJson.Options) ?? throw new InvalidOperationException($"{request.Method} was sent no parameters");

    private EvaluateDone Evaluate(int id, EvaluateParams asked, CancellationToken cancel)
    {
        long began = Stopwatch.GetTimestamp();
        int count = 0;
        Evaluation.Run(asked, evaluated =>
        {
            Interlocked.Increment(ref count);
            replies.Partial(id, evaluated);
        }, cancel);
        return new EvaluateDone(count, Stopwatch.GetElapsedTime(began).TotalSeconds);
    }

    private async Task<BuildDone> Build(int id, BuildParams asked, CancellationToken cancel)
    {
        long began = Stopwatch.GetTimestamp();
        int count = 0;
        await DesignTimeBuilds.Run(asked, built =>
        {
            Interlocked.Increment(ref count);
            replies.Partial(id, built);
        }, cancel);
        return new BuildDone(count, Stopwatch.GetElapsedTime(began).TotalSeconds, DesignTimeBuilds.Reach);
    }

    /// <summary>Held until cancelled, which answers the request as cancelled.</summary>
    private async Task<bool> Hold(int id, CancellationToken release)
    {
        await DesignTimeBuilds.HoldAsync(state => replies.Partial(id, state), release);
        return true;
    }
}
