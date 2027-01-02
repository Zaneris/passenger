using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>A table whose rows are edited in place (a request's headers, a run's services, a configuration's projects),
/// one look in every dialog: framed on the list's ground, its column titles over its rows, each row ruled under it
/// and marked under the pointer (<see cref="Ruled"/>), and where it has no rows a muted line saying why in their place
/// (<see cref="SayInstead"/>). No row is chosen: the keys go to its fields and buttons, one after another.
/// <see cref="Changed"/> is raised for each edit a person makes, never for rows the code sets (<see cref="Setting"/>), a
/// row's text box heard through <see cref="TypedText.Hear"/>, a row taken out by its × (<see cref="Remover"/>), and one added
/// by the button under it, where it has one (<see cref="Adder"/>).</summary>
public abstract class EditableTable : Border
{
    private readonly ColumnTitles titles;
    private readonly TextBlock said = new WrappingWords { Classes = { StyleClasses.Muted }, Margin = new Thickness(Gaps.Normal, Gaps.Small), IsVisible = false };

    /// <param name="columns">The rows' column widths, as their grid has them.</param>
    /// <param name="titled">The columns' titles in order, empty for none.</param>
    /// <param name="scrolls">Whether its rows scroll inside it, for a table given a height of its own.</param>
    protected EditableTable(string columns, IReadOnlyList<Words> titled, bool scrolls = false)
    {
        Classes.Add(StyleClasses.Framed);
        ClipToBounds = true;
        titles = ColumnTitles.Of(columns, titled);
        StackPanel body = new() { Children = { Table, said } };
        Child = new DockPanel { Children = { titles, scrolls ? new ScrollViewer { Content = body } : body } };
    }

    /// <summary>Styled as the Border it is, so Border.framed frames it.</summary>
    protected override Type StyleKeyOverride => typeof(Border);

    /// <summary>A row was edited: typed in, chosen, turned on or off, added, removed or moved.</summary>
    public event EventHandler? Changed;

    /// <summary>What it says in place of rows, or empty while it says nothing.</summary>
    public string Said => said.IsVisible ? said.Text ?? string.Empty : string.Empty;

    /// <summary>The rows' views, in their order.</summary>
    protected StackPanel Table { get; } = new();

    /// <summary>Whether the code is setting rows, which raises no <see cref="Changed"/>.</summary>
    protected bool IsSetting { get; private set; }

    /// <summary>Says why there are no rows, in their place; null says nothing.</summary>
    protected void SayInstead(Words? why)
    {
        ShownWords.Set(said, TextBlock.TextProperty, why);
        said.IsVisible = why is not null;
    }

    /// <summary>Sets rows, or changes one, as the code does: none of it raises <see cref="Changed"/>.</summary>
    protected void Setting(Action set)
    {
        bool was = IsSetting;
        IsSetting = true;
        try
        {
            set();
        }
        finally
        {
            IsSetting = was;
        }
    }

    /// <summary>Raises <see cref="Changed"/> for a person's edit, never while the code sets rows.</summary>
    protected void Tell()
    {
        if (!IsSetting)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>A row of the cells given, in the titles' columns, ruled under it; its × says the row's words as its help, so a
    /// screen reader tells one row's from the next's, or why it is greyed, while it is.</summary>
    protected Border Ruled(params Control[] cells)
    {
        if (cells.OfType<TextBlock>().FirstOrDefault() is { } named)
        {
            foreach (Button remove in cells.OfType<Button>().Where(b => b is not ToggleButton && ToolButtons.WhyGreyed(b) is null))
            {
                remove[!AutomationProperties.HelpTextProperty] = named[!TextBlock.TextProperty];
            }
        }
        Border row = titles.Ruled(cells);
        row.Classes.Add(StyleClasses.EditedRow);
        return row;
    }

    /// <summary>A row of something a file names (a feed, a registry), as tall as every row a person checks: its cells, a lock
    /// where credentials are held for it (<paramref name="held"/> its tip), and the buttons that edit it and take it out, greyed
    /// saying why where <paramref name="refused"/>.</summary>
    protected Border Kept(Words? held, Words? refused, (Words Tip, Action Run) edit, (Words Tip, Action Run) takeOut, params Control[] cells)
    {
        Control locked = new Panel();
        if (held is not null)
        {
            PathIcon icon = new() { Name = "Held", Classes = { StyleClasses.Small }, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            icon.Bind(PathIcon.DataProperty, icon.GetResourceObservable(IconKeys.Lock));
            ShownWords.Set(icon, ToolTip.TipProperty, held);
            locked = icon;
        }
        Button change = ToolButtons.Of(IconKeys.Edit, edit.Tip, edit.Run);
        Button remove = ToolButtons.Of(IconKeys.Clear, takeOut.Tip, takeOut.Run);
        ToolButtons.Grey(change, refused);
        ToolButtons.Grey(remove, refused);
        Border row = Ruled([.. cells, locked, change, remove]);
        ((Grid)row.Child!).Height = ListRow.Height;
        return row;
    }

    /// <summary>Takes a row's view out, the keys its × had going to the row now in its place, or the last.</summary>
    protected void TakeOut(Control view)
    {
        bool keyed = view.IsKeyboardFocusWithin;
        int at = Table.Children.IndexOf(view);
        Table.Children.Remove(view);
        if (keyed && Table.Children.Count > 0)
        {
            Table.Children[Math.Min(at, Table.Children.Count - 1)].GetVisualDescendants().OfType<Button>().LastOrDefault(b => b.Focusable && b.IsEffectivelyEnabled)?.Focus(NavigationMethod.Tab);
        }
    }

    /// <summary>The button of words under such a table that adds a row, or opens the menu of those that may be: a plus sign and
    /// what it adds.</summary>
    public static Button Adder(Words words, Action add)
    {
        PathIcon plus = new();
        plus.Bind(PathIcon.DataProperty, plus.GetResourceObservable(IconKeys.Add));
        Button button = new()
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            Content = new ShrinkingRow { Spacing = Gaps.Small, Children = { plus, new TextBlock { [ShownWords.TextProperty] = words } } },
        };
        button.Click += (_, _) => add();
        return button;
    }

    /// <summary>A row's × that takes it out, as every table edited in place has one: a glyph's button, its tip and name
    /// saying what it does, which the keys reach as they reach the row's fields.</summary>
    protected static Button Remover(Words tip)
    {
        Button remove = ToolButtons.Glyph(IconKeys.Close, tip);
        remove.Focusable = true;
        remove.VerticalAlignment = VerticalAlignment.Center;
        return remove;
    }
}
