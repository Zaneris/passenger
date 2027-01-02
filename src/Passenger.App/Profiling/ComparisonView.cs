using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Passenger.App.Tables;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Profiler;

namespace Passenger.App.Profiling;

/// <summary>Two recordings compared, the earlier one before and the later after: a line saying which is which, how each was
/// built and how long it ran, and each method's own time or share in both with how much it changed, the biggest change
/// first; where the page is wide enough, its time with what it calls too. It opens on times where both programs ran to
/// their own end, else on shares.</summary>
public sealed class ComparisonView : DockPanel
{
    private const string NumberColumn = "92";

    /// <summary>The page's width from which the times with what a method calls stand beside its own.</summary>
    private const double WideFrom = 1000;

    private readonly TextBlock summary;
    private readonly Segments<bool> measures = new();
    private readonly CellGrid narrow;
    private readonly CellGrid wide;
    private readonly DockPanel narrowTable;
    private readonly DockPanel wideTable;
    private bool ownAlone;

    public ComparisonView()
    {
        summary = new WrappingWords { Margin = new Thickness(Gaps.Wide, Gaps.Normal), VerticalAlignment = VerticalAlignment.Center };
        measures.Add(false, ProfilingWords.TimeInLineColumn, "ProfilerCompareTime");
        measures.Add(true, ProfilingWords.ShareColumn, "ProfilerCompareShare");
        measures.Margin = new Thickness(0, 0, Gaps.Wide, 0);
        measures.Chosen += (_, _) => List();
        DockPanel head = new() { [DockProperty] = Dock.Top };
        DockPanel.SetDock(measures, Dock.Right);
        head.Children.Add(measures);
        head.Children.Add(summary);
        (narrow, narrowTable) = Made(whole: false);
        (wide, wideTable) = Made(whole: true);
        Children.Add(head);
        Children.Add(new Panel { Children = { narrowTable, wideTable } });
        Fit();
    }

    /// <summary>A method's row opened: its source.</summary>
    public event EventHandler<HotSpot>? MethodOpened;

    public RunComparison? Comparison { get; private set; }

    /// <summary>Whether shares of each recording are shown, rather than times.</summary>
    public bool ByShare => measures.Choice;

    /// <summary>The line saying what is compared, once something is.</summary>
    public Words? Said { get; private set; }

    /// <summary>The methods as listed.</summary>
    public IReadOnlyList<MethodChange> Rows => (Grid.Table as ListedTable<MethodChange>)?.Items ?? [];

    /// <summary>The table shown, for a person's keys and clicks.</summary>
    public CellGrid Grid => wideTable.IsVisible ? wide : narrow;

    public Segments<bool> Measures => measures;

    /// <summary>Whether the person's own methods alone are listed, where either recording holds any.</summary>
    public bool OwnAlone
    {
        get => ownAlone;
        set
        {
            if (ownAlone != value)
            {
                ownAlone = value;
                List();
            }
        }
    }

    /// <summary>Shows two recordings compared, each by its name and what it was built as.</summary>
    public void Show(RunComparison comparison, Words before, Words after)
    {
        Comparison = comparison;
        measures.Choice = !comparison.ByTime;
        Said = ProfilingWords.RunsCompared(before, Durations.Words(comparison.Before.Duration), after, Durations.Words(comparison.After.Duration),
            comparison.BuiltApart ? "apart" : "alike", comparison.ByTime ? "whole" : "part");
        ShownWords.Set(summary, TextBlock.TextProperty, Said);
        foreach (CellGrid grid in (CellGrid[])[narrow, wide])
        {
            ShownWords.Set(grid, AutomationProperties.NameProperty, ProfilingWords.RunsComparedNamed(before, after));
        }
        List();
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (e.WidthChanged)
        {
            Fit();
        }
    }

    /// <summary>Shows the table the page's width has room for, the keys staying in it.</summary>
    private void Fit()
    {
        bool heldKeys = Grid.IsKeyboardFocusWithin;
        wideTable.IsVisible = Bounds.Width >= WideFrom;
        narrowTable.IsVisible = !wideTable.IsVisible;
        if (heldKeys)
        {
            Grid.Focus();
        }
    }

    private void List()
    {
        if (Comparison is not { } shown)
        {
            return;
        }
        IReadOnlyList<MethodChange> rows = shown.Changes(ownAlone && shown.HoldsOwn, ByShare);
        narrow.Table = Listed(shown, rows, whole: false);
        wide.Table = Listed(shown, rows, whole: true);
    }

    private (CellGrid Grid, DockPanel Table) Made(bool whole)
    {
        Words[] titled = [ProfilingWords.MethodColumn, ProfilingWords.BeforeColumn, ProfilingWords.AfterColumn, ProfilingWords.ChangeColumn, ProfilingWords.ChangePercentColumn,
            .. whole ? (Words[])[ProfilingWords.BeforeInAllColumn, ProfilingWords.AfterInAllColumn] : []];
        ColumnTitles titles = ColumnTitles.Of(string.Join(',', titled.Select((_, column) => column == 0 ? "*" : NumberColumn)), titled, ColumnTitles.OverList, cell: 0, numbers: true);
        CellGrid grid = CellGrid.Under(titles.Fitting(_ => { }));
        grid.RowActed += (_, row) => OpenRow(row);
        grid.RowSourced += (_, row) => OpenRow(row);
        grid.RowMenu = () => grid.ChosenRows is [int row, ..] && row < Rows.Count
            ? [ListMenus.Source(() => OpenRow(row), Rows[row].Method.Called is null ? Refusals.NoCodeBehindRow : null)] : [];
        return (grid, new DockPanel { Children = { titles, grid } });
    }

    private void OpenRow(int row)
    {
        if (row < Rows.Count && Rows[row].Method is { Called: not null } method)
        {
            MethodOpened?.Invoke(this, method);
        }
    }

    private ListedTable<MethodChange> Listed(RunComparison shown, IReadOnlyList<MethodChange> rows, bool whole)
    {
        bool byShare = ByShare;
        string Said(Snapshot recording, int? samples) => samples is null ? Absent : Amount(RunComparison.Of(recording, samples, byShare), byShare);
        List<TableColumn<MethodChange>> columns =
        [
            ProfilerView.MethodNamed<MethodChange>(change => change.Method),
            new(ProfilingWords.BeforeColumn, change => Said(shown.Before, change.Before?.Self), Number: true),
            new(ProfilingWords.AfterColumn, change => Said(shown.After, change.After?.Self), Number: true),
            new(ProfilingWords.ChangeColumn, change => Signed(ChangeOf(change), value => byShare ? ProfilingWords.SharePoints(Numbers.Column(value, 1)).Shown : Amount(value, false, 1)), Number: true, Strong: change => !change.Noise),
            new(ProfilingWords.ChangePercentColumn, Percent, Number: true, Muted: change => change.RestsOnFew),
        ];
        if (whole)
        {
            columns.Add(new(ProfilingWords.BeforeInAllColumn, change => Said(shown.Before, change.Before?.Total), Number: true));
            columns.Add(new(ProfilingWords.AfterInAllColumn, change => Said(shown.After, change.After?.Total), Number: true));
        }
        return new ListedTable<MethodChange>(columns, rows, tip: Tip, key: change => (change.Method.Module, change.Method.NameSaid));

        double ChangeOf(MethodChange change) => RunComparison.Of(shown.After, change.After?.Self, byShare) - RunComparison.Of(shown.Before, change.Before?.Self, byShare);

        string Percent(MethodChange change) => change.Before is not { Self: > 0 } ? ProfilingWords.MethodNew.Shown : change.After is not { Self: > 0 } ? ProfilingWords.MethodGone.Shown
            : Signed(100 * ChangeOf(change) / RunComparison.Of(shown.Before, change.Before.Self, byShare), value => Numbers.Percent(value, 0).Shown);

        Words? Tip(MethodChange change) => change.Method.Called?.Whole is not { } named ? null : change.RestsOnFew ? Clauses.Then(named, ProfilingWords.RestsOnFew(RunComparison.Few)) : named;
    }

    /// <summary>What stands for a method in a recording that never caught it.</summary>
    internal const string Absent = "–";

    private static string Amount(double value, bool byShare, int places = 0) =>
        byShare ? Numbers.Percent(value, 1).Shown : ProfilingWords.Milliseconds(Numbers.Column(value, places == 0 || Math.Abs(value) >= 10 ? 0 : places)).Shown;

    /// <summary>A change with its sign, more or less, and none for no change.</summary>
    private static string Signed(double change, Func<double, string> said) => change > 0 ? $"+{said(change)}" : change < 0 ? $"−{said(-change)}" : said(0);
}
