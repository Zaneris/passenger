using Avalonia;
using Avalonia.Controls;
using Passenger.App.Settings;
using Passenger.App.Tables;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Profiler;

namespace Passenger.App.Profiling;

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
    private readonly MeasuredTree<AsyncNode> tree;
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
        tree = new MeasuredTree<AsyncNode>(Columns, node => node.AwaitsAny ? node.Awaited : [], new TreeLook<AsyncNode>
        {
            TopStrong = true,
            Open = row => OpenRow(row.Node),
            Order = TreeLook<AsyncNode>.AsGiven,
            Tip = node => node.Method is { Written: not null } method ? Words.Verbatim(method.Name) : null,
            Named = ProfilingWords.AsyncTab,
        });
        tree.List.SelectionChanged += (_, _) => Marked?.Invoke(this, Chosen?.Stretches ?? []);
        shown = new BandOverTable(new StackPanel { Children = { summary, unlisted, leftOut } }, tree.Titles, tree.List);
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

    /// <summary>Why a run lists no async operations: one begun with Profile async operations off names that setting's place; a
    /// program whose build turned its event sources off, that; any other recorded none, or its trace holds no task events.</summary>
    public static Words NoneRecorded(Snapshot? snapshot) => snapshot?.AsyncRecorded != false && EventSourcesOff(snapshot)
        ? ProfilingWords.EventSourcesOff(what: "async", how: snapshot!.Attached ? "attached" : "other")
        : ProfilingWords.NoAsyncOperations(why: snapshot?.AsyncRecorded == false ? "off" : "none",
            setting: SettingsDialog.PlaceOf(SettingsDialog.RunPage, SettingsWords.ProfileAsyncOperationsLabel));

    /// <summary>Whether a run's program had .NET's event sources turned off by its build, so neither its tasks nor the frames
    /// of its Avalonia app told of themselves.</summary>
    internal static bool EventSourcesOff(Snapshot? snapshot) => snapshot?.Configured?.On.Switch(RuntimeSwitches.EventSource) == false;

    /// <summary>What a read past its room left out, said over the page and to agents.</summary>
    public static Words LeftOut(AsyncCut cut) => ProfilingWords.AsyncLeftOut(room: Sizes.Words(cut.Room), runs: cut.Runs, awaits: cut.Awaits,
        shortest: ProfilingWords.Milliseconds(Numbers.Words(cut.ShorterThanMs, 3)), late: cut.Late);

    /// <summary>The stretches of the row chosen, for the timeline to mark; none once no row is.</summary>
    public event EventHandler<IReadOnlyList<AsyncStretch>>? Marked;

    /// <summary>The table's rows as listed now: the operations, and what those opened awaited.</summary>
    public IReadOnlyList<MeasuredRow<AsyncNode>> Rows => tree.Rows;

    public TreeList Table => tree.List;

    /// <summary>The operation, or what it awaited, chosen; null for none.</summary>
    public AsyncNode? Chosen => tree.Chosen;

    /// <summary>Every row opened, at every depth.</summary>
    public void ExpandAll() => tree.ExpandAll();

    /// <summary>Every row closed.</summary>
    public void CollapseAll() => tree.CollapseAll();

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
        IReadOnlyList<AsyncNode> operations = snapshot.Async;
        // A read that left out all it read still says so, over no rows.
        shown.IsVisible = operations.Count > 0 || snapshot.AsyncLeftOut is not null;
        placeholder.IsVisible = !shown.IsVisible;
        placeholder.Say(NoneRecorded(snapshot));
        placeholder.Offer(snapshot.AsyncRecorded == false && RecordsNow?.Invoke() == false ? AppActions.ProfileAsyncOperations : null, ActionTitles.ProfileAsyncOperations);
        ShownWords.Set(summary, TextBlock.TextProperty, operations.Count == 0 ? Words.Verbatim(string.Empty)
            : ProfilingWords.AsyncSummary(operations.Sum(o => o.Count), operations.Count, operations.Sum(o => o.Unended), snapshot.LostEvents));
        leftOut.IsVisible = snapshot.AsyncLeftOut is not null;
        ShownWords.Set(leftOut, TextBlock.TextProperty, snapshot.AsyncLeftOut is { } cut ? LeftOut(cut) : Words.Verbatim(string.Empty));
        tree.Show(operations);
        List<AsyncNode> path = [];
        for (AsyncNode? at = operations.FirstOrDefault(); at is not null && path.Count <= DeepestOpened; at = at.AwaitsAny ? at.Awaited.MaxBy(c => c.TotalMs) : null)
        {
            path.Add(at);
        }
        tree.Reveal(path);
    }

    /// <summary>Opens or closes a row, as a click on its chevron does.</summary>
    public void Toggle(MeasuredRow<AsyncNode> row) => tree.Toggle(row);

    /// <summary>What an operation, or what it awaited, is called: its method as its code names it (said so where its runs
    /// were left out), or what kind of thing it awaited.</summary>
    public static Words NameOf(AsyncNode node) => node.Method is not { } method
        ? node.Kind == AwaitedKind.Task ? ProfilingWords.AwaitedUnnamedTask : ProfilingWords.AwaitedNoTask
        : node.Kind == AwaitedKind.LeftOut ? ProfilingWords.AwaitedLeftOut(operation: method.Written ?? Words.Verbatim(method.Name))
        : method.Written ?? Words.Verbatim(method.Name);

    /// <summary>A method's row opened: its code; false for an operation of the runtime's own or what is no operation.</summary>
    private bool OpenRow(AsyncNode node)
    {
        if (node.Method is { Traced: not null } method)
        {
            MethodOpened?.Invoke(this, method);
            return true;
        }
        return false;
    }

    /// <summary>An operation's cells: its name (muted for what is no operation), its longest run, its runs' time in all and
    /// count, how long they ran (none for what is no operation) and awaited.</summary>
    private static readonly TableColumn<AsyncNode>[] Columns =
    [
        new(ProfilingWords.AsyncOperationColumn, node => NameOf(node).Shown, Muted: node => node.Kind != AwaitedKind.Operation),
        FramesTable.Ms<AsyncNode>(ProfilingWords.LongestColumn, node => node.LongestMs, NumberWidth),
        FramesTable.Ms<AsyncNode>(ProfilingWords.AsyncInAllColumn, node => node.TotalMs, NumberWidth),
        FramesTable.Count<AsyncNode>(ProfilingWords.RunsColumn, node => node.Count, NumberWidth),
        FramesTable.Ms<AsyncNode>(ProfilingWords.RunningColumn, node => node.Kind == AwaitedKind.Operation ? node.RunningMs : null, NumberWidth),
        FramesTable.Ms<AsyncNode>(ProfilingWords.AwaitingColumn, node => node.AwaitingMs, NumberWidth),
    ];
}
