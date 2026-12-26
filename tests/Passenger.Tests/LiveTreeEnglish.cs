using Passenger.App;
using Passenger.App.LiveTree;
using Passenger.App.Settings;
using Passenger.Core;
using Passenger.Inspector;

namespace Passenger.Tests;

/// <summary>What the Live Visual Tree shows of a running app's elements, read in the pseudo-locale, where every word of
/// Passenger's reads accented and bracketed: an inspector's words (where each value came from, each style's kind, origin
/// and why it does not apply, what overrides a setter) read in the window's, the app's own names, values, selectors and
/// files, and its framework's name, as written.</summary>
internal static class LiveTreeEnglish
{
    /// <summary>Holds what the details of each of <paramref name="names"/>, chosen by <paramref name="choose"/>, show on every
    /// page to no English.</summary>
    public static void SaysNone(MainWindow window, Func<string, ElementDetails> choose, params string[] names)
    {
        LiveTreeView tree = window.LiveTree;
        UiLanguage.Put(UiLanguage.Of(UiLanguage.PseudoTag, LanguageSetting.Carried)!);
        try
        {
            PseudoEnglish english = new();
            // The app's name and its framework's (Windows Forms 11.0.0) are names, as the status line shows them.
            foreach (string name in tree.Rows.SelectMany(r => (string?[])[r.Element.Type, r.Element.Name, r.Says, .. r.Element.Classes])
                .Concat([window.LiveApp?.Name, window.LiveApp?.Framework]).OfType<string>())
            {
                english.Name(name);
            }
            foreach (string name in names)
            {
                foreach (string written in AsWritten(choose(name)))
                {
                    english.Name(written);
                }
                foreach (LiveTreePage page in Enum.GetValues<LiveTreePage>())
                {
                    window.LiveDetails.ShowPage(page);
                    Ui.Settle();
                    english.Read($"{name}'s {page}", window.LiveDetails);
                }
            }
            english.Read("the tree", tree);
            Assert.True(english.Found.Count == 0, $"{english.Found.Count} places of the Live Visual Tree show English in the pseudo-locale, where an "
                + $"inspector's words read in the window's: key each through InspectorSays:\n{string.Join("\n", english.Found)}");
        }
        finally
        {
            UiLanguage.Put(LanguageSetting.InForce(null));
            window.LiveDetails.ShowPage(LiveTreePage.Properties);
            Ui.Settle();
        }
    }

    /// <summary>What an element's details show as written in every language: its names, types, classes, values, selectors and
    /// alignments, and what the inspector's words name as written.</summary>
    private static IEnumerable<string> AsWritten(ElementDetails details) =>
    [
        details.Type, details.FullType, details.Name ?? string.Empty, details.TemplatedParent ?? string.Empty, .. details.Classes, .. details.PseudoClasses,
        details.Layout.HorizontalAlignment, details.Layout.VerticalAlignment,
        .. details.Properties.SelectMany(p => (IEnumerable<string>)[p.Name, p.Owner, p.Type, p.Value, .. Written(p.Source), .. Written(p.Detail)]),
        .. details.Styles.SelectMany(s => (IEnumerable<string>)[s.Selector, .. Written(s.Origin), .. Written(s.WhyNot),
            .. s.Setters.SelectMany(setter => (IEnumerable<string>)[setter.Property, setter.Value, .. Written(setter.By)])]),
    ];

    /// <summary>What an inspector's words name as written: the whole of words said as written, else each argument's text.</summary>
    private static IEnumerable<string> Written(InspectorSaid? said) =>
        said is null ? [] : said.Key is null ? [said.English] : (said.Arguments ?? []).SelectMany(a => a.Text is { } text ? [text] : Written(a.Words));
}
