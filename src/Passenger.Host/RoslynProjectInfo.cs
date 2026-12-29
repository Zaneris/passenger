using System.Text.Json;
using System.Text.Json.Serialization;

namespace Passenger.Host;

/// <summary>How a project's builds are written for the server: as Roslyn's ProjectFileInfo and what it holds
/// (Microsoft.CodeAnalysis.Workspaces.MSBuild's contracts), which its loader reads. Compiled into both ends.</summary>
internal static class RoslynProjectInfos
{
    /// <summary>ProjectFileInfo as the server's loader reads it: camelCase, nulls left out.</summary>
    public static readonly JsonSerializerOptions Written = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };
}

internal sealed record RoslynProjectFileInfo
{
    public bool IsEmpty { get; init; }

    public required string Language { get; init; }

    public string? FilePath { get; init; }

    public string? OutputFilePath { get; init; }

    public string? OutputRefFilePath { get; init; }

    public string? IntermediateOutputFilePath { get; init; }

    public string? GeneratedFilesOutputDirectory { get; init; }

    public string? DefaultNamespace { get; init; }

    public string? TargetFramework { get; init; }

    public string? TargetFrameworkIdentifier { get; init; }

    public required string[] CommandLineArgs { get; init; }

    public required DocumentFileInfo[] Documents { get; init; }

    public required DocumentFileInfo[] AdditionalDocuments { get; init; }

    public required DocumentFileInfo[] AnalyzerConfigDocuments { get; init; }

    public required ProjectFileReference[] ProjectReferences { get; init; }

    public required string[] ProjectCapabilities { get; init; }

    public required string[] ContentFilePaths { get; init; }

    public string? ProjectAssetsFilePath { get; init; }

    public required PackageReferenceItem[] PackageReferences { get; init; }

    public MetadataReferenceItem[] MetadataReferences { get; init; } = [];

    public int CodePage { get; init; }

    public string? ChecksumAlgorithm { get; init; }

    public string? TargetFrameworkVersion { get; init; }

    public required FileGlobs[] FileGlobs { get; init; }

    /// <summary>The assembly each reference assembly of a project reference stands for, as the build resolved them, which the
    /// server's loader passes over and Passenger's extension reads to find such a library's sources.</summary>
    public ReferenceImplementation[] Implementations { get; init; } = [];
}

internal sealed record ReferenceImplementation(string Reference, string Implementation);

internal sealed record DocumentFileInfo(string FilePath, string LogicalPath, bool IsLinked, bool IsGenerated, string[] Folders);

internal sealed record ProjectFileReference(string Path, string[] Aliases, bool ReferenceOutputAssembly);

internal sealed record PackageReferenceItem(string Name, string VersionRange);

internal sealed record MetadataReferenceItem(string Path, string[] Aliases);

internal sealed record FileGlobs(string[] Includes, string[] Excludes, string[] Removes);
