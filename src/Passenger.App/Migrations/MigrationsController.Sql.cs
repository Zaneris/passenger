using Passenger.Core;

namespace Passenger.App.Migrations;

/// <summary>What the window shows of a migration's SQL: the SQL, else why there is none, and whether Refresh, which builds,
/// brings it.</summary>
public sealed record EfSqlShown(string? Sql, Words? Said, bool Refreshes = false);

/// <summary>The SQL each migration runs, as dotnet ef writes it for the context's provider with no database touched: all of
/// them in one run for each build, once one is looked at, which gives way to any command the person asks for.</summary>
public sealed partial class MigrationsController
{
    /// <summary>A script read: the build's stamp it was made from (<see cref="migrationsRead"/>), its context, each
    /// migration's SQL by id, and why there is none where dotnet ef could not write it.</summary>
    private sealed record EfScripted(string Read, string Context, IReadOnlyDictionary<string, string> Up, Words? Why);

    private EfScripted? scripted;

    /// <summary>The script being read, and what stops it.</summary>
    private Task? scripting;
    private CancellationTokenSource? scriptingStop;

    /// <summary>What to show of a migration's SQL now: what was read of it stands until a later build is read.</summary>
    public EfSqlShown SqlOf(MigrationRow migration)
    {
        if (Elsewhere is { } elsewhere)
        {
            return new EfSqlShown(null, elsewhere.Said);
        }
        EfScripted? read = scripted is { } last && last.Context == Context ? last : null;
        if (read?.Up.GetValueOrDefault(migration.Id) is { } sql)
        {
            return sql.Length > 0 ? new EfSqlShown(sql, null) : new EfSqlShown(null, MigrationsWords.ChangesNothing(migration.Name));
        }
        return migrationsRead is null ? new EfSqlShown(null, MigrationsWords.SqlUnbuilt(migration.Name), Refreshes: true)
            : read?.Read != migrationsRead ? new EfSqlShown(null, MigrationsWords.ReadingSql)
            : new EfSqlShown(null, read.Why ?? MigrationsWords.SqlUnbuilt(migration.Name), Refreshes: read.Why is null);
    }

    /// <summary>Has the migrations' SQL read for the build they were listed from, where it was not and nothing else runs.</summary>
    public void ReadSql()
    {
        if (Listed && Migrations.Count > 0 && running is null && Elsewhere is null && migrationsRead is { } listedFrom && Context is { } context
            && !(scripted is { } last && last.Read == listedFrom && last.Context == context) && !parts.Builds().IsBuilding && scripting is not { IsCompleted: false })
        {
            scriptingStop = new CancellationTokenSource();
            scripting = ScriptingAsync(listedFrom, context, scriptingStop.Token);
            IdeErrors.Observe(scripting);
        }
    }

    private Task ScriptingAsync(string listedFrom, string context, CancellationToken stop) =>
        CommandAsync(AppActions.MigrationsRefresh, MigrationsWords.ReadingSqlStage, asks: false, stop, async (setting, work) =>
        {
            // A build since the listing has the window list again, and its SQL is read then.
            if (await BackgroundWork.Run(() => ReadOf(setting)) != listedFrom)
            {
                scripted = new EfScripted(listedFrom, context, new Dictionary<string, string>(), null);
                return new EfDone(false, MigrationsWords.UpdateChangedSince);
            }
            string[] ids = [.. Migrations.Select(m => m.Id)];
            EfOutcome made = await RunAsync(setting with { Context = context }, ScriptVerb, work);
            if (!work.IsStopped)
            {
                scripted = new EfScripted(listedFrom, context, made.Succeeded ? await BackgroundWork.Run(() => setting.Ef6 is null ? EfScript.Split(made.Data, ids) : Ef6.Split(made.Data, ids)) : new Dictionary<string, string>(),
                    made.Succeeded ? null : EfGaps.After(made, setting.Startup.Name, setting.Runtime).Said);
            }
            return new EfDone(made.Succeeded, MigrationsWords.ReadingSql);
        }, build: false, quiet: true);

    /// <summary>All the migrations, each apart from the next with no transaction round them.</summary>
    public static readonly IReadOnlyList<string> ScriptVerb = ["migrations", "script", MigrationRange.BeforeFirst, "--no-transactions"];

    /// <summary>What the window reads by itself giving way to what is asked now: the SQL's reading stopped and ended, then,
    /// where <paramref name="listed"/>, the listing under way done. However either ended, as a stop met while it is made
    /// ready cancels it: what is asked goes on, or says why not. Null where neither is under way, so it holds its work at once.</summary>
    private Task? GivingWay(bool listed = true) =>
        scripting is { IsCompleted: false } || listed && running is not null && listing is { IsCompleted: false } ? GivenWayAsync(listed) : null;

    private async Task GivenWayAsync(bool listed)
    {
        // Another may begin as the last one ends.
        while (StopReadingSql() is { } reading)
        {
            await reading.Ended();
        }
        if (listed && running is not null && listing is { IsCompleted: false } pending)
        {
            await pending.Ended();
        }
    }

    /// <summary>Stops the reading of the SQL under way, which nobody asked for: its end, for what is asked now to wait for;
    /// null where none is.</summary>
    private Task? StopReadingSql()
    {
        if (scripting is not { IsCompleted: false } reading)
        {
            return null;
        }
        scriptingStop!.Cancel();
        return reading;
    }
}
