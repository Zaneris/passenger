namespace Passenger.WindowsForms.SqlServer.Store;

/// <summary>The one name the store has for a table, a procedure, a trigger or a rule and the schema it is in: the bare name in dbo, as in a file of any version, and in another
/// schema that one before it.</summary>
internal static class InSchema
{
    public const string Usual = "dbo";

    /// <summary>What no name an app gives is written with.</summary>
    private const char Apart = '\u001E';

    public static string Of(string schema, string name) => schema.Equals(Usual, StringComparison.OrdinalIgnoreCase) ? name : $"{schema}{Apart}{name}";

    public static string Bare(string kept) => kept[(kept.IndexOf(Apart, StringComparison.Ordinal) + 1)..];

    public static string Schema(string kept) => kept.IndexOf(Apart, StringComparison.Ordinal) is > 0 and var at ? kept[..at] : Usual;

    /// <summary>The name with its schema, as most of SQL Server's messages have it.</summary>
    public static string Shown(string kept) => $"{Schema(kept)}.{Bare(kept)}";

    /// <summary>The name with its schema where that isn't dbo.</summary>
    public static string Said(string kept) => kept.Replace(Apart, '.');
}
