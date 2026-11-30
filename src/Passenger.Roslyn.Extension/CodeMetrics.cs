using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeMetrics;
using Microsoft.CodeAnalysis.Extensions;
using Microsoft.CodeAnalysis.Text;
using Passenger.Core;

namespace Passenger.Roslyn.Extension;

/// <summary>Measures the projects loaded in Roslyn, with physical source files counted once at solution scope.</summary>
public sealed class CodeMetrics : IExtensionWorkspaceMessageHandler<CodeMetricsRequest, CodeMetricsReport>
{
    private static readonly SymbolDisplayFormat MemberName = SymbolDisplayFormat.MinimallyQualifiedFormat
        .WithMemberOptions(SymbolDisplayMemberOptions.IncludeParameters)
        .WithParameterOptions(SymbolDisplayParameterOptions.IncludeType | SymbolDisplayParameterOptions.IncludeParamsRefOut);

    private static readonly SymbolDisplayFormat TypeName = new(typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypes,
        genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters,
        miscellaneousOptions: SymbolDisplayMiscellaneousOptions.UseSpecialTypes | SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers);

    public Task<CodeMetricsReport> ExecuteAsync(CodeMetricsRequest message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken) =>
        ReadAsync(context.Solution, message, cancellationToken);

    private static async Task<CodeMetricsReport> ReadAsync(Solution solution, CodeMetricsRequest request, CancellationToken cancel)
    {
        HashSet<ProjectId> unchosen = ChosenFrameworksHandler.Unchosen(solution, request.Frameworks);
        Dictionary<string, Project> loaded = CSharpProjects.ByPath(solution, unchosen);

        Dictionary<string, PhysicalLines> physical = new(PathNames.Comparer);
        List<string> skipped = [];
        List<CodeMetricsProject> projects = [];
        HashSet<string> coupled = new(StringComparer.Ordinal);
        int types = 0;
        long weightedMaintainability = 0;
        foreach (string path in request.Projects.Distinct(PathNames.Comparer))
        {
            cancel.ThrowIfCancellationRequested();
            if (!loaded.TryGetValue(path, out Project? project) || await project.GetCompilationAsync(cancel).ConfigureAwait(false) is not { } compilation)
            {
                skipped.Add(path);
                continue;
            }
            CodeAnalysisMetricData metrics = await CodeAnalysisMetricData.ComputeAsync(new CodeMetricsAnalysisContext(compilation, cancel)).ConfigureAwait(false);
            Dictionary<SyntaxTree, string> files = new(ReferenceEqualityComparer.Instance);
            PhysicalLines lines = await ProjectLinesAsync(project, physical, files, cancel).ConfigureAwait(false);
            projects.Add(new(path, ValuesOf(metrics, lines), [.. metrics.Children.Select(child => NodeOf(child, files, cancel))]));
            int projectTypes = metrics.Children.Sum(child => child.Children.Length);
            types += projectTypes;
            weightedMaintainability += (long)projectTypes * metrics.MaintainabilityIndex;
            coupled.UnionWith(metrics.CoupledNamedTypes.Select(CoupledType));
        }
        int maintainability = types == 0 ? 100 : (int)Math.Round(weightedMaintainability / (double)types);
        return new(projects, projects.Count > 0 ? Summarize(projects, maintainability, coupled.Count, physical.Values) : null, skipped);
    }

    private static CodeMetricsValues ValuesOf(CodeAnalysisMetricData metrics, PhysicalLines? lines = null) =>
        new(metrics.MaintainabilityIndex, metrics.CyclomaticComplexity, metrics.DepthOfInheritance,
            metrics.CoupledNamedTypes.Count, metrics.SourceLines, metrics.ExecutableLines, lines);

    private static CodeMetricsNode NodeOf(CodeAnalysisMetricData metrics, IReadOnlyDictionary<SyntaxTree, string> files, CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        ISymbol symbol = metrics.Symbol;
        string name = symbol switch
        {
            INamespaceSymbol space => space.IsGlobalNamespace ? string.Empty : space.ToDisplayString(),
            INamedTypeSymbol type => type.ToDisplayString(TypeName),
            _ => symbol.ToDisplayString(MemberName),
        };
        CodeMetricsSource? source = null;
        foreach (Location location in symbol.Locations)
        {
            if (location.SourceTree is { } tree && files.TryGetValue(tree, out string? path))
            {
                LinePosition start = location.GetLineSpan().StartLinePosition;
                source = new(path, new(start.Line, start.Character));
                break;
            }
        }
        return new(name, ValuesOf(metrics), source, [.. metrics.Children.Select(child => NodeOf(child, files, cancel))]);
    }

    /// <summary>Use one identity for a referenced type even when different projects see it through different compilations.</summary>
    private static string CoupledType(INamedTypeSymbol type) =>
        $"{type.ContainingAssembly?.Identity}|{type.GetDocumentationCommentId() ?? type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}";

    private static CodeMetricsValues Summarize(IReadOnlyList<CodeMetricsProject> projects, int maintainability, int coupling, IEnumerable<PhysicalLines> files) =>
        new(maintainability, projects.Sum(project => project.Values.Complexity), projects.Max(project => project.Values.Inheritance), coupling,
            projects.Sum(project => project.Values.SourceLines), projects.Sum(project => project.Values.ExecutableLines),
            files.Aggregate(default(PhysicalLines), (sum, lines) => sum.Plus(lines)));

    private static async Task<PhysicalLines> ProjectLinesAsync(Project project, Dictionary<string, PhysicalLines> solution,
        Dictionary<SyntaxTree, string> files, CancellationToken cancel)
    {
        string folder = Path.GetDirectoryName(project.FilePath)!;
        string? intermediate = Path.GetDirectoryName(project.CompilationOutputInfo.AssemblyPath);
        string? output = Path.GetDirectoryName(project.OutputFilePath);
        HashSet<string> seen = new(PathNames.Comparer);
        PhysicalLines total = default;
        foreach (Document document in project.Documents)
        {
            cancel.ThrowIfCancellationRequested();
            if (document.FilePath is not { } path || IsBuildOutput(path, folder, intermediate, output))
            {
                continue;
            }
            string file = PathNames.Canonical(path);
            SyntaxNode? root = await document.GetSyntaxRootAsync(cancel).ConfigureAwait(false);
            if (root is not null)
            {
                files.TryAdd(root.SyntaxTree, file);
            }
            if (!seen.Add(file))
            {
                continue;
            }
            PhysicalLines lines = SourceLineCounts.Count(await document.GetTextAsync(cancel).ConfigureAwait(false), root, cancel);
            solution.TryAdd(file, lines);
            total = total.Plus(lines);
        }
        return total;
    }

    private static bool IsBuildOutput(string path, string folder, string? intermediate, string? output) =>
        InOutput(intermediate, path, folder) || InOutput(output, path, folder)
        || PathNames.Within(path, Path.Combine(folder, "obj")) || PathNames.Within(path, Path.Combine(folder, "bin"));

    private static bool InOutput(string? output, string path, string folder) =>
        output is { Length: > 0 } && !PathNames.Within(folder, output) && PathNames.Within(path, output);
}
