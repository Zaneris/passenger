using System.Data.Common;
using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using Passenger.App.Containers;
using Passenger.App.Database;
using Passenger.Core;

namespace Passenger.App.Mcp;

/// <summary>An agent's queries, each held to reading by its database's server as well as by what its text says
/// (<see cref="SqlText.EffectOf"/>): sent as one statement, which the server refuses where it reads more than one in it, in a
/// read-only transaction begun for it alone and rolled back. MySQL's and MariaDB's goes through the server's own PREPARE;
/// SQL Server, which has no such transaction, is asked what each batch is before any of it runs. A statement the server
/// cannot hold (MySQL's SET GLOBAL, PostgreSQL's COPY … TO PROGRAM) is the text's alone to refuse.</summary>
public static class HeldReads
{
    /// <summary>The drivers known by their code to send an agent's text to its server whole, as one statement, by assembly and
    /// the version each was read in, which a test holds them to: Npgsql a batch's one command, unparted; Cassandra's one
    /// request a statement; DynamoDB's one statement a call.</summary>
    public static readonly IReadOnlyDictionary<string, string> Drivers = new Dictionary<string, string>
    {
        ["Npgsql"] = "11.0.0", ["Cassandra"] = "3.23.0", ["AWSSDK.DynamoDBv2"] = "4.1.0.8",
    };

    /// <summary>MySQL's modes in which a backslash is no escape or a double quote opens a name, or that bring one.</summary>
    private static readonly string[] OtherModes = ["NO_BACKSLASH_ESCAPES", "ANSI_QUOTES", "ANSI", "DB2", "MAXDB", "MSSQL", "ORACLE", "POSTGRESQL"];

    private static readonly XNamespace Plan = "http://schemas.microsoft.com/sqlserver/2004/07/showplan";

    /// <summary>SQL Server's types of a statement that only reads, as its plan names them.</summary>
    private static readonly HashSet<string> ReadingTypes = new(StringComparer.Ordinal) { "SELECT", "SELECT WITHOUT QUERY", "XML SELECT", "JSON SELECT" };

    /// <summary>SQL Server's error for a login that may not see plans.</summary>
    private const int NoShowPlan = 262;

    /// <summary>Why no agent's query runs on a kind of database: it is turned off, or no server of its own has been seen to
    /// keep one to reading; null where one does.</summary>
    public static string? WhyNot(DatabaseKind kind) => DatabaseKinds.WhyOff(kind) is { } off ? off.English : kind is DatabaseKind.Netezza or DatabaseKind.Snowflake or DatabaseKind.Redshift
        ? $"{DatabaseKinds.Title(kind).English} is not known to keep an agent's query to reading, so none is run there: ask with table for what one holds, or ask the person to run it in DB Deck" : null;

    /// <summary>Whether an agent's session reads a backslash in a string as <see cref="SqlText"/> does: PostgreSQL's is told to;
    /// MySQL's is asked as it opens, and refused in any other mode, where a text leans on it.</summary>
    public static bool Usual(DatabaseKind kind) => kind is DatabaseKind.Postgres or DatabaseKind.MySql;

    /// <summary>What an agent is told of a text whose quotes or comments its server may read otherwise: how to write it.</summary>
    public const string WriteSurely = "holds a quote or comment its server may read otherwise, so nothing ran, whatever it asks: double a quote inside a string ('it''s') "
        + "with no backslash before it; close each quote and comment, with none inside another and none of MySQL's /*! */; end lines with \\n";

    /// <summary>Runs each of <paramref name="runs"/> as <see cref="DatabaseClient.RunOnAsync"/> does, held so, on a connection
    /// of their own; the first that fails, or that its server says does more than read, ends them.</summary>
    internal static async Task RunAsync(DatabaseSource source, IReadOnlyList<string> runs, int limit, Action<SqlResult> told, CancellationToken cancel)
    {
        if (!DatabaseKinds.SpeaksSql(source.Kind))
        {
            await DatabaseClient.RunAsync(source, runs, limit, told, cancel);
            return;
        }
        await using DbConnection held = await DatabaseClient.OpenAsync(source, cancel);
        if (source.Kind == DatabaseKind.Postgres)
        {
            // A string's backslashes are then read by the server as SqlText reads them, whatever its own setting.
            await SayAsync(held, "SET standard_conforming_strings = on", cancel);
        }
        if (source.Kind == DatabaseKind.MySql && runs.Any(run => !SqlText.ReadSurely(run, source.Kind)) && await InOtherModeAsync(held, cancel))
        {
            throw new InvalidOperationException($"The query {WriteSurely}");
        }
        foreach (string run in runs)
        {
            if (!await OneAsync(source, held, run, limit, result => told(result with { Statement = run }), cancel))
            {
                return;
            }
        }
    }

    private static async Task<bool> InOtherModeAsync(DbConnection connection, CancellationToken cancel)
    {
        await using DbCommand command = connection.CreateCommand();
        command.CommandText = "SELECT @@SESSION.sql_mode";
        string[] modes = (Convert.ToString(await command.ExecuteScalarAsync(cancel), CultureInfo.InvariantCulture) ?? string.Empty).Split(',', StringSplitOptions.TrimEntries);
        return modes.Intersect(OtherModes, StringComparer.OrdinalIgnoreCase).Any();
    }

    private static async Task<bool> OneAsync(DatabaseSource source, DbConnection held, string run, int limit, Action<SqlResult> told, CancellationToken cancel)
    {
        switch (source.Kind)
        {
            case DatabaseKind.Postgres:
                await SayAsync(held, "BEGIN READ ONLY", cancel);
                break;
            case DatabaseKind.MySql:
                await SayAsync(held, "SET SESSION TRANSACTION READ ONLY", cancel);
                await SayAsync(held, "START TRANSACTION READ ONLY", cancel);
                // The text as its bytes, which neither the driver nor the server reads as SQL before PREPARE does, as one statement.
                await SayAsync(held, $"SET @passenger_read = CONVERT(0x{Convert.ToHexString(Encoding.UTF8.GetBytes(run))} USING utf8mb4)", cancel);
                try
                {
                    await SayAsync(held, "PREPARE passenger_read FROM @passenger_read", cancel);
                }
                catch (DbException refused) when (!cancel.IsCancellationRequested)
                {
                    told(new SqlResult(run, [], -1, DatabaseController.Failure(refused, source), TimeSpan.Zero));
                    return false;
                }
                run = "EXECUTE passenger_read";
                break;
            case DatabaseKind.SqlServer:
                if (await UnreadAsync((SqlConnection)held, run, cancel) is { } unread)
                {
                    told(new SqlResult(run, [], -1, DatabaseController.Failure(unread, source), TimeSpan.Zero));
                    return false;
                }
                break;
            default:
                // SQLite's and DuckDB's engines and ClickHouse's session are read-only as they open.
                return await DatabaseClient.RunOnAsync(source, held, null, [run], limit, told, cancel);
        }
        // After a failure nothing more runs on the connection, which rolls back as it closes.
        if (source.Kind is not DatabaseKind.SqlServer)
        {
            if (!await DatabaseClient.RunOnAsync(source, held, null, [run], limit, told, cancel, alone: true))
            {
                return false;
            }
            await SayAsync(held, "ROLLBACK", cancel);
            return true;
        }
        await using DbTransaction transaction = await held.BeginTransactionAsync(cancel);
        if (!await DatabaseClient.RunOnAsync(source, held, transaction, [run], limit, told, cancel))
        {
            return false;
        }
        await transaction.RollbackAsync(cancel);
        return true;
    }

    /// <summary>Asks SQL Server what a batch is, by its plan, which runs none of it: refused where it holds a statement of any
    /// type but those that only read. Its failure where it cannot read the batch; null for a read, and for a login that may
    /// not see plans, whose batch its text alone holds.</summary>
    private static async Task<SqlException?> UnreadAsync(SqlConnection connection, string batch, CancellationToken cancel)
    {
        List<string> plans = [];
        try
        {
            await SayAsync(connection, "SET SHOWPLAN_XML ON", cancel);
            await using SqlCommand command = connection.CreateCommand();
            command.CommandText = batch;
            await using SqlDataReader reader = await command.ExecuteReaderAsync(cancel);
            do
            {
                while (await reader.ReadAsync(cancel))
                {
                    plans.Add(reader.GetString(0));
                }
            }
            while (await reader.NextResultAsync(cancel));
        }
        catch (SqlException failed) when (!cancel.IsCancellationRequested)
        {
            if (failed.Number != NoShowPlan)
            {
                return failed;
            }
            IdeLog.Write(IdeLog.Ide, "Database: the login may not see SQL Server's plans, so an agent's batch is held by its text alone.");
            return null;
        }
        finally
        {
            await SayAsync(connection, "SET SHOWPLAN_XML OFF", CancellationToken.None);
        }
        List<string> types = TypesOf(plans);
        if (types.Count == 0 || types.Exists(type => !ReadingTypes.Contains(type)))
        {
            throw new InvalidOperationException($"\"{ContainerSecrets.InSaid(TextCuts.To(batch.ReplaceLineEndings(" "), 200))}\" holds {(types.Count == 0 ? "no statement" : string.Join(", ", types.Distinct()))} "
                + "as SQL Server reads it: an agent's database queries only read, so nothing ran");
        }
        return null;
    }

    /// <summary>The type of each statement of a batch as its plans name them, a statement with no type of its own (a condition,
    /// a cursor) by its element; what a function a query calls holds is not the batch's.</summary>
    internal static List<string> TypesOf(IEnumerable<string> plans) =>
    [
        .. plans.SelectMany(plan => XDocument.Load(XmlReader.Create(new StringReader(plan), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit })).Descendants(Plan + "Batch"))
            .SelectMany(batch => batch.Elements(Plan + "Statements")).SelectMany(statements => statements.Elements())
            .Select(statement => statement.Name.LocalName == "StmtSimple" && statement.Attribute("StatementType")?.Value is { Length: > 0 } type ? type : statement.Name.LocalName),
    ];

    private static async Task SayAsync(DbConnection connection, string statement, CancellationToken cancel)
    {
        await using DbCommand command = connection.CreateCommand();
        command.CommandText = statement;
        await command.ExecuteNonQueryAsync(cancel);
    }
}
