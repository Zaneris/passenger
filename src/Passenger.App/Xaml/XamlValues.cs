using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Passenger.App.LiveTree;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Xaml;

/// <summary>One value a XAML element sets itself: its property, its value as written, where it comes from (empty for a plain
/// value of its own), and where its file writes it (<see cref="Offset"/>; -1 where it is written nowhere one goes to).</summary>
public sealed record XamlValue(string Property, string Value, Words From)
{
    public int Offset { get; init; } = -1;
}

/// <summary>What the XAML element at the caret sets itself, as its XAML says it, in the Properties window: the property list
/// every list of properties is (<see cref="PropertyList{T}"/>), only read here: titled with the element's type and name and,
/// once, the link to where the file writes it; a row says where its value comes from only where that is more than its own
/// text, and under them stands where they are changed and where the rest show.</summary>
public sealed class XamlValues : Panel
{
    private readonly PropertyList<XamlValue> list;
    private readonly Button place = new() { Classes = { StyleClasses.Link }, VerticalAlignment = VerticalAlignment.Center, IsVisible = false };
    private string? file;
    private (int Offset, int Line) at;

    /// <param name="goTo">Puts the caret at a place of the file shown, by its offset.</param>
    public XamlValues(Action<int> goTo)
    {
        list = new PropertyList<XamlValue>(new ListBox(), v => v.Property, _ => false, _ => 0, value => new PropertyActs
        {
            Value = value.Value,
            GoToSource = value.Offset < 0 ? null : () => goTo(value.Offset),
        });
        list.Below(new WrappingWords
        {
            [ShownWords.TextProperty] = XamlWords.FromElsewhere,
            Classes = { StyleClasses.Muted, StyleClasses.Caption },
            Margin = new Thickness(Gaps.Normal, Gaps.Small),
        });
        ReusedRows.Use(list.List, () =>
        {
            PropertyRow grid = new() { Columns = list.Columns };
            return grid.Showing<XamlValue>(value =>
            {
                grid.Label.Text = value.Property;
                grid.Value.Text = value.Value;
                grid.ShowSource(value.From);
                grid.SplitFor(editor: false);
            });
        });
        // Beside the element's name, ahead of what fills its line.
        list.Top.Children.Insert(1, place);
        place.Click += (_, _) => goTo(at.Offset);
        Children.Add(list);
    }

    /// <summary>The link to where the file writes the element, beside its name.</summary>
    public Button Place => place;

    /// <summary>The values shown, as the filter leaves them.</summary>
    public ObservableCollection<XamlValue> Rows => list.Rows;

    /// <summary>The list the values show in, with its filter and menu.</summary>
    public PropertyList<XamlValue> List => list;

    /// <summary>The element whose values show, and each value as its row shows it; none while none does.</summary>
    public (string? Element, IReadOnlyList<XamlValue> Values) Shown { get; private set; } = (null, []);

    /// <summary>Shows what an element of a file sets itself, written at an offset on a line of it (from 1), or nothing (null).</summary>
    public void Show(string? element, IReadOnlyList<XamlValue> values, string? path = null, (int Offset, int Line) at = default)
    {
        if (Shown.Element == element && Shown.Values.SequenceEqual(values) && file == path && this.at == at)
        {
            return;
        }
        Shown = (element, values);
        (file, this.at) = (path, at);
        PropertyPlace? written = path is null || at.Line <= 0 ? null : PropertyPlace.Of(path, at.Line, () => { });
        place.IsVisible = written is not null;
        place[ShownWords.ContentProperty] = written?.Shown is { } shown ? Words.Verbatim(shown) : null;
        place[ShownWords.TipProperty] = written is null ? null : LiveTreeWords.GoTo(written.Whole);
        list.Title(element);
        list.Show(values, (_, _) => false, element is not null && values.Count == 0 ? XamlWords.SetsNothing : null);
    }
}
