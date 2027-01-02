using System.Globalization;
using Microsoft.SqlServer.TransactSql.ScriptDom;
using Passenger.WindowsForms.SqlServer.Store;

namespace Passenger.WindowsForms.SqlServer.Language;

/// <summary>SQL Server's functions, each with the types it takes and gives; what they do is <see cref="Scalars"/>'.</summary>
internal sealed partial class Binder
{
    private static readonly SqlType Seven = new(SqlKind.DateTime2, 0, 0, 7), Name = new(SqlKind.NVarChar, 128), PartName = new(SqlKind.NVarChar, 30);

    private Bound Call(FunctionCall call, Scope scope)
    {
        if (call.CallTarget is not null || call.WithinGroupClause is not null)
        {
            throw No(call);
        }
        string name = call.FunctionName.Value.ToUpperInvariant();
        if (call.OverClause is not null || name is "ROW_NUMBER" or "RANK" or "DENSE_RANK")
        {
            return Over(name, call, scope);
        }
        return Sums.IsOne(call) ? OfGroup(name, call, scope) : Call(name, call, call.Parameters, scope);
    }

    /// <summary>A row's number among those of its query, or how many there are, for all of them or for those alike.</summary>
    private Bound Over(string name, FunctionCall call, Scope scope)
    {
        const string All = "COUNT";
        if (call.OverClause is not { } over)
        {
            throw new SqlFault(10753, $"The function '{name}' must have an OVER clause.", 15);
        }
        if (scope.IsCondition)
        {
            throw new SqlFault(4108, "Windowed functions can only appear in the SELECT or ORDER BY clauses.", 15);
        }
        bool isCount = name == All;
        if (over.WindowFrameClause is not null || over.WindowName is not null || !(name is "ROW_NUMBER" or "RANK" or "DENSE_RANK" && call.Parameters.Count == 0 || isCount && over.OrderByClause is null && call.Parameters is [ColumnReferenceExpression { ColumnType: ColumnType.Wildcard }]))
        {
            throw No(call);
        }
        if (!isCount && over.OrderByClause is null)
        {
            throw new SqlFault(4112, $"The function '{name}' must have an OVER clause with ORDER BY.", 15);
        }
        if (over.OrderByClause?.OrderByElements.Any(each => each.Expression is IntegerLiteral) == true)
        {
            throw new SqlFault(5308, "Windowed functions, aggregates and NEXT VALUE FOR functions do not support integer indices as ORDER BY clause expressions.");
        }
        string alike = over.Partitions.Count == 0 ? string.Empty : $"PARTITION BY {string.Join(',', over.Partitions.Select(each => Of(each, scope).Ordered))}";
        string order = over.OrderByClause is null ? string.Empty : $" ORDER BY {string.Join(',', over.OrderByClause.OrderByElements.Select(each => $"{Of(each.Expression, scope).Ordered}{(each.SortOrder == SortOrder.Descending ? " DESC" : string.Empty)}"))}";
        return new Bound($"{name}({(isCount ? "*" : string.Empty)}) OVER ({alike}{order})", isCount ? SqlType.Int : SqlType.BigInt);
    }

    /// <summary>What the server says of itself (SERVERPROPERTY): what LocalDB of SQL Server 2022 would, as far as an app goes by it.</summary>
    private Bound Property(string asked, TSqlFragment call)
    {
        const long Express = 4;
        object value = asked.ToUpperInvariant() switch
        {
            "ENGINEEDITION" => Express, "EDITION" => "Express Edition (64-bit)", "PRODUCTVERSION" => $"{Session.ServerVersion}.6", "PRODUCTMAJORVERSION" => "16", "PRODUCTMINORVERSION" => "0", "PRODUCTLEVEL" => "RTM", "COLLATION" => "SQL_Latin1_General_CP1_CI_AS",
            "ISCLUSTERED" or "ISINTEGRATEDSECURITYONLY" or "ISFULLTEXTINSTALLED" => 0L, "ISLOCALDB" => 1L, "MACHINENAME" or "SERVERNAME" => Environment.MachineName, _ => throw No(call),
        };
        return Value(value, value is long ? SqlType.Int : Name) with { IsVariant = true };
    }

    /// <summary>Whether what a group is summed up by sums up, or asks, by itself.</summary>
    private sealed class Inner : TSqlFragmentVisitor
    {
        private bool found;

        public static bool Is(TSqlFragment part)
        {
            Inner looks = new();
            part.Accept(looks);
            return looks.found;
        }

        public override void Visit(ScalarSubquery node) => found = true;

        public override void Visit(FunctionCall node) => found |= Sums.IsOne(node);
    }

    /// <summary>A function of a whole group.</summary>
    private Bound OfGroup(string name, FunctionCall call, Scope scope)
    {
        bool isCount = name is "COUNT" or "COUNT_BIG", isOnce = call.UniqueRowFilter == UniqueRowFilter.Distinct;
        SqlType counted = name == "COUNT" ? SqlType.Int : SqlType.BigInt;
        if (call.Parameters is not [ScalarExpression given])
        {
            throw new SqlFault(174, $"The {name.ToLowerInvariant()} function requires 1 argument(s).", 15);
        }
        if (given is ColumnReferenceExpression { ColumnType: ColumnType.Wildcard })
        {
            return new Bound("COUNT(*)", counted);
        }
        if (Inner.Is(given))
        {
            throw new SqlFault(130, "Cannot perform an aggregate function on an expression containing an aggregate or a subquery.", 15);
        }
        bool was = scope.IsInSum;
        scope.IsInSum = true;
        Bound one = Of(given, scope);
        scope.IsInSum = was;
        SqlType type = one.Type;
        if (isCount)
        {
            return new Bound($"COUNT({(isOnce ? "DISTINCT " : string.Empty)}{one.Ordered})", counted);
        }
        if (name is "MIN" or "MAX")
        {
            return type.Kind == SqlKind.Bit || type.IsOld ? throw Invalid() : new Bound($"{name}({one.Ordered})", type);
        }
        if (!type.IsNumber || type.Kind == SqlKind.Bit)
        {
            throw Invalid();
        }
        SqlType answer = type.Kind switch
        {
            SqlKind.TinyInt or SqlKind.SmallInt => SqlType.Int,
            SqlKind.SmallMoney => SqlType.Money,
            SqlKind.Real => SqlType.Float,
            SqlKind.Decimal => SqlType.Decimal(38, name == "SUM" ? type.Scale : Math.Max(type.Scale, (byte)6)),
            _ => type,
        };
        return new Bound($"{session.OfGroup(name == "AVG", type, answer)}({(isOnce ? "DISTINCT " : string.Empty)}{one.Sql})", answer);

        SqlFault Invalid() => new(8117, $"Operand data type {type.Name} is invalid for {name.ToLowerInvariant()} operator.");
    }

    private Bound Call(string name, TSqlFragment call, IList<ScalarExpression> given, Scope scope)
    {
        Bound At(int i) => Of(given[i], scope);

        Bound Whole(int i) => Cast(At(i), SqlType.Int);

        // How long an answer may be: as a number written out says, else as long as what it is made from.
        int Long(int i, int most) => given[i] is IntegerLiteral number && int.TryParse(number.Value, CultureInfo.InvariantCulture, out int length) && (most == SqlType.Max || length < most) ? Math.Max(1, length) : given[i] is UnaryExpression ? 1 : most;

        // How long a text is at most with a part of it taken out and another put in.
        int Left(SqlType all, SqlType with)
        {
            int most = all.IsWide ? SqlType.LongestWide : SqlType.Longest;
            return all.IsMax || with.IsMax ? SqlType.Max : Written(given[1]) is { } start && Written(given[2]) is { } count && start <= all.Length ? (int)Math.Clamp(all.Length - Math.Min(count, all.Length - start + 1) + with.Length, 1, most) : most;
        }

        static long? Written(ScalarExpression number) => number switch { IntegerLiteral one when long.TryParse(one.Value, CultureInfo.InvariantCulture, out long value) => value, UnaryExpression { UnaryExpressionType: UnaryExpressionType.Negative } less => -Written(less.Expression), _ => null };

        void Counts(int i)
        {
            if (given[i] is UnaryExpression { UnaryExpressionType: UnaryExpressionType.Negative, Expression: IntegerLiteral })
            {
                throw new SqlFault(536, $"Invalid length parameter passed to the {name.ToLowerInvariant()} function.");
            }
        }

        void Takes(int least, int? most = null)
        {
            if (given.Count < least || given.Count > (most ?? least))
            {
                throw most is null || most == least ? new SqlFault(174, $"The {name.ToLowerInvariant()} function requires {least.ToString(CultureInfo.InvariantCulture)} argument(s).", 15)
                    : new SqlFault(189, $"The {name.ToLowerInvariant()} function requires {least.ToString(CultureInfo.InvariantCulture)} to {most.Value.ToString(CultureInfo.InvariantCulture)} arguments.", 15);
            }
        }

        switch (name)
        {
            case "GETDATE":
                return Value(session.Now(SqlType.DateTime), SqlType.DateTime, isNull: false);
            case "SYSDATETIME":
                return Value(session.Now(Seven), Seven, isNull: false);
            case "GETUTCDATE":
                return Value(session.Now(SqlType.DateTime, isUniversal: true), SqlType.DateTime, isNull: false);
            case "SYSUTCDATETIME":
                return Value(session.Now(Seven, isUniversal: true), Seven, isNull: false);
            case "SCOPE_IDENTITY":
                return Value(session.ScopeIdentity, SqlType.Identity);
            case "IDENT_CURRENT" when given is [StringLiteral table]:
                return Value(Object(table.Value, call) is { } counted && session.Catalog.LastNumber(counted.Name) is { } last ? Numbers.Decimal(last, SqlType.Identity) : null, SqlType.Identity);
            case "SERVERPROPERTY" when given is [StringLiteral asked]:
                return Property(asked.Value, call);
            case "ERROR_NUMBER":
                return Value((long?)session.Caught?.Number, SqlType.Int);
            case "ERROR_SEVERITY":
                return Value((long?)session.Caught?.Grade, SqlType.Int);
            case "ERROR_STATE":
                return Value((long?)session.Caught?.State, SqlType.Int);
            case "ERROR_LINE":
                return Value((long?)session.Caught?.Line, SqlType.Int);
            case "ERROR_PROCEDURE":
                return Value(session.Caught?.Procedure is { Length: > 0 } procedure ? procedure : null, Name);
            case "ERROR_MESSAGE":
                return Value(session.Caught?.Message, new SqlType(SqlKind.NVarChar, 4000));
            case "XACT_STATE":
                return Value(session.State, Small);
            case "FULLTEXTSERVICEPROPERTY":
                Takes(1);
                return Value(0L, SqlType.Int);
            case "DB_NAME" when given.Count == 0:
                return Value(session.Database, Name);
            case "NEWID":
                return new Bound("s_newid()", new SqlType(SqlKind.UniqueIdentifier), false);
            case "PI":
                return Value(Math.PI, SqlType.Float, isNull: false);
            case "ISNULL":
                Takes(2);
                (Bound first, Bound second) = (At(0), At(1));
                SqlType type = first.IsNothing ? second.Type : first.Type;
                return new Bound($"coalesce({Cast(first, type).Sql},{Cast(second, type, isAsked: type.IsText).Sql})", type, second.IsNull);
            case "LEN":
                Takes(1);
                Bound measured = Texted(At(0));
                return new Bound(Function(name, measured), measured.Type is { IsMax: true, IsText: true } ? SqlType.BigInt : SqlType.Int);
            case "DATALENGTH":
                Takes(1);
                Bound sized = At(0);
                return new Bound(sized.Type.IsText || sized.Type.IsBinary ? Function(name, sized) : $"CASE WHEN {sized.Sql} IS NOT NULL THEN {(sized.Type.Kind is SqlKind.Decimal or SqlKind.Time or SqlKind.DateTime2 ? throw No(call) : Size(sized.Type)).ToString(CultureInfo.InvariantCulture)} END", sized.Type.IsMax ? SqlType.BigInt : SqlType.Int);
            case "SUBSTRING":
                Takes(3);
                Counts(2);
                Bound cut = At(0).Type.IsBinary ? At(0) : Texted(At(0));
                return new Bound(Function(name, cut, Whole(1), Whole(2)), cut.Type with { Kind = Varying(cut.Type), Length = cut.Type.IsMax ? SqlType.Max : Long(2, cut.Type.Length) });
            case "LEFT" or "RIGHT":
                Takes(2);
                Counts(1);
                Bound side = Texted(At(0));
                return new Bound(Function(name, side, Whole(1)), side.Type with { Kind = Varying(side.Type), Length = side.Type.IsMax ? SqlType.Max : Long(1, side.Type.Length) });
            case "UPPER" or "LOWER" or "LTRIM" or "RTRIM" or "TRIM" or "REVERSE":
                Takes(1);
                Bound changed = Texted(At(0));
                return new Bound(Function(name, changed), changed.Type with { Kind = Varying(changed.Type) });
            case "REPLACE":
                Takes(3);
                List<Bound> three = Alike([At(0), At(1), At(2)]);
                SqlType replaced = three[0].Type.IsMax ? three[0].Type : three[0].Type with { Length = three[0].Type.IsWide ? SqlType.LongestWide : SqlType.Longest };
                return new Bound(Function(name, [.. three, new Bound((replaced.IsMax ? int.MaxValue : replaced.Length).ToString(CultureInfo.InvariantCulture), SqlType.Int)]), replaced);
            case "CHARINDEX":
                Takes(2, 3);
                List<Bound> pair = Alike([At(0), At(1)]);
                return new Bound(Function(name, [.. pair, given.Count > 2 ? Whole(2) : new Bound("0", SqlType.Int)]), SqlType.Int);
            case "PATINDEX":
                Takes(2);
                return new Bound(Function(name, [.. Alike([At(0), At(1)])]), SqlType.Int);
            case "REPLICATE":
                Takes(2);
                Bound repeated = Texted(At(0));
                int most = repeated.Type.IsWide ? SqlType.LongestWide : SqlType.Longest;
                return new Bound(Function(name, repeated, Whole(1), new Bound((repeated.Type.IsMax ? int.MaxValue : most).ToString(CultureInfo.InvariantCulture), SqlType.Int)), repeated.Type with { Kind = Varying(repeated.Type), Length = repeated.Type.IsMax ? SqlType.Max : given[1] is IntegerLiteral ? Math.Clamp(repeated.Type.Length * Long(1, most), 1, most) : most });
            case "SPACE":
                Takes(1);
                return new Bound(Function(name, Whole(0)), new SqlType(SqlKind.VarChar, Long(0, SqlType.Longest)));
            case "STUFF":
                Takes(4);
                List<Bound> stuffed = Alike([At(0), At(3)]);
                return new Bound(Function(name, stuffed[0], Whole(1), Whole(2), stuffed[1] with { Sql = $"coalesce({stuffed[1].Sql},'')" }), stuffed[0].Type with { Kind = Varying(stuffed[0].Type), Length = Left(stuffed[0].Type, stuffed[1].Type) });
            case "CHAR" or "NCHAR":
                Takes(1);
                return new Bound(Function(name, Whole(0)), new SqlType(name == "CHAR" ? SqlKind.Char : SqlKind.NChar, 1));
            case "ASCII" or "UNICODE":
                Takes(1);
                return new Bound(Function(name, Texted(At(0))), SqlType.Int);
            case "STR":
                Takes(1, 3);
                return new Bound(Function(name, Cast(At(0), SqlType.Float), given.Count > 1 ? Whole(1) : new Bound("10", SqlType.Int), given.Count > 2 ? Whole(2) : new Bound("0", SqlType.Int)), new SqlType(SqlKind.VarChar, given.Count > 1 ? Long(1, SqlType.Longest) : 10));
            case "QUOTENAME":
                Takes(1);
                return new Bound(Function(name, Cast(At(0), Name)), new SqlType(SqlKind.NVarChar, 258));
            case "CONCAT":
                Takes(2, 254);
                List<Bound> joined = Alike([.. given.Select((_, i) => At(i))]);
                int together = joined.Sum(each => each.IsNothing ? 0 : each.Type.Length), longest = joined[0].Type.IsWide ? SqlType.LongestWide : SqlType.Longest;
                bool isEndless = joined.Any(each => each.Type.IsMax);
                Bound one = new($"({string.Join("||", joined.Select(each => $"coalesce({each.Sql},'')"))})", joined[0].Type with { Length = isEndless ? SqlType.Max : Math.Min(longest, together) }, false);
                return !isEndless && together > longest ? Ended(one) : one;
            case "ISNUMERIC" or "ISDATE":
                Takes(1);
                return new Bound($"coalesce({Function(name, Cast(At(0), SqlType.LongText))},0)", SqlType.Int);
            case "ABS" or "SIGN" or "CEILING" or "FLOOR":
                Takes(1);
                Bound number = Numbered(At(0), call);
                // A sign is a whole one before the point, whatever room the number has there.
                SqlType kept = number.Type.Kind != SqlKind.Decimal ? number.Type : name is "CEILING" or "FLOOR" ? SqlType.Decimal(number.Type.Precision, 0) : name == "SIGN" ? SqlType.Decimal(Math.Max(number.Type.Precision, number.Type.Scale + 1), number.Type.Scale) : number.Type;
                return new Bound(Function(name, number, Said(name == "SIGN" ? kept : number.Type)), kept);
            case "ROUND":
                Takes(2, 3);
                Bound rounded = Numbered(At(0), call);
                return new Bound(Function(name, rounded, Whole(1), given.Count > 2 ? Whole(2) : new Bound("0", SqlType.Int), Said(rounded.Type)), rounded.Type);
            case "POWER":
                Takes(2);
                Bound raised = Numbered(At(0), call);
                SqlType power = raised.Type.Kind == SqlKind.Decimal ? SqlType.Decimal(38, raised.Type.Scale) : raised.Type;
                return Cast(new Bound(Function(name, Cast(raised, SqlType.Float), Cast(At(1), SqlType.Float)), SqlType.Float), power);
            case "SQRT" or "SQUARE" or "EXP" or "LOG" or "LOG10" or "SIN" or "COS" or "TAN":
                Takes(1);
                return new Bound(Function(name, Cast(At(0), SqlType.Float)), SqlType.Float);
            case "DATEADD":
                Takes(3);
                Bound to = At(2).Type.IsMoment ? At(2) : Cast(At(2), SqlType.DateTime);
                return new Bound(Function(name, new Bound(Text(PartOf(given[0], name)), Name), Cast(At(1), SqlType.Int, isAsked: true), to, Said(to.Type)), to.Type);
            case "DATEDIFF":
                Takes(3);
                (Bound from, Bound until) = (Momentary(At(1)), Momentary(At(2)));
                return new Bound(Function(name, new Bound(Text(PartOf(given[0], name)), Name), from, Said(from.Type), until, Said(until.Type)), SqlType.Int);
            case "DATEPART" or "DATENAME":
                Takes(2);
                Bound moment = Momentary(At(1));
                return new Bound(Function(name, new Bound(Text(PartOf(given[0], name)), Name), moment, Said(moment.Type)), name == "DATEPART" ? SqlType.Int : PartName);
            case "YEAR" or "MONTH" or "DAY":
                Takes(1);
                Bound day = Momentary(At(0));
                return new Bound(Function("DATEPART", new Bound(Text(name.ToLowerInvariant()), Name), day, Said(day.Type)), SqlType.Int);
            case "EOMONTH":
                Takes(1, 2);
                return new Bound(Function(name, Cast(At(0), SqlType.Date), given.Count > 1 ? Whole(1) : new Bound("0", SqlType.Int)), SqlType.Date);
            case "DATEFROMPARTS":
                Takes(3);
                return new Bound(Function(name, Whole(0), Whole(1), Whole(2)), SqlType.Date);
            default:
                if (LookUp(name, call, given, scope) is { } found)
                {
                    return found;
                }
                throw IsServers(name) ? No(call) : new SqlFault(195, $"'{((FunctionCall)call).FunctionName.Value}' is not a recognized built-in function name.", 15);
        }
    }

    /// <summary>Functions SQL Server has that aren't answered here: refused as such, never as a name it doesn't know.</summary>
    private static bool IsServers(string name) => name is "FORMAT" or "STRING_AGG" or "STRING_SPLIT" or "STDEV" or "STDEVP" or "VAR" or "VARP" or "CHECKSUM" or "CHECKSUM_AGG" or "GROUPING" or "RAND" or "OBJECT_ID" or "OBJECT_NAME" or "COL_LENGTH" or "HASHBYTES"
        or "SUSER_NAME" or "SUSER_SNAME" or "USER_NAME" or "HOST_NAME" or "APP_NAME" or "SERVERPROPERTY" or "DATABASEPROPERTYEX" or "NEWSEQUENTIALID" or "SOUNDEX" or "DIFFERENCE" or "TRANSLATE" or "CONCAT_WS" or "CHOOSE" or "GREATEST" or "LEAST"
        or "DATETIMEFROMPARTS" or "DATETIME2FROMPARTS" or "TIMEFROMPARTS" or "SWITCHOFFSET" or "TODATETIMEOFFSET" or "SYSDATETIMEOFFSET" or "DATETRUNC" or "DATEDIFF_BIG" or "ACOS" or "ASIN" or "ATAN" or "ATN2" or "COT" or "DEGREES" or "RADIANS"
        or "PARSENAME" or "ERROR_MESSAGE" or "ERROR_NUMBER" or "ROWCOUNT_BIG" or "DB_ID" or "DB_NAME" or "SCHEMA_NAME" or "SCHEMA_ID" or "OBJECT_SCHEMA_NAME" or "TYPE_NAME" or "COL_NAME" or "IDENT_CURRENT" or "IDENT_SEED" or "IDENT_INCR" or "COMPRESS" or "DECOMPRESS" or "JSON_VALUE" or "JSON_QUERY" or "ISJSON" or "BINARY_CHECKSUM" or "FORMATMESSAGE" or "STRING_ESCAPE";

    private static string Function(string name, params IReadOnlyList<Bound> given) => $"s_call({Text(name)},{((given.Count > 0 && given[0].Type.IsWide) ? 1 : 0).ToString(CultureInfo.InvariantCulture)}{string.Concat(given.Select(each => $",{each.Sql}"))})";

    /// <summary>A text put together of others, cut where its type ends, without a word, as SQL Server does.</summary>
    private static Bound Ended(Bound whole) => whole with { Sql = Function("LEFT", whole, new Bound(whole.Type.Length.ToString(CultureInfo.InvariantCulture), SqlType.Int)) };

    private static Bound Said(SqlType type) => new(Text(type.ToString()), Name);

    private static SqlKind Varying(SqlType type) => type.Kind switch { SqlKind.Char or SqlKind.Text => SqlKind.VarChar, SqlKind.NChar or SqlKind.NText => SqlKind.NVarChar, SqlKind.Binary or SqlKind.Image => SqlKind.VarBinary, _ => type.Kind };

    private static Bound Texted(Bound one)
    {
        if (one.Type.IsText)
        {
            return one with { Type = one.Type.IsOld ? new SqlType(Varying(one.Type), SqlType.Max) : one.Type };
        }
        // How long a value of each type may be written out, as a server has it.
        int room = one.Type.Kind switch { SqlKind.Bit => 1, SqlKind.TinyInt => 4, SqlKind.SmallInt => 6, SqlKind.Int => 12, SqlKind.BigInt => 24, SqlKind.Decimal => 41, SqlKind.Float or SqlKind.Real => 23, _ => one.Type.IsBinary ? one.Type.Length : 40 };
        return Cast(one, new SqlType(SqlKind.VarChar, room), isAsked: one.Type.IsBinary);
    }

    /// <summary>Texts made one kind, wide where any is.</summary>
    private static List<Bound> Alike(IReadOnlyList<Bound> all)
    {
        List<Bound> texts = [.. all.Select(each => each.IsNothing ? each with { Type = new SqlType(SqlKind.VarChar, 1) } : Texted(each))];
        bool isWide = texts.Any(each => each.Type.IsWide);
        return [.. texts.Select(each => each with { Type = each.Type with { Kind = isWide ? SqlKind.NVarChar : SqlKind.VarChar } })];
    }

    /// <summary>A number as the functions of numbers take one: in the largest type of its kind.</summary>
    private static Bound Numbered(Bound one, TSqlFragment call) => one.Type.Kind switch
    {
        SqlKind.TinyInt or SqlKind.SmallInt => Cast(one, SqlType.Int),
        SqlKind.SmallMoney => Cast(one, SqlType.Money),
        SqlKind.Real or SqlKind.Bit => Cast(one, SqlType.Float),
        _ => one.Type.IsNumber ? one : one.Type.IsText || one.IsNothing ? Cast(one, SqlType.Float) : throw No(call),
    };

    private static Bound Momentary(Bound one) => one.Type.IsMoment ? one : one.Type.IsText ? Cast(one, Seven) : Cast(one, SqlType.DateTime);

    private static string PartOf(ScalarExpression named, string function)
    {
        string name = named.FirstTokenIndex == named.LastTokenIndex ? named.ScriptTokenStream[named.FirstTokenIndex].Text : string.Empty;
        return Moments.PartOf(name) ?? throw new SqlFault(155, $"'{name}' is not a recognized {function.ToLowerInvariant()} option.", 15);
    }
}
