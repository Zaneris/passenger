using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Passenger.Core;

namespace Passenger.Roslyn.Extension;

/// <summary>What the extension's readers of code (routes, configuration, localization, Aspire's code help, Godot's) read of a
/// call and its text the same way: a place in a document or the Razor file it is made of, whether two paths name one file,
/// the documents a path names, a string constant, a string written as its characters, the name a call is called by, its
/// receiver and the argument it gives a parameter.</summary>
internal static class SyntaxReads
{
    /// <summary>A document's syntax root and semantic model, read together; null where it has either none (no C# document).</summary>
    public static async Task<(SyntaxNode Root, SemanticModel Model)?> BoundAsync(Document document, CancellationToken cancel) =>
        await document.GetSyntaxRootAsync(cancel).ConfigureAwait(false) is { } root && await document.GetSemanticModelAsync(cancel).ConfigureAwait(false) is { } model
            ? (root, model)
            : null;

    /// <summary>The semantic model of a tree of a project's code or a project's it references; null for none.</summary>
    public static SemanticModel? ModelOf(Compilation compilation, SyntaxTree tree) => compilation.ContainsSyntaxTree(tree) ? compilation.GetSemanticModel(tree)
        : compilation.References.OfType<CompilationReference>().Select(static r => r.Compilation).FirstOrDefault(c => c.ContainsSyntaxTree(tree))?.GetSemanticModel(tree);

    /// <summary>An offset in a document as the protocol's line and character.</summary>
    public static Place PlaceAt(SourceText text, int offset) => PlaceOf(text.Lines.GetLinePosition(offset));

    /// <summary>A line and character as the protocol's place.</summary>
    public static Place PlaceOf(LinePosition position) => new(position.Line, position.Character);

    /// <summary>Where a span of a document is in the file asked about: for a Razor file (<paramref name="razor"/>), whose
    /// document is the C# its generator makes, the place in the .razor the code's line directives map it to, null where
    /// they map it to another file or none; else its place in the document's own text.</summary>
    public static (Place At, Place End)? PlacesIn(SyntaxTree tree, SourceText text, TextSpan span, string path, bool razor, CancellationToken cancel)
    {
        if (!razor)
        {
            return (PlaceAt(text, span.Start), PlaceAt(text, span.End));
        }
        FileLinePositionSpan mapped = tree.GetMappedLineSpan(span, cancel);
        return mapped.HasMappedPath && SamePath(mapped.Path, path) ? (PlaceOf(mapped.StartLinePosition), PlaceOf(mapped.EndLinePosition)) : null;
    }

    /// <summary>The file a line directive in a tree maps code to, as a full path: one written relative to the file the
    /// directive is in (WPF's markup compiler's <c>#line 5 "../../../MainWindow.xaml"</c>) from that file's folder.</summary>
    public static string MappedPath(SyntaxTree tree, string mapped) =>
        Path.IsPathRooted(mapped) || !Path.IsPathRooted(tree.FilePath) ? mapped : Path.GetFullPath(Path.Combine(Path.GetDirectoryName(tree.FilePath)!, mapped));

    /// <summary>Whether two paths name one file, compared as <see cref="PathNames"/> compares them, each made canonical when
    /// their names differ.</summary>
    public static bool SamePath(string? left, string? right) => left is not null && right is not null
        && (PathNames.Same(left, right) || PathNames.Same(PathNames.Canonical(left), PathNames.Canonical(right)));

    /// <summary>The documents of every kind a solution holds of a file. The solution finds a path's documents ignoring case,
    /// so one of a name differing only in letter case, another file where its folder tells case apart (a file renamed so,
    /// or its twin), is passed over here.</summary>
    public static ImmutableArray<DocumentId> DocumentIdsOf(Solution solution, string path) =>
        solution.GetDocumentIdsWithFilePath(path).RemoveAll(id => TextDocumentOf(solution, id)?.FilePath is not { } held || !PathNames.Same(held, path));

    /// <summary>A document of any kind by its id: C#, additional or analyzer configuration; null for none.</summary>
    public static TextDocument? TextDocumentOf(Solution solution, DocumentId id) =>
        (TextDocument?)solution.GetDocument(id) ?? solution.GetAdditionalDocument(id) ?? solution.GetAnalyzerConfigDocument(id);

    /// <summary>A markup file (Razor, XAML) by its path, of the first project a solution holds it in; null for none.</summary>
    public static AdditionalDocument? MarkupAt(Solution solution, string path) =>
        DocumentIdsOf(solution, path).Select(solution.GetAdditionalDocument).OfType<AdditionalDocument>().FirstOrDefault();

    /// <summary>The string an expression is, when the compiler knows it as a constant.</summary>
    public static string? Constant(ExpressionSyntax? expression, SemanticModel model, CancellationToken cancel) =>
        expression is not null && model.GetConstantValue(expression, cancel) is { HasValue: true, Value: string value } ? value : null;

    /// <summary>Whether a string literal is written as its characters: a plain one, no escape in it.</summary>
    public static bool Exact(SyntaxToken token) => token.Text.Length == token.ValueText.Length + 2 && token.Text[0] == '"';

    /// <summary>The name a call's expression calls by ("MapGet" of <c>app.MapGet</c>), or null for one named by neither a
    /// member access nor a name.</summary>
    public static string? NameOf(ExpressionSyntax expression) => expression switch
    {
        MemberAccessExpressionSyntax member => member.Name.Identifier.ValueText,
        SimpleNameSyntax simple => simple.Identifier.ValueText,
        _ => null,
    };

    /// <summary>The call a problem is told of, by where it is told: over the call, what it calls or its name.</summary>
    public static InvocationExpressionSyntax? CallAt(SyntaxNode root, TextSpan told) => root.FindNode(told, getInnermostNodeForTie: true).AncestorsAndSelf()
        .OfType<InvocationExpressionSyntax>().FirstOrDefault(c => c.Span == told || c.Expression.Span == told || CalledName(c)?.Span == told);

    /// <summary>The name a call calls by, as <see cref="NameOf"/> reads it or after a <c>?.</c>; null for one named by none
    /// (a delegate's result called): what a reader checks before binding the call, as a method bound is called by its name.</summary>
    public static string? CalledBy(InvocationExpressionSyntax call) => CalledName(call)?.Identifier.ValueText;

    /// <summary>The name node a call calls by (<see cref="CalledBy"/>'s), after its dot or its <c>?.</c>, or the name itself.</summary>
    public static SimpleNameSyntax? CalledName(InvocationExpressionSyntax call) => call.Expression switch
    {
        MemberAccessExpressionSyntax member => member.Name,
        MemberBindingExpressionSyntax binding => binding.Name,
        SimpleNameSyntax simple => simple,
        _ => null,
    };

    /// <summary>What a method is called on: the expression before its dot, or an extension method's first argument when it
    /// is called as a static method; null for a static method's type.</summary>
    public static ExpressionSyntax? Receiver(InvocationExpressionSyntax call, IMethodSymbol method)
    {
        if (call.Expression is MemberAccessExpressionSyntax member && (method.MethodKind == MethodKind.ReducedExtension || !method.IsStatic))
        {
            return member.Expression;
        }
        return method.IsExtensionMethod && call.ArgumentList.Arguments.FirstOrDefault() is { } first ? first.Expression : null;
    }

    /// <summary>The expression a call gives a parameter of the method's own, by its name or its place; never an extension's
    /// receiver (<see cref="Receiver"/>), which a call of it as a static method gives first.</summary>
    public static ExpressionSyntax? Argument(InvocationExpressionSyntax call, IMethodSymbol method, string parameter)
    {
        SeparatedSyntaxList<ArgumentSyntax> arguments = call.ArgumentList.Arguments;
        if (arguments.FirstOrDefault(a => a.NameColon?.Name.Identifier.ValueText == parameter) is { } named)
        {
            return named.Expression;
        }
        // A reduced extension's parameters leave out its receiver, as its arguments do; one called as a static method has both.
        int index = method.Parameters.FirstOrDefault(p => p.Name == parameter)?.Ordinal ?? -1;
        bool receiver = index == 0 && method.IsExtensionMethod && method.MethodKind != MethodKind.ReducedExtension;
        return index >= 0 && !receiver && index < arguments.Count && arguments[index].NameColon is null ? arguments[index].Expression : null;
    }
}
