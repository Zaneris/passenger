using System.Runtime.CompilerServices;

namespace Passenger.Workspace;

/// <summary>A fact of a project and the projects it reaches (<see cref="ProjectModel.WithReferenced"/>), as whether a
/// program draws on a terminal or is a desktop app: kept while it and each project it reaches stand as they were, and no
/// reference it could not follow has come, so a batch of evaluations landing works it out again only for the projects
/// whose reach the batch touched. A fact of the models as made. Any thread.</summary>
public sealed class ReachFact<T>(Func<ProjectModel, IReadOnlyList<ProjectModel>, T> of)
{
    private readonly ConditionalWeakTable<ProjectModel, Kept> kept = new();

    /// <summary>The fact of <paramref name="project"/> among <paramref name="projects"/>.</summary>
    public T Of(ProjectModel project, IReadOnlyList<ProjectModel> projects)
    {
        PathPlaces places = PathPlaces.Of(projects);
        if (kept.TryGetValue(project, out Kept? before) && before.Stands(projects, places))
        {
            return before.Value;
        }
        IReadOnlyList<ProjectModel> reached = project.WithReferenced(projects);
        Kept now = new([.. reached], Unfollowed(reached, places), of(project, reached));
        kept.AddOrUpdate(project, now);
        return now.Value;
    }

    /// <summary>How many of the references the reached projects make name no project among those given; by place, as an
    /// enumerator of each list asked at every landing would cost what the fact spares.</summary>
    private static int Unfollowed(IReadOnlyList<ProjectModel> reached, PathPlaces places)
    {
        int count = 0;
        for (int i = 0; i < reached.Count; i++)
        {
            IReadOnlyList<string> references = reached[i].ProjectReferences;
            for (int r = 0; r < references.Count; r++)
            {
                if (!places.At.ContainsKey(references[r]))
                {
                    count++;
                }
            }
        }
        return count;
    }

    private sealed class Kept(ProjectModel[] reached, int unfollowed, T value)
    {
        public T Value { get; } = value;

        /// <summary>Whether each project reached is still the one at its path, and the references followed none more.</summary>
        public bool Stands(IReadOnlyList<ProjectModel> projects, PathPlaces places)
        {
            for (int i = 1; i < reached.Length; i++)
            {
                if (!places.At.TryGetValue(reached[i].Path, out int at) || !ReferenceEquals(projects[at], reached[i]))
                {
                    return false;
                }
            }
            return Unfollowed(reached, places) == unfollowed;
        }
    }
}
