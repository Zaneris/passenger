using Passenger.Debugger.Recorder;
using Passenger.TestTables;

namespace Passenger.UnitTests.Debugger;

/// <summary>Where a value last changed, told from what a recording's moments saw of it (<see cref="LastChange"/>): never of a
/// moment nothing sure is known of, and over random programs never but where the value did change.</summary>
public sealed class LastChangeTests
{
    private static SeenValue Text(string text, uint collections = 0) => new(text, null, null, collections);

    private static SeenValue At(ulong address, uint collections = 0) => new(address == 0 ? "null" : null, address, null, collections);

    [Fact]
    public void Two_readings_are_the_same_value_only_where_that_is_sure() => Cases.All(
        ("the same text", () => Assert.True(SeenValue.Same(Text("3"), Text("3", 7)))),
        ("another text", () => Assert.False(SeenValue.Same(Text("3"), Text("4")))),
        ("the same address with no collection between", () => Assert.True(SeenValue.Same(At(0x10, 2), At(0x10, 2)))),
        ("another address with no collection between", () => Assert.False(SeenValue.Same(At(0x10, 2), At(0x20, 2)))),
        ("an address a collection came between", () => Assert.Null(SeenValue.Same(At(0x10, 2), At(0x10, 3)))),
        ("null and an object, whatever came between", () => Assert.False(SeenValue.Same(At(0, 2), At(0x10, 3)))),
        ("null twice, whatever came between", () => Assert.True(SeenValue.Same(At(0, 2), At(0, 3)))),
        ("a string by its text though it is another object", () => Assert.True(SeenValue.Same(new SeenValue("\"a\"", 0x10, null, 1), new SeenValue("\"a\"", 0x20, null, 1)))),
        ("a struct's bytes", () => Assert.False(SeenValue.Same(new SeenValue(null, null, [1, 2], 1), new SeenValue(null, null, [1, 3], 1)))),
        ("a value not known", () => Assert.Null(SeenValue.Same(SeenValue.Unknown, Text("3")))));

    [Fact]
    public void An_expression_is_a_path_only_where_reading_it_runs_no_code() => Cases.All(
        ("a name", () => Assert.Equal(["total"], LastChange.PathOf("total"))),
        ("a field of this", () => Assert.Equal(["this", "total"], LastChange.PathOf("this.total"))),
        ("a field through a cast, as a base's own is reached", () => Assert.Equal(["this", "total"], LastChange.PathOf("((Shop.Base)this).total"))),
        ("a field through a null-forgiving mark", () => Assert.Equal(["order", "Customer", "Name"], LastChange.PathOf("order.Customer!.Name"))),
        ("a call", () => Assert.Null(LastChange.PathOf("order.Total()"))),
        ("an element", () => Assert.Null(LastChange.PathOf("items[0]"))),
        ("a sum", () => Assert.Null(LastChange.PathOf("a + b"))),
        ("a conditional access", () => Assert.Null(LastChange.PathOf("order?.Name"))),
        ("a type's member by its alias", () => Assert.Null(LastChange.PathOf("global::Shop.Total"))),
        ("nothing", () => Assert.Null(LastChange.PathOf(""))),
        ("what doesn't parse", () => Assert.Null(LastChange.PathOf("order."))));

    /// <summary>Random histories of a value, each moment seeing it as it was or not surely: the change told is between two
    /// moments that saw two values, the older the last that surely saw another, and nothing newer surely saw one.</summary>
    [Fact]
    public void A_change_is_told_between_the_last_moment_that_saw_another_value_and_the_first_since()
    {
        for (int seed = 0; seed < 2_000; seed++)
        {
            Random random = new(seed);
            string value = "0";
            List<(int Moment, string Value, bool Sure)> history = [];
            for (int moment = 1, length = random.Next(0, 12); moment <= length; moment++)
            {
                value = random.Next(3) == 0 ? random.Next(3).ToString(System.Globalization.CultureInfo.InvariantCulture) : value;
                history.Add((moment, value, random.Next(4) != 0));
            }
            value = random.Next(3) == 0 ? random.Next(3).ToString(System.Globalization.CultureInfo.InvariantCulture) : value;

            LastChange told = LastChange.Find(Text(value), Enumerable.Reverse(history).Select(seen => new Sighting(seen.Moment, seen.Sure ? Text(seen.Value) : SeenValue.Unknown)));

            (int Moment, string Value, bool Sure)[] sure = [.. history.Where(seen => seen.Sure)];
            int was = Array.FindLastIndex(sure, seen => seen.Value != value);
            int? since = sure.Skip(was + 1).Select(seen => (int?)seen.Moment).FirstOrDefault();
            Assert.True((told.Was?.Moment, told.Since?.Moment) == (was < 0 ? null : sure[was].Moment, since),
                $"Seed {seed}: of {string.Join(" ", history.Select(seen => seen.Sure ? seen.Value : "?"))}, now {value}, the change is told between {told.Was?.Moment} and {told.Since?.Moment}");
        }
    }
}
