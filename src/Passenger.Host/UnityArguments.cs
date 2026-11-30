namespace Passenger.Host;

/// <summary>A project Unity generated (its capability Unity) is compiled by Unity's editor, not by its project file: the
/// compiler's arguments the editor last gave its assembly, in the response file it writes for each under its project's
/// Library/Bee/artifacts (an editor compilation's folder named for its build after a hash, E…), say its C# version, symbols,
/// nullable context, unsafe code, analyzers and warnings, which a design-time build's take in place of the project file's.</summary>
public static class UnityArguments
{
    /// <summary>The capability Unity's generated projects carry.</summary>
    public const string Capability = "Unity";

    /// <summary>Where the editor's compilations write, below a project's folder.</summary>
    private static readonly string Artifacts = Path.Combine("Library", "Bee", "artifacts");

    /// <summary>The compiler's options Unity's own take the place of, by name, each as csc reads it after its '-' or '/': what
    /// the code is read and checked as, never its files, which the project's documents give.</summary>
    private static readonly string[] Taken = ["langversion", "define", "d", "nullable", "unsafe", "checked", "nowarn", "warnaserror", "analyzer", "a", "features"];

    /// <summary>The folder whose names change as Unity makes a compilation's folder, to be read again then.</summary>
    public static string ArtifactsOf(string projectFolder) => Path.Combine(projectFolder, Artifacts);

    /// <summary>The response file of the editor's last compilation of an assembly, or null where it has made none.</summary>
    public static string? ResponseFileOf(string projectFolder, string assembly)
    {
        string artifacts = ArtifactsOf(projectFolder);
        if (!Directory.Exists(artifacts))
        {
            return null;
        }
        return Directory.EnumerateDirectories(artifacts, "*.dag")
            .Where(IsEditors)
            .Select(dag => new FileInfo(Path.Combine(dag, assembly + ".rsp")))
            .Where(file => file.Exists)
            .OrderByDescending(file => file.LastWriteTimeUtc)
            .FirstOrDefault()?.FullName;
    }

    /// <summary>Whether a compilation's folder is the editor's (its hash, then E), not a player's (P).</summary>
    private static bool IsEditors(string dag)
    {
        string name = Path.GetFileNameWithoutExtension(dag);
        int past = 0;
        while (past < name.Length && char.IsAsciiHexDigitLower(name[past]))
        {
            past++;
        }
        return past > 0 && past < name.Length && name[past] == 'E';
    }

    /// <summary>A response file's arguments, one to a line as Unity writes them, each as written.</summary>
    public static IReadOnlyList<string> Read(string text) => [.. text.Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0)];

    /// <summary>A design-time build's compiler arguments with Unity's own of the options it takes the place of (<see cref="Taken"/>)
    /// in place of the project file's: the rest, its references among them, as the project file gives them.</summary>
    public static string[] Corrected(IReadOnlyList<string> built, IReadOnlyList<string> unitys) =>
        [.. built.Where(argument => !IsTaken(argument)), .. unitys.Where(IsTaken)];

    /// <summary>Whether an argument is one of the options Unity's own take the place of.</summary>
    private static bool IsTaken(string argument)
    {
        if (argument.Length < 2 || argument[0] is not ('-' or '/'))
        {
            return false;
        }
        ReadOnlySpan<char> option = argument.AsSpan(1);
        int end = option.IndexOfAny(':', '+', '-');
        ReadOnlySpan<char> name = end < 0 ? option : option[..end];
        foreach (string taken in Taken)
        {
            if (name.Equals(taken, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }
}
