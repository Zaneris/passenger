using Microsoft.CodeAnalysis;
using Passenger.Core;

namespace Passenger.Roslyn.Extension;

internal static class CSharpProjects
{
    /// <summary>The C# projects of a solution, one compiler project per project file.</summary>
    internal static Dictionary<string, Project> ByPath(Solution solution, IReadOnlySet<ProjectId> unchosen)
    {
        Dictionary<string, Project> projects = new(PathNames.Comparer);
        foreach (Project project in solution.Projects)
        {
            if (project is { Language: LanguageNames.CSharp, FilePath: { } path } && !unchosen.Contains(project.Id))
            {
                projects.TryAdd(path, project);
            }
        }
        return projects;
    }
}
