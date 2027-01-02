namespace Passenger.App.Database;

/// <summary>What the engines Npgsql reaches share: PostgreSQL's protocol, its connection strings and its SQL.</summary>
public abstract partial class NpgsqlEngine : SqlEngine
{
    public override bool SpeaksPostgres => true;

    /// <summary>PostgreSQL's functions that do what no read-only transaction holds away: end other sessions, read and write the
    /// server's files, run SQL elsewhere, move its log, its slots and its statistics, and lock or notify.</summary>
    private static readonly Dictionary<string, SqlEffect> Doing = new[]
    {
        "DBLINK", "DBLINK_EXEC", "DBLINK_SEND_QUERY", "DBLINK_CONNECT", "DBLINK_CONNECT_U", "DBLINK_OPEN", "LO_IMPORT", "LO_EXPORT", "LO_CREAT", "LO_CREATE", "LO_UNLINK",
        "LO_PUT", "LO_FROM_BYTEA", "LOWRITE", "LO_TRUNCATE", "PG_FILE_WRITE", "PG_FILE_RENAME", "PG_FILE_UNLINK", "PG_FILE_SYNC", "PG_LOGICAL_EMIT_MESSAGE",
        "PG_LOGICAL_SLOT_GET_CHANGES", "PG_LOGICAL_SLOT_GET_BINARY_CHANGES", "PG_NOTIFY", "PG_TERMINATE_BACKEND", "PG_CANCEL_BACKEND", "PG_RELOAD_CONF", "PG_ROTATE_LOGFILE",
        "PG_SWITCH_WAL", "PG_CREATE_RESTORE_POINT", "PG_PROMOTE", "PG_BACKUP_START", "PG_BACKUP_STOP", "PG_WAL_REPLAY_PAUSE", "PG_WAL_REPLAY_RESUME",
        "PG_CREATE_PHYSICAL_REPLICATION_SLOT", "PG_CREATE_LOGICAL_REPLICATION_SLOT", "PG_COPY_PHYSICAL_REPLICATION_SLOT", "PG_COPY_LOGICAL_REPLICATION_SLOT",
        "PG_DROP_REPLICATION_SLOT", "PG_REPLICATION_SLOT_ADVANCE", "PG_REPLICATION_ORIGIN_CREATE", "PG_REPLICATION_ORIGIN_DROP", "PG_REPLICATION_ORIGIN_ADVANCE",
        "PG_STAT_RESET", "PG_STAT_RESET_SHARED", "PG_STAT_RESET_SLRU", "PG_STAT_RESET_SINGLE_TABLE_COUNTERS", "PG_STAT_RESET_SINGLE_FUNCTION_COUNTERS",
        "PG_STAT_RESET_REPLICATION_SLOT", "PG_STAT_RESET_SUBSCRIPTION_STATS", "PG_STAT_RESET_BACKEND_STATS", "PG_STAT_STATEMENTS_RESET", "PG_LOG_BACKEND_MEMORY_CONTEXTS",
        "PG_LOG_STANDBY_SNAPSHOT", "PG_SYNC_REPLICATION_SLOTS", "PG_ADVISORY_LOCK", "PG_ADVISORY_LOCK_SHARED", "PG_TRY_ADVISORY_LOCK", "PG_TRY_ADVISORY_LOCK_SHARED",
        "PG_RESTORE_RELATION_STATS", "PG_RESTORE_ATTRIBUTE_STATS", "PG_CLEAR_RELATION_STATS", "PG_CLEAR_ATTRIBUTE_STATS", "BRIN_SUMMARIZE_NEW_VALUES",
        "BRIN_SUMMARIZE_RANGE", "BRIN_DESUMMARIZE_RANGE", "GIN_CLEAN_PENDING_LIST", "PG_READ_FILE", "PG_READ_BINARY_FILE", "PG_LS_DIR", "PG_STAT_FILE",
    }.ToDictionary(name => name, _ => SqlEffect.ChangesData).Append(new("SET_CONFIG", SqlEffect.Session)).ToDictionary();

    public override bool NestsComments => true;

    public override bool DollarQuotes => true;

    public override bool EscapeStrings => true;

    public override bool EscapesByMode => true;

    public override UnquotedNames UnquotedNames => UnquotedNames.FoldedLower;

    public override bool PostgresOperators => true;

    public override bool EndCommits => true;

    public override bool AbortRollsBack => true;

    public override char? PlaceMark => '$';

    public override IReadOnlyDictionary<string, SqlEffect> DoingFunctions => Doing;

    /// <summary>Text, which the server reads as a literal of its column's type.</summary>
    public override Type ImportedAs(Type type, string name) => typeof(string);

    public override bool DropsOffset(string type) => Named(type).ToLowerInvariant() is "timestamp" or "timestamp without time zone";

    /// <summary>Its types beyond those every SQL names alike, and what each takes.</summary>
    private static readonly Dictionary<string, ColumnTakes> Taking = new(StringComparer.OrdinalIgnoreCase)
    {
        ["int2"] = ColumnTakes.WholeNumber, ["int4"] = ColumnTakes.WholeNumber, ["int8"] = ColumnTakes.WholeNumber,
        ["float4"] = ColumnTakes.Number, ["float8"] = ColumnTakes.Number,
        ["boolean"] = ColumnTakes.TrueOrFalse, ["bool"] = ColumnTakes.TrueOrFalse,
        ["timestamp"] = ColumnTakes.DateAndTime, ["timestamptz"] = ColumnTakes.DateAndTime, ["timestamp without time zone"] = ColumnTakes.DateAndTime,
        ["timestamp with time zone"] = ColumnTakes.DateAndTime,
        ["time"] = ColumnTakes.Time, ["timetz"] = ColumnTakes.Time, ["time without time zone"] = ColumnTakes.Time, ["time with time zone"] = ColumnTakes.Time,
        ["uuid"] = ColumnTakes.Guid,
    };

    protected override IReadOnlyDictionary<string, ColumnTakes> OwnTypes => Taking;
}
