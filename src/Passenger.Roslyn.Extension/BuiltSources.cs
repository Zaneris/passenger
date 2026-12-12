using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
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
/// build says which assembly each reference assembly it compiles against stands for (<see cref="Built"/>), else it compiles
/// against that assembly itself (Unity's own compilation's, under Library/ScriptAssemblies), that assembly's symbols name
/// its documents, and one named from a folder above the assembly is the file that folder holds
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

    /// <summary>The documents each assembly asked about has its symbols name, by the assembly's path, with when it was
    /// written as they were read.</summary>
    private static readonly ConcurrentDictionary<string, (DateTime Written, string[] Documents)> Documents = new(PathNames.Comparer);

    /// <summary>The kind of custom debug information that names the documents of a type with no code of its own (an
    /// interface's, an enum's).</summary>
    private static readonly Guid TypeDocuments = new("932E74BC-DBA9-4478-8D46-0F32A7BAB3D3");

    /// <summary>The types whose code the symbols of the assembly a reference (a path a project compiles against) stands for
    /// place in a file (a path), by their metadata names, types inside none first: the symbols Go to Declaration would write
    /// the file for. The assembly a build names for a reference assembly, else the reference itself; none where its symbols
    /// name no such document.</summary>
    public static IReadOnlyList<string> Declaring(string file, string reference)
    {
        string assembly = Implementations.GetValueOrDefault(reference) ?? reference;
        return DocumentsOf(assembly).Any(document => Names(document, assembly, file)) ? TypesIn(assembly, file) : [];
    }

    /// <summary>Whether an assembly a project compiles against as built (Unity's own compilation's, under
    /// Library/ScriptAssemblies) has its symbols name its documents from a folder above it that holds them, as a build
    /// whose paths were mapped does (<see cref="MappedSources"/>): its sources are read there, as for a reference assembly a
    /// build names the assembly of.</summary>
    public static bool NamesFromAbove(string assembly) =>
        DocumentsOf(assembly).FirstOrDefault(document => document.Length > 0 && !MappedSources.NamedWhole(document)) is { } named
        && MappedSources.FileOf(named, assembly) is not null;

    /// <summary>Reads the sources of an assembly the symbols name from above it (<see cref="NamesFromAbove"/>), as the
    /// server's writer is about to read its symbols itself.</summary>
    public void ReadAsBuilt(string assembly) => reading = assembly;

    /// <summary>Whether a document an assembly's symbols name is a file: named whole, or from a folder above the assembly
    /// (<see cref="MappedSources"/>), only a document of the file's own name asked of the disk.</summary>
    private static bool Names(string document, string assembly, string file) =>
        PathNames.NamesIn(Path.GetDirectoryName(file) ?? file).Equals(Path.GetFileName(document.Replace('\\', '/')), Path.GetFileName(file))
        && (MappedSources.NamedWhole(document) ? document : MappedSources.FileOf(document, assembly)) is { } named && PathNames.Same(named, file);

    /// <summary>The documents an assembly's symbols name, read again once it was written since; none where it has no
    /// portable PDB to read.</summary>
    private static string[] DocumentsOf(string assembly)
    {
        DateTime written = File.GetLastWriteTimeUtc(assembly);
        if (Documents.TryGetValue(assembly, out (DateTime Written, string[] Documents) kept) && kept.Written == written)
        {
            return kept.Documents;
        }
        string[] read = Symbols(assembly, (pdb, _) => pdb.Documents.Select(d => pdb.GetString(pdb.GetDocument(d).Name)).ToArray()) ?? [];
        Documents[assembly] = (written, read);
        return read;
    }

    /// <summary>The types whose code an assembly's symbols place in a file, by their metadata names (Outer+Inner), types inside
    /// none first: those with a method there, and those the symbols name the file for with no method of their own.</summary>
    private static IReadOnlyList<string> TypesIn(string assembly, string file) => Symbols(assembly, (pdb, metadata) =>
    {
        HashSet<DocumentHandle> named = [.. pdb.Documents.Where(d => Names(pdb.GetString(pdb.GetDocument(d).Name), assembly, file))];
        HashSet<TypeDefinitionHandle> types = [];
        foreach (MethodDebugInformationHandle method in pdb.MethodDebugInformation)
        {
            if (pdb.GetMethodDebugInformation(method).GetSequencePoints().Any(p => named.Contains(p.Document)))
            {
                types.Add(metadata.GetMethodDefinition(method.ToDefinitionHandle()).GetDeclaringType());
            }
        }
        foreach (CustomDebugInformationHandle handle in pdb.CustomDebugInformation)
        {
            CustomDebugInformation information = pdb.GetCustomDebugInformation(handle);
            if (information.Parent.Kind == HandleKind.TypeDefinition && pdb.GetGuid(information.Kind) == TypeDocuments)
            {
                BlobReader blob = pdb.GetBlobReader(information.Value);
                while (blob.RemainingBytes > 0)
                {
                    if (named.Contains(MetadataTokens.DocumentHandle(blob.ReadCompressedInteger())))
                    {
                        types.Add((TypeDefinitionHandle)information.Parent);
                    }
                }
            }
        }
        return (IReadOnlyList<string>)[.. types.OrderBy(t => metadata.GetTypeDefinition(t).GetDeclaringType().IsNil ? 0 : 1).Select(t => NameOf(metadata, t))];
    }) ?? [];

    /// <summary>A type's metadata name, a nested type's after its outer type's and a '+'.</summary>
    private static string NameOf(MetadataReader metadata, TypeDefinitionHandle handle)
    {
        TypeDefinition type = metadata.GetTypeDefinition(handle);
        string name = metadata.GetString(type.Name);
        return !type.GetDeclaringType().IsNil ? $"{NameOf(metadata, type.GetDeclaringType())}+{name}"
            : type.Namespace.IsNil || metadata.GetString(type.Namespace) is not { Length: > 0 } space ? name : $"{space}.{name}";
    }

    /// <summary>What <paramref name="read"/> reads of an assembly's portable PDB (beside it or embedded) and its metadata;
    /// null where it has none, or either is unreadable or being written.</summary>
    private static T? Symbols<T>(string assembly, Func<MetadataReader, MetadataReader, T> read) where T : class
    {
        try
        {
            using PEReader module = new(File.OpenRead(assembly));
            if (!PortablePdbs.TryOpenAssociated(module, assembly, path => File.Exists(path) ? File.OpenRead(path) : null, out MetadataReaderProvider? symbols))
            {
                return null;
            }
            using (symbols)
            {
                return read(symbols.GetMetadataReader(), module.GetMetadataReader());
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or BadImageFormatException or InvalidOperationException)
        {
            // No assembly or PDB a build finished writing: nothing of it is read.
            return null;
        }
    }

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
