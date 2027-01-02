using Passenger.App.Editors;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App;

/// <summary>A project in a list one is chosen from, as every such list has it: in the order of the projects' names, with what
/// tells it apart from another of its name (its folder, <see cref="NamesApart"/>). Made by <see cref="Of"/> alone, so no list
/// orders or names its projects otherwise; <see cref="ProjectLabel"/> shows it.</summary>
public sealed record ListedProject
{
    private ListedProject(ProjectModel project, string? apart)
    {
        Project = project;
        Apart = apart;
    }

    public ProjectModel Project { get; }

    /// <summary>What tells it apart from another listed of its name; null while no other has it.</summary>
    public string? Apart { get; }

    public string Path => Project.Path;

    /// <summary>Its name where a row holds one text (a menu's item, a check box): "Data (north/Data)".</summary>
    public Words Named => Apart is { } apart ? EditorWords.FileToldApart(Words.Verbatim(Project.Name), Words.Verbatim(apart)) : Words.Verbatim(Project.Name);

    /// <summary>Its name, by which a letter typed in a list finds it.</summary>
    public override string ToString() => Project.Name;

    /// <summary>Projects as a list to choose one from has them, each once.</summary>
    public static IReadOnlyList<ListedProject> Of(IEnumerable<ProjectModel> projects)
    {
        ProjectModel[] each = [.. projects.DistinctBy(p => p.Path, PathNames.Comparer).OrderBy(p => p.Name, Collation.Shown).ThenBy(p => p.Path, NameOrder.Instance)];
        Dictionary<string, string> names = each.ToDictionary(p => p.Path, p => p.Name, PathNames.Comparer);
        return [.. each.Select(p => new ListedProject(p, ApartIn(p)))];

        // Two of one name in one folder differ by their files' names.
        string? ApartIn(ProjectModel project) =>
            !each.Any(other => other != project && other.Name.Equals(project.Name, StringComparison.OrdinalIgnoreCase)) ? null
                : NamesApart.Of(project.Path, names.Keys, null, path => names[path]) ?? System.IO.Path.GetFileName(project.Path);
    }
}
