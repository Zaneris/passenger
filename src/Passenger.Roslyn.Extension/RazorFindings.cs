using System.Collections.Immutable;
using Microsoft.AspNetCore.Razor.Language;
using Microsoft.AspNetCore.Razor.Language.Syntax;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Extensions;
using Microsoft.CodeAnalysis.Host;
using Microsoft.CodeAnalysis.LanguageServer;
using Microsoft.CodeAnalysis.Options;
using Microsoft.CodeAnalysis.Text;
using Microsoft.NET.Sdk.Razor.SourceGenerators;
using LspDiagnostic = Roslyn.LanguageServer.Protocol.Diagnostic;

namespace Passenger.Roslyn.Extension;

/// <summary>Which hints of a Razor file's C# are about what the person wrote there. Where <c>generated_code = false</c> has
/// analyzers read the C# Razor makes as a person's, the server's Razor places what they say of its own lines (a nullable
/// directive, a suppression) at the nearest markup, and passes on each half's unused usings, one the other half needs among
/// them, as it sifts them only under the id generated code has (#4354). Worked out again from the C# itself, where each
/// hint's own place is known.</summary>
public sealed class RazorFindings : IExtensionWorkspaceMessageHandler<RazorFindingsAsked, RazorFindingsFound>
{
    /// <summary>The server's id for a using nothing uses, in code that is a person's.</summary>
    private const string UnusedUsing = "IDE0005";

    public async Task<RazorFindingsFound> ExecuteAsync(RazorFindingsAsked message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken)
    {
        Solution solution = context.Solution;
        if (SyntaxReads.MarkupAt(solution, message.Path) is not { FilePath: { } file } razor || await CodeOfAsync(razor.Project, file, cancellationToken).ConfigureAwait(false) is not { } code)
        {
            return new RazorFindingsFound(null);
        }
        SourceText markup = await razor.GetTextAsync(cancellationToken).ConfigureAwait(false);
        List<RazorFinding> written = [];
        // Each half's unused usings by where they begin in the Razor file, each of which is in both.
        List<HashSet<int>> unused = [];
        foreach (SourceGeneratedDocument half in await SymbolNames.MadeOfAsync(razor, cancellationToken).ConfigureAwait(false))
        {
            if (code.GetCSharpDocument(SymbolNames.IsDeclarations(half)) is not { IsStubDocument: false } made)
            {
                continue;
            }
            HashSet<int> here = [];
            SourceText text = await half.GetTextAsync(cancellationToken).ConfigureAwait(false);
            foreach (LspDiagnostic found in await FoundAsync(half, message.Codes, cancellationToken).ConfigureAwait(false))
            {
                TextSpan span = ProtocolConversions.RangeToTextSpan(found.Range, text);
                if (span.IsEmpty || found.Code?.Value as string is not { } id)
                {
                    continue;
                }
                // A using ends at the semicolon Razor writes, lines after it, so its first character says whose it is.
                if (WrittenAt(made, id == UnusedUsing ? new TextSpan(span.Start, 1) : span) is not { } at)
                {
                    continue;
                }
                if (id == UnusedUsing)
                {
                    here.Add(at);
                    continue;
                }
                written.Add(new RazorFinding(id, SyntaxReads.PlaceAt(markup, at)));
            }
            unused.Add(here);
        }
        if (message.Codes.Contains(UnusedUsing) && unused.Count > 0)
        {
            RazorSyntaxTree tree = code.GetRequiredTagHelperRewrittenSyntaxTree();
            written.AddRange(unused[0].Where(use => unused.TrueForAll(half => half.Contains(use))
                    && tree.Root.FindToken(use).Parent?.FirstAncestorOrSelf<RazorUsingDirectiveSyntax>() is { } directive && !code.IsDirectiveUsed(directive))
                .Select(use => new RazorFinding(UnusedUsing, SyntaxReads.PlaceAt(markup, use))));
        }
        return new RazorFindingsFound(written);
    }

    /// <summary>Where a span of a half's C# begins in the Razor file, where all of it is the person's own, by what Razor took from
    /// where; null for one it wrote any of.</summary>
    private static int? WrittenAt(RazorCSharpDocument half, TextSpan span)
    {
        foreach (SourceMapping own in half.SourceMappingsSortedByGenerated)
        {
            if (own.GeneratedSpan.AbsoluteIndex <= span.Start && span.End <= own.GeneratedSpan.AbsoluteIndex + own.GeneratedSpan.Length)
            {
                return own.OriginalSpan.AbsoluteIndex + span.Start - own.GeneratedSpan.AbsoluteIndex;
            }
        }
        return null;
    }

    /// <summary>What the server's analyzers say of a half under the ids asked, as its Razor asks them and writes what they say.</summary>
    private static async Task<IReadOnlyList<LspDiagnostic>> FoundAsync(SourceGeneratedDocument half, IReadOnlyList<string> codes, CancellationToken cancel)
    {
        SolutionServices services = half.Project.Solution.Services;
        ImmutableArray<DiagnosticData> found = await services.GetRequiredService<IDiagnosticAnalyzerService>()
            .GetDiagnosticsForSpanAsync(half, range: null, DiagnosticKind.All, cancel).ConfigureAwait(false);
        IGlobalOptionService options = services.ExportProvider.GetExports<IGlobalOptionService>().Single().Value;
        return [.. found.Where(d => !d.IsSuppressed && codes.Contains(d.Id)).SelectMany(d => ProtocolConversions.ConvertDiagnostic(d, supportsVisualStudioExtensions: false, half.Project, options))];
    }

    /// <summary>A Razor file as Razor's generator read it, with the usings its components' tags and attributes need; null where
    /// the project's Razor is not the server's own.</summary>
    private static async Task<RazorCodeDocument?> CodeOfAsync(Project project, string file, CancellationToken cancel) =>
        (await project.GetSourceGeneratorRunResultAsync(cancel).ConfigureAwait(false))?.Results
            .Select(static r => r.HostOutputs is { } outputs && outputs.TryGetValue(nameof(RazorGeneratorResult), out object? made) ? made as RazorGeneratorResult : null)
            .FirstOrDefault(static r => r is not null)?.GetCodeDocument(file);
}
