using Passenger.App.Editors;
using Passenger.App.Explorer;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App;

/// <summary>A project that names its files one by one (one of no SDK, or with its SDK's wildcards turned off) takes each file
/// the window makes in its folder (a new file or item, a paste or a drop, a refactoring's) by an item of its own
/// (<see cref="ExistingItems.Needed"/>), written within the command that made the file, so one Undo takes back both; a file
/// or folder the window deletes there goes from its items the same way, as its build fails on one that isn't there.</summary>
public partial class MainWindow
{
    /// <summary>Files made given the items they need to be in their projects, a shared project's in its items file
    /// (<see cref="IntoShared"/>), as part of the command recording them: null once written, else why not.</summary>
    private Words? IntoProjects(IReadOnlyCollection<string> made, CommandHistory.Recording recording) => IntoShared(made, recording) ?? IntoListing(made, recording);

    /// <summary>Files and folders deleted taken out of the projects that name them, a shared project's out of its items file
    /// (<see cref="OutOfShared"/>), as part of the command recording them: null once written, else why not.</summary>
    private Words? OutOfProjects(IReadOnlyCollection<string> gone, CommandHistory.Recording recording) => OutOfShared(gone, recording) ?? OutOfListing(gone, recording);

    private Words? OutOfListing(IReadOnlyCollection<string> gone, CommandHistory.Recording recording)
    {
        foreach (IGrouping<ProjectModel, string> held in gone.Where(g => SharedItemsOf(g) is null && !WorkspaceModel.IsProjectFile(g)).Select(g => (Path: g, Project: ProjectOf(g)))
            .Where(g => g.Project is { IsProgram: false } && Below(g.Path, g.Project.Folder)).GroupBy(g => g.Project!, g => g.Path).ToList())
        {
            if (!File.Exists(held.Key.Path) || UnityProject.IsProject(held.Key.Folder) || Editors.TextOf(held.Key.Path)?.ToString() is not { } text)
            {
                continue;
            }
            string[] named = [.. held.Where(g => ExistingItems.ListsOneByOne(held.Key, text, MSBuildNames.Compile) || ExistingItems.ListsOneByOne(held.Key, text, ExistingItems.TypeOf(held.Key, g)))];
            if (named.Length > 0 && SharedProjects.WithRemoved(text, held.Key.Path, named) != text && KeepItems(held.Key.Path, named, recording, SharedProjects.Remove) is { } refused)
            {
                return refused;
            }
        }
        return null;
    }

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
            // Under a file the project had already too: a form's .resx, made once the form has its first picture.
            ILookup<string?, string> had = (held.Key.Evaluated?.Items ?? []).Select(i => i.Path).ToLookup(Path.GetDirectoryName, PathNames.Comparer);
            Dictionary<string, string> parents = held.GroupBy(Path.GetDirectoryName, PathNames.Comparer)
                .SelectMany(folder => FileNesting.Parents([.. folder.Union(had[folder.Key], PathNames.Comparer)], project: null, byName: true).Where(p => folder.Contains(p.Key, PathNames.Comparer)))
                .ToDictionary(p => p.Key, p => p.Value, PathNames.Comparer);
            if (ExistingItems.Needed(held.Key, text, [.. held], parents) is { Count: > 0 } items)
            {
                yield return (held.Key.Path, items);
            }
        }
    }
}
