using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.App.Workspace;

namespace Passenger.App.Editors;

/// <summary>The tabs a group's strip has no room to show, in its order, each by its tab's icon and title (told apart from
/// another tab's of its name) and its file's folder: a name typed narrows them, Up and Down move, Enter or a click goes to the
/// one chosen, Escape leaves.</summary>
public sealed class HiddenTabsPopup : SearchPopup<HiddenTab>
{
    private readonly IReadOnlyList<HiddenTab> hidden;

    /// <param name="titleOf">A tab's title as the list names it (<see cref="EditorArea.ListedTitle"/>).</param>
    public HiddenTabsPopup(IReadOnlyList<OpenDocument> documents, string? root, Func<OpenDocument, string> titleOf)
        : base(EditorWords.HiddenTabsCounted(documents.Count), EditorWords.AFilesName, PopupFrame.Medium)
    {
        hidden = [.. documents.Select(d => new HiddenTab(d, titleOf(d), root is null ? string.Empty : Path.GetDirectoryName(Core.PathNames.Shown(d.Path, root)) ?? string.Empty))];
        QueryChanged();
    }

    protected override void QueryChanged()
    {
        string typed = Query.Trim();
        Show([.. hidden.Where(h => h.Name.Contains(typed, StringComparison.OrdinalIgnoreCase))], EditorWords.NoHiddenTabHolds);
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
        RowIcon icon = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, Gaps.Normal, 0), [DockPanel.DockProperty] = Dock.Left };
        TextBlock name = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        TextBlock after = ListRow.DetailText();
        DockPanel row = new() { Height = ListRow.Height, Children = { icon, after, name } };
        return row.Showing<T>(item => show(item, icon, name, after));
    }
}

/// <summary>A hidden tab's row: its document, named as a list of the tabs names it, and its file's folder in the open one.</summary>
public sealed record HiddenTab(OpenDocument Document, string Name, string Folder)
{
    public string IconKey => Document.IconKey;
    public string IconBrushKey => Document.IconBrushKey;
}
