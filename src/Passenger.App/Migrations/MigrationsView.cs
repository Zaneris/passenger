using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Workspace;

namespace Passenger.App.Migrations;

/// <summary>The Migrations window: the project, startup project, environment (one typed taken too) and context chosen
/// across its top, with the database they lead to and what makes the context, its commands down its side, what keeps
/// dotnet ef from working and what to know before the database changes, each with its fixes as buttons, then the context's
/// migrations, oldest first, each with what it may lose and whether the database has it. A view of <see cref="MigrationsController"/>,
/// which it asks to choose and fix, built as the window is first shown over what the controller found meanwhile; its
/// buttons and row menu ask for the window's actions.</summary>
public sealed class MigrationsView : DockPanel
{
    private readonly MigrationsController controller;
    private readonly ComboBox projects;
    private readonly ComboBox startups;
    private readonly ComboBox environments;
    private readonly ComboBox contexts;
    private readonly StackPanel gaps;
    private readonly ListBox list;
    private readonly EmptyState placeholder;
    private readonly MigrationSqlPane sql = new();

    /// <summary>What one provider's set lacks that another has, a quiet line for each under the list.</summary>
    private readonly StackPanel apart = new() { [DockProperty] = Dock.Bottom, Name = "MigrationsApart", Margin = new Thickness(Gaps.Normal, Gaps.Tight), Spacing = Gaps.Hair };
    private IReadOnlyList<Words> shownApart = [];

    /// <summary>The database Update Database changes, in sight wherever a context is listed.</summary>
    private readonly TextBlock opened;
    private readonly Border production = Tags.Said(Database.DatabaseWords.ProductionTag, TokenKeys.Error);
    private readonly Border readOnly = Tags.Said(Database.DatabaseWords.ReadOnlyTag);
    private readonly Button maker;
    private readonly ShrinkingRow leads;

    /// <summary>Where the last command reached the database, when a compose run or an AppHost gave it.</summary>
    private readonly TextBlock against;
    private readonly Button update;

    /// <summary>What a command last told of a migration, once the list chose it.</summary>
    private MigrationTold? shownLast;
    private bool showing;

    /// <summary>The rows the list shows, the groups' headings among them.</summary>
    private IReadOnlyList<object> shownRows = [];

    /// <summary>The gaps the rows show, each its words, weight and fixes, so a change that leaves them as they are keeps the
    /// rows and the buttons a person may be pressing.</summary>
    private IReadOnlyList<(Words Said, bool Blocks, string Fixes)> shownGaps = [];

    public MigrationsView(MigrationsController controller)
    {
        this.controller = controller;
        projects = Chooser("MigrationsProject", MigrationsWords.ProjectTip, item => controller.Projects.Count > 1 && item is ListedProject { Project: { } project } ? MigrationsController.ProviderOf(project) : null);
        startups = Chooser("MigrationsStartup", MigrationsWords.StartupTip);
        environments = Chooser("MigrationsEnvironment", MigrationsWords.EnvironmentTip, item => (item as EfEnvironment)?.Note);
        environments.IsEditable = true;
        contexts = Chooser("MigrationsContext", MigrationsWords.ContextTip);
        projects.SelectionChanged += (_, _) =>
        {
            if (!showing && projects.SelectedItem is ListedProject { Project: { } chosen })
            {
                controller.ChooseProject(chosen.Path);
            }
        };
        startups.SelectionChanged += (_, _) =>
        {
            if (!showing && startups.SelectedItem is ListedProject { Project: { } chosen })
            {
                controller.ChooseStartup(chosen.Path);
            }
        };
        // Taken as the list closes on a choice, or as Enter or leaving the field takes what is typed; Escape puts it back.
        environments.DropDownOpened += (_, _) => controller.ReadEnvironments();
        environments.DropDownClosed += (_, _) => Take();
        environments.LostFocus += (_, _) =>
        {
            if (!environments.IsDropDownOpen)
            {
                Take();
            }
        };
        environments.KeyDown += (_, e) =>
        {
            if (e.KeyModifiers != Avalonia.Input.KeyModifiers.None || environments.IsDropDownOpen)
            {
                return;
            }
            if (e.Key == Avalonia.Input.Key.Enter)
            {
                Take();
                e.Handled = true;
            }
            else if (e.Key == Avalonia.Input.Key.Escape && environments.Text != controller.Environment?.Name)
            {
                ShowEnvironment();
                e.Handled = true;
            }
        };
        contexts.SelectionChanged += (_, _) =>
        {
            if (!showing && contexts.SelectedItem is EfContext chosen)
            {
                controller.ChooseContext(chosen.Name);
                ActionRequested?.Invoke(this, AppActions.MigrationsRefresh);
            }
        };
        against = MutedText.Of(string.Empty);
        against.Name = "MigrationsRun";
        opened = new TextBlock { Name = "MigrationsDatabase", Classes = { StyleClasses.Strong }, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        maker = new Button { Name = "MigrationsFactory", Classes = { StyleClasses.Link }, VerticalAlignment = VerticalAlignment.Center };
        maker.Click += (_, _) => IdeErrors.Observe(controller.FixAsync(new EfFix(EfFixKind.OpenFactory, MigrationsWords.DatabaseLabel)));
        TextBlock label = new() { [ShownWords.TextProperty] = MigrationsWords.DatabaseLabel, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetLabeledBy(opened, label);
        leads = new ShrinkingRow { Children = { label, opened, production, readOnly, maker } };
        // As high as the choosers, so it stands as far below them as they do from the bar where it wraps under them.
        leads.Bind(MinHeightProperty, leads.GetResourceObservable(TokenKeys.ControlHeight));
        foreach (Control after in (Control[])[opened, production, readOnly, maker])
        {
            after.Margin = new Thickness(Gaps.Small, 0, 0, 0);
        }
        WrapPanel top = new()
        {
            Margin = new Thickness(Gaps.Normal, Gaps.Hair),
            ItemSpacing = Gaps.Wide,
            LineSpacing = Gaps.Hair,
            Children =
            {
                ToolDropDown.Labelled(MigrationsWords.ProjectLabel, projects), ToolDropDown.Labelled(MigrationsWords.StartupLabel, startups),
                ToolDropDown.Labelled(MigrationsWords.EnvironmentLabel, environments), ToolDropDown.Labelled(MigrationsWords.ContextLabel, contexts), leads, against,
            },
        };
        Border topBar = ToolBars.Top(top);

        Add = ToolButtons.Of(AppActions.AddMigration, IconKeys.Add, ActionTitles.AddMigration, Request);
        update = ToolButtons.Of(AppActions.UpdateDatabase, IconKeys.Update, ActionTitles.UpdateDatabase, Request);
        Border leftBar = ToolBars.Side(
            ToolButtons.Of(AppActions.MigrationsRefresh, IconKeys.Rerun, ActionTitles.MigrationsRefresh, Request),
            Add,
            update,
            ToolButtons.Of(AppActions.RemoveLastMigration, IconKeys.Clear, ActionTitles.RemoveLastMigration, Request),
            ToolBars.Gap(),
            ToolButtons.Of(AppActions.ScriptMigrations, IconKeys.DocumentText, ActionTitles.ScriptMigrations, Request),
            ToolButtons.Of(AppActions.BundleMigrations, IconKeys.Package, ActionTitles.BundleMigrations, Request),
            ToolBars.Gap(),
            ToolButtons.Of(AppActions.MigrationsDatabase, IconKeys.Database, ActionTitles.MigrationsDatabase, Request));

        gaps = new StackPanel { [DockProperty] = Dock.Top, Name = "MigrationsGaps", Spacing = Gaps.Tight, Margin = new Thickness(Gaps.Normal, Gaps.Small, Gaps.Normal, 0) };
        list = new ListBox { Name = "MigrationsList", Classes = { StyleClasses.Tree } };
        ReusedRows.Use(list, Row);
        ListRow.Headings(list, item => item is MigrationHeading);
        ListKeys.Act(list, new ListActs { Open = OpenChosen, Copied = row => (row as MigrationRow)?.Id, CopyTitle = MigrationsWords.CopyId });
        list.SelectionChanged += (_, _) =>
        {
            if (!showing)
            {
                ShowSql();
            }
        };
        sql.ActionRequested += (_, action) => Request(action);
        ListMenus.Attach(list, () => list.SelectedItem is not MigrationRow chosen ? [] :
        [
            ListMenus.OnKey(ListMenus.Item(MigrationsWords.OpenMigration(chosen.Name), OpenChosen), ListKeys.OpenKey),
            ListMenus.Item(controller.UpdateToTitle(chosen), () => ActionRequested?.Invoke(this, AppActions.UpdateDatabaseTo), controller.WhyNotUpdateTo(chosen)),
            ListMenus.Item(ActionTitles.UpdateDatabase, () => ActionRequested?.Invoke(this, AppActions.UpdateDatabase)),
        ]);
        placeholder = new EmptyState();
        placeholder.ActionRequested += (_, action) => ActionRequested?.Invoke(this, action);
        Children.Add(leftBar);
        Children.Add(topBar);
        Children.Add(gaps);
        Children.Add(apart);
        Children.Add(new PaneSplit(new Panel { Children = { list, placeholder } }, sql, "3*,1,2*"));
        controller.Changed += (_, _) => Show();
        AttachedToVisualTree += (_, _) => ShowSql();
        Show();
    }

    /// <summary>Opens the startup project's, the environment's or the context's chooser, as a gap's Choose fix asks.</summary>
    public void OpenChooser(EfFixKind kind)
    {
        if (kind == EfFixKind.ChooseEnvironment)
        {
            OpenEnvironments();
            return;
        }
        (kind == EfFixKind.ChooseContext ? contexts : startups).IsDropDownOpen = true;
    }

    /// <summary>Opens the environment chooser with the keys in its field, where a name may be typed too.</summary>
    public void OpenEnvironments()
    {
        environments.Focus();
        environments.IsDropDownOpen = true;
    }

    /// <summary>A button or a menu item asked for one of the window's actions.</summary>
    public event EventHandler<string>? ActionRequested;

    private void Request(string action) => ActionRequested?.Invoke(this, action);

    /// <summary>Its button for Add Migration…, which the window greys as the action is.</summary>
    public Button Add { get; }

    /// <summary>The migration chosen in the list, which Update Database to Here updates to.</summary>
    public MigrationRow? Chosen => list.SelectedItem as MigrationRow;

    /// <summary>Chooses a migration in the list by its name or id, as a click would.</summary>
    public void Choose(string migration) =>
        list.SelectedItem = controller.Migrations.FirstOrDefault(m => m.Name == migration || m.Id == migration);

    /// <summary>The words of what keeps dotnet ef from working, as the window shows them, the last command's failure last.</summary>
    public IReadOnlyList<string> GapsShown => [.. gaps.Children.OfType<DockPanel>().Select(row => (row.Tag as Words)?.English ?? string.Empty)];

    /// <summary>A chooser's projects with the one chosen, given again only as they changed, so a list open meanwhile stays open.</summary>
    private static void List(ComboBox chooser, IReadOnlyList<ProjectModel> offered, ProjectModel? chosen)
    {
        IReadOnlyList<ListedProject> listed = ListedProject.Of(offered);
        if (chooser.ItemsSource is not IReadOnlyList<ListedProject> had || !had.SequenceEqual(listed))
        {
            chooser.ItemsSource = listed;
        }
        else
        {
            listed = had;
        }
        chooser.SelectedItem = listed.FirstOrDefault(p => p.Project == chosen);
    }

    private void Show()
    {
        showing = true;
        try
        {
            List(projects, controller.Projects, controller.Project);
            ToolButtons.Grey(projects, controller.Projects.Count > 1 ? null : MigrationsWords.ProjectAlone(Choices(controller.Projects.Count)), MigrationsWords.ProjectTip);
            List(startups, controller.Startups, controller.Startup);
            ToolButtons.Grey(startups, controller.Startups.Count > 1 ? null : MigrationsWords.StartupAlone(Choices(controller.Startups.Count)), MigrationsWords.StartupTip);
            ToolButtons.Grey(environments, controller.Startup is not null ? null : MigrationsWords.NoStartupProject, MigrationsWords.EnvironmentTip);
            // Left alone while it is typed into, which Enter or leaving the field takes.
            if (!environments.IsKeyboardFocusWithin || environments.IsDropDownOpen)
            {
                ShowEnvironment();
            }
            contexts.ItemsSource = controller.Contexts;
            contexts.SelectedItem = controller.Contexts.FirstOrDefault(c => c.Name == controller.Context);
            ToolButtons.Grey(contexts, controller.Contexts.Count > 1 ? null : MigrationsWords.ContextAlone(Choices(controller.Contexts.Count)), MigrationsWords.ContextTip);
            object? chosen = list.SelectedItem is MigrationRow was ? controller.Migrations.FirstOrDefault(m => m.Id == was.Id) : null;
            // Only where they changed: new rows take the keys from the one that has them.
            if (MigrationRange.Listed(controller.Migrations) is var rows && !rows.SequenceEqual(shownRows))
            {
                shownRows = rows;
                list.ItemsSource = rows;
            }
            // The one just added, or that an update stopped at, wherever the list stands.
            if (controller.Told is { } told && told != shownLast && controller.Migrations.FirstOrDefault(m => m.Id == told.Id) is { } last)
            {
                shownLast = told;
                chosen = last;
                UiThread.Post(() => list.ScrollIntoView(last));
            }
            list.SelectedItem = chosen;
        }
        finally
        {
            showing = false;
        }
        ShowSql();
        ShownWords.Set(against, TextBlock.TextProperty, controller.Database is { } database ? MigrationsWords.Against(database) : null);
        against.IsVisible = controller.Database is not null;
        ShowOpened();
        // The changes the app's own migrations lack, which another project's list says nothing of.
        IEnumerable<EfGap> pending = (controller.Elsewhere is null ? controller.Pending : []).Select(p => new EfGap(MigrationsWords.ModelChanged(p.Context),
            [new EfFix(EfFixKind.AddMigration, ActionTitles.AddMigration)], Blocks: false));
        List<EfGap> shown = [.. controller.Gaps.Concat(controller.Notices).Concat(pending).Concat(controller.Missing).DistinctBy(g => g.Said)];
        List<(Words Said, bool Blocks, string Fixes)> keys = [.. shown.Select(g => (g.Said, g.Blocks, string.Join('\n', g.Fixes.Select(f => $"{f.Kind} {f.Title.English}"))))];
        if (!keys.SequenceEqual(shownGaps))
        {
            shownGaps = keys;
            gaps.Children.Clear();
            foreach (EfGap gap in shown)
            {
                gaps.Children.Add(GapRow(gap));
            }
        }
        IReadOnlyList<Words> lacking = controller.Listed ? controller.SetsApart : [];
        if (!lacking.SequenceEqual(shownApart))
        {
            shownApart = lacking;
            apart.Children.Clear();
            apart.Children.AddRange(lacking.Select(said => MutedText.Wrapped(said)));
        }
        apart.IsVisible = lacking.Count > 0;
        Words? empty = controller.Projects.Count == 0 ? Refusals.NoEfCore
            : !controller.Listed ? controller.WhyConflictsWait ?? MigrationsWords.RefreshToList
            : controller.Migrations.Count == 0 ? MigrationsWords.NoneYet(controller.Context ?? controller.Project?.Name ?? string.Empty)
            : null;
        placeholder.Say(empty);
        placeholder.Offer(controller.Projects.Count > 0 && controller.Listed && controller.Migrations.Count == 0 ? AppActions.AddMigration : null, ActionTitles.AddMigration);
        placeholder.IsVisible = empty is not null;
    }

    /// <summary>The chosen migration's SQL, read once one is chosen in sight.</summary>
    private void ShowSql()
    {
        sql.Show(Chosen is { } chosen ? controller.SqlOf(chosen) : null);
        if (Chosen is not null && IsEffectivelyVisible)
        {
            controller.ReadSql();
        }
    }

    private void OpenChosen()
    {
        if (Chosen is { } chosen)
        {
            controller.Open(chosen);
        }
    }

    /// <summary>The database the choices lead to, how DB Deck holds it, and the factory that names it in the app's place;
    /// under Update Database's tip too, so it is known before the press.</summary>
    private void ShowOpened()
    {
        leads.IsVisible = controller.Listed && controller.Context is not null && controller.Elsewhere is null;
        Words named = controller.Opened?.Named ?? MigrationsWords.DatabaseUnknown;
        ShownWords.Set(opened, TextBlock.TextProperty, named);
        ShownWords.Set(opened, ToolTip.TipProperty, controller.Opened?.File is { } file ? Words.Verbatim(file) : named);
        production.IsVisible = controller.Mark == Database.DatabaseMark.Production;
        readOnly.IsVisible = controller.Mark == Database.DatabaseMark.ReadOnly;
        EfFactory? factory = controller.Factory;
        maker.IsVisible = factory is not null;
        ShownWords.Set(maker, ContentControl.ContentProperty, factory is null ? null : MigrationsWords.MadeBy(factory.Name));
        ActionTips.About(update, leads.IsVisible ? named : null);
    }

    /// <summary>The environment chooser as the controller stands: its offers, and the one dotnet ef runs in shown in its field.</summary>
    private void ShowEnvironment()
    {
        bool was = showing;
        showing = true;
        try
        {
            if (environments.ItemsSource is not IReadOnlyList<EfEnvironment> offered || !offered.SequenceEqual(controller.Environments))
            {
                environments.ItemsSource = controller.Environments;
            }
            environments.SelectedItem = controller.Environments.FirstOrDefault(e => e.Name == controller.Environment?.Name);
            environments.Text = controller.Environment?.Name ?? string.Empty;
        }
        finally
        {
            showing = was;
        }
    }

    /// <summary>The environment chosen or typed taken as the one dotnet ef runs in: a listed one by its own spelling, a name
    /// typed as typed; what names none put back, the status saying why.</summary>
    private void Take()
    {
        if (showing || controller.Startup is null)
        {
            return;
        }
        string typed = environments.Text?.Trim() ?? string.Empty;
        string name = environments.SelectedItem is EfEnvironment listed && listed.Name.Equals(typed, StringComparison.OrdinalIgnoreCase) ? listed.Name : typed;
        if (name.Length == 0 || name == controller.Environment?.Name || controller.ChooseEnvironment(name) is not null)
        {
            ShowEnvironment();
        }
    }

    private Control GapRow(EfGap gap)
    {
        PathIcon icon = new() { Width = 16, Height = 16, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, Gaps.Hair, Gaps.Small, 0) };
        icon.Bind(PathIcon.DataProperty, icon.GetResourceObservable(gap.Blocks ? IconKeys.Error : IconKeys.Problems));
        StackPanel fixes = new() { Orientation = Orientation.Horizontal, Spacing = Gaps.Small, Margin = new Thickness(0, Gaps.Tight, 0, 0) };
        foreach (EfFix fix in gap.Fixes)
        {
            Button button = new() { [ShownWords.ContentProperty] = fix.Title };
            button.Click += (_, _) => IdeErrors.Observe(controller.FixAsync(fix));
            fixes.Children.Add(button);
        }
        StackPanel words = new() { Children = { new WrappingWords { [ShownWords.TextProperty] = gap.Said } } };
        if (fixes.Children.Count > 0)
        {
            words.Children.Add(fixes);
        }
        DockPanel row = new() { Tag = gap.Said, Children = { icon, words } };
        SetDock(icon, Dock.Left);
        return row;
    }

    /// <summary>A group's heading, or a migration's row: its name, when it was made and what it does, and at the right what it
    /// may lose, and that the last update stopped at it.</summary>
    private static Control Row()
    {
        TextBlock heading = ListRow.Heading();
        TextBlock failed = ListRow.DetailText();
        failed.Classes.Set(StyleClasses.Muted, false);
        failed.Classes.Set(StyleClasses.Error, true);
        ShownWords.Set(failed, TextBlock.TextProperty, MigrationsWords.Broke);
        TextBlock name = new() { VerticalAlignment = VerticalAlignment.Center };
        TextBlock when = ListRow.BesideText();
        TextBlock does = ListRow.BesideText();
        Border loses = Tags.Said(MigrationsWords.MayLose, TokenKeys.Warning);
        ShrinkingRow line = new() { Height = ListRow.Height, Margin = ListRow.Inset, Children = { name, when, does, loses, failed } };
        ShrinkingRow.SetAtEnd(loses, true);
        ShrinkingRow.SetKeepsWidth(loses, true);
        ShrinkingRow.SetKeepsWidth(failed, true);
        return new Panel { Children = { heading, line } }.Showing<object>(item =>
        {
            heading.IsVisible = item is MigrationHeading;
            line.IsVisible = item is MigrationRow;
            ShownWords.Set(heading, TextBlock.TextProperty, (item as MigrationHeading)?.Said);
            if (item is not MigrationRow row)
            {
                return;
            }
            failed.IsVisible = row.Failed;
            ShownWords.Set(does, TextBlock.TextProperty, row.Does);
            loses.IsVisible = row is { Applied: not true, Loses: not null };
            ShownWords.Set(Tags.WordsOf(loses), TextBlock.TextProperty, row.Loses);
            name.Text = row.Name;
            ShownWords.Set(when, TextBlock.TextProperty, EfMigrationSet.MadeAt(row.Id) is { } made ? Moments.Words(made) : null);
        });
    }

    /// <summary>How many choices a greyed chooser holds, as its reason's words choose between none and the one chosen.</summary>
    private static string Choices(int count) => count == 0 ? "none" : "other";

    private static ComboBox Chooser(string name, Words tip, Func<object?, Words?>? noted = null)
    {
        ComboBox chooser = new ToolDropDown
        {
            Name = name,
            VerticalAlignment = VerticalAlignment.Center,
        };
        ReusedRows.Use(chooser, () =>
        {
            ProjectLabel shown = new();
            TextBlock note = ListRow.BesideText();
            ShrinkingRow row = new() { Children = { shown, note } };
            AutomationProperties.SetLabeledBy(row, shown);
            return row.Showing<object>(item =>
            {
                shown.Show(item switch { ListedProject project => project, EfContext context => context.Name, EfEnvironment environment => environment.Name, _ => (object)string.Empty });
                Words? beside = noted?.Invoke(item);
                ShownWords.Set(note, TextBlock.TextProperty, beside);
                note.IsVisible = beside is not null;
            });
        });
        ShownWords.Set(chooser, ToolTip.TipProperty, tip);
        return chooser;
    }
}
