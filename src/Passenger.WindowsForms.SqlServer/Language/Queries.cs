using System.Globalization;
using Microsoft.SqlServer.TransactSql.ScriptDom;
using Passenger.WindowsForms.SqlServer.Store;

namespace Passenger.WindowsForms.SqlServer.Language;

/// <summary>A query as SQLite takes it, and its answer's columns; each is named c1, c2 and so on there, whatever the app calls it.</summary>
internal sealed record Asked(string Sql, IReadOnlyList<Field> Fields);

/// <summary>Queries made SQLite's.</summary>
internal sealed partial class Binder
{
    private static string Numbered(int at) => $"c{(at + 1).ToString(CultureInfo.InvariantCulture)}";

    public Asked Query(QueryExpression query, Scope? outer)
    {
        if (query.ForClause is not null)
        {
            throw No(query);
        }
        return query switch
        {
            QueryParenthesisExpression { OrderByClause: null, OffsetClause: null } inside => Query(inside.QueryExpression, outer),
            BinaryQueryExpression two => Together(two, outer),
            QuerySpecification one => One(one, outer),
            _ => throw No(query),
        };
    }

    /// <summary>Whether a table is read so that nobody else changes it until the transaction ends.</summary>
    public bool HoldsRows { get; private set; }

    private bool isOnlySought;

    private Asked One(QuerySpecification query, Scope? outer)
    {
        (bool isSought, isOnlySought) = (isOnlySought, false);
        Scope scope = new(outer);
        string from = query.FromClause is null ? string.Empty : $" FROM {string.Join(" CROSS JOIN ", query.FromClause.TableReferences.Select(each => From(each, scope)))}";
        string where = Where(query.WhereClause, scope), group = string.Empty;
        if (query.WindowClause is not null || query.GroupByClause is { } by && (by.All || by.GroupByOption != GroupByOption.None))
        {
            throw No(query);
        }
        if (query.GroupByClause is { } grouped)
        {
            List<Bound> parts = [.. grouped.GroupingSpecifications.Select(each => each is ExpressionGroupingSpecification { Expression: { } one } ? Of(one, scope) : throw No(each))];
            scope.Groups = [.. parts.Select(each => each.Sql)];
            group = $" GROUP BY {string.Join(',', parts.Select(each => each.Ordered))}";
        }
        else if (Sums.Are(query))
        {
            scope.Groups = [];
        }
        bool isOnce = query.UniqueRowFilter == UniqueRowFilter.Distinct;
        if (!isSought && scope.Listings.Count > 0 && query.SelectElements.FirstOrDefault(each => each is SelectStarExpression) is { } star)
        {
            throw No(star);
        }
        List<Field> fields = [.. query.SelectElements.SelectMany(each => Chosen(each, scope))];
        if (session.AsksKeys && outer is null && scope is { Groups: null, Sources: [{ Table: { Primary: { } key } table } source] } && !isOnce)
        {
            fields.AddRange(key.Columns.Where(name => !fields.Any(each => each.From.Column == table.Of(name))).Select(name => source.Fields.First(each => each.From.Column == table.Of(name)) with { IsHidden = true }));
        }
        string having = query.HavingClause is null ? string.Empty : $" HAVING {Test(query.HavingClause.SearchCondition, scope)}";
        if (Puts is not null && outer is null && query.OrderByClause is not null)
        {
            // Put in order before any value is made of them: SQLite makes a row's values as it meets it, and orders what they came to. With a limit it takes the inner query as it stands.
            from = $" FROM (SELECT *{from}{where}{Order(query.OrderByClause, [], scope)} LIMIT -1) AS {Catalog.Quoted(scope.Sources[0].Name)}";
            return new Asked($"SELECT {string.Join(',', fields.Select((each, i) => $"{Puts(i, each.From)} AS {Numbered(i)}"))}{from}", fields);
        }
        string sql = $"SELECT {(isOnce ? "DISTINCT " : string.Empty)}{string.Join(',', fields.Select((each, i) => $"{(Puts is not null && outer is null ? Puts(i, each.From) : isOnce ? each.From.Ordered : each.From.Sql)} AS {Numbered(i)}"))}{from}{where}{group}{having}";
        sql += Order(query.OrderByClause, fields, scope);
        return new Asked(sql + Limit(query.TopRowFilter, query.OffsetClause), fields);
    }

    /// <summary>Whether a query sums up rows, looked for outside its subqueries.</summary>
    private sealed class Sums : TSqlFragmentVisitor
    {
        private bool found;

        public static bool Are(QuerySpecification query)
        {
            Sums looks = new();
            foreach (TSqlFragment? part in (IEnumerable<TSqlFragment?>)[.. query.SelectElements, query.HavingClause, query.OrderByClause])
            {
                part?.Accept(looks);
            }
            return looks.found || query.HavingClause is not null;
        }

        public override void ExplicitVisit(ScalarSubquery node)
        {
        }

        public static bool IsOne(FunctionCall call) => call.OverClause is null && call.FunctionName.Value.ToUpperInvariant() is "COUNT" or "COUNT_BIG" or "SUM" or "AVG" or "MIN" or "MAX";

        public override void Visit(FunctionCall node) => found |= IsOne(node);
    }

    /// <summary>What MERGE calls what it did with a row.</summary>
    public const string Action = "$action";

    /// <summary>The columns a writing statement gives back.</summary>
    public List<Field> Returned(IEnumerable<SelectElement> elements, Scope scope) => [.. elements.SelectMany(each => Chosen(each, scope))];

    private IEnumerable<Field> Chosen(SelectElement element, Scope scope)
    {
        switch (element)
        {
            case SelectStarExpression star:
                if (scope.Sources.Count == 0)
                {
                    throw new SqlFault(263, "Must specify table to select from.");
                }
                List<string> of = [.. star.Qualifier?.Identifiers.Select(each => each.Value) ?? []];
                List<Field> all = [.. scope.Meant(of).SelectMany(each => each.Fields)];
                if (scope.Groups is not null)
                {
                    all.ForEach(each => scope.Find([each.Name]));
                }
                return all.Count > 0 ? all : throw new SqlFault(107, $"The column prefix '{string.Join('.', of)}' does not match with a table name or alias name used in the query.", 15);
            case SelectScalarExpression one:
                Bound bound = Of(one.Expression, scope);
                return [new Field(one.ColumnName?.Value ?? (one.Expression is ColumnReferenceExpression named ? named.MultiPartIdentifier?.Identifiers[^1].Value ?? Action : string.Empty), bound)];
            default:
                throw No(element);
        }
    }

    private string Where(WhereClause? where, Scope scope)
    {
        if (where is null)
        {
            return string.Empty;
        }
        scope.IsCondition = true;
        string test = Test(where.SearchCondition ?? throw No(where), scope);
        scope.IsCondition = false;
        return $" WHERE {test}";
    }

    /// <summary>The rows an UPDATE or a DELETE is for.</summary>
    public string Condition(WhereClause? where, Scope scope) => Where(where, scope);

    /// <summary>What an UPDATE sets a column to, <c>+=</c> and its like among it.</summary>
    public Bound Changed(AssignmentSetClause set, Scope scope)
    {
        Bound value = Of(set.NewValue, scope);
        return set.AssignmentKind == AssignmentKind.Equals ? value : Meet(set.AssignmentKind switch
        {
            AssignmentKind.AddEquals => '+', AssignmentKind.SubtractEquals => '-', AssignmentKind.MultiplyEquals => '*', AssignmentKind.DivideEquals => '/', AssignmentKind.ModEquals => '%', _ => throw No(set),
        }, Of(set.Column, scope), value, set);
    }

    private string Order(OrderByClause? order, IReadOnlyList<Field> fields, Scope? scope)
    {
        if (order is null)
        {
            return string.Empty;
        }
        return $" ORDER BY {string.Join(',', order.OrderByElements.Select(each => $"{By(each.Expression)}{(each.SortOrder == SortOrder.Descending ? " DESC" : string.Empty)}"))}";

        string By(ScalarExpression by)
        {
            if (by is IntegerLiteral number)
            {
                int at = int.Parse(number.Value, CultureInfo.InvariantCulture);
                return at >= 1 && at <= fields.Count ? Placed(at - 1) : throw new SqlFault(108, $"The ORDER BY position number {number.Value} is out of range of the number of items in the select list.", 15);
            }
            if (by is ColumnReferenceExpression { MultiPartIdentifier.Identifiers: [var name] })
            {
                List<int> named = [.. Enumerable.Range(0, fields.Count).Where(i => !fields[i].IsHidden && fields[i].Name.Equals(name.Value, StringComparison.OrdinalIgnoreCase))];
                if (named.Count > 0 && named.All(i => fields[i].From.Sql == fields[named[0]].From.Sql))
                {
                    return Placed(named[0]);
                }
                if (named.Count > 1)
                {
                    throw new SqlFault(209, $"Ambiguous column name '{name.Value}'.");
                }
            }
            return scope is null ? throw new SqlFault(104, "ORDER BY items must appear in the select list if the statement contains a UNION, INTERSECT or EXCEPT operator.", 15) : Of(by, scope).Ordered;
        }

        string Placed(int at) => fields[at].Type.IsText ? $"{Numbered(at)} {Catalog.Order(fields[at].Type)}" : Numbered(at);
    }

    private string Limit(TopRowFilter? top, OffsetClause? offset)
    {
        if (top is not null)
        {
            if (top.Percent || top.WithTies)
            {
                throw No(top);
            }
            return $" LIMIT {Counted(top.Expression, isOffset: false)}";
        }
        if (offset is null)
        {
            return string.Empty;
        }
        if (offset.FetchExpression is IntegerLiteral { Value: "0" })
        {
            throw new SqlFault(10744, "The number of rows provided for a FETCH clause must be greater then zero.", 15);
        }
        return $" LIMIT {(offset.FetchExpression is null ? "-1" : Counted(offset.FetchExpression, isOffset: false))} OFFSET {Counted(offset.OffsetExpression, isOffset: true)}";
    }

    /// <summary>A number of rows, held to being one: SQLite takes what is less than nothing for all of them.</summary>
    private string Counted(ScalarExpression number, bool isOffset)
    {
        ScalarExpression bare = number;
        while (bare is ParenthesisExpression inside)
        {
            bare = inside.Expression;
        }
        if (bare is UnaryExpression { UnaryExpressionType: UnaryExpressionType.Negative, Expression: IntegerLiteral { Value: not "0" } })
        {
            throw Scalars.Rows(-1, isOffset);
        }
        Bound count = Of(number, new Scope());
        if (!count.Type.IsWhole || count.IsNothing)
        {
            throw isOffset ? Scalars.Rows(null, isOffset) : new SqlFault(1060, "The number of rows provided for a TOP or FETCH clauses row count parameter must be an integer.", 15);
        }
        return $"s_rows({Cast(count, SqlType.BigInt).Sql},{(isOffset ? 1 : 0).ToString(CultureInfo.InvariantCulture)})";
    }

    /// <summary>Two queries whose answers are put together, each column in the type both meet in.</summary>
    private Asked Together(BinaryQueryExpression two, Scope? outer)
    {
        (Asked one, Asked other) = (Query(two.FirstQueryExpression, outer), Query(two.SecondQueryExpression, outer));
        if (one.Fields.Count != other.Fields.Count)
        {
            throw new SqlFault(205, "All queries combined using a UNION, INTERSECT or EXCEPT operator must have an equal number of expressions in their target lists.");
        }
        string sign = two.BinaryQueryExpressionType switch { BinaryQueryExpressionType.Union => two.All ? "UNION ALL" : "UNION", BinaryQueryExpressionType.Intersect => "INTERSECT", _ => "EXCEPT" };
        List<SqlType> types = [.. one.Fields.Zip(other.Fields, (a, b) => Meeting([a.From, b.From]))];
        List<Field> fields = [.. one.Fields.Select((each, i) => new Field(each.Name, new Bound(Numbered(i), types[i], sign switch { "EXCEPT" => each.From.IsNull, "INTERSECT" => each.From.IsNull && other.Fields[i].From.IsNull, _ => each.From.IsNull || other.Fields[i].From.IsNull }) { Column = two.BinaryQueryExpressionType == BinaryQueryExpressionType.Union ? null : each.From.Column }))];
        string sql = $"SELECT * FROM ({Side(one)} {sign} {Side(other)})";
        return new Asked(sql + Order(two.OrderByClause, fields, null) + Limit(null, two.OffsetClause), fields);

        string Side(Asked side) => $"SELECT {string.Join(',', side.Fields.Select((each, i) => $"{(Cast(each.From with { Sql = Numbered(i) }, types[i]) with { Type = types[i] }).Ordered} AS {Numbered(i)}"))} FROM ({side.Sql})";
    }

    private Bound Single(ScalarSubquery inner, Scope scope)
    {
        Asked asked = Query(inner.QueryExpression, scope);
        return asked.Fields is [var only] ? new Bound($"(SELECT s_one(c1) FROM ({asked.Sql}))", only.Type)
            : throw new SqlFault(116, "Only one expression can be specified in the select list when the subquery is not introduced with EXISTS.");
    }

    private string Among(InPredicate among, Scope scope)
    {
        Bound one = Of(among.Expression, scope);
        Asked asked = Query(among.Subquery.QueryExpression, scope);
        if (asked.Fields is not [var only])
        {
            throw new SqlFault(116, "Only one expression can be specified in the select list when the subquery is not introduced with EXISTS.");
        }
        SqlType common = SqlType.Compared(one.Beside(only.Type), only.From.Beside(one.Type));
        common = common.IsText ? new SqlType(common.IsWide ? SqlKind.NVarChar : SqlKind.VarChar, SqlType.Max) : common;
        string order = common.IsText ? $" {Catalog.Order(common)}" : string.Empty;
        return $"(({Cast(one, common).Sql}{order}) {(among.NotDefined ? "NOT " : string.Empty)}IN (SELECT {Cast(only.From with { Sql = "c1" }, common).Sql} FROM ({asked.Sql})))";
    }

    public string From(TableReference reference, Scope scope)
    {
        switch (reference)
        {
            case NamedTableReference { TemporalClause: null, TableSampleClause: null } named when List(named.SchemaObject) is { } listing:
                return From(listing, named.Alias?.Value ?? named.SchemaObject.BaseIdentifier.Value, scope);
            case NamedTableReference { TemporalClause: null, TableSampleClause: null } named:
                // Of all that a hint asks for only this changes what an app finds: that nobody writes between its reading and its own writing.
                HoldsRows |= named.TableHints.Any(each => each.HintKind is TableHintKind.UpdLock or TableHintKind.XLock or TableHintKind.TabLockX or TableHintKind.HoldLock or TableHintKind.Serializable or TableHintKind.RepeatableRead);
                Table table = session.Find(named.SchemaObject);
                scope.Name(Session.Whole(named.SchemaObject), table.Bare, named.Alias?.Value);
                return Named(table, named.Alias?.Value ?? table.Bare, scope, named.Alias is null ? scope.Apart(table) : null);
            case VariableTableReference own:
                return Named(session.Own(own), own.Alias?.Value ?? own.Variable.Name, scope);
            case QueryDerivedTable derived:
                Asked asked = Query(derived.QueryExpression, scope.Outer);
                string name = derived.Alias.Value;
                scope.Sources.Add((name, null, Renamed(asked.Fields, derived.Columns, name)));
                return $"({asked.Sql}) AS {Catalog.Quoted(name)}";
            case InlineDerivedTable values:
                (string rows, List<Bound> columns) = Rows([.. values.RowValues.Select(row => (IReadOnlyList<Bound>)[.. row.ColumnValues.Select(each => Of(each, new Scope()))])]);
                scope.Sources.Add((values.Alias.Value, null, Renamed([.. columns.Select(each => new Field(string.Empty, each))], values.Columns, values.Alias.Value)));
                return $"({rows}) AS {Catalog.Quoted(values.Alias.Value)}";
            case UnqualifiedJoin { UnqualifiedJoinType: UnqualifiedJoinType.CrossJoin } both:
                return $"({From(both.FirstTableReference, scope)} CROSS JOIN {From(both.SecondTableReference, scope)})";
            case UnqualifiedJoin { UnqualifiedJoinType: UnqualifiedJoinType.CrossApply or UnqualifiedJoinType.OuterApply } each:
                return Applied(each, scope);
            case JoinParenthesisTableReference inside:
                return From(inside.Join, scope);
            case QualifiedJoin both:
                int before = scope.Sources.Count;
                string one = From(both.FirstTableReference, scope);
                int between = scope.Sources.Count;
                string other = From(both.SecondTableReference, scope);
                int after = scope.Sources.Count;
                string kind = both.QualifiedJoinType switch { QualifiedJoinType.Inner => "JOIN", QualifiedJoinType.LeftOuter => "LEFT JOIN", QualifiedJoinType.RightOuter => "RIGHT JOIN", _ => "FULL JOIN" };
                string on = Test(both.SearchCondition, scope);
                // The side that may meet no row has NULL then, in columns that never hold it too.
                Empty(scope, both.QualifiedJoinType is QualifiedJoinType.LeftOuter or QualifiedJoinType.FullOuter ? between : after, after);
                Empty(scope, before, both.QualifiedJoinType is QualifiedJoinType.RightOuter or QualifiedJoinType.FullOuter ? between : before);
                return $"({one} {kind} {other} ON {on})";
            default:
                throw No(reference);
        }
    }

    /// <summary>A query run for each row of what stands before it (APPLY), which it may name. SQLite has no such join but with a function that
    /// gives rows: the query's own, each packed into one text, are handed to the one that takes a list apart.</summary>
    private string Applied(UnqualifiedJoin each, Scope scope)
    {
        string before = From(each.FirstTableReference, scope);
        (string name, string sql, List<Field> fields) = each.SecondTableReference switch
        {
            QueryDerivedTable query when Query(query.QueryExpression, scope) is { } asked => (query.Alias.Value, asked.Sql, Renamed(asked.Fields, query.Columns, query.Alias.Value)),
            InlineDerivedTable values when Rows([.. values.RowValues.Select(row => (IReadOnlyList<Bound>)[.. row.ColumnValues.Select(one => Of(one, new Scope(scope)))])]) is var rows =>
                (values.Alias.Value, rows.Sql, Renamed([.. rows.Columns.Select(one => new Field(string.Empty, one))], values.Columns, values.Alias.Value)),
            _ => throw No(each.SecondTableReference),
        };
        bool isOuter = each.UnqualifiedJoinType == UnqualifiedJoinType.OuterApply;
        string called = Catalog.Quoted(name);
        scope.Sources.Add((name, null, [.. fields.Select((field, i) => field with
        {
            From = field.From with { Sql = $"s_field({called}.value,{i.ToString(CultureInfo.InvariantCulture)}){(field.Type.IsText ? $" {Catalog.Order(field.Type)}" : string.Empty)}", IsNull = isOuter || field.From.IsNull },
        })]));
        string row = $"s_row({string.Join(',', fields.Select((_, i) => Numbered(i)))})";
        return $"({before} {(isOuter ? "LEFT" : "CROSS")} JOIN json_each((SELECT json_group_array({row}) FROM ({sql}))) AS {called}{(isOuter ? " ON 1" : string.Empty)})";
    }

    private static void Empty(Scope scope, int from, int to)
    {
        for (int i = from; i < to; i++)
        {
            (string name, Table? table, IReadOnlyList<Field> fields) = scope.Sources[i];
            scope.Sources[i] = (name, table, [.. fields.Select(each => each with { From = each.From with { IsNull = true } })]);
        }
    }

    /// <param name="inside">What SQLite is to call it, where that isn't the name.</param>
    public static string Named(Table table, string name, Scope scope, string? inside = null)
    {
        string called = Catalog.Quoted(inside ?? name);
        scope.Sources.Add((name, table, [.. table.Columns.Select(each => new Field(each.Name, new Bound($"{called}.{Catalog.Quoted(each.Name)}", each.Type, each.IsNull) { Column = each, Table = table }))]));
        return $"{Catalog.Quoted(table.Name)} AS {called}";
    }

    private static List<Field> Renamed(IReadOnlyList<Field> fields, IList<Identifier> names, string of) =>
        [.. fields.Select((each, i) => new Field(i < names.Count ? names[i].Value : each.Name, new Bound($"{Catalog.Quoted(of)}.{Numbered(i)}", each.Type, each.From.IsNull) { IsNothing = each.From.IsNothing, IsIdentity = each.From.IsIdentity }))];

    /// <summary>Rows written out, each column in the type its values meet in.</summary>
    public static (string Sql, List<Bound> Columns) Rows(IReadOnlyList<IReadOnlyList<Bound>> rows)
    {
        if (rows.Any(each => each.Count != rows[0].Count))
        {
            throw new SqlFault(10709, "The number of columns for each row in a table value constructor must be the same.");
        }
        List<SqlType> types = [.. rows[0].Select((_, i) => rows.Count == 1 && !rows[0][i].IsNothing ? rows[0][i].Type : Meeting([.. rows.Select(row => row[i])]))];
        // Queries put together may be 500 to SQLite, rows of one list as many as SQL Server takes.
        string sql = $"SELECT {string.Join(',', types.Select((_, i) => $"column{(i + 1).ToString(CultureInfo.InvariantCulture)} AS {Numbered(i)}"))} FROM (VALUES {string.Join(',', rows.Select(row => $"({string.Join(',', row.Select((each, i) => Cast(each, types[i]).Sql))})"))})";
        return (sql, [.. types.Select((type, i) => new Bound(Numbered(i), type, rows.Any(row => row[i].IsNull)) { IsNothing = rows.All(row => row[i].IsNothing) })]);
    }
}
