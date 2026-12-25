using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.ToolWindows;

/// <summary>A Details tab's page: headings over framed tables of names and what each is, every table's names in one
/// column as wide as the widest of any so the values line up down the page, and in their place a word of why there is
/// nothing to show (being read, a failure). Shown again with nothing it shows changed, its tables stay as they are, so a
/// click on a link in them lands however often what they show is read again.</summary>
public class DetailsTables : DockPanel
{
    private readonly StackPanel sections = new() { Margin = new Thickness(Gaps.Normal, 0, Gaps.Normal, Gaps.Normal) };
    private readonly EmptyState said = new();

    /// <summary>The tables a <see cref="Show"/> is making, and what they show in words; null outside one.</summary>
    private List<Control>? making;
    private System.Text.StringBuilder? words;

    /// <summary>What the tables shown show, in words; null while none are.</summary>
    private string? shownWords;

    /// <summary>The widest a name may be: the column of names takes at most its share of a narrow page, so the values keep
    /// room to be read rather than wrapping a letter or two to a line.</summary>
    private double namesMost = NamesMost;

    private const double NamesMost = 260;

    public DetailsTables()
    {
        Grid.SetIsSharedSizeScope(sections, true);
        Children.Add(new Panel { Children = { new ScrollViewer { Content = sections }, said } });
        said.IsVisible = false;
    }

    /// <summary>What is said in the tables' place, or empty while tables (or nothing) are shown.</summary>
    public string Said => said.IsVisible ? said.Text ?? string.Empty : string.Empty;

    /// <summary>Takes the tables away and says why in their place; null says nothing.</summary>
    public void Say(Words? why)
    {
        sections.Children.Clear();
        shownWords = null;
        said.Say(why);
        said.IsVisible = why is not null;
    }

    /// <summary>Shows the tables <paramref name="fill"/> makes by its <see cref="Section"/>s in place of those shown, unless
    /// they show what those show, which then stay (a link's press under way kept).</summary>
    public void Show(Action fill)
    {
        making = [];
        words = new System.Text.StringBuilder();
        try
        {
            fill();
            said.IsVisible = false;
            string now = words.ToString();
            if (now != shownWords)
            {
                sections.Children.Clear();
                foreach (Control made in making)
                {
                    sections.Children.Add(made);
                }
                shownWords = now;
            }
        }
        finally
        {
            making = null;
            words = null;
        }
    }

    /// <summary>A heading over a framed table of names and what each is, the names in the page's one column of names.</summary>
    public void Section(Words title, IReadOnlyList<(Words Name, Control Value)> rows)
    {
        words?.Append(title.Shown).Append('\u0001');
        TextBlock heading = Heading(title);
        Grid table = new()
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Auto) { SharedSizeGroup = "DetailsNames" }, new ColumnDefinition(GridLength.Star) },
            Margin = new Thickness(Gaps.Normal, 0),
        };
        for (int i = 0; i < rows.Count; i++)
        {
            table.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            TextBlock name = new()
            {
                [ShownWords.TextProperty] = rows[i].Name, [ShownWords.TipProperty] = rows[i].Name, Classes = { StyleClasses.Muted }, MaxWidth = namesMost, MinHeight = ListRow.Height, Margin = new Thickness(0, 0, Gaps.Group, 0),
                TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Top, Padding = new Thickness(0, Gaps.Tight),
                [Grid.RowProperty] = i,
            };
            Control value = rows[i].Value;
            words?.Append(rows[i].Name.Shown).Append('\u0002').Append(Described(value)).Append('\u0003');
            value[Grid.RowProperty] = i;
            value[Grid.ColumnProperty] = 1;
            table.Children.Add(name);
            table.Children.Add(value);
        }
        Add(heading, new Border { Classes = { StyleClasses.Framed }, Padding = new Thickness(0, Gaps.Hair), Child = table });
    }

    /// <summary>A heading over a framed part read whole across the page rather than by its names (an exception's stack
    /// trace), set in as a table's values are.</summary>
    public void Block(Words title, Control body)
    {
        words?.Append(title.Shown).Append('\u0001').Append(Described(body)).Append('\u0003');
        body.Margin = new Thickness(Gaps.Normal, Gaps.Tight);
        Add(Heading(title), new Border { Classes = { StyleClasses.Framed }, Child = body });
    }

    private static TextBlock Heading(Words title) => new() { Classes = { StyleClasses.PaneTitle }, [ShownWords.TextProperty] = title, Margin = new Thickness(0, Gaps.Wide, 0, Gaps.Tight) };

    private void Add(TextBlock heading, Border framed)
    {
        if (making is { } made)
        {
            made.Add(heading);
            made.Add(framed);
        }
        else
        {
            sections.Children.Add(heading);
            sections.Children.Add(framed);
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        // A table's page's margins and frame (34) and a name's own margin (16) aside, the names take at most two fifths.
        double most = double.IsInfinity(availableSize.Width) ? NamesMost : Math.Clamp((availableSize.Width - 34) * 0.4 - 16, 48, NamesMost);
        if (most != namesMost)
        {
            namesMost = most;
            // The names are each framed table's first column.
            foreach (TextBlock name in sections.Children.OfType<Border>().Select(b => b.Child).OfType<Grid>()
                .SelectMany(table => table.Children.OfType<TextBlock>()).Where(t => Grid.GetColumn(t) == 0))
            {
                name.MaxWidth = most;
            }
        }
        return base.MeasureOverride(availableSize);
    }

    /// <summary>What a value shows in words: its texts, a link's words and its tip.</summary>
    private static string Described(Control value) => string.Join('\u0004', value.GetLogicalDescendants().Prepend((ILogical)value)
        .SelectMany(part => (string?[])[part switch { TextBlock text => text.Text, ContentControl { Content: string content } => content, _ => null },
            part is Control shown ? ToolTip.GetTip(shown) as string : null, (part as Control)?.Name])
        .OfType<string>());

    /// <summary>A value to read and copy, wrapped rather than cut, a long name at its parts where it
    /// <paramref name="breaksAtParts"/>; a program's words in the editor's font.</summary>
    public static SelectableWords Words(Words text, bool code = false, string? brush = null, bool breaksAtParts = false)
    {
        SelectableWords words = new(breaksAtParts)
        {
            [ShownWords.TextProperty] = text, TextWrapping = TextWrapping.Wrap, MinHeight = ListRow.Height, Padding = new Thickness(0, Gaps.Tight), VerticalAlignment = VerticalAlignment.Top,
        };
        if (code)
        {
            words.Classes.Add(StyleClasses.Code);
        }
        if (brush is not null)
        {
            words.Bind(TextBlock.ForegroundProperty, words.GetResourceObservable(brush));
        }
        return words;
    }

    /// <summary>A value that opens something (an address in the browser, a file in the editor), as a named link, wrapping as
    /// every value does rather than cut.</summary>
    public static Button Link(Words words, Words tip, Action open, string name)
    {
        Button link = new()
        {
            Classes = { StyleClasses.Link }, Content = new WrappingWords { [ShownWords.TextProperty] = words }, [ShownWords.NameProperty] = words, [ShownWords.TipProperty] = tip,
            Name = name, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, MinHeight = ListRow.Height,
        };
        link.Click += (_, _) => open();
        return link;
    }

    /// <summary>A state in words beside its health's tag, as the lists show it.</summary>
    public static Control State(Words state, string? health)
    {
        StackPanel shown = new() { Orientation = Orientation.Horizontal, Spacing = Gaps.Normal, MinHeight = ListRow.Height };
        shown.Children.Add(new TextBlock { [ShownWords.TextProperty] = state, VerticalAlignment = VerticalAlignment.Center });
        if (health is not null)
        {
            shown.Children.Add(HealthStates.Tag(health));
        }
        return shown;
    }
}
