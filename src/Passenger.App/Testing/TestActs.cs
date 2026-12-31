using Avalonia.Controls;
using Passenger.App.ToolWindows;
using Passenger.Core;

namespace Passenger.App.Testing;

/// <summary>How chosen tests are run: once, under the debugger, again and again until one fails, or their coverage
/// measured.</summary>
public enum TestWay
{
    Run,
    Debug,
    UntilFailure,
    Cover,
}

/// <summary>What can be done with a test, the same wherever one is chosen: the Unit Tests window's and the Explorer's menus take
/// the ways' actions, and the menus that name the test (its icon's, the code's) an item for each.</summary>
internal static class TestActs
{
    private static readonly (TestWay Way, string Action, Func<string, Words> Named)[] Ways =
    [
        (TestWay.Run, AppActions.RunTests, name => TestingWords.RunNamed(name)),
        (TestWay.Debug, AppActions.DebugTests, name => TestingWords.DebugNamed(name)),
        (TestWay.UntilFailure, AppActions.RunTestsUntilFailure, name => TestingWords.RunNamedUntilFailure(name)),
        (TestWay.Cover, AppActions.CoverTests, name => TestingWords.RunNamedWithCoverage(name)),
    ];

    /// <summary>Each way's action, in a menu's order.</summary>
    public static IEnumerable<string> Actions => Ways.Select(w => w.Action);

    /// <summary>An item for each way to run a test, named; all greyed with why where no test can run.</summary>
    public static IEnumerable<MenuItem> Items(string name, Action<TestWay> run, Words? whyNot) => Ways.Select(w => ListMenus.Item(w.Named(name), () => run(w.Way), whyNot));
}
