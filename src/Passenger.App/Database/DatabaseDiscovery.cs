using System.Data.Common;
using Passenger.App.Migrations;
using Passenger.App.Run;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Host;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App.Database;

internal static class DatabaseDiscovery
{
    /// <summary>The folder's connections, none opened: those its settings, run environments and running services name, then
    /// its own database files, one that cannot be read now taken as <paramref name="known"/> has it (by its canonical path).</summary>
    internal static async Task<IReadOnlyList<DatabaseSource>> ReadAsync(ProjectSession session, IReadOnlyDictionary<string, DatabaseKind> known, CancellationToken cancel)
    {
        List<DatabaseSource> found = [];
        ProjectModel[] projects = [.. session.Projects];
        RunConfiguration[] configurations = [.. session.Configurations.All];
        // The folder's files as its index lists them now; a walk landing later finds the connections again.
        IReadOnlyList<string> listed = session.Folder is { } folder && session.Index.Root is { } root && PathNames.Same(root, folder) ? session.Index.Files : [];
        foreach (ProjectModel project in projects)
        {
            RunConfiguration?[] runs = [.. configurations.Where(r => !r.IsContainer && PathNames.Same(r.Project, project.Path))];
            if (runs.Length == 0)
            {
                runs = [null];
            }
            EfRunDatabase? live = session.ContainerRun is { IsStopped: false } containers ? await EfDatabases.OfComposeAsync(containers, project, cancel) : null;
            live ??= EfDatabases.OfAspire(session.Aspire, project);
            string profiles = await BackgroundWork.Run(() => PathNames.Canonical(LaunchProfile.SettingsPath(project)), cancel);
            foreach (RunConfiguration? run in runs)
            {
                Dictionary<string, string> environment = run?.Environment ?? [];
                string kind = AspNetCoreVariables.RunEnvironment(environment.GetValueOrDefault, ConfigurationFiles.HostDefault).Name;
                Dictionary<string, IReadOnlyList<string>> readFrom = new(StringComparer.OrdinalIgnoreCase);
                Dictionary<string, string> values = await BackgroundWork.Run(() => Configured(project, kind, readFrom), cancel);
                foreach ((string key, string value) in environment)
                {
                    // A launch profile's variables are its file's; a configuration of the person's own is kept with their state.
                    Take(values, key, value, readFrom, run is { LaunchProfile.Length: > 0 } ? [profiles] : []);
                }
                Add(values, DatabaseWords.FoundIn(run?.Name ?? project.Name), name => readFrom.GetValueOrDefault(name) ?? []);
            }
            if (live is not null)
            {
                Dictionary<string, string> values = new(StringComparer.OrdinalIgnoreCase);
                foreach ((string key, string value) in live.Environment)
                {
                    Take(values, key, value);
                }
                Add(values, DatabaseWords.FoundInRunningService(project.Name), _ => live.Files);
            }

            void Add(Dictionary<string, string> values, Words from, Func<string, IReadOnlyList<string>> files)
            {
                foreach ((string name, string value) in values)
                {
                    if (Source(name, from, value, project.Folder, project.Packages.Select(p => p.Name)) is { } source
                        && !found.Any(s => s.Kind == source.Kind && s.ConnectionString == source.ConnectionString))
                    {
                        found.Add(source with { FoundAs = new FoundString(value, files(name)) });
                    }
                }
            }
        }
        // Each database a compose run or an AppHost runs, whoever uses it, as this machine reaches it.
        if (session.ContainerRun is { IsStopped: false } composed)
        {
            IReadOnlyList<string> files = EfDatabases.FilesOf(composed);
            foreach ((string service, string value, string[] packages, _) in await EfDatabases.OfServicesAsync(composed, cancel))
            {
                Running(service, DatabaseWords.FoundInComposeService(composed.Name, service), value, packages, files);
            }
        }
        foreach (Aspire.AspireAppRun app in session.Aspire.Apps.Where(a => !a.Stopping))
        {
            foreach ((string resource, string shown, string image) in app.Connections)
            {
                // A resource's connection string says its kind, but for Redis's own, which its image says.
                if (app.Interactions?.ConnectionStrings.GetValueOrDefault(resource) is { } value)
                {
                    Running(shown, DatabaseWords.FoundInAspireResource(app.Name, shown), value, RedisImage(image) ? ["StackExchange.Redis"] : [], EfDatabases.FilesOf(app));
                }
            }
        }

        // A running database a service's connection string names already is listed once, as that service names it.
        void Running(string name, Words from, string value, string[] packages, IReadOnlyList<string> files)
        {
            DatabaseSource? source;
            try
            {
                source = session.Folder is { } open ? Source(name, from, value, open, packages) : null;
            }
            catch (ArgumentException)
            {
                // A resource's string that is no connection string of keys and values (a cache's host and port) opens nothing.
                return;
            }
            if (source is not null && !found.Any(s => Reaches(s, source)))
            {
                found.Add(source with { FoundAs = new FoundString(value, files) });
            }
        }

        // The folder's own database files, and its Parquet and CSV files, which a DuckDB in memory reads where none is there.
        if (session.Folder is { } open)
        {
            (IReadOnlyList<(string Path, DatabaseKind Kind)> databases, bool files) = await BackgroundWork.Run(() => DatabaseFiles.In(open, listed, known), cancel);
            found.AddRange(databases.Select(d => DatabaseFiles.Source(open, d.Path, d.Kind)));
            if (files && !found.Any(s => s.Engine.ReadsFolderFiles))
            {
                found.Add(new DatabaseSource(DuckDbFiles.Schema, DatabaseKind.DuckDb, open) { ConnectionString = "Data Source=:memory:", FoundWhere = DatabaseWords.FoundInFolderFiles });
            }
        }
        cancel.ThrowIfCancellationRequested();
        return found;
    }

    /// <summary>The settings files and launch profiles in projects' folders that name connections, canonical. Reads the disk.</summary>
    internal static IEnumerable<string> SettingsIn(IEnumerable<string> folders) => folders.Where(Directory.Exists)
        .SelectMany(folder => Directory.EnumerateFiles(folder, "appsettings*.json").Where(AppSettingsFiles.Is)
            .Append(LaunchProfile.SettingsIn(folder)).Where(File.Exists))
        .Select(PathNames.Canonical);

    /// <summary>Whether an image is Redis's, or Valkey's or Garnet's, which take its commands.</summary>
    internal static bool RedisImage(string? image) => image is not null
        && (image.Contains("redis", StringComparison.OrdinalIgnoreCase) || image.Contains("valkey", StringComparison.OrdinalIgnoreCase) || image.Contains("garnet", StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether two connections open one database of one server: of one kind, at one host and port, the same database.</summary>
    private static bool Reaches(DatabaseSource one, DatabaseSource other) =>
        one.Kind == other.Kind && (one.ConnectionString == other.ConnectionString || !one.Engine.IsFile
            && one.Engine.Endpoint(one.ConnectionString) is var at && other.Engine.Endpoint(other.ConnectionString) is var there
            && DatabaseKinds.SameHost(at.Host, there.Host) && at.Port == there.Port && one.Database.Equals(other.Database, StringComparison.OrdinalIgnoreCase));

    /// <summary>The connection strings a project reads running in an environment, by name: its appsettings.json's, then the
    /// environment's, then its user secrets' in Development; the file each was read from, canonical, put in
    /// <paramref name="readFrom"/> by its name where given.</summary>
    internal static Dictionary<string, string> Configured(ProjectModel project, string environment, Dictionary<string, IReadOnlyList<string>>? readFrom = null)
    {
        Dictionary<string, string> values = new(StringComparer.OrdinalIgnoreCase);
        foreach (string file in AppSettingsFiles.Read([environment]))
        {
            string read = PathNames.Canonical(Path.Combine(project.Folder, file));
            foreach ((string name, string value) in BackingService.ConnectionStrings(project.Folder, file))
            {
                values[name] = value;
                readFrom?[name] = [read];
            }
        }
        // A project's id names its secrets whether or not this machine keeps any for it yet (a clone, a template's id).
        if (environment == "Development" && UserSecrets.FileOf(UserSecrets.Of(project.Path, project.Property(CarriedProperties.UserSecretsId),
                file => FileText.Load(file)?.Text)) is { } secrets && Editors.EditorArea.ReadText(secrets) is { } text)
        {
            string read = PathNames.Canonical(secrets);
            // Secrets that read as no JSON give nothing, as settings that read as none do, and the settings' still stand.
            foreach (FileKey key in ConfigurationKeys.Of(text))
            {
                Take(values, key.Key, key.Value, readFrom, [read]);
            }
        }
        return values;
    }

    /// <summary>A variable taken as the configuration reads it, where it names a connection string
    /// (<see cref="ConfigurationKeys.ConnectionStringOf"/>); the <paramref name="files"/> it was read from kept in
    /// <paramref name="readFrom"/> by its name where given (none for the person's own state).</summary>
    internal static void Take(Dictionary<string, string> values, string key, string value, Dictionary<string, IReadOnlyList<string>>? readFrom = null,
        IReadOnlyList<string>? files = null)
    {
        if (ConfigurationKeys.ConnectionStringOf(key) is { } name)
        {
            values[name] = value;
            readFrom?[name] = files ?? [];
        }
    }

    /// <summary>A connection string as a connection of its kind, its secrets marked (<see cref="DatabaseKinds.MarkFound"/>), a SQLite file's path made whole from
    /// <paramref name="folder"/>; null for one that names no database Passenger opens.</summary>
    internal static DatabaseSource? Source(string name, Words found, string value, string folder, IEnumerable<string> packages)
    {
        DatabaseKinds.MarkFound(value);
        string[] references = [.. packages];
        if (DatabaseEngines.All.Select(e => (Engine: e, Recognized: e.Recognized(value, references))).Where(e => e.Recognized is not null)
            .OrderBy(e => e.Recognized!.Value.Rank).FirstOrDefault() is { Engine: { } recognizer, Recognized: { } given })
        {
            return new DatabaseSource(name, recognizer.Kind, folder) { ConnectionString = given.Connection, FoundWhere = found };
        }
        if (string.IsNullOrWhiteSpace(value) || !value.Contains('=') || value.Contains("://", StringComparison.Ordinal))
        {
            return null;
        }
        DatabaseKind? xpo = null;
        if (DatabaseKinds.Xpo(value) is { } named)
        {
            if (named.Kind is null)
            {
                return null;
            }
            (xpo, value) = named;
        }
        FoundConnection read = new(value, new DbConnectionStringBuilder { ConnectionString = value }, references);
        DatabaseEngine? engine = xpo is { } kind ? kind.Engine
            : DatabaseEngines.All.Select(e => (Engine: e, Rank: e.Claims(read))).Where(e => e.Rank is not null).OrderBy(e => e.Rank).Select(e => e.Engine).FirstOrDefault();
        return engine?.Found(read, folder) is { } kept ? new DatabaseSource(name, engine.Kind, folder) { ConnectionString = kept, FoundWhere = found } : null;
    }
}
