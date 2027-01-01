using System.Buffers.Binary;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Net.NetworkInformation;
using System.Text;

namespace Passenger.Win32;

/// <summary>Windows' performance counters as the registry gives them (HKEY_PERFORMANCE_DATA, winperf.h): those .NET's own classes can tell truthfully of this
/// machine. One that isn't among them isn't there, as on a Windows without it.</summary>
internal static class PerformanceData
{
    private sealed record Counter(string Name, uint Kind);

    /// <summary>A category, its counters, and what they count now: by the names of its instances, one without a name where it has none.</summary>
    private sealed record Category(string Name, Counter[] Counters, bool HasInstances, Func<IEnumerable<(string Name, long[] Values)>> Now, Clock Times = Clock.None);

    /// <summary>What a category's times are told in: nothing of its own, the machine's clock, or moments in units of 100 nanoseconds.</summary>
    private enum Clock
    {
        None,
        Machine,
        Moments,
    }

    private const string Total = "_Total";

    private static readonly Category[] All =
    [
        new("System", [new("System Up Time", CounterKind.Since), new("Processes", CounterKind.Number32), new("Threads", CounterKind.Number32)], false,
            () => Machine.Began() is { } began && Machine.Threads() is { } threads ? [(string.Empty, [began.ToFileTimeUtc(), Process.GetProcesses().Length, threads])] : [], Clock.Moments),
        new("Memory",
            [
                new("Available Bytes", CounterKind.Number64), new("Available KBytes", CounterKind.Number64), new("Available MBytes", CounterKind.Number64), new("Cache Bytes", CounterKind.Number64), new("Committed Bytes", CounterKind.Number64),
                new("Commit Limit", CounterKind.Number64), new("% Committed Bytes In Use", CounterKind.Fraction), new(string.Empty, CounterKind.FractionOf),
            ], false, Memory),
        new("Processor", [new("% Processor Time", CounterKind.NotIdle), new("% User Time", CounterKind.Busy), new("% Privileged Time", CounterKind.Busy), new("% Idle Time", CounterKind.Busy)], true, () => Processors(i => $"{i}")),
        new("Processor Information", [new("% Processor Time", CounterKind.NotIdle), new("% User Time", CounterKind.Busy), new("% Privileged Time", CounterKind.Busy), new("% Idle Time", CounterKind.Busy)], true, () => Processors(i => $"0,{i}", "0," + Total), Clock.Machine),
        new("Process",
            [
                new("% Processor Time", CounterKind.Busy), new("% User Time", CounterKind.Busy), new("% Privileged Time", CounterKind.Busy), new("ID Process", CounterKind.Number32), new("Working Set", CounterKind.Number64),
                new("Working Set - Private", CounterKind.Number64), new("Private Bytes", CounterKind.Number64), new("Virtual Bytes", CounterKind.Number64), new("Thread Count", CounterKind.Number32),
                new("Creating Process ID", CounterKind.Number32), new("Elapsed Time", CounterKind.Since),
            ], true, Processes, Clock.Moments),
        new("LogicalDisk", [new("% Free Space", CounterKind.Fraction), new(string.Empty, CounterKind.FractionOf), new("Free Megabytes", CounterKind.Number32)], true, Disks),
        new("Network Interface", [new("Bytes Received/sec", CounterKind.Rate64), new("Bytes Sent/sec", CounterKind.Rate64), new("Bytes Total/sec", CounterKind.Rate64), new("Current Bandwidth", CounterKind.Number64)], true, Networks),
    ];

    /// <summary>Each name's number, by which the data speak of it: an even one, as Windows' are.</summary>
    private static readonly string[] Names = [.. All.SelectMany(category => category.Counters.Select(counter => counter.Name).Prepend(category.Name)).Where(name => name.Length > 0).Distinct(StringComparer.Ordinal)];

    private static int NumberOf(string name) => (Array.IndexOf(Names, name) + 1) * 2;

    /// <summary>What a value of the key holds: the names by their numbers, or what the categories asked for count now; null for one there isn't.</summary>
    public static RegistryValue? Of(string asked)
    {
        const string NamesMark = "Counter ", HelpMark = "Explain ", Everything = "Global";
        if (asked.StartsWith(NamesMark, StringComparison.OrdinalIgnoreCase) || asked.StartsWith(HelpMark, StringComparison.OrdinalIgnoreCase))
        {
            // In English whatever the language: Windows keeps them in English beside its own.
            bool isHelp = asked.StartsWith(HelpMark, StringComparison.OrdinalIgnoreCase);
            string told = string.Concat(Names.Select(name => $"{(NumberOf(name) + (isHelp ? 1 : 0)).ToString(CultureInfo.InvariantCulture)}\0{name}\0"));
            return new RegistryValue(asked, RegistryValue.Texts, Encoding.Unicode.GetBytes(told + '\0'));
        }
        string[] numbers = asked.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        bool isAll = asked.Length == 0 || asked.Equals(Everything, StringComparison.OrdinalIgnoreCase);
        return new RegistryValue(asked, RegistryValue.Binary, Block([.. All.Where(category => isAll || numbers.Contains(NumberOf(category.Name).ToString(CultureInfo.InvariantCulture))).Select(category => ObjectOf(category, isCounted: !isAll)).OfType<byte[]>()]));
    }

    private static IEnumerable<(string, long[])> Memory()
    {
        const int Kilo = 1024;
        if (Machine.MemoryNow() is { } now)
        {
            // What programs have been given has to have its place in memory or on the disk.
            (long given, long limit) = (now.Total - now.Available + now.SwapUsed, now.Total + now.Swap);
            yield return (string.Empty, [now.Available, now.Available / Kilo, now.Available / Kilo / Kilo, now.Files, given, limit, given / Kilo / Kilo, limit / Kilo / Kilo]);
        }
    }

    private static IEnumerable<(string, long[])> Processors(Func<int, string> name, params string[] totals)
    {
        IReadOnlyList<Machine.Work> all = Machine.Processors();
        Machine.Work sum = default;
        for (int i = 0; i < all.Count; i++)
        {
            sum += all[i];
            yield return (name(i), Told(all[i], 1));
        }
        foreach (string total in all.Count == 0 ? [] : totals.Append(Total))
        {
            yield return (total, Told(sum, all.Count));
        }

        static long[] Told(Machine.Work work, int processors) => [work.Idle / processors, work.User / processors, work.Kernel / processors, work.Idle / processors];
    }

    /// <summary>Where among what is told of a program its number is, and when it began.</summary>
    private const int OfNumber = 3, Began = 10;

    /// <summary>Programs in the order Windows tells them, the one that began first before the others. Those of one name are told apart by that alone: the first has the plain name, the next
    /// are #1 and #2, so one that is started later takes nobody's name, and where one ends those after it move up. Other systems tell them in any order, a Mac the newest first.</summary>
    internal static IEnumerable<(string Name, long[] Told)> ByAge(IEnumerable<(string Name, long[] Told)> programs) => programs.OrderBy(each => each.Told[Began]).ThenBy(each => each.Told[OfNumber]);

    /// <summary>Each program the person may look at, and all together. The one of number 0 is the time no program took.</summary>
    private static IEnumerable<(string, long[])> Processes()
    {
        const int OfKernel = 2, OfParent = 9;
        long[] all = new long[Began + 1];
        List<(string Name, long[] Told)> programs = [];
        foreach (Process each in Process.GetProcesses())
        {
            using Process process = each;
            long[]? told = null;
            string name = string.Empty;
            try
            {
                name = process.ProcessName;
                told = [process.TotalProcessorTime.Ticks, process.UserProcessorTime.Ticks, process.PrivilegedProcessorTime.Ticks, process.Id, process.WorkingSet64, Machine.OwnMemoryOf(process.Id), Math.Max(process.PrivateMemorySize64, Machine.OwnMemoryOf(process.Id)), process.VirtualMemorySize64, process.Threads.Count,
                    Machine.ParentOf(process.Id), process.StartTime.ToFileTimeUtc()];
            }
            catch (Exception unseen) when (unseen is Win32Exception or InvalidOperationException or NotSupportedException)
            {
                // Another person's, or gone meanwhile.
            }
            if (told is null)
            {
                continue;
            }
            for (int i = 0; i < Began; i++)
            {
                all[i] += i is OfNumber or OfParent ? 0 : told[i];
            }
            programs.Add((name, told));
        }
        foreach ((string Name, long[] Told) program in ByAge(programs))
        {
            yield return program;
        }
        long idle = Machine.Processors().Sum(work => work.Idle);
        yield return ("Idle", [idle, 0, idle, 0, 0, 0, 0, 0, Environment.ProcessorCount, 0, 0]);
        (all[0], all[OfKernel], all[Began]) = (all[0] + idle, all[OfKernel] + idle, 0);
        yield return (Total, all);
    }

    /// <summary>The app's drive, which is where the person's files are.</summary>
    private static IEnumerable<(string, long[])> Disks()
    {
        const int Mega = 1024 * 1024;
        DriveInfo drive = Machine.DriveOf(Answers.PathAt(@"C:\"));
        long[] told = [drive.AvailableFreeSpace / Mega, drive.TotalSize / Mega, drive.AvailableFreeSpace / Mega];
        return [("C:", told), (Total, told)];
    }

    /// <summary>Each connection but the machine's to itself, by its name with the signs that mean something in a counter's path written as Windows writes them.</summary>
    private static IEnumerable<(string, long[])> Networks()
    {
        foreach (NetworkInterface each in NetworkInterface.GetAllNetworkInterfaces().Where(each => each.NetworkInterfaceType != NetworkInterfaceType.Loopback))
        {
            IPInterfaceStatistics told = each.GetIPStatistics();
            string name = each.Description.Replace('(', '[').Replace(')', ']').Replace('#', '_').Replace('/', '_').Replace('\\', '_');
            yield return (name, [told.BytesReceived, told.BytesSent, told.BytesReceived + told.BytesSent, Math.Max(0, each.Speed)]);
        }
    }

    /// <summary>PERF_DATA_BLOCK, the objects behind it.</summary>
    private static byte[] Block(byte[][] objects)
    {
        const int Header = 88, SystemTime = 36, Times = 56;
        byte[] block = new byte[Header + objects.Sum(each => each.Length)];
        DateTime now = DateTime.UtcNow;
        Encoding.Unicode.GetBytes("PERF", block);
        Put(block, 8, 1, 1, 1, block.Length, Header, objects.Length, -1);
        short[] time = [(short)now.Year, (short)now.Month, (short)now.DayOfWeek, (short)now.Day, (short)now.Hour, (short)now.Minute, (short)now.Second, (short)now.Millisecond];
        for (int i = 0; i < time.Length; i++)
        {
            BinaryPrimitives.WriteInt16LittleEndian(block.AsSpan(SystemTime + (i * sizeof(short))), time[i]);
        }
        Put(block, Times, Stopwatch.GetTimestamp(), Stopwatch.Frequency, now.ToFileTimeUtc());
        int at = Header;
        foreach (byte[] each in objects)
        {
            each.CopyTo(block, at);
            at += each.Length;
        }
        return block;
    }

    /// <summary>PERF_OBJECT_TYPE, with each counter's PERF_COUNTER_DEFINITION and then its instances, each before its PERF_COUNTER_BLOCK.</summary>
    /// <param name="isCounted">Whether what they count now is told too, and not only which there are.</param>
    /// <returns>Null where the system tells nothing of it.</returns>
    private static byte[]? ObjectOf(Category category, bool isCounted)
    {
        const int Header = 64, OfCounter = 40, OfInstance = 24, Number = sizeof(long), Times = 48, Novice = 100, Unnamed = -1;
        int counters = category.Counters.Length, blockLength = Number * (counters + 1);
        using MemoryStream made = new();
        byte[] definitions = new byte[Header + (OfCounter * counters)];
        for (int i = 0; i < counters; i++)
        {
            Counter counter = category.Counters[i];
            // What a part is of has no name of its own; it goes with the counter before it.
            int number = NumberOf(counter.Name.Length > 0 ? counter.Name : category.Counters[i - 1].Name), size = (counter.Kind & 0x300) == 0x100 ? sizeof(long) : sizeof(int);
            Put(definitions, Header + (OfCounter * i), OfCounter, number, 0, number + 1, 0, 0, Novice, (int)counter.Kind, size, Number * (i + 1));
        }
        made.Write(definitions);
        int instances = 0;
        foreach ((string name, long[] values) in isCounted ? category.Now() : [])
        {
            instances++;
            if (category.HasInstances)
            {
                int length = (name.Length + 1) * sizeof(char), whole = (OfInstance + length + Number - 1) / Number * Number;
                byte[] instance = new byte[whole];
                Put(instance, 0, whole, 0, 0, Unnamed, OfInstance, length);
                Encoding.Unicode.GetBytes(name, instance.AsSpan(OfInstance));
                made.Write(instance);
            }
            byte[] block = new byte[blockLength];
            Put(block, 0, blockLength);
            Put(block, Number, values);
            made.Write(block);
        }
        if (instances == 0 && !category.HasInstances)
        {
            if (isCounted)
            {
                return null;
            }
            made.Write(new byte[blockLength]);
        }
        byte[] told = made.ToArray();
        int numbered = NumberOf(category.Name);
        Put(told, 0, told.Length, definitions.Length, Header, numbered, 0, numbered + 1, 0, Novice, counters, 0, category.HasInstances ? instances : Unnamed, 0);
        (long now, long aSecond) = category.Times switch { Clock.Machine => (Stopwatch.GetTimestamp(), Stopwatch.Frequency), Clock.Moments => (DateTime.UtcNow.ToFileTimeUtc(), TimeSpan.TicksPerSecond), _ => (0L, 0L) };
        Put(told, Times, now, aSecond);
        return told;
    }

    private static void Put(byte[] into, int at, params ReadOnlySpan<int> numbers)
    {
        foreach (int number in numbers)
        {
            BinaryPrimitives.WriteInt32LittleEndian(into.AsSpan(at), number);
            at += sizeof(int);
        }
    }

    private static void Put(byte[] into, int at, params ReadOnlySpan<long> numbers)
    {
        foreach (long number in numbers)
        {
            BinaryPrimitives.WriteInt64LittleEndian(into.AsSpan(at), number);
            at += sizeof(long);
        }
    }
}
