using Passenger.App.CSharp;
using Passenger.Core;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;
using Passenger.Text;

namespace Passenger.App.Telemetry;

/// <summary>The places in code a log, a span or a metric was written at, in the lines their file's text has now: the one its
/// record names, and those Roslyn found. Each asks the disk, so it is read off the window's thread.</summary>
internal static class TelemetryPlaces
{
    /// <summary>The line (from zero) a record names in its file's text: the editor's, or as its compiler counted it
    /// (<paramref name="compiled"/>); null where the text has no such line, the file having changed since the build.</summary>
    public static TelemetrySite? Reported(string path, int line, bool compiled, TextSnapshot? open)
    {
        if ((open ?? ServerPlaces.Read(path)) is not { } text || line >= (compiled ? ServerLines.Of(text).LineCount : text.LineCount))
        {
            return null;
        }
        Place at = new(compiled ? line : ServerPlaces.ServerPositionOf(text, new TextPosition(line, 0)).Line, 0);
        return new TelemetrySite(path, at, at, string.Empty, TextHash.Of(text.ToString()));
    }

    /// <summary>The calls Roslyn found that write <paramref name="signal"/>, each once though several projects hold its file,
    /// by file and line.</summary>
    public static List<TelemetrySite> Of(TelemetrySignal signal, TelemetrySitesFound found, CancellationToken cancel)
    {
        List<TelemetrySite> sites = [];
        foreach (IGrouping<string, TelemetrySite> file in found.Sites.Where(site => signal.Matches(site.Name)).GroupBy(site => site.Path, PathNames.Comparer))
        {
            cancel.ThrowIfCancellationRequested();
            string path = PathNames.Canonical(file.Key);
            sites.AddRange(file.Select(site => site with { Path = path }));
        }
        return [.. sites.DistinctBy(site => (site.Path, site.At)).OrderBy(site => site.Path, PathNames.Comparer)
            .ThenBy(site => site.At.Line).ThenBy(site => site.At.Character)];
    }

    /// <summary>A site's file's text while it is what the site was found in, as its choice can outlive an edit; null once it
    /// is another.</summary>
    public static TextSnapshot? Unchanged(TelemetrySite site, TextSnapshot? open) =>
        (open ?? ServerPlaces.Read(site.Path)) is { } text && TextHash.Of(text.ToString()) == site.SourceHash ? text : null;
}
