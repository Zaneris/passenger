using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>A row of a question's <see cref="FormRows.Asked"/>: its label, the words it reads, and their look (a style
/// class), none for the plain.</summary>
public readonly record struct AskedRow(Words Label, Words Words, [IdentifierOf(typeof(StyleClasses))] string? Look = null)
{
    /// <summary>How many of a long list's lines a question shows at first: as many as are read at a glance.</summary>
    public const int FirstLines = 8;

    /// <summary>Every line of a list <see cref="Words"/> has the first of, which a button under them shows; null where they are all.</summary>
    public Words? Whole { get; private init; }

    /// <summary>How many lines <see cref="Whole"/> has.</summary>
    public int Lines { get; private init; }

    /// <summary>A row of a list, a line each: the first of them and how many more there are where it is long.</summary>
    public static AskedRow Of(Words label, IReadOnlyList<Words> lines) => lines.Count <= FirstLines + 1 ? new(label, Words.Joined("\n", lines))
        : new(label, Words.Joined("\n", [.. lines.Take(FirstLines), SharedWords.LinesMore(lines.Count - FirstLines)])) { Whole = Words.Joined("\n", lines), Lines = lines.Count };
}

/// <summary>A form's rows of a label and what it names (Run Configurations, Publish, a feed, Clone, a breakpoint, a
/// refactoring), written one way: the labels in one column at the rows' left, as wide as the form's longest and wrapping
/// past <see cref="LabelWidth"/>, each with no colon, and each field filling the rest, named by its label for a screen
/// reader, its notes under it; a label beside a tall field (a list, a table, several lines) stands at its top. The form is
/// the control <see cref="Scope"/> marks, whose rows share the column. UiRulesTests fails label rows laid out by hand.</summary>
public static class FormRows
{
    /// <summary>The widest a label grows before it wraps, a form's and a Settings row's alike.</summary>
    public const double LabelWidth = 220;

    /// <summary>The room between a form's rows, a fold's rows too.</summary>
    public const double Between = Gaps.Wide;

    /// <summary>The labels' column, shared by every row in the form.</summary>
    private const string Labels = "FormLabels";

    /// <summary>Marks a control as a form, whose rows' labels share one column.</summary>
    public static void Scope(Control form) => Grid.SetIsSharedSizeScope(form, true);

    public static Grid Of(Words? label, Control field, bool top = false) => Of(label, field, [], out _, top);

    /// <summary>A row with notes under its field (<see cref="Note"/>), each a little below what is above it.</summary>
    public static Grid Of(Words? label, Control field, IReadOnlyList<TextBlock> notes, bool top = false) => Of(label, field, notes, out _, top);

    /// <summary>A row, and its label (left out of a row with none), which a form may mark.</summary>
    public static Grid Of(Words? label, Control field, out TextBlock name, bool top = false) => Of(label, field, [], out name, top);

    private static Grid Of(Words? label, Control field, IReadOnlyList<TextBlock> notes, out TextBlock name, bool top)
    {
        name = new WrappingWords
        {
            [ShownWords.TextProperty] = label ?? Words.Verbatim(string.Empty),
            MaxWidth = LabelWidth,
            Margin = new Thickness(0, top ? Gaps.Tight : 0, Gaps.Wide, 0),
            VerticalAlignment = top ? VerticalAlignment.Top : VerticalAlignment.Center,
        };
        Grid row = new() { ColumnDefinitions = { new ColumnDefinition(GridLength.Auto) { SharedSizeGroup = Labels }, new ColumnDefinition(GridLength.Star) } };
        // The field's row takes what height the row is given past its notes, so a list a page fills with fills it.
        row.RowDefinitions.Add(new RowDefinition(GridLength.Star));
        if (label is { IsEmpty: false })
        {
            row.Children.Add(name);
            Label(field, name);
        }
        Grid.SetColumn(field, 1);
        row.Children.Add(field);
        foreach (TextBlock note in notes)
        {
            row.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            note.Margin = new Thickness(0, Gaps.Tight, 0, 0);
            Grid.SetColumn(note, 1);
            Grid.SetRow(note, row.RowDefinitions.Count - 1);
            row.Children.Add(note);
        }
        return row;
    }

    /// <summary>Has a row's label name its field to a screen reader, and each part of a field of several that takes a value
    /// (a check box before the number it turns on, a drop-down beside its button), but one labelled or named already.</summary>
    public static void Label(Control field, TextBlock name)
    {
        Control whole = field is BrowseRow browse ? browse.Field : field;
        foreach (Control part in field.GetLogicalDescendants().OfType<Control>().Where(TakesValue).Prepend(whole))
        {
            if (AutomationProperties.GetLabeledBy(part) is null && (part == whole || AutomationProperties.GetName(part) is null or ""))
            {
                AutomationProperties.SetLabeledBy(part, name);
            }
        }
    }

    /// <summary>Whether a control takes a value it has no words of its own to say what of: a field, a drop-down, a bare box.</summary>
    public static bool TakesValue(Control control) => control is TextBox or NumericUpDown or ComboBox or CheckBox { Content: null };

    /// <summary>What a screen reader hears of a form's rows whose fields are words: each label, then its words.</summary>
    public static IEnumerable<string> Said(Panel form)
    {
        foreach (Grid row in form.Children.OfType<Grid>())
        {
            TextBlock? words = row.Children is not [TextBlock, { } field] ? null
                : field as TextBlock ?? ((field as StackPanel)?.Children.FirstOrDefault() as ScrollViewer)?.Content as TextBlock;
            if (words is not null)
            {
                yield return $"{((TextBlock)row.Children[0]).Text}: {words.Text?.Replace(TrimmedTip.PartBreak.ToString(), string.Empty, StringComparison.Ordinal)}";
            }
        }
    }

    /// <summary>A row of words to read where a form has a field (the source a comparison reads), laid out as a question's
    /// rows are (<see cref="Asked"/>): the words whole, wrapping to the room and breaking a long address or name between its
    /// parts (a host at its dots) where they must, there to select and copy, their label at their first line, heard as the label, then the words; a
    /// <paramref name="look"/> (a style class: strong for what is new, muted for what was) gives them a look of their own, and notes stand under them.</summary>
    public static Grid Read(Words label, Words words, [IdentifierOf(typeof(StyleClasses))] string? look = null, params IReadOnlyList<TextBlock> notes)
    {
        SelectableWords value = new(breaksAtParts: true) { [ShownWords.TextProperty] = words, TextWrapping = TextWrapping.Wrap };
        if (look is not null)
        {
            value.Classes.Add(look);
        }
        Grid row = Of(label, value, notes, out TextBlock name, top: false);
        name.VerticalAlignment = VerticalAlignment.Top;
        return row;
    }

    /// <summary>The room between a question's rows, closer than a form's: they are read together, as one answer to what it
    /// is about.</summary>
    public const double AskedBetween = Gaps.Tight;

    /// <summary>A question's rows of what it is about (the servers a sign-in goes to, what a deleted feed's packages come
    /// to, a migration and its database), laid out one way: <see cref="Read"/> rows, <see cref="AskedBetween"/> apart in one
    /// form, whose labels share their column. UiRulesTests fails a question's rows of words made otherwise.</summary>
    public static StackPanel Asked(params IEnumerable<AskedRow> rows)
    {
        StackPanel form = new() { Spacing = AskedBetween };
        Scope(form);
        foreach (AskedRow row in rows)
        {
            form.Children.Add(row.Whole is { } whole ? Long(row, whole) : Read(row.Label, row.Words, row.Look));
        }
        return form;
    }

    /// <summary>The most height a list's lines take once all show; past it they scroll.</summary>
    private const double WholeHeight = 320;

    /// <summary>A row of a long list: its first lines, and under them the button that shows every one, in their place.</summary>
    private static Grid Long(AskedRow row, Words whole)
    {
        SelectableWords value = new(breaksAtParts: true) { [ShownWords.TextProperty] = row.Words, TextWrapping = TextWrapping.Wrap };
        Button all = new() { [ShownWords.ContentProperty] = SharedWords.ShowAllLines(row.Lines), HorizontalAlignment = HorizontalAlignment.Left };
        all.Click += (_, _) =>
        {
            value[ShownWords.TextProperty] = whole;
            value.Focus();
            all.IsVisible = false;
        };
        Grid made = Of(row.Label, new StackPanel { Spacing = Gaps.Tight, Children = { new ScrollViewer { Content = value, MaxHeight = WholeHeight }, all } }, [], out TextBlock name, top: false);
        name.VerticalAlignment = VerticalAlignment.Top;
        return made;
    }

    /// <summary>A field's note, under it in its row: muted, at the caption's size, wrapping as every wrapping words do, or
    /// for a path (<paramref name="path"/>) or words naming one, on one line, the path cut short by its folders.</summary>
    public static TextBlock Note(Words? words = null, bool path = false)
    {
        TextBlock note = path ? new TextBlock() : new WrappingWords();
        note.Classes.AddRange([StyleClasses.Muted, StyleClasses.Caption]);
        if (path)
        {
            note.TextTrimming = PathTrimming.InWords(note);
        }
        note[ShownWords.TextProperty] = words;
        return note;
    }
}
