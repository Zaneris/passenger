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

/// <summary>Open Worktree…: a search box over the repository's worktrees, this window's first, its name strong behind a
/// tick and its mark in the chosen mark's colour, then the last used first (<see cref="WorktreeRow.Ordered"/>), the next
/// one chosen as it opens, one another window has open behind a window's mark; narrowed as every choice popup narrows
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

    /// <summary>A worktree's row: a column of marks down the left edge, a tick for this window's and a window for one
    /// another window has open, so the list tells which are open at a glance, its mark, in the chosen mark's colour for
    /// this window's, what it has checked out, strong for this window's, and what it says beside that at the right, muted.</summary>
    protected override Control Row()
    {
        // The tick as a menu's value in force has it (the branch popup's current branch): its size, in the words' colour.
        RowIcon open = new() { ForegroundKey = TokenKeys.Text, Margin = new Thickness(0, 0, Gaps.Tight, 0), VerticalAlignment = VerticalAlignment.Center };
        RowIcon mark = new() { DataKey = IconKeys.Explorer, Margin = new Thickness(0, 0, Gaps.Small, 0), VerticalAlignment = VerticalAlignment.Center };
        // Its folder kept to its end, which tells two folders of one name apart.
        TextBlock beside = ListRow.DetailText(path: true);
        TextBlock named = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        // Transparent so the pointer anywhere along the row meets its tip.
        ShrinkingRow row = new() { Height = ListRow.Height, Margin = ListRow.Inset, Background = Brushes.Transparent, Children = { open, mark, named, beside } };
        return row.Showing<WorktreeRow>(worktree =>
        {
            open.DataKey = worktree.Here ? IconKeys.Check : worktree.Elsewhere ? IconKeys.OtherWindow : null;
            mark.ForegroundKey = worktree.Here ? TokenKeys.ChosenMark : null;
            named.Classes.Set(StyleClasses.Strong, worktree.Here);
            // The marks only show which window has it open: a reader hears it said, and a pointer resting there reads it.
            Words? said = worktree.Here ? Clauses.Beside(worktree.Label, ToolWindows.ToolWindowWords.ThisWindow)
                : worktree.Elsewhere ? Clauses.Beside(worktree.Label, VcsWords.OpenInAnotherWindow) : null;
            ShownWords.Set(row, AutomationProperties.NameProperty, said);
            ShownWords.Set(row, ToolTip.TipProperty, said);
            ShownWords.Set(beside, TextBlock.TextProperty, worktree.Detail);
            ShownWords.Set(named, TextBlock.TextProperty, worktree.Label);
        });
    }
}
