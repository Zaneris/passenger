using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.App.Workspace;
using Passenger.Text;

namespace Passenger.App.Editors;

/// <summary>The tabs a group's strip has no room to show, in its order, each by its tab's icon and title (told apart from
/// another tab's of its name) and its file's folder: a name typed looks through every open tab, those hidden first, as which
/// ones are hidden is what a person doesn't know; Up and Down move, Enter or a click goes to the one chosen, Escape leaves.</summary>
public sealed class HiddenTabsPopup : SearchPopup<ListedTab>
{
    private readonly IReadOnlyList<ListedTab> hidden;
    private readonly IReadOnlyList<ListedTab> all;

    /// <param name="inSight">The other open tabs, listed only once a name is typed.</param>
    /// <param name="tabOf">An open tab as a list names it (<see cref="ListedTab.Of"/>).</param>
    public HiddenTabsPopup(IReadOnlyList<OpenDocument> documents, IReadOnlyList<OpenDocument> inSight, Func<OpenDocument, ListedTab> tabOf)
        : base(EditorWords.HiddenTabsCounted(documents.Count), EditorWords.AFilesName, PopupFrame.Medium)
    {
        hidden = [.. documents.Select(tabOf)];
        all = [.. hidden, .. inSight.Select(tabOf)];
        QueryChanged();
    }

    protected override void QueryChanged()
    {
        string typed = Query.Trim();
        Title = typed.Length == 0 ? EditorWords.HiddenTabsCounted(hidden.Count) : EditorWords.OpenTabs;
        Show(typed.Length == 0 ? hidden : [.. all.Where(tab => FuzzyMatch.Score(typed, tab.Name) is not null)], Navigation.NavigationWords.NothingOpenNamed);
    }

    protected override Control Row() => NamedRow<ListedTab>((tab, icon, name, folder) =>
    {
        icon.DataKey = tab.IconKey;
        icon.ForegroundKey = tab.IconBrushKey;
        name.Text = tab.Name;
        folder.Text = tab.Folder;
    }, tab => tab.Unsaved);

    /// <summary>A row of a list by name (the open tabs', the Switcher's, Go to File's): an icon, a name and its detail at the row's end,
    /// which <paramref name="show"/> fills from each item the list hands the row; after the name a tab's own dot where
    /// <paramref name="unsaved"/> says its file has unsaved changes.</summary>
    internal static Control NamedRow<T>(Action<T, RowIcon, TextBlock, TextBlock> show, Func<T, bool>? unsaved = null)
        where T : class
    {
        RowIcon icon = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, Gaps.Normal, 0) };
        FoundName name = new();
        TextBlock after = ListRow.DetailText(path: true);
        ShrinkingRow row = new() { Height = ListRow.Height, Children = { icon, name, after } };
        if (unsaved is null)
        {
            return row.Showing<T>(item => show(item, icon, name, after));
        }
        Avalonia.Controls.Shapes.Ellipse dot = new() { Classes = { StyleClasses.Modified }, Width = 7, Height = 7, Margin = new Thickness(Gaps.Small, 0, 0, 0) };
        ShrinkingRow.SetKeepsWidth(dot, true);
        row.Children.Insert(2, dot);
        return row.Showing<T>(item =>
        {
            show(item, icon, name, after);
            dot.IsVisible = unsaved(item);
        });
    }
}

/// <summary>An open tab as every list of the tabs names it (those a strip has no room for, the Switcher): told apart from another of its
/// name, with the folder of its file, or of the file its diff is of, from the open one, and whether it has unsaved changes.</summary>
public sealed record ListedTab(OpenDocument Document, string Name, string Folder, bool Unsaved) : INamesFile
{
    public static ListedTab Of(EditorArea editors, OpenDocument document, string? root) => new(document, editors.ListedTitle(document),
        root is null || (document.OfNoFile && document.Diff is null) ? string.Empty : Path.GetDirectoryName(Core.PathNames.Shown(document.Path, root)) ?? string.Empty,
        document.IsModified || document.HasPending);

    public string? NamedFile => Document.FilePath;

    public string IconKey => Document.IconKey;
    public string IconBrushKey => Document.IconBrushKey;
}
