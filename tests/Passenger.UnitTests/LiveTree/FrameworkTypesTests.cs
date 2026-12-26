using Passenger.Inspector;

namespace Passenger.UnitTests.LiveTree;

/// <summary>Which values a preview reads the words of: those the framework's code alone gives them.</summary>
public class FrameworkTypesTests
{
    [Fact]
    public void A_value_speaks_for_itself_only_where_no_code_of_the_apps_would_run() => Cases.Each<(Type Type, bool Speaks)>(
    [
        (typeof(double), true),
        (typeof(string), true),
        (typeof(Uri), true),
        (typeof(DayOfWeek), true),
        (typeof(List<int>), true),
        (typeof(int[]), true),
        (typeof(OwnKind), true),
        (typeof(OwnValue), false),
        (typeof(OwnValue[]), false),
        (typeof(KeyValuePair<string, OwnValue>), false),
        (typeof((int, List<OwnValue>)), false),
    ], c => Assert.True(FrameworkTypes.Speaks(c.Type) == c.Speaks, $"A preview {(c.Speaks ? "shows no words of" : "runs the app's code for the words of")} a {c.Type}"));

    private enum OwnKind
    {
        One,
    }

    private sealed record OwnValue(int Number);
}
