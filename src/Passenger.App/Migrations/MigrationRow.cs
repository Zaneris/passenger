using Passenger.Core;

namespace Passenger.App.Migrations;

/// <summary>A migration as the Migrations window lists it: its id (its timestamp and name), its name, and whether the
/// database has it (null until dotnet ef could ask the database).</summary>
public sealed record MigrationRow(string Id, string Name, bool? Applied)
{
    /// <summary>What going forward by it may lose, where the database lacks it; null for nothing its code tells.</summary>
    public Words? Loses { get; init; }

    /// <summary>Whether the last update stopped at it.</summary>
    public bool Failed { get; init; }
}

/// <summary>What an update of the database to a target does to a context's migrations, oldest first: those it applies, and
/// those it takes back, newest first. One the database was not read to have or to lack may be either, so it counts in
/// both ways: it may be applied up to the target, and taken back after it.</summary>
public sealed record MigrationRange(IReadOnlyList<MigrationRow> Applying, IReadOnlyList<MigrationRow> Undone)
{
    /// <summary>The target before the first migration, as dotnet ef takes it.</summary>
    public const string BeforeFirst = "0";

    /// <summary>Whether it is certain that nothing changes.</summary>
    public bool Empty => Applying.Count == 0 && Undone.Count == 0;

    /// <summary>Whether what the database has of it was not read.</summary>
    public bool Unread => Applying.Concat(Undone).Any(m => m.Applied is null);

    /// <summary>The range of an update to a migration by its id or name, null for the latest.</summary>
    public static MigrationRange Of(IReadOnlyList<MigrationRow> rows, string? target)
    {
        int after = At(rows, target) + 1;
        return new MigrationRange([.. rows.Take(after).Where(m => m.Applied != true)], [.. rows.Skip(after).Where(m => m.Applied != false).Reverse()]);
    }

    /// <summary>Where the target stands among the migrations: the last for none given, before the first for
    /// <see cref="BeforeFirst"/> or one that is none of them, so what dotnet ef may still take for one is asked about as the
    /// furthest roll back.</summary>
    public static int At(IReadOnlyList<MigrationRow> rows, string? target) =>
        target is null ? rows.Count - 1 : target == BeforeFirst ? -1
            : rows.ToList().FindIndex(m => m.Id.Equals(target, StringComparison.OrdinalIgnoreCase) || m.Name.Equals(target, StringComparison.OrdinalIgnoreCase));
}
