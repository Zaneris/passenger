using Avalonia.Controls;
using Passenger.App.CSharp;
using Passenger.App.Explorer;
using Passenger.App.Run;
using Passenger.Core;
using Passenger.App.Workspace;
using Passenger.Lsp;
using Passenger.Workspace;
using A = Passenger.App.AppActions;

namespace Passenger.App;

/// <summary>Target Framework: for a file of a multi-targeted project, or one the language server compiles in several
/// projects, the status bar's context widget beside its language, and the action it runs, which offers the others; for a
/// multi-targeted project, Target Framework in its row's menu in the Explorer, which lists them.
/// A C# file's are the server's contexts (Roslyn's <c>_vs_projectContext</c>), a XAML file's its project's frameworks. A
/// framework chosen in either is its project's (<see cref="TargetFrameworkChoices"/>): its XAML is read against that
/// framework's restore, the server answers for its C# files in it, its XAML preview draws that framework's build where it
/// is .NET's, and a run naming no framework starts it, the item of one that runs only on Windows saying so elsewhere.</summary>
public partial class MainWindow
{
    private void AddTargetFramework()
    {
        actions!.Add(new IdeAction(A.TargetFramework, ActionTitles.TargetFramework, ActionGroups.Code, context => ShowTargetFrameworks(context.File!))
        {
            WhyNot = context => context.File is not { } file ? Refusals.NoFile
                : file.ProjectContexts.Count < 2 ? WindowWords.OneTargetFramework(file.Name)
                : null,
        });
        Editors.Opened += (_, document) => FollowXamlFrameworks(document);
    }

    /// <summary>The frameworks the Explorer's Target Framework lists on a project's row, the one chosen checked: the same
    /// choice as the status bar's widget makes (<see cref="TargetFrameworkChoices"/>); none for a project of one.</summary>
    private IReadOnlyList<ListedItem> RowFrameworks(ExplorerNode? row)
    {
        if (ProjectOfRow(row) is not { } project || TargetFrameworkChoices.Offered(project) is not { Count: > 1 } offered)
        {
            return [];
        }
        string? chosen = session.Frameworks.Of(project);
        return [.. offered.Select(f => new ListedItem(Words.Verbatim(f), () => session.Frameworks.Choose(project, f), string.Equals(f, chosen, StringComparison.OrdinalIgnoreCase))
        {
            Detail = EditorAlone(project, f),
        })];
    }

    /// <summary>What the Target Framework lists say after a target only the editor follows, as it runs on Windows alone; null
    /// for one that runs here.</summary>
    private static Words? EditorAlone(ProjectModel? project, string? framework) =>
        project is not null && framework is not null && project.RunsOnlyOnWindows(framework) is not null ? WindowWords.FrameworkForEditorAlone : null;

    /// <summary>Why a listed submenu lists nothing where it says more than that it is empty: a project's Target Framework,
    /// on a project of one framework; one not evaluated yet says only that its folder is not trusted, where that is why.</summary>
    private Words? WhyNoneListed(string submenu, ActionContext context)
    {
        if (submenu != MainMenu.TargetFrameworks || RowOf(context) is not { Kind: NodeKind.Project, Path: { } path } row)
        {
            return null;
        }
        if (Explorer.Tree.Unloaded.Contains(path))
        {
            return WindowWords.IsUnloaded(row.Name);
        }
        if (ProjectOfRow(row) is not { IsEvaluated: true } project)
        {
            return Untrusted();
        }
        return WindowWords.OneTargetFramework(Path.GetFileName(project.Path));
    }

    /// <summary>The folder's project a project's row in the Explorer stands for, or null for any other row.</summary>
    private ProjectModel? ProjectOfRow(ExplorerNode? row) =>
        row is { Kind: NodeKind.Project, IsShared: false, Path: { } path } ? ProjectAt(path) : null;

    /// <summary>The status bar's context widget was clicked: Target Framework offers the file's others.</summary>
    private void OnTargetFrameworkClicked(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Request(A.TargetFramework);

    /// <summary>What the status bar's context widget says of the file shown (its target framework); null while it shows none.</summary>
    public string? TargetFrameworkShown => status.Context;

    /// <summary>The session's choices of framework shown in its XAML files' context widgets, and followed by their previews.</summary>
    private void BindTargetFrameworks(ProjectSession next)
    {
        next.FrameworkChosen += (_, project) => WhileBound(next, () =>
        {
            FollowXamlFrameworks();
            RestartPreviews(project);
            ShowChosenConfiguration(next.Configurations);
            FollowActionButtons();
            SayWhatElseRuns(project);
        });
        next.WorkspaceChanged += (_, _) => WhileBound(next, () => FollowXamlFrameworks());
        next.ProjectsEvaluated += (_, _) => WhileBound(next, () => FollowXamlFrameworks());
        FollowXamlFrameworks();
    }

    /// <summary>Once a project's framework is chosen, says where the run configuration chosen names another for it, which Run
    /// goes on starting; nothing where it starts the one chosen.</summary>
    private void SayWhatElseRuns(string? project)
    {
        if (project is not null && Configuration is { Framework.Length: > 0 } runs && PathNames.Same(runs.Project, project)
            && ProjectAt(project) is { RunFramework: { } chosen } && runs.StartsOn(session.Projects) is { } named && !named.Equals(chosen, StringComparison.OrdinalIgnoreCase))
        {
            Say(LaunchWords.NamesItsFramework(runs.Name, named), new StatusPlace(ActionTitles.EditConfigurations.TrimmedEnd('…').Uncapitalized(), () => Request(A.EditConfigurations)));
        }
    }

    /// <summary>The folder's project whose file is <paramref name="path"/>, as last evaluated; null for none.</summary>
    private ProjectModel? ProjectAt(string path) => session.Projects.FirstOrDefault(p => PathNames.Same(p.Path, path));

    /// <summary>Every open XAML file's context widget showing its project's frameworks and the one chosen.</summary>
    private void FollowXamlFrameworks()
    {
        foreach (OpenDocument document in Editors.Documents)
        {
            FollowXamlFrameworks(document);
        }
    }

    /// <summary>A XAML file's contexts: its project's frameworks, each named as the language server names a
    /// framework of a project ("App (net10.0)"), and the one chosen; none for a project of one.</summary>
    private void FollowXamlFrameworks(OpenDocument document)
    {
        if (document.Language != Languages.Language.Xaml)
        {
            return;
        }
        if (ProjectModel.Owning(session.Projects, document.Path) is not { } project || session.Frameworks.Of(project) is not { } chosen)
        {
            document.ProjectContexts = [];
            document.ProjectContext = null;
            return;
        }
        string name = Path.GetFileNameWithoutExtension(project.Path);
        IReadOnlyList<string> offered = TargetFrameworkChoices.Offered(project);
        if (!document.ProjectContexts.SequenceEqual(offered.Select(f => Label(name, f)), StringComparer.Ordinal))
        {
            document.ProjectContexts = [.. offered.Select(f => Label(name, f))];
        }
        document.ProjectContext = Label(name, chosen);

        static string Label(string project, string framework) => $"{project} ({framework})";
    }

    /// <summary>Target Framework for an agent, which no menu reaches: <paramref name="input"/> names the framework, after its
    /// project's name and a colon where more than one project targets several (<c>Shop:net9.0</c>), else the active file's
    /// project's or the one project's; chosen as the context widget chooses it, and what follows it said. Why not, thrown.</summary>
    [VerbatimWords("an agent's answer, English in every language")]
    internal string ChooseFrameworkForAgent(string input)
    {
        UiThread.Check();
        int colon = input.LastIndexOf(':');
        string framework = input[(colon + 1)..].Trim();
        string? named = colon < 0 ? null : input[..colon].Trim();
        ProjectModel[] several = [.. session.Projects.Where(p => TargetFrameworkChoices.Offered(p).Count > 1)];
        ProjectModel? project = named is not null
            ? several.FirstOrDefault(p => p.Name.Equals(named, StringComparison.OrdinalIgnoreCase) || Path.GetFileName(p.Path).Equals(named, StringComparison.OrdinalIgnoreCase))
            : Editors.Active is { } active && ProjectModel.Owning(several, active.Path) is { } owning ? owning
            : several.Length == 1 ? several[0] : null;
        if (project is null)
        {
            throw new InvalidOperationException(several.Length == 0 ? "No project of the folder targets more than one framework"
                : named is not null ? $"{named} is not a project of the folder that targets several frameworks: {Plural.Listed([.. several.Select(p => p.Name)])} do"
                : $"Name the project before the framework, as {several[0].Name}:{framework}: {Plural.Listed([.. several.Select(p => p.Name)])} target several");
        }
        IReadOnlyList<string> offered = TargetFrameworkChoices.Offered(project);
        if (offered.FirstOrDefault(f => f.Equals(framework, StringComparison.OrdinalIgnoreCase)) is not { } chosen)
        {
            throw new InvalidOperationException($"{project.Name} targets {Plural.Listed(offered)}, not {framework}");
        }
        session.Frameworks.Choose(project, chosen);
        string read = $"{project.Name}'s framework is {chosen}: its XAML is read against it, and the language server answers for its C# in it";
        string previewed = session.Frameworks.DotnetOf(project) is not { } drawn || FrameworkNames.IsNetFramework(drawn) ? "Passenger previews no .NET Framework target"
            : drawn == chosen ? "its XAML preview draws that framework's build" : $"its XAML preview goes on drawing {drawn}'s build";
        ProjectModel now = ProjectAt(project.Path) ?? project;
        string runs = now.RunsOnlyOnWindows(chosen) is { } elsewhere ? $"Run and Debug go on with {now.RunFramework}, as {elsewhere.English}"
            : Configuration is { Framework.Length: > 0 } naming && PathNames.Same(naming.Project, project.Path) && !naming.Framework.Equals(chosen, StringComparison.OrdinalIgnoreCase)
                ? $"Run and Debug start it where the run configuration names none, and {naming.Name} names {naming.Framework}"
            : "Run, Debug and Profile start it";
        return $"{read}; {previewed}; {runs}";
    }

    /// <summary>The file's contexts over the status bar's context widget, the one the server answers in checked; a XAML
    /// file's project's frameworks, the one chosen checked.</summary>
    private void ShowTargetFrameworks(OpenDocument document)
    {
        List<Control> items = [];
        if (CSharpService?.For(document) is { } features)
        {
            foreach (ProjectContext context in features.Contexts)
            {
                items.Add(Item(context.Label, () => features.Choose(context)));
            }
        }
        else if (ProjectModel.Owning(session.Projects, document.Path) is { } project)
        {
            foreach (string label in document.ProjectContexts)
            {
                if (ProjectContext.FrameworkOf(label) is { } framework)
                {
                    items.Add(Item(label, () => session.Frameworks.Choose(project, framework)));
                }
            }
        }
        if (items.Count == 0)
        {
            return;
        }
        Open(new ContextMenu { ItemsSource = items }, TargetFrameworkButton);

        MenuItem Item(string label, Action choose)
        {
            MenuItem item = MenuChoice.Of(label, label == document.ProjectContext, choose);
            ProjectModel? project = CompilationSymbols.Named(session.Projects, document.Path, label) ?? ProjectModel.Owning(session.Projects, document.Path);
            return EditorAlone(project, ProjectContext.FrameworkOf(label)) is { } detail ? MenuChoice.Detailed(item, Words.Verbatim(label), detail) : item;
        }
    }
}
