using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Roslyn.Extension;
using Passenger.Workspace;

namespace Passenger.App.Run;

/// <summary>The Run/Debug Configurations dialog (Run, Edit Configurations): the configurations down the left under Add,
/// Copy and Remove, the chosen one's fields on the right, OK, Cancel and Apply below. A generated one changes in place
/// but for what makes it the one it is (its name, project and launch profile): each field changed from what its source gives
/// is marked, and kept with the folder over that source, or written to its launch profile; Reset puts it back as its source
/// makes it. One of the folder's own is saved as a new launch profile of its project (the window's Save as Launch Profile),
/// and is generated from it from then on. The runs of several parts are listed between, each its parts in a table (a .NET
/// project's action and launch profile, a script, an install, a command, each one's wait), made, changed and removed here
/// and written where each is kept once applied (<see cref="WriteProfiles"/>). It edits copies, which Apply and OK hand back
/// with the one chosen.</summary>
public sealed class RunConfigurationsDialog : IdeWindow
{
    private IReadOnlyList<Entry> generated;
    private readonly List<Entry> mine;

    /// <summary>The solution's multi-project launch profiles as they stand in the dialog, and each as it was read (by its row),
    /// which tells what Apply writes.</summary>
    private readonly List<Entry> launches;
    private Dictionary<Entry, RunConfiguration> launchedAs;
    private bool writingLaunches;

    /// <summary>The solution the launch profiles are kept beside, or null with none open, when none can be made.</summary>
    private readonly string? solution;
    private readonly IReadOnlyList<ProjectModel> projects;

    /// <summary>The projects as the project drop-down lists them.</summary>
    private readonly IReadOnlyList<ListedProject> listed;

    /// <summary>The build configurations the folder offers, and the one it builds as, which a configuration naming none takes.</summary>
    private readonly IReadOnlyList<BuildConfiguration> buildConfigurations;
    private readonly BuildConfiguration? folderBuild;
    private readonly Action<IReadOnlyList<RunConfiguration>, IReadOnlyList<RunConfiguration>, string?> apply;
    private readonly IReadOnlyList<string> singleFileAppHosts;
    private readonly ListBox list = new() { Classes = { StyleClasses.Tree } };

    /// <summary>The configuration that stays chosen in the toolbar though another is shown (<see cref="EditForRun"/>).</summary>
    private Entry? keepChosen;
    private readonly VariablesEditor variables = new();
    private readonly StackPanel linkedAppHosts = new() { Spacing = Gaps.Tight };
    private readonly Control linkedRow;
    private readonly Control aspireRow;
    private readonly Control godotRow;
    private readonly Control telemetryRow;
    private readonly Control buildConfigurationRow;
    private readonly Control sceneRow;

    /// <summary>The rows of a Godot game's copies: how many, and each one's own arguments.</summary>
    private readonly Control[] copyRows = new Control[2];
    private readonly Control[] browserRows;

    /// <summary>The rows of what a build makes (its framework, launch profile and build before launch), which a Godot project
    /// of GDScript alone has none of.</summary>
    private readonly Control[] builtRows = new Control[3];

    /// <summary>The rows of what a shell command runs: its script file, or its commands typed in place.</summary>
    private readonly Control[] shellRows = new Control[2];

    /// <summary>The rows of how Passenger starts the program, which a game Godot's editor plays takes none of.</summary>
    private readonly Control[] launchRows = new Control[5];
    private readonly CancellationTokenSource aspireLifetime = new();
    private int aspireReading;
    private bool aspireClosed;
    private readonly TextBlock note = new WrappingWords { Classes = { StyleClasses.Muted } };
    private readonly TextBlock problem = new WrappingWords { VerticalAlignment = VerticalAlignment.Center };
    private readonly Control form;
    private readonly EmptyState nothing = new(LaunchWords.NoConfigurationChosen);

    /// <summary>Each row's label (or a box's own words) with the fields it shows, by the store's names, marked when the
    /// generated configuration chosen has one changed from its source.</summary>
    private readonly List<(TextBlock Label, Words Title, string[] Fields)> marks = [];

    /// <summary>What the chosen generated configuration has changed from its source, with Write to Launch Profile and Reset.</summary>
    private readonly StackPanel changes = new() { Spacing = Gaps.Small };
    private readonly TextBlock changesText = new WrappingWords();

    /// <summary>What the last Write to Launch Profile did, said in place of the changes until the configuration changes
    /// again or another is chosen.</summary>
    private Words? written;

    /// <summary>Set while the fields show a configuration, so what they hold then is no edit of it, and while the list is
    /// made again under the fields, which show its chosen row already.</summary>
    private bool showing;

    /// <summary>A configuration as the window lists it now, asked of each row as the dialog's fields leave it.</summary>
    private readonly Func<RunConfiguration, IReadOnlyList<RunConfiguration>, ListedConfiguration> listing;

    /// <summary>A configuration as every list shows it, those it runs before and after itself found among the dialog's rows.</summary>
    private ListedConfiguration Listed(RunConfiguration configuration) => listing(configuration, Rows);

    public RunConfigurationsDialog(IReadOnlyList<RunConfiguration> generated, IReadOnlyList<RunConfiguration> own,
        IReadOnlyList<ProjectModel> projects, string? chosen, Action<IReadOnlyList<RunConfiguration>, IReadOnlyList<RunConfiguration>, string?> apply,
        Func<RunConfiguration, IReadOnlyList<RunConfiguration>, ListedConfiguration> listing, IReadOnlyList<RunConfiguration>? profiles = null, string? solution = null, IReadOnlyList<Words>? unread = null,
        IReadOnlyList<BuildConfiguration>? buildConfigurations = null, BuildConfiguration? folderBuild = null)
    {
        FormRows.Scope(this);
        this.buildConfigurations = buildConfigurations ?? [];
        this.folderBuild = folderBuild;
        this.listing = listing;
        BeforeSteps.Offered = AfterSteps.Offered = OfferedSteps;
        (BeforeSteps.AddButton.Name, AfterSteps.AddButton.Name) = ("AddBeforeButton", "AddAfterButton");
        BeforeSteps.Changed += (_, _) => Edit(c => c with { Before = [.. BeforeSteps.Names] });
        AfterSteps.Changed += (_, _) => Edit(c => c with { After = [.. AfterSteps.Names] });
        this.generated = [.. generated.Select(Made)];
        mine = [.. own.Select(c => new Entry(c))];
        launches = [.. (profiles ?? []).Select(c => new Entry(c))];
        launchedAs = launches.ToDictionary(e => e, e => e.Configuration);
        this.solution = solution;
        this.projects = projects;
        listed = ListedProject.Of(projects);
        singleFileAppHosts = [.. generated.Concat(own).Where(c => c.Aspire && !c.IsContainer && c.Project.Length > 0 && !WorkspaceModel.IsProject(c.Project))
            .Select(c => c.Project).Distinct(StringComparer.Ordinal)];
        this.apply = apply;
        ShownWords.Set(this, TitleProperty, LaunchWords.ConfigurationsTitle);
        Width = DialogWidths.Workspace;
        Height = 660;
        MinWidth = 700;
        MinHeight = 440;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        AddButton = ToolButtons.Of(IconKeys.Add, LaunchWords.AddConfiguration, () => ChooseKind());
        CopyButton = ToolButtons.Of(IconKeys.Copy, LaunchWords.CopyConfiguration, () => Copy());
        RemoveButton = ToolButtons.Of(IconKeys.Minimize, LaunchWords.RemoveConfiguration, () => Remove());
        ReusedRows.Use(list, RowView);
        ListKeys.Act(list, new ListActs
        {
            Remove = () =>
            {
                if (RemoveButton.IsEnabled)
                {
                    Remove();
                }
            },
        });
        list.SelectionChanged += (_, _) =>
        {
            if (!showing)
            {
                keepChosen = null;
                written = null;
                ShowChosen();
            }
        };

        NameBox = Field();
        ProjectBox = new FormDropDown();
        FrameworkBox = new FormDropDown();
        BuildConfigurationBox = new FormDropDown { Name = "BuildConfigurationBox" };
        ShownWords.Set(BuildConfigurationBox, ToolTip.TipProperty, LaunchWords.BuildConfigurationTip);
        ProfileBox = new FormDropDown { Name = "ProfileBox" };
        SaveAsProfileButton = new Button { Name = "SaveAsProfileButton", IsVisible = false };
        SaveAsProfileButton.Click += (_, _) => SaveAsLaunchProfile();
        ReusedRows.Use(ProfileBox, ProfileRow);
        ReusedRows.Use(ProjectBox, () =>
        {
            ProjectLabel named = new();
            return named.Showing<object>(named.Show);
        });
        GodotBox = new FormDropDown { ItemsSource = godotStartItems, Name = "GodotBox" };
        SceneBox = new FormDropDown { ItemsSource = DropDown.Choices(SceneStarts), Name = "SceneBox" };
        CopiesBox = NumberBoxes.Counting(new NumericUpDown { Minimum = 1, Maximum = GameCopies.Most, Increment = 1, Width = 140, Name = "CopiesBox" });
        ShownWords.Set(CopiesBox, ToolTip.TipProperty, LaunchWords.CopiesTip);
        CopyArgumentsBox = new TextBox
        {
            AcceptsReturn = true, TextWrapping = TextWrapping.NoWrap, MinHeight = 56, Name = "CopyArgumentsBox",
            [ShownWords.PlaceholderTextProperty] = LaunchWords.CopyArgumentsPlaceholder,
        };
        ProgramBox = Field(LaunchWords.OwnProgramPlaceholder);
        // Named, as the boxes a screenshot's --click-name reaches.
        ArgumentsBox = Field(LaunchWords.OwnArgumentsPlaceholder);
        ArgumentsBox.Name = "ArgumentsBox";
        WorkingDirectoryBox = Field(LaunchWords.OwnWorkingDirectoryPlaceholder);
        ShellRunsBox = new FormDropDown { ItemsSource = DropDown.Choices([LaunchWords.ShellRunsFile, LaunchWords.ShellRunsTyped]), Name = "ShellRunsBox" };
        ScriptFileBox = Field();
        ScriptFileBox.Name = "ScriptFileBox";
        CommandsBox = new TextBox
        {
            AcceptsReturn = true, TextWrapping = TextWrapping.NoWrap, MinHeight = 120, Classes = { StyleClasses.Code }, Name = "CommandsBox",
            [ShownWords.PlaceholderTextProperty] = LaunchWords.CommandsPlaceholder,
        };
        ShellBox = new FormDropDown { IsEditable = true, Name = "ShellBox" };
        ShellRunsBox.SelectionChanged += (_, _) => Edit(c => c with { TypedInPlace = ShellRunsBox.SelectedIndex == 1 }, reshow: true);
        TypedText.Hear(ScriptFileBox, () => Edit(c => c with { ScriptFile = Full(ScriptFileBox.Text) }));
        TypedText.Hear(CommandsBox, () => Edit(c => c with { Commands = CommandsBox.Text ?? string.Empty }));
        ShellBox.PropertyChanged += (_, e) =>
        {
            if (e.Property == ComboBox.TextProperty)
            {
                Edit(c => c with { Shell = ShellBox.Text?.Trim() ?? string.Empty });
            }
        };
        BuildBox = new CheckBox { [ShownWords.ContentProperty] = LaunchWords.BuildFirst };
        // Its words a TextBlock of their own, which a change from the source marks as a row's label is marked.
        TextBlock consoleWords = new WrappingWords { [ShownWords.TextProperty] = LaunchWords.UseExternalConsole };
        ConsoleBox = new CheckBox { Content = consoleWords, Name = "ConsoleBox" };
        ShownWords.Set(ConsoleBox, ToolTip.TipProperty, LaunchWords.ConsoleTip);
        BrowserBox = new CheckBox { [ShownWords.ContentProperty] = LaunchWords.AfterLaunch };
        ShownWords.Set(BrowserBox, ToolTip.TipProperty, LaunchWords.AfterLaunchTip);
        BrowserUrlBox = Field();
        BrowserLineBox = Field(BrowserPlaceholder(null));
        BrowserLineBox.Name = "BrowserLineBox";
        ShownWords.Set(BrowserLineBox, ToolTip.TipProperty, LaunchWords.BrowserLineTip(PageBrowsers.SettingPlace));
        TypedText.Hear(NameBox, () => Edit(c => c with { Name = NameBox.Text?.Trim() ?? string.Empty }));
        ProjectBox.SelectionChanged += (_, _) => Edit(c => ProjectBox.SelectedItem switch
        {
            ListedProject { Project: { } project } => c with { Project = project.Path, Aspire = c.Kind == RunKind.Project && project.IsAspireHost, LinkedAppHosts = [], Framework = string.Empty, LaunchProfile = string.Empty },
            string file when singleFileAppHosts.Contains(file) => c with { Project = file, Aspire = true, LinkedAppHosts = [], Framework = string.Empty, LaunchProfile = string.Empty },
            _ => c,
        }, reshow: true);
        FrameworkBox.SelectionChanged += (_, _) => Edit(c => c with { Framework = FrameworkBox.SelectedIndex <= 0 ? string.Empty : FrameworkBox.SelectedItem as string ?? string.Empty });
        BuildConfigurationBox.SelectionChanged += (_, _) => Edit(c => c with
        {
            BuildConfiguration = BuildConfigurationBox.SelectedIndex <= 0 ? string.Empty : (BuildConfigurationBox.SelectedItem as ComboBoxItem)?.Tag as string ?? c.BuildConfiguration,
        });
        ProfileBox.SelectionChanged += (_, _) => Edit(FromProfile, reshow: true);
        GodotBox.SelectionChanged += (_, _) => Edit(c => c with { GodotEditor = GodotBox.SelectedIndex == 1, GodotInEditor = GodotBox.SelectedIndex == 2, GodotInPane = GodotBox.SelectedIndex == 3 },
            reshow: true);
        SceneBox.SelectionChanged += (_, _) => Edit(c => c with
        {
            GodotScene = SceneBox.SelectedIndex == 1 ? RunConfiguration.CurrentScene : c.GodotScene == RunConfiguration.CurrentScene ? null : c.GodotScene,
        });
        CopiesBox.ValueChanged += (_, e) => Edit(c => c with { GodotCopies = e.NewValue is { } copies ? (int)copies : 1 }, reshow: true);
        TypedText.Hear(CopyArgumentsBox, () => Edit(c => c with { CopyArguments = CopiesOf(CopyArgumentsBox.Text) }));
        TypedText.Hear(ProgramBox, () => Edit(c => c with { Program = ProgramBox.Text?.Trim() ?? string.Empty }));
        TypedText.Hear(ArgumentsBox, () => Edit(c => c with { Arguments = ArgumentsBox.Text ?? string.Empty }));
        TypedText.Hear(WorkingDirectoryBox, () => Edit(c => c with { WorkingDirectory = WorkingDirectoryBox.Text?.Trim() ?? string.Empty }));
        BuildBox.IsCheckedChanged += (_, _) => Edit(c => c with { BuildBeforeLaunch = BuildBox.IsChecked == true });
        // Shown again, as the note says why a drawing program runs in the terminal while it does.
        ConsoleBox.IsCheckedChanged += (_, _) => Edit(c => c with { Console = ConsoleBox.IsChecked == true ? ConsoleKind.Terminal : ConsoleKind.Internal }, reshow: true);
        BrowserBox.IsCheckedChanged += (_, _) => Edit(c => c with { LaunchBrowser = BrowserBox.IsChecked == true });
        TypedText.Hear(BrowserUrlBox, () => Edit(c => c with { BrowserUrl = BrowserUrlBox.Text?.Trim() ?? string.Empty }));
        TypedText.Hear(BrowserLineBox, () => Edit(c => c with { Browser = BrowserLineBox.Text?.Trim() ?? string.Empty }));
        variables.Changed += (_, _) => Edit(c => variables.Gives(c.Environment) ? c : c with { Environment = variables.Values });

        KindText = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        ComposeFilesBox = Field(Words.Verbatim("compose.yaml; compose.override.yaml"));
        EnvFilesBox = Field(LaunchWords.EnvFilesPlaceholder);
        ProfilesBox = Field(LaunchWords.ProfilesPlaceholder);
        ServicesTable.Changed += (_, _) => Edit(c => c with
        {
            ServiceProjects = ServicesTable.Projects(c.ServiceProjects, shownServices),
            ServiceActions = ServicesTable.Actions(),
            // The table says which start: a list kept from before it gives way to its choices.
            Services = [],
        });
        LaunchServiceBox = Field(LaunchWords.FirstDotnetService);
        ModeBox = new FormDropDown { ItemsSource = DropDown.Choices([LaunchWords.FastMode, LaunchWords.ImagesMode]) };
        ShownWords.Set(ModeBox, ToolTip.TipProperty, LaunchWords.ModeTip);
        TextBlock keepWords = new WrappingWords { [ShownWords.TextProperty] = LaunchWords.KeepBackingServices };
        KeepBackingBox = new CheckBox { Content = keepWords };
        TextBlock telemetryWords = new WrappingWords { [ShownWords.TextProperty] = TelemetryWords };
        TelemetryBox = new CheckBox { Content = telemetryWords, Name = "TelemetryBox" };

        DockerfileBox = Field(LaunchWords.DockerfilePlaceholder);
        ContextBox = Field(LaunchWords.ContextPlaceholder);
        BuildArgumentsBox = Field(Words.Verbatim("NAME=value"));
        RunArgumentsBox = Field(Words.Verbatim("-p 8080:8080 -e NAME=value --env-file .env"));
        TypedText.Hear(ComposeFilesBox, () => Edit(c => c with { ComposeFiles = Paths(ComposeFilesBox.Text) }));
        TypedText.Hear(EnvFilesBox, () => Edit(c => c with { EnvFiles = Paths(EnvFilesBox.Text) }));
        TypedText.Hear(ProfilesBox, () => Edit(c => c with { Profiles = Names(ProfilesBox.Text) }));
        foreach (TextBox read in (TextBox[])[ComposeFilesBox, EnvFilesBox, ProfilesBox])
        {
            // Compose's model of what was typed, once the person moves on from it.
            read.LostFocus += (_, _) => ShowServices();
        }
        TypedText.Hear(LaunchServiceBox, () => Edit(c => c with { LaunchService = LaunchServiceBox.Text?.Trim() ?? string.Empty }));
        ModeBox.SelectionChanged += (_, _) => Edit(c => c with { Mode = ModeBox.SelectedIndex == 1 ? ContainerMode.Images : ContainerMode.Fast });
        KeepBackingBox.IsCheckedChanged += (_, _) => Edit(c => c with { KeepBackingServices = KeepBackingBox.IsChecked == true });
        TelemetryBox.IsCheckedChanged += (_, _) => Edit(c => c with { Telemetry = TelemetryBox.IsChecked == true });
        TextBlock sharedWords = new WrappingWords { [ShownWords.TextProperty] = LaunchWords.ShareWithTeam };
        SharedBox = new CheckBox { Content = sharedWords, Name = "SharedBox" };
        SharedBox.IsCheckedChanged += (_, _) => Edit(c => c with { Shared = SharedBox.IsChecked == true }, reshow: true);
        StartsTable.Changed += (_, _) =>
        {
            Edit(c => c with { Starts = StartsTable.Parts() });
            // Where it is kept follows its parts as they are edited, the table kept as it stands.
            if (Chosen is { IsMultiple: true } run)
            {
                ShowNote(run);
            }
        };
        AddPartButton = EditableTable.Adder(LaunchWords.AddPart, () => ChoosePart());
        AddPartButton.Name = "AddPartButton";
        TypedText.Hear(DockerfileBox, () => Edit(c => c with { Dockerfile = Full(DockerfileBox.Text) }));
        TypedText.Hear(ContextBox, () => Edit(c => c with { Context = Full(ContextBox.Text) }));
        TypedText.Hear(BuildArgumentsBox, () => Edit(c => c with { BuildArguments = BuildArgumentsBox.Text ?? string.Empty }));
        TypedText.Hear(RunArgumentsBox, () => Edit(c => c with { RunArguments = RunArgumentsBox.Text ?? string.Empty }));

        OkButton = DialogFooter.Default();
        Button applyButton = new() { [ShownWords.ContentProperty] = SharedWords.Apply };
        OkButton.Click += (_, _) => Ok();
        applyButton.Click += (_, _) => IdeErrors.Observe(ApplyAsync());
        problem.Classes.Add(StyleClasses.Error);
        // A file of launch profiles that does not read lists none of its own, and is never written over.
        Say(unread is { Count: > 0 } ? unread.Aggregate(Clauses.Apart) : null);

        StackPanel tools = new() { Orientation = Orientation.Horizontal, Spacing = Gaps.Hair, Margin = new Thickness(Gaps.Normal, Gaps.Small), Children = { AddButton, RemoveButton, CopyButton } };
        Border leftPane = DialogSide.Of(tools, list, 270);

        // Each kind's page is the rows it takes; each row names the fields it shows, which a change from the source marks.
        Control projectRow = Row(LaunchWords.ProjectLabel, ProjectBox);
        linkedRow = Row(LaunchWords.LinkedAppsLabel, linkedAppHosts, top: true, fields: ["linkedAppHosts"]);
        AspireTable.Changed += (_, _) => Edit(c => c with
        {
            ServiceProjects = new Dictionary<string, string>(c.ServiceProjects.Concat(AspireTable.NamedProjects()).GroupBy(p => p.Key).Select(g => g.Last()), StringComparer.Ordinal),
            ServiceActions = AspireTable.Actions(every: true),
        });
        aspireRow = Row(LaunchWords.AspireResourcesLabel, AspireTable, top: true, fields: ["serviceActions", "serviceProjects"]);
        godotRow = Row(LaunchWords.StartsLabel, GodotBox, fields: ["godotEditor", "godotInEditor", "godotInPane"]);
        sceneRow = Row(LaunchWords.SceneLabel, SceneBox, fields: ["godotScene"]);
        copyRows[0] = Row(LaunchWords.CopiesLabel, CopiesBox, fields: ["godotCopies"]);
        copyRows[1] = Row(LaunchWords.CopyArgumentsLabel, CopyArgumentsBox, top: true, fields: ["copyArguments"]);
        browserRows = [Row(LaunchWords.OpenBrowserLabel, BrowserBox, fields: ["launchBrowser"]), Row(LaunchWords.UrlLabel, BrowserUrlBox, fields: ["browserUrl"]),
            Row(PageBrowsers.Row, BrowserLineBox, fields: ["browser"])];
        pages =
        [
            (projectRow, [RunKind.Project, RunKind.Dockerfile, RunKind.SdkContainer]),
            (linkedRow, [RunKind.Project]),
            (aspireRow, [RunKind.Project]),
            (godotRow, [RunKind.Project]),
            (sceneRow, [RunKind.Project]),
            (copyRows[0], [RunKind.Project]),
            (copyRows[1], [RunKind.Project]),
            (builtRows[0] = Row(LaunchWords.TargetFrameworkLabel, FrameworkBox, fields: ["framework"]), [RunKind.Project, RunKind.Dockerfile, RunKind.SdkContainer]),
            (buildConfigurationRow = Row(LaunchWords.BuildConfigurationLabel, BuildConfigurationBox, fields: ["buildConfiguration"]),
                [RunKind.Project, RunKind.Compose, RunKind.Dockerfile, RunKind.SdkContainer]),
            // Narrower than both, Save as Launch Profile goes under the drop-down rather than past the form's edge.
            (builtRows[1] = Row(LaunchWords.LaunchProfileLabel, new WrapPanel { ItemSpacing = Gaps.Normal, LineSpacing = Gaps.Small, Children = { ProfileBox, SaveAsProfileButton } }, top: true), [RunKind.Project]),
            (launchRows[0] = Row(LaunchWords.ExePathLabel, ProgramBox, fields: ["program"]), [RunKind.Project]),
            (Row(LaunchWords.ScriptLabel, ScriptText, fields: ["script"]), [RunKind.Script]),
            (Row(LaunchWords.ShellRunsLabel, ShellRunsBox), [RunKind.Shell]),
            (shellRows[0] = Row(LaunchWords.ScriptFileLabel, BrowseRow.Of(ScriptFileBox, PickScriptAsync)), [RunKind.Shell]),
            (shellRows[1] = Row(LaunchWords.CommandsLabel, CommandsBox, top: true), [RunKind.Shell]),
            (Row(LaunchWords.ShellLabel, ShellBox), [RunKind.Shell]),
            (launchRows[1] = Row(LaunchWords.ProgramArgumentsLabel, ArgumentsBox, fields: ["arguments"]), [RunKind.Project, RunKind.Script, RunKind.Shell]),
            (launchRows[2] = Row(LaunchWords.WorkingDirectoryLabel, WorkingDirectoryBox, fields: ["workingDirectory"]), [RunKind.Project, RunKind.Shell]),
            (Row(LaunchWords.ComposeFilesLabel, ComposeFilesBox, fields: ["composeFiles"]), [RunKind.Compose]),
            (Row(LaunchWords.EnvFilesLabel, EnvFilesBox, fields: ["envFiles"]), [RunKind.Compose]),
            (Row(LaunchWords.ProfilesLabel, ProfilesBox, fields: ["profiles"]), [RunKind.Compose]),
            (Row(LaunchWords.ServicesLabel, ServicesTable, top: true, fields: ["services", "serviceActions", "serviceProjects"]), [RunKind.Compose]),
            (Row(LaunchWords.DockerfileLabel, DockerfileBox, fields: ["dockerfile"]), [RunKind.Dockerfile]),
            (Row(LaunchWords.ContextLabel, ContextBox, fields: ["context"]), [RunKind.Dockerfile]),
            (Row(LaunchWords.BuildArgumentsLabel, BuildArgumentsBox, fields: ["buildArguments"]), [RunKind.Dockerfile]),
            (Row(LaunchWords.RunArgumentsLabel, RunArgumentsBox, fields: ["runArguments"]), [RunKind.Dockerfile, RunKind.SdkContainer]),
            (Row(LaunchWords.ModeLabel, ModeBox, fields: ["mode"]), [RunKind.Compose, RunKind.Dockerfile, RunKind.SdkContainer]),
            (Row(null, KeepBackingBox, marked: keepWords, fields: ["keepBackingServices"]), [RunKind.Compose]),
            (telemetryRow = Row(null, TelemetryBox, marked: telemetryWords, fields: ["telemetry"]), [RunKind.Project, RunKind.Compose, RunKind.Dockerfile, RunKind.SdkContainer]),
            (launchRows[3] = Row(LaunchWords.EnvironmentLabel, variables, top: true, fields: ["environment"]),
                [RunKind.Project, RunKind.Dockerfile, RunKind.SdkContainer, RunKind.Script, RunKind.Shell]),
            (launchRows[4] = Row(null, ConsoleBox, marked: consoleWords, fields: ["console"]), [RunKind.Project, RunKind.Script, RunKind.Shell]),
            (browserRows[0], [RunKind.Project, RunKind.Compose, RunKind.Dockerfile, RunKind.SdkContainer]),
            (browserRows[1], [RunKind.Project, RunKind.Compose, RunKind.Dockerfile, RunKind.SdkContainer]),
            (browserRows[2], [RunKind.Project, RunKind.Compose, RunKind.Dockerfile, RunKind.SdkContainer]),
            (Row(LaunchWords.LaunchedServiceLabel, LaunchServiceBox, fields: ["launchService"]), [RunKind.Compose]),
            (builtRows[2] = Row(LaunchWords.BeforeLaunchLabel, BuildBox, fields: ["buildBeforeLaunch"]), [RunKind.Project]),
            (Row(LaunchWords.PartsLabel, new StackPanel { Spacing = Gaps.Small, Children = { StartsTable, AddPartButton } }, top: true), [RunKind.Projects]),
            (Row(null, SharedBox), [RunKind.Projects]),
            (Row(LaunchWords.RunBeforeLabel, BeforeSteps, top: true, fields: ["before"]), Enum.GetValues<RunKind>()),
            (Row(LaunchWords.RunAfterLabel, AfterSteps, top: true, fields: ["after"]), Enum.GetValues<RunKind>()),
        ];

        WriteButton = new Button { [ShownWords.ContentProperty] = LaunchWords.WriteToProfileButton, Name = "WriteButton" };
        ResetButton = new Button { [ShownWords.ContentProperty] = LaunchWords.ResetTo(LaunchProfileSource), Name = "ResetButton" };
        WriteButton.Click += (_, _) => IdeErrors.Observe(WriteToLaunchProfileAsync());
        ResetButton.Click += (_, _) => Reset();
        changes.Children.Add(changesText);
        changes.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = Gaps.Normal, Children = { WriteButton, ResetButton } });
        StackPanel rows = new() { Spacing = FormRows.Between, Children = { Row(LaunchWords.NameLabel, NameBox), Row(LaunchWords.KindLabel, KindText), note, changes } };
        foreach ((Control row, _) in pages)
        {
            rows.Children.Add(row);
        }
        form = rows;
        ScrollViewer editorPane = new() { Content = new Panel { [DialogFooter.InsetProperty] = true, Children = { form, nothing } } };
        Content = DialogFooter.Page(new DockPanel { Children = { leftPane, editorPane } }, DialogFooter.OkCancel(OkButton, () => Close(false), problem, applyButton));
        Closed += (_, _) =>
        {
            aspireClosed = true;
            aspireLifetime.Cancel();
            aspireLifetime.Dispose();
        };

        List();
        list.SelectedItem = Entries.FirstOrDefault(e => e.Configuration.Name == chosen) ?? Entries.FirstOrDefault();
        ShowChosen();
        // The keys on the chosen configuration's row, so Tab goes on into its form.
        FirstKeys = list;
    }

    public Button AddButton { get; }

    public Button CopyButton { get; }

    public Button RemoveButton { get; }

    public Button OkButton { get; }

    /// <summary>Writes a generated configuration's changes into the launch profile it was made from.</summary>
    public Button WriteButton { get; }

    /// <summary>Puts a generated configuration back as its source makes it.</summary>
    public Button ResetButton { get; }

    /// <summary>Save as Launch Profile, the window's action, on the configuration chosen: titled by it, greyed with its why.</summary>
    public Button SaveAsProfileButton { get; }

    private ActionRegistry? actions;

    /// <summary>The window's actions, of which the dialog's buttons run Save as Launch Profile.</summary>
    public ActionRegistry? Actions
    {
        get => actions;
        init
        {
            actions = value;
            ShownWords.Set(SaveAsProfileButton, ContentControl.ContentProperty, value?[AppActions.SaveAsLaunchProfile]?.Title);
            SaveAsProfileButton.IsVisible = value is not null;
            Opened += (_, _) => ShowSaveAs();
        }
    }

    /// <summary>Writes the changes of the generated configuration of that name, as applied, into its launch profile (the
    /// window's, as one command Undo takes back): the configuration as it then stands, or why not.</summary>
    public Func<string, Task<(RunConfiguration? Configuration, Words? Problem)>>? WriteToProfile { get; init; }

    /// <summary>What the chosen generated configuration has changed from its source (or what Write to Launch Profile did),
    /// or empty.</summary>
    public string Changes => changes.IsVisible ? changesText.Text ?? string.Empty : string.Empty;

    /// <summary>The rows (their titles) marked as changed from the chosen generated configuration's source.</summary>
    public IReadOnlyList<string> Marked => [.. marks.Where(m => m.Label.Classes.Contains(StyleClasses.Changed) && m.Label.IsEffectivelyVisible).Select(m => m.Title.Shown)];

    public Button AddVariableButton => variables.AddButton;

    /// <summary>A multi-project configuration's projects: what each does, its launch profile, and their order.</summary>
    public RunPartsTable StartsTable { get; } = new();

    /// <summary>A run of several parts' Add Part, under its table: a package's script, its dependencies' install, or a command.</summary>
    public Button AddPartButton { get; }

    /// <summary>Add Part's menu of what a part runs, under its button.</summary>
    public ContextMenu? PartMenu { get; private set; }

    /// <summary>The folder's Node packages, whose scripts and installs a run of several parts may start.</summary>
    public IReadOnlyList<NodePackage> Packages { get; init; } = [];

    /// <summary>Whether a multi-project configuration is kept in the team's <c>.slnLaunch</c> rather than the person's own file.</summary>
    public CheckBox SharedBox { get; }

    /// <summary>Writes the multi-project configurations as the dialog leaves them (those gone taken out) into the files beside
    /// the solution, as one command Undo takes back: the configurations as read again once written, or why not.</summary>
    public Func<IReadOnlyList<RunConfiguration>, Task<(IReadOnlyList<RunConfiguration>? Profiles, Words? Problem)>>? WriteProfiles { get; init; }

    public TextBox NameBox { get; }

    public ComboBox ProjectBox { get; }

    /// <summary>The build configuration its run builds as: the folder's first, then each the folder offers.</summary>
    public ComboBox BuildConfigurationBox { get; }

    /// <summary>Other AppHosts that start and stop with the chosen configuration.</summary>
    public IReadOnlyList<CheckBox> LinkedAppHostBoxes => [.. linkedAppHosts.Children.OfType<CheckBox>()];

    private Func<RunConfiguration, CancellationToken, Task<IReadOnlyList<AspireRunResource>>>? readAspireServices;
    public Func<RunConfiguration, CancellationToken, Task<IReadOnlyList<AspireRunResource>>>? ReadAspireServices
    {
        get => readAspireServices;
        init
        {
            readAspireServices = value;
            ShowAspireServices();
        }
    }


    /// <summary>An Aspire configuration's .NET resources as its AppHost's code declares them, in the services table a Compose
    /// configuration's are: each one's project, as the AppHost names it, and what Run does with it (Run, Debug, Don't start).</summary>
    public ComposeServicesTable AspireTable { get; } = new(LaunchWords.ResourceColumn);

    private void ShowAspireServices()
    {
        int generation = ++aspireReading;
        if (Chosen is not { Aspire: true, IsContainer: false } configuration || aspireClosed)
        {
            AspireTable.Say(null);
            return;
        }
        if (ReadAspireServices is not { } read)
        {
            AspireTable.Say(LaunchWords.OpenAppHostSolution);
            return;
        }
        AspireTable.Say(LaunchWords.ReadingAppHostResources);
        IdeErrors.Observe(Read());

        async Task Read()
        {
            try
            {
                IReadOnlyList<AspireRunResource> resources = await read(configuration, aspireLifetime.Token);
                if (aspireClosed || generation != aspireReading || Chosen?.Project != configuration.Project)
                {
                    return;
                }
                bool was = showing;
                showing = true;
                try
                {
                    AspireTable.SetNamed([.. resources.Select(resource => (resource.Name, resource.Project))], projects, Chosen ?? configuration, editable: true);
                }
                finally
                {
                    showing = was;
                }
            }
            catch (OperationCanceledException) when (aspireClosed)
            {
            }
            catch (Exception error) when (error is IOException or InvalidOperationException or Lsp.LanguageServerFailed)
            {
                if (!aspireClosed && generation == aspireReading)
                {
                    AspireTable.Say(error is Lsp.LanguageServerFailed failed ? failed.Why : RefusedException.Of(error));
                }
            }
        }
    }

    public ComboBox FrameworkBox { get; }

    /// <summary>What a Godot project's configuration starts: its game, or Godot's editor on it.</summary>
    public ComboBox GodotBox { get; }

    /// <summary>The choices of <see cref="GodotBox"/>, the game's first.</summary>
    public static readonly Words[] GodotStarts = [LaunchWords.GodotStartGame, LaunchWords.GodotStartEditor, LaunchWords.GodotStartInEditor, LaunchWords.GodotStartInPane];

    private readonly ComboBoxItem[] godotStartItems = DropDown.Choices(GodotStarts);

    /// <summary>The scene a Godot project's game starts in: its main scene, or the one open in the editor as it starts.</summary>
    public ComboBox SceneBox { get; }

    /// <summary>How many copies of a Godot project's game a launch starts.</summary>
    public NumericUpDown CopiesBox { get; }

    /// <summary>Each copy's own arguments, a line each.</summary>
    public TextBox CopyArgumentsBox { get; }

    /// <summary>Each copy's arguments from the box's lines, the lines past the last with words left out.</summary>
    private static List<string> CopiesOf(string? text)
    {
        List<string> lines = [.. (text ?? string.Empty).Split('\n').Select(l => l.TrimEnd('\r').Trim())];
        while (lines.Count > 0 && lines[^1].Length == 0)
        {
            lines.RemoveAt(lines.Count - 1);
        }
        return lines;
    }

    /// <summary>The choices of <see cref="SceneBox"/>, the main scene's first.</summary>
    public static readonly Words[] SceneStarts = [LaunchWords.MainSceneStart, LaunchWords.OpenSceneStart];

    /// <summary>Settings' command line for Godot, which a Godot project's configurations run on when they name no program.</summary>
    public string? GodotSetting { get; init; }

    public ComboBox ProfileBox { get; }

    public TextBox ProgramBox { get; }

    public TextBox ArgumentsBox { get; }

    public TextBox WorkingDirectoryBox { get; }

    public CheckBox BuildBox { get; }

    /// <summary>Use external console: the program runs in a tab of the Terminal window.</summary>
    public CheckBox ConsoleBox { get; }

    /// <summary>Open browser after launch: the browser opens at the URL once the program listens.</summary>
    public CheckBox BrowserBox { get; }

    public TextBox BrowserUrlBox { get; }

    /// <summary>The browser the configuration's page opens in, in place of Settings' (<see cref="PageBrowsers"/>).</summary>
    public TextBox BrowserLineBox { get; }

    private readonly string? browserSetting;

    /// <summary>Settings' command line for the browser, which a configuration naming none opens its page in; null for the
    /// system's default.</summary>
    public string? BrowserSetting
    {
        get => browserSetting;
        init
        {
            browserSetting = value;
            ShownWords.Set(BrowserLineBox, TextBox.PlaceholderTextProperty, BrowserPlaceholder(value));
        }
    }

    /// <summary>What the browser box says left empty: the browser Settings names, or the system's default.</summary>
    private static Words BrowserPlaceholder(string? setting) =>
        LaunchWords.BrowserPlaceholder(string.IsNullOrWhiteSpace(setting) ? PageBrowsers.SystemDefault : Words.Verbatim(setting.Trim()), PageBrowsers.SettingPlace);

    /// <summary>The configuration's kind, which its page follows: a .NET project, Docker Compose, a Dockerfile, an SDK container.</summary>
    public TextBlock KindText { get; }

    /// <summary>A package.json script configuration's script and its package's folder.</summary>
    public TextBlock ScriptText { get; } = new() { VerticalAlignment = VerticalAlignment.Center };

    /// <summary>The configurations run before the chosen one's program starts.</summary>
    public RunStepsEditor BeforeSteps { get; } = new(LaunchWords.NothingBefore) { Name = "BeforeSteps" };

    /// <summary>The configurations run once the chosen one's program has ended.</summary>
    public RunStepsEditor AfterSteps { get; } = new(LaunchWords.NothingAfter, LaunchWords.AfterNote) { Name = "AfterSteps" };

    /// <summary>The configurations that may run before or after the chosen one, each with why it can't.</summary>
    private IReadOnlyList<(string Name, Words? WhyNot)> OfferedSteps() => Chosen is not { } chosen ? []
        : [.. Rows.Where(r => !RunSteps.Same(r.Name, chosen.Name)).Select(r => (r.Name, RunSteps.Of(chosen with { Before = [r.Name], After = [] }, Rows, projects).Problem))];

    /// <summary>What a shell command runs: a script file, or commands typed in place.</summary>
    public ComboBox ShellRunsBox { get; }

    /// <summary>A shell command's script file (relative to the open folder or full).</summary>
    public TextBox ScriptFileBox { get; }

    /// <summary>A shell command's commands typed in place, a line each.</summary>
    public TextBox CommandsBox { get; }

    /// <summary>The shell that runs a shell command's script, those this machine has offered (<see cref="Shells"/>), any other
    /// typed; empty for the script's own, else the system's.</summary>
    public ComboBox ShellBox { get; }

    /// <summary>Finds the shells this machine has, asked once a shell command is shown, as a search may start a program.</summary>
    public Func<Task<IReadOnlyList<string>>>? Shells { get; init; }

    private bool shellsOffered;

    /// <summary>The machine's shells offered in the shell's box, what is typed there kept.</summary>
    private async Task OfferShellsAsync()
    {
        if (shellsOffered || Shells is not { } find)
        {
            return;
        }
        shellsOffered = true;
        IReadOnlyList<string> found = await BackgroundWork.Run(find);
        string? typed = ShellBox.Text;
        bool was = showing;
        showing = true;
        try
        {
            ShellBox.ItemsSource = found;
            ShellBox.Text = typed;
        }
        finally
        {
            showing = was;
        }
    }

    private async Task PickScriptAsync()
    {
        if (await Pickers.FileAsync(this, LaunchWords.ScriptFileLabel, Folder) is { } picked)
        {
            ScriptFileBox.Text = Shown(Core.PathNames.Canonical(picked));
        }
    }

    /// <summary>A Compose configuration's files, the base first, separated by ';' (relative to the open folder or full).</summary>
    public TextBox ComposeFilesBox { get; }

    public TextBox EnvFilesBox { get; }

    public TextBox ProfilesBox { get; }

    /// <summary>A Compose configuration's services from Compose's own model: each .NET service's project and what Run does
    /// with each.</summary>
    public ComposeServicesTable ServicesTable { get; } = new();

    /// <summary>Reads a Compose configuration's services (Compose's model, through the window's engine); null where there is
    /// no engine to ask. Given once the dialog is made, which may show such a configuration already: its services are read then.</summary>
    public Func<RunConfiguration, CancellationToken, Task<IReadOnlyList<(Containers.ComposeService Service, string? Project, bool Built)>>>? ReadServices
    {
        get => servicesReader;
        set
        {
            servicesReader = value;
            ShowServices();
        }
    }

    private Func<RunConfiguration, CancellationToken, Task<IReadOnlyList<(Containers.ComposeService Service, string? Project, bool Built)>>>? servicesReader;

    /// <summary>The services the table shows, as last read, and the files, env files and profiles they were read for.</summary>
    private IReadOnlyList<(Containers.ComposeService Service, string? Project, bool Built)> shownServices = [];

    private readonly Dictionary<string, IReadOnlyList<(Containers.ComposeService Service, string? Project, bool Built)>> readServices = new(StringComparer.Ordinal);

    /// <summary>The table filled for the Compose configuration chosen: from what was read for its files before, else read
    /// now, off the UI thread; it says why while it cannot.</summary>
    private void ShowServices()
    {
        if (Chosen is not { Kind: RunKind.Compose } shown)
        {
            return;
        }
        string key = ServicesKey(shown);
        if (readServices.TryGetValue(key, out IReadOnlyList<(Containers.ComposeService, string?, bool)>? known))
        {
            shownServices = known;
            ServicesTable.Set(known, projects, shown, editable: true);
            return;
        }
        if (ReadServices is not { } read)
        {
            ServicesTable.Say(LaunchWords.ServicesOnceEngineAnswers);
            return;
        }
        ServicesTable.Say(LaunchWords.ReadingServicesFromCompose);
        IdeErrors.Observe(Fill());

        async Task Fill()
        {
            Words? problem = null;
            IReadOnlyList<(Containers.ComposeService, string?, bool)> services = [];
            try
            {
                services = await Core.BackgroundWork.Run(() => read(shown, CancellationToken.None));
            }
            catch (Exception failed) when (failed is Containers.ContainerCommandException or TimeoutException or IOException or System.Text.Json.JsonException
                or System.ComponentModel.Win32Exception)
            {
                problem = RefusedException.Of(failed);
            }
            if (problem is null)
            {
                readServices[key] = services;
            }
            // Another may be chosen by now, whose services the table shows: what came of this one is not its.
            if (Chosen is not { Kind: RunKind.Compose } still || ServicesKey(still) != key)
            {
                return;
            }
            if (problem is null)
            {
                shownServices = services;
                ServicesTable.Set(services, projects, still, editable: true);
            }
            else if (!readServices.ContainsKey(key))
            {
                ServicesTable.Say(LaunchWords.ComposeCouldNotRead(problem));
            }
        }
    }

    /// <summary>What a Compose configuration's services are read for: its files, env files, profiles and projects chosen.</summary>
    private static string ServicesKey(RunConfiguration shown) =>
        string.Join('|', [.. shown.ComposeFiles, "--", .. shown.EnvFiles, "--", .. shown.Profiles, "--", .. shown.ServiceProjects.Select(p => $"{p.Key}={p.Value}")]);

    public TextBox LaunchServiceBox { get; }

    /// <summary>Fast (Passenger's build in the runtime stage) or Build images, as deployed.</summary>
    public ComboBox ModeBox { get; }

    public CheckBox KeepBackingBox { get; }

    /// <summary>Collect logs and traces: Aspire's dashboard beside a container run's services.</summary>
    public CheckBox TelemetryBox { get; }

    /// <summary>The words of <see cref="TelemetryBox"/>, by which what turns it on names it.</summary>
    public static Words TelemetryWords => LaunchWords.CollectTelemetry;

    /// <summary>What Collect logs and traces does, for a container run's services or a project run's program.</summary>
    public static Words TelemetryTip(bool containers) => containers
        ? LaunchWords.TelemetryContainersTip(Containers.ContainerTelemetry.Image)
        : LaunchWords.TelemetryProjectTip(Containers.ContainerTelemetry.Image);

    public TextBox DockerfileBox { get; }

    public TextBox ContextBox { get; }

    public TextBox BuildArgumentsBox { get; }

    public TextBox RunArgumentsBox { get; }


    /// <summary>Each kind's rows of the form, and the kinds that show each.</summary>
    private readonly (Control Row, RunKind[] Kinds)[] pages;

    /// <summary>The open folder, against which the paths typed are read and shown: the configuration shown as the dialog was
    /// made shows its paths from it once it is given.</summary>
    public string? Folder
    {
        get => folder;
        init
        {
            folder = value;
            ShowChosen();
        }
    }

    private readonly string? folder;

    private static Words KindName(RunKind kind) => kind switch
    {
        RunKind.Projects => SeveralParts,
        RunKind.Compose => LaunchWords.ComposeKind,
        RunKind.Dockerfile => LaunchWords.DockerfileKind,
        RunKind.SdkContainer => LaunchWords.SdkContainerKind,
        RunKind.Script => LaunchWords.ScriptKind,
        RunKind.Shell => LaunchWords.ShellKind,
        _ => LaunchWords.DotnetProjectKind,
    };

    /// <summary>What a run of several parts together is called, as Add New Configuration offers it.</summary>
    public static Words SeveralParts => LaunchWords.SeveralPartsKind;

    /// <summary>The file a run of several parts is kept in as it stands, by its name, or null for the person's own
    /// configurations: Visual Studio's beside the solution where its format holds the run, else the folder's file.</summary>
    private string? KeptIn(RunConfiguration run) => run.FitsSolutionLaunch(solution)
        ? Path.GetFileName(run.Shared ? SolutionLaunch.SharedFile(solution!) : SolutionLaunch.UserFile(solution!))
        : run.Shared ? RunsFile.FileName : null;

    /// <summary>A run of several parts' note and Share's tip, as the run stands.</summary>
    private void ShowNote(RunConfiguration run)
    {
        ShownWords.Set(note, TextBlock.TextProperty, LaunchNote(run, Listed(run).WhyNot));
        note.IsVisible = true;
        ShownWords.Set(SharedBox, ToolTip.TipProperty, SharedTip(run));
    }

    private Words SharedTip(RunConfiguration run) => run.FitsSolutionLaunch(solution)
        ? LaunchWords.SharedBesideSolutionTip(Path.GetFileName(SolutionLaunch.SharedFile(solution!)), Path.GetFileName(SolutionLaunch.UserFile(solution!)))
        : LaunchWords.SharedAtTopTip(RunsFile.FileName);

    /// <summary>What the fields cannot say of a run of several parts: where it is kept (Visual Studio's file, which it reads
    /// too, while that holds every part; else the folder's file, saying why), what Run and Debug do, and why it cannot start here.</summary>
    private Words LaunchNote(RunConfiguration shown, Words? whyNot)
    {
        string? file = KeptIn(shown);
        // Read from the file it is kept in now, rather than one it moves out of.
        bool read = shown.FitsSolutionLaunch(solution) ? shown.Launch is { } launch && launch.Shared == shown.Shared : shown.RunRead is not null;
        Words kept = file is null ? LaunchWords.KeptWithYours
            : shown.FitsSolutionLaunch(solution) ? read ? LaunchWords.KeptBesideSolution(file) : LaunchWords.WrittenBesideSolution(file)
            : read ? LaunchWords.KeptAtTop(file) : LaunchWords.WrittenAtTop(file);
        if (file is not null && !shown.FitsSolutionLaunch(solution) && solution is not null)
        {
            kept = LaunchWords.HoldsProjectsAlone(kept, Path.GetFileName(SolutionLaunch.SharedFile(solution)));
        }
        Words note = LaunchWords.SeveralPartsNote(kept);
        return whyNot is { } why ? LaunchWords.CannotStartHere(note, why) : note;
    }

    /// <summary>A path as the form shows it: relative to the open folder when inside it.</summary>
    private string Shown(string path) => Folder is { } folder && path.Length > 0 && Core.PathNames.Relative(path, folder) is { } relative ? relative : path;

    /// <summary>A path typed, made full against the open folder.</summary>
    private string Full(string? typed) => typed?.Trim() is not { Length: > 0 } path ? string.Empty
        : Folder is { } folder ? Core.PathNames.Canonical(Path.Combine(folder, path)) : path;

    private List<string> Paths(string? typed) => [.. (typed ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(Full)];

    private static List<string> Names(string? typed) => [.. (typed ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];

    /// <summary>Every configuration listed, as they stand in the dialog, in the order every list of them has.</summary>
    public IReadOnlyList<RunConfiguration> Rows => [.. Entries.Select(e => e.Configuration)];

    /// <summary>The configuration chosen in the list, as the fields show it.</summary>
    public RunConfiguration? Chosen => (list.SelectedItem as Entry)?.Configuration;

    /// <summary>Each row says again how its configuration is now, as a run of one starts, pauses or ends.</summary>
    public void ShowRunsAgain() => ReusedRows.ShowAgain(list);

    private IReadOnlyList<Entry> Entries => list.ItemsSource as IReadOnlyList<Entry> ?? [];

    /// <summary>Why the last Apply or OK was refused, or empty.</summary>
    public string Problem => problem.Text ?? string.Empty;

    /// <summary>Says why below the form, in the person's language; null says nothing.</summary>
    private void Say(Words? why) => ShownWords.Set(problem, TextBlock.TextProperty, why);

    /// <summary>What the fields cannot say of the configuration chosen: where a generated one comes from, why one cannot
    /// run here.</summary>
    public string Note => note.Text ?? string.Empty;

    /// <summary>The environment table's rows as they stand: each variable's name and value boxes.</summary>
    public IReadOnlyList<(TextBox Name, TextBox Value)> Variables => variables.Rows;

    /// <summary>Chooses a configuration in the list by name; false when none has it.</summary>
    public bool Choose(string name)
    {
        if (Entries.FirstOrDefault(e => e.Configuration.Name == name) is not { } row)
        {
            return false;
        }
        list.SelectedItem = row;
        return true;
    }

    /// <summary>Shows the configuration a part of a run starts, as its Telemetry page asks, the run chosen in the toolbar
    /// staying chosen as the dialog is applied, unless the person chooses another in the list.</summary>
    internal void EditForRun(string name)
    {
        if (list.SelectedItem is Entry previous && Choose(name))
        {
            keepChosen = previous;
        }
    }

    /// <summary>OK: the configurations applied, and the dialog closed once the launch profiles changed are written; one that
    /// cannot be kept (a name missing or taken), or a file that could not be written, is said at the bottom and the dialog stays.</summary>
    public void Ok() => IdeErrors.Observe(OkAsync());

    private async Task OkAsync()
    {
        if (Apply() && await WriteLaunchesAsync())
        {
            Close(true);
        }
    }

    /// <summary>Apply: the configurations applied, then the launch profiles changed written.</summary>
    private async Task ApplyAsync()
    {
        if (Apply())
        {
            await WriteLaunchesAsync();
        }
    }

    /// <summary>The multi-project configurations written where any was made, changed or removed here, then listed as read
    /// again, the one chosen kept by its name; true once written or with nothing to write, false with why said below.</summary>
    private async Task<bool> WriteLaunchesAsync()
    {
        if (WriteProfiles is not { } write || !LaunchesChanged())
        {
            return true;
        }
        if (writingLaunches)
        {
            // A second OK or Apply while the first writes: the first's answer is the dialog's.
            return false;
        }
        string? keep = Chosen?.Name;
        writingLaunches = true;
        (IReadOnlyList<RunConfiguration>? Profiles, Words? Problem) written;
        try
        {
            written = await write([.. launches.Select(e => e.Configuration)]);
        }
        finally
        {
            writingLaunches = false;
        }
        (IReadOnlyList<RunConfiguration>? now, Words? failed) = written;
        if (now is null)
        {
            Say(failed ?? LaunchWords.ProfilesNotWritten);
            return false;
        }
        launches.Clear();
        launches.AddRange(now.Select(c => new Entry(c)));
        launchedAs = launches.ToDictionary(e => e, e => e.Configuration);
        showing = true;
        try
        {
            List();
            if (keep is not null && Entries.FirstOrDefault(e => e.Configuration.Name == keep) is { } kept)
            {
                list.SelectedItem = kept;
            }
        }
        finally
        {
            showing = false;
        }
        ShowChosen();
        return true;
    }

    /// <summary>Whether a launch profile was made, changed or removed since read.</summary>
    private bool LaunchesChanged() => launches.Count != launchedAs.Count
        || launches.Any(e => !launchedAs.TryGetValue(e, out RunConfiguration? was) || !ConfigurationEdit.Same(was, e.Configuration) || was.Name != e.Configuration.Name);

    /// <summary>The dialog applied, as Apply does before an action changes the configurations it hands back; false, with
    /// why said below, when one cannot be kept.</summary>
    public bool Applied() => Apply();

    private bool Apply()
    {
        if (Unkeepable() is { } why)
        {
            Say(why.Problem);
            list.SelectedItem = why.Row;
            return false;
        }
        foreach (Entry each in Entries.Where(e => !RunSteps.Same(e.NamedAs, e.Configuration.Name)).ToList())
        {
            Renamed(each);
        }
        Say(null);
        apply([.. mine.Select(e => e.Configuration)], [.. generated.Select(e => e.Configuration with { Source = e.Source })], keepChosen?.Configuration.Name ?? Chosen?.Name);
        return true;
    }

    /// <summary>Write to Launch Profile: the dialog applied as Apply does, then the chosen generated configuration's changes
    /// its launch profile has a place for written there; the dialog says what was written and what stays kept here.</summary>
    private async Task WriteToLaunchProfileAsync()
    {
        if (list.SelectedItem is not Entry { Source: { } before } row || WriteToProfile is not { } write || !Apply())
        {
            return;
        }
        IReadOnlyList<string> changed = ConfigurationEdit.Changed(before, row.Configuration);
        (RunConfiguration? now, Words? failed) = await write(row.Configuration.Name);
        if (now is null)
        {
            Say(failed ?? LaunchWords.NotWrittenToProfile(row.Configuration.Name));
            return;
        }
        row.Source = now.Source ?? now with { Source = null };
        row.Configuration = now with { Source = null };
        IReadOnlyList<string> left = ConfigurationEdit.Changed(row.Source, row.Configuration);
        string file = LaunchProfile.SettingsName(now.Project);
        Words done = Titles(changed.Except(left)) is { } titles ? LaunchWords.WrittenToProfileFields(file, titles) : LaunchWords.ProfileWrittenIn(file);
        written = Titles(left) is { } kept ? LaunchWords.KeptHereToo(done, file, kept) : done;
        showing = true;
        try
        {
            List();
        }
        finally
        {
            showing = false;
        }
        ShowChosen();
    }

    /// <summary>Save as Launch Profile, through the window's action: why not said below when it cannot run.</summary>
    private void SaveAsLaunchProfile()
    {
        if (actions?.Run(AppActions.SaveAsLaunchProfile) is { } why)
        {
            Say(why);
        }
    }

    /// <summary>Save as Launch Profile done, the dialog applied first: the configurations listed as the window then has them,
    /// the one saved chosen as the profile now generates it, what was done and what stays kept here said in place of its
    /// changes; refused (no configuration given), why said below.</summary>
    public void Took(IReadOnlyList<RunConfiguration> generated, IReadOnlyList<RunConfiguration> own, RunConfiguration? now, Words said)
    {
        if (now is null)
        {
            Say(said);
            return;
        }
        this.generated = [.. generated.Select(Made)];
        mine.Clear();
        mine.AddRange(own.Select(c => new Entry(c)));
        showing = true;
        try
        {
            List();
            list.SelectedItem = Entries.FirstOrDefault(e => e.Configuration.Name == now.Name);
        }
        finally
        {
            showing = false;
        }
        IReadOnlyList<string> left = now.Source is { } source ? ConfigurationEdit.Changed(source, now) : [];
        written = Titles(left) is { } kept ? LaunchWords.KeptHereToo(LaunchWords.Sentence(said), LaunchProfile.SettingsName(now.Project), kept) : LaunchWords.Sentence(said);
        ShowChosen();
    }

    /// <summary>A generated configuration as the list holds it: apart from its source, which its fields are told apart from.</summary>
    private static Entry Made(RunConfiguration generated) => new(generated with { Source = null }, generated.Source ?? generated with { Source = null });

    /// <summary>Save as Launch Profile greyed, why in its tip, while the window's action says it cannot save the one chosen.</summary>
    private void ShowSaveAs()
    {
        if (actions is null)
        {
            return;
        }
        ToolButtons.Grey(SaveAsProfileButton, actions.WhyNot(AppActions.SaveAsLaunchProfile, actions.Context()), LaunchWords.SaveAsProfileTip);
    }

    /// <summary>Reset to Launch Profile (or its other source): every field of the chosen generated configuration as its
    /// source gives it, kept so once applied.</summary>
    private void Reset()
    {
        if (list.SelectedItem is Entry { Source: { } source })
        {
            Edit(_ => source.Copied(), reshow: true);
        }
    }

    /// <summary>The rows' titles that show the fields named, in the form's order, apart by commas; null for none.</summary>
    private Words? Titles(IEnumerable<string> fields)
    {
        HashSet<string> named = [.. fields];
        List<Words> titles = [.. marks.Where(m => m.Fields.Any(named.Contains)).Select(m => m.Title).Distinct()];
        return titles.Count == 0 ? null : titles.Aggregate(Clauses.Beside);
    }

    /// <summary>The first of the folder's own that cannot be kept, and why: a name and a project.</summary>
    private (Entry Row, Words Problem)? Unkeepable()
    {
        HashSet<string> names = new(generated.Select(g => g.Configuration.Name), StringComparer.OrdinalIgnoreCase);
        foreach (Entry row in launches)
        {
            if (row.Configuration.Name.Length == 0)
            {
                return (row, Refusals.ConfigurationUnnamed);
            }
            if (!names.Add(row.Configuration.Name))
            {
                return (row, LaunchWords.TwoNamed(row.Configuration.Name));
            }
        }
        foreach (Entry row in mine)
        {
            RunConfiguration configuration = row.Configuration;
            if (configuration.Name.Length == 0)
            {
                return (row, Refusals.ConfigurationUnnamed);
            }
            if (!names.Add(configuration.Name))
            {
                return (row, LaunchWords.TwoNamed(configuration.Name));
            }
            if ((configuration.Kind switch
                {
                    RunKind.Compose => configuration.ComposeFiles.Count == 0 ? LaunchWords.NoComposeFileToRun(configuration.Name) : null,
                    RunKind.Shell => configuration.RunsNoShellCommand ? LaunchWords.NoShellCommandToRun(configuration.Name) : null,
                    _ => configuration.Project.Length == 0 ? LaunchWords.NoProjectToRun(configuration.Name) : null,
                }) is { } nothing)
            {
                return (row, nothing);
            }
            if (configuration.LinkedAppHosts.Count > 0 && (configuration.IsContainer || !configuration.Aspire
                || configuration.LinkedAppHosts.Any(path => Core.PathNames.Same(path, configuration.Project)
                    || (!projects.Any(p => p.IsAspireHost && Core.PathNames.Same(p.Path, path)) && !singleFileAppHosts.Any(p => Core.PathNames.Same(p, path))))))
            {
                return (row, LaunchWords.LinksUnavailableAppHost(configuration.Name));
            }
        }
        return null;
    }

    /// <summary>Add New Configuration's menu of kinds, under the button.</summary>
    public ContextMenu? AddMenu { get; private set; }

    private void ChooseKind()
    {
        ContextMenu menu = new();
        foreach (RunKind kind in (ReadOnlySpan<RunKind>)[RunKind.Project, RunKind.Shell, RunKind.Projects, RunKind.Compose, RunKind.Dockerfile, RunKind.SdkContainer])
        {
            // A run of several parts is kept in the folder, or beside its solution.
            menu.Items.Add(ToolWindows.ListMenus.Item(KindName(kind), () =>
            {
                menu.Close();
                Add(kind);
            }, kind == RunKind.Projects && Folder is null ? Refusals.NoFolder : null));
        }
        menu.Closed += (_, _) =>
        {
            if (AddMenu == menu)
            {
                AddMenu = null;
            }
        };
        AddMenu = menu;
        menu.Open(AddButton);
    }

    /// <summary>Add Part's menu: each package's scripts, each package's dependencies' install, a command, and the services of
    /// each set of compose files, each added to the run as the last part it starts, its details open.</summary>
    private void ChoosePart()
    {
        ContextMenu menu = new();
        List<Control> scripts = [.. Packages.SelectMany(p => p.Runnable.Select(script => (Control)ToolWindows.ListMenus.Item(LaunchWords.PackageScript(p.Name, script.Name), () => Added(menu,
            new RunPart(p.Manifest, ProjectLaunchAction.Start, string.Empty) { Kind = RunPartKind.Script, Script = script.Name }))))];
        List<Control> installs = [.. Packages.Select(p => (Control)ToolWindows.ListMenus.Item(Words.Verbatim(p.Name), () => Added(menu,
            new RunPart(p.Manifest, ProjectLaunchAction.Start, string.Empty) { Kind = RunPartKind.Install, Ready = ReadyWhen.Exited })))];
        menu.Items.Add(scripts.Count > 0 ? ToolWindows.ListMenus.Sub(LaunchWords.ScriptPartMenu, scripts)
            : ToolWindows.ListMenus.Item(LaunchWords.ScriptPartMenu, () => { }, LaunchWords.NoPackageJson));
        menu.Items.Add(installs.Count > 0 ? ToolWindows.ListMenus.Sub(LaunchWords.InstallPartMenu, installs)
            : ToolWindows.ListMenus.Item(LaunchWords.InstallPartMenu, () => { }, LaunchWords.NoPackageJson));
        menu.Items.Add(ToolWindows.ListMenus.Item(LaunchWords.CommandPartMenu, () => Added(menu, new RunPart(string.Empty, ProjectLaunchAction.Start, string.Empty) { Kind = RunPartKind.Command })));
        // Each set of compose files the folder's Compose configurations bring up, as their run takes them.
        List<RunConfiguration> sets = [];
        foreach (RunConfiguration each in generated.Select(e => e.Configuration).Where(c => c.Kind == RunKind.Compose && c.ComposeFiles.Count > 0))
        {
            if (!sets.Any(s => RunConfiguration.SameFiles(s.ComposeFiles, each.ComposeFiles)))
            {
                sets.Add(each);
            }
        }
        List<Control> composed = [.. sets
            .Select(c => (Control)ToolWindows.ListMenus.Item(Words.Verbatim(string.Join("; ", c.ComposeFiles.Select(Shown))), () => Added(menu,
                new RunPart(string.Empty, ProjectLaunchAction.Start, string.Empty) { Kind = RunPartKind.Compose, ComposeFiles = [.. c.ComposeFiles], Ready = ReadyWhen.Healthy })))];
        menu.Items.Add(composed.Count > 0 ? ToolWindows.ListMenus.Sub(LaunchWords.ComposePartMenu, composed)
            : ToolWindows.ListMenus.Item(LaunchWords.ComposePartMenu, () => { }, LaunchWords.NoComposeInFolder));
        menu.Closed += (_, _) =>
        {
            if (PartMenu == menu)
            {
                PartMenu = null;
            }
        };
        PartMenu = menu;
        menu.Open(AddPartButton);

        void Added(ContextMenu from, RunPart part)
        {
            from.Close();
            StartsTable.AddPart(part);
        }
    }

    /// <summary>Add New Configuration: a configuration of the kind chosen named Unnamed, of the first executable project (a
    /// Compose one of the folder's first compose file).</summary>
    private void Add(RunKind kind)
    {
        if (kind == RunKind.Projects)
        {
            Entry made = new(new RunConfiguration { Name = RunConfiguration.UniqueName(LaunchWords.UnnamedConfiguration.Shown, Rows.Select(r => r.Name)), Kind = RunKind.Projects });
            launches.Add(made);
            List();
            list.SelectedItem = made;
            Dispatcher.UIThread.Post(() => NameBox.Focus(), DispatcherPriority.Loaded);
            return;
        }
        Entry added = new(new RunConfiguration
        {
            Name = RunConfiguration.UniqueName(LaunchWords.UnnamedConfiguration.Shown, Rows.Select(r => r.Name)),
            Kind = kind,
            Project = kind is RunKind.Compose or RunKind.Shell ? string.Empty : projects.FirstOrDefault()?.Path ?? string.Empty,
            Aspire = kind == RunKind.Project && projects.FirstOrDefault()?.IsAspireHost == true,
            ComposeFiles = kind == RunKind.Compose ? [.. generated.Select(g => g.Configuration).FirstOrDefault(g => g.Kind == RunKind.Compose)?.ComposeFiles ?? []] : [],
            LaunchBrowser = kind is not (RunKind.Project or RunKind.Shell),
            BuildBeforeLaunch = kind != RunKind.Shell,
            BrowserUrl = kind is not (RunKind.Project or RunKind.Shell) ? Containers.ContainerConfigurations.ServiceUrl : string.Empty,
            RunArguments = kind is RunKind.Dockerfile or RunKind.SdkContainer ? "-P" : string.Empty,
        });
        mine.Add(added);
        List();
        list.SelectedItem = added;
        Dispatcher.UIThread.Post(() => NameBox.Focus(), DispatcherPriority.Loaded);
    }

    /// <summary>Copy Configuration: the chosen one, generated or not, as one of the folder's own to change.</summary>
    private void Copy()
    {
        if (list.SelectedItem is not Entry source)
        {
            return;
        }
        Entry copy = new(RunConfigurations.Told(source.Configuration.Copied() with
        {
            Name = RunConfiguration.UniqueName(source.Configuration.Name, Rows.Select(r => r.Name)),
            Generated = false,
            Unsupported = null,
            Origin = null,
            Source = null,
            Launch = null,
        }, projects));
        // A launch profile's copy is another launch profile, written beside the solution with the rest.
        List<Entry> into = source.Configuration.IsMultiple ? launches : mine;
        into.Insert(into.IndexOf(source) is >= 0 and var at ? at + 1 : into.Count, copy);
        List();
        list.SelectedItem = copy;
    }

    /// <summary>Removes the chosen one of the folder's own; a generated one stays while its source makes it.</summary>
    private void Remove()
    {
        if (list.SelectedItem is not Entry removed)
        {
            return;
        }
        List<Entry> from = removed.Configuration.IsMultiple ? launches : mine;
        if (from.IndexOf(removed) is not (>= 0 and var at))
        {
            return;
        }
        from.RemoveAt(at);
        List();
        list.SelectedItem = from.Count > 0 ? from[Math.Min(at, from.Count - 1)] : launches.LastOrDefault() ?? generated.LastOrDefault();
    }

    /// <summary>Lists the configurations again, after one is added, copied, removed or renamed.</summary>
    private void List()
    {
        object? keep = list.SelectedItem;
        list.ItemsSource = ListedConfiguration.Ordered(generated, launches, mine, e => e.Configuration);
        list.SelectedItem = keep;
    }

    /// <summary>Changes the chosen configuration as a field says, unless the fields are only showing it.</summary>
    private void Edit(Func<RunConfiguration, RunConfiguration> change, bool reshow = false)
    {
        if (showing || list.SelectedItem is not Entry row)
        {
            return;
        }
        RunConfiguration after = change(row.Configuration);
        // A change of nothing (a field typed back as it was) is none.
        if (ReferenceEquals(after, row.Configuration) || ConfigurationEdit.Same(after, row.Configuration))
        {
            return;
        }
        if (!after.Generated)
        {
            after = RunConfigurations.Told(after, projects);
        }
        bool renamed = after.Name != row.Configuration.Name;
        bool wasChanged = row.IsChanged;
        bool saysOtherwise = Listed(after).Beside?.English != Listed(row.Configuration).Beside?.English;
        row.Configuration = after;
        written = null;
        if (renamed)
        {
            Renamed(row);
        }
        if (renamed || row.IsChanged != wasChanged)
        {
            // A rename, or a change from the source, shows in the list as it is typed; the fields hold what they show already.
            showing = true;
            try
            {
                List();
            }
            finally
            {
                showing = false;
            }
        }
        if (saysOtherwise)
        {
            ReusedRows.ShowAgain(list);
        }
        if (reshow)
        {
            ShowChosen();
            return;
        }
        if (saysOtherwise && !after.IsMultiple)
        {
            ShowNoteOn(after);
        }
        ShowChanges(row);
    }

    /// <summary>Those that run a configuration before or after themselves name it as it is called now: once no other has the name
    /// it is typed to, which may be another's on the way.</summary>
    private void Renamed(Entry renamed)
    {
        string name = renamed.Configuration.Name;
        if (name.Length == 0 || Entries.Any(e => e != renamed && (RunSteps.Same(e.Configuration.Name, name) || RunSteps.Same(e.NamedAs, name))))
        {
            return;
        }
        List<string> Now(List<string> names) => [.. names.Select(n => RunSteps.Same(n, renamed.NamedAs) ? name : n)];
        foreach (Entry each in Entries.Where(e => e.Configuration.HasSteps && e.Configuration.Before.Concat(e.Configuration.After).Any(n => RunSteps.Same(n, renamed.NamedAs))))
        {
            each.Configuration = each.Configuration with { Before = Now(each.Configuration.Before), After = Now(each.Configuration.After) };
        }
        renamed.NamedAs = name;
    }

    /// <summary>A launch profile chosen fills the fields with its values; none keeps them.</summary>
    private RunConfiguration FromProfile(RunConfiguration current)
    {
        if (ProfileBox.SelectedIndex <= 0 || Project(current) is not { } project
            || LaunchProfile.Read(project).FirstOrDefault(p => p.Name == ProfileBox.SelectedItem as string) is not { } profile)
        {
            return current with { LaunchProfile = string.Empty };
        }
        return RunConfiguration.From(project, profile) with
        {
            Name = current.Name,
            Framework = current.Framework,
            BuildBeforeLaunch = current.BuildBeforeLaunch,
            Console = current.Console,
            LinkedAppHosts = profile.RunsInContainer ? [] : current.LinkedAppHosts,
            ServiceActions = new Dictionary<string, ServiceStart>(current.ServiceActions),
            ServiceProjects = new Dictionary<string, string>(current.ServiceProjects),
            Unsupported = null,
        };
    }

    /// <summary>The build configurations a configuration may name, the folder's choice first; one it names that the folder
    /// no longer offers is listed after them, so the dialog shows what it builds as.</summary>
    private void ShowBuildConfigurations(RunConfiguration shown)
    {
        List<ComboBoxItem> items = [new() { [ShownWords.ContentProperty] = folderBuild is { } folder ? LaunchWords.FolderBuild(folder.Shown(buildConfigurations)) : LaunchWords.FolderBuildUnsaid }];
        items.AddRange(buildConfigurations.Select(offered => new ComboBoxItem { Content = offered.Shown(buildConfigurations), Tag = offered.Key }));
        int chosen = shown.BuildConfiguration.Length == 0 ? 0
            : buildConfigurations.ToList().FindIndex(offered => BuildConfiguration.Of(shown.BuildConfiguration) is { } named && offered.Is(named)) + 1;
        if (chosen == 0 && shown.BuildConfiguration.Length > 0)
        {
            items.Add(new ComboBoxItem { [ShownWords.ContentProperty] = LaunchWords.BuildNotOffered(shown.BuildConfiguration), Tag = shown.BuildConfiguration });
            chosen = items.Count - 1;
        }
        BuildConfigurationBox.ItemsSource = items;
        BuildConfigurationBox.SelectedIndex = chosen;
    }

    /// <summary>Shows the chosen configuration in the fields, a generated one's name, project and launch profile read-only.</summary>
    private void ShowChosen()
    {
        RunConfiguration? shown = Chosen;
        form.IsVisible = shown is not null;
        nothing.IsVisible = shown is null;
        CopyButton.IsEnabled = shown is not null;
        RemoveButton.IsEnabled = shown is { Generated: false };
        if (shown is null)
        {
            return;
        }
        showing = true;
        try
        {
            ProjectModel? project = Project(shown);
            TypedText.Set(NameBox, shown.Name);
            IReadOnlyList<string> files = shown.IsContainer ? [] : singleFileAppHosts;
            bool singleFile = files.Contains(shown.Project);
            object[] choices = [.. listed, .. files];
            ProjectBox.ItemsSource = project is null && !singleFile && shown.Project.Length > 0
                ? (object[])[.. choices, shown.WebSite ? Words.Verbatim(Shown(shown.Project)) : LaunchWords.NotLoaded(Path.GetFileName(shown.Project))] : choices;
            ProjectBox.SelectedIndex = project is not null ? IndexOf(project) : singleFile ? listed.Count + files.ToList().IndexOf(shown.Project)
                : shown.Project.Length > 0 ? choices.Length : -1;
            linkedAppHosts.Children.Clear();
            IEnumerable<(string Path, Words Name)> appHosts = ListedProject.Of(projects.Where(p => p.IsAspireHost)).Select(p => (p.Path, p.Named))
                .Concat(singleFileAppHosts.Select(path => (path, Words.Verbatim(Path.GetFileNameWithoutExtension(path)))));
            foreach ((string path, Words name) in appHosts.Where(p => !Core.PathNames.Same(p.Path, shown.Project)))
            {
                CheckBox box = new()
                {
                    [ShownWords.ContentProperty] = name,
                    Tag = path,
                    IsChecked = shown.LinkedAppHosts.Any(linked => Core.PathNames.Same(linked, path)),
                };
                box.IsCheckedChanged += (_, _) => Edit(c => c with
                {
                    LinkedAppHosts = [.. LinkedAppHostBoxes.Where(b => b.IsChecked == true).Select(b => (string)b.Tag!)],
                });
                linkedAppHosts.Children.Add(box);
            }
            if (linkedAppHosts.Children.Count == 0)
            {
                linkedAppHosts.Children.Add(new TextBlock { [ShownWords.TextProperty] = LaunchWords.NoOtherAppHosts, Classes = { StyleClasses.Muted } });
            }
            // One the configuration names stays listed where it cannot run, which the note says.
            IReadOnlyList<string> frameworks = project is null ? [] : [.. project.TargetFrameworks.Where(f => f == shown.Framework || project.RunFrameworks.Contains(f))];
            FrameworkBox.ItemsSource = (object[])[.. DropDown.Choices([project?.RunFramework is { } runs ? LaunchWords.DefaultFramework(runs) : LaunchWords.FrameworkDefault]), .. frameworks];
            FrameworkBox.SelectedIndex = shown.Framework.Length == 0 ? 0 : Math.Max(0, frameworks.ToList().IndexOf(shown.Framework) + 1);
            ShowBuildConfigurations(shown);
            IReadOnlyList<LaunchProfile> profiles = project is null ? [] : LaunchProfile.Read(project);
            refusedProfiles = profiles.Where(p => p.Unsupported is not null).DistinctBy(p => p.Name).ToDictionary(p => p.Name, p => p.Unsupported!);
            ProfileBox.ItemsSource = (object[])[LaunchWords.LaunchProfileNone, .. profiles.Select(p => p.Name)];
            ProfileBox.SelectedIndex = Math.Max(0, profiles.ToList().FindIndex(p => p.Name == shown.LaunchProfile) + 1);
            bool godot = !shown.IsContainer && project?.GodotFolder is not null;
            // An ASP.NET app of .NET Framework, which IIS Express serves from its own folder.
            bool served = shown.WebSite || (!shown.IsContainer && project?.IsWebApplication == true);
            GodotBox.SelectedIndex = shown.GodotEditor ? 1 : shown.GodotInEditor ? 2 : shown.GodotInPane ? 3 : 0;
            SceneBox.SelectedIndex = shown.GodotScene == RunConfiguration.CurrentScene ? 1 : 0;
            CopiesBox.Value = shown.GodotCopies;
            TypedText.Set(CopyArgumentsBox, string.Join(Environment.NewLine, shown.CopyArguments));
            ShownWords.Set(ProgramBox, TextBox.PlaceholderTextProperty, godot ? GodotProgram(project?.IsScriptGame == true) : served ? LaunchWords.ServedProgramPlaceholder : LaunchWords.OwnProgramPlaceholder);
            ShownWords.Set(ArgumentsBox, TextBox.PlaceholderTextProperty,
                godot ? LaunchWords.GodotArgumentsPlaceholder : served ? LaunchWords.ServedArgumentsPlaceholder : shown.IsShell ? LaunchWords.ShellArgumentsPlaceholder : shown.IsScript ? LaunchWords.ScriptConfigurationArgumentsPlaceholder : LaunchWords.OwnArgumentsPlaceholder);
            ShownWords.Set(ScriptText, TextBlock.TextProperty, shown.IsScript ? LaunchWords.ScriptIn(shown.Script, Shown(Path.GetDirectoryName(shown.Project) ?? shown.Project)) : null);
            ShownWords.Set(WorkingDirectoryBox, TextBox.PlaceholderTextProperty, godot ? LaunchWords.GodotWorkingDirectoryPlaceholder : shown.IsShell ? LaunchWords.ShellDirectoryPlaceholder : LaunchWords.OwnWorkingDirectoryPlaceholder);
            TypedText.Set(ProgramBox, shown.Program);
            TypedText.Set(ArgumentsBox, shown.Arguments);
            TypedText.Set(WorkingDirectoryBox, shown.WorkingDirectory);
            ShellRunsBox.SelectedIndex = shown.TypedInPlace ? 1 : 0;
            TypedText.Set(ScriptFileBox, Shown(shown.ScriptFile));
            TypedText.Set(CommandsBox, shown.Commands);
            Words system = Words.Verbatim(Path.GetFileName(ShellScripts.DefaultShell));
            ShownWords.Set(ShellBox, ComboBox.PlaceholderTextProperty, shown.TypedInPlace ? system : LaunchWords.ShellOfScript(system));
            ShellBox.Text = shown.Shell;
            if (shown.IsShell)
            {
                IdeErrors.Observe(OfferShellsAsync());
            }
            BuildBox.IsChecked = shown.BuildBeforeLaunch;
            ConsoleBox.IsChecked = shown.Console == ConsoleKind.Terminal;
            BrowserBox.IsChecked = shown.LaunchBrowser;
            TypedText.Set(BrowserUrlBox, shown.BrowserUrl);
            TypedText.Set(BrowserLineBox, shown.Browser);
            ShownWords.Set(KindText, TextBlock.TextProperty, project?.IsScriptGame == true ? LaunchWords.ScriptGameKind : godot ? LaunchWords.GodotProjectKind : shown.WebSite ? LaunchWords.WebSiteKind : KindName(shown.Kind));
            TypedText.Set(ComposeFilesBox, string.Join("; ", shown.ComposeFiles.Select(Shown)));
            TypedText.Set(EnvFilesBox, string.Join("; ", shown.EnvFiles.Select(Shown)));
            TypedText.Set(ProfilesBox, string.Join(", ", shown.Profiles));
            TypedText.Set(LaunchServiceBox, shown.LaunchService);
            ModeBox.SelectedIndex = shown.Mode == ContainerMode.Images ? 1 : 0;
            KeepBackingBox.IsChecked = shown.KeepBackingServices;
            TelemetryBox.IsChecked = shown.Telemetry;
            SharedBox.IsChecked = shown.Shared;
            if (shown.IsMultiple)
            {
                StartsTable.Set(shown.Starts, [.. projects.Where(p => p.GodotFolder is null && LaunchProfile.Runs(p) && !p.IsAspireHost)], p => [.. LaunchProfile.Read(p).Select(l => l.Name)], Shown, Full,
                    part => RunsFile.NameOf(part, manifest => Packages.FirstOrDefault(p => Core.PathNames.Same(p.Manifest, manifest))?.Name));
            }
            TypedText.Set(DockerfileBox, Shown(shown.Dockerfile));
            TypedText.Set(ContextBox, Shown(shown.Context));
            TypedText.Set(BuildArgumentsBox, shown.BuildArguments);
            TypedText.Set(RunArgumentsBox, shown.RunArguments);
            foreach ((Control row, RunKind[] kinds) in pages)
            {
                row.IsVisible = kinds.Contains(shown.Kind);
            }
            shellRows[0].IsVisible &= !shown.TypedInPlace;
            shellRows[1].IsVisible &= shown.TypedInPlace;
            linkedRow.IsVisible = !shown.IsContainer && shown.Aspire;
            aspireRow.IsVisible = !shown.IsContainer && shown.Aspire;
            // An AppHost's run has a dashboard of its own, and a Godot game sends no OpenTelemetry.
            telemetryRow.IsVisible &= shown.IsContainer || !shown.Aspire && !godot;
            ShownWords.Set(TelemetryBox, ToolTip.TipProperty, TelemetryTip(shown.IsContainer));
            godotRow.IsVisible = godot;
            sceneRow.IsVisible = godot && !shown.GodotEditor;
            foreach (Control row in launchRows)
            {
                row.IsVisible &= !(godot && shown.GodotInEditor);
            }
            // Godot's editor plays as many instances as its own Run Multiple Instances says.
            copyRows[0].IsVisible = godot && !shown.GodotEditor && !shown.GodotInEditor;
            copyRows[1].IsVisible = godot && !shown.GodotEditor && !shown.GodotInEditor && shown.GodotCopies > 1;
            foreach (Control browser in godot ? browserRows : [])
            {
                browser.IsVisible = false;
            }
            launchRows[2].IsVisible &= !(served && shown.Program.Length == 0);
            foreach (Control built in project?.IsScriptGame == true || shown.WebSite ? [.. builtRows, buildConfigurationRow] : (Control[])[])
            {
                built.IsVisible = false;
            }
            BeforeSteps.Set(shown.Before);
            AfterSteps.Set(shown.After);
            variables.Set(shown.Environment);
            if (shown.IsMultiple)
            {
                ShowNote(shown);
            }
            else
            {
                ShowNoteOn(shown);
            }
            // What makes a generated one the one it is, its link to its source, changes only in a copy.
            Words link = LaunchWords.SourceLink(SourceName(shown));
            foreach (Control identity in (Control[])[NameBox, ProjectBox, ProfileBox])
            {
                ToolButtons.Grey(identity, shown.Generated ? link : null);
            }
            // Whether it opens Godot's editor is that link too; how a generated one's game starts is the person's.
            ToolButtons.Grey(GodotBox, shown.Generated && shown.GodotEditor ? link : null);
            ToolButtons.Grey(godotStartItems[1], shown.Generated ? link : null);
        }
        finally
        {
            showing = false;
        }
        ShowChanges(list.SelectedItem as Entry);
        ShowServices();
        ShowAspireServices();
    }

    private void ShowNoteOn(RunConfiguration shown)
    {
        Words? said = NoteOn(shown, Project(shown), Listed(shown).WhyNot);
        ShownWords.Set(note, TextBlock.TextProperty, said);
        note.IsVisible = said is not null;
    }

    /// <summary>The project's launch profiles that cannot run here, by their names, each with why.</summary>
    private Dictionary<string, Words> refusedProfiles = [];

    /// <summary>A launch profile's row: its name, and for one that cannot run here that name greyed as the toolbar's list
    /// greys its configuration, why beside it and in its tip; it can still be chosen.</summary>
    private Control ProfileRow()
    {
        TextBlock name = new() { VerticalAlignment = VerticalAlignment.Center };
        TextBlock why = ListRow.BesideText();
        ShrinkingRow line = new() { Children = { name, why } };
        return line.Showing<object>(profile =>
        {
            Words? refused = profile is string named ? refusedProfiles.GetValueOrDefault(named) : null;
            ShownWords.Set(name, TextBlock.TextProperty, profile as Words ?? Words.Verbatim((string)profile));
            name.Classes.Set(StyleClasses.Muted, refused is not null);
            why.IsVisible = refused is not null;
            ShownWords.Set(why, TextBlock.TextProperty, refused);
            ShownWords.Set(line, ToolTip.TipProperty, refused is null ? null : LaunchWords.CannotRunHere((string)profile, refused));
        });
    }

    /// <summary>What the fields cannot say: where a generated one comes from and how a change to it is kept, why it runs in
    /// the terminal where that is its project's own default, why one cannot run here, and which targets are left out as
    /// they run only on Windows.</summary>
    private static Words? NoteOn(RunConfiguration shown, ProjectModel? project, Words? whyNot)
    {
        string name = project?.Name ?? Path.GetFileNameWithoutExtension(shown.Project);
        List<Words> sentences = [];
        if (shown.Generated)
        {
            Words origin = shown.Origin is { } container ? container
                : shown.LaunchProfile.Length > 0 ? LaunchWords.FromLaunchProfile(shown.LaunchProfile, name, LaunchProfile.SettingsShown(shown.Project))
                : project?.GodotFolder is not null ? project.IsScriptGame ? LaunchWords.OfScriptsAlone(GodotOrigin(shown, name)) : GodotOrigin(shown, name)
                : shown.WebSite || project?.IsWebApplication == true ? LaunchWords.ForServedApp(name)
                : LaunchWords.ForExecutable(name);
            sentences.Add(LaunchWords.KeptOverSource(origin, SourceName(shown)));
        }
        if (shown.GodotEditor && project?.GodotFolder is not null)
        {
            sentences.Add(LaunchWords.HotReloadSentence(GodotLaunch.EditorReloads));
        }
        if (shown is { Generated: true, Console: ConsoleKind.Terminal, DrawsWith: { } package })
        {
            sentences.Add(LaunchWords.RunsInTerminal(name, package));
        }
        if (whyNot is { } why)
        {
            sentences.Add(LaunchWords.CannotRunHereSentence(why));
        }
        else if (shown.WithoutProfile is { } without)
        {
            sentences.Add(LaunchWords.RunsWithoutProfileSentence(without));
        }
        else if (project is not null && shown.Program.Length == 0 && project.TargetFrameworks.Except(project.RunFrameworks).ToList() is { Count: > 0 } leftOut)
        {
            sentences.Add(LaunchWords.NetFrameworkLeftOut(Plural.Listed(Words.Names(leftOut))));
        }
        return sentences.Count == 0 ? null : sentences.Aggregate(LaunchWords.Sentences);
    }

    /// <summary>Where a generated configuration of a Godot project comes from: its editor or its game.</summary>
    private static Words GodotOrigin(RunConfiguration shown, string name) => shown.GodotEditor ? LaunchWords.ForGodotEditor(name) : LaunchWords.ForGodotGame(name);

    /// <summary>What a generated configuration is made from, as its words choose by it (a resource's select): its launch
    /// profile, a Docker Compose project, a compose file, a Dockerfile, a package.json, or its project.</summary>
    private static string SourceName(RunConfiguration generated) => generated switch
    {
        { LaunchProfile.Length: > 0 } => LaunchProfileSource,
        { Kind: RunKind.Compose } when Containers.ContainerConfigurations.IsComposeProject(generated.Project) => "composeProject",
        { Kind: RunKind.Compose } => "composeFile",
        { Kind: RunKind.Dockerfile } => "dockerfile",
        { Kind: RunKind.Script } => "packageJson",
        _ => "project",
    };

    private const string LaunchProfileSource = "launchProfile";

    /// <summary>Marks the rows whose fields a generated configuration has changed from its source and says which, with
    /// Reset and (made from a project's launch profile) Write to Launch Profile; nothing for one unchanged or the person's own.</summary>
    private void ShowChanges(Entry? row)
    {
        HashSet<string> changed = row?.Source is { } source ? [.. ConfigurationEdit.Changed(source, row.Configuration)] : [];
        string from = row?.Source is { } made ? SourceName(made) : string.Empty;
        foreach ((TextBlock label, _, string[] fields) in marks)
        {
            bool marked = fields.Any(changed.Contains);
            label.Classes.Set(StyleClasses.Changed, marked);
            ShownWords.Set(label, ToolTip.TipProperty, marked ? LaunchWords.ChangedFromSourceTip(from) : null);
        }
        changes.IsVisible = changed.Count > 0 || written is not null;
        ShownWords.Set(changesText, TextBlock.TextProperty, written ?? (Titles(changed) is { } titles ? LaunchWords.ChangedFromSource(from, titles) : null));
        ShownWords.Set(ResetButton, ContentControl.ContentProperty, LaunchWords.ResetTo(from));
        ResetButton.IsVisible = changed.Count > 0;
        // A Docker Compose project's own profiles are left as its project file and compose files are: they hold no project's.
        WriteButton.IsVisible = changed.Count > 0 && WriteToProfile is not null && row!.Configuration is { LaunchProfile.Length: > 0, Kind: not RunKind.Compose };
        if (WriteButton.IsVisible)
        {
            bool writable = Project(row!.Configuration) is { } project
                && LaunchProfile.Read(project).FirstOrDefault(p => p.Name == row.Configuration.LaunchProfile) is { } profile
                && LaunchSettingsEdits.For(project, profile, row.Source!, row.Configuration).Count > 0;
            ToolButtons.Grey(WriteButton, writable ? null : LaunchWords.NoPlaceForChanges(LaunchProfile.SettingsName(row.Configuration.Project)), LaunchWords.WriteToProfileTip);
        }

        ShowSaveAs();
    }

    private int IndexOf(ProjectModel project)
    {
        for (int i = 0; i < listed.Count; i++)
        {
            if (listed[i].Path == project.Path)
            {
                return i;
            }
        }
        return -1;
    }

    private ProjectModel? Project(RunConfiguration configuration) =>
        projects.FirstOrDefault(p => Core.PathNames.Same(p.Path, configuration.Project));

    /// <summary>A list row for whichever configuration the list hands its container: it as every list shows it
    /// (<see cref="ListedConfiguration"/>), greyed when it cannot run here (why in its tip), marked as a changed field's row
    /// is when it is a generated one changed from its source, and for a generated one where it came from, muted beside it,
    /// for the person's own what stands beside it in every list; that gives way first, then the name, each to an ellipsis.</summary>
    private Control RowView()
    {
        TextBlock name = new() { VerticalAlignment = VerticalAlignment.Center };
        TextBlock from = ListRow.BesideText();
        ShrinkingRow line = new() { Children = { name, from } };
        return line.Showing<Entry>(entry =>
        {
            RunConfiguration row = entry.Configuration;
            ListedConfiguration now = Listed(row);
            ShownWords.Set(name, TextBlock.TextProperty, now.Shown);
            bool changed = now.WhyNot is null && entry.IsChanged;
            name.Classes.Set(StyleClasses.Muted, now.WhyNot is not null);
            name.Classes.Set(StyleClasses.Changed, changed);
            ShownWords.Set(line, ToolTip.TipProperty, now.Tip is { } tip ? tip : changed ? LaunchWords.ChangedRowTip(row.Name, SourceName(row)) : null);
            from.IsVisible = row.Generated || row.IsMultiple || now.Beside is not null;
            ShownWords.Set(from, TextBlock.TextProperty, row.IsMultiple ? KeptIn(row) switch
            {
                null => LaunchWords.KeptYours,
                { } file when file.EndsWith(SolutionLaunch.UserExtension, StringComparison.Ordinal) => Words.Verbatim(SolutionLaunch.UserExtension),
                { } file when file.EndsWith(SolutionLaunch.Extension, StringComparison.Ordinal) => Words.Verbatim(SolutionLaunch.Extension),
                { } file => Words.Verbatim(file),
            } : !row.Generated ? now.Beside : row.Kind switch
            {
                RunKind.Project when row.Aspire => Words.Verbatim("Aspire"),
                RunKind.Compose when Containers.ContainerConfigurations.IsComposeProject(row.Project) => Words.Verbatim(row.LaunchProfile.Length > 0 ? LaunchProfile.SettingsFile : ".dcproj"),
                RunKind.Compose => LaunchWords.FromComposeFile,
                RunKind.Dockerfile when row.LaunchProfile.Length == 0 => Words.Verbatim("Dockerfile"),
                RunKind.SdkContainer when row.LaunchProfile.Length == 0 => LaunchWords.FromSdkContainer,
                _ => row.LaunchProfile.Length > 0 ? Words.Verbatim(LaunchProfile.SettingsFile) : LaunchWords.FromProject,
            });
        });
    }

    /// <summary>A configuration as the list holds it: the same row while its values change; a generated one's with the
    /// configuration its source makes, which its fields are told apart from.</summary>
    private sealed class Entry(RunConfiguration configuration, RunConfiguration? source = null)
    {
        public RunConfiguration Configuration { get; set; } = configuration;

        public RunConfiguration? Source { get; set; } = source;

        /// <summary>The name those that run it before or after themselves call it by, its own but while another has that.</summary>
        public string NamedAs { get; set; } = configuration.Name;

        /// <summary>Whether it is a generated one changed from its source.</summary>
        public bool IsChanged => Source is not null && ConfigurationEdit.Between(Source, Configuration) is not null;
    }

    /// <summary>A form's row: its label and the field; given the fields it shows, it is marked (its label, or for a box with
    /// no label <paramref name="marked"/>, its own words) when a generated configuration has one changed.</summary>
    private Control Row(Words? label, Control editor, bool top = false, TextBlock? marked = null, string[]? fields = null)
    {
        Grid row = FormRows.Of(label, editor, out TextBlock name, top);
        editor.HorizontalAlignment = editor is TextBox or BrowseRow or StackPanel or ComposeServicesTable or RunPartsTable ? HorizontalAlignment.Stretch : HorizontalAlignment.Left;
        if (fields is not null)
        {
            TextBlock shown = marked ?? name;
            marks.Add((shown, ShownWords.Of(shown, TextBlock.TextProperty) ?? label ?? Words.Verbatim(string.Empty), fields));
        }
        return row;
    }

    /// <summary>What the program box says left empty for a Godot project's: the Godot it runs on, or why there is none; for one
    /// of GDScript alone (<paramref name="scripts"/>) any Godot 4 will do.</summary>
    private Words GodotProgram(bool scripts) => GodotLaunch.Found(GodotSetting) switch
    {
        null => LaunchWords.GodotNotFoundProgram(GodotLaunch.NoGodot),
        { } found when (scripts ? found.WhyNotScripts : found.WhyNot) is { } why => LaunchWords.GodotCannotRunIt(found.Executable, why),
        { } found => LaunchWords.GodotProgramFound(found.Version is { } version ? LaunchWords.GodotVersion(version) : Words.Verbatim("Godot"),
            found.Sharp is null ? "false" : "true", found.Executable),
    };

    private static TextBox Field(Words? placeholder = null) => new() { [ShownWords.PlaceholderTextProperty] = placeholder };

    private static PathIcon Glyph(string key)
    {
        PathIcon icon = new();
        icon.Bind(PathIcon.DataProperty, icon.GetResourceObservable(key));
        return icon;
    }
}
