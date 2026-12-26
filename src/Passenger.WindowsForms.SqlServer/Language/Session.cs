using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Microsoft.SqlServer.TransactSql.ScriptDom;
using Passenger.WindowsForms.SqlServer.Store;

namespace Passenger.WindowsForms.SqlServer.Language;

/// <summary>Who hears what a batch is answered with, in turn.</summary>
internal interface IHears
{
    void Fields(IReadOnlyList<Field> fields, bool withKeys);

    void Row(IReadOnlyList<object?> row);

    /// <summary>A statement has ended; <paramref name="count"/> is null where it counts nothing or isn't to say.</summary>
    void Done(long? count);

    void Fault(SqlFault fault);

    void Said(string text);

    /// <summary>A transaction has begun, or ended with all of it saved.</summary>
    void Begun();

    void Committed();

    /// <summary>The transaction that was open is undone: as the app asked, by an error, or by what the file is on.</summary>
    void Undone();
}

/// <summary>One connection of the app's: the database it is in, its transaction, and what the last statement left. A batch is bound whole
/// before its first statement runs, so that a part that is refused changes nothing.</summary>
internal sealed partial class Session : IDisposable
{
    public const string ServerName = "Microsoft SQL Server", ServerVersion = "16.0.1000";

    private readonly Instance instance;
    private Sqlite store;

    public Session(Instance instance, Database database)
    {
        this.instance = instance;
        Enter(database);
    }

    public string Database { get; private set; }

    public Catalog Catalog { get; private set; }

    /// <summary>The databases there are, in the order of their numbers.</summary>
    public IReadOnlyList<string> Databases => instance.Names;

    /// <summary>How many transactions are open, one inside another.</summary>
    public int Depth { get; private set; }

    public long LastCount { get; private set; }

    public int LastError { get; private set; }

    public object? LastIdentity { get; private set; }

    public object? ScopeIdentity { get; private set; }

    /// <summary>Whether a data adapter has asked for each table's key with its rows (SET NO_BROWSETABLE).</summary>
    public bool AsksKeys { get; private set; }

    /// <summary>Whether what is read must stay as it is until the transaction ends, so another's writes wait from its start.</summary>
    public bool HoldsReads { get; set; }

    private bool isCounted = true, isPadded = true, isShapeOnly, hasWritten;
    private string? insertsNumbers;
    private readonly HashSet<string> averages = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (SqlType Type, object? Value)> variables = new(StringComparer.OrdinalIgnoreCase);
    private DateTime moment, universal;

    public Func<bool>? IsStopped { set => store.IsStopped = value; }

    [MemberNotNull(nameof(store), nameof(Catalog), nameof(Database))]
    private void Enter(Database database)
    {
        Sqlite next = new(database.File);
        try
        {
            next.Run("PRAGMA journal_mode=WAL");
            next.Run("PRAGMA foreign_keys=ON");
            Scalars.AddTo(next);
            next.Add("s_get", given => kept[(long)given[0]!], isSteady: false);
            next.Add("s_put", given => kept[(long)given[0]!] = given[1], isSteady: false);
            Catalog = new Catalog(next);
            instance.Opening?.Invoke(next);
        }
        catch
        {
            next.Dispose();
            throw;
        }
        next.IsStopped = store?.IsStopped;
        store?.Dispose();
        averages.Clear();
        (store, Database) = (next, database.Name);
    }

    public (SqlType Type, object? Value) Variable(string name) => variables.TryGetValue(name, out (SqlType, object?) known) ? known : throw new SqlFault(137, $"Must declare the scalar variable \"{name}\".", 15);

    /// <summary>The moment a statement began, the same wherever it asks.</summary>
    public object Now(SqlType type, bool isUniversal = false) => Moments.Keep(isUniversal ? universal : moment, type)!;

    /// <summary>The name of SQLite's function that sums, or averages, values of a type.</summary>
    public string OfGroup(bool isAverage, SqlType type, SqlType answer)
    {
        string name = $"s_{(isAverage ? "average" : "total")} {type}";
        if (averages.Add(name))
        {
            store.AddOfGroup(name, () => new Scalars.Total(isAverage, type, answer));
        }
        return Catalog.Quoted(name);
    }

    /// <summary>The names of SQL Server's own that need no schema before them; an app's tables may begin alike.</summary>
    private static readonly HashSet<string> Systems = new(StringComparer.OrdinalIgnoreCase)
    {
        "sysaltfiles", "syscacheobjects", "syscharsets", "syscolumns", "syscomments", "sysconfigures", "sysconstraints", "syscurconfigs", "sysdatabases", "sysdepends", "sysdevices", "sysfilegroups", "sysfiles", "sysforeignkeys", "sysfulltextcatalogs",
        "sysindexes", "sysindexkeys", "syslanguages", "syslockinfo", "syslogins", "sysmembers", "sysmessages", "sysobjects", "sysperfinfo", "syspermissions", "sysprocesses", "sysprotects", "sysreferences", "sysservers", "systypes", "sysusers",
    };

    public Table Find(SchemaObjectName name)
    {
        string bare = name.BaseIdentifier.Value;
        if (name.ServerIdentifier is not null || bare.StartsWith('#') || name.DatabaseIdentifier is { } database && !database.Value.Equals(Database, StringComparison.OrdinalIgnoreCase)
            || name.SchemaIdentifier is { } schema && schema.Value.ToUpperInvariant() is "SYS" or "INFORMATION_SCHEMA" || name.SchemaIdentifier is null && Systems.Contains(bare) && Catalog.Find(bare) is null)
        {
            throw Binder.No(name);
        }
        string whole = string.Join('.', name.Identifiers.Select(each => each.Value));
        return IsPlain(name) && Catalog.Find(bare) is { } table ? table : throw SqlFault.NoObject(whole);
    }

    /// <summary>Whether a name is of the schema every table is in here.</summary>
    private static bool IsPlain(SchemaObjectName name) => name.SchemaIdentifier is null or { Value.Length: 0 } || name.SchemaIdentifier.Value.Equals("dbo", StringComparison.OrdinalIgnoreCase);

    /// <summary>Runs a batch, with what its parameters are given; their values after it are <see cref="Variable"/>'s.</summary>
    public void Execute(string batch, IReadOnlyList<(string Name, SqlType Type, object? Value)>? given, IHears hears)
    {
        variables.Clear();
        // One with parameters is a procedure to SQL Server, with a scope of its own that ends with it.
        object? outside = ScopeIdentity;
        ScopeIdentity = given is null ? outside : null;
        foreach ((string name, SqlType type, object? value) in given ?? [])
        {
            variables[name] = (type, value);
        }
        (moment, universal) = (DateTime.Now, DateTime.UtcNow);
        TSql160Parser parser = new(initialQuotedIdentifiers: true);
        IList<TSqlParserToken> tokens = parser.GetTokenStream(new StringReader(batch), out IList<ParseError> errors);
        if (errors.Count == 0 && IsTooDeep(tokens))
        {
            Fail(new SqlFault(191, "Some part of your SQL statement is nested too deeply. Rewrite the query or break it up into smaller queries.", 15), hears);
            return;
        }
        TSqlScript script = (TSqlScript)parser.Parse(tokens, out errors);
        if (errors.Count > 0)
        {
            Fail(new SqlFault(102, Named(errors[0], script), 15) { Line = errors[0].Line }, hears);
            return;
        }
        List<TSqlStatement> statements = [.. script.Batches.SelectMany(each => each.Statements)];
        try
        {
            Catalog.Refresh();
            if (statements.Count > 1)
            {
                _ = Foresee(statements);
            }
            Run(statements, hears);
        }
        catch (Exception fault) when (fault is SqlFault or SqliteFault)
        {
            Fail(fault, hears);
        }
        finally
        {
            ScopeIdentity = given is null ? ScopeIdentity : outside;
        }
    }

    /// <summary>Whether a batch is nested past what its parser has room for, as it calls itself at each level: a stack that has run out would
    /// end the app.</summary>
    private static bool IsTooDeep(IList<TSqlParserToken> tokens)
    {
        const int Deepest = 1000;
        int depth = 0, before = 0, others = 0;
        foreach (TSqlParserToken token in tokens)
        {
            switch (token.TokenType)
            {
                case TSqlTokenType.LeftParenthesis or TSqlTokenType.Case or TSqlTokenType.Begin:
                    depth++;
                    before = 0;
                    break;
                case TSqlTokenType.RightParenthesis or TSqlTokenType.End:
                    depth = Math.Max(0, depth - 1);
                    before = 0;
                    break;
                case TSqlTokenType.Not or TSqlTokenType.Minus or TSqlTokenType.Plus or TSqlTokenType.Tilde:
                    before++;
                    break;
                case TSqlTokenType.Else:
                    others++;
                    break;
                case TSqlTokenType.WhiteSpace:
                    break;
                default:
                    before = 0;
                    break;
            }
            if (depth > Deepest || before > Deepest || others > Deepest)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>What the parser says, as SQL Server does: with quotes about what it stopped at.</summary>
    private static string Named(ParseError error, TSqlFragment script)
    {
        const int AtItsEnd = 46029;
        string message = error.Message;
        const string Near = "Incorrect syntax near ";
        if (error.Number == AtItsEnd && script.ScriptTokenStream?.LastOrDefault(each => each.TokenType is not (TSqlTokenType.EndOfFile or TSqlTokenType.WhiteSpace)) is { } last)
        {
            return $"{Near}'{last.Text}'.";
        }
        return message.StartsWith(Near, StringComparison.Ordinal) && message.EndsWith('.') && !message.Contains('\'', StringComparison.Ordinal) ? $"{Near}'{message[Near.Length..^1]}'." : message;
    }

    private static SqlFault Of(SqliteFault fault) => (fault.Code & 0xFF) switch
    {
        Native.Busy or 6 => new SqlFault(1222, "Lock request time out period exceeded."),
        13 => new SqlFault(1105, fault.Message, 17),
        Native.Interrupted => new SqlFault(SqlFault.Stopped, fault.Message, 11),
        _ => new SqlFault(SqlFault.Unanswered, fault.Message),
    };

    /// <summary>Tells an error, and before it that the open transaction is undone, where it is: by an error that does so, or by SQLite itself,
    /// which is said besides, as an app would go on to save it.</summary>
    public void Fail(Exception e, IHears hears)
    {
        SqlFault fault = e switch { SqlFault known => known, SqliteFault store => Of(store), _ => new SqlFault(SqlFault.Unanswered, $"{e.GetType().Name}: {e.Message}") };
        LastError = fault.Number;
        bool isLost = IsLost;
        if (Depth > 0 && (isLost || fault.Undoes))
        {
            Undo();
            hears.Undone();
        }
        hears.Fault(fault);
        if (isLost && fault.Number != SqlFault.Lost)
        {
            hears.Fault(Refusals.Undone());
        }
    }

    /// <summary>Whether the database's file is gone from where it was opened: nothing written now would be in one a person has.</summary>
    public bool IsGone => store.IsGone;

    /// <summary>Binds each statement before the first is run, so that a batch with a part that is refused changes nothing. Once one of them
    /// makes or changes a table, only a refusal still counts: what is said of a name then may no longer be so as its turn comes. What
    /// stands in a branch is left for its turn, as it may have none.</summary>
    private bool Foresee(IEnumerable<TSqlStatement> statements, bool isChanged = false)
    {
        foreach (TSqlStatement statement in statements)
        {
            if (statement is UseStatement)
            {
                return true;
            }
            isChanged |= statement is SetIdentityInsertStatement || IsOfTables(statement);
            try
            {
                switch (statement)
                {
                    case DeclareVariableStatement declared:
                        Declare(declared, isRun: false);
                        break;
                    case BeginEndBlockStatement block:
                        isChanged = Foresee(block.StatementList.Statements, isChanged);
                        break;
                    case IfStatement choice:
                        _ = new Binder(this).Test(choice.Predicate, new Scope());
                        isChanged = true;
                        break;
                    default:
                        isChanged |= !Bind(statement);
                        break;
                }
            }
            catch (SqlFault fault) when (fault.Number == 208 || isChanged && fault.Number != SqlFault.Unanswered)
            {
                // Not there yet, or no longer: SQL Server too says so only as the statement's turn comes.
                isChanged = true;
            }
        }
        return isChanged;
    }

    private static bool IsOfTables(TSqlStatement statement) => statement is CreateTableStatement or AlterTableStatement or DropTableStatement or CreateIndexStatement or DropIndexStatement or TruncateTableStatement or CreateDatabaseStatement or DropDatabaseStatement;

    /// <summary>Binds a statement and runs nothing; false where it changes what those after it would find.</summary>
    private bool Bind(TSqlStatement statement)
    {
        switch (statement)
        {
            case SelectStatement select:
                _ = Selected(select);
                return true;
            case InsertStatement insert:
                _ = Inserted(insert.InsertSpecification);
                return insertsNumbers is null;
            case UpdateStatement update:
                _ = Updated(update.UpdateSpecification);
                return true;
            case DeleteStatement delete:
                _ = Deleted(delete.DeleteSpecification);
                return true;
            case SetVariableStatement or PredicateSetStatement or PrintStatement or TransactionStatement or SetTransactionIsolationLevelStatement:
                return true;
            case SetIdentityInsertStatement or CreateDatabaseStatement or DropDatabaseStatement or UseStatement or IfStatement or BeginEndBlockStatement:
                return false;
            case var _ when IsForNothing(statement):
                return true;
            default:
                return Planned(statement) is null ? throw Refused(statement) : false;
        }
    }

    /// <summary>Whether a statement is of what a server keeps its files by or plans its work by, or a note for a person's tools: SQL Server's own
    /// scripts are full of them, and nothing an app is answered depends on one.</summary>
    private static bool IsForNothing(TSqlStatement statement) => statement switch
    {
        AlterDatabaseSetStatement set => !set.Options.Any(each => each.OptionKind is DatabaseOptionKind.ReadOnly or DatabaseOptionKind.Offline or DatabaseOptionKind.Emergency or DatabaseOptionKind.Encryption or DatabaseOptionKind.Containment),
        AlterDatabaseScopedConfigurationStatement => true,
        ExecuteStatement { ExecuteSpecification: { ExecuteContext: null, LinkedServer: null, Variable: null, ExecutableEntity: ExecutableProcedureReference { ProcedureReference.ProcedureReference.Name.BaseIdentifier.Value: { } name } } } =>
            name.ToUpperInvariant() is "SP_ADDEXTENDEDPROPERTY" or "SP_UPDATEEXTENDEDPROPERTY" or "SP_DROPEXTENDEDPROPERTY" or "SP_DB_VARDECIMAL_STORAGE_FORMAT",
        _ => false,
    };

    private static SqlFault Refused(TSqlStatement statement) => statement is ExecuteStatement { ExecuteSpecification.ExecutableEntity: ExecutableProcedureReference { ProcedureReference.ProcedureReference.Name: { } name } } && !name.BaseIdentifier.Value.StartsWith("sp_", StringComparison.OrdinalIgnoreCase)
        ? new SqlFault(2812, $"Could not find stored procedure '{string.Join('.', name.Identifiers.Select(each => each.Value))}'.") : Binder.No(statement);

    /// <summary>Runs statements in turn. An error of one is told, and the next runs, but for those that end a batch: a name's, a refusal
    /// and a failed conversion.</summary>
    private void Run(IEnumerable<TSqlStatement> statements, IHears hears)
    {
        foreach (TSqlStatement statement in statements)
        {
            try
            {
                store.Heed();
                Catalog.Refresh();
                while (!IsRun(statement, hears))
                {
                    // Bound again, to the tables as another connection has changed them meanwhile.
                }
                if (IsLost)
                {
                    throw Refusals.Undone();
                }
                LastError = 0;
            }
            catch (SqlFault fault) when (Placed(fault, statement).IsRunning && !fault.EndsBatch && !IsLost)
            {
                fault.IsTerminated = statement is InsertStatement or UpdateStatement or DeleteStatement;
                Fail(fault, hears);
            }
        }
    }

    /// <summary>An error with the line of its statement, where it tells none of its own.</summary>
    private static SqlFault Placed(SqlFault fault, TSqlStatement statement)
    {
        fault.Line = fault.Line == 0 ? statement.StartLine : fault.Line;
        return fault;
    }

    private bool IsRun(TSqlStatement statement, IHears hears)
    {
        try
        {
            Run(statement, hears);
            return true;
        }
        catch (StaleException)
        {
            return false;
        }
    }

    private void Run(TSqlStatement statement, IHears hears)
    {
        long? count = null;
        switch (statement)
        {
            case SelectStatement select:
                Selected(select)(hears);
                return;
            case InsertStatement insert:
                count = Inserted(insert.InsertSpecification)();
                break;
            case UpdateStatement update:
                count = Updated(update.UpdateSpecification)();
                break;
            case DeleteStatement delete:
                count = Deleted(delete.DeleteSpecification)();
                break;
            case DeclareVariableStatement declare:
                Declare(declare, isRun: true);
                return;
            case SetVariableStatement set:
                Set(set);
                return;
            case PrintStatement print:
                hears.Said((string?)One(print.Expression, SqlType.LongWide) ?? string.Empty);
                return;
            case PredicateSetStatement set:
                Set(set);
                return;
            case SetTransactionIsolationLevelStatement level:
                HoldsReads = level.Level is IsolationLevel.RepeatableRead or IsolationLevel.Serializable;
                return;
            case BeginTransactionStatement { Distributed: false } begin:
                Begin(Named(begin.Name));
                if (Depth == 1)
                {
                    hears.Begun();
                }
                return;
            case CommitTransactionStatement:
                Commit();
                if (Depth == 0)
                {
                    hears.Committed();
                }
                return;
            case RollbackTransactionStatement rollback:
                Rollback(Named(rollback.Name));
                if (Depth == 0)
                {
                    hears.Undone();
                }
                return;
            case SaveTransactionStatement save:
                Save(Named(save.Name) ?? throw Binder.No(save));
                return;
            case IfStatement choice:
                Binder binder = new(this);
                string test = binder.Test(choice.Predicate, new Scope());
                Run(Running(() => store.One($"SELECT {test}", binder.Given)) is 1L ? [choice.ThenStatement] : choice.ElseStatement is null ? [] : [choice.ElseStatement], hears);
                return;
            case BeginEndBlockStatement block:
                Run(block.StatementList.Statements, hears);
                return;
            case SetIdentityInsertStatement numbers:
                insertsNumbers = numbers.IsOn ? Find(numbers.Table).Name : null;
                return;
            case UseStatement use:
                Move(use.DatabaseName.Value);
                return;
            case AlterDatabaseStatement when Depth > 0:
                throw new SqlFault(226, "ALTER DATABASE statement not allowed within multi-statement transaction.") { IsRunning = true };
            case AlterDatabaseSetStatement set when !set.UseCurrent && instance.Find(set.DatabaseName.Value) is null:
                throw new SqlFault(5011, $"User does not have permission to alter database '{set.DatabaseName.Value}', the database does not exist, or the database is not in a state that allows access checks.", 14) { IsRunning = true, Then = [new(5069, "ALTER DATABASE statement failed.")] };
            case CreateDatabaseStatement when Depth > 0:
                throw new SqlFault(226, "CREATE DATABASE statement not allowed within multi-statement transaction.") { IsRunning = true };
            case DropDatabaseStatement when Depth > 0:
                throw new SqlFault(574, "DROP DATABASE statement cannot be used inside a user transaction.") { IsRunning = true };
            case CreateDatabaseStatement create:
                instance.Create(create);
                return;
            case DropDatabaseStatement drop:
                instance.Drop(drop, Database);
                return;
            case var _ when IsForNothing(statement):
                return;
            default:
                try
                {
                    if (!Change(statement))
                    {
                        throw Refused(statement);
                    }
                }
                catch (SqlFault fault)
                {
                    fault.IsOfTable = fault.Number != SqlFault.Unanswered;
                    fault.IsRunning |= fault.Number == SqlFault.Nothing;
                    throw;
                }
                return;
        }
        LastCount = count.Value;
        hears.Done(isCounted ? count : null);
    }

    /// <summary>The name a transaction or a point in one is given, in the statement or in a variable.</summary>
    private string? Named(IdentifierOrValueExpression? name) => name is null ? null
        : name.ValueExpression is VariableReference variable ? Variable(variable.Name).Value as string ?? throw Binder.No(name) : name.Value;

    public void Move(string database)
    {
        if (!database.Equals(Database, StringComparison.OrdinalIgnoreCase))
        {
            if (Depth > 0)
            {
                throw Refusals.Unanswered($"USE {database}");
            }
            Enter(instance.Find(database) ?? throw new SqlFault(911, $"Database '{database}' does not exist. Make sure that the name is entered correctly."));
            Catalog.Refresh();
        }
    }

    /// <summary>What a statement throws as it runs, and not as it is bound.</summary>
    private T Running<T>(Func<T> work)
    {
        try
        {
            return work();
        }
        catch (SqlFault fault)
        {
            fault.IsRunning = true;
            throw;
        }
        catch (SqliteFault fault)
        {
            throw new SqlFault(Of(fault)) { IsRunning = true };
        }
    }

    private object? One(ScalarExpression expression, SqlType type)
    {
        Binder binder = new(this);
        Bound bound = Binder.Cast(binder.Of(expression, new Scope()), type);
        return Running(() => store.One($"SELECT {bound.Sql}", binder.Given));
    }

    private void Declare(DeclareVariableStatement declared, bool isRun)
    {
        foreach (DeclareVariableElement each in declared.Declarations)
        {
            SqlType type = Binder.TypeOf(each.DataType, SqlType.Of, bare: 1);
            variables[each.VariableName.Value] = (type, isRun && each.Value is not null ? One(each.Value, type) : null);
        }
    }

    private void Set(SetVariableStatement set)
    {
        if (set.Expression is null)
        {
            throw Binder.No(set);
        }
        SqlType type = Variable(set.Variable.Name).Type;
        variables[set.Variable.Name] = (type, One(Assigned(set.AssignmentKind, set.Variable, set.Expression), type));
    }

    /// <summary>What a variable becomes: a value, or what it is itself with one (SET @a += 1).</summary>
    private static ScalarExpression Assigned(AssignmentKind kind, VariableReference variable, ScalarExpression value) => kind == AssignmentKind.Equals ? value : new BinaryExpression
    {
        BinaryExpressionType = kind switch
        {
            AssignmentKind.AddEquals => BinaryExpressionType.Add, AssignmentKind.SubtractEquals => BinaryExpressionType.Subtract, AssignmentKind.MultiplyEquals => BinaryExpressionType.Multiply, AssignmentKind.DivideEquals => BinaryExpressionType.Divide,
            AssignmentKind.ModEquals => BinaryExpressionType.Modulo, AssignmentKind.BitwiseAndEquals => BinaryExpressionType.BitwiseAnd, AssignmentKind.BitwiseOrEquals => BinaryExpressionType.BitwiseOr, AssignmentKind.BitwiseXorEquals => BinaryExpressionType.BitwiseXor,
            _ => throw Binder.No(value),
        },
        FirstExpression = variable,
        SecondExpression = new ParenthesisExpression { Expression = value },
    };

    private void Set(PredicateSetStatement set)
    {
        const SetOptions Taken = SetOptions.NoCount | SetOptions.FmtOnly | SetOptions.NoBrowsetable | SetOptions.XactAbort | SetOptions.AnsiNulls | SetOptions.AnsiPadding | SetOptions.AnsiWarnings | SetOptions.ArithAbort | SetOptions.ConcatNullYieldsNull | SetOptions.QuotedIdentifier
            | SetOptions.NumericRoundAbort | SetOptions.AnsiDefaults | SetOptions.AnsiNullDfltOn | SetOptions.CursorCloseOnCommit | SetOptions.ImplicitTransactions;
        const SetOptions AsIs = SetOptions.AnsiNulls | SetOptions.AnsiPadding | SetOptions.AnsiWarnings | SetOptions.ConcatNullYieldsNull | SetOptions.QuotedIdentifier | SetOptions.ArithAbort | SetOptions.AnsiDefaults | SetOptions.AnsiNullDfltOn;
        // Only what a client sets by itself is taken as said: any other way of these would change answers.
        if ((set.Options & ~Taken) != 0 || !set.IsOn && (set.Options & AsIs & ~SetOptions.ArithAbort & ~SetOptions.AnsiDefaults & ~SetOptions.AnsiPadding) != 0 || set.IsOn && (set.Options & (SetOptions.ImplicitTransactions | SetOptions.NumericRoundAbort | SetOptions.XactAbort)) != 0)
        {
            throw Binder.No(set);
        }
        isPadded = set.Options.HasFlag(SetOptions.AnsiPadding) ? set.IsOn : isPadded;
        isCounted = set.Options.HasFlag(SetOptions.NoCount) ? !set.IsOn : isCounted;
        isShapeOnly = set.Options.HasFlag(SetOptions.FmtOnly) ? set.IsOn : isShapeOnly;
        AsksKeys = set.Options.HasFlag(SetOptions.NoBrowsetable) ? set.IsOn : AsksKeys;
    }

    private Action<IHears> Selected(SelectStatement select)
    {
        if (select.Into is not null || select.WithCtesAndXmlNamespaces is not null || select.ComputeClauses.Count > 0)
        {
            throw Binder.No(select);
        }
        if (select.QueryExpression is QuerySpecification query && query.SelectElements.Any(each => each is SelectSetVariable))
        {
            return Assigned(query);
        }
        Binder binder = new(this);
        Asked asked = binder.Query(select.QueryExpression, null);
        bool withKeys = AsksKeys, isShape = isShapeOnly;
        return hears => Running(() =>
        {
            Keep(binder);
            hears.Fields(asked.Fields, withKeys);
            long count = 0;
            foreach (object?[] row in isShape ? [] : store.Ask(asked.Sql, binder.Given))
            {
                count++;
                hears.Row(row);
            }
            LastCount = count;
            hears.Done(isCounted ? count : null);
            return count;
        });
    }

    /// <summary>Holds what a query reads against others' changes, where it asks for that and a transaction is open to do so.</summary>
    private void Keep(Binder binder)
    {
        int bound = Catalog.Readings;
        if (binder.HoldsRows && Depth > 0 && Hold() && Catalog.Readings != bound)
        {
            throw new StaleException();
        }
    }

    /// <summary>SELECT @a = …: the last row's values are kept, and no answer is given.</summary>
    private Action<IHears> Assigned(QuerySpecification query)
    {
        List<SelectSetVariable> sets = [.. query.SelectElements.Select(each => each as SelectSetVariable ?? throw new SqlFault(141, "A SELECT statement that assigns a value to a variable must not be combined with data-retrieval operations.", 15))];
        QuerySpecification plain = new() { FromClause = query.FromClause, WhereClause = query.WhereClause, GroupByClause = query.GroupByClause, HavingClause = query.HavingClause, OrderByClause = query.OrderByClause, TopRowFilter = query.TopRowFilter };
        List<SqlType> types = [];
        if (Follows.Any(sets))
        {
            return Gathered(query, sets);
        }
        foreach (SelectSetVariable each in sets)
        {
            types.Add(Variable(each.Variable.Name).Type);
            plain.SelectElements.Add(new SelectScalarExpression { Expression = Assigned(each.AssignmentKind, each.Variable, each.Expression) });
        }
        Binder binder = new(this);
        Asked asked = binder.Query(plain, null);
        List<Bound> casts = [.. asked.Fields.Select((each, i) => Binder.Cast(each.From, types[i]))];
        return _ => Running(() =>
        {
            Keep(binder);
            long count = 0;
            foreach (object?[] row in store.Ask(asked.Sql, binder.Given))
            {
                count++;
                for (int i = 0; i < casts.Count; i++)
                {
                    variables[sets[i].Variable.Name] = (types[i], Conversions.To(row[i], asked.Fields[i].Type, types[i]));
                }
            }
            LastCount = count;
            return count;
        });
    }

    /// <summary>SELECT @a = @a + name FROM …: each row's values are made from those of the row before it, and each value from those left of it.</summary>
    private Action<IHears> Gathered(QuerySpecification query, List<SelectSetVariable> sets)
    {
        if (query.OrderByClause is not null || query.GroupByClause is not null || query.UniqueRowFilter == UniqueRowFilter.Distinct || query.WhereClause is not null && Follows.Any(sets, query.WhereClause))
        {
            // In which order the rows are gathered then is not even SQL Server's to promise.
            throw Binder.No(query);
        }
        gathered.Clear();
        gathered.AddRange(sets.Select(each => each.Variable.Name).Distinct(StringComparer.OrdinalIgnoreCase));
        try
        {
            QuerySpecification plain = new() { FromClause = query.FromClause, WhereClause = query.WhereClause, TopRowFilter = query.TopRowFilter };
            foreach (SelectSetVariable each in sets)
            {
                plain.SelectElements.Add(new SelectScalarExpression { Expression = Assigned(each.AssignmentKind, each.Variable, each.Expression) });
            }
            string[] names = [.. gathered];
            Binder binder = new(this) { Puts = (i, value) => $"s_put({Gathers(sets[i].Variable.Name)!.Value.ToString(CultureInfo.InvariantCulture)},{Binder.Cast(value, Variable(sets[i].Variable.Name).Type).Sql})" };
            Asked asked = binder.Query(plain, null);
            return _ => Running(() =>
            {
                Keep(binder);
                kept = [.. names.Select(each => Variable(each).Value)];
                LastCount = store.Ask(asked.Sql, binder.Given).LongCount();
                foreach ((int i, string each) in names.Index())
                {
                    variables[each] = (Variable(each).Type, kept[i]);
                }
                return LastCount;
            });
        }
        finally
        {
            gathered.Clear();
        }
    }

    /// <summary>The variables whose values are made row by row in the query that is bound now, and those values as it runs.</summary>
    private readonly List<string> gathered = [];
    private object?[] kept = [];

    /// <summary>Which of those a variable is; null for another.</summary>
    public int? Gathers(string variable) => gathered.FindIndex(each => each.Equals(variable, StringComparison.OrdinalIgnoreCase)) is >= 0 and var at ? at : null;

    /// <summary>Puts all that was saved into the database's one file, where nobody is in its way: what a person copies is whole then.</summary>
    public void Settle()
    {
        if (hasWritten && Depth == 0)
        {
            hasWritten = false;
            Settle(store);
        }
    }

    public static void Settle(Sqlite store)
    {
        TimeSpan patience = store.Patience;
        store.Patience = TimeSpan.Zero;
        try
        {
            store.Run("PRAGMA wal_checkpoint(TRUNCATE)");
        }
        catch (SqliteFault)
        {
            // Another connection is at work, and settles it as it rests.
        }
        store.Patience = patience;
    }

    /// <summary>What a pooled connection is given back as: with nothing open, and nothing set.</summary>
    public void Reset(Database first)
    {
        if (Depth > 0)
        {
            Undo();
        }
        (isCounted, isPadded, isShapeOnly, AsksKeys, HoldsReads, insertsNumbers, LastIdentity, ScopeIdentity, LastError) = (true, true, false, false, false, null, null, null, 0);
        if (!first.Name.Equals(Database, StringComparison.OrdinalIgnoreCase))
        {
            Enter(first);
        }
    }

    public void Dispose()
    {
        try
        {
            if (Depth > 0)
            {
                Undo();
            }
        }
        catch (Exception e) when (e is SqliteFault or IOException or InvalidDataException)
        {
            // It is undone as the file is let go of.
        }
        finally
        {
            store.Dispose();
        }
    }
}
