namespace Passenger.Win32;

/// <summary>What a name a program proposes is to the panel, and what one typed in a save panel is once it has its extension. The panel asks about the name as it was typed, and Windows Forms
/// takes the dialog to have asked about whatever comes of it.</summary>
internal static class SaveNames
{
    private const char Any = '*';

    /// <summary>Where a panel opens and what stands in its field for what a program proposes: a path's folder and its last part, where that folder is there. What only looks
    /// like a path, as "Report 25/12/2026.csv" does, stands there whole, as on Windows: cut at its slashes a person would save "2026.csv" unawares.</summary>
    public static (string? Folder, string Name) Proposed(string given, string? folder, Func<string, string> pathAt)
    {
        const char Slash = '/', Backslash = '\\';
        if (!given.Contains(Slash, StringComparison.Ordinal) && !given.Contains(Backslash, StringComparison.Ordinal))
        {
            return (folder, given);
        }
        bool isWhole = given[0] is Slash or Backslash || (given.Length > 2 && char.IsAsciiLetter(given[0]) && given[1] == ':' && given[2] is Slash or Backslash);
        if (!isWhole && folder is null)
        {
            return (null, given);
        }
        string at = isWhole ? pathAt(given) : Path.Combine(folder!, given.Replace(Backslash, Slash));
        // A whole path is one whatever has become of its folder: its name is still what is proposed.
        return Path.GetFileName(at) is { Length: > 0 } name && Path.GetDirectoryName(at) is { } holds && Directory.Exists(holds) ? (holds, name) : (folder, isWhole ? Path.GetFileName(at) : given);
    }

    /// <summary>As the shell's dialog names it where the program gives an extension: that one where the kind chosen has it or takes any, else
    /// the kind's own.</summary>
    public static string Named(string typed, string? extension, FileKind? kind) =>
        extension is null || Path.HasExtension(typed) ? typed : With(typed, kind is null || kind.Patterns.Contains("*." + extension, StringComparer.OrdinalIgnoreCase) ? extension : ExtensionOf(kind) ?? extension);

    /// <summary>As Windows Forms names it after the dialog, where the program gives none: by the first of the kind's patterns, unless that takes any.</summary>
    public static string Foreseen(string named, FileKind? kind) => Path.HasExtension(named) || kind is null || ExtensionOf(kind) is not { } own ? named : With(named, own);

    private static string With(string name, string extension) => $"{name.TrimEnd('.')}.{extension}";

    private static string? ExtensionOf(FileKind kind) =>
        kind.Patterns is [{ } first, ..] && first.LastIndexOf('.') is >= 0 and int dot && first[(dot + 1)..] is { Length: > 0 } own && !own.Contains(Any, StringComparison.Ordinal) && !own.Contains('?', StringComparison.Ordinal) ? own : null;
}
