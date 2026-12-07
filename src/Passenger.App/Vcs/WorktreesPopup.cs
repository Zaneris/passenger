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

/// <summary>One worktree Open Worktree… offers: what it has checked out, what it says beside that, and whether it is this
/// window's.</summary>
public sealed record WorktreeRow(Words Label, Words Detail, WorktreeInfo Worktree, bool Here);

/// <summary>Open Worktree…: a search box over the repository's worktrees, this window's first, its name strong behind a
/// tick and its mark in the chosen mark's colour, and the next one chosen as it opens; narrowed as every choice popup narrows
/// (<see cref="ChoicePopup.Narrowed"/>). Enter or a double-click takes the one chosen, <see cref="ApartKey"/> takes it for
/// a window of its own (<see cref="InNewWindow"/>), as the search's hint says, Escape gives up. Both Enters are its own
/// (<see cref="IOwnKeys"/>), so no keymap runs them while it has the keys.</summary>
public sealed class WorktreesPopup : SearchPopup<WorktreeRow>, IOwnKeys
{
    private readonly IReadOnlyList<WorktreeRow> worktrees;

    /// <summary>The key that takes the choice for a window of its own.</summary>
    public static readonly Keystroke ApartKey = new(Key.Enter, Keystroke.Command);

    /// <param name="title">The action's title, as the registry has it.</param>
    public WorktreesPopup(Words title, IReadOnlyList<WorktreeRow> worktrees)
        : base(title, VcsWords.WorktreesHint(KeyWords.Of(ApartKey)), PopupFrame.Medium)
    {
        this.worktrees = [.. worktrees.OrderByDescending(w => w.Here)];
        QueryChanged();
    }

    /// <summary>Whether the choice was taken for a window of its own, whatever Open project in says.</summary>
    public bool InNewWindow { get; private set; }

    protected override void QueryChanged()
    {
        IReadOnlyList<WorktreeRow> found = ChoicePopup.Narrowed(worktrees, Query, w => w.Label, w => w.Detail);
        Show(found, VcsWords.NoWorktreeMatches, Query.Length == 0 && found is [{ Here: true }, _, ..] ? 1 : 0);
    }

    protected override bool TakesKey(KeyEventArgs e)
    {
        if (Keystroke.From(e) != ApartKey)
        {
            return false;
        }
        InNewWindow = true;
        Choose();
        return true;
    }

    bool IOwnKeys.TakesKey(KeyEventArgs e) => e.Key == Key.Enter;

    /// <summary>A worktree's row: a tick's column, filled for this window's alone so every row's mark and name line up,
    /// its mark, in the chosen mark's colour for this window's, what it has checked out, strong for this
    /// window's, and what it says beside that at the right, muted.</summary>
    protected override Control Row()
    {
        // The tick as a menu's value in force has it (the branch popup's current branch): its size, in the words' colour.
        RowIcon here = new() { ForegroundKey = TokenKeys.Text, Margin = new Thickness(0, 0, Gaps.Tight, 0), VerticalAlignment = VerticalAlignment.Center };
        RowIcon mark = new() { DataKey = IconKeys.Explorer, Margin = new Thickness(0, 0, Gaps.Small, 0), VerticalAlignment = VerticalAlignment.Center };
        TextBlock beside = ListRow.DetailText();
        TextBlock named = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        DockPanel row = new() { Height = ListRow.Height, Margin = ListRow.Inset };
        DockPanel.SetDock(here, Dock.Left);
        DockPanel.SetDock(mark, Dock.Left);
        row.Children.Add(here);
        row.Children.Add(mark);
        row.Children.Add(beside);
        row.Children.Add(named);
        return row.Showing<WorktreeRow>(worktree =>
        {
            here.DataKey = worktree.Here ? IconKeys.Check : null;
            mark.ForegroundKey = worktree.Here ? TokenKeys.ChosenMark : null;
            named.Classes.Set(StyleClasses.Strong, worktree.Here);
            // A reader hears this window's said so, which the tick and the strong name only show.
            ShownWords.Set(row, AutomationProperties.NameProperty, worktree.Here ? Clauses.Beside(worktree.Label, ToolWindows.ToolWindowWords.ThisWindow) : null);
            ShownWords.Set(beside, TextBlock.TextProperty, worktree.Detail);
            ShownWords.Set(named, TextBlock.TextProperty, worktree.Label);
        });
    }
}
