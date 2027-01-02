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

    private readonly Dictionary<string, (string Written, bool IsAlias)> named = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Holds a table to a name that no other beside it has: two of one name in two schemas are told apart only by an alias.</summary>
    public void Name(string written, string bare, string? alias)
    {
        if (!named.TryAdd(alias ?? bare, (written, alias is not null)))
        {
            (string other, bool isAlias) = named[alias ?? bare];
            throw (alias, isAlias) switch
            {
                (not null, true) => new SqlFault(1011, $"The correlation name '{alias}' is specified multiple times in a FROM clause."),
                (null, false) => new SqlFault(1013, $"The objects \"{written}\" and \"{other}\" in the FROM clause have the same exposed names. Use correlation names to distinguish them."),
                _ => new SqlFault(1012, $"The correlation name '{alias ?? bare}' has the same exposed name as table '{(alias is null ? written : other)}'."),
            };
        }
    }

    /// <summary>What SQLite is to call a table whose bare name a query around this one has for another's, of another schema: a column of either may be named here by its schema, which SQLite knows
    /// nothing of. Null where the name will do.</summary>
    public string? Apart(Table table)
    {
        int around = 0;
        bool isTwice = false;
        for (Scope? each = outer; each is not null; each = each.Outer)
        {
            around++;
            isTwice |= each.Sources.Exists(source => source.Table is { } other && other != table && source.Name.Equals(table.Bare, StringComparison.OrdinalIgnoreCase));
        }
        return isTwice ? $"{Catalog.Own}{around}{table.Name}" : null;
    }

    /// <summary>The tables that what stands before a column's name, or a star, may mean: all where nothing does.</summary>
    public IEnumerable<(string Name, Table? Table, IReadOnlyList<Field> Fields)> Meant(IReadOnlyList<string> before) => Sources.Where(each => before.Count == 0
        || each.Name.Equals(before[^1], StringComparison.OrdinalIgnoreCase) && (before.Count == 1 || each.Table is null || each.Table.Schema.Equals(before[^2], StringComparison.OrdinalIgnoreCase)));

    public Bound Find(IReadOnlyList<string> name)
    {
        string last = name[^1];
        List<Bound> found = [.. Meant([.. name.SkipLast(1)]).SelectMany(source => source.Fields.Where(each => each.Name.Equals(last, StringComparison.OrdinalIgnoreCase)))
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
            return outer?.Find(name) ?? throw (name.Count > 1 && !IsKnown([.. name.SkipLast(1)]) ? new SqlFault(4104, $"The multi-part identifier \"{string.Join('.', name)}\" could not be bound.") : SqlFault.NoColumn(last));
        }
        if (Groups is not null && !IsInSum && !Groups.Contains(found[0].Sql))
        {
            throw new SqlFault(8120, $"Column '{Whole(found[0], last)}' is invalid in the select list because it is not contained in either an aggregate function or the GROUP BY clause.");
        }
        return found[0];
    }

    private string Whole(Bound column, string name)
    {
        string called = Sources.First(source => source.Fields.Any(each => ReferenceEquals(each.From, column))).Name;
        return $"{(named.TryGetValue(called, out (string Written, bool IsAlias) one) && !one.IsAlias ? one.Written : called)}.{column.Column?.Name ?? name}";
    }

    private bool IsKnown(IReadOnlyList<string> source) => Meant(source).Any() || outer?.IsKnown(source) == true;
}
