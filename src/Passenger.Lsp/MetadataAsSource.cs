namespace Passenger.Lsp;

/// <summary>A library's code shown as a file, which no project compiles: what a C# language server writes for Go to
/// Declaration of a library's symbol (its metadata decompiled, or its sources from its PDB or Source Link) and Passenger's
/// own copies of such code, each under a folder named <see cref="Folder"/>.</summary>
public static class MetadataAsSource
{
    /// <summary>The name of the folder the code is written under.</summary>
    public const string Folder = "MetadataAsSource";

    /// <summary>Whether a file (a path as the disk names it) is such code.</summary>
    public static bool Holds(string path) => path.Contains($"{Path.DirectorySeparatorChar}{Folder}{Path.DirectorySeparatorChar}", StringComparison.Ordinal);

    /// <summary>Whether a document a server names by its URI is a file of such code, read by the URI's own segments, apart by
    /// '/' on every system, as a Windows drive written as vscode-uri writes it (file:///c%3A/...) leaves its local path in
    /// forward slashes.</summary>
    public static bool HoldsDocument(string uri) => Uri.TryCreate(uri, UriKind.Absolute, out Uri? parsed) && parsed.IsFile
        && parsed.Segments.Contains($"{Folder}/", StringComparer.Ordinal);

    /// <summary>Whether a file (a path as a server's URI writes it, <see cref="DocumentUris.WrittenPath"/>) under no such folder
    /// is a library's source a server reads where it lies, as its build's symbols name it (a package's, kept as fetched),
    /// which whoever knows such places says; none until then. Asked at each request about a document, so it asks the disk
    /// no more than once for each place.</summary>
    public static Func<string, bool> ReadInPlace { get; set; } = _ => false;

    /// <summary>Whether a document a server names by its URI is a library's code it holds apart from the solution: a file of
    /// such code (<see cref="HoldsDocument"/>), or a library's source read where it lies (<see cref="ReadInPlace"/>).</summary>
    public static bool ReadsDocument(string uri) =>
        HoldsDocument(uri) || Uri.TryCreate(uri, UriKind.Absolute, out Uri? parsed) && parsed.IsFile && ReadInPlace(DocumentUris.WrittenPath(uri));
}
