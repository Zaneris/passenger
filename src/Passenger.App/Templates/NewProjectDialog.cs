using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Passenger.App.MSBuild;
using Passenger.App.Mobile;
using Passenger.App.Run;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Text;
using Passenger.Vcs;
using Passenger.Workspace;

namespace Passenger.App.Templates;

/// <summary>Where Add New Project puts what it makes: the open solution, the solution folder chosen (by its path in the
/// solution, null for the solution's top), the names of the projects it has, which a new one cannot take, and its Aspire
/// AppHost's name, null for none.</summary>
public sealed record ProjectTarget(string Solution, string? Folder, IReadOnlyList<string> Projects, string? AppHost = null);

/// <summary>A row of New Project's list: the heading over a group (Recent, All templates), a family, or under Recent one of
/// a family's Types something was made from lately.</summary>
public sealed record TemplateRow(string? Heading, TemplateFamily? Family = null, ProjectTemplate? Recent = null);

/// <summary>What Create made, canonical: New Solution's solution (null for Add New Project's), the projects, the folder it
/// made them in, and how the first is to run, set up once it is open.</summary>
public sealed record CreatedProjects(string? Solution, IReadOnlyList<string> Projects, string Folder, ProjectSetup Setup)
{
    /// <summary>The projects made where packages are managed centrally, each with what manages them there: left unrestored,
    /// for the window to put them in that form first. With none, what was made was restored here.</summary>
    public IReadOnlyList<(string Project, CentralPackages Central)> Central { get; init; } = [];

    /// <summary>Why the restore of what was made failed, in dotnet's words; null when it restored or is left to the window.</summary>
    public string? Unrestored { get; init; }

    /// <summary>The files dotnet new wrote outside the folder Create made (a test template's global.json at the solution's
    /// folder), each with its text before, null for one it made.</summary>
    public IReadOnlyList<(string Path, FileText? Before)> Outside { get; init; } = [];

    /// <summary>Whether it is a Godot game (<see cref="OwnTemplates.GodotGame"/>): a GDScript one, no project of a solution,
    /// opened as its folder; either offered Passenger as Godot's script editor once open.</summary>
    public bool Game { get; init; }
}

/// <summary>How a new service runs, set up with it: as its own launch profiles say, in a container its Dockerfile or the
/// .NET SDK makes, as a service of the solution's compose.yaml, or as a resource of an Aspire AppHost.</summary>
public enum ProjectSetup
{
    None,
    Dockerfile,
    SdkContainer,
    Compose,
    Aspire,
}

/// <summary>The window's one install of .NET workloads (<see cref="MainWindow.InstallWorkloadsAsync(IReadOnlyList{string}, bool,
/// Action{string}, Action{string}, CancellationToken)"/>): given their ids, what takes its stages and the lines dotnet
/// writes, and what stops it; whether they were installed, what it came to, and any command left the person to run.</summary>
public delegate Task<(bool Installed, string Said, string? ToRun)> WorkloadInstall(IReadOnlyList<string> ids, Action<string> stages, Action<string> lines, CancellationToken stop);

/// <summary>The New Project dialog, for New Solution and Add, New Project: the template families read ahead down the
/// left (<see cref="TemplateFamilies"/>) under a search; on the right the names, where it goes, the family's Type, the
/// framework, the language and the Type's options (a value set kept by a Type that has it), or a Type's package to
/// install. A later read fills in, the choice kept. Create refuses a name taken or a folder not empty, saying why; else
/// it runs dotnet new, takes Accelerate's tools out, makes New Solution's folder a Git repository with the files chosen
/// (<see cref="RepositoryFiles"/>) and closes with it (<see cref="Created"/>), or removes what it made; Passenger's own
/// Godot game it writes itself, refusing it, saying how to get Godot, where no Godot is found.</summary>
public sealed class NewProjectDialog : IdeWindow
{
    private readonly ProjectTarget? target;

    /// <summary>The folder whose SDK's templates are shown: the nearest that exists of the directory chosen, as dotnet new
    /// runs there and its global.json decides what it can make.</summary>
    private string readFrom;
    private readonly Passenger.Editor.Debounce followFolder;
    private readonly TextBox search = Passenger.App.SearchBox.Of("Search templates");
    private readonly ListBox list;
    private readonly TextBlock loading;
    private readonly ComboBox typeChooser = new FormDropDown();
    private readonly Control typeRow;
    private readonly TextBlock heading;
    private readonly TextBlock description;
    private readonly TextBlock windowsNote = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, Gaps.Tight, 0, 0), IsVisible = false };
    private readonly TextBox solutionName = new();
    private readonly TextBox projectName = new();
    private readonly TextBox directory = new();
    private readonly CheckBox sameDirectory = new() { Content = "Put solution and project in the same directory" };
    private readonly ComboBox format = new FormDropDown();
    private readonly CheckBox createRepository = new() { Content = "Create Git repository" };

    /// <summary>The files the repository is given, a check row each.</summary>
    private readonly FileChoice[] repositoryFiles;
    private readonly ListBox repositoryList;
    private readonly TextBlock repositoryNote = FormRows.Note();

    /// <summary>Whether the person wants a repository, kept while none is made where the directory chosen is.</summary>
    private bool repositoryWanted;

    /// <summary>The Git repository the directory chosen is in, as shown, once looked for; null for none.</summary>
    private string? inRepository;

    /// <summary>Why git cannot run here, once asked; null while it can.</summary>
    private Words? gitMissing;

    /// <summary>Set while the dialog checks or clears the repository's box itself, so it is not taken for the person's.</summary>
    private bool repositorySetting;

    /// <summary>Whether what the dialog says is a read of the templates that failed, which a later read takes back.</summary>
    private bool readFailed;
    private readonly TextBlock formatNote = FormRows.Note();
    private readonly Control projectRow;
    private readonly Control sameRow;
    private readonly BrowseRow folderRow;
    private readonly Control? formatRow;
    private readonly TextBlock where = FormRows.Note();
    private readonly ComboBox framework = new FormDropDown();
    private readonly TextBlock frameworkNote = FormRows.Note();

    /// <summary>The framework the person picked for the template chosen, which a Godot game listed again keeps; null for none.</summary>
    private string? picked;
    private readonly ComboBox language = new FormDropDown();
    private readonly Control languageRow;
    private readonly TemplateOptions options = new();
    private readonly TextBlock command = FormRows.Note();
    private readonly Control details;
    private readonly Control offer;
    private readonly TextBlock offerText = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock offerCommand = new() { Classes = { StyleClasses.Muted, StyleClasses.Caption }, TextWrapping = TextWrapping.Wrap };
    private readonly Button install = new() { Content = "Install", Classes = { StyleClasses.Primary }, MinWidth = 80, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly OutputView installOutput = new(toolbar: false) { Height = 220, IsVisible = false };
    private readonly ProgressBar bar = new() { IsIndeterminate = true, Width = 160 };
    private readonly TextBlock progress = new() { Classes = { StyleClasses.Muted }, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
    private readonly StackPanel working;
    private readonly TextBlock problem = new() { TextWrapping = TextWrapping.Wrap, IsVisible = false, VerticalAlignment = VerticalAlignment.Center };

    /// <summary>Copies the command the problem shown asks the person to run themselves, shown while there is one.</summary>
    private readonly CopyButton copyCommand = new("Copy Command") { IsVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Gaps.Normal, 0, 0, 0) };
    private readonly Button create = DialogFooter.Default("Create");
    private readonly ComboBox setup = new FormDropDown();
    private readonly ComboBoxItem[] setups = [.. Enum.GetValues<ProjectSetup>().Select(s => new ComboBoxItem { Content = SetupName(s) })];
    private readonly TextBlock setupNote = FormRows.Note();
    private readonly Button installSetup = new() { Classes = { StyleClasses.Link, StyleClasses.Caption }, HorizontalAlignment = HorizontalAlignment.Left, IsVisible = false };
    private readonly Control setupRow;

    /// <summary>The set-up chosen last, in any dialog, which the next service made offers.</summary>
    public static ProjectSetup Remembered { get; set; }

    /// <summary>What Install runs for a template a .NET workload brings: the window's one install of workloads.</summary>
    public required WorkloadInstall Workloads { get; init; }

    /// <summary>Where that install puts a workload (<see cref="MainWindow.WorkloadFoldersAsync"/>), asked as the dialog opens.</summary>
    public required Func<Task<WorkloadFolders>> WorkloadPlace { get; init; }

    /// <summary>Where Install puts a workload, as the offer of one says it; null until known.</summary>
    private WorkloadFolders? workloadsInto;

    /// <summary>Why no container can be set up here (no container engine's command), once asked; null while it can.</summary>
    private string? noEngine;

    /// <summary>The Type last chosen in each family, by its key, which choosing the family again opens on.</summary>
    private readonly Dictionary<string, string> typeOf = new(StringComparer.Ordinal);

    /// <summary>The Type the search names in each family listed, by the family's name.</summary>
    private readonly Dictionary<string, ProjectTemplate> named = new(StringComparer.Ordinal);

    private TemplateCatalog? catalog;
    private IReadOnlyList<TemplateFamily> families = [];
    private IReadOnlyList<TemplateFamily> listed = [];

    /// <summary>The list's rows as shown: Recent's and its heading where there are any, then the families listed.</summary>
    private IReadOnlyList<TemplateRow> rows = [];
    private TemplateFamily? family;
    private ProjectTemplate? template;

    /// <summary>The Type chosen last, kept while a search finds nothing, so clearing it comes back to it.</summary>
    private ProjectTemplate? lastChosen;
    private CancellationTokenSource? creating;
    private CancellationTokenSource? installing;

    /// <summary>The Godot a Godot game is made for, found off the window's thread as the dialog opens (<see cref="GodotLaunch.Found"/>).</summary>
    private readonly Task<GodotFound?> godotFound;

    /// <summary>The runtimes of the .NET found, read off the window's thread as the dialog opens, which a Godot game's
    /// framework is chosen by (<see cref="GodotGames.Runnable"/>).</summary>
    private readonly Task<IReadOnlyList<string>> runtimes;

    /// <summary>What a C# Godot game can target for the Godot found to build and run it, read off the window's thread as the
    /// dialog opens (<see cref="GodotEditorDotnet.TargetsOf"/>); null where nothing here says.</summary>
    private readonly Task<GodotEditorDotnet.GameTargets?> targets;

    /// <summary>A test's hold of the next Create once dotnet new has made its project: what ends it, and what is told it is held.</summary>
    private (Task Release, TaskCompletionSource Reached)? madeHold;

    /// <summary>The names the dialog gave last: one that differs is the person's, which a template chosen later keeps.</summary>
    private string solutionGiven = string.Empty;
    private string projectGiven = string.Empty;

    /// <summary>Set while the dialog fills its lists, so their choice is not taken for the person's.</summary>
    private bool setting;

    /// <summary>Whether the person has ticked or cleared "same directory" (or a caller set it), which a template chosen then
    /// keeps; until then a Godot game in C# ticks it, as Godot's editor keeps its solution beside project.godot.</summary>
    private bool sameChosen;
    private bool sameSetting;

    /// <param name="folder">The directory offered: where a solution goes, or the project's folder in the solution.</param>
    /// <param name="target">The solution a project is added to; null for New Solution.</param>
    /// <param name="containers">Why no container can be set up here, asked off the window's thread; null for no question.</param>
    /// <param name="godot">The Godot Settings names for a Godot game, its command line; null for the one found.</param>
    /// <param name="recent">The templates something was made from lately, the newest first (<see cref="Recent"/>); <paramref name="repository"/> what New Solution made for Git last.</param>
    public NewProjectDialog(string folder, ProjectTarget? target, Task<string?>? containers = null, string? godot = null, IReadOnlyList<string>? recent = null,
        RepositoryChoices? repository = null)
    {
        Recent = recent ?? [];
        RepositoryChoices chosen = repository ?? new RepositoryChoices();
        repositoryWanted = chosen.Repository;
        repositoryFiles = [.. Enum.GetValues<RepositoryFile>().Select(file => new FileChoice(file, chosen.Gives(file)))];
        repositoryList = CheckRows.List(repositoryFiles);
        followFolder = new Passenger.Editor.Debounce(TimeSpan.FromMilliseconds(400), FollowFolderAsync);
        godotFound = BackgroundWork.Run(() => GodotLaunch.Found(godot));
        runtimes = BackgroundWork.Run(() => DotnetMachine.Read().Installation?.Runtimes ?? []);
        targets = BackgroundWork.Run(async () => await godotFound is { } found ? GodotEditorDotnet.TargetsOf(found, folder) : null);
        create.IsEnabled = false;
        FormRows.Scope(this);
        this.target = target;
        Title = target is null ? "New Solution" : "New Project";
        Width = DialogWidths.Workspace;
        Height = 640;
        MinWidth = 720;
        MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        list = new ListBox
        {
            Classes = { StyleClasses.Tree },
            // The chosen family's band as wide as the search field above, its name in line with the field's magnifier.
            Padding = new Thickness(Gaps.Normal, 0),
        };
        ReusedRows.Use(list, Item);
        ListRow.Headings(list, item => item is TemplateRow { Heading: not null });
        list.SelectionChanged += (_, _) =>
        {
            if (!setting && list.SelectedItem is TemplateRow { Family: { } chosen } row)
            {
                ChooseFamily(chosen, row.Recent ?? named.GetValueOrDefault(chosen.Name));
            }
        };
        TypedText.Hear(search, () => Filter(searched: true));
        ListKeys.Search(search, list, choosable: i => rows[i].Heading is null);
        loading = new TextBlock { Classes = { StyleClasses.Muted }, Text = "Loading templates…", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(Gaps.Wide) };
        DockPanel leftPanel = new();
        search.Margin = new Thickness(Gaps.Normal, Gaps.Normal, Gaps.Normal, Gaps.Small);
        DockPanel.SetDock(search, Dock.Top);
        leftPanel.Children.Add(search);
        leftPanel.Children.Add(new Panel { Children = { list, loading } });
        Border left = new() { Width = TemplateList.Width, BorderThickness = Hairlines.After, Child = leftPanel };
        left.Bind(Border.BorderBrushProperty, left.GetResourceObservable(TokenKeys.Divider));
        ReusedRows.Use(typeChooser, TypeItem);
        typeChooser.SelectionChanged += (_, _) =>
        {
            if (!setting && typeChooser.SelectedItem is ProjectTemplate chosen)
            {
                ChooseType(chosen);
            }
        };
        typeRow = Row("Type", typeChooser);

        heading = new TextBlock { Classes = { StyleClasses.PageTitle } };
        description = new TextBlock { Classes = { StyleClasses.Muted }, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, Gaps.Tight, 0, 0) };
        directory.Text = folder;
        folderRow = BrowseRow.Of(directory, BrowseAsync);
        TypedText.Hear(solutionName, () => NameChanged(solution: true));
        TypedText.Hear(projectName, () => NameChanged(solution: false));
        TypedText.Hear(directory, () =>
        {
            ShowWhere();
            followFolder.Restart();
        });
        sameDirectory.IsCheckedChanged += (_, _) =>
        {
            sameChosen |= !sameSetting;
            ShowWhere();
        };
        format.SelectionChanged += (_, _) => ShowWhere();
        framework.SelectionChanged += (_, _) =>
        {
            if (!setting)
            {
                picked = Framework;
            }
            Retarget();
        };
        language.SelectionChanged += (_, _) => Retarget();

        StackPanel fields = new() { Spacing = FormRows.Between };
        projectRow = Row("Project name", projectName);
        sameRow = Row(null, sameDirectory);
        if (target is null)
        {
            format.HorizontalAlignment = HorizontalAlignment.Left;
            formatNote.IsVisible = false;
            formatRow = Row("Solution format", format, [formatNote]);
            fields.Children.Add(Row("Solution name", solutionName));
            fields.Children.Add(projectRow);
            fields.Children.Add(Row("Solution directory", folderRow, [where]));
            fields.Children.Add(sameRow);
            fields.Children.Add(formatRow);
            createRepository.IsChecked = repositoryWanted;
            createRepository.IsCheckedChanged += (_, _) =>
            {
                if (!repositorySetting)
                {
                    repositoryWanted = createRepository.IsChecked == true;
                    ShowRepository();
                }
            };
            fields.Children.Add(Row(null, createRepository));
            fields.Children.Add(Row(null, new Border { Classes = { StyleClasses.Framed }, Child = repositoryList }, [repositoryNote]));
            repositoryNote.IsVisible = false;
        }
        else
        {
            fields.Children.Add(projectRow);
            fields.Children.Add(Row("Project directory", folderRow, [where]));
        }
        languageRow = Row("Language", language);
        setup.ItemsSource = setups;
        setup.SelectionChanged += (_, _) =>
        {
            if (!setting && setup.SelectedIndex >= 0)
            {
                Remembered = (ProjectSetup)setup.SelectedIndex;
                ShowSetup();
            }
        };
        setupRow = Row("Set up", setup);
        frameworkNote.IsVisible = false;
        details = new StackPanel
        {
            Spacing = FormRows.Between,
            Children = { Row("Target framework", framework, [frameworkNote]), languageRow, options.Panel, setupRow, Row(null, new StackPanel { Spacing = Gaps.Tight, Children = { setupNote, installSetup } }), options.Folded, Row(null, command) },
        };
        options.Changed += ShowCommand;
        install.Click += (_, _) => IdeErrors.Observe(InstallAsync());
        installSetup.Click += (_, _) =>
        {
            if (AspireMissing() is { } pack)
            {
                IdeErrors.Observe(InstallAsync(pack, null));
            }
        };
        offer = new StackPanel
        {
            Spacing = FormRows.Between,
            IsVisible = false,
            Children = { offerText, offerCommand, install },
        };
        StackPanel right = new()
        {
            [DialogFooter.InsetProperty] = true,
            Spacing = FormRows.Between,
            Children = { new StackPanel { Children = { heading, description, windowsNote }, Margin = new Thickness(0, 0, 0, Gaps.Normal) }, fields, Rule(), typeRow, details, offer, installOutput },
        };
        Border rightPane = new() { Child = new ScrollViewer { Content = right } };

        problem.Classes.Add(StyleClasses.Error);
        windowsNote.Bind(TextBlock.ForegroundProperty, windowsNote.GetResourceObservable(TokenKeys.Warning));
        working = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Gaps.Normal, IsVisible = false, Children = { bar, progress } };
        create.Click += (_, _) => IdeErrors.Observe(CreateAsync());
        Closing += (_, _) =>
        {
            creating?.Cancel();
            installing?.Cancel();
        };
        // What a read brings while the dialog is open (an install, another SDK) fills it in.
        Action changed = () => IdeErrors.Observe(RefreshAsync());
        ProjectTemplates.Changed += changed;
        // A person back from a terminal's install comes to the dialog, not the window under it.
        Activated += (_, _) => ProjectTemplates.LookAgain();
        Closed += (_, _) =>
        {
            ProjectTemplates.Changed -= changed;
            followFolder.Stop();
        };
        DockPanel.SetDock(left, Dock.Left);
        DockPanel.SetDock(copyCommand, Dock.Right);
        Content = DialogFooter.Page(new DockPanel { Children = { left, rightPane } },
            DialogFooter.OkCancel(create, Cancel, new Panel { Children = { new DockPanel { Children = { copyCommand, problem } }, working } }));
        ShowTemplate(null);
        typeRow.IsVisible = false;
        readFrom = target is null ? folder : Path.GetDirectoryName(target.Solution)!;
        // The templates read ahead, at once; the folder's own read fills in what it changes.
        if (ProjectTemplates.Ready(readFrom) is { } ready)
        {
            Show(ready);
        }
        TemplatesRead = RefreshAsync();
        if (containers is not null)
        {
            IdeErrors.Observe(AskEngineAsync(containers));
        }
        IdeErrors.Observe(ShowGodotAsync());
        if (target is null)
        {
            IdeErrors.Observe(AskGitAsync());
            IdeErrors.Observe(FollowRepositoryAsync());
        }
        // The name has the keys as the dialog opens, its default chosen to be typed over; again once laid out.
        void FocusName()
        {
            TextBox first = target is null ? solutionName : projectName;
            first.Focus();
            first.SelectAll();
        }
        Opened += (_, _) =>
        {
            FocusName();
            Dispatcher.UIThread.Post(FocusName, DispatcherPriority.Loaded);
            IdeErrors.Observe(AskWorkloadPlaceAsync());
        };
    }

    /// <summary>Where Install puts a workload, said in the offer of one shown once known.</summary>
    private async Task AskWorkloadPlaceAsync()
    {
        try
        {
            workloadsInto = await WorkloadPlace();
        }
        catch (FileNotFoundException)
        {
            // No .NET: the offer names no place, and Install says what is missing.
            return;
        }
        if (template is { Pack: { IsWorkload: true } pack } shown && pack.WhyNotFor(shown.Name) is null)
        {
            offerCommand.Text = Offered(pack);
        }
    }

    /// <summary>The read of the folder's templates, done once they are listed or the dialog says why they could not be.</summary>
    public Task TemplatesRead { get; }

    /// <summary>Every family the dialog offers, whatever the search; a solution template in New Solution only.</summary>
    public IReadOnlyList<TemplateFamily> Families => families;

    /// <summary>The families listed, those the search finds.</summary>
    public IReadOnlyList<TemplateFamily> Listed => listed;

    /// <summary>The templates something was made from lately, by the name each is known by (<see cref="KnownBy"/>), the
    /// newest first: what the list shows under Recent, as the search finds them.</summary>
    public IReadOnlyList<string> Recent { get; }

    /// <summary>The list's rows as shown, headings and all.</summary>
    public IReadOnlyList<TemplateRow> Rows => rows;

    /// <summary>The list's row chosen: a family's, or one under Recent; null for none.</summary>
    public TemplateRow? ChosenRow => list.SelectedItem as TemplateRow;

    /// <summary>Every template the dialog offers, family by family: those installed, and the known packages' kinds dotnet
    /// new has not got (<see cref="ProjectTemplate.Pack"/>).</summary>
    public IReadOnlyList<ProjectTemplate> Templates => [.. families.SelectMany(f => f.Types)];

    /// <summary>The family chosen.</summary>
    public TemplateFamily? Family => family;

    /// <summary>The template chosen: the family's Type.</summary>
    public ProjectTemplate? Chosen => template;

    /// <summary>The list's row for a family, by its name, for a click on it; null when it is not listed.</summary>
    public Control? FamilyRow(string name) => RowAt(rows.ToList().FindIndex(r => r.Recent is null && r.Family?.Name == name));

    /// <summary>The list's row under Recent for a template, by its name, for a click on it; null when it is not listed.</summary>
    public Control? RecentRow(string name) => RowAt(rows.ToList().FindIndex(r => r.Recent?.Name == name));

    private Control? RowAt(int at)
    {
        if (at < 0)
        {
            return null;
        }
        list.ScrollIntoView(at);
        list.UpdateLayout();
        return list.ContainerFromIndex(at);
    }

    /// <summary>The Type chooser, shown for a family of more than one.</summary>
    public ComboBox TypeChooser => typeChooser;

    /// <summary>The Types the chooser offers, by their names in it; none while it is not shown.</summary>
    public IReadOnlyList<string> TypeNames => typeRow.IsVisible && family is not null ? [.. family.Types.Select(t => t.TypeName)] : [];

    /// <summary>The search over the families.</summary>
    public string Query
    {
        get => search.Text ?? string.Empty;
        set => search.Text = value;
    }

    /// <summary>The search box, for a click into it.</summary>
    public TextBox SearchBox => search;

    public string SolutionName
    {
        get => solutionName.Text?.Trim() ?? string.Empty;
        set => solutionName.Text = value;
    }

    public string ProjectName
    {
        get => projectName.Text?.Trim() ?? string.Empty;
        set => projectName.Text = value;
    }

    /// <summary>Whether the project's name is asked: not for a solution template, which names its projects after the solution.</summary>
    public bool AsksProjectName => projectRow.IsVisible;

    /// <summary>The directory the solution's folder (or the project's) is made in.</summary>
    public string Folder
    {
        get => directory.Text?.Trim() ?? string.Empty;
        set => directory.Text = value;
    }

    public bool SameDirectory
    {
        get => sameDirectory.IsChecked == true;
        set => sameDirectory.IsChecked = value;
    }

    /// <summary>What New Solution makes for Git as the person chose it, which the window keeps for the next.</summary>
    public RepositoryChoices RepositoryChosen =>
        repositoryFiles.Aggregate(new RepositoryChoices { Repository = repositoryWanted }, (choices, file) => choices.Giving(file.File, file.Wanted));

    /// <summary>Whether Create makes a Git repository with the solution: the person's choice, where one can be made.</summary>
    public bool MakesRepository => target is null && createRepository.IsChecked == true;

    /// <summary>Why no repository is made where the directory chosen is, as the dialog says it; null where one can be.</summary>
    public string? RepositoryNote => repositoryNote.IsVisible ? repositoryNote.Text : null;

    /// <summary>The solution's format: "slnx" or "sln", as dotnet new sln takes it.</summary>
    public string SolutionFormat => format.SelectedItem as string is { } chosen ? chosen.TrimStart('.') : catalog?.SolutionFormat ?? "sln";

    /// <summary>The framework chosen; one the template does not offer is not taken.</summary>
    public string? Framework
    {
        get => framework.SelectedItem as string;
        set => framework.SelectedItem = value;
    }

    /// <summary>The language chosen; one the template does not offer is not taken.</summary>
    public string? Language
    {
        get => language.SelectedItem as string;
        set => language.SelectedItem = value;
    }

    /// <summary>The labels of the template's options shown now.</summary>
    public IReadOnlyList<string> OptionLabels => options.Labels;

    /// <summary>The control that sets an option, by its label, for a click; null when none is shown.</summary>
    public Control? OptionEditor(string label) => options.Editor(label);

    /// <summary>The link that opens the template's options waiting under More options.</summary>
    public Button MoreOptions => options.MoreOptions;

    /// <summary>How the project made is to run, set up once it is open: none for a template that is no service.</summary>
    public ProjectSetup Setup
    {
        get => setup.IsEnabled && setup.SelectedIndex > 0 ? (ProjectSetup)setup.SelectedIndex : ProjectSetup.None;
        set => setup.SelectedIndex = (int)value;
    }

    /// <summary>The set-up chooser, for a click on it.</summary>
    public ComboBox SetupChooser => setup;

    /// <summary>Whether a set-up is offered: with the set-up as its index, false where it is greyed.</summary>
    public bool Offers(ProjectSetup kind) => setup.IsEnabled && setups[(int)kind].IsEnabled;

    /// <summary>What the set-up chosen makes, or why none is offered.</summary>
    public string SetupNote => setupNote.Text ?? string.Empty;

    /// <summary>The command line Create runs for the project, as the dialog shows it.</summary>
    public string Command => command.Text ?? string.Empty;

    /// <summary>What the dialog offers for a template not installed (the words for its package, and the command Install
    /// runs); null when the template chosen is installed.</summary>
    public string? Offer => offer.IsVisible ? $"{offerText.Text}\n{offerCommand.Text}" : null;

    /// <summary>The Install button, for a click on it.</summary>
    public Button InstallButton => install;

    /// <summary>The link under the set-up's note that installs what a greyed set-up needs (Aspire's templates), shown only
    /// while one is greyed for it.</summary>
    public Button SetupInstall => installSetup;

    /// <summary>What the last install's dotnet new install wrote, as the dialog shows it.</summary>
    public string InstallOutput
    {
        get
        {
            installOutput.Flush();
            return installOutput.Document.Snapshot.ToString();
        }
    }

    public bool IsInstalling => installing is not null;

    /// <summary>Why the last Create was refused or failed, why an install failed, or why the templates could not be read;
    /// null when none.</summary>
    public string? Problem => problem.IsVisible ? problem.Text : null;

    /// <summary>Copy Command, shown beside a problem that asks the person to run a command themselves.</summary>
    public CopyButton CopyCommandButton => copyCommand;

    private bool SolutionNamed => SolutionName.Length > 0 && SolutionName != solutionGiven;

    private bool ProjectNamed => ProjectName.Length > 0 && ProjectName != projectGiven;

    /// <summary>The name dotnet new is given: a solution template's is the solution's.</summary>
    private string NameGiven => template is { IsSolution: true } || ScriptGame ? SolutionName : ProjectName;

    /// <summary>Whether the template chosen makes a Godot game of GDScript, which is its folder alone, no project of a solution.</summary>
    private bool ScriptGame => template is { GodotGame: true } && Language == OwnTemplates.GDScript;

    /// <summary>The Create button, for a click on it.</summary>
    public Button CreateButton => create;

    /// <summary>What the dialog notes of the template chosen before Create: a Windows-only app's off Windows, a Godot game's
    /// without the Godot it needs or on a framework that Godot's editor builds or runs no game of here; null for any other.</summary>
    public string? WindowsNote => windowsNote.IsVisible ? windowsNote.Text : null;

    /// <summary>What the dialog says under the framework: a C# Godot game's newest .NET that its Godot builds and runs here,
    /// where older than Passenger's; null where it says nothing.</summary>
    public string? FrameworkNote => frameworkNote.IsVisible ? frameworkNote.Text : null;

    /// <summary>What Create made, once it closed the dialog; null until then, and when given up.</summary>
    public CreatedProjects? Created { get; private set; }

    /// <summary>Create, as its button does: what it makes, or why not, the dialog closing once it is made.</summary>
    public async Task CreateAsync()
    {
        if (creating is not null || installing is not null || template is null)
        {
            return;
        }
        if (!TemplatesRead.IsCompleted)
        {
            // The templates shown may be another SDK's until the folder's own are read.
            await TemplatesRead;
            if (creating is not null || installing is not null || template is null)
            {
                return;
            }
        }
        if (template.GodotGame)
        {
            await godotFound;
        }
        if (WhyNot() is { } refused)
        {
            Fail(refused);
            return;
        }
        Plan plan = Planned();
        // A directory taken into a Git repository since the dialog last looked goes into it, as the dialog then says.
        if (MakesRepository && WorkspaceTrust.RepositoryOf(PathNames.Canonical(plan.Root)) is { } holding)
        {
            inRepository = PathNames.Shown(holding, null);
            ShowRepository();
        }
        Writes writes = new(plan.Root);
        ProjectSetup setUp = Setup;
        using CancellationTokenSource cancel = new();
        creating = cancel;
        Fail(null);
        Busy(true);
        try
        {
            if (!Directory.Exists(plan.Root))
            {
                Directory.CreateDirectory(plan.Root);
                writes.Made(plan.Root);
            }
            // A new solution's folder is the person's own code from its first file, trusted before anything is restored.
            if (target is null && WorkspaceTrust.TrustsAlone(PathNames.Canonical(plan.Root)) && !AgentAsks.PersonsAlone(Refusals.TrustIsThePersons))
            {
                WorkspaceTrust.Trust(PathNames.Canonical(plan.Root));
            }
            if (plan.Solution is not null && !template.IsSolution)
            {
                progress.Text = $"Creating the solution {SolutionName}…";
                if (!await MakeSolutionAsync(plan, writes, cancel.Token))
                {
                    return;
                }
            }
            if (template.GodotGame)
            {
                // A game in the repository's top folder has its own .gitignore's lines in the repository's.
                (string Heading, string Text)? ignores = Gives(RepositoryFile.GitIgnore) && PathNames.Same(plan.ProjectFolder, plan.Root) ? ("Godot", GodotGames.Ignores) : null;
                if (await MakeGameAsync(plan, writes, ignores is not null, cancel.Token) is { } game && await MakeRepositoryAsync(plan, writes, ignores, cancel.Token))
                {
                    Created = game;
                    creating = null;
                    Close(Created);
                }
                return;
            }
            if (template.OwnProject)
            {
                progress.Text = $"Writing {NameGiven} from Passenger's {template.Name}…";
                if (await writes.During(() => WriteOwnAsync(plan.ProjectFolder, cancel.Token)) is { } unmade)
                {
                    await FailedAsync($"{NameGiven} could not be created: {unmade}", writes);
                    return;
                }
            }
            else
            {
                progress.Text = $"Creating {NameGiven} from {template.Name} (dotnet new {template.ShortName})…";
                ChildResult made = await writes.During(() => RunAsync(Arguments(plan.ProjectFolder), plan.Root, cancel.Token));
                if (!made.Succeeded)
                {
                    await FailedAsync($"{NameGiven} could not be created: {made.Said}", writes);
                    return;
                }
            }
            if (madeHold is { } hold)
            {
                madeHold = null;
                hold.Reached.TrySetResult();
                await hold.Release.WaitAsync(cancel.Token);
            }
            List<string> projects = ProjectsIn(plan.ProjectFolder);
            if (projects.Count == 0)
            {
                await FailedAsync($"dotnet new {template.ShortName} made no project in {plan.ProjectFolder}", writes);
                return;
            }
            IReadOnlyList<string> takenOut = await writes.During(() => BackgroundWork.Run(() => DeveloperTools.TakeOut(plan.ProjectFolder), cancel.Token), plan.ProjectFolder);
            // The restore and the solution read the files once they hold what was taken out.
            if (await Editors.EditorArea.LandedAsync(takenOut, said => progress.Text = said.Shown) is [(string unwritten, Exception notLanded), ..])
            {
                await FailedAsync($"{NameGiven} could not be created: {CSharp.WorkspaceEdits.Unwritten(unwritten, notLanded)}", writes);
                return;
            }
            List<(string Project, CentralPackages Central)> central = [];
            foreach (string project in projects)
            {
                if (FileText.Load(project) is { } file && ProjectEdits.VersionedPackages(file.Text).Count > 0)
                {
                    progress.Text = $"Reading how {Path.GetFileNameWithoutExtension(project)}'s packages are managed…";
                    if (await CentralPackages.OfAsync(project, null, cancel.Token) is { } managed)
                    {
                        central.Add((project, managed));
                    }
                }
            }
            string? unrestored = null;
            if (central.Count == 0 && (Variant().SkipRestoreOption is not null || template.OwnProject))
            {
                // The template's own restore, after the take-out.
                foreach (string project in projects)
                {
                    progress.Text = $"Restoring {Path.GetFileNameWithoutExtension(project)}…";
                    if (await writes.During(() => ProjectTemplates.RestoreAsync(project, plan.Root, cancel.Token, windowsTargeting: template.WindowsOnly is not null), Path.Combine(Path.GetDirectoryName(project)!, "obj")) is { } said)
                    {
                        unrestored ??= $"{Path.GetFileNameWithoutExtension(project)} did not restore: {said}";
                    }
                }
            }
            string? madeSolution = plan.Solution;
            if (template.IsSolution)
            {
                // The template's own solution, else one made for what it made, as dotnet new sln would.
                madeSolution = SolutionIn(plan.Root);
                if (madeSolution is null)
                {
                    progress.Text = $"Creating the solution {SolutionName}…";
                    if (!await MakeSolutionAsync(plan, writes, cancel.Token))
                    {
                        return;
                    }
                    madeSolution = plan.Solution;
                }
            }
            if (!await MakeRepositoryAsync(plan, writes, null, cancel.Token))
            {
                return;
            }
            Created = new CreatedProjects(madeSolution is null ? null : PathNames.Canonical(madeSolution), projects, PathNames.Canonical(plan.ProjectFolder), setUp)
            {
                Central = central,
                Unrestored = unrestored,
                Outside = writes.Outside,
            };
            creating = null;
            Close(Created);
        }
        catch (OperationCanceledException)
        {
            // Stopped: dotnet new is ended, and what it made goes.
            await writes.RemoveAsync();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or TimeoutException)
        {
            await FailedAsync($"{NameGiven} could not be created: {error.Message}", writes);
        }
        finally
        {
            creating = null;
            Busy(false);
        }
    }

    /// <summary>A Godot game written as Godot's editor writes a new project (<see cref="GodotGames"/>) in the plan's project
    /// folder, the solution made already for one in C#, which has one of its own too where the Godot found would export its
    /// C# from no other (<see cref="OwnsSolution"/>), its project restored then from that Godot's own packages, its .gitignore
    /// left to the repository's where that takes its lines (<paramref name="ignored"/>); what was made, or null, what Create
    /// made removed and why said, when it could not be written.</summary>
    private async Task<CreatedProjects?> MakeGameAsync(Plan plan, Writes writes, bool ignored, CancellationToken cancel)
    {
        GodotFound found = (await godotFound)!;
        bool csharp = !ScriptGame;
        string name = NameGiven;
        progress.Text = $"Writing the Godot game {name}…";
        IReadOnlyList<(string Path, string Text)> files = [.. GodotGames.Files(name, csharp, found.Version ?? string.Empty, Framework, found.Packages,
                OwnsSolution(plan) ? Guid.NewGuid() : null)
            .Where(f => !ignored || f.Path != RepositoryFiles.NameOf(RepositoryFile.GitIgnore))];
        string folder = plan.ProjectFolder;
        string? unwritten = await writes.During(() => BackgroundWork.Run(() =>
        {
            try
            {
                Directory.CreateDirectory(folder);
                foreach ((string path, string text) in files)
                {
                    FileText.SaveNew(Path.Combine(folder, path), text);
                }
                return null;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return error.Message;
            }
        }, cancel));
        if (unwritten is not null)
        {
            await FailedAsync($"{name} could not be created: {unwritten}", writes);
            return null;
        }
        List<string> projects = [];
        string? unrestored = null;
        if (csharp)
        {
            string project = PathNames.Canonical(Path.Combine(folder, $"{name}.csproj"));
            projects.Add(project);
            progress.Text = $"Restoring {name} from Godot {found.Version}'s own packages…";
            if (await writes.During(() => ProjectTemplates.RestoreAsync(project, plan.Root, cancel), folder) is { } said)
            {
                unrestored = $"{name} did not restore: {said}";
            }
        }
        return new CreatedProjects(plan.Solution is null ? null : PathNames.Canonical(plan.Solution), projects, PathNames.Canonical(folder), ProjectSetup.None)
        {
            Unrestored = unrestored,
            Game = true,
        };
    }

    /// <summary>The Git repository New Solution makes in the solution's folder once all else is made, where the person chose
    /// one, given the files chosen, each written only where a template wrote none; false, what Create made removed and why
    /// said, where dotnet new or git could not make it. <paramref name="besides"/> are lines its .gitignore takes too.</summary>
    private async Task<bool> MakeRepositoryAsync(Plan plan, Writes writes, (string Heading, string Text)? besides, CancellationToken cancel)
    {
        if (!MakesRepository)
        {
            return true;
        }
        string root = PathNames.Canonical(plan.Root);
        RepositoryFile[] given = [.. repositoryFiles.Where(f => f.IsChosen).Select(f => f.File)];
        string? failed = await writes.During(async () =>
        {
            List<(RepositoryFile File, string Text)> texts = [];
            foreach (RepositoryFile file in given)
            {
                progress.Text = $"Making {RepositoryFiles.NameOf(file)}…";
                (string? text, string? why) = await RepositoryFiles.TextAsync(file, root, cancel, file == RepositoryFile.GitIgnore ? besides : null);
                if (text is null)
                {
                    return $"{RepositoryFiles.NameOf(file)} could not be made: {why}";
                }
                texts.Add((file, text));
            }
            progress.Text = "Creating the Git repository…";
            GitResult init = await Git.InitAsync(root);
            return init.Succeeded ? (await RepositoryFiles.WriteAsync(root, texts)).Why : $"No Git repository was created: {init.Message}";
        }, plan.Root);
        if (failed is not null)
        {
            await FailedAsync(failed, writes);
            return false;
        }
        return true;
    }

    /// <summary>Whether the C# Godot game made as planned needs a solution of its own beside its project, which the Godot found
    /// exports its C# from (<see cref="GodotGames.NeedsOwnSolution"/>): all but one in the folder of the solution it joins
    /// where that Godot takes that solution.</summary>
    private bool OwnsSolution(Plan plan) => template is { GodotGame: true } && !ScriptGame
        && GodotGames.NeedsOwnSolution(plan.ProjectFolder, NameGiven, plan.Solution ?? target?.Solution, GodotExecutables.FindsSolutionByProject(GodotVersion));

    /// <summary>Whether Create gives the repository it makes the file.</summary>
    private bool Gives(RepositoryFile file) => MakesRepository && repositoryFiles[(int)file].IsChosen;

    /// <summary>Why a Godot game cannot be made here (<see cref="GodotGames.WhyNot"/>); null while the Godot is still looked for, or it can.</summary>
    private string? GodotWhyNot() => template is not { GodotGame: true } || !godotFound.IsCompletedSuccessfully ? null
        : GodotGames.WhyNot(godotFound.Result, ScriptGame, GodotLaunch.NotFound)?.Shown;

    /// <summary>Passenger's own Godot game beside dotnet new's templates, its C# project on those frameworks the console app
    /// offers that Godot runs, as far as the runtimes are read yet, by default the newest the Godot found's editor builds and
    /// runs here (<see cref="GodotGames.Default"/>), once read.</summary>
    private TemplateFamily GodotFamily(TemplateCatalog read)
    {
        TemplateVariant? console = read.Templates.FirstOrDefault(t => t.Pack is null && t.ShortNames.Contains("console"))?.Variant("C#", null);
        IReadOnlyList<string> offered = console?.Frameworks ?? [];
        int oldest = godotFound.IsCompletedSuccessfully && godotFound.Result is { } found ? found.OldestDotnet : GodotFound.EarliestDotnet;
        IReadOnlyList<string> runs = GodotGames.Runnable(offered, runtimes.IsCompletedSuccessfully ? runtimes.Result : [], oldest);
        ProjectTemplate game = OwnTemplates.GodotGame(runs, GodotGames.Default(runs, GodotTargets?.Newest?.Major), scripts: target is null);
        return new TemplateFamily(game.Name, [game]);
    }

    /// <summary>Passenger's own WinUI app beside dotnet new's templates (<see cref="OwnTemplates.WinUIApp"/>), on the frameworks
    /// the console app offers from .NET 8, which the Windows App SDK takes, its default the console app's.</summary>
    private static TemplateFamily WinUIFamily(TemplateCatalog read)
    {
        TemplateVariant? console = read.Templates.FirstOrDefault(t => t.Pack is null && t.ShortNames.Contains("console"))?.Variant("C#", null);
        IReadOnlyList<string> offered = [.. (console?.Frameworks ?? []).Where(f => FrameworkNames.Major(f) is >= 8)];
        ProjectTemplate app = OwnTemplates.WinUIApp(offered, console?.DefaultFramework is { } chosen && offered.Contains(chosen) ? chosen : offered.FirstOrDefault());
        return new TemplateFamily(app.Name, [app]);
    }

    /// <summary>Whether the WinUI app chosen is made packaged, as its Packaging option says.</summary>
    private bool Packaged =>
        Variant().Options.FirstOrDefault(o => o.Name == OwnTemplates.Packaging) is not { } packaging || options.ValueOf(packaging) == OwnTemplates.Packaged;

    /// <summary>The files of Passenger's own project template chosen, written where dotnet new would write its own: a WinUI
    /// app's, packaged as chosen, its package named for this user. Null once written, else why not.</summary>
    private Task<string?> WriteOwnAsync(string folder, CancellationToken cancel)
    {
        bool packaged = Packaged;
        string name = NameGiven;
        string user = new([.. Environment.UserName.Where(c => char.IsAsciiLetterOrDigit(c) || c is ' ' or '.' or '-' or '_')]);
        IReadOnlyList<(string Path, string Text)> files = WinUIApps.Files(name, Framework ?? "net8.0", packaged, WinUIApps.IdentityOf(name, Guid.NewGuid()),
            $"CN={(user.Length > 0 ? user : "Developer")}");
        IReadOnlyList<(string Path, byte[] Png)> logos = packaged ? WinUIApps.Logos() : [];
        return BackgroundWork.Run(() =>
        {
            try
            {
                Directory.CreateDirectory(folder);
                foreach ((string path, string text) in files)
                {
                    string into = Path.Combine(folder, path);
                    Directory.CreateDirectory(Path.GetDirectoryName(into)!);
                    FileText.SaveNew(into, text);
                }
                foreach ((string path, byte[] png) in logos)
                {
                    string into = Path.Combine(folder, path);
                    Directory.CreateDirectory(Path.GetDirectoryName(into)!);
                    AtomicFile.Write(into, png);
                }
                return null;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return error.Message;
            }
        }, cancel);
    }

    /// <summary>What a C# Godot game can target for the Godot found, once read; null before, or where nothing here says.</summary>
    private GodotEditorDotnet.GameTargets? GodotTargets => targets.IsCompletedSuccessfully ? targets.Result : null;

    /// <summary>What the dialog says under a C# Godot game's framework: the newest .NET whose game the Godot found's editor
    /// builds and runs here, where older than Passenger's own; null for any other.</summary>
    private string? GodotDotnetSaid()
    {
        if (template is not { GodotGame: true } || ScriptGame || GodotTargets is not { Newest: { } newest } godot || !runtimes.IsCompletedSuccessfully
            || runtimes.Result.Where(r => !VersionOrder.IsPrerelease(r)).Select(VersionOrder.Major).Max() is not int own || own <= newest.Major)
        {
            return null;
        }
        return $"{godot.Editor} builds and runs a game here on .NET {newest.Major} at most, that of {PathNames.Shown(newest.Root, null)}, older than Passenger's .NET {own}";
    }

    /// <summary>Once the Godot is found, the runtimes read and what it builds and runs, the Godot game listed again on the
    /// frameworks Godot runs, and the template chosen shown again for a Godot game's words.</summary>
    private async Task ShowGodotAsync()
    {
        await Task.WhenAll(godotFound, runtimes, targets);
        if (catalog is not null && creating is null)
        {
            families = TemplateFamilies.With([.. families.Where(f => !f.Types.Any(t => t.GodotGame))], GodotFamily(catalog));
            Filter(searched: false);
        }
        if (template is { GodotGame: true })
        {
            Retarget();
        }
    }

    /// <summary>dotnet new sln for the plan's solution; false, what Create made removed and why said, when it failed.</summary>
    private async Task<bool> MakeSolutionAsync(Plan plan, Writes writes, CancellationToken cancel)
    {
        ChildResult solution = await writes.During(() => RunAsync(["sln", "--name", SolutionName, "--output", plan.Root, .. FormatArguments()], plan.Root, cancel));
        if (!solution.Succeeded)
        {
            await FailedAsync($"The solution could not be created: {solution.Said}", writes);
        }
        return solution.Succeeded;
    }

    /// <summary>Holds the next Create once dotnet new has made its project, before anything else it does, until
    /// <paramref name="release"/> ends or Create is stopped: a test's. Done once it is held.</summary>
    public Task HoldNextMade(Task release)
    {
        TaskCompletionSource reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        madeHold = (release, reached);
        return reached.Task;
    }

    /// <summary>Install, as its button does: the chosen template's package or workload installed, its output shown as it
    /// comes, then the templates read again and the one installed chosen, with its options.</summary>
    public Task InstallAsync() => template is { Pack: { Unbuilt: null } pack } wanted ? InstallAsync(pack, wanted) : Task.CompletedTask;

    /// <summary>dotnet new install of a package, or a workload through the window's one install of them (<see cref="Workloads"/>),
    /// its output shown as it comes, then the templates read again: for the template chosen (<paramref name="wanted"/>),
    /// which the one installed takes the place of, else for a set-up the package's templates make, offered once they are
    /// read. Output of a failure stays shown.</summary>
    private async Task InstallAsync(TemplatePack pack, ProjectTemplate? wanted)
    {
        if (installing is not null || creating is not null)
        {
            return;
        }
        using CancellationTokenSource cancel = new();
        installing = cancel;
        Fail(null);
        progress.Text = $"Installing {pack.Named} ({pack.Command})…";
        Busy(true);
        installOutput.Clear();
        installOutput.IsVisible = true;
        try
        {
            (string? failed, string? run) = pack.IsWorkload ? await InstallWorkloadAsync(pack, cancel.Token) : (await InstallPackageAsync(pack, cancel.Token), null);
            if (cancel.IsCancellationRequested)
            {
                return;
            }
            if (failed is not null)
            {
                Fail(failed, run);
                return;
            }
            ProjectTemplates.Forget();
            progress.Text = "Reading the templates…";
            // The Type offered stays chosen, now the one installed.
            await RefreshAsync();
            if (wanted is not null && template is { Pack: not null })
            {
                Fail($"{pack.Named} is installed, but dotnet new has no {wanted.Name} ({wanted.ShortName}) from it");
            }
            else if (wanted is null && AspireMissing() is not null)
            {
                Fail($"{pack.Id} is installed, but dotnet new has no Aspire AppHost (aspire-apphost) from it");
            }
            else
            {
                installOutput.IsVisible = false;
            }
        }
        finally
        {
            installing = null;
            Busy(false);
        }
    }

    /// <summary>dotnet new install of a package, its output shown as it comes: null once installed, else why not.</summary>
    private async Task<string?> InstallPackageAsync(TemplatePack pack, CancellationToken cancel)
    {
        using ProcessRunner runner = new(installOutput);
        if (runner.StartDotnet(ProjectTemplates.New(["install", pack.Id]), InstallFolder()) is { } refused)
        {
            return $"Installation of {pack.Named} has failed: {refused}";
        }
        BackgroundWork.Track(runner.Ended);
        int code;
        using (cancel.Register(runner.Stop))
        {
            code = await runner.Ended;
        }
        return code == 0 ? null : $"Installation of {pack.Named} has failed ({ExitCodes.Said(code)}): its output says why";
    }

    /// <summary>A workload installed through the window's one install of them, its stages said under the dialog and the
    /// lines dotnet writes shown as they come: null once installed, else what it came to and any command left the person to run.</summary>
    private async Task<(string? Failed, string? ToRun)> InstallWorkloadAsync(TemplatePack pack, CancellationToken cancel)
    {
        (bool installed, string said, string? run) = await Workloads([pack.Id], stage => progress.Text = $"{stage}…", line => installOutput.Sink.Write($"{line}\n"), cancel);
        return installed ? (null, null) : (said, run);
    }

    /// <summary>Where dotnet new install runs, whose NuGet configuration says where the package comes from: the directory
    /// chosen, else where the templates were read.</summary>
    private string InstallFolder() => Folder.Length > 0 && Path.IsPathFullyQualified(Folder) && Directory.Exists(Folder) ? Folder : readFrom;

    /// <summary>Cancel: stops a Create or an install under way, removing what a Create made, and closes the dialog.</summary>
    public void Cancel()
    {
        creating?.Cancel();
        installing?.Cancel();
        Close(null);
    }

    /// <summary>Where Create puts things: the folder it makes (the solution's, or the project's), the solution file, and
    /// the project's folder.</summary>
    private sealed record Plan(string Root, string? Solution, string ProjectFolder);

    private Plan Planned()
    {
        string folder = Path.GetFullPath(Folder);
        if (target is not null)
        {
            string project = Path.Combine(folder, ProjectName);
            return new Plan(project, null, project);
        }
        string root = Path.Combine(folder, SolutionName);
        string solution = Path.Combine(root, $"{SolutionName}.{SolutionFormat}");
        return template is { IsSolution: true } ? new Plan(root, solution, root)
            : ScriptGame ? new Plan(root, null, root)
            : new Plan(root, solution, SameDirectory ? root : Path.Combine(root, ProjectName));
    }

    /// <summary>The solution file a solution template made at its top, the one of the solution's name first.</summary>
    private string? SolutionIn(string root) =>
        Directory.EnumerateFiles(root).Where(f => Path.GetExtension(f).ToLowerInvariant() is ".sln" or ".slnx")
            .OrderBy(f => Path.GetFileNameWithoutExtension(f).Equals(SolutionName, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(f => f, StringComparer.Ordinal).FirstOrDefault();

    /// <summary>Why Create would make nothing, or null: the names first, then where it goes, then the options.</summary>
    private string? WhyNot()
    {
        if (template is null)
        {
            return "Choose a template";
        }
        if (template.Pack is { } pack)
        {
            return pack.WhyNotFor(template.Name)?.Shown ?? $"{template.Name} comes with {pack.Named}, which is not installed: Install it first";
        }
        if (template.GodotGame && GodotWhyNot() is { } godot)
        {
            return godot;
        }
        if (target is null && ProjectNames.Problem(SolutionName, "Solution", namesCode: false) is { } solution)
        {
            return solution;
        }
        if (!template.IsSolution && !ScriptGame && ProjectNames.Problem(ProjectName, "Project", namesCode: Variant().Language is not ("F#" or "VB")) is { } project)
        {
            return project;
        }
        if (Folder.Length == 0)
        {
            return "A directory is needed";
        }
        if (!Path.IsPathFullyQualified(Folder))
        {
            return $"{Folder} is not a full path";
        }
        if (target is not null && target.Projects.Contains(ProjectName, StringComparer.OrdinalIgnoreCase))
        {
            return $"Project {ProjectName} already exists in the solution";
        }
        string root = Planned().Root;
        string what = target is null ? $"Solution {SolutionName}" : $"Project {ProjectName}";
        if (File.Exists(root))
        {
            return $"{what} cannot be created: {root} is a file";
        }
        if (Directory.Exists(root) && Directory.EnumerateFileSystemEntries(root).Any())
        {
            return $"{what} already exists in this location: {root} is not empty";
        }
        // A folder not trusted (a new solution's an agent's input makes too) takes no restore, which a template that cannot skip it would run.
        if (Variant() is { Restores: true, SkipRestoreOption: null } && !WorkspaceTrust.Trusts(root) && (target is not null || AgentAsks.Inputting || !WorkspaceTrust.TrustsAlone(PathNames.Canonical(root))))
        {
            return Refusals.RestoresUntrusted(template.Name).Shown;
        }
        return options.WhyNot();
    }

    /// <summary>dotnet new's arguments for the project: its template by short name, name and folder (none in the line the
    /// dialog shows), language, framework, and each option enabled and changed from its default.</summary>
    private List<string> Arguments(string? output)
    {
        TemplateVariant variant = Variant();
        List<string> arguments = [template!.ShortName, "--name", NameGiven];
        if (output is not null)
        {
            arguments.AddRange(["--output", output, "--no-update-check"]);
            if (variant.SkipRestoreOption is { } skip)
            {
                // Restored once Accelerate's tools are out of it, rather than with them.
                arguments.AddRange([$"--{skip}", "true"]);
            }
        }
        if (variant.Language is { } chosen)
        {
            arguments.AddRange(["--language", chosen]);
        }
        if (variant.FrameworkOption is { } option && Framework is { } target)
        {
            arguments.AddRange([$"--{option}", target]);
        }
        arguments.AddRange(options.Arguments());
        return arguments;
    }

    private IEnumerable<string> FormatArguments() =>
        catalog is { SolutionFormats.Count: > 1 } ? ["--format", SolutionFormat] : [];

    private TemplateVariant Variant() => template!.Variant(Language, Framework);

    /// <summary>dotnet new with these arguments, in the IDE's hive.</summary>
    private static Task<ChildResult> RunAsync(IEnumerable<string> arguments, string folder, CancellationToken cancel)
    {
        Task<ChildResult> run = ChildProcesses.RunAsync(ProjectTemplates.NewCommand(arguments, folder), limit: TimeSpan.FromMinutes(10), cancel: cancel);
        BackgroundWork.Track(run);
        return run;
    }

    /// <summary>The project files a template made, the one of its name first, outside build output (<see cref="FolderWalk"/>).</summary>
    private List<string> ProjectsIn(string folder) =>
        [.. FolderWalk.Files(folder)
            .Where(p => Path.GetExtension(p).ToLowerInvariant() is ".csproj" or ".fsproj" or ".vbproj")
            .OrderBy(p => Path.GetFileNameWithoutExtension(p).Equals(NameGiven, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(p => p, StringComparer.Ordinal)];

    private async Task FailedAsync(string why, Writes writes)
    {
        await writes.RemoveAsync();
        Fail(why);
    }

    /// <summary>What a Create wrote under its folder, which one that failed or was stopped takes away alone: the folder it
    /// made, and what came while a step of its own ran (dotnet new, a restore), anything there before or come between its
    /// steps (another program's) left, with the folders holding it; and what dotnet new wrote above the folder
    /// (<see cref="FilesAbove"/>), put back as it was. A step stopped counts as running until the removal, so what it was
    /// writing as it was ended goes too. UI thread only; the disk read off it.</summary>
    private sealed class Writes(string root)
    {
        private readonly HashSet<string> made = new(PathNames.Comparer);

        /// <summary>Each file dotnet new wrote above the folder, with its text before (null for one it made), first first.</summary>
        private readonly List<(string Path, FileText? Before)> outside = [];

        /// <summary>What was there as the step running began, and where its writes go; null between steps.</summary>
        private (HashSet<string> Before, string? Within, FilesAbove? Above)? running;

        public void Made(string path) => made.Add(path);

        /// <summary>The files dotnet new wrote above the folder, each with its text before, null for one it made.</summary>
        public IReadOnlyList<(string Path, FileText? Before)> Outside => outside;

        /// <summary>Runs a step, what came under the folder meanwhile (under <paramref name="within"/> alone, when given)
        /// taken as its writes; one writing the whole folder (dotnet new) has what it wrote above it taken too.</summary>
        public async Task<T> During<T>(Func<Task<T>> step, string? within = null)
        {
            (HashSet<string> before, FilesAbove? above) = await BackgroundWork.Run(() => (Entries(root), within is null ? FilesAbove.Of(root) : null));
            running = (before, within, above);
            T done = await step();
            (HashSet<string> after, IReadOnlyList<(string Path, FileText? Before)> wrote) = await BackgroundWork.Run(() => (Entries(root), above?.Wrote() ?? []));
            made.UnionWith(after.Where(e => Its(e, before, within)));
            Above(outside, wrote);
            running = null;
            return done;
        }

        /// <summary>Takes away what was written, deepest first, a folder only once nothing is left in it, and puts back what
        /// dotnet new wrote above the folder.</summary>
        public Task RemoveAsync()
        {
            List<string> ours = [.. made];
            List<(string Path, FileText? Before)> above = [.. outside];
            (HashSet<string> Before, string? Within, FilesAbove? Above)? open = running;
            return BackgroundWork.Run(() =>
            {
                if (open is { } step)
                {
                    ours.AddRange(Entries(root).Where(e => Its(e, step.Before, step.Within)));
                    Above(above, step.Above?.Wrote() ?? []);
                }
                foreach ((string path, FileText? before) in above)
                {
                    try
                    {
                        if (before is null)
                        {
                            File.Delete(path);
                        }
                        else
                        {
                            FileText.SaveOver(path, before, before.Text);
                        }
                    }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                    {
                        IdeErrors.Write($"A new project that could not be made left {path} as dotnet new wrote it: {error.Message}");
                    }
                }
                foreach (string entry in ours.Distinct(PathNames.Comparer).OrderByDescending(e => e.Length))
                {
                    try
                    {
                        if (Directory.Exists(entry) && new DirectoryInfo(entry).LinkTarget is null)
                        {
                            if (!Directory.EnumerateFileSystemEntries(entry).Any())
                            {
                                Directory.Delete(entry);
                            }
                        }
                        else
                        {
                            File.Delete(entry);
                        }
                    }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                    {
                        IdeErrors.Write($"A new project that could not be made left {entry}: {error.Message}");
                    }
                }
            });
        }

        private static bool Its(string entry, HashSet<string> before, string? within) =>
            !before.Contains(entry) && (within is null || PathNames.Within(entry, within));

        /// <summary>Files written above the folder added to those taken, a file written before keeping its first text.</summary>
        private static void Above(List<(string Path, FileText? Before)> taken, IReadOnlyList<(string Path, FileText? Before)> wrote) =>
            taken.AddRange(wrote.Where(w => !taken.Any(t => PathNames.Same(t.Path, w.Path))));

        /// <summary>Every file and folder under a folder by its path, links not entered; none when it is not there.</summary>
        private static HashSet<string> Entries(string folder)
        {
            HashSet<string> entries = new(PathNames.Comparer);
            try
            {
                Walk(folder);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // Gone or shut: what is under it is no Create's to take away.
            }
            return entries;

            void Walk(string at)
            {
                foreach (FileSystemInfo entry in new DirectoryInfo(at).EnumerateFileSystemInfos("*", new EnumerationOptions { AttributesToSkip = 0 }))
                {
                    entries.Add(entry.FullName);
                    if (entry is DirectoryInfo && entry.LinkTarget is null)
                    {
                        Walk(entry.FullName);
                    }
                }
            }
        }
    }

    /// <summary>Reads the folder's templates and shows what the read brings, keeping the family and Type chosen: first, when
    /// the dialog has nothing yet, what dotnet new listed last, then the read itself (a memory of it once read ahead).</summary>
    private async Task RefreshAsync()
    {
        string folder = readFrom;
        try
        {
            if (catalog is null)
            {
                TemplateCatalog? last = null;
                try
                {
                    last = await BackgroundWork.Run(() => ProjectTemplates.LastListedAsync(folder));
                }
                catch (Exception error) when (ProjectTemplates.Unreadable(error))
                {
                    // The read itself says why.
                }
                if (last is not null && catalog is null && PathNames.Same(folder, readFrom))
                {
                    Show(last);
                }
            }
            TemplateCatalog read = await BackgroundWork.Run(() => ProjectTemplates.LoadAsync(folder));
            if (!PathNames.Same(folder, readFrom))
            {
                return;
            }
            Show(read);
            if (readFailed)
            {
                readFailed = false;
                Fail(null);
            }
        }
        catch (Exception error) when (ProjectTemplates.Unreadable(error))
        {
            if (!PathNames.Same(folder, readFrom))
            {
                return;
            }
            if (catalog is null)
            {
                loading.Text = TemplateList.Unread(error);
                loading.IsVisible = true;
            }
            readFailed = true;
            Fail(TemplateList.Unread(error));
        }
    }

    /// <summary>The templates read again once the directory chosen is under another folder than those shown: the SDK there
    /// may be another, making other templates and formats, or none.</summary>
    private async Task FollowFolderAsync()
    {
        await FollowRepositoryAsync();
        if (Existing(Folder) is { } there && !PathNames.Same(there, readFrom))
        {
            readFrom = there;
            await RefreshAsync();
        }
    }

    /// <summary>The nearest folder that exists of a full path, the path itself where it does; null for none.</summary>
    private static string? Existing(string path)
    {
        for (string? at = path.Length > 0 && Path.IsPathFullyQualified(path) ? path : null; at is not null; at = Path.GetDirectoryName(at))
        {
            if (Directory.Exists(at))
            {
                return at;
            }
        }
        return null;
    }

    /// <summary>The templates of a read, in families, the family and Type chosen kept where they still are (a Type not
    /// installed becomes the one installed); a read of what is shown already changes nothing, and none lands while
    /// Create runs, which has chosen.</summary>
    private void Show(TemplateCatalog read)
    {
        if (ReferenceEquals(read, catalog) || catalog?.Shape == read.Shape || creating is not null)
        {
            return;
        }
        catalog = read;
        foreach (FileChoice file in repositoryFiles)
        {
            file.Missing = RepositoryFiles.TemplateOf(file.File) is { } shortName && !read.Items.Any(t => t.Pack is null && t.ShortNames.Contains(shortName, StringComparer.OrdinalIgnoreCase))
                ? $"dotnet new has no {shortName} template here" : null;
        }
        families = TemplateFamilies.With(TemplateFamilies.With([.. read.Families.Select(f => target is null ? f : f.Projects()).OfType<TemplateFamily>()], GodotFamily(read)),
            WinUIFamily(read));
        setting = true;
        string? formatWas = format.SelectedItem as string;
        List<string> formats = [.. read.SolutionFormats.Select(f => $".{f}")];
        format.ItemsSource = formats;
        format.SelectedIndex = formatWas is not null && formats.Contains(formatWas) ? formats.IndexOf(formatWas) : 0;
        formatNote.Text = SolutionFormatNote.Of(read.Sdk, formats);
        formatNote.IsVisible = formatNote.Text.Length > 0;
        setting = false;
        Filter(searched: false);
    }

    /// <summary>Lists the families the search finds, under Recent the templates made from lately that it finds. A search
    /// typed opens the family chosen, or else the first row found, on the Type it names; a read shown keeps the Type
    /// chosen, else its family, else takes the first row, the newest of Recent where it has any.</summary>
    private void Filter(bool searched)
    {
        string[] words = Query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        named.Clear();
        List<TemplateFamily> found = [];
        foreach (TemplateFamily each in families)
        {
            if (each.Matches(words, out IReadOnlyList<ProjectTemplate> types))
            {
                found.Add(each);
                if (types.Count > 0)
                {
                    // The Type chosen in it last, if the search names it too, else the first it names.
                    named[each.Name] = types.FirstOrDefault(t => typeOf.TryGetValue(each.Name, out string? last) && KnownBy(t) == last) ?? types[0];
                }
            }
        }
        listed = found;
        List<TemplateRow> shown = [];
        if (RecentRows(words) is { Count: > 0 } recent)
        {
            shown.Add(new TemplateRow(RecentHeading));
            shown.AddRange(recent);
            shown.Add(new TemplateRow(AllHeading));
        }
        int first = shown.Count;
        shown.AddRange(found.Select(f => new TemplateRow(null, f)));
        string? key = lastChosen is null ? null : KnownBy(lastChosen);
        // A read shown keeps a row of Recent chosen as that row, rather than its family's.
        int at = !searched && key is not null && (list.SelectedItem as TemplateRow)?.Recent is { } recentWas && KnownBy(recentWas) == key
            ? shown.FindIndex(r => r.Recent is { } type && KnownBy(type) == key)
            : -1;
        if (at < 0)
        {
            at = searched || key is null ? -1 : found.FindIndex(f => f.Types.Any(t => KnownBy(t) == key));
            if (at < 0 && lastChosen is not null)
            {
                at = found.FindIndex(f => f.Name == lastChosen.Family);
            }
            at = at >= 0 ? first + at : found.Count > 0 ? shown.FindIndex(r => r.Family is not null) : -1;
        }
        setting = true;
        rows = shown;
        list.ItemsSource = shown;
        list.SelectedIndex = at;
        setting = false;
        if (catalog is not null)
        {
            loading.Text = families.Count == 0 ? "dotnet new has no project templates installed" : "Nothing matches";
            loading.IsVisible = found.Count == 0;
        }
        if (at < 0)
        {
            ChooseFamily(null, null);
            return;
        }
        TemplateFamily chosen = shown[at].Family!;
        ProjectTemplate? kept = key is null ? null : chosen.Types.FirstOrDefault(t => KnownBy(t) == key);
        ChooseFamily(chosen, shown[at].Recent ?? (searched ? named.GetValueOrDefault(chosen.Name) ?? kept : kept));
        list.ScrollIntoView(at);
    }

    private const string RecentHeading = "Recent";

    private const string AllHeading = "All templates";

    /// <summary>The rows under Recent: each template made from lately that the dialog offers and the search finds (by its
    /// family's name or its own names), in its family, the newest first.</summary>
    private List<TemplateRow> RecentRows(IReadOnlyList<string> words)
    {
        List<TemplateRow> found = [];
        foreach (string key in Recent)
        {
            if (families.SelectMany(f => f.Types.Where(t => KnownBy(t) == key).Select(t => new TemplateRow(null, f, t))).FirstOrDefault() is { Family: { } family, Recent: { } type } row
                && new TemplateFamily(family.Name, [type]).Matches(words, out _))
            {
                found.Add(row);
            }
        }
        return found;
    }

    /// <summary>A family chosen, on a Type: the one given, else the one last chosen in it, else its first; the chooser
    /// shown when it has more than one.</summary>
    private void ChooseFamily(TemplateFamily? chosen, ProjectTemplate? type)
    {
        family = chosen;
        if (chosen is null)
        {
            typeRow.IsVisible = false;
            ChooseType(null);
            return;
        }
        ProjectTemplate pick = type is not null && chosen.Types.Contains(type) ? type
            : typeOf.TryGetValue(chosen.Name, out string? last) && chosen.Types.FirstOrDefault(t => KnownBy(t) == last) is { } before ? before
            : chosen.Types[0];
        setting = true;
        typeChooser.ItemsSource = chosen.Types;
        typeChooser.SelectedItem = pick;
        setting = false;
        typeRow.IsVisible = chosen.Types.Count > 1;
        ChooseType(pick);
    }

    /// <summary>What a Type is known by across reads: its short name, which a package's kind keeps once installed.</summary>
    internal static string KnownBy(ProjectTemplate type) => type.ShortName.ToLowerInvariant();

    /// <summary>A Type chosen: its names (unless the person typed their own), languages (the one chosen kept where it has
    /// it), frameworks and options, or for one not installed, the offer of its package.</summary>
    private void ChooseType(ProjectTemplate? chosen)
    {
        if (ReferenceEquals(chosen, template))
        {
            return;
        }
        template = chosen;
        ShowTemplate(chosen);
        if (chosen is null)
        {
            return;
        }
        if (lastChosen is null || KnownBy(lastChosen) != KnownBy(chosen))
        {
            picked = null;
        }
        lastChosen = chosen;
        typeOf[chosen.Family] = KnownBy(chosen);
        if (!sameChosen)
        {
            sameSetting = true;
            sameDirectory.IsChecked = chosen.GodotGame;
            sameSetting = false;
        }
        setting = true;
        string? languageWas = Language;
        language.ItemsSource = chosen.Languages;
        language.SelectedIndex = languageWas is not null && chosen.Languages.Contains(languageWas) ? chosen.Languages.ToList().IndexOf(languageWas)
            : chosen.Languages.Count > 0 ? 0 : -1;
        setting = false;
        if (target is null)
        {
            if (!SolutionNamed)
            {
                Set(solutionName, Unique(chosen.DefaultName, name => !Directory.Exists(Path.Combine(Folder, name)) && !File.Exists(Path.Combine(Folder, name))));
            }
            if (!ProjectNamed)
            {
                Set(projectName, SolutionName);
            }
        }
        else if (!ProjectNamed)
        {
            Set(projectName, Unique(chosen.DefaultName, name => !target.Projects.Contains(name, StringComparer.OrdinalIgnoreCase) && !Directory.Exists(Path.Combine(Folder, name))));
        }
        Retarget();
    }

    /// <summary>The frameworks of the language chosen, and the options of the template dotnet new makes for them.</summary>
    private void Retarget()
    {
        if (setting || template is null)
        {
            return;
        }
        setting = true;
        IReadOnlyList<string> frameworks = template.Frameworks(Language);
        string? was = Framework;
        framework.ItemsSource = frameworks;
        TemplateVariant newest = template.Variant(Language, null);
        // A Godot game's default is what its Godot builds and runs, read later, so only a framework the person picked stays.
        bool kept = was is not null && frameworks.Contains(was) && (!template.GodotGame || was == picked);
        framework.SelectedItem = kept ? was : newest.DefaultFramework ?? frameworks.FirstOrDefault();
        setting = false;
        framework.IsEnabled = frameworks.Count > 1;
        languageRow.IsVisible = template.Languages.Count > 1;
        heading.Text = template.Name;
        description.Text = Variant().Description;
        windowsNote.Text = template.WindowsOnly is { } desktop ? $"{desktop} runs only on Windows: Passenger builds the project here for its code help, and Run, Debug and Profile need Windows"
            : GodotWhyNot() ?? (template.GodotGame && !ScriptGame ? GodotTargets?.WhyNot(Framework)?.Shown : null);
        windowsNote.IsVisible = windowsNote.Text is not null;
        frameworkNote.Text = GodotDotnetSaid();
        frameworkNote.IsVisible = frameworkNote.Text is not null;
        // A GDScript game is its folder alone: no project to name, nor a solution's format.
        projectRow.IsVisible = !template.IsSolution && !ScriptGame;
        sameRow.IsVisible = target is null && !template.IsSolution && !ScriptGame;
        formatRow?.IsVisible = !template.IsSolution && !ScriptGame;
        options.Show(Variant());
        ShowSetup();
        ShowWhere();
    }

    /// <summary>The set-up offered for the template chosen: the one chosen last for a service, none and greyed with why for
    /// a template that is none; a container's greyed with no container engine, and Aspire's without its templates, which
    /// the link under the note installs. A greyed set-up says why on hover too.</summary>
    private void ShowSetup()
    {
        string? why = template is null ? null : NotAService(template, Variant());
        string? noContainers = noEngine is { } none ? $"{none}: Docker and Docker Compose are not offered" : null;
        foreach (ProjectSetup kind in (ProjectSetup[])[ProjectSetup.Dockerfile, ProjectSetup.SdkContainer, ProjectSetup.Compose])
        {
            Greyed(kind, noContainers);
        }
        TemplatePack? aspire = AspireMissing();
        string? noAspire = aspire is null ? null : "Aspire's templates are not installed: Aspire is not offered";
        Greyed(ProjectSetup.Aspire, noAspire);
        ProjectSetup offered = why is null && setups[(int)Remembered].IsEnabled ? Remembered : ProjectSetup.None;
        bool was = setting;
        setting = true;
        setup.SelectedIndex = (int)offered;
        setting = was;
        setup.IsEnabled = why is null && creating is null && installing is null;
        ListRow.Dim(setupRow, why is not null);
        setupNote.Text = why ?? Said(offered) ?? string.Join("; ", ((string?[])[noContainers, noAspire]).OfType<string>());
        setupNote.IsVisible = setupNote.Text.Length > 0;
        installSetup.Content = aspire is null ? null : $"Install {aspire.Id}";
        installSetup.IsVisible = why is null && aspire is not null;
        installSetup.IsEnabled = creating is null && installing is null;
    }

    /// <summary>A set-up greyed with why, said on hover, or offered given null.</summary>
    private void Greyed(ProjectSetup kind, string? why)
    {
        ToolButtons.Grey(setups[(int)kind], why);
    }

    /// <summary>The package of Aspire's templates where an Aspire set-up makes its AppHost and ServiceDefaults from them
    /// (no AppHost in the solution) and dotnet new has not got them; null where it has, or the AppHost takes the service.</summary>
    private TemplatePack? AspireMissing() => target?.AppHost is not null || catalog is null ? null
        : catalog.Templates.FirstOrDefault(t => t.Pack is not null && t.ShortNames.Any(n => n is "aspire-apphost" or "aspire-servicedefaults"))?.Pack;

    /// <summary>What a set-up makes, as the dialog says it; null for none.</summary>
    private string? Said(ProjectSetup kind) => kind switch
    {
        ProjectSetup.Dockerfile => "A Dockerfile beside the project and a Docker launch profile, chosen, so Run and Debug run it in its container",
        ProjectSetup.SdkContainer => "The .NET SDK makes its image, and an SdkContainer launch profile is chosen, so Run and Debug run it in its container",
        ProjectSetup.Compose => target is null ? "compose.yaml at the solution's folder with it as a service, chosen, so Run and Debug bring it up with Compose"
            : "It joins the solution's compose.yaml as a service (one made if there is none), chosen, so Run and Debug bring it up with Compose",
        ProjectSetup.Aspire => target?.AppHost is { } host ? $"It joins {host} as a resource, the AppHost chosen, so Run and Debug start it under Aspire"
            : "An AppHost and ServiceDefaults made with it as a resource, the AppHost chosen, so Run and Debug start it under Aspire",
        _ => null,
    };

    private static string SetupName(ProjectSetup kind) => kind switch
    {
        ProjectSetup.Dockerfile => "Container: Dockerfile",
        ProjectSetup.SdkContainer => "Container: .NET SDK",
        ProjectSetup.Compose => "Docker Compose",
        ProjectSetup.Aspire => "Aspire",
        _ => "None",
    };

    /// <summary>Why a template's project is set up to run no other way: it is no service (web, API, worker, Blazor, gRPC), it
    /// makes a library whatever it is tagged (<see cref="TemplateVariant.OutputType"/>), or it runs in the browser (<see
    /// cref="InBrowser"/>); null for one that is a service.</summary>
    private static string? NotAService(ProjectTemplate template, TemplateVariant variant)
    {
        HashSet<string> kinds = new(template.Classifications, StringComparer.OrdinalIgnoreCase);
        if (InBrowser(template))
        {
            return $"{template.Name} runs in the browser, served by its development server: containers and Aspire are set up for services, which run on a server";
        }
        if (template.IsSolution || !(kinds.Contains("Web") || kinds.Contains("Worker")) || kinds.Overlaps(["Test", "Library", "Desktop"]))
        {
            return $"{template.Name} is not a service: containers and Aspire are set up for web, API, worker, Blazor and gRPC projects";
        }
        return string.Equals(variant.OutputType, TemplateProjects.Library, StringComparison.OrdinalIgnoreCase)
            ? $"{template.Name} is not a service: its project is a class library, which makes no program to run in a container or under Aspire"
            : null;
    }

    /// <summary>Whether a template's project runs wholly in the browser on .NET's WebAssembly runtime: Blazor's standalone
    /// WebAssembly app (the Microsoft.Web.Blazor.Wasm group), whose development server only serves its files.</summary>
    private static bool InBrowser(ProjectTemplate template) =>
        template.Variants.Any(v => v.Identity.StartsWith("Microsoft.Web.Blazor.Wasm.", StringComparison.Ordinal))
        && !template.Classifications.Contains("Library", StringComparer.OrdinalIgnoreCase);

    /// <summary>Greys the containers' set-ups once the question says no container can be set up here.</summary>
    private async Task AskEngineAsync(Task<string?> containers)
    {
        noEngine = await containers;
        if (template is not null)
        {
            ShowSetup();
        }
    }

    /// <summary>The command line Create runs, as the dialog shows it.</summary>
    private void ShowCommand() =>
        command.Text = template is null ? string.Empty
            : template.GodotGame ? $"Passenger writes {Plural.Listed([.. GodotGames.Files(NameGiven, !ScriptGame, GodotVersion ?? "4").Select(f => f.Path)])}"
                + (ScriptGame ? string.Empty : $", the project on Godot.NET.Sdk/{GodotVersion ?? "the Godot found's version"}")
                + (Folder.Length > 0 && Path.IsPathFullyQualified(Folder) && OwnsSolution(Planned()) ? $", and {NameGiven}.sln, the solution Godot exports its C# from" : string.Empty)
            : template.OwnProject ? $"Passenger writes {NameGiven}.csproj on the Windows App SDK {WinUIApps.WindowsAppSdk}, App.xaml, MainWindow.xaml and their code, "
                + $"app.manifest and its launch profile{(Packaged ? ", Package.appxmanifest and its logos" : string.Empty)}"
            : $"dotnet new {string.Join(' ', Arguments(null).Select(ChildProcesses.Quote))}";

    /// <summary>The Godot found's version, once found; null before, or where it says none.</summary>
    private string? GodotVersion => godotFound.IsCompletedSuccessfully ? godotFound.Result?.Version : null;

    /// <summary>A name typed: the project's follows the solution's until the person types one of its own.</summary>
    private void NameChanged(bool solution)
    {
        if (solution && !ProjectNamed && ProjectName != SolutionName)
        {
            Set(projectName, SolutionName);
        }
        ShowWhere();
    }

    /// <summary>Where Create puts it, said under the directory.</summary>
    private void ShowWhere()
    {
        string? root = Folder.Length > 0 && Path.IsPathFullyQualified(Folder) && (target is not null || SolutionName.Length > 0)
            && (template is { IsSolution: true } || ProjectName.Length > 0)
            ? Planned().Root : null;
        string into = target?.Folder is { } folder ? $"the solution folder {folder.Split('/', StringSplitOptions.RemoveEmptyEntries)[^1]}"
            : $"the solution {Path.GetFileNameWithoutExtension(target?.Solution)}";
        where.Text = root is null ? string.Empty
            : target is null ? $"The solution will be created in {root}"
            : $"The project will be created in {root} and added to {into}";
        ShowCommand();
    }

    /// <summary>The right side for a template: its details once installed, else the offer of its package; a solution
    /// template asks no project name, nor where its project goes, nor the format of a solution it makes itself.</summary>
    private void ShowTemplate(ProjectTemplate? chosen)
    {
        details.IsVisible = chosen is { Pack: null };
        offer.IsVisible = chosen is { Pack: not null };
        create.IsEnabled = chosen is { Pack: null } && installing is null && creating is null;
        bool solution = chosen is { IsSolution: true };
        projectRow.IsVisible = !solution;
        sameRow.IsVisible = target is null && !solution;
        formatRow?.IsVisible = !solution;
        if (chosen is { Pack: { } pack })
        {
            string? whyNot = pack.WhyNotFor(chosen.Name)?.Shown;
            offerText.Text = whyNot ?? pack.Offer;
            offerCommand.Text = whyNot is not null ? $"{char.ToUpperInvariant(pack.Named[0])}{pack.Named[1..]} is not installed, and Passenger offers no install of it here."
                : Offered(pack);
            install.IsVisible = whyNot is null;
            installOutput.IsVisible = false;
        }
        if (chosen is null)
        {
            heading.Text = target is null ? "New Solution" : "New Project";
            description.Text = string.Empty;
            windowsNote.IsVisible = false;
        }
    }

    /// <summary>What the offer of a package not installed says Install does: where a workload goes once that is known
    /// (<see cref="WorkloadInstalls.Into"/>), the feeds a package comes from.</summary>
    private string Offered(TemplatePack pack) => pack.IsWorkload
        ? $"{char.ToUpperInvariant(pack.Named[0])}{pack.Named[1..]} is not installed. Install runs {pack.Command}, which installs it from NuGet"
            + $"{(workloadsInto is { } into ? $" {WorkloadInstalls.Into(into)}" : string.Empty)}."
        : $"{pack.Id} is not installed. Install runs {pack.Command}, which takes it from the NuGet feeds this directory uses.";

    /// <summary>Puts the dialog's own name in a box; one with the keys keeps it chosen, so what is typed replaces it.</summary>
    private void Set(TextBox box, string text)
    {
        if (box == solutionName)
        {
            solutionGiven = text;
        }
        else
        {
            projectGiven = text;
        }
        TypedText.Set(box, text);
        if (box.IsFocused)
        {
            box.SelectAll();
        }
    }

    /// <summary>A template's default name with the first number that makes it one nothing has (ConsoleApp1, ConsoleApp2).</summary>
    private static string Unique(string name, Func<string, bool> free)
    {
        for (int n = 1; ; n++)
        {
            if (free($"{name}{n}"))
            {
                return $"{name}{n}";
            }
        }
    }

    /// <summary>Shows why the dialog can't go on, or nothing; with the command the person is to run, offering to copy it.</summary>
    private void Fail(string? why, string? run = null)
    {
        TemplateList.Fail(problem, why);
        copyCommand.Text = why is null ? null : run;
        copyCommand.IsVisible = copyCommand.Text is not null;
    }

    private void Busy(bool busy)
    {
        TemplateList.Busy(problem, working, busy);
        copyCommand.IsVisible = !busy && copyCommand.Text is not null;
        create.IsEnabled = !busy && template is { Pack: null };
        install.IsEnabled = !busy;
        installSetup.IsEnabled = !busy;
        list.IsEnabled = !busy;
        foreach (Control field in (Control[])[search, typeChooser, solutionName, projectName, directory, folderRow.Browse, sameDirectory, format, framework, language, options.Panel, options.Folded, setup, createRepository, repositoryList])
        {
            field.IsEnabled = !busy;
        }
        if (!busy)
        {
            ShowRepository();
        }
        if (!busy && template is not null)
        {
            ShowCommand();
            ShowSetup();
        }
    }

    /// <summary>A row for whichever row the list hands its container: a group's heading; a family's name, its Types on hover,
    /// and "Not installed" for one none of whose Types is, or "Windows only" for one whose every Type's app runs only on
    /// Windows; or under Recent a template's own name, marked so for itself.</summary>
    private static Control Item()
    {
        (DockPanel named, TextBlock name, TextBlock mark) = TemplateList.Named();
        Border item = TemplateList.Row(named);
        TextBlock heading = ListRow.Heading();
        Panel shown = new() { Children = { heading, item } };
        return shown.Showing<TemplateRow>(each =>
        {
            heading.IsVisible = each.Heading is not null;
            item.IsVisible = each.Family is not null;
            heading.Text = each.Heading;
            if (each is { Family: { } row, Recent: { } type })
            {
                ToolTip.SetTip(item, type.Pack is not null ? $"{type.Name}, from {type.Pack.Named}, which is not installed" : $"{row.Name}: {type.Name}");
                name.Text = type.Name;
                Mark(mark, type.Pack is not null ? NotInstalled : type.WindowsOnly is not null ? WindowsOnly : null);
            }
            else if (each.Family is { } family)
            {
                string types = family.Types.Count > 1 ? $": {string.Join(", ", family.Types.Select(t => t.TypeName))}"
                    : family.Name == family.Types[0].Name ? string.Empty : $": {family.Types[0].Name}";
                bool windows = family.Types.All(t => t.WindowsOnly is not null);
                ToolTip.SetTip(item, family.NotInstalled ? $"{family.Name}{types}, from {family.Types[0].Pack!.Named}, which is not installed"
                    : windows ? $"{family.Name}{types}: they build here but run only on Windows" : $"{family.Name}{types}");
                name.Text = family.Name;
                Mark(mark, family.NotInstalled ? NotInstalled : windows ? WindowsOnly : null);
            }
        });
    }

    /// <summary>A Type in the chooser, for whichever Type it is handed: its name, and "Not installed" for one not installed
    /// or "Windows only" for one whose app runs only on Windows.</summary>
    private static Control TypeItem()
    {
        (DockPanel named, TextBlock name, TextBlock mark) = TemplateList.Named();
        return named.Showing<ProjectTemplate>(type =>
        {
            name.Text = type.TypeName;
            Mark(mark, type.Pack is not null ? NotInstalled : type.WindowsOnly is not null ? WindowsOnly : null);
        });
    }

    private const string NotInstalled = "Not installed";

    private const string WindowsOnly = "Windows only";

    /// <summary>A row's mark after its name, shown only with words.</summary>
    private static void Mark(TextBlock mark, string? words)
    {
        mark.Text = words;
        mark.IsVisible = words is not null;
    }

    /// <summary>The repository offered as the person wants it where one can be made; off and greyed, saying why, where the
    /// directory chosen is in a Git repository already, which takes the solution, or git is not installed; its files
    /// greyed while it is off. Greyed whole while Create or an install runs.</summary>
    private void ShowRepository()
    {
        Words? why = inRepository is { } top ? $"The solution goes into the Git repository at {top}: no second one is made in it" : gitMissing;
        repositorySetting = true;
        createRepository.IsChecked = repositoryWanted && why is null;
        repositorySetting = false;
        ToolButtons.Grey(createRepository, why);
        bool busy = creating is not null || installing is not null;
        createRepository.IsEnabled &= !busy;
        repositoryList.IsEnabled = createRepository.IsChecked == true && !busy;
        repositoryNote.Text = why?.Shown;
        repositoryNote.IsVisible = why is not null;
    }

    /// <summary>Looks for the Git repository the directory chosen is in, off the window's thread, and offers a repository
    /// or not as it finds.</summary>
    private async Task FollowRepositoryAsync()
    {
        if (target is not null)
        {
            return;
        }
        string folder = Folder;
        string? top = await BackgroundWork.Run(() => Existing(folder) is { } there && WorkspaceTrust.RepositoryOf(PathNames.Canonical(there)) is { } found
            ? PathNames.Shown(found, null) : null);
        if (folder == Folder)
        {
            inRepository = top;
            ShowRepository();
        }
    }

    /// <summary>Asks whether git is installed, off the window's thread, the repository greyed saying so where it is not.</summary>
    private async Task AskGitAsync()
    {
        gitMissing = await BackgroundWork.Run(Git.MissingAsync);
        ShowRepository();
    }

    /// <summary>A file the repository is given, a check row: checked as the person wants it, greyed and unchecked saying
    /// why where dotnet new has no template of it here, the person's choice kept for a read that has one.</summary>
    private sealed class FileChoice(RepositoryFile file, bool wanted) : Observable, ICheckChoice
    {
        private bool isWanted = wanted;
        private string? missing;

        public RepositoryFile File { get; } = file;

        public string Name => RepositoryFiles.NameOf(File);

        public Words Detail => missing ?? File switch
        {
            RepositoryFile.GitIgnore => "dotnet new gitignore's, with what Passenger's runs leave",
            RepositoryFile.GitAttributes => "LF line breaks on every system, binary files marked",
            _ => "dotnet new editorconfig's, with LF line breaks and UTF-8",
        };

        public bool CanChoose => missing is null;

        /// <summary>Whether the person wants the file, whether or not it can be made here.</summary>
        public bool Wanted => isWanted;

        public bool IsChosen
        {
            get => isWanted && missing is null;
            set
            {
                if (missing is null)
                {
                    Set(ref isWanted, value);
                }
            }
        }

        /// <summary>Why the file cannot be made here; null where it can.</summary>
        public string? Missing
        {
            get => missing;
            set => Set(ref missing, value);
        }
    }

    /// <summary>A name cut short where it must be, with a mark after it ("Not installed" for what dotnet new has not got),
    /// shown only where it says something.</summary>
    private Control Rule()
    {
        Border rule = new() { Height = 1, Margin = new Thickness(0, Gaps.Small) };
        rule.Bind(Border.BackgroundProperty, rule.GetResourceObservable(TokenKeys.Separator));
        return rule;
    }

    private static Control Row(string? label, Control editor, IReadOnlyList<TextBlock>? notes = null) => TemplateOptions.Row(label, editor, notes);

    private async Task BrowseAsync()
    {
        IReadOnlyList<IStorageFolder> picked = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = target is null ? "Select Solution Directory" : "Select Project Directory",
            SuggestedStartLocation = Directory.Exists(Folder) ? await StorageProvider.TryGetFolderFromPathAsync(Folder) : null,
        });
        if (picked.Count == 1 && picked[0].TryGetLocalPath() is { } path)
        {
            Folder = path;
        }
    }
}
