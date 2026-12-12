using Avalonia;
using Avalonia.Controls;
using Passenger.App.Settings;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Profiler;

namespace Passenger.App.Profiling;

/// <summary>A row of the Async page: an async method's runs, or what they awaited once opened, one deeper; what it awaited
/// in turn is made the first time it opens.</summary>
public sealed class AsyncRow(AsyncNode node, int depth) : Observable, ITreeRow
{
    private bool isExpanded;
    private IReadOnlyList<AsyncRow>? children;

    public AsyncNode Node { get; } = node;

    public int Depth { get; } = depth;

    /// <summary>What it is called in the table.</summary>
    public Words Name => NameOf(Node);

    public IReadOnlyList<AsyncRow> Children => children ??= [.. Node.Awaited.Select(n => new AsyncRow(n, Depth + 1))];

    public bool Expands => Node.AwaitsAny;

    public bool IsExpanded
    {
        get => isExpanded;
        set => Set(ref isExpanded, value);
    }

    /// <summary>What an operation, or what it awaited, is called: its method as its code names it (said so where its runs
    /// were left out), or what kind of thing it awaited.</summary>
    public static Words NameOf(AsyncNode node) => node.Method is not { } method
        ? node.Kind == AwaitedKind.Task ? ProfilingWords.AwaitedUnnamedTask : ProfilingWords.AwaitedNoTask
        : node.Kind == AwaitedKind.LeftOut ? ProfilingWords.AwaitedLeftOut(operation: method.Written ?? Words.Verbatim(method.Name))
        : method.Written ?? Words.Verbatim(method.Name);
}

/// <summary>The profiler window's Async page: the run's async operations from the runtime's task events, each method's
/// runs timed from its first await to its end, the longest first, with how much of that they ran and awaited; opened, what
/// they awaited in turn, each awaited method's own runs under it, so the slowest reads down to the await that made it slow.
/// Choosing a row marks its stretches on the timeline; opening a method goes to its code. Methods compiled as runtime
/// async give no task events, which the page says; a run begun with Profile async operations off offers to turn it on;
/// a long recording read past its room says what it left out to keep the longest (<see cref="AsyncCut"/>).</summary>
public sealed class AsyncView : DockPanel
{
    private const double NumberWidth = 92;

    /// <summary>How deep the page opens the longest operation's chain of awaits as it fills.</summary>
    private const int DeepestOpened = 12;

    private readonly TextBlock summary;
    private readonly TextBlock leftOut;
    private readonly TreeRows<AsyncRow> rows = [];
    private readonly TreeList table;
    private readonly EmptyState placeholder;
    private readonly BandOverTable shown;

    public AsyncView()
    {
        summary = MutedText.CaptionWrapped(Words.Verbatim(string.Empty));
        summary.Margin = new Thickness(Gaps.Wide, Gaps.Small, Gaps.Wide, Gaps.Hair);
        TextBlock unlisted = MutedText.CaptionWrapped(ProfilingWords.AsyncNotListed);
        unlisted.Margin = new Thickness(Gaps.Wide, 0, Gaps.Wide, Gaps.Small);
        leftOut = MutedText.CaptionWrapped(Words.Verbatim(string.Empty));
        leftOut.Margin = unlisted.Margin;
        ColumnTitles titles = ColumnTitles.OfNumbers((ProfilingWords.AsyncOperationColumn, 0), (ProfilingWords.LongestColumn, NumberWidth), (ProfilingWords.AsyncInAllColumn, NumberWidth),
            (ProfilingWords.RunsColumn, NumberWidth), (ProfilingWords.RunningColumn, NumberWidth), (ProfilingWords.AwaitingColumn, NumberWidth));
        table = FramesTable.Table(rows, () => RowOf(titles));
        TreeKeys.Attach<AsyncRow>(table, Toggle, OpenRow);
        table.SelectionChanged += (_, _) => Marked?.Invoke(this, Chosen?.Node.Stretches ?? []);
        shown = new BandOverTable(new StackPanel { Children = { summary, unlisted, leftOut } }, titles, table);
        placeholder = FramesTable.Placeholder(NoneRecorded(null));
        placeholder.ActionRequested += (_, action) =>
        {
            ActionRequested?.Invoke(this, action);
            placeholder.Offer(RecordsNow?.Invoke() == false ? action : null, ActionTitles.ProfileAsyncOperations);
        };
        Children.Add(new Panel { Children = { shown, placeholder } });
    }

    /// <summary>A method's row opened: its code.</summary>
    public event EventHandler<AsyncMethod>? MethodOpened;

    /// <summary>An action its empty state's link asks for: Profile async operations turned on.</summary>
    public event EventHandler<string>? ActionRequested;

    /// <summary>Whether a run begun now records the task events, as Settings says; the page offers to turn them on while not.</summary>
    public Func<bool>? RecordsNow { get; set; }

    /// <summary>What the page says in place of operations offers, or null while it offers nothing.</summary>
    public string? Offered => placeholder.IsVisible ? placeholder.Offered : null;

    /// <summary>Why a run lists no async operations: one begun with Profile async operations off (<paramref name="recorded"/>
    /// false) names that setting's place; any other recorded none, or its trace holds no task events.</summary>
    public static Words NoneRecorded(bool? recorded) => ProfilingWords.NoAsyncOperations(why: recorded == false ? "off" : "none",
        setting: SettingsDialog.PlaceOf(SettingsDialog.RunPage, SettingsWords.ProfileAsyncOperationsLabel));

    /// <summary>What a read past its room left out, said over the page and to agents.</summary>
    public static Words LeftOut(AsyncCut cut) => ProfilingWords.AsyncLeftOut(room: Sizes.Words(cut.Room), runs: cut.Runs, awaits: cut.Awaits,
        shortest: ProfilingWords.Milliseconds(Numbers.Words(cut.ShorterThanMs, 3)), late: cut.Late);

    /// <summary>The stretches of the row chosen, for the timeline to mark; none once no row is.</summary>
    public event EventHandler<IReadOnlyList<AsyncStretch>>? Marked;

    /// <summary>The table's rows as listed now: the operations, and what those opened awaited.</summary>
    public IReadOnlyList<AsyncRow> Rows => rows;

    public TreeList Table => table;

    /// <summary>The row chosen, or null.</summary>
    public AsyncRow? Chosen => table.SelectedItem as AsyncRow;

    /// <summary>The line over the table.</summary>
    public string Summary => summary.Text ?? string.Empty;

    /// <summary>What the page says the read left out past its room, or null where it left nothing out.</summary>
    public string? LeftOutSaid => leftOut.IsVisible ? leftOut.Text : null;

    /// <summary>What the page says in place of operations, while it shows none.</summary>
    public string? Placeholder => placeholder.IsVisible ? placeholder.Text : null;

    /// <summary>Shows a snapshot's operations, the longest opened down the awaits that held it longest and the last of them
    /// chosen.</summary>
    public void Show(Snapshot snapshot)
    {
        rows.Clear();
        IReadOnlyList<AsyncNode> operations = snapshot.Async;
        // A read that left out all it read still says so, over no rows.
        shown.IsVisible = operations.Count > 0 || snapshot.AsyncLeftOut is not null;
        placeholder.IsVisible = !shown.IsVisible;
        placeholder.Say(NoneRecorded(snapshot.AsyncRecorded));
        placeholder.Offer(snapshot.AsyncRecorded == false && RecordsNow?.Invoke() == false ? AppActions.ProfileAsyncOperations : null, ActionTitles.ProfileAsyncOperations);
        ShownWords.Set(summary, TextBlock.TextProperty, operations.Count == 0 ? Words.Verbatim(string.Empty)
            : ProfilingWords.AsyncSummary(operations.Sum(o => o.Count), operations.Count, operations.Sum(o => o.Unended), snapshot.LostEvents));
        leftOut.IsVisible = snapshot.AsyncLeftOut is not null;
        ShownWords.Set(leftOut, TextBlock.TextProperty, snapshot.AsyncLeftOut is { } cut ? LeftOut(cut) : Words.Verbatim(string.Empty));
        foreach (AsyncNode operation in operations)
        {
            rows.Add(new AsyncRow(operation, 0));
        }
        AsyncRow? at = rows.FirstOrDefault();
        for (int depth = 0; at is not null && at.Expands && depth < DeepestOpened; depth++)
        {
            Toggle(at);
            if (at.Children.MaxBy(c => c.Node.TotalMs) is not { } longest)
            {
                break;
            }
            at = longest;
        }
        table.SelectedItem = at;
    }

    /// <summary>Opens or closes a row, as a click on its chevron does.</summary>
    public void Toggle(AsyncRow row)
    {
        if (row.IsExpanded || row.Expands)
        {
            row.IsExpanded = !row.IsExpanded;
            rows.Follow(row, () => row.Children);
        }
    }

    /// <summary>A method's row opened: its code; false for an operation of the runtime's own or what is no operation.</summary>
    private bool OpenRow(AsyncRow row)
    {
        if (row.Node.Method is { Traced: not null } method)
        {
            MethodOpened?.Invoke(this, method);
            return true;
        }
        return false;
    }

    /// <summary>A row for whichever operation the list hands its container: its chevron and name, and its times and count
    /// in their columns, the running time empty for what is no operation.</summary>
    private Control RowOf(ColumnTitles titles)
    {
        (ShrinkingRow named, RowExpander chevron, TextBlock name) = FramesTable.Named<AsyncRow>(Toggle);
        TextBlock[] numbers = [ColumnTitles.Number(), ColumnTitles.Number(), ColumnTitles.Number(), ColumnTitles.Number(), ColumnTitles.Number()];
        Grid row = titles.Row([named, .. numbers]);
        return row.Showing<AsyncRow>(shown =>
        {
            chevron.Expands = shown.Expands;
            chevron.IsOpen = shown.IsExpanded;
            ShownWords.Set(name, TextBlock.TextProperty, shown.Name);
            name.Classes.Set(StyleClasses.Strong, shown.Depth == 0);
            name.Classes.Set(StyleClasses.Muted, shown.Node.Kind != AwaitedKind.Operation);
            named.Margin = ListRow.Indent(shown.Depth);
            bool operation = shown.Node.Kind == AwaitedKind.Operation;
            FramesTable.PutMs(numbers[0], shown.Node.LongestMs);
            FramesTable.PutMs(numbers[1], shown.Node.TotalMs);
            FramesTable.PutCount(numbers[2], shown.Node.Count);
            FramesTable.PutMs(numbers[3], operation ? shown.Node.RunningMs : null);
            FramesTable.PutMs(numbers[4], shown.Node.AwaitingMs);
        });
    }
}
