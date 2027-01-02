namespace Passenger.Win32;

/// <summary>pdh: what two readings of a performance counter come to, by the kinds .NET's class for them asks of (winperf.h's PERF_ types, as Microsoft documents each one's formula).</summary>
[Answers(Failed = NoData)]
internal static unsafe class PdhCalls
{
    private const int NoData = unchecked((int)0x800007D5), NegativeTime = unchecked((int)0x800007D6), Negative = unchecked((int)0x800007D8), WrongKind = unchecked((int)0xC0000BBB);

    /// <summary>PDH_RAW_COUNTER: a counter's number, and what it is measured by.</summary>
    internal struct Reading
    {
        public uint Status;
        public uint WhenLow;
        public uint WhenHigh;
        public long First;
        public long Second;
        public uint Count;
    }

    internal struct Formatted
    {
        public uint Status;
        public double Number;
    }

    public static int PdhFormatFromRawValue(uint kind, uint format, long* aSecond, Reading* now, Reading* before, Formatted* into)
    {
        (double done, double by) = (now->First - before->First, now->Second - before->Second);
        (double number, bool isTimed) = kind switch
        {
            CounterKind.Number32 or CounterKind.Number64 => (now->First, false),
            CounterKind.Fraction => (now->Second == 0 ? 0 : 100.0 * now->First / now->Second, false),
            CounterKind.Rate32 or CounterKind.Rate64 => (done * *aSecond / by, true),
            CounterKind.Busy or CounterKind.PreciselyBusy => (100 * done / by, true),
            CounterKind.NotIdle => (100 * (1 - (done / by)), true),
            CounterKind.Average or CounterKind.Queue => (done / by, true),
            _ => (double.NaN, false),
        };
        if (isTimed && (by <= 0 || done < 0))
        {
            return by <= 0 ? NegativeTime : Negative;
        }
        if (double.IsNaN(number))
        {
            return WrongKind;
        }
        *into = new Formatted { Number = Math.Max(0, number) };
        return 0;
    }
}

/// <summary>Kinds of performance counters (PERF_), by winperf.h's numbers.</summary>
internal static class CounterKind
{
    /// <summary>A number as it stands, of 32 bits or of 64; and a part of another number, which comes right behind it.</summary>
    public const uint Number32 = 0x00010000, Number64 = 0x00010100, Fraction = 0x20020400, FractionOf = 0x40030403;

    /// <summary>So many a second; the share of the time it worked, by its work or by its rest; and since when it is there.</summary>
    public const uint Rate32 = 0x10410400, Rate64 = 0x10410500, Busy = 0x20510500, NotIdle = 0x21510500, Since = 0x30240500;

    public const uint PreciselyBusy = 0x20570500, Average = 0x40020500, Queue = 0x00550500;
}
