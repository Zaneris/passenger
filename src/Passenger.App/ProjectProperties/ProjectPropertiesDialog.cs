using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Passenger.App.Editors;
using Passenger.App.Settings;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Host;
using Passenger.Workspace;
using W = Passenger.App.ProjectProperties.ProjectPropertiesWords;

namespace Passenger.App.ProjectProperties;

/// <summary>What a project's Properties asks of its window: the project's settings with its text as it stands or with changes
/// in it, the frameworks offered beside its own, the changes written (null once they are, else why not, by setting or as a
/// whole), the projects that open their internals to the assembly it makes, and the ways out of the form.</summary>
public sealed record ProjectPropertiesHost(
    Func<IReadOnlyList<PropertyChange>, CancellationToken, Task<(ProjectSettingsRead Read, IReadOnlyList<string> Runtimes)>> Read,
    Func<IReadOnlyList<PropertyChange>, Task<ProjectPropertiesRefused?>> Write,
    Func<string, Task<IReadOnlyList<string>>> FriendsOf,
    Action<SetPlace, bool> GoTo,
    Action Upgrade,
    Func<Task<string?>> PickIcon);

/// <summary>Why a change of a project's settings was not written: what each setting would come out as instead, by its name, or
/// one reason for the whole.</summary>
public sealed record ProjectPropertiesRefused(IReadOnlyDictionary<string, string> Otherwise, Words? Why);

/// <summary>A project's Properties: the settings people change, in Settings' look, each row naming the file that says over it
/// and leading there. OK has the window write every change at once; Cancel writes nothing. A link that leads out closes the
/// form where nothing is changed in it, and shows its place behind it where something is.</summary>
public sealed class ProjectPropertiesDialog : IdeWindow
{
    private readonly string project;
    private readonly string? folder;
    private readonly ProjectPropertiesHost host;
    private readonly StackPanel page = new() { Spacing = Gaps.Wide, [DialogFooter.InsetProperty] = true };
    private readonly FormFold package = new() { Said = W.PackageGroup };
    private readonly TextBlock problem = new WrappingWords { VerticalAlignment = VerticalAlignment.Center, Classes = { StyleClasses.Error } };
    private readonly Button ok = DialogFooter.Default();
    private readonly CancellationTokenSource closed = new();
    private readonly Debounce again;
    private readonly List<ProjectSettingRow> rows = [];
    private IReadOnlyList<string> friends = [];
    private bool writing;
    private int asked;

    public ProjectPropertiesDialog(string project, string? folder, ProjectPropertiesHost host)
    {
        this.project = project;
        this.folder = folder;
        this.host = host;
        string name = Path.GetFileNameWithoutExtension(project);
        ShownWords.Set(this, TitleProperty, W.Title(name));
        DialogWidths.Fix(this, DialogWidths.Wide);
        // As tall as Settings at most, its rows scrolling past that.
        MaxHeight = 700;
        EditFile = new Button { Classes = { StyleClasses.Link }, [ShownWords.ContentProperty] = ActionTitles.EditProjectFile, VerticalAlignment = VerticalAlignment.Center };
        EditFile.Click += (_, _) => GoTo(new SetPlace(project, 1));
        ok.Click += (_, _) => IdeErrors.Observe(OkAsync());
        page.Children.Add(MutedText.Of(W.Reading));
        ShrinkingRow left = new() { Spacing = Gaps.Wide, Children = { EditFile, problem } };
        Content = DialogFooter.Page(new ScrollViewer { Content = page }, DialogFooter.OkCancel(ok, () => Close(false), left));
        again = new Debounce(TypingPauses.ProjectDefaults, DefaultsAgainAsync);
        Closed += (_, _) =>
        {
            again.Stop();
            closed.Cancel();
        };
        ReadsAsItOpens = true;
        ToolButtons.Grey(ok, W.Reading);
        IdeErrors.Observe(ReadAsync());
    }

    /// <summary>The link that opens the project file itself.</summary>
    public Button EditFile { get; }

    public Button OkButton => ok;

    /// <summary>The rows, once the project has been read.</summary>
    public IReadOnlyList<ProjectSettingRow> Settings => rows;

    /// <summary>The fold over the version and the package's details, open where the project's own file sets one of them.</summary>
    public FormFold Package => package;

    public ProjectSettingRow this[string setting] => rows.Single(r => r.Setting.Name == setting);

    /// <summary>What the form shows wrong with the project or the last change as a whole; null for nothing.</summary>
    public Words? Problem => ShownWords.Of(problem, TextBlock.TextProperty);

    /// <summary>What the person changed.</summary>
    public IReadOnlyList<PropertyChange> Changes => [.. rows.Select(r => r.Change).OfType<PropertyChange>()];

    private async Task ReadAsync()
    {
        using IDisposable held = BackgroundWork.Scope();
        try
        {
            (ProjectSettingsRead read, IReadOnlyList<string> runtimes) = await host.Read([], closed.Token);
            if (closed.IsCancellationRequested)
            {
                return;
            }
            page.Children.Clear();
            if (read.Problem is { } unread)
            {
                Say(W.NotRead(project: Path.GetFileName(project), why: Words.Verbatim(unread)));
            }
            else
            {
                Lay(read, runtimes);
            }
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (ProjectHostFailed failed)
        {
            page.Children.Clear();
            Say(W.NotRead(project: Path.GetFileName(project), why: failed.Reason));
        }
        Follow();
        ReadsAsItOpens = false;
    }

    private void Lay(ProjectSettingsRead read, IReadOnlyList<string> runtimes)
    {
        ProjectSettingState framework = read.States[0];
        ProjectRowPlace place = new(project, folder,
            ProjectSettings.Offered(ProjectSettings.FrameworksIn(framework.Value), read.Frameworks, runtimes), GoTo, Upgrade, host.PickIcon);
        foreach (ProjectSettingState state in read.States)
        {
            ProjectSettingRow row = new(place, state);
            row.Changed += (_, _) => Heard(row);
            rows.Add(row);
        }
        page.Children.AddRange([Heading(W.BuildGroup, 0), .. Of(ProjectSettingGroup.Build), Heading(W.CodeGroup, Gaps.Normal), .. Of(ProjectSettingGroup.Code), package.Opener, package.Rows]);
        package.Rows.Children.AddRange(Of(ProjectSettingGroup.Package));
        package.Opener.Margin = new Thickness(0, Gaps.Normal, 0, 0);
        package.IsOpen = rows.Any(r => r.Setting.Group == ProjectSettingGroup.Package && r.State.IsOwn);
        FirstKeys = rows[0].Keys;
        IdeErrors.Observe(FindFriendsAsync(this[MSBuildNames.AssemblyName].State.Value));

        IEnumerable<Control> Of(ProjectSettingGroup group) => rows.Where(r => r.Setting.Group == group).Select(r => r.Row);

        static TextBlock Heading(Words words, double above) => new() { [ShownWords.TextProperty] = words, Classes = { StyleClasses.PaneTitle }, Margin = new Thickness(0, above, 0, 0) };
    }

    private async Task FindFriendsAsync(string assembly) => friends = await host.FriendsOf(assembly);

    /// <summary>A row changed: what is said of the change, whether OK can take it, and, for one others' defaults follow, those
    /// asked again.</summary>
    private void Heard(ProjectSettingRow row)
    {
        Say(null);
        bool changed = row.Change is not null;
        row.Note = !changed ? null : row.Setting.Name switch
        {
            MSBuildNames.RootNamespace => W.NamespaceNote,
            MSBuildNames.AssemblyName => friends.Count == 0 ? W.AssemblyNote(row.State.Value)
                : W.AssemblyFriends(name: row.State.Value, count: friends.Count, projects: FewNames.Of(friends)),
            _ => null,
        };
        Follow();
        if (row.Setting.LeanedOn)
        {
            again.Restart();
        }
    }

    /// <summary>What applies without a line of the project's own, once more, as the changed values would have it.</summary>
    private async Task DefaultsAgainAsync()
    {
        int mine = ++asked;
        try
        {
            (ProjectSettingsRead read, _) = await host.Read(Changes, closed.Token);
            foreach (ProjectSettingRow row in mine == asked && !closed.IsCancellationRequested ? rows : [])
            {
                if (!row.Setting.IsFramework && read[row.Setting.Name] is { } state)
                {
                    row.ShowDefaults(state.Defaults);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // The form closed first.
        }
        catch (ProjectHostFailed failed)
        {
            IdeLog.Write(IdeLog.Ide, $"The defaults of {Path.GetFileName(project)} were not read again: {failed.Reason}");
        }
    }

    /// <summary>OK greyed while a row's value is refused or a change is under way, and the way to another command while a
    /// change waits here.</summary>
    private void Follow()
    {
        ToolButtons.Grey(ok, writing ? W.Checking : rows.Any(r => r.Refusal is not null) ? W.FixFirst : null);
        foreach (Button link in rows.Where(r => r.OnFramework).SelectMany(r => r.Said.Links).Take(1))
        {
            ToolButtons.Grey(link, Changes.Count > 0 ? W.AnswerFirst : null);
        }
    }

    private async Task OkAsync()
    {
        if (writing)
        {
            return;
        }
        if (Changes is not { Count: > 0 } changes)
        {
            Close(false);
            return;
        }
        writing = true;
        Follow();
        ProjectPropertiesRefused? refused;
        try
        {
            refused = await host.Write(changes);
        }
        finally
        {
            writing = false;
            Follow();
        }
        if (refused is null)
        {
            Close(true);
            return;
        }
        Say(refused.Why);
        foreach ((string setting, string comes) in refused.Otherwise)
        {
            this[setting].Refusal = comes.Length == 0 ? W.LeavesEmpty : W.MakesIt(Words.Verbatim(comes));
            package.IsOpen |= this[setting].Setting.Group == ProjectSettingGroup.Package;
        }
        Follow();
    }

    private void GoTo(SetPlace place)
    {
        bool leaves = Changes.Count == 0;
        if (leaves)
        {
            Close(false);
        }
        host.GoTo(place, leaves);
    }

    private void Upgrade()
    {
        Close(false);
        host.Upgrade();
    }

    private void Say(Words? said) => ShownWords.Set(problem, TextBlock.TextProperty, said);
}
