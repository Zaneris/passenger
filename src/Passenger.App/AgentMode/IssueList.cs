using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.AgentMode.Issues;
using Passenger.App.ToolWindows;

namespace Passenger.App.AgentMode;

/// <summary>A group of the workspace's list, by what an issue waits for: the person first, then the agents, the backlog
/// and what landed.</summary>
public enum IssueGroup
{
    NeedsYou,
    Working,
    Backlog,
    Landed,
}

/// <summary>One row of the side's task list: an issue's card, or "Show N more landed".</summary>
public sealed record ListEntry(string Words, IssueGroup? Group = null, BoardCard? Card = null, string? Detail = null)
{
    /// <summary>The row that shows the landed issues kept folded.</summary>
    public bool IsMore => Card is null;
}

/// <summary>The side's task list: the milestone's issues, those that need the person first, then those agents work on,
/// the backlog, and the last to land (the rest behind "Show N more landed"), a dot each in the colour of where it stands
/// and its state in a word at its end. Choosing a row opens its issue.</summary>
public sealed class IssueList : DockPanel
{
    /// <summary>The words of the orchestrator's row.</summary>
    public const string OrchestratorWords = "Orchestrator";

    private static readonly (IssueGroup Group, string Words)[] Groups =
    [
        (IssueGroup.NeedsYou, "Needs you"),
        (IssueGroup.Working, "Agents working"),
        (IssueGroup.Backlog, "Backlog"),
        (IssueGroup.Landed, "Landed"),
    ];

    /// <summary>How many landed issues show before "Show N more landed".</summary>
    private const int LandedShown = 1;

    private bool filling;
    private bool allLanded;

    public IssueList()
    {
        ReusedRows.Use(Rows, Row);
        Rows.SelectionChanged += (_, _) =>
        {
            if (filling || Rows.SelectedItem is not ListEntry entry)
            {
                return;
            }
            if (entry.IsMore)
            {
                allLanded = true;
                Show(shown);
                return;
            }
            Chosen?.Invoke(this, entry);
        };
        ListMenus.Attach(Rows, () => Rows.SelectedItem is ListEntry { Card: { } card } ? MenuOf(card) : []);
        Children.Add(Rows);
    }

    /// <summary>Issues the person dropped from the list: one, or every landed one.</summary>
    public event EventHandler<IReadOnlyList<int>>? DropRequested;

    private IReadOnlyList<Control> MenuOf(BoardCard card)
    {
        List<int> landed = [.. shown.Where(c => c.Column == BoardColumn.Landed).Select(c => c.Id)];
        List<Control> items = [ListMenus.Remove("Drop", () => DropRequested?.Invoke(this, [card.Id]))];
        if (card.Column == BoardColumn.Landed && landed.Count > 1)
        {
            items.Add(ListMenus.Item($"Drop All {landed.Count} Landed", () => DropRequested?.Invoke(this, landed)));
        }
        return items;
    }

    private List<BoardCard> shown = [];

    public ListBox Rows { get; } = new() { Classes = { StyleClasses.Tree }, Name = "Issues" };

    /// <summary>A row chosen: the orchestrator's, or an issue's.</summary>
    public event EventHandler<ListEntry>? Chosen;

    /// <summary>The rows as shown.</summary>
    public IReadOnlyList<ListEntry> Entries => Rows.ItemsSource as IReadOnlyList<ListEntry> ?? [];

    /// <summary>The group an issue's card stands in.</summary>
    public static IssueGroup GroupOf(BoardCard card) =>
        card.WaitsForPerson ? IssueGroup.NeedsYou
        : card.Column == BoardColumn.Landed ? IssueGroup.Landed
        : card.Column == BoardColumn.Backlog && card.Doing is null ? IssueGroup.Backlog
        : IssueGroup.Working;

    /// <summary>Shows the milestone's cards, keeping the row chosen where it still stands.</summary>
    public void Show(IEnumerable<BoardCard> cards)
    {
        ListEntry? was = Rows.SelectedItem as ListEntry;
        List<BoardCard> all = [.. cards];
        shown = all;
        List<ListEntry> entries = [];
        foreach ((IssueGroup group, string _) in Groups)
        {
            List<BoardCard> of = [.. all.Where(c => GroupOf(c) == group)];
            if (group == IssueGroup.Landed)
            {
                of = [.. of.OrderByDescending(c => c.Id)];
                if (!allLanded && of.Count > LandedShown)
                {
                    entries.AddRange(of.Take(LandedShown).Select(c => new ListEntry(c.Title, group, c, DetailOf(c))));
                    entries.Add(new ListEntry($"Show {of.Count - LandedShown} more landed", group));
                    continue;
                }
            }
            entries.AddRange(of.Select(c => new ListEntry(c.Title, group, c, DetailOf(c))));
        }
        // The same rows keep the list as it stands: a list given again re-makes every row, and a press under way is lost.
        if (Rows.ItemsSource is List<ListEntry> before && before.SequenceEqual(entries))
        {
            return;
        }
        filling = true;
        Rows.ItemsSource = entries;
        Rows.SelectedIndex = was?.Card is null ? -1 : entries.FindIndex(e => e.Card?.Id == was.Card.Id);
        filling = false;
    }

    /// <summary>Chooses the orchestrator's row (null) or an issue's; false where the list has no such row.</summary>
    public bool Choose(int? issue)
    {
        int at = issue is null ? -1 : Entries.ToList().FindIndex(e => e.Card?.Id == issue);
        if (issue is null)
        {
            filling = true;
            Rows.SelectedIndex = -1;
            filling = false;
            return true;
        }
        if (at < 0 && !allLanded && shown.Any(c => c.Id == issue && GroupOf(c) == IssueGroup.Landed))
        {
            // A landed issue folded behind "Show N more landed" is shown to be chosen, or the row before stays chosen.
            allLanded = true;
            Show(shown);
            at = Entries.ToList().FindIndex(e => e.Card?.Id == issue);
        }
        if (at < 0)
        {
            return false;
        }
        Rows.SelectedIndex = at;
        return true;
    }

    private static string? DetailOf(BoardCard card) =>
        card switch
        {
            { WaitsForPerson: true } => "needs you",
            { State: IssueState.Landed } => "landed",
            { WaitsOn: { } waits } when card.State is IssueState.Backlog or IssueState.Draft or IssueState.Building => "after " + waits["Waits on ".Length..],
            { State: IssueState.Planning or IssueState.PlanWaiting } => "planning",
            { State: IssueState.ChangesRequested, Doing: null } => "sent back",
            { State: IssueState.Building, Doing: null } => "queued",
            { State: IssueState.Building or IssueState.ChangesRequested } => "building",
            { State: IssueState.Testing } => "testing",
            { State: IssueState.ReviewWaiting or IssueState.Landing } => "reviewing",
            { State: IssueState.Draft } => "draft",
            _ => card.Doing is not null ? "working" : "backlog",
        };

    private static Control Row()
    {
        Border dot = new() { Classes = { StyleClasses.Stage } };
        TextBlock number = new() { Classes = { StyleClasses.Code, StyleClasses.Muted }, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Gaps.Small, 0) };
        TextBlock words = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        TextBlock detail = ListRow.DetailText();
        DockPanel.SetDock(dot, Dock.Left);
        DockPanel.SetDock(number, Dock.Left);
        DockPanel row = new() { Height = ListRow.Height, Children = { dot, number, detail, words } };
        return row.Showing<ListEntry>(entry =>
        {
            bool card = entry.Card is not null;
            dot.IsVisible = card;
            number.IsVisible = card;
            number.Text = card ? $"#{entry.Card!.Id}" : "";
            words.Text = entry.Words;
            words.Classes.Set(StyleClasses.Muted, !card);
            detail.Text = entry.Detail;
            detail.Bind(TextBlock.ForegroundProperty, detail.GetResourceObservable(entry.Detail switch
            {
                "needs you" => TokenKeys.Warning,
                "planning" or "building" or "testing" or "reviewing" or "sent back" => TokenKeys.Link,
                _ => TokenKeys.TextMuted,
            }));
            dot.Classes.Set(StyleClasses.Waits, entry.Group == IssueGroup.NeedsYou);
            dot.Classes.Set(StyleClasses.Now, entry.Group == IssueGroup.Working);
            dot.Classes.Set(StyleClasses.Done, entry.Group == IssueGroup.Landed);
        });
    }
}
