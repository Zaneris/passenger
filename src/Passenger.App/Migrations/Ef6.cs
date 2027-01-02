using System.Data.Common;
using System.Text.Json.Nodes;
using System.Xml;
using System.Xml.Linq;
using Passenger.Core;
using Passenger.Packages;
using Passenger.Workspace;

namespace Passenger.App.Migrations;

/// <summary>What Entity Framework 6's ef6 is given of a build: the project's assembly beside the startup project's, the
/// project's root namespace, and the startup project's App.config or Web.config, whose connections it reads.</summary>
public sealed record Ef6Build(string Assembly, string? RootNamespace, string? Config);

/// <summary>Entity Framework 6 on .NET Framework, whose migrations the ef6 of its own package makes and runs, as Visual Studio's
/// Package Manager Console does with it: which projects use it, where its ef6 is, and what it says read as dotnet ef's
/// answers are.</summary>
public static class Ef6
{
    /// <summary>Its package, which carries ef6 from 6.3 on.</summary>
    public const string Package = "EntityFramework";

    /// <summary>The first version whose package carries ef6.</summary>
    public const string Least = "6.3";

    /// <summary>Whether a project's migrations are Entity Framework 6's: it targets .NET Framework and references the package.</summary>
    public static bool Uses(ProjectModel project) => Held.Of(project);

    private static readonly ProjectFact<bool> Held = new(project => project.TargetFrameworks.Any(FrameworkNames.IsNetFramework)
        && project.PackageNames.Any(name => name.Equals(Package, StringComparison.OrdinalIgnoreCase)));

    /// <summary>Whether a project is written in Visual Basic, as its migrations are then.</summary>
    public static bool IsVisualBasic(ProjectModel project) => PathNames.HasExtension(project.Path, [".vbproj"]);

    /// <summary>The package's version a project names; null where it names none.</summary>
    public static string? VersionOf(ProjectModel project) => project.Listed.FirstOrDefault(p => p.Id.Equals(Package, StringComparison.OrdinalIgnoreCase))?.Version
        ?? project.Packages.FirstOrDefault(p => p.Name.Equals(Package, StringComparison.OrdinalIgnoreCase)).Version;

    /// <summary>The ef6 of a project's package, built for its platform, in the packages folder of a packages.config's or in the
    /// package cache; null where it isn't there. Asks the disk.</summary>
    /// <param name="solution">The solution's folder, whose packages folder holds what a packages.config lists.</param>
    public static string? ProgramOf(ProjectModel project, string? solution, string? platform)
    {
        string? package = project.Listed.FirstOrDefault(p => p.Id.Equals(Package, StringComparison.OrdinalIgnoreCase)) is { } listed
            ? Path.Combine(PackagesFolders.FolderOf(project.Path, project.Listed, solution), $"{listed.Id}.{listed.Version}")
            : VersionOf(project) is { } version && new PackagePlaces().CacheOf(project.Folder) is { } cache ? Path.Combine(cache, Package.ToLowerInvariant(), version.ToLowerInvariant()) : null;
        string built = platform?.ToUpperInvariant() switch
        {
            "X86" => "win-x86",
            "ARM64" => "win-arm64",
            _ => "any",
        };
        return package is not null && Path.Combine(package, "tools", "net45", built, "ef6.exe") is var program && File.Exists(program) ? program : null;
    }

    /// <summary>The App.config or Web.config of a project's folder, whichever case it is written in; null for none. Asks the disk.</summary>
    public static string? ConfigOf(string folder) => Directory.EnumerateFiles(folder, "*.config")
        .Where(f => Path.GetFileName(f) is var name && (name.Equals("Web.config", StringComparison.OrdinalIgnoreCase) || name.Equals("App.config", StringComparison.OrdinalIgnoreCase)))
        .OrderByDescending(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase).FirstOrDefault();

    /// <summary>The context a migration's file is of, as its designer names none: the one whose configuration is in its folder,
    /// else the only one configured.</summary>
    public static string? ConfiguredFor(string file, IReadOnlyList<Ef6Configuration> configurations) =>
        configurations.Where(c => PathNames.Same(Path.GetDirectoryName(c.File)!, Path.GetDirectoryName(file)!)).Select(c => c.Context).Distinct().ToArray() is [var beside] ? beside
            : configurations is [var only] ? only.Context : null;

    /// <summary>The connection Entity Framework 6 opens a context by, from the configuration it reads: the one its constructor
    /// names, else the one of the context's own name; null where the file names none. Asks the disk.</summary>
    public static (string Name, string Value, string Provider)? ConnectionOf(string? config, EfProjectRead? read, string context)
    {
        if (config is null)
        {
            return null;
        }
        string of = EfTargets.ContextName(context);
        string name = read?.Connections.FirstOrDefault(c => c.Context == of).Name ?? of;
        try
        {
            return ConnectionsIn(config)?.Elements("add").FirstOrDefault(a => name.Equals((string?)a.Attribute("name"), StringComparison.OrdinalIgnoreCase))
                is { } found && (string?)found.Attribute("connectionString") is { Length: > 0 } value ? (name, value, ProviderOf((string?)found.Attribute("providerName"))) : null;
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or XmlException)
        {
            return null;
        }
    }

    /// <summary>A configuration's connection strings, in it or in the file of their own its <c>configSource</c> names, which .NET Framework
    /// takes below the configuration's folder alone.</summary>
    private static XElement? ConnectionsIn(string config)
    {
        XElement? section = XDocument.Load(config).Root?.Element("connectionStrings");
        if ((string?)section?.Attribute("configSource") is not { Length: > 0 } source)
        {
            return section;
        }
        string folder = Path.GetDirectoryName(config)!, file = Path.GetFullPath(source.Replace('\\', '/'), folder);
        return PathNames.IsUnder(file, folder) && XDocument.Load(file).Root is { Name.LocalName: "connectionStrings" } apart ? apart : null;
    }

    /// <summary>A connection's provider by the package that brings it to Entity Framework 6: .NET Framework's own client of SQL
    /// Server is EntityFramework.SqlServer's, and what a connection naming none is opened by.</summary>
    private static string ProviderOf(string? named) => named is null or "System.Data.SqlClient" ? "EntityFramework.SqlServer" : named;

    /// <summary>A connection told as <c>dotnet ef dbcontext info --json</c> tells a context's.</summary>
    public static string Info((string Name, string Value, string Provider) connection)
    {
        DbConnectionStringBuilder read;
        try
        {
            read = new() { ConnectionString = connection.Value };
        }
        catch (ArgumentException)
        {
            return string.Empty;
        }
        return new JsonObject { ["providerName"] = connection.Provider, ["databaseName"] = Value("Initial Catalog", "Database"), ["dataSource"] = Value("Data Source", "Server") }.ToJsonString();

        string Value(params string[] keys) => keys.Select(k => read.TryGetValue(k, out object? value) ? value as string : null).FirstOrDefault(v => v is not null) ?? string.Empty;
    }

    /// <summary>Each migration's SQL by its id out of a script from the start, where each stands in a block of its own that runs
    /// where the database lacks it, without what writes the history; one the script doesn't hold is left out.</summary>
    public static IReadOnlyDictionary<string, string> Split(string script, IReadOnlyList<string> ids)
    {
        string[] lines = script.ReplaceLineEndings("\n").Split('\n');
        Dictionary<string, string> found = new(StringComparer.Ordinal);
        foreach (string id in ids)
        {
            int from = Array.FindIndex(lines, l => l.StartsWith("IF ", StringComparison.Ordinal) && l.EndsWith($"< '{id}'", StringComparison.Ordinal));
            int end = from < 0 ? -1 : Array.FindIndex(lines, from, l => l == "END");
            if (end < 0)
            {
                continue;
            }
            List<string> kept = [];
            bool history = false;
            foreach (string line in lines[(from + 2)..end].Select(l => l.StartsWith("    ", StringComparison.Ordinal) ? l[4..] : l))
            {
                // A statement begins at the block's own indent; the history's go whole, however many lines each is.
                history = line.Length > 0 && line[0] is not (' ' or ')') && !line.StartsWith("VALUES", StringComparison.Ordinal) ? line.Contains(History, StringComparison.Ordinal) : history;
                if (!history)
                {
                    kept.Add(line);
                }
            }
            found[id] = string.Join('\n', kept).Trim();
        }
        return found;
    }

    /// <summary>The table the database keeps its migrations in.</summary>
    private const string History = "__MigrationHistory";
}
