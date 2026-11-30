using Passenger.App.Explorer;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App;

/// <summary>A project's references to the solution's other projects, and its imports of the solution's shared projects:
/// Add, Reference... (and Add Reference... on its Dependencies) checks and unchecks them in <see cref="AddReferenceDialog"/>,
/// and Remove on one under Dependencies takes it out. Each changes the project file's text through <see cref="ProjectEdits"/>, and the solution is read
/// again, so the Explorer's Dependencies, Build and the language server (which reloads a project file that changes)
/// follow.</summary>
public partial class MainWindow
{
    /// <summary>The dialog over the solution's other projects, then its shared projects, those the project references or
    /// imports checked; OK makes the project reference and import just those. A file-based program is no project file a
    /// reference can name, so it is never offered. Null, saying why, when there is no other project.</summary>
    public AddReferenceDialog? ShowAddReference(string project)
    {
        string name = Path.GetFileNameWithoutExtension(project);
        IReadOnlyList<ProjectModel> all = session.Workspace?.Projects ?? [];
        List<ProjectModel> others = [.. all.Where(p => !p.IsProgram && !PathNames.Same(p.Path, project)).OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)];
        List<string> shared = [.. (session.Workspace?.SharedProjects ?? []).OrderBy(Path.GetFileNameWithoutExtension, StringComparer.OrdinalIgnoreCase)];
        if (others.Count + shared.Count == 0)
        {
            status.Text = WindowWords.NoOtherProjectToReference(name).Shown;
            return null;
        }
        HashSet<string> referenced = new(all.FirstOrDefault(p => PathNames.Same(p.Path, project))?.ProjectReferences ?? [], StringComparer.Ordinal);
        HashSet<string> imported = new(ImportedShared(project), StringComparer.Ordinal);
        HashSet<string> dependents = ProjectModel.Dependents(all, project);
        AddReferenceDialog dialog = new(name, [.. others.Select(p => new ReferenceChoice(p, InFolder(p.Path), referenced.Contains(p.Path), dependents.Contains(p.Path))),
            .. shared.Select(p => new ReferenceChoice(ProjectModel.Unevaluated(p), WindowWords.SharedIn(InFolder(p)).Shown, imported.Contains(p), circular: false))]);
        IdeErrors.Observe(ApplyAsync());
        return dialog;

        async Task ApplyAsync()
        {
            if (await dialog.ShowDialog<IReadOnlyList<string>?>(this) is { } chosen)
            {
                await SetReferencesAsync(project, chosen);
            }
        }
    }

    /// <summary>Makes a project reference the solution's projects given and no others of them: those not referenced yet are
    /// added, those no longer given taken out, as one command Undo takes back. Null once done and landed, else why not,
    /// which the status bar says too.</summary>
    public async Task<Words?> SetReferencesAsync(string project, IReadOnlyCollection<string> wanted)
    {
        string name = Path.GetFileNameWithoutExtension(project);
        IReadOnlyList<string> had = session.Workspace?.Projects.FirstOrDefault(p => PathNames.Same(p.Path, project))?.ProjectReferences ?? [];
        List<string> adding = [.. wanted.Where(w => !SharedProjects.Is(w) && !had.Any(h => PathNames.Same(h, w)))];
        // Only the solution's own projects are the dialog's to take out; a reference to one outside it stays.
        List<string> removing = [.. had.Where(h => !wanted.Any(w => PathNames.Same(h, w)) && (session.Workspace?.Projects.Any(p => PathNames.Same(p.Path, h)) ?? false))];
        IReadOnlyList<string> imported = ImportedShared(project);
        List<string> importing = [.. wanted.Where(w => SharedProjects.Is(w) && !imported.Any(i => PathNames.Same(i, w)))];
        List<string> dropping = [.. imported.Where(i => !wanted.Any(w => PathNames.Same(i, w)))];
        if (adding.Count + removing.Count + importing.Count + dropping.Count == 0)
        {
            return null;
        }
        List<Words> said = [];
        // The project file's last write holds every change, so once it never lands none of them is made.
        Words? refused = await ChangeFileAsync(WindowWords.ChangeReferencesCommand(name), [project], () =>
        {
            foreach (string added in adding)
            {
                said.Add((Words?)ProjectEdits.AddReference(project, added) ?? WindowWords.ReferenceAdded(Path.GetFileNameWithoutExtension(added), name));
            }
            foreach (string removed in removing)
            {
                said.Add((Words?)ProjectEdits.RemoveReference(project, removed) ?? WindowWords.ReferenceRemoved(Path.GetFileNameWithoutExtension(removed), name));
            }
            foreach (string shared in importing)
            {
                said.Add((Words?)ProjectEdits.AddSharedImport(project, SharedProjects.ItemsFileOf(shared)) ?? WindowWords.Imports(name, Path.GetFileNameWithoutExtension(shared)));
            }
            foreach (string shared in dropping)
            {
                said.Add((Words?)ProjectEdits.RemoveSharedImport(project, SharedProjects.ItemsFileOf(shared)) ?? WindowWords.NoLongerImports(name, Path.GetFileNameWithoutExtension(shared)));
            }
            return null;
        });
        if (refused is not null)
        {
            said = [WindowWords.ProjectNotChanged(name, refused)];
        }
        ReloadSolution();
        status.Text = Joined(said)?.Shown ?? string.Empty;
        return refused;
    }

    /// <summary>The solution's shared projects whose items file a project imports, as last evaluated.</summary>
    private IReadOnlyList<string> ImportedShared(string project)
    {
        HashSet<string> items = new((session.Workspace?.Projects.FirstOrDefault(p => PathNames.Same(p.Path, project))?.Evaluated?.Inputs ?? [])
            .Select(i => i.Path).Where(SharedProjects.IsItemsFile), PathNames.Comparer);
        return [.. (session.Workspace?.SharedProjects ?? []).Where(s => items.Contains(SharedProjects.ItemsFileOf(s)))];
    }

    /// <summary>Remove on a project reference under Dependencies, once asked: the project file loses it, as one command Undo
    /// takes back.</summary>
    public async Task<bool> RemoveReferenceAsync(string project, string referenced)
    {
        string name = Path.GetFileNameWithoutExtension(project);
        string other = Path.GetFileNameWithoutExtension(referenced);
        if (!await ConfirmAsync(WindowWords.RemoveReferenceTitle, WindowWords.RemoveReferenceAsked(other, name), Passenger.App.Vcs.VcsWords.RemoveAnswer, null))
        {
            return false;
        }
        Words? problem = await ChangeFileAsync(WindowWords.RemoveReferenceCommand(other, name), [project], () => ProjectEdits.RemoveReference(project, referenced));
        if (problem is null)
        {
            ReloadSolution();
        }
        status.Text = (problem is null ? WindowWords.ReferenceRemoved(other, name) : WindowWords.ProjectNotChanged(name, problem)).Shown;
        return problem is null;
    }
}
