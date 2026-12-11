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
/// a window of its own (<see cref="InNewWindow"/>), Delete removes it and leaves the rest listed (<see cref="RemoveAsync"/>),
/// as the search's hint says, Escape gives up. Both Enters and Delete are its own (<see cref="IOwnKeys"/>), so no keymap
/// runs them while it has the keys.</summary>
public sealed class WorktreesPopup : SearchPopup<WorktreeRow>, IOwnKeys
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
        : base(title, VcsWords.WorktreesHint(keys: KeyWords.Of(ApartKey), remove: ActionTips.Keys(EditorActions.Delete) ?? EditorActionTitles.Delete), PopupFrame.Medium)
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

    private IReadOnlyList<WorktreeRow> Found() => ChoicePopup.Narrowed([.. worktrees.OrderByDescending(w => w.Here)], Query, w => w.Label, w => w.Detail);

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

    protected override bool TakesKey(KeyEventArgs e)
    {
        if (Removes(e))
        {
            IdeErrors.Observe(RemoveAsync());
            return true;
        }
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

    bool IOwnKeys.TakesKey(KeyEventArgs e) => e.Key == Key.Enter || Removes(e);

    /// <summary>Whether a key removes the choice: the keymap's Delete while nothing is searched for, the text's own
    /// otherwise. Never a lone Backspace, the Mac's delete key, which is pressed in passing too easily as the search
    /// empties to ask about throwing a worktree away.</summary>
    private bool Removes(KeyEventArgs e) => Query.Length == 0 && AppActions.Presses(EditorActions.Delete, e);

    /// <summary>A worktree's row: a tick's column, filled for this window's alone so every row's mark and name line up,
    /// its mark, in the chosen mark's colour for this window's, what it has checked out, strong for this
    /// window's, and what it says beside that at the right, muted.</summary>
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
            ShownWords.Set(row, AutomationProperties.NameProperty, worktree.Here ? Clauses.Beside(worktree.Label, ToolWindows.ToolWindowWords.ThisWindow) : null);
            ShownWords.Set(beside, TextBlock.TextProperty, worktree.Detail);
            ShownWords.Set(named, TextBlock.TextProperty, worktree.Label);
        });
    }
}
