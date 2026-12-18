using Passenger.App.CSharp;
using Passenger.Core;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App.Telemetry;

/// <summary>A program can report any path. Match only known source files, without ever asking the disk about a path
/// supplied by telemetry. Resolve a relative path against the project first and a deterministic build's /_/ against
/// the workspace. A duplicate name with no such match is never enough to choose a file.</summary>
internal sealed class TelemetryFiles(ProjectSession session, string? project)
{
    private readonly string? root = session.Index.Root;
    private readonly IReadOnlyList<string> indexed = session.Index.Files;
    private readonly IReadOnlyList<ProjectModel> projects = session.Projects;
    private readonly IReadOnlyList<string> reached = session.Reached;

    public string? Match(TelemetryLink link)
    {
        string path = link.Path.Replace('\\', '/');
        bool mapped = path.StartsWith("/_/", StringComparison.Ordinal);
        if (mapped)
        {
            path = path[3..];
        }
        if (path.Length == 0 || path.Split('/').Any(part => part == ".."))
        {
            return null;
        }
        path = path.Replace('/', Path.DirectorySeparatorChar);
        ProjectModel? app = projects.FirstOrDefault(p => project is not null && PathNames.Same(p.Path, project));
        IReadOnlyList<ProjectModel> related = app?.WithReferenced(projects) ?? projects;
        IEnumerable<string> files = related.SelectMany(p => p.HeldItems).Where(item => item.Type == MSBuildNames.Compile).Select(item => item.Path);
        if (root is not null && (app is null || !app.IsEvaluated))
        {
            files = files.Concat(indexed.Where(relative => relative.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
                .Select(relative => Path.Combine(root, relative))
                .Where(file => app is null || related.Contains(ProjectModel.Owning(projects, file))));
        }
        if (app is not null && app.Path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
        {
            files = files.Prepend(app.Path);
        }
        string name = Path.GetFileName(path);
        string[] candidates = [.. files.Where(file => Path.GetFileName(file).Equals(name, PathNames.Comparison)).Distinct(PathNames.Comparer)];
        if (Path.IsPathRooted(path))
        {
            return Known(path);
        }
        if (!mapped && app is not null && Known(Path.Combine(app.Folder, path)) is { } local)
        {
            return local;
        }
        if (root is not null && Known(Path.Combine(root, path)) is { } inFolder)
        {
            return inFolder;
        }
        string[] matches = [.. related.Select(p => Known(Path.Combine(p.Folder, path))).OfType<string>().Distinct(PathNames.Comparer)];
        return matches is [string only] ? only : null;

        string? Known(string wanted) => candidates.FirstOrDefault(file => PathNames.Same(file, wanted)) is { } file ? Existing(file) : null;
    }

    private string? Existing(string path) => FoundPaths.File(path) is { } canonical
        && (root is not null && PathNames.Within(canonical, root) || reached.Any(folder => PathNames.Within(canonical, folder))) ? canonical : null;

    /// <summary>Resolve the matching files once each, on the worker reading the server's reply. A linked file can
    /// occur in several projects and the popup should offer the same call only once.</summary>
    public List<TelemetrySite> Matches(TelemetrySitesFound found, TelemetrySignal signal, CancellationToken cancel)
    {
        List<TelemetrySite> sites = [];
        foreach (IGrouping<string, TelemetrySite> file in found.Sites.Where(site => signal.Matches(site.Name)).GroupBy(site => site.Path, PathNames.Comparer))
        {
            cancel.ThrowIfCancellationRequested();
            if (Existing(file.Key) is { } path)
            {
                sites.AddRange(file.Select(site => site with { Path = path }));
            }
        }
        return [.. sites.DistinctBy(site => (site.Path, site.At)).OrderBy(site => site.Path, PathNames.Comparer)
            .ThenBy(site => site.At.Line).ThenBy(site => site.At.Character)];
    }

    /// <summary>The choice can outlive an edit, deletion or replacement of its file.</summary>
    public TextSnapshot? Unchanged(TelemetrySite site, TextSnapshot? open) =>
        Existing(site.Path) is { } path && PathNames.Same(path, site.Path) && (open ?? ServerPlaces.Read(path)) is { } text
            && TextHash.Of(text.ToString()) == site.SourceHash ? text : null;

    /// <summary>A reported line outside the current text is stale. Do not let the usual caret clamping turn it into a
    /// convincing link to the last line.</summary>
    public static TelemetrySite? Reported(string path, TelemetryLink link, TextSnapshot? text)
    {
        if (text is not null && ServerLines.Of(text) is { } lines && link.Line < lines.LineCount
            && lines.PositionOf(lines.OffsetOf(link.Line, link.Column)) == new LspPosition(link.Line, link.Column))
        {
            Place at = new(link.Line, link.Column);
            return new TelemetrySite(path, at, at, string.Empty, TextHash.Of(text.ToString()));
        }
        return null;
    }
}
