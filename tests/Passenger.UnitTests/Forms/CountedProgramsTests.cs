using Passenger.Win32;

namespace Passenger.UnitTests.Forms;

/// <summary>The programs a Windows Forms app off Windows finds in the performance counters: those of one name are told apart by their order (<see cref="PerformanceData"/>).</summary>
public class CountedProgramsTests
{
    private const int Told = 11, Number = 3, Began = 10;

    /// <summary>Copies of one program were started and ended in turn on Windows, which named them so: a number is no age, as a system gives any that is free.</summary>
    [Fact]
    public void Copies_of_a_program_have_the_names_windows_gives_them_in_whatever_order_the_system_tells_them()
    {
        (string What, string[] Running, string[] Named)[] steps =
        [
            ("A began", ["A"], ["A"]),
            ("B began", ["B", "A"], ["A", "B"]),
            ("C began", ["C", "B", "A"], ["A", "B", "C"]),
            ("A ended", ["C", "B"], ["B", "C"]),
            ("D began", ["D", "C", "B"], ["B", "C", "D"]),
            ("C ended", ["B", "D"], ["B", "D"]),
            ("E began", ["D", "E", "B"], ["B", "D", "E"]),
        ];
        Dictionary<string, (int Number, int Began)> copies = new() { ["A"] = (10824, 1), ["B"] = (8600, 2), ["C"] = (10292, 3), ["D"] = (6272, 4), ["E"] = (3276, 5) };
        foreach ((string what, string[] running, string[] named) in steps)
        {
            IEnumerable<string> told = PerformanceData.ByAge(running.Select(copy => ("copy", Of(copies[copy].Number, copies[copy].Began))))
                .Select(each => copies.Single(copy => copy.Value.Number == each.Told[Number]).Key);
            Assert.True(named.SequenceEqual(told), $"{what}: the plain name and those after it go to {string.Join(", ", told)}, and on Windows to {string.Join(", ", named)}");
        }
    }

    [Fact]
    public void Copies_that_began_at_one_moment_keep_one_order()
    {
        long[] one = Of(7, 1), other = Of(9, 1);
        Assert.Equal([7L, 9L], PerformanceData.ByAge([("copy", one), ("copy", other)]).Select(each => each.Told[Number]));
        Assert.Equal([7L, 9L], PerformanceData.ByAge([("copy", other), ("copy", one)]).Select(each => each.Told[Number]));
    }

    private static long[] Of(int number, int began)
    {
        long[] told = new long[Told];
        (told[Number], told[Began]) = (number, began);
        return told;
    }
}
