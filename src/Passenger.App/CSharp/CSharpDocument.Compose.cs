using Passenger.App.Containers;
using Passenger.Core;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;
using Passenger.Text;

namespace Passenger.App.CSharp;

/// <summary>What a compose file's warning of a connection string a .NET service's environment does not set carries for its
/// fix: the compose file, the service and the name, by which the gap is found again as the file's check last found it.</summary>
internal sealed record ComposeGapMark(string Compose, string Service, string Name);

public sealed partial class CSharpDocument
{
    private const string ComposeDiagnosticSource = "Passenger.Compose";

    /// <summary>Whether an open compose file's check found a connection string its .NET service's environment does not set
    /// that this file reads.</summary>
    internal bool ReadsForCompose => Gaps().Count > 0;

    /// <summary>The open compose files' connection-string gaps this file reads, as their checks last found them.</summary>
    private IReadOnlyList<ComposeGap> Gaps() =>
        [.. (service.ComposeGaps?.Invoke() ?? []).Where(g => g.ReadIn.Any(path => PathNames.Same(path, document.Path)))];

    /// <summary>What the open compose files find missing changed: pulled again when the file reads such a name or was marked
    /// for one.</summary>
    internal void ComposeChanged()
    {
        if (ReadsForCompose || diagnostics.Placed.Any(d => d.Source == ComposeDiagnosticSource))
        {
            Pull(TimeSpan.Zero);
        }
    }

    /// <summary>The gaps the file's compose warnings mark on a server's line of the text as it stands (any line for null): each
    /// with where its read is and the gap as the compose file's check last found it, from which the fix is worked out.</summary>
    internal IReadOnlyList<(TextRange Range, ComposeGap Gap)> ComposeGapsOn(int? line)
    {
        IReadOnlyList<ComposeGap> gaps = service.ComposeGaps?.Invoke() ?? [];
        List<(TextRange, ComposeGap)> marked = [];
        foreach ((TextRange range, _, ComposeGapMark mark) in OwnOn<ComposeGapMark>(ComposeDiagnosticSource, line))
        {
            if (gaps.FirstOrDefault(g => PathNames.Same(g.Compose, mark.Compose) && g.Service == mark.Service && g.Name == mark.Name) is { } gap)
            {
                marked.Add((range, gap));
            }
        }
        return marked;
    }

    /// <summary>The open compose files' warnings of a connection string a .NET service reads that its environment does not set,
    /// on each place this file reads it: the places asked of Passenger's extension now (<see cref="Handlers.ConnectionReads"/>,
    /// the reading the compose check made), for the text as it stands; none for a file no gap is read in.</summary>
    private async Task<IReadOnlyList<Diagnostic>> ComposeFindingsAsync(CancellationToken cancel)
    {
        IReadOnlyList<ComposeGap> gaps = Gaps();
        if (gaps.Count == 0 || service.Session is not { } roslyn)
        {
            return [];
        }
        ConnectionReadsFound reads;
        try
        {
            reads = await roslyn.ExtensionAsync<ConnectionReadsFound>(Handlers.ConnectionReads,
                new ConnectionReadsRequest([.. gaps.Select(g => g.Project).Distinct(PathNames.Comparer)], File: document.Path), cancel);
        }
        catch (LanguageServerFailed)
        {
            return [];
        }
        List<Diagnostic> found = [];
        foreach (ConnectionRead read in reads.Reads.Where(r => PathNames.Same(r.Path, document.Path)))
        {
            foreach (ComposeGap gap in gaps.Where(g => PathNames.Same(g.Project, read.Project) && g.Name.Equals(read.Name, StringComparison.OrdinalIgnoreCase)))
            {
                Words said = AssistWords.InComposeFile(Path.GetFileName(gap.Compose), gap.Said);
                found.Add(new Diagnostic
                {
                    Range = new LspRange(new LspPosition(read.At.Line, read.At.Character), new LspPosition(read.End.Line, read.End.Character)),
                    Severity = gap.Weak ? DiagnosticSeverity.Information : DiagnosticSeverity.Warning,
                    Source = ComposeDiagnosticSource,
                    Message = said.English,
                    Worded = said,
                    Data = DataOf(new ComposeGapMark(gap.Compose, gap.Service, gap.Name)),
                });
            }
        }
        return found;
    }
}
