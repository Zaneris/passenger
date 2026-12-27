using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Passenger.Core;

namespace Passenger.Workspace;

/// <summary>What a look through a whole program with the native AOT compiler came to: what it found, the calls of the person's
/// code that bring it in and what no one call does, the files of those calls with the hash of what was compiled; whether it
/// could be led back to calls at all (<paramref name="LedBack"/>) in the memory it may take, and whether even without that it
/// was cut short, so more may be there (<paramref name="Partial"/>); what it held at most and for how long; or what the
/// compiler said as it failed, its findings then none of the program's.</summary>
public sealed record AotLook(IReadOnlyList<AotFinding> Findings, IReadOnlyList<AotCall> Calls, IReadOnlyList<AotUnplaced> Unplaced, IReadOnlyDictionary<string, string> Sources, bool LedBack, bool Partial,
    TimeSpan Took, long Held, string? Problem = null);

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
    /// folder of its own; where what it finds can't be led back in the memory there is, once more without.</summary>
    /// <param name="packageOf">The id of the package a file is of, null for one of none.</param>
    /// <param name="last">The last look at the project, which says whether to try leading back at all; null for none.</param>
    /// <param name="bound">The most memory the compiler and its reader may take together (<see cref="Bound"/>).</param>
    public static async Task<AotLook> LookAsync(string compiler, IReadOnlyList<string> arguments, string folder, Func<string, string?> packageOf, string own, (bool LedBack, long Held)? last,
        long bound, CancellationToken cancel)
    {
        AotFile[] files = [.. arguments.Where(a => a.Length > 0).Select(AssemblyOf).OfType<string>().Select(a => Path.GetFullPath(a, folder)).Distinct(PathNames.Comparer).Select(f => new AotFile(f, packageOf(f)))];
        bool leadsBack = last is not { LedBack: false } unled || unled.Held * LeadingBack < bound;
        AotLook look = await OnceAsync(compiler, arguments, folder, files, own, leadsBack, bound, cancel).ConfigureAwait(false);
        return leadsBack && look.Partial ? await OnceAsync(compiler, arguments, folder, files, own, leadsBack: false, bound, cancel).ConfigureAwait(false) : look;
    }

    /// <summary>How many times the memory a look takes that leads nothing back one that does takes, the reader's with it.</summary>
    private const double LeadingBack = 1.9;

    private static async Task<AotLook> OnceAsync(string compiler, IReadOnlyList<string> arguments, string folder, IReadOnlyList<AotFile> files, string own, bool leadsBack, long bound,
        CancellationToken cancel)
    {
        long began = Stopwatch.GetTimestamp();
        string given = Path.Combine(own, "look.rsp"), made = Path.Combine(own, Object);
        Forget(made);
        using AotReading reader = await AotReading.StartAsync().ConfigureAwait(false);
        Lower(reader.Process);
        await reader.AskAsync(new AotAsk(own, files, leadsBack), cancel).ConfigureAwait(false);
        if (await reader.NextAsync(cancel).ConfigureAwait(false) is not { Pipe: { } pipe, Sources: { } sources })
        {
            return new AotLook([], [], [], new Dictionary<string, string>(), leadsBack, false, Stopwatch.GetElapsedTime(began), 0, "its reader ended before it began");
        }
        AtomicFile.Write(given, Encoding.UTF8.GetBytes(string.Join('\n', [.. arguments.Where(a => !IsOutput(a)), $"-o:{made}", "--scan", $"--scandgmllog:{pipe}", .. leadsBack ? (string[])["--scanfulllog"] : [],
            $"--parallelism:{Numbers.Said(Math.Max(1, Environment.ProcessorCount / 2))}"]) + "\n"));
        ProcessStartInfo start = ChildProcesses.Command(compiler, [$"@{given}"], folder);
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        start.UseShellExecute = false;
        start.CreateNoWindow = true;
        // The compiler ends itself at the bound, having said all it found until then; the rest is the reader's.
        start.Environment["DOTNET_GCHeapHardLimit"] = "0x" + (bound - (bound / 8)).ToString("X", CultureInfo.InvariantCulture);
        start.Environment[RuntimeVariables.GcServer] = "0";
        using Process process = ChildProcesses.Start(start);
        long held = 0;
        try
        {
            Lower(process);
            Dictionary<AotFinding, bool> found = [];
            // Its last words but for a finding or a call of its stack: why it failed, where it did.
            string last = "it ended without a word";
            Task heard = ChildProcesses.Hear(process, Take, Take);
            // All it finds is said by the time it begins to write its graph.
            bool through = false, whole = false, over = false;
            using CancellationTokenSource gone = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            Task reading = ReadAsync();
            while (!reading.IsCompleted && !over && (DotnetProcesses.Runs(process) || through))
            {
                long now = (HelperMemory.Of(process.Id) ?? 0) + (HelperMemory.Of(reader.Process.Id) ?? 0);
                held = Math.Max(held, now);
                over = now > bound;
                await Task.WhenAny(reading, Task.Delay(Looking, cancel)).ConfigureAwait(false);
                cancel.ThrowIfCancellationRequested();
            }
            End(process);
            if (!reading.IsCompleted)
            {
                await gone.CancelAsync().ConfigureAwait(false);
            }
            await reading.ConfigureAwait(false);
            await heard.WaitAsync(cancel).ConfigureAwait(false);
            over |= !whole && (through || last.Contains("memory", StringComparison.OrdinalIgnoreCase));
            AotFinding[] findings = [.. found.Keys];
            AotAnswer? answer = null;
            if (whole)
            {
                await reader.AskAsync(new AotAsk(Findings: findings), cancel).ConfigureAwait(false);
                answer = await reader.NextAsync(cancel).ConfigureAwait(false);
            }
            HashSet<string> named = new((answer?.Calls ?? []).Select(c => c.Site.File).Concat(findings.Select(f => f.File).OfType<string>()), PathNames.Comparer);
            return new AotLook(findings, answer?.Calls ?? [], answer?.Unplaced ?? [], sources.Where(s => named.Contains(s.Key)).ToDictionary(), leadsBack, over || whole && answer is null, Stopwatch.GetElapsedTime(began), held,
                whole || over ? null : last);

            async Task ReadAsync()
            {
                try
                {
                    while (await reader.NextAsync(gone.Token).ConfigureAwait(false) is { } said)
                    {
                        through |= said.Began;
                        if (said.Whole is { } all)
                        {
                            whole = all;
                            return;
                        }
                    }
                }
                catch (OperationCanceledException) when (gone.IsCancellationRequested)
                {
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

    private static string? AssemblyOf(string argument) => argument.StartsWith("-r:", StringComparison.Ordinal) ? argument[3..] : argument.StartsWith('-') ? null : argument;
}
