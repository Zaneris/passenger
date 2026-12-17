using Passenger.App.Editors;
using Passenger.App.Explorer;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App;

/// <summary>A project that names its files one by one (one of no SDK, or with its SDK's wildcards turned off) takes each file
/// the window makes in its folder (a new file or item, a paste or a drop, a refactoring's) by an item of its own
/// (<see cref="ExistingItems.Needed"/>), written within the command that made the file, so one Undo takes back both.</summary>
public partial class MainWindow
{
    /// <summary>Files made given the items they need to be in their projects, a shared project's in its items file
    /// (<see cref="IntoShared"/>), as part of the command recording them: null once written, else why not.</summary>
    private Words? IntoProjects(IReadOnlyCollection<string> made, CommandHistory.Recording recording) => IntoShared(made, recording) ?? IntoListing(made, recording);

    /// <summary>Whether files made at these paths would need items in their projects.</summary>
    private bool NeedsItems(IReadOnlyCollection<string> made) => Needing(made).Any();

    private Words? IntoListing(IReadOnlyCollection<string> made, CommandHistory.Recording recording)
    {
        List<string> written = [];
        foreach ((string project, IReadOnlyList<AddedItem> items) in Needing(made).ToList())
        {
            try
            {
                recording.Watch(project);
                if ((SaveBeforeWriting([project]) ?? ProjectEdits.AddItems(project, items)) is { } refused)
                {
                    return WindowWords.FilesNotFollowed(Path.GetFileName(project), refused);
                }
                // Open, it takes the text now, inside the command, so the command's undo takes it back too.
                FollowWritten([project]);
                written.Add(project);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return WindowWords.FilesNotFollowed(Path.GetFileName(project), RefusedException.Of(error));
            }
        }
        // Now, rather than once the watcher hears the project written, so the Solution view shows them at once.
        if (written.Count > 0 && session.Models.Read(written))
        {
            session.Evaluate();
        }
        return null;
    }

    /// <summary>The items files made at these paths need, by project: none in a file-based program, nor in a project Unity
    /// writes itself, which writes it again once it hears of the file.</summary>
    private IEnumerable<(string Project, IReadOnlyList<AddedItem> Items)> Needing(IReadOnlyCollection<string> made)
    {
        foreach (IGrouping<ProjectModel, string> held in made.Where(m => SharedItemsOf(m) is null && !WorkspaceModel.IsProjectFile(m))
            .Select(m => (Path: m, Project: ProjectOf(m))).Where(m => m.Project is { IsProgram: false } && Below(m.Path, m.Project.Folder)).GroupBy(m => m.Project!, m => m.Path))
        {
            if (UnityProject.IsProject(held.Key.Folder) || Editors.TextOf(held.Key.Path)?.ToString() is not { } text)
            {
                continue;
            }
            Dictionary<string, string> parents = held.GroupBy(Path.GetDirectoryName, PathNames.Comparer)
                .SelectMany(folder => FileNesting.Parents([.. folder], project: null, byName: true)).ToDictionary(p => p.Key, p => p.Value, PathNames.Comparer);
            if (ExistingItems.Needed(held.Key, text, [.. held], parents) is { Count: > 0 } items)
            {
                yield return (held.Key.Path, items);
            }
        }
    }
}
