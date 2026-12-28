using Avalonia.Controls;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.ToolWindows;

/// <summary>The order the NuGet window lists packages in: a search's best matches first (the installed packages by name),
/// or by name either way.</summary>
public enum PackageOrder
{
    BestMatch,
    NameAscending,
    NameDescending,
}

/// <summary>Which of the projects' packages the NuGet window lists: those they reference, and those a central version of
/// their own moves, those too that they get only through another package or project, or those alone. The Updates tab lists a fix of a vulnerable version a project
/// gets through others with the referenced packages alone only where a project references that package.</summary>
public enum PackageKinds
{
    Referenced,
    WithTransitive,
    TransitiveOnly,
}

/// <summary>The package list's Sort and Filter: its order, the kinds of package it lists, the vulnerable alone, the
/// deprecated alone, and one project's alone; each applied at once to the rows the list holds, never asking a feed again,
/// and kept as the person moves between packages, tabs and searches. Update All takes the updates they leave.</summary>
public sealed partial class NuGetView
{
    private readonly FilterMenu filters;
    private PackageOrder order;
    private PackageKinds kinds;
    private bool vulnerableOnly;
    private bool deprecatedOnly;
    private string? usedBy;

    /// <summary>Every row the last list found, before the filters narrowed it to <see cref="Rows"/>.</summary>
    private IReadOnlyList<PackageRow> all = [];

    /// <summary>The package list's Sort and Filter button and its menu.</summary>
    public FilterMenu Filters => filters;

    public PackageOrder Order
    {
        get => order;
        set => Narrow(() => order = value);
    }

    /// <summary>Which packages are listed; the installed packages are listed again as transitive ones come or go, a search's
    /// rows narrowed as they are.</summary>
    public PackageKinds Kinds
    {
        get => kinds;
        set
        {
            bool reads = (kinds == PackageKinds.Referenced) != (value == PackageKinds.Referenced);
            Narrow(() => kinds = value);
            if (reads && !showsUpdates && body.Content == packages && Query.Trim().Length == 0)
            {
                IdeErrors.Observe(RefreshAsync());
            }
        }
    }

    public bool VulnerableOnly
    {
        get => vulnerableOnly;
        set => Narrow(() => vulnerableOnly = value);
    }

    /// <summary>Whether only packages a project has a deprecated version of are listed.</summary>
    public bool DeprecatedOnly
    {
        get => deprecatedOnly;
        set => Narrow(() => deprecatedOnly = value);
    }

    /// <summary>The project whose packages alone are listed (its path), or null for every project's.</summary>
    public string? UsedBy
    {
        get => usedBy;
        set => Narrow(() => usedBy = value);
    }

    /// <summary>Whether the list is narrowed or ordered otherwise than at first.</summary>
    private bool IsNarrowed => order != PackageOrder.BestMatch || kinds != PackageKinds.Referenced || vulnerableOnly || deprecatedOnly
        || usedBy is not null;

    /// <summary>The Packages tab over a project's packages (its path), or every project's, whatever it was left on: nothing typed,
    /// and no other filter narrowing them. <paramref name="package"/> is the one chosen, listed among those the project gets
    /// through others too where <paramref name="brought"/>.</summary>
    public void ShowPackagesOf(string? project, string? package = null, bool brought = false)
    {
        (vulnerableOnly, deprecatedOnly, usedBy, kinds) = (false, false, project, brought ? PackageKinds.WithTransitive : PackageKinds.Referenced);
        filters.Narrowed = IsNarrowed;
        TypedText.Set(search, string.Empty);
        wanted = package;
        if (showsUpdates || body.Content != packages)
        {
            ShowPackages();
        }
        else
        {
            Hold(null);
            IdeErrors.Observe(RefreshAsync());
        }
    }

    /// <summary>The package asked to be chosen once the list holds it (<see cref="ShowPackagesOf"/>); null for none.</summary>
    private string? wanted;

    /// <summary>A filter changed: the rows the list holds narrowed again, the chosen one kept where it is still listed, and
    /// Update All taking what they now show.</summary>
    private void Narrow(Action change)
    {
        change();
        filters.Narrowed = IsNarrowed;
        List(all, Selected?.Id);
        ShowStatus();
        EnableActions();
    }

    /// <summary>The rows a list found as the filters show them: a project's alone (those it gets through another too while
    /// they are listed), those marked vulnerable alone, the deprecated alone, the transitive alone, in the order chosen.</summary>
    private IReadOnlyList<PackageRow> Filtered(IReadOnlyList<PackageRow> rows)
    {
        IEnumerable<PackageRow> shown = rows;
        if (usedBy is { } project)
        {
            shown = shown.Where(r => r.Installed.ContainsKey(project) || r.Pinned.ContainsKey(project) || (kinds != PackageKinds.Referenced && r.Transitive.ContainsKey(project)));
        }
        if (vulnerableOnly)
        {
            shown = shown.Where(r => r.IsMarkedVulnerable);
        }
        if (deprecatedOnly)
        {
            shown = shown.Where(r => r.IsDeprecated);
        }
        if (kinds == PackageKinds.TransitiveOnly)
        {
            shown = shown.Where(r => r.IsTransitive || r.Fixes.Count > 0);
        }
        else if (kinds == PackageKinds.Referenced && showsUpdates)
        {
            shown = shown.Where(r => r.Movable.Any());
        }
        return order switch
        {
            PackageOrder.NameAscending => [.. shown.OrderBy(r => r.Id, StringComparer.OrdinalIgnoreCase)],
            PackageOrder.NameDescending => [.. shown.OrderByDescending(r => r.Id, StringComparer.OrdinalIgnoreCase)],
            _ => [.. shown],
        };
    }

    /// <summary>What the filters leave of the list, after its own words: how many rows of how many are shown, and what
    /// narrowed them; nothing while every row is shown.</summary>
    private Words? NarrowedWords()
    {
        if (rows.Count == all.Count)
        {
            return null;
        }
        List<Words> by = [];
        if (usedBy is { } project)
        {
            by.Add(ToolWindowWords.UsedByProject(ListedProject.Of(model.Projects).FirstOrDefault(p => PathNames.Same(p.Path, project))?.Named ?? Words.Verbatim(NameOf(project))));
        }
        if (vulnerableOnly)
        {
            by.Add(ToolWindowWords.VulnerableNarrowed);
        }
        if (deprecatedOnly)
        {
            by.Add(ToolWindowWords.DeprecatedNarrowed);
        }
        if (kinds == PackageKinds.TransitiveOnly)
        {
            by.Add(ToolWindowWords.TransitiveNarrowed);
        }
        else if (kinds == PackageKinds.Referenced && showsUpdates)
        {
            by.Add(ToolWindowWords.ReferencedNarrowed);
        }
        return by.Count > 0 ? ToolWindowWords.RowsShownBy(rows.Count, all.Count, by.Aggregate(Clauses.Beside)) : ToolWindowWords.RowsShown(rows.Count, all.Count);
    }

    /// <summary>The Sort and Filter menu as the list now stands: the order, the kinds, the vulnerable alone, the deprecated
    /// alone, a project's alone, and Clear Filters.</summary>
    private IReadOnlyList<Control> FilterItems()
    {
        List<Control> items =
        [
            MenuChoice.Of(ToolWindowWords.SortBestMatch, order == PackageOrder.BestMatch, () => Order = PackageOrder.BestMatch),
            MenuChoice.Of(ToolWindowWords.SortNameAscending, order == PackageOrder.NameAscending, () => Order = PackageOrder.NameAscending),
            MenuChoice.Of(ToolWindowWords.SortNameDescending, order == PackageOrder.NameDescending, () => Order = PackageOrder.NameDescending),
            new Separator(),
        ];
        foreach ((PackageKinds kind, Words header) in (ReadOnlySpan<(PackageKinds, Words)>)[(PackageKinds.Referenced, ToolWindowWords.ReferencedPackages),
            (PackageKinds.WithTransitive, ToolWindowWords.WithTransitivePackages), (PackageKinds.TransitiveOnly, ToolWindowWords.TransitivePackagesOnly)])
        {
            items.Add(MenuChoice.Of(header, kinds == kind, () => Kinds = kind));
        }
        items.Add(new Separator());
        items.Add(ListMenus.Toggle(ToolWindowWords.VulnerableOnly, vulnerableOnly, on => VulnerableOnly = on));
        items.Add(ListMenus.Toggle(ToolWindowWords.DeprecatedOnly, deprecatedOnly, on => DeprecatedOnly = on));
        List<Control> projects = [MenuChoice.Of(ToolWindowWords.AllProjects, usedBy is null, () => UsedBy = null), new Separator()];
        foreach (ListedProject project in ListedProject.Of(model.Projects.Where(p => p.Exists)))
        {
            projects.Add(MenuChoice.Of(project.Named, usedBy is { } chosen && Passenger.Core.PathNames.Same(chosen, project.Path), () => UsedBy = project.Path));
        }
        items.Add(ListMenus.Sub(ToolWindowWords.UsedBy, projects));
        items.Add(new Separator());
        bool referencedOnly = kinds == PackageKinds.Referenced;
        items.Add(ListMenus.Item(ToolWindowWords.ClearFilters, () =>
        {
            Narrow(() => (order, vulnerableOnly, deprecatedOnly, usedBy) = (PackageOrder.BestMatch, false, false, null));
            if (!referencedOnly)
            {
                Kinds = PackageKinds.Referenced;
            }
        }, filters.Narrowed ? null : Refusals.NotNarrowed));
        return items;
    }
}
