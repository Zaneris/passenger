using Passenger.App.Explorer;
using Passenger.App.ProjectProperties;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Host;
using Passenger.Workspace;
using A = Passenger.App.AppActions;

namespace Passenger.App;

/// <summary>Properties… on a project: the settings people change in a form (<see cref="ProjectProperties.ProjectPropertiesDialog"/>), read
/// from MSBuild's evaluation of the project and written to its file as one command Undo takes back, once an evaluation of the
/// text as it would be says each comes out as chosen.</summary>
public partial class MainWindow
{
    /// <summary>The form open over the window, or last open.</summary>
    public ProjectPropertiesDialog? ProjectPropertiesDialog { get; private set; }

    private void AddProjectProperties() =>
        Row(A.ProjectProperties, ActionTitles.ProjectProperties, row => ShowProjectProperties(row.Path!), WhyNoProperties, _ => ActionTitles.ProjectPropertiesInMenu);

    private Words? WhyNoProperties(ExplorerNode row)
    {
        if (row is not { Kind: NodeKind.Project, Path: { } path })
        {
            return Refusals.NotAProject(row.Name);
        }
        if (row.IsShared)
        {
            return Refusals.SharedProject(row.Name);
        }
        if (row.IsProgram)
        {
            return Refusals.ProgramSettings(Path.GetFileName(path));
        }
        if (Explorer.SelectedNodes.Count > 1 && Explorer.SelectedNodes.Contains(row))
        {
            return Refusals.OneProjectAlone;
        }
        if (Explorer.Tree.Unloaded.Contains(path))
        {
            return WindowWords.IsUnloaded(row.Name);
        }
        if (Untrusted() is { } untrusted)
        {
            return untrusted;
        }
        if (WorkspaceModel.IsComposeProject(path) || ProjectOfRow(row) is not { } project)
        {
            return Refusals.NotAProject(row.Name);
        }
        return session.Workspace?.IsUnitys(project) == true ? Refusals.UnityWritesProject(row.Name)
            : project.IsClassic ? Refusals.ClassicProject(project: row.Name, action: ActionTitles.UpgradeFramework)
            : project.Evaluated is null ? Refusals.NotEvaluatedYet(row.Name)
            : Refusals.ReadOnlyProject(path);
    }

    /// <summary>The form over a project's settings, which OK writes.</summary>
    public ProjectPropertiesDialog ShowProjectProperties(string project)
    {
        ProjectPropertiesDialog dialog = new(project, Folder, new ProjectPropertiesHost(
            (changes, cancel) => ReadSettingsAsync(project, changes, cancel), changes => WriteSettingsAsync(project, changes),
            assembly => FriendsOfAsync(project, assembly), GoToSetPlace, () => ShowUpgrade(project), () => PickIconAsync(project)));
        ShownWords.Set(dialog, TitleProperty, ProjectProperties.ProjectPropertiesWords.Title(session.ProjectShown(project)));
        ProjectPropertiesDialog = dialog;
        IdeErrors.Observe(dialog.ShowDialog(this));
        return dialog;
    }

    /// <summary>The icon the person picks for a program, by its way from the project's folder as a project writes it.</summary>
    private async Task<string?> PickIconAsync(string project) =>
        await PickFiles(ProjectPropertiesWords.IconTitle(session.ProjectShown(project)), [Pickers.Type(ProjectPropertiesWords.IconFiles, ["*.ico"])], false) is [{ } picked]
            ? Path.GetRelativePath(Path.GetDirectoryName(project)!, PathNames.Canonical(picked)).Replace('/', '\\') : null;

    /// <summary>A project's settings with changes in its text, and the runtimes of the .NET that evaluates it.</summary>
    private Task<(ProjectSettingsRead Read, IReadOnlyList<string> Runtimes)> ReadSettingsAsync(string project, IReadOnlyList<PropertyChange> changes, CancellationToken cancel)
    {
        string text = TextNow(project) ?? string.Empty;
        IReadOnlyDictionary<string, string> given = session.Workspace?.BuildPropertiesOf(project) ?? new Dictionary<string, string>();
        string home = Path.GetDirectoryName(project)!;
        return BackgroundWork.Run(async () =>
        {
            ProjectHost host = await ProjectHosts.ForAsync(home, cancel);
            string root = Path.GetDirectoryName(Path.GetDirectoryName(host.Sdk))!;
            string changed = changes.Count == 0 ? text : ProjectEdits.WithProperties(text, project, changes).Text ?? text;
            return (await ProjectSettings.ReadAsync(host, project, changed, given, cancel), DotnetInstallation.Read(root).Runtimes);
        }, cancel);
    }

    /// <summary>Changes written to a project's file as one command, where an evaluation of the text they make gives each the
    /// value chosen; null once written, else why not.</summary>
    private async Task<ProjectPropertiesRefused?> WriteSettingsAsync(string project, IReadOnlyList<PropertyChange> changes)
    {
        string name = session.ProjectShown(project);
        ProjectPropertiesRefused Refused(Words why) => new(new Dictionary<string, string>(), why);
        if ((Refusals.ReadOnlyProject(project) ?? Untrusted()) is { } refused)
        {
            return Refused(refused);
        }
        string was = TextNow(project) ?? string.Empty;
        (string? text, Words? problem) = ProjectEdits.WithProperties(was, project, changes);
        if (text is null)
        {
            return Refused(problem!);
        }
        IReadOnlyDictionary<string, string> given = session.Workspace?.BuildPropertiesOf(project) ?? new Dictionary<string, string>();
        try
        {
            (IReadOnlyDictionary<string, string> otherwise, string? unread) = await BackgroundWork.Run(async () =>
                await ProjectSettings.CheckAsync(await ProjectHosts.ForAsync(Path.GetDirectoryName(project)!), project, text, given, changes));
            if (unread is not null || otherwise.Count > 0)
            {
                return new ProjectPropertiesRefused(otherwise, unread is null ? null : ProjectPropertiesWords.NotRead(project: Path.GetFileName(project), why: Words.Verbatim(unread)));
            }
        }
        catch (ProjectHostFailed failed)
        {
            return Refused(failed.Reason);
        }
        if (await ChangeFileAsync(ProjectPropertiesWords.Command(name), [project], () => ProjectEdits.SetProperties(project, was, changes)) is { } unwritten)
        {
            return Refused(unwritten);
        }
        ReloadSolution();
        status.Text = ProjectPropertiesWords.Done(name);
        return null;
    }

    /// <summary>The solution's other projects whose files open their internals to an assembly, by name.</summary>
    private Task<IReadOnlyList<string>> FriendsOfAsync(string project, string assembly)
    {
        string[] others = [.. session.Projects.Select(p => p.Path).Where(p => WorkspaceModel.IsProjectFile(p) && !PathNames.Same(p, project))];
        return BackgroundWork.Run(() => (IReadOnlyList<string>)[.. others
            .Where(p => TextOnDisk(p) is { } text && text.Contains(MSBuildNames.InternalsVisibleTo, StringComparison.Ordinal) && ProjectEdits.Friends(text).Contains(assembly, StringComparer.OrdinalIgnoreCase))
            .Select(p => Path.GetFileNameWithoutExtension(p)).Order(StringComparer.OrdinalIgnoreCase)]);
    }
}
