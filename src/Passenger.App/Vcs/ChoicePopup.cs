using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.App.Vcs;

/// <summary>One thing a <see cref="ChoicePopup"/> offers: what it is called, what it says beside that, and what it is;
/// a label that is code (a text copied from an editor) in the code's look.</summary>
public sealed record Choice(Words Label, Words Detail, object Value, bool IsCode = false)
{
    /// <summary>A text of one or more lines (a commit's message, a text copied) by its first line, its other lines counted
    /// beside it; in the code's look where it is code.</summary>
    public static Choice OfLines(string text, object value, bool code = false)
    {
        string[] lines = text.TrimEnd('\r', '\n').Split('\n');
        return new Choice(Words.Verbatim(lines[0].Trim()), lines.Length > 1 ? VcsWords.MoreLines(lines.Length - 1) : Words.Verbatim(string.Empty), value, code);
    }
}

/// <summary>The popups that choose a version to compare with (Compare with Branch or Tag, Compare with Revision) or a
/// change set (Recent Changes), a rule to run or an action: a search box over the list, narrowed as words are typed
/// (<see cref="Narrowed"/>, which Run Anything's popup narrows by too); Enter or a double-click takes the chosen one, Escape
/// gives up.</summary>
public sealed class ChoicePopup : SearchPopup<Choice>
{
    private readonly IReadOnlyList<Choice> choices;
    private readonly Words nothing;
    private readonly Func<IReadOnlyList<Choice>, string, IReadOnlyList<Choice>>? narrowed;

    /// <param name="narrowed">What a query leaves of the choices, where they are found as another list finds them (the branches');
    /// null for every choice popup's own way.</param>
    public ChoicePopup(Words title, Words placeholder, IReadOnlyList<Choice> choices, Words nothing, Func<IReadOnlyList<Choice>, string, IReadOnlyList<Choice>>? narrowed = null)
        : base(title, placeholder, PopupFrame.Medium)
    {
        this.choices = choices;
        this.nothing = nothing;
        this.narrowed = narrowed;
        QueryChanged();
    }

    protected override void QueryChanged() => Show(narrowed?.Invoke(choices, Query) ?? Narrowed(choices, Query, c => c.Label, c => c.Detail), nothing);

    /// <summary>A choice's row: its label, and what it says beside that at the right, muted.</summary>
    protected override Control Row() => RowOf<Choice>(c => c.Label, c => c.Detail, code: c => c.IsCode);

    /// <summary>What a query leaves of a choice popup's choices, as every one narrows (<see cref="FuzzyMatch.Narrowed"/>):
    /// by the words their label and what they say beside it show.</summary>
    public static IReadOnlyList<T> Narrowed<T>(IReadOnlyList<T> choices, string query, Func<T, Words> label, Func<T, Words> detail) =>
        FuzzyMatch.Narrowed(choices, query, c => label(c).Shown, c => detail(c).Shown);

    /// <summary>A choice popup's row: its label, in the code's look where <paramref name="code"/> says, and what it says
    /// beside that at the right, muted; a choice <paramref name="refused"/> gives words for is listed greyed, its row's tip
    /// saying why, as Find Action lists an action that cannot run, or, where <paramref name="greyed"/> tells which are, has
    /// that tip alone.</summary>
    public static Control RowOf<T>(Func<T, Words> label, Func<T, Words> detail, Func<T, Words?>? refused = null, Func<T, bool>? code = null, Func<T, bool>? greyed = null)
        where T : class
    {
        TextBlock beside = ListRow.DetailText();
        FoundName named = new();
        // Transparent so the pointer anywhere along the row meets its tip.
        ShrinkingRow row = new() { Height = ListRow.Height, Margin = ListRow.Inset, Background = Brushes.Transparent, Children = { named, beside } };
        return row.Showing<T>(choice =>
        {
            Words? why = refused?.Invoke(choice);
            ShownWords.Set(beside, TextBlock.TextProperty, detail(choice));
            ShownWords.Set(named, TextBlock.TextProperty, label(choice));
            named.Classes.Set(StyleClasses.Muted, greyed?.Invoke(choice) ?? why is not null);
            ShownWords.Set(row, ToolTip.TipProperty, why);
            named.Classes.Set(StyleClasses.Code, code?.Invoke(choice) == true);
        });
    }
}
