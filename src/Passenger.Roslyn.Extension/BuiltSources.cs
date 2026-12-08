using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.MetadataAsSource;
using Microsoft.CodeAnalysis.MSBuild;
using Microsoft.CodeAnalysis.PdbSourceDocument;
using Passenger.Core;

namespace Passenger.Roslyn.Extension;

/// <summary>The sources of a library a project references as the build of a project the server does not load (a Unity
/// package's, under the project's Library/PackageCache), found as the builds themselves name them: a project's design-time
/// build says which assembly each reference assembly it compiles against stands for (<see cref="Built"/>), that assembly's
/// symbols name its documents, and one named from a folder above the assembly is the file that folder holds
/// (<see cref="MappedSources"/>), checked against the symbols' hash of it as the server checks every file. The two answers
/// the server's writer of a library's sources lacks, given to a writer of <see cref="LibraryFiles"/>' own.</summary>
internal sealed class BuiltSources(IPdbSourceDocumentLoaderService loader, IImplementationAssemblyLookupService forwards)
    : IImplementationAssemblyLookupService, IPdbSourceDocumentLoaderService
{
    /// <summary>The assembly each reference assembly stands for, by the reference assembly's path, as the builds name them.</summary>
    private static readonly ConcurrentDictionary<string, string> Implementations = new(PathNames.Comparer);

    /// <summary>The assembly whose documents are being read: the one last found for a reference assembly.</summary>
    private string? reading;

    /// <summary>Takes what a project's design-time builds (the JSON Passenger's host writes) say each reference assembly
    /// they compile against stands for.</summary>
    public static void Built(string json)
    {
        foreach (BuiltReferences built in JsonSerializer.Deserialize<BuiltReferences[]>(json, Reading) ?? [])
        {
            foreach (BuiltReference reference in built.Implementations ?? [])
            {
                Implementations[reference.Reference] = reference.Implementation;
            }
        }
    }

    /// <summary>Whether a build names the assembly a reference assembly (a path) stands for.</summary>
    public static bool Names(string reference) => Implementations.ContainsKey(reference);

    public bool TryFindImplementationAssemblyPath(string referencedDllPath, [NotNullWhen(true)] out string? implementationDllPath)
    {
        reading = implementationDllPath = Implementations.TryGetValue(referencedDllPath, out string? built) && File.Exists(built) ? built : null;
        return implementationDllPath is not null;
    }

    public string? FollowTypeForwards(ISymbol symbol, string dllPath, IPdbSourceDocumentLogger? logger) => forwards.FollowTypeForwards(symbol, dllPath, logger);

    public void Clear()
    {
    }

    public Task<SourceFileInfo?> LoadSourceDocumentAsync(string tempFilePath, SourceDocument sourceDocument, Encoding encoding, TelemetryMessage telemetry,
        bool useExtendedTimeout, ISourceLinkService? sourceLinkService, CancellationToken cancellationToken) =>
        loader.LoadSourceDocumentAsync(tempFilePath, reading is { } assembly && MappedSources.FileOf(sourceDocument.FilePath, assembly) is { } file
            ? new SourceDocument(file, sourceDocument.ChecksumAlgorithm, sourceDocument.Checksum, sourceDocument.EmbeddedTextBytes, sourceDocument.SourceLinkUrl)
            : sourceDocument, encoding, telemetry, useExtendedTimeout, sourceLinkService, cancellationToken);

    /// <summary>The server's options for reading a design-time build, its members' names taken in any case.</summary>
    private static readonly JsonSerializerOptions Reading = new(JsonSettings.SingleLineSerializerOptions) { PropertyNameCaseInsensitive = true };

    /// <summary>What a design-time build says of its reference assemblies, as its JSON names them.</summary>
    private sealed record BuiltReferences(BuiltReference[]? Implementations);

    private sealed record BuiltReference(string Reference, string Implementation);
}
