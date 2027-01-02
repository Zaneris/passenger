namespace Passenger.App.Database;

/// <summary>How an unquoted name reads: the same in any letter case, folded to lower or upper case before it is compared
/// (a name of the other case then quoted), or exactly as written.</summary>
public enum UnquotedNames
{
    CaseInsensitive,
    FoldedLower,
    FoldedUpper,
    Exact,
}

/// <summary>The variables a run makes its own, which no parameter names: none, those a batch DECLAREs, or the session's
/// user variables its statements assign (SET @a = …, @a := …, INTO @a).</summary>
public enum SqlVariables
{
    None,
    Declared,
    Assigned,
}

/// <summary>The words an engine's queries are read in (<see cref="SqlText"/>, <see cref="SqlParameters"/>, <see cref="SqlFormatter"/>,
/// <see cref="SqlChecks"/>, <see cref="SqlCompletions"/>): its comments, quotes and names, its parameters, its transactions and
/// what its statements and calls do.</summary>
public abstract partial class DatabaseEngine
{
    /// <summary>Where a string, quoted name or comment starting at <paramref name="at"/> ends, or null where none starts there.</summary>
    public virtual int? Skipped(string sql, int at) => SqlText.SkippedSql(sql, at, this);

    /// <summary>Each statement of a text, where its queries are no SQL's; null for one read as SQL.</summary>
    public virtual List<(int Start, int End)>? OwnStatements(string sql) => null;

    /// <summary>What a run of a query that reads as no SQL does to the database.</summary>
    public virtual SqlEffect OwnEffect(string run) => SqlEffect.ChangesData;

    /// <summary>Whether its dialect is Transact-SQL: batches between GO lines, each read whole (a variable lives through its
    /// batch), BEGIN a block unless TRAN follows, @ and # parts of a name, letters run onto a number a hidden statement.</summary>
    public virtual bool TransactSql => false;

    /// <summary>Whether -- begins a comment only before white space or a control character of ASCII's (10--1 is 10 - -1).</summary>
    public virtual bool DashCommentsNeedSpace => false;

    /// <summary>Whether # begins a comment to the line's end.</summary>
    public virtual bool HashComments => false;

    /// <summary>Whether // begins a comment to the line's end.</summary>
    public virtual bool SlashComments => false;

    /// <summary>Whether block comments nest.</summary>
    public virtual bool NestsComments => false;

    /// <summary>Whether $$ or $tag$ quotes a string.</summary>
    public virtual bool DollarQuotes => false;

    /// <summary>Whether a backslash escapes a single-quoted string's quote.</summary>
    public virtual bool BackslashEscapes => false;

    /// <summary>Whether a backslash escapes the quote of a string written E'…'.</summary>
    public virtual bool EscapeStrings => false;

    /// <summary>Whether a parameter's name ($x, @x or :x) may end in brackets, everything in them but white space the name's:
    /// $x(/*) begins no comment.</summary>
    public virtual bool BracketedParameters => false;

    /// <summary>Whether a double quote opens a name, else a string.</summary>
    public virtual bool DoubleQuotesName => true;

    /// <summary>Whether a backslash escapes a double-quoted name's or string's quote.</summary>
    public virtual bool DoubleQuoteEscapes => false;

    /// <summary>Whether a backtick opens a name.</summary>
    public virtual bool BacktickNames => false;

    /// <summary>Whether a backslash escapes a backtick-quoted name's backtick.</summary>
    public virtual bool BacktickEscapes => false;

    /// <summary>Whether square brackets quote a name.</summary>
    public virtual bool BracketNames => false;

    /// <summary>Whether /*! … */ (and MariaDB's /*M! … */) holds SQL its server runs.</summary>
    public virtual bool ExecutableComments => false;

    /// <summary>Whether a mode of the session's says if a backslash escapes a string's quote, so a backslash before one is
    /// read surely only in the usual mode (<see cref="SqlText.ReadSurely"/>).</summary>
    public virtual bool EscapesByMode => false;

    /// <summary>A name quoted as the database quotes one.</summary>
    public virtual string QuotedName(string name) => "\"" + name.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";

    /// <summary>How its unquoted names read.</summary>
    public virtual UnquotedNames UnquotedNames => UnquotedNames.CaseInsensitive;

    /// <summary>Whether it takes PostgreSQL's operators (::, ->>, @>, ||), which the formatter keeps whole.</summary>
    public virtual bool PostgresOperators => false;

    /// <summary>Whether END WORK or END TRANSACTION commits.</summary>
    public virtual bool EndCommits => false;

    /// <summary>Whether ABORT rolls back.</summary>
    public virtual bool AbortRollsBack => false;

    /// <summary>Whether its driver binds the parameters a statement names (@name and its own), where the others run as written.</summary>
    public virtual bool BindsParameters => SpeaksSql;

    /// <summary>The mark of a parameter bound by its place, in order with no name: PostgreSQL's $1, MySQL's ?; null for none.</summary>
    public virtual char? PlaceMark => null;

    /// <summary>Whether ? and ?NNN name places, each written as its number in a run (<see cref="SqlParameters.Places"/>), and
    /// :name and $name name parameters besides @name.</summary>
    public virtual bool NumbersPlaces => false;

    /// <summary>The variables a run makes its own.</summary>
    public virtual SqlVariables Variables => SqlVariables.None;

    /// <summary>Its words beyond SQL's own that a statement only reads by.</summary>
    public virtual IReadOnlySet<string> ReadingWords => EmptyWords;

    /// <summary>The PRAGMAs that read what they name given nothing, and those written as a call that read what their argument names.</summary>
    public virtual (IReadOnlySet<string> Reading, IReadOnlySet<string> Asking) Pragmas => (EmptyWords, EmptyWords);

    /// <summary>The functions a statement may call that do more than read, and what each does.</summary>
    public virtual IReadOnlyDictionary<string, SqlEffect> DoingFunctions => NothingDone;

    /// <summary>What a call of the function at <paramref name="token"/> does beyond reading; null for one that reads.</summary>
    public virtual SqlEffect? CallEffect(SqlText.Token token) =>
        DoingFunctions.TryGetValue(token.Quoted ? token.Word.ToUpperInvariant() : token.Word, out SqlEffect effect) ? effect : null;

    /// <summary>Whether a statement after ->> runs whatever the one before it is.</summary>
    public virtual bool FlowsByArrow => false;

    /// <summary>The words changing data or schema that it reserves, which unquoted name nothing there.</summary>
    public virtual IReadOnlySet<string> ReservedActs => EmptyWords;

    /// <summary>The words that name a table or a column only in its quotes.</summary>
    public virtual IReadOnlySet<string> Reserves => EmptyWords;

    /// <summary>The words of <see cref="ReservedActs"/> that are its functions too, called with a bracket after them.</summary>
    public virtual IReadOnlySet<string> ActsAsFunctions => EmptyWords;

    /// <summary>The words completion offers: those every SQL reads with its own, else its own alone.</summary>
    public virtual IReadOnlyList<string> Keywords => [.. SqlCompletions.Common, .. OwnKeywords];

    /// <summary>Its own words beyond those every SQL reads.</summary>
    protected virtual IReadOnlyList<string> OwnKeywords => [];

    /// <summary>Whether DB..TABLE names a table in a database's default schema, the schema between the dots left out.</summary>
    public virtual bool QualifiesByDatabase => false;

    /// <summary>Whether a field after an alias's dot is read as written, never quoted.</summary>
    public virtual bool ReadsFieldsAsWritten => false;

    /// <summary>Whether FROM names an alias of the container the console reads, which a database of one container reads as it.</summary>
    public virtual bool FromNamesItsContainer => false;

    private static readonly HashSet<string> EmptyWords = [];

    private static readonly Dictionary<string, SqlEffect> NothingDone = [];
}
