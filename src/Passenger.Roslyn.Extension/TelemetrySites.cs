using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Extensions;
using Microsoft.CodeAnalysis.FindSymbols;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Text;
using Passenger.Core;
using static Passenger.Roslyn.Extension.SyntaxReads;

namespace Passenger.Roslyn.Extension;

/// <summary>The calls that can write a log, a span or a metric's reading, in the C# of one app: its project, in each framework
/// it targets, and those it references, a Razor component's code at its place in its file. A metric's is where its instrument
/// is used, often in another file from the one that creates it. A file is parsed only where Roslyn's index of its names says
/// it may hold one, and only a call .NET's own API binds names a site.</summary>
public sealed class TelemetrySites : IExtensionWorkspaceMessageHandler<TelemetryRequest, TelemetrySitesFound>
{
    public async Task<TelemetrySitesFound> ExecuteAsync(TelemetryRequest message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken)
    {
        Solution solution = context.Solution;
        List<TelemetrySite> sites = [];
        // A file-based program is asked for by its file, which its project holds.
        ProjectId[] roots = [.. solution.Projects.Where(p => SamePath(p.FilePath, message.Project)).Select(p => p.Id)];
        roots = roots.Length > 0 ? roots : [.. DocumentIdsOf(solution, message.Project).Select(d => d.ProjectId).Distinct()];
        ProjectDependencyGraph graph = solution.GetProjectDependencyGraph();
        List<Document> documents = [];
        foreach (ProjectId id in roots.Concat(roots.SelectMany(graph.GetProjectsThatThisProjectTransitivelyDependsOn)).Distinct())
        {
            if (solution.GetProject(id) is { Language: LanguageNames.CSharp } project)
            {
                documents.AddRange(project.Documents);
                if (project.AdditionalDocuments.Any(d => RazorFiles.Is(d.FilePath)))
                {
                    documents.AddRange(await project.GetSourceGeneratedDocumentsAsync(cancellationToken).ConfigureAwait(false));
                }
            }
        }
        await new Reader(message, sites, cancellationToken).ReadAsync(documents).ConfigureAwait(false);
        return new TelemetrySitesFound(sites);
    }

    private sealed class Reader(TelemetryRequest request, List<TelemetrySite> found, CancellationToken cancel)
    {
        private const string Metrics = "System.Diagnostics.Metrics";
        private const string Meter = Metrics + ".Meter";
        private const string Logging = "Microsoft.Extensions.Logging";
        private readonly Dictionary<string, string> hashes = new(StringComparer.Ordinal);
        private readonly Dictionary<ISymbol, IOperation?> origins = new(SymbolEqualityComparer.Default);

        /// <summary>The names a call that writes the signal is called by: .NET's own, and each method made by [LoggerMessage].</summary>
        private readonly HashSet<string> names = new(request.Kind switch
        {
            TelemetryKind.Metric => ["Add", "Record", "CreateObservableCounter", "CreateObservableGauge", "CreateObservableUpDownCounter"],
            TelemetryKind.Span => ["StartActivity"],
            _ => request.Level is { } level ? ["Log", "Log" + level] : ["Log", "LogTrace", "LogDebug", "LogInformation", "LogWarning", "LogError", "LogCritical"],
        }, StringComparer.Ordinal);

        /// <summary>A document's syntax where Roslyn's index of its names says one of <paramref name="any"/> may be in it, which
        /// parses no file it has read before; null for any other.</summary>
        private async Task<SyntaxNode?> RootAsync(Document document, IEnumerable<string> any)
        {
            cancel.ThrowIfCancellationRequested();
            if (document.FilePath is null)
            {
                return null;
            }
            SyntaxTreeIndex index = await SyntaxTreeIndex.GetRequiredIndexAsync(document, cancel).ConfigureAwait(false);
            return any.Any(index.ProbablyContainsIdentifier) ? await document.GetSyntaxRootAsync(cancel).ConfigureAwait(false) : null;
        }

        public async Task ReadAsync(IReadOnlyList<Document> documents)
        {
            if (request.Kind == TelemetryKind.Log)
            {
                // A LoggerMessage method can have any name. Its partial declaration may be in a referenced project.
                foreach (Document document in documents)
                {
                    if (await RootAsync(document, ["LoggerMessage", "LoggerMessageAttribute"]).ConfigureAwait(false) is { } root)
                    {
                        foreach (MethodDeclarationSyntax method in root.DescendantNodes().OfType<MethodDeclarationSyntax>())
                        {
                            if (method.AttributeLists.SelectMany(l => l.Attributes).Any(a => a.Name.GetLastToken().ValueText is "LoggerMessage" or "LoggerMessageAttribute"))
                            {
                                names.Add(method.Identifier.ValueText);
                            }
                        }
                    }
                }
            }
            foreach (Document document in documents)
            {
                if (await RootAsync(document, names).ConfigureAwait(false) is not { } root)
                {
                    continue;
                }
                SemanticModel? model = null;
                foreach (InvocationExpressionSyntax call in root.DescendantNodes().OfType<InvocationExpressionSyntax>().Where(call => CalledBy(call) is { } name && names.Contains(name)))
                {
                    cancel.ThrowIfCancellationRequested();
                    model ??= await document.GetSemanticModelAsync(cancel).ConfigureAwait(false);
                    if (model?.GetOperation(call, cancel) is IInvocationOperation invocation && CalledName(call) is { } called
                        && Read(called.Identifier, invocation) is ({ } at, { } name))
                    {
                        await AddAsync(document, at, name).ConfigureAwait(false);
                    }
                }
            }
        }

        /// <summary>Where a call writes the signal, and the name or template it writes it by; null for a call that writes another.</summary>
        private (SyntaxToken At, string Name)? Read(SyntaxToken called, IInvocationOperation invocation)
        {
            IMethodSymbol method = invocation.TargetMethod;
            switch (request.Kind)
            {
                case TelemetryKind.Metric:
                    if (method.ContainingNamespace.ToDisplayString() != Metrics)
                    {
                        return null;
                    }
                    if (method.ContainingType.Name == "Meter")
                    {
                        return Matches(invocation) && ArgumentOf(invocation.Arguments, "observeValue", "observeValues") is { } callback && Observed(callback) is { } observed
                            ? (observed, request.Name!) : null;
                    }
                    if (method.ContainingType.Name is "Counter" or "UpDownCounter" or "Histogram" or "Gauge"
                        && Origin(ReceiverOf(invocation)) is IInvocationOperation creation
                        && creation.TargetMethod.ContainingType.ToDisplayString() == Meter && Matches(creation))
                    {
                        return (called, request.Name!);
                    }
                    return null;
                case TelemetryKind.Span:
                    if (method.ContainingType.ToDisplayString() == "System.Diagnostics.ActivitySource"
                        && StringOf(invocation, "name") is { } operation && operation == request.Name && ScopeFits(invocation))
                    {
                        return (called, operation);
                    }
                    return null;
                default:
                    return Template(method, invocation) is { Length: > 0 } template && (request.Name is null || request.Name == template) ? (called, template) : null;
            }
        }

        private string? Template(IMethodSymbol method, IInvocationOperation invocation)
        {
            if (method.ContainingType.ToDisplayString() == Logging + ".LoggerExtensions")
            {
                if (method.Name == "Log" && ArgumentOf(invocation.Arguments, "logLevel") is { } argument)
                {
                    if (!LevelFits(argument.Type, argument.ConstantValue.Value))
                    {
                        return null;
                    }
                }
                else if (request.Level is { } level && method.Name != "Log" + level)
                {
                    return null;
                }
                return StringOf(invocation, "message");
            }
            AttributeData? log = method.GetAttributes().FirstOrDefault(a => a.AttributeClass?.ToDisplayString() == Logging + ".LoggerMessageAttribute");
            if (log?.AttributeConstructor is not { } constructor)
            {
                return null;
            }
            TypedConstant severity = log.NamedArguments.Select(a => a.Value).Concat(log.ConstructorArguments)
                .FirstOrDefault(a => a.Type?.Name == "LogLevel");
            if (!LevelFits(severity.Type, severity.Value))
            {
                return null;
            }
            if (log.NamedArguments.FirstOrDefault(a => a.Key == "Message").Value.Value is string named)
            {
                return named;
            }
            return constructor.Parameters.FirstOrDefault(p => p.Name == "message") is { } message && message.Ordinal < log.ConstructorArguments.Length
                ? log.ConstructorArguments[message.Ordinal].Value as string : null;
        }

        private bool LevelFits(ITypeSymbol? type, object? value) => request.Level is not { } level || value is not int given
            || type?.GetMembers(level).OfType<IFieldSymbol>().FirstOrDefault()?.ConstantValue is not int expected || expected == given;

        private bool Matches(IInvocationOperation creation) =>
            StringOf(creation, "name") is { } name && name == request.Name && ScopeFits(creation);

        private bool ScopeFits(IInvocationOperation call)
        {
            if (string.IsNullOrEmpty(request.Scope))
            {
                return true;
            }
            string? scope = Origin(ReceiverOf(call)) switch
            {
                IObjectCreationOperation created => ArgumentOf(created.Arguments, "name")?.ConstantValue.Value as string,
                IInvocationOperation factory when factory.TargetMethod.Name == "Create" => StringOf(factory, "name"),
                _ => null,
            };
            return scope is null || scope == request.Scope;
        }

        private static string? StringOf(IInvocationOperation call, string name) => ArgumentOf(call.Arguments, name)?.ConstantValue.Value as string;

        private static IOperation? ArgumentOf(IEnumerable<IArgumentOperation> arguments, string name, string? other = null) =>
            arguments.FirstOrDefault(a => a.Parameter is { Name: { } parameter } && (parameter == name || parameter == other))?.Value;

        private static IOperation? ReceiverOf(IInvocationOperation call) => call.Instance is IConditionalAccessInstanceOperation
            ? call.Parent is IConditionalAccessOperation conditional ? conditional.Operation : null
            : call.Instance;

        /// <summary>Follow aliases back to a single creation. Stop at unknown values and cycles.</summary>
        private IOperation? Origin(IOperation? value)
        {
            for (int depth = 0; depth < 12 && value is not null; depth++)
            {
                if (value is IConversionOperation converted)
                {
                    value = converted.Operand;
                    continue;
                }
                ISymbol? symbol = value switch
                {
                    ILocalReferenceOperation local => local.Local,
                    IPropertyReferenceOperation property => property.Property,
                    IFieldReferenceOperation field => field.Field,
                    _ => null,
                };
                if (symbol is null)
                {
                    return value;
                }
                symbol = symbol.OriginalDefinition;
                Compilation? compilation = value.SemanticModel?.Compilation;
                if (!origins.TryGetValue(symbol, out value))
                {
                    origins[symbol] = value = compilation is null ? null : Assigned(symbol, compilation);
                }
            }
            return null;
        }

        /// <summary>A field often gets its instrument in a constructor that takes an IMeterFactory. A second
        /// assignment makes the name uncertain, even when one of the values has a matching initializer.</summary>
        private IOperation? Assigned(ISymbol symbol, Compilation compilation)
        {
            if (symbol.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(cancel) is not { } declaration)
            {
                return null;
            }
            // Shared instruments can belong to a library. Read the initializer in the compilation that owns it.
            if (!compilation.ContainsSyntaxTree(declaration.SyntaxTree))
            {
                if (compilation.GetMetadataReference(symbol.ContainingAssembly) is not CompilationReference reference
                    || !reference.Compilation.ContainsSyntaxTree(declaration.SyntaxTree))
                {
                    return null;
                }
                compilation = reference.Compilation;
            }
            ExpressionSyntax? from = declaration switch
            {
                VariableDeclaratorSyntax variable => variable.Initializer?.Value,
                PropertyDeclarationSyntax property => property.Initializer?.Value ?? property.ExpressionBody?.Expression,
                _ => null,
            };
            IEnumerable<SyntaxNode> scopes = symbol is ILocalSymbol ? [declaration.FirstAncestorOrSelf<BlockSyntax>() ?? declaration.SyntaxTree.GetRoot(cancel)]
                : symbol.ContainingType.DeclaringSyntaxReferences.Select(reference => reference.GetSyntax(cancel));
            foreach (SyntaxNode scope in scopes)
            {
                SemanticModel? model = null;
                foreach (AssignmentExpressionSyntax assignment in scope.DescendantNodes().OfType<AssignmentExpressionSyntax>())
                {
                    if (assignment.Left.GetLastToken().ValueText != symbol.Name)
                    {
                        continue;
                    }
                    model ??= compilation.GetSemanticModel(scope.SyntaxTree);
                    if (SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(assignment.Left, cancel).Symbol?.OriginalDefinition, symbol))
                    {
                        if (from is not null || !assignment.IsKind(SyntaxKind.SimpleAssignmentExpression))
                        {
                            return null;
                        }
                        from = assignment.Right;
                    }
                }
            }
            return from is null ? null : compilation.GetSemanticModel(from.SyntaxTree).GetOperation(from, cancel);
        }

        /// <summary>Observation runs in the callback. Stopping on the line that registered it would miss every reading.</summary>
        private SyntaxToken? Observed(IOperation callback)
        {
            IOperation? target = Origin(callback);
            SyntaxNode? body = (target is IDelegateCreationOperation creation ? creation.Target : target) switch
            {
                IAnonymousFunctionOperation { Syntax: AnonymousFunctionExpressionSyntax lambda } => lambda.Body,
                IMethodReferenceOperation method => method.Method.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(cancel) switch
                {
                    MethodDeclarationSyntax declaration => declaration.Body ?? declaration.ExpressionBody?.Expression as SyntaxNode,
                    LocalFunctionStatementSyntax local => local.Body ?? local.ExpressionBody?.Expression as SyntaxNode,
                    _ => null,
                },
                _ => null,
            };
            return body is null ? null : (body is BlockSyntax { Statements: [StatementSyntax first, ..] } ? first : body).GetFirstToken();
        }

        /// <summary>A site at a token of a document, or of the file another holds its callback in: in its own text, or, for a
        /// generator's code, where the file it is made from holds the same; none where no file does.</summary>
        private async Task AddAsync(Document document, SyntaxToken token, string name)
        {
            if (token.SyntaxTree is not { FilePath.Length: > 0 } tree)
            {
                return;
            }
            (string Path, SourceText Text, TextSpan Span) at = (tree.FilePath, tree.GetText(cancel), token.Span);
            Document holds = document.Project.Solution.GetDocument(tree) ?? document;
            if (holds is SourceGeneratedDocument generated)
            {
                if (await MadeCode.SourceOfAsync(holds.Project.Solution, generated, token.Span, cancel).ConfigureAwait(false) is not { } written)
                {
                    return;
                }
                at = (written.File.FilePath!, written.Text, written.Span);
            }
            if (!hashes.TryGetValue(at.Path, out string? hash))
            {
                hashes[at.Path] = hash = TextHash.Of(at.Text.ToString());
            }
            TextLine line = at.Text.Lines.GetLineFromPosition(at.Span.Start);
            int start = Math.Max(line.Start, at.Span.Start - 60);
            string preview = at.Text.ToString(TextSpan.FromBounds(start, Math.Min(line.End, at.Span.Start + 120))).Trim();
            found.Add(new TelemetrySite(at.Path, PlaceAt(at.Text, at.Span.Start), PlaceAt(at.Text, at.Span.End), name, hash, preview));
        }
    }
}
