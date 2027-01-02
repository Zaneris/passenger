using System.Globalization;
using System.Text.Json;
using Passenger.App.Containers;
using Passenger.App.Database;
using Passenger.Core;

namespace Passenger.App.Migrations;

/// <summary>The database a context opens as dotnet ef makes it, by EF Core's own word (<c>dotnet ef dbcontext info</c>),
/// whatever makes the context: its kind (null for one DB Deck opens nothing of), its name, the server it is at (a host,
/// with its port where that is not the kind's usual one, or its instance), and for a file its canonical path. It holds
/// none of the connection's secrets. <see cref="Named"/> names it as DB Deck names its connections.</summary>
public sealed record EfOpened(DatabaseKind? Kind, string Database, string At, string? File, Words Named)
{
    /// <summary>Whether it is on this machine: a file of a disk of its own, or a server at its loopback, its name or its
    /// socket; false where that is not known.</summary>
    public bool Here => File is { } file ? !file.StartsWith(@"\\", StringComparison.Ordinal) : Kind is not null && DatabaseKinds.IsHere(At);

    /// <summary>Whether another reading is of the same database.</summary>
    public bool Same(EfOpened other) => Kind == other.Kind && (File is { } file ? other.File is { } theirs && PathNames.Same(file, theirs)
        : other.File is null && Database.Equals(other.Database, StringComparison.OrdinalIgnoreCase) && DatabaseKinds.SameHost(At, other.At));

    /// <summary>What <c>dbcontext info --json</c> answered of a context, a file's relative path read from the startup project's
    /// folder; null where it says nothing that reads. Asks the disk.</summary>
    /// <param name="open">The open folder, from which a file elsewhere than the startup project's folder is shown.</param>
    public static EfOpened? Read(string data, ProjectPlace startup, string? open)
    {
        try
        {
            using JsonDocument read = JsonDocument.Parse(data.Length == 0 ? "{}" : data);
            if (JsonMembers.Text(read.RootElement, "providerName") is not { Length: > 0 } provider)
            {
                return null;
            }
            string database = JsonMembers.Text(read.RootElement, "databaseName") ?? string.Empty;
            string source = JsonMembers.Text(read.RootElement, "dataSource") ?? string.Empty;
            if (DatabaseEngines.All.FirstOrDefault(e => e.NamesProvider(provider)) is not { } engine)
            {
                string[] said = [.. new[] { database, source }.Where(s => s.Length > 0)];
                return new EfOpened(null, database, source, null, Words.Verbatim(ContainerSecrets.InSaid(said.Length == 0 ? provider : string.Join(", ", said))));
            }
            (string host, int? port) = engine.IsFile ? (source, null) : engine.EndpointOfSource(source);
            return Of(engine, database, host, port, source, startup, open);
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>The database a connection as DB Deck reads it opens. Asks the disk.</summary>
    internal static EfOpened Of(DatabaseSource source, ProjectPlace startup, string? open)
    {
        DatabaseEngine engine = source.Engine;
        (string host, int port) = engine.IsFile ? (engine.FileOf(source.ConnectionString), 0) : engine.Endpoint(source.ConnectionString);
        return Of(engine, source.Database, host, port > 0 ? port : null, engine.IsFile ? host : DatabaseKinds.Value(source.ConnectionString, "Data Source", "Server") ?? host, startup, open);
    }

    private static EfOpened Of(DatabaseEngine engine, string database, string host, int? port, string source, ProjectPlace startup, string? open)
    {
        if (!engine.IsFile)
        {
            // An instance of SQL Server's is another server at the same host.
            string at = source.Contains('\\', StringComparison.Ordinal) ? source
                : port is { } other && other != engine.Port ? string.Create(CultureInfo.InvariantCulture, $"{host}:{other}") : host;
            return new EfOpened(engine.Kind, database, at, null, database.Length == 0 ? Words.Verbatim(at) : DatabaseWords.NamedAt(ContainerSecrets.InSaid(database), at));
        }
        if (source.Length == 0 || source == ":memory:" || source.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
        {
            return new EfOpened(engine.Kind, database, source, null, MigrationsWords.DatabaseOf(source.Length == 0 ? engine.Title : Words.Verbatim(source), engine.Title, startup.Name));
        }
        string file = PathNames.Canonical(Path.GetFullPath(source, startup.Folder));
        string holding = Path.GetDirectoryName(file) ?? file;
        return new EfOpened(engine.Kind, Path.GetFileName(file), string.Empty, file, MigrationsWords.DatabaseOf(Words.Verbatim(Path.GetFileName(file)), engine.Title,
            PathNames.Same(holding, PathNames.Canonical(startup.Folder)) ? startup.Name : PathNames.Shown(holding, open)));
    }
}

/// <summary>A project by its name and its folder, where a relative path of its configuration is read from.</summary>
public readonly record struct ProjectPlace(string Name, string Folder);
