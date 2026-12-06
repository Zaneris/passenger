using System.Collections.Immutable;
using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Editing;
using Microsoft.CodeAnalysis.FindSymbols;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Rename;
using Microsoft.CodeAnalysis.Text;
using Passenger.Core;
using Passenger.Languages.CSharp;
using static Passenger.Roslyn.Extension.RefactoringChecks;
using static Passenger.Roslyn.Extension.SyntaxReads;

namespace Passenger.Roslyn.Extension;

/// <summary>Change Signature: a method's or constructor's parameters added, removed, reordered, renamed or
/// retyped, its return type and name changed, through every declaration in its hierarchy (what it overrides and
/// implements, and what overrides and implements it) and every call, each call's arguments following their parameters
/// and passing a new one's value. Parameters and the method are renamed by Roslyn's Renamer, which resolves conflicts.</summary>
internal static class Signatures
{
    public static async Task<Signature> DescribeAsync(Document document, Place at, CancellationToken cancel)
    {
        (IMethodSymbol? method, Wording? problem) = await FindAsync(document, at, cancel).ConfigureAwait(false);
        if (method is not null && (await DeclarationsAsync(method, cancel).ConfigureAwait(false)).FirstOrDefault() is { } declaration)
        {
            return SignatureOf(method, declaration);
        }
        problem ??= Wordings.SignatureOfParameters(Describe(method!));
        return new Signature(problem, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, [], false);
    }

    public static async Task<Refactored> ChangeAsync(Document document, SignatureChange change, CancellationToken cancel)
    {
        (IMethodSymbol? method, Wording? problem) = await FindAsync(document, change.At, cancel).ConfigureAwait(false);
        if (method is null)
        {
            return Changes.Refused(problem!);
        }
        if ((await DeclarationsAsync(method, cancel).ConfigureAwait(false)).FirstOrDefault() is not { } declaration)
        {
            return Changes.Refused(Wordings.SignatureOfParameters(Describe(method)));
        }
        Signature was = SignatureOf(method, declaration);
        if (RefactoringChecks.WhyNotSignature(was, change.Name, change.ReturnType, change.Parameters) is { } wrong)
        {
            return Changes.Refused(wrong);
        }
        IReadOnlyList<Parameter> original = was.Parameters;
        Solution before = document.Project.Solution;
        List<IMethodSymbol> family = await FamilyAsync(method, before, cancel).ConfigureAwait(false);
        if (family.FirstOrDefault(m => !m.Locations.Any(l => l.IsInSource)) is { } outside)
        {
            return Changes.Refused(outside.ContainingType.TypeKind == TypeKind.Interface
                ? Wordings.SignatureImplementsOutside(Describe(method), Describe(outside))
                : Wordings.SignatureOverridesOutside(Describe(method), Describe(outside)));
        }
        foreach (IMethodSymbol member in family)
        {
            if ((await DeclarationsAsync(member, cancel).ConfigureAwait(false)).Count == 0)
            {
                return Changes.Refused(Wordings.SignatureOfParameters(Describe(member)));
            }
        }
        if (await ClashAsync(before, family, change, cancel).ConfigureAwait(false) is { } clash)
        {
            return Changes.Refused(clash);
        }
        List<MethodId> members = [.. family.Select(m => Identify(before, m))];
        Solution solution = await RenameParametersAsync(before, members, change, cancel).ConfigureAwait(false);
        SyntaxAnnotation marker = new();
        (solution, IReadOnlyList<UseLeft> left) = await RestructureAsync(before, solution, members, Identify(before, method), original, change, marker, cancel).ConfigureAwait(false);
        if (method.MethodKind == MethodKind.Ordinary && change.Name != method.Name)
        {
            solution = await RenameMethodAsync(solution, marker, change.Name, cancel).ConfigureAwait(false);
        }
        return (await Changes.BetweenAsync(before, solution, cancel).ConfigureAwait(false)) with { Left = left };
    }

    /// <summary>The method or constructor at a place: the one named there, declared or called (a constructor by the type
    /// a new names, or by base and this), else the one whose declaration holds the caret.</summary>
    private static async Task<(IMethodSymbol? Method, Wording? Problem)> FindAsync(Document document, Place at, CancellationToken cancel)
    {
        int offset = await Changes.OffsetAsync(document, at, cancel).ConfigureAwait(false);
        (SyntaxNode root, SemanticModel model, SyntaxToken token) = await Changes.TokenAtAsync(document, offset, cancel).ConfigureAwait(false);
        ISymbol? found = null;
        if (token.Parent is { } parent)
        {
            if (Called(parent) is { } call)
            {
                found = model.GetSymbolInfo(call, cancel) is { } info ? info.Symbol ?? info.CandidateSymbols.FirstOrDefault() : null;
            }
            else if (parent is BaseMethodDeclarationSyntax declared)
            {
                found = model.GetDeclaredSymbol(declared, cancel);
            }
        }
        found ??= token.Parent?.AncestorsAndSelf().OfType<BaseMethodDeclarationSyntax>().FirstOrDefault() is { } around ? model.GetDeclaredSymbol(around, cancel) : null;
        if (found is not IMethodSymbol method || method.MethodKind is not (MethodKind.Ordinary or MethodKind.Constructor or MethodKind.ReducedExtension))
        {
            return (null, Wordings.NoMethodHere);
        }
        method = (method.ReducedFrom ?? method).OriginalDefinition;
        if (!method.Locations.Any(l => l.IsInSource))
        {
            return (null, Wordings.SignatureOutsideSolution(Describe(method)));
        }
        return (method, null);
    }

    /// <summary>The call a name or keyword is the callee of: an invocation, an object creation (by its type's name or
    /// new), a constructor initializer's base or this, or a primary constructor's base type.</summary>
    private static SyntaxNode? Called(SyntaxNode name)
    {
        SyntaxNode node = name;
        while (node.Parent is QualifiedNameSyntax qualified && qualified.Right == node
            || node.Parent is MemberAccessExpressionSyntax access && access.Name == node
            || node.Parent is MemberBindingExpressionSyntax binding && binding.Name == node
            || node.Parent is AliasQualifiedNameSyntax alias && alias.Name == node)
        {
            node = node.Parent;
        }
        return node switch
        {
            BaseObjectCreationExpressionSyntax or ConstructorInitializerSyntax => node,
            _ => node.Parent switch
            {
                InvocationExpressionSyntax invocation when invocation.Expression == node => invocation,
                ObjectCreationExpressionSyntax creation when creation.Type == node => creation,
                PrimaryConstructorBaseTypeSyntax primary when primary.Type == node => primary,
                _ => null,
            },
        };
    }

    /// <summary>The method's declarations that carry its parameters (a partial method's two): none for one declared by a
    /// record's or type's own parameters.</summary>
    private static async Task<IReadOnlyList<BaseMethodDeclarationSyntax>> DeclarationsAsync(IMethodSymbol method, CancellationToken cancel)
    {
        List<BaseMethodDeclarationSyntax> declarations = [];
        foreach (SyntaxReference reference in method.DeclaringSyntaxReferences)
        {
            if (await reference.GetSyntaxAsync(cancel).ConfigureAwait(false) is BaseMethodDeclarationSyntax declaration)
            {
                declarations.Add(declaration);
            }
        }
        return declarations;
    }

    /// <summary>A method or constructor as Change Signature describes it, from the declaration that carries its parameters.</summary>
    private static Signature SignatureOf(IMethodSymbol method, BaseMethodDeclarationSyntax declaration) =>
        new(null, method.MethodKind == MethodKind.Constructor ? "constructor" : "method", method.ContainingType.Name,
            string.Join(" ", declaration.Modifiers.Select(m => m.Text)),
            method.MethodKind == MethodKind.Constructor ? method.ContainingType.Name : method.Name,
            declaration is MethodDeclarationSyntax named ? named.ReturnType.ToString() : string.Empty,
            [.. declaration.ParameterList.Parameters.Select(ParameterOf)], method.IsExtensionMethod);

    private static Parameter ParameterOf(ParameterSyntax parameter) => new(
        string.Join(" ", parameter.Modifiers.Select(m => m.Text)),
        parameter.Type?.ToString() ?? string.Empty,
        parameter.Identifier.ValueText,
        parameter.Default?.Value.ToString() ?? string.Empty);

    /// <summary>The method and every method its signature is tied to: what it overrides and implements, and what overrides
    /// and implements those, as far as they go both ways. A constructor stands alone.</summary>
    private static async Task<List<IMethodSymbol>> FamilyAsync(IMethodSymbol method, Solution solution, CancellationToken cancel)
    {
        HashSet<IMethodSymbol> family = new(SymbolEqualityComparer.Default);
        Queue<IMethodSymbol> next = new([method]);
        while (next.TryDequeue(out IMethodSymbol? member))
        {
            member = member.OriginalDefinition;
            if (!family.Add(member) || member.MethodKind != MethodKind.Ordinary)
            {
                continue;
            }
            if (member.OverriddenMethod is { } overridden)
            {
                next.Enqueue(overridden);
            }
            foreach (ISymbol implemented in await SymbolFinder.FindImplementedInterfaceMembersAsync(member, solution, cancellationToken: cancel).ConfigureAwait(false))
            {
                if (implemented is IMethodSymbol each)
                {
                    next.Enqueue(each);
                }
            }
            if (!member.Locations.Any(l => l.IsInSource))
            {
                continue;
            }
            foreach (ISymbol overriding in await SymbolFinder.FindOverridesAsync(member, solution, cancellationToken: cancel).ConfigureAwait(false))
            {
                if (overriding is IMethodSymbol each)
                {
                    next.Enqueue(each);
                }
            }
            if (member.ContainingType.TypeKind == TypeKind.Interface || member.IsAbstract || member.IsVirtual)
            {
                foreach (ISymbol implementation in await SymbolFinder.FindImplementationsAsync(member, solution, cancellationToken: cancel).ConfigureAwait(false))
                {
                    if (implementation is IMethodSymbol each)
                    {
                        next.Enqueue(each);
                    }
                }
            }
        }
        return [.. family];
    }

    /// <summary>Why a method of the hierarchy cannot take the signature asked: another member of its type has the name and
    /// parameter types it would have (a member not a method, the name alone), or has its own now, which leaves the two
    /// apart by nothing the change could find again; null when none has.</summary>
    private static async Task<Wording?> ClashAsync(Solution solution, IReadOnlyList<IMethodSymbol> family, SignatureChange change, CancellationToken cancel)
    {
        foreach (IMethodSymbol member in family)
        {
            string type = member.ContainingType.Name;
            if (Twin(member, member.Name, [.. member.Parameters.Select(p => (p.Type, p.RefKind != RefKind.None))]) is { } now)
            {
                return Wordings.SameParameterTypes(type, now.ToDisplayString(Shown), Describe(member));
            }
            string name = member.MethodKind == MethodKind.Constructor ? member.Name : change.Name.Trim();
            if (name != member.Name && member.ContainingType.GetMembers(name).FirstOrDefault(m => m is not IMethodSymbol && !m.IsImplicitlyDeclared) is { } named)
            {
                return Wordings.NameTaken(type, KindOf(named), named.ToDisplayString(Shown), Describe(member));
            }
            BaseMethodDeclarationSyntax declaration = (await DeclarationsAsync(member, cancel).ConfigureAwait(false))[0];
            SemanticModel model = (await solution.GetDocument(declaration.SyntaxTree)!.GetSemanticModelAsync(cancel).ConfigureAwait(false))!;
            List<(ITypeSymbol Type, bool ByRef)> parameters = [];
            foreach (ParameterChange parameter in change.Parameters)
            {
                TypeInfo bound = model.GetSpeculativeTypeInfo(declaration.ParameterList.SpanStart, CodeBrackets.TypeName(parameter.Type)!, SpeculativeBindingOption.BindAsTypeOrNamespace);
                if (bound.Type is { TypeKind: not TypeKind.Error } found)
                {
                    parameters.Add((found, RefKindOf(parameter.Modifier).Length > 0));
                }
            }
            if (parameters.Count == change.Parameters.Count && Twin(member, name, parameters) is { } other)
            {
                return member.MethodKind == MethodKind.Constructor
                    ? Wordings.ParameterTypesTaken(type, other.ToDisplayString(Shown), Describe(member))
                    : Wordings.NameAndParameterTypesTaken(type, other.ToDisplayString(Shown), Describe(member));
            }
        }
        return null;
    }

    /// <summary>Another method of a method's type (another constructor of a constructor's) of this name taking these
    /// parameter types, each by reference or not alike, as the compiler tells overloads apart; null for none.</summary>
    private static IMethodSymbol? Twin(IMethodSymbol method, string name, IReadOnlyList<(ITypeSymbol Type, bool ByRef)> parameters) =>
        method.ContainingType.GetMembers(name).OfType<IMethodSymbol>().FirstOrDefault(other => other.MethodKind == method.MethodKind && !other.IsImplicitlyDeclared
            && !SymbolEqualityComparer.Default.Equals(other.PartialDefinitionPart ?? other, method.PartialDefinitionPart ?? method)
            && other.TypeParameters.Length == method.TypeParameters.Length && other.Parameters.Length == parameters.Count
            && other.Parameters.Select((p, i) => SameType(p.Type, parameters[i].Type) && (p.RefKind != RefKind.None) == parameters[i].ByRef).All(same => same));

    /// <summary>Whether two parameters' types are one to the compiler: a method's type parameter by its place among them.</summary>
    private static bool SameType(ITypeSymbol one, ITypeSymbol other) => SymbolEqualityComparer.Default.Equals(one, other)
        || (one is ITypeParameterSymbol { TypeParameterKind: TypeParameterKind.Method } first && other is ITypeParameterSymbol { TypeParameterKind: TypeParameterKind.Method } second
            && first.Ordinal == second.Ordinal);

    private static Wordings.TakenKind KindOf(ISymbol member) => member switch
    {
        IFieldSymbol => Wordings.TakenKind.Field,
        IPropertySymbol => Wordings.TakenKind.Property,
        IEventSymbol => Wordings.TakenKind.Event,
        INamedTypeSymbol => Wordings.TakenKind.Type,
        _ => Wordings.TakenKind.Member,
    };

    /// <summary>A member as a clash names it: its type's name, its own and its parameters ("Calc.Scale(int value, int factor)").</summary>
    private static readonly SymbolDisplayFormat Shown = new(
        memberOptions: SymbolDisplayMemberOptions.IncludeParameters | SymbolDisplayMemberOptions.IncludeContainingType,
        parameterOptions: SymbolDisplayParameterOptions.IncludeType | SymbolDisplayParameterOptions.IncludeName | SymbolDisplayParameterOptions.IncludeModifiers,
        genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters,
        miscellaneousOptions: SymbolDisplayMiscellaneousOptions.UseSpecialTypes);

    /// <summary>A member found again in a later solution: its documentation comment id in the project declaring it,
    /// which renaming its parameters leaves as it was.</summary>
    private sealed record MethodId(ProjectId Project, string Id);

    private static MethodId Identify(Solution solution, IMethodSymbol method) =>
        new(solution.GetDocumentId(method.Locations.First(l => l.IsInSource).SourceTree)!.ProjectId,
            DocumentationCommentId.CreateDeclarationId(method) ?? throw new InvalidOperationException($"{method.Name} has no documentation comment id"));

    private static async Task<IMethodSymbol?> ResolveAsync(Solution solution, MethodId member, CancellationToken cancel) =>
        await solution.GetProject(member.Project)!.GetCompilationAsync(cancel).ConfigureAwait(false) is { } compilation
            ? DocumentationCommentId.GetFirstSymbolForDeclarationId(member.Id, compilation) as IMethodSymbol
            : null;

    /// <summary>Each kept parameter given its new name in every declaration of the hierarchy, its uses and the calls'
    /// named arguments with it: first to a name of its own, so names that trade places never meet.</summary>
    private static async Task<Solution> RenameParametersAsync(Solution solution, IReadOnlyList<MethodId> members, SignatureChange change, CancellationToken cancel)
    {
        List<(MethodId Method, int Ordinal, string Name)> renames = [];
        foreach (MethodId member in members)
        {
            if (await ResolveAsync(solution, member, cancel).ConfigureAwait(false) is not { } method)
            {
                continue;
            }
            foreach (ParameterChange parameter in change.Parameters.Where(p => p.From >= 0 && p.From < method.Parameters.Length))
            {
                if (method.Parameters[parameter.From].Name != parameter.Name)
                {
                    renames.Add((member, parameter.From, parameter.Name));
                }
            }
        }
        SymbolRenameOptions options = new(RenameOverloads: false, RenameInStrings: false, RenameInComments: false, RenameFile: false);
        foreach (bool final in new[] { false, true })
        {
            foreach ((MethodId member, int ordinal, string name) in renames)
            {
                if (await ResolveAsync(solution, member, cancel).ConfigureAwait(false) is not { } method)
                {
                    continue;
                }
                // The same passing name for a parameter in every declaration, so a rename Roslyn carries to another finds it done.
                string to = final ? name : string.Create(CultureInfo.InvariantCulture, $"passenger__{ordinal}__{name}");
                if (method.Parameters[ordinal].Name != to)
                {
                    solution = await Renamer.RenameSymbolAsync(solution, method.Parameters[ordinal], options, to, cancel).ConfigureAwait(false);
                }
            }
        }
        return solution;
    }

    /// <summary>Every declaration's parameters, param tags and return type as asked, every call's arguments in the new order
    /// with the new parameters' values (a generator's in its file, <see cref="WithMadeCallsAsync"/>), and every cref's parameter
    /// types. Each use left that the new signature leaves wrong is named with why, at its place in <paramref name="before"/>: a
    /// call whose arguments do not all bind or pass, a method group it no longer fits or whose calls would reach other
    /// parameters, a call made without its name, a removed parameter's read in a declaration's code.</summary>
    private static async Task<(Solution Solution, IReadOnlyList<UseLeft> Left)> RestructureAsync(Solution before, Solution solution, IReadOnlyList<MethodId> members,
        MethodId main, IReadOnlyList<Parameter> original, SignatureChange change, SyntaxAnnotation marker, CancellationToken cancel)
    {
        DocumentEditors editors = new(cancel);

        HashSet<(DocumentId, TextSpan)> seen = [];
        List<(Document Document, BaseMethodDeclarationSyntax Declaration, bool Marked)> declarations = [];
        List<(Document Document, SyntaxNode Call, List<Passed> Plan)> calls = [];
        List<MadeCall> madeCalls = [];
        List<(Document Document, NameMemberCrefSyntax Cref, IMethodSymbol Method)> crefs = [];
        List<Held> held = [];
        List<UseLeft> left = [];
        bool sameTypes = SameTypes(original, change);
        bool samePlaces = change.Parameters.Select((p, i) => p.From < 0 || p.From == i).All(kept => kept);
        bool sameCalls = change.Parameters.Count == original.Count && change.Parameters.Select((p, i) => p.From == i).All(kept => kept);
        IMethodSymbol? primary = await ResolveAsync(solution, main, cancel).ConfigureAwait(false);
        foreach (MethodId member in members)
        {
            if (await ResolveAsync(solution, member, cancel).ConfigureAwait(false) is not { } method)
            {
                continue;
            }
            bool first = SymbolEqualityComparer.Default.Equals(method, primary);
            foreach (BaseMethodDeclarationSyntax declaration in await DeclarationsAsync(method, cancel).ConfigureAwait(false))
            {
                declarations.Add((solution.GetDocument(declaration.SyntaxTree)!, declaration, first));
                first = false;
            }
            foreach (ReferencedSymbol referenced in await SymbolFinder.FindReferencesAsync(method, solution, cancel).ConfigureAwait(false))
            {
                foreach (ReferenceLocation place in referenced.Locations)
                {
                    if (!place.Location.IsInSource || !seen.Add((place.Document.Id, place.Location.SourceSpan)))
                    {
                        continue;
                    }
                    (SyntaxNode root, SemanticModel model) = await BoundAsync(place.Document, cancel).ConfigureAwait(false)
                        ?? throw new InvalidOperationException($"{place.Document.FilePath} has no syntax tree or semantic model");
                    int at = place.Location.SourceSpan.Start;
                    if (place.Document is SourceGeneratedDocument generated)
                    {
                        if (await MadeUseAsync(solution, generated, root, model, place, method, change, sameCalls && sameTypes, cancel).ConfigureAwait(false) is { } use)
                        {
                            if (use.Call is { } made)
                            {
                                madeCalls.Add(made);
                            }
                            else
                            {
                                left.Add(use.Left!);
                            }
                        }
                        continue;
                    }
                    if (root.FindToken(at, findInsideTrivia: true).Parent?.AncestorsAndSelf().OfType<NameMemberCrefSyntax>().FirstOrDefault() is { } cref)
                    {
                        if (cref.Parameters is not null && !sameTypes)
                        {
                            crefs.Add((place.Document, cref, method));
                        }
                        continue;
                    }
                    SyntaxNode node = root.FindNode(place.Location.SourceSpan, getInnermostNodeForTie: true);
                    if (place.IsImplicit)
                    {
                        SyntaxNode around = node.AncestorsAndSelf().FirstOrDefault(n => n is StatementSyntax or MemberDeclarationSyntax) ?? node;
                        if (held.Any(h => h.Node == around))
                        {
                            continue;
                        }
                        int errors = Errors(model, around, cancel);
                        held.Add(new Held(place.Document, around, at, (now, it) =>
                            Errors(now, it, cancel) > errors ? Wordings.CalledUnnamed(Named(method, change)) : null));
                    }
                    else if (Called(node) is { } call)
                    {
                        (List<Passed>? plan, Wording? unpassed) = Plan(model, call, method, change, cancel);
                        if (plan is not null)
                        {
                            calls.Add((place.Document, call, plan));
                        }
                        else if (unpassed is not null)
                        {
                            left.Add(await LeftAsync(before, place.Document, at, Wordings.CallLeft(Named(method, change), unpassed), cancel).ConfigureAwait(false));
                        }
                        else if (!sameCalls)
                        {
                            Wording why = model.GetOperation(call, cancel) is IDynamicInvocationOperation or IDynamicObjectCreationOperation
                                ? Wordings.CallDynamic(Named(method, change))
                                : Wordings.CallUnmatched(Named(method, change));
                            left.Add(await LeftAsync(before, place.Document, at, why, cancel).ConfigureAwait(false));
                        }
                    }
                    else if (Grouped(node) is var group && !IsNameOf(model, group, cancel))
                    {
                        Wording made = DelegateOf(model, group, cancel);
                        Wording what = Wordings.GroupAs(Named(method, change), made);
                        held.Add(new Held(place.Document, group, at, (now, it) =>
                            !Binds(now, it, cancel) ? Wordings.GroupNoLongerFits(what)
                            : DelegateOf(now, it, cancel) is var remade && remade.English != made.English ? Wordings.GroupMakesOther(what, remade)
                            : !samePlaces ? Wordings.GroupPassesElsewhere(what)
                            : null));
                    }
                }
            }
        }

        // Marked first, so a call made after whose argument holds one carries the mark, or drops it with the argument.
        foreach (Held use in held)
        {
            (await editors.OfAsync(use.Document).ConfigureAwait(false)).ReplaceNode(use.Node, (current, _) => current.WithAdditionalAnnotations(use.Mark));
        }
        HashSet<DocumentId> edited = [.. declarations.Select(d => d.Document.Id), .. calls.Select(c => c.Document.Id)];
        foreach ((Document document, NameMemberCrefSyntax cref, IMethodSymbol method) in crefs)
        {
            if (CrefParameters(cref.Parameters!, change) is { } made)
            {
                edited.Add(document.Id);
                (await editors.OfAsync(document).ConfigureAwait(false)).ReplaceNode(cref, (current, _) => ((NameMemberCrefSyntax)current).WithParameters(made));
            }
            else
            {
                left.Add(await LeftAsync(before, document, cref.SpanStart, Wordings.CrefUnwritten(Named(method, change)), cancel).ConfigureAwait(false));
            }
        }
        foreach ((Document document, BaseMethodDeclarationSyntax declaration, bool marked) in declarations)
        {
            foreach ((int at, Wording why) in await RemovedReadsAsync(document, declaration, change, cancel).ConfigureAwait(false))
            {
                left.Add(await LeftAsync(before, document, at, why, cancel).ConfigureAwait(false));
            }
            (await editors.OfAsync(document).ConfigureAwait(false)).ReplaceNode(declaration, (current, _) =>
            {
                BaseMethodDeclarationSyntax now = (BaseMethodDeclarationSyntax)current;
                ParameterListSyntax parameters = Parameters(now.ParameterList, original, change);
                now = Documented(now, [.. now.ParameterList.Parameters.Select(p => p.Identifier.ValueText)], [.. parameters.Parameters.Select(p => p.Identifier.ValueText)])
                    .WithParameterList(parameters);
                if (now is MethodDeclarationSyntax named && Normalized(change.ReturnType) != Normalized(named.ReturnType.ToString()) && change.ReturnType.Trim().Length > 0)
                {
                    now = named.WithReturnType(CodeBrackets.TypeName(change.ReturnType.Trim())!.WithTriviaFrom(named.ReturnType));
                }
                return marked ? now.WithAdditionalAnnotations(marker) : now;
            });
        }
        // The last first, so a call inside another's argument is changed before the argument is moved or dropped.
        foreach ((Document document, SyntaxNode call, List<Passed> plan) in calls.OrderByDescending(c => c.Call.SpanStart))
        {
            (await editors.OfAsync(document).ConfigureAwait(false)).ReplaceNode(call, (current, _) => WithArguments(current, plan));
        }
        // A file only marked is checked as changed but answered as it was, so it is no file the change makes.
        Solution checking = solution;
        foreach ((DocumentId id, DocumentEditor editor) in editors.Edited)
        {
            SyntaxNode root = editor.GetChangedRoot();
            checking = checking.WithDocumentSyntaxRoot(id, root);
            solution = edited.Contains(id) ? solution.WithDocumentSyntaxRoot(id, root) : solution;
        }

        foreach (Held use in held)
        {
            Document document = checking.GetDocument(use.Document.Id)!;
            SyntaxNode root = (await document.GetSyntaxRootAsync(cancel).ConfigureAwait(false))!;
            if (root.GetAnnotatedNodes(use.Mark).FirstOrDefault() is not { } now)
            {
                continue;
            }
            if (use.Why((await document.GetSemanticModelAsync(cancel).ConfigureAwait(false))!, now) is { } why)
            {
                left.Add(await LeftAsync(before, use.Document, use.At, why, cancel).ConfigureAwait(false));
            }
        }
        solution = await WithMadeCallsAsync(solution, madeCalls, left, cancel).ConfigureAwait(false);
        return (solution, [.. left.DistinctBy(u => (u.Path, u.At)).OrderBy(u => u.Path, StringComparer.Ordinal).ThenBy(u => u.At.Line).ThenBy(u => u.At.Character)]);
    }

    /// <summary>A call in what a source generator made of a file of the project's own, as its line directives map it there
    /// (a Razor component's code): its arguments as planned, its name as the change gives the method.</summary>
    private sealed record MadeCall(SourceGeneratedDocument Document, SyntaxNode Call, List<Passed> Plan, string? Name, Wording Method);

    /// <summary>A use in a generator's code, where a line directive maps it to a file of the project's own: a call to change
    /// there, else why it is left. Null for a use in code of the generator's own, which no file of the project's holds.</summary>
    private static async Task<(MadeCall? Call, UseLeft? Left)?> MadeUseAsync(Solution solution, SourceGeneratedDocument generated, SyntaxNode root, SemanticModel model,
        ReferenceLocation place, IMethodSymbol method, SignatureChange change, bool sameCalls, CancellationToken cancel)
    {
        SyntaxNode node = root.FindNode(place.Location.SourceSpan, getInnermostNodeForTie: true);
        if (await SourceOfAsync(solution, generated, node.Span, cancel).ConfigureAwait(false) is not { } source || node.AncestorsAndSelf().Any(n => n is CrefSyntax))
        {
            return null;
        }
        UseLeft Left(Wording why) => new(source.File.FilePath!, PlaceAt(source.Text, source.Span.Start), why);
        string? name = method.MethodKind == MethodKind.Ordinary && IsName(change.Name) && change.Name != method.Name ? change.Name : null;
        if (!place.IsImplicit && Called(node) is { } call)
        {
            // One that does not bind as the change has the method (a named argument whose parameter it renames) is left.
            (List<Passed>? plan, Wording? unpassed) = Plan(model, call, method, change, cancel);
            return plan is not null ? (new MadeCall(generated, call, plan, name, Named(method, change)), null)
                : (null, Left(unpassed is not null ? Wordings.CallLeft(Named(method, change), unpassed) : Wordings.CallUnmatched(Named(method, change))));
        }
        return sameCalls && name is null ? null : (null, Left(Wordings.MadeUseLeft(Named(method, change))));
    }

    /// <summary>The span of a file of the project's own that a span of a generator's code is written from, by the code's line
    /// directives, where that file holds the same text there; null where it is none.</summary>
    private static async Task<(AdditionalDocument File, SourceText Text, TextSpan Span)?> SourceOfAsync(Solution solution, SourceGeneratedDocument generated, TextSpan span, CancellationToken cancel)
    {
        SyntaxTree tree = (await generated.GetSyntaxTreeAsync(cancel).ConfigureAwait(false))!;
        FileLinePositionSpan mapped = tree.GetMappedLineSpan(span, cancel);
        if (!mapped.HasMappedPath
            || DocumentIdsOf(solution, MappedPath(tree, mapped.Path)).Select(solution.GetAdditionalDocument).OfType<AdditionalDocument>().FirstOrDefault() is not { FilePath: { } } file)
        {
            return null;
        }
        SourceText text = await file.GetTextAsync(cancel).ConfigureAwait(false);
        if (OffsetOf(text, mapped.StartLinePosition) is not { } start || OffsetOf(text, mapped.EndLinePosition) is not { } end || end < start)
        {
            return null;
        }
        TextSpan at = TextSpan.FromBounds(start, end);
        return text.ToString(at) == (await generated.GetTextAsync(cancel).ConfigureAwait(false)).ToString(span) ? (file, text, at) : null;
    }

    /// <summary>A line and character's offset in a text, null where the text has no such place.</summary>
    private static int? OffsetOf(SourceText text, LinePosition position) =>
        position.Line < text.Lines.Count && position.Character <= text.Lines[position.Line].End - text.Lines[position.Line].Start
            ? text.Lines[position.Line].Start + position.Character
            : null;

    /// <summary>The files generators' code is made from, each call there written as in that code with its arguments as
    /// planned (<see cref="MadeUseAsync"/>), a call inside another's changed with it; a call whose new text cannot be placed
    /// (two of the generators' copies of it written two ways) left as it was, said in <paramref name="left"/>.</summary>
    private static async Task<Solution> WithMadeCallsAsync(Solution solution, List<MadeCall> calls, List<UseLeft> left, CancellationToken cancel)
    {
        Dictionary<DocumentId, (AdditionalDocument File, SourceText Text, Dictionary<TextSpan, string> Edits)> files = [];
        foreach (IGrouping<DocumentId, MadeCall> made in calls.GroupBy(c => c.Document.Id))
        {
            SourceGeneratedDocument document = made.First().Document;
            SyntaxEditor editor = new((await document.GetSyntaxRootAsync(cancel).ConfigureAwait(false))!, solution.Services);
            List<(MadeCall Call, SyntaxAnnotation Mark)> outer = [];
            // The last first, as in a file of code, so a call inside another's argument is changed with it.
            foreach (MadeCall call in made.OrderByDescending(c => c.Call.SpanStart))
            {
                SyntaxAnnotation mark = new();
                editor.ReplaceNode(call.Call, (current, _) => Renamed(WithArguments(current, call.Plan), call.Name).WithAdditionalAnnotations(mark));
                if (!made.Any(other => other.Call != call.Call && other.Call.Span.Contains(call.Call.Span)))
                {
                    outer.Add((call, mark));
                }
            }
            SyntaxNode changed = editor.GetChangedRoot();
            foreach ((MadeCall call, SyntaxAnnotation mark) in outer)
            {
                // A call whose whole text the file does not hold where its name is (an argument made by the generator) stays.
                if (await SourceOfAsync(solution, document, call.Call.Span, cancel).ConfigureAwait(false) is not { } source
                    || changed.GetAnnotatedNodes(mark).FirstOrDefault() is not { } now)
                {
                    if (await SourceOfAsync(solution, document, call.Call.GetFirstToken().Span, cancel).ConfigureAwait(false) is { } at)
                    {
                        left.Add(new UseLeft(at.File.FilePath!, PlaceAt(at.Text, at.Span.Start), Wordings.CallUnmatched(call.Method)));
                    }
                    continue;
                }
                string text = now.ToString();
                if (text == source.Text.ToString(source.Span))
                {
                    continue;
                }
                if (!files.TryGetValue(source.File.Id, out (AdditionalDocument File, SourceText Text, Dictionary<TextSpan, string> Edits) file))
                {
                    files[source.File.Id] = file = (source.File, source.Text, []);
                }
                // The same call in two of the generator's files is one call of the file, written once; two ways, it stays.
                if (file.Edits.TryGetValue(source.Span, out string? other) ? other != text : file.Edits.Keys.Any(k => k.OverlapsWith(source.Span)))
                {
                    left.Add(new UseLeft(source.File.FilePath!, PlaceAt(source.Text, source.Span.Start), Wordings.CallUnmatched(call.Method)));
                    file.Edits.Remove(source.Span);
                    continue;
                }
                file.Edits[source.Span] = text;
            }
        }
        foreach ((DocumentId id, (AdditionalDocument _, SourceText text, Dictionary<TextSpan, string> edits)) in files)
        {
            solution = solution.WithAdditionalDocumentText(id, text.WithChanges(edits.OrderBy(e => e.Key.Start).Select(e => new TextChange(e.Key, e.Value))));
        }
        return solution;
    }

    /// <summary>A call by a method's new name, where the change gives it one: the name it is called by, written so.</summary>
    private static SyntaxNode Renamed(SyntaxNode call, string? name)
    {
        if (name is null || call is not InvocationExpressionSyntax invocation)
        {
            return call;
        }
        SimpleNameSyntax? called = invocation.Expression switch
        {
            MemberAccessExpressionSyntax access => access.Name,
            MemberBindingExpressionSyntax binding => binding.Name,
            SimpleNameSyntax simple => simple,
            _ => null,
        };
        return called is null ? call : call.ReplaceToken(called.Identifier, SyntaxFactory.Identifier(name).WithTriviaFrom(called.Identifier));
    }

    /// <summary>A use that is no call to change, marked to be found again once the signature changed, and why the new
    /// signature leaves it wrong there (null when it does not); <paramref name="At"/> is its name's offset.</summary>
    private sealed record Held(Document Document, SyntaxNode Node, int At, Func<SemanticModel, SyntaxNode, Wording?> Why)
    {
        public SyntaxAnnotation Mark { get; } = new();
    }

    /// <summary>A method of the hierarchy as its words name it, by the name the change gives it.</summary>
    private static Wording Named(IMethodSymbol method, SignatureChange change) => method.MethodKind == MethodKind.Constructor
        ? Wordings.ConstructorOf(method.ContainingType.Name)
        : Wordings.Verbatim($"{method.ContainingType.Name}.{(IsName(change.Name) ? change.Name : method.Name)}");

    /// <summary>The expression a method's name stands in as a method group: the name, or the member access it ends.</summary>
    private static SyntaxNode Grouped(SyntaxNode name)
    {
        SyntaxNode node = name;
        while (node.Parent is MemberAccessExpressionSyntax access && access.Name == node
            || node.Parent is MemberBindingExpressionSyntax binding && binding.Name == node
            || node.Parent is QualifiedNameSyntax qualified && qualified.Right == node)
        {
            node = node.Parent;
        }
        return node;
    }

    private static bool IsNameOf(SemanticModel model, SyntaxNode group, CancellationToken cancel) =>
        group.Parent is ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax invocation } && model.GetOperation(invocation, cancel) is INameOfOperation;

    /// <summary>The delegate or function pointer a method group is made into, as its words say it ("a Func&lt;int, int&gt;").</summary>
    private static Wording DelegateOf(SemanticModel model, SyntaxNode group, CancellationToken cancel)
    {
        for (IOperation? operation = model.GetOperation(group, cancel); operation is not null; operation = operation.Parent)
        {
            if (operation.Type is { TypeKind: TypeKind.Delegate or TypeKind.FunctionPointer } type)
            {
                if (type.IsAnonymousType)
                {
                    return Wordings.AnonymousDelegate;
                }
                string name = type.ToMinimalDisplayString(model, group.SpanStart);
                return Wordings.DelegateTyped(name, "AEIOUaeiou".Contains(name[0], StringComparison.Ordinal));
            }
        }
        return Wordings.MethodGroup;
    }

    /// <summary>Whether a method group still makes the delegate it stands for: it names a method, with no error in it.</summary>
    private static bool Binds(SemanticModel model, SyntaxNode group, CancellationToken cancel) =>
        model.GetSymbolInfo(group, cancel).Symbol is IMethodSymbol && !model.GetDiagnostics(group.Span, cancel).Any(d => d.Severity == DiagnosticSeverity.Error);

    private static int Errors(SemanticModel model, SyntaxNode node, CancellationToken cancel) =>
        model.GetDiagnostics(node.Span, cancel).Count(d => d.Severity == DiagnosticSeverity.Error);

    /// <summary>Whether the new signature takes the same types, ref kinds and order as the old, so a cref's parameters
    /// still name it.</summary>
    private static bool SameTypes(IReadOnlyList<Parameter> original, SignatureChange change) =>
        change.Parameters.Count == original.Count && change.Parameters.Select((p, i) => p.From == i && Normalized(p.Type) == Normalized(original[i].Type)
            && RefKindOf(p.Modifier) == RefKindOf(original[i].Modifier)).All(same => same);

    /// <summary>A cref's parameters as the new signature's, a generic's type arguments in braces as a cref writes them; null
    /// when they do not parse.</summary>
    private static CrefParameterListSyntax? CrefParameters(CrefParameterListSyntax list, SignatureChange change)
    {
        string types = string.Join(", ", change.Parameters.Select(p => RefKindOf(p.Modifier) + p.Type.Trim().Replace('<', '{').Replace('>', '}')));
        SyntaxTriviaList comment = SyntaxFactory.ParseLeadingTrivia($"/// <see cref=\"M({types})\"/>\n");
        CrefParameterListSyntax? made = comment.Select(t => t.GetStructure()).OfType<DocumentationCommentTriviaSyntax>()
            .SelectMany(d => d.DescendantNodes().OfType<NameMemberCrefSyntax>()).FirstOrDefault()?.Parameters;
        return made is null || made.ContainsDiagnostics || made.Parameters.Count != change.Parameters.Count ? null : made.WithTriviaFrom(list);
    }

    /// <summary>The words a cref writes before a parameter's type for its modifier: "ref ", "out ", "in ", "ref readonly ".</summary>
    private static string RefKindOf(string modifier)
    {
        string[] words = Normalized(modifier).Split(' ');
        return words.Contains("out") ? "out " : words.Contains("readonly") ? "ref readonly " : words.Contains("ref") ? "ref " : words.Contains("in") ? "in " : string.Empty;
    }

    /// <summary>A use left as it was, at its place in the file as it was before its parameters were renamed.</summary>
    private static async Task<UseLeft> LeftAsync(Solution before, Document renamed, int offset, Wording why, CancellationToken cancel)
    {
        Document was = before.GetDocument(renamed.Id) ?? renamed;
        int delta = 0;
        foreach (TextChange change in (await renamed.GetTextChangesAsync(was, cancel).ConfigureAwait(false)).OrderBy(c => c.Span.Start))
        {
            int start = change.Span.Start + delta;
            int length = change.NewText?.Length ?? 0;
            if (offset < start)
            {
                break;
            }
            if (offset < start + length)
            {
                offset = start;
                break;
            }
            delta += length - change.Span.Length;
        }
        SourceText text = await was.GetTextAsync(cancel).ConfigureAwait(false);
        return new UseLeft(was.FilePath ?? was.Name, PlaceAt(text, Math.Clamp(offset - delta, 0, text.Length)), why);
    }

    /// <summary>A declaration's parameters as asked: each kept one as it is in this declaration, given the type, modifier
    /// or default value asked for where it differs from the method's own; each new one as written. Each place keeps the
    /// spacing the parameter there had.</summary>
    private static ParameterListSyntax Parameters(ParameterListSyntax list, IReadOnlyList<Parameter> original, SignatureChange change)
    {
        List<ParameterSyntax> parameters = [];
        foreach (ParameterChange asked in change.Parameters)
        {
            ParameterSyntax made;
            if (asked.From >= 0 && asked.From < list.Parameters.Count)
            {
                ParameterSyntax kept = list.Parameters[asked.From];
                Parameter was = original[asked.From];
                bool retyped = Normalized(asked.Type) != Normalized(was.Type) || Normalized(asked.Modifier) != Normalized(was.Modifier)
                    || asked.DefaultValue.Trim() != was.DefaultValue.Trim();
                made = retyped
                    ? Parse(asked.Modifier, asked.Type, kept.Identifier.ValueText, asked.DefaultValue).WithAttributeLists(kept.AttributeLists)
                    : kept;
            }
            else
            {
                made = Parse(asked.Modifier, asked.Type, asked.Name, asked.DefaultValue);
            }
            parameters.Add(made);
        }
        return list.WithParameters(LaidAs(list.Parameters, parameters));
    }

    /// <summary>Each read of a parameter the change removes in a declaration's own code (its body, its constructor
    /// initializer), at its offset, with why it is left: once the parameter is gone the code no longer compiles.</summary>
    private static async Task<List<(int At, Wording Why)>> RemovedReadsAsync(Document document, BaseMethodDeclarationSyntax declaration, SignatureChange change,
        CancellationToken cancel)
    {
        HashSet<int> kept = [.. change.Parameters.Select(p => p.From)];
        List<ParameterSyntax> removed = [.. declaration.ParameterList.Parameters.Where((_, at) => !kept.Contains(at))];
        if (removed.Count == 0 || await document.GetSemanticModelAsync(cancel).ConfigureAwait(false) is not { } model
            || model.GetDeclaredSymbol(declaration, cancel) is not IMethodSymbol method)
        {
            return [];
        }
        List<(int At, Wording Why)> reads = [];
        foreach (ParameterSyntax parameter in removed)
        {
            IParameterSymbol? symbol = model.GetDeclaredSymbol(parameter, cancel);
            string name = parameter.Identifier.ValueText;
            foreach (IdentifierNameSyntax use in declaration.DescendantNodes().OfType<IdentifierNameSyntax>())
            {
                if (use.Identifier.ValueText == name && SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(use, cancel).Symbol, symbol))
                {
                    reads.Add((use.SpanStart, Wordings.RemovedParameterRead(name, Named(method, change))));
                }
            }
        }
        return reads;
    }

    /// <summary>A declaration's documentation comment with its param tags following the parameters named <paramref name="was"/>
    /// as they come to be named <paramref name="now"/>: the tags' places taken in the new order, a removed parameter's tag
    /// gone with its line, and a new parameter given an empty tag after the last where every parameter had one. A comment
    /// with no tag of a parameter, or one that would not read again as a comment, is left as written.</summary>
    private static BaseMethodDeclarationSyntax Documented(BaseMethodDeclarationSyntax declaration, IReadOnlyList<string> was, IReadOnlyList<string> now)
    {
        SyntaxTriviaList leading = declaration.GetLeadingTrivia();
        for (int index = 0; index < leading.Count; index++)
        {
            if (leading[index].GetStructure() is not DocumentationCommentTriviaSyntax comment)
            {
                continue;
            }
            // A second tag of a name is no parameter's place, and stays as written.
            List<(string Name, XmlNodeSyntax Tag)> tags = [];
            foreach (XmlNodeSyntax node in comment.Content)
            {
                if (ParamName(node) is { } named && was.Contains(named) && tags.All(tag => tag.Name != named))
                {
                    tags.Add((named, node));
                }
            }
            if (tags.Count == 0)
            {
                continue;
            }
            List<string> texts = [.. now.Select(name => tags.FirstOrDefault(tag => tag.Name == name).Tag?.ToString()
                ?? (tags.Count == was.Count ? $"<param name=\"{name}\"></param>" : null)).OfType<string>()];
            string text = comment.ToFullString();
            int origin = comment.FullSpan.Start;
            List<(int Start, int End, string Text)> edits = [];
            for (int at = 0; at < tags.Count; at++)
            {
                (int start, int end) = (tags[at].Tag.Span.Start - origin, tags[at].Tag.Span.End - origin);
                if (at >= texts.Count)
                {
                    edits.Add(TakenOut(text, start, end));
                    continue;
                }
                string written = texts[at];
                if (at == tags.Count - 1)
                {
                    // Each new tag on a line of its own after the last, as that line begins, its indent outside the comment on the first.
                    string before = text[LineStart(text, start)..start];
                    string exterior = (LineStart(text, start) == 0 && index > 0 && leading[index - 1].IsKind(SyntaxKind.WhitespaceTrivia) ? leading[index - 1].ToString() : string.Empty)
                        + before[..ExteriorLength(before)];
                    string lineBreak = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
                    written += string.Concat(texts.Skip(tags.Count).Select(more => lineBreak + exterior + more));
                }
                edits.Add((start, end, written));
            }
            foreach ((int start, int end, string written) in edits.OrderByDescending(e => e.Start))
            {
                text = text[..start] + written + text[end..];
            }
            // The comment begins at its first line's exterior, whose indent lies before it, so a line taken from the start leaves none.
            text = text.TrimStart(' ', '\t');
            if (text.Length == 0)
            {
                int from = index > 0 && leading[index - 1].IsKind(SyntaxKind.WhitespaceTrivia) ? index - 1 : index;
                return declaration.WithLeadingTrivia(leading.Take(from).Concat(leading.Skip(index + 1)));
            }
            SyntaxTriviaList read = SyntaxFactory.ParseLeadingTrivia(text);
            return read.Count == 1 && read[0].IsKind(leading[index].Kind()) ? declaration.ReplaceTrivia(leading[index], read[0]) : declaration;
        }
        return declaration;
    }

    /// <summary>The name a documentation comment's param tag names, null for any other node.</summary>
    private static string? ParamName(XmlNodeSyntax node)
    {
        (XmlNameSyntax? name, SyntaxList<XmlAttributeSyntax> attributes) = node switch
        {
            XmlElementSyntax element => (element.StartTag.Name, element.StartTag.Attributes),
            XmlEmptyElementSyntax empty => (empty.Name, empty.Attributes),
            _ => (null, default),
        };
        return name is { Prefix: null } && name.LocalName.ValueText == "param" ? attributes.OfType<XmlNameAttributeSyntax>().FirstOrDefault()?.Identifier.Identifier.ValueText : null;
    }

    /// <summary>A tag taken out of a comment's text: with its line where nothing else is on it, else alone.</summary>
    private static (int Start, int End, string Text) TakenOut(string text, int start, int end)
    {
        int line = LineStart(text, start);
        int next = text.IndexOf('\n', end);
        string before = text[line..start];
        return next >= 0 && ExteriorLength(before) == before.Length && text[end..next].Trim().Length == 0 ? (line, next + 1, string.Empty) : (start, end, string.Empty);
    }

    private static int LineStart(string text, int at) => at == 0 ? 0 : text.LastIndexOf('\n', at - 1) + 1;

    /// <summary>How much of a comment's line, from its start, is the comment's exterior: indent, the line's /// or *, and the
    /// spaces after it.</summary>
    private static int ExteriorLength(string line)
    {
        int at = 0;
        while (at < line.Length && line[at] is ' ' or '\t')
        {
            at++;
        }
        if (line.AsSpan(at).StartsWith("///", StringComparison.Ordinal))
        {
            at += 3;
        }
        else if (at < line.Length && line[at] == '*' && (at + 1 == line.Length || line[at + 1] != '/'))
        {
            at++;
        }
        while (at < line.Length && line[at] is ' ' or '\t')
        {
            at++;
        }
        return at;
    }

    /// <summary>A parameter as asked, which <see cref="RefactoringChecks.WhyNotSignature"/> read whole before.</summary>
    private static ParameterSyntax Parse(string modifier, string type, string name, string defaultValue) =>
        RefactoringChecks.Declared(modifier, type, name, defaultValue) ?? throw new InvalidOperationException("A parameter is nested too deeply to read");

    /// <summary>A list's items laid where its own stood: each with the trivia of the item at its place before (none past
    /// their count), between the list's own separators.</summary>
    private static SeparatedSyntaxList<T> LaidAs<T>(SeparatedSyntaxList<T> was, List<T> items) where T : SyntaxNode =>
        SyntaxFactory.SeparatedList(items.Select((item, at) => item.WithLeadingTrivia(at < was.Count ? was[at].GetLeadingTrivia() : default)
            .WithTrailingTrivia(at < was.Count ? was[at].GetTrailingTrivia() : default)), Separators(was.GetSeparators().ToList(), items.Count));

    /// <summary>A list's commas: those it had, then new ones followed by a space.</summary>
    private static IEnumerable<SyntaxToken> Separators(List<SyntaxToken> had, int items)
    {
        for (int i = 0; i < items - 1; i++)
        {
            yield return i < had.Count ? had[i] : SyntaxFactory.Token(SyntaxKind.CommaToken).WithTrailingTrivia(SyntaxFactory.Space);
        }
    }

    /// <summary>What a call passes in the new signature: for each place, the argument it already passes for that parameter
    /// (by its index in the call, several for a params array or collection spread out) with the keyword its passing now
    /// takes, or a new parameter's value; named after a parameter left to its default, or all named in the order written
    /// where the new one would run them otherwise (<see cref="RunsOtherwise"/>). No plan for a call whose arguments do not
    /// all bind, nor for one passing an argument the parameter can no longer take as it is passed now, said why.</summary>
    private static (List<Passed>? Plan, Wording? Unpassed) Plan(SemanticModel model, SyntaxNode call, IMethodSymbol method, SignatureChange change, CancellationToken cancel)
    {
        if (ArgumentsOf(call) is not { } list || model.GetOperation(call, cancel) is not { } operation)
        {
            return (null, null);
        }
        ImmutableArray<IArgumentOperation> arguments = operation switch
        {
            IInvocationOperation invocation => invocation.Arguments,
            IObjectCreationOperation creation => creation.Arguments,
            _ => operation.DescendantsAndSelf().OfType<IInvocationOperation>().FirstOrDefault(i => i.Syntax == call)?.Arguments
                ?? operation.DescendantsAndSelf().OfType<IObjectCreationOperation>().FirstOrDefault()?.Arguments ?? [],
        };
        int[] bound = [.. Enumerable.Repeat(-1, list.Arguments.Count)];
        bool reduced = false;
        foreach (IArgumentOperation argument in arguments)
        {
            int ordinal = argument.Parameter?.Ordinal ?? -1;
            if (argument.Syntax is ArgumentSyntax syntax && list.Arguments.IndexOf(syntax) is >= 0 and int index)
            {
                bound[index] = ordinal;
            }
            else if (argument.ArgumentKind is ArgumentKind.ParamArray or ArgumentKind.ParamCollection)
            {
                // Spread out: each value the call passes is an element of the array or collection it makes, whatever its type.
                foreach (IOperation element in argument.Value.DescendantsAndSelf())
                {
                    if (list.Arguments.IndexOf(a => a.Expression == element.Syntax) is >= 0 and int spread)
                    {
                        bound[spread] = ordinal;
                    }
                }
            }
            else if (argument.ArgumentKind == ArgumentKind.Explicit && ordinal == 0 && method.IsExtensionMethod && argument.Syntax is not ArgumentSyntax)
            {
                reduced = true;
            }
        }
        if (bound.Contains(-1))
        {
            return (null, null);
        }
        List<Passed> plan = [];
        bool named = false;
        bool spreads = false;
        foreach (ParameterChange parameter in change.Parameters)
        {
            if (reduced && parameter.From == 0)
            {
                continue;
            }
            if (parameter.From >= 0)
            {
                int[] passed = [.. Enumerable.Range(0, bound.Length).Where(i => bound[i] == parameter.From)];
                if (passed.Length == 0)
                {
                    named = true;
                    continue;
                }
                bool spread = passed.Length > 1 || method.Parameters[parameter.From].IsParams;
                spreads |= spread;
                RefKind passing = RefKindNamed(parameter.Modifier);
                string? keyword = null;
                if (!spread && method.Parameters[parameter.From].RefKind != passing)
                {
                    ArgumentSyntax argument = list.Arguments[passed[0]];
                    if (Keyword(model, argument, passing, cancel) is not { } given)
                    {
                        return (null, Wordings.ArgumentNotPassable(argument.Expression.ToString(), Passing(passing), parameter.Name));
                    }
                    if (passing != RefKind.Out && method.Parameters[parameter.From].RefKind == RefKind.Out && Unassigned(model, argument.Expression, cancel))
                    {
                        return (null, Wordings.ArgumentUnassigned(argument.Expression.ToString(), parameter.Name, Passing(passing)));
                    }
                    keyword = given;
                }
                foreach (int index in passed)
                {
                    plan.Add(new Passed(index, null, named && !spread ? parameter.Name : null, parameter.Name, keyword));
                }
            }
            else if (parameter.CallValue.Trim().Length > 0)
            {
                plan.Add(new Passed(-1, parameter.CallValue.Trim(), named ? parameter.Name : null, parameter.Name));
            }
            else
            {
                named = true;
            }
        }
        // A params argument cannot be named, nor follow the others named out of place.
        if (!spreads && RunsOtherwise(model, list, plan, cancel))
        {
            plan = [.. plan.Where(p => p.Index >= 0).OrderBy(p => p.Index).Concat(plan.Where(p => p.Index < 0)).Select(p => p with { Name = p.Parameter })];
        }
        return (plan, null);
    }

    /// <summary>One argument of a call in the new signature: the one at an index of the call as it was, or a new value,
    /// for the parameter named <paramref name="Parameter"/>; named when it must be, and given the keyword its passing takes
    /// where that changed (empty for none).</summary>
    private sealed record Passed(int Index, string? Value, string? Name, string Parameter, string? Keyword = null);

    /// <summary>Whether a plan runs a call's arguments in another order where that can change what they do: one that may
    /// change state (<see cref="Acts"/>) moved past another that is no constant.</summary>
    private static bool RunsOtherwise(SemanticModel model, BaseArgumentListSyntax list, List<Passed> plan, CancellationToken cancel)
    {
        int[] kept = [.. plan.Where(p => p.Index >= 0).Select(p => p.Index)];
        for (int i = 0; i < kept.Length; i++)
        {
            for (int j = i + 1; j < kept.Length; j++)
            {
                if (kept[i] < kept[j])
                {
                    continue;
                }
                ExpressionSyntax first = list.Arguments[kept[j]].Expression;
                ExpressionSyntax second = list.Arguments[kept[i]].Expression;
                if (Acts(first) && !Inert(model, second, cancel) || Acts(second) && !Inert(model, first, cancel))
                {
                    return true;
                }
            }
        }
        return false;
    }

    /// <summary>Whether evaluating an expression may change state: it calls, makes an object, assigns, increments or
    /// decrements, awaits or throws, outside the lambdas it holds, which run only when called.</summary>
    private static bool Acts(ExpressionSyntax expression) =>
        expression.DescendantNodesAndSelf(node => node is not (AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax)).Any(node =>
            node is InvocationExpressionSyntax or BaseObjectCreationExpressionSyntax or AssignmentExpressionSyntax or AwaitExpressionSyntax
                or ThrowExpressionSyntax or QueryExpressionSyntax
            || node.IsKind(SyntaxKind.PreIncrementExpression) || node.IsKind(SyntaxKind.PreDecrementExpression)
            || node.IsKind(SyntaxKind.PostIncrementExpression) || node.IsKind(SyntaxKind.PostDecrementExpression));

    /// <summary>Whether an expression gives the same whatever runs before it: a constant, a default, a lambda, a typeof
    /// or this.</summary>
    private static bool Inert(SemanticModel model, ExpressionSyntax expression, CancellationToken cancel) =>
        expression is AnonymousFunctionExpressionSyntax or TypeOfExpressionSyntax or DefaultExpressionSyntax or ThisExpressionSyntax or LiteralExpressionSyntax
        || model.GetConstantValue(expression, cancel).HasValue;

    /// <summary>How a parameter of a modifier is passed.</summary>
    private static RefKind RefKindNamed(string modifier) => RefKindOf(modifier) switch
    {
        "out " => RefKind.Out,
        "ref readonly " => RefKind.RefReadOnlyParameter,
        "ref " => RefKind.Ref,
        "in " => RefKind.In,
        _ => RefKind.None,
    };

    private static Wording Passing(RefKind kind) => kind switch
    {
        RefKind.None => Wordings.PassedByValue,
        RefKind.Out => Wordings.PassedAsOut,
        RefKind.Ref => Wordings.PassedByRef,
        _ => Wordings.PassedAsIn,
    };

    /// <summary>The keyword an argument takes for a parameter passed anew: none by value; out, ref or in before a variable,
    /// a value passed as in taking none; null where the argument cannot be passed so (a value by ref or as out, an out
    /// variable or discard to anything but out).</summary>
    private static string? Keyword(SemanticModel model, ArgumentSyntax argument, RefKind passing, CancellationToken cancel)
    {
        if (argument.Expression is DeclarationExpressionSyntax || model.GetOperation(argument.Expression, cancel) is IDiscardOperation)
        {
            return passing == RefKind.Out ? "out" : null;
        }
        return passing switch
        {
            RefKind.None => string.Empty,
            RefKind.Out => IsVariable(model, argument.Expression, written: true, cancel) ? "out" : null,
            RefKind.Ref => IsVariable(model, argument.Expression, written: true, cancel) ? "ref" : null,
            _ => IsVariable(model, argument.Expression, written: false, cancel) ? "in" : string.Empty,
        };
    }

    /// <summary>Whether an expression is a variable an argument can pass by reference: a local, a parameter, a field, an
    /// array's element, or what a call or property returns by reference; one to be written neither readonly nor a
    /// constant.</summary>
    private static bool IsVariable(SemanticModel model, ExpressionSyntax expression, bool written, CancellationToken cancel) => model.GetOperation(expression, cancel) switch
    {
        ILocalReferenceOperation local => !local.Local.IsConst && !(written && (local.Local.IsUsing || local.Local.IsForEach || local.Local.RefKind == RefKind.RefReadOnly)),
        IParameterReferenceOperation parameter => !(written && parameter.Parameter.RefKind is RefKind.In or RefKind.RefReadOnlyParameter),
        IFieldReferenceOperation field => !field.Field.IsConst && !(written && field.Field.IsReadOnly),
        IArrayElementReferenceOperation => true,
        IInvocationOperation invocation => invocation.TargetMethod.ReturnsByRef || (!written && invocation.TargetMethod.ReturnsByRefReadonly),
        IPropertyReferenceOperation property => property.Property.ReturnsByRef || (!written && property.Property.ReturnsByRefReadonly),
        _ => false,
    };

    /// <summary>Whether an argument is a local or parameter not definitely assigned where the call passes it, which only an
    /// out parameter may take.</summary>
    private static bool Unassigned(SemanticModel model, ExpressionSyntax expression, CancellationToken cancel)
    {
        ISymbol? variable = model.GetOperation(expression, cancel) switch
        {
            ILocalReferenceOperation local => local.Local,
            IParameterReferenceOperation parameter => parameter.Parameter,
            _ => null,
        };
        return variable is not null && model.AnalyzeDataFlow(expression) is { Succeeded: true } flow && !flow.DefinitelyAssignedOnEntry.Contains(variable, SymbolEqualityComparer.Default);
    }

    private static BaseArgumentListSyntax? ArgumentsOf(SyntaxNode call) => call switch
    {
        InvocationExpressionSyntax invocation => invocation.ArgumentList,
        BaseObjectCreationExpressionSyntax creation => creation.ArgumentList ?? SyntaxFactory.ArgumentList(),
        ConstructorInitializerSyntax initializer => initializer.ArgumentList,
        PrimaryConstructorBaseTypeSyntax primary => primary.ArgumentList,
        _ => null,
    };

    private static SyntaxNode WithArguments(SyntaxNode call, List<Passed> plan)
    {
        BaseArgumentListSyntax list = ArgumentsOf(call)!;
        List<ArgumentSyntax> arguments = [];
        foreach (Passed passed in plan)
        {
            ArgumentSyntax argument = passed.Value is { } value
                ? SyntaxFactory.Argument(CodeBrackets.Expression(value)!)
                : list.Arguments[passed.Index];
            if (passed.Keyword is { } keyword)
            {
                argument = argument.WithRefKindKeyword(keyword.Length == 0 ? default : SyntaxFactory.Token(SyntaxFacts.GetKeywordKind(keyword)).WithTrailingTrivia(SyntaxFactory.Space))
                    .WithExpression(argument.Expression.WithoutLeadingTrivia());
            }
            if (passed.Name is { } name && argument.NameColon is null)
            {
                argument = argument.WithNameColon(SyntaxFactory.NameColon(SyntaxFactory.IdentifierName(name)).WithTrailingTrivia(SyntaxFactory.Space))
                    .WithExpression(argument.Expression.WithoutLeadingTrivia());
            }
            arguments.Add(argument);
        }
        SeparatedSyntaxList<ArgumentSyntax> made = LaidAs(list.Arguments, arguments);
        return call switch
        {
            InvocationExpressionSyntax invocation => invocation.WithArgumentList(invocation.ArgumentList.WithArguments(made)),
            ObjectCreationExpressionSyntax creation => creation.WithArgumentList((creation.ArgumentList ?? SyntaxFactory.ArgumentList()).WithArguments(made)),
            ImplicitObjectCreationExpressionSyntax creation => creation.WithArgumentList(creation.ArgumentList.WithArguments(made)),
            ConstructorInitializerSyntax initializer => initializer.WithArgumentList(initializer.ArgumentList.WithArguments(made)),
            PrimaryConstructorBaseTypeSyntax primary => primary.WithArgumentList(primary.ArgumentList.WithArguments(made)),
            _ => call,
        };
    }

    /// <summary>The method marked in its first declaration renamed, with its hierarchy and calls, by Roslyn's Renamer.</summary>
    private static async Task<Solution> RenameMethodAsync(Solution solution, SyntaxAnnotation marker, string name, CancellationToken cancel)
    {
        foreach (Document document in solution.Projects.SelectMany(p => p.Documents))
        {
            SyntaxNode root = (await document.GetSyntaxRootAsync(cancel).ConfigureAwait(false))!;
            if (!root.ContainsAnnotations || root.GetAnnotatedNodes(marker).FirstOrDefault() is not { } declaration)
            {
                continue;
            }
            SemanticModel model = (await document.GetSemanticModelAsync(cancel).ConfigureAwait(false))!;
            if (model.GetDeclaredSymbol(declaration, cancel) is IMethodSymbol method)
            {
                SymbolRenameOptions options = new(RenameOverloads: false, RenameInStrings: false, RenameInComments: false, RenameFile: false);
                return await Renamer.RenameSymbolAsync(solution, method, options, name, cancel).ConfigureAwait(false);
            }
        }
        return solution;
    }

    private static Wording Describe(IMethodSymbol method) => method.MethodKind == MethodKind.Constructor
        ? Wordings.ConstructorNamed(method.ContainingType.Name)
        : Wordings.MethodNamed(method.ContainingType.Name, method.Name);
}
