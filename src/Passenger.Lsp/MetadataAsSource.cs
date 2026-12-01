namespace Passenger.Lsp;

/// <summary>A library's code shown as a file, which no project compiles: what a C# language server writes for Go to
/// Declaration of a library's symbol (its metadata decompiled, or its sources from its PDB or Source Link) and Passenger's
/// own copies of such code, each under a folder named <see cref="Folder"/>.</summary>
public static class MetadataAsSource
{
    /// <summary>The name of the folder the code is written under.</summary>
    public const string Folder = "MetadataAsSource";

    /// <summary>Whether a file (a path as the disk or a URI's local path names it) is such code.</summary>
    public static bool Holds(string path) => path.Contains($"{Path.DirectorySeparatorChar}{Folder}{Path.DirectorySeparatorChar}", StringComparison.Ordinal);

    /// <summary>Whether a document a server names by its URI is a file of such code.</summary>
    public static bool HoldsDocument(string uri) => Uri.TryCreate(uri, UriKind.Absolute, out Uri? parsed) && parsed.IsFile && Holds(parsed.LocalPath);
}
