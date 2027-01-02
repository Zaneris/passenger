using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Extensions;
using Microsoft.CodeAnalysis.FindSymbols;
using Microsoft.CodeAnalysis.LanguageServer;
using Microsoft.CodeAnalysis.Text;
using Passenger.Core;
using static Passenger.Roslyn.Extension.SyntaxReads;

namespace Passenger.Roslyn.Extension;

/// <summary>The solution's own symbols a name names exactly (<see cref="SymbolNames"/>).</summary>
public sealed class SymbolsNamed : IExtensionWorkspaceMessageHandler<SymbolsAsked, SymbolsFound>
{
    public Task<SymbolsFound> ExecuteAsync(SymbolsAsked message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken) =>
        SymbolNames.FindAsync(context.Solution, message.Name, message.Limit, cancellationToken);
}

/// <summary>The symbol at a caret, the one a name there refers to or a declaration there declares (at a record's positional
/// parameter, the property it declares), with its documentation id.</summary>
public sealed class SymbolAt : IExtensionDocumentMessageHandler<Caret, SymbolsFound>
{
    public async Task<SymbolsFound> ExecuteAsync(Caret message, ExtensionDocumentMessageContext context, CancellationToken cancellationToken)
    {
        ISymbol? symbol = await SymbolNames.AtAsync(context.Document(), message.At, cancellationToken).ConfigureAwait(false);
        return new SymbolsFound(symbol is null ? [] : [SymbolNames.Named(context.Solution, symbol)], 0);
    }
}

/// <summary>Copy Reference's name of the symbol at a caret, as <see cref="SymbolAt"/> finds it: its namespace, the types it
/// is in and its own name with its type parameters, no parameters (an extension method called on its receiver in the class
/// declaring it); none for a local, a parameter or a label.</summary>
public sealed class SymbolReference : IExtensionDocumentMessageHandler<Caret, SymbolReferenced>
{
    private static readonly SymbolDisplayFormat Whole = new(
        globalNamespaceStyle: SymbolDisplayGlobalNamespaceStyle.Omitted,
        typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces,
        genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters,
        memberOptions: SymbolDisplayMemberOptions.IncludeContainingType,
        miscellaneousOptions: SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers);

    public async Task<SymbolReferenced> ExecuteAsync(Caret message, ExtensionDocumentMessageContext context, CancellationToken cancellationToken)
    {
        ISymbol? symbol = await SymbolNames.AtAsync(context.Document(), message.At, cancellationToken).ConfigureAwait(false);
        return new SymbolReferenced(symbol is null or ILocalSymbol or IParameterSymbol or ILabelSymbol or IRangeVariableSymbol or IDiscardSymbol
            ? null
            : SymbolNames.Unreduced(symbol).OriginalDefinition.ToDisplayString(Whole));
    }
}

/// <summary>What the symbols declared at places are in (<see cref="SymbolNames.ContainerOf"/>), as a symbol found by name is
/// told it, for symbols found otherwise (Go to Symbol's).</summary>
public sealed class SymbolContainers : IExtensionWorkspaceMessageHandler<ContainersAsked, ContainersFound>
{
    public async Task<ContainersFound> ExecuteAsync(ContainersAsked message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken)
    {
        List<string?> found = [];
        foreach (UriSpan declared in message.Declarations)
        {
            found.Add(await ContainerAsync(context.Solution, declared, cancellationToken).ConfigureAwait(false));
        }
        return new ContainersFound(found);
    }

    /// <summary>The container of the symbol whose declaration's name is at a span's start: the first a node from its token
    /// outward declares.</summary>
    private static async Task<string?> ContainerAsync(Solution solution, UriSpan declared, CancellationToken cancel)
    {
        if ((await solution.GetTextDocumentsAsync(new global::Roslyn.LanguageServer.Protocol.DocumentUri(declared.Uri), cancel).ConfigureAwait(false)).OfType<Document>().FirstOrDefault() is not { } document
            || await BoundAsync(document, cancel).ConfigureAwait(false) is not ({ } root, { } model))
        {
            return null;
        }
        int at = WrittenPlaces.Offset(await document.GetTextAsync(cancel).ConfigureAwait(false), declared.Start);
        for (SyntaxNode? node = root.FindToken(at).Parent; node is not null; node = node.Parent)
        {
            if (model.GetDeclaredSymbol(node, cancel) is { } symbol)
            {
                return SymbolNames.ContainerOf(symbol);
            }
        }
        return null;
    }
}

/// <summary>The class a Razor component's file makes (<see cref="SymbolNames.ComponentAsync"/>).</summary>
public sealed class ComponentClass : IExtensionWorkspaceMessageHandler<ComponentAsked, ComponentFound>
{
    public Task<ComponentFound> ExecuteAsync(ComponentAsked message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken) =>
        SymbolNames.ComponentAsync(context.Solution, message.Path, cancellationToken);
}

/// <summary>The C# Razor's generator makes of each Razor component of the projects named, the first build's of a project
/// of several target frameworks: what a test a component's <c>@code</c> writes is read from, as the server holds it.</summary>
public sealed class ComponentsCode : IExtensionWorkspaceMessageHandler<ComponentsCodeAsked, ComponentsCodeFound>
{
    public async Task<ComponentsCodeFound> ExecuteAsync(ComponentsCodeAsked message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken)
    {
        HashSet<string> asked = new(message.Projects, PathNames.Comparer);
        HashSet<string> loaded = new(PathNames.Comparer);
        List<ComponentCode> code = [];
        foreach (Project project in context.Solution.Projects.Where(p => p.FilePath is { } path && asked.Contains(path)))
        {
            if (!loaded.Add(project.FilePath!))
            {
                continue;
            }
            IReadOnlyDictionary<string, string> made = SymbolNames.RazorFilesOf(project);
            if (made.Count == 0)
            {
                continue;
            }
            foreach (SourceGeneratedDocument generated in await project.GetSourceGeneratedDocumentsAsync(cancellationToken).ConfigureAwait(false))
            {
                if (SymbolNames.RazorFileOf(generated, made) is { } file && file.EndsWith(RazorFiles.Component, StringComparison.OrdinalIgnoreCase))
                {
                    code.Add(new ComponentCode(project.FilePath!, file, (await generated.GetTextAsync(cancellationToken).ConfigureAwait(false)).ToString()));
                }
            }
        }
        return new ComponentsCodeFound([.. loaded], code);
    }
}

internal static class SymbolNames
{
    private static readonly SymbolDisplayFormat Short = SymbolDisplayFormat.CSharpShortErrorMessageFormat;

    /// <summary>How the hint name of a file Razor's generator makes ends: its markup's (the render tree), and its code's
    /// declarations', which a generator that splits them writes apart (an <c>@code</c> block's members).</summary>
    private static readonly string[] Generated = [".g.cs", ".decl.g.cs"];

    /// <summary>How the hint names of the files Razor's generator makes of a component and of a page end, each kind.</summary>
    private static readonly string[] RazorGenerated =
        [.. Generated.SelectMany(made => (string[])[Identifier(RazorFiles.Component) + made, Identifier(RazorFiles.Page) + made])];

    /// <summary>The class a Razor file makes, and its name's span in the C# Razor's generator makes of the file, a place the
    /// server takes the class at, as the Razor file has none (its code maps the class to no line); none for a file of no
    /// project's.</summary>
    public static async Task<ComponentFound> ComponentAsync(Solution solution, string path, CancellationToken cancel)
    {
        foreach (DocumentId id in DocumentIdsOf(solution, path))
        {
            if (solution.GetAdditionalDocument(id) is not { FilePath: { } file } razor || !RazorFiles.Is(file) || MadeOf(razor.Project, file) is not { } made)
            {
                continue;
            }
            foreach (SourceGeneratedDocument generated in await razor.Project.GetSourceGeneratedDocumentsAsync(cancel).ConfigureAwait(false))
            {
                if (MadeOf(generated) != made
                    || (await generated.GetSyntaxRootAsync(cancel).ConfigureAwait(false))?.DescendantNodes().OfType<ClassDeclarationSyntax>().FirstOrDefault() is not { } declared
                    || (await generated.GetSemanticModelAsync(cancel).ConfigureAwait(false))?.GetDeclaredSymbol(declared, cancel) is not { } symbol)
                {
                    continue;
                }
                LinePositionSpan name = (await generated.GetTextAsync(cancel).ConfigureAwait(false)).Lines.GetLinePositionSpan(declared.Identifier.Span);
                return new ComponentFound(Named(solution, symbol), new UriSpan(SourceGeneratedDocumentUri.Create(generated.Identity).UriString,
                    PlaceOf(name.Start), PlaceOf(name.End)));
            }
        }
        return new ComponentFound(null, null);
    }

    public static async Task<SymbolsFound> FindAsync(Solution solution, string name, int limit, CancellationToken cancel)
    {
        string asked = name.Trim();
        List<ISymbol> found = [];
        if (asked.Length > 2 && asked[1] == ':' && "NTFPME".Contains(asked[0], StringComparison.Ordinal))
        {
            foreach (Project project in solution.Projects)
            {
                if (await project.GetCompilationAsync(cancel).ConfigureAwait(false) is { } compilation)
                {
                    found.AddRange(DocumentationCommentId.GetSymbolsForDeclarationId(asked, compilation));
                }
            }
        }
        else
        {
            (List<string> path, string[]? parameters) = Parse(asked);
            if (path.Count == 0 || path[^1].Length == 0)
            {
                return new SymbolsFound([], 0);
            }
            // An indexer is this[], its parameters' types inside the brackets, or Item, its metadata's name where no [IndexerName] gives another.
            string last = path[^1];
            bool bracketed = last.StartsWith("this[", StringComparison.Ordinal) && last.EndsWith(']');
            if (bracketed && last[5..^1].Trim().Length > 0)
            {
                parameters ??= [.. Split(last[5..^1], ',').Select(Normal)];
            }
            if (bracketed || last == "Item")
            {
                // Its declaration's index names it this, its compilation's member names this[].
                foreach (ISymbol symbol in await SymbolFinder.FindSourceDeclarationsAsync(solution, n => n is "this" or WellKnownMemberNames.Indexer, SymbolFilter.Member, cancel)
                    .ConfigureAwait(false))
                {
                    if (symbol is IPropertySymbol { IsIndexer: true } indexer && (bracketed || indexer.MetadataName == last) && In(indexer, path) && Takes(indexer, parameters))
                    {
                        found.Add(indexer);
                    }
                }
            }
            string bare = Bare(last);
            IEnumerable<ISymbol> declared = bracketed ? [] :
                [.. await SymbolFinder.FindSourceDeclarationsAsync(solution, Exactly(bare), SymbolFilter.All, cancel).ConfigureAwait(false),
                .. await GeneratedDeclarationsAsync(solution, bare, cancel).ConfigureAwait(false)];
            foreach (ISymbol symbol in declared)
            {
                if (In(symbol, path) && Takes(symbol, parameters))
                {
                    found.Add(symbol);
                }
                // Type.Type names the type's constructors, as C# declares them.
                if (path.Count >= 2 && Bare(path[^1]) == Bare(path[^2]) && symbol is INamedTypeSymbol type && In(type, path[..^1]))
                {
                    found.AddRange(type.InstanceConstructors.Where(c => !c.IsImplicitlyDeclared && Takes(c, parameters)));
                }
            }
        }
        // Each target framework's project declares the symbol again: one of each, the solution's own files' first.
        List<NamedSymbol> named = [.. found.Distinct(SymbolEqualityComparer.Default).Select(s => Named(solution, s)).Where(s => s.Path is not null || s.Generated is not null)
            .DistinctBy(s => (s.Id ?? s.Shown, s.Path ?? s.Generated, s.At))
            .OrderBy(s => s.Path is null).ThenBy(s => s.Shown, StringComparer.Ordinal).ThenBy(s => s.Path ?? s.Generated, StringComparer.Ordinal)];
        return new SymbolsFound([.. named.Take(limit)], Math.Max(0, named.Count - limit));
    }

    /// <summary>A symbol named as it is declared, an extension method called on its receiver as its class declares it.</summary>
    public static NamedSymbol Named(Solution solution, ISymbol found)
    {
        ISymbol symbol = Unreduced(found);
        (string? path, Place? at) = Declared(solution, symbol);
        NamedSymbol named = new(symbol.Name, symbol.ToDisplayString(Short), SymbolKinds.Of(symbol), symbol.OriginalDefinition.GetDocumentationCommentId(), ContainerOf(symbol), path, at)
        {
            TypeNamed = TypeNamed(symbol) is { } type ? Named(solution, type) : null,
        };
        if (path is not null || GeneratedPlace(solution, symbol) is not { } made)
        {
            return named;
        }
        return named with { Generated = made.Uri, At = made.At, MadeOf = ToolkitRenames.MakerOf(symbol, solution) is { } maker ? Named(solution, maker) : null };
    }

    /// <summary>The type whose name a constructor or a finalizer is declared and called by; null for any other symbol.</summary>
    public static INamedTypeSymbol? TypeNamed(ISymbol symbol) =>
        symbol is IMethodSymbol { MethodKind: MethodKind.Constructor or MethodKind.StaticConstructor or MethodKind.Destructor } named ? named.ContainingType : null;

    /// <summary>A symbol as its declaration has it: an extension method called on its receiver (reduced, its containing type
    /// shown as the receiver's and its first parameter gone) as the static method its class declares, with the call's type
    /// arguments; any other symbol as it is.</summary>
    public static ISymbol Unreduced(ISymbol symbol) =>
        symbol is IMethodSymbol { ReducedFrom: { } declared } reduced ? reduced.GetConstructedReducedFrom() ?? declared : symbol;

    /// <summary>The symbol a name at an offset refers to, else the one it ends just before, as a caret at a name's end
    /// stands after it.</summary>
    public static async Task<ISymbol?> AtOrBeforeAsync(Document document, int position, CancellationToken cancel) =>
        await SymbolFinder.FindSymbolAtPositionAsync(document, position, cancel).ConfigureAwait(false)
        ?? (position > 0 ? await SymbolFinder.FindSymbolAtPositionAsync(document, position - 1, cancel).ConfigureAwait(false) : null);

    /// <summary>The symbol at a caret, the one a name there refers to or a declaration there declares, at a record's
    /// positional parameter the property it declares (<see cref="PositionalPropertyAt"/>).</summary>
    public static async Task<ISymbol?> AtAsync(Document document, Place at, CancellationToken cancel)
    {
        int position = await Changes.OffsetAsync(document, at, cancel).ConfigureAwait(false);
        ISymbol? symbol = await SymbolFinder.FindSymbolAtPositionAsync(document, position, cancel).ConfigureAwait(false);
        if (symbol is not null && await document.GetSyntaxTreeAsync(cancel).ConfigureAwait(false) is { } tree)
        {
            symbol = PositionalPropertyAt(symbol, tree, position) ?? symbol;
        }
        return symbol;
    }

    /// <summary>The property a record's positional parameter declares, where a place is on the parameter's declaration, which
    /// declares both: the symbol a name finds there (<see cref="FindAsync"/>); null for any other symbol or place, and for a
    /// parameter whose name a member the record declares itself takes, which then declares no property.</summary>
    public static IPropertySymbol? PositionalPropertyAt(ISymbol symbol, SyntaxTree tree, int position) =>
        symbol is IParameterSymbol { ContainingSymbol: IMethodSymbol { MethodKind: MethodKind.Constructor, ContainingType: { IsRecord: true } record } } parameter
        && parameter.Locations.FirstOrDefault(l => l.SourceTree == tree && l.SourceSpan.Start <= position && position <= l.SourceSpan.End) is { } declared
            ? record.GetMembers(parameter.Name).OfType<IPropertySymbol>().FirstOrDefault(p => p.Locations.Contains(declared))
            : null;

    /// <summary>What a symbol is in, as an agent is told it: a member's or a nested type's type, else its namespace; null in
    /// the global namespace.</summary>
    public static string? ContainerOf(ISymbol symbol) => symbol.ContainingType?.ToDisplayString(Short)
        ?? (symbol.ContainingNamespace is { IsGlobalNamespace: false } space ? space.ToDisplayString() : null);

    /// <summary>The first of a symbol's declarations in a source generator's document, by the server's URI of it; null for a
    /// symbol no generator declares.</summary>
    private static (string Uri, Place At)? GeneratedPlace(Solution solution, ISymbol symbol)
    {
        foreach (Location location in symbol.Locations.Where(l => l.IsInSource && l.SourceTree is not null))
        {
            if (solution.GetDocument(location.SourceTree!) is SourceGeneratedDocument generated)
            {
                return (SourceGeneratedDocumentUri.Create(generated.Identity).UriString, PlaceOf(location.GetLineSpan().StartLinePosition));
            }
        }
        return null;
    }

    /// <summary>The first of a symbol's declarations in a file of the solution's own, a Razor file's where its generated
    /// code maps to one, and a Razor component's own file at its start for what its code maps nowhere (the component's
    /// class); a source generator's other files are none.</summary>
    private static (string? Path, Place? At) Declared(Solution solution, ISymbol symbol)
    {
        IReadOnlyList<Location> sources = [.. symbol.Locations.Where(l => l.IsInSource && l.SourceTree is not null)];
        foreach (Location location in sources)
        {
            FileLinePositionSpan mapped = location.GetMappedLineSpan();
            if (mapped.HasMappedPath && mapped.Path.Length > 0)
            {
                return (MappedPath(location.SourceTree!, mapped.Path), PlaceOf(mapped.StartLinePosition));
            }
            if (solution.GetDocument(location.SourceTree!) is { FilePath: { Length: > 0 } file } document && document is not SourceGeneratedDocument)
            {
                return (file, PlaceOf(location.GetLineSpan().StartLinePosition));
            }
        }
        foreach (Location location in sources)
        {
            if (solution.GetDocument(location.SourceTree!) is SourceGeneratedDocument generated && RazorFileOf(generated) is { } razor)
            {
                return (razor, new Place(0, 0));
            }
        }
        return (null, null);
    }

    /// <summary>The symbols a name names that source generators declare (a Razor file's C#, a regular expression's, a XAML
    /// file's names), which the solution's index of declarations does not read; only a project whose generators made
    /// documents is asked.</summary>
    private static async Task<IReadOnlyList<ISymbol>> GeneratedDeclarationsAsync(Solution solution, string name, CancellationToken cancel)
    {
        List<ISymbol> found = [];
        foreach (Project project in solution.Projects)
        {
            if ((await project.GetSourceGeneratedDocumentsAsync(cancel).ConfigureAwait(false)).Any()
                && await project.GetCompilationAsync(cancel).ConfigureAwait(false) is { } compilation)
            {
                found.AddRange(compilation.GetSymbolsWithName(Exactly(name), SymbolFilter.TypeAndMember, cancel)
                    .Where(s => s.Locations.Any(l => l.SourceTree is { } tree && solution.GetDocument(tree) is SourceGeneratedDocument)));
            }
        }
        return found;
    }

    /// <summary>The Razor file a file of Razor's generator was made from; null for any other generated file.</summary>
    private static string? RazorFileOf(SourceGeneratedDocument generated) => MadeOf(generated) is { } made
        ? generated.Project.AdditionalDocuments.FirstOrDefault(d => RazorFiles.Is(d.FilePath) && MadeOf(generated.Project, d.FilePath!) == made)?.FilePath
        : null;

    /// <summary>The files Razor's generator made of a Razor file: its markup's, and its declarations' where it writes them apart.</summary>
    public static async Task<IReadOnlyList<SourceGeneratedDocument>> MadeOfAsync(AdditionalDocument razor, CancellationToken cancel) =>
        razor.FilePath is { } file && MadeOf(razor.Project, file) is { } made
            ? [.. (await razor.Project.GetSourceGeneratedDocumentsAsync(cancel).ConfigureAwait(false)).Where(generated => MadeOf(generated) == made)] : [];

    /// <summary>Whether a file of Razor's generator is the one of a component's declarations.</summary>
    public static bool IsDeclarations(SourceGeneratedDocument generated) => generated.HintName.EndsWith(Generated[1], StringComparison.OrdinalIgnoreCase);

    /// <summary>What a file of Razor's generator was made from, as its hint name writes it (then <see cref="Generated"/>): the
    /// Razor file's path in its project with every character but a letter or digit an underscore; null for any other
    /// generated file.</summary>
    private static string? MadeOf(SourceGeneratedDocument generated) =>
        IsRazorGenerated(generated.HintName) && Generated.OrderByDescending(made => made.Length).First(made => generated.HintName.EndsWith(made, StringComparison.OrdinalIgnoreCase)) is { } made
            ? Identifier(generated.HintName[..^made.Length]) : null;

    /// <summary>A Razor file's path in its project as the hint name of the file Razor's generator makes of it writes it.</summary>
    private static string? MadeOf(Project project, string razor) =>
        Path.GetDirectoryName(project.FilePath) is { } folder ? Identifier(Path.GetRelativePath(folder, razor)) : null;

    /// <summary>A project's Razor files, each by what the hint names of the files Razor's generator makes of it are written
    /// from (<see cref="RazorFileOf(SourceGeneratedDocument, IReadOnlyDictionary{string, string})"/>).</summary>
    public static IReadOnlyDictionary<string, string> RazorFilesOf(Project project)
    {
        Dictionary<string, string> made = new(StringComparer.Ordinal);
        foreach (string razor in project.AdditionalDocuments.Select(static d => d.FilePath).OfType<string>().Where(RazorFiles.Is))
        {
            if (MadeOf(project, razor) is { } name)
            {
                made[name] = razor;
            }
        }
        return made;
    }

    /// <summary>The Razor file of its project's (<see cref="RazorFilesOf"/>) a generated file was made from; null for one of none.</summary>
    public static string? RazorFileOf(SourceGeneratedDocument generated, IReadOnlyDictionary<string, string> files) =>
        MadeOf(generated) is { } made ? files.GetValueOrDefault(made) : null;

    /// <summary>Whether a symbol is declared only in a source generator's documents.</summary>
    public static bool IsGenerated(ISymbol symbol, Solution solution) =>
        symbol.DeclaringSyntaxReferences.Length > 0 && symbol.DeclaringSyntaxReferences.All(r => solution.GetDocument(r.SyntaxTree) is SourceGeneratedDocument);

    private static string Identifier(string path) => string.Concat(path.Select(c => char.IsLetterOrDigit(c) ? c : '_'));

    private static bool IsRazorGenerated(string hint) => RazorGenerated.Any(made => hint.EndsWith(made, StringComparison.OrdinalIgnoreCase));

    /// <summary>A name's dotted parts, generic arguments kept inside their part, and its parameters' types when it gives
    /// them (none for <c>()</c>).</summary>
    private static (List<string> Path, string[]? Parameters) Parse(string name)
    {
        string[]? parameters = null;
        int open = name.IndexOf('(', StringComparison.Ordinal);
        if (open >= 0)
        {
            string inside = name[(open + 1)..].TrimEnd().TrimEnd(')');
            parameters = inside.Trim().Length == 0 ? [] : [.. Split(inside, ',').Select(Normal)];
            name = name[..open];
        }
        return ([.. Split(name, '.').Select(p => p.Trim())], parameters);
    }

    /// <summary>Text split at a separator outside angle brackets, parentheses and square brackets.</summary>
    private static IEnumerable<string> Split(string text, char separator)
    {
        int depth = 0;
        int start = 0;
        for (int i = 0; i < text.Length; i++)
        {
            depth += text[i] is '<' or '(' or '[' ? 1 : text[i] is '>' or ')' or ']' ? -1 : 0;
            if (text[i] == separator && depth == 0)
            {
                yield return text[start..i];
                start = i + 1;
            }
        }
        yield return text[start..];
    }

    private static string Bare(string part) => part.IndexOf('<', StringComparison.Ordinal) is int angle and >= 0 ? part[..angle].Trim() : part.Trim();

    /// <summary>A search for a name itself, given as a test of each name: the compiler's search given the name alone passes
    /// over a record's positional properties, which a test finds.</summary>
    private static Func<string, bool> Exactly(string name) => each => each == name;

    /// <summary>Whether the parts before a name are the names of what the symbol is in, the nearest last: an extension
    /// block's member is in the block's class, as C# names it.</summary>
    private static bool In(ISymbol symbol, List<string> path)
    {
        ISymbol? container = symbol.ContainingSymbol is INamedTypeSymbol { IsExtension: true } block ? block.ContainingSymbol : symbol.ContainingSymbol;
        for (int i = path.Count - 2; i >= 0; i--)
        {
            if (container is null or INamespaceSymbol { IsGlobalNamespace: true } || container.Name != Bare(path[i]))
            {
                return false;
            }
            container = container.ContainingSymbol;
        }
        return true;
    }

    /// <summary>Whether a symbol takes the parameters given: a method, constructor, indexer or delegate type with as many,
    /// each type as C# writes it in short or in full, or as its metadata name.</summary>
    private static bool Takes(ISymbol symbol, string[]? parameters)
    {
        if (parameters is null)
        {
            return true;
        }
        IReadOnlyList<IParameterSymbol>? taken = symbol switch
        {
            IMethodSymbol method => method.Parameters,
            IPropertySymbol property => property.Parameters,
            INamedTypeSymbol { DelegateInvokeMethod: { } invoke } => invoke.Parameters,
            _ => null,
        };
        return taken is not null && taken.Count == parameters.Length && taken.Select((p, i) => Forms(p.Type).Contains(parameters[i])).All(same => same);

        static HashSet<string> Forms(ITypeSymbol type) =>
        [
            Normal(type.ToDisplayString(Short)),
            Normal(type.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat)),
            Normal(type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat).Replace("global::", string.Empty, StringComparison.Ordinal)),
            Normal(type.MetadataName),
            Normal(type.Name),
        ];
    }

    /// <summary>A parameter's type as compared: no spaces, and no ref, out, in, params or this before it.</summary>
    private static string Normal(string type)
    {
        string trimmed = type.Trim();
        foreach (string modifier in (string[])["ref ", "out ", "in ", "params ", "this ", "scoped "])
        {
            if (trimmed.StartsWith(modifier, StringComparison.Ordinal))
            {
                trimmed = trimmed[modifier.Length..].TrimStart();
            }
        }
        return trimmed.Replace(" ", string.Empty, StringComparison.Ordinal);
    }
}
