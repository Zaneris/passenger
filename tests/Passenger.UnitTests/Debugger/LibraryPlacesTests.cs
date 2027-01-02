using Passenger.Debugger;

namespace Passenger.UnitTests.Debugger;

/// <summary>A line of one decompile of a type found in another's text of it.</summary>
public class LibraryPlacesTests
{
    private const string Theirs = """
        #region Assembly Shop
        #endregion
        using System;
        namespace Shop;

        public class Till
        {
            public void Add(int value)
            {
                Write(value);
            }

            public void Add(string value)
            {
                Write(value);
            }

            private void Close()
            {
                Write(0);
            }
        }
        """;

    private const string Ours = """
        // PDB and source generated
        namespace Shop;
        public class Till
        {
        \tpublic void Add(int value)
        \t{
        \t\tWrite(value);
        \t}
        \tpublic void Add(string value)
        \t{
        \t\tWrite(value);
        \t}
        }
        """;

    [Fact]
    public void A_line_is_found_by_the_code_above_it_or_not_at_all() => Cases.All(
        ("each of two alike by its own method", () =>
        {
            Assert.Equal(7, LineIn("Write(value);", 0));
            Assert.Equal(11, LineIn("Write(value);", 1));
        }),
        ("a method's own line", () => Assert.Equal(9, LineIn("public void Add(string value)", 0))),
        ("one the other text lacks", () => Assert.Null(LineIn("Write(0);", 0))),
        ("a blank line", () => Assert.Null(LibraryPlaces.LineIn(Theirs, 5, Ours))));

    private static int? LineIn(string code, int which)
    {
        int line = Theirs.Split('\n').Select((text, i) => (text, i)).Where(l => l.text.Trim() == code).ElementAt(which).i + 1;
        return LibraryPlaces.LineIn(Theirs, line, Ours.Replace("\\t", "\t", StringComparison.Ordinal));
    }
}
