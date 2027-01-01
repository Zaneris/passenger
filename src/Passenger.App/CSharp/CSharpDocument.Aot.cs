using System.Text.Json;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;
using Passenger.Text;

namespace Passenger.App.CSharp;

/// <summary>What a finding of the native AOT compiler's carries: the statement's lines, whether it is of a call into a package,
/// the compiler's code for one of the person's own code, and whether the statement was edited since the build.</summary>
internal sealed record AotMark(int First, int Last, bool OfPackage, string? Code, bool Stale);

public sealed partial class CSharpDocument
{
    private const string AotDiagnosticSource = "Passenger.Aot";

    /// <summary>What the native AOT compiler found at the file's code as last built (<see cref="AotReadiness.InAsync"/>), each a
    /// warning, and quieter once its statement was edited; and the file's endpoints that native AOT answers with an error, as the
    /// code stands.</summary>
    private async Task<IReadOnlyList<Diagnostic>> AotFindingsAsync(LspDocument lsp, CancellationToken cancel)
    {
        IReadOnlyList<AotEntry> found = service.AotIn is { } entries ? await entries(document.Path, document.Text.Snapshot, cancel) : [];
        IReadOnlyList<JsonEndpoint> endpoints = lsp.IsCSharp && service.JsonEndpointsIn is { } untold ? await untold(document.Path, cancel) : [];
        return
        [
            .. found.Select(e => Own(AotDiagnosticSource, e.Said, e.At, new AotMark(e.Lines.First, e.Lines.Last, e.From is not null, e.Code, e.Stale),
                e.Stale ? DiagnosticSeverity.Information : DiagnosticSeverity.Warning)),
            .. endpoints.Select(e => Own(AotDiagnosticSource, AotProblems.Said(e), new LspRange(new LspPosition(e.Start.Line, e.Start.Character), new LspPosition(e.End.Line, e.End.Character)),
                new AotMark(e.Start.Line, e.End.Line, OfPackage: false, Code: null, Stale: false))),
        ];
    }

    /// <summary>The file's diagnostics with what the compiler found told in the warning .NET's own analyzers have at the same
    /// statement, where they have one: a line says it once. What they said of the code itself they say better.</summary>
    private IReadOnlyList<Diagnostic> AotFolded(IReadOnlyList<Diagnostic> all)
    {
        if (!all.Any(d => d.Source == AotDiagnosticSource))
        {
            return all;
        }
        List<Diagnostic> folded = [.. all.Where(d => d.Source != AotDiagnosticSource)];
        foreach (Diagnostic entry in all.Where(d => d.Source == AotDiagnosticSource))
        {
            AotMark mark = JsonSerializer.Deserialize<AotMark>(entry.Data!.Value, OwnData)!;
            int at = folded.FindIndex(d => IsOfAot(d) && d.Range.Start.Line <= mark.Last && mark.First <= d.Range.End.Line && (mark.OfPackage || d.Code == mark.Code));
            if (at < 0)
            {
                folded.Add(entry);
            }
            else if (mark.OfPackage)
            {
                folded[at] = With(folded[at], entry.Worded!);
            }
        }
        return folded;

        static bool IsOfAot(Diagnostic diagnostic) => !diagnostic.CodeIsNumber && diagnostic.Code is ['I', 'L', '2' or '3', _, _, _];

        Diagnostic With(Diagnostic diagnostic, Words more)
        {
            Words both = Clauses.Below(service.Names.Worded(diagnostic) ?? Words.Verbatim(MessageFlow.Of(diagnostic.Message)), more);
            return new Diagnostic
            {
                Range = diagnostic.Range,
                Severity = diagnostic.Severity,
                Code = diagnostic.Code,
                CodeDescription = diagnostic.CodeDescription,
                Source = diagnostic.Source,
                Message = both.English,
                Worded = both,
                Tags = diagnostic.Tags,
                Data = diagnostic.Data,
            };
        }
    }
}
