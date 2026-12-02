using Passenger.Dap;

namespace Passenger.UnitTests.Dap;

/// <summary>The steps through a recording's moments by their depths: over a call's inside, into the moment beside, out of
/// the call holding a moment, back and forward, from a moment or from the live stop past the newest.</summary>
public class MomentStepsTests
{
    /// <summary>Main's loop of two Price calls, the first calling Discount, the second throwing and catching inside itself,
    /// and the live stop in Main after the loop, one deeper than Main's call.</summary>
    private static readonly DapMoment[] Loop =
    [
        Moment(DapMomentKinds.Call, 0, "Main()"),
        Moment(DapMomentKinds.Call, 1, "Price(1)"),
        Moment(DapMomentKinds.Call, 2, "Discount(1)"),
        Moment(DapMomentKinds.Return, 2, "Discount() returned 0"),
        Moment(DapMomentKinds.Return, 1, "Price() returned 10"),
        Moment(DapMomentKinds.Call, 1, "Price(2)"),
        Moment(DapMomentKinds.Thrown, 2, "thrown"),
        Moment(DapMomentKinds.Caught, 2, "caught"),
        Moment(DapMomentKinds.Return, 1, "Price() returned 20"),
    ];

    private const int Live = 9;

    [Fact]
    public void A_step_goes_over_into_or_out_by_the_moments_depths() => Cases.All(
        ("back over from the live stop passes each call's inside to the one before", () =>
            Assert.Equal(["Price() returned 20", "Price(2)", "Price() returned 10", "Price(1)", "Main()"], Walk(Live, 1, back: true, MomentStep.Over))),
        ("back into goes to the moment beside, inside a call", () => Assert.Equal("Discount() returned 0", Said(MomentSteps.Back(Loop, 4, 1, MomentStep.Into)))),
        ("back out goes to the call holding the moment, a return's being its caller's", () =>
        {
            Assert.Equal("Price(2)", Said(MomentSteps.Back(Loop, 7, 2, MomentStep.Out)));
            Assert.Equal("Main()", Said(MomentSteps.Back(Loop, 4, 1, MomentStep.Out)));
            Assert.Equal("Main()", Said(MomentSteps.Back(Loop, Live, 1, MomentStep.Out)));
        }),
        ("back from the earliest moment or out of the outermost goes nowhere", () =>
        {
            Assert.Null(MomentSteps.Back(Loop, 0, 0, MomentStep.Into));
            Assert.Null(MomentSteps.Back(Loop, 0, 0, MomentStep.Out));
        }),
        ("back out where the holding call was let go goes nowhere", () => Assert.Null(MomentSteps.Back(Loop[6..], 1, 2, MomentStep.Out))),
        ("back over where only moments deeper are kept goes nowhere", () => Assert.Null(MomentSteps.Back(Loop[2..], 2, 1, MomentStep.Over))),
        ("forward over passes a call's inside to its return then the next call", () =>
            Assert.Equal(["Price() returned 10", "Price(2)", "Price() returned 20"], Walk(1, 1, back: false, MomentStep.Over))),
        ("forward out goes past the end of the call holding the moment, to the live stop past the newest", () =>
        {
            Assert.Equal("Price() returned 10", Said(MomentSteps.Forward(Loop, 2, 2, MomentStep.Out)));
            Assert.Equal(Live, MomentSteps.Forward(Loop, 4, 1, MomentStep.Out));
        }),
        ("forward into from the newest goes to the live stop, and from the live stop stays there", () =>
        {
            Assert.Equal(Live, MomentSteps.Forward(Loop, Live - 1, 1, MomentStep.Into));
            Assert.Equal(Live, MomentSteps.Forward(Loop, Live, 1, MomentStep.Over));
        }),
        ("an exception's stop steps back to its throw and the call it was thrown in, none where a catch came after the newest throw", () =>
        {
            Assert.Equal(((int, int?)?)(6, 5), MomentSteps.Throw(Loop[..7]));
            Assert.Equal(((int, int?)?)(0, null), MomentSteps.Throw(Loop[6..7]));
            Assert.Null(MomentSteps.Throw(Loop));
            Assert.Null(MomentSteps.Throw(Loop[..6]));
        }));

    /// <summary>What each step in turn shows, from <paramref name="from"/> standing at <paramref name="depth"/>, until it goes
    /// nowhere or reaches the live stop.</summary>
    private static List<string> Walk(int from, int depth, bool back, MomentStep step)
    {
        List<string> shown = [];
        while ((back ? MomentSteps.Back(Loop, from, depth, step) : MomentSteps.Forward(Loop, from, depth, step)) is int to && to < Loop.Length)
        {
            shown.Add(Loop[to].Said.Format);
            (from, depth) = (to, Loop[to].Depth);
        }
        return shown;
    }

    private static string? Said(int? at) => at is int to && to < Loop.Length ? Loop[to].Said.Format : null;

    private static DapMoment Moment(string kind, int depth, string said) => new(0, kind, 1, DateTimeOffset.UnixEpoch, new DapStackFrame { Name = said }, depth, new DapMessage(0, said));
}
