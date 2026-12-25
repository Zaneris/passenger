using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Extensions;
using Microsoft.CodeAnalysis.Formatting;
using Microsoft.CodeAnalysis.Text;
using Passenger.Core;
using static Passenger.Roslyn.Extension.SyntaxReads;

namespace Passenger.Roslyn.Extension;

/// <summary>A component's <c>@code</c> block taken to its code-behind (<see cref="CodeBehinds.OutAsync"/>).</summary>
public sealed class CodeToBehind : IExtensionWorkspaceMessageHandler<CodeToBehindAsked, CodeMoved>
{
    public Task<CodeMoved> ExecuteAsync(CodeToBehindAsked message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken) =>
        CodeBehinds.OutAsync(context.Solution, message, cancellationToken);
}

/// <summary>A component's code-behind taken into its <c>@code</c> block (<see cref="CodeBehinds.IntoAsync"/>).</summary>
public sealed class BehindToCode : IExtensionWorkspaceMessageHandler<BehindToCodeAsked, CodeMoved>
{
    public Task<CodeMoved> ExecuteAsync(BehindToCodeAsked message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken) =>
        CodeBehinds.IntoAsync(context.Solution, message.Path, message.Indent, cancellationToken);
}

/// <summary>A Razor component's members between its <c>@code</c> block and the C# file beside it, each way.</summary>
internal static partial class CodeBehinds
{
    /// <summary>The members Razor's server takes out of a component, as the file it would make of them has them, put in the
    /// code-behind that is there: each after the last of its kind, the usings they need with them. With none there, the file
    /// is made, less the usings nothing in it needs.</summary>
    public static async Task<CodeMoved> OutAsync(Solution solution, CodeToBehindAsked asked, CancellationToken cancel)
    {
        string path = asked.Razor + ".cs";
        if (MarkupAt(solution, asked.Razor) is not { } razor
            || (CSharpSyntaxTree.ParseText(asked.Code, (CSharpParseOptions?)razor.Project.ParseOptions, cancellationToken: cancel).GetRoot(cancel) as CompilationUnitSyntax) is not { } made
            || made.DescendantNodes().OfType<ClassDeclarationSyntax>().FirstOrDefault() is not { } from)
        {
            return CodeMoved.Refused(Wordings.NoTypeToMove);
        }
        SyntaxAnnotation moved = new();
        SyntaxAnnotation given = new();
        string text = WithoutBlock((await razor.GetTextAsync(cancel).ConfigureAwait(false)).ToString(), asked.Markup);
        Solution after = solution.WithAdditionalDocumentText(razor.Id, SourceText.From(text));
        Document document;
        ClassDeclarationSyntax? part = null;
        if (DocumentIdsOf(solution, path).Select(solution.GetDocument).FirstOrDefault(static d => d is not null) is { } there)
        {
            CompilationUnitSyntax root = (CompilationUnitSyntax)(await there.GetSyntaxRootAsync(cancel).ConfigureAwait(false))!;
            if (root.DescendantNodes().OfType<ClassDeclarationSyntax>().FirstOrDefault(c => c.Identifier.ValueText == from.Identifier.ValueText && c.Modifiers.Any(SyntaxKind.PartialKeyword)) is not { } into)
            {
                return CodeMoved.Refused(Wordings.CodeBehindWithoutPart(from.Identifier.ValueText, Path.GetFileName(path)));
            }
            part = into;
            root = root.ReplaceNode(into, MemberBlocks.With(into, from, moved));
            root = WithUsings(root, made.Usings, given);
            document = after.GetDocument(there.Id)!.WithSyntaxRoot(root);
        }
        else if (File.Exists(path))
        {
            return CodeMoved.Refused(Wordings.FileExists(from.Identifier.ValueText, Path.GetFileName(path)));
        }
        else
        {
            CompilationUnitSyntax root = made.ReplaceNodes(from.Members, (_, member) => member.WithAdditionalAnnotations(moved, Formatter.Annotation));
            root = root.ReplaceNodes(root.Usings, (_, each) => each.WithAdditionalAnnotations(given));
            document = after.GetProject(razor.Project.Id)!.AddDocument(Path.GetFileName(path), root, razor.Folders, path);
        }
        document = await WithoutUnneededAsync(document, given, cancel).ConfigureAwait(false);
        document = await Formatter.FormatAsync(document, Formatter.Annotation, cancellationToken: cancel).ConfigureAwait(false);
        document = await Changes.EndingInLineBreakAsync(document, cancel).ConfigureAwait(false);
        SyntaxNode now = (await document.GetSyntaxRootAsync(cancel).ConfigureAwait(false))!;
        ClassDeclarationSyntax none = SyntaxFactory.ClassDeclaration(from.Identifier);
        if (!now.DescendantNodes().OfType<ClassDeclarationSyntax>().Any(c => c.Identifier.ValueText == from.Identifier.ValueText && MemberBlocks.Holds(c, part ?? none, from)))
        {
            return CodeMoved.Refused(Wordings.CodeNotMovedWhole(Path.GetFileName(asked.Razor)));
        }
        SyntaxNode? first = now.GetAnnotatedNodes(moved).MinBy(static n => n.SpanStart);
        Place at = first is null ? new Place(0, 0) : PlaceAt(await document.GetTextAsync(cancel).ConfigureAwait(false), NameOf(first).SpanStart);
        return new CodeMoved(await Changes.BetweenAsync(solution, document.Project.Solution, cancel).ConfigureAwait(false), path, at);
    }

    /// <summary>The text of a Razor file once a block is out of it, the blank lines around the block made one, or none at the
    /// file's end.</summary>
    private static string WithoutBlock(string before, string after)
    {
        string eol = before.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        int at = 0;
        while (at < after.Length && at < before.Length && before[at] == after[at])
        {
            at++;
        }
        string above = after[..at].TrimEnd();
        string below = LeadingBlankLines().Replace(after[at..], string.Empty);
        return below.Trim().Length == 0 ? above.Length == 0 ? string.Empty : above + eol : above.Length == 0 ? below : above + eol + eol + below;
    }

    private static SyntaxToken NameOf(SyntaxNode member) => member switch
    {
        BaseFieldDeclarationSyntax field => field.Declaration.Variables[0].Identifier,
        PropertyDeclarationSyntax property => property.Identifier,
        EventDeclarationSyntax raised => raised.Identifier,
        MethodDeclarationSyntax method => method.Identifier,
        BaseTypeDeclarationSyntax type => type.Identifier,
        _ => member.GetFirstToken(),
    };

    /// <summary>A file with the usings it lacks of some given, each where its name comes among its own.</summary>
    private static CompilationUnitSyntax WithUsings(CompilationUnitSyntax root, SyntaxList<UsingDirectiveSyntax> usings, SyntaxAnnotation given)
    {
        HashSet<string> own = new(root.DescendantNodes().OfType<UsingDirectiveSyntax>().Select(Written), StringComparer.Ordinal);
        List<UsingDirectiveSyntax> all = [.. root.Usings];
        foreach (UsingDirectiveSyntax each in usings.Where(u => own.Add(Written(u))))
        {
            int at = all.FindIndex(u => Order(u).CompareTo(Order(each)) > 0);
            all.Insert(at < 0 ? all.Count : at, each.WithLeadingTrivia().WithTrailingTrivia(SyntaxFactory.EndOfLine("\n")).WithAdditionalAnnotations(given));
        }
        CompilationUnitSyntax with = root.WithUsings(SyntaxFactory.List(all));
        return root.Usings.Count == 0 && all.Count > 0 && with.Members.FirstOrDefault() is { } top
            ? with.ReplaceNode(top, MemberBlocks.Spaced(Changes.WithoutLeadingBlankLines(top))) : with;

        static string Written(UsingDirectiveSyntax each) => each.WithoutTrivia().NormalizeWhitespace().ToString();
        static (bool, bool, string) Order(UsingDirectiveSyntax each) => (each.Alias is not null,
            !(each.Name?.ToString() is { } name && (name == "System" || name.StartsWith("System.", StringComparison.Ordinal))), Written(each).TrimEnd(';'));
    }

    /// <summary>A file less those of the usings given it that its code does not need, or that a global one gives.</summary>
    private static async Task<Document> WithoutUnneededAsync(Document document, SyntaxAnnotation given, CancellationToken cancel)
    {
        SyntaxNode root = (await document.GetSyntaxRootAsync(cancel).ConfigureAwait(false))!;
        HashSet<TextSpan> unneeded = await UnneededAsync(document, cancel).ConfigureAwait(false);
        List<UsingDirectiveSyntax> vain = [.. root.GetAnnotatedNodes(given).OfType<UsingDirectiveSyntax>().Where(u => unneeded.Contains(u.Span))];
        SyntaxNode less = root.RemoveNodes(vain, SyntaxRemoveOptions.KeepNoTrivia)!;
        if (less is CompilationUnitSyntax { Usings.Count: 0 } unit && vain.Count > 0 && unit.Members.FirstOrDefault() is { } top)
        {
            less = unit.ReplaceNode(top, Changes.WithoutLeadingBlankLines(top));
        }
        return document.WithSyntaxRoot(less);
    }

    private static async Task<HashSet<TextSpan>> UnneededAsync(Document document, CancellationToken cancel) =>
        [.. (await document.GetSemanticModelAsync(cancel).ConfigureAwait(false))!.GetDiagnostics(cancellationToken: cancel)
            .Where(static d => d.Id is "CS8019" or "CS0105" or "CS8933").Select(static d => d.Location.SourceSpan)];

    /// <summary>A component's code-behind put in its <c>@code</c> block, one made where it has none: its members as written, the
    /// usings the markup lacks, its base, interfaces and attributes as directives. Refused where the class has what Razor
    /// has no directive for, or the file holds more than it.</summary>
    public static async Task<CodeMoved> IntoAsync(Solution solution, string path, IndentedBy indent, CancellationToken cancel)
    {
        if (DocumentIdsOf(solution, path).Select(solution.GetDocument).FirstOrDefault(static d => d is not null) is not { } document
            || MarkupAt(solution, path[..^".cs".Length]) is not { } razor
            || await BoundAsync(document, cancel).ConfigureAwait(false) is not ({ } root, { } model)
            || root.DescendantNodes(static n => n is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax).OfType<MemberDeclarationSyntax>().Where(static m => m is not BaseNamespaceDeclarationSyntax).ToList()
                is not [ClassDeclarationSyntax type])
        {
            return CodeMoved.Refused(Wordings.CodeBehindStays(Path.GetFileName(path)));
        }
        if (HoldsMore(root, type))
        {
            return CodeMoved.Refused(Wordings.CodeBehindStays(Path.GetFileName(path)));
        }
        SourceText markup = await razor.GetTextAsync(cancel).ConfigureAwait(false);
        string eol = TypeMoves.LineBreakOf(markup);
        List<string> directives = [.. await UsingsLackedAsync(document, root, razor, cancel).ConfigureAwait(false)];
        foreach (BaseTypeSyntax given in type.BaseList?.Types ?? default)
        {
            ITypeSymbol? held = model.GetTypeInfo(given.Type, cancel).Type;
            if (held?.ToDisplayString() != "Microsoft.AspNetCore.Components.ComponentBase")
            {
                directives.Add($"@{(held?.TypeKind == TypeKind.Interface ? "implements" : "inherits")} {Written(given.Type)}");
            }
        }
        directives.AddRange(type.AttributeLists.Select(static a => $"@attribute {Written(a)}"));
        HashSet<string> written = new(markup.Lines.Select(static l => l.ToString().Trim()), StringComparer.Ordinal);
        directives.RemoveAll(written.Contains);

        if (MemberBlocks.Into(markup.ToString(), type, eol, indent) is not ({ } text, int start))
        {
            return CodeMoved.Refused(Wordings.CodeBehindStays(Path.GetFileName(path)));
        }
        if (directives.Count > 0)
        {
            (int at, string lines) = TypeMoves.AtTop(SourceText.From(text), string.Join(eol, directives));
            text = text.Insert(at, lines);
            start += at <= start ? lines.Length : 0;
        }
        SourceText now = SourceText.From(text);
        Solution after = solution.WithAdditionalDocumentText(razor.Id, now);
        return new CodeMoved(await Changes.BetweenAsync(solution, after, cancel).ConfigureAwait(false), razor.FilePath!, PlaceAt(now, Math.Min(start, now.Length)));
    }

    /// <summary>Whether a code-behind has what no directive of Razor's says, or what other files take from it, which would go with
    /// it: a constructor, a modifier, a constraint, an attribute of the assembly, a global using.</summary>
    private static bool HoldsMore(SyntaxNode root, ClassDeclarationSyntax type) => type.ParameterList is not null || type.ConstraintClauses.Count > 0
        || type.TypeParameterList?.Parameters.Any(static p => p.AttributeLists.Count > 0) == true
        || type.Members.Any(static m => m is ConstructorDeclarationSyntax or DestructorDeclarationSyntax)
        || type.Modifiers.Any(static m => !m.IsKind(SyntaxKind.PartialKeyword) && !m.IsKind(SyntaxKind.PublicKeyword))
        || type.AttributeLists.Any(static a => a.Target is not null || Written(a) is null)
        || type.BaseList?.Types.Any(static t => t is not SimpleBaseTypeSyntax || Written(t.Type) is null) == true
        || root is CompilationUnitSyntax { AttributeLists.Count: > 0 } or CompilationUnitSyntax { Externs.Count: > 0 }
        || root.DescendantNodes().OfType<UsingDirectiveSyntax>().Any(static u => u.GlobalKeyword.IsKind(SyntaxKind.GlobalKeyword));

    /// <summary>A node as one line, as a directive takes it; null for one that can't be.</summary>
    private static string? Written(SyntaxNode node) => node.NormalizeWhitespace().ToString() is var line && line.AsSpan().ContainsAny('\r', '\n') ? null : line;

    /// <summary>The usings a code-behind's code needs that its component's markup has none of.</summary>
    private static async Task<IEnumerable<string>> UsingsLackedAsync(Document document, SyntaxNode root, AdditionalDocument razor, CancellationToken cancel)
    {
        // Code a directive leaves out may need a using nothing else does.
        HashSet<TextSpan> unneeded = root.DescendantTrivia().Any(static t => t.IsKind(SyntaxKind.DisabledTextTrivia)) ? [] : await UnneededAsync(document, cancel).ConfigureAwait(false);
        HashSet<string> markups = new(StringComparer.Ordinal);
        IReadOnlyDictionary<string, string> files = SymbolNames.RazorFilesOf(razor.Project);
        foreach (SourceGeneratedDocument made in await razor.Project.GetSourceGeneratedDocumentsAsync(cancel).ConfigureAwait(false))
        {
            if (SymbolNames.RazorFileOf(made, files) == razor.FilePath)
            {
                markups.UnionWith((await made.GetSyntaxRootAsync(cancel).ConfigureAwait(false))!.DescendantNodes().OfType<UsingDirectiveSyntax>().Select(Payload));
            }
        }
        return root.DescendantNodes().OfType<UsingDirectiveSyntax>().Where(u => !unneeded.Contains(u.Span)).Select(Payload).Where(p => !markups.Contains(p)).Select(static p => "@using " + p);

        static string Payload(UsingDirectiveSyntax given) => $"{(given.StaticKeyword.IsKind(SyntaxKind.None) ? string.Empty : "static ")}{(given.Alias is { } alias ? $"{alias.Name} = " : string.Empty)}"
            + given.NamespaceOrType.ToString().Replace("global::", string.Empty, StringComparison.Ordinal);
    }

    [GeneratedRegex(@"\A(?:[ \t]*\r?\n)+", RegexOptions.CultureInvariant)]
    private static partial Regex LeadingBlankLines();
}
