using System.Globalization;
using Passenger.Workspace.Gherkin;
using Xunit;

namespace Passenger.UnitTests.Gherkin;

/// <summary>A regular expression's step definition counted from its expression alone: the groups every match captures and the
/// most it captures, and a definition taking fewer parameters than the first or more than the second and a step's doc string
/// or table said in the words a step bound to it is marked with.</summary>
public sealed class StepCountsTests
{
    private const string Int = "System.Int32";

    private static StepBinding Binding(string expression, params StepParameter[] parameters) =>
        new(BindingKind.Given, expression, "GivenIt", "Steps.ShopSteps", parameters);

    private static StepParameter P(string type) => new("value", type);

    [Fact]
    public void A_regular_expressions_groups_are_counted_as_every_match_and_the_most_capture_them() => Cases.All(
        ("plain groups are captured in every match, non-capturing ones and escaped or classed brackets not at all", () =>
        {
            Assert.Equal((1, 1), StepCounts.CapturesOf(@"^the shop waits (\d+) seconds$"));
            Assert.Equal((2, 2), StepCounts.CapturesOf(@"^(\d+):(?:\d+) (?<unit>\w+)$"));
            Assert.Equal((1, 2), StepCounts.CapturesOf(@"^\((\d+)\) [(](x)?[)]$"));
            Assert.Equal((1, 1), StepCounts.CapturesOf(@"^(?i)(?#a comment)(\w+)$"));
        }),
        ("a group a quantifier lets match none, one branch of an alternation and a negative lookaround's are not in every match", () =>
        {
            Assert.Equal((1, 2), StepCounts.CapturesOf(@"^I have (\d+)( items)?$"));
            Assert.Equal((0, 1), StepCounts.CapturesOf(@"^(\d+)*$"));
            Assert.Equal((0, 1), StepCounts.CapturesOf(@"^(\d+){0,2}$"));
            Assert.Equal((1, 1), StepCounts.CapturesOf(@"^(\d+){1,2}$"));
            Assert.Equal((1, 2), StepCounts.CapturesOf(@"^(a|(b))$"));
            Assert.Equal((0, 2), StepCounts.CapturesOf(@"^(a)|(b)$"));
            Assert.Equal((1, 2), StepCounts.CapturesOf(@"^(?!(x))(y)$"));
            Assert.Equal((2, 2), StepCounts.CapturesOf(@"^(?=(x))(x)$"));
        }),
        ("an expression whose groups are not all read here, or that .NET refuses, has no count", () =>
        {
            Assert.Null(StepCounts.CapturesOf(@"^(?n)(\w+)$"));
            Assert.Null(StepCounts.CapturesOf(@"^(?x)(\w+) # a word$"));
            Assert.Null(StepCounts.CapturesOf(@"^(?(a)a|b)$"));
            Assert.Null(StepCounts.CapturesOf(@"^(?<x>a) (?<x>b)$"));
            Assert.Null(StepCounts.CapturesOf(@"^(\d+$"));
        }));

    [Fact]
    public void A_definition_whose_parameters_no_step_gives_is_said_miscounted_in_its_steps_words() => Cases.All(
        ("one parameter more than it captures, a number, and one fewer are miscounted, saying what the expression captures", () =>
        {
            Assert.Equal("ShopSteps.GivenIt(Int32, Int32) takes 2 parameters, and the step gives 1: a run binds the step to it and fails there",
                StepCounts.Miscounted(Binding(@"the shop waits (\d+) seconds", P(Int), P(Int)))?.English);
            Assert.Equal("ShopSteps.GivenIt(Int32) takes 1 parameter, and the step gives 2: a run binds the step to it and fails there",
                StepCounts.Miscounted(Binding(@"^the shop closes at (\d+):(\d+)$", P(Int)))?.English);
            Assert.Equal("ShopSteps.GivenIt(Int32, String, Table) takes 3 parameters, and the step gives 1: a run binds the step to it and fails there",
                StepCounts.Miscounted(Binding(@"^the shop waits (\d+) seconds$", P(Int), P("System.String"), P("Reqnroll.Table")))?.English);
        }),
        ("one parameter more for a doc string or a table, a count an optional group gives, and its captures exactly are not", () =>
        {
            Assert.Null(StepCounts.Miscounted(Binding(@"^the shelf (\w+) holds$", P("System.String"), P("Reqnroll.Table"))));
            Assert.Null(StepCounts.Miscounted(Binding(@"^the note (\w+) says$", P("System.String"), P("System.String"))));
            Assert.Null(StepCounts.Miscounted(Binding(@"^the books of (\w+)$", P("System.String"), P("System.Collections.Generic.List`1"))));
            Assert.Null(StepCounts.Miscounted(Binding(@"^I have (\d+)( items)?$", P(Int))));
            Assert.Null(StepCounts.Miscounted(Binding(@"^I have (\d+)( items)?$", P(Int), P("System.String"))));
            Assert.Null(StepCounts.Miscounted(Binding(@"the shop waits (\d+) seconds", P(Int))));
        }),
        ("a Cucumber Expression's, a method name's and a definition Reqnroll refuses otherwise are not counted here", () =>
        {
            Assert.Null(StepCounts.Miscounted(Binding("the shop waits {int} seconds", P(Int), P(Int))));
            Assert.Null(StepCounts.Miscounted(new StepBinding(BindingKind.Given, null, "GivenTheShopWaits", "Steps.ShopSteps", [P(Int)])));
            Assert.Null(StepCounts.Miscounted(Binding(@"^the shop waits (\d+) seconds$", P(Int), P(Int)) with { Error = "A step definition must be public." }));
        }),
        ("a step bound to a miscounted definition is marked in the definition's words", () =>
        {
            StepBinding waits = Binding(@"the shop waits (\d+) seconds", P(Int), P(Int));
            StepMatch match = new StepMatcher([waits], [], CultureInfo.InvariantCulture)
                .Match(StepKind.Given, "the shop waits 3 seconds", false, false, new StepContext("F", "S", []));

            Assert.Equal(StepCounts.Miscounted(waits)?.English, match.Miscounted?.English);
        }));
}
