using System.Globalization;
using Passenger.Terminal;

namespace Passenger.UnitTests.Terminal;

/// <summary>Where an Arabic word takes the kashidas that widen it (<see cref="Kashidas"/>), by its letters' joining types
/// (<see cref="CursiveJoining"/>): at each join, never beside a letter that joins nothing nor inside a lam and its
/// alef or the name of God, the marks staying on their letters; spread evenly, an odd one first after a seen, then
/// before a final letter, then after a kashida the program wrote, the later place first, none running past two cells at
/// a place; which of them is cut short; and how a word's runs share the room they leave, never far apart.</summary>
public class KashidasTests
{
    private const char K = Kashidas.Kashida;

    [Fact]
    public void An_Arabic_word_takes_kashidas_only_where_its_letters_join() => Cases.All(
        ("A character joins as Unicode lists it, a mark or a format character passed over", A_character_joins_as_Unicode_lists_it_a_mark_or_a_format_character_passed_over),
        ("A kashida goes at each join and nowhere a letter joins nothing", A_kashida_goes_at_each_join_and_nowhere_a_letter_joins_nothing),
        ("No kashida goes between a lam and its alef whatever marks stand between", No_kashida_goes_between_a_lam_and_its_alef_whatever_marks_stand_between),
        ("No kashida goes inside the name of God a lam lam and heh joined to no other letter", No_kashida_goes_inside_the_name_of_God_a_lam_lam_and_heh_joined_to_no_other_letter),
        ("A kashida goes after the marks of the letter before it", A_kashida_goes_after_the_marks_of_the_letter_before_it),
        ("An odd kashida goes after a seen then before a final letter then after a written kashida the later place first", An_odd_kashida_goes_after_a_seen_then_before_a_final_letter_then_after_a_written_kashida_the_later_place_first),
        ("The kashida to cut short is the last at the place that takes them first", The_kashida_to_cut_short_is_the_last_at_the_place_that_takes_them_first),
        ("No place takes more than two cells of kashidas the room past them left", No_place_takes_more_than_two_cells_of_kashidas_the_room_past_them_left),
        ("A word's runs share the room they leave evenly around each", A_words_runs_share_the_room_they_leave_evenly_around_each),
        ("No two runs of a word stand further apart than a word's pieces do the room past it at its ends", No_two_runs_of_a_word_stand_further_apart_than_a_words_pieces_do_the_room_past_it_at_its_ends),
        ("A word longer than the stack's room is read whole", A_word_longer_than_the_stacks_room_is_read_whole));

    private void A_character_joins_as_Unicode_lists_it_a_mark_or_a_format_character_passed_over()
    {
        (int Rune, Joining Type)[] listed =
        [
            ('ب', Joining.Dual), ('ا', Joining.Right), ('ء', Joining.None), (K, Joining.Causing), ('َ', Joining.Transparent),
            ('‍', Joining.Causing), ('‌', Joining.None), ('؀', Joining.None), ('‎', Joining.Transparent),
            ('ܐ', Joining.Right), ('ꡲ', Joining.Left), ('a', Joining.None), ('प', Joining.None), (0x10D00, Joining.Left), (0x1E900, Joining.Dual),
        ];
        foreach ((int rune, Joining type) in listed)
        {
            Assert.True(CursiveJoining.Of(rune) == type, $"U+{rune:X4} joins as {CursiveJoining.Of(rune)}, not {type} as Unicode lists it");
        }
        Assert.True(CursiveJoining.IsLam('ل') && CursiveJoining.IsAlef('أ') && CursiveJoining.IsSeen('ص') && CursiveJoining.IsHeh('ہ')
            && !CursiveJoining.IsLam('ك') && !CursiveJoining.IsAlef('ى') && !CursiveJoining.IsSeen('ط') && !CursiveJoining.IsHeh('ة'),
            "A lam, an alef with a hamza, a sad or a heh goal is not told as one, or a kaf, an alef maksura, a tah or a teh marbuta is");
    }

    private void A_kashida_goes_at_each_join_and_nowhere_a_letter_joins_nothing()
    {
        Assert.Equal(4, Kashidas.Places("تثبيت"));
        Assert.Equal($"ت{K}ث{K}ب{K}ي{K}ت", Kashidas.Widened("تثبيت", 4, out _));
        Assert.Equal($"م{K}رح{K}ب{K}ا", Kashidas.Widened("مرحبا", 3, out _));
        foreach (string unjoined in (string[])["دار", "وزارة", "و", "أو", "ءء", "abc", "प्र", ""])
        {
            Assert.True(Kashidas.Places(unjoined) == 0, $"\"{unjoined}\", whose letters join nothing, has {Kashidas.Places(unjoined)} places for a kashida");
        }
        Assert.True(Kashidas.Places("ب‌ب") == 0 && Kashidas.Places("ب‍ب") == 0, "A kashida may go beside a joiner or a non-joiner a program wrote between two letters");
        Assert.True(Kashidas.Joined('ب', 'ا') && Kashidas.Joined('ل', 'ا') && Kashidas.Joined(K, 'م') && !Kashidas.Joined('ا', 'ب') && !Kashidas.Joined('ب', 'ء') && !Kashidas.Joined('ب', 'a'),
            "A letter is told as joining one it does not, or a beh, a lam or a kashida as not joining the letter after it");
        (string Word, int At, int From, int To)[] runs = [("مرحبا", 0, 0, 2), ("مرحبا", 3, 2, 5), ("وزارة", 2, 2, 3), ("سلام", 1, 0, 3), ("سلام", 3, 3, 4),
            ("الأول", 2, 1, 3), ("الأول", 3, 3, 4), ("لا", 1, 0, 2), ("الإسلام", 1, 1, 3), ("الإسلام", 3, 3, 6)];
        foreach ((string word, int at, int from, int to) in runs)
        {
            Assert.True(Kashidas.Run([.. word.Select(letter => (int)letter)], at) == (from, to),
                $"The letters shaped with letter {at} of {word} run {Kashidas.Run([.. word.Select(letter => (int)letter)], at)}, not from {from} to {to}: a run of joined letters, a lam and alef no letter joins their own");
        }
    }

    private void No_kashida_goes_between_a_lam_and_its_alef_whatever_marks_stand_between()
    {
        Assert.Equal(0, Kashidas.Places("لا"));
        Assert.Equal(0, Kashidas.Places("لَأ"));
        Assert.Equal($"س{K}لام", Kashidas.Widened("سلام", 1, out _));
        Assert.Equal($"الإس{K}{K}لام", Kashidas.Widened("الإسلام", 2, out _));
        Assert.Equal($"ل{K}م", Kashidas.Widened("لم", 1, out _));
    }

    private void No_kashida_goes_inside_the_name_of_God_a_lam_lam_and_heh_joined_to_no_other_letter()
    {
        foreach (string word in (string[])["الله", "لله", "والله", "اللّٰه", "لِلّٰهِ", "اللہ"])
        {
            Assert.True(Kashidas.Places(word) == 0, $"{word}, the name of God, has {Kashidas.Places(word)} places for a kashida: one would break its ligature");
        }
        Assert.Equal($"ب{K}الله", Kashidas.Widened("بالله", 1, out _));
        Assert.Equal($"ع{K}ب{K}دالله", Kashidas.Widened("عبدالله", 2, out _));
        Assert.Equal($"ال{K}ل{K}ه{K}م", Kashidas.Widened("اللهم", 3, out _));
        Assert.Equal($"ظ{K}ل{K}ل{K}ه", Kashidas.Widened("ظلله", 3, out _));
        Assert.Equal($"ل{K}ل{K}م", Kashidas.Widened("للم", 2, out _));
    }

    private void A_kashida_goes_after_the_marks_of_the_letter_before_it() =>
        Assert.Equal($"مَ{K}رْحَ{K}بً{K}ا", Kashidas.Widened("مَرْحَبًا", 3, out _));

    private void An_odd_kashida_goes_after_a_seen_then_before_a_final_letter_then_after_a_written_kashida_the_later_place_first()
    {
        Assert.Equal($"مس{K}لم", Kashidas.Widened("مسلم", 1, out _));
        Assert.Equal($"مس{K}ل{K}م", Kashidas.Widened("مسلم", 2, out _));
        Assert.Equal($"م{K}س{K}{K}ل{K}م", Kashidas.Widened("مسلم", 4, out _));
        Assert.Equal($"ت{K}ث{K}ب{K}{K}ي{K}{K}ت", Kashidas.Widened("تثبيت", 6, out _));
        Assert.Equal($"ج{K}{K}مي{K}ل", Kashidas.Widened($"ج{K}ميل", 2, out _));
        Assert.Equal($"ج{K}{K}م{K}ي{K}ل", Kashidas.Widened($"ج{K}ميل", 3, out _));
    }

    private void The_kashida_to_cut_short_is_the_last_at_the_place_that_takes_them_first()
    {
        string wider = Kashidas.Widened("مسلم", 4, out int trimmed);
        Assert.True(trimmed == 4 && wider[trimmed] == K && wider[trimmed + 1] == 'ل', $"The kashida cut short of {wider} stands at {trimmed}, not last after its seen");
        Kashidas.Widened("تثبيت", 4, out trimmed);
        Assert.Equal(7, trimmed);
    }

    private void No_place_takes_more_than_two_cells_of_kashidas_the_room_past_them_left()
    {
        (double Room, double Each, int Places, int Count)[] asked = [(1.0, 0.25, 1, 4), (1.1, 0.25, 1, 5), (5.0, 0.25, 1, 8), (5.0, 0.25, 3, 20), (3.2, 0.3, 1, 6), (1.0, 2.5, 2, 0)];
        foreach ((double room, double each, int places, int count) in asked)
        {
            int covering = Kashidas.Covering(room, each, places);
            Assert.True(covering == count,
                $"{room} cells of room at {places} places take {covering} kashidas {each} of a cell wide, not {count}: too few to cover it, or one place's run longer than two cells");
        }
    }

    private void A_words_runs_share_the_room_they_leave_evenly_around_each()
    {
        // الإسلام's runs over its seven cells: its alef, its lam and alef, its widened سلا filling its three cells, its meem.
        double[] widths = [0.3, 0.85, 3, 0.6];
        double[] starts = new double[widths.Length];
        Kashidas.Spread(7, 1, widths, starts);
        double[] gaps = [.. Enumerable.Range(0, widths.Length - 1).Select(run => starts[run + 1] - starts[run] - widths[run])];
        double end = 7 - starts[^1] - widths[^1];
        Assert.True(gaps.All(gap => Math.Abs(gap - 0.5625) < 1e-9) && Math.Abs(starts[0] - 0.28125) < 1e-9 && Math.Abs(end - 0.28125) < 1e-9,
            $"Runs {string.Join(", ", widths)} cells wide stand {string.Join(", ", gaps.Select(gap => gap.ToString("F3", CultureInfo.InvariantCulture)))} apart in seven cells, "
            + $"{starts[0].ToString("F3", CultureInfo.InvariantCulture)} and {end.ToString("F3", CultureInfo.InvariantCulture)} from its ends: not as much between each, half that at the ends");
        Kashidas.Spread(2, 1, [0.85], starts);
        Assert.True(Math.Abs(starts[0] - 0.575) < 1e-9, $"لا, 0.85 of a cell in its two, begins {starts[0]} from their start: not in their middle");
        Kashidas.Spread(3, 1, [2, 2], starts);
        Assert.True(starts[0] == 0 && starts[1] == 2, $"Runs wider together than their word begin at {starts[0]} and {starts[1]}: not side by side from its start");
    }

    private void No_two_runs_of_a_word_stand_further_apart_than_a_words_pieces_do_the_room_past_it_at_its_ends()
    {
        // الله's alef and its ligature in four cells ten wide, then والله's waw, alef and ligature in five of one.
        foreach ((double across, double cell, double[] widths) in (ReadOnlySpan<(double, double, double[])>)[(40, 10, [2, 12]), (5, 1, [0.5, 0.2, 1.2])])
        {
            double[] starts = new double[widths.Length];
            Kashidas.Spread(across, cell, widths, starts);
            double[] gaps = [.. Enumerable.Range(0, widths.Length - 1).Select(run => starts[run + 1] - starts[run] - widths[run])];
            double end = across - starts[^1] - widths[^1];
            Assert.True(gaps.All(gap => Math.Abs(gap - (Kashidas.Apart * cell)) < 1e-9) && Math.Abs(starts[0] - end) < 1e-9,
                $"Runs {string.Join(", ", widths)} wide in {across}, a cell {cell}, stand {string.Join(", ", gaps.Select(gap => gap.ToString("F3", CultureInfo.InvariantCulture)))} apart, "
                + $"{starts[0].ToString("F3", CultureInfo.InvariantCulture)} and {end.ToString("F3", CultureInfo.InvariantCulture)} from its ends: "
                + "a word's pieces as far apart as words, so it reads as two, or its room past that not shared by its ends");
        }
    }

    private void A_word_longer_than_the_stacks_room_is_read_whole()
    {
        string word = new('ب', 700);
        Assert.Equal(699, Kashidas.Places(word));
        string wider = Kashidas.Widened(word, 699 + 1, out int trimmed);
        Assert.True(wider.Length == 1400 && wider.Count(c => c == K) == 700 && wider.EndsWith($"ب{K}{K}ب", StringComparison.Ordinal) && trimmed == 1398,
            $"A word of 700 joined letters given 700 kashidas is {wider.Length} long with {wider.Count(c => c == K)} of them, the one cut short at {trimmed}");
    }
}
