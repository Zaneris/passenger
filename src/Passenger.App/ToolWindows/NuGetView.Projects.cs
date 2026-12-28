using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.App.MSBuild;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Packages;
using Passenger.Workspace;

namespace Passenger.App.ToolWindows;

/// <summary>The order of the chosen package's projects: by name either way, those referencing it first or last, or by
/// the version they have, the newest first.</summary>
public enum ProjectOrder
{
    NameAscending,
    NameDescending,
    InstalledFirst,
    NotInstalledFirst,
    NewestVersionFirst,
}

/// <summary>Which of the chosen package's projects are listed: every one, those referencing it, those not (whether or not
/// another brings it in), or those whose version a newer one offered, and taken by their ranges, would update.</summary>
public enum ProjectsShown
{
    All,
    Installed,
    NotInstalled,
    WithUpdate,
}

/// <summary>What a folder keeps of its NuGet window: the feed searched, whether prereleases are offered, and the order and
/// filter of a package's projects.</summary>
public sealed record KeptNuGetView
{
    public string Feed { get; init; } = FeedSet.All;

    public bool Prereleases { get; init; }

    public ProjectOrder Order { get; init; }

    public ProjectsShown Shown { get; init; }

    public KeptNuGetView Clamped() => this with
    {
        Feed = Feed is { Length: > 0 } ? Feed : FeedSet.All,
        Order = Enum.IsDefined(Order) ? Order : default,
        Shown = Enum.IsDefined(Shown) ? Shown : default,
    };
}

/// <summary>The chosen package's projects: a line per project to Install, Update or Remove it, narrowed by their names
/// typed in the pane's filter and by its Sort and Filter, each kept as the person moves between packages.</summary>
public sealed partial class NuGetView
{
    private readonly TextBox projectSearch;
    private readonly FilterMenu projectFilters;
    private readonly TextBlock projectCount = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Gaps.Normal, 0, 0, 0) };
    private readonly ToolFlow projectsHeader;
    private ProjectOrder projectOrder;
    private ProjectsShown projectsShown;
    private PackageRow? projectsOf;

    /// <summary>The buttons on the chosen package's lines, each with whether it puts the chosen version in (Install, Update,
    /// Downgrade), its tip while it can act, and why it can't at all.</summary>
    private readonly List<(Button Button, bool PutsIn, Words? Tip, Words? Never)> lineActions = [];

    /// <summary>The projects pane's Sort and Filter button and its menu.</summary>
    public FilterMenu ProjectFilters => projectFilters;

    /// <summary>The words narrowing the chosen package's projects to those whose names hold them.</summary>
    public string ProjectQuery
    {
        get => projectSearch.Text ?? string.Empty;
        set => projectSearch.Text = value;
    }

    public ProjectOrder ProjectOrder
    {
        get => projectOrder;
        set => NarrowProjects(() => projectOrder = value);
    }

    public ProjectsShown ProjectsShown
    {
        get => projectsShown;
        set => NarrowProjects(() => projectsShown = value);
    }

    /// <summary>The names on the pane's lines, in its order: each file giving a version no project references, then the
    /// chosen package's projects.</summary>
    public IReadOnlyList<string> ProjectNames => [.. ProjectLines.Select(l => l.Children.OfType<ProjectLabel>().FirstOrDefault()?.Text).OfType<string>()];

    private (TextBox Search, FilterMenu Filters, ToolFlow Header) MakeProjectsHeader()
    {
        TextBox typed = SearchBox.Of(ToolWindowWords.FilterProjects);
        typed.Margin = new Thickness(Gaps.Wide, 0, Gaps.Tight, 0);
        TypedText.Hear(typed, ShowProjectsAgain);
        ListFilter.Into(typed, () => ProjectLines);
        FilterMenu menu = new(ToolWindowWords.SortFilterProjects, ProjectFilterItems);
        menu.Inside(typed);
        projectCount.Classes.Add(StyleClasses.Muted);
        ToolFlow header = new()
        {
            Children = { new TextBlock { Classes = { StyleClasses.PaneTitle }, [ShownWords.TextProperty] = ToolWindowWords.ProjectsTitle, VerticalAlignment = VerticalAlignment.Center }, projectCount, typed },
        };
        return (typed, menu, header);
    }

    private void NarrowProjects(Action change)
    {
        change();
        ShowProjectsAgain();
        KeptChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The feed the folder keeps chosen, chosen once the sources that name it are read.</summary>
    private string? feedKept;

    /// <summary>The feed, prereleases, order and filter as they stand, for the folder to keep.</summary>
    public KeptNuGetView Kept => new() { Feed = feedKept ?? ChosenFeed, Prereleases = Previews, Order = projectOrder, Shown = projectsShown };

    /// <summary>One of <see cref="Kept"/> chosen by the person.</summary>
    public event EventHandler? KeptChanged;

    /// <summary>Takes what a folder keeps of them, as it opens.</summary>
    public void Take(KeptNuGetView kept)
    {
        choosing = true;
        try
        {
            feedKept = FeedChoiceOf(kept.Feed) is { } offered && (chooser.SelectedItem = offered) is not null ? null : kept.Feed;
            prerelease.IsChecked = kept.Prereleases;
        }
        finally
        {
            choosing = false;
        }
        (projectOrder, projectsShown) = (kept.Order, kept.Shown);
        ShowProjectsAgain();
    }

    /// <summary>Which projects are listed: the choice made, but in the Updates tab, which lists none without the package, every
    /// one where the choice was by that.</summary>
    private ProjectsShown Shows => showsUpdates && projectsShown is ProjectsShown.Installed or ProjectsShown.NotInstalled ? ProjectsShown.All : projectsShown;

    /// <summary>Whether the Updates tab lists a project for a package: one that references it, is pinned to it or has a fix of
    /// a vulnerable version to take, never one an Install alone would put it into.</summary>
    private static bool Updatable(PackageRow row, string project) => row.Installed.ContainsKey(project) || row.Pinned.ContainsKey(project)
        || row.Fixes.ContainsKey(project) || row.Brings.Any(b => b.ByProject.ContainsKey(project));

    private void ShowProjectsAgain()
    {
        if (projectsOf is { } row && Selected == row)
        {
            ShowProjects(row);
        }
    }

    /// <summary>The projects pane's Sort and Filter menu as it now stands.</summary>
    private IReadOnlyList<Control> ProjectFilterItems() =>
    [
        MenuChoice.Of(ToolWindowWords.SortNameAscending, projectOrder == ProjectOrder.NameAscending, () => ProjectOrder = ProjectOrder.NameAscending),
        MenuChoice.Of(ToolWindowWords.SortNameDescending, projectOrder == ProjectOrder.NameDescending, () => ProjectOrder = ProjectOrder.NameDescending),
        MenuChoice.Of(ToolWindowWords.SortInstalledFirst, projectOrder == ProjectOrder.InstalledFirst, () => ProjectOrder = ProjectOrder.InstalledFirst),
        MenuChoice.Of(ToolWindowWords.SortNotInstalledFirst, projectOrder == ProjectOrder.NotInstalledFirst, () => ProjectOrder = ProjectOrder.NotInstalledFirst),
        MenuChoice.Of(ToolWindowWords.SortNewestFirst, projectOrder == ProjectOrder.NewestVersionFirst, () => ProjectOrder = ProjectOrder.NewestVersionFirst),
        new Separator(),
        MenuChoice.Of(ToolWindowWords.AllProjects, Shows == ProjectsShown.All, () => ProjectsShown = ProjectsShown.All),
        .. showsUpdates ? Array.Empty<Control>() :
        [
            MenuChoice.Of(ToolWindowWords.InstalledProjects, Shows == ProjectsShown.Installed, () => ProjectsShown = ProjectsShown.Installed),
            MenuChoice.Of(ToolWindowWords.NotInstalledProjects, Shows == ProjectsShown.NotInstalled, () => ProjectsShown = ProjectsShown.NotInstalled),
        ],
        MenuChoice.Of(ToolWindowWords.WithAnUpdate, Shows == ProjectsShown.WithUpdate, () => ProjectsShown = ProjectsShown.WithUpdate),
    ];

    /// <summary>The chosen package's projects as the pane's filters leave them, in its order, with what each has of it.</summary>
    private IReadOnlyList<(ProjectModel Project, IReadOnlyList<InstalledVersion> At, IReadOnlyList<TransitiveUse> Brought)> ProjectsListed(PackageRow row, out int all)
    {
        (ProjectModel Project, IReadOnlyList<InstalledVersion> At, IReadOnlyList<TransitiveUse> Brought)[] each = [.. model.Projects.Where(p => p.Exists && (!showsUpdates || Updatable(row, p.Path)))
            .Select(p => (p, row.Installed.GetValueOrDefault(p.Path) ?? [], row.Transitive.GetValueOrDefault(p.Path) ?? []))];
        all = each.Length;
        TypedWords typed = TypedWords.Of(ProjectQuery);
        IEnumerable<(ProjectModel Project, IReadOnlyList<InstalledVersion> At, IReadOnlyList<TransitiveUse> Brought)> shown = each
            .Where(p => typed.Fit(p.Project.Name))
            .Where(p => Shows switch
            {
                ProjectsShown.Installed => p.At.Count > 0,
                ProjectsShown.NotInstalled => p.At.Count == 0,
                ProjectsShown.WithUpdate => (row.Pinned.TryGetValue(p.Project.Path, out CentralPlace? pinned) ? [pinned.At] : p.At) is { Count: > 0 } at
                    && Offers.Newest(at) is { } newest && InstalledVersion.Move(newest, at) is PackageMove.Update or PackageMove.UpdateAndDowngrade,
                _ => true,
            });
        IOrderedEnumerable<(ProjectModel Project, IReadOnlyList<InstalledVersion> At, IReadOnlyList<TransitiveUse> Brought)> ordered = projectOrder switch
        {
            ProjectOrder.NameDescending => shown.OrderByDescending(p => p.Project.Name, StringComparer.OrdinalIgnoreCase),
            ProjectOrder.InstalledFirst => shown.OrderBy(p => p.At.Count > 0 ? 0 : p.Brought.Count > 0 ? 1 : 2),
            ProjectOrder.NotInstalledFirst => shown.OrderBy(p => p.At.Count > 0 ? 2 : p.Brought.Count > 0 ? 1 : 0),
            ProjectOrder.NewestVersionFirst => shown.OrderByDescending(p => Newest(p.At, p.Brought) ?? string.Empty, VersionOrder.Instance),
            _ => shown.OrderBy(p => p.Project.Name, StringComparer.OrdinalIgnoreCase),
        };
        return [.. ordered.ThenBy(p => p.Project.Name, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>The newest version a project has of a package, referenced or brought in; null where it has none, which
    /// sorts last.</summary>
    private static string? Newest(IReadOnlyList<InstalledVersion> at, IReadOnlyList<TransitiveUse> brought) =>
        at.Select(v => v.Version).OfType<string>().Concat(brought.Select(b => b.Version)).Order(VersionOrder.Instance).LastOrDefault();

    /// <summary>The words on a project's line for its versions of the package: each once, those it references first, and on
    /// hover each framework's (named where it has several), with the range given where it shows another version and what
    /// brings in one it gets through others; nothing on hover where the line says it all.</summary>
    private static (Words Shown, Words? Told) LineVersions(IReadOnlyList<InstalledVersion> at, IReadOnlyList<TransitiveUse> uses)
    {
        bool named = at.Count + uses.Count > 1;
        // A reference whose version reads as none is "installed", which no version is written as.
        Words[] each = [.. at.Select(v => v.Shown ?? string.Empty).Concat(uses.Select(u => u.Version)).Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(v => v.Length > 0 ? Words.Verbatim(v) : ToolWindowWords.VersionInstalled)];
        Words shown = each.Length > 0 ? each.Aggregate(Clauses.Beside) : Words.Verbatim(string.Empty);
        bool ranged = at.Any(v => v.Given is { } given && given != v.Shown);
        Words Framed(string? framework, Words said) => named ? ToolWindowWords.FrameworkVersion(Words.Verbatim(framework ?? string.Empty), said) : said;
        static Words Had(InstalledVersion version)
        {
            Words had = version.Shown is { } written ? Words.Verbatim(written) : ToolWindowWords.VersionInstalled;
            return version.Given is { } given && given != version.Shown ? ToolWindowWords.VersionGivenAs(had, Words.Verbatim(given)) : had;
        }
        return (shown, named || ranged || uses.Count > 0
            ? at.Select(v => Framed(v.Framework, Had(v)))
                .Concat(uses.Select(u => Framed(u.Framework, ToolWindowWords.VersionBroughtBy(Words.Verbatim(u.Version), Words.Verbatim(string.Join(", ", u.BroughtBy))))))
                .Aggregate(Clauses.Below)
            : null);
    }
}
