using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.LiveTree;

/// <summary>A property's row as every property list draws it, the Live Visual Tree's, a Godot scene's, a form's and a XAML
/// element's: its name in the first column (<see cref="Named"/>), its value in the code font in the second (<see cref="Value"/>),
/// which a box typed in (<see cref="Box"/>) or a cell's own editor takes the place of while it edits, and where the value
/// comes from, said one way in every list (<see cref="ShowSource"/>), under both or, in a list wide enough, in a third column
/// beside them. The columns are its list's (<see cref="Columns"/>): the name's as wide as the list's names need, a name wider
/// than it can be laid across the row whole, its value on the line under from where the name's words start; before they are
/// fitted, the name the larger part beside a value's words, the value beside an editor.</summary>
public sealed class PropertyRow : Grid
{
    private static readonly GridLength NameByWords = new(11, GridUnitType.Star);
    private static readonly GridLength ByWords = new(9, GridUnitType.Star);
    private static readonly GridLength NameByEditor = new(8, GridUnitType.Star);
    private static readonly GridLength ByEditor = new(12, GridUnitType.Star);

    private readonly List<Control> values = [];
    private readonly List<Control> under = [];
    private readonly TextBlock apart = new() { Classes = { StyleClasses.Muted, StyleClasses.Caption }, Text = "·", Margin = new Thickness(Gaps.Tight, 0), VerticalAlignment = VerticalAlignment.Center, IsVisible = false };
    private readonly Button place = new() { Classes = { StyleClasses.Link, StyleClasses.Caption }, VerticalAlignment = VerticalAlignment.Center, IsVisible = false };
    private readonly DockPanel sourceLine;
    private PropertyColumns? columns;
    private Action? goTo;
    private bool editor;

    public PropertyRow()
    {
        ColumnDefinitions = [new ColumnDefinition(NameByWords), new ColumnDefinition(ByWords), new ColumnDefinition(0, GridUnitType.Pixel)];
        RowDefinitions = new RowDefinitions("Auto,Auto,Auto");
        Margin = Edges;
        Named.Children.Add(Label);
        Children.Add(Named);
        InValue(Value);
        InValue(Box);
        place.Click += (_, _) => goTo?.Invoke();
        DockPanel.SetDock(place, Dock.Right);
        DockPanel.SetDock(apart, Dock.Right);
        // As wide as what it says, the link after the words; in a column too narrow the words give way, the link staying whole.
        sourceLine = new DockPanel { HorizontalAlignment = HorizontalAlignment.Left, Children = { place, apart, Source } };
        Under(sourceLine);
    }

    /// <summary>What every row stands in from its list's edges and the rows beside it.</summary>
    public static Thickness Edges { get; } = new(Gaps.Normal, Gaps.Hair);

    /// <summary>The name's place: its words, after whatever stands before them (a breakpoint's dot, docked left).</summary>
    public DockPanel Named { get; } = new() { Margin = new Thickness(0, 0, Gaps.Normal, 0) };

    /// <summary>The property's name.</summary>
    public TextBlock Label { get; } = new() { TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };

    /// <summary>The value's words.</summary>
    public TextBlock Value { get; } = new() { Classes = { StyleClasses.Code }, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };

    /// <summary>The box the value is typed over in, hidden until it is.</summary>
    public TextBox Box { get; } = new ValueField { IsVisible = false };

    /// <summary>Where the value comes from, muted under the name and value.</summary>
    public TextBlock Source { get; } = new() { Classes = { StyleClasses.Muted, StyleClasses.Caption }, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };

    /// <summary>The link after <see cref="Source"/> to where the value is set, while it shows one.</summary>
    public Button? Place => place.IsVisible ? place : null;

    /// <summary>Says where the value comes from, one way in every list: its words, muted, and where it is set at a place the IDE
    /// goes to, that place after them as a link there (<paramref name="at"/>), or the words themselves the link where they
    /// name the place (<see cref="PropertyPlace.Shown"/> null); null words say nothing, and empty words take no line.</summary>
    public void ShowSource(Words? from, PropertyPlace? at = null)
    {
        bool named = at is { Shown: null };
        bool said = from is { IsEmpty: false };
        Source[ShownWords.TextProperty] = named ? null : from;
        Source.IsVisible = said && !named;
        goTo = at?.Go;
        place.IsVisible = from is not null && at is not null && (said || !named);
        apart.IsVisible = place.IsVisible && Source.IsVisible;
        place[ShownWords.ContentProperty] = named ? from : at?.Shown is { } shown ? Words.Verbatim(shown) : null;
        place[ShownWords.TipProperty] = at is null ? null : LiveTreeWords.GoTo(at.Whole);
    }

    /// <summary>The list's columns, which every row of it lays out by, given as the row is made.</summary>
    public PropertyColumns? Columns
    {
        get => columns;
        init
        {
            columns = value;
            if (value is not null)
            {
                value.Changed += Lay;
            }
        }
    }

    /// <summary>What stands before the name in its column: its indent and what is docked before its words.</summary>
    public double Before => Named.Margin.Left + Named.Children.Where(c => c != Label && c.IsVisible)
        .Sum(c => (double.IsNaN(c.Width) ? 0 : c.Width) + c.Margin.Left + c.Margin.Right);

    /// <summary>Whether the name is wider than its list's column, its value laid on the line under it.</summary>
    public bool Stacked { get; private set; }

    /// <summary>Lays the row out for its name and value as shown now, its value a cell's own editor or its words.</summary>
    public void SplitFor(bool editor)
    {
        this.editor = editor;
        Lay();
    }

    /// <summary>Puts a control in the value's place (an editor of the value's own).</summary>
    public void InValue(Control control)
    {
        SetColumn(control, 1);
        SetRow(control, Stacked ? 1 : 0);
        values.Add(control);
        Children.Add(control);
    }

    /// <summary>Puts a control under the name and value, across both (a link to where the value is set, a note).</summary>
    public void Under(Control control)
    {
        under.Add(control);
        Children.Add(control);
        LayBelow(control);
    }

    private void Lay()
    {
        values.RemoveAll(c => !Children.Contains(c));
        under.RemoveAll(c => !Children.Contains(c));
        double before = Before;
        // Measured first, in the list's font as it is now, which may fit the column anew.
        double needs = columns?.Needs(Label.Text ?? string.Empty, before) ?? 0;
        double column = columns?.NameColumn ?? 0;
        Stacked = column > 0 && needs > column + 0.5;
        ColumnDefinitions[0].Width = Stacked ? new GridLength(before) : column > 0 ? new GridLength(column) : editor ? NameByEditor : NameByWords;
        ColumnDefinitions[1].Width = column > 0 ? new GridLength(1, GridUnitType.Star) : editor ? ByEditor : ByWords;
        // Under its name, a value of no words takes no line.
        Value.MaxHeight = Stacked && string.IsNullOrEmpty(Value.Text) ? 0 : double.PositiveInfinity;
        ColumnDefinitions[2].Width = new GridLength(columns?.SourceColumn ?? 0);
        // Under the name's words, past its indent and what stands before them.
        sourceLine.Margin = new Thickness(Beside ? Gaps.Normal : before, 0, 0, 0);
        SetColumnSpan(Named, Stacked ? 3 : 1);
        foreach (Control value in values)
        {
            SetRow(value, Stacked ? 1 : 0);
        }
        foreach (Control below in under)
        {
            LayBelow(below);
        }
    }

    /// <summary>Whether where the value comes from stands beside it, its list wide enough (<see cref="PropertyColumns.SourceColumn"/>).</summary>
    public bool Beside => columns is { SourceColumn: > 0 };

    /// <summary>Lays what goes under the name and value in its place: where the value comes from beside the value where the
    /// row has the room, else under both, as a note always is.</summary>
    private void LayBelow(Control below)
    {
        bool aside = below == sourceLine && Beside;
        SetRow(below, (Stacked ? 1 : 0) + (aside ? 0 : 1));
        SetColumn(below, aside ? 2 : 0);
        SetColumnSpan(below, aside ? 1 : 3);
    }
}

/// <summary>Where a property's value is set, as its row links to it: the place shown (a file's name and line; null where the
/// row's words name it), the place whole (its path), and what goes there.</summary>
public sealed record PropertyPlace(string? Shown, string Whole, Action Go)
{
    /// <summary>A file's line as a row links to it, the line from 1 (none for the file alone).</summary>
    public static PropertyPlace Of(string file, int line, Action go) => line > 0
        ? new(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{System.IO.Path.GetFileName(file)}:{line}"), string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{file}:{line}"), go)
        : new(System.IO.Path.GetFileName(file), file, go);

    /// <summary>A file's line the row's words already name, the words the link.</summary>
    public static PropertyPlace Named(string file, int line, Action go) => new(null, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{file}:{line}"), go);
}
