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
            if (files && !found.Any(s => s.Kind == DatabaseKind.DuckDb))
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
        one.Kind == other.Kind && (one.ConnectionString == other.ConnectionString || !DatabaseKinds.IsFile(one.Kind)
            && DatabaseKinds.Endpoint(one.Kind, one.ConnectionString) is var at && DatabaseKinds.Endpoint(other.Kind, other.ConnectionString) is var there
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

    /// <summary>Whether a PostgreSQL connection string reaches Redshift: Npgsql told so, or a Redshift endpoint its host.</summary>
    private static bool Redshift(string value) =>
        DatabaseKinds.Value(value, "Server Compatibility Mode", "ServerCompatibilityMode") is { } mode && mode.Equals("Redshift", StringComparison.OrdinalIgnoreCase)
        || DatabaseKinds.Value(value, "Host", "Server") is { } host && DatabaseKinds.IsRedshiftHost(host);

    /// <summary>A Redis connection string as Passenger keeps one: a redis:// or rediss:// URI's parts, or StackExchange.Redis's
    /// configuration (host:port,password=…) whole where the project reads Redis; its password marked. Null for another.</summary>
    private static string? Redis(string value, IEnumerable<string> packages)
    {
        string written = value.Trim();
        if ((written.StartsWith("redis://", StringComparison.OrdinalIgnoreCase) || written.StartsWith("rediss://", StringComparison.OrdinalIgnoreCase))
            && Uri.TryCreate(written, UriKind.Absolute, out Uri? address))
        {
            string[] user = address.UserInfo.Split(':', 2);
            // A URI's user part alone is its password, as redis://secret@host writes it.
            string? password = user.Length == 2 ? Uri.UnescapeDataString(user[1]) : user[0].Length > 0 ? Uri.UnescapeDataString(user[0]) : null;
            string kept = DatabaseKinds.With(DatabaseKinds.With(string.Empty, "Host", address.Host), "Port",
                (address.Port > 0 ? address.Port : DatabaseKinds.Port(DatabaseKind.Redis)).ToString(System.Globalization.CultureInfo.InvariantCulture));
            kept = user.Length == 2 && user[0].Length > 0 ? DatabaseKinds.With(kept, "Username", Uri.UnescapeDataString(user[0])) : kept;
            kept = password is not null ? DatabaseKinds.With(kept, "Password", password) : kept;
            kept = address.Scheme.Equals("rediss", StringComparison.OrdinalIgnoreCase) ? DatabaseKinds.With(kept, "Ssl", "true") : kept;
            return address.AbsolutePath.Trim('/') is { Length: > 0 } number ? DatabaseKinds.With(kept, "Database", RedisNames.Database(RedisNames.Number(number))) : kept;
        }
        if (value.Contains(';') || value.Contains("://", StringComparison.Ordinal) || !packages.Any(p => p.Contains("Redis", StringComparison.OrdinalIgnoreCase)))
        {
            return null;
        }
        try
        {
            StackExchange.Redis.ConfigurationOptions options = StackExchange.Redis.ConfigurationOptions.Parse(written);
            if (options.EndPoints.Count == 0)
            {
                return null;
            }
            string kept = DatabaseKinds.With(string.Empty, "Configuration", written);
            return options.DefaultDatabase is { } database ? DatabaseKinds.With(kept, "Database", RedisNames.Database(database)) : kept;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// <summary>A connection string as a connection of its kind, its secrets marked (<see cref="DatabaseKinds.MarkFound"/>), a SQLite file's path made whole from
    /// <paramref name="folder"/>; null for one that names no database Passenger opens.</summary>
    internal static DatabaseSource? Source(string name, Words found, string value, string folder, IEnumerable<string> packages)
    {
        DatabaseKinds.MarkFound(value);
        // MongoDB's connection string is a URI; Cosmos DB's names its account's endpoint.
        if (value.Trim() is var uri && (uri.StartsWith("mongodb://", StringComparison.OrdinalIgnoreCase) || uri.StartsWith("mongodb+srv://", StringComparison.OrdinalIgnoreCase)))
        {
            return new DatabaseSource(name, DatabaseKind.MongoDb, folder) { ConnectionString = DatabaseKinds.With(string.Empty, "Uri", uri), FoundWhere = found };
        }
        if (Redis(value, packages) is { } redis)
        {
            return new DatabaseSource(name, DatabaseKind.Redis, folder) { ConnectionString = redis, FoundWhere = found };
        }
        // DynamoDB's own endpoint (DynamoDB Local's) where the project reads DynamoDB.
        if (value.Contains("ServiceURL=", StringComparison.OrdinalIgnoreCase) && packages.Any(p => p.Contains("DynamoDB", StringComparison.OrdinalIgnoreCase)))
        {
            return new DatabaseSource(name, DatabaseKind.DynamoDb, folder) { ConnectionString = value, FoundWhere = found };
        }
        if (value.Contains("AccountEndpoint=", StringComparison.OrdinalIgnoreCase))
        {
            return new DatabaseSource(name, DatabaseKind.CosmosDb, folder) { ConnectionString = value, FoundWhere = found };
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
        DbConnectionStringBuilder parsed = new() { ConnectionString = value };
        string[] references = [.. packages];
        bool sqlServer = parsed.ContainsKey("Initial Catalog") || parsed.ContainsKey("Integrated Security") || parsed.ContainsKey("Trusted_Connection")
            || references.Any(p => p.Contains("SqlClient", StringComparison.OrdinalIgnoreCase) || p.Contains("SqlServer", StringComparison.OrdinalIgnoreCase));
        bool clickHouse = references.Any(p => p.Contains("ClickHouse", StringComparison.OrdinalIgnoreCase));
        // Netezza's string names its port (5480) where no package names its driver, which PostgreSQL's could too.
        bool netezza = references.Any(p => p.Contains("Netezza", StringComparison.OrdinalIgnoreCase))
            || int.TryParse(DatabaseKinds.Value(value, "Port"), out int netezzaPort) && netezzaPort == 5480;
        string? file = DatabaseKinds.Value(value, "Data Source", "DataSource");
        bool duck = references.Any(p => p.Contains("DuckDB", StringComparison.OrdinalIgnoreCase)) || file is not null && PathNames.HasExtension(file, [".duckdb", ".ddb"]);
        DatabaseKind? kind = xpo is not null ? xpo
            : parsed.ContainsKey("Contact Points") || parsed.ContainsKey("ContactPoints") ? DatabaseKind.Cassandra
            : parsed.ContainsKey("account") ? DatabaseKind.Snowflake
            : parsed.ContainsKey("Host") ? clickHouse ? DatabaseKind.ClickHouse : netezza ? DatabaseKind.Netezza : Redshift(value) ? DatabaseKind.Redshift : DatabaseKind.Postgres
            : parsed.ContainsKey("Server") ? parsed.ContainsKey("Port") || references.Any(p => p.Contains("MySql", StringComparison.OrdinalIgnoreCase)) ? DatabaseKind.MySql : DatabaseKind.SqlServer
            : parsed.ContainsKey("Data Source") || parsed.ContainsKey("DataSource") || parsed.ContainsKey("Filename")
                ? sqlServer ? DatabaseKind.SqlServer : duck ? DatabaseKind.DuckDb : DatabaseKind.Sqlite
            : null;
        if (kind == DatabaseKind.Sqlite)
        {
            Microsoft.Data.Sqlite.SqliteConnectionStringBuilder sqlite = new(value);
            if (sqlite.DataSource == ":memory:" || sqlite.Mode == Microsoft.Data.Sqlite.SqliteOpenMode.Memory)
            {
                return null;
            }
            sqlite.DataSource = PathNames.Canonical(Path.GetFullPath(sqlite.DataSource, folder));
            value = sqlite.ConnectionString;
        }
        else if (kind == DatabaseKind.DuckDb && file is { Length: > 0 } && file != ":memory:")
        {
            value = DatabaseKinds.With(value, "Data Source", PathNames.Canonical(Path.GetFullPath(file, folder)));
        }
        return kind is { } provider ? new DatabaseSource(name, provider, folder) { ConnectionString = value, FoundWhere = found } : null;
    }
}
