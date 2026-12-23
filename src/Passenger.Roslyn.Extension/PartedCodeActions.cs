using System.Collections.Immutable;
using System.Composition;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CodeFixesAndRefactorings;
using Microsoft.CodeAnalysis.CodeRefactorings;
using Microsoft.CodeAnalysis.LanguageServer;
using Microsoft.CodeAnalysis.LanguageServer.Handler;
using Microsoft.CodeAnalysis.LanguageServer.Handler.CodeActions;
using Microsoft.CodeAnalysis.Suggestions;
using Microsoft.CodeAnalysis.Text;
using Roslyn.LanguageServer.Protocol;
using LspCodeAction = Roslyn.LanguageServer.Protocol.CodeAction;
using LspCodeActionContext = Roslyn.LanguageServer.Protocol.CodeActionContext;
using LspRange = Roslyn.LanguageServer.Protocol.Range;
using RoslynCodeAction = Microsoft.CodeAnalysis.CodeActions.CodeAction;

namespace Passenger.Roslyn.Extension;

/// <summary>A document's fixes and refactorings in the parts their list is asked in (<see cref="CodeActionParts"/>), each
/// found as the server's own handler finds its one list, by the request priorities Roslyn sorts its providers and
/// analyzers into: the first part High's, which runs the compiler alone; the next Default's, the analyzers that read only
/// the code asked about, which waits for every analyzer of the project to start; the last Low's, the analyzers that begin
/// at a symbol or read a file's whole semantic model, which must first compile every file a type is declared in, and
/// Lowest's, the suppressions, which run every analyzer. A part is found the same way each time it is asked for with the
/// count of the actions before it, so an action is resolved in the part that listed it.</summary>
internal static class PartedCodeActions
{
    /// <summary>The request priorities whose fixes and refactorings a part lists.</summary>
    private static CodeActionRequestPriority[] PrioritiesOf(int part) => part switch
    {
        CodeActionParts.First => [CodeActionRequestPriority.High],
        CodeActionParts.Next => [CodeActionRequestPriority.Default],
        _ => [CodeActionRequestPriority.Low, CodeActionRequestPriority.Lowest],
    };

    /// <summary>The sets of actions of one part over a selection of a document, ordered as the server orders its list, a
    /// nested action's choices listed in place of it as in a list that already holds <paramref name="before"/> actions;
    /// those of the part that binds nothing found again over the document itself where they are <paramref name="resolved"/>.</summary>
    public static async Task<ImmutableArray<SuggestedActionSet>> SetsAsync(TextDocument document, ICodeFixService fixes, ICodeRefactoringService refactorings,
        LspRange selection, int part, int before, CancellationToken cancel, bool resolved = false)
    {
        SourceText text = await document.GetValueTextAsync(cancel).ConfigureAwait(false);
        TextSpan span = ProtocolConversions.RangeToTextSpan(selection, text);
        ImmutableArray<SuggestedActionSet>.Builder fixing = ImmutableArray.CreateBuilder<SuggestedActionSet>();
        ImmutableArray<SuggestedActionSet>.Builder refactoring = ImmutableArray.CreateBuilder<SuggestedActionSet>();
        if (part == CodeActionParts.Unbound)
        {
            ImmutableArray<CodeRefactoring> found = await UnboundRefactorings.OfAsync(document, refactorings, span, resolved, cancel).ConfigureAwait(false);
            foreach (CodeRefactoring each in UnifiedSuggestedActionsSource.FilterOnAnyThread(found, span, filterOutsideSelection: false))
            {
                refactoring.Add(await UnifiedSuggestedActionsSource.OrganizeRefactoringsAsync(document, span, each, cancel).ConfigureAwait(false));
            }
            return UnifiedSuggestedActionsSource.FilterAndOrderActionSets([], refactoring.ToImmutable(), span, before);
        }
        foreach (CodeActionRequestPriority priority in PrioritiesOf(part))
        {
            fixing.AddRange(await UnifiedSuggestedActionsSource.GetFilterAndOrderCodeFixesAsync(fixes, document, span, priority, cancel).ConfigureAwait(false));
            refactoring.AddRange(await UnifiedSuggestedActionsSource.GetFilterAndOrderCodeRefactoringsAsync(refactorings, document, span, priority,
                filterOutsideSelection: false, cancel).ConfigureAwait(false));
        }
        return UnifiedSuggestedActionsSource.FilterAndOrderActionSets(fixing.ToImmutable(), refactoring.ToImmutable(), span, before);
    }

    /// <summary>A part's actions as the protocol's, each made as the server's own handler makes it for a client without
    /// Visual Studio's extensions.</summary>
    public static async Task<LspCodeAction[]> ListedAsync(PartedCodeActionParams request, TextDocument document, ICodeFixService fixes,
        ICodeRefactoringService refactorings, CancellationToken cancel)
    {
        CodeActionParams asked = new() { TextDocument = request.TextDocument, Range = request.Range, Context = request.Context };
        List<LspCodeAction> listed = [];
        foreach (SuggestedActionSet set in await SetsAsync(document, fixes, refactorings, request.Range, request.Part, request.Before, cancel).ConfigureAwait(false))
        {
            foreach (SuggestedAction action in set.Actions.Where(a => !CodeActionHelpers.IsCodeActionNotSupportedByLSP(a)))
            {
                listed.AddRange(CodeActionHelpers.GenerateCodeActions(asked, action, CodeActionHelpers.GetCodeActionKindFromSuggestedActionCategoryName(set.CategoryName!, action)));
            }
        }
        return [.. listed];
    }

    /// <summary>The action a resolve names by its path of titles, found again among its part's, a fix-all's for the scope
    /// chosen (<paramref name="scope"/>), and its edits.</summary>
    public static async Task<WorkspaceEdit> EditsAsync(RequestContext context, TextDocument document, ICodeFixService fixes, ICodeRefactoringService refactorings,
        PartedCodeAction resolving, string? scope, CancellationToken cancel)
    {
        CodeActionResolveData data = Data(resolving.Data);
        ImmutableArray<RoslynCodeAction>.Builder actions = ImmutableArray.CreateBuilder<RoslynCodeAction>();
        foreach (SuggestedActionSet set in await SetsAsync(document, fixes, refactorings, data.Range, resolving.Part, resolving.Before, cancel, resolved: true).ConfigureAwait(false))
        {
            foreach (SuggestedAction action in set.Actions.Where(a => !CodeActionHelpers.IsCodeActionNotSupportedByLSP(a)))
            {
                actions.Add(CodeActionHelpers.GetNestedActionsFromActionSet(action, scope));
                if (scope is not null && action.Flavors is { } flavors)
                {
                    IRefactorOrFixAllState state = flavors.Actions.First(a => a.RefactorOrFixAllState?.Scope.ToString() == scope).RefactorOrFixAllState!;
                    actions.Add(new RefactorOrFixAllCodeAction(state, showPreviewChangesDialog: false, action.CodeAction.Title));
                }
            }
        }
        RoslynCodeAction chosen = CodeActionHelpers.GetCodeActionToResolve(data.CodeActionPath, actions.ToImmutable(), isFixAllAction: scope is not null);
        ImmutableArray<CodeActionOperation> operations = await chosen.GetOperationsAsync(document.Project.Solution, CodeAnalysisProgress.None, cancel).ConfigureAwait(false);
        return await CodeActionResolveHelper.GetCodeActionResolveEditsAsync(context, data, operations, cancel).ConfigureAwait(false);
    }

    /// <summary>What an action carries to be resolved by, as the server's own handlers read it.</summary>
    public static CodeActionResolveData Data(object? resolving) =>
        (resolving is JsonElement data ? data.Deserialize<CodeActionResolveData>(ProtocolConversions.LspJsonSerializerOptions) : resolving as CodeActionResolveData)
        ?? throw new InvalidOperationException("A code action to resolve carries no data");
}

/// <summary><see cref="ExtensionMethods.CodeAction"/>: textDocument/codeAction for one part of the list
/// (<see cref="PartedCodeActions"/>).</summary>
[ExportCSharpVisualBasicStatelessLspService(typeof(PartedCodeActionsHandler)), Shared]
[Method(ExtensionMethods.CodeAction)]
[method: ImportingConstructor]
internal sealed class PartedCodeActionsHandler(ICodeFixService fixes, ICodeRefactoringService refactorings)
    : ILspServiceDocumentRequestHandler<PartedCodeActionParams, LspCodeAction[]>
{
    public bool MutatesSolutionState => false;

    public bool RequiresLSPSolution => true;

    public TextDocumentIdentifier GetTextDocumentIdentifier(PartedCodeActionParams request) => request.TextDocument;

    public async Task<LspCodeAction[]> HandleRequestAsync(PartedCodeActionParams request, RequestContext context, CancellationToken cancellationToken)
    {
        // The parts a list opens on are a person's to wait for: what reads whole projects gives way to them.
        using IDisposable? asked = request.Part == CodeActionParts.Last ? null : AskedFirst.Asking();
        TextDocument document = await context.GetRequiredTextDocumentAsync(cancellationToken).ConfigureAwait(false);
        LspCodeAction[] listed = await PartedCodeActions.ListedAsync(request, document, fixes, refactorings, cancellationToken).ConfigureAwait(false);
        AskedFirst.Answered(document.Project);
        return listed;
    }
}

/// <summary><see cref="ExtensionMethods.UnboundCodeAction"/>: the part of a list that binds nothing
/// (<see cref="UnboundRefactorings"/>), found only where the project's compilation has yet to stand, so a list asked for as
/// a load ends opens on it while the parts that need the compilation are worked out.</summary>
[ExportCSharpVisualBasicStatelessLspService(typeof(UnboundCodeActionsHandler)), Shared]
[Method(ExtensionMethods.UnboundCodeAction)]
[method: ImportingConstructor]
internal sealed class UnboundCodeActionsHandler(ICodeFixService fixes, ICodeRefactoringService refactorings)
    : ILspServiceDocumentRequestHandler<PartedCodeActionParams, UnboundCodeActions>
{
    public bool MutatesSolutionState => false;

    public bool RequiresLSPSolution => true;

    public TextDocumentIdentifier GetTextDocumentIdentifier(PartedCodeActionParams request) => request.TextDocument;

    public async Task<UnboundCodeActions> HandleRequestAsync(PartedCodeActionParams request, RequestContext context, CancellationToken cancellationToken)
    {
        TextDocument document = await context.GetRequiredTextDocumentAsync(cancellationToken).ConfigureAwait(false);
        // Once a project has compiled, a later compilation is the earlier carried through an edit: its list waits for it.
        if (!request.Uncompiled && AskedFirst.Stands(document.Project))
        {
            return new UnboundCodeActions { Compiled = true };
        }
        // The first rows a list may show as a load ends are a person's to wait for: what reads whole projects gives way to them.
        using IDisposable asked = AskedFirst.Asking();
        request.Part = CodeActionParts.Unbound;
        UnboundRefactorings.Know(request.Binding);
        LspCodeAction[] listed = await PartedCodeActions.ListedAsync(request, document, fixes, refactorings, cancellationToken).ConfigureAwait(false);
        return new UnboundCodeActions { Actions = listed, Project = document.Project.FilePath, Binding = UnboundRefactorings.Bound };
    }
}

/// <summary><see cref="ExtensionMethods.UnboundCodeAction"/>'s answer.</summary>
internal sealed class UnboundCodeActions
{
    [JsonPropertyName(CodeActionParts.Compiled)]
    public bool Compiled { get; set; }

    [JsonPropertyName(CodeActionParts.Actions)]
    public LspCodeAction[] Actions { get; set; } = [];

    [JsonPropertyName(CodeActionParts.Project)]
    public string? Project { get; set; }

    [JsonPropertyName(CodeActionParts.Binding)]
    public string[] Binding { get; set; } = [];
}

/// <summary><see cref="ExtensionMethods.CodeActionResolve"/>: codeAction/resolve, the action found again in its part alone,
/// where the server's own handler lists every part again to find it. One that offers choices is answered as it came.</summary>
[ExportCSharpVisualBasicStatelessLspService(typeof(PartedCodeActionResolveHandler)), Shared]
[Method(ExtensionMethods.CodeActionResolve)]
[method: ImportingConstructor]
internal sealed class PartedCodeActionResolveHandler(ICodeFixService fixes, ICodeRefactoringService refactorings)
    : ILspServiceDocumentRequestHandler<PartedCodeAction, LspCodeAction>
{
    public bool MutatesSolutionState => false;

    public bool RequiresLSPSolution => true;

    public TextDocumentIdentifier GetTextDocumentIdentifier(PartedCodeAction request) => PartedCodeActions.Data(request.Data).TextDocument;

    public async Task<LspCodeAction> HandleRequestAsync(PartedCodeAction request, RequestContext context, CancellationToken cancellationToken)
    {
        if (PartedCodeActions.Data(request.Data) is { FixAllFlavors: not null } or { NestedCodeActions.Length: > 0 })
        {
            return request;
        }
        request.Edit = await PartedCodeActions.EditsAsync(context, await context.GetRequiredTextDocumentAsync(cancellationToken).ConfigureAwait(false), fixes,
            refactorings, request, scope: null, cancellationToken).ConfigureAwait(false);
        return request;
    }
}

/// <summary><see cref="ExtensionMethods.CodeActionResolveFixAll"/>: codeAction/resolveFixAll, the fix-all found again in its
/// part alone, for the scope chosen.</summary>
[ExportCSharpVisualBasicStatelessLspService(typeof(PartedFixAllResolveHandler)), Shared]
[Method(ExtensionMethods.CodeActionResolveFixAll)]
[method: ImportingConstructor]
internal sealed class PartedFixAllResolveHandler(ICodeFixService fixes, ICodeRefactoringService refactorings)
    : ILspServiceDocumentRequestHandler<PartedFixAll, LspCodeAction>
{
    public bool MutatesSolutionState => false;

    public bool RequiresLSPSolution => true;

    public TextDocumentIdentifier GetTextDocumentIdentifier(PartedFixAll request) => PartedCodeActions.Data(request.Data).TextDocument;

    public async Task<LspCodeAction> HandleRequestAsync(PartedFixAll request, RequestContext context, CancellationToken cancellationToken)
    {
        request.Edit = await PartedCodeActions.EditsAsync(context, await context.GetRequiredDocumentAsync(cancellationToken).ConfigureAwait(false), fixes,
            refactorings, request, request.Scope, cancellationToken).ConfigureAwait(false);
        return request;
    }
}

/// <summary>textDocument/codeAction's parameters, the part of the list asked for and how many actions the parts before it
/// listed (<see cref="CodeActionParts"/>).</summary>
internal sealed class PartedCodeActionParams
{
    [JsonPropertyName("textDocument")]
    [JsonRequired]
    public TextDocumentIdentifier TextDocument { get; set; } = null!;

    [JsonPropertyName("range")]
    [JsonRequired]
    public LspRange Range { get; set; } = null!;

    [JsonPropertyName("context")]
    [JsonRequired]
    public LspCodeActionContext Context { get; set; } = null!;

    [JsonPropertyName(CodeActionParts.Member)]
    public int Part { get; set; }

    [JsonPropertyName(CodeActionParts.Before)]
    public int Before { get; set; }

    [JsonPropertyName(CodeActionParts.Uncompiled)]
    public bool Uncompiled { get; set; }

    [JsonPropertyName(CodeActionParts.Binding)]
    public string[] Binding { get; set; } = [];
}

/// <summary>A code action to resolve, the part of the list it came in and how many actions the parts before it listed
/// (<see cref="CodeActionParts"/>), by which it is found again as it was listed.</summary>
internal class PartedCodeAction : LspCodeAction
{
    [JsonPropertyName(CodeActionParts.Member)]
    public int Part { get; set; }

    [JsonPropertyName(CodeActionParts.Before)]
    public int Before { get; set; }
}

/// <summary>A fix-all to resolve for a scope, and the part of the list it came in.</summary>
internal sealed class PartedFixAll : PartedCodeAction
{
    [JsonPropertyName("scope")]
    public string Scope { get; set; } = string.Empty;
}
