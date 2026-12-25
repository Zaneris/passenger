using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Extensions;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Text;
using static Passenger.Roslyn.Extension.SyntaxReads;

namespace Passenger.Roslyn.Extension;

/// <summary>Calls in the selected application and the projects it references. A metric is recorded where the instrument
/// is used, often in another file from the one that creates it. Only a bound .NET call can name a site.</summary>
public sealed class TelemetrySites : IExtensionWorkspaceMessageHandler<TelemetryRequest, TelemetrySitesFound>
{
    public async Task<TelemetrySitesFound> ExecuteAsync(TelemetryRequest message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken)
    {
        Solution solution = context.Solution;
        List<TelemetrySite> sites = [];
        if (solution.Projects.FirstOrDefault(p => SamePath(p.FilePath, message.Project)) is { } root)
        {
            ProjectDependencyGraph graph = solution.GetProjectDependencyGraph();
            IEnumerable<ProjectId> projects = graph.GetProjectsThatThisProjectTransitivelyDependsOn(root.Id).Prepend(root.Id);
            Document[] documents = [.. projects.Select(id => solution.GetProject(id)).OfType<Project>()
                .Where(p => p.Language == LanguageNames.CSharp).SelectMany(p => p.Documents)];
            await new Reader(message, sites, cancellationToken).ReadAsync(documents).ConfigureAwait(false);
        }
        return new TelemetrySitesFound(sites);
    }

    private sealed class Reader(TelemetryRequest request, List<TelemetrySite> found, CancellationToken cancel)
    {
        private const string Metrics = "System.Diagnostics.Metrics";
        private const string Meter = Metrics + ".Meter";
        private const string Logging = "Microsoft.Extensions.Logging";
        private readonly Dictionary<SyntaxTree, string> hashes = [];
        private readonly Dictionary<ISymbol, IOperation?> origins = new(SymbolEqualityComparer.Default);
        private readonly HashSet<string> generatedLogs = new(StringComparer.Ordinal);

        public async Task ReadAsync(Document[] documents)
        {
            if (request.Kind == TelemetryKind.Log)
            {
                // A LoggerMessage method can have any name. Its partial declaration may be in a referenced project.
                foreach (Document document in documents)
                {
                    cancel.ThrowIfCancellationRequested();
                    if (await document.GetSyntaxRootAsync(cancel).ConfigureAwait(false) is { } root)
                    {
                        foreach (MethodDeclarationSyntax method in root.DescendantNodes().OfType<MethodDeclarationSyntax>())
                        {
                            if (method.AttributeLists.SelectMany(l => l.Attributes).Any(a => a.Name.GetLastToken().ValueText is "LoggerMessage" or "LoggerMessageAttribute"))
                            {
                                generatedLogs.Add(method.Identifier.ValueText);
                            }
                        }
                    }
                }
            }
            foreach (Document document in documents)
            {
                cancel.ThrowIfCancellationRequested();
                if (document.FilePath is null || await document.GetSyntaxRootAsync(cancel).ConfigureAwait(false) is not { } root)
                {
                    continue;
                }
                SemanticModel? model = null;
                foreach (InvocationExpressionSyntax call in root.DescendantNodes().OfType<InvocationExpressionSyntax>().Where(Candidate))
                {
                    cancel.ThrowIfCancellationRequested();
                    model ??= await document.GetSemanticModelAsync(cancel).ConfigureAwait(false);
                    if (model?.GetOperation(call, cancel) is IInvocationOperation invocation)
                    {
                        Read(call, invocation);
                    }
                }
            }
        }

        private bool Candidate(InvocationExpressionSyntax call)
        {
            string? name = CalledBy(call);
            return request.Kind switch
            {
                TelemetryKind.Metric => name is "Add" or "Record" or "CreateObservableCounter" or "CreateObservableGauge" or "CreateObservableUpDownCounter",
                TelemetryKind.Span => name == "StartActivity",
                _ => name is not null && (name.StartsWith("Log", StringComparison.Ordinal) || generatedLogs.Contains(name)),
            };
        }

        private void Read(InvocationExpressionSyntax call, IInvocationOperation invocation)
        {
            IMethodSymbol method = invocation.TargetMethod;
            SyntaxToken token = call.Expression switch
            {
                MemberAccessExpressionSyntax access => access.Name.Identifier,
                MemberBindingExpressionSyntax binding => binding.Name.Identifier,
                SimpleNameSyntax simple => simple.Identifier,
                _ => default,
            };
            switch (request.Kind)
            {
                case TelemetryKind.Metric:
                    if (method.ContainingNamespace.ToDisplayString() != Metrics)
                    {
                        return;
                    }
                    if (method.ContainingType.Name == "Meter")
                    {
                        if (Matches(invocation) && ArgumentOf(invocation.Arguments, "observeValue", "observeValues") is { } callback)
                        {
                            Observable(callback);
                        }
                    }
                    else if (method.ContainingType.Name is "Counter" or "UpDownCounter" or "Histogram" or "Gauge"
                        && Origin(ReceiverOf(invocation)) is IInvocationOperation creation
                        && creation.TargetMethod.ContainingType.ToDisplayString() == Meter && Matches(creation))
                    {
                        Add(token, request.Name!);
                    }
                    break;
                case TelemetryKind.Span:
                    if (method.ContainingType.ToDisplayString() == "System.Diagnostics.ActivitySource"
                        && StringOf(invocation, "name") is { } operation && operation == request.Name && ScopeFits(invocation))
                    {
                        Add(token, operation);
                    }
                    break;
                case TelemetryKind.Log:
                    if (Template(method, invocation) is { Length: > 0 } template && (request.Name is null || request.Name == template))
                    {
                        Add(token, template);
                    }
                    break;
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
        private void Observable(IOperation callback)
        {
            if (Origin(callback) is { } target)
            {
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
                if (body is not null)
                {
                    Add((body is BlockSyntax { Statements: [StatementSyntax first, ..] } ? first : body).GetFirstToken(), request.Name!);
                }
            }
        }

        private void Add(SyntaxToken token, string name)
        {
            if (token.SyntaxTree is not { FilePath.Length: > 0 } tree)
            {
                return;
            }
            SourceText text = tree.GetText(cancel);
            if (!hashes.TryGetValue(tree, out string? hash))
            {
                hashes[tree] = hash = TextHash.Of(text.ToString());
            }
            Place at = PlaceAt(text, token.SpanStart);
            TextLine line = text.Lines[at.Line];
            int start = Math.Max(line.Start, token.SpanStart - 60);
            string preview = text.ToString(TextSpan.FromBounds(start, Math.Min(line.End, token.SpanStart + 120))).Trim();
            found.Add(new TelemetrySite(tree.FilePath, at, PlaceAt(text, token.Span.End), name, hash, preview));
        }
    }
}
