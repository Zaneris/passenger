using Passenger.App.Profiling;
using Passenger.Core;
using Passenger.Profiler;

namespace Passenger.UnitTests.Profiler;

/// <summary>The call tree and hot spots tell methods apart by what they are, not by how they are shown: overloads whose
/// parameters' types differ only in their namespaces, and one name in two modules, are rows of their own, each opening
/// its own code; one method caught again and again is one row, as is one whose module a trace names in two cases.</summary>
public sealed class CallTreeTests
{
    private static readonly MethodCode TextA = new("/app/App.dll", 0x06000002);
    private static readonly MethodCode TextB = new("/app/App.dll", 0x06000003);
    private static readonly MethodCode Caller = new("/app/App.dll", 0x06000001);

    [Fact]
    public void The_call_tree_tells_methods_apart_by_what_they_are_and_lays_out_any_depth() => Cases.All(
        ("overloads that read alike under one caller are two rows each with its own samples and code", () =>
        {
            Snapshot snapshot = Snapshot.Of(
            [
                ([("Program.Parse(class A.Text)", "App", TextA), ("Program.Caller()", "App", Caller)], 3),
                ([("Program.Parse(class B.Text)", "App", TextB), ("Program.Caller()", "App", Caller)], 5),
                ([("Program.Parse(class A.Text)", "App", TextA), ("Program.Caller()", "App", Caller)], 2),
            ]);

            CallNode caller = Assert.Single(Assert.Single(snapshot.Threads).Ordered);
            Assert.Equal(("Program.Caller()", 10), (caller.Name, caller.Total));
            Assert.Equal([("Program.Parse(Text)", 5, TextA), ("Program.Parse(Text)", 5, TextB)],
                caller.Ordered.Select(c => (c.Name, c.Total, c.Code!.Value)));
            Assert.Equal([("Program.Parse(Text)", 5, TextA), ("Program.Parse(Text)", 5, TextB)],
                snapshot.HotSpots.Where(h => h.Name.StartsWith("Program.Parse", StringComparison.Ordinal)).Select(h => (h.Name, h.Self, h.Code!.Value)).OrderBy(h => h.Item3.Token));
        }),
        ("one name in two modules is two rows", () =>
        {
            MethodCode inLibrary = new("/app/Library.dll", 0x06000002);
            Snapshot snapshot = Snapshot.Of(
            [
                ([("Shared.Parse(class System.String)", "App", TextA), ("Program.Caller()", "App", Caller)], 4),
                ([("Shared.Parse(class System.String)", "Library", inLibrary), ("Program.Caller()", "App", Caller)], 6),
            ]);

            CallNode caller = Assert.Single(Assert.Single(snapshot.Threads).Ordered);
            Assert.Equal([("Shared.Parse(String)", "Library", 6), ("Shared.Parse(String)", "App", 4)], caller.Ordered.Select(c => (c.Name, c.Module, c.Total)));
        }),
        ("one method whose module a trace names in two cases is one row named as written", () =>
        {
            MethodCode jitted = new("/users/me/.dotnet/shared/microsoft.netcore.app/11.0.0/system.private.corelib.dll", 0x06000010);
            MethodCode ahead = new("/Users/me/.dotnet/shared/Microsoft.NETCore.App/11.0.0/System.Private.CoreLib.dll", 0x06000010);
            Snapshot snapshot = Snapshot.Of(
            [
                ([("System.DateTime.get_UtcNow()", "system.private.corelib", jitted), ("Program.Caller()", "App", Caller)], 9),
                ([("System.DateTime.get_UtcNow()", "System.Private.CoreLib", ahead), ("Program.Caller()", "App", Caller)], 1),
            ]);

            CallNode caller = Assert.Single(Assert.Single(snapshot.Threads).Ordered);
            Assert.Equal([("System.DateTime.get_UtcNow()", "System.Private.CoreLib", 10)], caller.Ordered.Select(c => (c.Name, c.Module, c.Total)));
            HotSpot now = Assert.Single(snapshot.HotSpots, h => h.Name == "System.DateTime.get_UtcNow()");
            Assert.Equal(("System.Private.CoreLib", 10, ahead), (now.Module, now.Self, now.Code!.Value));
        }),
        ("a library's time is the line's that called it, once a stack, and a line's own place in its method is told by its offset", () =>
        {
            // Caller at its line 11 calls Parse, which calls the library from its line 21, or is caught in its line 22; and Caller calls itself.
            Snapshot snapshot = Snapshot.Of(
            [
                ([("Library.Read()", "Library", new MethodCode("/app/Library.dll", 0x06000002)), ("Program.Parse(class A.Text)", "App", TextA), ("Program.Caller()", "App", Caller)], 6),
                ([("Program.Parse(class A.Text)", "App", TextA), ("Program.Caller()", "App", Caller), ("Program.Caller()", "App", Caller)], 3),
            ], offsetOf: (stack, frame) => (stack, frame) switch
            {
                (0, 1) => 4,
                (1, 0) => 9,
                (_, 0) => -1,
                _ => 2,
            });
            Dictionary<MethodCode, MethodLines> own = new()
            {
                [Caller] = new MethodLines("Program.cs", [0, 2], [10, 11]),
                [TextA] = new MethodLines("Program.cs", [0, 4, 8], [20, 21, 22]),
            };
            Assert.Equal([(21, 6, 6), (22, 3, 3), (11, 0, 9)], snapshot.LinesOf(own).Select(l => (l.Line, l.Spot.Self, l.Spot.Total)));
            CallNode parse = snapshot.Threads[0].Ordered.SelectMany(caller => caller.Ordered).First(n => n.Code == TextA);
            Assert.Equal(21, own[TextA].Costliest(parse.Offsets));
            Assert.Equal(20, own[TextA].Costliest(new Dictionary<int, int>()));
            Assert.Equal(["Library.Read()", "Program.Parse(Text)"], snapshot.HotSpots.Select(h => h.Name));
        }),
        ("a method's lines are read from the build the trace ran, and none from a module built again since", () =>
        {
            System.Reflection.MethodInfo method = typeof(CallTreeTests).GetMethod(nameof(The_call_tree_tells_methods_apart_by_what_they_are_and_lays_out_any_depth))!;
            MethodCode ran = new(typeof(CallTreeTests).Assembly.Location, method.MetadataToken);
            using MethodSources sources = new();
            Assert.EndsWith($"{nameof(CallTreeTests)}.cs", sources.Lines(ran)?.File, StringComparison.Ordinal);
            Assert.Null(sources.Lines(ran with { Build = Guid.NewGuid() }));
        }),
        ("a caller whose map tells its calls no closer is at the call of what it called", () =>
        {
            using DeclaredMethods declared = new();
            MethodCode caller = new(typeof(CallTreeTests).Assembly.Location, typeof(CallTreeTests).GetMethod(nameof(CallsTwo), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.MetadataToken);
            int first = declared.CallIn(caller, (0, int.MaxValue), nameof(ArgumentNullException.ThrowIfNull));
            int second = declared.CallIn(caller, (0, int.MaxValue), nameof(GC.KeepAlive));
            Assert.True(first < second, $"ThrowIfNull is called at {first}, after GC.KeepAlive at {second}");
            Assert.Equal(first, declared.CallIn(caller, (0, int.MaxValue), "Inlined"));
            Assert.Equal(second, declared.CallIn(caller, (first + 1, int.MaxValue), "Inlined"));
            Assert.Equal(0, declared.CallIn(caller, (0, int.MaxValue), null));
        }),
        ("the calls of IL are read as far as it goes, a damaged module's switch or call leaving it ending the walk", () => Cases.Each<(string Holds, byte[] Il, int[] Calls)>(
        [
            ("a call after a switch of two", [0x45, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x28, 1, 0, 0, 6], [13]),
            ("a switch of more than the IL holds", [0x28, 1, 0, 0, 6, 0x45, 0xFF, 0xFF, 0xFF, 0x7F, 0x28, 1, 0, 0, 6], [0]),
            ("a switch whose count is negative as a number with a sign", [0x28, 1, 0, 0, 6, 0x45, 0xFE, 0xFF, 0xFF, 0xFF, 0x28, 1, 0, 0, 6], [0]),
            ("a switch cut within its count", [0x28, 1, 0, 0, 6, 0x45, 1, 0], [0]),
            ("a call cut within its token", [0x73, 1, 0, 0, 6, 0x6F, 1], [0]),
            ("an instruction of two bytes cut after its first", [0x28, 1, 0, 0, 6, 0xFE], [0]),
        ], row => Assert.Equal(row.Calls, IlCalls.In(row.Il).Select(call => call.Offset)), row => row.Holds)),
        ("a flame graph of a stack deeper than a stack holds counts its rows and lays out a bar for each", () =>
        {
            const int Deep = 100_000;
            Snapshot snapshot = Snapshot.Of([([.. Enumerable.Range(0, Deep).Select(i => ($"Program.Recurse{i % 3}()", "App", (MethodCode?)null))], 7)]);
            CallNode thread = Assert.Single(snapshot.Threads);
            List<(CallNode Node, double X, double Width, double Y)> laid = [];
            int rows = 0;
            SmallStack.Run(() =>
            {
                rows = FlameBars.Rows(thread, new Stack<(CallNode, int)>());
                FlameBars.Lay(thread, 800, 0, (Deep + 1) * 20, 20, laid, new Stack<(CallNode, double, double, double)>(), []);
            });
            Assert.Equal(Deep + 1, rows);
            Assert.Equal(Deep + 1, laid.Count);
            Assert.All(laid, bar => Assert.Equal((0d, 800d), (bar.X, bar.Width)));
            Assert.Equal(Deep * 20d, laid[^1].Y);
        }));

    /// <summary>Two calls in turn, whose places in its IL are read and which nothing runs.</summary>
    private static void CallsTwo(object kept)
    {
        ArgumentNullException.ThrowIfNull(kept);
        GC.KeepAlive(kept);
    }
}
