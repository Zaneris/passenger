using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Vcs;

namespace Passenger.App.Vcs;

/// <summary>One worktree Open Worktree… offers: what it has checked out, what it says beside that, whether it is this
/// window's or another window has it open, and when it was last used: opened in Passenger, else made, null where neither
/// is known.</summary>
public sealed record WorktreeRow(Words Label, Words Detail, WorktreeInfo Worktree, bool Here, bool Elsewhere = false, DateTimeOffset? Used = null)
{
    /// <summary>When Passenger last opened each worktree, as the recent list keeps it: the latest opening of its folder or of
    /// a solution, project or folder inside it, one inside a worktree nested in another counting for the nested one alone.</summary>
    public static IReadOnlyDictionary<WorktreeInfo, DateTimeOffset> LastOpened(IReadOnlyList<WorktreeInfo> worktrees, Welcome.RecentSolutionsState recent)
    {
        (WorktreeInfo Worktree, string Folder)[] folders = [.. worktrees.Select(w => (w, PathNames.Canonical(w.Folder))).OrderByDescending(w => w.Item2.Length)];
        Dictionary<WorktreeInfo, DateTimeOffset> opened = [];
        foreach ((string path, Welcome.RecentSolution entry) in recent.Solutions)
        {
            foreach ((WorktreeInfo worktree, string folder) in folders)
            {
                if (PathNames.Same(path, folder) || PathNames.IsUnder(path, folder))
                {
                    opened[worktree] = opened.TryGetValue(worktree, out DateTimeOffset before) && before > entry.Opened ? before : entry.Opened;
                    break;
                }
            }
        }
        return opened;
    }

    /// <summary>Rows in the order the list shows them: this window's first, then the last used first, those with no time
    /// known last, as git lists them.</summary>
    public static IReadOnlyList<WorktreeRow> Ordered(IEnumerable<WorktreeRow> rows) => [.. rows.OrderByDescending(w => w.Here).ThenByDescending(w => w.Used)];
}

/// <summary>Open Worktree…: a search box over the repository's worktrees, this window's first, its name strong behind a
/// tick and its mark in the chosen mark's colour, then the last used first (<see cref="WorktreeRow.Ordered"/>), the next
/// one chosen as it opens, one another window has open saying so beside its folder; narrowed as every choice popup narrows
/// (<see cref="ChoicePopup.Narrowed"/>). Enter or a double-click takes the one chosen, <see cref="ApartKey"/> takes it for
/// a window of its own (<see cref="InNewWindow"/>), Delete removes it and leaves the rest listed (<see cref="RemoveAsync"/>),
/// as the search's hint says, Escape gives up. Both Enters are its own (<see cref="IOwnKeys"/>), so no keymap runs them
/// while it has the keys.</summary>
public sealed class WorktreesPopup : SearchPopup<WorktreeRow>
{
    private readonly Func<WorktreeRow, Task<IReadOnlyList<WorktreeRow>?>> remove;
    private IReadOnlyList<WorktreeRow> worktrees;
    private bool removing;

    /// <summary>The key that takes the choice for a window of its own.</summary>
    public static readonly Keystroke ApartKey = new(Key.Enter, Keystroke.Command);

    /// <param name="title">The action's title, as the registry has it.</param>
    /// <param name="remove">Removes a worktree once the person agrees: the worktrees left to list, or null where nothing
    /// was removed (refused, saying why, or not agreed to).</param>
    public WorktreesPopup(Words title, IReadOnlyList<WorktreeRow> worktrees, Func<WorktreeRow, Task<IReadOnlyList<WorktreeRow>?>> remove)
        : base(title, VcsWords.WorktreesHint(keys: KeyWords.Of(ApartKey), remove: ListKeys.RemoveKeys), PopupFrame.Medium)
    {
        this.remove = remove;
        this.worktrees = worktrees;
        QueryChanged();
    }

    /// <summary>Whether the choice was taken for a window of its own, whatever Open project in says.</summary>
    public bool InNewWindow { get; private set; }

    protected override void QueryChanged()
    {
        IReadOnlyList<WorktreeRow> found = Found();
        Show(found, VcsWords.NoWorktreeMatches, Query.Length == 0 && found is [{ Here: true }, _, ..] ? 1 : 0);
    }

    private IReadOnlyList<WorktreeRow> Found() => ChoicePopup.Narrowed(WorktreeRow.Ordered(worktrees), Query, w => w.Label, w => w.Detail);

    /// <summary>Nothing is taken while a worktree is being removed: the one chosen may be the one going.</summary>
    public override void Choose()
    {
        if (!removing)
        {
            base.Choose();
        }
    }

    /// <summary>Removes the worktree chosen, one at a time: once it is gone the popup lists those left, the row that came
    /// into its place chosen; one kept (refused, or not agreed to) leaves the list as it was.</summary>
    public async Task RemoveAsync()
    {
        if (removing || Selected is not { } chosen)
        {
            return;
        }
        removing = true;
        try
        {
            if (await remove(chosen) is { } left)
            {
                int at = Rows.ToList().IndexOf(chosen);
                worktrees = left;
                Show(Found(), VcsWords.NoWorktreeMatches, at);
            }
        }
        finally
        {
            removing = false;
        }
    }

    protected override void Remove(WorktreeRow chosen) => IdeErrors.Observe(RemoveAsync());

    protected override bool TakesKey(KeyEventArgs e)
    {
        if (Keystroke.From(e) != ApartKey)
        {
            return false;
        }
        if (!removing)
        {
            InNewWindow = true;
            Choose();
        }
        return true;
    }

    protected override bool OwnsKey(KeyEventArgs e) => e.Key == Key.Enter;

    /// <summary>A worktree's row: a tick's column, filled for this window's alone so every row's mark and name line up,
    /// its mark, in the chosen mark's colour for this window's, what it has checked out, strong for this
    /// window's, and what it says beside that at the right, muted, with that another window has it open.</summary>
    protected override Control Row()
    {
        // The tick as a menu's value in force has it (the branch popup's current branch): its size, in the words' colour.
        RowIcon here = new() { ForegroundKey = TokenKeys.Text, Margin = new Thickness(0, 0, Gaps.Tight, 0), VerticalAlignment = VerticalAlignment.Center };
        RowIcon mark = new() { DataKey = IconKeys.Explorer, Margin = new Thickness(0, 0, Gaps.Small, 0), VerticalAlignment = VerticalAlignment.Center };
        // Its folder kept to its end, which tells two folders of one name apart.
        TextBlock beside = ListRow.DetailText(path: true);
        TextBlock named = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        ShrinkingRow row = new() { Height = ListRow.Height, Margin = ListRow.Inset, Children = { here, mark, named, beside } };
        return row.Showing<WorktreeRow>(worktree =>
        {
            here.DataKey = worktree.Here ? IconKeys.Check : null;
            mark.ForegroundKey = worktree.Here ? TokenKeys.ChosenMark : null;
            named.Classes.Set(StyleClasses.Strong, worktree.Here);
            // A reader hears this window's said so, which the tick and the strong name only show.
            ShownWords.Set(row, AutomationProperties.NameProperty, worktree.Here ? Clauses.Beside(worktree.Label, ToolWindows.ToolWindowWords.ThisWindow)
                : worktree.Elsewhere ? Clauses.Beside(worktree.Label, VcsWords.OpenInAnotherWindow) : null);
            ShownWords.Set(beside, TextBlock.TextProperty, worktree.Elsewhere ? Clauses.Beside(worktree.Detail, VcsWords.OpenInAnotherWindow) : worktree.Detail);
            ShownWords.Set(named, TextBlock.TextProperty, worktree.Label);
        });
    }
}
