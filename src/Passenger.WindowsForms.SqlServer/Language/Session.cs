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

    void Said(string text, int number = 0, byte grade = 0);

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
        instance.Add(this);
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

    private bool isCounted = true, isPadded = true, isShapeOnly, isAborting, hasWritten;
    private string? insertsNumbers;
    private readonly HashSet<string> averages = new(StringComparer.Ordinal);
    private DateTime moment, universal;

    public Func<bool>? IsStopped { set => store.IsStopped = () => isLetGo || value?.Invoke() == true; }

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
            next.Add(MarkFunction, _ => Stamp(), isSteady: false);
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

    public (SqlType Type, object? Value) Variable(string name) => frame.Variables.TryGetValue(name, out (SqlType, object?) known) ? known : throw new SqlFault(137, $"Must declare the scalar variable \"{name}\".", 15);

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
    private static readonly HashSet<string> SystemTables = new(StringComparer.OrdinalIgnoreCase)
    {
        "sysaltfiles", "syscacheobjects", "syscharsets", "syscolumns", "syscomments", "sysconfigures", "sysconstraints", "syscurconfigs", "sysdatabases", "sysdepends", "sysdevices", "sysfilegroups", "sysfiles", "sysforeignkeys", "sysfulltextcatalogs",
        "sysindexes", "sysindexkeys", "syslanguages", "syslockinfo", "syslogins", "sysmembers", "sysmessages", "sysobjects", "sysperfinfo", "syspermissions", "sysprocesses", "sysprotects", "sysreferences", "sysservers", "systypes", "sysusers",
    };

    public Table Find(SchemaObjectName name)
    {
        string bare = name.BaseIdentifier.Value;
        if (frame.Cause is not null && IsOfTrigger(name))
        {
            return frame.Tables[bare];
        }
        if (name.ServerIdentifier is not null || bare.StartsWith('#') || name.DatabaseIdentifier is { } database && !database.Value.Equals(Database, StringComparison.OrdinalIgnoreCase)
            || name.SchemaIdentifier is { } schema && schema.Value.ToUpperInvariant() is "SYS" or "INFORMATION_SCHEMA" || name.SchemaIdentifier is null && SystemTables.Contains(bare) && Catalog.Find(bare) is null)
        {
            throw Binder.No(name);
        }
        // A procedure's or a trigger's own schema comes before dbo.
        foreach (string kept in ((string?[])[name.SchemaIdentifier is null && frame.Schema is { } own ? InSchema.Of(own, bare) : null, Kept(name)]).OfType<string>())
        {
            if (Catalog.IsOther(kept))
            {
                throw Binder.No(name);
            }
            if (Catalog.Find(kept) is { } table)
            {
                return table;
            }
        }
        throw SqlFault.NoObject(Whole(name));
    }

    /// <summary>Whether a name is of one of a trigger's two tables.</summary>
    private static bool IsOfTrigger(SchemaObjectName name) => name.Identifiers.Count == 1 && (name.BaseIdentifier.Value.Equals(After, StringComparison.OrdinalIgnoreCase) || name.BaseIdentifier.Value.Equals(Before, StringComparison.OrdinalIgnoreCase));

    /// <summary>Runs a batch, with what its parameters are given; their values after it are <see cref="Variable"/>'s.</summary>
    public void Execute(string batch, IReadOnlyList<(string Name, SqlType Type, object? Value)>? given, IHears hears) => Answer(() =>
    {
        // One with parameters is a procedure to SQL Server, with a scope of its own that ends with it.
        Options outside = Settings;
        int depth = Depth;
        ScopeIdentity = given is null ? ScopeIdentity : null;
        try
        {
            foreach ((string name, SqlType type, object? value) in given ?? [])
            {
                frame.Variables[name] = (type, value);
            }
            List<TSqlStatement> statements = Read(batch, [.. frame.Variables.Keys]);
            if (statements.Count > 1)
            {
                _ = Foresee(statements);
            }
            _ = Run(statements, hears);
            if (given is not null)
            {
                HoldToCount(depth, hears);
            }
        }
        finally
        {
            Drop(frame);
            Settings = given is null ? Settings : outside;
        }
    }, hears);

    /// <summary>What a procedure may set for itself, and leaves as it was: what it counts, how it ends at an error, which table takes numbers of the
    /// app's own, how long what it reads is held, and the last number given in it.</summary>
    private readonly record struct Options(bool IsCounted, bool IsPadded, bool IsAborting, bool HoldsReads, string? InsertsNumbers, object? ScopeIdentity);

    private Options Settings
    {
        get => new(isCounted, isPadded, isAborting, HoldsReads, insertsNumbers, ScopeIdentity);
        set => (isCounted, isPadded, isAborting, HoldsReads, insertsNumbers, ScopeIdentity) = (value.IsCounted, value.IsPadded, value.IsAborting, value.HoldsReads, value.InsertsNumbers, value.ScopeIdentity);
    }

    /// <summary>Whether what ended the last question ends all that its client asked with it: a mistake in a question's own words ends that alone.</summary>
    public bool IsEnded { get; private set; }

    /// <summary>Calls a procedure by its name, as a client does; what it returned and what comes back, or null where it came to no end.</summary>
    public (long Status, IReadOnlyList<(Argument Given, (SqlType Type, object? Value) Left)> Back)? Call(string procedure, IReadOnlyList<Argument> given, IHears hears)
    {
        (long, IReadOnlyList<(Argument, (SqlType, object?))>)? ended = null;
        Answer(() =>
        {
            SchemaObjectName? name = new TSql160Parser(initialQuotedIdentifiers: true).ParseSchemaObjectName(new StringReader(procedure), out IList<ParseError> errors);
            if (errors.Count > 0 || name is null)
            {
                throw new SqlFault(2812, $"Could not find stored procedure '{procedure}'.");
            }
            ended = Call(IsKnown(name) ? name : throw Refusals.Unanswered(procedure), given, hears);
        }, hears);
        return ended;
    }

    private void Answer(Action work, IHears hears)
    {
        (frame, tries, Level) = (new Frame(null), 0, 0);
        caught.Clear();
        IsEnded = false;
        (moment, universal) = (DateTime.Now, DateTime.UtcNow);
        try
        {
            Catalog.Refresh();
            work();
            if (isDoomed && Depth > 0)
            {
                throw new SqlFault(3998, "Uncommittable transaction is detected at the end of the batch. The transaction is rolled back.") { IsRunning = true, IsLast = true };
            }
        }
        catch (Exception fault) when (fault is SqlFault or SqliteFault)
        {
            IsEnded = fault is not SqlFault { IsRunning: false, IsRefusal: false, IsLost: false } and not SqlFault { IsOfCall: true };
            Fail(fault, hears);
        }
    }

    private static TSqlScript Parsed(string text)
    {
        TSql160Parser parser = new(initialQuotedIdentifiers: true);
        IList<TSqlParserToken> tokens = parser.GetTokenStream(new StringReader(text), out IList<ParseError> errors);
        if (errors.Count == 0 && IsTooDeep(tokens))
        {
            throw new SqlFault(191, "Some part of your SQL statement is nested too deeply. Rewrite the query or break it up into smaller queries.", 15);
        }
        TSqlScript script = (TSqlScript)parser.Parse(tokens, out errors);
        return errors.Count == 0 ? script : throw Wrong(errors[0], tokens, script);
    }

    /// <summary>A text's statements, held to what of them is wrong whatever the tables are (<see cref="Shape"/>).</summary>
    private List<TSqlStatement> Read(string text, IEnumerable<string> given)
    {
        List<TSqlStatement> statements = [.. Parsed(text).Batches.SelectMany(each => each.Statements)];
        Declare(statements, given, isProcedure: false);
        return statements;
    }

    /// <summary>Gives the frame every variable that is declared in it, without a value: one is there from its declaration on, run or not.</summary>
    private void Declare(IEnumerable<TSqlStatement> statements, IEnumerable<string> given, bool isProcedure)
    {
        IReadOnlyList<DeclareVariableElement> variables = Shape.Hold(statements, given, isProcedure, out IReadOnlyList<DeclareTableVariableBody> tables);
        foreach (DeclareVariableElement each in variables)
        {
            frame.Variables[each.VariableName.Value] = (Binder.TypeOf(each.DataType, SqlType.Of, bare: 1), null);
        }
        foreach (DeclareTableVariableBody each in tables)
        {
            Declare(each);
        }
    }

    /// <summary>Whether a batch is nested past what its parser has room for, as it calls itself at each level: a stack that has run out would
    /// end the app. Statements that stand one after another are no deeper for it, however many.</summary>
    private static bool IsTooDeep(IList<TSqlParserToken> tokens)
    {
        const int Deepest = 1000;
        // How many statements of IF and WHILE stand in one another without a block between, here and in each bracket or block around.
        Stack<int> around = new();
        int depth = 0, signs = 0, chain = 0;
        bool isTest = false;
        TSqlTokenType last = TSqlTokenType.None;
        List<TSqlParserToken> said = [.. tokens.Where(each => each.TokenType is not (TSqlTokenType.WhiteSpace or TSqlTokenType.SingleLineComment or TSqlTokenType.MultilineComment))];
        for (int i = 0; i < said.Count; i++)
        {
            TSqlTokenType token = said[i].TokenType, next = i + 1 < said.Count ? said[i + 1].TokenType : TSqlTokenType.None;
            signs = token is TSqlTokenType.Not or TSqlTokenType.Minus or TSqlTokenType.Plus or TSqlTokenType.Tilde ? signs + 1 : 0;
            switch (token)
            {
                case TSqlTokenType.Begin when next is TSqlTokenType.Tran or TSqlTokenType.Transaction or TSqlTokenType.Distributed:
                    isTest = false;
                    break;
                case TSqlTokenType.LeftParenthesis or TSqlTokenType.Case or TSqlTokenType.Begin:
                    isTest &= token != TSqlTokenType.Begin;
                    around.Push(chain);
                    depth += chain + 1;
                    chain = 0;
                    break;
                case TSqlTokenType.RightParenthesis or TSqlTokenType.End when around.TryPop(out int outside):
                    depth -= outside + 1;
                    chain = outside;
                    break;
                case TSqlTokenType.If or TSqlTokenType.While:
                    chain = isTest || last == TSqlTokenType.Else ? chain + 1 : 1;
                    isTest = true;
                    break;
                default:
                    isTest &= !IsFirst(said[i], next);
                    break;
            }
            last = token;
            if (depth + chain > Deepest || signs > Deepest)
            {
                return true;
            }
        }
        return false;

        // Whether a word begins a statement, and so ends the test before it.
        static bool IsFirst(TSqlParserToken word, TSqlTokenType next) => word.TokenType switch
        {
            TSqlTokenType.Update => next != TSqlTokenType.LeftParenthesis,
            TSqlTokenType.Identifier => word.Text.Equals("THROW", StringComparison.OrdinalIgnoreCase),
            _ => word.TokenType is TSqlTokenType.Select or TSqlTokenType.Insert or TSqlTokenType.Delete or TSqlTokenType.Set or TSqlTokenType.Print or TSqlTokenType.Exec or TSqlTokenType.Execute or TSqlTokenType.Declare or TSqlTokenType.Return or TSqlTokenType.Raiserror
                or TSqlTokenType.Create or TSqlTokenType.Alter or TSqlTokenType.Drop or TSqlTokenType.Truncate or TSqlTokenType.Commit or TSqlTokenType.Rollback or TSqlTokenType.Save or TSqlTokenType.Break or TSqlTokenType.Continue or TSqlTokenType.Use or TSqlTokenType.With or TSqlTokenType.Semicolon,
        };
    }

    /// <summary>What the parser finds wrong, by the number SQL Server has for it.</summary>
    private static SqlFault Wrong(ParseError error, IList<TSqlParserToken> tokens, TSqlFragment script)
    {
        List<TSqlTokenType> from = [.. tokens.SkipWhile(each => each.Offset < error.Offset).Where(each => each.TokenType != TSqlTokenType.WhiteSpace).Take(4).Select(each => each.TokenType)];
        if (from is [TSqlTokenType.Create or TSqlTokenType.Alter, TSqlTokenType.Proc or TSqlTokenType.Procedure, ..] or [TSqlTokenType.Create, TSqlTokenType.Or, TSqlTokenType.Alter, TSqlTokenType.Proc or TSqlTokenType.Procedure])
        {
            return new SqlFault(111, "'CREATE/ALTER PROCEDURE' must be the first statement in a query batch.", 15) { Line = error.Line };
        }
        if (from is [TSqlTokenType.Create or TSqlTokenType.Alter, TSqlTokenType.Trigger, ..])
        {
            return new SqlFault(111, $"'{(from[0] == TSqlTokenType.Create ? "CREATE" : "ALTER")} TRIGGER' must be the first statement in a query batch.", 15) { Line = error.Line };
        }
        if (from is [TSqlTokenType.Create, TSqlTokenType.Schema, ..])
        {
            return new SqlFault(111, "'CREATE SCHEMA' must be the first statement in a query batch.", 15) { Line = error.Line };
        }
        string message = Named(error, script);
        int number = message.StartsWith("Must pass parameter number", StringComparison.Ordinal) ? 119 : message.StartsWith("Cannot use the OUTPUT option", StringComparison.Ordinal) ? 179 : 102;
        const string Unended = "A MERGE statement must be terminated by a semi-colon (;)";
        (number, message) = message == Unended ? (10713, message + ".") : (number, message);
        return new SqlFault(number, message, 15) { Line = error.Line };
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

    private SqlFault Of(SqliteFault fault) => (fault.Code & 0xFF) switch
    {
        Native.Interrupted or Native.Busy when isLetGo => IsKilled(),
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
        // A name that was wrong before anything ran leaves the count as it was.
        (LastError, LastCount) = (fault.Number, fault.IsRunning || fault.Number == SqlFault.NotThere ? 0 : LastCount);
        Count(fault);
        bool isLost = IsLost;
        if (Depth > 0 && (isLost || fault.Undoes || isDoomed && fault.EndsBatch))
        {
            bool isTold = !isImplicit;
            Undo();
            Tell(isTold, hears.Undone);
        }
        hears.Fault(fault);
        if (isLost && !fault.IsLost)
        {
            hears.Fault(Refusals.Undone());
        }
    }

    /// <summary>Tells a client of the end of a transaction that it knows of.</summary>
    private static void Tell(bool isTold, Action tell)
    {
        if (isTold)
        {
            tell();
        }
    }

    /// <summary>Whether the database's file is gone from where it was opened: nothing written now would be in one a person has.</summary>
    public bool IsGone => store.IsGone;

    /// <summary>Binds each statement before the first is run, so that a batch with a part that is refused changes nothing. Once one of them
    /// makes or changes a table, only a refusal still counts: what is said of a name then may no longer be so as its turn comes. What
    /// stands in a branch is left for its turn, as it may have none, but where the whole is asked for: a procedure's, as it is made.</summary>
    private bool Foresee(IEnumerable<TSqlStatement> statements, bool isChanged = false, bool isWhole = false)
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
                        isChanged = Foresee(block.StatementList.Statements, isChanged, isWhole);
                        break;
                    case IfStatement choice:
                        _ = new Binder(this).Test(choice.Predicate, new Scope());
                        isChanged = !isWhole || Foresee(choice.ElseStatement is null ? [choice.ThenStatement] : [choice.ThenStatement, choice.ElseStatement], isChanged, isWhole);
                        break;
                    case WhileStatement loop:
                        _ = new Binder(this).Test(loop.Predicate, new Scope());
                        isChanged = !isWhole || Foresee([loop.Statement], isChanged, isWhole);
                        break;
                    case TryCatchStatement guarded:
                        isChanged = Foresee(guarded.TryStatements?.Statements ?? [], isChanged, isWhole);
                        isChanged = !isWhole || Foresee(guarded.CatchStatements?.Statements ?? [], isChanged, isWhole);
                        break;
                    default:
                        isChanged |= !Bind(statement);
                        break;
                }
            }
            catch (SqlFault fault) when (fault.Number == Explicit)
            {
                // Whether it may is known as its turn comes, of a setting that may be made before.
            }
            catch (SqlFault fault) when (fault.Number == SqlFault.NotThere || (isChanged || IsOfTables(statement)) && !fault.IsRefusal)
            {
                // Not there yet, or no longer: SQL Server too says so only as the statement's turn comes.
                isChanged = true;
            }
        }
        return isChanged;
    }

    private static bool IsOfRows(TSqlStatement statement) => statement is InsertStatement or UpdateStatement or DeleteStatement or MergeStatement;

    private static bool IsOfTables(TSqlStatement statement) => statement is CreateTableStatement or AlterTableStatement or DropTableStatement or CreateIndexStatement or DropIndexStatement or TruncateTableStatement or CreateDatabaseStatement or DropDatabaseStatement or ProcedureStatementBody or TriggerStatementBody or DropTriggerStatement or EnableDisableTriggerStatement or DropProcedureStatement;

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
            case MergeStatement merge:
                _ = Merged(merge.MergeSpecification);
                return true;
            case DeclareTableVariableStatement:
                return true;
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
            case BreakStatement or ContinueStatement or ReturnStatement or ThrowStatement or RaiseErrorStatement:
                return true;
            case var _ when IsForNothing(statement):
                return true;
            case ExecuteStatement execute:
                ForeseeCall(execute);
                return false;
            default:
                return Planned(statement) is null ? throw Binder.No(statement) : false;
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

    /// <summary>Has what a called procedure is refused for refuse its caller too, before anything of either is done.</summary>
    private void ForeseeCall(ExecuteStatement execute)
    {
        HoldToKnown(execute);
        if (execute.ExecuteSpecification.ExecutableEntity is not ExecutableProcedureReference || Procedure(Named(execute.ExecuteSpecification)) is not { } text || !foreseen.Add(text))
        {
            return;
        }
        Frame outer = frame;
        frame = new Frame(Kept(Named(execute.ExecuteSpecification)), outer);
        try
        {
            ProcedureStatementBody made = Written<ProcedureStatementBody>(text);
            Take(Parameters(made.Parameters), made.StatementList.Statements);
            _ = Foresee(made.StatementList.Statements);
        }
        catch (SqlFault fault) when (!fault.IsRefusal)
        {
            // Said as its turn comes.
        }
        finally
        {
            Drop(frame);
            frame = outer;
            _ = foreseen.Remove(text);
        }
    }

    /// <summary>Runs statements in turn. An error of one is told, and the next runs, but for those that end a batch: a name's, a refusal
    /// and a failed conversion.</summary>
    private Flow Run(IEnumerable<TSqlStatement> statements, IHears hears)
    {
        foreach (TSqlStatement statement in statements)
        {
            try
            {
                store.Heed();
                Catalog.Refresh();
                Flow after;
                while (!IsRun(statement, hears, out after))
                {
                    // Bound again, to the tables as another connection has changed them meanwhile.
                }
                if (IsLost)
                {
                    throw Refusals.Undone();
                }
                Pass(statement);
                if (after != Flow.On)
                {
                    return after;
                }
            }
            catch (SqlFault fault) when (Placed(fault, statement).IsRunning && (tries > 0 || !fault.EndsBatch) && !IsLost)
            {
                bool isOfRows = IsOfRows(statement);
                fault.IsTerminated = isOfRows && fault.Number is not (Doomed or Twice or Explicit) && !fault.IsAborting;
                LastCount = 0;
                if (tries > 0)
                {
                    if (isOfRows || statement is SelectStatement { QueryExpression: not QuerySpecification { SelectElements: [SelectSetVariable, ..] } })
                    {
                        hears.Done(isCounted ? 0 : null);
                    }
                    throw;
                }
                Fail(fault, hears);
            }
        }
        return Flow.On;
    }

    /// <summary>What @@ERROR and @@ROWCOUNT are once a statement has ended well. What is made of others leaves both as the last of them did, and
    /// so does a variable declared without a value.</summary>
    private void Pass(TSqlStatement statement)
    {
        if (statement is ExecuteStatement or IfStatement or WhileStatement or BeginEndBlockStatement or ReturnStatement or BreakStatement or ContinueStatement || statement is DeclareVariableStatement declared && declared.Declarations.All(each => each.Value is null))
        {
            return;
        }
        LastError = IsOfRows(statement) ? left : 0;
        LastCount = statement is SelectStatement or TryCatchStatement || IsOfRows(statement) ? LastCount : statement is SetVariableStatement or DeclareVariableStatement ? 1 : 0;
    }

    /// <summary>An error with the line and the procedure of its statement, where it tells none of its own.</summary>
    private SqlFault Placed(SqlFault fault, TSqlStatement statement)
    {
        if (fault.Procedure is null)
        {
            (fault.Procedure, fault.IsAborting) = (frame.Name ?? string.Empty, isAborting);
            // Said of a trigger's own statement too, though all is undone with it.
            fault.IsTerminated |= frame.Cause is not null && IsOfRows(statement) && !fault.EndsByItself && !fault.IsOfTrigger && fault.IsRunning;
        }
        fault.Line = fault.Line == 0 ? statement.StartLine : fault.Line;
        return fault;
    }

    private bool IsRun(TSqlStatement statement, IHears hears, out Flow after)
    {
        after = Flow.On;
        try
        {
            after = Run(statement, hears);
            return true;
        }
        catch (StaleException)
        {
            return false;
        }
    }

    private Flow Run(TSqlStatement statement, IHears hears)
    {
        if (isDoomed && Depth > 0 && statement is not (SelectStatement or DeclareVariableStatement or DeclareTableVariableStatement or SetVariableStatement or PrintStatement or PredicateSetStatement or IfStatement or WhileStatement or BeginEndBlockStatement or TryCatchStatement
            or ReturnStatement or BreakStatement or ContinueStatement or ThrowStatement or RaiseErrorStatement or ExecuteStatement) && !(statement is RollbackTransactionStatement rolled && !IsSaved(Named(rolled.Name))))
        {
            throw statement is RollbackTransactionStatement ? new SqlFault(3931, "The current transaction cannot be committed and cannot be rolled back to a savepoint. Roll back the entire transaction.") { IsRunning = true, IsLast = true } : new SqlFault(Doomed, "The current transaction cannot be committed and cannot support operations that write to the log file. Roll back the transaction.") { IsRunning = true };
        }
        if (isShapeOnly && (IsOfRows(statement) || IsOfTables(statement)))
        {
            // Only the columns of what is asked for are to be told, as a data adapter does of a procedure that may write.
            return Flow.On;
        }
        bool isTold;
        switch (statement)
        {
            case SelectStatement select:
                Selected(select)(hears);
                return Flow.On;
            case InsertStatement insert:
                Inserted(insert.InsertSpecification)(hears);
                return Flow.On;
            case UpdateStatement update:
                Updated(update.UpdateSpecification)(hears);
                return Flow.On;
            case DeleteStatement delete:
                Deleted(delete.DeleteSpecification)(hears);
                return Flow.On;
            case MergeStatement merge:
                Merged(merge.MergeSpecification)(hears);
                return Flow.On;
            case DeclareTableVariableStatement:
                return Flow.On;
            case DeclareVariableStatement declare:
                Declare(declare, isRun: true);
                return Flow.On;
            case SetVariableStatement set:
                Set(set);
                return Flow.On;
            case PrintStatement print:
                hears.Said((string?)One(print.Expression, SqlType.LongWide) ?? string.Empty);
                return Flow.On;
            case PredicateSetStatement set:
                Set(set);
                return Flow.On;
            case SetTransactionIsolationLevelStatement level:
                HoldsReads = level.Level is IsolationLevel.RepeatableRead or IsolationLevel.Serializable;
                return Flow.On;
            case BeginTransactionStatement { Distributed: false } begin:
                Begin(Named(begin.Name));
                if (Depth == 1)
                {
                    hears.Begun();
                }
                return Flow.On;
            case CommitTransactionStatement:
                isTold = !isImplicit;
                Commit();
                Tell(isTold && Depth == 0, hears.Committed);
                return Flow.On;
            case RollbackTransactionStatement rollback:
                isTold = !isImplicit;
                Rollback(Named(rollback.Name));
                Tell(isTold && Depth == 0, hears.Undone);
                return Flow.On;
            case SaveTransactionStatement save:
                Save(Named(save.Name) ?? throw Binder.No(save));
                return Flow.On;
            case IfStatement choice:
                bool isSo = IsSo(choice.Predicate);
                (LastError, LastCount) = (0, 0);
                return Run(isSo ? [choice.ThenStatement] : choice.ElseStatement is null ? [] : [choice.ElseStatement], hears);
            case WhileStatement loop:
                while (IsSo(loop.Predicate))
                {
                    (LastError, LastCount) = (0, 0);
                    store.Heed();
                    Flow turn = Run([loop.Statement], hears);
                    if (turn is Flow.Broken or Flow.Returned)
                    {
                        return turn == Flow.Broken ? Flow.On : turn;
                    }
                }
                return Flow.On;
            case BreakStatement:
                return Flow.Broken;
            case ContinueStatement:
                return Flow.Continued;
            case ReturnStatement end:
                frame.Status = end.Expression is null ? null : (long?)One(end.Expression, SqlType.Int) ?? Nothing();
                return Flow.Returned;

                long Nothing()
                {
                    hears.Said($"The '{InSchema.Bare(frame.Kept ?? string.Empty)}' procedure attempted to return a status of NULL, which is not allowed. A status of 0 will be returned instead.", 282);
                    return 0;
                }

            case TryCatchStatement guarded:
                return Try(guarded, hears);
            case ThrowStatement thrown:
                throw Thrown(thrown);
            case RaiseErrorStatement raise:
                Raise(raise, hears);
                return Flow.On;
            case BeginEndBlockStatement block:
                return Run(block.StatementList.Statements, hears);
            case SetIdentityInsertStatement numbers:
                insertsNumbers = numbers.IsOn ? Find(numbers.Table).Name : null;
                return Flow.On;
            case UseStatement use:
                Move(use.DatabaseName.Value);
                return Flow.On;
            case AlterDatabaseStatement when Depth > 0:
                throw new SqlFault(226, "ALTER DATABASE statement not allowed within multi-statement transaction.") { IsRunning = true };
            case AlterDatabaseSetStatement { UseCurrent: true } when IsFirst(Database):
                throw new SqlFault(12104, $"ALTER DATABASE CURRENT failed because '{Instance.First}' is a system database. System databases cannot be altered by using the CURRENT keyword. Use the database name to alter a system database.") { IsRunning = true };
            case AlterDatabaseSetStatement set when !set.UseCurrent && FileOf(set.DatabaseName.Value) is null:
                throw Unaltered(set.DatabaseName.Value);
            case CreateDatabaseStatement when Depth > 0:
                throw new SqlFault(226, "CREATE DATABASE statement not allowed within multi-statement transaction.") { IsRunning = true };
            case DropDatabaseStatement when Depth > 0:
                throw new SqlFault(574, "DROP DATABASE statement cannot be used inside a user transaction.") { IsRunning = true };
            case CreateDatabaseStatement create:
                instance.Create(create);
                return Flow.On;
            case DropDatabaseStatement drop:
                instance.Drop(drop, Database, IsLeft);
                return Flow.On;
            case AlterDatabaseSetStatement set when !set.UseCurrent && IsFirst(set.DatabaseName.Value) && Whose(set) is { } kind:
                throw new SqlFault(5058, $"Option '{kind}' cannot be set in database '{Instance.First}'.") { IsRunning = true };
            case AlterDatabaseSetStatement { Termination: { } how } set when Whose(set) is not null:
                EndOthers(set, how, hears);
                return Flow.On;
            case AlterDatabaseSetStatement set when set.Options.Any(each => each.OptionKind is DatabaseOptionKind.SingleUser or DatabaseOptionKind.RestrictedUser):
                // SQL Server waits for the others until its client gives up, which over a pipe it never does: here they are waited for as elsewhere.
                string asked = set.UseCurrent ? Database : set.DatabaseName.Value;
                return IsLeft(FileOf(asked) ?? throw Unaltered(asked)) ? Flow.On : throw InUse(asked);
            case var _ when IsForNothing(statement):
                return Flow.On;
            case ExecuteStatement execute:
                Execute(execute, hears);
                return Flow.On;
            default:
                lost = null;
                try
                {
                    if (!Change(statement))
                    {
                        throw Binder.No(statement);
                    }
                }
                catch (SqlFault fault)
                {
                    fault.IsOfTable = !fault.IsRefusal;
                    fault.IsRunning |= !fault.IsRefusal;
                    throw;
                }
                return lost is { } missing ? throw missing : Flow.On;
        }
    }

    private bool IsSo(BooleanExpression said)
    {
        Binder binder = new(this);
        string test = binder.Test(said, new Scope());
        return Running(() => store.One($"SELECT {test}", binder.Given)) is 1L;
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
            if (isRun && each.Value is not null)
            {
                // One without a value keeps what it has in a loop's next turn.
                frame.Variables[each.VariableName.Value] = (type, One(each.Value, type));
            }
        }
    }

    private void Set(SetVariableStatement set)
    {
        if (set.Expression is null)
        {
            throw Binder.No(set);
        }
        SqlType type = Variable(set.Variable.Name).Type;
        frame.Variables[set.Variable.Name] = (type, One(Assigned(set.AssignmentKind, set.Variable, set.Expression), type));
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
        if ((set.Options & ~Taken) != 0 || !set.IsOn && (set.Options & AsIs & ~SetOptions.ArithAbort & ~SetOptions.AnsiDefaults & ~SetOptions.AnsiPadding) != 0 || set.IsOn && (set.Options & (SetOptions.ImplicitTransactions | SetOptions.NumericRoundAbort)) != 0)
        {
            throw Binder.No(set);
        }
        isPadded = set.Options.HasFlag(SetOptions.AnsiPadding) ? set.IsOn : isPadded;
        isCounted = set.Options.HasFlag(SetOptions.NoCount) ? !set.IsOn : isCounted;
        isAborting = set.Options.HasFlag(SetOptions.XactAbort) ? set.IsOn : isAborting;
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
                    frame.Variables[sets[i].Variable.Name] = (types[i], Conversions.To(row[i], asked.Fields[i].Type, types[i]));
                }
            }
            LastCount = count;
            return count;
        });
    }

    /// <summary>SELECT @a = @a + name FROM …: each row's values are made from those of the row before it, and each value from those left of it.</summary>
    private Action<IHears> Gathered(QuerySpecification query, List<SelectSetVariable> sets)
    {
        // In which order the rows are gathered is not SQL Server's to promise, but a server asked follows one by columns of a single table.
        if (query.OrderByClause is { } order && !(query.TopRowFilter is null && query.FromClause?.TableReferences is [NamedTableReference] && order.OrderByElements.All(each => each.Expression is ColumnReferenceExpression)) || query.GroupByClause is not null || query.UniqueRowFilter == UniqueRowFilter.Distinct || query.WhereClause is not null && Follows.Any(sets, query.WhereClause))
        {
            throw Binder.No(query);
        }
        gathered.Clear();
        gathered.AddRange(sets.Select(each => each.Variable.Name).Distinct(StringComparer.OrdinalIgnoreCase));
        try
        {
            QuerySpecification plain = new() { FromClause = query.FromClause, WhereClause = query.WhereClause, TopRowFilter = query.TopRowFilter, OrderByClause = query.OrderByClause };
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
                    frame.Variables[each] = (Variable(each).Type, kept[i]);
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
        if (hasWritten && Depth == 0 && !isLetGo)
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

    /// <summary>What a pooled connection is given back as: with nothing open, and nothing set. One that was ended is opened anew.</summary>
    public void Reset(Database first)
    {
        LetGoOfAll();
        if (Depth > 0)
        {
            Undo();
        }
        (isCounted, isPadded, isShapeOnly, AsksKeys, HoldsReads, insertsNumbers, LastIdentity, ScopeIdentity, LastError) = (true, true, false, false, false, null, null, null, 0);
        (isDoomed, isAborting) = (false, false);
        if (isLetGo || !first.Name.Equals(Database, StringComparison.OrdinalIgnoreCase))
        {
            Enter(first);
            isLetGo = false;
        }
    }

    public void Dispose()
    {
        instance.Remove(this);
        lock (Work)
        {
            Close();
        }
    }

    private void Close()
    {
        LetGoOfAll();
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
