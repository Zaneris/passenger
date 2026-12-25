using Passenger.Core;

namespace Passenger.App.Migrations;

/// <summary>What a step of a migration does, as its row says it.</summary>
public enum EfStepKind
{
    MakesTable,
    DropsTable,
    AddsColumn,
    DropsColumn,
    ChangesColumn,

    /// <summary>A table or column takes another name.</summary>
    Renames,
    MakesIndex,
    DropsIndex,

    /// <summary>A key or check of a table comes or goes.</summary>
    ChangesKeys,

    /// <summary>Rows of a table are written or deleted.</summary>
    ChangesRows,

    /// <summary>SQL of the migration's own runs.</summary>
    RunsSql,
}

/// <summary>A step of a migration: what it does, and the table or column it does it to as a person names it (Trees.Kind),
/// empty for SQL of its own; for a new name, that too.</summary>
public sealed record EfStep(EfStepKind Kind, string Place, string? To = null)
{
    /// <summary>How many steps a row names before it says how many more there are.</summary>
    private const int Named = 3;

    /// <summary>The step in short, as a migration's row says it.</summary>
    public Words Said => Kind switch
    {
        EfStepKind.MakesTable => MigrationsWords.NewTable(Place),
        EfStepKind.AddsColumn => Words.Verbatim($"+ {Place}"),
        EfStepKind.DropsTable or EfStepKind.DropsColumn => Words.Verbatim($"− {Place}"),
        EfStepKind.ChangesColumn => MigrationsWords.ColumnChanged(Place),
        EfStepKind.Renames => Words.Verbatim($"{Place} → {To}"),
        EfStepKind.MakesIndex => MigrationsWords.NewIndex(Place),
        EfStepKind.DropsIndex => MigrationsWords.IndexGone(Place),
        EfStepKind.ChangesKeys => MigrationsWords.KeysChanged(Place),
        EfStepKind.ChangesRows => MigrationsWords.RowsChanged(Place),
        _ => MigrationsWords.OwnSql,
    };

    /// <summary>A migration's steps on one line, each once, the first few named; null for none. What belongs to a table it
    /// makes itself is left out, as is a loss its row says apart (<paramref name="lossesApart"/>).</summary>
    public static Words? Summary(EfSteps steps, bool lossesApart)
    {
        HashSet<string> made = new(steps.Makes, StringComparer.OrdinalIgnoreCase);
        HashSet<string> apart = lossesApart ? [.. steps.Losses.Select(l => l.Place)] : [];
        Words[] said = [.. steps.Does.Where(s => s.Kind is EfStepKind.MakesTable or EfStepKind.AddsColumn || !(made.Contains(s.Place) || s.Table is { } table && made.Contains(table)))
            .Where(s => !(s.Kind is EfStepKind.DropsTable or EfStepKind.DropsColumn or EfStepKind.ChangesColumn && apart.Contains(s.Place)))
            .Select(s => s.Said).Distinct()];
        return said.Length == 0 ? null : said.Length <= Named ? Words.Joined(", ", said)
            : MigrationsWords.AndMore(Words.Joined(", ", said[..(Named - 1)]), said.Length - Named + 1);
    }

    /// <summary>The table a step's column or index is of; null for a step of a whole table.</summary>
    public string? Table { get; init; }
}
