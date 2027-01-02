using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Completion;
using Microsoft.CodeAnalysis.Classification;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Extensions;
using Microsoft.CodeAnalysis.FindSymbols;
using Microsoft.CodeAnalysis.LanguageServer;
using Microsoft.CodeAnalysis.LanguageServer.Handler.SemanticTokens;
using Microsoft.CodeAnalysis.Rename;
using Microsoft.CodeAnalysis.SignatureHelp;
using Microsoft.CodeAnalysis.Text;
using Passenger.Core;
using Passenger.Languages.CSharp;
using LspSignatureHelp = Roslyn.LanguageServer.Protocol.SignatureHelp;

namespace Passenger.Roslyn.Extension;

/// <summary>Completion at a place in a XAML page's x:Code, as C# completes the page's class there.</summary>
public sealed class XamlCodeCompletion : IExtensionWorkspaceMessageHandler<XamlCodeAsked, MauiCompletions>
{
    public async Task<MauiCompletions> ExecuteAsync(XamlCodeAsked message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken)
    {
        if (await XamlCodeDocument.MakeAsync(context.Solution, message.Path, message.Code, cancellationToken).ConfigureAwait(false) is not { } made
            || made.DocumentAt(message.At) is not int position || CompletionService.GetService(made.Document) is not { } service)
        {
            return new MauiCompletions(message.At, []);
        }
        CompletionList list = await service.GetCompletionsAsync(made.Document, position, cancellationToken: cancellationToken).ConfigureAwait(false);
        List<MauiCompletion> items = [];
        foreach (CompletionItem item in list.ItemsList)
        {
            string insert = item.TryGetProperty("InsertionText", out string? written) && written is { Length: > 0 } ? written : item.DisplayText;
            items.Add(new MauiCompletion(item.DisplayTextPrefix + item.DisplayText + item.DisplayTextSuffix, insert, item.Tags.FirstOrDefault() ?? string.Empty,
                item.InlineDescription is { Length: > 0 } inline ? inline : null, item.SortText));
        }
        return new MauiCompletions(made.WrittenAt(list.Span.Start) ?? message.At, items);
    }
}

/// <summary>The symbol a place in a XAML page's x:Code names, one the x:Code declares at its place in the XAML.</summary>
public sealed class XamlCodeSymbol : IExtensionWorkspaceMessageHandler<XamlCodeAsked, SymbolsFound>
{
    public async Task<SymbolsFound> ExecuteAsync(XamlCodeAsked message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken)
    {
        if (await XamlCodeDocument.MakeAsync(context.Solution, message.Path, message.Code, cancellationToken).ConfigureAwait(false) is not { } made
            || made.DocumentAt(message.At) is not int position)
        {
            return new SymbolsFound([], 0);
        }
        ISymbol? symbol = await SymbolNames.AtOrBeforeAsync(made.Document, position, cancellationToken).ConfigureAwait(false);
        if (symbol is null)
        {
            return new SymbolsFound([], 0);
        }
        SyntaxTree tree = (await made.Document.GetSyntaxTreeAsync(cancellationToken).ConfigureAwait(false))!;
        return new SymbolsFound([Placed(symbol) with { TypeNamed = SymbolNames.TypeNamed(symbol) is { } type ? Placed(type) : null }], 0);

        // One declared in the x:Code itself is at its place in the XAML.
        NamedSymbol Placed(ISymbol placed)
        {
            NamedSymbol named = SymbolNames.Named(made.Document.Project.Solution, placed);
            return placed.Locations.FirstOrDefault(l => l.SourceTree == tree) is { } declared && made.WrittenAt(declared.SourceSpan.Start) is int written
                ? named with { Path = message.Path, At = SyntaxReads.PlaceOf(SourceText.From(message.Text).Lines.GetLinePosition(written)), Generated = null } : named;
        }
    }
}

/// <summary>The hover card of a place in a XAML page's x:Code, as the server's own hover answers in C#, in Markdown.</summary>
public sealed class XamlCodeHover : IExtensionWorkspaceMessageHandler<XamlCodeAsked, MauiHover>
{
    public async Task<MauiHover> ExecuteAsync(XamlCodeAsked message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken) =>
        await XamlCodeDocument.MakeAsync(context.Solution, message.Path, message.Code, cancellationToken).ConfigureAwait(false) is { } made
            && made.DocumentAt(message.At) is int position
            ? new MauiHover(await MauiExpressionHover.CardAsync(made.Document, position, cancellationToken).ConfigureAwait(false))
            : new MauiHover(null);
}

/// <summary>The signatures of the call a place in a XAML page's x:Code is in, as C#'s Parameter Info answers them in the page's
/// class there (<see cref="CodedSignatureHelpHandler"/>), their documentation in Markdown, written as the server writes
/// its own answer.</summary>
public sealed class XamlCodeSignatures : IExtensionWorkspaceMessageHandler<XamlCodeAsked, XamlCodeSignaturesFound>
{
    private static readonly JsonSerializerOptions Written = Protocol();

    public async Task<XamlCodeSignaturesFound> ExecuteAsync(XamlCodeAsked message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken)
    {
        if (await XamlCodeDocument.MakeAsync(context.Solution, message.Path, message.Code, cancellationToken).ConfigureAwait(false) is not { } made
            || made.DocumentAt(message.At) is not int position
            || context.Solution.Services.ExportProvider.GetExports<SignatureHelpService>().FirstOrDefault()?.Value is not { } signatures)
        {
            return new XamlCodeSignaturesFound(null);
        }
        SourceText text = await made.Document.GetTextAsync(cancellationToken).ConfigureAwait(false);
        LspSignatureHelp? help = await CodedSignatureHelpHandler.SignaturesAsync(signatures, made.Document, text.Lines.GetLinePosition(position), message.Asked, markdown: true, cancellationToken).ConfigureAwait(false);
        return new XamlCodeSignaturesFound(help is null ? null : JsonSerializer.SerializeToElement(help, Written));
    }

    private static JsonSerializerOptions Protocol()
    {
        JsonSerializerOptions options = new();
        ProtocolConversions.AddLspSerializerOptions(options);
        return options;
    }
}

/// <summary>Where a XAML page's x:Code names a C# symbol, by its documentation id: each name bound to it, or declaring it, at
/// its place in the XAML.</summary>
public sealed class XamlCodeUses : IExtensionWorkspaceMessageHandler<XamlCodeUsesAsked, XamlCodeUsesFound>
{
    public async Task<XamlCodeUsesFound> ExecuteAsync(XamlCodeUsesAsked message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken)
    {
        if (await XamlCodeDocument.MakeAsync(context.Solution, message.Path, message.Code, cancellationToken).ConfigureAwait(false) is not { } made)
        {
            return new XamlCodeUsesFound([]);
        }
        if (message.At is { } at)
        {
            return new XamlCodeUsesFound(made.DocumentAt(at) is int position && await SymbolNames.AtOrBeforeAsync(made.Document, position, cancellationToken).ConfigureAwait(false) is { } own
                ? await made.NamingAsync(s => SymbolEqualityComparer.Default.Equals(SymbolNames.TypeNamed(s) ?? s, SymbolNames.TypeNamed(own) ?? own), cancellationToken).ConfigureAwait(false) : []);
        }
        IReadOnlyList<XamlCodeEdit> uses = await made.NamingAsync(s => MauiExpressionUses.Named(s, message.Id), cancellationToken).ConfigureAwait(false);
        if (!message.Elsewhere || await made.Document.Project.GetCompilationAsync(cancellationToken).ConfigureAwait(false) is not { } compilation
            || DocumentationCommentId.GetFirstSymbolForDeclarationId(message.Id, compilation) is not { } symbol)
        {
            return new XamlCodeUsesFound(uses);
        }
        List<CodePlace> elsewhere = [];
        foreach (ReferencedSymbol referenced in await SymbolFinder.FindReferencesAsync(symbol, made.Document.Project.Solution, cancellationToken).ConfigureAwait(false))
        {
            foreach (ReferenceLocation location in referenced.Locations)
            {
                if (location.Document.Id != made.Document.Id && location.Document is not SourceGeneratedDocument && location.Document.FilePath is { } path
                    && !made.Copied.Contains(path))
                {
                    LinePositionSpan span = location.Location.GetLineSpan().Span;
                    elsewhere.Add(new CodePlace(path, SyntaxReads.PlaceOf(span.Start), SyntaxReads.PlaceOf(span.End)));
                }
            }
        }
        return new XamlCodeUsesFound(uses, [.. elsewhere.DistinctBy(p => (p.Path, p.Start))]);
    }
}

/// <summary>The symbol named at a place in a XAML page's x:Code renamed as C#'s Rename renames it, over the page's class with
/// the blocks written in: in the blocks, at their places in the XAML, and in the solution's own files, as edits of each;
/// nothing where the place names no symbol the solution's own code declares.</summary>
public sealed class XamlCodeRename : IExtensionWorkspaceMessageHandler<XamlCodeRenameAsked, XamlCodeRenamed>
{
    public async Task<XamlCodeRenamed> ExecuteAsync(XamlCodeRenameAsked message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken)
    {
        XamlCodeAsked asked = message.Asked;
        if (await XamlCodeDocument.MakeAsync(context.Solution, asked.Path, asked.Code, cancellationToken).ConfigureAwait(false) is not { } made
            || made.DocumentAt(asked.At) is not int position
            || await SymbolNames.AtOrBeforeAsync(made.Document, position, cancellationToken).ConfigureAwait(false) is not { } symbol
            || !symbol.Locations.Any(l => l.IsInSource))
        {
            return new XamlCodeRenamed([], []);
        }
        Solution before = made.Document.Project.Solution;
        Solution after = await Renamer.RenameSymbolAsync(before, SymbolNames.TypeNamed(symbol) ?? symbol, new SymbolRenameOptions(), message.Name, cancellationToken).ConfigureAwait(false);
        List<XamlCodeEdit> written = [];
        foreach (TextChange change in await after.GetDocument(made.Document.Id)!.GetTextChangesAsync(made.Document, cancellationToken).ConfigureAwait(false))
        {
            if (made.WrittenAt(change.Span.Start) is int start && made.WrittenAt(change.Span.End) is int end)
            {
                written.Add(new XamlCodeEdit(start, end, change.NewText ?? string.Empty));
            }
        }
        // The blocks' own document has no file, and a file a build's copy of them was taken out of is not as the disk has it.
        return new XamlCodeRenamed(written, [.. (await Changes.BetweenAsync(before, after, cancellationToken).ConfigureAwait(false)).Changes.Where(c => !made.Copied.Contains(c.Path))]);
    }
}

/// <summary>The problems C# finds in a XAML page's x:Code, at their places in the XAML, and its colours there as C# gives them.</summary>
public sealed class XamlCodeChecks : IExtensionWorkspaceMessageHandler<XamlCodeChecked, XamlCodeChecksFound>
{
    /// <summary>The token type each classification is named by in the server's own colours.</summary>
    private static readonly IReadOnlyDictionary<string, string> Types = SemanticTokensSchema.GetSchema(clientSupportsVisualStudioExtensions: false).TokenTypeMap;

    /// <summary>A member declared twice, which may be with the copy of the x:Code a source generator also made.</summary>
    private static readonly HashSet<string> Twice = ["CS0101", "CS0102", "CS0111"];

    public async Task<XamlCodeChecksFound> ExecuteAsync(XamlCodeChecked message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken)
    {
        if (await XamlCodeDocument.MakeAsync(context.Solution, message.Path, message.Code, cancellationToken).ConfigureAwait(false) is not { } made
            || await made.Document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false) is not { } model)
        {
            return new XamlCodeChecksFound([], []);
        }
        List<XamlCodeCheck> checks = [];
        HashSet<string>? generated = null;
        foreach (Diagnostic diagnostic in model.GetDiagnostics(cancellationToken: cancellationToken))
        {
            if (diagnostic.Severity is not (DiagnosticSeverity.Error or DiagnosticSeverity.Warning) || diagnostic.IsSuppressed
                || made.WrittenAt(diagnostic.Location.SourceSpan.Start) is not int start)
            {
                continue;
            }
            if (Twice.Contains(diagnostic.Id))
            {
                generated ??= [.. (await made.Document.Project.GetSourceGeneratedDocumentsAsync(cancellationToken).ConfigureAwait(false)).Select(d => d.FilePath).OfType<string>()];
                if (TwiceOnlyByGenerators(model, diagnostic.Location.SourceSpan, generated, cancellationToken))
                {
                    continue;
                }
            }
            int end = made.WrittenAt(diagnostic.Location.SourceSpan.End) ?? start;
            checks.Add(new XamlCodeCheck(start, Math.Max(end, start), diagnostic.Severity == DiagnosticSeverity.Error, diagnostic.Id,
                diagnostic.GetMessage(CultureInfo.InvariantCulture)));
        }
        return new XamlCodeChecksFound(checks, await ColoursAsync(made, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>The x:Code's colours as C# classifies its names and words, each at its place in the XAML, in order; a plain
    /// identifier, a name not bound, left to the XAML's own colours.</summary>
    private static async Task<IReadOnlyList<XamlCodeColour>> ColoursAsync(XamlCodeDocument made, CancellationToken cancel)
    {
        List<XamlCodeColour> colours = [];
        foreach (TextSpan span in made.Spans)
        {
            foreach (ClassifiedSpan classified in await Classifier.GetClassifiedSpansAsync(made.Document, span, cancel).ConfigureAwait(false))
            {
                if (classified.ClassificationType == ClassificationTypeNames.Identifier || ClassificationTypeNames.AdditiveTypeNames.Contains(classified.ClassificationType)
                    || !Types.TryGetValue(classified.ClassificationType, out string? type) || made.WrittenAt(classified.TextSpan.Start) is not int start
                    || made.WrittenAt(classified.TextSpan.End) is not int end || end <= start)
                {
                    continue;
                }
                colours.Add(new XamlCodeColour(start, end, type));
            }
        }
        return [.. colours.OrderBy(c => c.Start)];
    }

    /// <summary>Whether the member declared at a place is declared again only in a source generator's files (its copy of the
    /// x:Code, which no edit of the solution can take out): never where the x:Code or the page's own code declares it again.</summary>
    private static bool TwiceOnlyByGenerators(SemanticModel model, TextSpan at, HashSet<string> generated, CancellationToken cancel)
    {
        if (model.SyntaxTree.GetRoot(cancel).FindNode(at).AncestorsAndSelf().Select(n => model.GetDeclaredSymbol(n, cancel)).FirstOrDefault(s => s is not null) is not { } declared)
        {
            return false;
        }
        IEnumerable<ISymbol> named = declared.ContainingType is { } type ? type.GetMembers(declared.Name)
            : declared.ContainingNamespace is { } space ? space.GetMembers(declared.Name) : [];
        return named.Where(s => s.Kind == declared.Kind && (declared is not IMethodSymbol method || s is IMethodSymbol other && other.Arity == method.Arity
                && other.Parameters.Select(p => (p.RefKind, p.Type)).SequenceEqual(method.Parameters.Select(p => (p.RefKind, p.Type)), Parameters.Instance)))
            .SelectMany(s => s.DeclaringSyntaxReferences)
            .Where(r => r.SyntaxTree != model.SyntaxTree || !r.Span.Contains(at))
            .All(r => generated.Contains(r.SyntaxTree.FilePath));
    }

    /// <summary>Two parameters alike in kind and type, as C# tells overloads apart.</summary>
    private sealed class Parameters : IEqualityComparer<(RefKind Kind, ITypeSymbol Type)>
    {
        public static readonly Parameters Instance = new();

        public bool Equals((RefKind Kind, ITypeSymbol Type) x, (RefKind Kind, ITypeSymbol Type) y) =>
            (x.Kind == RefKind.None) == (y.Kind == RefKind.None) && SymbolEqualityComparer.Default.Equals(x.Type, y.Type);

        public int GetHashCode((RefKind Kind, ITypeSymbol Type) parameter) => SymbolEqualityComparer.Default.GetHashCode(parameter.Type);
    }
}

/// <summary>A XAML page's x:Code written as its compiler puts it in the page's class: a part of the class added to its
/// project, each block's code in it, the usings a block begins with written at the file's top (places in them mapped to
/// the XAML as the block's are), and the copy of the blocks
/// a build put in the project's own files (WPF's markup compiler's, mapped to the XAML by its #line) taken out, so what
/// the server answers there is what the compiler sees, every place one of the XAML's.</summary>
internal sealed class XamlCodeDocument
{
    private readonly (int Start, XamlCodeBlock Block)[] placed;

    /// <summary>Each block's usings where the file's top holds them: their start there, their block, and their start and
    /// length in its code.</summary>
    private readonly (int Start, XamlCodeBlock Block, int From, int Length)[] hoisted;

    private XamlCodeDocument(Document document, (int, XamlCodeBlock)[] placed, (int, XamlCodeBlock, int, int)[] hoisted, IReadOnlySet<string> copied)
    {
        Document = document;
        this.placed = placed;
        this.hoisted = hoisted;
        Copied = copied;
    }

    public Document Document { get; }

    /// <summary>The files a build's copy of the blocks was taken out of (<see cref="WithoutCopiesAsync"/>), whose text in the
    /// document's solution is not their own.</summary>
    public IReadOnlySet<string> Copied { get; }

    /// <summary>Where the blocks' code is in the document: each block's, and each block's usings at the file's top.</summary>
    public IEnumerable<TextSpan> Spans => [.. placed.Select(p => new TextSpan(p.Start, p.Block.Code.Length)), .. hoisted.Select(h => new TextSpan(h.Start, h.Length))];

    /// <summary>Where the blocks name a symbol, as offsets of the XAML: each name bound to it and each declaring it, in order.</summary>
    public async Task<IReadOnlyList<XamlCodeEdit>> NamingAsync(Func<ISymbol, bool> isIt, CancellationToken cancel)
    {
        SyntaxNode root = (await Document.GetSyntaxRootAsync(cancel).ConfigureAwait(false))!;
        List<XamlCodeEdit> found = [];
        foreach (TextSpan span in Spans)
        {
            foreach (SyntaxToken token in root.DescendantTokens(span).Where(t => t.IsKind(SyntaxKind.IdentifierToken) && span.Contains(t.Span)))
            {
                if (await SymbolFinder.FindSymbolAtPositionAsync(Document, token.SpanStart, cancel).ConfigureAwait(false) is { } symbol
                    && isIt(symbol) && WrittenAt(token.SpanStart) is int start && WrittenAt(token.Span.End) is int end)
                {
                    found.Add(new XamlCodeEdit(start, end, string.Empty));
                }
            }
        }
        return [.. found.OrderBy(f => f.Start)];
    }

    /// <summary>Where in the document an offset of the XAML is; null outside every block.</summary>
    public int? DocumentAt(int written)
    {
        foreach ((int start, XamlCodeBlock block) in placed)
        {
            if (written >= block.WrittenOf[0] && written <= block.WrittenOf[^1])
            {
                int at = 0;
                while (at < block.WrittenOf.Count - 1 && block.WrittenOf[at] < written)
                {
                    at++;
                }
                foreach ((int copy, XamlCodeBlock of, int from, int length) in hoisted)
                {
                    if (ReferenceEquals(of, block) && at >= from && at <= from + length)
                    {
                        return copy + at - from;
                    }
                }
                return start + at;
            }
        }
        return null;
    }

    /// <summary>The offset of the XAML a place of the document is written at; null outside every block.</summary>
    public int? WrittenAt(int position)
    {
        foreach ((int copy, XamlCodeBlock of, int from, int length) in hoisted)
        {
            if (position >= copy && position <= copy + length)
            {
                return of.WrittenOf[from + position - copy];
            }
        }
        foreach ((int start, XamlCodeBlock block) in placed)
        {
            if (position >= start && position <= start + block.Code.Length)
            {
                return block.WrittenOf[position - start];
            }
        }
        return null;
    }

    public static async Task<XamlCodeDocument?> MakeAsync(Solution solution, string path, XamlCode code, CancellationToken cancel)
    {
        if (code.Blocks.Count == 0 || await ProjectAsync(solution, path, code.Class, cancel).ConfigureAwait(false) is not (Project project, INamedTypeSymbol page))
        {
            return null;
        }
        if (code.IsWhole || code.DerivesWith is not null)
        {
            return Apart(project, page, code);
        }
        Solution given = solution;
        solution = await WithoutCopiesAsync(project, path, cancel).ConfigureAwait(false);
        project = solution.GetProject(project.Id)!;
        HashSet<string> copied = new(solution.GetChanges(given).GetProjectChanges().SelectMany(p => p.GetChangedDocuments())
            .Select(id => solution.GetDocument(id)?.FilePath).OfType<string>(), StringComparer.Ordinal);
        const string Nullable = "#nullable enable\n";
        StringBuilder usings = new();
        StringBuilder members = new();
        List<(int, XamlCodeBlock)> blocks = [];
        List<(int, XamlCodeBlock, int, int)> hoisted = [];
        string space = page.ContainingNamespace.IsGlobalNamespace ? string.Empty : $"namespace {page.ContainingNamespace.ToDisplayString()};\n";
        foreach (XamlCodeBlock block in code.Blocks)
        {
            if (CodeBrackets.Parse(SourceText.From(block.Code), CSharpParseOptions.Default.WithKind(SourceCodeKind.Script)).GetRoot(cancel) is not CompilationUnitSyntax unit)
            {
                continue;
            }
            // A block's usings go to the file's top, as MAUI's generator hoists them; the block keeps its length.
            char[] kept = block.Code.ToCharArray();
            foreach (UsingDirectiveSyntax used in unit.Usings)
            {
                hoisted.Add((Nullable.Length + usings.Length, block, used.SpanStart, used.Span.Length));
                usings.Append(used.ToString()).Append('\n');
                for (int i = used.SpanStart; i < used.Span.End; i++)
                {
                    kept[i] = kept[i] is '\r' or '\n' ? kept[i] : ' ';
                }
            }
            blocks.Add((members.Length, block));
            members.Append(kept).Append('\n');
        }
        string head = $"{Nullable}{usings}{space}partial class {page.Name}\n{{\n";
        Document document = project.AddDocument("__PassengerXamlCode.cs", SourceText.From(head + members + "}\n", Encoding.UTF8));
        return new XamlCodeDocument(document, [.. blocks.Select(b => (b.Item1 + head.Length, b.Item2))], [.. hoisted], copied);
    }

    /// <summary>Code in a file of its own: a Web Forms page's in a class deriving from the page's, as ASP.NET compiles it, or a view's, whose
    /// blocks are the whole file.</summary>
    private static XamlCodeDocument Apart(Project project, INamedTypeSymbol page, XamlCode code)
    {
        StringBuilder text = new();
        if (!code.IsWhole)
        {
            foreach (string space in code.DerivesWith!)
            {
                text.Append("using ").Append(space).Append(";\n");
            }
            text.Append("internal abstract class __PassengerPage : ").Append(page.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)).Append("\n{\n");
        }
        List<(int, XamlCodeBlock)> blocks = [];
        foreach (XamlCodeBlock block in code.Blocks)
        {
            text.Append(block.Before);
            blocks.Add((text.Length, block));
            text.Append(block.Code).Append(block.After);
        }
        text.Append(code.IsWhole ? string.Empty : "}\n");
        Document document = project.AddDocument("__PassengerPageCode.cs", SourceText.From(text.ToString(), Encoding.UTF8));
        return new XamlCodeDocument(document, [.. blocks], [], new HashSet<string>());
    }

    /// <summary>The projects holding a XAML file: the one it is an additional file of (MAUI's), else each C# project whose
    /// folder it is under, the nearest first, and of one folder's the one its code-behind is in: a web site's parts lie in one another, and
    /// each may have a class of the same name.</summary>
    public static IEnumerable<Project> Holding(Solution solution, string path) => MauiExpressionDocument.ProjectOf(solution, path) is { } held ? [held]
        : solution.Projects.Where(p => FolderOf(p) is { } folder && PathNames.IsUnder(path, folder) && p.Language == LanguageNames.CSharp)
            .OrderByDescending(p => FolderOf(p)!.Length).ThenByDescending(p => p.Documents.Any(d => d.FilePath is { } code && PathNames.Same(code, path + ".cs")));

    /// <summary>A project's folder: its file's, or, for a part of a web site, which has no file and so none in Roslyn, that of the assembly it
    /// would be.</summary>
    private static string? FolderOf(Project project) => Path.GetDirectoryName(project.FilePath ?? project.OutputFilePath);

    /// <summary>The project whose compilation has the page's class, of those holding the XAML file (<see cref="Holding"/>).</summary>
    private static async Task<(Project, INamedTypeSymbol)?> ProjectAsync(Solution solution, string path, string page, CancellationToken cancel)
    {
        foreach (Project project in Holding(solution, path))
        {
            if (await project.GetCompilationAsync(cancel).ConfigureAwait(false) is { } compilation && compilation.GetTypeByMetadataName(page) is { } type)
            {
                return (project, type);
            }
        }
        return null;
    }

    /// <summary>The solution with the members a build copied into the project's files from the XAML's x:Code (those its
    /// #line maps to the XAML) taken out.</summary>
    private static async Task<Solution> WithoutCopiesAsync(Project project, string path, CancellationToken cancel)
    {
        Solution solution = project.Solution;
        string name = Path.GetFileName(path);
        foreach (Document document in project.Documents)
        {
            SourceText text = await document.GetTextAsync(cancel).ConfigureAwait(false);
            if (document.FilePath is null || !text.ToString().Contains(name, StringComparison.OrdinalIgnoreCase) || !text.ToString().Contains("#line", StringComparison.Ordinal)
                || await document.GetSyntaxRootAsync(cancel).ConfigureAwait(false) is not { } root)
            {
                continue;
            }
            List<MemberDeclarationSyntax> copied = [.. root.DescendantNodes().OfType<MemberDeclarationSyntax>()
                .Where(m => m.Parent is TypeDeclarationSyntax && m is not TypeDeclarationSyntax && m.GetLocation().GetMappedLineSpan() is { HasMappedPath: true } mapped
                    && PathNames.Same(SyntaxReads.MappedPath(root.SyntaxTree, mapped.Path), path))];
            if (copied.Count > 0 && root.RemoveNodes(copied, SyntaxRemoveOptions.KeepDirectives) is { } kept)
            {
                solution = solution.WithDocumentSyntaxRoot(document.Id, kept);
            }
        }
        return solution;
    }
}
