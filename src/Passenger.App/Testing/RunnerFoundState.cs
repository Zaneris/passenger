using System.Text.Json.Nodes;
using Passenger.App.State;
using Passenger.Core;

namespace Passenger.App.Testing;

/// <summary>The tests a framework's runner found by convention (<see cref="TestFinder.FoundByRunnerAlone"/>) in each built
/// test assembly, by the assembly's path, with the stamp of the build they came from, kept in the folder's state so the
/// folder opened again lists them at once and asks the runner again only once that build changed. Replaced whole by each
/// look; bounded to the tests of the most assemblies a folder is taken to have.</summary>
public sealed record RunnerFoundState : IStateDocument<RunnerFoundState>
{
    /// <summary>The most assemblies kept.</summary>
    public const int MostAssemblies = 200;

    /// <summary>The most tests kept of an assembly's.</summary>
    public const int MostTests = 20_000;

    public Dictionary<string, RunnerFound> Assemblies { get; init; } = [];

    public static IReadOnlyList<Action<JsonObject>> Upgrades { get; } = [StateStore.Unversioned];

    public static bool IsSnapshot => true;

    /// <summary>Within the bounds, an assembly kept with no project, framework or tests left out.</summary>
    public RunnerFoundState Clamped() => this with
    {
        Assemblies = (Assemblies ?? []).Where(a => a.Value is { Project.Length: > 0, Framework.Length: > 0, Tests: not null }).Take(MostAssemblies)
            .ToDictionary(a => a.Key, a => a.Value with { Tests = [.. a.Value.Tests.Where(t => t is not null).Take(MostTests)] }, StringComparer.Ordinal),
    };
}

/// <summary>An assembly's tests as its runner found them: its project's path, the target framework it was built for, the
/// stamp of the build they came from, and the tests.</summary>
public sealed record RunnerFound
{
    public string Project { get; init; } = string.Empty;

    public string Framework { get; init; } = string.Empty;

    public FileStamp Stamp { get; init; }

    public List<TestItem> Tests { get; init; } = [];
}
