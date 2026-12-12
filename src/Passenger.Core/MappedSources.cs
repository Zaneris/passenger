namespace Passenger.Core;

/// <summary>A source file a build's symbols name from a folder above its assembly, as a build whose paths were mapped names
/// it (Unity's of a package: <c>./Library/PackageCache/com.example.kit/Kit.cs</c> for Library/MSBuild/bin/…/Kit.dll and
/// Library/ScriptAssemblies/Kit.dll alike): the nearest folder up from the assembly that holds it says which file it is.
/// Framework-free, since Passenger's extension inside Roslyn's server compiles it in. It reads the disk.</summary>
public static class MappedSources
{
    /// <summary>The file a document names, as the symbols of an assembly (a path) record it: under the nearest folder up from
    /// the assembly's that holds it (<see cref="FoldersUp"/>); null for a document named whole, one leading out of the
    /// folder it is named from, or one no folder up holds.</summary>
    public static string? FileOf(string document, string assembly)
    {
        if (document.Length == 0 || NamedWhole(document) || Path.GetDirectoryName(assembly) is not { Length: > 0 } folder)
        {
            return null;
        }
        foreach (string up in FoldersUp.From(folder))
        {
            if (FileIn(document, up) is { } found)
            {
                return found;
            }
        }
        return null;
    }

    /// <summary>The file a document names from <paramref name="folder"/>, the folder its build named its paths from: under
    /// it, where it is there; null for a document named whole or leading out of the folder.</summary>
    public static string? FileIn(string document, string folder) =>
        document.Length > 0 && !NamedWhole(document) && FoldersUp.Found(folder, document.Replace('\\', '/')) is { } found && File.Exists(found) ? found : null;

    /// <summary>Whether a document is named from a root: this system's, a deterministic build's (/_/), or a Windows drive's
    /// or share's, on any system.</summary>
    public static bool NamedWhole(string document) =>
        document[0] is '/' or '\\' || Path.IsPathRooted(document) || (document.Length >= 2 && char.IsAsciiLetter(document[0]) && document[1] == ':');
}
