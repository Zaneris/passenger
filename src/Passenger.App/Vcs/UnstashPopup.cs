using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Vcs;

namespace Passenger.App.Vcs;

/// <summary>Unstash Changes: the stashes, the newest first, each with when it was made; Pop puts the chosen one's changes
/// back and drops it, Apply keeps it, Drop (the keymap's Delete, its own here, as its tip says) throws it away once the
/// person agrees. One runs at a time, the buttons off meanwhile. Enter or a double click shows the chosen one's files beside
/// the working tree's, applying nothing, as the popup closes. Escape closes.</summary>
public sealed class UnstashPopup : UserControl, IOwnKeys
{
    private readonly ListBox list;
    private readonly Func<StashInfo, bool, Task<bool>> unstash;
    private readonly Func<StashInfo, Task<bool>> drop;
    private readonly Action<StashInfo> show;
    private readonly Button[] actions;
    private bool running;

    /// <param name="drop">Drops a stash once the person agrees; whether they did.</param>
    /// <param name="show">Shows a stash's files beside the working tree's.</param>
    public UnstashPopup(IReadOnlyList<StashInfo> stashes, Func<StashInfo, bool, Task<bool>> unstash, Func<StashInfo, Task<bool>> drop, Action<StashInfo> show)
    {
        this.unstash = unstash;
        this.drop = drop;
        this.show = show;
        Stashes = stashes;
        Width = PopupFrame.Medium;
        list = new ListBox
        {
            Classes = { StyleClasses.Tree },
            MaxHeight = ListRow.Height * 10,
            ItemsSource = stashes,
            SelectedIndex = stashes.Count > 0 ? 0 : -1,
        };
        ReusedRows.Use(list, Row);
        ListKeys.Act(list, new ListActs { Open = ShowFiles });
        Button pop = Action(VcsWords.PopStash, () => PopAsync(), primary: true);
        Button apply = Action(VcsWords.ApplyStash, () => ApplyAsync());
        Button remove = Action(VcsWords.DropStash, () => DropAsync());
        ActionTips.Set(remove, EditorActions.Delete, VcsWords.DropStash);
        actions = [pop, apply, remove];
        Content = new Border
        {
            Classes = { StyleClasses.Popup },
            Child = new StackPanel
            {
                Children =
                {
                    new TextBlock { Classes = { StyleClasses.PaneTitle }, [ShownWords.TextProperty] = VcsWords.UnstashChanges, Margin = new Thickness(Gaps.Wide, Gaps.Wide, Gaps.Wide, Gaps.Small) },
                    stashes.Count == 0
                        ? new TextBlock { Classes = { StyleClasses.Muted }, [ShownWords.TextProperty] = VcsWords.NothingStashed, Margin = new Thickness(Gaps.Wide, 0, Gaps.Wide, Gaps.Wide) }
                        : list,
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        Spacing = Gaps.Small,
                        Margin = new Thickness(Gaps.Wide, Gaps.Normal, Gaps.Wide, Gaps.Wide),
                        IsVisible = stashes.Count > 0,
                        Children = { remove, apply, pop },
                    },
                },
            },
        };
        AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
        Dispatcher.UIThread.Post(FocusRow, DispatcherPriority.Loaded);
    }

    /// <summary>The popup is done with: a stash was used or dropped, or it was dismissed.</summary>
    public event EventHandler? Done;

    public IReadOnlyList<StashInfo> Stashes { get; }

    public StashInfo? Selected
    {
        get => list.SelectedItem as StashInfo;
        set => list.SelectedItem = value;
    }

    /// <summary>The chosen stash's files beside the working tree's, nothing applied; the popup closes for them, unless a
    /// pop, apply or drop is running.</summary>
    public void ShowFiles()
    {
        if (running || Selected is not { } stash)
        {
            return;
        }
        Done?.Invoke(this, EventArgs.Empty);
        show(stash);
    }

    public Task PopAsync() => Use(stash => Used(stash, pop: true));

    public Task ApplyAsync() => Use(stash => Used(stash, pop: false));

    /// <summary>The popup closes whatever a pop or an apply came to, which the status bar says.</summary>
    private async Task<bool> Used(StashInfo stash, bool pop)
    {
        await unstash(stash, pop);
        return true;
    }

    /// <summary>Drop, asked first; a no leaves the popup open on the stash.</summary>
    public Task DropAsync() => Use(drop);

    /// <summary>Runs an action on the chosen stash unless one is running, so a second press waits for the first to end; the
    /// popup closes after it, and stays where the person said no.</summary>
    private async Task Use(Func<StashInfo, Task<bool>> action)
    {
        if (running || Selected is not { } stash)
        {
            return;
        }
        Run(true);
        bool done;
        try
        {
            done = await action(stash);
        }
        finally
        {
            Run(false);
        }
        if (done)
        {
            Done?.Invoke(this, EventArgs.Empty);
        }
        else
        {
            FocusRow();
        }
    }

    /// <summary>Gives the keys to the chosen row, as a click on it does: a ListBox takes no focus of its own, and the
    /// editor under the popup would take Enter and Delete.</summary>
    private void FocusRow() => ListKeys.Hold(list);

    private void Run(bool now)
    {
        running = now;
        foreach (Button action in actions)
        {
            action.IsEnabled = !now;
        }
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Done?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
        }
        else if (ListKeys.Removes(e))
        {
            // Not a lone Backspace as a list takes: the Mac's delete key is pressed in passing too easily to throw a stash away.
            IdeErrors.Observe(DropAsync());
            e.Handled = true;
        }
    }

    bool IOwnKeys.TakesKey(KeyEventArgs e) => ListKeys.Removes(e);

    private static Button Action(Words label, Func<Task> run, bool primary = false)
    {
        Button button = new() { [ShownWords.ContentProperty] = label };
        if (primary)
        {
            button.Classes.Add(StyleClasses.Primary);
        }
        button.Click += (_, _) => IdeErrors.Observe(run());
        return button;
    }

    /// <summary>A stash's row: its message, and the branch it was made on and when at the right, muted, as the Commit window lists it.</summary>
    private static Control Row()
    {
        TextBlock when = ListRow.DetailText();
        TextBlock message = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        ShrinkingRow row = new() { Height = ListRow.Height, Margin = ListRow.Inset, Children = { message, when } };
        return row.Showing<StashInfo>(stash =>
        {
            ShownWords.Set(when, TextBlock.TextProperty, ToolWindows.StashesView.Made(stash));
            message.Text = stash.Said.Message;
        });
    }
}
