using System.Globalization;
using Passenger.Win32;

namespace Passenger.UnitTests.Forms;

/// <summary>The words on a message box's buttons and in the system's own dialogs, in the language of the person's system (src/Passenger.Win32's BoxWords).</summary>
public sealed class BoxWordsTests
{
    /// <summary>The buttons that stand in a box together, each kind of box Windows has, what has a letter in the dialogs for a color, a font, printing and a page, and a window's own menu.</summary>
    private static readonly string[][] Together =
    [
        [BoxWords.Ok, BoxWords.Cancel], [BoxWords.Abort, BoxWords.Retry, BoxWords.Ignore], [BoxWords.Yes, BoxWords.No, BoxWords.Cancel], [BoxWords.Retry, BoxWords.Cancel],
        [BoxWords.Cancel, BoxWords.TryAgain, BoxWords.Continue],
        [BoxWords.BasicColors, BoxWords.CustomColors, BoxWords.DefineColors, BoxWords.AddColor, BoxWords.Hue, BoxWords.Saturation, BoxWords.Light, BoxWords.Red, BoxWords.Green, BoxWords.Blue, BoxWords.Ok, BoxWords.Cancel, BoxWords.Help],
        [BoxWords.FontName, BoxWords.FontStyle, BoxWords.FontSize, BoxWords.StrikeOut, BoxWords.Underline, BoxWords.FontColor, BoxWords.Script, BoxWords.Apply, BoxWords.Ok, BoxWords.Cancel, BoxWords.Help],
        [BoxWords.PrinterName, BoxWords.AllPages, BoxWords.ChosenPages, BoxWords.FromPage, BoxWords.ToPage, BoxWords.Selection, BoxWords.CurrentPage, BoxWords.CopyCount, BoxWords.Collate, BoxWords.BothSides, BoxWords.IntoFile, BoxWords.Ok, BoxWords.Cancel, BoxWords.Help],
        [BoxWords.PaperSize, BoxWords.Upright, BoxWords.Sideways, BoxWords.MarginLeft, BoxWords.MarginTop, BoxWords.MarginRight, BoxWords.MarginBottom, BoxWords.ChoosePrinter, BoxWords.Ok, BoxWords.Cancel, BoxWords.Help],
        [BoxWords.MenuRestore, BoxWords.MenuMove, BoxWords.MenuSize, BoxWords.MenuMinimize, BoxWords.MenuMaximize, BoxWords.MenuClose, BoxWords.MenuNext],
    ];

    [Fact]
    public void The_first_language_there_are_words_of_is_taken_and_english_where_there_is_none() => Cases.Each(
        new (string Asked, string Language)[] { ("de-AT en-US", "de"), ("zh-CN", "zh-Hans"), ("pt-BR", "pt"), ("nl fr-CA", "fr"), ("nl en-GB de", "en"), ("nl not_a_language sv", string.Empty), (string.Empty, string.Empty) },
        row => Assert.Equal(row.Language, BoxWords.Of(row.Asked.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Name), row => row.Asked);

    [Fact]
    public void In_each_language_every_button_has_words_and_none_of_a_box_shares_its_letter() => Cases.Each(
        ["", "de", "es", "fr", "hi", "it", "ja", "pa", "pt", "ru", "tr", "zh-Hans"], name =>
        {
            CultureInfo language = CultureInfo.GetCultureInfo(name);
            foreach (string[] box in Together)
            {
                string[] words = [.. box.Select(key => BoxWords.Of(key, language))];
                Assert.All(words, each => Assert.NotEmpty(each));
                char[] letters = [.. words.Where(each => each.Contains('&', StringComparison.Ordinal)).Select(each => char.ToUpper(each[each.IndexOf('&', StringComparison.Ordinal) + 1], language))];
                Assert.True(letters.Distinct().Count() == letters.Length, $"{name}: two of {string.Join(", ", words)} have one letter, so it chooses the first alone");
            }
            Assert.True(name.Length == 0 || BoxWords.Of(BoxWords.Cancel, language) != BoxWords.Of(BoxWords.Cancel, CultureInfo.InvariantCulture), $"{name} has English on its buttons");
        });
}
