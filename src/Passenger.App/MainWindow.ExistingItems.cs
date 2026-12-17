using Passenger.App.Editors;
using Passenger.App.Explorer;
using Passenger.Core;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App;

/// <summary>Add Existing Item on a project or a folder of one: the files the person picks in the system's panel come into
/// the project there, those already in the folder where they are, the rest copied in or linked from where they are by one
/// answer for them all, a project listing its files one by one given an item for each, as one command Undo takes back
/// whole. A solution folder lists what is picked (<see cref="AddExistingItemsAsync(string)"/>). A file the Explorer makes in
/// such a project (New Item, Add's New, a copy pasted or dropped) is given its item alike (<see cref="IntoListing"/>).</summary>
public partial class MainWindow
{
    /// <summary>Add Existing Item on the row it was asked of: a solution folder lists the files picked, a project or a folder
    /// of one takes them in.</summary>
    private async Task AddExistingItemsAsync(ExplorerNode row)
    {
        if (row is { Kind: NodeKind.SolutionFolder, SolutionPath: { } listing })
        {
            await AddExistingItemsAsync(listing);
        }
        else if (ItemsGoInto(row) is var (project, into))
        {
            await AddExistingItemsAsync(project, into);
        }
    }

    /// <summary>Why Add Existing Item takes nothing in on a row: one that is no solution folder, project or folder of one, a
    /// shared project's, a NuGet package's folder, or a project whose file is read-only; null where it takes files in.</summary>
    private Words? WhyNoExistingItem(ExplorerNode row)
    {
        if (row is { Kind: NodeKind.SolutionFolder, SolutionPath: not null })
        {
            return null;
        }
        if (SharedTaking(row) is { } shared)
        {
            return Refusals.ExistingItemsNotShared(Path.GetFileNameWithoutExtension(shared), ActionTitles.IncludeInProject);
        }
        return ItemsGoInto(row) is var (project, into) ? row.KeptOutOf(into) ?? Refusals.ReadOnlyProject(project.Path) : WindowWords.ItemGoesInProjectOrSolutionFolder;
    }

    /// <summary>Whether a row's Add menu offers Existing Item: a project's or a folder of one, a shared project's too, which
    /// greys it saying why.</summary>
    private bool TakesExistingItems(ExplorerNode row) => ItemsGoInto(row) is not null || SharedTaking(row) is not null;

    /// <summary>The project a row's files come into and the folder they go in: a project's own folder, or a folder of one;
    /// null for every other row, a file-based program's and a shared project's.</summary>
    private (ProjectModel Project, string Folder)? ItemsGoInto(ExplorerNode row) => row switch
    {
        { Kind: NodeKind.Project, Path: { } file, IsShared: false, IsProgram: false } =>
            (session.Workspace?.Projects.FirstOrDefault(p => PathNames.Same(p.Path, file)) ?? ProjectModel.Unevaluated(file), Path.GetDirectoryName(file)!),
        { Kind: NodeKind.Folder, Path: { } folder } when session.SharedProjectOf(folder) is null && ProjectOf(folder) is { IsProgram: false } owner => (owner, folder),
        _ => null,
    };

    /// <summary>The shared project a row is, or whose folder it is; null for every other row.</summary>
    private string? SharedTaking(ExplorerNode row) => row switch
    {
        { IsShared: true, Path: { } shared } => shared,
        { Kind: NodeKind.Folder, Path: { } folder } => session.SharedProjectOf(folder),
        _ => null,
    };

    /// <summary>The files picked taken into a project at a folder of it: one in that folder where it is, the rest, once asked,
    /// copied in (a name taken there asked of first) or linked from where they are with what is nested under each, but one
    /// the project holds or on a share; each given an item, a copy only where the project lists its files one by one. One
    /// command Undo takes back whole; the last added chosen in the Explorer, the status bar saying what came in and what not.</summary>
    private async Task AddExistingItemsAsync(ProjectModel project, string into)
    {
        string named = PathNames.Same(into, project.Folder) ? project.Name : Path.GetFileName(into);
        IReadOnlyList<string> picked = await PickFiles(WindowWords.AddExistingItemTo(named), null, true);
        if (picked.Count == 0)
        {
            return;
        }
        into = PathNames.Canonical(into);
        List<string> files = [.. picked.Select(PathNames.Canonical).Distinct(PathNames.Comparer)];
        List<string> outside = [.. files.Where(f => !PathNames.IsUnder(f, into))];
        bool copying = false;
        if (outside.Count > 0)
        {
            Words copy = WindowWords.CopyHereAnswer;
            Dictionary<Words, Words> refused = Directory.Exists(into) ? [] : new() { [copy] = WindowWords.OnlyLinksShowThere(named) };
            Words? answer = await new ChoiceDialog(WindowWords.AddExistingItemTitle,
                WindowWords.CopyOrLinkAsked(outside.Count, Plural.Listed(Words.Names(outside.Select(Path.GetFileName).OfType<string>())), named, project.Name),
                [copy, WindowWords.AddAsLinkAnswer], refused.Count == 0 ? copy : WindowWords.AddAsLinkAnswer, refused: refused).ShowDialog<Words?>(this);
            if (answer is null)
            {
                return;
            }
            copying = answer == copy;
        }
        using CommandHistory.Recording recording = Editors.Commands.RecordWrites(WindowWords.AddExistingItemCommand(Plural.Listed(Words.Names(files.Select(Path.GetFileName).OfType<string>()))));
        string text = await BackgroundWork.Run(() => FileText.Load(project.Path)?.Text ?? string.Empty);
        List<string> added = [];
        List<Words> said = [];
        List<AddedItem> items = [];
        foreach (string file in files.Where(f => PathNames.IsUnder(f, into)))
        {
            Take(file, link: null);
        }
        if (copying)
        {
            (IReadOnlyList<string> copies, Words? copied) = await PutWithinAsync(outside, into, copy: true, recording);
            if (copied is not null)
            {
                said.Add(copied);
            }
            // A copy is new to the project: the copy itself gave it an item where the project lists its files one by one.
            added.AddRange(copies);
        }
        else if (outside.Count > 0)
        {
            HashSet<string> going = new(PathNames.NamesIn(into));
            foreach (string file in outside.Concat(DependentsOf(outside).Values.SelectMany(d => d)).Distinct(PathNames.Comparer))
            {
                string name = Path.GetFileName(file);
                Words? unlinked = !FoundPaths.Askable(file, Folder is { } open ? [open] : []) ? Refusals.LinkedOnShare(name)
                    : Taken(into, name) ?? (going.Add(name) ? null : WindowWords.NameOfAnotherGoing(name));
                if (unlinked is not null)
                {
                    said.Add(unlinked);
                    continue;
                }
                Take(file, Path.GetRelativePath(project.Folder, Path.Combine(into, name)));
            }
        }
        if (items.Count > 0 && await ChangeFileAsync([project.Path], () => ProjectEdits.AddItems(project.Path, items), recording) is { } unwritten)
        {
            status.Text = WindowWords.ProjectNotChanged(project.Name, await recording.TakenBackAsync(unwritten));
            return;
        }
        if (added.Count > 0)
        {
            Explorer.Reveal(added[^1]);
            said.Insert(0, WindowWords.AddedToProject(Plural.Listed(Words.Names(added.Select(Path.GetFileName).OfType<string>())), project.Name));
        }
        status.Text = Joined(said) ?? string.Empty;

        // A file the project holds already is said so; any other is given its item, one its wildcards take back once unremoved.
        void Take(string file, string? link)
        {
            if (ExistingItems.Holds(project, text, file))
            {
                said.Add(WindowWords.AlreadyInProject(Path.GetFileName(file), project.Name));
                return;
            }
            string type = ExistingItems.TypeOf(project, file);
            items.Add(new AddedItem(type, file, link, Wildcarded: link is null && !ExistingItems.ListsOneByOne(project, text, type)));
            added.Add(file);
        }
    }

    /// <summary>Whether any of these files lies in a project that takes files of its type only by an item naming each
    /// (<see cref="ExistingItems.ListsOneByOne"/>) and names it nowhere yet.</summary>
    private bool InListing(IReadOnlyCollection<string> made) => Listing(made).Any();

    /// <summary>Files made in projects that take files of their type only by an item naming each written into them, as Add
    /// Existing Item writes a copy's, as part of the command recording them: null once written, else why not.</summary>
    private Words? IntoListing(IReadOnlyCollection<string> made, CommandHistory.Recording recording)
    {
        foreach ((string project, IReadOnlyList<AddedItem> items) in Listing(made))
        {
            try
            {
                recording.Watch(project);
                if (SaveBeforeWriting([project]) is { } unsaved)
                {
                    return WindowWords.FilesNotFollowed(Path.GetFileName(project), unsaved);
                }
                if (ProjectEdits.AddItems(project, items) is { } refused)
                {
                    return WindowWords.FilesNotFollowed(Path.GetFileName(project), refused);
                }
                // Open, it takes the text now, inside the command, so the command's undo takes it back too.
                FollowWritten([project]);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return WindowWords.FilesNotFollowed(Path.GetFileName(project), RefusedException.Of(error));
            }
        }
        return null;
    }

    /// <summary>The items files made need, by the project whose folder holds them: one for each a project taking its type
    /// only by items naming each does not hold yet, a shared project's and a file-based program's aside; a file nested by
    /// name under another made beside it depending on that one, as Visual Studio's templates write a code-behind's.</summary>
    private IEnumerable<(string Project, IReadOnlyList<AddedItem> Items)> Listing(IReadOnlyCollection<string> made)
    {
        foreach (IGrouping<string, (string File, ProjectModel Project)> owned in made.Select(f => (File: f, Project: ProjectOf(f)))
            .Where(o => o.Project is { IsProgram: false } && SharedItemsOf(o.File) is null).Select(o => (o.File, Project: o.Project!))
            .GroupBy(o => o.Project.Path, PathNames.Comparer))
        {
            ProjectModel project = owned.First().Project;
            string text = Editors.TextOf(project.Path)?.ToString() ?? string.Empty;
            List<AddedItem> items = [];
            // Asked once a type: each asking reads every item the project holds and names.
            Dictionary<string, bool> listsOneByOne = new(StringComparer.OrdinalIgnoreCase);
            foreach (IGrouping<string, string> beside in owned.Select(o => o.File).GroupBy(f => Path.GetDirectoryName(f)!, PathNames.Comparer))
            {
                IReadOnlyDictionary<string, string> parents = FileNesting.Parents([.. beside], new Dictionary<string, string>(), byName: true);
                foreach (string file in beside)
                {
                    string type = ExistingItems.TypeOf(project, file);
                    if (!listsOneByOne.TryGetValue(type, out bool listed))
                    {
                        listsOneByOne[type] = listed = ExistingItems.ListsOneByOne(project, text, type);
                    }
                    if (listed && !ExistingItems.Holds(project, text, file))
                    {
                        items.Add(new AddedItem(type, file, DependentUpon: parents.TryGetValue(file, out string? parent) ? Path.GetFileName(parent) : null));
                    }
                }
            }
            if (items.Count > 0)
            {
                yield return (project.Path, items);
            }
        }
    }
}
