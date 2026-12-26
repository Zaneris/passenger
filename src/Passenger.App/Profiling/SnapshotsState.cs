using System.Text.Json.Nodes;
using Passenger.App.State;
using Passenger.Core;
using Passenger.Profiler;

namespace Passenger.App.Profiling;

/// <summary>What is kept of a folder's recordings beside their traces, by each trace's file name: the person's name for it,
/// how long it ran, its build and how it ended. One whose trace is gone from its folder is kept a while, so a trace put back
/// there has its name again; one Passenger removes for good goes with it.</summary>
public sealed record SnapshotsState : IStateDocument<SnapshotsState>
{
    /// <summary>The most kept, many times the traces a folder keeps (<see cref="Snapshots.Kept"/>).</summary>
    public const int Most = 200;

    /// <summary>The longest name kept.</summary>
    public const int LongestName = 200;

    public Dictionary<string, SnapshotFacts> Runs { get; init; } = [];

    public static IReadOnlyList<Action<JsonObject>> Upgrades { get; } = [StateStore.Unversioned];

    /// <summary>Each with a length a recording may have and a name of a name's length; of too many, those the person named first.</summary>
    public SnapshotsState Clamped() => this with
    {
        Runs = (Runs ?? []).Where(r => r.Value is not null).OrderByDescending(r => !string.IsNullOrWhiteSpace(r.Value.Name)).ThenByDescending(r => r.Key, StringComparer.Ordinal).Take(Most).ToDictionary(r => r.Key, r => r.Value with
        {
            Name = r.Value.Name?.Trim() is { Length: > 0 } name ? TextCuts.To(name, LongestName) : null,
            LengthMs = r.Value.LengthMs is >= 0 and < double.PositiveInfinity ? r.Value.LengthMs : null,
        }, StringComparer.Ordinal),
    };

    /// <summary>What is kept of one file's recording changed, null to keep nothing more of it.</summary>
    public SnapshotsState With(string file, SnapshotFacts? facts)
    {
        Dictionary<string, SnapshotFacts> runs = new(Runs, StringComparer.Ordinal);
        if (facts is null)
        {
            runs.Remove(file);
        }
        else
        {
            runs[file] = facts;
        }
        return this with { Runs = runs };
    }
}
