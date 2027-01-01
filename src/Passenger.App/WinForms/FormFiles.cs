using Passenger.Core;
using Passenger.Languages.WinForms;
using Passenger.Text;
using Passenger.Xaml.Localization;

namespace Passenger.App.WinForms;

/// <summary>A Windows Forms form's or user control's files, as its designer keeps them: its code file (MainForm.cs, or MainForm.vb),
/// the designer file beside it (MainForm.Designer.cs) that holds its InitializeComponent, and its class's full name.</summary>
public sealed record FormFiles(string Code, string Designer, string Class)
{
    /// <summary>The language they are written in.</summary>
    public DesignerLanguage Language => DesignerLanguage.Of(Designer) ?? DesignerLanguage.CSharp;

    /// <summary>Its class in that language.</summary>
    public DesignerClass Declared => new(Language, Class);

    /// <summary>The .resx beside its code (MainForm.resx), which holds what its code cannot (a picture, a tray component's
    /// place), there or not.</summary>
    public string Resources => Path.ChangeExtension(Code, ".resx");

    /// <summary>The .resx of a culture beside its code (MainForm.fr.resx), there or not; its own for the empty culture.</summary>
    public string ResourcesOf(string culture) => culture.Length == 0 ? Resources : Path.ChangeExtension(Code, $".{culture}.resx");

    /// <summary>Whether its design is read from a file: its code, its designer file, or a .resx of it, its own or a culture's.</summary>
    public bool Reads(string path) =>
        PathNames.Same(path, Code) || PathNames.Same(path, Designer) || PathNames.Same(path, Resources)
        || (path.EndsWith(".resx", StringComparison.OrdinalIgnoreCase) && ResourceFiles.CultureOf(Path.GetFileNameWithoutExtension(path)) is { Length: > 0 } culture
            && PathNames.Same(path, ResourcesOf(culture)));

    /// <summary>The cultures it has a .resx of beside its code, as MSBuild takes a .resx's culture from its name.</summary>
    public IReadOnlyList<string> Cultures()
    {
        string stem = Path.GetFileNameWithoutExtension(Code);
        string folder = Path.GetDirectoryName(Code) ?? string.Empty;
        try
        {
            return [.. Directory.EnumerateFiles(folder, $"{stem}.*.resx").Select(p => Path.GetFileNameWithoutExtension(p))
                .Select(s => ResourceFiles.CultureOf(s) is { Length: > 0 } culture && s.Length == stem.Length + 1 + culture.Length ? culture : null)
                .OfType<string>().Order(StringComparer.OrdinalIgnoreCase)];
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            // A folder that cannot be listed gives none: the form is drawn in its own language.
            return [];
        }
    }

    /// <summary>What has its .resx files, every language's, keep what they have of components under their new names (<see cref="ResourceFiles.Rekeyed"/>),
    /// each with the text it is an edit of; none for a file that has nothing of them.</summary>
    public IEnumerable<(string Path, string Text, IReadOnlyList<TextEdit> Edits)> Rekeyed(IReadOnlyList<(string Old, string Name)> renames, bool values, Func<string, string?> text)
    {
        foreach (string path in Cultures().Select(ResourcesOf).Prepend(Resources))
        {
            if (text(path) is { } kept && ResourceFiles.Rekeyed(kept, renames, values) is { Count: > 0 } edits)
            {
                yield return (path, kept, edits);
            }
        }
    }

    /// <summary>The form a file is one of the files of: a code file with a designer file beside it, or that designer file,
    /// where the designer file gives InitializeComponent to a class the code file declares too; null for any other file.
    /// The texts are read as the editor has them, else from disk (<paramref name="text"/>, null for a file not there).</summary>
    public static FormFiles? Of(string path, Func<string, string?> text)
    {
        if (DesignerLanguage.Of(path) is not { } language || Stem(path) is not { } stem)
        {
            return null;
        }
        string code = stem + language.Extension;
        (string Path, string Text)? designer = Designers(path, stem, language).Select(p => text(p) is { } read ? (p, read) : ((string, string)?)null).FirstOrDefault(d => d is not null);
        if (designer is not var (designerPath, designed) || text(code) is not { } coded)
        {
            return null;
        }
        return language.Designed(designed).FirstOrDefault(c => language.Declares(coded, c)) is { } found ? new FormFiles(code, designerPath, found) : null;
    }

    /// <summary>Whether <see cref="Of"/> a file reads <paramref name="other"/>: it is the file, or its code or designer file.</summary>
    public static bool ReadFor(string path, string other) => Stem(path) is { } stem && Stem(other) is { } beside && PathNames.Same(stem, beside) && DesignerLanguage.Of(path) == DesignerLanguage.Of(other);

    /// <summary>The names a form's designer file may have: the one it was asked by, else as its designer spells it or as much older code
    /// does (Form1.designer.cs), which are two files where the file system tells letter case apart.</summary>
    private static IEnumerable<string> Designers(string path, string stem, DesignerLanguage language)
    {
        string given = path[stem.Length..], spelled = language.DesignerExtension;
        return given.Equals(spelled, StringComparison.OrdinalIgnoreCase) ? [path] : [stem + spelled, stem + spelled.ToLowerInvariant()];
    }

    /// <summary>A code file's path without its ending, or a designer file's without its own; null for a file of no such language.</summary>
    private static string? Stem(string path) => DesignerLanguage.Of(path) is not { } language ? null
        : path.EndsWith(language.DesignerExtension, StringComparison.OrdinalIgnoreCase) ? path[..^language.DesignerExtension.Length] : path[..^language.Extension.Length];
}
