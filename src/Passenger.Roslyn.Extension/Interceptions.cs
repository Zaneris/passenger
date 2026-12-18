using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Extensions;
using Microsoft.CodeAnalysis.Shared.Extensions;
using Microsoft.CodeAnalysis.Text;
using static Passenger.Roslyn.Extension.SyntaxReads;

namespace Passenger.Roslyn.Extension;

/// <summary>The calls of a document an interceptor takes the place of (<see cref="InterceptionsAsked"/>), as the compiler
/// binds them: where each ends the name it is called by, or the interceptor of the one whose name holds a place. A project
/// whose own code holds none of the namespaces it opts in has none, its calls never walked: every project on .NET 10 opts
/// in the validation generator's, which most never write.</summary>
public sealed class Interceptions : IExtensionDocumentMessageHandler<InterceptionsAsked, InterceptionsFound>
{
    /// <summary>The features that let a project's code be intercepted, each naming the namespaces whose methods may: C# 13's,
    /// and the preview's before it.</summary>
    private static readonly string[] Opted = ["InterceptorsNamespaces", "InterceptorsPreviewNamespaces"];

    public async Task<InterceptionsFound> ExecuteAsync(InterceptionsAsked message, ExtensionDocumentMessageContext context, CancellationToken cancellationToken)
    {
        Document document = context.Document();
        if (document.Project.ParseOptions is not CSharpParseOptions options || await document.Project.GetCompilationAsync(cancellationToken).ConfigureAwait(false) is not { } compilation
            || !Intercepts(compilation, options) || await BoundAsync(document, cancellationToken).ConfigureAwait(false) is not ({ } root, { } model))
        {
            return new InterceptionsFound([]);
        }
        SourceText text = await document.GetTextAsync(cancellationToken).ConfigureAwait(false);
        if (message.At is { } place)
        {
            return MadeCode.OffsetOf(text, new LinePosition(place.Line, place.Character)) is { } position && CallNamedAt(root, position) is { } call
                && model.GetInterceptorMethod(call, cancellationToken) is { } interceptor && CalledName(call) is { } name
                ? new InterceptionsFound([PlaceAt(text, name.Span.End)], Of(interceptor, cancellationToken))
                : new InterceptionsFound([]);
        }
        List<int> found = [];
        foreach (InvocationExpressionSyntax call in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (CalledName(call) is { } name && model.GetInterceptorMethod(call, cancellationToken) is not null)
            {
                found.Add(name.Span.End);
            }
        }
        // In the order written: a call is met before the call it is made on (A().B()'s B before A).
        found.Sort();
        return new InterceptionsFound([.. found.Select(end => PlaceAt(text, end))]);
    }

    /// <summary>Whether a project's code may be intercepted at all: C# whose parse options opt in a namespace its own code
    /// (a generator's included) declares, where alone the compiler looks for interceptors, or "global", every namespace.</summary>
    private static bool Intercepts(Compilation compilation, CSharpParseOptions options) =>
        Opted.Any(feature => options.Features.TryGetValue(feature, out string? names)
            && names.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Any(name => name == "global" || Declares(compilation.SourceModule.GlobalNamespace, name)));

    /// <summary>Whether a namespace of the source holds a namespace by its dotted name.</summary>
    private static bool Declares(INamespaceSymbol global, string name)
    {
        INamespaceSymbol? at = global;
        foreach (string part in name.Split('.'))
        {
            at = at.GetMembers(part).OfType<INamespaceSymbol>().FirstOrDefault();
            if (at is null)
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>The call whose name, type arguments and all, holds a position or ends at it, where an intercepted call's
    /// mark stands; null in its arguments, or the trivia after its name.</summary>
    private static InvocationExpressionSyntax? CallNamedAt(SyntaxNode root, int position) =>
        root.FindToken(position).Parent?.AncestorsAndSelf().OfType<InvocationExpressionSyntax>()
            .FirstOrDefault(call => CalledName(call) is { } name && name.Span.Start <= position && position <= name.Span.End);

    /// <summary>An interceptor as a card names it: its type and name, no namespace or parameters, which a generator's
    /// numbered methods (MapGet0, MapGet1) make long and tell nothing apart.</summary>
    private static readonly SymbolDisplayFormat Named = new(typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameOnly,
        memberOptions: SymbolDisplayMemberOptions.IncludeContainingType);

    /// <summary>The interceptor with its key, and <see cref="Named"/>'s parts coloured as code, its type and its name each
    /// leading to its declaration, as a hover's signature does.</summary>
    private static Interceptor Of(IMethodSymbol interceptor, CancellationToken cancel)
    {
        string key = SymbolKey.CreateString(interceptor, cancel);
        ImmutableArray<SymbolDisplayPart> parts = interceptor.ToDisplayParts(Named);
        return new Interceptor(key, [.. parts.Zip(parts.ToTaggedText(), (part, tagged) => CodeCards.Part(tagged.Tag.ToClassificationTypeName(), tagged.Text,
            part.Symbol is not { } named ? null : SymbolEqualityComparer.Default.Equals(named, interceptor) ? key : SymbolKey.CreateString(named, cancel)))]);
    }
}
