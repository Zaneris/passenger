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
public sealed class HiddenTabsPopup : SearchPopup<HiddenTab>
{
    private readonly IReadOnlyList<HiddenTab> hidden;
    private readonly IReadOnlyList<HiddenTab> all;

    /// <param name="inSight">The other open tabs, listed only once a name is typed.</param>
    /// <param name="titleOf">A tab's title as the list names it (<see cref="EditorArea.ListedTitle"/>).</param>
    public HiddenTabsPopup(IReadOnlyList<OpenDocument> documents, IReadOnlyList<OpenDocument> inSight, string? root, Func<OpenDocument, string> titleOf)
        : base(EditorWords.HiddenTabsCounted(documents.Count), EditorWords.AFilesName, PopupFrame.Medium)
    {
        hidden = [.. documents.Select(Tab)];
        all = [.. hidden, .. inSight.Select(Tab)];
        QueryChanged();

        HiddenTab Tab(OpenDocument d) => new(d, titleOf(d), root is null ? string.Empty : Path.GetDirectoryName(Core.PathNames.Shown(d.Path, root)) ?? string.Empty);
    }

    protected override void QueryChanged()
    {
        string typed = Query.Trim();
        Title = typed.Length == 0 ? EditorWords.HiddenTabsCounted(hidden.Count) : EditorWords.OpenTabs;
        Show(typed.Length == 0 ? hidden : [.. all.Where(tab => FuzzyMatch.Score(typed, tab.Name) is not null)], Navigation.NavigationWords.NothingOpenNamed);
    }

    /// <summary>A tab's row: its icon, its title and its file's folder, muted.</summary>
    protected override Control Row() => TabRow<HiddenTab>((tab, icon, name, folder) =>
    {
        icon.DataKey = tab.IconKey;
        icon.ForegroundKey = tab.IconBrushKey;
        name.Text = tab.Name;
        folder.Text = tab.Folder;
    });

    /// <summary>A row of a list of tabs (the hidden tabs', the Switcher's): an icon, a name and its detail at the row's end,
    /// which <paramref name="show"/> fills from each item the list hands the row.</summary>
    internal static Control TabRow<T>(Action<T, RowIcon, TextBlock, TextBlock> show)
        where T : class
    {
        RowIcon icon = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, Gaps.Normal, 0) };
        FoundName name = new();
        TextBlock after = ListRow.DetailText(path: true);
        ShrinkingRow row = new() { Height = ListRow.Height, Children = { icon, name, after } };
        return row.Showing<T>(item => show(item, icon, name, after));
    }
}

/// <summary>An open tab's row: its document, named as a list of the tabs names it, and its file's folder in the open one.</summary>
public sealed record HiddenTab(OpenDocument Document, string Name, string Folder) : INamesFile
{
    public string? NamedFile => Document.FilePath;

    public string IconKey => Document.IconKey;
    public string IconBrushKey => Document.IconBrushKey;
}
