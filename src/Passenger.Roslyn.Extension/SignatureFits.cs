using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Shared.Extensions;
using Microsoft.CodeAnalysis.SignatureHelp;

namespace Passenger.Roslyn.Extension;

/// <summary>Which of a call's signatures still fit the arguments it has so far, and the parameter the caret's argument
/// fills in each, as C# binds arguments: by name where one is named, else by place, the rest of a <c>params</c> list in its
/// last parameter. An argument fits a parameter it converts to implicitly as written (a constant to a smaller number, an
/// interpolated string to its handler), a <c>params</c> list's parameter also where it converts to the list's element; one
/// whose type is not known yet (empty, typed partway, a lambda, <c>null</c>) or a parameter of a type still to be inferred
/// is no evidence either way, so the signature still fits, as is what a call whose bracket is still open reads past the
/// caret; brackets with nothing in them fit a signature of no parameters too. Read from the signatures Roslyn's signature
/// help gives, in its order, each keeping its symbol's key.</summary>
internal static class SignatureFits
{
    /// <summary>Where the innermost body of statements a place is in begins, of those a call's arguments can hold (a lambda's,
    /// an anonymous method's), and whether anything with signatures to show may be open round the place inside it; null in
    /// none. The signature of a call whose arguments hold the body says nothing of the statements written in it.</summary>
    public static (int Start, bool Opens)? BodyAt(SyntaxNode root, int position)
    {
        bool opens = false;
        for (SyntaxNode? node = root.FindTokenOnLeftOfPosition(position).Parent; node is not null; node = node.Parent)
        {
            if (node is BlockSyntax { Parent: AnonymousFunctionExpressionSyntax } && Holds(node))
            {
                return (node.SpanStart, opens);
            }
            opens |= node is BaseArgumentListSyntax or AttributeArgumentListSyntax or TypeArgumentListSyntax or TupleExpressionSyntax
                or ParenthesizedExpressionSyntax or InitializerExpressionSyntax && Holds(node);
        }
        return null;

        bool Holds(SyntaxNode bracketed) => position > bracketed.SpanStart
            && bracketed.GetLastToken(includeZeroWidth: true) is var close && (close.IsMissing || position <= close.SpanStart);
    }

    /// <summary>Each signature's fit, the parameter the caret's argument fills there (-1 for none) and whether the call as
    /// written binds to it, in the order the server lists them; null where the call or a signature's parameters can't be read.</summary>
    public static async Task<(bool Fits, int Parameter, bool Bound)[]?> OfAsync(Document document, int position, SignatureHelpItems items, CancellationToken cancellationToken)
    {
        if (await SyntaxReads.BoundAsync(document, cancellationToken).ConfigureAwait(false) is not ({ } root, { } model) || position > root.FullSpan.End
            || root.FindToken(position).Parent?.AncestorsAndSelf().OfType<BaseArgumentListSyntax>()
                .FirstOrDefault(l => l.Span.IntersectsWith(items.ApplicableSpan)) is not { } list)
        {
            return null;
        }
        // The place the caret's argument stands at, past the arguments written where it follows the last comma.
        int at = list.Arguments.GetSeparators().Count(comma => comma.SpanStart < position);
        Argument[] arguments = Arguments(model, list, (at, position), cancellationToken);
        if (arguments.Length <= at)
        {
            arguments = [.. arguments, .. Enumerable.Repeat(new Argument(null, null, null), at + 1 - arguments.Length)];
        }
        bool unwritten = Unwritten(list, position);
        ISymbol? bound = list.Parent is { } call ? model.GetSymbolInfo(call, cancellationToken).Symbol?.OriginalDefinition : null;
        (bool, int, bool)[] fits = new (bool, int, bool)[items.Items.Count];
        for (int i = 0; i < fits.Length; i++)
        {
            if (Parameters(items.Items[i], model.Compilation, cancellationToken) is not ({ } symbol, { } parameters))
            {
                return null;
            }
            (bool fit, int filled) = Fit(model, parameters, arguments, at, items.ArgumentName, unwritten);
            fits[i] = (fit, filled, SymbolEqualityComparer.Default.Equals(symbol.OriginalDefinition, bound));
        }
        return fits;
    }

    /// <summary>Whether each of a name's overloads fits the arguments of the call the name at <paramref name="position"/> makes
    /// (a call's name completed again); each fits where it makes none.</summary>
    public static async Task<bool[]> OfNameAsync(Document document, int position, IReadOnlyList<IMethodSymbol> overloads, CancellationToken cancellationToken)
    {
        bool[] fits = [.. overloads.Select(_ => true)];
        if (await SyntaxReads.BoundAsync(document, cancellationToken).ConfigureAwait(false) is not ({ } root, { } model) || position > root.FullSpan.End)
        {
            return fits;
        }
        SyntaxToken name = root.FindToken(position);
        if (name.Parent is not SimpleNameSyntax && position > 0)
        {
            name = root.FindToken(position - 1);
        }
        if (name.Parent is not SimpleNameSyntax called
            || called.AncestorsAndSelf().TakeWhile(n => n is ExpressionSyntax).OfType<InvocationExpressionSyntax>().FirstOrDefault() is not { } call
            || !call.Expression.Span.Contains(called.Span))
        {
            return fits;
        }
        Argument[] arguments = Arguments(model, call.ArgumentList, null, cancellationToken);
        for (int i = 0; i < fits.Length; i++)
        {
            fits[i] = Fit(model, [.. overloads[i].Parameters], arguments, -1, null).Fits;
        }
        return fits;
    }

    /// <summary>An argument of a call as it binds: its name where it is named, what is written for it as a value (none for
    /// one passed by reference, whose type must match), and its type where one is known.</summary>
    private sealed record Argument(string? Name, ExpressionSyntax? Value, ITypeSymbol? Type);

    /// <summary>Whether nothing is written in a call's brackets as far as anything is read of them: to their close, or to
    /// the caret where they are still open, all past it being the code that follows. Its one place then holds no argument,
    /// so a signature of no parameters fits it as well as any.</summary>
    private static bool Unwritten(BaseArgumentListSyntax list, int position)
    {
        (SyntaxToken open, SyntaxToken close) = list switch
        {
            ArgumentListSyntax call => (call.OpenParenToken, call.CloseParenToken),
            BracketedArgumentListSyntax index => (index.OpenBracketToken, index.CloseBracketToken),
            _ => (default, default),
        };
        int end = close.IsMissing || close == default ? position : close.SpanStart;
        return list.DescendantTokens().All(token => token == open || token == close || token.IsMissing || token.SpanStart >= end);
    }

    /// <summary>A call's arguments, read as far as the caret where one is given (the place of its argument and its offset):
    /// what the caret's argument holds past the caret is no evidence of its type, nor are the arguments after it where the
    /// call's bracket is still open, since they are the code that follows the call, read as its arguments.</summary>
    private static Argument[] Arguments(SemanticModel model, BaseArgumentListSyntax list, (int At, int Offset)? caret, CancellationToken cancellationToken)
    {
        bool open = list switch
        {
            ArgumentListSyntax call => call.CloseParenToken.IsMissing,
            BracketedArgumentListSyntax index => index.CloseBracketToken.IsMissing,
            _ => false,
        };
        List<Argument> read = [];
        for (int k = 0; k < list.Arguments.Count && !(open && caret is { } after && k > after.At); k++)
        {
            ArgumentSyntax argument = list.Arguments[k];
            bool unread = argument.Expression.IsMissing || (caret is { } at && k == at.At && argument.Expression.Span.End > at.Offset);
            read.Add(new Argument(argument.NameColon?.Name.Identifier.ValueText,
                unread || !argument.RefKindKeyword.IsKind(SyntaxKind.None) ? null : argument.Expression,
                unread ? null : model.GetTypeInfo(argument.Expression, cancellationToken).Type));
        }
        return [.. read];
    }

    /// <summary>A signature's symbol, which its key names, and its parameters, as many as it shows; null where it keeps none.</summary>
    private static (ISymbol Symbol, IParameterSymbol[] Parameters)? Parameters(SignatureHelpItem item, Compilation compilation, CancellationToken cancellationToken)
    {
        ISymbol? symbol = item is AbstractSignatureHelpProvider.SymbolKeySignatureHelpItem { SymbolKey: { } key }
            ? key.Resolve(compilation, cancellationToken: cancellationToken).Symbol
            : null;
        ImmutableArray<IParameterSymbol>? parameters = symbol switch
        {
            IMethodSymbol method => method.Parameters,
            IPropertySymbol indexer => indexer.Parameters,
            INamedTypeSymbol { DelegateInvokeMethod: { } invoke } => invoke.Parameters,
            _ => null,
        };
        return symbol is not null && parameters is { } known && known.Length == item.Parameters.Length ? (symbol, [.. known]) : null;
    }

    /// <summary>Whether a signature fits the arguments and the parameter the caret's (<paramref name="at"/>) fills; one
    /// <paramref name="unwritten"/> fills the first parameter where there is one and is no argument where there is none.</summary>
    private static (bool Fits, int Parameter) Fit(SemanticModel model, IParameterSymbol[] parameters, Argument[] arguments, int at, string? named,
        bool unwritten = false)
    {
        int filled = -1;
        for (int k = 0; k < arguments.Length; k++)
        {
            (string? name, ExpressionSyntax? value, ITypeSymbol? type) = arguments[k];
            name ??= k == at ? named : null;
            int place = name is not null ? Array.FindIndex(parameters, p => p.Name == name)
                : k < parameters.Length ? k
                : parameters.Length > 0 && parameters[^1].IsParams ? parameters.Length - 1
                : -1;
            if (place < 0 && k == at && unwritten)
            {
                continue;
            }
            if (place < 0)
            {
                return (false, -1);
            }
            if (k == at)
            {
                filled = place;
            }
            if (type is null or { TypeKind: TypeKind.Error } || !Fixed(parameters[place].Type))
            {
                continue;
            }
            ITypeSymbol wanted = parameters[place].Type;
            if (!Converts(model, value, type, wanted)
                && !(parameters[place].IsParams && ElementOf(model.Compilation, wanted) is { } element && Converts(model, value, type, element)))
            {
                return (false, -1);
            }
        }
        return (true, filled);
    }

    /// <summary>Whether an argument converts to a type implicitly: as written where it is passed as a value, an interpolated
    /// string to any handler of one, else by its type.</summary>
    private static bool Converts(SemanticModel model, ExpressionSyntax? value, ITypeSymbol type, ITypeSymbol to) =>
        value is not null
            ? model.ClassifyConversion(value, to).IsImplicit || (value is InterpolatedStringExpressionSyntax && to.GetAttributes().Any(IsHandlerMark))
            : model.Compilation.ClassifyCommonConversion(type, to).IsImplicit;

    /// <summary>Whether an attribute marks its type an interpolated string handler.</summary>
    private static bool IsHandlerMark(AttributeData attribute) =>
        attribute.AttributeClass?.ToDisplayString() == "System.Runtime.CompilerServices.InterpolatedStringHandlerAttribute";

    /// <summary>What a <c>params</c> list of a type takes each of: an array's elements, a span's, or what the collection
    /// enumerates; null for a type that enumerates nothing it names.</summary>
    private static ITypeSymbol? ElementOf(Compilation compilation, ITypeSymbol list) => list switch
    {
        IArrayTypeSymbol array => array.ElementType,
        INamedTypeSymbol { TypeArguments: [var element] } named when SymbolEqualityComparer.Default.Equals(named.OriginalDefinition, compilation.GetTypeByMetadataName("System.Span`1"))
            || SymbolEqualityComparer.Default.Equals(named.OriginalDefinition, compilation.GetTypeByMetadataName("System.ReadOnlySpan`1"))
            || named.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T => element,
        INamedTypeSymbol named => named.AllInterfaces.FirstOrDefault(i => i.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T)?.TypeArguments[0],
        _ => null,
    };

    /// <summary>Whether a type is known as it stands, none of it a type parameter still to be inferred.</summary>
    private static bool Fixed(ITypeSymbol type) => type switch
    {
        ITypeParameterSymbol => false,
        IArrayTypeSymbol array => Fixed(array.ElementType),
        IPointerTypeSymbol pointer => Fixed(pointer.PointedAtType),
        INamedTypeSymbol named => named.TypeArguments.All(Fixed),
        _ => true,
    };
}
