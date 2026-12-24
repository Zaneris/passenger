using System.Data.Common;
using System.Globalization;
using Passenger.App.Database;
using Passenger.Core;

namespace Passenger.App.Migrations;

/// <summary>A step that may lose data, with how many rows hold something in what it drops or narrows (a table's rows, a
/// column's that are not null); null where that could not be read.</summary>
public sealed record EfAtStake(EfLoss Loss, long? Rows)
{
    /// <summary>What a question says of it: the table or column, and what it holds.</summary>
    public Words Said => Rows is { } rows
        ? Loss.Kind == EfLossKind.Table ? MigrationsWords.TableHolds(Loss.Place, rows) : MigrationsWords.ColumnHolds(Loss.Place, rows)
        : MigrationsWords.HoldsUnknown(Loss.Place);
}

/// <summary>What an update of a database would lose, read from the database through DB Deck's own client, read-only: what
/// the steps' tables and columns hold now. And the name of the copy of its file kept before one.</summary>
internal static class EfStakes
{
    /// <summary>The longest the counting takes, past which what is not counted is said so.</summary>
    private static readonly TimeSpan Counting = TimeSpan.FromSeconds(10);

    /// <summary>What the steps may lose of what the database holds now, each place once: one that holds nothing is left out,
    /// as is one the steps make themselves first. With no <paramref name="source"/>, nothing is counted.</summary>
    public static async Task<IReadOnlyList<EfAtStake>> ReadAsync(DatabaseSource? source, IReadOnlyList<EfSteps> steps, CancellationToken cancel)
    {
        HashSet<string> made = new(StringComparer.OrdinalIgnoreCase);
        List<(EfLoss Loss, bool Made)> asked = [];
        foreach (EfSteps step in steps)
        {
            foreach (EfLoss loss in step.Losses.Where(l => !l.OfType || source?.Engine.HoldsTypes != false))
            {
                if (!asked.Any(a => a.Loss.Place.Equals(loss.Place, StringComparison.OrdinalIgnoreCase)))
                {
                    asked.Add((loss, made.Contains(loss.Place) || loss.Column is not null && made.Contains((loss with { Column = null }).Place)));
                }
            }
            made.UnionWith(step.Makes);
        }
        if (asked.Count == 0)
        {
            return [];
        }
        // A file not made yet holds nothing.
        if (source?.FileOpened is { } file && !File.Exists(file))
        {
            return [];
        }
        long?[] counts = new long?[asked.Count];
        if (source is { Engine.SpeaksSql: true })
        {
            using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            limit.CancelAfter(Waits.Of(Counting));
            try
            {
                await using DbConnection connection = await DatabaseClient.OpenAsync(source with { Mark = DatabaseMark.ReadOnly }, limit.Token);
                string own = await OwnAsync(connection, source, limit.Token);
                for (int at = 0; at < asked.Count; at++)
                {
                    counts[at] = await CountAsync(connection, source, asked[at].Loss, own, asked[at].Made, limit.Token);
                }
            }
            catch (Exception unread) when (!cancel.IsCancellationRequested && (unread is OperationCanceledException || DatabaseController.Fails(unread)))
            {
                IdeErrors.Write($"What a migration may lose was not counted: {DatabaseController.Failure(unread, source).English}");
            }
        }
        return [.. asked.Select((a, at) => new EfAtStake(a.Loss, counts[at])).Where(s => s.Rows != 0)];
    }

    /// <summary>How many rows hold something in a step's table or column: 0 for one the steps before it make, which the
    /// database does not have yet; null for one it does not have otherwise, as a step before it may have renamed it.</summary>
    private static async Task<long?> CountAsync(DbConnection connection, DatabaseSource source, EfLoss loss, string own, bool made, CancellationToken cancel)
    {
        DatabaseTable table = In(source, new EfTable(loss.Schema, loss.Table), own);
        DatabaseSchema schema = await source.Sql.SchemaAsync(connection, source, table, cancel);
        if (schema.Columns.Count == 0 || loss.Column is { } column && !schema.Columns.Any(c => c.Name.Equals(column, StringComparison.OrdinalIgnoreCase)))
        {
            return made ? 0 : null;
        }
        string counted = $"SELECT COUNT(*) FROM {DatabaseClient.Full(source, table)}" + (loss.Column is { } held ? $" WHERE {DatabaseClient.Quote(source.Kind, held)} IS NOT NULL" : string.Empty);
        DatabaseRows rows = await DatabaseClient.ReadAsync(connection, counted, [], cancel, limit: 1);
        return Convert.ToInt64(rows.Rows[0][0], CultureInfo.InvariantCulture);
    }

    /// <summary>A migration's table as the database has it now, with its columns: none for one it does not have.</summary>
    public static async Task<DatabaseSchema> FindAsync(DatabaseSource source, EfTable table, CancellationToken cancel)
    {
        await using DbConnection connection = await DatabaseClient.OpenAsync(source, cancel);
        return await source.Sql.SchemaAsync(connection, source, In(source, table, await OwnAsync(connection, source, cancel)), cancel);
    }

    /// <summary>The schema a table named with none is in; empty for a database that says none.</summary>
    private static async Task<string> OwnAsync(DbConnection connection, DatabaseSource source, CancellationToken cancel) =>
        await DatabaseClient.OwnSchemaAsync(connection, source, cancel) ?? string.Empty;

    /// <summary>A migration's table as DB Deck names it, in the schema of its own where the step gives none.</summary>
    private static DatabaseTable In(DatabaseSource source, EfTable table, string own) =>
        new(source.Engine.NamesSchemas && !source.Engine.IsFile ? table.Schema ?? own : string.Empty, table.Name);

    /// <summary>The name a database file's copy takes beside it before a migration: grove.before-TidyTrees.db, numbered where
    /// one is there.</summary>
    public static string CopyOf(string file, string migration)
    {
        string stem = Path.Combine(Path.GetDirectoryName(file)!, $"{Path.GetFileNameWithoutExtension(file)}.before-{migration}");
        string extension = Path.GetExtension(file);
        string copy = stem + extension;
        for (int next = 2; File.Exists(copy); next++)
        {
            copy = string.Create(CultureInfo.InvariantCulture, $"{stem}-{next}{extension}");
        }
        return copy;
    }
}
