using System.Data.Common;

namespace Passenger.App.Database;

/// <summary>A console's connection held open in manual commit: its statements run in a transaction begun by the first of
/// them, which stays open across runs until Commit or Rollback ends it, the connection kept for the next. Used by one run
/// at a time, off the window's thread; let go of, an open transaction is rolled back as the connection closes.</summary>
public sealed class SqlSession(DatabaseSource source, DbConnection connection) : IAsyncDisposable
{
    private DbTransaction? transaction;

    /// <summary>The connection it was opened on, its mark as it was then.</summary>
    public DatabaseSource Source { get; } = source;

    /// <summary>Whether a transaction is open, begun by a statement and not yet committed or rolled back.</summary>
    public bool InTransaction => transaction is not null;

    /// <summary>How many statements ran in the transaction open, and how many rows they changed.</summary>
    public int Statements { get; private set; }

    public int Changed { get; private set; }

    internal static async Task<SqlSession> OpenAsync(DatabaseSource source, CancellationToken cancel) =>
        new(source, await DatabaseClient.OpenAsync(source, cancel, transacted: false));

    /// <summary>Whether its runs are marked read-only where the engine holds a read-only connection's reads in a read-only
    /// transaction (<see cref="SqlEngine.ReadsInReadOnlyTransaction"/>), each in one of its own, which its driver's transactions
    /// cannot begin and nothing is left in to commit.</summary>
    private bool ReadsOnly => Source is { Engine: SqlEngine { ReadsInReadOnlyTransaction: true }, Mark: DatabaseMark.ReadOnly };

    /// <summary>Runs statements in the transaction, beginning it first where none is open.</summary>
    internal async Task<bool> RunAsync(IReadOnlyList<string> runs, int limit, Action<SqlResult> told, CancellationToken cancel, IReadOnlyDictionary<string, string>? values = null)
    {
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
        // SQLite's transaction locks the file for writing only once a statement writes, as the others' do their rows.
        transaction ??= connection is Microsoft.Data.Sqlite.SqliteConnection sqlite ? sqlite.BeginTransaction(deferred: true) : await connection.BeginTransactionAsync(cancel);
        return await DatabaseClient.RunOnAsync(Source, connection, transaction, runs, limit, result =>
        {
            Statements++;
            Changed += Math.Max(0, result.Affected);
            told(result);
        }, cancel, values);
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
                await open.CommitAsync(cancel);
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
