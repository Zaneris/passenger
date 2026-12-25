namespace Passenger.Win32;

/// <summary>What a name typed in a save panel is once it has its extension. The panel asks about the name as it was typed, and Windows Forms
/// takes the dialog to have asked about whatever comes of it.</summary>
internal static class SaveNames
{
    private const char Any = '*';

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
