using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.App.Vcs;

/// <summary>A change's lines on the side a line is read from and on the side it is mapped to.</summary>
public readonly record struct LinesAcross(int FromStart, int FromCount, int ToStart, int ToCount);

/// <summary>What a diff and a merge share around their panes: where a line of one pane stands on another, the panes kept
/// level as one scrolls, the keys that step between differences, the bar and titles over the panes, and the strips between
/// them that a drag moves.</summary>
public static class DiffLines
{
    /// <summary>The least width a drag leaves a pane: room for its line numbers and a few words.</summary>
    public const double LeastPane = 120;

    /// <summary>Puts what stands between two panes (a strip of changes) in its column of <paramref name="panes"/>, under the
    /// titles' row, over a divider as wide as it: a drag on it anywhere that takes no press of its own moves the panes
    /// either side, each kept to <see cref="LeastPane"/>, its own width as it was. The divider, for a pane that stands
    /// alone to hide.</summary>
    public static Control Divide(Grid panes, Control between, int column)
    {
        HairlineDivider divider = HairlineDivider.Under(GridResizeDirection.Columns);
        Grid.SetColumn(divider, column);
        Grid.SetRowSpan(divider, 2);
        Grid.SetColumn(between, column);
        Grid.SetRow(between, 1);
        panes.Children.Add(divider);
        panes.Children.Add(between);
        panes.ColumnDefinitions[column - 1].MinWidth = LeastPane;
        panes.ColumnDefinitions[column + 1].MinWidth = LeastPane;
        return divider;
    }

    /// <summary>Where a line (fractional, from zero) stands on the other side, through the changes above it, given in
    /// order as <paramref name="count"/> spans. Where lines only the other side has come in right at it, it stands after
    /// them, or <paramref name="before"/> them.</summary>
    public static double Map(double line, int count, Func<int, LinesAcross> span, bool before = false)
    {
        double delta = 0;
        for (int i = 0; i < count; i++)
        {
            LinesAcross s = span(i);
            if (line < s.FromStart || (before && line == s.FromStart))
            {
                break;
            }
            if (line < s.FromStart + s.FromCount)
            {
                return s.ToStart + ((line - s.FromStart) * s.ToCount / s.FromCount);
            }
            delta = s.ToStart + s.ToCount - (s.FromStart + s.FromCount);
        }
        return line + delta;
    }

    /// <summary>The line at the top of a pane, fractional, from zero.</summary>
    public static double Top(CodeEditor pane) => Whole(pane.LineAtHeight(pane.ScrollOffset.Y));

    /// <summary>A line a height came to, at the line itself where only the division left it a hair short.</summary>
    private static double Whole(double line) => Math.Round(line, 6);

    /// <summary>How far down a pane scrolls beside <paramref name="others"/>, each with where a line of it stands here
    /// (before what only this one has): to where every one has shown its last line, so a short pane takes a long one to
    /// its end and none past it.</summary>
    public static double Lowest(CodeEditor pane, params ReadOnlySpan<(CodeEditor Pane, Func<double, double> Here)> others)
    {
        double lowest = pane.LastAtFoot;
        foreach ((CodeEditor other, Func<double, double> here) in others)
        {
            if (other.LastAtFoot is > 0 and double foot)
            {
                // At least a row, as at its top each pane stands at its own.
                lowest = Math.Max(lowest, Math.Max(pane.LineHeight, pane.HeightOf(here(Whole(other.LineAtHeight(foot))))));
            }
        }
        return lowest;
    }

    /// <summary>Scrolls a pane so that a line (fractional) stands at its top, across as far as another pane is.</summary>
    public static void ScrollTo(CodeEditor pane, double line, CodeEditor across) =>
        pane.ScrollTo(new Vector(across.ScrollOffset.X, pane.HeightOf(line)));

    /// <summary>Brings the first words a change's lines differ by into view across, the panes together as they follow one
    /// another: the first marked in any pane (<see cref="CodeEditor.InlineChanges"/>), nearest the change's top, then its
    /// left; with none marked, where the first of its lines that differ part. Nothing moves where they are in sight.</summary>
    public static void BringAcross(IReadOnlyList<(CodeEditor Pane, int Start, int Count)> sides)
    {
        (CodeEditor Pane, TextRange Word, int Down, int Across)? first = null;
        foreach ((CodeEditor pane, int start, int count) in sides)
        {
            if (count > 0 && FirstMarked(pane, start, count) is { } word && pane.Document.Snapshot.GetPosition(word.Start) is var at
                && (first is not { } best || (at.Line - start, at.Column).CompareTo((best.Down, best.Across)) < 0))
            {
                first = (pane, word, at.Line - start, at.Column);
            }
        }
        if ((first ?? FirstParted(sides)) is not { } found)
        {
            return;
        }
        // Each pane scrolls as far as its own line there runs, so none is held back from the place the others go to.
        foreach ((CodeEditor pane, int start, int count) in sides)
        {
            if (found.Down < count && start + found.Down < pane.Document.Snapshot.LineCount)
            {
                pane.ReachAcross(start + found.Down);
            }
        }
        found.Pane.BringAcross(found.Word);
    }

    private static TextRange? FirstMarked(CodeEditor pane, int start, int count)
    {
        TextSnapshot text = pane.Document.Snapshot;
        if (start >= text.LineCount)
        {
            return null;
        }
        int from = text.GetLineStart(start);
        int to = start + count < text.LineCount ? text.GetLineStart(start + count) : text.Length;
        foreach (InlineChange change in pane.InlineChanges)
        {
            if (change.Range.Length > 0 && change.Range.Start >= from && change.Range.Start < to)
            {
                return change.Range;
            }
        }
        return null;
    }

    /// <summary>Where the first pair of a change's lines that differ part, in the pane whose line runs on from there.</summary>
    private static (CodeEditor Pane, TextRange Word, int Down, int Across)? FirstParted(IReadOnlyList<(CodeEditor Pane, int Start, int Count)> sides)
    {
        (CodeEditor one, int first, int ones) = sides[0];
        (CodeEditor other, int second, int others) = sides[^1];
        for (int down = 0; down < Math.Min(ones, others) && first + down < one.Document.Snapshot.LineCount && second + down < other.Document.Snapshot.LineCount; down++)
        {
            string here = one.Document.Snapshot.GetLineText(first + down);
            string there = other.Document.Snapshot.GetLineText(second + down);
            int alike = here.AsSpan().CommonPrefixLength(there);
            if (alike < Math.Max(here.Length, there.Length))
            {
                (CodeEditor pane, int line) = alike < there.Length ? (other, second + down) : (one, first + down);
                return (pane, new TextRange(pane.Document.Snapshot.GetLineStart(line) + alike, 1), down, alike);
            }
        }
        return null;
    }

    /// <summary>Where a change's lines stand in a pane's view: its first line's top and its last's bottom, a wrapped line
    /// as tall as its rows.</summary>
    public static (double Top, double Bottom) Span(CodeEditor pane, int start, int count)
    {
        double scrolled = pane.ScrollOffset.Y;
        return (pane.HeightOf(start) - scrolled, pane.HeightOf(start + count) - scrolled);
    }

    /// <summary>The pane the others are levelled with as <paramref name="from"/> tells of a scroll: itself, leading from
    /// then on, where it was scrolled; the one leading already where only its rows moved under it (wraps landed, a new
    /// width), so rows landing in one pane never pull the others.</summary>
    public static CodeEditor Leads(ref CodeEditor leader, CodeEditor from) => from.RowsMoved ? leader : leader = from;

    /// <summary>Soft-Wrap in a diff's or a merge's Settings menu, ticked while its panes wrap, with the action's keys.</summary>
    public static MenuItem SoftWrapItem(bool on, Action<bool> turn) =>
        ListMenus.Toggle(ActionTitles.SoftWrap, on, turn, action: AppActions.SoftWrap);

    /// <summary>A diff's or a merge's Settings button, the action's own (<see cref="AppActions.DiffSettings"/>), which opens
    /// its menu under it.</summary>
    public static Button SettingsButton(Action show) => ToolButtons.Of(AppActions.DiffSettings, IconKeys.Settings, VcsWords.DiffSettingsTip, _ => show());

    /// <summary>A Settings button's menu of <paramref name="items"/>, opening under the button's right end.</summary>
    public static ContextMenu SettingsMenu(IEnumerable<Control> items) => new() { ItemsSource = items.ToArray(), Placement = PlacementMode.BottomEdgeAlignedRight };

    /// <summary>Next Difference's keys: F7, and F8 too off the Mac, as Rider's Visual Studio keymap binds them; Previous
    /// Difference's are each with Shift held.</summary>
    private static readonly Key[] StepKeys = OperatingSystem.IsMacOS() ? [Key.F7] : [Key.F7, Key.F8];

    /// <summary>Next Difference (1) or Previous Difference (-1) for a key, 0 for any other (<see cref="StepKeys"/>).</summary>
    public static int Step(KeyEventArgs e) =>
        StepKeys.Contains(e.Key) && e.KeyModifiers is KeyModifiers.None or KeyModifiers.Shift
            ? (e.KeyModifiers == KeyModifiers.Shift ? -1 : 1)
            : 0;

    /// <summary>The keys of a step (1 Next Difference, -1 Previous Difference) in words, as its button's tip names them.</summary>
    private static Words StepKeysShown(int step) =>
        KeyWords.Either(StepKeys.Select(key => new Keystroke(key, step < 0 ? KeyModifiers.Shift : KeyModifiers.None)));

    /// <summary>The bar over the panes: <paramref name="tools"/> first, then Previous and Next Difference, the file's
    /// name, <paramref name="status"/> and <paramref name="lines"/>, with <paramref name="end"/> at its right.</summary>
    public static Border Bar(Words name, Action<int> step, TextBlock status, IEnumerable<Control> tools, Control? end = null, LinesText? lines = null)
    {
        // In a narrow diff the count, then the file's name, give way, ending in an ellipsis, before the arrows and Settings.
        ShrinkingRow start = new()
        {
            Spacing = Gaps.Hair,
            Margin = new Thickness(Gaps.Small, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        start.Children.AddRange(tools);
        start.Children.Add(ToolButtons.Of(IconKeys.ArrowUp, ActionTips.Named(VcsWords.PreviousDifference, StepKeysShown(-1)), () => step(-1)));
        start.Children.Add(ToolButtons.Of(IconKeys.ArrowDown, ActionTips.Named(VcsWords.NextDifference, StepKeysShown(1)), () => step(1)));
        start.Children.Add(new TextBlock { Classes = { StyleClasses.Strong }, [ShownWords.TextProperty] = name, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Gaps.Normal, 0, 0, 0) });
        status.VerticalAlignment = VerticalAlignment.Center;
        status.Margin = new Thickness(Gaps.Wide, 0);
        status.TextTrimming = TextTrimming.CharacterEllipsis;
        status.Classes.Add(StyleClasses.Muted);
        start.Children.Add(status);
        if (lines is not null)
        {
            // At the bar's own text size, as near the count as the count is to the name.
            lines.Classes.Remove(StyleClasses.Caption);
            lines.Margin = default;
            start.Children.Add(lines);
        }
        DockPanel row = new();
        if (end is not null)
        {
            DockPanel.SetDock(end, Dock.Right);
            end.Margin = new Thickness(0, 0, Gaps.Small, 0);
            end.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(end);
        }
        row.Children.Add(start);
        return ToolBars.OverEditor(row);
    }

    /// <summary>The bar where a diff has none to step through: the file's name alone.</summary>
    public static Border Bar(Words name) => ToolBars.OverEditor(new TextBlock
    {
        Classes = { StyleClasses.Strong },
        [ShownWords.TextProperty] = name,
        VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(Gaps.Wide, 0),
        TextTrimming = TextTrimming.CharacterEllipsis,
    });

    /// <summary>What a pane shows, over it in its column, ending in an ellipsis where it has no room, which the pane is named
    /// by to a screen reader.</summary>
    public static Control Title(Words text, int column, CodeEditor pane)
    {
        ShownWords.SetName(pane, text);
        TextBlock label = new() { Classes = { StyleClasses.Caption }, [ShownWords.TextProperty] = text, Margin = new Thickness(Gaps.Wide, Gaps.Tight), TextTrimming = TextTrimming.CharacterEllipsis };
        label.Classes.Add(StyleClasses.Muted);
        Grid.SetColumn(label, column);
        return label;
    }
}
