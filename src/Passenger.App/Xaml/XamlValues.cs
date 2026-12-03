using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Passenger.App.LiveTree;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Xaml;

/// <summary>One value a XAML element sets itself: its property, its value as written, and where it comes from.</summary>
public sealed record XamlValue(string Property, string Value, Words From);

/// <summary>What the XAML element at the caret sets itself, as its XAML says it, in the Properties window: its type and name
/// over a property row for each value (<see cref="PropertyRow"/>), and under them where the rest of its values show.</summary>
public sealed class XamlValues : DockPanel
{
    private readonly TextBlock heading = new() { Classes = { StyleClasses.PaneTitle }, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(Gaps.Normal, Gaps.Small, Gaps.Normal, Gaps.Tight) };
    private readonly ListBox list = new() { Classes = { StyleClasses.Tree } };
    private readonly EmptyState placeholder = new(XamlWords.SetsNothing);
    private readonly PropertyColumns columns;

    public XamlValues()
    {
        SetDock(heading, Dock.Top);
        Children.Add(heading);
        TextBlock elsewhere = new WrappingWords
        {
            [ShownWords.TextProperty] = XamlWords.FromElsewhere,
            [DockProperty] = Dock.Bottom,
            Classes = { StyleClasses.Muted, StyleClasses.Caption },
            Margin = new Thickness(Gaps.Normal, Gaps.Small),
        };
        Children.Add(elsewhere);
        columns = new PropertyColumns(list);
        list.ItemsSource = Rows;
        ReusedRows.Use(list, Row);
        Children.Add(new Panel { Children = { list, placeholder } });
        this.Bind(BackgroundProperty, this.GetResourceObservable(TokenKeys.Panel));
    }

    public ObservableCollection<XamlValue> Rows { get; } = [];

    /// <summary>The element whose values show, and each value as its row shows it; none while none does.</summary>
    public (string? Element, IReadOnlyList<XamlValue> Values) Shown { get; private set; } = (null, []);

    /// <summary>Shows what an element sets itself, or nothing (null).</summary>
    public void Show(string? element, IReadOnlyList<XamlValue> values)
    {
        if (Shown.Element == element && Shown.Values.SequenceEqual(values))
        {
            return;
        }
        Shown = (element, values);
        heading.Text = element;
        columns.Fit(values.Select(v => (v.Property, 0.0)));
        Rows.Clear();
        foreach (XamlValue value in values)
        {
            Rows.Add(value);
        }
        placeholder.IsVisible = element is not null && values.Count == 0;
    }

    /// <summary>A value's row: its property, its value's words and where it comes from.</summary>
    private Control Row()
    {
        PropertyRow grid = new() { Columns = columns };
        return grid.Showing<XamlValue>(value =>
        {
            grid.Label.Text = value.Property;
            grid.Value.Text = value.Value;
            ToolTip.SetTip(grid.Value, value.Value);
            grid.Source[ShownWords.TextProperty] = value.From;
            grid.SplitFor(editor: false);
        });
    }
}
