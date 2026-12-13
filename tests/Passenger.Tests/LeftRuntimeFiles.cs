using System.Globalization;
using System.Text.RegularExpressions;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>What the run's .NET programs leave in its temporary folder (<see cref="TestRun.Temporary"/>): each runtime makes
/// its diagnostic socket and its debugger's pipes there, named for its process and its start, and takes them away only as
/// it ends of itself, so Passenger takes away those of a program it ends (<see cref="RuntimeFiles"/>), and the run leaves
/// none. Looked at after each test (<see cref="TestsLeaveNothingBehindAttribute"/>): files whose program has gone fail the
/// test they came in, or one beside it, each removed and its program named by what the run knows of it.</summary>
public static partial class LeftRuntimeFiles
{
    /// <summary>A runtime's files, a debugger's start pipes (dbgshim's on macOS) among them, by process and start.</summary>
    [GeneratedRegex(@"^(?:dotnet-diagnostic-(?<id>\d+)-(?<started>\d+)-socket|clr-debug-pipe-(?<id>\d+)-(?<started>\d+)-(?:in|out|co|st))$")]
    private static partial Regex Named();

    /// <summary>How long removals under way may take to land: a kill's once its programs have gone, a debug session's once its
    /// program's end is heard.</summary>
    private static readonly TimeSpan Landing = TimeSpan.FromSeconds(10);

    /// <summary>The programs the run started, by id, with their command lines and when they started, the latest last.</summary>
    private static readonly List<(int Id, string Started, DateTime At)> Starts = [];

    /// <summary>How many programs' starts <see cref="Starts"/> keeps.</summary>
    private const int StartsKept = 4096;

    /// <summary>How many lines of the IDE's logs are quoted for each program that left files.</summary>
    private const int LinesQuoted = 6;

    /// <summary>Keeps the starts of the programs the run starts from now on, which a failure names them by.</summary>
    public static void Watch() => ChildProcesses.Started += (_, start) =>
    {
        lock (Starts)
        {
            string command = start.Start is { } given ? ChildProcesses.Shown(given) : start.Command;
            Starts.Add((start.ProcessId, $"started by the run{(start.Folder.Length > 0 ? $" in {start.Folder}" : string.Empty)}: {command}", DateTime.UtcNow));
            if (Starts.Count > StartsKept)
            {
                Starts.RemoveAt(0);
            }
        }
    };

    /// <summary>Why <paramref name="test"/> fails where programs that have gone left their runtime files in the run's folder
    /// (removed now); null where none did, and where the run's programs share the person's folder, which it never touches.</summary>
    public static string? LeftBy(string test)
    {
        if (OperatingSystem.IsWindows() || TestRun.Temporary == TestRun.PersonsTemporary || Gone() is [])
        {
            return null;
        }
        Waiting.Until(() => Gone() is [], Landing);
        List<string> left = Gone();
        if (left.Count == 0)
        {
            return null;
        }
        string[] programs = [.. left.Select(path => Named().Match(Path.GetFileName(path)))
            .Select(named => (Id: int.Parse(named.Groups["id"].ValueSpan, CultureInfo.InvariantCulture), Started: long.Parse(named.Groups["started"].ValueSpan, CultureInfo.InvariantCulture)))
            .Distinct().Select(program => Described(program.Id, program.Started))];
        foreach (string path in left)
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
            {
                // Gone meanwhile.
            }
        }
        return $"{test}, or a class run beside it, left programs' runtime files in the run's temporary folder after the programs had gone, removed "
            + $"now: a .NET program killed leaves its diagnostic socket and debugger pipes, which pile up in the person's folder and slow every "
            + $"diagnostics connection there, so Passenger takes them away for a program it ends (RuntimeFiles):\n{string.Join('\n', left.Select(Path.GetFileName))}"
            + $"\nTheir programs, as the run knows them:\n{string.Join('\n', programs)}";
    }

    /// <summary>A program that left its runtime files, by what the run knows of it: when it started, by the start its files
    /// are named for; its command line, as the run started it or as the watchdog followed it; and the IDE's log lines naming it.</summary>
    private static string Described(int id, long started)
    {
        DateTime? at = MomentOf(started);
        string when = at is { } moment ? $"started {moment.ToString("HH:mm:ss.ff", CultureInfo.InvariantCulture)} UTC" : $"its start {started.ToString(CultureInfo.InvariantCulture)} unread";
        string? command;
        lock (Starts)
        {
            // Its id's last start no later than its own, a start's second rounded down where the system keeps whole seconds.
            command = Starts.LastOrDefault(each => each.Id == id && (at is not { } moment || each.At <= moment.AddSeconds(2))).Started;
        }
        command ??= ChildProcesses.FollowedAs(id, started) is { } followed ? $"followed by the watchdog as {followed}" : "neither started by the run nor followed by the watchdog";
        List<string> said = [];
        Regex named = new($@"(?<!\d){id.ToString(CultureInfo.InvariantCulture)}(?!\d)", RegexOptions.CultureInvariant);
        foreach (string log in Directory.Exists(Passenger.App.IdeErrors.LogFolder) ? Directory.EnumerateFiles(Passenger.App.IdeErrors.LogFolder) : [])
        {
            said.AddRange(Ui.Shared(log).Split('\n').Where(line => named.IsMatch(line)).Select(line => $"  {Path.GetFileName(log)}: {TextCuts.To(line.TrimEnd(), 300)}"));
        }
        string lines = said.Count == 0 ? "  the IDE's logs name it nowhere" : string.Join('\n', said.TakeLast(LinesQuoted));
        return $"process {id.ToString(CultureInfo.InvariantCulture)}, {when}: {command}\n{lines}";
    }

    /// <summary>When a process started, in UTC, from the start its runtime names its files for: on macOS the second, on Linux
    /// its clock ticks since boot, a hundred a second; null where the boot's moment can't be read.</summary>
    private static DateTime? MomentOf(long started)
    {
        if (OperatingSystem.IsMacOS())
        {
            return DateTimeOffset.FromUnixTimeSeconds(started).UtcDateTime;
        }
        string? boot = File.Exists("/proc/stat") ? File.ReadLines("/proc/stat").FirstOrDefault(line => line.StartsWith("btime ", StringComparison.Ordinal)) : null;
        return boot is not null && long.TryParse(boot.AsSpan("btime ".Length), CultureInfo.InvariantCulture, out long seconds)
            ? DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime.AddSeconds(started / 100.0) : null;
    }

    /// <summary>The runtime files of a process and of all it started, read while they run, for a test's own kill of them
    /// to take once they have gone (<see cref="TakeOnceGone"/>); none on Windows.</summary>
    public static RuntimeFiles[] Of(int id) =>
        OperatingSystem.IsWindows() ? [] : [.. Processes.Descendants(id).Prepend(id).Select(each => RuntimeFiles.Of(each)).OfType<RuntimeFiles>()];

    /// <summary>Removes each of <paramref name="files"/> once its process has gone, waiting a few seconds at most: what a
    /// test kills itself leaves them, as what Passenger kills would, which the run holds against Passenger alone.</summary>
    public static void TakeOnceGone(RuntimeFiles[] files)
    {
        List<RuntimeFiles> waiting = [.. files];
        Waiting.Until(() =>
        {
            waiting.RemoveAll(each => each.Remove());
            return waiting.Count == 0;
        }, TimeSpan.FromSeconds(5), every: TimeSpan.FromMilliseconds(20));
    }

    /// <summary>The runtime files in the run's folder whose process has gone, or is another of the same id.</summary>
    private static List<string> Gone()
    {
        List<string> gone = [];
        Dictionary<int, long?> starts = [];
        foreach (string path in Directory.EnumerateFiles(TestRun.Temporary))
        {
            // A name whose numbers no process and start could have (a test's stand-in) is no runtime's.
            if (Named().Match(Path.GetFileName(path)) is not { Success: true } named
                || !int.TryParse(named.Groups["id"].ValueSpan, System.Globalization.CultureInfo.InvariantCulture, out int id)
                || !long.TryParse(named.Groups["started"].ValueSpan, System.Globalization.CultureInfo.InvariantCulture, out long started))
            {
                continue;
            }
            if (!starts.TryGetValue(id, out long? running))
            {
                running = RuntimeFiles.StartOf(id);
                starts[id] = running;
            }
            if (running != started)
            {
                gone.Add(path);
            }
        }
        return gone;
    }
}
