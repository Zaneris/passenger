using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Editing;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Simplification;

namespace Passenger.Roslyn.Extension;

/// <summary>What a call's JSON is read and written by where it is given no source-generated type: the serializer's own
/// defaults, the web's, or options the project's code makes.</summary>
internal enum JsonDefaults
{
    General,
    Web,
    Own,
}

/// <summary>A call that reads or writes JSON through reflection, which nothing published with native AOT or trimmed can
/// rely on, and the overload of it that takes what System.Text.Json's generator wrote for the type instead: found by its
/// shape, the options' parameter giving way to a JsonTypeInfo or a context, so the serializer's own methods, HttpClient's
/// and ASP.NET Core's are read alike. None is found where the types aren't known as it is built (object, dynamic, a type
/// parameter), couldn't be named by a context, or its options can't be followed, or are used by what couldn't go by a
/// context too: the call, or another, would build and then fail.</summary>
internal sealed record JsonCall(InvocationExpressionSyntax Call, ITypeSymbol Type, JsonDefaults Defaults)
{
    private const string Serializer = "System.Text.Json.JsonSerializer";
    private const string OptionsType = Serializer + "Options";
    internal const string DefaultsType = Serializer + "Defaults";
    internal const string ContextType = "System.Text.Json.Serialization.JsonSerializerContext";
    internal const string InfoType = "System.Text.Json.Serialization.Metadata.JsonTypeInfo`1";
    internal const string Resolver = "TypeInfoResolver";

    /// <summary>Each written argument's place among the overload's parameters, in order, null for the options left out.</summary>
    private IReadOnlyList<(int Place, string Name)?> Places { get; init; } = [];

    /// <summary>The overload's parameter the generated type goes to.</summary>
    private (int Place, string Name) Given { get; init; }

    /// <summary>The overload takes a whole context, the type being given beside it.</summary>
    private bool TakesContext { get; init; }

    /// <summary>The first written argument that is the options, for a call whose options the project's code makes.</summary>
    private int OptionsAt { get; init; } = -1;

    /// <summary>Where those options are made.</summary>
    public BaseObjectCreationExpressionSyntax? Making { get; init; }

    /// <summary>The context those options take their types from already.</summary>
    public INamedTypeSymbol? Resolves { get; init; }

    /// <summary>The types other calls read and write by the same options, which know a type from their context alone once they
    /// have one.</summary>
    public IReadOnlyList<ITypeSymbol> Beside { get; init; } = [];

    /// <summary>JsonTypeInfo, open.</summary>
    private INamedTypeSymbol? InfoOf { get; init; }

    /// <summary>Options answer for a type by its name, as they do since .NET 11, in place of a value to be cast.</summary>
    private bool AnswersTyped { get; init; }

    public static JsonCall? Of(SemanticModel model, InvocationExpressionSyntax call, CancellationToken cancel) => Of(model, call, alone: false, cancel);

    /// <summary>The call, and, unless it is asked of <paramref name="alone"/>, those that share its options.</summary>
    private static JsonCall? Of(SemanticModel model, InvocationExpressionSyntax call, bool alone, CancellationToken cancel)
    {
        Compilation compilation = model.Compilation;
        if (model.GetOperation(call, cancel) is not IInvocationOperation { TargetMethod: { IsStatic: true } method } invoked
            || compilation.GetTypeByMetadataName(OptionsType) is not { } options
            || compilation.GetTypeByMetadataName(ContextType) is not { } context
            || compilation.GetTypeByMetadataName(InfoType) is not { } info)
        {
            return null;
        }
        IParameterSymbol? taking = method.Parameters.FirstOrDefault(p => Same(p.Type, options));
        ITypeSymbol? type = method.Arity == 1 ? method.TypeArguments[0]
            : method.Arity == 0 ? invoked.Arguments.Select(a => a.Value).OfType<ITypeOfOperation>().SingleOrDefault()?.TypeOperand : null;
        if (type is null || !IsNamed(type) || HoldsAnything(type, []))
        {
            return null;
        }
        ITypeSymbol wanted = method.Arity == 1 ? info.Construct(type) : context;
        if (Twin(model, call, method, taking, type, wanted) is not var (twin, places) || twin.Parameters.First(p => Same(p.Type, wanted)) is not { } given)
        {
            return null;
        }
        List<(int, string)?> written = [];
        int optionsAt = -1;
        ExpressionSyntax? made = null;
        foreach (ArgumentSyntax argument in call.ArgumentList.Arguments)
        {
            if (invoked.Arguments.FirstOrDefault(a => a.Syntax == argument)?.Parameter is not { } parameter)
            {
                return null;
            }
            if (Same(parameter.Type, options))
            {
                (optionsAt, made) = (written.Count, argument.Expression);
                written.Add(null);
                continue;
            }
            int at = places[parameter.Ordinal];
            written.Add((at, twin.Parameters[at].Name));
        }
        // A receiver written before the dot takes the first parameter's place.
        int shift = invoked.Arguments.Any(a => a.Parameter?.Ordinal == 0 && a.Syntax is not ArgumentSyntax && a.ArgumentKind == ArgumentKind.Explicit) ? 1 : 0;
        JsonCall found = new(call, type, IsWeb(method.ContainingType) ? JsonDefaults.Web : JsonDefaults.General)
        {
            Places = [.. written.Select(w => w is var (at, name) ? (at - shift, name) : ((int, string)?)null)],
            Given = (given.Ordinal - shift, given.Name),
            TakesContext = method.Arity == 0,
            InfoOf = info,
            AnswersTyped = options.GetMembers("GetTypeInfo").OfType<IMethodSymbol>().Any(m => m is { Arity: 1, Parameters: [] }),
        };
        return made is null || made.IsKind(SyntaxKind.NullLiteralExpression) || made.IsKind(SyntaxKind.DefaultLiteralExpression) ? found
            : Followed(model, found with { OptionsAt = optionsAt }, made, options, alone, cancel);
    }

    /// <summary>The overload that takes what was generated: its parameters the call's own in their order, the options left
    /// out, any others it adds having a value of their own; and where each of the call's parameters went.</summary>
    private static (IMethodSymbol Twin, int[] Places)? Twin(SemanticModel model, InvocationExpressionSyntax call, IMethodSymbol method, IParameterSymbol? taking,
        ITypeSymbol type, ITypeSymbol wanted)
    {
        (IMethodSymbol, int[])? best = null;
        int fewest = int.MaxValue;
        foreach (IMethodSymbol other in method.ContainingType.GetMembers(method.Name).OfType<IMethodSymbol>())
        {
            if (!other.IsStatic || other.Arity != method.Arity || !model.IsAccessible(call.SpanStart, other))
            {
                continue;
            }
            IMethodSymbol twin = other.Arity == 1 ? other.Construct(type) : other;
            int[] places = new int[method.Parameters.Length];
            (int next, int given, int added) = (0, 0, 0);
            bool fits = true;
            foreach (IParameterSymbol parameter in twin.Parameters)
            {
                next += next < method.Parameters.Length && method.Parameters[next].Equals(taking, SymbolEqualityComparer.Default) ? 1 : 0;
                if (Same(parameter.Type, wanted))
                {
                    given++;
                }
                else if (next < method.Parameters.Length && Same(parameter.Type, method.Parameters[next].Type) && parameter.RefKind == method.Parameters[next].RefKind)
                {
                    places[next++] = parameter.Ordinal;
                }
                else if (parameter.HasExplicitDefaultValue)
                {
                    added++;
                }
                else
                {
                    fits = false;
                    break;
                }
            }
            next += next < method.Parameters.Length && method.Parameters[next].Equals(taking, SymbolEqualityComparer.Default) ? 1 : 0;
            if (fits && given == 1 && next == method.Parameters.Length && added < fewest)
            {
                (best, fewest) = ((twin, places), added);
            }
        }
        return best;
    }

    /// <summary>A call's options read: the serializer's own two are its defaults, others are followed to where the project
    /// makes them once and for all, which is then given a context to take its types from.</summary>
    private static JsonCall? Followed(SemanticModel model, JsonCall call, ExpressionSyntax written, INamedTypeSymbol options, bool alone, CancellationToken cancel)
    {
        ExpressionSyntax expression = Bare(written);
        if (expression is BaseObjectCreationExpressionSyntax inline && inline.Initializer is null)
        {
            JsonDefaults? defaults = inline.ArgumentList?.Arguments switch
            {
                null or [] => JsonDefaults.General,
                [var only] when model.GetSymbolInfo(only.Expression, cancel).Symbol is IFieldSymbol { ContainingType: { } kinds } kind && kinds.ToDisplayString() == DefaultsType =>
                    kind.Name switch { "General" => JsonDefaults.General, "Web" => JsonDefaults.Web, _ => null },
                _ => null,
            };
            return defaults is { } known ? call with { Defaults = known, OptionsAt = -1 } : Made(model, call, inline, options, cancel);
        }
        if (expression is BaseObjectCreationExpressionSyntax set)
        {
            return Made(model, call, set, options, cancel);
        }
        ISymbol? symbol = model.GetSymbolInfo(expression, cancel).Symbol;
        if (symbol is IPropertySymbol { IsStatic: true } shared && Same(shared.ContainingType, options))
        {
            return shared.Name switch
            {
                "Default" => call with { Defaults = JsonDefaults.General, OptionsAt = -1 },
                "Web" => call with { Defaults = JsonDefaults.Web, OptionsAt = -1 },
                _ => null,
            };
        }
        ExpressionSyntax? value = symbol is ILocalSymbol or IFieldSymbol { IsReadOnly: true } or IPropertySymbol { SetMethod: null } && symbol.DeclaringSyntaxReferences is [var only2]
            ? only2.GetSyntax(cancel) switch
            {
                VariableDeclaratorSyntax { Initializer.Value: { } first } => first,
                PropertyDeclarationSyntax { Initializer.Value: { } first } => first,
                _ => null,
            }
            : null;
        if (value is null || Bare(value) is not BaseObjectCreationExpressionSyntax making || !model.Compilation.ContainsSyntaxTree(making.SyntaxTree))
        {
            return null;
        }
        // One given another resolver, or another value, further on isn't what it was made as.
        SyntaxNode scope = symbol is ILocalSymbol ? making.FirstAncestorOrSelf<MemberDeclarationSyntax>()?.Parent is CompilationUnitSyntax unit ? unit : making.FirstAncestorOrSelf<MemberDeclarationSyntax>()!
            : making.FirstAncestorOrSelf<TypeDeclarationSyntax>()!;
        if (scope.DescendantNodes().OfType<AssignmentExpressionSyntax>().Any(a => SyntaxReads.NameOf(a.Left) is { } set
            && ((set == Resolver && a.Parent is not InitializerExpressionSyntax) || (set == symbol!.Name && a.Left is IdentifierNameSyntax && a.Parent is not InitializerExpressionSyntax)))
            || scope.DescendantNodes().OfType<IdentifierNameSyntax>().Any(n => n.Identifier.ValueText == Resolver + "Chain"))
        {
            return null;
        }
        JsonCall? found = Made(model.SyntaxTree == making.SyntaxTree ? model : model.Compilation.GetSemanticModel(making.SyntaxTree), call, making, options, cancel);
        // Options with a context read and write nothing it isn't told of: each other use of them has to be seen, and be such a call.
        return alone || found is not { Resolves: null } ? found : Sharing(model.Compilation, symbol!, making, scope, cancel) is { } beside ? found with { Beside = beside } : null;
    }

    /// <summary>The types the calls given the same options read and write; null where something else has them (a method they are
    /// handed to, a call of a type no context can name), or may have them where nobody sees.</summary>
    private static IReadOnlyList<ITypeSymbol>? Sharing(Compilation compilation, ISymbol options, BaseObjectCreationExpressionSyntax making, SyntaxNode scope, CancellationToken cancel)
    {
        bool isPrivate = options is ILocalSymbol || options.DeclaredAccessibility == Accessibility.Private;
        // Another project may have what no keyword keeps in this one, and one this project names may have its internals.
        bool isOwn = isPrivate, isInternal = false;
        for (ISymbol? at = options; !isOwn && at is not null and not INamespaceSymbol; at = at.ContainingSymbol)
        {
            isOwn = at.DeclaredAccessibility == Accessibility.Private;
            isInternal |= at.DeclaredAccessibility is Accessibility.Internal or Accessibility.ProtectedAndInternal;
        }
        if (!isOwn && (!isInternal || compilation.Assembly.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == "System.Runtime.CompilerServices.InternalsVisibleToAttribute")))
        {
            return null;
        }
        IEnumerable<SyntaxNode> places = options is ILocalSymbol ? [scope]
            : isPrivate ? options.ContainingType.DeclaringSyntaxReferences.Select(part => part.GetSyntax(cancel)) : compilation.SyntaxTrees.Select(tree => tree.GetRoot(cancel));
        List<ITypeSymbol> types = [];
        foreach (IdentifierNameSyntax name in places.SelectMany(place => place.DescendantNodes()).OfType<IdentifierNameSyntax>().Where(n => n.Identifier.ValueText == options.Name))
        {
            SemanticModel model = compilation.GetSemanticModel(name.SyntaxTree);
            if (!Same(model.GetSymbolInfo(name, cancel).Symbol?.OriginalDefinition, options.OriginalDefinition))
            {
                continue;
            }
            ExpressionSyntax used = name.Parent is MemberAccessExpressionSyntax qualified && qualified.Name == name ? qualified : name;
            while (used.Parent is ParenthesizedExpressionSyntax or PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.SuppressNullableWarningExpression })
            {
                used = (ExpressionSyntax)used.Parent;
            }
            // What is set or read of the options themselves asks them for no type.
            if (used.Parent is MemberAccessExpressionSyntax { Name.Identifier.ValueText: var member } read && read.Expression == used && !member.Contains("Get", StringComparison.Ordinal))
            {
                continue;
            }
            if (used.Parent is not ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax call })
            {
                return null;
            }
            if (call.Expression is IdentifierNameSyntax { Identifier.ValueText: "nameof" })
            {
                continue;
            }
            if (Of(model, call, alone: true, cancel) is not { Making: { } by } sharing || by.SyntaxTree != making.SyntaxTree || by.Span != making.Span)
            {
                return null;
            }
            types.Add(sharing.Type);
        }
        return types;
    }

    private static JsonCall? Made(SemanticModel model, JsonCall call, BaseObjectCreationExpressionSyntax making, INamedTypeSymbol options, CancellationToken cancel)
    {
        if (call.TakesContext || !Same(model.GetTypeInfo(making, cancel).Type, options)
            || making.ArgumentList?.Arguments.Any(a => model.GetTypeInfo(a.Expression, cancel).Type?.ToDisplayString() != DefaultsType) == true)
        {
            return null;
        }
        foreach (AssignmentExpressionSyntax set in making.Initializer?.Expressions.OfType<AssignmentExpressionSyntax>() ?? [])
        {
            if (SyntaxReads.NameOf(set.Left) is Resolver + "Chain")
            {
                return null;
            }
            if (SyntaxReads.NameOf(set.Left) == Resolver)
            {
                return model.GetSymbolInfo(set.Right, cancel).Symbol is IPropertySymbol { Name: "Default", ContainingType: { } resolves } && resolves.BaseType?.ToDisplayString() == ContextType
                    ? call with { Defaults = JsonDefaults.Own, Making = making, Resolves = resolves } : null;
            }
        }
        return call with { Defaults = JsonDefaults.Own, Making = making };
    }

    /// <summary>The call written anew: what <paramref name="context"/> generated for its type in the options' place, or, for
    /// options of the project's own, what those answer for it, so all they set still holds.</summary>
    public SyntaxNode Written(InvocationExpressionSyntax now, SyntaxGenerator write, ExpressionSyntax context, string property)
    {
        SeparatedSyntaxList<ArgumentSyntax> were = now.ArgumentList.Arguments;
        ExpressionSyntax value = OptionsAt < 0 || TakesContext ? Member(context, "Default") : Answered(were[OptionsAt].Expression, write);
        if (OptionsAt < 0 && !TakesContext)
        {
            value = Member(value, property);
        }
        List<(ArgumentSyntax Argument, int Place, string Name)> list = [];
        for (int i = 0; i < were.Count; i++)
        {
            if (Places[i] is var (place, name))
            {
                list.Add((were[i], place, name));
            }
        }
        int at = list.FindLastIndex(a => a.Place < Given.Place) + 1;
        list.Insert(at, (SyntaxFactory.Argument(value), Given.Place, Given.Name));
        List<SyntaxNodeOrToken> written = [];
        for (int i = 0; i < list.Count; i++)
        {
            (ArgumentSyntax argument, int place, string name) = list[i];
            // Named where it no longer stands at its own place, or was; after one that is named, any other has to be.
            argument = i == place && argument.NameColon is null && list.Take(i).All(a => a.Argument.NameColon is null) ? argument
                : argument.WithoutLeadingTrivia().WithNameColon(SyntaxFactory.NameColon(name).WithTrailingTrivia(SyntaxFactory.Space)).WithLeadingTrivia(argument.GetLeadingTrivia());
            list[i] = (argument, place, name);
            if (i > 0)
            {
                written.Add(SyntaxFactory.Token(SyntaxKind.CommaToken).WithTrailingTrivia(Separated(were, argument) ? SyntaxFactory.TriviaList() : [SyntaxFactory.Space]));
            }
            written.Add(argument);
        }
        ExpressionSyntax called = now.Expression switch
        {
            MemberAccessExpressionSyntax { Name: GenericNameSyntax generic } access => access.WithName(SyntaxFactory.IdentifierName(generic.Identifier).WithTriviaFrom(generic)),
            MemberBindingExpressionSyntax { Name: GenericNameSyntax generic } bound => bound.WithName(SyntaxFactory.IdentifierName(generic.Identifier).WithTriviaFrom(generic)),
            GenericNameSyntax generic => SyntaxFactory.IdentifierName(generic.Identifier).WithTriviaFrom(generic),
            _ => now.Expression,
        };
        return now.WithExpression(called).WithArgumentList(now.ArgumentList.WithArguments(SyntaxFactory.SeparatedList<ArgumentSyntax>(SyntaxFactory.NodeOrTokenList(written))));
    }

    /// <summary>An argument on a line of its own stays there: it needs no space after the comma before it.</summary>
    private static bool Separated(SeparatedSyntaxList<ArgumentSyntax> were, ArgumentSyntax argument) =>
        argument.GetLeadingTrivia().Any(t => t.IsKind(SyntaxKind.EndOfLineTrivia) || t.IsKind(SyntaxKind.WhitespaceTrivia))
        && were.GetSeparators().Any(s => s.TrailingTrivia.Any(t => t.IsKind(SyntaxKind.EndOfLineTrivia)));

    /// <summary>What options answer for the type.</summary>
    private ExpressionSyntax Answered(ExpressionSyntax options, SyntaxGenerator write)
    {
        TypeSyntax type = Named(write, Type);
        ExpressionSyntax asked = Bare(options) is ImplicitObjectCreationExpressionSyntax made
            ? SyntaxFactory.ObjectCreationExpression(SyntaxFactory.Token(SyntaxKind.NewKeyword).WithTrailingTrivia(SyntaxFactory.Space), SyntaxFactory.IdentifierName("JsonSerializerOptions"), made.ArgumentList, made.Initializer)
            : options.WithoutTrivia();
        if (AnswersTyped)
        {
            return SyntaxFactory.InvocationExpression(SyntaxFactory.MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, asked, SyntaxFactory.GenericName(SyntaxFactory.Identifier("GetTypeInfo"),
                SyntaxFactory.TypeArgumentList([type]))));
        }
        InvocationExpressionSyntax info = SyntaxFactory.InvocationExpression(Member(asked, "GetTypeInfo"),
            SyntaxFactory.ArgumentList([SyntaxFactory.Argument(TypeOf(write, Type))]));
        return SyntaxFactory.CastExpression(Named(write, InfoOf!.Construct(Type)), info);
    }

    /// <summary>The options' making given the context to take its types from.</summary>
    public static SyntaxNode Resolving(BaseObjectCreationExpressionSyntax making, ExpressionSyntax context)
    {
        SyntaxToken equals = SyntaxFactory.Token(SyntaxKind.EqualsToken).WithLeadingTrivia(SyntaxFactory.Space).WithTrailingTrivia(SyntaxFactory.Space);
        ExpressionSyntax set = SyntaxFactory.AssignmentExpression(SyntaxKind.SimpleAssignmentExpression, SyntaxFactory.IdentifierName(Resolver), equals, Member(context, "Default"));
        if (making.Initializer is not { Expressions: { Count: > 0 } before } initializer)
        {
            InitializerExpressionSyntax made = SyntaxFactory.InitializerExpression(SyntaxKind.ObjectInitializerExpression,
                SyntaxFactory.Token(SyntaxKind.OpenBraceToken).WithLeadingTrivia(SyntaxFactory.Space).WithTrailingTrivia(SyntaxFactory.Space), [set],
                SyntaxFactory.Token(SyntaxKind.CloseBraceToken).WithLeadingTrivia(SyntaxFactory.Space)).WithTrailingTrivia(making.GetTrailingTrivia());
            return making.WithoutTrailingTrivia().WithInitializer(made);
        }
        SyntaxNodeOrTokenList list = before.GetWithSeparators();
        ExpressionSyntax last = before[^1];
        bool lines = last.GetLeadingTrivia().Any(t => t.IsKind(SyntaxKind.WhitespaceTrivia));
        set = lines ? set.WithLeadingTrivia(last.GetLeadingTrivia().Where(t => t.IsKind(SyntaxKind.WhitespaceTrivia))) : set;
        if (before.SeparatorCount == before.Count)
        {
            return making.WithInitializer(initializer.WithExpressions(SyntaxFactory.SeparatedList<ExpressionSyntax>(
                list.Add(set).Add(SyntaxFactory.Token(SyntaxKind.CommaToken).WithTrailingTrivia(list[^1].GetTrailingTrivia())))));
        }
        SyntaxTriviaList after = last.GetTrailingTrivia();
        SyntaxToken comma = SyntaxFactory.Token(SyntaxKind.CommaToken).WithTrailingTrivia(lines ? after : [SyntaxFactory.Space]);
        return making.WithInitializer(initializer.WithExpressions(SyntaxFactory.SeparatedList<ExpressionSyntax>(
            list.Replace(list[^1], last.WithoutTrailingTrivia()).Add(comma).Add(set.WithTrailingTrivia(after)))));
    }

    /// <summary>A type as code names it, with the using it needs.</summary>
    public static TypeSyntax Named(SyntaxGenerator write, ITypeSymbol type) =>
        (TypeSyntax)write.TypeExpression(type).WithAdditionalAnnotations(Simplifier.AddImportsAnnotation, Simplifier.Annotation);

    /// <summary>The typeof of a type, which C# takes of a reference type only without the '?' of one that may be null.</summary>
    public static TypeOfExpressionSyntax TypeOf(SyntaxGenerator write, ITypeSymbol type) =>
        SyntaxFactory.TypeOfExpression(Named(write, type.IsReferenceType ? type.WithNullableAnnotation(NullableAnnotation.NotAnnotated) : type));

    private static ExpressionSyntax Member(ExpressionSyntax of, string name) =>
        SyntaxFactory.MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, of, SyntaxFactory.IdentifierName(name));

    private static ExpressionSyntax Bare(ExpressionSyntax expression) => expression switch
    {
        ParenthesizedExpressionSyntax held => Bare(held.Expression),
        PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.SuppressNullableWarningExpression } sure => Bare(sure.Operand),
        _ => expression,
    };

    /// <summary>HttpClient's and ASP.NET Core's own calls read and write the web's way.</summary>
    private static bool IsWeb(INamedTypeSymbol type) => type.ContainingNamespace.ToDisplayString() is "System.Net.Http.Json" or "Microsoft.AspNetCore.Http";

    private static bool Same(ISymbol? one, ISymbol? other) => SymbolEqualityComparer.Default.Equals(one, other);

    /// <summary>Whether a context elsewhere in the project can name a type.</summary>
    public static bool IsNamed(ITypeSymbol type) => type switch
    {
        IArrayTypeSymbol array => IsNamed(array.ElementType),
        INamedTypeSymbol { IsAnonymousType: false, IsRefLikeType: false, IsFileLocal: false, TypeKind: not (TypeKind.Error or TypeKind.Delegate or TypeKind.Dynamic), SpecialType: not SpecialType.System_Object } named =>
            named.DeclaredAccessibility is Accessibility.Public or Accessibility.Internal or Accessibility.ProtectedOrInternal or Accessibility.NotApplicable
            && named.TypeArguments.All(IsNamed) && (named.ContainingType is not { } outer || IsNamed(outer)),
        _ => false,
    };

    /// <summary>Whether what is written holds a value of any type at all, whose own type no context could have been told of.</summary>
    private static bool HoldsAnything(ITypeSymbol type, HashSet<ITypeSymbol> seen)
    {
        if (type.SpecialType == SpecialType.System_Object || type.TypeKind == TypeKind.Dynamic)
        {
            return true;
        }
        if (type is IArrayTypeSymbol array)
        {
            return HoldsAnything(array.ElementType, seen);
        }
        if (type is not INamedTypeSymbol named || !seen.Add(type))
        {
            return false;
        }
        if (named.TypeArguments.Any(a => HoldsAnything(a, seen)))
        {
            return true;
        }
        for (INamedTypeSymbol? at = named; at is not null && at.Locations.Any(l => l.IsInSource); at = at.BaseType)
        {
            if (at.GetMembers().OfType<IPropertySymbol>().Any(p => p is { IsStatic: false, IsIndexer: false, DeclaredAccessibility: Accessibility.Public }
                && !p.GetAttributes().Any(a => a.AttributeClass?.Name == "JsonIgnoreAttribute") && HoldsAnything(p.Type, seen)))
            {
                return true;
            }
        }
        return false;
    }
}
