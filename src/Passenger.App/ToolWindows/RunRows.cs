using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.ToolWindows;

/// <summary>What a row's state mark says of what it stands for: no mark, running, running but unhealthy, between states
/// (paused, starting, stopping), failed, or stopped.</summary>
public enum RunState
{
    None,
    Running,
    Unhealthy,
    Between,
    Failed,
    Stopped,
}

/// <summary>An address a row offers: its words, and where a click opens the browser (null: words alone, as a port not
/// reachable now is).</summary>
public sealed record RunLink(string Words, Uri? Target, string? Tip = null);

/// <summary>A row of a list of what runs (the Containers window's projects, services and containers, the Aspire window's
/// resources): its depth, a chevron when rows go under it, its state's mark, its name with muted words after it, and at its
/// right its health's tag, its addresses and muted words of its own. A heading is its words in bold, its count at its right.
/// Each part's words are said in the language in force, a name as verbatim words.</summary>
public sealed record RunRow(int Depth, Words Label)
{
    public bool Heading { get; init; }

    public bool Expands { get; init; }

    public bool Expanded { get; init; }

    public RunState State { get; init; }

    public Words? StateTip { get; init; }

    /// <summary>A health check's state (healthy, unhealthy, starting, degraded), shown as its tag.</summary>
    public string? Health { get; init; }

    public IReadOnlyList<RunLink> Links { get; init; } = [];

    /// <summary>Muted words after the name: an image, a resource's type.</summary>
    public Words? Detail { get; init; }

    /// <summary>Muted words at the row's right: a project's status, a heading's count.</summary>
    public Words? Trailing { get; init; }

    public Words? Tip { get; init; }
}

/// <summary>A row of a list of what runs as the list holds it, kept by its key while the list is read again (a resource's
/// health streaming in, an engine's event): the same item, so its control, a press under way on it and the list's choice of
/// it stay, told what it stands for now.</summary>
public sealed class RunItem<T>(string key, T data) : System.ComponentModel.INotifyPropertyChanged
    where T : class
{
    public string Key { get; } = key;

    /// <summary>What it stands for as last read.</summary>
    public T Data { get; private set; } = data;

    /// <summary>What it stands for changed (<see cref="Data"/>): the row made once that shows it shows it anew in place.</summary>
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

    /// <summary>What it stands for read again: its control drawn anew only when that differs from what it drew (an AppHost's
    /// update keeps each resource it did not change, whose row then costs nothing).</summary>
    internal void Take(T data)
    {
        if (EqualityComparer<T>.Default.Equals(Data, data))
        {
            return;
        }
        Data = data;
        PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(Data)));
    }

    public override string ToString() => Key;
}

/// <summary>The one way the Containers and Aspire windows list what runs and draw its rows, so both lists read alike and a
/// click on either survives the list being read again.</summary>
public static class RunRows
{
    /// <summary>Makes a list's items the rows given, by their keys: a row whose key it lists keeps its item (its control,
    /// a press on it, its choice) and is told what it stands for now; the others are put in or taken out where they stand.
    /// Never the list made anew, whose controls a click's press and release would straddle, the click then lost.</summary>
    public static void Put<T>(ObservableCollection<RunItem<T>> items, IReadOnlyList<(string Key, T Data)> rows)
        where T : class
    {
        HashSet<string> keys = rows.Select(row => row.Key).ToHashSet(StringComparer.Ordinal);
        for (int i = items.Count - 1; i >= 0; i--)
        {
            if (!keys.Contains(items[i].Key))
            {
                items.RemoveAt(i);
            }
        }
        for (int i = 0; i < rows.Count; i++)
        {
            (string key, T data) = rows[i];
            if (i < items.Count && items[i].Key == key)
            {
                items[i].Take(data);
                continue;
            }
            int at = -1;
            for (int j = i + 1; j < items.Count; j++)
            {
                if (items[j].Key == key)
                {
                    at = j;
                    break;
                }
            }
            if (at >= 0)
            {
                items.Move(at, i);
                items[i].Take(data);
            }
            else
            {
                items.Insert(i, new RunItem<T>(key, data));
            }
        }
        while (items.Count > rows.Count)
        {
            items.RemoveAt(items.Count - 1);
        }
    }

    /// <summary>A list's rows: each a <see cref="RunRowView"/> made once with its container, showing the item it is handed
    /// as <paramref name="draw"/> draws it and anew in place as the item changes; <paramref name="toggle"/> runs on a
    /// chevron's press and <paramref name="browse"/> on a link's click, each link named <paramref name="linkName"/>.</summary>
    public static void Use<T>(ListBox list, Func<T, RunRow> draw, Action<T> toggle, Action<Uri> browse, string linkName)
        where T : class =>
        ReusedRows.Use(list, () =>
        {
            RunRowView? view = null;
            view = new RunRowView(() =>
            {
                if (view?.DataContext is RunItem<T> item)
                {
                    toggle(item.Data);
                }
            }, browse, linkName);
            return view.Showing<RunItem<T>>(item => view.Show(draw(item.Data)));
        });

    /// <summary>A list of such rows opens and closes a row by a double click, and takes a tree's keys (<see cref="TreeKeys"/>),
    /// with what else its rows do (<paramref name="acts"/>).</summary>
    public static void Toggles<T>(TreeList list, Action<T> toggle, ListActs? acts = null)
        where T : class, ITreeRow
    {
        TreeKeys.Attach<RunItem<T>>(list, item => item.Data, item => toggle(item.Data), acts: acts);
    }

    /// <summary>The state mark's shape, so a state reads without its colour: running a dot, unhealthy a warning's triangle,
    /// between states a half-filled ring, failed a cross, stopped an empty ring.</summary>
    public static string ShapeOf(RunState state) => state switch
    {
        RunState.Running => IconKeys.TestRunning,
        RunState.Unhealthy => IconKeys.Problems,
        RunState.Between => IconKeys.TestAll,
        RunState.Failed => IconKeys.TestFailed,
        _ => IconKeys.TestNotRun,
    };

    /// <summary>The state mark's colour: running green, unhealthy or failed red, between states amber, the rest muted.</summary>
    public static string Colour(RunState state) => state switch
    {
        RunState.Running => TokenKeys.Test_Passed,
        RunState.Unhealthy or RunState.Failed => TokenKeys.Error,
        RunState.Between => TokenKeys.Warning,
        _ => TokenKeys.TextMuted,
    };

    internal static TextBlock Said(Words text, bool muted, Dock? dock)
    {
        TextBlock words = new() { [ShownWords.TextProperty] = text, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        if (muted)
        {
            words.Classes.Add(StyleClasses.Muted);
        }
        if (dock is { } side)
        {
            DockPanel.SetDock(words, side);
        }
        return words;
    }
}

/// <summary>A row of a list of what runs drawn (<see cref="RunRows"/>): indented by its depth, a chevron when rows go under
/// it, its state's mark, its name and muted words after it, and at its right its health's tag, its addresses (links to the
/// browser, else words) and muted words of its own. Shown again in place, each part changed only where what it shows
/// changed, so a press on a link or the chevron is not taken from under the pointer by a read that changed nothing of it.</summary>
public sealed class RunRowView : DockPanel
{
    private readonly Action<Uri> browse;
    private readonly string linkName;
    private readonly RowExpander chevron;
    private readonly RowIcon dot = RowIcon.Glyph(IconKeys.TestRunning);
    // Where the row is narrower than its parts at its right, they give way from the last, their words ending in an ellipsis.
    private readonly ShrinkingRow right = new() { Spacing = Gaps.Small, VerticalAlignment = VerticalAlignment.Center, [TextBlock.TextTrimmingProperty] = TextTrimming.CharacterEllipsis };
    private readonly ShrinkingRow links = new() { Spacing = Gaps.Small, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock trailing = RunRows.Said(Words.Verbatim(string.Empty), muted: true, dock: null);
    private readonly TextBlock name = RunRows.Said(Words.Verbatim(string.Empty), muted: false, dock: Dock.Left);
    private readonly TextBlock detail = RunRows.Said(Words.Verbatim(string.Empty), muted: true, dock: null);
    private Control? healthTag;
    private string? tagged;
    private RunRow? shown;

    public RunRowView(Action toggle, Action<Uri> browse, string linkName)
    {
        this.browse = browse;
        this.linkName = linkName;
        Height = ListRow.Height;
        chevron = new RowExpander(toggle);
        chevron.Chevron.Name = "rowChevron";
        SetDock(chevron, Dock.Left);
        dot.Margin = new Thickness(0, 0, Gaps.Normal, 0);
        dot.VerticalAlignment = VerticalAlignment.Center;
        SetDock(dot, Dock.Left);
        SetDock(right, Dock.Right);
        right.Children.Add(links);
        right.Children.Add(trailing);
        detail.Margin = new Thickness(Gaps.Normal, 0, 0, 0);
        detail.Classes.Add(StyleClasses.Caption);
        Children.Add(chevron);
        Children.Add(dot);
        Children.Add(right);
        Children.Add(name);
        Children.Add(detail);
    }

    /// <summary>What the row shows now.</summary>
    public RunRow? Shown => shown;

    /// <summary>Its state's mark, shaped and coloured by the state (<see cref="RunRows.ShapeOf"/>, <see cref="RunRows.Colour"/>).</summary>
    public RowIcon StateMark => dot;

    /// <summary>Shows a row, changing only the parts that differ from what it shows.</summary>
    public void Show(RunRow row)
    {
        RunRow? was = shown;
        shown = row;
        Margin = ListRow.Indent(row.Depth);
        chevron.Expands = row.Expands;
        chevron.IsOpen = row.Expanded;
        dot.IsVisible = !row.Heading && row.State != RunState.None;
        if (was is null || was.State != row.State)
        {
            dot.DataKey = RunRows.ShapeOf(row.State);
            dot.ForegroundKey = RunRows.Colour(row.State);
        }
        ShownWords.Set(dot, ToolTip.TipProperty, row.StateTip);
        ShownWords.Set(dot, AutomationProperties.NameProperty, row.StateTip);
        string? health = row.Heading ? null : row.Health;
        if (health != tagged)
        {
            tagged = health;
            if (healthTag is not null)
            {
                right.Children.Remove(healthTag);
            }
            healthTag = health is null ? null : HealthStates.Tag(health);
            if (healthTag is not null)
            {
                right.Children.Insert(0, healthTag);
            }
        }
        IReadOnlyList<RunLink> offered = row.Heading ? [] : row.Links;
        if (was is null || !offered.SequenceEqual(was.Heading ? [] : was.Links))
        {
            links.Children.Clear();
            foreach (RunLink link in offered)
            {
                links.Children.Add(Link(link));
            }
        }
        links.IsVisible = links.Children.Count > 0;
        ShownWords.Set(trailing, TextBlock.TextProperty, row.Trailing ?? Words.Verbatim(string.Empty));
        trailing.IsVisible = row.Trailing is not null;
        ShownWords.Set(name, TextBlock.TextProperty, row.Label);
        name.Classes.Set(StyleClasses.Strong, row.Heading);
        name.MaxWidth = row.Heading ? double.PositiveInfinity : 260;
        ShownWords.Set(detail, TextBlock.TextProperty, row.Detail ?? Words.Verbatim(string.Empty));
        detail.IsVisible = !row.Heading && row.Detail is { IsEmpty: false };
        ShownWords.Set(this, ToolTip.TipProperty, row.Heading ? null : row.Tip ?? row.Label);
    }

    private Control Link(RunLink link)
    {
        if (link.Target is not { } target)
        {
            return RunRows.Said(Words.Verbatim(link.Words), muted: true, dock: null);
        }
        Button open = new() { Classes = { StyleClasses.Link }, [ShownWords.ContentProperty] = Words.Verbatim(link.Words), VerticalAlignment = VerticalAlignment.Center, Name = linkName };
        ShownWords.Set(open, ToolTip.TipProperty, Words.Verbatim(link.Tip ?? target.ToString()));
        open.Click += (_, _) => browse(target);
        return open;
    }
}
