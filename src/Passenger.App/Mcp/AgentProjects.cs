using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Mcp;

/// <summary>A project as an agent names it, looked for one way whatever asks: by the name it is listed by, the one that tells it
/// apart from another (<see cref="ProjectModel.Shown"/>), its file's (<see cref="NamedProjects.Of"/>), else its path.</summary>
public static class AgentProjects
{
    /// <summary>The one of <paramref name="projects"/> named, a path taken from <paramref name="folder"/> unless
    /// <paramref name="paths"/> is false; null where none is, and refused where several are, each by its path.</summary>
    public static ProjectModel? Named(IReadOnlyList<ProjectModel> projects, string asked, string? folder, bool paths = true)
    {
        IReadOnlyList<string> named = NamedProjects.Of([.. projects.Select(p => (p.Path, p.Name))], asked);
        if (named.Count == 0)
        {
            named = NamedProjects.Of([.. projects.Select(p => (p.Path, p.Shown))], asked);
        }
        if (named.Count == 0 && paths && folder is not null)
        {
            string full = Path.GetFullPath(asked, folder);
            named = [.. projects.Where(p => PathNames.Same(p.Path, full)).Select(p => p.Path)];
        }
        return named switch
        {
            [] => null,
            [string only] => projects.First(p => p.Path == only),
            _ => throw new ArgumentException($"{asked} names several projects, {string.Join(", ", named.Select(p => PathNames.Shown(p, folder)))}: name one by its path"),
        };
    }
}
