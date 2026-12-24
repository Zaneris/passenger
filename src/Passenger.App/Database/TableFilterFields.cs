using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Passenger.Editor;

namespace Passenger.App.Database;

/// <summary>The table filter's two ways of entering a condition share one space. The simple filter's value takes
/// what's left after its two choices, so switching modes leaves the buttons in place.</summary>
internal sealed class TableFilterFields : Panel, IOwnKeys
{
    public TextBox Sql { get; } = SearchBox.InPopup(DatabaseWords.FilterCondition, DatabaseWords.FilterCondition);
    private readonly DockPanel simple = new() { HorizontalSpacing = Gaps.Tight };

    /// <summary>The columns offered in the SQL field; null where the kind takes no SQL.</summary>
    private Popup? offered;

    public TableFilterFields(ToolDropDown column, ToolDropDown comparison, TextBox value, DatabaseKind kind, Func<IReadOnlyList<DatabaseColumn>> columns)
    {
        column.Width = comparison.Width = ToolDropDown.Least;
        simple.Children.Add(column);
        simple.Children.Add(comparison);
        simple.Children.Add(value);
        Children.Add(simple);
        ShrinkingRow.SetLeast(this, column.Width + comparison.Width + 2 * simple.HorizontalSpacing + SearchBox.InBar.Least);
        if (kind.Engine.SpeaksSql)
        {
            Sql.Name = "DatabaseFilterSql";
            Children.Add(Sql);
            CompleteColumns(Sql, kind, columns);
        }
    }

    public void ShowSql(bool show)
    {
        simple.IsVisible = !show;
        Sql.IsVisible = show;
    }

    /// <summary>Completion's keys list the columns here, where the IDE's own would ask an editor, and Escape closes them.</summary>
    public bool TakesKey(KeyEventArgs e) => Sql.IsKeyboardFocusWithin && (AppActions.Presses(AppActions.Complete, e) || offered is { IsOpen: true } && e.Key == Key.Escape);

    protected override Size MeasureOverride(Size availableSize)
    {
        double width = Math.Min(availableSize.Width, PopupFrame.Medium);
        return base.MeasureOverride(availableSize.WithWidth(width)).WithWidth(width);
    }

    /// <summary>The table's own columns were read for its grid, so typing never reads the server's catalog.</summary>
    private void CompleteColumns(TextBox field, DatabaseKind kind, Func<IReadOnlyList<DatabaseColumn>> columns)
    {
        ListBox list = new RowList
        {
            Name = "DatabaseFilterColumns", Classes = { StyleClasses.Tree }, MaxHeight = ListRow.Height * 8,
            [ShownWords.NameProperty] = DatabaseWords.ColumnsGroup,
        };
        Popup popup = offered = new()
        {
            PlacementTarget = field, Placement = PlacementMode.BottomEdgeAlignedLeft,
            Child = new Border { Classes = { StyleClasses.Popup }, Child = list, Width = PopupFrame.Narrow },
        };
        Children.Add(popup);
        int start = 0;
        TypedText.Hear(field, () => Offer(false));
        field.LostFocus += (_, _) => popup.IsOpen = false;
        field.PropertyChanged += (_, change) =>
        {
            if (change.Property == TextBox.CaretIndexProperty)
            {
                popup.IsOpen = false;
            }
        };
        field.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (AppActions.Presses(AppActions.Complete, e))
            {
                Offer(true);
                e.Handled = true;
            }
            else if (popup.IsOpen && (e.Key == Key.Escape || ListKeys.Move(list, e)))
            {
                popup.IsOpen = e.Key != Key.Escape;
                e.Handled = true;
            }
            else if (popup.IsOpen && e.Key is Key.Tab or Key.Enter && list.SelectedItem is string name)
            {
                Take(name);
                e.Handled = true;
            }
        }, RoutingStrategies.Tunnel);
        list.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
        {
            if (e.GetCurrentPoint(list).Properties.IsLeftButtonPressed && e.Source is Visual hit
                && hit.FindAncestorOfType<ListBoxItem>(includeSelf: true)?.Content is string name)
            {
                Take(name);
                e.Handled = true;
            }
        }, RoutingStrategies.Tunnel);

        void Offer(bool asked)
        {
            popup.IsOpen = false;
            if (!field.IsKeyboardFocusWithin || !field.IsEffectivelyVisible || field.SelectionStart != field.SelectionEnd)
            {
                return;
            }
            string before = (field.Text ?? string.Empty)[..field.CaretIndex];
            start = before.Length;
            if (SqlText.Tokens(before, kind) is [.., { Quoted: false } token] && token.End == before.Length && SqlNames.Starts(before[token.Start]))
            {
                start = token.Start;
            }
            string prefix = before[start..];
            if (!asked && prefix.Length == 0)
            {
                return;
            }
            string[] names = [.. columns().Select(c => c.Name).Where(n => n.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                && (asked || n.Length > prefix.Length))];
            if (names.Length > 0)
            {
                list.ItemsSource = names;
                list.SelectedIndex = 0;
                popup.IsOpen = true;
            }
        }

        void Take(string name)
        {
            popup.IsOpen = false;
            int end = field.CaretIndex;
            field.SelectionStart = start;
            field.SelectionEnd = end;
            field.SelectedText = SqlCompletions.Quoted(name, kind);
        }
    }
}
