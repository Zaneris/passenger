using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Passenger.App.Packages;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Packages;
using Passenger.Workspace;

namespace Passenger.App.ToolWindows;

/// <summary>A package whose versions are its frameworks' own (<see cref="FrameworkVersions"/>): a line for each under it, in the
/// Updates tab's list with what it moves to, and under each project with the button that moves it alone.</summary>
public sealed partial class NuGetView
{
    /// <summary>A line for each framework's version under a package's row: the frameworks, the version, and the one it moves to,
    /// none where it is the newest of its line, so one look tells all that is behind.</summary>
    private static void ShowFrameworks(StackPanel under, IReadOnlyList<FrameworkVersion> own)
    {
        while (under.Children.Count < own.Count)
        {
            // The place of the package's icon, so its frameworks start where its name does.
            RowIcon blank = new() { Margin = new Thickness(Gaps.Small, 0, Gaps.Small, 0) };
            under.Children.Add(new ShrinkingRow { Height = ListRow.Height, Children = { blank, new TextBlock { VerticalAlignment = VerticalAlignment.Center }, ListRow.BesideText() } });
        }
        for (int i = 0; i < under.Children.Count; i++)
        {
            ShrinkingRow line = (ShrinkingRow)under.Children[i];
            line.IsVisible = i < own.Count;
            if (i < own.Count)
            {
                ShownWords.Set(line.Children[1], TextBlock.TextProperty, Words.Verbatim(own[i].Named));
                ShownWords.Set(line.Children[2], TextBlock.TextProperty, Moving(own[i].At, own[i].MovesTo));
            }
        }
    }

    /// <summary>A version, and the one it is moved to.</summary>
    private static Words Moving(InstalledVersion at, string? to)
    {
        Words version = Words.Verbatim(at.Shown ?? string.Empty);
        return to is null ? version : ToolWindowWords.VersionMovesTo(version, Words.Verbatim(to));
    }

    /// <summary>A framework's line under a project: its version with the one it moves to, and the button that moves it alone, to
    /// the version the person picked, else to the newest of its line; none where it has that.</summary>
    private ProjectLine FrameworkLine(ProjectModel project, PackageRow row, FrameworkVersion own)
    {
        ProjectLabel name = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(RowIcon.Size + Gaps.Small, 0, 0, 0) };
        name.Show(Words.Verbatim(own.Named));
        string? to = PickedOf(row) ?? FrameworkVersions.Moving(row.Own, Offers).First(v => v.File == own.File && v.Line == own.Line).MovesTo;
        Button? moving = to is not null && MoveTo(to, [own.At]) is PackageMove move and not PackageMove.None
            ? Action(Moved(move, to, [own.At]), putsIn: true, () => MoveInFrameworkAsync(project, row, own, to),
                ToolWindowWords.MovesFramework(Words.Verbatim(row.Id), Words.Verbatim(to), Words.Verbatim(own.Named), Words.Verbatim(System.IO.Path.GetFileName(own.File))), WhyNotFor(row, to, own.Frameworks)) : null;
        bool vulnerable = own.At.Version is { } held && Known.Of(row.Id, held).Count > 0;
        TextBlock version = VersionShown(Moving(own.At, moving is null ? null : to), null, vulnerable);
        // Two versions stand here where a project's line has one.
        version.MaxWidth = VersionsLeast;
        return new ProjectLine(name, version, MarkSlot(), null, moving, null, []);
    }

    /// <summary>Moves a framework's version of a package alone, in the element it is written in.</summary>
    private async Task<bool> MoveInFrameworkAsync(ProjectModel project, PackageRow row, FrameworkVersion own, string version) =>
        Said(await model.MoveInFrameworksAsync(project, [(row.Id, version, own.Frameworks)]));
}
