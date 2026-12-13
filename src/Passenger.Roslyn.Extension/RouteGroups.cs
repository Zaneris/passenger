using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.FindSymbols;
using Microsoft.CodeAnalysis.LanguageService;
using Microsoft.CodeAnalysis.Operations;
using static Passenger.Roslyn.Extension.SyntaxReads;

namespace Passenger.Roslyn.Extension;

internal static partial class RouteReading
{
    private readonly record struct RoutePrefix(string Host, string Path, bool Fallback = false);

    private sealed partial class ProjectRoutes
    {
        /// <summary>A group in a method is relative to an argument, or rooted at the web app in that project.</summary>
        private readonly record struct Group(IParameterSymbol? Parameter, string Path);

        private const string WebApplication = "Microsoft.AspNetCore.Builder.WebApplication";

        // A module often declares many routes on the same parameter. Search the solution for its callers once.
        // Never cache a partial result reached through a recursive call.
        private readonly HashSet<IParameterSymbol> visiting = new(SymbolEqualityComparer.Default);
        private int cycles;
        private readonly Dictionary<IParameterSymbol, IReadOnlyList<RoutePrefix>> parameterPrefixes = new(SymbolEqualityComparer.Default);
        private readonly Dictionary<IMethodSymbol, Group?> returnedGroups = new(SymbolEqualityComparer.Default);
        private readonly Dictionary<ISymbol, bool> reassigned = new(SymbolEqualityComparer.Default);

        private async Task<IReadOnlyList<RoutePrefix>> PrefixesAsync(ExpressionSyntax? expression, SemanticModel model)
        {
            if (await GroupAsync(expression, model).ConfigureAwait(false) is not { } group
                || project.Solution.GetDocument(model.SyntaxTree) is not { Project.FilePath: { } host })
            {
                return [];
            }
            if (group.Parameter is not { } parameter)
            {
                return [new RoutePrefix(host, group.Path)];
            }

            IReadOnlyList<RoutePrefix> parents = await ParameterPrefixesAsync(parameter).ConfigureAwait(false);
            return group.Path.Length == 0 ? parents : [.. parents.Select(p => p with { Path = Join(p.Path, group.Path) })];
        }

        // Walk towards the root rather than recursing once per link. A long fluent chain is common, and
        // a local can refer back to itself while the person is typing.
        private async Task<Group?> GroupAsync(ExpressionSyntax? expression, SemanticModel model)
        {
            HashSet<ILocalSymbol>? locals = null;
            List<string> parts = [];
            while (expression is not null)
            {
                cancel.ThrowIfCancellationRequested();
                if (expression is ParenthesizedExpressionSyntax parenthesized)
                {
                    expression = parenthesized.Expression;
                    continue;
                }

                if (expression is CastExpressionSyntax cast
                    && model.GetOperation(cast, cancel) is IConversionOperation { Conversion: { IsReference: true } or { IsIdentity: true } })
                {
                    expression = cast.Expression;
                    continue;
                }

                ISymbol? symbol = model.GetSymbolInfo(expression, cancel).Symbol;
                if (symbol is IParameterSymbol parameter)
                {
                    if (Reassigned(parameter, model))
                    {
                        return null;
                    }
                    return new Group(parameter, Combined());
                }
                if (model.GetTypeInfo(expression, cancel).Type?.ToDisplayString() == WebApplication)
                {
                    return new Group(null, Combined());
                }
                if (symbol is ILocalSymbol local)
                {
                    locals ??= new(SymbolEqualityComparer.Default);
                    if (!locals.Add(local) || Reassigned(local, model)
                        || local.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(cancel) is not VariableDeclaratorSyntax { Initializer.Value: { } value })
                    {
                        return null;
                    }
                    expression = value;
                    continue;
                }
                if (expression is not InvocationExpressionSyntax call || symbol is not IMethodSymbol called)
                {
                    return null;
                }

                IMethodSymbol method = (called.ReducedFrom ?? called).OriginalDefinition;
                if (method.Name == "MapGroup" && method.ContainingType.ToDisplayString() == EndpointExtensions)
                {
                    if (Constant(Argument(call, called, "prefix"), model, cancel) is not { } prefix)
                    {
                        return null;
                    }
                    parts.Add(prefix);
                    expression = Receiver(call, called);
                    continue;
                }

                // Conventions such as RequireAuthorization give the same builder back.
                if (method.IsExtensionMethod && method.Parameters is [var first, ..]
                    && method.ReturnType is ITypeParameterSymbol returned
                    && SymbolEqualityComparer.Default.Equals(returned, first.Type)
                    && method.DeclaringSyntaxReferences.IsEmpty
                    && returned.ConstraintTypes.Any(t => t.ToDisplayString() == "Microsoft.AspNetCore.Builder.IEndpointConventionBuilder"
                        || t.AllInterfaces.Any(i => i.ToDisplayString() == "Microsoft.AspNetCore.Builder.IEndpointConventionBuilder")))
                {
                    expression = Receiver(call, called);
                    continue;
                }

                if (await ReturnedGroupAsync(method).ConfigureAwait(false) is not { Parameter: { } input } result)
                {
                    return null;
                }
                parts.Add(result.Path);
                // A local function can capture the outer builder without taking it as an argument.
                if (method.MethodKind == MethodKind.LocalFunction
                    && !SymbolEqualityComparer.Default.Equals(input.ContainingSymbol.OriginalDefinition, method))
                {
                    return new Group(input, Combined());
                }
                expression = Given(call, called, input);
            }
            return null;

            string Combined()
            {
                parts.Reverse();
                return string.Join("/", parts
                    .Select(p => p.TrimStart('~').Trim('/'))
                    .Where(p => p.Length != 0));
            }
        }

        /// <summary>Read the return relative to the parameter it comes from. The same helper can be called
        /// on different groups, so only substitute its actual argument back at the call site.</summary>
        private async Task<Group?> ReturnedGroupAsync(IMethodSymbol method)
        {
            if (returnedGroups.TryGetValue(method, out Group? known))
            {
                return known;
            }
            if (!RuntimeHelpers.TryEnsureSufficientExecutionStack())
            {
                return null;
            }

            returnedGroups[method] = null;
            if ((method.IsVirtual || method.IsOverride) && !method.IsSealed && !method.ContainingType.IsSealed
                || method.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(cancel) is not { } declaration
                || project.Solution.GetDocument(declaration.SyntaxTree) is not { } document)
            {
                return null;
            }

            Follow(document.Project);
            if (ReturnedExpression(declaration) is not { } value
                || await document.GetSemanticModelAsync(cancel).ConfigureAwait(false) is not { } model)
            {
                return null;
            }

            Group? group = await GroupAsync(value, model).ConfigureAwait(false);
            returnedGroups[method] = group;
            return group;
        }

        private static ExpressionSyntax? ReturnedExpression(SyntaxNode declaration)
        {
            (ArrowExpressionClauseSyntax? arrow, BlockSyntax? body) = declaration switch
            {
                MethodDeclarationSyntax method => (method.ExpressionBody, method.Body),
                LocalFunctionStatementSyntax local => (local.ExpressionBody, local.Body),
                _ => (null, null),
            };
            if (arrow is not null)
            {
                return arrow.Expression;
            }

            // Ignore returns in the handlers the method maps. Two exits of the method itself can give different groups.
            return body?.DescendantNodes(n => n is not (AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax))
                .OfType<ReturnStatementSyntax>()
                .Take(2)
                .ToArray() is [var single] ? single.Expression : null;
        }

        private bool Reassigned(ISymbol variable, SemanticModel model)
        {
            if (reassigned.TryGetValue(variable, out bool known))
            {
                return known;
            }

            // Ask Roslyn about writes, including deconstruction and arguments passed by ref or out.
            SyntaxNode scope = variable.ContainingSymbol.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(cancel)
                ?? model.SyntaxTree.GetRoot(cancel);
            ISemanticFactsService facts = project.Services.GetRequiredService<ISemanticFactsService>();
            bool written = scope.DescendantNodes()
                .OfType<IdentifierNameSyntax>()
                .Any(id => id.Identifier.ValueText == variable.Name
                    && facts.IsWrittenTo(model, id, cancel)
                    && SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(id, cancel).Symbol, variable));
            reassigned[variable] = written;
            return written;
        }

        private static ExpressionSyntax? Given(InvocationExpressionSyntax call, IMethodSymbol called, IParameterSymbol parameter)
        {
            // An interface and its implementation can name the same parameter differently.
            int index = parameter.Ordinal - (called.ReducedFrom is null ? 0 : 1);
            if (index < 0 || index == 0 && called.IsExtensionMethod && called.ReducedFrom is null)
            {
                return Receiver(call, called);
            }
            return index < called.Parameters.Length ? Argument(call, called, called.Parameters[index].Name) : null;
        }

        private async Task<IReadOnlyList<RoutePrefix>> ParameterPrefixesAsync(IParameterSymbol parameter)
        {
            if (parameterPrefixes.TryGetValue(parameter, out IReadOnlyList<RoutePrefix>? known))
            {
                return known;
            }
            if (parameter.ContainingSymbol is not IMethodSymbol owner
                || !RuntimeHelpers.TryEnsureSufficientExecutionStack() || !visiting.Add(parameter))
            {
                cycles++;
                return [];
            }

            int before = cycles;
            IReadOnlyList<RoutePrefix> result = owner.MethodKind == MethodKind.AnonymousFunction
                ? await CallbackPrefixesAsync(owner, parameter).ConfigureAwait(false)
                : await CallerPrefixesAsync(owner, parameter).ConfigureAwait(false);
            visiting.Remove(parameter);
            if (before == cycles)
            {
                parameterPrefixes[parameter] = result;
            }
            return result;
        }

        private async Task<IReadOnlyList<RoutePrefix>> CallerPrefixesAsync(IMethodSymbol owner, IParameterSymbol parameter)
        {
            HashSet<RoutePrefix> prefixes = [];
            string name = owner.ExplicitInterfaceImplementations.FirstOrDefault()?.Name ?? owner.Name;
            foreach (Project caller in CallerProjects(owner))
            {
                Follow(caller);
                IEnumerable<Site> candidates = await calls.NamedAsync(caller, name, cancel).ConfigureAwait(false);
                foreach (Site site in candidates)
                {
                    if (await site.BindAsync(cancel).ConfigureAwait(false) is not { } bound
                        || bound.Model.GetSymbolInfo(bound.Call, cancel).Symbol is not IMethodSymbol called
                        || !CallsMethod(owner, called.ReducedFrom ?? called, bound.Call, bound.Model))
                    {
                        continue;
                    }

                    // A host with a dynamic prefix contributes nothing. It can never borrow another host's path.
                    ExpressionSyntax? argument = Given(bound.Call, called, parameter);
                    prefixes.UnionWith(await PrefixesAsync(argument, bound.Model).ConfigureAwait(false));
                }
            }

            // WebApplication is always a root, even for an external caller. IEndpointRouteBuilder could be a group.
            if (prefixes.Count == 0 && parameter.Type.ToDisplayString() == WebApplication
                && parameter.DeclaringSyntaxReferences.FirstOrDefault() is { } source
                && project.Solution.GetDocument(source.SyntaxTree)?.Project.FilePath is { } host)
            {
                prefixes.Add(new RoutePrefix(host, string.Empty, Fallback: true));
            }
            return [.. prefixes];
        }

        private IEnumerable<Project> CallerProjects(IMethodSymbol owner)
        {
            if (owner.DeclaringSyntaxReferences.FirstOrDefault() is not { } source
                || project.Solution.GetDocument(source.SyntaxTree) is not { Project: { } home })
            {
                yield break;
            }
            yield return home;
            if (owner.MethodKind == MethodKind.LocalFunction || owner.DeclaredAccessibility == Accessibility.Private
                && owner.ExplicitInterfaceImplementations.IsEmpty)
            {
                yield break;
            }

            ProjectDependencyGraph graph = project.Solution.GetProjectDependencyGraph();
            foreach (ProjectId id in graph.GetProjectsThatTransitivelyDependOnThisProject(home.Id))
            {
                if (project.Solution.GetProject(id) is { Language: LanguageNames.CSharp } caller && IsWeb(caller))
                {
                    yield return caller;
                }
            }
        }

        private bool CallsMethod(
            IMethodSymbol owner,
            IMethodSymbol called,
            InvocationExpressionSyntax call,
            SemanticModel model)
        {
            if (SymbolFinder.OriginalSymbolsMatch(project.Solution, owner, called))
            {
                return true;
            }
            if (called.ContainingType.TypeKind != TypeKind.Interface)
            {
                return false;
            }

            // An interface local initialized with a concrete module selects that implementation alone.
            if (Receiver(call, called) is { } receiver
                && model.GetSymbolInfo(receiver, cancel).Symbol is ILocalSymbol local
                && !Reassigned(local, model)
                && local.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(cancel) is VariableDeclaratorSyntax
                    { Initializer.Value: BaseObjectCreationExpressionSyntax created }
                && model.GetTypeInfo(created, cancel).Type is INamedTypeSymbol concrete)
            {
                return concrete.FindImplementationForInterfaceMember(called) is { } implementation
                    && SymbolFinder.OriginalSymbolsMatch(project.Solution, owner, implementation);
            }

            foreach (INamedTypeSymbol contract in owner.ContainingType.AllInterfaces)
            {
                foreach (ISymbol member in contract.GetMembers(called.Name))
                {
                    if (SymbolFinder.OriginalSymbolsMatch(project.Solution, member, called)
                        && SymbolEqualityComparer.Default.Equals(owner.ContainingType.FindImplementationForInterfaceMember(member), owner))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private async Task<IReadOnlyList<RoutePrefix>> CallbackPrefixesAsync(IMethodSymbol owner, IParameterSymbol parameter)
        {
            SyntaxNode? lambda = owner.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(cancel);
            if (lambda?.Parent is not ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax use } argument
                || project.Solution.GetDocument(lambda.SyntaxTree) is not { Project.FilePath: { } host } document
                || await document.GetSemanticModelAsync(cancel).ConfigureAwait(false) is not { } model
                || model.GetSymbolInfo(use, cancel).Symbol is not IMethodSymbol called)
            {
                return [];
            }
            if (called.Name == "UseEndpoints" && called.ContainingType.ToDisplayString() == "Microsoft.AspNetCore.Builder.EndpointRoutingApplicationBuilderExtensions")
            {
                return [new RoutePrefix(host, string.Empty)];
            }

            // Bind this invocation's builder only, otherwise sibling callbacks inherit each other's routes.
            if (model.GetOperation(argument, cancel) is not IArgumentOperation { Parameter: { } callback }
                || callback.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(cancel) is not ParameterSyntax declaration
                || declaration.Parent?.Parent is not { } body
                || project.Solution.GetDocument(body.SyntaxTree) is not { } source)
            {
                return [];
            }

            Follow(source.Project);
            if (await source.GetSemanticModelAsync(cancel).ConfigureAwait(false) is not { } bound
                || bound.GetDeclaredSymbol(declaration, cancel) is not IParameterSymbol input || Reassigned(input, bound))
            {
                return [];
            }

            HashSet<RoutePrefix> prefixes = [];
            foreach (InvocationExpressionSyntax invocation in body.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                if (bound.GetOperation(invocation, cancel) is not IInvocationOperation
                    { Instance: IParameterReferenceOperation reference, TargetMethod.MethodKind: MethodKind.DelegateInvoke } operation
                    || !SymbolEqualityComparer.Default.Equals(reference.Parameter, input)
                    || operation.Arguments.FirstOrDefault(a => a.Parameter?.Ordinal == parameter.Ordinal)?.Value.Syntax is not ExpressionSyntax builder
                    || await GroupAsync(builder, bound).ConfigureAwait(false) is not { Parameter: { } origin } group
                    || !SymbolEqualityComparer.Default.Equals(origin.ContainingSymbol, input.ContainingSymbol))
                {
                    continue;
                }
                ExpressionSyntax? actual = Given(use, called, origin);
                foreach (RoutePrefix prefix in await PrefixesAsync(actual, model).ConfigureAwait(false))
                {
                    prefixes.Add(prefix with { Path = Join(prefix.Path, group.Path) });
                }
            }
            return [.. prefixes];
        }
    }
}
