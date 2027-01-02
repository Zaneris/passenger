using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Workspace;

namespace Passenger.App.Explorer;

/// <summary>What the Add Reference dialog offers: a project, checked while the project references it and not offered
/// when it references the project itself, directly or through others (a reference back would be a cycle MSBuild refuses);
/// or an assembly's file, checked while it is referenced or once picked.</summary>
public sealed class ReferenceChoice : Observable, ICheckChoice
{
    private bool isChosen;

    public ReferenceChoice(ProjectModel project, string where, bool chosen, bool circular)
    {
        Project = project;
        Path = project.Path;
        Name = project.Name;
        // One whose file is gone is only taken out, never put in: a reference to it would lead nowhere.
        bool gone = !project.Exists;
        Detail = circular ? ExplorerWords.ReferencesThis(Words.Verbatim(where)) : gone ? ExplorerWords.FileGone(Words.Verbatim(where)) : Words.Verbatim(where);
        CanChoose = !circular && (!gone || chosen);
        isChosen = chosen;
    }

    private ReferenceChoice(string assembly, string name, Words where, bool chosen)
    {
        Path = assembly;
        Name = name;
        Detail = where;
        CanChoose = true;
        isChosen = chosen;
    }

    /// <summary>An assembly's file, by the assembly's name.</summary>
    public static ReferenceChoice Assembly(string file, string name, Words where, bool chosen) => new(file, name, where, chosen);

    /// <summary>The project file, or the assembly's.</summary>
    public string Path { get; }

    public string Name { get; }

    /// <summary>The project offered; null for an assembly.</summary>
    public ProjectModel? Project { get; }

    public string? File => Project is null ? Path : null;

    /// <summary>Where it is, and why it cannot be chosen when it cannot.</summary>
    public Words Detail { get; }

    public bool CanChoose { get; }

    public bool IsChosen
    {
        get => isChosen;
        set => Set(ref isChosen, value && CanChoose);
    }
}

/// <summary>What Add Reference's Browse… came to: the assemblies picked that the project may reference, each a choice, and
/// why any other picked was refused.</summary>
public sealed record AssembliesPicked(IReadOnlyList<ReferenceChoice> Taken, Words? Refused);

/// <summary>Add Reference for a project: the solution's other projects and the assemblies it references by their files,
/// each with a check box, those it references already checked; Browse… adds the assemblies the person picks, checked (one
/// of a name listed already taking that one's place), and says why any picked was refused. Space checks or unchecks the
/// row chosen, Enter is OK and Escape cancels; it closes with the files checked, or null when cancelled.</summary>
public sealed class AddReferenceDialog : IdeWindow
{
    private readonly ListBox list;
    private readonly ObservableCollection<ReferenceChoice> choices;
    private readonly EmptyState empty;
    private readonly TextBlock problem = new WrappingWords { Classes = { StyleClasses.Error } };
    private readonly Func<Task<AssembliesPicked>> browse;

    /// <param name="none">What the list says while it lists nothing.</param>
    /// <param name="browse">Browse…: the assemblies picked.</param>
    public AddReferenceDialog(string project, IReadOnlyList<ReferenceChoice> offered, Words none, Func<Task<AssembliesPicked>> browse)
    {
        this.browse = browse;
        choices = [.. offered];
        ShownWords.Set(this, TitleProperty, ActionTitles.AddReference.TrimmedEnd('…'));
        Width = DialogWidths.Form;
        Height = 420;
        MinWidth = 360;
        MinHeight = 240;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        // Enter takes the choices as the dialog's default button does.
        list = CheckRows.List(choices, Accept);
        list.SelectedItem = choices.FirstOrDefault(c => c.CanChoose);
        empty = new EmptyState(none) { IsVisible = choices.Count == 0 };
        Border rows = new() { Classes = { StyleClasses.Framed }, Child = new Panel { Children = { list, empty } } };

        OkButton = DialogFooter.Default();
        OkButton.Click += (_, _) => Accept();
        Browse = new Button { [ShownWords.ContentProperty] = WindowWords.Browse, [DockPanel.DockProperty] = Dock.Left, VerticalAlignment = VerticalAlignment.Center };
        Browse.Click += (_, _) => IdeErrors.Observe(BrowseAsync());
        problem.Margin = new Thickness(Gaps.Group, 0, 0, 0);
        TextBlock heading = new()
        {
            [DockPanel.DockProperty] = Dock.Top,
            Classes = { StyleClasses.PaneTitle },
            [ShownWords.TextProperty] = ExplorerWords.ReferencedBy(Words.Verbatim(project)),
            Margin = new Thickness(0, 0, 0, Gaps.Wide),
        };
        Content = DialogFooter.Page(new DockPanel { [DialogFooter.InsetProperty] = true, Children = { heading, rows } },
            DialogFooter.OkCancel(OkButton, () => Close(null), new DockPanel { Children = { Browse, problem } }));
        FirstKeys = list;
    }

    public IReadOnlyList<ReferenceChoice> Choices => choices;

    public Button OkButton { get; }

    /// <summary>Browse…, which picks assemblies in the system's dialog.</summary>
    public Button Browse { get; }

    /// <summary>Why the last assemblies picked were not all taken; empty when they were.</summary>
    public string Problem => problem.Text ?? string.Empty;

    /// <summary>Closes as OK does, with the files of the projects and assemblies checked.</summary>
    public void Accept() => Close((IReadOnlyList<string>)[.. choices.Where(c => c.IsChosen).Select(c => c.Path)]);

    /// <summary>Takes in the assemblies picked: one listed already is checked, one of a name listed from another file takes
    /// that one's place as the one checked, and the last chosen in the list.</summary>
    private async Task BrowseAsync()
    {
        (IReadOnlyList<ReferenceChoice> picked, Words? refused) = await browse();
        ShownWords.Set(problem, TextBlock.TextProperty, refused);
        ReferenceChoice? last = null;
        foreach (ReferenceChoice each in picked)
        {
            if (choices.FirstOrDefault(c => c.File is { } file && PathNames.Same(file, each.Path)) is { } listed)
            {
                listed.IsChosen = true;
                last = listed;
                continue;
            }
            foreach (ReferenceChoice named in choices.Where(c => c.File is not null && c.Name.Equals(each.Name, StringComparison.OrdinalIgnoreCase)))
            {
                named.IsChosen = false;
            }
            choices.Add(each);
            last = each;
        }
        empty.IsVisible = choices.Count == 0;
        if (last is not null)
        {
            list.SelectedItem = last;
            list.ScrollIntoView(last);
        }
    }
}
