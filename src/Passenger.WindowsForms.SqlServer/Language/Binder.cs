using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text;
using Microsoft.SqlServer.TransactSql.ScriptDom;
using Passenger.WindowsForms.SqlServer.Store;

namespace Passenger.WindowsForms.SqlServer.Language;

/// <summary>Makes an expression of SQL Server's language SQLite's, by its types: every meeting of two types is SQL Server's own, spelled out
/// as a conversion, and every sum of numbers a function of ours. What it doesn't know it refuses by its name.</summary>
internal sealed partial class Binder(Session session)
{
    /// <summary>The values the statement's text leaves out, in the order of their marks.</summary>
    public List<object?> Given { get; } = [];

    private readonly Dictionary<(Type? Of, object Value), int> marks = [];

    /// <summary>The refusal of a part of a statement, told by its own words.</summary>
    public static SqlFault No(TSqlFragment part)
    {
        const int Most = 120;
        StringBuilder text = new();
        for (int i = part.FirstTokenIndex; i >= 0 && i <= part.LastTokenIndex && text.Length <= Most; i++)
        {
            text.Append(part.ScriptTokenStream[i].TokenType == TSqlTokenType.WhiteSpace ? " " : part.ScriptTokenStream[i].Text);
        }
        return Refusals.Unanswered(text.Length > Most ? $"{text.ToString(0, Most)}…" : text.ToString(), part.StartLine);
    }

    /// <summary>What becomes of each value of a query's rows, where they are kept and not answered with.</summary>
    public Func<int, Bound, string>? Puts { get; init; }

    /// <summary>Whether values stand in the text itself, as in a rule a table keeps.</summary>
    public bool IsInline { get; init; }

    public Bound Value(object? value, SqlType type, bool isNull = true)
    {
        if (IsInline)
        {
            return new Bound(value switch { null => "NULL", string text => Text(text), byte[] bytes => $"X'{Convert.ToHexString(bytes)}'", double number => number.ToString("E17", CultureInfo.InvariantCulture), _ => Convert.ToString(value, CultureInfo.InvariantCulture)! }, type, isNull);
        }
        // The same value is the same mark: what a query is grouped by is known again by its text.
        (Type?, object) mark = Mark(value);
        if (!marks.TryGetValue(mark, out int at) || at >= Given.Count || !Mark(Given[at]).Equals(mark))
        {
            at = Given.Count;
            Given.Add(value);
            marks[mark] = at;
        }
        return new Bound($"?{(at + 1).ToString(CultureInfo.InvariantCulture)}", type, isNull);
    }

    private static (Type? Of, object Value) Mark(object? value) => (value?.GetType(), value switch { null => 0, double number => BitConverter.DoubleToInt64Bits(number), byte[] { Length: <= SqlType.Longest } bytes => Convert.ToHexString(bytes), _ => value });

    /// <summary>A text within a statement's own, which SQLite reads as far as its first NUL: one with such a letter stands there as its bytes.</summary>
    private static string Text(string text) => text.Contains('\0', StringComparison.Ordinal) ? $"CAST(X'{Convert.ToHexString(Units.Stored(text))}' AS TEXT)" : $"'{text.Replace("'", "''", StringComparison.Ordinal)}'";

    /// <summary>An expression made another type, as SQL Server does by itself, or as a cast asks.</summary>
    public static Bound Cast(Bound source, SqlType to, bool isAsked = false, int style = 0, bool isTried = false)
    {
        if (source.Type == to && !source.IsNothing)
        {
            return isAsked ? source with { Digits = 0, Called = to.Name, IsVariant = false } : source;
        }
        if (source.IsNothing)
        {
            return source with { Type = to, IsNothing = false, Digits = 0 };
        }
        if (!Conversions.Can(source.Type, to, isAsked))
        {
            throw isAsked ? new SqlFault(529, $"Explicit conversion from data type {source.Type.Name} to {to.Name} is not allowed.")
                : Conversions.Can(source.Type, to, isAsked: true) ? new SqlFault(257, $"Implicit conversion from data type {source.Type.Name} to {to.Name} is not allowed. Use the CONVERT function to run this query.")
                : new SqlFault(206, $"Operand type clash: {source.Type.Name} is incompatible with {to.Name}");
        }
        bool isAlready = source.Type.Kind == to.Kind && to is { IsText: true, IsFilled: false } or { IsBinary: true, IsFilled: false } && (to.IsMax || source.Type.Length <= to.Length && !source.Type.IsMax)
            || source.Type.Kind == to.Kind && to.Kind is SqlKind.DateTime2 or SqlKind.Time && source.Type.Scale <= to.Scale
            || source.Type is { IsWhole: true } && to is { IsWhole: true } && source.Type.Kind >= to.Kind || source.Type.Kind == SqlKind.SmallMoney && to.Kind == SqlKind.Money
            || source.Type is { Kind: SqlKind.VarChar or SqlKind.Char } && to is { Kind: SqlKind.NVarChar } && (to.IsMax || source.Type.Length <= to.Length && !source.Type.IsMax);
        string sql = isAlready ? source.Sql : $"s_{(isTried ? "try" : "cast")}({source.Sql},{Text(source.Type.ToString())},{Text(to.ToString())},{style.ToString(CultureInfo.InvariantCulture)})";
        return new Bound(sql, to, source.IsNull || isAsked || isTried);
    }

    public Bound Of(ScalarExpression expression, Scope scope)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (expression is PrimaryExpression { Collation: not null })
        {
            throw No(expression);
        }
        // What a query is grouped by may be named as a whole, whatever columns are in it.
        if (scope is { Groups: { Count: > 0 } groups, IsInSum: false } && expression is not (ColumnReferenceExpression or Literal))
        {
            int before = Given.Count;
            scope.Groups = null;
            Bound whole = Part(expression, scope);
            scope.Groups = groups;
            if (groups.Contains(whole.Sql))
            {
                return whole;
            }
            Given.RemoveRange(before, Given.Count - before);
        }
        return Part(expression, scope);
    }

    private Bound Part(ScalarExpression expression, Scope scope)
    {
        switch (expression)
        {
            case ParenthesisExpression inside:
                return Of(inside.Expression, scope) is var bound && bound.Sql.StartsWith('(') ? bound : bound with { Sql = $"({bound.Sql})", Column = null };
            case NullLiteral:
                return new Bound("NULL", SqlType.Int) { IsNothing = true };
            case StringLiteral text:
                // One without an N has the letters of its code page alone, and what is nearest for any other.
                string written = text.IsNational ? text.Value : Collation.Narrow(text.Value);
                return Value(written, new SqlType(text.IsNational ? SqlKind.NVarChar : SqlKind.VarChar, Room(written.Length, text.IsNational)), isNull: false);
            case IntegerLiteral number:
                BigInteger whole = BigInteger.Parse(number.Value, CultureInfo.InvariantCulture);
                int digits = whole.ToString(CultureInfo.InvariantCulture).Length;
                return whole <= int.MaxValue ? new Bound(number.Value, SqlType.Int, false) { Digits = digits } : Number(whole, SqlType.Decimal(digits, 0));
            case NumericLiteral number:
                string[] parts = number.Value.Split('.');
                string before = parts[0].TrimStart('0'), after = parts.Length > 1 ? parts[1] : string.Empty;
                return Number(BigInteger.Parse($"0{before}{after}", CultureInfo.InvariantCulture), SqlType.Decimal(Math.Max(1, before.Length + after.Length), after.Length)) with { Called = "numeric" };
            case RealLiteral number:
                return Value(double.Parse(number.Value, CultureInfo.InvariantCulture), SqlType.Float, isNull: false);
            case MoneyLiteral money:
                return Value(Conversions.To(money.Value, SqlType.LongText, SqlType.Money), SqlType.Money, isNull: false);
            case BinaryLiteral bytes:
                string figures = bytes.Value[2..];
                byte[] all = Convert.FromHexString(figures.Length % 2 == 0 ? figures : $"0{figures}");
                return Value(all, new SqlType(SqlKind.VarBinary, Room(all.Length, isWide: false)), isNull: false);
            case VariableReference variable when session.Gathers(variable.Name) is { } at:
                return new Bound($"s_get({at.ToString(CultureInfo.InvariantCulture)})", session.Variable(variable.Name).Type);
            case VariableReference variable:
                (SqlType kind, object? value) = session.Variable(variable.Name);
                return Value(value, kind);
            case GlobalVariableExpression global:
                return Global(global);
            case ColumnReferenceExpression { ColumnType: ColumnType.Regular } column:
                return scope.Find([.. column.MultiPartIdentifier.Identifiers.Select(each => each.Value)]);
            case ColumnReferenceExpression { ColumnType: ColumnType.PseudoColumnAction }:
                return scope.Find([Action]);
            case UnaryExpression unary:
                return Unary(unary, scope);
            case BinaryExpression two:
                return Meet(two, Of(two.FirstExpression, scope), Of(two.SecondExpression, scope));
            case CastCall cast:
                return Cast(Of(cast.Parameter, scope), TypeOf(cast.DataType, SqlType.Of), isAsked: true);
            case ConvertCall convert:
                return Converted(Of(convert.Parameter, scope), TypeOf(convert.DataType, SqlType.Of), convert.Style, isTried: false);
            case TryCastCall cast:
                return Cast(Of(cast.Parameter, scope), TypeOf(cast.DataType, SqlType.Of), isAsked: true, isTried: true);
            case TryConvertCall convert:
                return Converted(Of(convert.Parameter, scope), TypeOf(convert.DataType, SqlType.Of), convert.Style, isTried: true);
            case SearchedCaseExpression chosen:
                return Choice([.. chosen.WhenClauses.Select(each => (Test(each.WhenExpression, scope), Of(each.ThenExpression, scope)))], chosen.ElseExpression is null ? null : Of(chosen.ElseExpression, scope));
            case SimpleCaseExpression chosen:
                return Choice([.. chosen.WhenClauses.Select(each => (Compare("=", Of(chosen.InputExpression, scope), Of(each.WhenExpression, scope)), Of(each.ThenExpression, scope)))], chosen.ElseExpression is null ? null : Of(chosen.ElseExpression, scope));
            case IIfCall chosen:
                return Choice([(Test(chosen.Predicate, scope), Of(chosen.ThenExpression, scope))], Of(chosen.ElseExpression, scope));
            case CoalesceExpression first:
                return First([.. first.Expressions.Select(each => Of(each, scope))]);
            case NullIfExpression two:
                Bound one = Of(two.FirstExpression, scope);
                return new Bound($"CASE WHEN {Compare("=", one, Of(two.SecondExpression, scope))} THEN NULL ELSE {one.Sql} END", one.Type);
            case ScalarSubquery inner:
                return Single(inner, scope);
            case ParameterlessCall { ParameterlessCallType: ParameterlessCallType.CurrentTimestamp }:
                return Value(session.Now(SqlType.DateTime), SqlType.DateTime, isNull: false);
            case LeftFunctionCall left:
                return Call("LEFT", left, left.Parameters, scope);
            case RightFunctionCall right:
                return Call("RIGHT", right, right.Parameters, scope);
            case FunctionCall call:
                return Call(call, scope);
            default:
                throw No(expression);
        }
    }

    private Bound Number(BigInteger number, SqlType type) => type.Precision > 38 ? throw new SqlFault(1007, $"The number '{number}' is out of the range for numeric representation (maximum precision 38).", 15) : Value(Numbers.Decimal(number, type), type, isNull: false);

    /// <summary>A length a type can have: one at least, and max past the longest.</summary>
    private static int Room(int length, bool isWide) => length > (isWide ? SqlType.LongestWide : SqlType.Longest) ? SqlType.Max : Math.Max(1, length);

    private static Bound Converted(Bound source, SqlType to, ScalarExpression? style, bool isTried) => Cast(source, to, isAsked: true, style is not null && Style(style) == 0 && source.Type.IsMoment ? Moments.Usual : Style(style), isTried);

    private static int Style(ScalarExpression? style) => style switch
    {
        null => 0,
        IntegerLiteral number => int.Parse(number.Value, CultureInfo.InvariantCulture),
        _ => throw No(style),
    };

    /// <summary>The type a cast or a column names; a text's without a length has 30 letters in a cast and one in a column.</summary>
    public static SqlType TypeOf(DataTypeReference reference, Func<string, IReadOnlyList<string>, SqlType?> known, int bare = 30)
    {
        if (reference is not SqlDataTypeReference named)
        {
            string name = reference.Name?.BaseIdentifier.Value ?? string.Empty;
            return known(name, []) ?? (reference is UserDataTypeReference && !IsServers(name) ? throw new SqlFault(2715, $"Column, parameter, or variable #1: Cannot find data type {name}.") : throw No(reference));
        }
        List<string> given = [.. named.Parameters.Select(each => each.Value)];
        if (given.Count == 0 && named.SqlDataTypeOption is SqlDataTypeOption.VarChar or SqlDataTypeOption.NVarChar or SqlDataTypeOption.Char or SqlDataTypeOption.NChar or SqlDataTypeOption.VarBinary or SqlDataTypeOption.Binary)
        {
            given.Add(bare.ToString(CultureInfo.InvariantCulture));
        }
        return known(named.SqlDataTypeOption.ToString(), given) ?? throw No(reference);

        static bool IsServers(string name) => name.ToUpperInvariant() is "HIERARCHYID" or "GEOMETRY" or "GEOGRAPHY" or "XML" or "JSON" or "VECTOR";
    }

    private Bound Global(GlobalVariableExpression global) => global.Name.ToUpperInvariant() switch
    {
        "@@IDENTITY" => Value(session.LastIdentity, SqlType.Identity),
        "@@ROWCOUNT" => Value(session.LastCount, SqlType.Int, isNull: false),
        "@@TRANCOUNT" => Value((long)session.Depth, SqlType.Int, isNull: false),
        "@@ERROR" => Value((long)session.LastError, SqlType.Int, isNull: false),
        "@@NESTLEVEL" => Value((long)session.Level, SqlType.Int, isNull: false),
        "@@PROCID" when session.Module is { } module => Value(Id(module), SqlType.Int, isNull: false),
        "@@VERSION" => Value($"{Session.ServerName} ({Session.ServerVersion})", new SqlType(SqlKind.NVarChar, 300), isNull: false),
        _ => throw No(global),
    };

    private Bound Unary(UnaryExpression unary, Scope scope)
    {
        const string Least = "2147483648";
        bool isLess = unary.UnaryExpressionType == UnaryExpressionType.Negative;
        if (isLess && unary.Expression is (IntegerLiteral or NumericLiteral) and Literal { Value: Least })
        {
            return new Bound($"(-{Least})", SqlType.Int, false) { Digits = Least.Length };
        }
        Bound one = Of(unary.Expression, scope);
        if (unary.UnaryExpressionType == UnaryExpressionType.Positive)
        {
            return one;
        }
        if (!one.Type.IsNumber || isLess && one.Type.Kind == SqlKind.Bit || unary.UnaryExpressionType == UnaryExpressionType.BitwiseNot && !one.Type.IsWhole)
        {
            throw new SqlFault(8117, $"Operand data type {one.Type.Name} is invalid for {(unary.UnaryExpressionType == UnaryExpressionType.BitwiseNot ? "'~'" : "minus")} operator.");
        }
        if (one.Digits > 0 && isLess && unary.Expression is IntegerLiteral)
        {
            return one with { Sql = $"(-{one.Sql})" };
        }
        // The two that hold nothing less than nothing: what is taken from nothing needs a larger one, and all their bits are fewer.
        SqlType type = isLess && one.Type.Kind == SqlKind.TinyInt ? new SqlType(SqlKind.SmallInt) : one.Type;
        long bits = one.Type.Kind switch { SqlKind.Bit => 1, SqlKind.TinyInt => byte.MaxValue, _ => -1 };
        Bound with = isLess ? Value(one.Type.IsFloat ? -0d : Numbers.Places(one.Type) is var _ && one.Type.Kind == SqlKind.Decimal ? Numbers.Decimal(0, one.Type) : 0L, one.Type, false) : Value(bits, SqlType.Int, false);
        return new Bound(Sum(isLess ? '-' : '^', with.Sql, one.Sql, one.Type, one.Type, type), type, unary.Expression is not Literal || one.IsNull) { Digits = one.Digits };
    }

    private static string Sum(char sign, string one, string other, SqlType a, SqlType b, SqlType answer) => $"s_sum({Text(sign.ToString())},{one},{other},{Text(a.ToString())},{Text(b.ToString())},{Text(answer.ToString())})";

    /// <summary>Two values and an operator between them.</summary>
    private Bound Meet(BinaryExpression two, Bound one, Bound other)
    {
        char sign = two.BinaryExpressionType switch
        {
            BinaryExpressionType.Add => '+', BinaryExpressionType.Subtract => '-', BinaryExpressionType.Multiply => '*', BinaryExpressionType.Divide => '/', BinaryExpressionType.Modulo => '%',
            BinaryExpressionType.BitwiseAnd => '&', BinaryExpressionType.BitwiseOr => '|', BinaryExpressionType.BitwiseXor => '^', _ => throw No(two),
        };
        return Meet(sign, one, other, two);
    }

    private Bound Meet(char sign, Bound one, Bound other, TSqlFragment two)
    {
        (SqlType a, SqlType b) = (Beside(one, other.Type), Beside(other, one.Type));
        string named = sign switch { '+' => "add", '-' => "subtract", '*' => "multiply", '/' => "divide", '%' => "modulo", '&' => "'&'", '|' => "'|'", _ => "'^'" };
        if (a.IsOld || b.IsOld)
        {
            throw Apart();
        }
        if (sign is '&' or '|' or '^' && (a.IsBinary && b.IsWhole || b.IsBinary && a.IsWhole))
        {
            return a.IsBinary ? Meet(sign, Cast(one, b), other, two) : Meet(sign, one, Cast(other, a), two);
        }
        bool isNull = one.IsNull || other.IsNull;
        if (a.IsText && b.IsText)
        {
            if (sign != '+')
            {
                throw sign is '*' or '/' ? Wrong() : Apart();
            }
            bool isWide = a.IsWide || b.IsWide;
            int most = isWide ? SqlType.LongestWide : SqlType.Longest;
            SqlType joined = new(a.IsFilled && b.IsFilled ? isWide ? SqlKind.NChar : SqlKind.Char : isWide ? SqlKind.NVarChar : SqlKind.VarChar, a.IsMax || b.IsMax ? SqlType.Max : Math.Min(most, a.Length + b.Length));
            string sql = $"({Cast(one, a with { Kind = Wider(a, isWide) }).Sql}||{Cast(other, b with { Kind = Wider(b, isWide) }).Sql})";
            Bound whole = new(sql, joined, isNull);
            return !joined.IsMax && a.Length + b.Length > most ? whole with { Sql = Function("LEFT", whole, new Bound(most.ToString(CultureInfo.InvariantCulture), SqlType.Int)) } : whole;
        }
        if (a.Kind is SqlKind.DateTime or SqlKind.SmallDateTime || b.Kind is SqlKind.DateTime or SqlKind.SmallDateTime)
        {
            SqlType clock = SqlType.Common(a, b);
            if (sign is not ('+' or '-') || clock.Kind is not (SqlKind.DateTime or SqlKind.SmallDateTime))
            {
                throw Apart();
            }
            return new Bound($"s_days({Text(sign.ToString())},{Cast(one, clock).Sql},{Cast(other, clock).Sql},{Text(clock.ToString())})", clock);
        }
        if (a.IsMoment || b.IsMoment)
        {
            (SqlType strong, SqlType weak) = a.Kind <= b.Kind ? (a, b) : (b, a);
            throw a.IsMoment && b.IsMoment ? new SqlFault(8117, $"Operand data type {strong.Name} is invalid for {named} operator.") : weak.IsText ? Apart()
                : new SqlFault(206, $"Operand type clash: {strong.Name} is incompatible with {weak.Name}");
        }
        if (!(a.IsNumber || a.IsText) || !(b.IsNumber || b.IsText))
        {
            throw No(two);
        }
        SqlType common = SqlType.Common(a, b);
        bool isOfBits = sign is '&' or '|' or '^';
        if (sign == '%' && (a.IsText || b.IsText) && !common.IsWhole || common.Kind == SqlKind.Bit && !isOfBits && sign is '+' or '-' or '%' || (sign == '%' || isOfBits) && common.IsFloat && !(a.IsFloat && b.IsFloat) || isOfBits && !common.IsWhole)
        {
            throw Apart();
        }
        if (common.Kind == SqlKind.Bit && !isOfBits || sign == '%' && common.IsFloat)
        {
            throw Wrong();
        }
        if (common.Kind == SqlKind.Decimal)
        {
            // A text or a bit beside a decimal is made one of just its digits.
            (SqlType m, SqlType n) = (a.IsText || a.Kind == SqlKind.Bit ? b.AsDecimal() : a.AsDecimal(), b.IsText || b.Kind == SqlKind.Bit ? a.AsDecimal() : b.AsDecimal());
            SqlType answer = SqlType.OfAnswer(sign, m, n);
            return new Bound(Sum(sign, Cast(one, m).Sql, Cast(other, n).Sql, m, n, answer), answer);
        }
        return new Bound(Sum(sign, Cast(one, common).Sql, Cast(other, common).Sql, common, common, common), common, !common.IsFloat || isNull);

        SqlFault Apart() => new(402, $"The data types {one.Called} and {other.Called} are incompatible in the {named} operator.");

        SqlFault Wrong() => new(8117, $"Operand data type {one.Called} is invalid for {named} operator.");

        // NULL beside a text is one of a single letter.
        static SqlType Beside(Bound one, SqlType other) => one.IsNothing && other.IsText && !other.IsOld ? new SqlType(other.IsWide ? SqlKind.NVarChar : SqlKind.VarChar, 1) : one.Beside(other);

        static SqlKind Wider(SqlType type, bool isWide) => !isWide ? type.Kind : type.IsFilled ? SqlKind.NChar : SqlKind.NVarChar;
    }

    private Bound Choice(IReadOnlyList<(string Test, Bound Then)> choices, Bound? otherwise)
    {
        List<Bound> all = [.. choices.Select(each => each.Then), .. otherwise is null ? [] : (Bound[])[otherwise]];
        SqlType type = Meeting(all);
        string sql = string.Concat(choices.Select(each => $" WHEN {each.Test} THEN {Cast(each.Then, type).Sql}"));
        return new Bound($"CASE{sql}{(otherwise is null ? string.Empty : $" ELSE {Cast(otherwise, type).Sql}")} END", type, otherwise is null || all.Any(each => each.IsNull || each.Type.Kind != type.Kind));
    }

    private Bound First(IReadOnlyList<Bound> all)
    {
        SqlType type = Meeting(all);
        List<Bound> some = [.. all.Where(each => !each.IsNothing)];
        return some.Count == 1 ? Cast(some[0], type) : new Bound($"coalesce({string.Join(',', some.Select(each => Cast(each, type).Sql))})", type, some.All(each => each.IsNull || each.Type != type));
    }

    /// <summary>The one type of several values that stand in each other's place.</summary>
    public static SqlType Meeting(IReadOnlyList<Bound> all)
    {
        List<Bound> some = [.. all.Where(each => !each.IsNothing)];
        if (some.Count == 0)
        {
            return SqlType.Int;
        }
        bool isDecimal = some.Any(each => each.Type.Kind == SqlKind.Decimal);
        return some.Select(each => isDecimal ? each.Beside(SqlType.Decimal(1, 0)) : each.Type).Aggregate(SqlType.Common);
    }

    /// <summary>Two values compared, in the type they meet in.</summary>
    public string Compare(string sign, Bound one, Bound other)
    {
        (SqlType a, SqlType b) = (one.Beside(other.Type), other.Beside(one.Type));
        if (a.IsOld || b.IsOld || a.IsMoment && b.IsMoment && (a.Kind == SqlKind.Time) != (b.Kind == SqlKind.Time))
        {
            string named = sign switch { "=" => "equal to", "<>" => "not equal to", "<" => "less than", ">" => "greater than", "<=" => "less than or equal to", _ => "greater than or equal to" };
            throw new SqlFault(402, $"The data types {a.Name} and {b.Name} are incompatible in the {named} operator.");
        }
        SqlType common = SqlType.Compared(a, b);
        if (common is { IsText: true })
        {
            // How long each is doesn't matter to a comparison, and a letter more must not be cut from one.
            common = new SqlType(common.IsWide ? SqlKind.NVarChar : SqlKind.VarChar, SqlType.Max);
            return $"({Plain(one, common)}{sign}{Plain(other, common)} {Catalog.Order(common)})";
        }
        if (common.IsBinary)
        {
            common = common with { Kind = SqlKind.VarBinary, Length = SqlType.Max };
        }
        return $"({Cast(one, common).Sql}{sign}{Cast(other, common).Sql})";
    }

    private static string Plain(Bound one, SqlType to) => one.Type.IsText && (one.Type.IsWide == to.IsWide || to.IsWide) ? one.Sql : Cast(one, to).Sql;

    public string Test(BooleanExpression test, Scope scope)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        switch (test)
        {
            case BooleanBinaryExpression two:
                return Joined(Parts(two).ConvertAll(each => Test(each, scope)), two.BinaryExpressionType == BooleanBinaryExpressionType.And ? "AND" : "OR");
            case BooleanParenthesisExpression inside:
                return Test(inside.Expression, scope);
            case BooleanNotExpression not:
                return $"(NOT {Test(not.Expression, scope)})";
            case BooleanIsNullExpression nothing:
                return $"({Of(nothing.Expression, scope).Sql} IS {(nothing.IsNot ? "NOT " : string.Empty)}NULL)";
            case BooleanComparisonExpression two:
                string sign = two.ComparisonType switch
                {
                    BooleanComparisonType.Equals => "=", BooleanComparisonType.GreaterThan => ">", BooleanComparisonType.LessThan => "<", BooleanComparisonType.GreaterThanOrEqualTo or BooleanComparisonType.NotLessThan => ">=",
                    BooleanComparisonType.LessThanOrEqualTo or BooleanComparisonType.NotGreaterThan => "<=", BooleanComparisonType.NotEqualToBrackets or BooleanComparisonType.NotEqualToExclamation => "<>", _ => throw No(two),
                };
                return Compare(sign, Of(two.FirstExpression, scope), Of(two.SecondExpression, scope));
            case BooleanTernaryExpression between:
                Bound one = Of(between.FirstExpression, scope);
                string within = $"({Compare(">=", one, Of(between.SecondExpression, scope))} AND {Compare("<=", one, Of(between.ThirdExpression, scope))})";
                return between.TernaryExpressionType == BooleanTernaryExpressionType.Between ? within : $"(NOT {within})";
            case InPredicate { Subquery: null } among:
                return $"({(among.NotDefined ? "NOT " : string.Empty)}{Among(Of(among.Expression, scope), [.. among.Values.Select(value => Of(value, scope))])})";
            case InPredicate among:
                return Among(among, scope);
            case ExistsPredicate exists:
                isOnlySought = true;
                return $"EXISTS({Query(exists.Subquery.QueryExpression, scope).Sql})";
            case UpdateCall updated:
                return session.IsChanged(updated.Identifier.Value, updated) ? "1" : "0";
            case LikePredicate like:
                return Like(like, scope);
            default:
                throw No(test);
        }
    }

    /// <summary>A value looked for in a list: as one where all of it meet in one type, however long it is, else one by one.</summary>
    private string Among(Bound one, IReadOnlyList<Bound> values)
    {
        List<string> each = [.. values.Select(value => Compare("=", one, value))];
        List<SqlType> types = [.. values.Select(value => value.IsNothing ? one.Type : SqlType.Compared(one.Beside(value.Type), value.Beside(one.Type)))];
        SqlType common = types[0];
        if (common.IsText)
        {
            common = new SqlType(common.IsWide ? SqlKind.NVarChar : SqlKind.VarChar, SqlType.Max);
            return types.All(type => type.IsText && type.IsWide == common.IsWide) ? $"({Plain(one, common)} {Catalog.Order(common)} IN ({string.Join(',', values.Select(value => Plain(value, common)))}))" : Joined(each, "OR");
        }
        return types.All(type => type == common) && !values.Any(value => value.Type.IsText) ? $"({Cast(one, common).Sql} IN ({string.Join(',', values.Select(value => Cast(value, common).Sql))}))" : Joined(each, "OR");
    }

    /// <summary>What stands in one chain of ANDs, or of ORs, in its order.</summary>
    private static List<BooleanExpression> Parts(BooleanBinaryExpression chain)
    {
        List<BooleanExpression> parts = [];
        BooleanExpression first = chain;
        while (first is BooleanBinaryExpression two && two.BinaryExpressionType == chain.BinaryExpressionType)
        {
            parts.Add(two.SecondExpression);
            first = two.FirstExpression;
        }
        parts.Add(first);
        parts.Reverse();
        return parts;
    }

    /// <summary>Tests joined in halves, as SQLite takes a statement only so deep and one after another would each be a step deeper.</summary>
    private static string Joined(ReadOnlySpan<string> tests, string by) => tests.Length == 1 ? tests[0] : $"({Joined(tests[..(tests.Length / 2)], by)} {by} {Joined(tests[(tests.Length / 2)..], by)})";

    private static string Joined(List<string> tests, string by) => Joined(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(tests), by);

    private string Like(LikePredicate like, Scope scope)
    {
        (Bound text, Bound pattern) = (Of(like.FirstExpression, scope), Of(like.SecondExpression, scope));
        string? escape = like.EscapeExpression switch { null => null, StringLiteral { Value.Length: 1 } one => one.Value, _ => throw No(like) };
        bool isWide = text.Type.IsWide || pattern.Type.IsWide;
        SqlType type = isWide ? SqlType.LongWide : SqlType.LongText;
        return $"({(like.NotDefined ? "NOT " : string.Empty)}s_like({Texted(text, type)},{Texted(pattern, type)},{(escape is null ? "NULL" : Text(escape))},{(isWide ? 1 : 0).ToString(CultureInfo.InvariantCulture)}))";

        static string Texted(Bound one, SqlType type) => one.Type.IsText ? one.Sql : Cast(one, type).Sql;
    }
}
