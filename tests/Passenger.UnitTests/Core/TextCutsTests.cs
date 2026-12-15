using Passenger.Core;

namespace Passenger.UnitTests.Core;

/// <summary>A text cut short where it runs long keeps to its length, mark and all, and is cut at a whole character.</summary>
public sealed class TextCutsTests
{
    [Fact]
    public void A_long_text_is_cut_to_its_length_with_its_mark_at_a_whole_character() => Cases.Each(
    [
        ("short enough", 12, "…", "short enough"),
        ("one too long", 11, "…", "one too lo…"),
        ("one too long", 11, "...", "one too ..."),
        ("ab\U0001F600cd", 4, "…", "ab…"),
        ("abe\u0301x", 4, "…", "ab…"),
        ("abe\u0301x", 5, "…", "abe\u0301x"),
    ], row =>
    {
        string cut = TextCuts.To(row.Item1, row.Item2, row.Item3);
        Assert.True(cut == row.Item4, $"'{row.Item1}' cut to {row.Item2} reads '{cut}', where '{row.Item4}' keeps every character whole within the length");
    });

    /// <summary>A line cut around a place keeps the place in what it shows with the characters before it asked for, nearer
    /// the start where the line ends sooner, marks each end it cut at a whole character and at no white space, and says
    /// where the place stands in what it shows.</summary>
    [Fact]
    public void A_line_cut_around_a_place_keeps_it_in_sight_and_cuts_at_whole_characters() => Cases.Each(
    [
        ("    int x = 1;   ", 8, 200, 50, "int x = 1;", 4),
        ("0123456789abcdefghij", 10, 10, 3, "…789abcdefg…", 4),
        ("0123456789", 9, 5, 1, "…56789", 5),
        ("aaaa bbbb cccc dddd eeee", 10, 8, 6, "…bbbb cc…", 6),
        ("ab\U0001F600cdefghij", 6, 6, 3, "…cdefg…", 3),
        ("abcdéfgh", 0, 5, 0, "abcd…", 0),
    ], row =>
    {
        (string line, int at, int longest, int before, string shown, int place) = row;
        LineCut cut = TextCuts.Around(line, at, longest, before);
        Assert.True(cut.Text == shown && cut.Of(at) == place,
            $"'{line}' cut to {longest} around column {at} reads '{cut.Text}' with the column at {cut.Of(at)}, where '{shown}' keeps it at {place}");
    });

    /// <summary>A line shown in a room narrower than it keeps its start while the place stands in sight from there, else is cut
    /// before the place and fills the room from there, its characters as wide as each is drawn (a wide one two here), each
    /// end cut marked; the more room, the more of it, whole once it fits.</summary>
    [Fact]
    public void A_line_in_a_narrow_room_keeps_its_start_unless_its_place_would_stand_out_of_sight() => Cases.Each(
    [
        ("0123456789", 6, 8, 10, "0123456789"),
        ("0123456789", 6, 8, 9, "01234567…"),
        ("0123456789", 6, 8, 8, "…3456789"),
        ("0123456789", 6, 8, 5, "…567…"),
        ("注文の経路: orders/{id}", 7, 13, 19, "注文の経路: orders…"),
        ("注文の経路: orders/{id}", 7, 13, 14, "…路: orders/{…"),
        ("注文の経路: orders/{id}", 0, 2, 8, "注文の…"),
        ("one two three four", 8, 13, 10, "…wo three…"),
        ("one two three four", 8, 13, 5, "…thr…"),
    ], row =>
    {
        (string line, int start, int end, int room, string shown) = row;
        double[] reach = [0, .. line.Select((_, i) => (double)line[..(i + 1)].Sum(c => c > 0x2E80 ? 2 : 1))];
        LineCut cut = TextCuts.Within(line, start, end, reach, room, 1, 24);
        Assert.True(cut.Text == shown && cut.Text[cut.Of(start)] == line[start],
            $"'{line}' in a room of {room} reads '{cut.Text}' with its place at {cut.Of(start)}, where '{shown}' keeps the place in sight and fills the room");
    });

    [Fact]
    public void A_texts_first_characters_are_whole_however_many_code_units_each_takes() => Cases.Each(
    [
        ("Passenger", 2, "Pa"),
        ("\U0001F600ab", 2, "\U0001F600a"),
        ("e\u0301tude", 1, "e\u0301"),
        ("a", 2, "a"),
    ], row =>
    {
        string first = TextCuts.First(row.Item1, row.Item2);
        Assert.True(first == row.Item3, $"'{row.Item1}''s first {row.Item2} characters read '{first}', where '{row.Item3}' splits none of them");
    });
}
