using System.Globalization;
using Passenger.App.Editors;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Migrations;

/// <summary>A migration added or removed as one command of global Undo, whatever files dotnet ef wrote or deleted for it.
/// Before its files go, by Undo of its add or Redo of its removal, the database is asked whether it has it, and rolled back
/// first where the person agrees: one it kept would be known to no code.</summary>
public sealed partial class MigrationsController
{
    /// <summary>The files a removal is about to delete, copied aside so they can go to the Trash as any deleted file does,
    /// by where they are.</summary>
    private sealed record EfAside(string Folder, IReadOnlyList<(string Path, string Copy)> Files);

    /// <summary>The model snapshots of a context, wherever in the project they are.</summary>
    private IReadOnlyList<string> SnapshotsOf(ProjectModel project, string? context) => context is null ? []
        : [.. bound?.EfProjects.Of(project)?.MigrationsOf(context).Where(m => m.Id is null).Select(m => PathNames.Canonical(m.File)) ?? []];

    /// <summary>What a migration's command changes besides files, for its Undo and Redo: nothing goes where the database has
    /// the migration, and the context is listed again once it is done.</summary>
    /// <param name="adds">Whether the command added it, so Undo takes its files away; else Redo does.</param>
    /// <param name="without">What the database was rolled back of for a removal, which stays so as its files come back; null for nothing.</param>
    private CommandHistory.Part PartOf(ProjectModel project, string context, string id, string name, bool adds, Words? without = null) =>
        new(MigrationsWords.ContextsMigrations(context), _ => null, async redo =>
        {
            TakenOut taken = redo != adds ? await TakenOutAsync(project, context, id, name) : new TakenOut(null, []);
            if (taken.Kept is { } kept)
            {
                return kept;
            }
            without = WithoutOf(taken);
            parts.Editors.Commands.Ended += ListAgain;
            return null;
        })
        {
            First = true,
            Leaves = redo => redo == adds ? without : null,
        };

    /// <summary>What the database stays without once migrations were rolled back of it, a sentence; null for none.</summary>
    private static Words? WithoutOf(TakenOut taken) => taken.RolledBack.Count == 0 ? null : MigrationsWords.DatabaseStays(FewNames.Of(taken.RolledBack));

    /// <summary>Lists again once the Undo or Redo under way has ended, its files as it left them.</summary>
    private void ListAgain(object? sender, EventArgs e)
    {
        parts.Editors.Commands.Ended -= ListAgain;
        Forget();
        ReadAgain();
        Follow();
    }

    /// <summary>What an agent, whom nothing is asked of, is told once a migration's files went with the database unread.</summary>
    public static string UnreadTold(string name) =>
        $"The database could not be read, so whether it has the migration {name} is not known: if it does, it still has it, and no code of the project knows it any more.";

    /// <summary>What taking a migration out of the database came to: why its files stay, null where they may go, and the
    /// migrations rolled back for it.</summary>
    private readonly record struct TakenOut(Words? Kept, IReadOnlyList<string> RolledBack);

    /// <summary>Takes a migration out of the database before its files go. They stay where it has it and is not rolled back, as
    /// the person said or as the roll back failed, and where that could not be read unless the person agrees
    /// (<paramref name="unread"/>, else Remove's question). One in no build is in no database, but for one
    /// <paramref name="fromElsewhere"/>, made on a branch not built here. What it chooses for that is <paramref name="pressed"/>, which stands for
    /// what follows it too.</summary>
    private async Task<TakenOut> TakenOutAsync(ProjectModel project, string context, string id, string name, EfQuestion? unread = null, bool fromElsewhere = false,
        EfPressed? pressed = null)
    {
        static TakenOut Stays(Words why) => new(why, []);
        if (GivingWay(listed: false) is { } given)
        {
            await given;
        }
        // The window's own listing goes on first; another command of it may be changing the database.
        if (listing is { IsCompleted: false } under)
        {
            await under.Ended();
        }
        if (running is { } busy)
        {
            return Stays(ActionWork.Busy(busy));
        }
        ChooseProject(project.Path);
        if (Context != context)
        {
            ChooseContext(context);
        }
        pressed = Retaken(pressed ?? Pressed());
        // Always asked: an app run since may have migrated as it started.
        bool asked = (await ListAsync(AppActions.MigrationsRefresh, build: false, pressed: pressed)).Done;
        if (!Stands(pressed))
        {
            return Stays(MigrationsWords.ChosenSince);
        }
        bool? applied = asked ? Migrations.FirstOrDefault(m => m.Id == id) is { } row ? row.Applied : fromElsewhere ? null : false : null;
        if (applied is null && Mcp.AgentCall.Current is { } agent)
        {
            agent.ToldToo = UnreadTold(name);
        }
        else if (applied is null && !parts.AsksNoOne())
        {
            unread ??= new EfQuestion(ActionTitles.RemoveLastMigration, RemoveQuestion(name, unread: true), [], MigrationsWords.Remove, Lasting: false);
            return (await parts.Confirm(unread)).Agreed ? new TakenOut(null, []) : Stays(MigrationsWords.RemoveCancelled);
        }
        if (applied != true)
        {
            return new TakenOut(null, []);
        }
        int at = MigrationRange.At(Migrations, id);
        string[] back = [.. Migrations.Skip(at).Where(m => m.Applied == true).Select(m => m.Name)];
        EfDone rolled = await UpdateAsync(AppActions.UpdateDatabaseTo, at > 0 ? Migrations[at - 1].Id : MigrationRange.BeforeFirst, taking: name, pressed: pressed);
        return rolled.Done ? new TakenOut(null, back) : Stays(rolled.Said);
    }

    /// <summary>Where a removal's files are set aside, each time in a folder named for this process.</summary>
    private static string AsideIn(string state) => State.StateStore.CacheIn(state, "migrations", "removed");

    /// <summary>Whether this window looked for what a Passenger that ended mid-removal left aside.</summary>
    private bool sweptAside;

    /// <summary>Lets go, as the window first lists, of the files a Passenger no longer running set aside and never moved on.</summary>
    private void SweepAside()
    {
        if (!sweptAside)
        {
            sweptAside = true;
            string kept = AsideIn(parts.StateFolder());
            IdeErrors.Observe(BackgroundWork.Run(() =>
            {
                if (Directory.Exists(kept))
                {
                    UserTemporary.LetGoOfGone(kept);
                }
            }));
        }
    }

    /// <summary>A command's context's migrations as the project's files were last read, and the last of them by its id.</summary>
    private IReadOnlyList<EfMigrationFile> KnownOf(EfSetting setting) => setting.Context is { } context ? [.. bound?.EfProjects.Of(setting.Project)?.MigrationsOf(context) ?? []] : [];

    private static string? LastOf(IReadOnlyList<EfMigrationFile> known) => known.Select(m => m.Id).OfType<string>().Max(StringComparer.Ordinal);

    /// <summary>The files the last migration's removal deletes copied aside, before dotnet ef deletes them: its own, its
    /// designer file and the snapshot, which goes with the first.</summary>
    private async Task<EfAside> SetAsideAsync(EfSetting setting)
    {
        IReadOnlyList<EfMigrationFile> known = KnownOf(setting);
        string? last = LastOf(known);
        string folder = Path.Combine(AsideIn(parts.StateFolder()), string.Create(CultureInfo.InvariantCulture, $"{System.Environment.ProcessId}-{Guid.NewGuid():N}"));
        return await BackgroundWork.Run(() =>
        {
            List<(string, string)> files = [];
            foreach (string file in known.Where(m => m.Id == last || m.Id is null).SelectMany(m => FilesOf(m, setting.Ef6 is not null))
                .Select(PathNames.Canonical).Distinct(PathNames.Comparer).Where(File.Exists))
            {
                Directory.CreateDirectory(folder);
                string copy = Path.Combine(folder, Path.GetFileName(file));
                File.Copy(file, copy);
                files.Add((file, copy));
            }
            return new EfAside(folder, files);
        });
    }

    /// <summary>The files of a migration: its designer's and its own, and the resources Entity Framework 6 keeps its model in.</summary>
    private static IEnumerable<string> FilesOf(EfMigrationFile migration, bool ofEf6) => EfMigrationFile.WrittenIn(migration.File) is var written && ofEf6
        ? [migration.File, written, Path.ChangeExtension(written, ".resx")] : [migration.File, written];

    /// <summary>The files a removal deleted moved to the Trash from where they were set aside, as part of its command, for
    /// Undo to bring back; the copies of any others let go of.</summary>
    private static async Task ToTrashAsync(EfAside aside, CommandHistory.Recording recording)
    {
        try
        {
            foreach ((string path, string copy) in aside.Files.Where(f => !File.Exists(f.Path)))
            {
                recording.Deleted(path, await Trash.MoveAsync(copy, () => null));
            }
        }
        finally
        {
            if (Directory.Exists(aside.Folder))
            {
                // A copy of a read-only file is one too, which Windows lets nobody delete.
                foreach (string copy in Directory.EnumerateFiles(aside.Folder))
                {
                    File.SetAttributes(copy, FileAttributes.Normal);
                }
                Directory.Delete(aside.Folder, recursive: true);
            }
        }
    }
}
