using System.Text;
using Passenger.Terminal;

namespace Passenger.UnitTests.Terminal;

/// <summary>The order a terminal's row is drawn in where it holds right-to-left text (<see cref="CellOrder"/>): Hebrew
/// and Arabic read right to left where a program wrote them among left-to-right text, a number in them left to right
/// with its separators and signs, brackets and a direction mark as the Unicode bidirectional algorithm reads them, a
/// wide character's two cells together; and a row with no right-to-left character is drawn as written, told with
/// nothing made.</summary>
public class CellOrderTests
{
    private const string Shalom = "שלום";
    private const string Olam = "עולם";
    private const string Install = "تثبيت";

    [Fact]
    public void A_row_holding_right_to_left_text_is_drawn_in_the_order_read() => Cases.All(
        ("Hebrew among English reads right to left where it was written and a number after it left to right", Hebrew_among_English_reads_right_to_left_where_it_was_written_and_a_number_after_it_left_to_right),
        ("A number after Arabic keeps its order between the words either side", A_number_after_Arabic_keeps_its_order_between_the_words_either_side),
        ("A number keeps its separators and its sign among right to left words", A_number_keeps_its_separators_and_its_sign_among_right_to_left_words),
        ("A mark after a row's last word stays at its end unless a direction mark follows it", A_mark_after_a_rows_last_word_stays_at_its_end_unless_a_direction_mark_follows_it),
        ("Brackets holding left to right text stay around it among right to left letters", Brackets_holding_left_to_right_text_stay_around_it_among_right_to_left_letters),
        ("A wide character among right to left letters keeps its two cells together", A_wide_character_among_right_to_left_letters_keeps_its_two_cells_together),
        ("A stretch of columns is drawn in the stretches of places its cells stand at", A_stretch_of_columns_is_drawn_in_the_stretches_of_places_its_cells_stand_at),
        ("A row with no right to left character is drawn as written and costs nothing to tell", A_row_with_no_right_to_left_character_is_drawn_as_written_and_costs_nothing_to_tell));

    private void Hebrew_among_English_reads_right_to_left_where_it_was_written_and_a_number_after_it_left_to_right()
    {
        Assert.Equal($"abc {Backwards(Shalom)} xyz", Drawn($"abc {Shalom} xyz"));
        Assert.Equal($"abc 123 {Backwards(Olam)} {Backwards(Shalom)} xyz|", Drawn($"abc {Shalom} {Olam} 123 xyz|"));
    }

    private void A_number_after_Arabic_keeps_its_order_between_the_words_either_side()
    {
        Assert.Equal($"run {Backwards("מהר")} 12 {Backwards(Install)}", Drawn($"run {Install} 12 מהר"));
        Assert.Equal("a ٢ ١ b", Drawn("a ١ ٢ b"));
    }

    private void A_number_keeps_its_separators_and_its_sign_among_right_to_left_words() =>
        Assert.Equal($"{Backwards("היום")} 1,234.50$ {Backwards("מחיר")}", Drawn("מחיר 1,234.50$ היום"));

    private void A_mark_after_a_rows_last_word_stays_at_its_end_unless_a_direction_mark_follows_it()
    {
        Assert.Equal($"{Backwards(Shalom)}!", Drawn($"{Shalom}!"));
        Assert.Equal($"!‏{Backwards(Shalom)}", Drawn($"{Shalom}!‏"));
    }

    private void Brackets_holding_left_to_right_text_stay_around_it_among_right_to_left_letters()
    {
        Assert.Equal("א[b ג]ד", Drawn("א[b ג]ד"));
        Assert.Equal("ג )ב( א", Drawn("א (ב) ג"));
    }

    private void A_wide_character_among_right_to_left_letters_keeps_its_two_cells_together()
    {
        TerminalLine row = Row("א！ב");
        CellOrder order = row.Order ?? throw new InvalidOperationException("A row holding Hebrew letters is drawn as written");
        Assert.Equal("ב！א", Drawn("א！ב"));
        Assert.True(order.PlaceOf(1) == 1 && order.PlaceOf(2) == 2 && order.RightToLeft(2),
            $"A wide character's halves are drawn at places {order.PlaceOf(1)} and {order.PlaceOf(2)}: its second half is drawn before its first");
    }

    private void A_stretch_of_columns_is_drawn_in_the_stretches_of_places_its_cells_stand_at()
    {
        CellOrder order = Row($"abc {Shalom} {Olam} 123 xyz|").Order!;
        List<(int From, int To)> stretches = [];
        order.Stretches(2, 5, stretches);
        Assert.True(stretches.SequenceEqual([(2, 3), (15, 16)]),
            $"The columns from c to the Hebrew word's second letter are drawn at [{string.Join(", ", stretches)}]: a selection or a match over them is filled elsewhere than its text");
        Assert.True(order.LeftOf(4, 8) == 13 && order.ColumnAt(16) == 4 && order.PlaceOf(14) == 4,
            $"The first Hebrew word is drawn from place {order.LeftOf(4, 8)}, its first letter's place holds column {order.ColumnAt(16)}, and the number starts at place {order.PlaceOf(14)}");
    }

    private void A_row_with_no_right_to_left_character_is_drawn_as_written_and_costs_nothing_to_tell()
    {
        TerminalScreen screen = new(40, 3);
        screen.Feed("ls -la | 漢字 é 👩‍💻 1,5\r\nls -la | 漢字 é 👩‍💻 1,5\r\n");
        Assert.Null(screen.Lines[0].Order);
        long before = GC.GetAllocatedBytesForCurrentThread();
        CellOrder? order = screen.Lines[1].Order;
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(order is null && allocated == 0, $"A row of Latin, Han and an emoji was {(order is null ? "told drawn as written" : "given an order")} at {allocated} bytes: every row a program writes pays for right-to-left text");
    }

    /// <summary>A row as a program wrote it on a screen of its own.</summary>
    private static TerminalLine Row(string written)
    {
        TerminalScreen screen = new(40, 2);
        screen.Feed(written);
        return screen.Lines[0];
    }

    /// <summary>What a row's cells show in the order they are drawn, left to right, its trailing blanks left out.</summary>
    private static string Drawn(string written)
    {
        TerminalLine row = Row(written);
        StringBuilder drawn = new();
        for (int place = 0; place < row.Cells.Length; place++)
        {
            int column = row.Order?.ColumnAt(place) ?? place;
            if (row.Cells[column].Width != 0)
            {
                drawn.Append(row.TextOf(column));
            }
        }
        return drawn.ToString().TrimEnd();
    }

    private static string Backwards(string text) => string.Concat(text.Reverse());
}
