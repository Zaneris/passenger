using Passenger.Profiler;

namespace Passenger.UnitTests.Profiler;

/// <summary>The recording of a program on .NET Framework read as a snapshot: its threads' samples by where they were caught, how
/// long it was held for them, and what could not be walked counted apart.</summary>
public sealed class HeldTraceTests : IDisposable
{
    private readonly string trace = Path.Combine(Path.GetTempPath(), $"passenger-{Guid.NewGuid():N}{Snapshots.HeldExtension}");

    private static readonly string[] Named =
    [
        HeldTraceWords.Heading,
        "method\t0\t100663297\t11111111-1111-1111-1111-111111111111\tC:\\App\\App.exe\tProgram.Main(System.String[])",
        "method\t1\t100663298\t11111111-1111-1111-1111-111111111111\tC:\\App\\App.exe\tProgram.Work()",
        "method\t2\t100663299\t22222222-2222-2222-2222-222222222222\tC:\\Windows\\Microsoft.Net\\assembly\\GAC_64\\mscorlib\\mscorlib.dll\tSystem.Threading.Thread.Sleep(Int32)",
        "place\t0\t1\t4", "place\t1\t0\t12", "stack\t0\t0\t1", "place\t2\t2\t-1", "place\t3\t1\t9", "stack\t1\t2\t3\t1", "stack\t2\t2\t3",
    ];

    public void Dispose() => File.Delete(trace);

    [Fact]
    public void A_recording_is_read_as_the_samples_it_holds()
    {
        // The third pass lost Main, which stood before and after it; the fourth found nothing of a thread in .NET code.
        Snapshot snapshot = Read([.. Named, "thread\t9\t.NET Finalizer", "pass\t0\t2\t0\t7:0:900\t9:2:500", "pass\t20\t4\t0\t7:1:900", "pass\t40\t2\t0\t7:2:400", "pass\t60\t2\t1", "pass\t80\t2\t0\t7:0:900", "end\t100"]);
        Assert.Equal((4, 2, 0.12, 100.0), (snapshot.Samples, snapshot.Unwalked, snapshot.HeldShare!.Value, snapshot.Duration.TotalMilliseconds));
        Assert.Null(snapshot.CutShort);
        Assert.Equal(20, snapshot.SampleMs);
        CallNode main = Assert.Single(snapshot.Threads.Single(t => t.Total == 3).Ordered);
        Assert.Equal(("Program.Main(String[])", 3), (main.Name, main.Total));
        CallNode work = Assert.Single(main.Ordered);
        Assert.Equal((2, 3), (work.Self, work.Total));
        Assert.Equal(new MethodCode("C:\\App\\App.exe", 100663298, Guid.Parse("11111111-1111-1111-1111-111111111111")), work.Code);
        // A stretch says of the whole run how it was taken.
        Assert.Equal((2, 0.12), (snapshot.Within(0, 30).Unwalked, snapshot.Within(0, 30).HeldShare));
    }

    /// <summary>The program is held less often where each look at it takes longer: a look then stands for more of its time.</summary>
    [Fact]
    public void A_look_counts_for_as_long_as_it_stands_for()
    {
        Snapshot snapshot = Read([.. Named, "pass\t0\t1\t0\t7:0:900", "pass\t20\t1\t0\t7:0:900", "pass\t40\t1\t0\t7:0:900", "pass\t140\t20\t0\t7:1:900", "pass\t240\t20\t0\t7:1:900", "end\t250"]);
        // Each look stands for the time nearer to it than to another: 5 samples of 20 ms, then 8.
        HotSpot slept = snapshot.Methods.Single(m => m.Name.Contains("Sleep", StringComparison.Ordinal)), work = snapshot.Methods.Single(m => m.Name.Contains("Work", StringComparison.Ordinal));
        Assert.Equal((20, 100.0, 160.0), (snapshot.SampleMs, snapshot.Milliseconds(work.Self), snapshot.Milliseconds(slept.Self)));
        Assert.Equal(2, snapshot.Runs);
        // Far apart from the first, as on a slow machine, one stack is still one stretch of the timeline.
        Snapshot slow = Read([.. Named, "pass\t0\t40\t0\t7:0:900", "pass\t200\t40\t0\t7:0:900", "pass\t400\t40\t0\t7:0:900", "end\t450"]);
        Assert.Equal((3, 200.0, 1), (slow.Samples, slow.SampleMs, slow.Runs));
    }

    /// <summary>A thread the system calls into .NET on again and again begins each stack at a frame of its own: none of them lost its
    /// way.</summary>
    [Fact]
    public void Stacks_that_begin_elsewhere_are_kept_where_nothing_stood_above_them()
    {
        Snapshot snapshot = Read([.. Named, "pass\t0\t1\t0\t7:0:900", "pass\t20\t1\t0\t7:2:900", "pass\t40\t1\t0\t7:2:400", "end\t60"]);
        Assert.Equal((3, 0), (snapshot.Samples, snapshot.Unwalked));
    }

    [Fact]
    public void One_cut_short_holds_what_came_before_and_says_so()
    {
        Snapshot snapshot = Read([.. Named, "pass\t0\t2\t0\t7:0:900", "pass\t20\t2\t0\t7:"]);
        Assert.Equal(1, snapshot.Samples);
        Assert.NotNull(snapshot.CutShort);
        Assert.Equal(0, Read([HeldTraceWords.Heading, "end\t0"]).Samples);
        Assert.Throws<ProfilerFailure>(() => Read(["Passenger samples 2", "end\t0"]));
    }

    [Fact]
    public void Type_arguments_are_named_as_a_trace_of_dotnets_names_them() => Assert.All((IEnumerable<(string Full, string Bare)>)
    [
        ("Program.Main(System.String[])", "Program.Main(System.String[])"),
        ("A.List`1[[System.Int32, mscorlib]].Add(System.Int32[,], T[])", "A.List`1[System.Int32].Add(System.Int32[,], T[])"),
        ("A.Dictionary`2[[System.__Canon, mscorlib],[System.Int32, mscorlib]]..ctor(Int32, IEqualityComparer`1<System.__Canon>)",
            "A.Dictionary`2[System.__Canon,System.Int32]..ctor(Int32, IEqualityComparer`1<System.__Canon>)"),
        ("A.List`1[[A.Pair`2[[System.Byte[], mscorlib],[B.C, Own, Version=1.0.0.0]], Own]].get_Item(Int32)", "A.List`1[A.Pair`2[System.Byte[],B.C]].get_Item(Int32)"),
    ], each => Assert.Equal(each.Bare, Snapshot.Bare(each.Full)));

    private Snapshot Read(string[] lines)
    {
        File.WriteAllLines(trace, lines);
        return Snapshot.Read(trace);
    }
}
