using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Passenger.Core;
using static Passenger.Roslyn.Extension.SyntaxReads;

namespace Passenger.Roslyn.Extension;

internal static partial class RouteReading
{
    private sealed record ControllerMap(RoutePrefix Prefix, string? Pattern, string? Area);

    private sealed partial class ProjectRoutes
    {
        // A public controller in an MVC application part can be served by more than one app.
        // Look up their registrations once per snapshot, even on a partial refresh of the library.
        public async Task<HashSet<ControllerMap>> ControllerMappingsAsync()
        {
            HashSet<ControllerMap> found = [.. await ControllerMapsAsync(project).ConfigureAwait(false)];
            if (compilation.Options.OutputKind == OutputKind.DynamicallyLinkedLibrary)
            {
                ProjectDependencyGraph graph = project.Solution.GetProjectDependencyGraph();
                foreach (ProjectId id in graph.GetProjectsThatTransitivelyDependOnThisProject(project.Id))
                {
                    // A test's in-process server need not load the application's controllers.
                    if (project.Solution.GetProject(id) is not { Language: LanguageNames.CSharp, FilePath: { } path } host
                        || calls.TestProjects.Contains(PathNames.Canonical(path))
                        || host.CompilationOptions?.OutputKind == OutputKind.DynamicallyLinkedLibrary || !IsWeb(host)
                        || await host.GetCompilationAsync(cancel).ConfigureAwait(false) is not { } app)
                    {
                        continue;
                    }

                    // Without the Web SDK's generated application parts, consider only direct references.
                    string[] parts = [.. app.Assembly.GetAttributes()
                        .Where(a => a.AttributeClass?.ToDisplayString() == "Microsoft.AspNetCore.Mvc.ApplicationParts.ApplicationPartAttribute")
                        .Select(a => a.ConstructorArguments.FirstOrDefault().Value as string)
                        .OfType<string>()];
                    if (parts.Length > 0 ? parts.Contains(compilation.AssemblyName, StringComparer.OrdinalIgnoreCase)
                        : host.ProjectReferences.Any(r => r.ProjectId == project.Id))
                    {
                        found.UnionWith(await ControllerMapsAsync(host).ConfigureAwait(false));
                    }
                }
            }

            return found;
        }

        private async Task ReadControllerHostsAsync()
        {
            mappings ??= await ControllerMappingsAsync().ConfigureAwait(false);
            conventional.AddRange(mappings.Where(m => m.Pattern is not null));
            controllerHosts = mappings.Count == 0
                ? [new RoutePrefix(projectPath, string.Empty, Fallback: true)]
                : [.. mappings.Select(m => m.Prefix).Distinct()];
        }

        private async Task<List<ControllerMap>> ControllerMapsAsync(Project host)
        {
            Calls registrations = await calls.InAsync(host, cancel).ConfigureAwait(false);
            if (registrations.ControllerMaps is { } known)
            {
                return known;
            }

            List<ControllerMap> maps = [];
            foreach (Site site in registrations.Controllers)
            {
                if (await site.BindAsync(cancel).ConfigureAwait(false) is not { } bound
                    || bound.Model.GetSymbolInfo(bound.Call, cancel).Symbol is not IMethodSymbol method
                    || method.ContainingType.ToDisplayString() != ControllerExtensions)
                {
                    continue;
                }

                (InvocationExpressionSyntax call, SemanticModel model) = bound;
                string? pattern = method.Name == "MapDefaultControllerRoute" ? "{controller=Home}/{action=Index}/{id?}"
                    : Constant(Argument(call, method, "pattern"), model, cancel);
                string? area = method.Name == "MapAreaControllerRoute" ? Constant(Argument(call, method, "areaName"), model, cancel) : null;
                if (method.Name == "MapAreaControllerRoute" && area is null)
                {
                    pattern = null;
                }
                foreach (RoutePrefix prefix in await PrefixesAsync(Receiver(call, method), model).ConfigureAwait(false))
                {
                    maps.Add(new ControllerMap(prefix, pattern, area));
                }
            }
            registrations.ControllerMaps = maps;
            return maps;
        }
    }
}
