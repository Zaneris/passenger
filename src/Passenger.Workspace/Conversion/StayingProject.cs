using Passenger.Core;

namespace Passenger.Workspace;

/// <summary>A project that stays on its framework, and one of a group that moves together or not at all it keeps there: one
/// that it uses (<paramref name="Uses"/>), or that uses it.</summary>
public sealed record StayingProject(string Name, string Member, bool Uses)
{
    /// <summary>Why a project of the group stays, as it stands to those kept: by what the staying project is to the project itself,
    /// then by a library both use, else by the one it can only move together with. <paramref name="uses"/> gives the projects one
    /// uses itself.</summary>
    public static Words Why(string project, IReadOnlyList<StayingProject> staying, Func<string, IEnumerable<string>> uses)
    {
        if (staying.FirstOrDefault(s => PathNames.Same(s.Member, project)) is { } own)
        {
            return own.Uses ? ConversionWords.ModernUsedBy(own.Name) : ConversionWords.ModernUses(own.Name);
        }
        HashSet<string> reached = new(PathNames.Comparer) { project };
        Queue<string> next = new([project]);
        while (next.TryDequeue(out string? at))
        {
            foreach (string used in uses(at).Where(reached.Add))
            {
                next.Enqueue(used);
            }
        }
        if (staying.FirstOrDefault(s => s.Uses && reached.Contains(s.Member)) is { } shared)
        {
            return ConversionWords.ModernShares(project: shared.Name, library: NameOf(shared.Member));
        }
        StayingProject first = staying[0];
        return first.Uses ? ConversionWords.ModernJoined(library: NameOf(first.Member), project: first.Name) : ConversionWords.ModernJoinedUser(library: NameOf(first.Member), project: first.Name);

        static string NameOf(string path) => Path.GetFileNameWithoutExtension(path);
    }
}
