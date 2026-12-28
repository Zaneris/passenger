using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Passenger.App.Explorer;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Workspace;

namespace Passenger.App;

/// <summary>A project as a list or a drop-down names it wherever one is chosen (Find in Files' scope, a run configuration's
/// project, Add Reference and the other check rows of projects, the NuGet and Migrations windows'): the icon of what it
/// builds in its project file's tint, then its name, cut short with an ellipsis where it has no more room, a screen reader
/// hearing its kind after it, as the Solution view draws and names its row (<see cref="FileIcons.ProjectKey"/>,
/// <see cref="ProjectKinds.Said"/>); a row it sits in is named by it. Made once with its row and shown another project, a
/// file that is none (an assembly) by its file's icon, or plain words, in place.</summary>
public sealed class ProjectLabel : DockPanel
{
    private readonly RowIcon icon = new() { Margin = new Thickness(0, 0, Gaps.Small, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock name = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock beside = ListRow.BesideText();

    /// <param name="cutInMiddle">Whether a name with no room keeps its first letters and its end, which tell apart projects
    /// whose names begin alike, listed side by side.</param>
    public ProjectLabel(bool cutInMiddle = false)
    {
        name.TextTrimming = ListRow.CutOf(cutInMiddle);
        SetDock(icon, Dock.Left);
        SetDock(beside, Dock.Right);
        beside.IsVisible = false;
        Children.Add(icon);
        Children.Add(beside);
        Children.Add(name);
    }

    /// <summary>The words it shows.</summary>
    public string? Text => name.Text;

    /// <summary>Shows a list's project by its name with what tells it apart from another of it, or where <paramref name="item"/> is
    /// none, the words listed in its place, words of Passenger's own said again as the language changes.</summary>
    public void Show(object? item)
    {
        if (item is ListedProject listed)
        {
            Show(listed);
            return;
        }
        if (item is Words words)
        {
            ShownWords.Set(name, TextBlock.TextProperty, words);
            icon.IsVisible = false;
            beside.IsVisible = false;
            ShownWords.SetName(this, words);
            return;
        }
        Show(null, item?.ToString() ?? string.Empty);
    }

    /// <summary>Shows a list's project, <paramref name="detail"/>, what else there is to say of it, after what tells it apart.</summary>
    public void Show(ListedProject listed, Words? detail = null) =>
        Show(listed.Project, listed.Project.Name, listed.Apart is not { } apart ? detail : detail is null ? Words.Verbatim(apart) : Clauses.Beside(apart, detail));

    /// <summary>Shows words, a project's icon before them where one is given, which a screen reader hears its kind after, and
    /// <paramref name="detail"/>, what else there is to say of it, muted after its name.</summary>
    public void Show(ProjectModel? project, string words, Words? detail = null)
    {
        ShownWords.Set(beside, TextBlock.TextProperty, detail);
        beside.IsVisible = detail is not null;
        ShownWords.Set(name, TextBlock.TextProperty, Words.Verbatim(words));
        icon.IsVisible = project is not null;
        if (project is null)
        {
            ShownWords.SetName(this, Words.Verbatim(words));
            return;
        }
        ProjectKind kind = ProjectKinds.Of(project);
        icon.DataKey = FileIcons.ProjectKey(project.Path, kind);
        icon.ForegroundKey = FileIcons.FileBrushKey(project.Path);
        Words said = ProjectKinds.Said(words, kind);
        ShownWords.SetName(this, detail is null ? said : Words.Joined(", ", said, detail));
    }

    /// <summary>Shows words for a file that is no project (an assembly Add Reference lists), its icon before them as the
    /// Explorer draws the file.</summary>
    public void ShowFile(string file, string words)
    {
        ShownWords.Set(name, TextBlock.TextProperty, Words.Verbatim(words));
        beside.IsVisible = false;
        icon.IsVisible = true;
        icon.DataKey = FileIcons.FileKey(file);
        icon.ForegroundKey = FileIcons.FileBrushKey(file);
        ShownWords.SetName(this, Words.Verbatim(words));
    }
}
