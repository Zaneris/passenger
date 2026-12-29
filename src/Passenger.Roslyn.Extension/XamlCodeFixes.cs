using System.Collections.Immutable;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.Extensions;
using Microsoft.CodeAnalysis.Text;
using Microsoft.CodeAnalysis.Suggestions;
using RoslynCodeAction = Microsoft.CodeAnalysis.CodeActions.CodeAction;

namespace Passenger.Roslyn.Extension;

/// <summary>The fixes C# has for the problems on the line of a place in code that stands within markup, each with all it changes: in the
/// markup, in the solution's own files, and the namespaces it uses, which the markup imports in a way of its own. One that would write
/// where the markup has no place for it isn't among them.</summary>
public sealed partial class XamlCodeFixes : IExtensionWorkspaceMessageHandler<XamlCodeAsked, XamlCodeFixesFound>
{
    /// <summary>The most problems of a line whose fixes are looked for, nearest first.</summary>
    private const int MostProblems = 3;

    public async Task<XamlCodeFixesFound> ExecuteAsync(XamlCodeAsked message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken)
    {
        if (await XamlCodeDocument.MakeAsync(context.Solution, message.Path, message.Code, cancellationToken).ConfigureAwait(false) is not { } made
            || await made.Document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false) is not { } model
            || context.Solution.Services.ExportProvider.GetExports<ICodeFixService>().FirstOrDefault()?.Value is not { } service)
        {
            return new XamlCodeFixesFound([]);
        }
        SourceText written = SourceText.From(message.Text);
        int line = written.Lines.IndexOf(Math.Clamp(message.At, 0, written.Length));
        IEnumerable<TextSpan> problems = model.GetDiagnostics(cancellationToken: cancellationToken).Where(static d => d.Severity is DiagnosticSeverity.Error or DiagnosticSeverity.Warning && !d.IsSuppressed)
            .Select(d => (d.Location.SourceSpan, At: made.WrittenAt(d.Location.SourceSpan.Start))).Where(d => d.At is { } at && at <= written.Length && written.Lines.IndexOf(at) == line)
            .OrderBy(d => Math.Abs(d.At!.Value - message.At)).Select(static d => d.SourceSpan).Distinct().Take(MostProblems);
        List<XamlCodeFix> fixes = [];
        foreach (TextSpan problem in problems.ToArray())
        {
            foreach (CodeActionRequestPriority priority in (CodeActionRequestPriority[])[CodeActionRequestPriority.High, CodeActionRequestPriority.Default])
            {
                ImmutableArray<SuggestedActionSet> sets = await UnifiedSuggestedActionsSource.GetFilterAndOrderCodeFixesAsync(service, made.Document, problem, priority, cancellationToken).ConfigureAwait(false);
                foreach (RoslynCodeAction action in sets.SelectMany(static s => s.Actions).SelectMany(static a => Leaves(a.CodeAction)))
                {
                    if (fixes.All(f => f.Title != action.Title) && await FixAsync(made, action, cancellationToken).ConfigureAwait(false) is { } fix)
                    {
                        fixes.Add(fix);
                    }
                }
            }
        }
        return new XamlCodeFixesFound(fixes);
    }

    private static IEnumerable<RoslynCodeAction> Leaves(RoslynCodeAction action) => action.NestedActions.IsDefaultOrEmpty ? [action] : action.NestedActions.SelectMany(Leaves);

    /// <summary>A fix with all it changes; null for one that changes nothing, or what the markup has no place for.</summary>
    private static async Task<XamlCodeFix?> FixAsync(XamlCodeDocument made, RoslynCodeAction action, CancellationToken cancel)
    {
        Solution before = made.Document.Project.Solution;
        ImmutableArray<CodeActionOperation> operations = await action.GetOperationsAsync(before, CodeAnalysisProgress.None, cancel).ConfigureAwait(false);
        if (operations.OfType<ApplyChangesOperation>().FirstOrDefault()?.ChangedSolution is not { } after || after.GetDocument(made.Document.Id) is not { } changed)
        {
            return null;
        }
        List<XamlCodeEdit> edits = [];
        List<string> namespaces = [];
        foreach (TextChange change in await changed.GetTextChangesAsync(made.Document, cancel).ConfigureAwait(false))
        {
            string text = change.NewText ?? string.Empty;
            if (made.WrittenAt(change.Span.Start) is int start && made.WrittenAt(change.Span.End) is int end && !text.Contains('\n'))
            {
                edits.Add(new XamlCodeEdit(start, end, text));
            }
            else if (change.Span.Length == 0 && Using.Match(text.Trim()) is { Success: true } added)
            {
                namespaces.Add(added.Groups["name"].Value);
            }
            else
            {
                return null;
            }
        }
        IReadOnlyList<FileChange> files = [.. (await Changes.BetweenAsync(before, after, cancel).ConfigureAwait(false)).Changes.Where(c => !made.Copied.Contains(c.Path))];
        // A file it would make has no place asked for here.
        return edits.Count + namespaces.Count + files.Count == 0 || files.Any(static f => f.Created) ? null : new XamlCodeFix(action.Title, edits, files, namespaces);
    }

    [GeneratedRegex(@"^using\s+(?<name>[\w.]+)\s*;$", RegexOptions.CultureInvariant)]
    private static partial Regex Using { get; }
}
