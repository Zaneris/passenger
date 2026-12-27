using Microsoft.Build.Evaluation;
using Microsoft.Build.Evaluation.Context;
using Microsoft.Build.Exceptions;
using Microsoft.Build.Execution;
using Passenger.Core;

namespace Passenger.Host;

/// <summary>The native AOT compiler's arguments for a project as it was last built: the .NET SDK's own targets write them,
/// as a publish has them written just before it runs the compiler, over the assembly the build made. Nothing is compiled
/// or restored, the project's output isn't written to, and the linker a publish needs later isn't looked for.</summary>
internal static class AotArguments
{
    /// <summary>The targets that gather what a publish takes and write the compiler's arguments.</summary>
    private static readonly string[] Targets = ["ComputeResolvedFilesToPublishList", "WriteIlcRspFileForCompilation"];

    public static async Task<AotArgumentsAnswer> RunAsync(AotArgumentsParams asked, CancellationToken cancel)
    {
        try
        {
            Dictionary<string, string> properties = new(asked.Properties, StringComparer.OrdinalIgnoreCase);
            using (ProjectCollection plain = new(properties, loggers: null, ToolsetDefinitionLocations.Default))
            {
                Project built = Evaluation.Load(asked.Project, plain, EvaluationContext.Create(EvaluationContext.SharingPolicy.Shared), properties, asked.Framework);
                if (built.GetPropertyValue(MSBuildNames.RuntimeIdentifier).Length == 0)
                {
                    // A publish names the system and would look for the build in that system's folder, where this one didn't put it.
                    properties["AppendRuntimeIdentifierToOutputPath"] = "false";
                }
            }
            string folder = Path.TrimEndingDirectorySeparator(asked.Folder) + Path.DirectorySeparatorChar;
            foreach ((string name, string value) in ((string, string)[])
            [
                (MSBuildNames.IsPublishing, "true"), ("NoBuild", "true"), ("BuildProjectReferences", "false"),
                // Without Compile, which would build again, and without what looks for the system's linker.
                ("IlcCompileDependsOn", "ComputeIlcCompileInputs;ComputeAggregateExecutableInputs"),
                ("NativeIntermediateOutputPath", folder), ("NativeOutputPath", folder), ("PublishDir", folder), ("ProjectAssetsCacheFile", folder + "assets.cache"),
            ])
            {
                properties[name] = value;
            }
            using ProjectCollection collection = new(properties, loggers: null, ToolsetDefinitionLocations.Default);
            Project project = Evaluation.Load(asked.Project, collection, EvaluationContext.Create(EvaluationContext.SharingPolicy.Shared), properties, asked.Framework);
            if (!Targets.All(project.Targets.ContainsKey))
            {
                // The compiler's package brings the targets that name it.
                return new AotArgumentsAnswer(null, null, "its restore brought no Microsoft.DotNet.ILCompiler, the package of the compiler");
            }
            Directory.CreateDirectory(folder);
            (ProjectInstance ended, IReadOnlyList<BuildDiagnostic> logged, string? stopped) = await DesignTimeBuilds.AskAsync(project, Targets, cancel).ConfigureAwait(false);
            cancel.ThrowIfCancellationRequested();
            if (logged.FirstOrDefault(d => d.Error) is { } error)
            {
                return new AotArgumentsAnswer(null, null, error.Code is { Length: > 0 } code ? $"{code}: {error.Message}" : error.Message);
            }
            string? arguments = Directory.EnumerateFiles(folder, "*.ilc.rsp").FirstOrDefault();
            string compiler = Path.Combine(ended.GetPropertyValue("IlcToolsPath"), OperatingSystem.IsWindows() ? "ilc.exe" : "ilc");
            return stopped is not null || arguments is null ? new AotArgumentsAnswer(null, null, stopped ?? "MSBuild wrote no arguments for it")
                : !File.Exists(compiler) ? new AotArgumentsAnswer(null, null, $"its compiler is not at {compiler}")
                : new AotArgumentsAnswer(compiler, arguments, null);
        }
        catch (Exception error) when (error is InvalidProjectFileException or IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            return new AotArgumentsAnswer(null, null, error is InvalidProjectFileException invalid ? invalid.BaseMessage : error.Message);
        }
    }
}
