using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Passenger.Core;

namespace Passenger.Workspace;

/// <summary>What a look through a whole program with the native AOT compiler came to: what it found, the calls of the person's
/// code that bring it in and what no one call does, the files of those calls with the hash of what was compiled, whether it was cut short by the memory it may take, so more may be there
/// and no call is told, what it held at most and for how long; or what the compiler said as it failed, its findings then none
/// of the program's.</summary>
public sealed record AotLook(IReadOnlyList<AotFinding> Findings, IReadOnlyList<AotCall> Calls, IReadOnlyList<AotUnplaced> Unplaced, IReadOnlyDictionary<string, string> Sources, bool Partial, TimeSpan Took, long Held, string? Problem = null);

/// <summary>The native AOT compiler run for its analysis alone: it is given what a publish gives it but the detail of each
/// package's findings and its graph of what asks for what, read from a pipe, ended as soon as that is whole, before it
/// writes any code, and nothing it writes is kept. It runs below everything else on the machine, in as much memory as a quarter of it.</summary>
public static class AotCompiler
{
    private const string Object = "program.o";

    private static readonly TimeSpan Looking = TimeSpan.FromMilliseconds(100);

    /// <summary>The most memory a run may take: a quarter of the machine's, at least 2 GB, never past a helper's bound.</summary>
    public static long Bound => Math.Min(HelperMemory.Bound, Math.Max(2L << 30, GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 4));

    /// <summary>What the arguments a project's build has the compiler given come to: the same where neither they nor any
    /// assembly they name changed. A package's file never does, so its place says enough.</summary>
    public static string Hash(IReadOnlyList<string> arguments, string folder, IReadOnlyList<string> packageFolders, string written)
    {
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (string argument in arguments.Where(a => !IsOutput(a)))
        {
            hash.AppendData(Encoding.UTF8.GetBytes(argument.Replace(written, string.Empty, StringComparison.Ordinal) + "\n"));
            if (AssemblyOf(argument) is { } assembly && Path.GetFullPath(assembly, folder) is var path && !packageFolders.Any(f => PathNames.IsUnder(path, f)) && File.Exists(path))
            {
                using FileStream file = File.OpenRead(path);
                hash.AppendData(SHA256.HashData(file));
            }
        }
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    /// <summary>Goes through a program with the compiler, in the project's folder as its arguments' paths are, writing to a
    /// folder of its own.</summary>
    /// <param name="packageOf">The id of the package a file is of, null for one of none.</param>
    public static async Task<AotLook> LookAsync(string compiler, IReadOnlyList<string> arguments, string folder, Func<string, string?> packageOf, string own, CancellationToken cancel)
    {
        long began = Stopwatch.GetTimestamp();
        string given = Path.Combine(own, "look.rsp"), made = Path.Combine(own, Object);
        Forget(made);
        string[] assembled = [.. arguments.Where(a => a.Length > 0).Select(AssemblyOf).OfType<string>().Select(a => Path.GetFullPath(a, folder)).Distinct(PathNames.Comparer)];
        AotSites sites = AotSites.Of(assembled.Where(f => packageOf(f) is null));
        AotAssembly[] assemblies = [.. assembled.Select(f => new AotAssembly(f, packageOf(f) is { } package && !IsDotnetsOwn(package) ? package : null, sites.Assemblies.Contains(f)))];
        using WrittenPipe pipe = new(own);
        AtomicFile.Write(given, Encoding.UTF8.GetBytes(string.Join('\n', [.. arguments.Where(a => !IsOutput(a)), $"-o:{made}", "--scan", $"--scandgmllog:{pipe.Path}", "--scanfulllog",
            $"--parallelism:{Numbers.Said(Math.Max(1, Environment.ProcessorCount / 2))}"]) + "\n"));
        ProcessStartInfo start = ChildProcesses.Command(compiler, [$"@{given}"], folder);
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        start.UseShellExecute = false;
        start.CreateNoWindow = true;
        // The compiler ends itself at the bound, having said all it found until then.
        start.Environment["DOTNET_GCHeapHardLimit"] = "0x" + Bound.ToString("X", CultureInfo.InvariantCulture);
        start.Environment[RuntimeVariables.GcServer] = "0";
        using Process process = ChildProcesses.Start(start);
        // All it finds is said by the time it begins to write its graph.
        bool over = false, through = false;
        long held = 0;
        try
        {
            Lower(process);
            using IDisposable watched = HelperMemory.Watch(process, () => Bound, _ => over = End(process));
            Dictionary<AotFinding, bool> found = [];
            // Its last words but for a finding or a call of its stack: why it failed, where it did.
            string last = "it ended without a word";
            Task heard = ChildProcesses.Hear(process, Take, Take);
            using CancellationTokenSource gone = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            Task<AotGraph?> reading = ReadAsync(gone.Token);
            while (DotnetProcesses.Runs(process) && !reading.IsCompleted)
            {
                held = Math.Max(held, HelperMemory.Of(process.Id) ?? 0);
                await Task.WhenAny(reading, Task.Delay(Looking, cancel)).ConfigureAwait(false);
                cancel.ThrowIfCancellationRequested();
            }
            pipe.LetGo();
            End(process);
            if (!reading.IsCompleted && !through)
            {
                // It ended with its end of the pipe never opened.
                await gone.CancelAsync().ConfigureAwait(false);
            }
            AotGraph? graph = await reading.ConfigureAwait(false);
            TimeSpan took = Stopwatch.GetElapsedTime(began);
            await heard.WaitAsync(cancel).ConfigureAwait(false);
            over |= graph is null && last.Contains("memory", StringComparison.OrdinalIgnoreCase);
            AotFinding[] findings = [.. found.Keys];
            HashSet<string> files = new(PathNames.Comparer);
            (IReadOnlyList<AotCall> calls, IReadOnlyList<AotUnplaced> unplaced) = graph is null ? ([], []) : AotCalls.Of(findings, graph, sites, cancel);
            files.UnionWith(calls.Select(c => c.Site.File).Concat(findings.Select(f => f.File).OfType<string>()));
            return new AotLook(findings, calls, unplaced, sites.Sources.Where(s => files.Contains(s.Key)).ToDictionary(), over, took, held, through || over ? null : last);

            async Task<AotGraph?> ReadAsync(CancellationToken cancel)
            {
                try
                {
                    return await AotGraph.ReadAsync(await pipe.OpenedAsync(cancel).ConfigureAwait(false), assemblies, () =>
                    {
                        through = true;
                        pipe.LetGo();
                    }, cancel).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancel.IsCancellationRequested)
                {
                    return null;
                }
            }

            void Take(string line)
            {
                lock (found)
                {
                    if (AotFindings.Read(line) is { } finding)
                    {
                        found[finding] = true;
                    }
                    else if (line.Length > 0 && !line.StartsWith("   at ", StringComparison.Ordinal))
                    {
                        last = line;
                    }
                }
            }
        }
        finally
        {
            End(process);
            Forget(made);
        }
    }

    /// <summary>A run ended is over before its files can be taken away.</summary>
    private static bool End(Process process)
    {
        if (DotnetProcesses.Runs(process))
        {
            ChildProcesses.Kill(process);
        }
        return true;
    }

    /// <summary>Lowers a run below everything else; one gone already, or a system that refuses, leaves it as it is.</summary>
    private static void Lower(Process process)
    {
        try
        {
            process.PriorityClass = ProcessPriorityClass.Idle;
        }
        catch (Exception refused) when (refused is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
        {
            PassengerLog.Write($"The AOT compiler's priority was left as it is: {refused.Message}");
        }
    }

    private static void Forget(params string[] files)
    {
        foreach (string file in files)
        {
            try
            {
                File.Delete(file);
            }
            catch (Exception held) when (held is IOException or UnauthorizedAccessException)
            {
                // Written over by the next run.
            }
        }
    }

    /// <summary>What names a file the compiler writes, or has it say one line a package in place of what it found there.</summary>
    private static bool IsOutput(string argument) => argument.Length == 0
        || ((string[])["-o:", "--exportsfile", "--singlewarn", "--nosinglewarnassembly", "--map", "--mstat", "--dgmllog", "--metadatalog", "--sourcelink", "-g"]).Any(o => argument.StartsWith(o, StringComparison.Ordinal));

    /// <summary>Whether a package carries .NET itself: its runtime, ASP.NET, and what native AOT has in their place.</summary>
    private static bool IsDotnetsOwn(string package) => package.StartsWith("microsoft.", StringComparison.OrdinalIgnoreCase) && package.Contains(".app.runtime.", StringComparison.OrdinalIgnoreCase)
        || package.StartsWith("runtime.", StringComparison.OrdinalIgnoreCase) && package.EndsWith(".microsoft.dotnet.ilcompiler", StringComparison.OrdinalIgnoreCase);

    private static string? AssemblyOf(string argument) => argument.StartsWith("-r:", StringComparison.Ordinal) ? argument[3..] : argument.StartsWith('-') ? null : argument;
}
