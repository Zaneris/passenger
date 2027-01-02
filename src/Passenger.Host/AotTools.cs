using Microsoft.Build.Evaluation;
using Microsoft.Build.Evaluation.Context;
using Microsoft.Build.Exceptions;
using Microsoft.Build.Execution;
using Passenger.Core;

namespace Passenger.Host;

/// <summary>Which of the system's programs the .NET SDK needs to publish a project with native AOT, and this machine lacks. The
/// SDK's own target looks for them, as in a publish, where they are missing only at its end. Nothing is built or restored.</summary>
internal static class AotTools
{
    /// <summary>The target that looks, and the one that says where the compiler's package is, without which it can't.</summary>
    private static readonly string[] Targets = ["ResolveFrameworkReferences", "SetupOSSpecificProps"];

    public static async Task<AotToolsAnswer> RunAsync(AotToolsParams asked, CancellationToken cancel)
    {
        try
        {
            string folder = Path.TrimEndingDirectorySeparator(asked.Folder) + Path.DirectorySeparatorChar;
            // What the targets keep goes there, never beside what the project's builds keep.
            Dictionary<string, string> properties = new(asked.Properties, StringComparer.OrdinalIgnoreCase)
            {
                [MSBuildNames.IsPublishing] = "true", ["NativeIntermediateOutputPath"] = folder, ["ProjectAssetsCacheFile"] = folder + "assets.cache",
            };
            using ProjectCollection plain = new(properties, loggers: null, ToolsetDefinitionLocations.Default);
            Project project = Load(asked, plain, properties);
            if (project.GetPropertyValue(MSBuildNames.RuntimeIdentifier).Length > 0)
            {
                return await AskAsync(project, cancel).ConfigureAwait(false);
            }
            // A publish that names no system is for this machine's.
            properties[MSBuildNames.RuntimeIdentifier] = project.GetPropertyValue(MSBuildNames.NETCoreSdkPortableRuntimeIdentifier);
            using ProjectCollection named = new(properties, loggers: null, ToolsetDefinitionLocations.Default);
            return await AskAsync(Load(asked, named, properties), cancel).ConfigureAwait(false);
        }
        catch (Exception error) when (error is InvalidProjectFileException or IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            return new AotToolsAnswer(null, [], error is InvalidProjectFileException invalid ? invalid.BaseMessage : error.Message);
        }
    }

    private static Project Load(AotToolsParams asked, ProjectCollection collection, Dictionary<string, string> properties) =>
        Evaluation.Load(asked.Project, collection, EvaluationContext.Create(EvaluationContext.SharingPolicy.Shared), properties, asked.Framework);

    private static async Task<AotToolsAnswer> AskAsync(Project project, CancellationToken cancel)
    {
        if (!Targets.All(project.Targets.ContainsKey))
        {
            return new AotToolsAnswer(null, [], "its restore brought no Microsoft.DotNet.ILCompiler, the package of the compiler");
        }
        (ProjectInstance ended, IReadOnlyList<BuildDiagnostic> logged, string? stopped) = await DesignTimeBuilds.AskAsync(project, Targets, cancel).ConfigureAwait(false);
        cancel.ThrowIfCancellationRequested();
        if (logged.FirstOrDefault(d => d.Error) is not { } error)
        {
            return new AotToolsAnswer(null, [], stopped);
        }
        string Of(string name) => ended.GetPropertyValue(name);
        // Each is what a search the SDK made ended with, so one it didn't come to is empty.
        return Of("_WhereLinker") is not ("" or "0") ? new AotToolsAnswer(AotTool.Linker, Named(Of("CppLinker"), Of("CppCompilerAndLinkerAlternative")), null)
            : Of("_WhereSymbolStripper") is not ("" or "0") ? new AotToolsAnswer(AotTool.SymbolStripper, Named(Of("ObjCopyName"), Of("ObjCopyNameAlternative")), null)
            : Of("_FindVCVarsallToolsSuffix").Length > 0 ? new AotToolsAnswer(AotTool.VisualStudioTools, Named(Of("_targetArchitecture")), null)
            : new AotToolsAnswer(null, [], error.Message);

        static string[] Named(params string[] names) => [.. names.Where(n => n.Length > 0).Distinct(StringComparer.Ordinal)];
    }
}
