using Passenger.Core;

namespace Passenger.Workspace;

/// <summary>Where each path's first project stands in a list of projects (<see cref="ProjectModel.WithReferenced"/>), kept
/// for the paths: the lists a walk is given as each batch of evaluations lands hold the same projects at the same places,
/// their models alone new, so a walk reads its own reach and none is made again until the paths move. Any thread.</summary>
internal sealed class PathPlaces
{
    private static PathPlaces? last;

    /// <summary>The projects it was made of, as they stood: a list given may be changed in place.</summary>
    private readonly ProjectModel[] of;

    private PathPlaces(IReadOnlyList<ProjectModel> projects)
    {
        of = [.. projects];
        Dictionary<string, int> at = new(of.Length, PathNames.Comparer);
        for (int i = 0; i < of.Length; i++)
        {
            at.TryAdd(of[i].Path, i);
        }
        At = at;
    }

    /// <summary>The place of each path's first project.</summary>
    public IReadOnlyDictionary<string, int> At { get; }

    /// <summary>The places of a list's projects: those last made, where the list holds the same paths in the same places.</summary>
    public static PathPlaces Of(IReadOnlyList<ProjectModel> projects)
    {
        if (Volatile.Read(ref last) is { } kept && ProjectModel.SamePaths(kept.of, projects))
        {
            return kept;
        }
        PathPlaces made = new(projects);
        Volatile.Write(ref last, made);
        return made;
    }
}
