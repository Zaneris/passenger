using System.Text.Json;
using Passenger.Core;
using Passenger.Host;

namespace Passenger.Workspace;

/// <summary>A project that no project file describes and no MSBuild builds, given to the language server as a design-time build's answer would
/// be: a part of a web site as ASP.NET compiles it.</summary>
/// <param name="Path">The name it goes by, a file that isn't there in the folder whose code it is.</param>
/// <param name="Arguments">What the compiler is given beside its files.</param>
/// <param name="Uses">The other such projects it references, by their paths.</param>
public sealed record MadeProject(string Path, string Assembly, bool IsBasic, IReadOnlyList<string> Files, IReadOnlyList<string> Arguments, IReadOnlyList<string> Uses)
{
    public string Folder => System.IO.Path.GetDirectoryName(Path)!;

    /// <summary>The assembly it would be, by which the server knows what references it.</summary>
    private static string OutputOf(string path) => System.IO.Path.ChangeExtension(path, ".dll");

    public string Framework { get; init; } = string.Empty;

    /// <summary>Whether some of the code it is compiled with isn't known, so that a name not found in it isn't told.</summary>
    public bool Unread { get; init; }

    /// <summary>A restore's answer that names no package, without which the server would have it restored.</summary>
    public string? Assets { get; init; }

    /// <summary>The projects of the person's it references, by their files.</summary>
    public IReadOnlyList<string> References { get; init; } = [];

    /// <summary>What such an answer holds.</summary>
    public const string NoPackages = """{ "version": 3, "targets": {}, "libraries": {}, "projectFileDependencyGroups": {} }""";

    /// <summary>It as the language server's loader reads a project's builds.</summary>
    public string Infos() => JsonSerializer.Serialize((RoslynProjectFileInfo[])[new RoslynProjectFileInfo
    {
        Language = IsBasic ? "Visual Basic" : "C#",
        FilePath = Path,
        OutputFilePath = OutputOf(Path),
        DefaultNamespace = string.Empty,
        TargetFramework = Framework,
        ProjectAssetsFilePath = Assets,
        TargetFrameworkIdentifier = FrameworkNames.NetFramework,
        CommandLineArgs = [.. Arguments, .. Uses.Select(u => $"/reference:{OutputOf(u)}"), $"/out:{Assembly}.dll", .. Files],
        Documents = [.. Files.Select(f => new DocumentFileInfo(f, (PathNames.IsUnder(f, Folder) ? PathNames.Relative(f, Folder) : System.IO.Path.GetFileName(f)) ?? f, false, false, []))],
        AdditionalDocuments = [],
        AnalyzerConfigDocuments = [],
        ProjectReferences = [.. Uses.Concat(References).Select(u => new ProjectFileReference(u, [], true))],
        ProjectCapabilities = [],
        ContentFilePaths = [],
        PackageReferences = [],
        FileGlobs = [],
    }], RoslynProjectInfos.Written);

    /// <summary>It as the C# service is told of its projects, owning the files under its folder that no nearer one does.</summary>
    public ProjectModel Model() => new(Path, Assembly, "Library", [Framework], [], [.. Uses, .. References], Exists: true);
}
