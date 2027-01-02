using System.Globalization;
using System.Text;
using Microsoft.SqlServer.TransactSql.ScriptDom;
using Passenger.WindowsForms.SqlServer.Store;

namespace Passenger.WindowsForms.SqlServer.Language;

/// <summary>What a procedure is called with: a value, the name before it, and the caller's variable that takes what comes back.</summary>
internal sealed record Argument(string? Name, SqlType Type, object? Value)
{
    /// <summary>What a message calls its type.</summary>
    public string Called { get; init; } = Type.Name;

    public bool IsBack { get; init; }

    /// <summary>Whether what the procedure itself has for it is asked for.</summary>
    public bool IsPreset { get; init; }

    public string? Variable { get; init; }
}

/// <summary>A procedure's parameter, with what stands for it where none is given.</summary>
internal sealed record Parameter(string Name, SqlType Type, ScalarExpression? Preset, bool IsBack);

/// <summary>Procedures, which the database keeps as they were written and which are read as they are called, and what they are written
/// with: errors that are caught and thrown, and turns taken again.</summary>
internal sealed partial class Session
{
    /// <summary>What comes after a statement: the next, or the end of a loop, of one turn of it, or of the whole.</summary>
    private enum Flow
    {
        On, Broken, Continued, Returned,
    }

    /// <summary>What a batch, a procedure or a text run by one has of its own.</summary>
    private sealed class Frame(string? kept, Frame? outer = null)
    {
        /// <summary>The store's name for the procedure or trigger it is; null for a text's.</summary>
        public string? Kept => kept;

        /// <summary>What an error in it is told to be from: a trigger's schema isn't said.</summary>
        public string? Name => kept is null ? null : Cause is null ? InSchema.Said(kept) : InSchema.Bare(kept);

        /// <summary>The schema whose tables its queries find before those of dbo; null for dbo's own.</summary>
        public string? Schema => kept is not null && InSchema.Schema(kept) is not InSchema.Usual and var own ? own : null;

        public Frame? Outer { get; set; } = outer;

        /// <summary>What it is run for, where it is a trigger's.</summary>
        public Cause? Cause { get; init; }

        public Dictionary<string, Table> Tables { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Dictionary<string, (SqlType Type, object? Value)> Variables { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>How grave the worst error told was, which a procedure that returns no number of its own is answered by.</summary>
        public byte Worst { get; set; }

        public long? Status { get; set; }
    }

    /// <summary>The number of what is said where a procedure leaves another count of transactions than it met.</summary>
    private const int Unmatched = 266;

    /// <summary>The number of what is refused of a transaction that can only be undone.</summary>
    private const int Doomed = 3930;

    private const string ExecuteSql = "sp_executesql";

    private Frame frame = new(null);

    /// <summary>The errors of the CATCH blocks that are run, the innermost on top.</summary>
    private readonly Stack<SqlFault> caught = [];

    private readonly HashSet<string> foreseen = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>How many TRY blocks are run, whoever's they are.</summary>
    private int tries;

    /// <summary>Whether an error that was caught has left the open transaction fit for nothing but to be undone.</summary>
    private bool isDoomed;

    /// <summary>How many procedures are run, one inside another.</summary>
    public int Level { get; private set; }

    public SqlFault? Caught => caught.TryPeek(out SqlFault? fault) ? fault : null;

    /// <summary>1 for a transaction that can be saved, -1 for one that can only be undone, 0 for none.</summary>
    public long State => Depth == 0 ? 0 : isDoomed ? -1 : 1;

    private Action? Made(ProcedureStatementBody create)
    {
        ProcedureReference reference = create.ProcedureReference;
        string bare = reference.Name.BaseIdentifier.Value;
        if (!IsHere(reference.Name) || bare.StartsWith('#') || reference.Number is not null || create.IsForReplication || create.MethodSpecifier is not null
            || create.Options.Any(each => each.OptionKind is not (ProcedureOptionKind.Recompile or ProcedureOptionKind.Encryption or ProcedureOptionKind.ExecuteAs)))
        {
            throw Binder.No(reference.Name);
        }
        string name = Placed(reference.Name);
        bool isThere = Catalog.Procedure(name) is not null;
        if (IsNamed(name) && (!isThere || create is CreateProcedureStatement))
        {
            throw IsThere(bare);
        }
        if (!isThere && create is AlterProcedureStatement)
        {
            throw SqlFault.NoObject(Whole(reference.Name));
        }
        SqlFault? refused = Held(new Frame(name), create.StatementList.Statements, Parameters(create.Parameters), isProcedure: true);
        string text = string.Concat(create.ScriptTokenStream.Select(each => each.Text));
        return () =>
        {
            Catalog.Keep(name, text);
            Tell(refused, ToldOfProcedure(name));
        };
    }

    /// <summary>Holds the statements of a procedure or a trigger to what is known as it is made. What of them can't be answered is given back: it is
    /// kept all the same, as the rest of the app may well do without it, and refused as its turn comes, by the same words.</summary>
    private SqlFault? Held(Frame made, IList<TSqlStatement> statements, IReadOnlyList<Parameter> parameters, bool isProcedure)
    {
        Frame outer = frame;
        frame = made;
        try
        {
            Take(parameters, statements, isProcedure);
            _ = Foresee(statements, isWhole: true);
            return null;
        }
        catch (SqlFault fault) when (fault.IsRefusal)
        {
            return fault;
        }
        finally
        {
            Drop(frame);
            frame = outer;
        }
    }

    private static string ToldOfProcedure(string name) => $"the procedure {InSchema.Said(name)} is kept, and refused where it is called";

    private static void Tell(SqlFault? refused, string what)
    {
        if (refused is not null)
        {
            ConnectionText.Tell($"{what}: line {refused.Line.ToString(CultureInfo.InvariantCulture)}: {refused.Message}");
        }
    }

    private readonly Dictionary<string, TSqlStatement> written = new(StringComparer.Ordinal);

    /// <summary>A procedure or a trigger, read from its text once.</summary>
    private T Written<T>(string text)
        where T : TSqlStatement
    {
        const int Most = 500;
        if (!written.TryGetValue(text, out TSqlStatement? made))
        {
            if (written.Count >= Most)
            {
                written.Clear();
            }
            written[text] = made = Parsed(text).Batches[0].Statements[0];
        }
        return (T)made;
    }

    /// <summary>Whether anything of the database's has a name.</summary>
    private bool IsNamed(string name) => IsTaken(name) || Catalog.Procedure(name) is not null || Catalog.Trigger(name) is not null;

    private static SqlFault IsThere(string name) => new(2714, $"There is already an object named '{name}' in the database.");

    private bool IsHere(SchemaObjectName name) => name.ServerIdentifier is null && (name.DatabaseIdentifier is null || name.DatabaseIdentifier.Value.Equals(Database, StringComparison.OrdinalIgnoreCase));

    public static string Whole(SchemaObjectName name) => string.Join('.', name.Identifiers.Select(each => each.Value));

    /// <summary>What kind of thing a name is of, as DROP calls each; null for none.</summary>
    private string? Kind(string name) => Catalog.Find(name) is not null ? "table" : Catalog.Procedure(name) is not null ? "procedure" : Catalog.Trigger(name) is not null ? "trigger" : null;

    private static SqlFault OfAnother(string name, string asked, string kind) => new(3705, $"Cannot use DROP {asked.ToUpperInvariant()} with '{name}' because '{name}' is a {kind}. Use DROP {kind.ToUpperInvariant()}.");

    private Action Dropped(DropObjectsStatement drop, string kind, Action<string> forget)
    {
        List<string> gone = [];
        List<SqlFault> missing = [];
        foreach (SchemaObjectName each in drop.Objects)
        {
            string name = Whole(each);
            if (!IsHere(each) || each.BaseIdentifier.Value.StartsWith('#'))
            {
                throw Binder.No(drop);
            }
            string? kept = Kept(each), what = kept is null ? null : Kind(kept);
            if (what == kind)
            {
                gone.Add(kept!);
            }
            else if (what is not null)
            {
                throw OfAnother(name, kind, what);
            }
            else if (!drop.IsIfExists)
            {
                missing.Add(new SqlFault(SqlFault.Nothing, $"Cannot drop the {kind} '{Whole(each)}', because it does not exist or you do not have permission.", 11));
            }
        }
        return () =>
        {
            gone.ForEach(forget);
            // The others are gone all the same.
            lost = missing.Count == 0 ? null : new SqlFault(missing[0]) { IsRunning = true, Then = missing[1..] };
        };
    }

    /// <summary>What DROP PROCEDURE has to say once what it did is saved.</summary>
    private SqlFault? lost;

    private static List<Parameter> Parameters(IEnumerable<ProcedureParameter> declared)
    {
        List<Parameter> all = [];
        foreach (ProcedureParameter each in declared)
        {
            if (each.IsVarying || each.Modifier == ParameterModifier.ReadOnly)
            {
                throw Binder.No(each);
            }
            string name = each.VariableName.Value;
            all.Add(all.Exists(other => other.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ? throw Shape.Twice(name, each.StartLine)
                : new Parameter(name, Binder.TypeOf(each.DataType, SqlType.Of, bare: 1), each.Value, each.Modifier == ParameterModifier.Output));
        }
        return all;
    }

    /// <summary>Gives the frame a procedure's parameters and the variables of all its statements, each without a value yet.</summary>
    private void Take(IReadOnlyList<Parameter> parameters, IList<TSqlStatement> statements, bool isProcedure = true)
    {
        Declare(statements, parameters.Select(each => each.Name), isProcedure);
        foreach (Parameter each in parameters)
        {
            frame.Variables[each.Name] = (each.Type, null);
        }
    }

    /// <summary>EXECUTE of a procedure, or of a text.</summary>
    private void Execute(ExecuteStatement execute, IHears hears)
    {
        ExecuteSpecification asked = execute.ExecuteSpecification;
        HoldToKnown(execute);
        if (asked.ExecutableEntity is ExecutableStringList texts)
        {
            string text = string.Concat(texts.Strings.Select(each => (string?)One(each, SqlType.LongWide)));
            _ = Within(new Frame(null), () => Read(text, []), hears);
            return;
        }
        SchemaObjectName name = Named(asked);
        List<Argument> given = Given(asked.ExecutableEntity.Parameters);
        if (Call(name, given, hears) is not { } ended)
        {
            return;
        }
        foreach ((Argument each, (SqlType type, object? value)) in ended.Back)
        {
            Assign(each.Variable!, type, value);
        }
        if (asked.Variable is { } status)
        {
            Assign(status.Name, SqlType.Int, ended.Status);
        }
    }

    private void Assign(string variable, SqlType from, object? value)
    {
        SqlType to = Variable(variable).Type;
        frame.Variables[variable] = (to, Running(() => Conversions.To(value, from, to)));
    }

    private static SchemaObjectName Named(ExecuteSpecification asked) => ((ExecutableProcedureReference)asked.ExecutableEntity).ProcedureReference.ProcedureReference.Name;

    /// <summary>Refuses what isn't done here of EXECUTE, before anything of its batch is.</summary>
    private void HoldToKnown(ExecuteStatement execute)
    {
        ExecuteSpecification asked = execute.ExecuteSpecification;
        if (asked.LinkedServer is not null || asked.ExecuteContext is not null || execute.Options.Any(each => each.OptionKind != ExecuteOptionKind.Recompile) || asked.ExecutableEntity switch
            {
                ExecutableStringList texts => texts.Parameters.Count > 0,
                ExecutableProcedureReference { AdHocDataSource: null, ProcedureReference: { ProcedureVariable: null, ProcedureReference.Number: null } } => !IsKnown(Named(asked)),
                _ => true,
            })
        {
            throw Binder.No(execute);
        }
    }

    /// <summary>Whether a name is a procedure's of the app's, or of nobody: another of the server's own is refused as such.</summary>
    private bool IsKnown(SchemaObjectName name)
    {
        string bare = name.BaseIdentifier.Value;
        return Procedure(name) is not null || bare.Equals(ExecuteSql, StringComparison.OrdinalIgnoreCase) || IsOfLocks(bare) || IsRename(bare) || IsHere(name) && name.SchemaIdentifier?.Value.Equals("sys", StringComparison.OrdinalIgnoreCase) != true
            && !bare.StartsWith("sp_", StringComparison.OrdinalIgnoreCase) && !bare.StartsWith("xp_", StringComparison.OrdinalIgnoreCase) && !bare.StartsWith('#');
    }

    private string? Procedure(SchemaObjectName name) => IsHere(name) && Kept(name) is { } kept ? Catalog.Procedure(kept) : null;

    /// <summary>What a call in a batch gives, each as it is there: how it becomes the parameter's is another's to say.</summary>
    private List<Argument> Given(IList<ExecuteParameter> parameters)
    {
        List<Argument> given = [];
        foreach (ExecuteParameter each in parameters)
        {
            string? name = each.Variable?.Name;
            given.Add(each.ParameterValue switch
            {
                DefaultLiteral => new Argument(name, SqlType.Int, null) { IsPreset = true },
                IdentifierLiteral word => new Argument(name, new SqlType(SqlKind.NVarChar, Math.Max(1, word.Value.Length)), word.Value),
                VariableReference variable => new Argument(name, Variable(variable.Name).Type, Variable(variable.Name).Value) { IsBack = each.IsOutput, Variable = variable.Name },
                { } value => Of(value, name),
                _ => throw Binder.No(each),
            });
        }
        return given;

        Argument Of(ScalarExpression value, string? name)
        {
            Binder binder = new(this);
            Bound bound = binder.Of(value, new Scope());
            return new Argument(name, bound.Type, Running(() => store.One($"SELECT {bound.Sql}", binder.Given))) { Called = bound.Called };
        }
    }

    /// <summary>Calls a procedure: what it returns, and what comes back of its parameters; null where an error ended it.</summary>
    private (long Status, IReadOnlyList<(Argument, (SqlType, object?))> Back)? Call(SchemaObjectName name, IReadOnlyList<Argument> given, IHears hears)
    {
        if (Procedure(name) is not { } text)
        {
            if (IsOfLocks(name.BaseIdentifier.Value))
            {
                return (Lock(name.BaseIdentifier.Value, given), []);
            }
            if (IsRename(name.BaseIdentifier.Value))
            {
                return (Rename(given, hears), []);
            }
            return name.BaseIdentifier.Value.Equals(ExecuteSql, StringComparison.OrdinalIgnoreCase) ? ExecuteText(given, hears) : throw Unfit(new SqlFault(2812, $"Could not find stored procedure '{Whole(name)}'."));
        }
        ProcedureStatementBody made = Written<ProcedureStatementBody>(text);
        string kept = Catalog.Procedures.First(each => Is(each, Kept(name)!)), known = InSchema.Bare(kept);
        List<Parameter> parameters = Parameters(made.Parameters);
        if (given.Count > parameters.Count)
        {
            throw Unfit(parameters.Count == 0 ? new SqlFault(8146, $"Procedure {known} has no parameters and arguments were supplied.") : new SqlFault(8144, $"Procedure or function {known} has too many arguments specified."));
        }
        Frame inner = new(kept);
        Argument?[] taken = Fit(given, parameters, missing => new SqlFault(201, $"Procedure or function '{known}' expects parameter '{missing}', which was not supplied."), unknown => new SqlFault(8145, $"{unknown} is not a parameter for procedure {known}."));
        return Within(inner, () =>
        {
            Take(parameters, made.StatementList.Statements);
            Give(inner, parameters, taken);
            return made.StatementList.Statements;
        }, hears) ? (inner.Status ?? (inner.Worst > 10 ? 10 - inner.Worst : 0), Back(inner, parameters, taken)) : null;
    }

    private static IReadOnlyList<(Argument, (SqlType, object?))> Back(Frame inner, List<Parameter> parameters, Argument?[] taken) =>
        [.. parameters.Index().Where(each => taken[each.Index] is { IsBack: true }).Select(each => (taken[each.Index]!, inner.Variables[each.Item.Name]))];

    /// <summary>A mistake in calling, which ends the call alone.</summary>
    private static SqlFault Unfit(SqlFault fault)
    {
        (fault.IsRunning, fault.IsOfCall) = (true, true);
        return fault;
    }

    /// <summary>Which argument each parameter is given.</summary>
    private static Argument?[] Fit(IReadOnlyList<Argument> given, List<Parameter> parameters, Func<string, SqlFault> missing, Func<string, SqlFault> unknown)
    {
        Argument?[] taken = new Argument?[parameters.Count];
        string? stranger = null;
        for (int i = 0; i < given.Count; i++)
        {
            string? name = given[i].Name;
            int at = name is null ? i : parameters.FindIndex(each => each.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (at < 0)
            {
                stranger ??= name;
                continue;
            }
            taken[at] = taken[at] is null ? given[i] : throw Unfit(new SqlFault(8143, $"Parameter '{parameters[at].Name}' was supplied multiple times."));
        }
        for (int i = 0; i < parameters.Count; i++)
        {
            if (taken[i] is null or { IsPreset: true } && parameters[i].Preset is null)
            {
                throw Unfit(missing(parameters[i].Name));
            }
        }
        if (stranger is not null)
        {
            throw Unfit(unknown(stranger));
        }
        for (int i = 0; i < parameters.Count; i++)
        {
            if (taken[i] is { IsPreset: false } one)
            {
                if (one.IsBack && !parameters[i].IsBack)
                {
                    throw Unfit(new SqlFault(8162, $"The formal parameter \"{parameters[i].Name}\" was not declared as an OUTPUT parameter, but the actual parameter passed in requested output."));
                }
                taken[i] = one with { Value = Converted(one, parameters[i].Type) };
            }
        }
        return taken;
    }

    private static object? Converted(Argument given, SqlType type)
    {
        if (!Conversions.Can(given.Type, type, isAsked: false) && given.Value is not null)
        {
            throw Unfit(new SqlFault(206, $"Operand type clash: {given.Called} is incompatible with {type.Name}"));
        }
        try
        {
            return Conversions.To(given.Value, given.Type, type);
        }
        catch (SqlFault)
        {
            throw Unfit(new SqlFault(8114, $"Error converting data type {given.Called} to {type.Name}."));
        }
    }

    /// <summary>Puts each value in its parameter, and what the procedure has for those that are given none.</summary>
    private void Give(Frame inner, List<Parameter> parameters, Argument?[] taken)
    {
        for (int i = 0; i < parameters.Count; i++)
        {
            Parameter each = parameters[i];
            inner.Variables[each.Name] = (each.Type, taken[i] is { IsPreset: false } one ? one.Value : each.Preset is IdentifierLiteral word ? Conversions.To(word.Value, SqlType.LongWide, each.Type) : One(each.Preset!, each.Type));
        }
    }

    /// <summary>sp_executesql: a text, what its parameters are declared as, and their values.</summary>
    private (long Status, IReadOnlyList<(Argument, (SqlType, object?))> Back)? ExecuteText(IReadOnlyList<Argument> given, IHears hears)
    {
        if (given is not [{ Type: { IsText: true, IsWide: true } } first, ..])
        {
            throw Unfit(new SqlFault(214, "Procedure expects parameter '@statement' of type 'ntext/nchar/nvarchar'."));
        }
        string text = (string?)first.Value ?? string.Empty, declared = given.Count > 1 ? given[1].Value as string ?? string.Empty : string.Empty;
        List<Parameter> parameters = declared.Length == 0 ? [] : Parameters(((ProcedureStatementBody)Parsed($"CREATE PROCEDURE p {declared} AS RETURN").Batches[0].Statements[0]).Parameters);
        string whole = declared.Length == 0 ? text : $"({declared}){text}";
        List<Argument> values = [.. given.Skip(2)];
        if (values.Count > parameters.Count)
        {
            throw Unfit(new SqlFault(8144, $"Procedure or function  has too many arguments specified."));
        }
        Argument?[] taken = Fit(values, parameters, missing => new SqlFault(8178, $"The parameterized query '{TextCut(whole)}' expects the parameter '{missing}', which was not supplied."), unknown => new SqlFault(8145, $"{unknown} is not a parameter for procedure ."));
        Frame inner = new(null);
        return Within(inner, () =>
        {
            List<TSqlStatement> statements = Read(text, parameters.Select(each => each.Name));
            Give(inner, parameters, taken);
            return statements;
        }, hears) ? (LastError, Back(inner, parameters, taken)) : null;

        static string TextCut(string text) => text.Length > 128 ? text[..128] : text;
    }

    /// <summary>Runs statements in a frame of their own; false where an error ended them that ends no more than that.</summary>
    private bool Within(Frame inner, Func<IEnumerable<TSqlStatement>> read, IHears hears)
    {
        const int Deepest = 32;
        if (Level == Deepest)
        {
            throw new SqlFault(217, $"Maximum stored procedure, function, trigger, or view nesting level exceeded (limit {Deepest}).") { IsRunning = true, IsLast = true };
        }
        (Frame outer, Options outside, int depth) = (frame, Settings, Depth);
        inner.Outer = frame;
        (frame, ScopeIdentity) = (inner, null);
        Level++;
        isAborting |= inner.Cause is not null;
        bool isWhole = true;
        try
        {
            List<TSqlStatement> statements = [.. read()];
            if (statements.Exists(each => each is UseStatement))
            {
                throw Binder.No(statements.Find(each => each is UseStatement)!);
            }
            _ = Foresee(statements);
            _ = Run(statements, hears);
        }
        catch (SqlFault fault) when (inner.Cause is not null && !fault.IsRefusal && !IsLost)
        {
            // What ends a trigger ends all that led to it.
            (fault.IsRunning, fault.IsAborting, fault.IsOfTrigger, fault.Procedure) = (true, true, true, fault.Procedure ?? inner.Name);
            throw;
        }
        catch (SqlFault fault) when (!fault.IsRunning && !fault.IsRefusal && !IsLost)
        {
            (fault.IsRunning, fault.Procedure) = (true, fault.Procedure ?? inner.Name ?? string.Empty);
            if (tries > 0)
            {
                throw;
            }
            Fail(fault, hears);
            isWhole = false;
        }
        finally
        {
            Level--;
            Drop(inner);
            (frame, Settings) = (outer, outside);
        }
        if (inner.Cause is null)
        {
            HoldToCount(depth, hears);
        }
        return isWhole;
    }

    /// <summary>Tells a procedure that leaves another count of transactions open than it met.</summary>
    private void HoldToCount(int depth, IHears hears)
    {
        if (Depth != depth)
        {
            SqlFault left = new(Unmatched, $"Transaction count after EXECUTE indicates a mismatching number of BEGIN and COMMIT statements. Previous count = {depth.ToString(CultureInfo.InvariantCulture)}, current count = {Depth.ToString(CultureInfo.InvariantCulture)}.") { IsRunning = true, IsOfCall = true };
            if (tries > 0)
            {
                throw left;
            }
            Fail(left, hears);
        }
    }

    /// <summary>Notes how grave an error of a procedure's own statements was: one of calling another isn't counted.</summary>
    private void Count(SqlFault fault) => frame.Worst = fault.IsOfCall ? frame.Worst : Math.Max(frame.Worst, fault.Grade);

    private Flow Try(TryCatchStatement guarded, IHears hears)
    {
        int outer = tries;
        SqlFault fault;
        tries++;
        try
        {
            return Run(guarded.TryStatements?.Statements ?? [], hears);
        }
        catch (SqlFault thrown) when (thrown.IsRunning && !thrown.IsRefusal && !thrown.IsLost && !IsLost && thrown.Number != SqlFault.Stopped && !isLetGo)
        {
            fault = thrown;
        }
        finally
        {
            tries = outer;
        }
        isDoomed |= Depth > 0 && (fault.Undoes || fault.IsAborting || fault.Number == Unmatched || fault.IsOfTrigger);
        if (fault.Procedure == (frame.Name ?? string.Empty))
        {
            Count(fault);
        }
        (LastError, LastCount) = (fault.Number, 0);
        caught.Push(fault);
        try
        {
            return Run(guarded.CatchStatements?.Statements ?? [], hears);
        }
        finally
        {
            _ = caught.Pop();
        }
    }

    private SqlFault Thrown(ThrowStatement thrown)
    {
        const int Least = 50000;
        if (thrown.ErrorNumber is null)
        {
            return new SqlFault(Caught!) { IsRunning = true, IsLast = true };
        }
        long number = (long?)One(thrown.ErrorNumber, SqlType.Int) ?? 0;
        return number < Least
            ? new SqlFault(35100, $"Error number {number.ToString(CultureInfo.InvariantCulture)} in the THROW statement is outside the valid range. Specify an error number in the valid range of {Least} to {int.MaxValue}.") { IsRunning = true, IsLast = true }
            : new SqlFault((int)number, (string?)One(thrown.Message, SqlType.LongWide) ?? string.Empty) { IsRunning = true, IsLast = true, IsRaised = true, State = (byte)((long?)One(thrown.State, SqlType.Int) ?? 0) };
    }

    /// <summary>RAISERROR: an error of the app's own, or below 11 only a word of it.</summary>
    private void Raise(RaiseErrorStatement raise, IHears hears)
    {
        const int Raised = 50000, Gravest = 18, Least = 11;
        if ((raise.RaiseErrorOptions & ~RaiseErrorOptions.NoWait) != 0)
        {
            throw Binder.No(raise);
        }
        if (new Binder(this).Of(raise.FirstParameter, new Scope()).Type.IsNumber)
        {
            string number = One(raise.FirstParameter, SqlType.Int)?.ToString() ?? string.Empty;
            throw new SqlFault(18054, $"Error {number}, severity {One(raise.SecondParameter, SqlType.Int)}, state {One(raise.ThirdParameter, SqlType.Int)} was raised, but no message with that error number was found in sys.messages. If error is larger than 50000, make sure the user-defined message is added using sp_addmessage.") { IsRunning = true };
        }
        (long grade, long state) = ((long?)One(raise.SecondParameter, SqlType.Int) ?? 0, (long?)One(raise.ThirdParameter, SqlType.Int) ?? 0);
        if (grade > Gravest)
        {
            throw new SqlFault(2754, "Error severity levels greater than 18 can only be specified by members of the sysadmin role, using the WITH LOG option.") { IsRunning = true };
        }
        string text = Filled((string?)One(raise.FirstParameter, SqlType.LongWide) ?? string.Empty, [.. raise.OptionalParameters.Select(Part)], raise);
        if (grade < Least)
        {
            hears.Said(text, Raised, (byte)(grade is Least - 1 or < 0 ? 0 : grade));
            return;
        }
        throw new SqlFault(Raised, text, (byte)grade) { IsRunning = true, IsRaised = true, State = (byte)Math.Clamp(state, 0, byte.MaxValue) };

        object? Part(ScalarExpression given)
        {
            SqlType type = new Binder(this).Of(given, new Scope()).Type;
            return type.IsText || type.IsWhole ? One(given, type.IsText ? SqlType.LongWide : SqlType.BigInt) : throw Binder.No(given);
        }
    }

    /// <summary>A message with its marks filled as C's printf fills them: %s and the whole numbers' %d, %i, %u, %o and %x.</summary>
    private static string Filled(string message, IReadOnlyList<object?> parts, TSqlFragment raise)
    {
        const int Longest = 2047;
        StringBuilder text = new();
        int next = 0;
        for (int at = 0; at < message.Length; at++)
        {
            if (message[at] != '%')
            {
                text.Append(message[at]);
                continue;
            }
            int end = at + 1;
            while (end < message.Length && (char.IsAsciiDigit(message[end]) || message[end] is '-' or '+' or '#' or ' ' or '.'))
            {
                end++;
            }
            if (end == at + 1 && end < message.Length && message[end] == '%')
            {
                text.Append('%');
                at = end;
                continue;
            }
            string how = message[(at + 1)..Math.Min(end, message.Length)], flags = new([.. how.TakeWhile(each => each == '0' || each != '.' && !char.IsAsciiDigit(each))]);
            string[] sizes = how[flags.Length..].Split('.');
            object? part = next < parts.Count ? parts[next] : null;
            string filled = (end < message.Length ? message[end] : '\0', part) switch
            {
                ('s' or 'd' or 'i' or 'u' or 'o' or 'x' or 'X', null) => "(null)",
                ('s', string word) => sizes.Length > 1 && int.TryParse(sizes[1], CultureInfo.InvariantCulture, out int most) ? word[..Math.Min(most, word.Length)] : word,
                ('d' or 'i', long number) => $"{(flags.Contains('+', StringComparison.Ordinal) && number >= 0 ? "+" : string.Empty)}{number.ToString(CultureInfo.InvariantCulture)}",
                ('u', long number) => unchecked((uint)number).ToString(CultureInfo.InvariantCulture),
                ('o', long number) => Convert.ToString(unchecked((int)number), 8),
                ('x', long number) => unchecked((uint)number).ToString("x", CultureInfo.InvariantCulture),
                ('X', long number) => unchecked((uint)number).ToString("X", CultureInfo.InvariantCulture),
                ('\0', _) => throw new SqlFault(2787, $"Invalid format specification: '%{how}'.") { IsRunning = true },
                ('s', long) or ('d' or 'i' or 'u' or 'o' or 'x' or 'X', string) => throw new SqlFault(2786, $"The data type of substitution parameter {(next + 1).ToString(CultureInfo.InvariantCulture)} does not match the expected type of the format specification.") { IsRunning = true },
                _ => throw Binder.No(raise),
            };
            _ = sizes.Length > 1 && part is long ? throw Binder.No(raise) : 0;
            int width = int.TryParse(sizes[0], CultureInfo.InvariantCulture, out int wide) ? wide : 0;
            text.Append(flags.Contains('-', StringComparison.Ordinal) ? filled.PadRight(width) : flags.Contains('0', StringComparison.Ordinal) && part is long ? filled.PadLeft(width, '0') : filled.PadLeft(width));
            next++;
            at = end;
        }
        return text.Length > Longest ? $"{text.ToString(0, Longest - 3)}..." : text.ToString();
    }
}
