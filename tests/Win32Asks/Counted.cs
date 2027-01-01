using System.ComponentModel;
using System.Diagnostics;

namespace Win32Asks;

/// <summary>Windows' own performance counters that apps read, by .NET's class for them: each category's counters with their kinds, which of the machine's parts are
/// its instances, and what a counter comes to at its first and its next reading. Of the machine itself nothing is told but whether a number can be one.</summary>
internal static class Counted
{
    private static readonly (string Category, string[] Counters, string? Instance)[] Asked =
    [
        ("Memory", ["Available MBytes", "Available KBytes", "Available Bytes", "Committed Bytes", "Commit Limit", "% Committed Bytes In Use", "Cache Bytes", "Pages/sec", "Page Faults/sec"], null),
        ("Processor", ["% Processor Time", "% User Time", "% Privileged Time", "% Idle Time", "Interrupts/sec"], "_Total"),
        ("Processor Information", ["% Processor Time", "% User Time", "% Privileged Time", "% Processor Utility", "Processor Frequency"], "_Total"),
        ("System", ["System Up Time", "Processes", "Threads", "Processor Queue Length", "Context Switches/sec"], null),
        ("Process", ["% Processor Time", "% User Time", "% Privileged Time", "ID Process", "Working Set", "Working Set - Private", "Private Bytes", "Virtual Bytes", "Thread Count", "Handle Count", "Elapsed Time", "Creating Process ID"], "own"),
        ("LogicalDisk", ["% Free Space", "Free Megabytes", "% Disk Time", "Disk Read Bytes/sec", "Disk Write Bytes/sec"], "C:"),
        ("PhysicalDisk", ["% Disk Time", "% Idle Time", "Disk Read Bytes/sec", "Disk Write Bytes/sec", "Avg. Disk Queue Length"], "_Total"),
        ("Network Interface", ["Bytes Received/sec", "Bytes Sent/sec", "Bytes Total/sec", Speed], "first"),
    ];

    /// <summary>A network card's speed, which some machines' cards tell and others', as a virtual one's, don't.</summary>
    private const string Speed = "Current Bandwidth";

    public static void Ask()
    {
        foreach ((string category, string[] counters, string? instance) in Asked)
        {
            Tell($"{category}: there, and of what kind", () => $"{PerformanceCounterCategory.Exists(category)} {new PerformanceCounterCategory(category).CategoryType}");
            string? of = instance switch { "first" => new PerformanceCounterCategory(category).GetInstanceNames().Order(StringComparer.Ordinal).FirstOrDefault(), _ => instance };
            foreach (string counter in counters)
            {
                Tell($"{category}: {counter}", () => of == "own" ? OfItself(() => Taken(category, counter, Own())) : Taken(category, counter, of));
            }
        }
        Tell("Processor: its instances", () => string.Join(" ", new PerformanceCounterCategory("Processor").GetInstanceNames().Order(StringComparer.Ordinal).Where(name => name is "0" or "_Total")));
        Tell("Processor Information: its instances", () => string.Join(" ", new PerformanceCounterCategory("Processor Information").GetInstanceNames().Order(StringComparer.Ordinal).Where(name => name is "0,0" or "0,_Total" or "_Total")));
        Tell("LogicalDisk: its instances", () => string.Join(" ", new PerformanceCounterCategory("LogicalDisk").GetInstanceNames().Order(StringComparer.Ordinal).Where(name => name is "C:" or "_Total")));
        Tell("Process: its instances", () => string.Join(" ", new PerformanceCounterCategory("Process").GetInstanceNames().Order(StringComparer.Ordinal).Where(name => name is "_Total" or "Idle")));
        Tell("Process: this one's number", () => Own() is not null);
        Tell("a category in other letters", () => PerformanceCounterCategory.Exists("memory"));
        Tell("a counter in other letters", () => new PerformanceCounter("memory", "available mbytes").NextValue() > 0);
        Tell("a category that isn't there", () => PerformanceCounterCategory.Exists("Win32Asks"));
        Tell("a counter of none", () => new PerformanceCounter("Win32Asks", "x").NextValue());
        Tell("a counter that isn't there", () => new PerformanceCounter("Memory", "x").NextValue());
        Tell("whether one is", () => $"{PerformanceCounterCategory.CounterExists("Available MBytes", "Memory")} {PerformanceCounterCategory.CounterExists("x", "Memory")}");
        Tell("an instance that isn't there", () => new PerformanceCounter("Processor", "% Processor Time", "x").NextValue());
        Tell("no instance where there are some", () => new PerformanceCounter("Processor", "% Processor Time").NextValue());
        Tell("an instance where there are none", () => new PerformanceCounter("Memory", "Available MBytes", "x").NextValue());
        Tell("one of Windows' written", () => new PerformanceCounter("Memory", "Available MBytes", readOnly: false).Increment());
    }

    /// <summary>What a counter comes to at its first and its next reading.</summary>
    private static string Taken(string category, string counter, string? of)
    {
        using PerformanceCounter one = of is null ? new(category, counter) : new(category, counter, of);
        float first = one.NextValue();
        Thread.Sleep(120);
        float next = one.NextValue();
        CounterSample sample = one.NextSample();
        return $"{one.CounterType} first {(counter == Speed ? "what the machine has" : first == 0 ? "nothing" : "some")} next {(next < 0 ? "less than nothing" : one.CounterType.ToString().Contains("100Ns", StringComparison.Ordinal) && next > 100 * Environment.ProcessorCount ? "too much" : "can be")} base {(sample.BaseValue == 0 ? "none" : "some")} by {(sample.CounterFrequency == sample.SystemFrequency ? "the system's clock" : sample.CounterFrequency)}, 100ns of a second {sample.TimeStamp100nSec > 0}";
    }

    /// <summary>This program's instance of Process by its number: many programs may have its name, told apart by their order, which others change as they come and go.</summary>
    private static string? Own() =>
        new PerformanceCounterCategory("Process").ReadCategory()["ID Process"]?.Values.Cast<InstanceData>().FirstOrDefault(each => each.RawValue == Environment.ProcessId)?.InstanceName;

    /// <summary>What is told of this program, asked again where its instance became another's meanwhile.</summary>
    private static string OfItself(Func<string> asks)
    {
        const int Most = 20;
        for (int i = 0; i < Most; i++)
        {
            string? before = Own();
            string told;
            try
            {
                told = asks();
            }
            catch (InvalidOperationException) when (Own() != before)
            {
                // The last of its name has another once one before it ends, and nobody has the one it had.
                continue;
            }
            if (before is not null && Own() == before)
            {
                return told;
            }
        }
        return "never the same twice";
    }

    private static void Tell(string asked, Func<object?> asks)
    {
        string told;
        try
        {
            told = $"{asks()}";
        }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or IOException or PlatformNotSupportedException)
        {
            told = $"{e.GetType().Name} {e.HResult:X}";
        }
        Program.Tell(asked, told);
    }
}
