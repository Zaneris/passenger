using System.Runtime.CompilerServices;

namespace Passenger.Workspace;

/// <summary>A fact worked out once for each model of a project (its Godot folder, what the folder holds for it): a project a
/// batch of evaluations left as it was keeps its model, so a pass over every project as a batch lands works the fact out
/// for the batch's projects alone. A fact of the model as made, as its evaluation is, never one that follows the disk. Any
/// thread.</summary>
public sealed class ProjectFact<T>
{
    private readonly ConditionalWeakTable<ProjectModel, Held> held = new();

    private readonly ConditionalWeakTable<ProjectModel, Held>.CreateValueCallback make;

    public ProjectFact(Func<ProjectModel, T> of) => make = project => new Held(of(project));

    /// <summary>The fact of this model of a project, worked out at its first asking.</summary>
    public T Of(ProjectModel project) => held.GetValue(project, make).Value;

    private sealed class Held(T value)
    {
        public T Value { get; } = value;
    }
}
