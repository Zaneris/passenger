using Passenger.App.Explorer;
using Passenger.App.Packages;
using Passenger.Core;
using Passenger.Host;
using Passenger.Workspace;

namespace Passenger.App;

/// <summary>A project's references to the solution's other projects and to assemblies by their files, and its imports of
/// the solution's shared projects: Add, Reference... (and Add Reference... on its Dependencies) checks and unchecks them in
/// <see cref="AddReferenceDialog"/>, its Browse… picking assemblies, and Remove on one under Dependencies takes it out. Each
/// changes the project file's text through <see cref="ProjectEdits"/>, and the solution is read again, so the Explorer's
/// Dependencies, Build and the language server (which reloads a project file that changes) follow.</summary>
public partial class MainWindow
{
    /// <summary>The dialog over the solution's other projects, then its shared projects, then the assemblies the project
    /// references by their files, those it references or imports checked; OK makes the project reference and import just
    /// those. A file-based program is no project file a reference can name, so it is never offered.</summary>
    public AddReferenceDialog ShowAddReference(string project)
    {
        string name = Path.GetFileNameWithoutExtension(project);
        IReadOnlyList<ProjectModel> all = session.Workspace?.Projects ?? [];
        List<ProjectModel> others = [.. all.Where(p => !p.IsProgram && !PathNames.Same(p.Path, project)).OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)];
        List<string> shared = [.. (session.Workspace?.SharedProjects ?? []).OrderBy(Path.GetFileNameWithoutExtension, StringComparer.OrdinalIgnoreCase)];
        ProjectModel? model = all.FirstOrDefault(p => PathNames.Same(p.Path, project));
        HashSet<string> referenced = new(model?.ProjectReferences ?? [], StringComparer.Ordinal);
        HashSet<string> imported = new(ImportedShared(project), StringComparer.Ordinal);
        HashSet<string> dependents = ProjectModel.Dependents(all, project);
        AddReferenceDialog dialog = new(name, [.. others.Select(p => new ReferenceChoice(p, InFolder(p.Path), referenced.Contains(p.Path), dependents.Contains(p.Path))),
            .. shared.Select(p => new ReferenceChoice(ProjectModel.Unevaluated(p), WindowWords.SharedIn(InFolder(p)).Shown, imported.Contains(p), circular: false)),
            .. (model?.AssemblyReferences ?? []).Where(a => a.Path is not null).OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
                .Select(a => ReferenceChoice.Assembly(a.Path!, a.Name, WindowWords.AssemblyIn(InFolder(a.Path!)), chosen: true))],
            WindowWords.NoOtherProjectToReference(name), () => BrowseAssembliesAsync(project));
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

    /// <summary>Add Reference's Browse…: the assemblies the person picks in the system's dialog for a project to reference,
    /// each a choice, and why any picked was refused (<see cref="AssemblyFor"/>).</summary>
    private async Task<AssembliesPicked> BrowseAssembliesAsync(string project)
    {
        IReadOnlyList<string> picked = await PickFiles(WindowWords.AddAssemblyReferenceTo(Path.GetFileNameWithoutExtension(project)),
            [Pickers.Type(WindowWords.Assemblies, ["*.dll", "*.exe"])], true);
        if (picked.Count == 0)
        {
            return new AssembliesPicked([], null);
        }
        List<(string File, string? Name, Words? Why)> weighed = await WeighAssembliesAsync(project, [.. picked.Select(PathNames.Canonical)]);
        return new AssembliesPicked([.. weighed.Where(w => w.Name is not null).Select(w => ReferenceChoice.Assembly(w.File, w.Name!, WindowWords.AssemblyIn(InFolder(w.File)), chosen: true))],
            Joined(weighed.Select(w => w.Why).OfType<Words>()));
    }

    /// <summary>Each assembly file read off the window's thread for what a project's Reference would name it by, or why the
    /// project cannot reference it (<see cref="AssemblyFor"/>).</summary>
    private Task<List<(string File, string? Name, Words? Why)>> WeighAssembliesAsync(string project, IReadOnlyList<string> files)
    {
        ProjectModel? model = session.Workspace?.Projects.FirstOrDefault(p => PathNames.Same(p.Path, project));
        FolderPackages packages = session.Packages;
        return BackgroundWork.Run(() => files.Select(file =>
        {
            (string? named, Words? why) = AssemblyFor(model, packages, file);
            return (file, named, why);
        }).ToList());
    }

    /// <summary>What a project's Reference names an assembly file by, or why the project cannot reference it: the file holds
    /// no .NET assembly, or a package the project restores gives it an assembly of that name already. On any thread.</summary>
    private static (string? Name, Words? Why) AssemblyFor(ProjectModel? project, FolderPackages packages, string file)
    {
        if (AssemblyFiles.NameOf(file) is not { } name)
        {
            return (null, Refusals.NotAnAssembly(Path.GetFileName(file)));
        }
        if (project is not null && packages.RestoredSince(project).PackageCompiling(name) is { } package)
        {
            return (null, Refusals.ReferencedThroughPackage(Path.GetFileNameWithoutExtension(project.Path), name, package));
        }
        return (name, null);
    }

    /// <summary>Makes a project reference the solution's projects given and no others of them, and the assembly files given
    /// (a .dll or .exe) and no others it references by a file: those not referenced yet are added (an assembly once read,
    /// <see cref="AssemblyFor"/>), those no longer given taken out, as one command Undo takes back. Null once done and landed,
    /// else why not, which the status bar says too, with why any assembly given was refused.</summary>
    public async Task<Words?> SetReferencesAsync(string project, IReadOnlyCollection<string> wanted)
    {
        string name = Path.GetFileNameWithoutExtension(project);
        if (Refusals.ReadOnlyProject(project) is { } readOnly)
        {
            status.Text = WindowWords.ProjectNotChanged(name, readOnly);
            return readOnly;
        }
        ProjectModel? model = session.Workspace?.Projects.FirstOrDefault(p => PathNames.Same(p.Path, project));
        IReadOnlyList<string> had = model?.ProjectReferences ?? [];
        List<string> projects = [.. wanted.Where(w => !AssemblyFiles.Is(w))];
        List<string> adding = [.. projects.Where(w => !SharedProjects.Is(w) && !had.Any(h => PathNames.Same(h, w)))];
        // Only the solution's own projects are the dialog's to take out; a reference to one outside it stays.
        List<string> removing = [.. had.Where(h => !projects.Any(w => PathNames.Same(h, w)) && (session.Workspace?.Projects.Any(p => PathNames.Same(p.Path, h)) ?? false))];
        IReadOnlyList<string> imported = ImportedShared(project);
        List<string> importing = [.. projects.Where(w => SharedProjects.Is(w) && !imported.Any(i => PathNames.Same(i, w)))];
        List<string> dropping = [.. imported.Where(i => !projects.Any(w => PathNames.Same(i, w)))];
        // Only an assembly referenced by its file is the dialog's to take out; one named alone stays.
        IReadOnlyList<AssemblyDependency> assemblies = model?.AssemblyReferences ?? [];
        List<string> files = [.. wanted.Where(AssemblyFiles.Is).Select(PathNames.Canonical)];
        List<AssemblyDependency> unreferencing = [.. assemblies.Where(a => a.Path is { } file && !files.Any(w => PathNames.Same(file, w)))];
        List<string> picked = [.. files.Where(w => !assemblies.Any(a => a.Path is { } file && PathNames.Same(file, w)))];
        List<(string File, string? Name, Words? Why)> weighed = picked.Count == 0 ? [] : await WeighAssembliesAsync(project, picked);
        List<Words> said = [.. weighed.Select(w => w.Why).OfType<Words>()];
        List<(string File, string Name)> referencing = [.. weighed.Where(w => w.Name is not null).Select(w => (w.File, w.Name!))];
        if (adding.Count + removing.Count + importing.Count + dropping.Count + unreferencing.Count + referencing.Count == 0)
        {
            if (Joined(said) is { } unchanged)
            {
                status.Text = unchanged;
            }
            return Joined(said);
        }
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
            // Taken out first, so one of a name put back from another file is no longer referenced as it is added.
            foreach (AssemblyDependency removed in unreferencing)
            {
                said.Add((Words?)ProjectEdits.RemoveAssemblyReference(project, removed.Name) ?? WindowWords.ReferenceRemoved(removed.Name, name));
            }
            foreach ((string file, string assembly) in referencing)
            {
                said.Add((Words?)ProjectEdits.AddAssemblyReference(project, file, assembly) ?? WindowWords.ReferenceAdded(assembly, name));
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
        status.Text = Joined(said) ?? string.Empty;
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
    public Task<bool> RemoveReferenceAsync(string project, string referenced) =>
        RemoveDependencyAsync(project, Path.GetFileNameWithoutExtension(referenced), () => ProjectEdits.RemoveReference(project, referenced));

    /// <summary>Remove on an assembly reference under Dependencies, by the assembly's name, once asked: the project file loses
    /// it, as one command Undo takes back.</summary>
    public Task<bool> RemoveAssemblyReferenceAsync(string project, string assembly) =>
        RemoveDependencyAsync(project, assembly, () => ProjectEdits.RemoveAssemblyReference(project, assembly));

    /// <summary>A reference to <paramref name="other"/> taken out of a project once the person agrees, by
    /// <paramref name="remove"/>, as one command; whether it was.</summary>
    private async Task<bool> RemoveDependencyAsync(string project, string other, Func<Words?> remove)
    {
        string name = Path.GetFileNameWithoutExtension(project);
        if (!await ConfirmAsync(WindowWords.RemoveReferenceTitle, WindowWords.RemoveReferenceAsked(other, name), Passenger.App.Vcs.VcsWords.RemoveAnswer, null, lasting: false))
        {
            return false;
        }
        return await ChangeProjectAsync(WindowWords.RemoveReferenceCommand(other, name), project, remove, WindowWords.ReferenceRemoved(other, name));
    }

    /// <summary>Delete on a file a project links from outside its folder, once asked: the project no longer holds it, nor
    /// the files nested under it that it links too (<see cref="ProjectEdits.RemoveLinks"/>), every file staying where it is
    /// for the other projects that may link it, as one command Undo takes back.</summary>
    public async Task<bool> RemoveLinkAsync(string project, string file)
    {
        string name = Path.GetFileNameWithoutExtension(project);
        string folder = Path.GetDirectoryName(project)!;
        string[] nested = [.. (Projects.FirstOrDefault(p => PathNames.Same(p.Path, project)) is { } model ? FileNesting.DependentsOf(file, model, settings.NestFiles) : [])
            .Where(n => !PathNames.IsUnder(n, folder))];
        Words link = Words.Verbatim(PathNames.Route(file, folder));
        if (!await ConfirmAsync(WindowWords.RemoveLinkTitle, WindowWords.RemoveLinkAsked(link, name, nested.Length), Passenger.App.Vcs.VcsWords.RemoveAnswer, null, lasting: false))
        {
            return false;
        }
        return await ChangeProjectAsync(WindowWords.RemoveLinkCommand(link, name), project, () => ProjectEdits.RemoveLinks(project, [file, .. nested]), WindowWords.LinkRemoved(link, name));
    }

    /// <summary>A project file changed by <paramref name="change"/> as one command of Undo, refused where the project is read-only,
    /// the solution read again where it was and what it came to said, <paramref name="done"/> or why not; whether it was.</summary>
    private async Task<bool> ChangeProjectAsync(Words command, string project, Func<Words?> change, Words done)
    {
        Words? problem = Refusals.ReadOnlyProject(project) ?? await ChangeFileAsync(command, [project], change);
        if (problem is null)
        {
            ReloadSolution();
        }
        status.Text = problem is null ? done : WindowWords.ProjectNotChanged(Path.GetFileNameWithoutExtension(project), problem);
        return problem is null;
    }
}
