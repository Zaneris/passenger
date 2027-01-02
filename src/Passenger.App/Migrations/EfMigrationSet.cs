using System.Globalization;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Migrations;

/// <summary>A context's migrations in one project, where a solution keeps a set for each provider in a project of its own:
/// the project, the provider it is of (null where its packages name none, or several), its folder as the window shows it,
/// and each migration's id, oldest first, as its files give them.</summary>
public sealed record EfMigrationSet(ProjectModel Project, Words? Provider, string Folder, IReadOnlyList<string> Ids)
{
    /// <summary>The set as a person names it: its provider and folder, "SQLite, src/Depot.Migrations.Sqlite".</summary>
    public Words Named => Provider is { } provider ? MigrationsWords.SetNamed(provider, Folder) : Words.Verbatim(Folder);

    /// <summary>Whether it is a project's.</summary>
    public bool Of(ProjectModel project) => PathNames.Same(Project.Path, project.Path);

    /// <summary>The names of its migrations, without the time each was made, which differs from set to set.</summary>
    public IEnumerable<string> Names => Ids.Select(NameOf);

    /// <summary>The migrations of another set, by name, that this one has none of, oldest first.</summary>
    public IReadOnlyList<string> Lacks(EfMigrationSet other) => [.. other.Names.Except(Names, StringComparer.Ordinal)];

    /// <summary>A migration's name, its id without the time it was made.</summary>
    public static string NameOf(string id) => id.IndexOf('_', StringComparison.Ordinal) is > 0 and var at ? id[(at + 1)..] : id;

    /// <summary>When a migration was made, by its id's fourteen digits (UTC, as dotnet ef writes it), or Entity Framework 6's
    /// fifteen, the last a tenth of a second; null for a name that is no id.</summary>
    public static DateTimeOffset? MadeAt(ReadOnlySpan<char> id) => id.Length > Digits.Length + 1
        && (id[Digits.Length] == '_' || char.IsAsciiDigit(id[Digits.Length]) && id.Length > Digits.Length + 2 && id[Digits.Length + 1] == '_')
        && DateTime.TryParseExact(id[..Digits.Length], Digits, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out DateTime made)
            ? new DateTimeOffset(made, TimeSpan.Zero) : null;

    /// <summary>How an id's digits give its time.</summary>
    private const string Digits = "yyyyMMddHHmmss";

    /// <summary>A context's sets among the projects offered, one for each project holding migrations of it, in their order.</summary>
    /// <param name="provider">The provider a project's migrations are of; null where it is not known.</param>
    /// <param name="open">The open folder, from which each project's is shown.</param>
    public static IReadOnlyList<EfMigrationSet> Of(string context, IReadOnlyList<ProjectModel> projects, IReadOnlyList<EfProjectRead> read, Func<ProjectModel, Words?> provider, string? open)
    {
        List<EfMigrationSet> sets = [];
        foreach (ProjectModel project in projects)
        {
            string[] ids = [.. (read.FirstOrDefault(r => PathNames.Same(r.Path, project.Path))?.MigrationsOf(context) ?? []).Select(m => m.Id).OfType<string>().Order(StringComparer.Ordinal)];
            if (ids.Length > 0)
            {
                sets.Add(new EfMigrationSet(project, provider(project), PathNames.Shown(project.Folder, open), ids));
            }
        }
        return sets;
    }

    /// <summary>The set dotnet ef listed, whichever project it was asked for: the one holding a migration it named, the
    /// <paramref name="asked"/> project's first; null where none does.</summary>
    public static EfMigrationSet? Listed(IReadOnlyList<EfMigrationSet> sets, IReadOnlyList<MigrationRow> rows, ProjectModel asked)
    {
        HashSet<string> ids = [.. rows.Select(r => r.Id)];
        return sets.OrderBy(s => s.Of(asked) ? 0 : 1).FirstOrDefault(s => s.Ids.Any(ids.Contains));
    }
}
