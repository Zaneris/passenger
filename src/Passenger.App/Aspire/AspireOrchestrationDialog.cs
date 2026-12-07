using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Workspace;

namespace Passenger.App.Aspire;

/// <summary>Chooses the projects for one undoable orchestration change.</summary>
public sealed class AspireOrchestrationDialog : IdeWindow
{
    private readonly IReadOnlyList<CheckChoice> choices;

    public AspireOrchestrationDialog(string solutionName, IReadOnlyList<ProjectModel> projects)
    {
        FormRows.Scope(this);
        ShownWords.Set(this, TitleProperty, AspireWords.AddOrchestrationTitle);
        Width = DialogWidths.Form;
        Height = 480;
        MinWidth = 380;
        MinHeight = 340;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        choices = [.. projects.Where(p => p.Exists && p.IsRunnable && !p.IsAspireHost && Path.GetExtension(p.Path) == ".csproj")
            .OrderBy(p => p.Name, Collation.Shown)
            .Select(p => new CheckChoice(p.Name, string.Empty, false, p))];
        List<ProjectModel?> hosts = [null, .. projects.Where(p => p.Exists && p.IsAspireHost)];
        List<ProjectModel?> defaults = [null, .. projects.Where(p => p.Exists && !p.IsAspireHost && !p.IsRunnable
            && !p.IsTestProject && Path.GetExtension(p.Path) == ".csproj")
            .OrderByDescending(p => p.Name.EndsWith("ServiceDefaults", StringComparison.OrdinalIgnoreCase)).ThenBy(p => p.Name, Collation.Shown)];
        AppHost = new FormDropDown
        {
            ItemsSource = (object[])[.. DropDown.Choices([AspireWords.NewProject(Words.Verbatim($"{solutionName}.AppHost"))]), .. hosts.Skip(1).Select(p => p!.Name)],
            SelectedIndex = 0,
        };
        ServiceDefaults = new FormDropDown
        {
            ItemsSource = (object[])[.. DropDown.Choices([AspireWords.NewProject(Words.Verbatim($"{solutionName}.ServiceDefaults"))]), .. defaults.Skip(1).Select(p => p!.Name)],
            SelectedIndex = 0,
        };
        Add = DialogFooter.Default(AspireWords.Add);
        ToolButtons.Grey(Add, AspireWords.NoServiceProjectChosen);
        InstallTemplates = new Button { [ShownWords.ContentProperty] = AspireWords.InstallTemplates };
        Problem = new WrappingWords();
        foreach (CheckChoice choice in choices)
        {
            choice.PropertyChanged += (_, _) => ToolButtons.Grey(Add, choices.Any(c => c.IsChosen) ? null : AspireWords.NoServiceProjectChosen);
        }
        Add.Click += (_, _) => Close(new AspireOrchestrationChoice(
            [.. choices.Where(c => c.IsChosen).Select(c => (ProjectModel)c.Value)],
            hosts[AppHost.SelectedIndex], defaults[ServiceDefaults.SelectedIndex]));
        ServiceProjects = CheckRows.List(choices);
        StackPanel options = new()
        {
            Spacing = FormRows.Between,
            Margin = new Thickness(0, FormRows.Between, 0, 0),
            Children =
            {
                FormRows.Of(AspireWords.AppHostLabel, AppHost),
                FormRows.Of(AspireWords.ServiceDefaultsLabel, ServiceDefaults),
                FormRows.Of(null, InstallTemplates),
            },
        };
        if (choices.Count == 0)
        {
            options.Children.Add(FormRows.Of(null, Problem));
        }
        DockPanel.SetDock(options, Dock.Bottom);
        Border rows = new() { Classes = { StyleClasses.Framed }, Child = ServiceProjects, MinHeight = 100 };
        Content = DialogFooter.Page(new DockPanel
        {
            [DialogFooter.InsetProperty] = true,
            Children = { options, FormRows.Of(AspireWords.ServiceProjects, rows, top: true) },
        }, DialogFooter.OkCancel(Add, () => Close(null)));
        if (choices.Count == 0)
        {
            ShownWords.Set(Problem, TextBlock.TextProperty, AspireWords.NoServiceProjects);
        }
    }

    /// <summary>The projects that run as services, each checked to be orchestrated.</summary>
    public ListBox ServiceProjects { get; }

    /// <summary>What <see cref="ServiceProjects"/> offers, by each project's name.</summary>
    public IReadOnlyList<CheckChoice> Services => choices;
    public ComboBox AppHost { get; }
    public ComboBox ServiceDefaults { get; }
    public Button Add { get; }
    public Button InstallTemplates { get; }
    public TextBlock Problem { get; }
}
