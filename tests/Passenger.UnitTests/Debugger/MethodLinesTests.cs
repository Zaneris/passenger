using Passenger.Debugger;

namespace Passenger.UnitTests.Debugger;

/// <summary>The lines of a file that are a method's own, told from where its statements and the other methods' reach.</summary>
public class MethodLinesTests
{
    [Fact]
    public void A_methods_lines_reach_from_its_first_statement_to_its_last_less_those_of_another_method_within() => Cases.All(
        ("a method alone has every line between its statements", () => Assert.Equal([new(3, 9)], Owned([(3, 3), (5, 5), (9, 9)], new MethodStretch(12, 15)))),
        ("a lambda's lines are told apart, the statement that makes it keeping those it begins and ends on", () =>
        {
            Assert.Equal([new(3, 5), new(6, 7, Nested: true), new(8, 9)], Owned([(3, 3), (5, 8), (9, 9)], new MethodStretch(5, 8, Nested: true), new MethodStretch(6, 7, Nested: true)));
            Assert.Equal([new(6, 7)], Owned([(6, 6), (7, 7)], new MethodStretch(3, 9)));
        }),
        ("a lambda on one line leaves the line to the statement around it", () => Assert.Equal([new(3, 9)], Owned([(3, 3), (5, 5), (9, 9)], new MethodStretch(5, 5, Nested: true)))),
        ("another method's lines within are not its own, nor a lambda's there", () =>
            Assert.Equal([new(2, 4), new(9, 14)], Owned([(2, 2), (12, 12), (14, 14)], new MethodStretch(5, 8), new MethodStretch(6, 7, Nested: true)))),
        ("a method with no statement in the file has none", () => Assert.Empty(Owned([], new MethodStretch(3, 9)))));

    private static List<MethodStretch> Owned((int, int)[] statements, params MethodStretch[] others) => ModuleMetadataReader.LinesOwned(statements, others);
}
