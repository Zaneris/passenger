using System.Data.Common;
using Passenger.Core;

namespace Passenger.App.Database;

/// <summary>A console's connection held open in manual commit: its statements run in a transaction begun by the first of
/// them, which stays open across runs until Commit or Rollback ends it, the connection kept for the next. Used by one run
/// at a time, off the window's thread; let go of, an open transaction is rolled back as the connection closes.</summary>
public sealed class SqlSession : IAsyncDisposable
{
    private readonly DbConnection connection;

    /// <summary>The database the connection stood in as it was opened, as its connection spells it.</summary>
    private readonly string opened;

    /// <summary>How its server tells databases' names apart.</summary>
    private readonly StringComparison names;

    /// <summary>Whether the server tells the connection's driver of each USE.</summary>
    private bool toldOfUse;

    private SqlSession(DatabaseSource source, DbConnection connection, bool toldOfUse, StringComparison names)
    {
        (Source, this.connection, this.toldOfUse, this.names) = (source, connection, toldOfUse, names);
        Standing = opened = connection.Database;
    }

    private DbTransaction? transaction;

    /// <summary>The connection it was opened on, its mark as it was then.</summary>
    public DatabaseSource Source { get; }

    /// <summary>Whether a transaction is open, begun by a statement and not yet committed or rolled back.</summary>
    public bool InTransaction => transaction is not null;

    /// <summary>How many statements ran in the transaction open, and how many rows they changed.</summary>
    public int Statements { get; private set; }

    public int Changed { get; private set; }

    /// <summary>The transactions that ended while the last run ran, each by what ended it (commit or rollback for the run's own
    /// COMMIT or ROLLBACK, schema for a change of schema its database commits with, prepare, undone where a statement that
    /// failed took it back whole, else lost) and the statements it held.</summary>
    private readonly List<(string By, int Statements)> ended = [];

    /// <summary>What a run came to, then what is true of its statements now: those a transaction ended with as it ran, and
    /// those the open one holds.</summary>
    internal Words Said(Words said) => InTransaction ? DatabaseWords.TransactionOpenSaid(SaidEnded(said), Statements, Changed) : SaidEnded(said);

    /// <summary>What a run came to, then what its transactions ended with as it ran.</summary>
    internal Words SaidEnded(Words said)
    {
        foreach (IGrouping<string, int> by in ended.GroupBy(e => e.By, e => e.Statements))
        {
            said = DatabaseWords.EndedInRun(said, by.Key, by.Sum(), Source.Engine.Title);
        }
        return said;
    }

    /// <summary>Whether the last run lost statements its transaction held, their database having taken them back unasked.</summary>
    internal bool LostInRun => ended.Any(e => e.By is "lost" or "undone");

    internal static async Task<SqlSession> OpenAsync(DatabaseSource source, CancellationToken cancel)
    {
        DbConnection connection = await DatabaseClient.OpenAsync(source, cancel, transacted: false);
        try
        {
            (bool toldOfUse, StringComparison names) = await source.Sql.SessionOpenedAsync(connection, cancel);
            return new SqlSession(source, connection, toldOfUse, names);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    /// <summary>Whether its runs are marked read-only where the engine holds a read-only connection's reads in a read-only
    /// transaction (<see cref="SqlEngine.ReadsInReadOnlyTransaction"/>), each in one of its own, which its driver's transactions
    /// cannot begin and nothing is left in to commit.</summary>
    private bool ReadsOnly => Source is { Engine: SqlEngine { ReadsInReadOnlyTransaction: true }, Mark: DatabaseMark.ReadOnly };

    private const string Savepoint = "passenger_open";

    /// <summary>The database its next statement runs in, which a USE may have changed since it was opened; empty where it stands in none.</summary>
    internal string Standing { get; private set; }

    /// <summary>Whether it stands in another database than it was opened in.</summary>
    internal bool Moved => Standing != opened;

    /// <summary>Whether the connection itself is out of the transaction begun on it: SQLite rolls one back by itself (an INSERT
    /// OR ROLLBACK, a trigger's RAISE), and SQL Server's driver lets go of one a batch ended.</summary>
    private bool Lost => transaction is { } open && (open.Connection is null
        || connection is Microsoft.Data.Sqlite.SqliteConnection { Handle: { } handle } && SQLitePCL.raw.sqlite3_get_autocommit(handle) != 0);

    /// <summary>The transaction a statement about to run is held in, begun where none is open or the last was lost, so none is
    /// ever written for good unasked.</summary>
    internal async Task<DbTransaction> HeldAsync(CancellationToken cancel)
    {
        if (Lost)
        {
            await LetGoInRunAsync("lost");
        }
        // SQLite's transaction locks the file for writing only once a statement writes, as the others' do their rows.
        return transaction ??= connection is Microsoft.Data.Sqlite.SqliteConnection sqlite ? sqlite.BeginTransaction(deferred: true) : await connection.BeginTransactionAsync(cancel);
    }

    /// <summary>Takes a BEGIN, COMMIT or ROLLBACK among a run's statements as the console's own, true where it did: the first
    /// has nothing to open, as every statement stands in a transaction.</summary>
    internal async Task<bool> EndsAsync(string run, CancellationToken cancel)
    {
        if (SqlText.TransactionOf(run, Source.Kind) is not { } asked)
        {
            return false;
        }
        if (asked != SqlTransaction.Begin)
        {
            int statements = Statements;
            await EndAsync(asked == SqlTransaction.Commit, cancel);
            Ended(asked == SqlTransaction.Commit ? "commit" : "rollback", statements);
        }
        return true;
    }

    /// <summary>Lets go of the transaction where the statement just run ended it on the server, whatever the driver has seen of
    /// it and whether or not it <paramref name="ran"/>: MySQL commits before a change of schema that then fails, and rolls the
    /// whole transaction back where any statement loses a deadlock.</summary>
    internal async Task SettleAsync(string run, bool ran)
    {
        if (transaction is null)
        {
            return;
        }
        bool prepares = SqlText.Prepares(run, Source.Kind);
        bool mayCommit = SqlText.MayCommit(run, Source.Kind);
        if (prepares || Lost || (mayCommit || !ran && Source.Engine.SchemaChangesCommit) && !await RunsOnAsync())
        {
            await LetGoInRunAsync(prepares && ran ? "prepare" : mayCommit && SqlText.EffectOf(run, Source.Kind) == SqlEffect.ChangesSchema ? "schema"
                : ran || mayCommit || SqlText.HoldsCommit(run, Source.Kind) ? "lost" : "undone");
        }
    }

    /// <summary>Whether the transaction is still open on the server: MySQL keeps a savepoint in one alone, so releasing one just
    /// set fails where none is open, and those the person set stand; Snowflake is asked. One that can't be asked counts as
    /// ended, so the next statement begins one.</summary>
    private async Task<bool> RunsOnAsync()
    {
        try
        {
            if (Source.Engine.OpenTransactionQuery is { } query)
            {
                return await AnswerAsync(query, CancellationToken.None) is not (null or DBNull);
            }
            await transaction!.SaveAsync(Savepoint, CancellationToken.None);
            await transaction.ReleaseAsync(Savepoint, CancellationToken.None);
            return true;
        }
        catch (Exception gone) when (gone is DbException or InvalidOperationException or NotSupportedException)
        {
            IdeLog.Write(IdeLog.Ide, $"Database: a console's transaction ended with its statement: {gone.Message}");
            return false;
        }
    }

    private async Task<object?> AnswerAsync(string query, CancellationToken cancel)
    {
        await using DbCommand command = connection.CreateCommand();
        command.CommandText = query;
        command.Transaction = transaction;
        return await command.ExecuteScalarAsync(cancel);
    }

    private void Ended(string by, int statements)
    {
        if (statements > 0)
        {
            ended.Add((by, statements));
        }
    }

    /// <summary>Lets go of a transaction the server has ended already, so nothing is left to tell it.</summary>
    private async Task LetGoInRunAsync(string by)
    {
        DbTransaction gone = transaction!;
        Ended(by, Statements);
        transaction = null;
        Statements = 0;
        Changed = 0;
        try
        {
            await gone.DisposeAsync();
        }
        catch (Exception ended) when (ended is DbException or InvalidOperationException)
        {
            IdeLog.Write(IdeLog.Ide, $"Database: a transaction had ended already: {ended.Message}");
        }
    }

    /// <summary>Runs statements each in the transaction open then (<see cref="HeldAsync"/>), and learns where the session stands after them, however
    /// they ended.</summary>
    internal async Task<bool> RunAsync(IReadOnlyList<string> runs, int limit, Action<SqlResult> told, CancellationToken cancel, IReadOnlyDictionary<string, string>? values = null)
    {
        try
        {
            return await RunHeldAsync(runs, limit, told, cancel, values);
        }
        finally
        {
            string now = await StandingNowAsync(runs);
            Standing = now.Equals(opened, names) ? opened : now;
        }
    }

    /// <summary>The session's database as its driver was told. Asked of the server only where it tells of none, and after a USE alone: a question of
    /// Passenger's takes the place of the person's last statement, which their next ROW_COUNT() or FOUND_ROWS() is about.</summary>
    private async Task<string> StandingNowAsync(IReadOnlyList<string> runs)
    {
        if (Source.Engine.StandingQuery is not { } query)
        {
            return connection.Database;
        }
        toldOfUse &= !runs.Any(run => run.Contains("session_track_schema", StringComparison.OrdinalIgnoreCase));
        if (toldOfUse)
        {
            return connection.Database;
        }
        if (!runs.Any(run => SqlText.Tokens(run, Source.Kind).Any(t => t is { Quoted: false, Word: "USE" })))
        {
            return Standing;
        }
        try
        {
            return await AnswerAsync(query, CancellationToken.None) as string ?? string.Empty;
        }
        catch (Exception gone) when (gone is DbException or InvalidOperationException)
        {
            IdeLog.Write(IdeLog.Ide, $"Database: a console's session could not be asked its database: {gone.Message}");
            return Standing;
        }
    }

    private async Task<bool> RunHeldAsync(IReadOnlyList<string> runs, int limit, Action<SqlResult> told, CancellationToken cancel, IReadOnlyDictionary<string, string>? values)
    {
        ended.Clear();
        if (ReadsOnly)
        {
            await DatabaseClient.BeginReadOnlyAsync(connection, cancel);
            try
            {
                return await DatabaseClient.RunOnAsync(Source, connection, null, runs, limit, told, cancel, values);
            }
            finally
            {
                await EndReadOnlyAsync();
            }
        }
        return await DatabaseClient.RunOnAsync(Source, connection, null, runs, limit, result =>
        {
            if (InTransaction && result.Error is null && SqlText.TransactionOf(result.Statement, Source.Kind) is null)
            {
                Statements++;
                Changed += Math.Max(0, result.Affected);
            }
            told(result);
        }, cancel, values, held: this);
    }

    /// <summary>Commits the transaction open, or rolls it back, the connection kept for the next statement.</summary>
    internal async Task EndAsync(bool commit, CancellationToken cancel)
    {
        if (transaction is not { } open)
        {
            return;
        }
        try
        {
            if (commit)
            {
                if (Source.Engine.SpeaksPostgres)
                {
                    // After an error PostgreSQL answers COMMIT by rolling back, saying no error: this says it.
                    await AnswerAsync("SELECT 1", cancel);
                }
                if (Source.Engine.NestedCommit is { } nested)
                {
                    await AnswerAsync(nested, cancel);
                }
                await DatabaseClient.CommitAsync(Source, connection, open);
            }
            else
            {
                await open.RollbackAsync(cancel);
            }
        }
        finally
        {
            transaction = null;
            Statements = 0;
            Changed = 0;
            await open.DisposeAsync();
        }
    }

    /// <summary>Ends a run's read-only transaction, so the next reads what was written since; one a statement of the run
    /// ended itself (its COMMIT) has none left to end.</summary>
    private async Task EndReadOnlyAsync()
    {
        try
        {
            await using DbCommand end = connection.CreateCommand();
            end.CommandText = "ROLLBACK";
            await end.ExecuteNonQueryAsync(CancellationToken.None);
        }
        catch (DbException ended)
        {
            IdeLog.Write(IdeLog.Ide, $"Database: a read-only run's transaction had ended already: {ended.Message}");
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (transaction is { } open)
        {
            transaction = null;
            await open.DisposeAsync();
        }
        await connection.DisposeAsync();
    }
}
