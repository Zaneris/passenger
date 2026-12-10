using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Extensions;
using Microsoft.CodeAnalysis.FindSymbols;
using Microsoft.CodeAnalysis.LanguageServer;
using Microsoft.CodeAnalysis.LanguageService;
using Microsoft.CodeAnalysis.MetadataAsSource;
using Microsoft.CodeAnalysis.Options;
using Microsoft.CodeAnalysis.QuickInfo;
using Microsoft.CodeAnalysis.Shared.Extensions;
using Microsoft.CodeAnalysis.SymbolMapping;
using Microsoft.CodeAnalysis.Text;
using Roslyn.LanguageServer.Protocol;
using LspLocation = Roslyn.LanguageServer.Protocol.Location;

namespace Passenger.Roslyn.Extension;

/// <summary>A library's code as the server writes it for Go to Declaration (its metadata decompiled, or its sources from its
/// PDB or Source Link): held in a workspace of the server's own, apart from the solution, each file mapped to the project it
/// was written for, so the server reads on from it as it reads the solution's code.</summary>
internal static class LibraryCode
{
    /// <summary>Where a symbol is declared, as Go to Declaration answers it in C#: its source's places in the solution, else
    /// the server's code of its metadata (written once it is asked); none for a symbol the server can show neither of.</summary>
    public static async Task<LspLocation[]> DeclaredAsync(ISymbol symbol, Project project, Microsoft.CodeAnalysis.Workspace workspace,
        IMetadataAsSourceFileService metadata, IGlobalOptionService options, CancellationToken cancel)
    {
        Solution solution = project.Solution;
        ISymbol source = await SymbolFinder.FindSourceDefinitionAsync(symbol, solution, cancel).ConfigureAwait(false) ?? symbol;
        List<LspLocation> places = [];
        foreach (Microsoft.CodeAnalysis.Location location in source.Locations)
        {
            if (location.SourceTree is { } tree && solution.GetDocument(tree) is { } declaring
                && await ProtocolConversions.TextSpanToLocationAsync(declaring, location.SourceSpan, isStale: false, cancel).ConfigureAwait(false) is { } place)
            {
                places.Add(place);
            }
        }
        if (places.Count > 0 || !metadata.IsNavigableMetadataSymbol(symbol))
        {
            return [.. places];
        }
        MetadataAsSourceFile file = await metadata.GetGeneratedFileAsync(workspace, project, symbol, signaturesOnly: false,
            options: options.GetMetadataAsSourceOptions(), cancellationToken: cancel).ConfigureAwait(false);
        return [new LspLocation
        {
            DocumentUri = ProtocolConversions.CreateAbsoluteDocumentUri(file.FilePath),
            Range = ProtocolConversions.LinePositionToRange(file.IdentifierLocation.GetLineSpan().Span),
        }];
    }

    /// <summary>A card in a library's code (the server's copy or Passenger's own) for a symbol that code declares itself, whose
    /// text carries no documentation (a decompile's): the card with what the library's assembly documents of that symbol
    /// after its description (Int32's Parse in Int32's copy by the reference pack's System.Runtime.xml); null where the
    /// document is no such code, the card is documented, or the assembly declares no such symbol or documents none.</summary>
    public static async Task<QuickInfoItem?> DocumentedAsync(Document document, int position, QuickInfoItem card, SymbolDescriptionOptions options, CancellationToken cancel)
    {
        if (document.Project.Solution.Workspace is not MetadataAsSourceWorkspace || card.Sections.Any(s => s.Kind == QuickInfoSectionKinds.DocumentationComments)
            || await SymbolFinder.FindSymbolAtPositionAsync(document, position, cancel).ConfigureAwait(false) is not { } symbol
            || !SymbolEqualityComparer.Default.Equals(symbol, symbol.OriginalDefinition) || !symbol.Locations.Any(l => l.IsInSource)
            || Declared(symbol, await document.Project.GetRequiredCompilationAsync(cancel).ConfigureAwait(false)) is not { } declared
            || string.IsNullOrEmpty(declared.GetDocumentationCommentXml(cancellationToken: cancel)))
        {
            return null;
        }
        SemanticModel model = await document.GetRequiredSemanticModelAsync(cancel).ConfigureAwait(false);
        QuickInfoItem documented = await QuickInfoUtilities.CreateQuickInfoItemAsync(document.Project.Solution.Services, model, card.Span, [declared], options, cancel)
            .ConfigureAwait(false);
        return QuickInfoItem.Create(card.Span, card.Tags, [.. card.Sections.Where(s => s.Kind == QuickInfoSectionKinds.Description),
            .. documented.Sections.Where(s => s.Kind is QuickInfoSectionKinds.DocumentationComments or QuickInfoSectionKinds.RemarksDocumentationComments
                or QuickInfoSectionKinds.ReturnsDocumentationComments or QuickInfoSectionKinds.ValueDocumentationComments or QuickInfoSectionKinds.Exception),
            .. card.Sections.Where(s => s.Kind != QuickInfoSectionKinds.Description)], card.RelatedSpans);
    }

    /// <summary>A symbol a library's code declares (a type, or a member of one), as an assembly it references declares it, the
    /// one of the code's own name first; null where none does.</summary>
    public static ISymbol? Declared(ISymbol symbol, Compilation compilation)
    {
        if ((symbol as INamedTypeSymbol ?? symbol.ContainingType) is not { } type || symbol.GetDocumentationCommentId() is not { } id)
        {
            return null;
        }
        string name = MetadataNameOf(type);
        foreach (IAssemblySymbol assembly in compilation.SourceModule.ReferencedAssemblySymbols.OrderBy(a => a.Name == compilation.AssemblyName ? 0 : 1))
        {
            if (assembly.GetTypeByMetadataName(name) is { } declaring)
            {
                return symbol is INamedTypeSymbol ? declaring : declaring.GetMembers(symbol.MetadataName).FirstOrDefault(m => m.GetDocumentationCommentId() == id);
            }
        }
        return null;

        static string MetadataNameOf(INamedTypeSymbol type) => type.ContainingType is { } outer ? $"{MetadataNameOf(outer)}+{type.MetadataName}"
            : type.ContainingNamespace is { IsGlobalNamespace: false } space ? $"{space.ToDisplayString()}.{type.MetadataName}" : type.MetadataName;
    }

    /// <summary>The server's writer of a library's code, from the composition the solution's workspace was made of.</summary>
    public static IMetadataAsSourceFileService? Writer(Solution solution) =>
        solution.Services.ExportProvider.GetExports<IMetadataAsSourceFileService>().FirstOrDefault()?.Value;

    /// <summary>The server's options, from the same composition.</summary>
    public static IGlobalOptionService? Options(Solution solution) =>
        solution.Services.ExportProvider.GetExports<IGlobalOptionService>().FirstOrDefault()?.Value;

    /// <summary>A file of a library's code the server wrote, by the server's URI of it, as its workspace holds it; null for any
    /// other file.</summary>
    public static async Task<Document?> DocumentAsync(Solution solution, string uri, CancellationToken cancel) =>
        Writer(solution)?.TryGetWorkspace() is { } written && System.Uri.TryCreate(uri, UriKind.Absolute, out _)
        && (await written.CurrentSolution.GetTextDocumentsAsync(new DocumentUri(uri), cancel).ConfigureAwait(false)).FirstOrDefault() is Document document
            ? document : null;

    /// <summary>A caret in a library's code the server wrote: the file, the symbol there and the file's tree; null where the
    /// file is no such code or the place no symbol.</summary>
    public static async Task<(Document Document, ISymbol Symbol, SyntaxTree Tree)?> CaretAsync(Solution solution, LibraryCaret caret, CancellationToken cancel) =>
        await DocumentAsync(solution, caret.Uri, cancel).ConfigureAwait(false) is { } document
        && await SymbolNames.AtAsync(document, caret.At, cancel).ConfigureAwait(false) is { } symbol
        && await document.GetSyntaxTreeAsync(cancel).ConfigureAwait(false) is { } tree
            ? (document, symbol, tree) : null;
}

/// <summary>The symbol at a caret in a library's code the server wrote, as the solution's project the code was written for
/// knows it (a package's or the framework's symbol), with its documentation id: the server holds that code apart from the
/// solution, where <see cref="SymbolAt"/> never reaches it. None where the file is no such code, or the place no symbol.</summary>
public sealed class LibrarySymbolAt : IExtensionWorkspaceMessageHandler<LibraryCaret, SymbolsFound>
{
    public async Task<SymbolsFound> ExecuteAsync(LibraryCaret message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken)
    {
        if (await LibraryCode.DocumentAsync(context.Solution, message.Uri, cancellationToken).ConfigureAwait(false) is not { } document
            || await SymbolNames.AtAsync(document, message.At, cancellationToken).ConfigureAwait(false) is not { } symbol
            || document.Project.Solution.Services.GetService<ISymbolMappingService>() is not { } mapping
            || await mapping.MapSymbolAsync(document, symbol, cancellationToken).ConfigureAwait(false) is not { } mapped)
        {
            return new SymbolsFound([], 0);
        }
        return new SymbolsFound([SymbolNames.Named(mapped.Solution, mapped.Symbol)], 0);
    }
}

/// <summary>Where the symbol at a caret in a library's code the server wrote is declared in that same file: none where the
/// file declares it nowhere, is no such code, or the place is no symbol.</summary>
public sealed class LibraryDeclaredHere : IExtensionWorkspaceMessageHandler<LibraryCaret, LibraryDeclared>
{
    public async Task<LibraryDeclared> ExecuteAsync(LibraryCaret message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken)
    {
        if (await LibraryCode.CaretAsync(context.Solution, message, cancellationToken).ConfigureAwait(false) is not (_, { } symbol, { } tree))
        {
            return new LibraryDeclared([]);
        }
        return new LibraryDeclared([.. symbol.Locations.Where(l => l.SourceTree == tree).Select(l => l.GetLineSpan().Span)
            .Select(span => new UriSpan(message.Uri, new Place(span.Start.Line, span.Start.Character), new Place(span.End.Line, span.End.Character)))]);
    }
}

/// <summary>Every place the symbol at a caret in a library's code the server wrote is declared and used in that file, and every
/// place the solution's own code uses it, the symbol as the project the code was written for knows it (<see cref="LibrarySymbolAt"/>):
/// what Find Usages finds of it from one of those uses, which the server's own answer there, from the code's workspace apart
/// from the solution, never holds. None where the file is no such code, or the place no symbol.</summary>
public sealed class LibraryUsages : IExtensionWorkspaceMessageHandler<LibraryCaret, LibraryDeclared>
{
    public async Task<LibraryDeclared> ExecuteAsync(LibraryCaret message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken)
    {
        if (await LibraryCode.CaretAsync(context.Solution, message, cancellationToken).ConfigureAwait(false) is not ({ } document, { } symbol, { } tree))
        {
            return new LibraryDeclared([]);
        }
        // By the server's own URI of the file, as its answer names the places it finds there.
        string uri = document.GetURI().UriString;
        List<UriSpan> places = [.. symbol.Locations.Where(l => l.SourceTree == tree).Select(l => SpanOf(uri, l))];
        foreach (ReferencedSymbol referenced in await SymbolFinder.FindReferencesAsync(symbol, document.Project.Solution, ImmutableHashSet.Create(document), cancellationToken).ConfigureAwait(false))
        {
            places.AddRange(referenced.Locations.Where(l => !l.IsImplicit).Select(l => SpanOf(uri, l.Location)));
        }
        if (document.Project.Solution.Services.GetService<ISymbolMappingService>() is { } mapping
            && await mapping.MapSymbolAsync(document, symbol, cancellationToken).ConfigureAwait(false) is { } mapped)
        {
            foreach (ReferencedSymbol referenced in await SymbolFinder.FindReferencesAsync(mapped.Symbol, mapped.Solution, cancellationToken).ConfigureAwait(false))
            {
                places.AddRange(referenced.Locations.Where(l => !l.IsImplicit && l.Location.IsInSource).Select(l => SpanOf(l.Document.GetURI().UriString, l.Location)));
            }
        }
        return new LibraryDeclared(places);
    }

    private static UriSpan SpanOf(string uri, Microsoft.CodeAnalysis.Location location)
    {
        LinePositionSpan span = location.GetLineSpan().Span;
        return new UriSpan(uri, new Place(span.Start.Line, span.Start.Character), new Place(span.End.Line, span.End.Character));
    }
}

/// <summary>Where a library's type, or a member of it, that a file names is declared, as Go to Declaration finds it in C#
/// (<see cref="LibraryCode.DeclaredAsync"/>), in the first project holding the file whose compilation has the type; the member
/// its documentation id names, else one of that name and kind the type declares, or one of its extension blocks (a static
/// class's extension property XAML sets), else the type itself.</summary>
public sealed class LibraryDeclaration : IExtensionWorkspaceMessageHandler<LibraryAsked, LibraryDeclared>
{
    public async Task<LibraryDeclared> ExecuteAsync(LibraryAsked message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken)
    {
        Solution solution = context.Solution;
        if (LibraryCode.Writer(solution) is not { } writer || LibraryCode.Options(solution) is not { } options)
        {
            return new LibraryDeclared([]);
        }
        foreach (Project project in XamlCodeDocument.Holding(solution, message.Path))
        {
            if (await project.GetCompilationAsync(cancellationToken).ConfigureAwait(false) is not { } compilation
                || compilation.GetTypeByMetadataName(message.Type) is not { } type)
            {
                continue;
            }
            ISymbol symbol = (message.Id is { } id ? DocumentationCommentId.GetFirstSymbolForDeclarationId(id, compilation) : null)
                ?? type.GetMembers(message.Member ?? string.Empty).FirstOrDefault(m => KindOf(m) == message.Kind)
                ?? type.GetTypeMembers().Where(t => t.IsExtension).SelectMany(t => t.GetMembers(message.Member ?? string.Empty)).FirstOrDefault(m => KindOf(m) == message.Kind)
                ?? (ISymbol)type;
            LspLocation[] places = await LibraryCode.DeclaredAsync(symbol, project, solution.Workspace, writer, options, cancellationToken).ConfigureAwait(false);
            return new LibraryDeclared([.. places.Select(p => new UriSpan(p.DocumentUri.UriString,
                new Place(p.Range.Start.Line, p.Range.Start.Character), new Place(p.Range.End.Line, p.Range.End.Character)))]);
        }
        return new LibraryDeclared([]);
    }

    /// <summary>A member's kind as its documentation id's letter.</summary>
    private static string? KindOf(ISymbol member) => member switch
    {
        IPropertySymbol => "P",
        IFieldSymbol => "F",
        IMethodSymbol => "M",
        IEventSymbol => "E",
        _ => null,
    };
}
