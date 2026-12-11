using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Passenger.App.Navigation;
using Passenger.Editor;

namespace Passenger.App.ToolWindows;

/// <summary>The Bookmarks window: every bookmark with its file (told apart from another of its name among them), line and
/// the line's text, in the order they were set; a double-click or Enter goes there, Delete takes it away. It shows the open
/// folder's (<see cref="Bind"/>).</summary>
public sealed class BookmarksView : DockPanel
{
    private BookmarkStore store;
    private readonly Func<string, int, string> lineText;
    private readonly Func<string, string?> projectOf;
    private readonly ListBox list;
    private readonly EmptyState placeholder;

    /// <summary>What tells each bookmark's file apart from another of its name among them, by its path.</summary>
    private IReadOnlyDictionary<string, string> apart = new Dictionary<string, string>();

    /// <param name="projectOf">The name of the project a file is in, by which it is told apart from another of its name.</param>
    public BookmarksView(BookmarkStore bookmarks, Func<string, int, string> lineText, Func<string, string?> projectOf)
    {
        store = bookmarks;
        this.lineText = lineText;
        this.projectOf = projectOf;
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
        apart = Workspace.NamesApart.OfEach(store.All.Select(b => b.Path), projectOf);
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

    /// <summary>A bookmark's row: its file's icon, its file and line ("Program.cs:4", told apart from another of its name as
    /// "Program.cs:4 (Shop.Web)"), then the line's code, muted, which gives way first as the window narrows.</summary>
    private Control Row()
    {
        RowIcon icon = new() { Margin = new Thickness(0, 0, Gaps.Small, 0), VerticalAlignment = VerticalAlignment.Center };
        TextBlock where = new() { Classes = { StyleClasses.Strong }, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, Gaps.Wide, 0) };
        TextBlock text = new TextBlock { Classes = { StyleClasses.Code }, VerticalAlignment = VerticalAlignment.Center };
        text.Classes.Add(StyleClasses.Muted);
        ShrinkingRow row = new() { Height = ListRow.Height, Margin = new Thickness(Gaps.Normal, 0), Children = { icon, where, text } };
        return row.Showing<Bookmark>(bookmark =>
        {
            icon.DataKey = Explorer.FileIcons.FileKey(bookmark.Path);
            icon.ForegroundKey = Explorer.FileIcons.FileBrushKey(bookmark.Path);
            Passenger.Core.Words place = Passenger.Core.Words.Verbatim(string.Create(CultureInfo.InvariantCulture, $"{bookmark.Name}:{bookmark.Line + 1}"));
            Passenger.Core.Words told = apart.TryGetValue(bookmark.Path, out string? apartBy) ? Editors.EditorWords.FileToldApart(place, Passenger.Core.Words.Verbatim(apartBy)) : place;
            ShownWords.Set(where, TextBlock.TextProperty, bookmark.Mnemonic is { } digit ? Passenger.Core.Words.Joined("  ", Passenger.Core.Words.Verbatim(digit.ToString()), told) : told);
            text.Text = lineText(bookmark.Path, bookmark.Line).Trim();
        });
    }
}
