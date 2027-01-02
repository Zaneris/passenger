using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Vcs;

namespace Passenger.App.Vcs;

/// <summary>The line of a row changed files sit under, in the Commit window and a revision's files (<see cref="ChangedFileList"/>):
/// a folder's icon, its name (or a group's), how many files are under it and the lines they add and remove together, kept
/// whole as the name is cut.</summary>
public sealed class FolderLine
{
    /// <param name="after">What the line shows after its count, its owner's own, kept whole.</param>
    public FolderLine(params Control[] after)
    {
        Count.Classes.Add(StyleClasses.Muted);
        ShrinkingRow.SetKeepsWidth(Count, true);
        Line = new ShrinkingRow { Children = { Icon, Name, Count, Lines } };
        foreach (Control part in after)
        {
            ShrinkingRow.SetKeepsWidth(part, true);
            Line.Children.Add(part);
        }
    }

    public ShrinkingRow Line { get; }

    public RowIcon Icon { get; } = new() { Margin = new Thickness(0, 0, Gaps.Small, 0) };

    public TextBlock Name { get; } = new() { VerticalAlignment = VerticalAlignment.Center };

    public TextBlock Count { get; } = new()
    {
        VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(Gaps.Normal, 0, 0, 0),
        Classes = { StyleClasses.Caption },
    };

    /// <summary>The lines the files under it add and remove, none until they are counted.</summary>
    public LinesText Lines { get; } = new();

    /// <summary>Shows this line in a row, or a file's in its place where the row shows a file, the row heard by the words of
    /// the line shown (<see cref="ReusedRows"/>).</summary>
    public void ShowIn(ChangedFileRow file, bool folder)
    {
        Line.IsVisible = folder;
        file.Line.IsVisible = !folder;
    }

    /// <summary>Shows a folder by its shown name ("src/App"), its icon open or closed, the files under it and their lines.</summary>
    public void ShowFolder(string name, bool open, int files, LinesChanged? lines)
    {
        string last = name[(name.LastIndexOf('/') + 1)..];
        Icon.IsVisible = true;
        Icon.DataKey = Explorer.FileIcons.FolderKey(last, open);
        Icon.ForegroundKey = Explorer.FileIcons.FolderBrushKey(last);
        Show(Words.Verbatim(name), files, lines);
    }

    /// <summary>Shows a group by its name, with no icon, the files under it and their lines.</summary>
    public void ShowGroup(Words name, int files, LinesChanged? lines)
    {
        Icon.IsVisible = false;
        Show(name, files, lines);
    }

    private void Show(Words name, int files, LinesChanged? lines)
    {
        Lines.Lines = lines;
        ShownWords.Set(Name, TextBlock.TextProperty, name);
        ShownWords.Set(Count, TextBlock.TextProperty, ToolWindowWords.FilesCounted(files));
    }
}
