using System.Text.Json.Nodes;
using Passenger.App.Editors;
using Passenger.App.Packages;
using Passenger.App.Run;
using Passenger.App.ToolWindows;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Migrations;

/// <summary>The window's commands on a project of Entity Framework 6's: each of dotnet ef's verbs done by its ef6 and answered
/// as dotnet ef answers it, so what is asked, shown and undone is one for both. ef6 lists only what the database has, so the
/// migrations are read from their files; it removes none, and none is needed: a migration is its files alone.</summary>
public sealed partial class MigrationsController
{
    /// <summary>What keeps a project's migrations from being made or run here, before any command.</summary>
    private static IReadOnlyList<EfGap> GapsOf(ProjectModel project) =>
        !OperatingSystem.IsWindows() ? [new EfGap(MigrationsWords.Ef6NeedsWindows, [])]
        : Ef6.VersionOf(project) is { } version && VersionOrder.Instance.Compare(version, Ef6.Least) < 0 ? [new EfGap(MigrationsWords.Ef6TooOld(version, Ef6.Least), [])]
        : [];

    /// <summary>What a command runs against, made ready: both projects built, the package's ef6 found, and where the build
    /// puts what it reads; or why not.</summary>
    private async Task<(EfSetting? Setting, Words? Why)> PrepareEf6Async(ProjectSession session, ProjectModel project, ProjectModel startup, Working work, bool build)
    {
        if (GapsOf(project) is [{ } gap, ..])
        {
            return (null, gap.Said);
        }
        string? framework = startup.TargetFrameworks.Count > 1 ? startup.TargetFrameworks.FirstOrDefault(FrameworkNames.IsNetFramework) : null;
        if (build && await BuildAsync(project, startup, framework, work) is { } unbuilt)
        {
            return (null, unbuilt);
        }
        (_, _, IReadOnlyDictionary<string, string> environment) = await RunOfAsync(startup, work);
        IReadOnlyDictionary<string, string>? made = await EvaluatedAsync(session.Workspace, project, project.TargetFrameworks.Count > 1 ? framework : null, [MSBuildNames.PlatformTarget, Host.CarriedProperties.RootNamespace], work.Stopping);
        IReadOnlyDictionary<string, string>? starts = project == startup ? made : await EvaluatedAsync(session.Workspace, startup, framework, [], work.Stopping);
        if (work.IsStopped || session != parts.Session())
        {
            return (null, MigrationsWords.Stopped);
        }
        if (made is null || starts is null)
        {
            return (null, PackagesWords.DoesNotEvaluate(Words.Verbatim((made is null ? project : startup).Name)));
        }
        string version = Ef6.VersionOf(project) ?? Ef6.Least;
        string? solution = session.Solution?.Path is { } file ? Path.GetDirectoryName(file) : null;
        (string? program, string? config) = await BackgroundWork.Run(() => (Ef6.ProgramOf(project, solution, made.GetValueOrDefault(MSBuildNames.PlatformTarget)), Ef6.ConfigOf(startup.Folder)));
        if (program is null)
        {
            return (null, MigrationsWords.Ef6NotThere(version));
        }
        // Beside the startup project's, whose folder has everything it loads.
        string output = Path.GetDirectoryName(PathNames.Canonical(starts[Host.CarriedProperties.TargetPath]))!;
        HoldToPressed();
        Database = null;
        return (new EfSetting(project, startup, framework, output, environment, Context, new EfTool(EfToolPlace.Package, version, program), version)
        {
            Outputs = [output],
            Workspace = session.Workspace,
            Ef6 = new Ef6Build(Path.Combine(output, Path.GetFileName(made[Host.CarriedProperties.TargetPath])), made.GetValueOrDefault(Host.CarriedProperties.RootNamespace), config),
        }, null);
    }

    /// <summary>The project's files as they stand, a read of them asked for where one is due.</summary>
    private async Task<EfProjectRead?> ReadOfAsync(ProjectModel project)
    {
        if (bound is not { } session)
        {
            return null;
        }
        if (!session.EfProjects.IsWholeOf(session.Projects))
        {
            await session.EfProjects.WholeAsync(() => session.Projects);
        }
        return session.EfProjects.Of(project);
    }

    /// <summary>One of dotnet ef's verbs done as Entity Framework 6 has it.</summary>
    private async Task<EfOutcome> RunEf6Async(EfSetting setting, Ef6Build build, IReadOnlyList<string> verb, Working work)
    {
        EfProjectRead? read = await ReadOfAsync(setting.Project);
        string? context = setting.Context ?? (read?.Configurations.Select(c => c.Context).Distinct().ToArray() is [var only] ? only : null);
        string[] ids = context is null ? [] : [.. (read?.MigrationsOf(context) ?? []).Select(m => m.Id).OfType<string>().Order(StringComparer.Ordinal)];
        string[] configured = context is not null && read?.Configurations.FirstOrDefault(c => c.Context == EfTargets.ContextName(context)) is { } configuration
            ? ["--migrations-config", Named(configuration)] : [];
        switch (verb.ToArray())
        {
            case ["dbcontext", "list", ..]:
                return Answered(new JsonArray([.. (read?.Contexts ?? []).Select(c => new JsonObject { ["name"] = c.Context, ["fullName"] = c.Context })]));
            case ["dbcontext", "info", ..]:
                return await BackgroundWork.Run(() => context is null ? null : Ef6.ConnectionOf(build.Config, read, context)) is { } connection ? Answered(Ef6.Info(connection)) : Unknown;
            case ["migrations", "list", ..]:
                return await ListedAsync();
            case ["migrations", "add", { } name, ..]:
                EfOutcome added = await RunToolAsync(setting, build, ["migrations", "add", name, "--json", .. configured], work);
                return !added.Succeeded || Answer(added) is not { } wrote ? added : added with
                {
                    Data = Files(wrote.GetValueOrDefault("migration"), wrote.GetValueOrDefault("migrationDesigner"), wrote.GetValueOrDefault("migrationResources")).ToJsonString(),
                };
            case ["migrations", "remove", ..]:
                return await RemovedAsync();
            case ["migrations", "script", { } from, .. var rest]:
                string? to = rest is [{ } last, ..] && !last.StartsWith('-') ? last : null;
                // From the start, each migration runs only where the database lacks it, which is what idempotent asks.
                string source = rest.Contains("--idempotent") ? MigrationRange.BeforeFirst : from;
                EfOutcome scripted = await RunToolAsync(setting, build, ["database", "update", "--script", "--source", source, .. to is null ? (string[])[] : ["--target", to], .. configured], work);
                if (scripted.Succeeded && rest.ToList().IndexOf("--output") is >= 0 and var at)
                {
                    await BackgroundWork.Run(() => AtomicFile.Write(rest[at + 1], System.Text.Encoding.UTF8.GetBytes(scripted.Data.Trim() + "\n")));
                }
                return scripted;
            case ["database", "update", .. var target]:
                return await RunToolAsync(setting, build, ["database", "update", .. target is [{ } updated, ..] ? (string[])["--target", updated] : [], .. configured], work);
            case ["migrations", "bundle", ..]:
                return EfOutcome.Unstarted(MigrationsWords.Ef6NoBundle(ActionTitles.ScriptMigrations));
            default:
                // Whether the model has changes no migration covers: ef6 has nothing that says so without making one.
                return Unknown;
        }

        // A Visual Basic project's own namespace is before every one its files declare.
        string Named(Ef6Configuration of) => VisualBasicNames.IsFile(of.File) && build.RootNamespace is { Length: > 0 } root ? $"{root}.{of.Type}" : of.Type;

        // Every migration of the files, with whether the database has it: unknown where it can't be reached.
        async Task<EfOutcome> ListedAsync()
        {
            if (ids.Length == 0)
            {
                return Answered(new JsonArray());
            }
            EfOutcome listed = await RunToolAsync(setting, build, ["migrations", "list", .. configured], work);
            HashSet<string> applied = [.. listed.Data.Split('\n').Select(l => l.Trim())];
            return Answered(new JsonArray([.. ids.Select(id => new JsonObject
            {
                ["id"] = id,
                ["name"] = EfMigrationSet.NameOf(id),
                ["applied"] = listed.Succeeded ? applied.Contains(id) : null,
            })]));
        }

        // The last migration's files deleted, where the database was not read to have it; dotnet ef's words where it was.
        async Task<EfOutcome> RemovedAsync()
        {
            if (ids.Length == 0 || read!.MigrationsOf(context!).First(m => m.Id == ids[^1]) is not { } last)
            {
                return EfOutcome.Unstarted(MigrationsWords.NoMigrations(context ?? setting.Project.Name));
            }
            EfOutcome listed = await RunToolAsync(setting, build, ["migrations", "list", .. configured], work);
            if (listed.Succeeded && listed.Data.Split('\n').Any(l => l.Trim() == ids[^1]))
            {
                return new EfOutcome(1, string.Empty, [$"The migration '{ids[^1]}' has already been applied to the database."], [], []);
            }
            string[] files = [.. FilesOf(last, ofEf6: true).Distinct(PathNames.Comparer)];
            // All of them or none: a file kept read-only, as some version control has them, stops it before the first goes.
            Words? kept = await BackgroundWork.Run(() =>
            {
                if (files.FirstOrDefault(f => File.Exists(f) && File.GetAttributes(f).HasFlag(FileAttributes.ReadOnly)) is { } locked)
                {
                    return Refusals.ReadOnly(Path.GetFileName(locked));
                }
                try
                {
                    Array.ForEach(files, File.Delete);
                    return null;
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    return RefusedException.Of(error);
                }
            });
            return kept is not null ? EfOutcome.Unstarted(kept) : Answered(Files(EfMigrationFile.WrittenName(last.File) ?? last.File, last.File, null));
        }

        static JsonObject Files(string? migration, string? designer, string? resources) =>
            new() { ["migrationFile"] = migration, ["metadataFile"] = designer, ["resourcesFile"] = resources };
    }

    /// <summary>A verb answered with nothing to say, as where the database isn't known.</summary>
    private static EfOutcome Unknown { get; } = new(1, string.Empty, [], [], []);

    private static EfOutcome Answered(JsonNode answer) => Answered(answer.ToJsonString());

    private static EfOutcome Answered(string answer) => new(0, answer, [], [], []);

    /// <summary>ef6 run on the setting's build, its lines in the Build window as they come.</summary>
    private Task<EfOutcome> RunToolAsync(EfSetting setting, Ef6Build build, IReadOnlyList<string> verb, Working work) =>
        ToldRunAsync(setting, ChildProcesses.Command(setting.Tool.Where, [.. verb, "--no-color", "--prefix-output", "--assembly", build.Assembly, "--project-dir", setting.Project.Folder,
            "--language", Ef6.IsVisualBasic(setting.Project) ? "VB" : "C#", "--data-dir", Path.Combine(setting.Startup.Folder, "App_Data"),
            .. build.RootNamespace is { Length: > 0 } root ? (string[])["--root-namespace", root] : [], .. build.Config is { } config ? (string[])["--config", config] : []], setting.Folder),
            MigrationsWords.RunningEf6(commandStage ?? MigrationsWords.ListingStage, Said(verb)), work);

    /// <summary>The context's migrations configuration made where it has none, as Visual Studio's Enable-Migrations makes it, in
    /// the command that adds the first migration, and built; null once there, else what stopped it. One there keeps the
    /// folder its migrations are in, so another asked for is refused.</summary>
    private async Task<EfDone?> ConfiguredAsync(EfSetting setting, CommandHistory.Recording recording, string? folder, Working work)
    {
        EfProjectRead? read = await ReadOfAsync(setting.Project);
        if ((setting.Context ?? (read?.Contexts is [var only] ? only.Context : null)) is not { } context)
        {
            Failure = EfGaps.Several;
            return new EfDone(false, MigrationsWords.FailedFix(Failure.Said, Failure.Fixes[0].Title));
        }
        string named = EfTargets.ContextName(context);
        if (read?.Configurations.FirstOrDefault(c => c.Context == named) is { } configuration)
        {
            string holds = Path.GetDirectoryName(read.MigrationsOf(context).LastOrDefault(m => m.Id is not null)?.File ?? configuration.File)!;
            return folder is null || PathNames.Same(Path.GetFullPath(folder.Replace('\\', '/'), setting.Project.Folder), holds) ? null
                : new EfDone(false, MigrationsWords.Ef6Folder(context, PathNames.Relative(holds, setting.Project.Folder) ?? holds));
        }
        // Where another context's configuration stands in the folder ef6 would take, this one's goes in a folder of its own.
        string? into = folder ?? (read?.Configurations.Count > 0 ? $"Migrations\\{named}" : null);
        EfOutcome enabled = await RunToolAsync(setting, setting.Ef6!, ["migrations", "enable", "--json", "--context", context, .. into is null ? (string[])[] : ["--migrations-dir", into]], work);
        if (!enabled.Succeeded)
        {
            return Failed(setting, enabled);
        }
        IReadOnlyList<string> written = [.. Written(enabled).Select(PathNames.Canonical)];
        if (TakenIn(written, recording) is { } unlisted)
        {
            return new EfDone(false, unlisted);
        }
        parts.FollowWritten(written);
        ReadAgain();
        return await BuildAsync(setting.Project, setting.Startup, setting.Framework, work) is { } unbuilt ? new EfDone(false, unbuilt) : null;
    }

    /// <summary>The connection Entity Framework 6 opens a context by, as DB Deck takes it, its secrets marked as found; else why
    /// none is told.</summary>
    private async Task<(EfConnection? Found, Words? Why)> Ef6ConnectedAsync(ProjectModel project, ProjectModel startup, string context)
    {
        EfProjectRead? read = await ReadOfAsync(project);
        (string? config, (string Name, string Value, string Provider)? found) = await BackgroundWork.Run(() => Ef6.ConfigOf(startup.Folder) is var file ? (file, Ef6.ConnectionOf(file, read, context)) : default);
        if (found is not { } connection)
        {
            return (null, Refusals.NoEf6Connection(context, startup.Name));
        }
        Passenger.App.Database.DatabaseKinds.MarkFound(connection.Value);
        return (new EfConnection(connection.Name, connection.Value, MigrationsWords.UsedBy(context), startup.Folder, [connection.Provider]) { FoundIn = [PathNames.Canonical(config!)] }, null);
    }
}
