using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.App.Navigation;
using Passenger.Editor;

namespace Passenger.App.ToolWindows;

/// <summary>The Bookmarks window: every bookmark with its file, line and the line's text, in the order they were
/// set; a double-click or Enter goes there, Delete takes it away. It shows the open folder's (<see cref="Bind"/>).</summary>
public sealed class BookmarksView : DockPanel
{
    private BookmarkStore store;
    private readonly Func<string, int, string> lineText;
    private readonly ListBox list;
    private readonly EmptyState placeholder;

    public BookmarksView(BookmarkStore bookmarks, Func<string, int, string> lineText)
    {
        store = bookmarks;
        this.lineText = lineText;
        list = new ListBox
        {
            Classes = { StyleClasses.Tree },
        };
        ReusedRows.Use(list, Row);
        ListKeys.Act(list, new ListActs
        {
            Open = Go,
            Source = Go,
            Remove = () =>
            {
                if (list.SelectedItem is Bookmark gone)
                {
                    store.Remove(gone);
                }
            },
        });
        placeholder = new EmptyState(ToolWindowWords.BookmarksShownHere);
        placeholder.Offer(AppActions.ToggleBookmark, ActionTitles.ToggleBookmark);
        placeholder.ActionRequested += (_, action) => ActionRequested?.Invoke(this, action);
        Children.Add(new Panel { Children = { list, placeholder } });
        store.Changed += OnChanged;
        ListMenus.Attach(list, () => list.SelectedItem is not Bookmark chosen ? [] :
        [
            ListMenus.Source(Go),
            ListMenus.Remove(ToolWindowWords.RemoveBookmark, () => store.Remove(chosen)),
        ]);
        Refresh();
    }

    /// <summary>A bookmark to go to.</summary>
    public event EventHandler<Bookmark>? GoToRequested;

    /// <summary>An action its empty state's link asks the window for.</summary>
    public event EventHandler<string>? ActionRequested;

    /// <summary>Shows another folder's bookmarks from now on, its session's in place of the last's.</summary>
    public void Bind(BookmarkStore next)
    {
        store.Changed -= OnChanged;
        store = next;
        store.Changed += OnChanged;
        Refresh();
    }

    private void OnChanged(object? sender, string path) => Refresh();

    public IReadOnlyList<Bookmark> Rows => list.ItemsSource as IReadOnlyList<Bookmark> ?? [];

    private void Refresh()
    {
        list.ItemsSource = store.All.ToList();
        placeholder.IsVisible = store.All.Count == 0;
    }

    private void Go()
    {
        if (list.SelectedItem is Bookmark bookmark)
        {
            GoToRequested?.Invoke(this, bookmark);
        }
    }

    /// <summary>A bookmark's row: its file and line, then the line's code, muted.</summary>
    private Control Row()
    {
        TextBlock where = new() { Classes = { StyleClasses.Strong }, Width = 200, VerticalAlignment = VerticalAlignment.Center };
        TextBlock text = new TextBlock { Classes = { StyleClasses.Code }, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        text.Classes.Add(StyleClasses.Muted);
        // The line takes what the row leaves, so a narrow window ends it in an ellipsis rather than cutting it off.
        DockPanel.SetDock(where, Dock.Left);
        DockPanel row = new() { Height = ListRow.Height, Margin = new Thickness(Gaps.Normal, 0), Children = { where, text } };
        return row.Showing<Bookmark>(bookmark =>
        {
            where.Text = bookmark.Mnemonic is { } digit ? string.Create(CultureInfo.InvariantCulture, $"{digit}  {bookmark.Name}:{bookmark.Line + 1}") : string.Create(CultureInfo.InvariantCulture, $"{bookmark.Name}:{bookmark.Line + 1}");
            text.Text = lineText(bookmark.Path, bookmark.Line).Trim();
        });
    }
}
