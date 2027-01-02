using System.Diagnostics;
using System.Text.Json;
using Passenger.Core;

namespace Passenger.Workspace;

/// <summary>A file the native AOT compiler is given, and the package it is of, null for one of the person's own.</summary>
public sealed record AotFile(string Path, string? Package);

/// <summary>What the reader is asked: first of which files a graph is to come, and whether to lead what is found back by it, for
/// which it must hold every link; then, once it was read, of which findings.</summary>
public sealed record AotAsk(string? Folder = null, IReadOnlyList<AotFile>? Files = null, bool LeadsBack = false, IReadOnlyList<AotFinding>? Findings = null);

/// <summary>What the reader answers in turn: the pipe the compiler is to write its graph to, with the person's own source files
/// and the hash of what was compiled of each; that it began to; whether the graph came whole; and what the findings came to.</summary>
public sealed record AotAnswer(string? Pipe = null, bool Began = false, bool? Whole = null, IReadOnlyList<AotCall>? Calls = null, IReadOnlyList<AotUnplaced>? Unplaced = null,
    IReadOnlyDictionary<string, string>? Sources = null);

/// <summary>The compiler's graph read and followed in a process of its own (src/Passenger.AotReader), a line of JSON an ask and
/// an answer: the whole of a large program's takes hundreds of megabytes for some seconds, which the IDE's own process never
/// holds.</summary>
public sealed class AotReading : IDisposable
{
    private readonly Utf8Lines lines;

    private AotReading(Process process) => (Process, lines) = (process, new Utf8Lines(ChildProcesses.OutputStream(process)));

    /// <summary>The reader, carried beside Passenger.</summary>
    public static string Assembly => Path.Combine(AppContext.BaseDirectory, "aotreader", "Passenger.AotReader.dll");

    public Process Process { get; }

    public static async Task<AotReading> StartAsync()
    {
        ProcessStartInfo start = ChildProcesses.ConservingMemory(ChildProcesses.HelperCommand(Assembly, []));
        start.Environment[RuntimeVariables.GcServer] = "0";
        start.RedirectStandardInput = true;
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        Process process = await ChildProcesses.StartAsync(start).ConfigureAwait(false);
        UnawaitedWork.Observe(ChildProcesses.Hear(process, errors: static line => PassengerLog.WriteMasked(mask => $"Native AOT's reader: {mask(line)}")));
        return new AotReading(process);
    }

    public async Task AskAsync(AotAsk ask, CancellationToken cancel)
    {
        await Process.StandardInput.WriteLineAsync(JsonSerializer.Serialize(ask, PeerJson.Options).AsMemory(), cancel).ConfigureAwait(false);
        await Process.StandardInput.FlushAsync(cancel).ConfigureAwait(false);
    }

    /// <summary>The next answer; null once the reader has ended.</summary>
    public async Task<AotAnswer?> NextAsync(CancellationToken cancel) =>
        await lines.NextAsync(cancel).ConfigureAwait(false) is { } line ? JsonSerializer.Deserialize<AotAnswer>(line.Span, PeerJson.Options) : null;

    public void Dispose()
    {
        if (DotnetProcesses.Runs(Process))
        {
            ChildProcesses.Kill(Process);
        }
        Process.Dispose();
        lines.Dispose();
    }

    /// <summary>The reader's own end: one graph read, and one question of it answered; how the process ends.</summary>
    public static async Task<int> AnswerAsync(TextReader asks, TextWriter answers)
    {
        if (await AskedAsync().ConfigureAwait(false) is not { Folder: { } folder, Files: { } files } of)
        {
            return 2;
        }
        AotSites sites = AotSites.Of(files.Where(f => f.Package is null).Select(f => f.Path));
        AotAssembly[] assemblies = [.. files.Select(f => new AotAssembly(f.Path, f.Package is { } package && !IsDotnetsOwn(package) ? package : null, sites.Assemblies.Contains(f.Path)))];
        using WrittenPipe pipe = new(folder);
        await AnswerAsync(new AotAnswer(Pipe: pipe.Path, Sources: sites.Sources)).ConfigureAwait(false);
        bool began = false;
        AotGraph? graph = await AotGraph.ReadAsync(await pipe.OpenedAsync(CancellationToken.None).ConfigureAwait(false), assemblies, of.LeadsBack, async () =>
        {
            if (!began)
            {
                began = true;
                pipe.LetGo();
                await AnswerAsync(new AotAnswer(Began: true)).ConfigureAwait(false);
            }
        }).ConfigureAwait(false);
        await AnswerAsync(new AotAnswer(Whole: graph is not null)).ConfigureAwait(false);
        if (graph is null || await AskedAsync().ConfigureAwait(false) is not { Findings: { } findings })
        {
            return 0;
        }
        (IReadOnlyList<AotCall> calls, IReadOnlyList<AotUnplaced> unplaced) = AotCalls.Of(findings, graph, of.LeadsBack ? sites : null);
        await AnswerAsync(new AotAnswer(Calls: calls, Unplaced: unplaced)).ConfigureAwait(false);
        return 0;

        async Task<AotAsk?> AskedAsync() => await asks.ReadLineAsync().ConfigureAwait(false) is { } line ? JsonSerializer.Deserialize<AotAsk>(line, PeerJson.Options) : null;

        Task AnswerAsync(AotAnswer answer) => answers.WriteLineAsync(JsonSerializer.Serialize(answer, PeerJson.Options));
    }

    /// <summary>Whether a package carries .NET itself: its runtime, ASP.NET, and what native AOT has in their place.</summary>
    private static bool IsDotnetsOwn(string package) => package.StartsWith("microsoft.", StringComparison.OrdinalIgnoreCase) && package.Contains(".app.runtime.", StringComparison.OrdinalIgnoreCase)
        || package.StartsWith("runtime.", StringComparison.OrdinalIgnoreCase) && package.EndsWith(".microsoft.dotnet.ilcompiler", StringComparison.OrdinalIgnoreCase);
}
