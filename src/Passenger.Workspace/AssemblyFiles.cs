using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace Passenger.Workspace;

/// <summary>A file a project may reference as an assembly (Add Reference's Browse…), read for what a Reference names it by.</summary>
public static class AssemblyFiles
{
    /// <summary>Whether a path names a file a Reference takes by its file: a .dll or an .exe, never a project file.</summary>
    public static bool Is(string path) =>
        Path.GetExtension(path) is var extension && (extension.Equals(".dll", StringComparison.OrdinalIgnoreCase) || extension.Equals(".exe", StringComparison.OrdinalIgnoreCase));

    /// <summary>The name of the .NET assembly a file holds, from its metadata; null where it holds none (a native library,
    /// a module without an assembly, no PE image) or cannot be read.</summary>
    public static string? NameOf(string path)
    {
        try
        {
            using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using PEReader image = new(stream);
            if (!image.HasMetadata)
            {
                return null;
            }
            MetadataReader metadata = image.GetMetadataReader();
            return metadata.IsAssembly ? metadata.GetString(metadata.GetAssemblyDefinition().Name) : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or BadImageFormatException or InvalidOperationException)
        {
            return null;
        }
    }
}
