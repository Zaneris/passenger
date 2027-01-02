using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Passenger.App.LiveTree;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;
using Passenger.Xaml.Features;

namespace Passenger.App.Xaml;

/// <summary>A property of a XAML element: its value as written (empty where the element sets none), where that comes from
/// (empty for a plain value of its own), and where its file writes it (<see cref="Offset"/>; -1 where it is written nowhere
/// one goes to).</summary>
public sealed record XamlValue(string Property, string Value, Words From)
{
    public int Offset { get; init; } = -1;

    /// <summary>Whether the element sets it.</summary>
    public bool IsSet { get; init; } = true;

    /// <summary>What the project's types say of it, which its editor goes by; null for one only read.</summary>
    public XamlElementProperty? Known { get; init; }

    /// <summary>Whether its row shows and edits as another's does; what a type says of a property never changes with it.</summary>
    public bool Alike(XamlValue other) => (Property, Value, From, Offset, IsSet, Known is null, Known?.IsElement) ==
        (other.Property, other.Value, other.From, other.Offset, other.IsSet, other.Known is null, other.Known?.IsElement);
}

/// <summary>The element of an open file whose properties are listed, held by its place as the file is edited.</summary>
public sealed record ListedElement(OpenDocument Document, Anchor Place, string Name)
{
    /// <summary>Whether it is the element of a file whose name stands at an offset now.</summary>
    public bool Is(OpenDocument document, string name, int offset) => document == Document && name == Name && offset == Place.Offset;
}

/// <summary>The properties of the XAML element at the caret in the Properties window, by the property list every list of
/// properties is (<see cref="PropertyList{T}"/>): those its XAML sets first, in the order written, then the others, which
/// Defaults hides. A value is typed, or chosen where its type offers what (<see cref="ValueEditors"/>), and is written into
/// the XAML by <see cref="Write"/>; one refused stays in its row with why under it. A markup extension's text is typed
/// alone, as a choice would throw it away by one press.</summary>
public sealed class XamlValues : Panel
{
    private readonly PropertyList<XamlValue> list;
    private readonly TypedRow<XamlValue, ListedElement> typed;
    private readonly Action<Control, Control> showPopup;
    private readonly Action closePopup;
    private readonly Button place = new() { Classes = { StyleClasses.Link }, VerticalAlignment = VerticalAlignment.Center, IsVisible = false };
    private readonly WrappingWords below = new() { Classes = { StyleClasses.Muted, StyleClasses.Caption }, Margin = new Thickness(Gaps.Normal, Gaps.Small) };
    private ListedElement? target;
    private (int Offset, int Line) at;
    private Words? whyNot;
    private Words? under;
    private bool typesRead;

    /// <summary>The properties of the element listed, in the order they are.</summary>
    private IReadOnlyList<string> order = [];

    /// <summary>The value refused last, of the element listed: its text stays in its row until it is changed or let go of.</summary>
    private (string Property, string Text, Words Why)? refused;

    /// <summary>What became of a value typed for a property the element has no more, said under the rows until another is.</summary>
    private Words? lost;

    /// <summary>The changes asked for, each begun once the one before has been written.</summary>
    private Task<Words?> writing = Task.FromResult<Words?>(null);
    private event Action? Refreshed;

    /// <param name="goTo">Puts the caret at a place of the file shown, by its offset.</param>
    /// <param name="showPopup">Shows a popup beside the control that opened it (the colour picker).</param>
    public XamlValues(Action<int> goTo, Action<Control, Control> showPopup, Action closePopup)
    {
        this.showPopup = showPopup;
        this.closePopup = closePopup;
        list = new PropertyList<XamlValue>(new ListBox(), v => v.Property, v => !v.IsSet, _ => 0, value => new PropertyActs
        {
            Value = value.Value,
            GoToSource = value.Offset < 0 ? null : () => goTo(value.Offset),
            Edit = WhyNotEdited(value) is null ? () => typed!.Open(value) : null,
            Reset = value.Known is null ? null : () => Ask(value.Property, null),
            WhyNotReset = WhyNotEdited(value) ?? (value.IsSet ? null : Refusals.PropertyAtDefault),
        }, steady: "HorizontalAlignment")
        {
            Open = () => typed?.Name,
            // From one element to the next the window stays as wide as it is, but for a longer name the page itself writes.
            Widens = v => v.IsSet,
            ShowsDefaults = true,
        };
        typed = new TypedRow<XamlValue, ListedElement>(list.List, v => v.Property, () => target, Refresh, TypedAsync) { LetGo = () => refused = null };
        list.Below(below);
        ReusedRows.Use(list.List, Row);
        // Beside the element's name, ahead of what fills its line.
        list.Top.Children.Insert(1, place);
        place.Click += (_, _) => goTo(at.Offset);
        Children.Add(list);
    }

    /// <summary>Writes a property of an element into its XAML, or takes it out (null): why it was refused, null once written.</summary>
    public required Func<ListedElement, string, string?, Task<Words?>> Write { get; init; }

    /// <summary>The link to where the file writes the element, beside its name.</summary>
    public Button Place => place;

    /// <summary>The properties listed, as the filter and the Defaults toggle leave them.</summary>
    public ObservableCollection<XamlValue> Rows => list.Rows;

    /// <summary>The list the values show in, with its filter and menu.</summary>
    public PropertyList<XamlValue> List => list;

    /// <summary>The element whose values show, and each value it sets as its row shows it; none while none does.</summary>
    public (string? Element, IReadOnlyList<XamlValue> Values) Shown { get; private set; } = (null, []);

    /// <summary>The element whose properties are listed; null while none are.</summary>
    public ListedElement? Target => target;

    /// <summary>The property whose value was refused last and why, while its row says so.</summary>
    public (string Property, Words Why)? Refused => refused is var (property, _, why) ? (property, why) : null;

    /// <summary>The row laid out for a property, for a test to drive its editors; null where it is out of sight.</summary>
    public PropertyRow? RowOf(string property)
    {
        if (Rows.FirstOrDefault(r => r.Property == property) is not { } row)
        {
            return null;
        }
        list.List.ScrollIntoView(row);
        list.List.UpdateLayout();
        return list.List.ContainerFromItem(row) is { } container ? Avalonia.VisualTree.VisualExtensions.FindDescendantOfType<PropertyRow>(container) : null;
    }

    /// <summary>What is typed in a row written now, as by a press elsewhere; null where nothing waits to be written.</summary>
    public Task<bool>? TakeTyped() => typed.Take();

    /// <summary>Shows the properties of an element, its name written at an offset on a line of its file (from 1), or nothing (null).</summary>
    /// <param name="of">Its file, and its name as written there.</param>
    /// <param name="why">Why none can be changed here (the file is read-only); null where they can.</param>
    /// <param name="note">What the list says under its rows; null for nothing.</param>
    public void Show(string? element, IReadOnlyList<XamlValue> values, (OpenDocument Document, string Name)? of = null, (int Offset, int Line) at = default, Words? why = null, Words? note = null)
    {
        // The same element's own target is kept, as what is typed in a row is typed for it.
        bool same = of is var (document, name) ? target?.Is(document, name, at.Offset) == true : target is null;
        if (!same)
        {
            typed.Lose();
            (refused, lost) = (null, null);
            if (target is { } left)
            {
                IdeErrors.Observe(LetGoAsync(left));
            }
            target = of is var (its, named) ? new ListedElement(its, its.Text.AnchorAt(at.Offset, AnchorGravity.Before), named) : null;
        }
        this.at = at;
        whyNot = why;
        Shown = (element, [.. values.Where(v => v.IsSet)]);
        PropertyPlace? written = of is null || at.Line <= 0 ? null : PropertyPlace.Of(of.Value.Document.Path, at.Line, () => { });
        place.IsVisible = written is not null;
        place[ShownWords.ContentProperty] = written?.Shown is { } shown ? Words.Verbatim(shown) : null;
        place[ShownWords.TipProperty] = written is null ? null : LiveTreeWords.GoTo(written.Whole);
        list.Title(element is null ? null : Words.Verbatim(element));
        under = why ?? note;
        values = same ? Standing(values) : values;
        order = [.. values.Select(v => v.Property)];
        // Read, its type says of every property it has; until then only what the page sets is listed, which a property left out may still be.
        typesRead = values.Any(v => v.Known is { Type.Length: > 0 });
        list.Show(values, (was, now) => was.Alike(now), element is not null && values.Count == 0 ? XamlWords.SetsNothing : null);
        SayBelow();
        Refreshed?.Invoke();
    }

    /// <summary>What the list says under its rows: what became of what was typed, else what its element's page or reading asks for.</summary>
    private void SayBelow()
    {
        Words? said = lost ?? under;
        below[ShownWords.TextProperty] = said;
        below.IsVisible = target is not null && said is not null;
    }

    /// <summary>Every row shows its value again, one let go of as it is by now.</summary>
    private void Refresh()
    {
        list.LetGo();
        Refreshed?.Invoke();
    }

    /// <summary>An element listed no more has its place let go of once what was typed or chosen for it is written.</summary>
    private async Task LetGoAsync(ListedElement left)
    {
        await (typed.Take() ?? Task.CompletedTask).Ended();
        await writing.Ended();
        left.Place.Remove();
    }

    /// <summary>The values in the order their rows stand in: one just set stays where the person set it until another element is
    /// chosen, and doesn't leap to the top from under them.</summary>
    private IReadOnlyList<XamlValue> Standing(IReadOnlyList<XamlValue> values)
    {
        Dictionary<string, int> stood = order.Index().ToDictionary(p => p.Item, p => p.Index, StringComparer.Ordinal);
        return [.. values.OrderBy(v => stood.GetValueOrDefault(v.Property, int.MaxValue))];
    }

    private Words? WhyNotEdited(XamlValue value) => whyNot ?? (value.Known is null or { IsElement: true } ? XamlDiagnosticWords.WrittenAsElement : null);

    private Control Row()
    {
        PropertyRow grid = new() { Columns = list.Columns };
        ValueEditors editors = new(grid, Ask, Pick, () => UiThread.Post(() => Refreshed?.Invoke()));
        typed.InBox(grid);
        // Why a value was refused is read whole, over as many lines as it takes.
        WrappingWords said = new() { Classes = { StyleClasses.Error, StyleClasses.Caption }, IsVisible = false };
        grid.Under(said);
        Refreshed += () =>
        {
            if (grid.DataContext is XamlValue shown)
            {
                Show(shown);
            }
        };
        return grid.Showing<XamlValue>(Show);

        void Show(XamlValue value)
        {
            (string text, Words? why) = refused is var (property, given, because) && property == value.Property ? (given, because) : (value.Value, null);
            bool opened = typed.Name == value.Property;
            grid.Label.Text = value.Property;
            grid.Label.Classes.Set(StyleClasses.Strong, value.IsSet);
            grid.Value.Text = text;
            grid.Value.Classes.Set(StyleClasses.Muted, !value.IsSet || WhyNotEdited(value) is not null);
            ShownWords.Set(grid.Label, ToolTip.TipProperty, value.Known is { Type.Length: > 0 } known ? Words.Verbatim(known.Type) : null);
            grid.ShowSource(why is null ? value.From : null);
            said.IsVisible = why is not null;
            said[ShownWords.TextProperty] = why;
            bool edited = editors.Show(opened || why is not null || WhyNotEdited(value) is not null ? null : Edited(value));
            typed.ShowBox(grid, value, text, opened);
            grid.Value.IsVisible = !opened && !edited;
            grid.SplitFor(editor: opened || edited);
        }
    }

    /// <summary>What a value is chosen from, for its editor; null where it is typed: a markup extension's, and one its type's
    /// own names leave out.</summary>
    private static EditedValue? Edited(XamlValue value)
    {
        if (value.Known is not { } known || value.IsSet && known.Set?.Kind != XamlValueKind.Local)
        {
            return null;
        }
        string text = value.Value.Trim();
        if (known.Choices is { } choices)
        {
            string? named = choices.FirstOrDefault(c => c.Equals(text, StringComparison.OrdinalIgnoreCase));
            return named is null && text.Length > 0 ? null : new EditedValue(value.Property, named ?? string.Empty) { Choices = choices };
        }
        return known.Flags is { } flags ? new EditedValue(value.Property, text) { Flags = flags }
            : known.IsColour && KnownColours.Parse(text) is { } colour
                ? new EditedValue(value.Property, text) { Argb = (uint)(colour.A << 24 | colour.R << 16 | colour.G << 8 | colour.B) } : null;
    }

    /// <summary>The colour picker over a colour's swatch: the one chosen written as the value before was, by its name or its hex.</summary>
    private void Pick(Control from, EditedValue value, uint argb)
    {
        Argb start = new((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);
        ColourPicker picker = new(start);
        ListedElement? whose = target;
        picker.Chosen += (_, chosen) =>
        {
            closePopup();
            if (chosen is { } taken && taken != start && whose is not null && whose == target)
            {
                Ask(value.Name, Colours.Written(new ColourUse(0, start, null, null, ColourForm.Text), taken, value.Text));
            }
        };
        showPopup(picker, from);
    }

    /// <summary>A value chosen, or put back to its default (null), written to the element listed.</summary>
    private void Ask(string property, string? text)
    {
        if (target is { } whose)
        {
            IdeErrors.Observe(WriteAsync(whose, property, text));
        }
    }

    /// <summary>A value typed written: refused, it stays in its row, whose field opens on it again where the keys still are.</summary>
    private async Task<bool> TypedAsync(ListedElement whose, XamlValue value, string text, bool entered)
    {
        if (whose == target && typesRead && !order.Contains(value.Property))
        {
            lost = XamlWords.NotWritten(text: Words.Verbatim(text), why: XamlDiagnosticWords.CannotResolveProperty(property: value.Property, type: whose.Name));
            SayBelow();
            return false;
        }
        lost = null;
        SayBelow();
        // A value the element doesn't set, entered as it stood, sets nothing.
        if (!value.IsSet && text == value.Value && refused?.Property != value.Property || await WriteAsync(whose, value.Property, text) is null)
        {
            return true;
        }
        if (entered && refused is not null && typed.Name is null && list.List.IsKeyboardFocusWithin && Rows.FirstOrDefault(r => r.Property == value.Property) is { } row)
        {
            typed.Open(row);
        }
        return false;
    }

    private Task<Words?> WriteAsync(ListedElement whose, string property, string? text)
    {
        writing = AfterAsync(writing);
        return writing;

        async Task<Words?> AfterAsync(Task<Words?> before)
        {
            await before.Ended();
            Words? why = await Write(whose, property, text);
            if (whose == target)
            {
                refused = why is null ? refused?.Property == property ? null : refused : (property, text ?? string.Empty, why);
                Refreshed?.Invoke();
            }
            return why;
        }
    }
}
