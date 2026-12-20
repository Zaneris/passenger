namespace Passenger.App.Database;

/// <summary>How an engine's SQL makes a schema as another is, for Compare Schemas (<see cref="SchemaCompare"/>): what it
/// changes in place and the statements each change takes; where it changes a part in no way, a comment saying so.</summary>
public abstract partial class DatabaseEngine
{
    /// <summary>Whether a table's foreign keys are made with it alone, never added or dropped after.</summary>
    public virtual bool MakesKeysWithTable => false;

    /// <summary>The words adding a column to a table.</summary>
    public virtual string AddsColumn => "ADD COLUMN";

    /// <summary>Whether a routine is named by its signature too, as its overloads are told apart.</summary>
    public virtual bool NamesRoutinesBySignature => false;

    /// <summary>Whether a routine's, view's or trigger's definition is the whole statement that made it, its name and all.</summary>
    public virtual bool KeepsMakingStatement => false;

    /// <summary>The words a sequence is said not to cycle by.</summary>
    public virtual string NoCycle => "NO CYCLE";

    /// <summary>Whether a sequence's type is changed in place.</summary>
    public virtual bool ChangesSequenceType => false;

    /// <summary>Whether a sequence's type and start are set only as it is made, so it is made again to change them.</summary>
    public virtual bool SetsSequenceAsMade => false;

    /// <summary>A table's primary key made as the source's, dropped by its name where it has one and added again.</summary>
    public virtual IReadOnlyList<string> PrimaryKeyChanged(string table, TableShape now, TableShape was)
    {
        string columns = string.Join(", ", now.PrimaryKey.Select(QuotedName));
        string? named = was.PrimaryKeyName is { Length: > 0 } name ? QuotedName(name) : null;
        return [$"ALTER TABLE {table} {string.Join(", ", (was.PrimaryKey.Count > 0 && named is not null ? [$"DROP CONSTRAINT {named}"] : Array.Empty<string>()).Concat(now.PrimaryKey.Count > 0 ? [$"ADD PRIMARY KEY ({columns})"] : []))}"];
    }

    /// <summary>A column changed in place as the source has it.</summary>
    public virtual IReadOnlyList<string> ColumnChanged(string table, ColumnShape was, ColumnShape now, TableShape there) =>
        [$"-- SQLite cannot change the column {now.Name} in place: make the table again with it as the source has it"];

    /// <summary>A foreign key dropped from a table.</summary>
    public virtual string KeyDropped(string table, ForeignKeyShape key) => $"ALTER TABLE {table} DROP CONSTRAINT {QuotedName(key.Name)}";

    /// <summary>An index made from its CREATE's start and the definition the source holds of it past its columns.</summary>
    public virtual string IndexMade(string made, IndexShape index) => $"{made} {index.Definition}";

    /// <summary>An index dropped from a table of a schema.</summary>
    public virtual string IndexDropped(string table, string schema, IndexShape index) => $"DROP INDEX {QuotedName(index.Name)} ON {table}";

    /// <summary>A view made as the source has it from its query, <paramref name="exists"/> where the target has one of its name.</summary>
    public virtual IReadOnlyList<string> ViewMade(string name, string body, bool exists) =>
        [.. exists ? [$"DROP VIEW {name}"] : Array.Empty<string>(), $"CREATE VIEW {name} AS {body}"];

    /// <summary>A routine made as the source has it, its definition's statement replacing it.</summary>
    public virtual IReadOnlyList<string> RoutineMade(string name, RoutineShape routine, string definition, bool exists) => [definition];

    /// <summary>A trigger made as the source has it, its statement replacing it.</summary>
    public virtual IReadOnlyList<string> TriggerMade(string name, string table, string definition, bool exists) =>
        [definition.StartsWith("CREATE TRIGGER", StringComparison.OrdinalIgnoreCase) ? "CREATE OR REPLACE TRIGGER" + definition["CREATE TRIGGER".Length..] : definition];

    /// <summary>A trigger dropped from its table.</summary>
    public virtual string TriggerDropped(string name, string table) => $"DROP TRIGGER {name}";
}
