using Passenger.Dap;

namespace Passenger.UnitTests.Dap;

/// <summary>A run's moments read as one method's calls: each paired with its end, found by the member a caret is in or by
/// a moment, paged, counted along the run and one column followed along it.</summary>
public class RecordedCallsTests
{
    private const string Program = "/app/Program.cs";
    private const string Shop = "/app/Shop.cs";

    /// <summary>Main calls Price three times: the first returns after Discount (returning nothing) and a breakpoint passed,
    /// the second throws out to Main's catch, the third holds the stop, one deeper than Price's calls.</summary>
    private static readonly DapMoment[] Run =
    [
        Moment(1, DapMomentKinds.Call, 0, Program, 1, "Main()"),
        Moment(2, DapMomentKinds.Call, 1, Shop, 10, "Price(1, 10.5)"),
        Moment(3, DapMomentKinds.Call, 2, Shop, 20, "Discount(1)"),
        Moment(4, DapMomentKinds.Passed, 2, Shop, 12, "passed"),
        Moment(5, DapMomentKinds.Return, 1, Shop, 14, "Price() returned 9.5"),
        Moment(6, DapMomentKinds.Call, 1, Shop, 10, "Price(2, 4)"),
        Moment(7, DapMomentKinds.Thrown, 2, Shop, 11, "InvalidOperationException thrown"),
        Moment(8, DapMomentKinds.Caught, 1, Program, 5, "InvalidOperationException caught"),
        Moment(9, DapMomentKinds.Call, 1, Shop, 10, "Price(3, 1)"),
    ];

    private static readonly Dictionary<int, KeptCall> Kept = new()
    {
        [2] = Call(("quantity", "1", "int"), ("unit", "10.5", "decimal")),
        [3] = Call(("quantity", "1", "int")),
        [5] = Call(("Price() returned", "9.5", "decimal"), ("quantity", "1", "int"), ("unit", "10.5", "decimal")),
        [6] = Call(("quantity", "2", "int"), ("unit", "4", "decimal")),
        [9] = Call(("this", "{Shop}", "Shop"), ("quantity", "3", "int"), ("unit", "1", "decimal")),
    };

    private static readonly RecordedCalls Calls = new(Run, 2, index => Kept.GetValueOrDefault(index));

    /// <summary>The member a caret is in: Price, written from line 9 to 15 of Shop.cs.</summary>
    private static readonly CallsOf Price = new(Shop, 9, 15);

    [Fact]
    public void A_methods_calls_are_paired_with_their_ends_and_found_by_member_or_moment() => Cases.All(
        ("each call ends by its return, a throw going out of it, or holds the stop", () =>
        {
            CallsResponse page = Calls.Page(new CallsArguments(Price));
            Assert.Equal("Price", page.Method?.Name);
            Assert.Equal([2, 6, 9], page.Calls.Select(call => call.Moment.Index));
            Assert.Equal([DapCallEnds.Returned, DapCallEnds.Threw, DapCallEnds.Running], page.Calls.Select(call => call.Ended));
            Assert.Equal("9.5", page.Calls[0].Result);
            Assert.Equal(5, page.Calls[0].EndMoment);
            Assert.Equal(3000, page.Calls[0].Milliseconds);
            Assert.Equal("InvalidOperationException thrown", page.Calls[1].Threw?.Format);
            Assert.Null(page.Calls[2].Milliseconds);
        }),
        ("the columns are its arguments, this left out, those of numbers said", () =>
        {
            CallsResponse page = Calls.Page(new CallsArguments(Price));
            Assert.Equal([("quantity", true), ("unit", true)], page.Columns.Select(column => (column.Name, column.Numeric)));
            Assert.True(page.ReturnsNumbers);
            Assert.Equal(["3", "1"], page.Calls[2].Values);
            Assert.Equal(Program, page.Calls[0].Caller?.Source?.Path);
        }),
        ("a moment names the call it is of or ran in", () =>
        {
            Assert.Equal([1, 5, 8], Calls.CallsTo(new CallsOf(Moment: 4)));
            Assert.Equal([1, 5, 8], Calls.CallsTo(new CallsOf(Moment: 5)));
            Assert.Equal([2], Calls.CallsTo(new CallsOf(Moment: 3)));
            Assert.Equal([0], Calls.CallsTo(new CallsOf(Moment: 8)));
        }),
        ("a place apart in the member's lines, a lambda's or a local function's, is no call of its own", () =>
        {
            Assert.Equal([2], Calls.CallsTo(new CallsOf(Shop, 9, 25) { Apart = [new DapSpan(9, 1, 15, 1)] }));
            Assert.Equal(new CallsOf(Shop, 9, 25) { Apart = [new DapSpan(9, 1, 15, 1)] }, new CallsOf(Shop, 9, 25) { Apart = [new DapSpan(9, 1, 15, 1)] });
        }),
        ("a call returning nothing ends unrecorded, and lines holding no call name none", () =>
        {
            Assert.Equal(DapCallEnds.Unrecorded, Calls.Page(new CallsArguments(new CallsOf(Moment: 3))).Calls.Single().Ended);
            CallsResponse none = Calls.Page(new CallsArguments(new CallsOf(Shop, 30, 40)));
            Assert.Null(none.Method);
            Assert.Empty(none.Calls);
        }),
        ("a page is the newest, from a place, or round a call's moment", () =>
        {
            Assert.Equal([6, 9], Calls.Page(new CallsArguments(Price, Count: 2)).Calls.Select(call => call.Moment.Index));
            CallsResponse round = Calls.Page(new CallsArguments(Price, Count: 1, Around: 6));
            Assert.Equal((1, 3, 6), (round.First, round.Total, round.Calls.Single().Moment.Index));
        }));

    [Fact]
    public void A_run_is_counted_by_stretch_and_a_column_followed_along_it() => Cases.All(
        ("each lane counts its moments: the method's calls, breakpoints passed, exceptions; the marked one placed", () =>
        {
            TimelineBinsResponse bins = Calls.Bins(3, Price, marked: 7);
            Assert.Equal(9, bins.Moments);
            Assert.Equal([1, 1, 1], bins.Calls);
            Assert.Equal([0, 1, 0], bins.Passed);
            Assert.Equal([0, 0, 2], bins.Errors);
            Assert.Equal([2, 6, 9], bins.FirstCalls);
            Assert.Equal(6, bins.MarkedAt);
        }),
        ("with no method every call is counted", () => Assert.Equal([3, 1, 1], Calls.Bins(3, null, marked: null).Calls)),
        ("a column's values stand in their stretches, each stretch's lowest and highest with their calls", () =>
        {
            TrendResponse unit = Calls.Trend(Price, 1, 9);
            Assert.Equal((1d, 10.5d), (unit.Least, unit.Greatest));
            Assert.Equal([1, 5, 8], unit.Bins.Select(bin => bin.Bin));
            DapTrendBin all = Calls.Trend(Price, 1, 1).Bins.Single();
            Assert.Equal((3, 1d, 9, 10.5d, 2), (all.Count, all.Low, all.LowMoment, all.High, all.HighMoment));
        }),
        ("what a method returned is a column too, its calls that returned none left out", () =>
            Assert.Equal([9.5], Calls.Trend(Price, -1, 9).Bins.Select(bin => bin.High))));

    [Fact]
    public void A_frames_name_shortens_to_its_methods_own() => Cases.All(
        ("a module and type before it, its parameters after", () => Assert.Equal("PriceAsync", RecordedCalls.NameOf("Shop!Shop.Pricing.PriceAsync(Shop.Catalog catalog, Shop.Order order)"))),
        ("a generic type's arguments hold dots of their own", () => Assert.Equal("Get", RecordedCalls.NameOf("Shop.Box<System.Collections.Generic.List<int>>.Get()"))),
        ("a name of no type stays whole", () => Assert.Equal("Main", RecordedCalls.NameOf("Main"))),
        ("a local function by its own name, a top-level program's entry point as Main", () =>
        {
            Assert.Equal("Price", RecordedCalls.NameOf("Shop.dll!Price(int quantity) in top-level statements"));
            Assert.Equal("Main", RecordedCalls.NameOf("Shop.dll!Program (top-level statements)"));
        }),
        ("a lambda by the member it is written in, one in top-level statements said as its frames say it", () =>
        {
            Assert.Equal("Close.lambda", RecordedCalls.NameOf("Bank.dll!Bank.Ledger.Close.lambda(int day)"));
            Assert.Equal("Ledger.lambda", RecordedCalls.NameOf("Bank.dll!Bank.Ledger..ctor.lambda(object sender)"));
            Assert.Equal("Total.lambda", RecordedCalls.NameOf("Bank.dll!Bank.Ledger.get_Total.lambda(Bank.Entry entry)"));
            Assert.Equal("lambda", RecordedCalls.NameOf("Bank.dll!lambda(string name) in top-level statements"));
            Assert.Equal(("+", ">=", "(decimal)"), (RecordedCalls.NameOf("Bank.dll!Bank.Money.operator +(Money a, Money b)"), RecordedCalls.NameOf("Bank.dll!Bank.Box<int>.operator >=(Box<int> a, Box<int> b)"),
                RecordedCalls.NameOf("Bank.dll!Bank.Money.explicit operator decimal(Money a)")));
            Assert.Equal(("lambda in top-level statements", "Close.lambda"), (RecordedCalls.Said("lambda").English, RecordedCalls.Said("Close.lambda").English));
        }),
        ("a lambda is named alike by its frame and by its moments, as This Method names it: a constructor's by its type", () => Cases.Each(
        [
            ("Bank.Ledger..ctor.lambda(object sender)", "<.ctor>b__0_0", "Ledger", "Ledger.lambda"),
            ("Bank.Ledger..cctor.lambda()", "<.cctor>b__1_0", "Ledger", "Ledger.lambda"),
            ("Bank.Box<int>..ctor.lambda(int item)", "<.ctor>b__0", "Box", "Box.lambda"),
            ("Bank.Ledger.get_Total.lambda(Bank.Entry entry)", "<get_Total>b__2_0", "Ledger", "Total.lambda"),
            ("Bank.Ledger.add_Closed.lambda()", "<add_Closed>b__3_0", "Ledger", "Closed.lambda"),
            ("Bank.Ledger.Close.lambda(int day)", "<Close>b__4_0", "Ledger", "Close.lambda"),
        ], row =>
        {
            (string frame, string compiled, string type, string name) = row;
            (string framed, string moment) = (RecordedCalls.NameOf(frame), Passenger.Debugger.FrameNames.WrittenName(compiled, type));
            Assert.True(framed == name && moment == name, $"The lambda This Method names {name} is {framed} by its frame {frame} and {moment} by its moments' {compiled} of {type}");
        }, row => row.Item1)));

    private static DapMoment Moment(int index, string kind, int depth, string path, int line, string said) =>
        new(index, kind, 1, index * 1000.0, new DapStackFrame { Name = said, Source = new DapSource { Path = path }, Line = line, Column = 5 }, depth,
            new DapMessage(0, said));

    private static KeptCall Call(params (string Name, string Value, string Type)[] rows) =>
        new([.. rows.Select(row => new KeptValue(row.Name, row.Value, row.Type))], new DapStackFrame { Name = "Main", Source = new DapSource { Path = Program }, Line = 3 });
}
