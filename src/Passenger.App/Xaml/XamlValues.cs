using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Controls;
using Passenger.App.LiveTree;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Xaml;

/// <summary>One value a XAML element sets itself: its property, its value as written, where it comes from, and where its
/// file writes it (<see cref="Offset"/>, its <see cref="Line"/> from 1; -1 and 0 where it is written nowhere one goes to).</summary>
public sealed record XamlValue(string Property, string Value, Words From)
{
    public int Offset { get; init; } = -1;

    public int Line { get; init; }
}

/// <summary>What the XAML element at the caret sets itself, as its XAML says it, in the Properties window: the property list
/// every list of properties is (<see cref="PropertyList{T}"/>), titled with the element's type and name, each value's row
/// linking to where the file writes it, and under them where the rest of its values show.</summary>
public sealed class XamlValues : Panel
{
    private readonly PropertyList<XamlValue> list;
    private string? file;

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
                ToolTip.SetTip(grid.Value, value.Value);
                grid.ShowSource(value.From, file is null || value.Line <= 0 ? null : PropertyPlace.Of(file, value.Line, () => goTo(value.Offset)));
                grid.SplitFor(editor: false);
            });
        });
        Children.Add(list);
    }

    /// <summary>The values shown, as the filter leaves them.</summary>
    public ObservableCollection<XamlValue> Rows => list.Rows;

    /// <summary>The list the values show in, with its filter and menu.</summary>
    public PropertyList<XamlValue> List => list;

    /// <summary>The element whose values show, and each value as its row shows it; none while none does.</summary>
    public (string? Element, IReadOnlyList<XamlValue> Values) Shown { get; private set; } = (null, []);

    /// <summary>Shows what an element of a file sets itself, or nothing (null).</summary>
    public void Show(string? element, IReadOnlyList<XamlValue> values, string? path = null)
    {
        if (Shown.Element == element && Shown.Values.SequenceEqual(values) && file == path)
        {
            return;
        }
        Shown = (element, values);
        file = path;
        list.Title(element);
        list.Show(values, (_, _) => false, element is not null && values.Count == 0 ? XamlWords.SetsNothing : null);
    }
}
