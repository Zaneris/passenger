using Passenger.App.Debugging;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>What a list of breakpoints calls each (<see cref="BreakpointStates.NameOf"/>), and the state its mark shows
/// (<see cref="BreakpointStates.MarkOf"/>).</summary>
public class BreakpointNamesTests
{
    private static readonly string Root = PathNames.Canonical(Path.Combine(Path.GetTempPath(), "passenger-unit-shop"));

    [Fact]
    public void Breakpoints_in_two_files_of_one_name_are_told_apart_by_their_folders_and_any_other_is_named_alone()
    {
        BreakpointStore store = new();
        LineBreakpoint web = store.Set(Path.Combine(Root, "Web", "Program.cs"), 3);
        LineBreakpoint api = store.Set(Path.Combine(Root, "Api", "Program.cs"), 6);
        LineBreakpoint cart = store.Set(Path.Combine(Root, "Web", "Cart.cs"), 0);
        Assert.Equal(["Program.cs:4 (Web)", "Program.cs:7 (Api)", "Cart.cs:1"], new Breakpoint[] { web, api, cart }.Select(b => BreakpointStates.NameOf(b, store).English));
        Assert.Equal(ExceptionBreakpoint.AnyException, BreakpointStates.NameOf(store.Exceptions[0], store).English);
    }

    [Fact]
    public void A_breakpoints_mark_shows_it_off_before_muted_and_muted_whatever_the_debugger_said()
    {
        BreakpointStore store = new();
        LineBreakpoint set = store.Set(Path.Combine(Root, "Cart.cs"), 2);
        object session = new();
        store.Report(session, set.Path, [(BreakpointStatus.Invalid, Words.Verbatim("no code here."), null)], [set]);
        Assert.Equal((LineMarkKind.BreakpointInvalid, false), Shown(debugging: true, muted: false));
        Assert.Equal("no code here", BreakpointStates.LookOf(set, debugging: true, muted: false, null).Why?.English);
        Assert.Equal((LineMarkKind.Breakpoint, true), Shown(debugging: true, muted: true));
        Assert.Null(BreakpointStates.LookOf(set, debugging: true, muted: true, null).Why);
        store.ToggleEnabled(set);
        Assert.Equal((LineMarkKind.BreakpointDisabled, true), Shown(debugging: true, muted: true));

        (LineMarkKind, bool) Shown(bool debugging, bool muted) => BreakpointStates.MarkOf(set, debugging, muted) is var mark ? (mark.Kind, mark.Muted) : default;
    }
}
