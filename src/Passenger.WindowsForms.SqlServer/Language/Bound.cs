using Passenger.WindowsForms.SqlServer.Store;

namespace Passenger.WindowsForms.SqlServer.Language;

/// <summary>An expression made SQLite's: its text there, the type SQL Server gives it, and the column it is, where it is one alone.</summary>
internal sealed record Bound(string Sql, SqlType Type, bool IsNull = true)
{
    public Column? Column { get; init; }

    public Table? Table { get; init; }

    /// <summary>Whether it is a column that numbers its rows, one of a query inside this one too.</summary>
    public bool IsIdentity { get => field || Column?.IsIdentity == true; init; }

    /// <summary>How many digits a whole number written out has: beside a decimal it is one of just so many.</summary>
    public int Digits { get; init; }

    /// <summary>What a message calls its type: a number written out with a point is numeric, one made so decimal.</summary>
    public string Called { get; init; } = Type.Name;

    /// <summary>Whether it is told as a value of any type (sql_variant), its own type with it, where it is answered with as it is.</summary>
    public bool IsVariant { get; init; }

    /// <summary>NULL written out, which takes the type of whatever it meets.</summary>
    public bool IsNothing { get; init; }

    /// <summary>The type it brings where it meets another.</summary>
    public SqlType Beside(SqlType other) => Digits > 0 && other.Kind == SqlKind.Decimal ? SqlType.Decimal(Digits, 0) : IsNothing ? other : Type;

    /// <summary>The text with how it compares, where it is one: a column's own is known to SQLite.</summary>
    public string Ordered => Type.IsText ? $"{Sql} {Catalog.Order(Type)}" : Sql;
}

/// <summary>A column of an answer.</summary>
internal sealed record Field(string Name, Bound From)
{
    public SqlType Type => From.Type;

    /// <summary>Added for a data adapter that asked for keys, and not one the app asked for.</summary>
    public bool IsHidden { get; init; }
}

/// <summary>Tables a statement names, each by what it is called there, inside those of the query around it.</summary>
internal sealed class Scope(Scope? outer = null)
{
    /// <summary>The query around it, whose columns a query in brackets beside its tables may name as well.</summary>
    public Scope? Outer => outer;

    public List<(string Name, Table? Table, IReadOnlyList<Field> Fields)> Sources { get; } = [];

    /// <summary>What a grouped query may name outside a sum: the SQLite text of each expression it is grouped by.</summary>
    public HashSet<string>? Groups { get; set; }

    public bool IsInSum { get; set; }

    /// <summary>Whether it is the condition of a query that is bound, where no number is given over its rows.</summary>
    public bool IsCondition { get; set; }

    /// <summary>The names of those that are views of the database itself, which have more columns on a real server.</summary>
    public HashSet<string> Listings { get; } = new(StringComparer.OrdinalIgnoreCase);

    public Bound Find(IReadOnlyList<string> name)
    {
        string last = name[^1];
        List<Bound> found = [.. Sources.Where(each => name.Count == 1 || each.Name.Equals(name[^2], StringComparison.OrdinalIgnoreCase)).SelectMany(source => source.Fields.Where(each => each.Name.Equals(last, StringComparison.OrdinalIgnoreCase)))
            .Select(each => each.From)];
        if (found.Count > 1)
        {
            throw new SqlFault(209, $"Ambiguous column name '{last}'.");
        }
        if (found.Count == 0)
        {
            if (Listings.Count > 0 && (name.Count == 1 || Listings.Contains(name[^2])))
            {
                throw Refusals.Unanswered(string.Join('.', name));
            }
            return outer?.Find(name) ?? throw (name.Count > 1 && !IsKnown(name[^2]) ? new SqlFault(4104, $"The multi-part identifier \"{string.Join('.', name)}\" could not be bound.") : SqlFault.NoColumn(last));
        }
        if (Groups is not null && !IsInSum && !Groups.Contains(found[0].Sql))
        {
            throw new SqlFault(8120, $"Column '{Whole(found[0], last)}' is invalid in the select list because it is not contained in either an aggregate function or the GROUP BY clause.");
        }
        return found[0];
    }

    private string Whole(Bound column, string name) => $"{Sources.First(source => source.Fields.Any(each => ReferenceEquals(each.From, column))).Name}.{column.Column?.Name ?? name}";

    private bool IsKnown(string source) => Sources.Any(each => each.Name.Equals(source, StringComparison.OrdinalIgnoreCase)) || outer?.IsKnown(source) == true;
}
